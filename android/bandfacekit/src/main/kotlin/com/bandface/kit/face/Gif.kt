// SPDX-License-Identifier: LicenseRef-BandFace
// Анімоване прев'ю — той самий файл, що в iOS (GIFEncoder.swift): спільна палітра на всі кадри, перший кадр цілий, далі лише
// прямокутник змін, де незмінні пікселі прозорі. Справжній цикл анімації записано в коментар «BFC=<мс>».
package com.bandface.kit.face

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.launch
import java.io.ByteArrayOutputStream
import java.util.concurrent.atomic.AtomicInteger
import kotlin.math.min

/** `base` — спільне для всіх `count` кадрів тло: кадр відрізняється від нього лише в одному прямокутнику */
class GifEncoder(private val width: Int, private val height: Int, private val base: IntArray, private val count: Int) {
    private class Frame(val area: Sheet.Area, val bins: ShortArray, val ms: Int)

    private val histogram = Histogram()
    init { histogram.add(base, width, Sheet.Area(0, 0, width, height), count) }
    private val frames = arrayOfNulls<Frame>(count)

    /** Кадр номер `n`: `area` — де він може відрізнятися від `base`. Можна викликати з кількох потоків, порядок довільний */
    fun add(n: Int, argb: IntArray, area: Sheet.Area, ms: Int) {
        val bins = ShortArray(area.size); var o = 0
        for (y in area.y0 until area.y1) for (i in y * width + area.x0 until y * width + area.x1) bins[o++] = Histogram.bin(argb[i]).toShort()
        synchronized(histogram) {
            histogram.add(base, width, area, -1)
            histogram.add(argb, width, area, 1)
            frames[n] = Frame(area, bins, ms)
        }
    }

    /** Файл більший за межу — менше кольорів (255 → 192 → 128 → 96 → 64) */
    suspend fun encode(cycleMs: Int, budget: Int = 480 shl 10): ByteArray {
        for (colors in intArrayOf(255, 192, 128, 96)) write(colors, cycleMs, budget)?.let { return it }
        return write(64, cycleMs, Int.MAX_VALUE)!!
    }

    private val packers = arrayOfNulls<Lzw>(cores)
    private class Part(val x: Int, val y: Int, val w: Int, val h: Int, val px: ByteArray, var ms: Int, val clear: Boolean)

    /** null — вже більше за `budget`, далі не пишемо */
    private suspend fun write(colors: Int, cycleMs: Int, budget: Int): ByteArray? {
        val (palette, map) = histogram.palette(colors)
        val parts = ArrayList<Part>(count)
        val under = ByteArray(base.size) { map[Histogram.bin(base[it])] }
        fun put(f: Frame, to: ByteArray) {
            var i = 0
            for (y in f.area.y0 until f.area.y1) for (o in y * width + f.area.x0 until y * width + f.area.x1) to[o] = map[f.bins[i++].toInt()]
        }
        var prev = under.copyOf().also { put(frames[0]!!, it) }
        var last = frames[0]!!.area   // де `prev` відрізняється від `under`
        var pending = Part(0, 0, width, height, prev.copyOf(), frames[0]!!.ms, false)
        var cur = under.copyOf()
        var dirty = Sheet.Area()    // де `cur` відрізняється від `under`
        for (fi in 1 until count) {
            val f = frames[fi]!!
            for (y in dirty.y0 until dirty.y1) System.arraycopy(under, y * width + dirty.x0, cur, y * width + dirty.x0, dirty.x1 - dirty.x0)
            put(f, cur)
            val look = last.copy().apply { add(f.area.x0, f.area.y0, f.area.x1, f.area.y1) }
            val d = Sheet.Area()
            for (y in look.y0 until look.y1) {
                val at = y * width
                var l = look.x0; while (l < look.x1 && cur[at + l] == prev[at + l]) l++
                if (l == look.x1) continue
                var r = look.x1; while (cur[at + r - 1] == prev[at + r - 1]) r--
                d.add(l, y, r, y + 1)
            }
            if (d.empty) { pending.ms += f.ms; dirty = f.area; continue }   // кадр не змінився — довше показуємо попередній
            parts.add(pending)
            val w = d.x1 - d.x0; val h = d.y1 - d.y0
            val sub = ByteArray(w * h)
            for (y in 0 until h) for (x in 0 until w) { val i = (d.y0 + y) * width + d.x0 + x; sub[y * w + x] = if (cur[i] != prev[i]) cur[i] else TRANSPARENT.toByte() }
            pending = Part(d.x0, d.y0, w, h, sub, f.ms, true)
            val old = prev; prev = cur; cur = old
            dirty = last; last = f.area
        }
        parts.add(pending)
        // Кадри стискаються окремо, на кількох ядрах; щойно разом вони більші за межу, далі не стискаємо
        val packed = arrayOfNulls<ByteArray>(parts.size)
        val turn = AtomicInteger(); val size = AtomicInteger()
        coroutineScope {
            repeat(min(cores, parts.size)) { core ->
                launch(Dispatchers.Default) {
                    val lzw = packers[core] ?: Lzw().also { packers[core] = it }
                    while (size.get() <= budget) {
                        val n = turn.getAndIncrement()
                        if (n >= parts.size) break
                        packed[n] = lzw.encode(parts[n].px).also { size.addAndGet(it.size) }
                    }
                }
            }
        }
        if (size.get() > budget) return null
        val b = ByteArrayOutputStream(size.get() + size.get() / 200 + 2048)
        fun u16(v: Int) { b.write(v and 255); b.write(v shr 8 and 255) }
        fun bytes(vararg v: Int) = v.forEach { b.write(it) }
        b.write("GIF89a".toByteArray()); u16(width); u16(height)
        bytes(0xF7, 0, 0)
        b.write(palette)
        bytes(0x21, 0xFF, 0x0B); b.write("NETSCAPE2.0".toByteArray()); bytes(3, 1, 0, 0, 0)
        val c = "BFC=$cycleMs".toByteArray()
        bytes(0x21, 0xFE, c.size); b.write(c); b.write(0)

        for ((n, f) in parts.withIndex()) {
            bytes(0x21, 0xF9, 4, (1 shl 2) or (if (f.clear) 1 else 0))
            u16(maxOf(2, (f.ms + 5) / 10)); b.write(if (f.clear) TRANSPARENT else 0); b.write(0)
            b.write(0x2C); u16(f.x); u16(f.y); u16(f.w); u16(f.h); b.write(0)
            b.write(8)
            val lz = packed[n]!!
            var i = 0
            while (i < lz.size) { val k = minOf(255, lz.size - i); b.write(k); b.write(lz, i, k); i += k }
            b.write(0)
        }
        b.write(0x3B)
        return if (b.size() > budget) null else b.toByteArray()
    }

    /** Мінімальний код 8 біт; таблиця з «поколіннями» очищується без перезапису */
    private class Lzw {
        private val table = IntArray(4096 * 256)
        private var gen = 0
        fun encode(px: ByteArray): ByteArray {
            val out = ByteArrayOutputStream(px.size / 2)
            var acc = 0; var bits = 0
            fun emit(code: Int, size: Int) { acc = acc or (code shl bits); bits += size; while (bits >= 8) { out.write(acc and 255); acc = acc ushr 8; bits -= 8 } }
            gen++
            var size = 9; var next = 258
            emit(256, size)
            var prefix = px[0].toInt() and 255
            for (i in 1 until px.size) {
                val k = px[i].toInt() and 255
                val slot = (prefix shl 8) or k
                val e = table[slot]
                if (e ushr 12 == gen) { prefix = e and 4095; continue }
                emit(prefix, size)
                if (next < 4096) {
                    table[slot] = (gen shl 12) or next
                    next++
                    if (next > (1 shl size) && size < 12) size++
                } else {
                    emit(256, size)
                    gen++; size = 9; next = 258
                }
                prefix = k
            }
            emit(prefix, size)
            emit(257, size)
            if (bits > 0) out.write(acc and 255)
            return out.toByteArray()
        }
    }

    companion object {
        internal const val TRANSPARENT = 255
        /** Скільки ядер працює над анімацією: решта — для екрана */
        val cores = (Runtime.getRuntime().availableProcessors() / 2).coerceIn(1, 4)
    }
}

/** Читає файл `GifEncoder`: кадри розпаковуються по порядку, у пам'яті лише поточний */
class GifReader(private val data: ByteArray) {
    val width = u16(6)
    val height = u16(8)
    /** Кінець кожного кадру, мс справжнього часу анімації */
    val ends: DoubleArray
    private val starts: IntArray
    /** Номер кольору кожного пікселя розпакованого кадру */
    val pixels = ByteArray(width * height)
    /** Який кадр зараз у `pixels` */
    var frame = -1; private set

    private fun u8(i: Int) = data[i].toInt() and 255
    private fun u16(i: Int) = u8(i) or (u8(i + 1) shl 8)
    fun palette(i: Int) = u8(13 + i)
    private fun skip(from: Int): Int { var i = from; while (u8(i) != 0) i += 1 + u8(i); return i + 1 }

    init {
        require(data.size > 800 && String(data, 0, 6, Charsets.ISO_8859_1) == "GIF89a")
        var i = 13 + 768
        val at = ArrayList<Int>(); val sums = ArrayList<Int>()
        var time = 0; var cycle = 0
        while (u8(i) != 0x3B) when (u8(i)) {
            0x21 -> {
                if (u8(i + 1) == 0xFE) cycle = String(data, i + 3, u8(i + 2), Charsets.ISO_8859_1).removePrefix("BFC=").toInt()
                if (u8(i + 1) == 0xF9) { time += u16(i + 4); at.add(i + 8); sums.add(time) }
                i = skip(i + 2)
            }
            0x2C -> i = skip(i + 11)
            else -> error("GIF")
        }
        require(at.isNotEmpty() && cycle > 0)
        starts = at.toIntArray()
        // затримки у файлі заокруглені до 10 мс — розтягуються на справжній цикл, як в iOS
        ends = DoubleArray(sums.size) { sums[it].toDouble() * cycle / time }
    }

    val count: Int get() = starts.size

    /** Де `pixels` змінилися після останнього `clean` */
    val touched = Sheet.Area()

    /** Розпаковує кадр `n` у `pixels`; проміжні кадри проходяться по дорозі */
    fun seek(n: Int) {
        if (n == frame) return
        if (n < frame) frame = -1
        while (frame < n) { decode(starts[frame + 1]); frame++ }
    }

    private val prefix = ShortArray(4096)
    private val suffix = ByteArray(4096)
    private val stack = ByteArray(4097)

    private fun decode(at: Int) {
        val x0 = u16(at + 1); val y0 = u16(at + 3); val w = u16(at + 5); val h = u16(at + 7)
        touched.add(x0, y0, x0 + w, y0 + h)
        var i = at + 11; var left = u8(i++)
        var acc = 0; var bits = 0; var size = 9; var next = 258; var old = -1; var first = 0
        var x = 0; var o = y0 * width + x0; val end = (y0 + h - 1) * width + x0 + w
        val clear = GifEncoder.TRANSPARENT.toByte()
        val whole = w == width && h == height
        while (left > 0) {
            while (bits < size) {
                if (left == 0) { left = u8(i++); if (left == 0) return }
                acc = acc or (u8(i++) shl bits); bits += 8; left--
            }
            val code = acc and ((1 shl size) - 1)
            acc = acc ushr size; bits -= size
            if (left == 0) left = u8(i++)
            if (code == 256) { size = 9; next = 258; old = -1; if (left == 0) return; continue }
            if (code == 257) return
            var c = code; var top = 0
            if (code >= next) { stack[top++] = first.toByte(); c = old }
            while (c >= 258) { stack[top++] = suffix[c]; c = prefix[c].toInt() }
            first = c
            stack[top++] = c.toByte()
            if (old >= 0 && next < 4096) {
                prefix[next] = old.toShort(); suffix[next] = first.toByte(); next++
                if (next == (1 shl size) && size < 12) size++
            }
            old = code
            while (top > 0) {
                if (o >= end) return
                val v = stack[--top]
                if (whole || v != clear) pixels[o] = v
                o++
                if (++x == w) { x = 0; o += width - w }
            }
        }
    }
}
