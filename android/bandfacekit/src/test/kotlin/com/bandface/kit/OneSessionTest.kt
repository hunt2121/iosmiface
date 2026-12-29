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

    private inner class FakeBand : BandTransport {
        lateinit var session: BandSession
        val asked = ArrayList<String>()
        var opens = 0
        var fileFrames = 0
        private val parser = FrameParser()
        private var seq = 0
        private var keys: SessionKeys? = null

        private fun send(packet: DataPacket) { session.receive(Frame(FrameType.DATA, seq, packet.payload).encoded()); seq = (seq + 1) and 0xFF }
        private fun reply(type: Long, subtype: Long, encrypted: Boolean = true, fill: (ProtoWriter) -> Unit = {}) {
            val w = ProtoWriter(); w.varint(1, type); w.varint(2, subtype); fill(w)
            val body = w.output
            val k = keys
            send(if (encrypted) DataPacket(DataChannel.PROTOBUF, DataOpcode.ENCRYPTED, BandCrypto.aesCTR(k!!.decryptionKey, k.decryptionKey, body))
            else DataPacket(DataChannel.PROTOBUF, DataOpcode.PLAIN, body))
        }
        fun close() = session.receive(Frame(FrameType.SESSION, 0, SessionControl(SessionControl.CLOSE_REQUEST).payload).encoded())

        override suspend fun write(frame: ByteArray) {
            for (f in parser.append(frame)) when (f.type) {
                FrameType.SESSION -> if (f.payload.u(0) == SessionControl.OPEN_REQUEST) {
                    opens++; seq = 0
                    session.receive(Frame(FrameType.SESSION, 0, SessionControl(SessionControl.OPEN_RESPONSE).payload).encoded())
                }
                FrameType.DATA -> {
                    session.receive(Frame.ack(f.sequence).encoded())
                    val p = DataPacket.parse(f.payload)!!
                    if (p.channel == DataChannel.FILE) {
                        fileFrames++
                        if (p.body.le16(0) == p.body.le16(2)) reply(4, 5) { w -> w.message(6) { a -> a.message(7) { it.varint(2, 3) } } }
                    } else handle(Command(if (p.opcode == DataOpcode.ENCRYPTED) BandCrypto.aesCTR(keys!!.encryptionKey, keys!!.encryptionKey, p.body) else p.body))
                }
            }
        }

        private fun handle(c: Command) {
            asked += c.name
            when (c.name) {
                "1/26" -> {
                    val phone = c.root.bytes(listOf(3, 30, 1))!!
                    val mine = ByteArray(16) { 7 }
                    val k = SessionKeys(key, phone, mine)
                    keys = k
                    reply(1, 26, false) { w -> w.message(3) { a -> a.message(31) { it.bytes(1, mine); it.bytes(2, k.expectedBandHMAC(phone, mine)) } } }
                }
                "1/27" -> reply(1, 27, false)
                "4/4" -> reply(4, 4) { w -> w.message(6) { it.varint(5, 0) } }
                "22/0" -> reply(22, 0) { w -> w.message(24) { a -> a.message(2) { it.varint(2, 0); it.varint(4, 0); it.varint(5, 1024) } } }
            }
        }
    }

    private fun faceBytes(size: Int) = ByteArray(size).also {
        it[0] = 0x5A; it[1] = 0xA5.toByte()
        "123456789".toByteArray().copyInto(it, 0x28)
    }

    @Test fun twoInstallsOneLogin() = runBlocking {
        val band = FakeBand()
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
