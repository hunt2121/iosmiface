// SPDX-License-Identifier: LicenseRef-BandFace
// Циферблат для малювання: дерево manifest.xml, файли й спільні для всіх рендерів картинки.
// Той самий клас працюватиме з проєктами редактора (файли PNG замість картинок із .bin).
package com.bandface.app.face

import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.util.LruCache
import com.bandface.kit.face.FaceEntry
import com.bandface.kit.face.FaceUnpacker
import com.bandface.kit.face.PackedImage
import com.bandface.kit.face.Pixels
import com.bandface.kit.face.Sheet
import com.bandface.kit.face.XNode
import java.nio.IntBuffer
import java.util.concurrent.ConcurrentHashMap

/** Значення для перегляду: свої для джерел, час і дата — свої або справжні */
data class DemoValues(
    val values: Map<String, Int> = emptyMap(),
    /** "HH:mm"; null — типовий 09:55 */
    val time: String? = null,
    /** "yyyy-MM-dd"; null — типова 30.05.2026 */
    val date: String? = null,
    val realTime: Boolean = false,
    val realDate: Boolean = false,
) {
    val hm: Pair<Int, Int>? get() = time?.split(":")?.mapNotNull { it.toIntOrNull() }?.takeIf { it.size == 2 }?.let { it[0] to it[1] }
    /** День, місяць, рік */
    val dmy: Triple<Int, Int, Int>? get() = date?.split("-")?.mapNotNull { it.toIntOrNull() }?.takeIf { it.size == 3 }?.let { Triple(it[2], it[1], it[0]) }
}

/** Картинка циферблата: розмір відомий одразу, пікселі розпаковуються під час малювання */
class Picture internal constructor(val key: String, val width: Int, val height: Int, private val tint: Int?, private val load: (IntArray, PackedImage.Buffer) -> Unit) {
    /** ARGB, кольори помножені на прозорість */
    internal fun read(to: Pixels, buffer: PackedImage.Buffer) {
        val into = to.argb
        load(into, buffer)
        val count = width * height
        if (tint != null) {
            val r = (tint shr 16) and 0xFF; val g = (tint shr 8) and 0xFF; val b = tint and 0xFF
            for (i in 0 until count) {
                val c = into[i]
                into[i] = (c and 0xFF000000.toInt()) or ((((c shr 16) and 0xFF) * r + 127) / 255 shl 16) or ((((c shr 8) and 0xFF) * g + 127) / 255 shl 8) or (((c and 0xFF) * b + 127) / 255)
            }
        }
        Sheet.premultiply(into, count)
        to.ready()
    }

    internal companion object {
        /** Порядок байтів у пам'яті Bitmap */
        val RED_FIRST: Boolean = IntBuffer.allocate(1).let { b ->
            Bitmap.createBitmap(1, 1, Bitmap.Config.ARGB_8888).apply { eraseColor(0xFFFF0000.toInt()) }.copyPixelsToBuffer(b)
            b.get(0) and 0xFF == 0xFF
        }
    }
}

class FaceProject(val root: XNode, private val files: MutableMap<String, FaceEntry>) {
    var demo = DemoValues()

    init { normalizeNumberAlign() }

    // MARK: Маніфест

    val resources: XNode get() = root.first("Resources") ?: XNode("Resources").also { root.kids.add(0, it) }
    val themes: List<XNode> get() = root.all("Theme")
    fun theme(i: Int): XNode? = themes.getOrNull(i)
    fun layouts(theme: Int): List<XNode> = theme(theme)?.all("Layout") ?: emptyList()

    fun resource(name: String): XNode? {
        val kids = resources.kids
        for (i in kids.indices) { val r = kids[i]; if (!r.isComment && r.string("name") == name) return r }
        return null
    }
    /** Ресурс за посиланням «@ім'я» */
    fun resourceRef(ref: String?): XNode? = if (ref == null || ref.length < 2) null else resource(ref.substring(1))

    // MARK: Стилі (стиль — тема, одразу за якою може йти її «Завжди на екрані»)

    /** Старі файли без типів тем: дві теми — основна й AOD */
    private val legacyAod: Boolean get() = themes.let { t -> t.size == 2 && t.none { it.has("type") } }
    fun isAod(i: Int): Boolean { val t = theme(i) ?: return false; return i > 0 && (t.string("type") == "AOD" || (legacyAod && i == 1)) }
    val styleThemes: List<Int> get() = themes.indices.filter { !isAod(it) }
    fun aodTheme(style: Int): Int? = (style + 1).takeIf { isAod(it) }

    // MARK: Файли й картинки

    fun file(path: String): FaceEntry? = files[FaceUnpacker.normalizedPath(path)]
    /** Файли як є (код і картинки циферблата на Lua) */
    val blobs: Map<String, ByteArray> get() = files.mapNotNull { (k, f) -> (f as? FaceEntry.Bytes)?.let { k to it.data } }.toMap()
    fun bitmap(path: String): Bitmap? = (file(path) as? FaceEntry.Bytes)?.data?.let { BitmapFactory.decodeByteArray(it, 0, it.size, BitmapFactory.Options().apply { inScaled = false }) }
    fun setFile(path: String, data: ByteArray) { val k = FaceUnpacker.normalizedPath(path); files[k] = FaceEntry.Bytes(data); forget(k) }
    fun removeFile(path: String) { val k = FaceUnpacker.normalizedPath(path); files.remove(k); forget(k) }

    private val pictures = ConcurrentHashMap<String, Picture>()
    private val decoded = object : LruCache<String, Pixels>(CACHE_BYTES) {
        override fun sizeOf(key: String, value: Pixels) = value.argb.size * 4
    }
    private fun forget(path: String) {
        pictures.keys.removeAll { it == path || it.startsWith("$path#") }
        decoded.snapshot().keys.filter { it == path || it.startsWith("$path#") }.forEach { decoded.remove(it) }
    }

    /** `tint` — колір 0xRRGGBB, на який множиться картинка (біла стає кольоровою, прозорість зберігається) */
    fun picture(src: String?, tint: Int? = null): Picture? {
        if (src == null) return null
        val path = FaceUnpacker.normalizedPath(src)
        val key = if (tint == null) path else "$path#%06X".format(tint)
        pictures[key]?.let { return it }
        val made = when (val f = files[path]) {
            null -> return null
            is FaceEntry.Packed -> f.image.let { i -> if (i.width < 1 || i.height < 1) return null else Picture(key, i.width, i.height, tint) { into, buffer -> i.argb(into, buffer) } }
            is FaceEntry.Bytes -> {
                val size = BitmapFactory.Options().apply { inJustDecodeBounds = true }
                BitmapFactory.decodeByteArray(f.data, 0, f.data.size, size)
                if (size.outWidth < 1 || size.outHeight < 1) return null
                Picture(key, size.outWidth, size.outHeight, tint) { into, _ ->
                    BitmapFactory.decodeByteArray(f.data, 0, f.data.size, BitmapFactory.Options().apply { inScaled = false; inPremultiplied = false })
                        ?.let { b -> b.getPixels(into, 0, b.width, 0, 0, b.width, b.height); b.recycle() } ?: into.fill(0)
                }
            }
        }
        pictures[key] = made
        return made
    }

    /** Пікселі картинки, готові до малювання; спільні для всіх рендерів, не змінювати */
    fun pixels(p: Picture): Pixels = decoded.get(p.key) ?: Pixels(p.width, p.height).also { p.read(it, PackedImage.Buffer()); decoded.put(p.key, it) }

    /** У віджеті з розкладкою (рядок чи колонка) число завжди вирівняне «ліворуч», як вимагає браслет */
    private fun normalizeNumberAlign() {
        for (w in resources.all("Widget")) {
            val dir = w.string("flex_direction")
            if (dir != "row" && dir != "column") continue
            for (it in w.all("Item")) {
                val r = resourceRef(it.string("ref")) ?: continue
                if (r.tag == "DataItemImageNumber" && r.string("align") != "left") r.set("align", "left")
            }
            val ai = w.string("align_items")
            if (dir == "column" && ai != null && w.string("align_content") != ai) w.set("align_content", ai)
        }
    }

    companion object {
        /** Пам'ять на розпаковані картинки; давно не потрібні звільняються й за потреби розпаковуються знову */
        const val CACHE_BYTES = 32 shl 20

        fun unpack(bin: ByteArray): FaceProject = FaceUnpacker.unpack(bin).let { FaceProject(it.root, it.files) }
    }
}
