// SPDX-License-Identifier: LicenseRef-BandFace
package com.bandface.kit

import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertEquals
import org.junit.Test

/** Обрив зв'язку має бути «зв'язок перервано», а не «ключ не підходить»: інакше дія не повторюється */
class LostLinkTest {
    @Test fun lostLinkIsNotWrongKey() = runBlocking {
        val session = BandSession(object : BandTransport { override suspend fun write(frame: ByteArray) = Unit })
        session.connectionLost()
        delay(200)
        val kinds = listOf<suspend () -> Unit>(
            { session.command(Command.batteryRequest()) },
            { session.authenticate(ByteArray(16)) },
            { session.sendFileParts(listOf(ByteArray(1))) },
        ).map { try { it(); null } catch (e: BandError) { e.kind } }
        assertEquals(List(3) { ErrorKind.DISCONNECTED }, kinds)
        session.dispose()
    }
}
