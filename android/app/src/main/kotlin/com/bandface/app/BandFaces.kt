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
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import org.json.JSONArray
import org.json.JSONObject

/** Циферблат на браслеті для меню «Встановлені»; `thumb` — ключ мініатюри, `note` — розмір і версія або звідки він; `page` — його сторінка в магазині */
class BandFace(val id: String, val name: String, val note: String, val active: Boolean, val canDelete: Boolean, val thumb: String?, val page: String? = null)

/** Що зараз на браслеті: циферблати (з магазину й інші), який на екрані, батарея. Останній список зберігається й видно одразу після запуску */
class BandFaces(private val app: Application, private val scope: CoroutineScope, private val line: BandLine, private val shop: Store) {
    private val prefs = app.getSharedPreferences("bandfaces", 0)
    val thumbs = FaceThumbs(app, scope)
    var store by mutableStateOf(emptyList<BandFace>()); private set
    var others by mutableStateOf(emptyList<BandFace>()); private set
    var info by mutableStateOf(BandInfo()); private set
    /** Список цього браслета прочитано за цього підключення */
    var read by mutableStateOf(false); private set
    var ids by mutableStateOf(emptySet<String>()); private set
    /** Циферблат на екрані браслета */
    var active by mutableStateOf<String?>(null); private set
    /** Циферблати магазину на браслеті: ID і версія. Встановлений не звідси вважаємо поточною версією */
    var installed by mutableStateOf(emptyMap<String, String>()); private set

    private var address: String? = null
    private var list = emptyList<WatchfaceEntry>()
    /** Який циферблат активний за словами самого браслета: до нього повертаємось, якщо перемкнути не вийшло */
    private var confirmed: String? = null
    private var syncing: Job? = null
    private var pictures: Job? = null
    /** Росте з кожною дією користувача: прочитаний до неї список уже застарів */
    private var turn = 0
    /** Встановлені з файла в BandFace: решта незнайомих — з Mi Fitness */
    private val own = prefs.getStringSet("own", null).orEmpty().toMutableSet()

    /** Останній браслет: його список і каталог — зі збереженого, свіжий каталог — у фоні */
    fun start(address: String?, name: String?) { shop.onChange = ::rebuild; if (address != null) use(address, name) else shop.use(null) }

    private fun use(address: String, name: String?) {
        if (address == this.address) return
        this.address = address
        installed = runCatching { JSONObject(prefs.getString("versions $address", null) ?: "{}").let { o -> o.keys().asSequence().associateWith { o.getString(it) } } }.getOrDefault(emptyMap())
        apply(runCatching { JSONArray(prefs.getString("list $address", null) ?: "[]").let { a -> List(a.length()) { i ->
            a.getJSONObject(i).run { WatchfaceEntry(getString("id"), getBoolean("on"), true, optString("name").ifEmpty { null }) }
        } } }.getOrDefault(emptyList()), save = false)
        shop.use(bandModel(name))
    }

    fun connected(address: String, name: String?) {
        use(address, name)
        sync()
    }

    /** Зв'язок повернувся: читаємо лише те, чого не встигли */
    fun restored() { if (!read) sync() }
    fun gone() { read = false; info = BandInfo() }

    fun refresh() { shop.refreshCatalog(); sync(true) }

    /** Список застосунків читається слідом; true — «Оновити» */
    var apps: (suspend (Boolean) -> Unit)? = null

    /** Циферблати, далі батарея: окремими запитами, щоб дія користувача не чекала на обидва */
    fun sync(again: Boolean = false) {
        if (syncing?.isActive == true) return
        syncing = line.work.launch {
            val before = turn
            val now = line.quiet { BandState(it).faces() } ?: return@launch
            if (before == turn) apply(now)
            line.quiet { BandState(it).battery() }?.let { info = it }
            apps?.invoke(again)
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

    /** Циферблат щойно встановлено: браслет сам його вмикає. Мініатюру з файла беремо зараз — іншої нагоди не буде; `version` — він з магазину */
    suspend fun installed(id: String, name: String?, picture: Bitmap?, version: String?) {
        turn++
        if (version != null) keep(installed + (id to version))
        else if (own.add(id)) prefs.edit().putStringSet("own", own.toSet()).apply()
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

    private fun keep(now: Map<String, String>) {
        if (now == installed) return
        installed = now
        prefs.edit().putString("versions $address", JSONObject(now).toString()).apply()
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
        val catalog = shop.catalog
        val found = catalog?.onBand(ids, shop.phone).orEmpty()
        val known = catalog?.versions.orEmpty()
        if (read && catalog != null && shop.current) keep(ids.filter { it in known }.associateWith { installed[it] ?: known.getValue(it) })
        fun key(f: StoreFace) = f.main?.substringAfterLast('/')?.substringBefore('.')
        store = found.map { BandFace(it.id, it.name, "${size(app, it.variant.size)} · v${it.version}", it.id == active, true, key(it), it.key) }
        fun standard() = BandFace(STANDARD, app.getString(R.string.face_standard), app.getString(R.string.face_builtin), active == STANDARD, false, null)
        val rest = list.filter { it.id !in known }.map { f ->
            if (f.id == STANDARD) standard()
            else BandFace(f.id, f.name?.ifEmpty { null } ?: app.getString(R.string.face_label, f.id), if (f.id in own) "BandFace" else "Mi Fitness", f.id == active, true, f.id)
        }
        others = if (list.isEmpty() || STANDARD in ids) rest else listOf(standard()) + rest
        if (pictures?.isActive != true) pictures = scope.launch { for (f in found) key(f)?.let { thumbs.storeFrom(it, f.main!!, shop.pictures) } }
        if (read) thumbs.prune(ids + found.mapNotNull(::key))
    }

    companion object {
        /** Вбудований циферблат: є на браслеті завжди, назви не має, видалити не можна */
        const val STANDARD = "120917353510"

        /** «Xiaomi Smart Band 10 E3B4» → 10 */
        fun bandModel(name: String?): Int? = Regex("Band\\s*(\\d+)").find(name ?: "")?.groupValues?.get(1)?.toInt()

        /** «323 КБ», «1,2 МБ» */
        fun size(ctx: android.content.Context, bytes: Int): String =
            if (bytes < 999_500) ctx.getString(R.string.size_kb, (bytes + 500) / 1000) else ctx.getString(R.string.size_mb, bytes / 1e6)
    }
}
