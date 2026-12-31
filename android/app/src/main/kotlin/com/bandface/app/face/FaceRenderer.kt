// SPDX-License-Identifier: LicenseRef-BandFace
// Малює тему циферблата так, як її покаже браслет (порт iOS FaceRenderer.swift), і повертає рамки шарів.
// Один рендер — один потік; картинки між рендерами одного проєкту спільні.
package com.bandface.app.face

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Matrix
import android.graphics.Paint
import android.graphics.RectF
import android.graphics.Typeface
import android.os.Build
import android.text.Layout
import android.text.StaticLayout
import android.text.TextPaint
import com.bandface.kit.face.FaceUnpacker
import com.bandface.kit.face.PackedImage
import com.bandface.kit.face.Pixels
import com.bandface.kit.face.Sheet
import com.bandface.kit.face.XNode
import java.util.Calendar
import java.util.Locale
import kotlin.math.abs
import kotlin.math.ceil
import kotlin.math.cos
import kotlin.math.floor
import kotlin.math.hypot
import kotlin.math.max
import kotlin.math.min
import kotlin.math.pow
import kotlin.math.sin

/** Рамка в пікселях браслета */
data class Box(val x: Float, val y: Float, val w: Float, val h: Float) {
    val right get() = x + w
    val bottom get() = y + h
    fun union(o: Box?): Box {
        if (o == null) return this
        val l = min(x, o.x); val t = min(y, o.y)
        return Box(l, t, max(right, o.right) - l, max(bottom, o.bottom) - t)
    }
}

class LayerBox(val layout: XNode, val box: Box)

class FaceRenderer(val p: FaceProject) {
    companion object {
        /** Екран Smart Band 10 / 11 */
        const val WIDTH = 212
        const val HEIGHT = 520

        /** Кадр анімації: interval мс на кадр; repeatCount 0 — без кінця, інакше після повторів лишається останній */
        fun spriteFrame(sprite: XNode, count: Int, timeMs: Double): Int {
            val step = (timeMs / max(1, sprite.int("interval", 100))).toLong()
            val repeats = sprite.int("repeatCount")
            return if (repeats > 0 && step >= count.toLong() * repeats) count - 1 else (step % count).toInt()
        }

        fun color(hex: String): Int = 0xFF000000.toInt() or ((hex.trim().removePrefix("#").toLongOrNull(16) ?: 0xFFFFFF).toInt() and 0xFFFFFF)
    }

    /** Час анімації, мс */
    var timeMs = 0.0
    /** Кольоровий варіант: 0 — основний, далі за таблицею кольорів */
    var colorVariant = 0
    /** Поточний час і дата замість пробних */
    var live = false
    /** Значення для перегляду замість збережених у проєкті */
    var demo: DemoValues? = null
    /** Стани для знімків: Bluetooth від'єднано, низький заряд (15 %) */
    var bluetoothOff = false
    var lowBattery = false
    /** Який віджет показати в слоті (назва слота → номер) */
    val slotChoice = HashMap<String, Int>()
    /** Тимчасові позиції шарів під час перетягування */
    val overrides = java.util.IdentityHashMap<XNode, Pair<Float, Float>>()
    /** Довга анімація: кадри Sprite не накопичуються в пам'яті, а розпаковуються в одну й ту саму картинку */
    var reuseSpriteFrames = false

    /** Поворот числа не враховується — для виміру його слота */
    private var ignoreRotation = false
    private val target = RectF()

    // MARK: Ресурси

    /** Ресурс за посиланням; для картинок — версія вибраного кольору, якщо вона є */
    private fun pick(ref: String?): XNode? {
        val base = p.resourceRef(ref) ?: return null
        if (colorVariant < 1 || (base.tag != "Image" && base.tag != "ImageArray")) return base
        return ColorVariants.variant(p, base, colorVariant) ?: base
    }

    fun frames(node: XNode?): List<Picture> {
        if (node == null) return emptyList()
        val tint = ColorVariants.tint(p, node, colorVariant)
        if (node.tag == "Image") return listOfNotNull(p.picture(node.string("src"), tint))
        return node.kids.mapNotNull { if (it.isComment || it.tag != "Image") null else p.picture(it.string("src"), tint) }
    }
    private fun picture(ref: String?): Picture? = p.picture(pick(ref)?.string("src"))

    private fun value(source: String): Int {
        val l = source.lowercase()
        if (bluetoothOff && "bluetooth" in l) return 0
        if (lowBattery && "battery" in l) return 15
        return SampleData.value(source, live, demo ?: p.demo)
    }
    private fun value(res: XNode) = value(res.string("source") ?: "")

    // MARK: Тема

    /** Тема на полотні в масштабі `scale`. `layers` — лише ці шари; `opaque = false` — без фону теми */
    fun render(theme: Int, scale: Double = 1.0, opaque: Boolean = true, layers: ((Int) -> Boolean)? = null): Pair<Sheet, List<LayerBox>> {
        val c = sheet(scale)
        return c to draw(c, theme, opaque, layers)
    }
    fun sheet(scale: Double) = Sheet(ceil(WIDTH * scale - 1e-6).toInt(), ceil(HEIGHT * scale - 1e-6).toInt()).apply { scale(scale) }

    fun draw(c: Sheet, theme: Int, opaque: Boolean = true, layers: ((Int) -> Boolean)? = null): List<LayerBox> {
        if (opaque) c.fill(color(p.theme(theme)?.string("bgColor") ?: "#000000"), WIDTH.toDouble(), HEIGHT.toDouble())
        val out = ArrayList<LayerBox>()
        for ((i, l) in p.layouts(theme).withIndex()) if (layers == null || layers(i)) out.add(draw(c, l))
        return out
    }

    /** Один шар; `c == null` — лише його рамка */
    fun draw(c: Sheet?, l: XNode): LayerBox {
        val (x, y) = origin(l)
        return LayerBox(l, draw(pick(l.string("ref")), x, y, c, 0) ?: Box(x, y, 16f, 16f))
    }
    private fun origin(l: XNode) = overrides[l] ?: (l.float("x") to l.float("y"))

    /** Рамки шарів без малювання — картинки при цьому не розпаковуються */
    fun boxes(theme: Int): List<LayerBox> = p.layouts(theme).map { draw(null, it) }

    /** Рамка ресурсу від точки 0,0 */
    fun measure(res: XNode?): Box? = draw(res, 0f, 0f, null, 0)

    /** Чи є видимі пікселі шару біля точки: прозорі ділянки рамки не заважають вибрати дотиком шар під ними */
    fun opaque(l: XNode, x: Float, y: Float, radius: Int = 5): Boolean {
        val n = radius * 2 + 1
        val c = Sheet(n, n)
        c.translate((radius - x).toDouble(), (radius - y).toDouble())
        draw(c, l)
        return c.pixels.any { it ushr 24 > 24 }
    }

    /** Рамка видимих пікселів ресурсу від точки 0,0: прозорі краї картинок не враховуються */
    fun visibleBounds(res: XNode?): Box? {
        val b = measure(res) ?: return null
        if (b.w < 1 || b.h < 1 || b.w >= 4000 || b.h >= 4000) return null
        val w = ceil(b.w).toInt(); val h = ceil(b.h).toInt()
        val px = Sheet(w, h).also { draw(res, -b.x, -b.y, it, 0) }.pixels
        var x0 = w; var x1 = -1; var y0 = h; var y1 = -1
        for (y in 0 until h) for (x in 0 until w) if (px[y * w + x] ushr 24 > 12) { x0 = min(x0, x); x1 = max(x1, x); y0 = min(y0, y); y1 = max(y1, y) }
        return if (x1 < 0) b else Box(b.x + x0, b.y + y0, (x1 - x0 + 1).toFloat(), (y1 - y0 + 1).toFloat())
    }

    // MARK: Елементи

    private fun put(img: Picture, x: Float, y: Float, c: Sheet?): Box {
        if (c != null) blit(img, x.toDouble(), y.toDouble(), c)
        return Box(x, y, img.width.toFloat(), img.height.toFloat())
    }

    private fun draw(res: XNode?, x: Float, y: Float, c: Sheet?, depth: Int): Box? {
        if (res == null || depth >= 6) return null
        // «Та сама одиниця»: у перегляді температура в °C, тож джерела °F сховані, як на браслеті
        if (res.string("renderRule") == "hideWhenUnitMismatch" && "Fahrenheit" in (res.string("source") ?: "")) return null
        return when (res.tag) {
            "Image" -> p.picture(res.string("src"))?.let { put(it, x, y, c) }
            "ImageArray" -> frames(res).firstOrNull()?.let { put(it, x, y, c) }
            "Sprite" -> {
                val fr = frames(pick(res.string("ref")))
                if (fr.isEmpty()) return null
                inSprite = true
                put(fr[spriteFrame(res, fr.size, timeMs)], x, y, c).also { inSprite = false }
            }
            "File" -> lua(res, x, y, c)
            "DataItemImageNumber" -> number(res, x, y, c)
            "DataItemImageValues" -> {
                val fr = frames(pick(res.string("ref")))
                if (fr.isEmpty()) return null
                val v = value(res)
                val params = res.all("Param")
                // без порогів браслет бере картинку за номером
                var idx = if (params.isEmpty()) max(0, v) else 0
                for ((i, t) in params.withIndex()) if (v >= t.int("value")) idx = i
                put(fr[min(idx, fr.size - 1)], x, y, c)
            }
            "DataItemPointer" -> pointer(res, x, y, c)
            "DataItemArcProgressBar" -> arc(res, x, y, c)
            "DataItemLineProgressBar" -> line(res, x, y, c)
            "DataItemText" -> text(res, x, y, c)
            "Widget" -> widget(res, x, y, c, depth)
            "Slot" -> {
                val items = res.all("Item")
                if (items.isEmpty()) null
                else draw(pick(items[(slotChoice[res.string("name") ?: ""] ?: 0).coerceIn(0, items.size - 1)].string("ref")), x, y, c, depth + 1)
            }
            else -> null
        }
    }

    /** Екран, який малює код циферблата (Lua). Якщо його не вдалося показати, а більше в стилі нічого немає, — готова картинка стилю з файла */
    private fun lua(res: XNode, x: Float, y: Float, c: Sheet?): Box? {
        val name = res.string("filename")?.takeIf { it.endsWith(".lua") } ?: return null
        if (c != null) {
            val items = LuaPreview.run(FaceUnpacker.normalizedPath(name), p.blobs, WIDTH, HEIGHT, colorVariant, FacePreviews.language, ::value)
            if (items.isNullOrEmpty()) luaFallback(res)?.let { put(it, x, y, c) }
            else {
                val key = items.joinToString("\n")
                if (luaKey != key) {
                    val b = LuaPreview.draw(items, WIDTH, HEIGHT, ::typeface) { p.bitmap(it) }
                    luaPixels = Pixels(WIDTH, HEIGHT, argb(b)).ready(); luaKey = key
                }
                c.draw(luaPixels!!, x.toDouble(), y.toDouble())
            }
        }
        return Box(x, y, WIDTH.toFloat(), HEIGHT.toFloat())
    }
    private var luaKey = ""
    private var luaPixels: Pixels? = null
    private fun luaFallback(res: XNode): Picture? {
        val ref = "@" + res.string("name")
        val n = p.themes.indices.firstOrNull { t -> p.layouts(t).any { it.string("ref") == ref } } ?: return null
        if (p.layouts(n).any { p.resourceRef(it.string("ref"))?.tag != "File" }) return null
        return p.picture(p.resourceRef(p.theme(n)?.string("preview"))?.string("src"))
    }

    private fun blit(img: Picture, x: Double, y: Double, c: Sheet) =
        c.draw(if (reuseSpriteFrames && inSprite) shared(img) else p.pixels(img), x, y)

    private var inSprite = false
    private class Shared(w: Int, h: Int) { val pixels = Pixels(w, h); var key = "" }
    private val sharedFrames = HashMap<Long, Shared>()
    private val sharedBuffer = PackedImage.Buffer()
    private fun shared(img: Picture): Pixels {
        val slot = sharedFrames.getOrPut((img.width.toLong() shl 32) or img.height.toLong()) { Shared(img.width, img.height) }
        if (slot.key != img.key) { img.read(slot.pixels, sharedBuffer); slot.key = img.key }
        return slot.pixels
    }

    private fun widget(res: XNode, x: Float, y: Float, c: Sheet?, depth: Int): Box? {
        val dir = res.string("flex_direction")
        val sized = res.has("w") && res.has("h")
        val w = res.float("w"); val h = res.float("h")
        // браслет обрізає вміст рядка чи колонки межами віджета вздовж головної осі (поперек — ні)
        val clip = c != null && sized && (dir == "row" || dir == "column")
        if (clip) {
            c!!.save()
            if (dir == "row") c.clipRect(x.toDouble(), y - 10000.0, x + w.toDouble(), y + h + 10000.0) else c.clipRect(x - 10000.0, y.toDouble(), x + w + 10000.0, y + h.toDouble())
        }
        var u: Box? = null
        val offsets = widgetOffsets(res, depth)
        for ((i, it) in res.all("Item").withIndex()) {
            val r = draw(pick(it.string("ref")), x + offsets[i].first, y + offsets[i].second, c, depth + 1) ?: continue
            u = r.union(u)
        }
        if (clip) c!!.restore()
        return if (sized) Box(x, y, w, h) else u
    }

    /** Зсуви елементів віджета від його лівого верхнього кута: x/y елементів або розкладка рядком чи колонкою */
    fun widgetOffsets(w: XNode, depth: Int = 0): List<Pair<Float, Float>> {
        val items = w.all("Item")
        val dir = w.string("flex_direction")
        if (dir != "row" && dir != "column") return items.map { it.float("x") to it.float("y") }
        val row = dir == "row"
        val gap = w.float("gap")
        val zero = Box(0f, 0f, 0f, 0f)
        val rects = items.map { item ->
            val res = pick(item.string("ref"))
            if (res?.tag != "DataItemImageNumber") return@map draw(res, 0f, 0f, null, depth + 1) ?: zero
            if (res.int("rotation") % 360 != 0) {
                // повернуте число займає власний слот, а малюється з поворотом навколо його лівого верхнього кута
                val was = ignoreRotation
                ignoreRotation = true
                val base = draw(res, 0f, 0f, null, depth + 1) ?: zero
                ignoreRotation = was
                val digit = frames(pick(res.string("ref"))).firstOrNull()?.width ?: 0
                rotatedSlot(base.w, base.h, digit.toFloat(), res.int("rotation"))
            } else {
                // слот числа має його справжню ширину, а точка прив'язки стоїть на лівому краї слота
                val b = draw(res, 0f, 0f, null, depth + 1) ?: zero
                Box(0f, b.y, b.w, b.h)
            }
        }
        val main = rects.fold(0f) { a, r -> a + if (row) r.w else r.h } + gap * max(0, rects.size - 1)
        val cross = rects.maxOfOrNull { if (row) it.h else it.w } ?: 0f
        val boxMain = if (row) { if (w.has("w")) w.float("w") else main } else { if (w.has("h")) w.float("h") else main }
        val boxCross = if (row) { if (w.has("h")) w.float("h") else cross } else { if (w.has("w")) w.float("w") else cross }
        // align_content ставить усю групу, align_items — елементи в групі
        val group = when (w.string("align_content")) { "center" -> (boxCross - cross) / 2; "flex-end", "end", "right" -> boxCross - cross; else -> 0f }
        var pos = when (w.string("justify_content")) { "center" -> (boxMain - main) / 2; "flex-end" -> boxMain - main; else -> 0f }
        return rects.map { r ->
            val th = if (row) r.h else r.w
            val cc = group + when (w.string("align_items")) { "center" -> (cross - th) / 2; "flex-end", "end", "right" -> cross - th; else -> 0f }
            val at = if (row) (pos - r.x) to (cc - r.y) else (cc - r.x) to (pos - r.y)
            pos += (if (row) r.w else r.h) + gap
            at
        }
    }

    /** Слот повернутого числа в рядку чи колонці — як виміряно на Band 10 */
    private fun rotatedSlot(w: Float, h: Float, digit: Float, degrees: Int): Box {
        val a = (((degrees % 360) + 360) % 360).toFloat()
        val fw = if (digit > 0) digit else w
        fun lerp(x: Float, y: Float, t: Float) = x + (y - x) * t
        return when {
            a < 15 -> Box(0f, 0f, w, h)
            a < 45 -> Box(0f, 0f, lerp(w, w - 6, (a - 15) / 30), h)
            a < 90 -> Box(0f, 0f, lerp(w - 6, fw, (a - 45) / 45), lerp(h, w, (a - 45) / 45))
            a < 180 -> Box(0f, 0f, fw, lerp(w, h, (a - 90) / 90))
            a < 270 -> Box(0f, 0f, fw, h)
            else -> Box(0f, 0f, lerp(fw, w, (a - 270) / 90), h)
        }
    }

    private fun fraction(res: XNode): Double {
        val start = if (res.has("valueStartSource")) 0f else res.float("valueStart")
        val range = if (res.has("valueRangeSource")) 100f else res.float("valueRange")
        return if (range == 0f) 0.0 else ((value(res) - start.toDouble()) / range).coerceIn(0.0, 1.0)
    }

    private fun number(res: XNode, x0: Float, y: Float, c: Sheet?): Box? {
        val fr = frames(pick(res.string("ref")))
        if (fr.isEmpty()) return null
        val total = res.int("totalDigits")
        val v = value(res)
        // від'ємне число: кадр 10 — мінус; дробове: кадр 11 — крапка, вона теж займає клітинку
        val minus = v < 0 && fr.size > 10
        val dec = res.int("decimalDigits")
        val real = abs(v) / SampleData.divisor(res.string("source") ?: "")
        val hasDot = dec > 0 && fr.size > 11
        var s = if (hasDot) String.format(Locale.US, "%.${dec}f", floor(real * 10.0.pow(dec) + 1e-9) / 10.0.pow(dec)) else real.toLong().toString()
        // без trailingZero дробова частина з самих нулів не показується
        if (hasDot && !res.bool("trailingZero") && s.substringAfter('.').all { it == '0' }) s = s.substringBefore('.')
        if (res.bool("leadingZero") && total > 0) s = s.padStart(total, '0')
        if (total > 0) s = s.takeLast(total)
        val dotShift = res.int("decimalOffsetX").toByte()
        val space = res.int("space").toByte().toFloat()
        val fw = fr[0].width.toFloat(); val fh = fr[0].height.toFloat()
        val unit = picture(res.string("unitIcon"))
        val cells = s.length + if (minus) 1 else 0
        val width = cells * fw + max(0, cells - 1) * space + (unit?.width ?: 0)
        // x макета — точка прив'язки: лівий край, середина чи правий край числа
        var x = when (res.string("align")) { "right", "flex-end" -> x0 - width; "center" -> x0 - width / 2; else -> x0 }
        var r = Box(x, y, width, fh)
        val rotation = if (ignoreRotation) 0f else res.float("rotation")
        if (c != null) { c.save(); if (rotation != 0f) c.rotate(rotation.toDouble(), x0.toDouble(), y.toDouble()) }
        fun cell(i: Int, dx: Float = 0f) {
            if (c != null) blit(fr[i], (x + dx).toDouble(), y.toDouble(), c)
        }
        if (minus) { cell(10); x += fw + space }
        for (ch in s) {
            if (ch == '.') cell(11, dotShift.toFloat()) else if (ch - '0' < fr.size) cell(ch - '0')
            x += fw + space
        }
        if (unit != null) r = r.union(put(unit, x - space, y, c))
        c?.restore()
        if (rotation == 0f) return r
        target.set(r.x, r.y, r.right, r.bottom)
        Matrix().apply { setRotate(rotation, x0, y) }.mapRect(target)
        return Box(target.left, target.top, target.width(), target.height())
    }

    private fun pointer(res: XNode, x: Float, y: Float, c: Sheet?): Box? {
        val img = frames(pick(res.string("ref"))).firstOrNull() ?: return null
        val px = res.float("pivotX"); val py = res.float("pivotY")
        if (c != null) {
            c.save()
            c.rotate(res.float("angleStart") + res.float("angleRange") * fraction(res), (x + px).toDouble(), (y + py).toDouble())
            put(img, x, y, c)
            c.restore()
        }
        // рамка — коло, яке описує стрілка
        val rad = max(hypot(px, py), hypot(img.width - px, img.height - py))
        return Box(x + px - rad, y + py - rad, rad * 2, rad * 2)
    }

    private inline fun clipped(c: Sheet, img: Picture, x: Float, y: Float, clip: () -> Unit) { c.save(); clip(); put(img, x, y, c); c.restore() }

    private fun arc(res: XNode, x: Float, y: Float, c: Sheet?): Box? {
        val back = picture(res.string("bg"))?.let { put(it, x, y, c) }
        val fg = frames(pick(res.string("ref"))).firstOrNull() ?: return back
        val box = put(fg, x, y, null)
        if (c != null) {
            val cx = x + res.float("pivotX").toDouble(); val cy = y + res.float("pivotY").toDouble()
            val r = res.float("barRadius").toDouble(); val half = res.float("barWidth") / 2.0
            // 0° — угорі, за годинниковою стрілкою
            val a0 = res.float("angleStart").toDouble(); val span = res.float("angleRange") * fraction(res)
            if (abs(span) > 0.01) {
                clipped(c, fg, x, y) { c.clipSector(cx, cy, r + half * 2 + 4, a0 - 90, span) }
                // круглі кінці: півколо в пів товщини на початку й на кінці
                if (res.string("endingStyle") != "normal" && half > 0) for (deg in doubleArrayOf(a0, a0 + span)) {
                    val t = Math.toRadians(deg)
                    clipped(c, fg, x, y) { c.clipCircle(cx + r * sin(t), cy - r * cos(t), half) }
                }
            }
            picture(res.string("indicatorImage"))?.let { ind ->
                val ir = if (res.has("indicatorRadius")) res.float("indicatorRadius").toDouble() else r
                val t = Math.toRadians(a0 + span)
                blit(ind, cx + ir * sin(t) - ind.width / 2.0, cy - ir * cos(t) - ind.height / 2.0, c)
            }
        }
        return box.union(back)
    }

    private fun line(res: XNode, x: Float, y: Float, c: Sheet?): Box? {
        val back = picture(res.string("bg"))?.let { put(it, x, y, c) }
        val fg = frames(pick(res.string("ref"))).firstOrNull() ?: return back
        val sx = res.float("startX").toDouble(); val sy = res.float("startY").toDouble()
        val dx = res.float("endX") - sx; val dy = res.float("endY") - sy
        val len = hypot(dx, dy); val f = fraction(res)
        if (c != null && f > 0 && len > 0) {
            // заповнення до точки start + (end − start) · f, межа — перпендикуляр до лінії
            val ux = dx / len; val uy = dy / len; val big = 2000.0; val t = len * f
            val edge = DoubleArray(8)
            for ((i, q) in listOf(-big to -big, t to -big, t to big, -big to big).withIndex()) {
                edge[i * 2] = x + sx + ux * q.first - uy * q.second; edge[i * 2 + 1] = y + sy + uy * q.first + ux * q.second
            }
            clipped(c, fg, x, y) { c.clipPath(edge) }
        }
        return put(fg, x, y, null).union(back)
    }

    // MARK: Текст (браслет малює його своїм шрифтом, тут — наближено системним)

    /** Число або назва дня чи місяця англійською, як на браслеті */
    private fun textValue(source: String): String {
        if ("String" !in source) return value(source).toString()
        val names = java.text.DateFormatSymbols(Locale.ENGLISH)
        val now = Calendar.getInstance()
        val full = "Full" in source
        val t = when {
            "Week" in source -> (if (full) names.weekdays else names.shortWeekdays)[now.get(Calendar.DAY_OF_WEEK)]
            "Month" in source -> (if (full) names.months else names.shortMonths)[now.get(Calendar.MONTH)]
            else -> return source
        }
        return if ("Upper" in source) t.uppercase(Locale.ENGLISH) else if ("Lower" in source) t.lowercase(Locale.ENGLISH) else t
    }

    private fun typeface(weight: Int): Typeface =
        if (Build.VERSION.SDK_INT >= 28) Typeface.create(Typeface.DEFAULT, weight, false)
        else Typeface.create(when { weight <= 200 -> "sans-serif-thin"; weight == 300 -> "sans-serif-light"; weight in 500..600 -> "sans-serif-medium"; weight == 900 -> "sans-serif-black"; else -> "sans-serif" },
            if (weight in 700..800) Typeface.BOLD else Typeface.NORMAL)

    private fun text(res: XNode, x: Float, y: Float, sheet: Sheet?): Box? {
        val arc = (res.string("style") ?: "normal") != "normal"
        val radius = max(res.int("radius"), 1)
        val h = max(res.int("h"), 1).toFloat()
        val w = max(res.int("w"), 1).toFloat()
        val box = if (arc) Box(x, y, radius * 2f, radius * 2f) else Box(x, y, w, h)
        if (sheet == null) return box
        var s = res.string("string") ?: ""
        for (content in res.all("Content")) {
            val at = listOf(s.indexOf("%s"), s.indexOf("%d")).filter { it >= 0 }.minOrNull() ?: continue
            s = s.replaceRange(at, at + 2, textValue(content.string("source") ?: continue))
        }
        // браслет малює лише ті товщини, що в нього є; misans + semibold — губить шрифт (≈18 px)
        val font = (res.string("fontId") ?: "misans").lowercase()
        val asked = (res.string("fontWeight") ?: "regular").lowercase()
        val broken = font == "misans" && asked == "semibold"
        val weight = if (font == "misans") { if (asked == "demibold") "demibold" else "regular" } else if (font == "misanslatin" || font == "notosans") "regular" else asked
        val tp = TextPaint(Paint.ANTI_ALIAS_FLAG or Paint.SUBPIXEL_TEXT_FLAG)
        tp.textSize = if (broken) 18f else if (res.has("fontSize")) max(res.int("fontSize"), 1).toFloat() else max(10f, h * 0.8f)
        tp.typeface = typeface(when (weight) { "thin" -> 100; "extralight" -> 200; "light" -> 300; "medium" -> 500; "semibold" -> 600; "demibold", "bold" -> 700; "heavy" -> 900; else -> 400 })
        tp.color = (color(res.string("color") ?: "#FFFFFF") and 0xFFFFFF) or ((res.int("opacity", 100).coerceIn(0, 100) * 255 / 100) shl 24)
        val kern = res.int("letterSpace").toFloat()
        val rotation = if (arc) 0f else res.float("rotation")
        // полотно тексту — лише його рамка; напис по дузі може трохи з неї виступати
        val matrix = Matrix().apply { setValues(sheet.matrix) }
        val edge = if (arc) tp.textSize * 2 else 0f
        target.set(box.x - edge, box.y - edge, box.right + edge, box.bottom + edge)
        Matrix(matrix).apply { if (rotation != 0f) preRotate(rotation, x, y) }.mapRect(target)
        val at = Sheet.Area(max(0, floor(target.left).toInt() - 1), max(0, floor(target.top).toInt() - 1), min(sheet.width, ceil(target.right).toInt() + 1), min(sheet.height, ceil(target.bottom).toInt() + 1))
        if (at.empty) return box
        val layer = Bitmap.createBitmap(at.x1 - at.x0, at.y1 - at.y0, Bitmap.Config.ARGB_8888)
        val c = Canvas(layer).apply { setMatrix(matrix.apply { postTranslate(-at.x0.toFloat(), -at.y0.toFloat()) }) }
        if (arc) { arcText(s, res, box, c, tp, kern, radius.toFloat()); sheet.overlay(argb(layer), at); return box }
        tp.letterSpacing = kern / tp.textSize
        val wrap = res.string("longMode") == "wrap"
        val align = when (res.string("align")) { "center" -> Layout.Alignment.ALIGN_CENTER; "right" -> Layout.Alignment.ALIGN_OPPOSITE; else -> Layout.Alignment.ALIGN_NORMAL }
        val tl = StaticLayout.Builder.obtain(s, 0, s.length, tp, if (wrap) w.toInt() else 10_000).setIncludePad(false)
            .setTextDirection(android.text.TextDirectionHeuristics.LTR)
            .setAlignment(if (wrap) align else Layout.Alignment.ALIGN_NORMAL).setLineSpacing(res.float("lineSpace"), 1f).build()
        val tw = (0 until tl.lineCount).maxOfOrNull { tl.getLineWidth(it) } ?: 0f
        if (rotation != 0f) c.rotate(rotation, x, y)
        c.clipRect(x, y, x + w, y + h)
        val dx = if (wrap) 0f else when (align) { Layout.Alignment.ALIGN_CENTER -> (w - tw) / 2; Layout.Alignment.ALIGN_OPPOSITE -> w - tw; else -> 0f }
        c.translate(x + dx, y + max(0f, (h - tl.height) / 2))
        tl.draw(c)
        sheet.overlay(argb(layer), at)
        return box
    }
    private fun argb(b: Bitmap) = IntArray(b.width * b.height).also { b.getPixels(it, 0, b.width, 0, 0, b.width, b.height); Sheet.premultiply(it, it.size) }

    /** Текст дугою: рамка — квадрат 2r від точки макета; 0° — угорі, за годинниковою */
    private fun arcText(s: String, res: XNode, box: Box, c: Canvas, tp: TextPaint, kern: Float, r: Float) {
        if (s.isEmpty()) return
        val it = java.text.BreakIterator.getCharacterInstance(Locale.ROOT).apply { setText(s) }
        val parts = ArrayList<String>()
        var from = it.first(); var to = it.next()
        while (to != java.text.BreakIterator.DONE) { parts.add(s.substring(from, to)); from = to; to = it.next() }
        val widths = parts.map { tp.measureText(it) + kern }
        val m = tp.fontMetrics
        val height = m.descent - m.ascent
        val rr = max(1f, when (res.string("verticalAlign")) { "center" -> r - height / 2; "bottom" -> r - height; else -> r + m.ascent })
        val a0 = res.float("startAngle"); val span = res.float("span")
        fun degrees(len: Float) = Math.toDegrees((len / rr).toDouble()).toFloat()
        val whole = degrees(widths.sum())
        var a = when (res.string("align")) { "left" -> a0; "right" -> a0 + span - whole; else -> a0 + (span - whole) / 2 }
        val cx = box.x + r; val cy = box.y + r
        for ((i, ch) in parts.withIndex()) {
            c.save()
            c.rotate(a + degrees(widths[i] / 2), cx, cy)
            c.drawText(ch, cx - (widths[i] - kern) / 2, cy - rr, tp)
            c.restore()
            a += degrees(widths[i])
        }
    }
}
