// SPDX-License-Identifier: LicenseRef-BandFace
// Прев'ю готового .bin, намальоване з його ресурсів (а не вбудована зменшена картинка), рівно під капсулу у фізичних пікселях.
// Малювання по черзі в одному фоновому потоці: той самий циферблат не малюється двічі. Кеш як в iOS: у пам'яті й на диску.
package com.bandface.app.face

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.util.LruCache
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.bandface.app.R
import com.bandface.kit.face.GifReader
import com.bandface.kit.face.IndexedImage
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File
import java.security.MessageDigest

/** Вигляд циферблата; `animation` — якщо на екрані щось рухається */
class FacePreview(val image: Bitmap) {
    /** З'являється, щойно намальовано кадри; до того видно `image` */
    var animation by mutableStateOf<FaceAnimation?>(null)
        internal set

    /** Чи доходить малюнок до самої рамки капсули. Якщо між ним і краєм є чорний проміжок (дуга внизу BigWatch), він справжній */
    val reachesEdge: Boolean by lazy(LazyThreadSafetyMode.NONE) {
        val r = image.width / 2f
        fun light(cy: Float, side: Int, depth: Float, angle: Double): Int {
            val x = (r + (r - depth) * kotlin.math.cos(angle)).toInt().coerceIn(0, image.width - 1)
            val y = (cy + side * (r - depth) * kotlin.math.sin(angle)).toInt().coerceIn(0, image.height - 1)
            val p = image.getPixel(x, y)
            return maxOf(p shr 16 and 255, p shr 8 and 255, p and 255)
        }
        var lit = 0
        var gap = 0
        for (k in 0 until 60) for (side in intArrayOf(-1, 1)) {
            val angle = Math.PI * (k + 0.5) / 60
            val cy = if (side < 0) r else image.height - r
            val deep = light(cy, side, 6f, angle)
            if (deep > 40) { lit++; if (light(cy, side, 2f, angle) < deep * 0.6f) gap++ }
        }
        lit > 0 && gap * 2 < lit
    }
}

/** Що можна вибрати у файлі: стилі (назва й номер теми) і кольори; перший колір — основний */
class FaceLooks(val styles: List<Style>, val colors: List<String>) {
    /** `colors` — кольори саме цього стилю */
    class Style(val name: String, val theme: Int, val colors: List<String>)
}

object FacePreviews {
    private val lane = Dispatchers.Default.limitedParallelism(1)
    private val memory = LruCache<String, FacePreview>(40)
    /** Змінюється разом із рендером: файли інших версій видаляються */
    private const val VERSION = "a3"
    private var dir: File? = null
    /** Мова застосунку: нею показують дні циферблати на Lua */
    var language = "en"; private set

    /** Тека кешу; викликати на старті застосунку */
    fun start(context: Context) {
        language = context.getString(R.string.preview_language)
        if (dir != null) return
        dir = File(context.cacheDir, "FacePreviews")
        CoroutineScope(lane).launch { dir?.apply { mkdirs(); listFiles()?.filter { !it.name.startsWith("$VERSION-$language-") }?.forEach { it.delete() } } }
    }

    private var opened: Pair<String, FaceProject>? = null

    private fun key(data: ByteArray) = MessageDigest.getInstance("SHA-256").digest(data).joinToString("", limit = 12, truncated = "") { "%02x".format(it) }

    private fun project(key: String, data: ByteArray): FaceProject? {
        opened?.let { if (it.first == key) return it.second }
        return runCatching { FaceProject.unpack(data) }.getOrNull()?.also { opened = key to it }
    }

    /** Основний екран або вибраний стиль (номер теми) і колір (номер у `FaceLooks.colors`); null — не вдалося намалювати */
    suspend fun get(data: ByteArray, height: Int, theme: Int = 0, color: Int = 0): FacePreview? = withContext(lane) {
        val k = key(data)
        val id = "$language/$k/$theme/$color/$height"
        memory.get(id)?.let { return@withContext it }
        // «.png» — нерухоме, «.a.png» — є анімація, вона поруч у «.gif», «.none» — намалювати не вдалося
        val name = "$VERSION-$language-$k-$theme-$color-$height"
        fun file(part: String) = dir?.let { File(it, "$name.$part") }
        if (file("none")?.exists() == true) return@withContext null
        val still = file("png")?.let(::read)
        val image = still ?: file("a.png")?.let(::read)
        if (image != null) {
            val p = FacePreview(image)
            if (still == null) {
                val saved = runCatching { file("gif")?.readBytes()?.also { GifReader(it) } }.getOrNull()
                if (saved != null) p.animation = FaceAnimation(saved) else project(k, data)?.let { animate(p, it, height, theme, color, file("gif")) }
            }
            memory.put(id, p)
            return@withContext p
        }
        val project = project(k, data)
        val made = runCatching { project?.takeIf { it.layouts(theme).isNotEmpty() }?.let { drawn(it, height, theme, color) } }.getOrNull()
        if (project == null || made == null) { runCatching { file("none")?.createNewFile() }; return@withContext null }
        val p = FacePreview(made.second)
        memory.put(id, p)
        val moving = animates(project, theme)
        // запис і кадри анімації — уже після показу
        CoroutineScope(Dispatchers.Default).launch { write(file(if (moving) "a.png" else "png"), made.first.png()) }
        if (moving) animate(p, project, height, theme, color, file("gif"))
        p
    }

    private fun read(f: File): Bitmap? = if (f.exists()) BitmapFactory.decodeFile(f.path, BitmapFactory.Options().apply { inScaled = false }) else null
    private fun write(to: File?, data: ByteArray) {
        if (to == null) return
        val part = File(to.path + ".part")
        runCatching { part.writeBytes(data); part.renameTo(to) }.onFailure { part.delete() }
    }
    private fun animates(p: FaceProject, theme: Int) = p.layouts(theme).any { p.resourceRef(it.string("ref"))?.let { r -> r.tag == "Sprite" && (p.resourceRef(r.string("ref"))?.all("Image")?.size ?: 0) > 1 } == true }
    private fun animate(to: FacePreview, p: FaceProject, height: Int, theme: Int, color: Int, file: File?) {
        CoroutineScope(Dispatchers.Default).launch {
            val gif = runCatching { FaceAnimation.file(p, height, theme, color) }.getOrNull() ?: return@launch
            to.animation = FaceAnimation(gif)
            write(file, gif)
        }
    }

    /** Екран теми висотою `height` пікселів у 256 кольорах; при 708 (3x) це та сама картинка, що в iOS і в магазині */
    fun indexed(p: FaceProject, height: Int, theme: Int = 0, color: Int = 0): IndexedImage = sheet(p, height, theme, color).let { IndexedImage.of(it.pixels, it.width, it.height) }
    private fun sheet(p: FaceProject, height: Int, theme: Int, color: Int) = FaceRenderer(p).apply { colorVariant = color }.render(theme, height / FaceRenderer.HEIGHT.toDouble()).first
    /** Картинка для файлу й для екрана */
    private fun drawn(p: FaceProject, height: Int, theme: Int, color: Int): Pair<IndexedImage, Bitmap> {
        val s = sheet(p, height, theme, color)
        val i = IndexedImage.of(s.pixels, s.width, s.height)
        return i to Bitmap.createBitmap(i.argb(s.pixels), s.width, s.height, Bitmap.Config.ARGB_8888)
    }

    /** Інший стиль чи колір: нерухома картинка, лише в пам'яті (як в iOS) */
    suspend fun look(data: ByteArray, height: Int, theme: Int, color: Int): FacePreview? = withContext(lane) {
        val k = key(data)
        val id = "$language/$k/$theme/$color/$height/look"
        memory.get(id) ?: runCatching { project(k, data)?.let { FacePreview(drawn(it, height, theme, color).second) } }.getOrNull()?.also { memory.put(id, it) }
    }

    /** null — вибирати нічого */
    suspend fun looks(data: ByteArray): FaceLooks? = withContext(lane) { project(key(data), data)?.let(::looks) }

    fun looks(p: FaceProject): FaceLooks? {
        val styles = p.styleThemes.filter { p.layouts(it).isNotEmpty() }.map { FaceLooks.Style(p.theme(it)?.string("name") ?: "", it, ColorVariants.colors(p, it)) }
        val colors = ColorVariants.colors(p)
        return if (styles.size > 1 || colors.size > 1) FaceLooks(styles, colors) else null
    }
}
