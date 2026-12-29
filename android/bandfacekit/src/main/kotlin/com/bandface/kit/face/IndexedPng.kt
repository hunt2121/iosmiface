// SPDX-License-Identifier: LicenseRef-BandFace
// Прев'ю у 256 кольорах: та сама палітра (GIFEncoder.indexed) і той самий запис PNG (PNG.encodeIndexed), що в iOS, —
// з однакових пікселів виходить байт у байт однаковий файл.
package com.bandface.kit.face

import java.io.ByteArrayOutputStream
import java.util.zip.Adler32
import java.util.zip.CRC32

/** Гістограма 5-5-5 одного чи кількох кадрів і її медіанний поділ; прозорість не враховується */
class Histogram {
    // на бін два числа поруч: кількість і сума червоного, суми зеленого й синього (по 32 біти);
    // суми — лише молодших 3 бітів, старші відомі з номера біна
    private val sums = LongArray(SIZE * 2)

    /** Додає `times` разів прямокутник кадру шириною `width` */
    fun add(argb: IntArray, width: Int, a: Sheet.Area, times: Int) {
        for (y in a.y0 until a.y1) {
            var i = y * width + a.x0; val end = y * width + a.x1
            while (i < end) {
                // однакові пікселі підряд рахуються разом
                val p = argb[i]; val start = i
                while (i < end && argb[i] == p) i++
                val k = bin(p); val n = (i - start) * times
                sums[k * 2] += (n.toLong() shl 32) + ((p shr 16) and 7) * n
                sums[k * 2 + 1] += ((((p shr 8) and 7) * n).toLong() shl 32) + (p and 7) * n
            }
        }
    }

    /** Палітра RGB на 256 місць (зайняті перші `colors`) і відповідність «бін → номер кольору» */
    fun palette(colors: Int): Pair<ByteArray, ByteArray> {
        // група — відрізок `order`: ділиться навпіл за найширшим каналом, доки не вистачить кольорів
        val count = IntArray(SIZE) { (sums[it * 2] shr 32).toInt() }
        var order = IntArray(SIZE); var used = 0
        for (k in 0 until SIZE) if (count[k] > 0) order[used++] = k
        order = order.copyOf(used)
        val from = IntArray(colors); val to = IntArray(colors); val shift = IntArray(colors); val score = LongArray(colors)
        fun group(g: Int, a: Int, b: Int) {
            from[g] = a; to[g] = b
            var best = -1; var all = 0L
            for (i in a until b) all += count[order[i]]
            for (s in intArrayOf(10, 5, 0)) {
                var lo = 31; var hi = 0
                for (i in a until b) { val v = (order[i] shr s) and 31; if (v < lo) lo = v; if (v > hi) hi = v }
                if (hi - lo > best) { best = hi - lo; shift[g] = s }
            }
            score[g] = if (b - a > 1) best * all else 0
        }
        group(0, 0, used)
        var n = 1
        val spare = IntArray(used); val start = IntArray(33)
        while (n < colors) {
            var g = 0
            for (i in 1 until n) if (score[i] > score[g]) g = i
            if (score[g] <= 0) break
            val a = from[g]; val b = to[g]; val s = shift[g]
            // стале впорядкування за каналом
            start.fill(0)
            for (i in a until b) start[((order[i] shr s) and 31) + 1]++
            for (i in 1..32) start[i] += start[i - 1]
            for (i in a until b) spare[start[(order[i] shr s) and 31]++] = order[i]
            System.arraycopy(spare, 0, order, a, b - a)
            var total = 0L
            for (i in a until b) total += count[order[i]]
            var acc = 0L; var cut = a + 1
            for (i in a until b) { acc += count[order[i]]; if (acc * 2 >= total) { cut = (i + 1).coerceIn(a + 1, b - 1); break } }
            group(g, a, cut); group(n++, cut, b)
        }
        val palette = ByteArray(768); val map = ByteArray(SIZE)
        for (g in 0 until n) {
            var r = 0L; var gr = 0L; var b = 0L; var all = 0L
            for (i in from[g] until to[g]) {
                val k = order[i]; val c = count[k].toLong()
                r += ((k shr 10) and 31) * 8 * c + sums[k * 2].toInt(); gr += ((k shr 5) and 31) * 8 * c + (sums[k * 2 + 1] shr 32); b += (k and 31) * 8 * c + sums[k * 2 + 1].toInt(); all += c; map[k] = g.toByte()
            }
            if (all == 0L) all = 1
            palette[g * 3] = (r / all).toByte(); palette[g * 3 + 1] = (gr / all).toByte(); palette[g * 3 + 2] = (b / all).toByte()
        }
        return palette to map
    }

    companion object {
        private const val SIZE = 32768
        /** Номер біна кольору */
        fun bin(p: Int) = ((p shr 9) and 0x7C00) or ((p shr 6) and 0x3E0) or ((p shr 3) and 31)
    }
}

/** `palette` — 256 кольорів RGB підряд */
class IndexedImage(val width: Int, val height: Int, val indices: ByteArray, val palette: ByteArray) {
    /** Непрозорі пікселі ARGB */
    fun argb(into: IntArray = IntArray(indices.size)): IntArray {
        val c = IntArray(256) { 0xFF000000.toInt() or ((palette[it * 3].toInt() and 0xFF) shl 16) or ((palette[it * 3 + 1].toInt() and 0xFF) shl 8) or (palette[it * 3 + 2].toInt() and 0xFF) }
        for (i in indices.indices) into[i] = c[indices[i].toInt() and 0xFF]
        return into
    }

    fun png(): ByteArray {
        val raw = ByteArray((width + 1) * height)
        for (y in 0 until height) System.arraycopy(indices, y * width, raw, y * (width + 1) + 1, width)
        val out = ByteArrayOutputStream()
        fun be32(v: Int) = byteArrayOf((v ushr 24).toByte(), (v ushr 16).toByte(), (v ushr 8).toByte(), v.toByte())
        out.write(byteArrayOf(0x89.toByte(), 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A))
        fun chunk(type: String, d: ByteArray) {
            val t = type.toByteArray()
            out.write(be32(d.size)); out.write(t); out.write(d)
            out.write(be32(CRC32().apply { update(t); update(d) }.value.toInt()))
        }
        chunk("IHDR", be32(width) + be32(height) + byteArrayOf(8, 3, 0, 0, 0))
        chunk("PLTE", palette)
        chunk("IDAT", deflate(raw))
        chunk("IEND", ByteArray(0))
        return out.toByteArray()
    }

    companion object {
        fun of(argb: IntArray, width: Int, height: Int): IndexedImage {
            val h = Histogram()
            h.add(argb, width, Sheet.Area(0, 0, width, height), 1)
            val (palette, map) = h.palette(256)
            var last = argb[0]; var index = map[Histogram.bin(last)]
            return IndexedImage(width, height, ByteArray(argb.size) { val p = argb[it]; if (p != last) { last = p; index = map[Histogram.bin(p)] }; index }, palette)
        }

        private val LENGTH = intArrayOf(3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258, 259)
        private val LENGTH_BITS = intArrayOf(0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0)
        private val DIST = intArrayOf(1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577, 32768)
        private val DIST_BITS = intArrayOf(0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13)

        // Готові коди: біти вже в порядку запису, довжина коду — у старших бітах
        private fun code(v: Int, len: Int) = (Integer.reverse(v) ushr (32 - len)) or (len shl 24)
        private val SYMBOL = IntArray(286) { v -> when { v <= 143 -> code(0x30 + v, 8); v <= 255 -> code(0x190 + v - 144, 9); v <= 279 -> code(v - 256, 7); else -> code(0xC0 + v - 280, 8) } }
        /** Довжина збігу 3…258 разом із додатковими бітами */
        private val RUN = IntArray(259) { l ->
            if (l < 3) 0 else { var j = 0; while (l > LENGTH[j + 1] - 1) j++
                val s = SYMBOL[j + 257]; val n = s ushr 24
                (s and 0xFFFFFF) or ((l - LENGTH[j]) shl n) or ((n + LENGTH_BITS[j]) shl 24) }
        }
        private val STEP = IntArray(30) { code(it, 5) }

        /** Стиснення stb_image_write, якість 8 (стандартний Deflater дав би інші байти) */
        private fun deflate(d: ByteArray): ByteArray {
            val n = d.size
            // найдовший запис — 9 біт на байт
            val out = ByteArray(n + n / 8 + 16); var size = 2
            out[0] = 0x78; out[1] = 0x5E
            var bits = 0L; var have = 0
            fun add(v: Int, len: Int) {
                bits = bits or (v.toLong() shl have); have += len
                while (have >= 8) { out[size++] = bits.toByte(); bits = bits ushr 8; have -= 8 }
            }
            fun coded(c: Int) = add(c and 0xFFFFFF, c ushr 24)
            fun symbol(v: Int) = coded(SYMBOL[v])
            fun hash(i: Int): Int {
                var h = (d[i].toInt() and 0xFF) + ((d[i + 1].toInt() and 0xFF) shl 8) + ((d[i + 2].toInt() and 0xFF) shl 16)
                h = h xor (h shl 3); h += h ushr 5; h = h xor (h shl 4); h += h ushr 17; h = h xor (h shl 25); h += h ushr 6
                return h and 16383
            }
            fun same(a: Int, b: Int, limit: Int): Int { val m = minOf(limit, 258); var i = 0; while (i < m && d[a + i] == d[b + i]) i++; return i }
            add(1, 1); add(1, 2)
            val table = IntArray(16384 * 16); val used = IntArray(16384)
            var i = 0
            while (i < n - 3) {
                var h = hash(i)
                var best = 3; var at = -1
                val most = minOf(n - i, 258)
                // від найближчого: з однаково довгих збігів береться він
                for (t in used[h] - 1 downTo 0) {
                    val p = table[h * 16 + t]
                    if (p <= i - 32768) break
                    if (at >= 0 && (best == most || d[p + best] != d[i + best])) { if (best == most) break; continue }
                    val l = same(p, i, n - i)
                    if (l > best || (at < 0 && l == best)) { best = l; at = p }
                }
                if (used[h] == 16) { System.arraycopy(table, h * 16 + 8, table, h * 16, 8); used[h] = 8 }
                table[h * 16 + used[h]++] = i
                if (at >= 0) {
                    h = hash(i + 1)
                    if (best < minOf(n - i - 1, 258)) for (t in used[h] - 1 downTo 0) {
                        val p = table[h * 16 + t]
                        if (p <= i - 32767) break
                        if (d[p + best] == d[i + 1 + best] && same(p, i + 1, n - i - 1) > best) { at = -1; break }
                    }
                }
                if (at >= 0) {
                    val dist = i - at
                    coded(RUN[best])
                    // відстані йдуть парами: степінь двійки і його половина зверху
                    val e = dist - 1; val top = 31 - Integer.numberOfLeadingZeros(e or 1)
                    val j = if (e < 2) e else top * 2 + ((e shr (top - 1)) and 1)
                    coded(STEP[j])
                    if (DIST_BITS[j] != 0) add(dist - DIST[j], DIST_BITS[j])
                    i += best
                } else { symbol(d[i].toInt() and 0xFF); i++ }
            }
            while (i < n) { symbol(d[i].toInt() and 0xFF); i++ }
            symbol(256)
            while (have != 0) add(0, 1)
            var res = out
            if (size > n + 2 + ((n + 32766) / 32767) * 5) {
                res = ByteArray(n + 2 + ((n + 32766) / 32767) * 5 + 4); size = 2
                res[0] = 0x78; res[1] = 0x5E
                var j = 0
                while (j < n) {
                    val b = minOf(n - j, 32767)
                    for (v in intArrayOf(if (n - j == b) 1 else 0, b, b shr 8, b.inv(), b.inv() shr 8)) res[size++] = v.toByte()
                    System.arraycopy(d, j, res, size, b); size += b; j += b
                }
            }
            val sum = Adler32().apply { update(d) }.value.toInt()
            for (s in intArrayOf(24, 16, 8, 0)) res[size++] = (sum ushr s).toByte()
            return res.copyOf(size)
        }
    }
}
