// SPDX-License-Identifier: LicenseRef-BandFace
package com.bandface.kit

/** Браслет для тестів: вхід, циферблати, батарея, застосунки, прийом файлів */
class FakeBand(private val key: ByteArray) : BandTransport {
    lateinit var session: BandSession
    val asked = ArrayList<String>()
    var opens = 0
    var fileFrames = 0
    val faces = ArrayList<WatchfaceEntry>()
    val apps = HashMap<String, Long>()
    /** Що застосунок на браслеті отримав від телефона і як відповідає */
    val texts = ArrayList<String>()
    var app: (String) -> List<String> = { emptyList() }
    private var coming: Pair<String, Long>? = null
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
                    if (p.body.le16(0) == p.body.le16(2)) {
                        val c = coming
                        if (c == null) reply(4, 5) { w -> w.message(6) { a -> a.message(7) { it.varint(2, 3) } } }
                        else { apps[c.first] = c.second; coming = null; reply(20, 2) { w -> w.message(22) { a -> a.message(4) { it.varint(1, 0) } } } }
                    }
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
            "4/0" -> reply(4, 0) { w -> w.message(6) { a -> a.message(1) { l -> for (x in faces) l.message(1) { it.string(1, x.id); it.string(2, x.name ?: ""); it.varint(3, if (x.isActive) 1 else 0); it.varint(4, 1) } } } }
            "4/1" -> {
                val id = c.root.message(6)!!.string(2)
                val all = faces.map { WatchfaceEntry(it.id, it.id == id, true, it.name) }
                val ok = faces.any { it.id == id }
                if (ok) { faces.clear(); faces += all }
                reply(4, 1) { w -> w.message(6) { it.varint(4, if (ok) 1 else 0) } }
            }
            "4/2" -> { val id = c.root.message(6)!!.string(2); faces.removeAll { it.id == id } }   // без відповіді
            "2/1" -> reply(2, 1) { w -> w.message(4) { a -> a.message(2) { b -> b.message(1) { it.varint(1, 80); it.varint(2, 2); it.message(3) { t -> t.varint(2, 1_700_000_000) } } } } }
            "20/0" -> reply(20, 0) { w -> w.message(22) { a -> a.message(1) { l -> for ((id, v) in apps) l.message(1) { it.string(1, id); it.bytes(2, byteArrayOf(1, 2)); it.varint(3, v); it.string(5, "BandFace") } } } }
            "20/1" -> { val m = c.root.message(listOf(22, 2))!!; coming = m.string(1)!! to m.varint(2)!!; reply(20, 1) { w -> w.message(22) { a -> a.message(3) { it.varint(1, 0) } } } }
            "20/3" -> apps.remove(c.root.message(listOf(22, 5))!!.string(1))
            "20/8" -> {
                val text = c.root.message(listOf(22, 9))!!.string(2)!!
                texts += text
                for (answer in app(text)) reply(20, 9) { w -> w.message(22) { a -> a.message(10) { m -> m.message(1) { it.string(1, PreviewShow.APP_ID) }; m.string(2, "{\"t\":\"$answer\"}") } } }
            }
            "4/4" -> reply(4, 4) { w -> w.message(6) { it.varint(5, 0) } }
            "22/0" -> reply(22, 0) { w -> w.message(24) { a -> a.message(2) { it.varint(2, 0); it.varint(4, 0); it.varint(5, 1024) } } }
        }
    }
}
