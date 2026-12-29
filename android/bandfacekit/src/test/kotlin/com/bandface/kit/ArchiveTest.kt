package com.bandface.kit

import org.junit.Assert.*
import org.junit.Test
import java.io.ByteArrayOutputStream
import java.util.zip.CRC32
import java.util.zip.ZipEntry
import java.util.zip.ZipOutputStream

class ArchiveTest {
    private fun face(id: String) = ByteArray(5000) { (it * 7).toByte() }.also { b ->
        b[0] = 0x5A; b[1] = 0xA5.toByte()
        for (i in 0x28 until 0xA8) b[i] = 0
        id.forEachIndexed { i, c -> b[0x28 + i] = c.code.toByte() }
    }
    private fun zip(vararg files: Pair<String, ByteArray>, stored: Boolean = false) = ByteArrayOutputStream().also { o ->
        ZipOutputStream(o).use { z -> for ((n, d) in files) {
            z.putNextEntry(ZipEntry(n).apply { if (stored) { method = ZipEntry.STORED; size = d.size.toLong(); crc = CRC32().also { it.update(d) }.value } })
            z.write(d); z.closeEntry()
        } }
    }.toByteArray()

    @Test fun picksOnlyFaces() {
        val z = zip("тека/ГОДИННИК UA.bin" to face("123"), "b.FACE" to face("456"), "readme.txt" to face("7"), "__MACOSX/._b.face" to face("8"), "bad.bin" to ByteArray(4000))
        assertTrue(ArchiveFaces.isZip(z))
        val items = ArchiveFaces.faces(z)!!
        assertEquals(listOf("ГОДИННИК UA.bin" to "123", "b.FACE" to "456"), items.map { it.name to it.face.id })
        assertArrayEquals(face("123"), items[0].face.data)
    }
    @Test fun stored() = assertArrayEquals(face("9"), ArchiveFaces.faces(zip("a.bin" to face("9"), stored = true))!!.single().face.data)
    @Test fun damaged() {
        val z = zip("a.bin" to face("9"))
        assertNull(ArchiveFaces.faces(z.copyOf(z.size - 30)))
        assertFalse(ArchiveFaces.isZip(face("1")))
        assertEquals(0, ArchiveFaces.faces(zip("a.txt" to ByteArray(10)))!!.size)
        // зіпсований вміст і будь-які випадкові зміни: без падіння
        val r = java.util.Random(1)
        repeat(3000) { val c = z.copyOf(); repeat(3) { c[r.nextInt(c.size)] = r.nextInt().toByte() }; ArchiveFaces.faces(c) }
    }
}
