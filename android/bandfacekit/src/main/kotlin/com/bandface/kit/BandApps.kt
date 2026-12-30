// SPDX-License-Identifier: LicenseRef-BandFace
package com.bandface.kit

import kotlinx.coroutines.delay

/** Застосунок на браслеті; `sha` потрібен для видалення й повідомлень, `version` — null, якщо браслет її не віддав */
class BandApp(val id: String, val sha: ByteArray, val version: Long?, val name: String = id)

/** Пакет .rpk; передається без змін. Читається лише manifest.json, усі його поля розбирає застосунок */
class AppFile(val data: ByteArray) {
    val manifest: String
    val id: String
    val version: Long
    init {
        fun bad(): Nothing = throw BandError(ErrorKind.APP_INVALID, "rpk")
        if (data.size !in 22..(64 shl 20)) bad()
        manifest = ArchiveFaces.entry(data, "manifest.json", 1 shl 20)?.toString(Charsets.UTF_8) ?: bad()
        id = Regex("\"package\"\\s*:\\s*\"([A-Za-z0-9_][A-Za-z0-9_.-]{0,254})\"").find(manifest)?.groupValues?.get(1) ?: bad()
        version = Regex("\"versionCode\"\\s*:\\s*(\\d{1,10})").find(manifest)?.groupValues?.get(1)?.toLong() ?: 1
    }
}

/** Застосунки у відкритому сеансі: список, встановлення, видалення (команди 20/x) */
class BandApps(private val session: BandSession) {
    suspend fun list(): List<BandApp> {
        val answer = session.command(Command.appList(), 5000)
        check(answer)
        val list = answer.root.message(listOf(22, 1)) ?: throw BandError(ErrorKind.MALFORMED_RESPONSE, "apps")
        return list.messages(1).mapNotNull { m -> m.string(1)?.let { BandApp(it, m.bytes(2) ?: ByteArray(0), m.varint(3), m.string(5)?.ifBlank { null } ?: it) } }
    }

    /** Уже є така сама чи новіша версія — нічого не робить; старішу спершу прибирає. Повертає список після встановлення */
    suspend fun install(file: AppFile): List<BandApp> {
        val now = list()
        now.firstOrNull { it.id == file.id }?.let { old ->
            if ((old.version ?: 0) >= file.version) return now
            delete(old)
        }
        upload(file, null)
        return verify(20, 3000, ErrorKind.APP_UNCONFIRMED) { apps -> apps.any { it.id == file.id && it.version == file.version } }
    }

    /** Застосунок, який вибрала людина: новішу версію ставимо поверх старої, такої самої чи старішої не чіпаємо.
     *  `sent` — файл уже передано повністю, але зв'язок обірвався: якщо застосунок у списку є, він щойно встановився.
     *  `progress` — скільки частин передано */
    suspend fun place(file: AppFile, sent: Boolean, progress: (Int, Int) -> Unit): List<BandApp> {
        val now = try { list() } catch (e: BandError) { if (e.kind != ErrorKind.APP_REJECTED && e.kind != ErrorKind.MALFORMED_RESPONSE) throw e; null }
        val old = now?.firstOrNull { it.id == file.id }
        if (old != null) {
            if (sent && (old.version == null || old.version == file.version)) return now
            if (old.version == null || file.version <= old.version) throw BandError(ErrorKind.APP_PRESENT)
        }
        upload(file, progress)
        return verify(20, 3000, ErrorKind.APP_UNCONFIRMED) { apps -> apps.any { it.id == file.id && (old == null || it.version == file.version) } }
    }

    private suspend fun upload(file: AppFile, progress: ((Int, Int) -> Unit)?) {
        val start = session.command(Command.appInstall(file.id, file.version, file.data.size))
        check(start)
        start.root.varint(listOf(22, 3, 1))?.let { if (it != 0L) throw BandError(ErrorKind.APP_REJECTED, status = it.toInt().toLong()) }
        val md5 = BandCrypto.md5(file.data)
        val upload = session.command(Command.uploadRequest(md5, file.data.size, APP_UPLOAD.toLong()))
        check(upload)
        val ready = upload.root.message(listOf(24, 2))
        if (ready == null || ready.varint(2) != 0L) throw BandError(ErrorKind.APP_DENIED)
        val from = (ready.varint(4) ?: 0L).toInt()
        val chunk = (ready.varint(5) ?: 2048L).toInt()
        if (from !in 0..file.data.size || chunk !in 5..64000) throw BandError(ErrorKind.MALFORMED_RESPONSE, "chunk size $chunk")
        session.sendFileParts(FileTransfer.parts(file.data, md5, from, chunk, APP_UPLOAD), progress)
        // браслет розпаковує застосунок і сам каже про це (20/2); доказ — лише поява в списку
        session.waitFor(Command.APPS, 2, 3000)
    }

    /** Видалення на прохання людини: `sha` беремо найсвіжіший; якщо застосунку вже немає, робити нічого */
    suspend fun remove(id: String): List<BandApp> {
        val now = list()
        val app = now.firstOrNull { it.id == id } ?: return now
        if (app.sha.isEmpty()) throw BandError(ErrorKind.APP_NO_SHA)
        return delete(app)
    }

    suspend fun delete(app: BandApp): List<BandApp> {
        session.send(Command.appDelete(app))
        return verify(12, 500, ErrorKind.APP_NOT_DELETED) { apps -> apps.none { it.id == app.id } }
    }

    private suspend fun verify(attempts: Int, pauseMs: Long, failure: ErrorKind, done: (List<BandApp>) -> Boolean): List<BandApp> {
        var silent = 0
        for (attempt in 0 until attempts) {
            if (attempt > 0) delay(pauseMs)
            if (failure == ErrorKind.APP_UNCONFIRMED) session.appResult?.let { if (it != 0L) throw BandError(ErrorKind.APP_FAILED, status = it) }
            try {
                val apps = list()
                silent = 0
                if (done(apps)) return apps
            } catch (e: BandError) {
                if (e.kind == ErrorKind.DISCONNECTED || ++silent >= 3) throw e
            }
        }
        throw BandError(failure)
    }

    private fun check(answer: Command) {
        val status = answer.status?.toInt() ?: return
        if (status != 0) throw BandError(ErrorKind.APP_REJECTED, status = status.toLong())
    }

    private companion object { const val APP_UPLOAD = 0x40 }
}

fun Command.Companion.appList(): ByteArray = build(APPS, 0)
fun Command.Companion.appInstall(id: String, version: Long, size: Int): ByteArray = build(APPS, 1) { w ->
    w.message(22) { r -> r.message(2) { it.string(1, id); it.varint(2, version); it.varint(3, size.toLong()) } }
}
fun Command.Companion.appDelete(app: BandApp): ByteArray = build(APPS, 3) { w -> w.message(22) { r -> r.message(5) { it.string(1, app.id); it.bytes(2, app.sha) } } }

private fun ProtoWriter.app(app: BandApp) = message(1) { it.string(1, app.id); it.bytes(2, app.sha) }
fun Command.Companion.appLaunch(app: BandApp): ByteArray = build(APPS, 4) { w -> w.message(22) { r -> r.message(6) { it.app(app) } } }
/** Стан телефона для застосунку: 1 — на зв'язку */
fun Command.Companion.appPhone(app: BandApp): ByteArray = build(APPS, 7) { w -> w.message(22) { r -> r.message(8) { it.app(app); it.varint(2, 1) } } }
fun Command.Companion.appMessage(app: BandApp, text: String): ByteArray = build(APPS, 8) { w -> w.message(22) { r -> r.message(9) { it.app(app); it.bytes(2, text.toByteArray()) } } }

/** Текст від застосунку на браслеті (20/9): {"t":"…"} або просто текст */
fun Command.appText(id: String): String? {
    if (!matches(Command.APPS, 9)) return null
    for (field in root.message(22)?.fields ?: return null) {
        val m = (field.value as? ProtoValue.Bytes)?.let { runCatching { ProtoMessage.parse(it.value) }.getOrNull() } ?: continue
        if (m.message(1)?.string(1) != id) continue
        val text = m.string(2) ?: continue
        return Regex("\"t\"\\s*:\\s*\"([^\"\\\\]*)\"").find(text)?.groupValues?.get(1) ?: text
    }
    return null
}
