package com.bandface.app

import android.app.Application
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.Rect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.bandface.app.face.FacePreview
import com.bandface.kit.AppFile
import com.bandface.kit.BandApp
import com.bandface.kit.BandApps
import com.bandface.kit.BandSession
import com.bandface.kit.Command
import com.bandface.kit.PreviewShow
import com.bandface.kit.appMessage
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.ByteArrayOutputStream
import java.security.MessageDigest

/** Показує на браслеті циферблат, відкритий на Головній. Увімкнули в меню — на браслет ставиться наш міні-застосунок, вимкнули — видаляється.
 *  На браслеті завжди лише останній вибраний вигляд: новий вибір перериває передачу попереднього. Поведінка — як в iOS */
class BandPreview(private val app: Application, private val line: BandLine) {
    enum class Work { INSTALLING, REMOVING }
    var enabled by mutableStateOf(false); private set
    var working by mutableStateOf<Work?>(null); private set

    private val prefs = app.getSharedPreferences("bandpreview", 0)
    /** Браслети: показ увімкнено; застосунок треба прибрати при наступному підключенні; оновлення почалося й не закінчилося */
    private val devices = Marks("devices")
    private val leftovers = Marks("leftovers")
    private val updating = Marks("updating")
    private inner class Marks(private val key: String) {
        private val all = prefs.getStringSet(key, null).orEmpty().toMutableSet()
        operator fun contains(address: String) = address in all
        operator fun set(address: String, on: Boolean) { if (if (on) all.add(address) else all.remove(address)) prefs.edit().putStringSet(key, all.toSet()).apply() }
    }

    private var address: String? = null
    private var online = false
    private var target: FacePreview? = null
    /** Вигляд, який зараз видно на браслеті */
    var sent by mutableStateOf<FacePreview?>(null); private set
    fun shows(p: FacePreview?) = p != null && sent === p
    /** Щойно встановили або перемкнули циферблат: на браслеті має бути видно його, а не прев'ю */
    private var held = false
    /** Хвилина без дій: екран браслета погашено, поки не торкнуться телефона */
    private var resting = false
    private var touchedAt = 0L

    // стан застосунку на браслеті в цьому сеансі
    private var installed: BandApp? = null
    /** Список застосунків уже звірено: коли Mi Fitness забирає канал, вдруге його не читаємо */
    private var checked = false
    private var open = false
    private var busy = false
    private var number = 0
    /** Росте, коли картинку, що передається, треба кинути */
    @Volatile private var turn = 0

    private var loop: Job? = null
    private var hiding: Job? = null
    private var keeping: Job? = null

    fun start(address: String?) { this.address = address; refresh() }
    private fun refresh() { enabled = address?.let { it in devices } ?: false }
    fun interrupt() { turn++ }

    // region Увімкнення

    /** Пункт меню. Повертає текст помилки; тоді все лишається як було */
    suspend fun setEnabled(on: Boolean): String? {
        val id = address
        if (working != null || on == enabled || id == null) return null
        if (!on && !online) {   // браслета поруч немає: приберемо, коли підключиться
            turn(false, id)
            leftovers[id] = true
            return null
        }
        working = if (on) Work.INSTALLING else Work.REMOVING
        return try {
            if (on) install() else remove()
            turn(on, id)
            leftovers[id] = false
            null
        } catch (e: CancellationException) { throw e }
        catch (e: Exception) { line.describe(e).also { line.addLog("$it [$e]") } }
        finally { working = null }
    }

    private fun turn(on: Boolean, id: String) {
        devices[id] = on
        updating[id] = false
        refresh()
        if (!enabled) { target = null; hiding?.cancel(); line.work.launch { close() } }
    }

    private suspend fun file() = withContext(Dispatchers.IO) { AppFile(app.resources.openRawResource(R.raw.preview_app).use { it.readBytes() }) }
    /** Список прочитав цей клас — він потрібен і екрану «Застосунки» */
    var onRead: ((List<BandApp>) -> Unit)? = null
    /** Список прочитав екран «Застосунки»: якщо наш застосунок там видалили, показ вимикається */
    fun listed(now: List<BandApp>) {
        val id = address ?: return
        if (working != null) return
        installed = now.mine()
        if (installed == null && id in devices && id !in updating) turn(false, id)
    }
    private fun List<BandApp>.mine() = firstOrNull { it.id == PreviewShow.APP_ID }

    private suspend fun install() {
        val file = file()
        close()
        installed = line.act { BandApps(it).install(file) }.also { onRead?.invoke(it) }.mine()
    }

    private suspend fun remove() {
        close()
        line.act { s -> BandApps(s).run { list().let { l -> l.mine()?.let { delete(it) } ?: l } } }.also { onRead?.invoke(it) }
        installed = null
    }

    /** Пункт меню має відповідати тому, що на браслеті насправді. Список застосунків читаємо, лише якщо показ на ньому вмикали */
    private suspend fun verify(id: String) {
        if (id !in devices && id !in leftovers) return
        val now = line.quiet { BandApps(it).list() } ?: return
        checked = true
        onRead?.invoke(now)
        if (working != null) return
        val mine = now.mine()
        installed = mine
        if (id in devices) {
            val interrupted = mine == null && id in updating   // минулого разу оновлення урвалося
            if (mine == null && !interrupted) { turn(false, id); return }
            if (interrupted || (mine?.version ?: 0) < file().version) {
                working = Work.INSTALLING
                updating[id] = true
                try { install(); updating[id] = false }
                catch (e: CancellationException) { throw e }
                catch (e: Exception) { line.addLog("preview: $e") }
                finally { working = null }
            }
        } else if (mine == null) leftovers[id] = false
        else {
            working = Work.REMOVING
            try { remove(); leftovers[id] = false }
            catch (e: CancellationException) { throw e }
            catch (e: Exception) { line.addLog("preview: $e") }
            finally { working = null }
        }
    }

    // endregion

    // region Показ

    fun show(p: FacePreview) {
        if (!enabled) return
        hiding?.cancel()
        held = false
        wake()
        if (target === p && sent === p) return
        if (target !== p) turn++
        target = p
        startLoop()
    }

    /** Циферблат закрито. Наступний зазвичай відкривають одразу, тож застосунок на браслеті ще мить чекає */
    fun hide() {
        if (target == null) return
        target = null
        hiding?.cancel()
        hiding = line.work.launch { delay(1500); close() }
    }

    /** Перед встановленням чи перемиканням циферблата */
    suspend fun pause() { held = true; close() }

    fun connected(id: String) {
        if (id != address) gone()
        address = id
        online = true
        refresh()
        wake()
        line.work.launch { if (!checked) verify(id); startLoop() }
    }

    /** Канал забрав Mi Fitness: до повернення нічого не показуємо */
    fun lost() {
        online = false
        sent = null
        open = false
        keeping?.cancel()
    }

    /** Браслет відпущено */
    fun gone() { lost(); installed = null; checked = false }

    private fun now() = android.os.SystemClock.elapsedRealtime()
    private fun wake() { touchedAt = now(); resting = false }

    /** Дотик до телефона: прев'ю світиться ще хвилину, а погашене вмикається знову */
    fun touched() {
        touchedAt = now()
        if (!resting) return
        resting = false
        line.work.launch { delay(500); startLoop() }   // дотик міг закрити циферблат: тоді вмикати нічого
    }

    private suspend fun close() {
        keeping?.cancel()
        sent = null
        turn++
        if (open || loop?.isActive == true) line.quiet { bye(it) }
    }

    /** Закрити застосунок на браслеті; викликати, коли інших дій у сеансі немає */
    suspend fun bye(session: BandSession) {
        val a = installed
        if (open && a != null) { open = false; session.send(Command.appMessage(a, "X")) }
    }

    private fun startLoop() {
        if (loop?.isActive == true || target == null) return
        loop = line.work.launch {
            while (true) {
                val t = target ?: break
                if (t === sent || held || resting || !online || working != null || !enabled) break
                when (send(t)) {
                    PreviewShow.Result.SHOWN -> if (target === t && !held) { sent = t; keepAlive() }
                    PreviewShow.Result.SUPERSEDED -> if (target === t) delay(200)   // перервала дія користувача: вона йде першою
                    // не вийшло — чекаємо наступного вигляду; якщо його вже вибрали, показуємо його
                    else -> if (target === t) break
                }
            }
        }
    }

    /** Готові до передачі картинки: той самий вигляд удруге не стискаємо */
    private val ready = java.util.WeakHashMap<FacePreview, Pair<ByteArray, String>>()

    private suspend fun send(t: FacePreview): PreviewShow.Result? {
        val (jpeg, key) = ready[t] ?: withContext(Dispatchers.Default) { jpeg(t.image) }.also { ready[t] = it }
        return line.quiet { s ->
            if (target !== t || held) return@quiet PreviewShow.Result.SUPERSEDED
            val a = installed ?: BandApps(s).list().mine().also { installed = it }
            if (a == null) {   // видалили на браслеті
                address?.let { if (it !in updating) turn(false, it) }
                return@quiet PreviewShow.Result.NOT_SHOWN
            }
            val mine = turn
            val was = open
            open = false
            val result = PreviewShow(s, a, ++number, busy) { mine == turn }.run(jpeg, key, was)
            open = true   // міг і відкритися: тоді його ще треба закрити
            busy = result == PreviewShow.Result.SUPERSEDED
            if (result == PreviewShow.Result.NOT_SHOWN) installed = null   // могли видалити на браслеті: наступного разу перевіримо
            result
        }
    }

    /** Застосунок на браслеті закривається після 11 с тиші: поки циферблат відкрито, нагадуємо про себе.
     *  За хвилину без дотиків гасимо, щоб не витрачати заряд браслета */
    private fun keepAlive() {
        keeping?.cancel()
        keeping = line.work.launch {
            while (true) {
                delay(3000)
                if (now() - touchedAt >= 60_000) {
                    resting = true
                    line.work.launch { close() }
                    return@launch
                }
                val a = installed
                if (line.quiet { s -> if (open && a != null) { s.send(Command.appMessage(a, "K")); true } else false } != true) { sent = null; return@launch }
            }
        }
    }

    /** Розмір екрана браслета, чорне тло. Ім'я картинки на браслеті — з її вмісту, тож оновлений циферблат передається заново */
    private fun jpeg(image: Bitmap): Pair<ByteArray, String> {
        val b = Bitmap.createBitmap(212, 520, Bitmap.Config.ARGB_8888)
        Canvas(b).apply { drawColor(Color.BLACK); drawBitmap(image, null, Rect(0, 0, 212, 520), Paint(Paint.FILTER_BITMAP_FLAG)) }
        val data = ByteArrayOutputStream().also { b.compress(Bitmap.CompressFormat.JPEG, 45, it) }.toByteArray()
        return data to MessageDigest.getInstance("MD5").digest(data).take(8).joinToString("") { "%02x".format(it) }
    }

    // endregion
}
