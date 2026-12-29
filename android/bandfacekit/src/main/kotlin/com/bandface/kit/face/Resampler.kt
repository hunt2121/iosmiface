// SPDX-License-Identifier: LicenseRef-BandFace
// Масштабування картинок так, як це робить iOS (Core Graphics, висока якість), щоб прев'ю збігалися з iOS.
// Виміряно за прев'ю, намальованими на iPhone: місце пікселя береться з кроком 1/8 пікселя джерела, дві сусідні точки
// змішуються вагами 0, 1/16, 1/8, 1/4, 1/2, 3/4, 7/8, 15/16; спершу по вертикалі, потім по горизонталі;
// крайні пікселі множаться на частку пікселя, яку картинка справді займає.
package com.bandface.kit.face

import kotlin.math.ceil
import kotlin.math.floor
import kotlin.math.max
import kotlin.math.min

class Resampler {
    /** Результат: прямокутник пікселів полотна (кольори вже помножені на прозорість) */
    var x = 0; private set
    var y = 0; private set
    var width = 0; private set
    var height = 0; private set
    var out = IntArray(0); private set

    private var row = IntArray(0)
    private var tapX = IntArray(0)
    private var weightX = IntArray(0)
    private var coverX = IntArray(0)

    companion object {
        private val WEIGHT = intArrayOf(0, 1, 2, 4, 8, 12, 14, 15)
        private const val M = 0x00FF00FF

        /** Кольори ARGB множаться на прозорість; `redFirst` — у пам'яті R, G, B, A (так на телефоні), інакше B, G, R, A */
        fun premultiply(px: IntArray, count: Int, redFirst: Boolean) {
            val r = if (redFirst) 16 else 0; val b = 16 - r
            for (i in 0 until count) {
                val c = px[i]
                val a = c ushr 24
                px[i] = when (a) {
                    0 -> 0
                    255 -> (c and 0xFF00FF00.toInt()) or ((c shr r) and 0xFF) or (((c shr b) and 0xFF) shl 16)
                    else -> (a shl 24) or ((((c shr b) and 0xFF) * a + 127) / 255 shl 16) or ((((c shr 8) and 0xFF) * a + 127) / 255 shl 8) or (((c shr r) and 0xFF) * a + 127) / 255
                }
            }
        }

        private fun part(v: Int, n: Int) = (v * n shr 4) and M
        private fun mix2(a: Int, b: Int, g: Int): Int = when {
            g < 8 -> a - part(a, g) + part(b, g)
            g == 8 -> (a + b + 0x00010001 shr 1) and M
            else -> part(a, 16 - g) + b - part(b, 16 - g)
        }
        private fun mix(a: Int, b: Int, g: Int): Int =
            if (g == 0 || a == b) a else mix2(a and M, b and M, g) or (mix2((a ushr 8) and M, (b ushr 8) and M, g) shl 8)

        private fun cover(v: Int, c: Int): Int {
            if (c == 255 || v == 0) return v
            val lo = (v and M) * c + 0x00800080
            val hi = ((v ushr 8) and M) * c + 0x00800080
            return ((lo + ((lo ushr 8) and M) ushr 8) and M) or ((hi + ((hi ushr 8) and M)) and 0xFF00FF00.toInt())
        }
        private fun share(from: Double, to: Double, i: Int): Int =
            floor((min(i + 1.0, to) - max(i.toDouble(), from)).coerceIn(0.0, 1.0) * 255 + 0.5).toInt()
    }

    private fun area(x0: Int, y0: Int, x1: Int, y1: Int): Boolean {
        x = x0; y = y0; width = max(0, x1 - x0); height = max(0, y1 - y0)
        if (width == 0 || height == 0) return false
        if (out.size < width * height) out = IntArray(width * height)
        return true
    }

    /** Картинка w × h без повороту: лівий верхній кут у точці (left, top) полотна, масштаб sx × sy. false — поза полотном */
    fun scale(src: IntArray, w: Int, h: Int, left: Double, top: Double, sx: Double, sy: Double, canvasW: Int, canvasH: Int): Boolean {
        val right = left + w * sx; val bottom = top + h * sy
        // похибка обчислень не додає зайвого порожнього рядка
        if (!area(max(0, floor(left + 1e-4).toInt()), max(0, floor(top + 1e-4).toInt()), min(canvasW, ceil(right - 1e-4).toInt()), min(canvasH, ceil(bottom - 1e-4).toInt()))) return false
        val n = width
        if (tapX.size < n) { tapX = IntArray(n); weightX = IntArray(n); coverX = IntArray(n) }
        if (row.size < w) row = IntArray(w)
        var c0 = w; var c1 = -1
        for (i in 0 until n) {
            val q = floor(((x + i + 0.5 - left) / sx - 0.5) * 8 + 0.5).toInt()
            tapX[i] = q shr 3; weightX[i] = WEIGHT[q and 7]; coverX[i] = share(left, right, x + i)
            c0 = min(c0, (q shr 3).coerceIn(0, w - 1)); c1 = max(c1, ((q shr 3) + 1).coerceIn(0, w - 1))
        }
        val last = w - 1
        for (oy in 0 until height) {
            val q = floor(((y + oy + 0.5 - top) / sy - 0.5) * 8 + 0.5).toInt()
            val g = WEIGHT[q and 7]
            val a = (q shr 3).coerceIn(0, h - 1) * w
            val b = ((q shr 3) + 1).coerceIn(0, h - 1) * w
            var any = 0
            for (i in c0..c1) { val v = mix(src[a + i], src[b + i], g); row[i] = v; any = any or v }
            val o = oy * n
            if (any == 0) { out.fill(0, o, o + n); continue }
            val cy = share(top, bottom, y + oy)
            for (i in 0 until n) {
                val t = tapX[i]
                val v = if (t < 0) row[0] else if (t >= last) row[last] else mix(row[t], row[t + 1], weightX[i])
                val c = coverX[i]
                out[o + i] = if (c == 255 && cy == 255) v else cover(v, (c * cy + 127) / 255)
            }
        }
        return true
    }

    /** Те саме з поворотом: точка (u, v) картинки → (a·u + c·v + e, b·u + d·v + f) на полотні */
    fun transform(src: IntArray, w: Int, h: Int, a: Double, b: Double, c: Double, d: Double, e: Double, f: Double, canvasW: Int, canvasH: Int): Boolean {
        val det = a * d - b * c
        if (det == 0.0) return false
        val xs = doubleArrayOf(e, e + a * w, e + c * h, e + a * w + c * h)
        val ys = doubleArrayOf(f, f + b * w, f + d * h, f + b * w + d * h)
        if (!area(max(0, floor(xs.min()).toInt() - 1), max(0, floor(ys.min()).toInt() - 1), min(canvasW, ceil(xs.max()).toInt() + 1), min(canvasH, ceil(ys.max()).toInt() + 1))) return false
        fun at(u: Int, v: Int) = if (u < 0 || v < 0 || u >= w || v >= h) 0 else src[v * w + u]
        var o = 0
        for (oy in y until y + height) for (ox in x until x + width) {
            val px = ox + 0.5 - e; val py = oy + 0.5 - f
            val qu = floor(((d * px - c * py) / det - 0.5) * 8 + 0.5).toInt()
            val qv = floor(((a * py - b * px) / det - 0.5) * 8 + 0.5).toInt()
            val u = qu shr 3; val v = qv shr 3
            out[o++] = if (u < -1 || v < -1 || u >= w || v >= h) 0 else {
                val gv = WEIGHT[qv and 7]
                mix(mix(at(u, v), at(u, v + 1), gv), mix(at(u + 1, v), at(u + 1, v + 1), gv), WEIGHT[qu and 7])
            }
        }
        return true
    }
}
