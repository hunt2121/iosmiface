// SPDX-License-Identifier: LicenseRef-BandFace
package com.bandface.kit

import kotlinx.coroutines.runBlocking
import com.bandface.kit.face.GifEncoder
import com.bandface.kit.face.GifReader
import com.bandface.kit.face.Sheet
import kotlin.test.Test
import kotlin.test.assertEquals

class GifTest {
    /** Записаний файл читається тими самими кадрами, а цикл зберігається точно */
    @Test fun roundTrip() {
        val w = 97; val h = 211
        val colors = IntArray(200) { 0xFF000000.toInt() or ((it % 8 * 32) shl 16) or ((it / 8 % 8 * 32) shl 8) or (it / 64 * 64) }
        val random = java.util.Random(7)
        // третій кадр такий самий, як другий; решта змінюється частково
        val frames = ArrayList<IntArray>()
        frames.add(IntArray(w * h) { colors[random.nextInt(200)] })
        for (i in 1..5) frames.add(frames[i - 1].copyOf().also { f -> if (i != 2) for (k in 3000 + i * 500 until 9000) f[k] = colors[random.nextInt(200)] })
        // перший кадр — і тло; решта відрізняється від нього лише в рядках 30…92
        val area = Sheet.Area(0, 30, w, 93)
        val file = runBlocking { GifEncoder(w, h, frames[0], 6).apply { frames.forEachIndexed { n, it -> add(n, it, area.copy(), 17) } }.encode(6 * 17) }
        assertEquals(true, file.contentEquals(runBlocking { GifEncoder(w, h, frames[0], 6).apply { frames.forEachIndexed { n, it -> add(n, it, Sheet.Area(0, 0, w, h), 17) } }.encode(6 * 17) }))
        val gif = GifReader(file)
        assertEquals(5, gif.count)
        assertEquals(102.0, gif.ends.last(), 1e-9)
        for ((n, i) in listOf(0 to 0, 1 to 1, 2 to 3, 3 to 4, 4 to 5, 1 to 2)) {
            gif.seek(n)
            val shown = IntArray(w * h) { k -> val c = (gif.pixels[k].toInt() and 255) * 3; 0xFF000000.toInt() or (gif.palette(c) shl 16) or (gif.palette(c + 1) shl 8) or gif.palette(c + 2) }
            assertEquals(true, shown.contentEquals(frames[i]))
        }
    }
}
