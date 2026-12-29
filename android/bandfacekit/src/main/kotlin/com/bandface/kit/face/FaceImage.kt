// SPDX-License-Identifier: LicenseRef-BandFace
// Картинки всередині .bin: стиснення RLE і формати пікселів (як в iOS: FaceCompiler/Codec.swift).
package com.bandface.kit.face

internal fun ByteArray.b(i: Int): Int = if (i in indices) this[i].toInt() and 0xFF else 0

/** Картинка просто у файлі циферблата. Розпаковується лише тоді, коли її справді малюють */
class PackedImage internal constructor(private val b: ByteArray, private val at: Int, private val n: Int, val format: Int, val width: Int, val height: Int) {
    /** Буфер для сирих даних: під час програвання анімації один на всі кадри */
    class Buffer { internal var raw = ByteArray(0) }

    /** Пікселі ARGB (без множення на прозорість). `into` — готовий масив не менше width × height */
    fun argb(into: IntArray = IntArray(width * height), buffer: Buffer = Buffer()): IntArray {
        val count = width * height
        val need = when (format) { RGBA32 -> count * 4; RGB565A8 -> count * 3; else -> 1024 + count }
        var src = b
        var o = at
        var len = n
        if (n >= 8 && isPacked(b, at)) {
            if (buffer.raw.size < need) buffer.raw = ByteArray(need)
            src = buffer.raw; o = 0; len = need
            unpack(b, at + 8, at + n, b.b(at + 4) and 0xF, src, need)
        }
        if (minOf(len, src.size - o) < need) { src = src.copyOfRange(o.coerceIn(0, src.size), (o + len).coerceIn(0, src.size)).copyOf(need); o = 0 }
        when (format) {
            RGBA32 -> for (i in 0 until count) { into[i] = argb(src, o); o += 4 }
            RGB565A8 -> for (i in 0 until count) {
                val v = (src[o].toInt() and 0xFF) or ((src[o + 1].toInt() and 0xFF) shl 8)
                val r = ((v shr 11) * 255 + 15) / 31; val g = (((v shr 5) and 0x3F) * 255 + 31) / 63; val bl = ((v and 0x1F) * 255 + 15) / 31
                into[i] = ((src[o + 2].toInt() and 0xFF) shl 24) or (r shl 16) or (g shl 8) or bl
                o += 3
            }
            else -> {
                val palette = IntArray(256) { argb(src, o + it * 4) }
                o += 1024
                for (i in 0 until count) into[i] = palette[src[o + i].toInt() and 0xFF]
            }
        }
        return into
    }

    companion object {
        const val RGBA32 = 0
        const val RGB565A8 = 6
        const val INDEXED8 = 0x10

        fun formatName(f: Int): String? = when (f) { RGBA32 -> "RGBA32"; RGB565A8 -> "RGB565A8"; INDEXED8 -> "indexed8"; else -> null }

        internal fun isPacked(b: ByteArray, at: Int) = b.b(at) == 0xE0 && b.b(at + 1) == 0x21 && b.b(at + 2) == 0xA5 && b.b(at + 3) == 0x5A

        private fun argb(s: ByteArray, o: Int) = (s[o].toInt() and 0xFF) or ((s[o + 1].toInt() and 0xFF) shl 8) or
            ((s[o + 2].toInt() and 0xFF) shl 16) or ((s[o + 3].toInt() and 0xFF) shl 24)

        /** c & 0x80 — c & 0x7F елементів підряд, інакше один елемент c & 0x7F разів; чого бракує — нулі */
        private fun unpack(b: ByteArray, from: Int, to: Int, elem: Int, out: ByteArray, size: Int) {
            var i = from
            var o = 0
            val end = minOf(to, b.size)
            while (i < end && o < size) {
                val c = b[i++].toInt()
                val bytes = (c and 0x7F) * elem
                val m = minOf(bytes, size - o)
                if (c and 0x80 != 0) {
                    val have = minOf(m, end - i)
                    System.arraycopy(b, i, out, o, have)
                    if (have < m) out.fill(0, o + have, o + m)
                    i += bytes
                } else {
                    if (elem == 1) out.fill(b.b(i).toByte(), o, o + m)
                    else for (k in 0 until m) out[o + k] = b.b(i + k % elem).toByte()
                    i += elem
                }
                o += m
            }
            out.fill(0, minOf(o, size), size)
        }
    }
}
