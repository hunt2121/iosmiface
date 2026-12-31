// SPDX-License-Identifier: LicenseRef-BandFace
// Превʼю циферблата, написаного на Lua: виконує його код і малює результат у пікселях браслета
// (як в iOS: LuaPreview.swift, FaceRenderer.drawLua). Формат списку — на початку cpp/preview.lua.
package com.bandface.app.face

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Matrix
import android.graphics.Paint
import android.graphics.Path
import android.graphics.PorterDuff
import android.graphics.PorterDuffColorFilter
import android.graphics.RectF
import android.graphics.Typeface
import android.net.Uri
import kotlin.math.min

object LuaPreview {
    init { System.loadLibrary("bandlua") }
    private external fun call(keys: Array<ByteArray>, values: Array<ByteArray>): ByteArray?

    /** Список для малювання; null — код не вдалося виконати або в ньому є те, чого превʼю не вміє; порожньо — на екрані нічого немає */
    fun run(main: String, files: Map<String, ByteArray>, width: Int, height: Int, color: Int, language: String, value: (String) -> Int): List<String>? {
        val input = LinkedHashMap<String, ByteArray>()
        input["main"] = main.toByteArray(); input["w"] = "$width".toByteArray(); input["h"] = "$height".toByteArray(); input["index"] = "$color".toByteArray(); input["lang"] = language.toByteArray()
        // від картинок потрібен лише розмір
        for ((path, d) in files) input["f:$path"] = if (path.endsWith(".png")) d.copyOf(min(d.size, 24)) else d
        // код сам каже, яких значень йому бракує
        repeat(4) {
            val out = call(input.keys.map { it.toByteArray() }.toTypedArray(), input.values.toTypedArray())?.decodeToString() ?: return null
            if (out == "EMPTY") return emptyList()
            if (!out.startsWith("NEED ")) return out.split("\n")
            for (n in out.split(" ").drop(1)) input["v:$n"] = "${value(n)}".toByteArray()
        }
        return null
    }

    fun draw(items: List<String>, width: Int, height: Int, typeface: (Int) -> Typeface, image: (String) -> Bitmap?): Bitmap {
        val b = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888)
        val c = Canvas(b)
        val paint = Paint(Paint.ANTI_ALIAS_FLAG or Paint.FILTER_BITMAP_FLAG)
        fun argb(rgb: Int, opa: Int) = (opa shl 24) or (rgb and 0xFFFFFF)
        for (line in items) {
            val t = line.split(" ")
            fun i(n: Int) = t[n].toInt()
            fun rect(inset: Float = 0f) = RectF(i(1) + inset, i(2) + inset, i(1) + i(3) - inset, i(2) + i(4) - inset)
            paint.colorFilter = null
            when (t[0]) {
                "C" -> {
                    c.save()
                    if (i(5) > 0) c.clipPath(Path().apply { addRoundRect(rect(), i(5).toFloat(), i(5).toFloat(), Path.Direction.CW) }) else c.clipRect(rect())
                }
                "E" -> c.restore()
                "B" -> if (i(3) > 0 && i(4) > 0) {
                    val r = i(5).toFloat()
                    if (i(7) > 0) { paint.color = argb(i(6), i(7)); c.drawRoundRect(rect(), r, r, paint) }
                    if (i(8) > 0 && i(10) > 0) {
                        paint.color = argb(i(9), i(10))
                        val ring = Path().apply { fillType = Path.FillType.EVEN_ODD; addRoundRect(rect(), r, r, Path.Direction.CW) }
                        val inner = rect(i(8).toFloat()); val k = maxOf(0f, r - i(8))
                        if (inner.width() > 0 && inner.height() > 0) ring.addRoundRect(inner, k, k, Path.Direction.CW)
                        c.drawPath(ring, paint)
                    }
                }
                "I" -> {
                    val img = if (i(3) > 0 && i(5) > 0) image(t.drop(10).joinToString(" ")) else null
                    if (img != null) {
                        paint.color = argb(0, i(3))
                        if (i(9) > 0) paint.colorFilter = PorterDuffColorFilter(argb(i(8), i(9)), PorterDuff.Mode.SRC_ATOP)
                        val k = i(5) / 256f
                        c.drawBitmap(img, Matrix().apply {
                            setTranslate(-i(6).toFloat(), -i(7).toFloat()); postScale(k, k); postRotate(i(4) / 10f)
                            postTranslate((i(1) + i(6)).toFloat(), (i(2) + i(7)).toFloat())
                        }, paint)
                    }
                }
                "T" -> {
                    paint.color = argb(i(6), i(7)); paint.textSize = i(4).toFloat()
                    paint.typeface = typeface(when (t[5].lowercase()) { "thin" -> 100; "light" -> 300; "medium" -> 500; "semibold" -> 600; "demibold", "bold" -> 700; "heavy" -> 900; else -> 400 })
                    val s = Uri.decode(t[10])
                    val m = paint.fontMetrics
                    c.drawText(s, i(1) - paint.measureText(s) * i(8) / 2, i(2) - (m.descent - m.ascent) * i(9) / 2 - m.ascent, paint)
                }
            }
        }
        return b
    }
}
