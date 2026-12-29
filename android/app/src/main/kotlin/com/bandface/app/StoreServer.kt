package com.bandface.app

import android.content.Context
import androidx.annotation.StringRes
import com.bandface.kit.FaceFile
import org.json.JSONObject
import java.io.File
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest

class StoreError(@StringRes val text: Int, vararg val args: Any) : Exception("store $text")

/** Перегляди й завантаження запису, усі мови разом */
class StoreStats(val views: Int, val downloads: Int)

/** Сервер магазину й кеш на диску. Усе блокує потік: викликати не з головного */
class StoreServer(ctx: Context) {
    private val dir = File(ctx.cacheDir, "Store")

    private fun open(path: String) = (URL(BASE + path).openConnection() as HttpURLConnection).apply { connectTimeout = 10_000; readTimeout = 20_000 }

    /** Тіло відповіді 200. З'єднання не закриваємо: наступні запити йдуть ним самим */
    private fun HttpURLConnection.body(): ByteArray? = if (responseCode == 200) inputStream.use { it.readBytes() } else { disconnect(); null }
    private fun load(path: String): ByteArray? = try { open(path).body() } catch (e: IOException) { null }

    /** Цілком або ніяк: обірваний запис не лишає зіпсованого файла */
    private fun save(to: File, data: ByteArray) {
        runCatching {
            dir.mkdirs()
            val part = File.createTempFile("part", null, dir)
            part.writeBytes(data)
            if (!part.renameTo(to)) part.delete()
        }
    }

    private fun catalogFile(band: Int?) = File(dir, if (band == null) "catalog.json" else "catalog-b$band.json")

    /** Збережений каталог цієї моделі — одразу й без мережі */
    fun cachedCatalog(band: Int?): StoreCatalog? = runCatching { StoreCatalog(catalogFile(band).readText().substringAfter('\n')) }.getOrNull()

    /** Свіжий каталог; null — не змінився або немає мережі. Перший рядок файла — позначка версії: незмінений каталог не завантажується */
    fun catalog(band: Int?): StoreCatalog? = runCatching {
        val file = catalogFile(band)
        val c = open("catalog.json" + if (band == null) "" else "?band=$band")
        if (file.exists()) file.useLines { it.firstOrNull() }?.ifEmpty { null }?.let { c.setRequestProperty("If-None-Match", it) }
        val data = c.body() ?: return null
        StoreCatalog(data.toString(Charsets.UTF_8)).also {
            save(file, (c.getHeaderField("ETag") ?: "").toByteArray() + '\n'.code.toByte() + data)
            prune(it)
        }
    }.getOrNull()

    /** Прибирає картинки, на які новий каталог уже не посилається */
    private fun prune(catalog: StoreCatalog) {
        val keep = catalog.pictures.mapTo(HashSet()) { local(it).name }
        dir.listFiles()?.forEach { if (it.name !in keep && !it.name.endsWith(".json") && !it.name.endsWith(".tmp")) it.delete() }
    }

    private fun local(path: String) = File(dir, path.replace('/', '_'))
    fun has(path: String) = local(path).exists()

    /** Прев'ю («b/<відбиток вмісту>.png»): файл із такою назвою не змінюється ніколи, тож завантажується один раз */
    fun file(path: String): ByteArray? {
        val f = local(path)
        if (f.exists()) runCatching { f.readBytes() }.getOrNull()?.takeIf { it.isNotEmpty() }?.let { return it }
        return load(path)?.also { save(f, it) }
    }

    private val statsFile = File(dir, "stats.json")
    private fun parseStats(text: String): Map<String, StoreStats> = JSONObject(text).getJSONObject("stats").let { all ->
        all.keys().asSequence().associateWith { key -> all.getJSONObject(key).run { StoreStats(getInt("views"), getInt("downloads")) } }
    }
    fun cachedStats(): Map<String, StoreStats> = runCatching { parseStats(statsFile.readText()) }.getOrDefault(emptyMap())
    /** Свіжі числа; null — сервер не відповів */
    fun stats(): Map<String, StoreStats>? = runCatching { load("stats.json")?.let { d -> parseStats(d.toString(Charsets.UTF_8)).also { save(statsFile, d) } } }.getOrNull()

    /** +1 перегляд; помилки не важливі */
    fun sendView(key: String) { runCatching { open("view/$key").run { requestMethod = "POST"; doOutput = true; setFixedLengthStreamingMode(0); outputStream.close(); body() } } }

    /** Файл для встановлення: перевіряються розмір, відбиток і ID */
    fun download(v: StoreVariant): FaceFile {
        val c = open(v.download)
        val data = try { c.body() ?: throw StoreError(R.string.store_failed, c.responseCode) } catch (e: IOException) { throw StoreError(R.string.store_offline) }
        val hash = MessageDigest.getInstance("SHA-256").digest(data).joinToString("") { "%02x".format(it) }
        val face = if (data.size == v.size && hash == v.sha256) runCatching { FaceFile(data) }.getOrNull() else null
        if (face == null || face.id != v.id) throw StoreError(R.string.store_damaged)
        return face
    }

    companion object { private const val BASE = "https://bandface-store.bfapp.workers.dev/" }
}
