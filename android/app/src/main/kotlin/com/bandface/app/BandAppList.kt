package com.bandface.app

import android.app.Application
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import com.bandface.kit.AppFile
import com.bandface.kit.ArchiveFaces
import com.bandface.kit.BandApp
import com.bandface.kit.BandApps
import com.bandface.kit.BandError
import com.bandface.kit.ErrorKind
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.File
import kotlin.math.roundToInt

/** Наскільки пакет схожий на ті, що працюють на браслеті; встановленню не заважає */
enum class Fit { YES, UNSURE, NOT_BAND }

/** Вибраний файл .rpk: назва, версія, значок і сумісність — з його manifest.json */
class AppPackage(val file: AppFile) {
    val id get() = file.id
    val name: String
    val versionName: String
    val icon: Bitmap?
    val fit: Fit

    init {
        val m = runCatching { JSONObject(file.manifest) }.getOrNull()
        name = m?.optString("name")?.trim()?.ifEmpty { null } ?: throw BandError(ErrorKind.APP_INVALID, "name")
        versionName = m.optString("versionName")
        icon = m.optString("icon").trimStart('/').ifEmpty { null }?.let { ArchiveFaces.entry(file.data, it, 512 shl 10) }?.let { BitmapFactory.decodeByteArray(it, 0, it.size) }
        val kinds = m.optJSONArray("deviceTypeList")?.let { a -> List(a.length()) { a.optString(it) } }.orEmpty()
        val features = m.optJSONArray("features")?.let { a -> List(a.length()) { a.optJSONObject(it)?.optString("name").orEmpty() } }.orEmpty().filter { it.isNotEmpty() }
        fit = when {
            kinds.isNotEmpty() && "watch" !in kinds -> Fit.NOT_BAND
            kinds.isEmpty() || features.any { it !in KNOWN } || m.optInt("minAPILevel") > 1 || m.optInt("minPlatformVersion") > 1200 -> Fit.UNSURE
            else -> Fit.YES
        }
    }

    private companion object {
        /** Модулі, які точно є в прошивці браслета */
        val KNOWN = setOf("fetch", "request", "uploadtask", "sensor", "geolocation", "router", "app", "configuration", "folme", "battery", "brightness", "interconnect",
            "vibrator", "cipher", "crypto", "device", "event", "file", "internal.messagecenter", "storage", "media", "prompt", "audio", "record").mapTo(HashSet()) { "system.$it" }
    }
}

/** Застосунки .rpk на браслеті, як в iOS: список читається раз за підключення, далі — після встановлення, видалення й «Оновити» */
class BandAppList(private val app: Application, scope: CoroutineScope, private val line: BandLine) {
    enum class Work { READING, INSTALLING, DELETING }
    val icons = AppIcons(app, scope)
    var list by mutableStateOf(emptyList<BandApp>()); private set
    var loaded by mutableStateOf(false); private set
    var file by mutableStateOf<AppPackage?>(null); private set
    var working by mutableStateOf<Work?>(null); private set
    var progress by mutableStateOf(0f); private set
    var progressText by mutableStateOf(""); private set
    var message by mutableStateOf<String?>(null); private set
    var messageIsError by mutableStateOf(false); private set
    /** Список щойно прочитано: показ прев'ю звіряє, чи його застосунок там є */
    var onRead: ((List<BandApp>) -> Unit)? = null

    enum class Offer { INSTALL, UPDATE, PRESENT }
    /** Новий застосунок, новіша версія чи вже є */
    val offer: Offer get() {
        val f = file ?: return Offer.INSTALL
        val old = list.takeIf { loaded }?.firstOrNull { it.id == f.id } ?: return Offer.INSTALL
        return if (old.version != null && f.file.version > old.version!!) Offer.UPDATE else Offer.PRESENT
    }

    fun gone() { list = emptyList(); loaded = false }
    fun show(now: List<BandApp>) { list = now; loaded = true }

    suspend fun pick(read: suspend () -> ByteArray) {
        try {
            val picked = withContext(Dispatchers.IO) { AppPackage(AppFile(read())) }
            file = picked
            message = null
        } catch (e: CancellationException) { throw e }
        catch (e: Exception) { file = null; say(if (e is BandError) line.describe(e) else app.getString(R.string.app_invalid), true) }
    }

    /** Разом із циферблатами й батареєю: екран відкриється вже зі списком */
    suspend fun sync(again: Boolean) { if (working == null && (again || !loaded)) line.quiet { BandApps(it).list() }?.let(::read) }

    /** Екран відкрито, а списку ще немає */
    suspend fun load() = run(Work.READING, "") { line.act { BandApps(it).list() } to null }

    suspend fun install() {
        val f = file ?: return
        if (offer == Offer.PRESENT) return
        val update = offer == Offer.UPDATE
        run(Work.INSTALLING, app.getString(R.string.app_opening)) {
            var sent = false
            line.addLog("== ${f.id} ${f.versionName}, ${f.file.data.size} байт")
            val now = line.act(Int.MAX_VALUE) { s -> BandApps(s).place(f.file, sent) { done, all ->
                if (done >= all) sent = true
                // після обриву браслет просить лише решту файла: смуга не відступає
                progress = maxOf(progress, done.toFloat() / maxOf(all, 1))
                progressText = app.getString(if (done >= all) R.string.app_checking else R.string.app_sending)
            } }
            icons.store(f.id, f.icon)
            file = null
            now to app.getString(if (update) R.string.app_updated else R.string.app_installed)
        }
    }

    suspend fun delete(a: BandApp) = run(Work.DELETING, app.getString(R.string.app_deleting)) {
        val now = line.act { BandApps(it).remove(a.id) }
        icons.remove(a.id)
        now to app.getString(R.string.app_deleted)
    }

    private suspend fun run(work: Work, text: String, action: suspend () -> Pair<List<BandApp>, String?>) {
        if (working != null) return
        working = work; progress = 0f; progressText = text
        if (work != Work.READING) message = null
        try {
            val (now, done) = action()
            read(now)
            if (done != null) { say(done, false); line.addLog(done) }
        } catch (e: CancellationException) { throw e }
        catch (e: Exception) { say(line.describe(e), true); line.addLog("$message [$e]"); if (work == Work.READING) loaded = true }
        finally { working = null }
    }

    private fun read(now: List<BandApp>) { show(now); onRead?.invoke(now) }
    private fun say(text: String, error: Boolean) { message = text; messageIsError = error }
}

/** Значки застосунків для списку, як в iOS: браслет їх не віддає, тож беремо з пакета під час встановлення.
 *  Екран читає лише з пам'яті; диск — у фоні, по черзі */
class AppIcons(ctx: Application, private val scope: CoroutineScope) {
    private val images = mutableStateMapOf<String, ImageBitmap>()
    private val disk = Dispatchers.IO.limitedParallelism(1)
    private val dir = File(ctx.filesDir, "AppIcons")
    /** 44 dp у пікселях цього екрана */
    private val side = (44 * ctx.resources.displayMetrics.density).roundToInt()

    init {
        scope.launch {
            val saved = withContext(disk) {
                dir.mkdirs()
                dir.listFiles().orEmpty().mapNotNull { f -> BitmapFactory.decodeFile(f.path)?.let { f.name to it.asImageBitmap() } }
            }
            for ((id, image) in saved) if (id !in images) images[id] = image
        }
    }

    operator fun get(id: String): ImageBitmap? = images[id]

    /** Без значка в пакеті старий значок цього застосунку прибирається */
    suspend fun store(id: String, source: Bitmap?) {
        if (source == null) return remove(id)
        val small = if (source.width <= side) source else withContext(Dispatchers.Default) { Bitmap.createScaledBitmap(source, side, side * source.height / source.width, true) }
        images[id] = small.asImageBitmap()
        scope.launch(disk) { runCatching {
            val part = File(dir, "$id.part")
            part.outputStream().use { small.compress(Bitmap.CompressFormat.PNG, 100, it) }
            part.renameTo(File(dir, id))
        } }
    }

    fun remove(id: String) { images.remove(id); scope.launch(disk) { File(dir, id).delete() } }
}
