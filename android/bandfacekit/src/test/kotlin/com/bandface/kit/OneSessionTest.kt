// SPDX-License-Identifier: LicenseRef-BandFace
package com.bandface.kit

import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** Один вхід на весь час зв'язку: дії йдуть підряд у тому ж сеансі, без зайвих запитів */
class OneSessionTest {
    private val key = ByteArray(16) { it.toByte() }

    private fun faceBytes(size: Int) = ByteArray(size).also {
        it[0] = 0x5A; it[1] = 0xA5.toByte()
        "123456789".toByteArray().copyInto(it, 0x28)
    }

    @Test fun twoInstallsOneLogin() = runBlocking {
        val band = FakeBand(key)
        val session = BandSession(band)
        band.session = session
        session.open()
        session.authenticate(key)
        assertTrue(session.isReady)
        val face = FaceFile(faceBytes(300_000))
        repeat(2) { assertFalse(WatchfaceInstaller().install(face, session, 3000)) }
        assertEquals(listOf("1/26", "1/27", "4/4", "22/0", "4/4", "22/0"), band.asked)
        assertEquals(1, band.opens)
        assertTrue(band.fileFrames > 580)   // номер кадру (0…255) кілька разів пройшов по колу
        assertTrue(session.isReady)
        band.close()
        delay(200)
        assertFalse(session.isReady)   // браслет закрив сеанс — наступна дія ввійде знову
        session.dispose()
    }
}
