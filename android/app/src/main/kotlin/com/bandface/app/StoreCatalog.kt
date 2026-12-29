package com.bandface.app

import android.content.Context
import org.json.JSONObject
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.util.Locale

/** Каталог магазину (catalog.json, формат 3). Поки що лише для меню: які циферблати на браслеті — з магазину, їхні назви, версії й картинки */
class StoreCatalog private constructor(private val faces: List<Face>) {
    private class Face(val version: String, val name: Map<String, String>, val variants: List<Variant>)
    private class Variant(val key: String, val id: String, val size: Long, val langs: List<String>, val date: String?, val picture: String?)
    /** `picture` — «b/<відбиток вмісту>.png»; відбиток — ключ мініатюри */
    class Item(val id: String, val name: String, val version: String, val size: Long, val picture: String?) {
        val pictureKey = picture?.substringAfterLast('/')?.substringBefore('.')
    }

    val ids = faces.flatMap { f -> f.variants.map { it.id } }.toSet()

    /** Циферблати магазину, що є на браслеті: саме тими варіантами, які встановлено */
    fun onBand(ids: Set<String>, phone: List<Locale>): List<Item> = faces.flatMap { f ->
        f.variants.filter { it.id in ids }.sortedBy { it.key }.map { v -> Item(v.id, text(f.name, v, phone), f.version, v.size, v.picture) }
    }

    /** Текст мовою телефона, інакше мовою варіанта, інакше англійською чи українською — порядок як в iOS */
    private fun text(all: Map<String, String>, v: Variant, phone: List<Locale>): String {
        val order = phone.flatMap { l ->
            val code = when (l.language) { "no", "nn" -> "nb"; "in" -> "id"; else -> l.language }
            when {
                code == "pt" && l.country.isNotEmpty() && l.country != "BR" -> listOf("pt-PT", code)
                code == "zh" && (l.script == "Hant" || l.country in setOf("TW", "HK", "MO")) -> listOf("zh-Hant", code)
                else -> listOf(code)
            }
        } + v.langs + listOf("en", "uk")
        for (l in order) {
            if (l == "en" && v.date == "mdy" && "en" in v.langs) all["en-US"]?.takeIf { it.isNotEmpty() }?.let { return it }
            all[l]?.takeIf { it.isNotEmpty() }?.let { return it }
        }
        return all.values.firstOrNull { it.isNotEmpty() } ?: ""
    }

    companion object {
        private const val BASE = "https://bandface-store.bfapp.workers.dev/"

        private fun parse(text: String): StoreCatalog {
            val list = JSONObject(text).getJSONArray("faces")
            return StoreCatalog(List(list.length()) { i ->
                val f = list.getJSONObject(i)
                val name = f.getJSONObject("name")
                val variants = f.getJSONObject("variants")
                Face(f.getString("version"), name.keys().asSequence().associateWith { name.getString(it) }, variants.keys().asSequence().map { key ->
                    val v = variants.getJSONObject(key)
                    val langs = v.optJSONArray("langs")
                    Variant(key, v.getString("faceId"), v.getLong("size"), List(langs?.length() ?: 0) { langs!!.getString(it) }, v.optString("date"),
                        v.optJSONArray("styles")?.optJSONObject(0)?.optJSONArray("previews")?.optJSONObject(0)?.optString("main")?.ifEmpty { null })
                }.toList())
            })
        }

        private fun saved(ctx: Context, band: Int?) = File(ctx.cacheDir, if (band == null) "catalog.json" else "catalog-b$band.json")

        /** Збережений каталог цієї моделі — одразу й без мережі. Викликати не з головного потоку */
        fun cached(ctx: Context, band: Int?): StoreCatalog? = runCatching { parse(saved(ctx, band).readText().substringAfter('\n')) }.getOrNull()

        /** Свіжий каталог; null — не змінився або немає мережі. Перший рядок файла — позначка версії: незмінений каталог не завантажується */
        fun fetch(ctx: Context, band: Int?): StoreCatalog? = runCatching {
            val file = saved(ctx, band)
            val c = open("catalog.json" + if (band == null) "" else "?band=$band")
            try {
                if (file.exists()) file.useLines { it.firstOrNull() }?.takeIf { it.isNotEmpty() }?.let { c.setRequestProperty("If-None-Match", it) }
                if (c.responseCode != 200) return null
                val text = c.inputStream.use { it.readBytes().toString(Charsets.UTF_8) }
                parse(text).also {
                    val part = File(file.path + ".part")
                    part.writeText((c.getHeaderField("ETag") ?: "") + "\n" + text)
                    part.renameTo(file)
                }
            } finally { c.disconnect() }
        }.getOrNull()

        fun file(path: String): ByteArray? = runCatching {
            val c = open(path)
            try { if (c.responseCode == 200) c.inputStream.use { it.readBytes() } else null } finally { c.disconnect() }
        }.getOrNull()

        private fun open(path: String) = (URL(BASE + path).openConnection() as HttpURLConnection).apply { connectTimeout = 10_000; readTimeout = 15_000 }
    }
}
