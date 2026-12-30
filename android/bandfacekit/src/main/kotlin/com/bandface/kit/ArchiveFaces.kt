// SPDX-License-Identifier: LicenseRef-BandFace
package com.bandface.kit

import java.util.zip.Inflater

/** Файли циферблатів у zip-архіві, як в iOS. Архів визначається за вмістом (підпис PK), а не за розширенням.
 *  Збережені й стиснуті (deflate) файли; шифровані, zip64 і вкладені архіви пропускаються */
object ArchiveFaces {
    class Item(val name: String, val face: FaceFile)

    /** Не більше, ніж приймає сервер магазину */
    private const val MAX_FILE = 4L shl 20

    fun isZip(d: ByteArray) = d.size >= 4 && d.u(0) == 0x50 && d.u(1) == 0x4B && (d.u(2) == 3 && d.u(3) == 4 || d.u(2) == 5 && d.u(3) == 6)

    /** Файли .bin і .face з правильним заголовком; null — архів пошкоджено */
    fun faces(b: ByteArray): List<Item>? {
        val end = (b.size - 22 downTo maxOf(0, b.size - 22 - 65535)).firstOrNull { b.le32(it) == 0x06054B50L } ?: return null
        var p = b.le32(end + 16)
        val items = ArrayList<Item>()
        repeat(b.le16(end + 10)) {
            if (p + 46 > b.size || b.le32(p.toInt()) != 0x02014B50L) return null
            val at = p.toInt()
            val method = b.le16(at + 10)
            val packed = b.le32(at + 20)
            val size = b.le32(at + 24)
            val nameLength = b.le16(at + 28)
            if (at + 46 + nameLength > b.size) return null
            p = at + 46L + nameLength + b.le16(at + 30) + b.le16(at + 32)
            val name = String(b, at + 46, nameLength, Charsets.UTF_8)
            val short = name.substringAfterLast('/')
            val wanted = (name.endsWith(".bin", true) || name.endsWith(".face", true)) && !name.startsWith("__macosx/", true) && !short.startsWith("._")
            if (!wanted || b.le16(at + 8) and 1 != 0 || size !in 1..MAX_FILE || packed !in 1 until 0xFFFFFFFFL) return@repeat
            val data = extract(b, b.le32(at + 42), method, packed, size.toInt()) ?: return@repeat
            try { items += Item(short, FaceFile(data)) } catch (e: BandError) { }   // не файл циферблата
        }
        return items
    }

    /** Один файл архіву за точним ім'ям; null — його немає, він завеликий або архів пошкоджено */
    fun entry(b: ByteArray, name: String, limit: Int): ByteArray? {
        val end = (b.size - 22 downTo maxOf(0, b.size - 22 - 65535)).firstOrNull { b.le32(it) == 0x06054B50L } ?: return null
        var p = b.le32(end + 16)
        repeat(b.le16(end + 10)) {
            if (p + 46 > b.size || b.le32(p.toInt()) != 0x02014B50L) return null
            val at = p.toInt()
            val nameLength = b.le16(at + 28)
            if (at + 46 + nameLength > b.size) return null
            p = at + 46L + nameLength + b.le16(at + 30) + b.le16(at + 32)
            if (String(b, at + 46, nameLength, Charsets.UTF_8) != name) return@repeat
            val packed = b.le32(at + 20)
            val size = b.le32(at + 24)
            if (b.le16(at + 8) and 1 != 0 || size !in 1L..limit || packed > b.size) return null
            return extract(b, b.le32(at + 42), b.le16(at + 10), packed, size.toInt())
                ?.takeIf { d -> java.util.zip.CRC32().apply { update(d) }.value == b.le32(at + 16) }
        }
        return null
    }

    private fun extract(b: ByteArray, local: Long, method: Int, packed: Long, size: Int): ByteArray? {
        if (local + 30 > b.size || b.le32(local.toInt()) != 0x04034B50L) return null
        val start = local + 30 + b.le16(local.toInt() + 26) + b.le16(local.toInt() + 28)
        if (start + packed > b.size) return null
        if (method == 0) return if (packed == size.toLong()) b.copyOfRange(start.toInt(), (start + packed).toInt()) else null
        if (method != 8) return null
        val inflater = Inflater(true)
        return try {
            inflater.setInput(b, start.toInt(), packed.toInt())
            val out = ByteArray(size)
            var n = 0
            while (n < size) { val k = inflater.inflate(out, n, size - n); if (k == 0) break; n += k }
            out.takeIf { n == size }
        } catch (e: java.util.zip.DataFormatException) { null } finally { inflater.end() }
    }
}
