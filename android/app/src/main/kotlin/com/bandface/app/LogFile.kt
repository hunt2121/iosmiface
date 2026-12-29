package com.bandface.app

import android.content.Context
import java.io.File
import java.util.concurrent.Executors

/** Журнал у файлі: не зникає, коли застосунок закрито. Пише окремий потік, рядки йдуть по черзі. */
class LogFile(context: Context) {
    private val file = File(File(context.filesDir, "log").apply { mkdirs() }, "BandFace-log.txt")
    private val queue = Executors.newSingleThreadExecutor()

    /** Попередні записи; з великого файла лишаємо кінець */
    fun load(): List<String> = runCatching {
        if (!file.exists()) return emptyList()
        val lines = file.readLines()
        if (file.length() <= LIMIT) return lines
        val kept = lines.takeLast(4000)
        file.writeText(kept.joinToString("\n", postfix = "\n"))
        kept
    }.getOrDefault(emptyList())

    fun add(line: String) { queue.execute { runCatching { file.appendText(line + "\n") } } }

    fun clear() { queue.execute { runCatching { file.writeText("") } } }

    /** Файл, у якому вже є всі рядки */
    fun ready(): File { queue.submit {}.get(); return file }

    private companion object { const val LIMIT = 1_000_000L }
}
