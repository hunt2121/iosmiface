// SPDX-License-Identifier: LicenseRef-BandFace
// Анімоване прев'ю — той самий файл, що в iOS (GIFEncoder.swift): спільна палітра на всі кадри, перший кадр цілий, далі лише
// прямокутник змін, де незмінні пікселі прозорі. Справжній цикл анімації записано в коментар «BFC=<мс>».
package com.bandface.kit.face

import java.io.ByteArrayOutputStream

class GifEncoder(private val width: Int, private val height: Int) {
    private val histogram = Histogram()
    private val frames = ArrayList<ShortArray>()
    private val times = ArrayList<Int>()

    fun add(argb: IntArray, ms: Int) { frames.add(histogram.add(argb)); times.add(ms) }

    /** Файл більший за межу — менше кольорів (255 → 192 → 128 → 96 → 64) */
    fun encode(cycleMs: Int, budget: Int = 480 shl 10): ByteArray {
        var best = ByteArray(0)
        for (colors in intArrayOf(255, 192, 128, 96, 64)) {
            best = write(colors, cycleMs)
            if (best.size <= budget) break
        }
        return best
    }

    private class Part(val x: Int, val y: Int, val w: Int, val h: Int, val px: ByteArray, var ms: Int, val clear: Boolean)

    private fun write(colors: Int, cycleMs: Int): ByteArray {
        val (palette, map) = histogram.palette(colors)
        val b = ByteArrayOutputStream(1 shl 18)
        fun u16(v: Int) { b.write(v and 255); b.write(v shr 8 and 255) }
        fun bytes(vararg v: Int) = v.forEach { b.write(it) }
        b.write("GIF89a".toByteArray()); u16(width); u16(height)
        bytes(0xF7, 0, 0)
        b.write(palette)
        bytes(0x21, 0xFF, 0x0B); b.write("NETSCAPE2.0".toByteArray()); bytes(3, 1, 0, 0, 0)
        val c = "BFC=$cycleMs".toByteArray()
        bytes(0x21, 0xFE, c.size); b.write(c); b.write(0)

        val lzw = Lzw()
        fun write(f: Part) {
            bytes(0x21, 0xF9, 4, (1 shl 2) or (if (f.clear) 1 else 0))
            u16(maxOf(2, (f.ms + 5) / 10)); b.write(if (f.clear) TRANSPARENT else 0); b.write(0)
            b.write(0x2C); u16(f.x); u16(f.y); u16(f.w); u16(f.h); b.write(0)
            b.write(8)
            val lz = lzw.encode(f.px)
            var i = 0
            while (i < lz.size) { val n = minOf(255, lz.size - i); b.write(n); b.write(lz, i, n); i += n }
            b.write(0)
        }
        fun indices(f: ShortArray) = ByteArray(f.size) { map[f[it].toInt()] }
        var prev = indices(frames[0])
        var pending = Part(0, 0, width, height, prev, times[0], false)
        for (fi in 1 until frames.size) {
            val cur = indices(frames[fi])
            var x0 = width; var y0 = height; var x1 = -1; var y1 = -1
            for (y in 0 until height) for (x in 0 until width) {
                val i = y * width + x
                if (cur[i] != prev[i]) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; y1 = y }
            }
            if (x1 < 0) { pending.ms += times[fi]; continue }   // кадр не змінився — довше показуємо попередній
            write(pending)
            val w = x1 - x0 + 1; val h = y1 - y0 + 1
            val sub = ByteArray(w * h) { TRANSPARENT.toByte() }
            for (y in 0 until h) for (x in 0 until w) { val i = (y0 + y) * width + x0 + x; if (cur[i] != prev[i]) sub[y * w + x] = cur[i] }
            pending = Part(x0, y0, w, h, sub, times[fi], true)
            prev = cur
        }
        write(pending)
        b.write(0x3B)
        return b.toByteArray()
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

    companion object { internal const val TRANSPARENT = 255 }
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
