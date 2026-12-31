// SPDX-License-Identifier: LicenseRef-BandFace
// Кольори циферблата (як в iOS: ColorVariants.swift): таблиця colorGroupTable, а в темі — які з них доступні стилю.
// Картинка без варіанта для вибраного кольору однакова в усіх кольорах.
package com.bandface.app.face

import com.bandface.kit.face.XNode

object ColorVariants {
    /** «#RRGGBB», перший — основний; порожньо — вибору немає */
    fun colors(p: FaceProject): List<String> =
        (p.root.string("colorGroupTable") ?: p.root.string("recolorTable"))?.split(",")?.map(::normalize)?.filter { it.isNotEmpty() } ?: emptyList()

    /** Кольори стилю: основний перший, далі вибрані для цього стилю. Без списку — усі, а якщо він є в іншого стилю — лише основний */
    fun colors(p: FaceProject, style: Int): List<String> {
        val all = colors(p)
        val raw = p.theme(style)?.string("colorGroup")
        if (all.size < 2) return all
        if (raw == null) return if (p.styleThemes.any { p.theme(it)?.string("colorGroup") != null }) listOf(all[0]) else all
        val own = raw.split(",").map(::normalize).filter { it in all }
        return (listOf(all[0]) + own).distinct()
    }

    fun normalize(s: String): String {
        val t = s.trim().uppercase()
        val hex = if (t.startsWith("#")) t.drop(1) else if (t.startsWith("0X")) t.drop(2) else t
        return if (hex.length == 6 && hex.all { it in '0'..'9' || it in 'A'..'F' }) "#$hex" else ""
    }

    /** Версія картинки для кольору; null — її немає */
    fun variant(p: FaceProject, base: XNode, index: Int): XNode? {
        val color = colors(p).getOrNull(index) ?: return null
        val name = base.string("name") ?: return null
        if (index < 1) return null
        return p.resources.kids.firstOrNull { !it.isComment && it.tag == base.tag && it.string("name") == name && normalize(it.string("colorGroup") ?: "") == color }
    }

    /** Колір, яким браслет сам перефарбовує картинки з recolorEnable; null — не перефарбовує */
    fun tint(p: FaceProject, node: XNode, index: Int): Int? {
        if (index < 1 || node.string("recolorEnable") != "true") return null
        return p.root.string("recolorTable")?.split(",")?.map(::normalize)?.getOrNull(index)?.takeIf { it.isNotEmpty() }?.drop(1)?.toInt(16)
    }
}
