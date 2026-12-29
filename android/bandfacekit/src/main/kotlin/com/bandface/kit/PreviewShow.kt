// SPDX-License-Identifier: LicenseRef-BandFace
package com.bandface.kit

import java.util.Base64

/**
 * Одне прев'ю циферблата на екрані браслета через наш міні-застосунок (протокол — на початку tools/preview_app/index.js).
 * `isCurrent` стає false, коли користувач щось зробив: тоді картинку кидаємо між повідомленнями.
 */
class PreviewShow(private val session: BandSession, private val app: BandApp, private val number: Int, busy: Boolean, private val isCurrent: () -> Boolean) {
    enum class Result { SHOWN, SUPERSEDED, NOT_SHOWN }

    /** Зайнятий застосунок (дожовує кинуту картинку) відповідає довше: відкривати його вдруге не треба */
    private val pingMs = if (busy) 4800L else 1200L
    private class Superseded : Exception()

    /** `key` — ім'я, під яким картинка лишається на браслеті; `open` — застосунок уже відкрито */
    suspend fun run(jpeg: ByteArray, key: String, open: Boolean): Result = try {
        if (show(jpeg, key, open)) Result.SHOWN else Result.NOT_SHOWN
    } catch (e: Superseded) { Result.SUPERSEDED }

    private suspend fun show(jpeg: ByteArray, key: String, open: Boolean): Boolean {
        var alive = false
        if (open) {
            // разом із ключем питаємо, чи застосунок відкритий: на це він відповідає одразу, навіть коли ще готує картинку
            say("S$number:$key")
            say("P$number:")
            var reply = answer(pingMs)
            if (reply?.startsWith("p") == true) reply = saved(key, false)
            if (reply?.startsWith("c") == true) return true
            alive = reply != null
        }
        check()
        if (!alive) {
            if (!launch()) return false
            check()
            if (saved(key, true)?.startsWith("c") == true) return true
            check()
        }
        val messages = messages(jpeg, key).map { Command.appMessage(app, it) }
        for (attempt in 0 until 2) {
            if (!session.sendAll(messages, 3, 1500, isCurrent)) throw Superseded()
            val result = answer(6000, "ce")
            if (result?.startsWith("c") == true) return true
            check()
            if (result == null) break   // «e…» — картинка зіпсувалась у дорозі: ще раз
        }
        return false
    }

    /** «c…» — уже видно, «m…» — картинки на браслеті немає, «e…» — зіпсована; null — так і не відповів */
    private suspend fun saved(key: String, ask: Boolean): String? {
        for (attempt in 0 until 4) {
            if (ask || attempt > 0) say("S$number:$key")
            answer(pingMs, "cme")?.let { return it }
            check()
        }
        return null
    }

    private fun check() { if (!isCurrent()) throw Superseded() }
    private suspend fun say(text: String) = session.send(Command.appMessage(app, text))

    private suspend fun launch(): Boolean {
        session.clearAppEvents()
        session.send(Command.appPhone(app))
        session.send(Command.appLaunch(app))
        val end = now() + 4000
        while (now() < end) {
            if (next(500) != null) return true
            check()
            session.send(Command.appPhone(app))
            say("P0:")
        }
        return false
    }

    /** Відповідь саме про цю картинку: «c<n>», «m<n>», «e<n>:…», «p<n>:…» */
    private suspend fun answer(timeoutMs: Long, kinds: String = "cmep"): String? {
        val end = now() + timeoutMs
        while (now() < end) {
            val text = next(end - now()) ?: return null
            if (text.isNotEmpty() && text[0] in kinds && text.drop(1).substringBefore(':') == "$number") return text
        }
        return null
    }

    /** Наступний текст застосунку; на запитання про стан телефона відповідаємо «на зв'язку». Чекаємо короткими частками: показ могли скасувати */
    private suspend fun next(timeoutMs: Long): String? {
        val end = now() + timeoutMs
        while (now() < end) {
            val command = session.nextAppEvent(minOf(end - now(), 200))
            if (command == null) { if (!session.isReady || !isCurrent()) return null; continue }
            command.appText(app.id)?.let { return it }
            if (command.matches(Command.APPS, 6)) session.send(Command.appPhone(app))
        }
        return null
    }

    private fun messages(jpeg: ByteArray, key: String): List<String> {
        val step = (4096 - 16) / 4 * 3   // найбільше перевірене повідомлення — 4096 байтів
        return listOf("I$number:jpg:${jpeg.size}:$key") + (jpeg.indices step step).map { i ->
            "D$i:" + Base64.getEncoder().encodeToString(jpeg.copyOfRange(i, minOf(i + step, jpeg.size)))
        }
    }

    private fun now() = System.nanoTime() / 1_000_000

    companion object { const val APP_ID = "com.bandface.preview" }
}
