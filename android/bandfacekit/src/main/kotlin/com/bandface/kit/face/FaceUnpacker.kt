// SPDX-License-Identifier: LicenseRef-BandFace
// .bin → дерево manifest.xml і картинки (як в iOS: FaceCompiler/Unpacker.swift). На відміну від iOS картинки не пишуться
// в PNG і не читаються назад: проєкт тримає посилання на них просто у файлі.
package com.bandface.kit.face

/** Файл проєкту циферблата: картинка з .bin або готові байти (PNG, Lua…) */
sealed interface FaceEntry {
    class Packed(val image: PackedImage) : FaceEntry
    class Bytes(val data: ByteArray) : FaceEntry
}

class UnpackedFace(val root: XNode, val files: MutableMap<String, FaceEntry>)

class FaceUnpacker private constructor(private val b: ByteArray) {
    companion object {
        /** Кидає FaceFormatError, якщо файл пошкоджений або невідомого вигляду */
        fun unpack(data: ByteArray): UnpackedFace = FaceUnpacker(data).build()

        fun normalizedPath(p: String): String {
            if ('\\' !in p && "//" !in p && "./" !in p && !p.startsWith("/") && !p.endsWith("/") && p != "." && p != "..") return p
            val parts = ArrayList<String>()
            for (c in p.replace('\\', '/').split('/')) when {
                c.isEmpty() || c == "." -> Unit
                c == ".." && parts.isNotEmpty() -> parts.removeAt(parts.size - 1)
                else -> parts.add(c)
            }
            return parts.joinToString("/")
        }

        private val short = mapOf(2 to "Image", 3 to "ImageArray", 4 to "Sprite", 5 to "File", 6 to "Translation", 8 to "Slot", 9 to "Widget", 10 to "Condition")
        private val dataShort = arrayOf("Text", "ImageNumber", "ImageValues", "Pointer", "ArcProgress", "LineProgress")
        private fun hex(v: Int) = "%X".format(v)
        private fun hex6(v: Int) = "#%06X".format(v and 0xFFFFFF)
        /** Десяті частки градуса: ціле або з однією цифрою після крапки */
        private fun d10(v: Int): String = if (v % 10 == 0) (v / 10).toString() else "${if (v < 0) "-" else ""}${Math.abs(v) / 10}.${Math.abs(v) % 10}"
    }

    // за межами файла — нулі
    private fun u16(o: Int) = b.b(o) or (b.b(o + 1) shl 8)
    private fun u32(o: Int) = u16(o) or (u16(o + 2) shl 16)
    private fun cstr(o: Int, n: Int): ByteArray {
        var e = o
        while (e < o + n && e in b.indices && b[e] != 0.toByte()) e++
        return if (o in b.indices) b.copyOfRange(o, e) else ByteArray(0)
    }
    private fun slice(o: Int, n: Int): ByteArray {
        if (n <= 0) return ByteArray(0)
        val size = minOf(n, maxOf(b.size, 1 shl 20))
        return if (o >= 0 && o + size <= b.size) b.copyOfRange(o, o + size) else ByteArray(size) { b.b(o + it).toByte() }
    }

    private class Theme(val at: Int, val flags: Int, val preview: Int, val extra: IntArray, val tables: Array<IntArray>) {
        val items = Array(tables.size) { ArrayList<Item>() }
        var previewItem: Item? = null
    }

    private val recolors = b.b(0x1D)
    private val colors: IntArray
    /** Формат Band 11 */
    private val ext = u16(4) >= 3
    private val entry: Int
    private val themes = ArrayList<Theme>()
    private val globals = ArrayList<Item>()
    private val registry = HashMap<Int, Item>()
    private val themeRegistry = HashMap<Long, Item>()
    private var newFlavor = false
    private val files = LinkedHashMap<String, FaceEntry>()

    init {
        if (b.size < 0xA8 || b[0] != 0x5A.toByte() || b[1] != 0xA5.toByte()) throw FaceFormatError("Not a watchface")
        val n = recolors.toLong() + (u32(0x18).toLong() and 0xFFFFFFFFL)
        if (0xA8 + 4 * n > b.size) throw FaceFormatError("Bad color table")
        colors = IntArray(n.toInt()) { u32(0xA8 + 4 * it) }
        var off = 0xA8 + 4 * colors.size
        // старий формат: запис теми 0x58; розмір видно з місця першої таблиці
        val old = u32(4) == 0 && (u32(off + 12).toLong() and 0xFFFFFFFFL) < off + 0xA0L * b.b(0x1C)
        entry = if (ext) 0xB0 else if (old) 0x58 else 0xA0
        val tables = if (ext) 12 else 10
        repeat(b.b(0x1C)) {
            val k = if (entry >= 0xA0) (u32(off + if (ext) 0xAC else 0x9C) shr 2) and 0xFF else 0
            val at = off
            themes.add(Theme(at, u32(at), u32(at + 4), IntArray(k) { u32(at + entry + 4 * it) }, Array(tables) { intArrayOf(u32(at + 8 + 8 * it), u32(at + 12 + 8 * it)) }))
            off += entry + 4 * k
        }
        for ((t, th) in themes.withIndex()) {
            if (th.preview != 0 && th.preview != -1) th.previewItem = Item(2, 0, t, th.preview, 12 + u32(th.preview + 8))
            if (entry == 0xA0 && u32(th.at + 0x58) == -1) globals.add(Item(6, u32(th.at + 0x5C), t, u32(th.at + 0x64), u32(th.at + 0x68)))
        }
        for ((t, th) in themes.withIndex()) for ((ty, table) in th.tables.withIndex()) {
            for (i in 0 until table[0].coerceIn(0, b.size / 16)) {
                val r = table[1] + 16 * i
                val id = u32(r); val o = u32(r + 8); val n1 = u32(r + 12)
                if (n1 == 0 || o == 0) continue
                val type = id ushr 24
                if (type > 10 || type == 1) throw FaceFormatError("Unknown item: ${hex(id)}")
                val it = Item(type, id, t, o, n1)
                th.items[ty].add(it)
                registry.putIfAbsent(id, it)
                themeRegistry.putIfAbsent(key(t, id), it)
            }
        }
    }

    private fun key(theme: Int, id: Int) = (theme.toLong() shl 32) or (id.toLong() and 0xFFFFFFFFL)

    /** Спершу ресурс тієї самої теми, далі — з інших */
    private fun ref(id: Int, theme: Int): String {
        if (id == 0) return "@"
        val it = themeRegistry[key(theme, id)] ?: registry[id] ?: throw FaceFormatError("Unknown resource with uid=%x".format(id))
        return "@" + it.name
    }

    private fun build(): UnpackedFace {
        val root = XNode("Watchface")
        val translated = u32(0x68) == -1
        root.set("id", cstr(0x28, 0x40))
        if (translated) root.set("name", "@Translation_${u32(0x6C).toUInt()}") else root.set("name", cstr(0x68, 0x40))
        if (newFlavor) root.set("exeFlavor", "2")
        if (ext || (u32(4) != 0x10000 && u32(4) != 0)) root.set("hdr4", "0x" + hex(u32(4)))
        if (ext) root.set("hdr10", "0x" + hex(u32(0x10)))
        if (u32(8) != 0x10000) root.set("hdr8", "0x" + hex(u32(8)))
        if (u32(0x14) != 0) root.set("hdr14", "0x" + hex(u32(0x14)))
        if (b.b(0x1E) and 2 != 0) root.set("hdr1e", "0x2")
        if (recolors != 0) root.set("recolorTable", colors.take(recolors).joinToString(",") { hex6(it) })
        if (u32(0x18) != 0) root.set("colorGroupTable", colors.drop(recolors).joinToString(",") { hex6(it) })
        if (translated) {
            val o = u32(0x74); val n = u32(0x78)
            if (n >= 8 && o > 0 && o.toLong() + n <= b.size) translations(root.add("HeaderName"), o, n)
        }
        val res = root.add("Resources")
        for (it in globals) it.xml(res)
        for ((t, th) in themes.withIndex()) {
            res.kids.add(XNode("Resources of theme $t", isComment = true))
            th.previewItem?.xml(res, "preview_$t")
            for (ty in 1 until th.items.size) for (it in th.items[ty]) it.xml(res)
        }
        for ((t, th) in themes.withIndex()) {
            val e = root.add("Theme")
            val aod = if (entry >= 0xA0) u32(th.at + if (ext) 0xAC else 0x9C) and 3 else 0
            e.set("type", if (aod != 0 || (t == 1 && b.b(0x1E) and 4 != 0)) "AOD" else "normal")
            e.set("name", if (entry >= 0xA0) cstr(th.at + if (ext) 0x68 else 0x58, 0x40) else ByteArray(0))
            e.set("bgColor", hex6(th.flags))
            if (th.previewItem != null) e.set("preview", "@preview_$t")
            for (it in th.items[0]) it.xml(e)
            if (th.extra.isNotEmpty()) e.set("colorGroup", th.extra.joinToString(",") { hex6(colors.getOrElse(it) { 0 }) })
        }
        return UnpackedFace(root, files)
    }

    private fun translations(to: XNode, o: Int, n: Int) {
        val mask = (u32(o).toLong() and 0xFFFFFFFFL) or (u32(o + 4).toLong() shl 32)
        var p = 8 + 4 * java.lang.Long.bitCount(mask)
        var k = 0
        for (bit in 0 until 64) if ((mask ushr bit) and 1L != 0L) {
            val len = u32(o + 8 + 4 * k++)
            if (len < 0 || p + len > n) break
            if (len > 0) to.add("Item").set("language", FaceTables.languages.getOrElse(bit) { "lang$bit" }).set("str", slice(o + p, len))
            p += len
        }
    }

    /** Запис ресурсу: байти at…at+n файла, далі — нулі */
    private inner class Item(val type: Int, val id: Int, val theme: Int, val at: Int, val n: Int) {
        private val kind = if (type == 7) u8(3) shr 4 else 0
        val name: String by lazy(LazyThreadSafetyMode.NONE) { "${shortName}_${theme}_${hex(id and 0xFF07FFFF.toInt())}" }
        private val fileName get() = "${shortName}_${theme}_${hex(id)}"
        private val shortName get() = if (type == 7) dataShort[kind] else short[type] ?: "Layout"
        /** Довжини кадрів масиву картинок */
        private val sizes: IntArray

        fun u8(o: Int) = if (o in 0 until n) b.b(at + o) else 0
        fun u16(o: Int) = u8(o) or (u8(o + 1) shl 8)
        fun i16(o: Int) = u16(o).toShort().toInt()
        fun u32(o: Int) = u16(o) or (u16(o + 2) shl 16)
        fun ref(o: Int) = this@FaceUnpacker.ref(u32(o), theme)

        init {
            if (n < 0 || at < 0) throw FaceFormatError("Bad item ${hex(id)}")
            if (type == 2 || type == 3) {
                if (PackedImage.formatName(u8(0)) == null) throw FaceFormatError("Unknown color format: ${u8(0)}")
                if (u16(4).toLong() * u16(6) > 16_000_000) throw FaceFormatError("Image too large: ${u16(4)}x${u16(6)}")
            }
            sizes = if (type != 3) IntArray(0) else {
                val count = u8(1); val total = u32(8)
                if (u8(2) and 4 != 0) IntArray(count) { u32(12 + 4 * it) }.also { if (count > 0 && it.sum() == total) newFlavor = true }
                else IntArray(count) { total / count }
            }
            if (kind > 5) throw FaceFormatError("Unknown data format: $kind")
            if (type == 7 && kind == 2 && n >= 8 && u16(6) == 0) newFlavor = true
        }

        private fun image(o: Int, len: Int) = PackedImage(b, at + o, len.coerceIn(0, maxOf(0, n - o)), u8(0), u16(4), u16(6))
        private fun packed(o: Int, len: Int) = len >= 8 && PackedImage.isPacked(b, at + o)

        fun xml(parent: XNode, alias: String? = null) {
            when (type) {
                0 -> {
                    val e = parent.add("Layout").set("ref", ref(0)).set("x", i16(4)).set("y", i16(6))
                    if (u32(8) != 0) e.setUnsigned("param", u32(8))
                }
                2 -> {
                    val nm = alias ?: name
                    val file = (if (alias != null && id == 0) alias else fileName) + ".png"
                    val e = parent.add("Image").set("name", nm).set("src", file)
                    imageFlags(e, packed(12, u32(8)), u8(1))
                    files[file] = FaceEntry.Packed(image(12, u32(8)))
                }
                3 -> {
                    var p = 12 + if (u8(2) and 4 != 0) 4 * sizes.size else 0
                    var comp = false
                    val e = parent.add("ImageArray").set("name", name)
                    for ((i, s) in sizes.withIndex()) {
                        val file = "$fileName/$i.png"
                        comp = packed(p, s)
                        files[file] = FaceEntry.Packed(image(p, s))
                        e.add("Image").set("src", file)
                        p += s
                    }
                    imageFlags(e, comp, u8(2))
                }
                4 -> {
                    val e = parent.add("Sprite").set("name", name)
                    if (ext) e.set("ref", ref(8)).set("interval", u16(2)).set("sprFlags", "0x" + hex(u16(0)))
                    else e.set("ref", ref(0)).set("interval", u16(6)).setUnsigned("repeatCount", u32(8))
                }
                5 -> {
                    val size = u32(0) and 0xFFFFFF; val nl = u32(0) ushr 24
                    val fn = cstr(at + 20, minOf(nl, n - 20)).let { if (it.isEmpty()) name else String(it) }
                    parent.add("File").set("name", name).set("filename", fn)
                    files[normalizedPath(fn)] = FaceEntry.Bytes(slice(at + 20 + nl, minOf(size, maxOf(0, n - 20 - nl))))
                }
                6 -> translations(parent.add("Translation").set("name", name), at, n)
                7 -> data(parent)
                8 -> slot(parent.add("Slot").set("name", name))
                9 -> widget(parent.add("Widget").set("name", name))
                10 -> condition(parent.add("Condition").set("name", name))
            }
        }

        private fun imageFlags(e: XNode, comp: Boolean, flags: Int) {
            e.set("compressMethod", if (comp) "RLEReversed" else "none").set("format", PackedImage.formatName(u8(0))!!).set("recolorEnable", flags and 1 != 0)
            if (this@FaceUnpacker.u32(0x18) != 0) {
                val k = (if (id != 0) (id shr 19) and 0x1F else 0) + recolors
                if (k < colors.size) e.set("colorGroup", hex6(colors[k]))
            }
        }

        private fun slot(e: XNode) {
            if (ext && u8(0) == 2 && u16(2) == 0x0070 && n >= 28) {
                e.set("type", "condition").set("condRef", ref(4))
                e.add("Item").set("ref", ref(12)).set("condition", ref(4)).set("selectMethod", "inOrder")
                e.add("Item").set("ref", ref(24))
                return
            }
            when (u16(2) and 0xF0) { 0 -> e.set("type", "widget"); 0x30 -> e.set("type", "appWidget"); else -> e.set("type", "unknown") }
            if (u16(2) and 0xF0 == 0x30) { e.set("appWidgetID", FaceTables.appWidgetById[u16(4)] ?: ("0x" + hex(u16(4)))); return }
            for (i in 0 until u8(0)) e.add("Item").set("ref", ref(4 + 4 * i))
            if (ext) {
                val sf = u16(2) and 0xF0.inv()
                if (sf != 0) e.set("slotFlags", "0x" + hex(sf))
                val o = 4 + 4 * u8(0)
                if (n >= o + 8) e.set("slotTail", "0x${hex(u32(o))},0x${hex(u32(o + 4))}")
            }
        }

        private fun widget(e: XNode) {
            if (u32(0) == -1) e.set("widgetName", ref(4)) else e.set("widgetName", cstr(at, minOf(0x20, n)))
            e.set("groupType", "general")
            val fl = u16(0x2A)
            if (fl and 1 != 0) { if (u32(0x20) != 0) e.set("bg", hex6(u32(0x20))) else e.set("bgFlag", "true") }
            if (u8(0x29) != 0) e.set("pad29", u8(0x29))
            if (fl and 2 != 0) { val j = (fl shr 4) and 0xFF; e.set("jumpApp", FaceTables.jumpById[j] ?: ("unknown:0x" + hex(j))) }
            if (u32(0x24) != 0) e.set("preview", ref(0x24))
            val step = if (ext) 12 else 8
            val count = u8(0x28)
            var p = 0x2C + count * step
            if (fl and 4 != 0) { e.set("editbox", ref(p)); p += 4 }
            if (fl and 0x1000 != 0) { e.set("w", u16(p + 2)).set("h", u16(p)); p += 4 }
            if (fl and 0x2000 != 0) { e.set("args", ref(p)); p += 4 }
            if (fl and 0x4000 != 0) {
                val v = u32(p)
                fun flex(s: Int) = when ((v shr s) and 7) { 1 -> "center"; 2 -> "flex-end"; else -> "flex-start" }
                val gap = (v shr 11) and 0x1FF
                e.set("flex_direction", if (v and 3 == 1) "column" else "row").set("justify_content", flex(2)).set("align_content", flex(5)).set("align_items", flex(8))
                e.set("gap", if (v and 0x100000 != 0) -gap else gap)
            }
            for (i in 0 until count) {
                val o = 0x2C + i * step
                val ie = e.add("Item").set("ref", ref(o + 4)).set("x", i16(o)).set("y", i16(o + 2))
                if (ext && u32(o + 8) != 0) ie.set("itemExtra", "0x" + hex(u32(o + 8)))
            }
        }

        /** Прості гілки — деревом Compare/Param, складніший запис — байтами raw */
        private fun condition(e: XNode) {
            val branches = branches()
            if (branches == null) { e.set("raw", slice(at, n).joinToString("") { "%02X".format(it) }); return }
            e.set("logic_op", "or")
            for (br in branches) {
                val c = e.add("Compare").set("logic_op", "and").set("type", "data")
                for ((src, op, v) in br) c.add("Param").set("value", v).set("source", FaceTables.sourceName(src)).set("operators", op)
            }
        }

        private fun branches(): List<List<Triple<Int, String, Int>>>? {
            if (n < 8 || u16(0) != 0) return null
            val sources = u16(2); val count = u32(4)
            var p = 8 + 2 * sources
            if (sources < 1 || count !in 1..64 || p > n) return null
            val out = ArrayList<List<Triple<Int, String, Int>>>()
            repeat(count) {
                if (p + 8 > n || u16(p) != 1 || u16(p + 6) != 0) return null
                val leaves = u32(p + 2); p += 8
                if (leaves !in 1..2) return null
                val br = ArrayList<Triple<Int, String, Int>>()
                repeat(leaves) {
                    val op = when (u16(p)) { 0 -> "=="; 2 -> ">="; 3 -> "<"; 4 -> "<="; else -> return null }
                    if (p + 8 > n || u16(p + 6) != 0) return null
                    br.add(Triple(u16(p + 2), op, u16(p + 4))); p += 8
                }
                if (br.any { it.first != br[0].first }) return null
                out.add(br)
            }
            if (p != n) return null
            if (out.size >= 2 && out[0].size > 1 && out[0] == out[1]) out.removeAt(1)
            return out
        }

        private fun data(parent: XNode) {
            val align = u8(3) and 3
            val param = u16(6)
            fun begin(tag: String) = parent.add(tag).set("name", name).set("source", FaceTables.sourceName(u16(0))).set("ref", ref(8))
            fun rule(e: XNode) = e.set("renderRule", when (u16(4)) { 2 -> "hideWhenUnitMismatch"; 4 -> "hideWhenOutRange"; else -> "alwaysShow" })
            fun range(e: XNode, o: Int, unsigned: Boolean) {
                for ((k, x) in listOf("valueStart" to o, "valueRange" to o + 4)) {
                    if (u8(x) != 0) e.set(k + "Source", FaceTables.sourceName(u16(x)))
                    else { val v = u32(x) shr 8; if (unsigned) e.setUnsigned(k, v) else e.set(k, v) }
                }
            }
            when (kind) {
                0 -> {
                    val color = u32(8); val w0 = u32(0xC); val w1 = u32(0x10); val g = u32(0x14)
                    val e = parent.add("DataItemText").set("name", name).set("color", hex6(color)).set("opacity", 100 - (color ushr 24) * 100 / 255)
                    val fid = (w0 shr 8) and 0x3F; val fw = (w0 shr 14) and 0xF
                    e.set("fontId", FaceTables.fontIdById[fid] ?: fid.toString()).set("fontWeight", FaceTables.fontWeightById[fw] ?: fw.toString())
                    e.set("letterSpace", (w0 shr 18) and 0xFF).set("align", when (w1 and 7) { 1 -> "center"; 2 -> "right"; else -> "left" })
                    e.set("longMode", when ((w1 shr 3) and 7) { 0 -> "wrap"; 2 -> "scroll"; 3 -> "scroll_circular"; 4 -> "clip"; else -> "dots" })
                    if ((w1 shr 6) and 3 == 0) {
                        e.set("style", "normal").set("lineSpace", u8(0x14).toByte().toInt()).set("w", (g shr 8) and 0x3FF).set("h", (g shr 18) and 0x3FF).set("rotation", d10(i16(0x18)))
                    } else {
                        // «veritcalAlign» — так пише компілятор
                        e.set("style", "arc").set("radius", g and 0x3FF).set("veritcalAlign", when ((g shr 10) and 3) { 1 -> "center"; 2 -> "bottom"; else -> "top" })
                        e.set("startAngle", d10(i16(0x18))).set("span", d10(i16(0x1A)))
                    }
                    val len = u8(0x2C)
                    e.set("string", slice(at + 0x30, minOf(len, maxOf(0, n - 0x30))))
                    for (i in 0 until ((u32(0x2C) shr 8) and 0xF)) e.add("Content").set("source", FaceTables.sourceName(u16(0x30 + len + 2 * i)))
                }
                1 -> {
                    val e = begin("DataItemImageNumber").set("totalDigits", u8(2) and 0xF).set("decimalDigits", u8(2) shr 4)
                    e.set("align", when (align) { 0 -> "right"; 2 -> "center"; else -> "left" }).set("leadingZero", u8(3) and 4 != 0).set("trailingZero", u8(3) and 8 != 0)
                    rule(e).set("rotation", d10(i16(14))).set("decimalOffsetX", u8(12).toByte().toInt()).set("space", u8(13).toByte().toInt())
                    if (u32(16) != 0) e.set("unitIcon", ref(16))
                }
                2 -> {
                    val e = rule(begin("DataItemImageValues")).set("rotation", d10(i16(14)))
                    val values = maxOf(0, (n - 16) / 4)
                    if (u8(13) != (if (values == 0) 0 else if (newFlavor) 6 else 2)) e.set("valFlags", u8(13))
                    for (i in 0 until values) e.add("Param").setUnsigned("value", u32(16 + 4 * i))
                }
                3 -> {
                    val e = rule(begin("DataItemPointer").set("param", param))
                    range(e, 12, false)
                    e.set("pivotX", i16(20)).set("pivotY", i16(22)).set("angleStart", d10(i16(24))).set("angleRange", d10(i16(26)))
                }
                4 -> {
                    val e = begin("DataItemArcProgressBar")
                    if (u32(12) != 0) e.set("bg", ref(12))
                    rule(e.set("endingStyle", if (u32(16) and 1 != 0) "round" else "normal"))
                    if (param != 1000) e.set("param", param)
                    range(e, 20, true)
                    e.set("angleStart", d10(i16(32))).set("angleRange", d10(i16(34))).set("pivotX", i16(28)).set("pivotY", i16(30)).set("barRadius", i16(36)).set("barWidth", i16(38))
                    if (n > 0x28 && u32(40) != 0) e.set("indicatorImage", ref(40)).set("indicatorRadius", i16(44))
                }
                5 -> {
                    val e = begin("DataItemLineProgressBar")
                    if (u32(12) != 0) e.set("bg", ref(12))
                    rule(e)
                    if (param != 1000) e.set("param", param)
                    range(e, 20, true)
                    e.set("startX", i16(28)).set("startY", i16(30)).set("endX", i16(32)).set("endY", i16(34)).set("barWidth", i16(38))
                    if (u32(16) and 2 != 0) e.set("indicatorImage", ref(40)).set("offsetX", i16(44)).set("offsetY", i16(46))
                }
            }
        }
    }
}
