// SPDX-License-Identifier: LicenseRef-BandFace
package com.bandface.kit

import com.bandface.kit.face.Sheet
import java.util.zip.CRC32
import kotlin.math.cos
import kotlin.math.sin
import kotlin.test.Test
import kotlin.test.assertEquals

/** Контрольні суми пікселів, звірених із Core Graphics на iOS 26.2 (розмір 3x: 289 × 708) */
class SheetTest {
    private fun noise(w: Int, h: Int, seed: Int, alpha: Boolean): IntArray {
        var s = seed
        fun n(): Int { s = s xor (s shl 13); s = s xor (s ushr 17); s = s xor (s shl 5); return (s ushr 11) and 255 }
        return IntArray(w * h) { val r = n(); val g = n(); val b = n(); val a = n(); ((if (alpha) a else 255) shl 24) or (r shl 16) or (g shl 8) or b }.also { Sheet.premultiply(it, it.size) }
    }
    private fun check(sum: Long, opaque: Boolean = true, draw: (Sheet) -> Unit) {
        val s = Sheet(289, 708).apply { scale(708.0 / 520) }
        if (opaque) s.fill(0, 212.0, 520.0)
        draw(s)
        val crc = CRC32()
        for (v in s.pixels) for (shift in intArrayOf(16, 8, 0, 24)) crc.update((v ushr shift) and 255)
        assertEquals(sum, crc.value)
    }
    private val solid = noise(212, 520, 1, false)
    private val clear = noise(212, 520, 2, true)
    private val white = IntArray(40000) { -1 }

    /** Повний збіг з iOS */
    @Test fun pictures() {
        check(480674141) { it.draw(solid, 212, 520, 0.0, 0.0) }
        check(13740752) { it.draw(clear, 212, 520, 0.0, 0.0) }
        check(1711054760) { it.draw(solid, 212, 520, 0.0, 0.0); it.draw(clear, 212, 520, 0.0, 0.0) }
        check(2310951106, opaque = false) { it.draw(clear, 212, 520, 0.0, 0.0) }
        check(77992190) { s -> var i = 300; for (j in 0..11) for (q in 0..4) s.draw(noise(30, 30, i++, false), 30, 30, 2 + q * 41 + q * .37 + j * .11, 2 + j * 42 + q * .21) }
        check(3979064770) { it.rotate(45.0, 106.0, 260.0); it.draw(noise(14, 120, 500, false), 14, 120, 99.0, 147.0) }
    }
    /** Повний збіг з iOS: круг, прямокутник; сектор — крім двох пікселів, що різняться на 1 */
    @Test fun clips() {
        val t = Math.toRadians(220.0)
        check(3979483557) { it.clipCircle(106 + 80 * sin(t), 260 - 80 * cos(t), 8.5); it.draw(white, 200, 200, 6.0, 160.0) }
        check(625920331) { it.clipRect(20.0, 170.0, 97.0, 230.0); it.draw(white, 200, 200, 6.0, 160.0) }
        check(94504831) { it.clipSector(106.0, 260.0, 94.0, -90.0, 90.0); it.draw(white, 200, 200, 6.0, 160.0) }
    }
    /** Перемальовування частини дає ті самі пікселі, що й повне */
    @Test fun part() {
        val small = noise(40, 40, 9, true).also { for (i in 0 until 400) it[i] = 0 }
        val full = Sheet(289, 708).apply { scale(708.0 / 520); draw(solid, 212, 520, 0.0, 0.0) }
        val still = full.pixels.copyOf()
        val area = full.reach { full.draw(small, 40, 40, 50.3, 70.7) }
        assertEquals(true, area.size in 1..60 * 45)
        full.draw(small, 40, 40, 50.3, 70.7); full.draw(clear, 212, 520, 0.0, 0.0)
        val quick = Sheet(289, 708).apply { scale(708.0 / 520); draw(solid, 212, 520, 0.0, 0.0); draw(clear, 212, 520, 0.0, 0.0) }
        quick.copy(still, area)
        quick.within(area) { quick.draw(small, 40, 40, 50.3, 70.7); quick.draw(clear, 212, 520, 0.0, 0.0) }
        assertEquals(true, quick.pixels.contentEquals(full.pixels))
    }
}
