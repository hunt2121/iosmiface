// SPDX-License-Identifier: LicenseRef-BandFace
package com.bandface.kit

import org.junit.Assert.assertEquals
import org.junit.Test
import java.io.ByteArrayOutputStream
import java.util.zip.ZipEntry
import java.util.zip.ZipOutputStream

class KeyFileTest {
    private val a = "00112233445566778899aabbccddeeff"
    private val b = "ffeeddccbbaa99887766554433221100"
    private fun line(key: String, mac: String, name: String) = "12-29 20:00 D device: {\\\"name\\\":\\\"$name\\\",\\\"mac\\\":\\\"$mac\\\",\\\"encryptKey\\\":\\\"$key\\\"}\n"
    private val log = line(a, "AA:BB:CC:DD:E3:B4", "Xiaomi Smart Band 10") + "x".repeat(3_000_000) + "\n" + line(b, "AA:BB:CC:DD:50:AF", "Xiaomi Smart Band 11")

    @Test fun plainLog() = assertEquals(
        listOf(FoundKey(b, "AA:BB:CC:DD:50:AF", "Xiaomi Smart Band 11"), FoundKey(a, "AA:BB:CC:DD:E3:B4", "Xiaomi Smart Band 10")),
        KeyFile.scan(log.byteInputStream()))

    @Test fun archive() {
        val out = ByteArrayOutputStream()
        ZipOutputStream(out).use { z ->
            z.putNextEntry(ZipEntry("log/empty.txt")); z.closeEntry()
            z.putNextEntry(ZipEntry("log/XiaomiFit.device.log")); z.write(log.toByteArray()); z.closeEntry()
        }
        assertEquals(listOf(b, a), KeyFile.scan(out.toByteArray().inputStream()).map { it.key })
    }

    @Test fun nothing() = assertEquals(emptyList<FoundKey>(), KeyFile.scan("authKey=null, encryptKey=\"${"0".repeat(32)}\"".byteInputStream()))
}
