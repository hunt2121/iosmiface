// SPDX-License-Identifier: LicenseRef-BandFace
// Полотно прев'ю, яке малює картинки піксель у піксель так, як iOS (Core Graphics, висока якість). Виміряно на iOS 26.2:
// - місце пікселя береться з кроком 1/8 пікселя джерела, дві сусідні точки змішуються вагами 0, 1/16, 1/8, 1/4, 1/2, 3/4, 7/8,
//   15/16; спершу по вертикалі, потім по горизонталі;
// - край картинки множиться на частку пікселя, яку він займає, з кроком 1/256;
// - кольори помножені на прозорість, кожне множення округлюється до найближчого.
package com.bandface.kit.face

import kotlin.math.abs
import kotlin.math.ceil
import kotlin.math.cos
import kotlin.math.floor
import kotlin.math.max
import kotlin.math.min
import kotlin.math.sin
import kotlin.math.tan

/** Картинка для малювання: ARGB, кольори помножені на прозорість */
class Pixels(val width: Int, val height: Int, val argb: IntArray = IntArray(width * height)) {
    /** Рамка видимих пікселів: решта не малюється */
    val visible = Sheet.Area()
    /** Перший видимий піксель кожного рядка й місце після останнього; порожній рядок — 0, 0 */
    internal val spans = IntArray(height * 2)

    /** Викликати після кожної зміни `argb` */
    fun ready(): Pixels {
        visible.clean()
        for (y in 0 until height) {
            val at = y * width
            var l = 0; while (l < width && argb[at + l] == 0) l++
            if (l == width) { spans[y * 2] = 0; spans[y * 2 + 1] = 0; continue }
            var r = width; while (argb[at + r - 1] == 0) r--
            spans[y * 2] = l; spans[y * 2 + 1] = r
            visible.add(l, y, r, y + 1)
        }
        return this
    }
}

class Sheet(val width: Int, val height: Int) {
    /** ARGB, кольори помножені на прозорість */
    val pixels = IntArray(width * height)
    /** Прямокутник, у якому щось малювали після `touched.clean()` */
    val touched = Area()

    /** Прямокутник пікселів x0…x1, y0…y1 (останні не входять) */
    class Area(var x0: Int = Int.MAX_VALUE, var y0: Int = Int.MAX_VALUE, var x1: Int = 0, var y1: Int = 0) {
        fun add(l: Int, t: Int, r: Int, b: Int) { if (r > l && b > t) { x0 = min(x0, l); y0 = min(y0, t); x1 = max(x1, r); y1 = max(y1, b) } }
        val empty get() = x1 <= x0 || y1 <= y0
        val size get() = if (empty) 0 else (x1 - x0) * (y1 - y0)
        fun copy() = Area(x0, y0, x1, y1)
        fun clean() { x0 = Int.MAX_VALUE; y0 = Int.MAX_VALUE; x1 = 0; y1 = 0 }
    }

    /** Копіює прямокутник `a` з картинки розміром із полотно */
    fun copy(from: IntArray, a: Area) { for (y in a.y0 until a.y1) System.arraycopy(from, y * width + a.x0, pixels, y * width + a.x0, a.x1 - a.x0) }

    /** Де `draw` щось змінить: пікселі не малюються, прозорі краї картинок не враховуються */
    fun reach(draw: () -> Unit): Area {
        touched.clean(); measuring = true
        try { draw() } finally { measuring = false }
        return touched.copy().also { touched.clean() }
    }
    /** Малює лише всередині прямокутника */
    fun within(a: Area, draw: () -> Unit) {
        limit = a
        try { draw() } finally { limit = whole }
    }
    private var measuring = false
    private val whole = Area(0, 0, width, height)
    private var limit = whole

    // точка (u, v) → (a·u + c·v + e, b·u + d·v + f)
    private class State(val a: Double, val b: Double, val c: Double, val d: Double, val e: Double, val f: Double, val clip: Clip?)
    private var s = State(1.0, 0.0, 0.0, 1.0, 0.0, 0.0, null)
    private val saved = ArrayList<State>()

    fun save() { saved.add(s) }
    fun restore() { s = saved.removeAt(saved.size - 1) }
    fun scale(k: Double) { s = State(s.a * k, s.b * k, s.c * k, s.d * k, s.e, s.f, s.clip) }
    fun translate(x: Double, y: Double) { s = State(s.a, s.b, s.c, s.d, s.a * x + s.c * y + s.e, s.b * x + s.d * y + s.f, s.clip) }
    fun rotate(degrees: Double, x: Double, y: Double) {
        val t = Math.toRadians(degrees); val cs = cos(t); val sn = sin(t)
        translate(x, y)
        s = State(s.a * cs + s.c * sn, s.b * cs + s.d * sn, s.c * cs - s.a * sn, s.d * cs - s.b * sn, s.e, s.f, s.clip)
        translate(-x, -y)
    }
    /** a, c, e, b, d, f — як у android.graphics.Matrix */
    val matrix: FloatArray get() = floatArrayOf(s.a.toFloat(), s.c.toFloat(), s.e.toFloat(), s.b.toFloat(), s.d.toFloat(), s.f.toFloat(), 0f, 0f, 1f)

    // MARK: Вирізи

    /** Частка пікселів, 0…255, лише в межах x0…x1, y0…y1; поза ними — нічого */
    private class Clip(val x0: Int, val y0: Int, val x1: Int, val y1: Int, val mask: ByteArray) {
        /** Індекс у `mask` першого пікселя рядка, якби він починався з x = 0 */
        fun row(y: Int) = (y - y0) * (x1 - x0) - x0
    }

    private fun clip(x0: Int, y0: Int, x1: Int, y1: Int, mask: ByteArray) {
        s.clip?.let { old ->
            var i = 0
            for (y in y0 until y1) for (x in x0 until x1) {
                val o = if (x < old.x0 || x >= old.x1 || y < old.y0 || y >= old.y1) 0 else old.mask[old.row(y) + x].toInt() and 0xFF
                mask[i] = div255((mask[i].toInt() and 0xFF) * o).toByte(); i++
            }
        }
        s = State(s.a, s.b, s.c, s.d, s.e, s.f, Clip(x0, y0, x1, y1, mask))
    }

    /** Частка кожного пікселя (з 256) між двома межами, межі — з кроком 1/256 */
    private fun shares(from: Double, to: Double, n: Int): IntArray {
        val p = floor(from * 256 + 0.5).toLong(); val q = floor(to * 256 + 0.5).toLong()
        return IntArray(n) { (min(it * 256L + 256, q) - max(it * 256L, p)).coerceIn(0, 256).toInt() }
    }

    /** Прямокутник без повороту */
    fun clipRect(x0: Double, y0: Double, x1: Double, y1: Double) {
        if (s.b != 0.0 || s.c != 0.0) return clipPath(doubleArrayOf(x0, y0, x1, y0, x1, y1, x0, y1))
        val cx = shares(s.a * x0 + s.e, s.a * x1 + s.e, width); val cy = shares(s.d * y0 + s.f, s.d * y1 + s.f, height)
        val l = cx.indexOfFirst { it > 0 }; val u = cy.indexOfFirst { it > 0 }
        if (l < 0 || u < 0) return clip(0, 0, 0, 0, ByteArray(0))
        val r = cx.indexOfLast { it > 0 } + 1; val b = cy.indexOfLast { it > 0 } + 1
        clip(l, u, r, b, ByteArray((r - l) * (b - u)) { ((cx[l + it % (r - l)] * 255 shr 8) * (cy[u + it / (r - l)] * 255 shr 8) / 255).toByte() })
    }

    fun clipCircle(x: Double, y: Double, r: Double) {
        val o = Outline()
        arc(o, x, y, r, 0.0, 360.0)
        clip(o)
    }
    /** Сектор із вершиною в центрі; 0° — праворуч, за годинниковою стрілкою */
    fun clipSector(x: Double, y: Double, r: Double, start: Double, span: Double) {
        if (abs(span) >= 360) return clipCircle(x, y, r)
        val o = Outline()
        o.add(short(px(x, y)), up(py(x, y)))
        arc(o, x, y, r, start, span)
        clip(o)
    }
    /** Багатокутник x, y, x, y… */
    fun clipPath(points: DoubleArray) {
        val o = Outline()
        for (i in points.indices step 2) o.add(short(px(points[i], points[i + 1])), up(py(points[i], points[i + 1])))
        clip(o)
    }

    private fun px(x: Double, y: Double) = s.a * x + s.c * y + s.e
    private fun py(x: Double, y: Double) = s.b * x + s.d * y + s.f

    // iOS зберігає точки контуру 32-бітними дробовими, вісь y — знизу вгору
    private fun short(x: Double) = x.toFloat().toDouble()
    private fun up(y: Double) = height - (height - y).toFloat().toDouble()

    /** Точки контуру на полотні */
    private class Outline {
        var x = DoubleArray(64); var y = DoubleArray(64); var n = 0
        fun add(px: Double, py: Double) {
            if (n == x.size) { x = x.copyOf(n * 2); y = y.copyOf(n * 2) }
            x[n] = px; y[n++] = py
        }
        /** Лишає частину, де sign · (x або y) ≥ sign · edge */
        fun cut(vertical: Boolean, edge: Double, sign: Int): Outline {
            val v = if (vertical) y else x
            if ((0 until n).all { (v[it] - edge) * sign >= 0 }) return this
            val o = Outline()
            for (i in 0 until n) {
                val j = if (i + 1 == n) 0 else i + 1
                val p = (v[i] - edge) * sign; val q = (v[j] - edge) * sign
                if (p >= 0) o.add(x[i], y[i])
                if ((p >= 0) != (q >= 0)) { val t = p / (p - q); o.add(if (vertical) x[i] + (x[j] - x[i]) * t else edge, if (vertical) edge else y[i] + (y[j] - y[i]) * t) }
            }
            return o
        }
    }

    /** Дуга чвертями кола, кожна — крива Безьє, поділена навпіл, доки не стане майже прямою */
    private fun arc(o: Outline, x: Double, y: Double, r: Double, start: Double, span: Double) {
        val whole = abs(span) >= 360
        val sign = if (span > 0) 1 else -1
        var left = abs(span); var at = start
        var t0 = Math.toRadians(at)
        o.add(short(px(x + r * cos(t0), y + r * sin(t0))), up(py(x + r * cos(t0), y + r * sin(t0))))
        while (left > 1e-9) {
            val step = min(90.0, left)
            at += step * sign; left -= step
            val t1 = Math.toRadians(at); val k = 4.0 / 3 * tan((t1 - t0) / 4) * r
            val ax = x + r * cos(t0); val ay = y + r * sin(t0); val dx = x + r * cos(t1); val dy = y + r * sin(t1)
            val bx = ax - k * sin(t0); val by = ay + k * cos(t0); val cx = dx + k * sin(t1); val cy = dy - k * cos(t1)
            curve(o, short(px(ax, ay)), up(py(ax, ay)), short(px(bx, by)), up(py(bx, by)), short(px(cx, cy)), up(py(cx, cy)), short(px(dx, dy)), up(py(dx, dy)), 0)
            t0 = t1
        }
        if (whole) o.n--   // остання точка — та сама, що перша
    }
    private fun curve(o: Outline, ax: Double, ay: Double, bx: Double, by: Double, cx: Double, cy: Double, dx: Double, dy: Double, depth: Int) {
        val bend = max(max(abs(ax - 2 * bx + cx), abs(bx - 2 * cx + dx)), max(abs(ay - 2 * by + cy), abs(by - 2 * cy + dy)))
        if (bend <= FLAT || depth > 12) return o.add(dx, dy)
        val ex = (ax + bx) / 2; val ey = (ay + by) / 2; val mx = (bx + cx) / 2; val my = (by + cy) / 2; val hx = (cx + dx) / 2; val hy = (cy + dy) / 2
        val fx = (ex + mx) / 2; val fy = (ey + my) / 2; val gx = (mx + hx) / 2; val gy = (my + hy) / 2
        val x = (fx + gx) / 2; val y = (fy + gy) / 2
        curve(o, ax, ay, ex, ey, fx, fy, x, y, depth + 1)
        curve(o, x, y, gx, gy, hx, hy, dx, dy, depth + 1)
    }

    /**
     * Площа кожного пікселя всередині контуру. Як в iOS: усе в цілих числах із кроком 1/4096, вісь y — знизу вгору,
     * нахил краю відкинуто до 1/4096, перехід у сусідній піксель береться з оберненого нахилу; рядки ріжуться висотами всіх вершин.
     */
    private fun clip(outline: Outline) {
        val p = outline.cut(false, 0.0, 1).cut(false, width.toDouble(), -1).cut(true, 0.0, 1).cut(true, height.toDouble(), -1)
        val n = p.n
        if (n < 3) return clip(0, 0, 0, 0, ByteArray(0))
        val px = IntArray(n) { floor(p.x[it] * ONE + 0.5).toInt() }; val py = IntArray(n) { floor((height - p.y[it]) * ONE + 0.5).toInt() }
        val x0 = px.min() shr BITS; val x1 = min(width, (px.max() + ONE - 1) shr BITS)
        val low = py.min() shr BITS; val high = min(height, (py.max() + ONE - 1) shr BITS)
        val w = x1 - x0
        if (w <= 0 || high <= low) return clip(0, 0, 0, 0, ByteArray(0))
        val levels = py.copyOf().apply { sort() }
        // зміна покриття в рядку зліва направо, подвоєна площа
        val sum = IntArray((w + 2) * (high - low))
        // відрізки в рядках, розрізаних вершиною: їх рахуємо парами «лівий — правий край»
        var cuts = IntArray(64); var count = 0
        /** Один край у межах одного рядка; `other`, `end` — пікселі правого краю цієї ж пари */
        fun piece(i: Int, y: Int, h: Int, from: Int, to: Int, opens: Boolean, other: Int, end: Int) {
            val j = if (i + 1 == n) 0 else i + 1
            val sign = if (py[i] < py[j]) 1 else -1
            val a = if (sign > 0) i else j; val b = if (sign > 0) j else i
            val dx = (px[b] - px[a]).toLong(); val back = if (dx == 0L) 0L else ((py[b] - py[a]).toLong() shl BITS) / dx
            val at = ((y shr BITS) - low) * (w + 2) - x0
            val first = min(from, to) shr BITS; var last = max(from, to) shr BITS
            if (to > from && to and (ONE - 1) == 0) last--   // лише торкнувся межі — у сусідній піксель не перейшов
            var u = 0; var x = from
            var cell = if (to > from) first else last
            val way = if (to > from) 1 else -1
            for (step in first..last) {
                val edge = if (step == last) to else (if (way > 0) cell + 1 else cell) shl BITS
                val v = if (step == last) h else py[a] - y + ((edge - px[a]) * back shr BITS).toInt()
                var area = (v - u) * (((cell + 1) shl (BITS + 1)) - x - edge)
                // iOS відкидає дріб прямокутника ліворуч від кінця відрізка, якщо правого краю в цьому пікселі немає
                if (opens && (cell < other || cell > end)) area += 2 * (v * (edge - (cell shl BITS)) and ONE - 1)
                area *= sign
                val c = min(cell, x1)
                sum[at + c] += area; sum[at + c + 1] += (v - u) * sign * (2 * ONE) - area
                u = v; x = edge; cell += way
            }
        }
        for (i in 0 until n) {
            val j = if (i + 1 == n) 0 else i + 1
            if (py[i] == py[j]) continue
            val a = if (py[i] < py[j]) i else j; val b = if (a == i) j else i
            val slope = ((px[b] - px[a]).toLong() shl BITS) / (py[b] - py[a])
            var y = py[a]; var level = 0
            var from = px[a]
            while (y < py[b]) {
                while (level < n && levels[level] <= y) level++
                var next = min(py[b], ((y shr BITS) + 1) shl BITS)
                if (level < n) next = min(next, levels[level])
                val to = px[a] + ((next - py[a]) * slope shr BITS).toInt()
                if (next - y == ONE) piece(i, y, ONE, from, to, false, 0, 0)
                else {
                    if (count + 5 > cuts.size) cuts = cuts.copyOf(count * 2)
                    cuts[count] = i; cuts[count + 1] = y; cuts[count + 2] = next - y; cuts[count + 3] = from; cuts[count + 4] = to; count += 5
                }
                from = to; y = next
            }
        }
        // рядок, далі зліва направо, далі номер відрізка
        val order = LongArray(count / 5) { k -> (cuts[k * 5 + 1].toLong() shl 40) or ((cuts[k * 5 + 3] + cuts[k * 5 + 4]).toLong() shl 16) or k.toLong() }
        order.sort()
        var turn = 0; var left = 0
        for (k in order.indices) {
            val c = (order[k] and 0xFFFF).toInt() * 5
            val i = cuts[c]
            val opens = turn == 0
            if (opens) left = c
            turn += if (py[i] < py[if (i + 1 == n) 0 else i + 1]) 1 else -1
            if (turn == 0) {
                val l = left
                piece(cuts[l], cuts[l + 1], cuts[l + 2], cuts[l + 3], cuts[l + 4], true, min(cuts[c + 3], cuts[c + 4]) shr BITS, max(cuts[c + 3], cuts[c + 4]) shr BITS)
            }
            if (!opens) piece(i, cuts[c + 1], cuts[c + 2], cuts[c + 3], cuts[c + 4], false, 0, 0)
        }
        val y0 = height - high
        val m = ByteArray(w * (high - low))
        for (y in 0 until high - low) {
            var c = 0; val at = (high - low - 1 - y) * (w + 2)
            for (x in 0 until w) { c += sum[at + x]; m[y * w + x] = min(255, abs(c) shr (2 * BITS + 1 - 8)).toByte() }
        }
        clip(x0, y0, x1, height - low, m)
    }

    // MARK: Малювання

    /** Заливка прямокутника одним кольором (0xRRGGBB), без повороту й вирізів */
    fun fill(rgb: Int, w: Double, h: Double) {
        val c = 0xFF000000.toInt() or rgb
        val cx = shares(s.e, s.a * w + s.e, width); val cy = shares(s.f, s.d * h + s.f, height)
        touched.add(0, 0, width, height)
        val full = cx.count { it == 256 }.let { n -> if (cx[0] == 256) n else 0 }
        for (y in 0 until height) {
            if (cy[y] == 256) pixels.fill(c, y * width, y * width + full)
            for (x in (if (cy[y] == 256) full else 0) until width) {
                val q = cx[x] * cy[y] * 255 shr 16
                if (q > 0) { val i = y * width + x; pixels[i] = over(pixels[i], times(c, q)) }
            }
        }
    }

    // рядок джерела після змішування по вертикалі (з порожнім місцем з обох боків) і точки кожного стовпця полотна
    private var row = LongArray(0)
    private var near = IntArray(0)
    private var far = IntArray(0)
    private var kind = IntArray(0)

    /** Картинка лівим верхнім кутом у точці (x, y) */
    fun draw(p: Pixels, x: Double, y: Double) {
        val left = s.a * x + s.c * y + s.e; val top = s.b * x + s.d * y + s.f
        val v = p.visible
        if (v.empty) return
        if (s.b != 0.0 || s.c != 0.0 || s.a <= 0 || s.d <= 0) return turned(p, left, top)
        val src = p.argb; val w = p.width; val h = p.height
        val right = left + w * s.a; val bottom = top + h * s.d
        // видимі пікселі й по одному сусідньому, який береться для змішування; похибка обчислень не додає порожнього рядка
        val area = bounds(max(floor(left + EPS), floor(left + (v.x0 - 1) * s.a)), max(floor(top + EPS), floor(top + (v.y0 - 1) * s.d)),
            min(ceil(right - EPS), ceil(left + (v.x1 + 1) * s.a)), min(ceil(bottom - EPS), ceil(top + (v.y1 + 1) * s.d)))
        if (area.empty) return
        touched.add(area.x0, area.y0, area.x1, area.y1)
        if (measuring) return
        val x0 = area.x0; val n = area.x1 - x0; val clip = s.clip
        if (near.size < n) { near = IntArray(n); far = IntArray(n); kind = IntArray(n) }
        if (row.size < w + 2) row = LongArray(w + 2)
        val near = near; val far = far; val kind = kind; val row = row; val out = pixels
        for (i in 0 until n) {
            val t = tap((x0 + i + 0.5 - left) / s.a); val k = t shr 5; val o = t and 16
            near[i] = (if (o == 0) k else k + 1).coerceIn(0, w - 1); far[i] = (if (o == 0) k + 1 else k).coerceIn(0, w - 1); kind[i] = t and 15
        }
        // частково зайнятими бувають лише крайні пікселі
        val l = share(left, right, x0); val r = share(left, right, area.x1 - 1)
        for (oy in area.y0 until area.y1) {
            val t = tap((oy + 0.5 - top) / s.d)
            val y0 = (t shr 5).coerceIn(0, h - 1); val y1 = ((t shr 5) + 1).coerceIn(0, h - 1)
            val a = if (t and 16 == 0) y0 else y1; val b = if (t and 16 == 0) y1 else y0
            // видима частина двох рядків джерела; рядок із вагою 0 не потрібен
            var from = p.spans[a * 2]; var to = p.spans[a * 2 + 1]; val g = t and 15
            if (g != 0) {
                val bl = p.spans[b * 2]; val br = p.spans[b * 2 + 1]
                if (br > bl) { if (to > from) { from = min(from, bl); to = max(to, br) } else { from = bl; to = br } }
            }
            if (to <= from) continue
            row[from] = 0; row[to + 1] = 0
            if (g == 0) for (i in from until to) row[i + 1] = wide(src[a * w + i])
            else for (i in from until to) { val c = src[a * w + i]; val e = src[b * w + i]; row[i + 1] = if (c == e) wide(c) else blend(wide(c), wide(e), g) }
            // стовпці полотна, яким ці точки потрібні
            var i = (floor((from - 1) * s.a + left).toInt() - x0 - 1).coerceIn(0, n)
            var end = (ceil((to + 1) * s.a + left).toInt() - x0 + 1).coerceIn(0, n)
            while (i < end && near[i] < from && far[i] < from) i++
            while (end > i && near[end - 1] >= to && far[end - 1] >= to) end--
            val cy = share(top, bottom, oy); val whole = part(cy)
            val o = oy * width + x0; val m = if (clip == null) 0 else clip.row(oy) + x0
            while (i < end) {
                val c0 = row[near[i] + 1]; val c1 = row[far[i] + 1]
                if (c0 or c1 != 0L) {
                    var c = if (c0 == c1) c0 else blend(c0, c1, kind[i])
                    var cover = if (i == 0) part(l * cy) else if (i == n - 1) part(r * cy) else whole
                    if (clip != null) cover = cover * (clip.mask[m + i].toInt() and 0xFF) / 255
                    if (cover != 255) c = dim(c, cover)
                    out[o + i] = put(out[o + i], c)
                }
                i++
            }
        }
    }

    /** Цілий прямокутник у межах вирізу й дозволеного місця */
    private fun bounds(x0: Double, y0: Double, x1: Double, y1: Double): Area {
        val c = s.clip
        return Area(max(max(limit.x0, c?.x0 ?: 0), x0.toInt()), max(max(limit.y0, c?.y0 ?: 0), y0.toInt()), min(min(limit.x1, c?.x1 ?: width), x1.toInt()), min(min(limit.y1, c?.y1 ?: height), y1.toInt()))
    }

    /** Те саме з поворотом: край згладжується на ширину пікселя полотна в картинці */
    private fun turned(p: Pixels, e: Double, f: Double) {
        val src = p.argb; val w = p.width; val h = p.height; val see = p.visible
        // Прямокутник, у який вписано картинку: пікселів поза ним iOS не малює, а вузьку смужку до 1/256 пікселя відкидає
        val x0 = e + min(0.0, s.a * w) + min(0.0, s.c * h); val x1 = e + max(0.0, s.a * w) + max(0.0, s.c * h)
        val y0 = f + min(0.0, s.b * w) + min(0.0, s.d * h); val y1 = f + max(0.0, s.b * w) + max(0.0, s.d * h)
        // Матриця в iOS — звичайної точності, а місце рахується від кута цього прямокутника
        val a = s.a.toFloat().toDouble(); val b = s.b.toFloat().toDouble(); val c = s.c.toFloat().toDouble(); val d = s.d.toFloat().toDouble()
        val det = a * d - b * c
        if (det == 0.0) return
        val ox0 = floor(x0); val oy0 = floor(y0); val dx = (e - ox0).toFloat().toDouble(); val dy = (f - oy0).toFloat().toDouble()
        val l = see.x0 - 1; val r = see.x1 + 1; val t = see.y0 - 1; val m = see.y1 + 1
        val area = bounds(
            max(floor(x0 + SLIVER), e + min(a * l, a * r) + min(c * t, c * m) - 1), max(floor(y0 + SLIVER), f + min(b * l, b * r) + min(d * t, d * m) - 1),
            min(ceil(x1 - SLIVER), e + max(a * l, a * r) + max(c * t, c * m) + 1), min(ceil(y1 - SLIVER), f + max(b * l, b * r) + max(d * t, d * m) + 1))
        touched.add(area.x0, area.y0, area.x1, area.y1)
        if (measuring) return
        val clip = s.clip
        // Місце на картинці — з 25 двійковими знаками після коми, крок уздовж рядка — із 32, щоб похибка не накопичувалась.
        // Слід пікселя — із 23; повне покриття — 32768 по горизонталі й 32767 по вертикалі
        val su = floor(FOOT * abs(det) / (abs(d) + abs(c)) + 0.5).toLong(); val sv = floor(FOOT * abs(det) / (abs(a) + abs(b)) + 0.5).toLong()
        val ux = floor(d / det * FINER + 0.5).toLong(); val vx = floor(-b / det * FINER + 0.5).toLong()
        val wide = w.toLong() shl 25; val high = h.toLong() shl 25
        for (oy in area.y0 until area.y1) {
            val px = 0.5 - dx; val py = oy - oy0 + 0.5 - dy; val skip = ox0.toLong()
            val u0 = floor((d * px - c * py) / det * FINER + 0.5).toLong() - skip * ux + HALF; val v0 = floor((a * py - b * px) / det * FINER + 0.5).toLong() - skip * vx + HALF
            // частина рядка, де картинка є
            var from = area.x0; var to = area.x1
            fun narrow(start: Long, step: Long, low: Long, high: Long) {
                if (step == 0L) { if (start < low || start > high) to = from; return }
                val p = (low - start).toDouble() / step; val q = (high - start).toDouble() / step
                from = max(from.toDouble(), ceil(min(p, q))).toInt(); to = min(to.toDouble(), floor(max(p, q)) + 1).toInt()
            }
            narrow(u0, ux, l.toLong() shl 32, r.toLong() shl 32); narrow(v0, vx, t.toLong() shl 32, m.toLong() shl 32)
            var ut = u0 + from * ux; var vt = v0 + from * vx
            val line = oy * width; val hole = clip?.row(oy) ?: 0
            for (ox in from until to) {
                val u = ut shr 7; val v = vt shr 7
                ut += ux; vt += vx
                val iu = min(32768L, (min(u, wide - u) * su shr 33) + 16384); val iv = min(32767L, (min(v, high - v) * sv shr 33) + 16384)
                if (iu <= 0 || iv <= 0) continue
                val tu = spot(u); val tv = spot(v)
                val i0 = (tu shr 5).coerceIn(0, w - 1); val i1 = ((tu shr 5) + 1).coerceIn(0, w - 1)
                val j0 = (tv shr 5).coerceIn(0, h - 1) * w; val j1 = ((tv shr 5) + 1).coerceIn(0, h - 1) * w
                val p00 = src[j0 + i0]; val p10 = src[j1 + i0]; val p01 = src[j0 + i1]; val p11 = src[j1 + i1]
                if (p00 or p10 or p01 or p11 == 0) continue
                var q: Long
                if (p00 == p10 && p00 == p01 && p00 == p11) q = wide(p00)
                else {
                    val down = tv and 16 == 0; val g = tv and 15
                    val c0 = if (down) blend(wide(p00), wide(p10), g) else blend(wide(p10), wide(p00), g)
                    val c1 = if (down) blend(wide(p01), wide(p11), g) else blend(wide(p11), wide(p01), g)
                    q = if (tu and 16 == 0) blend(c0, c1, tu and 15) else blend(c1, c0, tu and 15)
                }
                var cover = min(255, (iu * iv shr 22).toInt())
                if (clip != null) cover = cover * (clip.mask[hole + ox].toInt() and 0xFF) / 255
                if (cover != 255) q = dim(q, cover)
                pixels[line + ox] = put(pixels[line + ox], q)
            }
        }
    }

    /** Готовий шматок полотна (текст) у межах `at` */
    fun overlay(argb: IntArray, at: Area) {
        val a = bounds(at.x0.toDouble(), at.y0.toDouble(), at.x1.toDouble(), at.y1.toDouble())
        touched.add(a.x0, a.y0, a.x1, a.y1)
        if (measuring) return
        val clip = s.clip
        for (y in a.y0 until a.y1) for (x in a.x0 until a.x1) {
            var v = argb[(y - at.y0) * (at.x1 - at.x0) + x - at.x0]
            if (v == 0) continue
            if (clip != null) v = times(v, clip.mask[clip.row(y) + x].toInt() and 0xFF)
            val i = y * width + x
            pixels[i] = over(pixels[i], v)
        }
    }

    companion object {
        private const val M = 0x00FF00FF
        private const val EPS = 1e-6
        /** Крок і місце на повернутій картинці: 1/2^32; половина 1/2^25 — для заокруглення */
        private const val FINER = 4294967296.0
        private const val HALF = 64L
        private const val FOOT = 8388608.0
        private const val SLIVER = 1.0 / 256
        /** Точність країв вирізу: 1/4096 пікселя */
        private const val BITS = 12
        private const val ONE = 1 shl BITS
        /** Найбільший вигин кривої (друга різниця її точок), який iOS ще вважає прямою */
        private const val FLAT = 1.0 / 15
        /** Дробова частина сторони, яку враховує iOS: 15 бітів */
        private const val FINE = 32768.0
        /** Вага сусідньої точки (з 16) за місцем із кроком 1/8; +16 — головна з двох точок друга, а сусідня — перша */
        private val STEP = intArrayOf(0, 1, 2, 4, 8, 20, 18, 17)
        private fun tap(at: Double): Int {
            val p = at - 0.5 + EPS
            val q = floor(p * 8 + 0.5).toInt()
            return ((q shr 3) shl 5) or if (q and 7 == 4 && p - floor(p) >= 0.5) 24 else STEP[q and 7]
        }
        /** Те саме, що tap(), для місця в частках 1/2^25 */
        private fun spot(at: Long): Int {
            val p = at - (1L shl 24)
            val q = (p + (1L shl 21) shr 22).toInt()
            return ((q shr 3) shl 5) or if (q and 7 == 4 && p and (1L shl 24) != 0L) 24 else STEP[q and 7]
        }

        // Чотири частини кольору в одному числі, по 16 бітів на кожну: одна дія замість чотирьох
        private const val WIDE = 0x00FF00FF00FF00FFL
        private fun wide(c: Int): Long = (c and M).toLong() or (((c ushr 8) and M).toLong() shl 32)
        private fun blend(a: Long, b: Long, w: Int): Long = a - ((a * w ushr 4) and WIDE) + ((b * w ushr 4) and WIDE)
        /** × c / 255 */
        private fun dim(v: Long, c: Int): Long { val t = v * c + 0x0080008000800080L; return ((t + ((t ushr 8) and WIDE)) ushr 8) and WIDE }
        /** Кольору `v` поверх `under` */
        private fun put(under: Int, v: Long): Int {
            val a = (v ushr 48).toInt()
            val c = if (a == 255 || under == 0) v else v + dim(wide(under), 255 - a)
            return c.toInt() or ((c ushr 24).toInt() and 0xFF00FF00.toInt())
        }

        private fun div255(t: Int) = (t + 128 + ((t + 128) shr 8)) shr 8
        /** Усі чотири частини кольору × c / 255 */
        private fun times(v: Int, c: Int): Int {
            if (c == 255 || v == 0) return v
            val lo = (v and M) * c + 0x00800080
            val hi = ((v ushr 8) and M) * c + 0x00800080
            return ((lo + ((lo ushr 8) and M) ushr 8) and M) or ((hi + ((hi ushr 8) and M)) and 0xFF00FF00.toInt())
        }
        private fun over(under: Int, v: Int): Int { val a = v ushr 24; return if (a == 255 || under == 0) v else v + times(under, 255 - a) }

        private fun share(from: Double, to: Double, i: Int): Double = floor((min(i + 1.0, to) - max(i.toDouble(), from)).coerceIn(0.0, 1.0) * FINE + EPS) / FINE
        private fun part(cover: Double): Int = min(255, floor(cover * 256 + 1e-9).toInt())

        /** Кольори ARGB множаться на прозорість */
        fun premultiply(px: IntArray, count: Int) { for (i in 0 until count) { val c = px[i]; px[i] = times(c or 0xFF000000.toInt(), c ushr 24) } }
    }
}
