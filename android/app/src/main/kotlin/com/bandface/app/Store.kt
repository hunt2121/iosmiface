package com.bandface.app

import android.app.Application
import android.graphics.BitmapFactory
import android.util.LruCache
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.bandface.app.face.FaceAnimation
import com.bandface.app.face.FacePreview
import com.bandface.kit.face.GifReader
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Deferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.async
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

enum class StoreSort { DATE, VIEWS, DOWNLOADS }

/** Магазин, як в iOS: спершу збережений каталог, потім свіжий; для кожного браслета — лише його циферблати */
class Store(private val app: Application, private val scope: CoroutineScope) {
    private val server = StoreServer(app)
    val pictures = StorePictures(server, scope)

    var faces by mutableStateOf(emptyList<StoreFace>()); private set
    var categories by mutableStateOf(emptyList<Pair<String, String>>()); private set
    var stats by mutableStateOf(emptyMap<String, StoreStats>()); private set
    /** Перше читання ще триває: порожній список нічого не означає */
    var loading by mutableStateOf(true); private set
    /** Росте з кожним оновленням: картинки, яких не вдалося завантажити, пробуємо знову */
    var round by mutableStateOf(0); private set

    // Вибране на екрані; живе, доки працює застосунок
    var filter by mutableStateOf("all")
    var sort by mutableStateOf(StoreSort.DATE)
    var reversed by mutableStateOf(false)
    /** Відкрита сторінка циферблата */
    var page by mutableStateOf<String?>(null)
    /** Вигляд, вибраний на цій сторінці, — його видно й на браслеті */
    var look by mutableStateOf<FacePreview?>(null)

    /** Каталог саме цієї моделі, а не попередньої */
    var current = false; private set
    var catalog: StoreCatalog? = null; private set
    var phone = PhoneLanguages(app); private set
    /** Каталог змінився: оновити меню «Встановлені» */
    var onChange: () -> Unit = {}
    private val chosen = mutableStateMapOf<String, String>()
    private var band: Int? = null
    private var job: Job? = null
    private var building: Job? = null

    init { scope.launch { val saved = withContext(Dispatchers.IO) { server.cachedStats() }; if (stats.isEmpty()) stats = saved } }

    /** Модель браслета; null — ще невідома. Немає збереженого каталогу цієї моделі — поки старий, відфільтрований за моделлю */
    fun use(model: Int?) {
        if (job != null && model == band) return
        band = model
        current = false
        job?.cancel()
        job = scope.launch {
            withContext(Dispatchers.IO) { server.cachedCatalog(model) }?.let { catalog = it; current = true }
            rebuild()
            fetch(model)
            loading = false
        }
    }

    fun refreshCatalog() { if (job?.isActive != true) job = scope.launch { fetch(band) } }
    /** Потягнули список донизу */
    suspend fun refresh() { refreshCatalog(); job?.join(); loadStats() }

    private suspend fun fetch(model: Int?) {
        withContext(Dispatchers.IO) { server.catalog(model) }?.let { catalog = it; current = true; rebuild() }
        building?.join()
        pictures.prepare(faces)
        round++
    }

    /** Мову телефона могли змінити, поки застосунок був згорнутий */
    fun checkLanguage() { val now = PhoneLanguages(app); if (now != phone) { phone = now; rebuild() } }

    private fun rebuild() {
        val c = catalog ?: return
        onChange()
        building?.cancel()
        building = scope.launch {
            val picked = chosen.toMap(); val p = phone; val model = band
            val (list, kinds) = withContext(Dispatchers.Default) { c.faces(model, picked, p) to c.categories(p) }
            faces = list; categories = kinds
            if (list.isNotEmpty()) loading = false
        }
    }

    /** Інша мова на сторінці циферблата */
    fun choose(key: String, variant: String) { chosen[key] = variant; rebuild() }

    /** Сторінка циферблата; кожне відкриття — перегляд */
    fun open(key: String) { page = key; look = null; scope.launch { viewed(key) } }
    /** Сторінка саме тієї версії, що на браслеті */
    fun openInstalled(key: String, id: String) {
        catalog?.onBand(setOf(id), phone)?.firstOrNull()?.let { choose(key, it.variant.key) }
        open(key)
    }

    suspend fun loadStats() { withContext(Dispatchers.IO) { server.stats() }?.let { stats = it } }
    private suspend fun viewed(key: String) { withContext(Dispatchers.IO) { server.sendView(key) }; loadStats() }
    suspend fun download(face: StoreFace) = withContext(Dispatchers.IO) { server.download(face.variant) }

    fun shown(): List<StoreFace> {
        val list = faces.filter { when (filter) { "all" -> true; "paid" -> it.price != null; "free" -> it.price == null; else -> filter in it.kindKeys } }.sortedByDescending { it.added }
        // при рівних числах новіші лишаються вище
        val sorted = when (sort) {
            StoreSort.DATE -> list
            StoreSort.VIEWS -> list.sortedByDescending { stats[it.key]?.views ?: 0 }
            StoreSort.DOWNLOADS -> list.sortedByDescending { stats[it.key]?.downloads ?: 0 }
        }
        return if (reversed) sorted.reversed() else sorted
    }
}

/** Прев'ю магазину. Усі файли — на диску; у пам'яті — ті, що показували останніми. Той самий об'єкт для картки, сторінки й браслета */
class StorePictures(private val server: StoreServer, private val scope: CoroutineScope) {
    private val network = Dispatchers.IO.limitedParallelism(6)
    private val memory = object : LruCache<String, FacePreview>((Runtime.getRuntime().maxMemory() / 1024 / 4).coerceAtMost(64 * 1024).toInt()) {
        override fun sizeOf(key: String, value: FacePreview) = value.image.allocationByteCount / 1024
    }

    fun ready(path: String?): FacePreview? = path?.let { memory.get(it) }

    /** Те саме прев'ю, потрібне картці й сторінці водночас, завантажується один раз */
    private val loading = HashMap<String, Deferred<FacePreview?>>()

    /** `anim` — анімація цього вигляду: з'являється в готовому прев'ю, щойно прочитається */
    suspend fun load(path: String, anim: String?): FacePreview? {
        val p = memory.get(path) ?: loading.getOrPut(path) {
            scope.async {
                try {
                    withContext(network) { server.file(path)?.let { BitmapFactory.decodeByteArray(it, 0, it.size) } }?.let { image -> FacePreview(image).also { memory.put(path, it) } }
                } finally { loading.remove(path) }
            }
        }.await() ?: return null
        move(p, anim)
        return p
    }

    private val moving = HashSet<FacePreview>()
    private fun move(p: FacePreview, anim: String?) {
        if (anim == null || p.animation != null || !moving.add(p)) return
        scope.launch {
            withContext(network) { server.file(anim)?.takeIf { runCatching { GifReader(it) }.isSuccess } }?.let { p.animation = FaceAnimation(it) }
            moving.remove(p)
        }
    }

    /** Список: перші картки — одразу в пам'ять, решта — на диск; усе одночасно, по шість файлів */
    suspend fun prepare(faces: List<StoreFace>) = coroutineScope {
        val (near, far) = faces.sortedByDescending { it.added }.withIndex().partition { it.index < 24 }
        for (f in near) launch { f.value.main?.let { load(it, f.value.styles.firstOrNull()?.anim) } }
        for (path in far.flatMap { listOfNotNull(it.value.main, it.value.styles.firstOrNull()?.anim) }) launch(network) { if (!server.has(path)) server.file(path) }
    }

    /** Сторінка циферблата: усі стилі й кольори, екран і «завжди на екрані» */
    suspend fun prepare(face: StoreFace) = coroutineScope {
        for (s in face.styles) s.looks.forEachIndexed { color, look ->
            launch { load(look.main, s.anim.takeIf { color == 0 }) }
            look.aod?.let { launch { load(it, null) } }
        }
    }
}
