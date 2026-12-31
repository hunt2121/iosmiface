package com.bandface.app

import android.content.Context
import android.content.res.Resources
import android.text.format.DateFormat
import androidx.compose.runtime.Immutable
import org.json.JSONArray
import org.json.JSONObject
import java.time.LocalDate
import java.util.Locale

/** Каталог магазину (catalog.json, формат 3), як в iOS. Запис має варіанти — окремий .bin на мову, порядок дати й пристрій;
 *  телефон сам вибирає підхожий (`choose`) */
class StoreCatalog(json: String) {
    private data class Entry(val key: String, val version: String, val whatsNew: Map<String, String>, val updated: LocalDate?, val added: LocalDate?,
                        val name: Map<String, String>, val about: Map<String, String>, val kinds: List<String>, val price: String?, val bands: List<Int>,
                        val variants: Map<String, StoreVariant>)

    private val categories: List<Pair<String, Map<String, String>>>
    private val entries: List<Entry>

    init {
        val root = JSONObject(json)
        categories = root.optJSONArray("categories").objects().map { it.getString("key") to it.getJSONObject("name").texts() }
        entries = root.getJSONArray("faces").objects().map { f ->
            val all = f.getJSONObject("variants")
            Entry(f.getString("id"), f.getString("version"), f.optJSONObject("whatsNew").texts(), f.day("updated"), f.day("added"),
                f.getJSONObject("name").texts(), f.getJSONObject("about").texts(), f.optJSONArray("kinds").strings(), f.text("price"), f.getJSONArray("bands").numbers(),
                all.keys().asSequence().associateWith { key -> StoreVariant(key, all.getJSONObject(key)) })
        }
    }

    /** ID усіх варіантів на браслеті й версія запису */
    val versions: Map<String, String> = entries.flatMap { e -> e.variants.values.map { it.id to e.version } }.toMap()

    /** Файли картинок, які ще потрібні */
    val pictures: Set<String> get() = entries.flatMapTo(HashSet()) { e -> e.variants.values.flatMap { v -> v.styles.flatMap { s -> s.looks.flatMap { listOfNotNull(it.main, it.aod) } + listOfNotNull(s.anim) } } }

    fun categories(phone: PhoneLanguages): List<Pair<String, String>> {
        val used = entries.flatMapTo(HashSet()) { it.kinds }
        return categories.filter { it.first in used }.map { it.first to phone.text(it.second, null) }
    }

    /** Магазин для моделі браслета: чужих циферблатів не показуємо; null — модель невідома, усі. `chosen` — мова, вибрана на сторінці циферблата */
    fun faces(band: Int?, chosen: Map<String, String>, phone: PhoneLanguages): List<StoreFace> = entries.mapNotNull { e ->
        if (band != null && band !in e.bands) return@mapNotNull null
        val key = chosen[e.key]?.takeIf { it in e.variants } ?: choose(e, band, phone) ?: return@mapNotNull null
        face(e, key, band, phone)
    }

    /** Циферблати магазину, що є на браслеті: саме тими варіантами, які встановлено */
    fun onBand(ids: Set<String>, phone: PhoneLanguages): List<StoreFace> = entries.flatMap { e ->
        // файл із кількома мовами — один циферблат: показуємо його мовою телефона
        e.variants.values.filter { it.id in ids }.groupBy { it.id }.values.map { same -> same.singleOrNull()?.key ?: choose(e.copy(variants = same.associateBy { it.key }), null, phone) ?: same.minOf { it.key } }
            .sorted().map { face(e, it, null, phone) }
    }

    private fun forBand(e: Entry, band: Int?) = if (band == null) e.variants else e.variants.filterValues { band in (it.bands ?: e.bands) }

    private fun choose(e: Entry, band: Int?, phone: PhoneLanguages): String? {
        // невідома модель: варіанти для Band 10, якщо є, інакше будь-які
        val variants = forBand(e, band ?: 10).ifEmpty { if (band == null) e.variants else emptyMap() }
        val keys = variants.keys.sorted()
        val english = if (phone.monthFirst) listOf("en-US", "en") else listOf("en", "en-US")
        // перша мова телефона, друга, англійська; англійська — завжди з порядком дати
        for (lang in phone.withRegions(phone.codes.take(2) + "en").flatMap { if (it == "en") english else listOf(it) }) {
            keys.firstOrNull { variants.getValue(it).group == lang }?.let { return it }
            // є лише інший регіон цієї мови
            if (lang != "en") keys.firstOrNull { variants.getValue(it).group.substringBefore('-') == lang }?.let { return it }
        }
        return keys.firstOrNull()
    }

    private fun face(e: Entry, key: String, band: Int?, phone: PhoneLanguages): StoreFace {
        val v = e.variants.getValue(key)
        // один пункт на мову: спершу мови телефона, далі за назвою; позначки браслетів — лише коли модель невідома
        val options = forBand(e, band).values.groupBy { it.group }.map { (lang, same) ->
            val pick = if (lang == v.group) v else same.minBy { it.key }
            val note = if (band == null) (pick.bands ?: e.bands).sorted().joinToString(" · ", " · ") { "B$it" } else ""
            StoreFace.Option(pick.key, phone.groupName(lang) + note) to (lang.take(2) in phone.codes)
        }.sortedWith(compareByDescending<Pair<StoreFace.Option, Boolean>> { it.second }.thenBy { it.first.label }).map { it.first }
        val kinds = categories.toMap()
        return StoreFace(e.key, v, phone.text(e.name, v), phone.text(e.about, v), phone.text(e.whatsNew, v), e.version, e.kinds,
            e.kinds.mapNotNull { k -> kinds[k]?.let { phone.text(it, null) } }, e.price, e.bands, e.added ?: e.updated, e.updated, phone.name(v.lang), options)
    }
}

/** Файл однієї мови: `date` — порядок дати: «dmy», «mdy» (США) або null */
class StoreVariant(val key: String, json: JSONObject) {
    class Style(val name: String, val colors: List<String>, val looks: List<Look>, val anim: String?)
    class Look(val main: String, val aod: String?)

    val id: String = json.getString("faceId")
    val size = json.getInt("size")
    val sha256: String = json.getString("sha256")
    val langs = json.optJSONArray("langs").strings()
    val date = json.text("date")
    val bands = json.optJSONArray("bands")?.numbers()
    val download: String = json.getString("download")
    val colors = json.optJSONArray("colors").strings()
    val styles = json.optJSONArray("styles").objects().map { s ->
        Style(s.optString("name"), s.optJSONArray("colors").strings(), s.getJSONArray("previews").objects().map { Look(it.getString("main"), it.text("aod")) }, s.text("anim"))
    }
    val lang: String get() = langs.firstOrNull() ?: key.take(2)
    /** Пункт вибору мови; англійська з датою місяць/день — окремий */
    val group: String get() = if (lang == "en" && date == "mdy") "en-US" else lang
}

/** Циферблат магазину вибраним варіантом, усі тексти — вже мовою телефона */
@Immutable
class StoreFace(val key: String, val variant: StoreVariant, val name: String, val about: String, val whatsNew: String, val version: String,
                val kindKeys: List<String>, val kinds: List<String>, val price: String?, val bands: List<Int>, val added: LocalDate?, val updated: LocalDate?,
                val language: String, val options: List<Option>) {
    @Immutable class Option(val key: String, val label: String)

    val id: String get() = variant.id
    val styles get() = variant.styles
    val bandsText: String get() = "Band " + bands.joinToString(" · ")

    fun look(style: Int, color: Int): StoreVariant.Look? = styles.getOrNull(style)?.looks?.let { it.getOrNull(color) ?: it.firstOrNull() }
    fun colors(style: Int): List<String> = styles.getOrNull(style)?.colors?.ifEmpty { null } ?: variant.colors
    val main: String? get() = look(0, 0)?.main

    companion object {
        /** «1.10» > «1.9» */
        fun older(a: String, than: String): Boolean {
            val x = a.split('.').map { it.toIntOrNull() ?: 0 }; val y = than.split('.').map { it.toIntOrNull() ?: 0 }
            for (i in 0 until maxOf(x.size, y.size)) { val d = x.getOrElse(i) { 0 } - y.getOrElse(i) { 0 }; if (d != 0) return d < 0 }
            return false
        }
    }
}

/** Мови телефона в порядку налаштувань і порядок дати */
class PhoneLanguages(ctx: Context) {
    private val usa = ctx.getString(R.string.usa)
    val locales = ctx.resources.configuration.locales.let { l -> List(l.size()) { l[it] } }
    private val screen = locales.first()
    /** Без регіонів: uk, en */
    val codes = locales.map(::base).distinct()

    /** Місяць перед днем, як у США: за короткою датою телефона; починається з року — за датою словами */
    val monthFirst: Boolean = run {
        val l = Resources.getSystem().configuration.locales[0]
        var f = DateFormat.getBestDateTimePattern(l, "yMd")
        if (f.indexOf('y') in 0 until f.indexOf('M')) f = DateFormat.getBestDateTimePattern(l, "dMMMM")
        val m = f.indexOf('M'); val d = f.indexOf('d')
        m in 0 until d
    }

    private fun base(l: Locale) = when (l.language) { "no", "nn" -> "nb"; "in" -> "id"; "iw" -> "he"; else -> l.language }

    /** Португальська Португалії й традиційна китайська мають власні тексти — вони попереду */
    fun withRegions(codes: List<String>): List<String> = codes.flatMap { code ->
        val l = locales.firstOrNull { base(it) == code }
        when {
            l != null && code == "pt" && l.country.isNotEmpty() && l.country != "BR" -> listOf("pt-PT", code)
            l != null && code == "zh" && (l.script == "Hant" || l.country in setOf("TW", "HK", "MO")) -> listOf("zh-Hant", code)
            else -> listOf(code)
        }
    }

    /** Текст мовою телефона, інакше мовою варіанта, інакше англійською чи українською */
    fun text(all: Map<String, String>, v: StoreVariant?): String {
        for (l in withRegions(codes) + v?.langs.orEmpty() + listOf("en", "uk")) {
            if (l == "en" && v?.date == "mdy" && "en" in v.langs) all["en-US"]?.ifEmpty { null }?.let { return it }
            all[l]?.ifEmpty { null }?.let { return it }
        }
        return all.values.firstOrNull { it.isNotEmpty() } ?: ""
    }

    /** «Українська», «Португальська (Португалія)» */
    fun name(code: String): String = Locale.forLanguageTag(code).getDisplayName(screen).ifEmpty { code }.replaceFirstChar { it.titlecase(screen) }
    fun groupName(group: String) = if (group == "en-US") "${name("en")} ($usa)" else name(group)

    override fun equals(other: Any?) = other is PhoneLanguages && other.locales == locales && other.monthFirst == monthFirst
    override fun hashCode() = locales.hashCode()
}

private fun JSONArray?.objects(): List<JSONObject> = List(this?.length() ?: 0) { this!!.getJSONObject(it) }
private fun JSONArray?.strings(): List<String> = List(this?.length() ?: 0) { this!!.getString(it) }
private fun JSONArray.numbers(): List<Int> = List(length()) { getInt(it) }
private fun JSONObject?.texts(): Map<String, String> = this?.keys()?.asSequence()?.associateWith { getString(it) }.orEmpty()
private fun JSONObject.text(key: String): String? = if (isNull(key)) null else getString(key).ifEmpty { null }
private fun JSONObject.day(key: String): LocalDate? = text(key)?.let { runCatching { LocalDate.parse(it.take(10)) }.getOrNull() }
