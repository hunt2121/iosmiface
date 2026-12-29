package com.bandface.app

import android.app.Application
import android.graphics.Bitmap
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.bandface.kit.BandInfo
import com.bandface.kit.BandState
import com.bandface.kit.WatchfaceEntry
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONArray
import org.json.JSONObject

/** Циферблат на браслеті для меню «Встановлені»; `thumb` — ключ мініатюри, `note` — розмір і версія або звідки він */
class BandFace(val id: String, val name: String, val note: String, val active: Boolean, val canDelete: Boolean, val thumb: String?)

/** Що зараз на браслеті: циферблати (з магазину й інші), який на екрані, батарея. Останній список зберігається й видно одразу після запуску */
class BandFaces(private val app: Application, private val scope: CoroutineScope, private val line: BandLine) {
    private val prefs = app.getSharedPreferences("bandfaces", 0)
    val thumbs = FaceThumbs(app, scope)
    var store by mutableStateOf(emptyList<BandFace>()); private set
    var others by mutableStateOf(emptyList<BandFace>()); private set
    var info by mutableStateOf(BandInfo()); private set
    /** Список цього браслета прочитано за цього підключення */
    var read by mutableStateOf(false); private set
    var ids by mutableStateOf(emptySet<String>()); private set

    private var address: String? = null
    private var band: Int? = null
    private var list = emptyList<WatchfaceEntry>()
    private var active: String? = null
    /** Який циферблат активний за словами самого браслета: до нього повертаємось, якщо перемкнути не вийшло */
    private var confirmed: String? = null
    private var catalog: StoreCatalog? = null
    private var fetched: Job? = null
    private var syncing: Job? = null
    private var pictures: Job? = null
    /** Росте з кожною дією користувача: прочитаний до неї список уже застарів */
    private var turn = 0
    /** Встановлені з файла в BandFace: решта незнайомих — з Mi Fitness */
    private val own = prefs.getStringSet("own", null).orEmpty().toMutableSet()

    /** Останній браслет: його список і каталог — зі збереженого, свіжий каталог — у фоні */
    fun start(address: String?, name: String?) { if (address != null) use(address, name); refreshCatalog() }

    private fun use(address: String, name: String?) {
        if (address == this.address) return
        this.address = address
        band = Regex("Band\\s*(\\d+)").find(name ?: "")?.groupValues?.get(1)?.toInt()
        catalog = null
        fetched?.cancel(); fetched = null
        apply(runCatching { JSONArray(prefs.getString("list $address", null) ?: "[]").let { a -> List(a.length()) { i ->
            a.getJSONObject(i).run { WatchfaceEntry(getString("id"), getBoolean("on"), true, optString("name").ifEmpty { null }) }
        } } }.getOrDefault(emptyList()), save = false)
    }

    fun connected(address: String, name: String?) {
        val same = address == this.address
        use(address, name)
        if (!same) refreshCatalog()
        sync()
    }

    /** Зв'язок повернувся: читаємо лише те, чого не встигли */
    fun restored() { if (!read) sync() }
    fun gone() { read = false; info = BandInfo() }

    fun refresh() { refreshCatalog(); sync() }

    private fun refreshCatalog() {
        if (fetched?.isActive == true) return
        val model = band
        fetched = scope.launch {
            if (catalog == null) withContext(Dispatchers.IO) { StoreCatalog.cached(app, model) }?.let { catalog = it; rebuild() }
            withContext(Dispatchers.IO) { StoreCatalog.fetch(app, model) }?.let { catalog = it; rebuild() }
        }
    }

    /** Циферблати, далі батарея: окремими запитами, щоб дія користувача не чекала на обидва */
    fun sync() {
        if (syncing?.isActive == true) return
        syncing = line.work.launch {
            val before = turn
            val now = line.quiet { BandState(it).faces() } ?: return@launch
            if (before == turn) apply(now)
            line.quiet { BandState(it).battery() }?.let { info = it }
        }
    }

    /** Повертає текст помилки або null */
    suspend fun select(id: String): String? {
        val mine = ++turn
        mark(id)   // позначка переходить одразу; браслет не перемкнувся — повертаємо
        return try {
            // кілька натискань поспіль: браслет отримує лише останнє
            val now = line.act { if (mine == turn) BandState(it).activate(id) else null }
            if (mine != turn) return null
            if (now == null) { confirmed = id; save(); null }
            else { apply(now); if (active == id) null else app.getString(R.string.not_selected) }
        } catch (e: CancellationException) { throw e }
        catch (e: Exception) {
            if (mine != turn) return null
            mark(confirmed)
            line.describe(e).also { line.addLog("$it [$e]") }
        }
    }

    suspend fun delete(id: String): String? {
        turn++
        return try {
            val now = line.act { BandState(it).delete(id) }
            apply(now)
            if (now.any { it.id == id }) app.getString(R.string.not_deleted) else null
        } catch (e: CancellationException) { throw e }
        catch (e: Exception) { line.describe(e).also { line.addLog("$it [$e]") } }
    }

    /** Циферблат щойно встановлено: браслет сам його вмикає. Мініатюру беремо з файла — іншої нагоди не буде */
    suspend fun installed(id: String, name: String?, picture: Bitmap?) {
        turn++
        if (own.add(id)) prefs.edit().putStringSet("own", own.toSet()).apply()
        if (picture != null) thumbs.store(id, picture)
        if (list.none { it.id == id }) list = list + WatchfaceEntry(id, true, true, name)
        confirmed = id
        mark(id)
        save()
        delay(1000)   // браслету на перемикання
        sync()
    }

    private fun mark(id: String?) {
        active = id
        list = list.map { WatchfaceEntry(it.id, it.id == id, it.canDelete, it.name) }
        rebuild()
    }

    private fun apply(now: List<WatchfaceEntry>, save: Boolean = true) {
        list = now
        // Стандартний браслет інколи не повертає в списку, зокрема коли активний саме він
        active = now.firstOrNull { it.isActive }?.id ?: STANDARD.takeIf { now.isNotEmpty() && now.none { it.id == STANDARD } }
        confirmed = active
        rebuild()
        if (save) { read = true; save() }
    }

    private fun save() {
        val a = JSONArray()
        for (f in list) a.put(JSONObject().put("id", f.id).put("on", f.isActive).put("name", f.name ?: ""))
        prefs.edit().putString("list $address", a.toString()).apply()
    }

    private fun rebuild() {
        ids = list.mapTo(HashSet()) { it.id }
        val locales = app.resources.configuration.locales
        val found = catalog?.onBand(ids, List(locales.size()) { locales[it] }).orEmpty()
        store = found.map { BandFace(it.id, it.name, app.getString(R.string.store_info, (it.size + 500) / 1000, it.version), it.id == active, true, it.pictureKey) }
        val known = catalog?.ids.orEmpty()
        fun standard() = BandFace(STANDARD, app.getString(R.string.face_standard), app.getString(R.string.face_builtin), active == STANDARD, false, null)
        val rest = list.filter { it.id !in known }.map { f ->
            if (f.id == STANDARD) standard()
            else BandFace(f.id, f.name?.ifEmpty { null } ?: app.getString(R.string.face_label, f.id), if (f.id in own) "BandFace" else "Mi Fitness", f.id == active, true, f.id)
        }
        others = if (list.isEmpty() || STANDARD in ids) rest else listOf(standard()) + rest
        if (pictures?.isActive != true) pictures = scope.launch { for (f in found) if (f.pictureKey != null) thumbs.storeFrom(f.pictureKey, f.picture!!) }
        if (read) thumbs.prune(ids + found.mapNotNull { it.pictureKey })
    }

    companion object {
        /** Вбудований циферблат: є на браслеті завжди, назви не має, видалити не можна */
        const val STANDARD = "120917353510"
    }
}
