// SPDX-License-Identifier: LicenseRef-BandFace
package com.bandface.kit

import java.io.BufferedInputStream
import java.io.FilterInputStream
import java.io.InputStream
import java.util.zip.ZipInputStream

data class FoundKey(val key: String, val mac: String, val name: String)

/** Пошук ключа браслета у файлах, які вивантажив Mi Fitness: журнали, JSON, бази або архів .zip з ними. Поля ті самі, що в iOS. */
object KeyFile {
    private val KEY = Regex("(?:encrypt_?key|auth_?key|bind_?key)\\\\*[\"']?\\s*[:=]\\s*\\\\*[\"']?(?:0x)?([0-9a-f]{32})(?![0-9a-f])", RegexOption.IGNORE_CASE)
    private val MAC = Regex("(?<![0-9a-f:])(?:[0-9a-f]{2}:){5}[0-9a-f]{2}(?![0-9a-f:])", RegexOption.IGNORE_CASE)
    private val NAME = Regex("(?:Xiaomi|Redmi|Mi)[ A-Za-z]{0,12} (?:Band|Watch)[ 0-9A-Za-z]{0,20}")
    private const val PART = 1 shl 20
    private const val NEAR = 800
    private const val MAX_BYTES = 512L shl 20

    /** Найновіші записи (ті, що далі у файлі) — першими */
    fun scan(input: InputStream): List<FoundKey> {
        val found = LinkedHashMap<String, FoundKey>()
        val left = longArrayOf(MAX_BYTES)
        file(BufferedInputStream(input), found, left, 0)
        return found.values.reversed()
    }

    private fun file(input: BufferedInputStream, found: LinkedHashMap<String, FoundKey>, left: LongArray, depth: Int) {
        input.mark(4)
        val zip = input.read() == 0x50 && input.read() == 0x4B && input.read() == 3 && input.read() == 4
        input.reset()
        if (!zip) { text(input, found, left); return }
        if (depth > 2) return
        val archive = ZipInputStream(input)
        while (left[0] > 0) {
            val entry = archive.nextEntry ?: break
            if (entry.isDirectory) continue
            // вкладений файл не має закрити весь архів
            file(BufferedInputStream(object : FilterInputStream(archive) { override fun close() = Unit }), found, left, depth + 1)
        }
    }

    private fun text(input: InputStream, found: LinkedHashMap<String, FoundKey>, left: LongArray) {
        val part = ByteArray(PART)
        var tail = ""
        while (left[0] > 0) {
            var n = 0
            while (n < PART) { val r = input.read(part, n, PART - n); if (r < 0) break; n += r }
            if (n == 0) break
            left[0] -= n.toLong()
            val s = tail + String(part, 0, n, Charsets.ISO_8859_1)
            for (m in KEY.findAll(s)) {
                val key = m.groupValues[1].lowercase()
                if (key.toSet().size < 4) continue   // нулі й заглушки
                val from = maxOf(0, m.range.first - NEAR)
                val around = s.substring(from, minOf(s.length, m.range.last + NEAR))
                fun near(r: Regex) = r.findAll(around).minByOrNull { kotlin.math.abs(it.range.first + from - m.range.first) }?.value?.trim().orEmpty()
                val old = found.remove(key)
                found[key] = FoundKey(key, near(MAC).ifEmpty { old?.mac.orEmpty() }, near(NAME).ifEmpty { old?.name.orEmpty() })
            }
            tail = s.takeLast(2 * NEAR)
        }
    }
}
