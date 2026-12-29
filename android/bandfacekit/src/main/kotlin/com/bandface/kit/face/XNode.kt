// SPDX-License-Identifier: LicenseRef-BandFace
// Дерево manifest.xml: друк і розбір (як в iOS: FaceCompiler/XML.swift). Значення атрибутів зберігаються як сирі байти
// UTF-8 без перетворень; розібрані текст і число запам'ятовуються, бо рендер питає їх щокадру.
package com.bandface.kit.face

import java.io.ByteArrayOutputStream

class FaceFormatError(message: String) : Exception(message)

class XNode(val tag: String, val line: Int = 0, val isComment: Boolean = false) {
    class Attr private constructor(val key: String, private var bytes: ByteArray?, private var chars: String?) {
        constructor(key: String, raw: ByteArray) : this(key, raw, null)
        constructor(key: String, text: String) : this(key, null, text)
        val raw: ByteArray get() = bytes ?: chars!!.toByteArray().also { bytes = it }
        val text: String get() = chars ?: String(bytes!!, Charsets.UTF_8).also { chars = it }
        val int: Int? by lazy(LazyThreadSafetyMode.PUBLICATION) { toInt(text) }
    }

    val attrs = ArrayList<Attr>()
    val kids = ArrayList<XNode>()

    private fun attr(k: String): Attr? {
        for (i in attrs.indices) if (attrs[i].key == k) return attrs[i]
        return null
    }
    fun raw(k: String): ByteArray? = attr(k)?.raw
    fun string(k: String): String? = attr(k)?.text
    fun has(k: String): Boolean = attr(k) != null
    fun int(k: String, default: Int = 0): Int = attr(k)?.int ?: default
    fun float(k: String): Float = int(k).toFloat()
    fun bool(k: String, default: Boolean = false): Boolean {
        val a = attr(k) ?: return default
        a.int?.let { return it != 0 }
        return when (a.text) { "true", "True", "TRUE" -> true; "false", "False", "FALSE" -> false; else -> default }
    }
    val elements: List<XNode> get() = kids.filter { !it.isComment }
    fun first(tag: String): XNode? = kids.firstOrNull { !it.isComment && it.tag == tag }
    fun all(tag: String): List<XNode> = kids.filter { !it.isComment && it.tag == tag }

    fun add(tag: String): XNode = XNode(tag).also { kids.add(it) }
    private fun put(a: Attr): XNode {
        val i = attrs.indexOfFirst { it.key == a.key }
        if (i >= 0) attrs[i] = a else attrs.add(a)
        return this
    }
    fun set(k: String, v: ByteArray): XNode = put(Attr(k, v))
    fun set(k: String, v: String): XNode = put(Attr(k, v))
    fun set(k: String, v: Int): XNode = set(k, v.toString())
    /** Число без знака */
    fun setUnsigned(k: String, v: Int): XNode = set(k, v.toUInt().toString())
    fun set(k: String, v: Boolean): XNode = set(k, if (v) "true" else "false")
    fun remove(k: String) { attrs.removeAll { it.key == k } }
    fun copy(): XNode = XNode(tag, line, isComment).also { n -> n.attrs.addAll(attrs); kids.forEach { n.kids.add(it.copy()) } }

    companion object {
        /** Ціле на початку рядка, як читає його компілятор: «12px» — 12, «0x1F» — 31; null — не число */
        fun toInt(s: String): Int? {
            var i = 0
            while (i < s.length && (s[i] == ' ' || s[i] in '\t'..'\r')) i++
            var v = 0
            val from: Int
            if (i + 1 < s.length && s[i] == '0' && (s[i + 1] == 'x' || s[i + 1] == 'X')) {
                i += 2
                while (i < s.length) { val d = hexDigit(s[i]); if (d < 0) break; v = v * 16 + d; i++ }
                return v
            }
            var neg = false
            if (i < s.length && (s[i] == '+' || s[i] == '-')) { neg = s[i] == '-'; i++ }
            from = i
            while (i < s.length && s[i] in '0'..'9') { v = v * 10 + (s[i] - '0'); i++ }
            return if (i == from) null else if (neg) -v else v
        }
        private fun hexDigit(c: Char): Int = when (c) { in '0'..'9' -> c - '0'; in 'a'..'f' -> c - 'a' + 10; in 'A'..'F' -> c - 'A' + 10; else -> -1 }
    }
}

object Xml {
    fun print(root: XNode): ByteArray {
        val out = ByteArrayOutputStream(1 shl 16)
        fun w(s: String) = out.write(s.toByteArray())
        fun node(e: XNode, depth: Int) {
            repeat(depth * 4) { out.write(0x20) }
            if (e.isComment) { w("<!--${e.tag}-->\n"); return }
            w("<${e.tag}")
            for (a in e.attrs) {
                w(" ${a.key}=\"")
                for (c in a.raw) when (c.toInt()) {
                    0x26 -> w("&amp;"); 0x3C -> w("&lt;"); 0x3E -> w("&gt;"); 0x22 -> w("&quot;"); 0x27 -> w("&apos;")
                    else -> out.write(c.toInt())
                }
                out.write(0x22)
            }
            if (e.kids.isEmpty()) { w("/>\n"); return }
            w(">\n")
            for (k in e.kids) node(k, depth + 1)
            repeat(depth * 4) { out.write(0x20) }
            w("</${e.tag}>\n")
        }
        w("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n")
        node(root, 0)
        return out.toByteArray()
    }

    /** Документ → корінь; null — порожній документ */
    fun parse(d: ByteArray): XNode? {
        val n = d.size
        var p = if (n >= 3 && d[0] == 0xEF.toByte() && d[1] == 0xBB.toByte() && d[2] == 0xBF.toByte()) 3 else 0
        var line = 1
        fun fail(m: String): Nothing = throw FaceFormatError("Error=XML_ERROR_$m Line number=$line")
        fun at(c: Char) = p < n && d[p].toInt() == c.code
        fun adv(k: Int = 1) { repeat(k) { if (p < n) { if (d[p].toInt() == 0x0A) line++; p++ } } }
        fun starts(s: String): Boolean { if (p + s.length > n) return false; for (i in s.indices) if (d[p + i].toInt() != s[i].code) return false; return true }
        fun space() { while (p < n && (at(' ') || at('\t') || at('\n') || at('\r'))) adv() }
        fun skipUntil(s: String, error: String) { while (p < n && !starts(s)) adv(); if (p >= n) fail(error); adv(s.length) }
        fun text(a: Int, b: Int) = String(d, a, b - a, Charsets.UTF_8)
        fun name(): String {
            val s = p
            while (p < n) { val c = d[p].toInt(); if (c < 0 || Character.isLetterOrDigit(c) || c == '_'.code || c == ':'.code || c == '.'.code || c == '-'.code) p++ else break }
            return text(s, p)
        }
        fun value(a: Int, b: Int): ByteArray {
            val out = ByteArrayOutputStream(b - a)
            var i = a
            while (i < b) {
                val c = d[i].toInt()
                if (c == '&'.code) {
                    var e = i
                    while (e < b && e - i <= 12 && d[e].toInt() != ';'.code) e++
                    if (e < b && e - i <= 12) {
                        val ent = text(i + 1, e)
                        val rep = when (ent) {
                            "amp" -> "&"; "lt" -> "<"; "gt" -> ">"; "quot" -> "\""; "apos" -> "'"
                            else -> {
                                val cp = if (ent.startsWith("#x") || ent.startsWith("#X")) ent.drop(2).toIntOrNull(16) else if (ent.startsWith("#")) ent.drop(1).toIntOrNull() else null
                                if (cp != null && Character.isValidCodePoint(cp) && cp !in 0xD800..0xDFFF) String(Character.toChars(cp)) else null
                            }
                        }
                        if (rep != null) { out.write(rep.toByteArray()); i = e + 1; continue }
                    }
                }
                if (c == 0x0D) { out.write(0x0A); i++; if (i < b && d[i].toInt() == 0x0A) i++; continue }
                out.write(c); i++
            }
            return out.toByteArray()
        }
        var root: XNode? = null
        val stack = ArrayList<XNode>()
        while (true) {
            while (p < n && !at('<')) adv()
            if (p >= n) break
            if (starts("<?")) { skipUntil("?>", "PARSING"); continue }
            if (starts("<!--")) {
                adv(4); val s = p
                while (p < n && !starts("-->")) adv()
                if (p >= n) fail("PARSING_COMMENT")
                stack.lastOrNull()?.kids?.add(XNode(text(s, p), isComment = true))
                adv(3); continue
            }
            if (starts("<![CDATA[")) { skipUntil("]]>", "PARSING"); continue }
            if (starts("<!")) { skipUntil(">", "PARSING"); continue }
            if (starts("</")) {
                adv(2)
                val nm = name(); space()
                if (!at('>')) fail("PARSING_ELEMENT")
                adv()
                if (stack.removeLastOrNull()?.tag != nm) fail("MISMATCHED_ELEMENT")
                continue
            }
            adv()
            val el = XNode(name(), line)
            if (el.tag.isEmpty()) fail("PARSING_ELEMENT")
            fun close() { val top = stack.lastOrNull(); if (top != null) top.kids.add(el) else if (root == null) root = el }
            while (true) {
                space()
                if (at('/')) { adv(); if (!at('>')) fail("PARSING_ELEMENT"); adv(); close(); break }
                if (at('>')) { adv(); close(); stack.add(el); break }
                val k = name()
                if (k.isEmpty()) fail("PARSING_ATTRIBUTE")
                space(); if (!at('=')) fail("PARSING_ATTRIBUTE")
                adv(); space()
                if (!at('"') && !at('\'')) fail("PARSING_ATTRIBUTE")
                val q = d[p]; adv()
                val s = p
                while (p < n && d[p] != q) adv()
                if (p >= n) fail("PARSING_ATTRIBUTE")
                val v = value(s, p); adv()
                if (el.has(k)) fail("PARSING_ATTRIBUTE")
                el.attrs.add(XNode.Attr(k, v))
            }
        }
        if (stack.isNotEmpty()) fail("MISMATCHED_ELEMENT")
        return root
    }
}
