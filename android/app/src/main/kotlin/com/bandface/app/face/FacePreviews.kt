// SPDX-License-Identifier: LicenseRef-BandFace
// Прев'ю готового .bin, намальоване з його ресурсів (а не вбудована зменшена картинка), рівно під капсулу у фізичних пікселях.
// Малювання по черзі в одному фоновому потоці: той самий циферблат не малюється двічі. Кеш як в iOS: у пам'яті й на диску.
package com.bandface.app.face

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.util.LruCache
import com.bandface.kit.face.IndexedImage
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File
import java.security.MessageDigest

/** Вигляд циферблата; `animation` — якщо на екрані щось рухається */
class FacePreview(val image: Bitmap, val animation: FaceAnimation?) {
    internal var indexed: IndexedImage? = null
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
    private const val VERSION = "a1"
    private var dir: File? = null

    /** Тека кешу; викликати на старті застосунку */
    fun start(context: Context) {
        if (dir != null) return
        dir = File(context.cacheDir, "FacePreviews")
        CoroutineScope(lane).launch { dir?.apply { mkdirs(); listFiles()?.filter { !it.name.startsWith("$VERSION-") }?.forEach { it.delete() } } }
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
        val id = "$k/$theme/$color/$height"
        memory.get(id)?.let { return@withContext it }
        // «.png» — нерухоме, «.a.png» — є анімація (вона малюється з файла), «.none» — намалювати не вдалося
        val name = "$VERSION-$k-$theme-$color-$height"
        val still = dir?.let { File(it, "$name.png") }
        val moving = dir?.let { File(it, "$name.a.png") }
        val none = dir?.let { File(it, "$name.none") }
        if (none?.exists() == true) return@withContext null
        val saved = sequenceOf(still, moving).filterNotNull().firstOrNull { it.exists() }
        val image = saved?.let { BitmapFactory.decodeFile(it.path, BitmapFactory.Options().apply { inScaled = false }) }
        if (image != null) {
            val animation = if (saved == still) null else project(k, data)?.let { FaceAnimation.of(it, theme, color, image.width, image.height) }
            return@withContext FacePreview(image, animation).also { memory.put(id, it) }
        }
        val made = runCatching { project(k, data)?.let { render(it, height, theme, color) } }.getOrNull()
        if (made == null) { runCatching { none?.createNewFile() }; return@withContext null }
        memory.put(id, made)
        // запис — уже після показу
        CoroutineScope(lane).launch {
            val to = (if (made.animation == null) still else moving) ?: return@launch
            val part = File(to.path + ".part")
            runCatching { part.writeBytes(made.indexed!!.png()); made.indexed = null; part.renameTo(to) }.onFailure { part.delete() }
        }
        made
    }

    /** Порожня тема — null: такому прев'ю не довіряємо */
    fun render(p: FaceProject, height: Int, theme: Int = 0, color: Int = 0): FacePreview? {
        if (p.layouts(theme).isEmpty()) return null
        val image = indexed(p, height, theme, color)
        return FacePreview(bitmap(image), FaceAnimation.of(p, theme, color, image.width, image.height)).also { it.indexed = image }
    }

    /** Екран теми висотою `height` пікселів у 256 кольорах; при 708 (3x) це та сама картинка, що в iOS і в магазині */
    fun indexed(p: FaceProject, height: Int, theme: Int = 0, color: Int = 0): IndexedImage {
        val b = FaceRenderer(p).apply { colorVariant = color }.render(theme, height / FaceRenderer.HEIGHT.toFloat()).first
        val px = IntArray(b.width * b.height)
        b.getPixels(px, 0, b.width, 0, 0, b.width, b.height)
        return IndexedImage.of(px, b.width, b.height)
    }
    private fun bitmap(i: IndexedImage) = Bitmap.createBitmap(i.argb(), i.width, i.height, Bitmap.Config.ARGB_8888)

    /** Інший стиль чи колір: нерухома картинка, лише в пам'яті (як в iOS) */
    suspend fun look(data: ByteArray, height: Int, theme: Int, color: Int): FacePreview? = withContext(lane) {
        val k = key(data)
        val id = "$k/$theme/$color/$height/look"
        memory.get(id) ?: runCatching { project(k, data)?.let { FacePreview(bitmap(indexed(it, height, theme, color)), null) } }.getOrNull()?.also { memory.put(id, it) }
    }

    /** null — вибирати нічого */
    suspend fun looks(data: ByteArray): FaceLooks? = withContext(lane) { project(key(data), data)?.let(::looks) }

    fun looks(p: FaceProject): FaceLooks? {
        val styles = p.styleThemes.filter { p.layouts(it).isNotEmpty() }.map { FaceLooks.Style(p.theme(it)?.string("name") ?: "", it, ColorVariants.colors(p, it)) }
        val colors = ColorVariants.colors(p)
        return if (styles.size > 1 || colors.size > 1) FaceLooks(styles, colors) else null
    }
}
