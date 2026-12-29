package com.bandface.app

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Surface
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.BlendMode
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.CompositingStrategy
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.unit.dp

/** Плитки налаштувань, як SettingsTile в iOS: ті самі кольори й значки, форма Material — коло */
enum class SettingsTile(val color: Color, val w: Float = 20f, val h: Float = 20f) {
    KEY(Color(0xFF31C857), w = 28f / 3, h = 58f / 3),
    LINK(Color(0xFF17B8C4), w = 24f, h = 24f),
    LOG(Color(0xFF2690FF), w = 46f / 3, h = 58f / 3),
    THEME(Color(0xFFF9AB2C)),
    LANGUAGE(Color(0xFFC473EC)),
    PRIVACY(Color(0xFF5B6CF5)),
    VERSION(Color(0xFF9A9A9C)),
}

@Composable
fun TileIcon(tile: SettingsTile) {
    Surface(Modifier.size(40.dp), shape = CircleShape, color = tile.color) { Box(contentAlignment = Alignment.Center) {
        if (tile == SettingsTile.LINK) androidx.compose.material3.Icon(androidx.compose.ui.res.painterResource(R.drawable.ic_bluetooth), null, Modifier.size(24.dp), tint = Color.White)
        // прорізи (BlendMode.Clear) діють лише всередині значка
        Canvas(Modifier.size(tile.w.dp, tile.h.dp).graphicsLayer { compositingStrategy = CompositingStrategy.Offscreen }) {
            when (tile) {
                SettingsTile.KEY -> key()
                SettingsTile.LINK -> Unit
                SettingsTile.LOG -> doc()
                SettingsTile.THEME -> theme()
                SettingsTile.LANGUAGE -> globe()
                SettingsTile.PRIVACY -> shield()
                SettingsTile.VERSION -> info()
            }
        }
    } }
}

private fun DrawScope.pill(x: Float, y: Float, w: Float, h: Float, blend: BlendMode = BlendMode.SrcOver) =
    drawRoundRect(Color.White, Offset(x, y), Size(w, h), CornerRadius(minOf(w, h) / 2), blendMode = blend)

private fun DrawScope.key() {
    val w = size.width; val h = size.height; val s = w * 0.36f; val th = h * 0.085f
    drawCircle(Color.White, w / 2, Offset(w / 2, w / 2))
    pill(w / 2 - s / 2, w * 0.8f, s, h - w * 0.8f)
    pill(w / 2, h * 0.60f, w * 0.42f, th)
    pill(w / 2, h * 0.77f, w * 0.30f, th)
    drawCircle(Color.White, w * 0.17f, Offset(w / 2, w * 0.42f), blendMode = BlendMode.Clear)
}

private fun DrawScope.doc() {
    val w = size.width; val h = size.height
    val f = w * 0.36f; val g = w * 0.07f; val r = w * 0.17f; val lh = h * 0.068f
    drawPath(Path().apply {
        moveTo(r, 0f); lineTo(w - f - g, 0f); lineTo(w - f - g, f + g); lineTo(w, f + g); lineTo(w, h - r)
        quadraticTo(w, h, w - r, h); lineTo(r, h); quadraticTo(0f, h, 0f, h - r); lineTo(0f, r); quadraticTo(0f, 0f, r, 0f); close()
    }, Color.White)
    drawPath(Path().apply {
        moveTo(w - f, 0f); lineTo(w, f); lineTo(w - f + r * 0.6f, f); quadraticTo(w - f, f, w - f, f - r * 0.6f); close()
    }, Color.White)
    for ((y, k) in listOf(0.5f to 1f, 0.66f to 1f, 0.82f to 0.62f)) pill(w * 0.24f, h * y - lh / 2, w * 0.52f * k, lh, BlendMode.Clear)
}

private fun DrawScope.theme() {
    val d = size.width; val ring = d * 0.1f; val inner = d - 2 * (ring + d * 0.09f)
    drawCircle(Color.White, (d - ring) / 2, style = Stroke(ring))
    drawArc(Color.White, 90f, 180f, true, Offset((d - inner) / 2, (d - inner) / 2), Size(inner, inner))
}

private fun DrawScope.globe() {
    val d = size.width; val gap = d * 0.085f
    drawCircle(Color.White)
    for (k in listOf(-0.19f, 0.19f)) drawRect(Color.White, Offset(0f, d / 2 + d * k - gap / 2), Size(d, gap), blendMode = BlendMode.Clear)
    drawOval(Color.White, Offset(d * 0.27f, -d * 0.08f), Size(d * 0.46f, d * 1.16f), style = Stroke(gap), blendMode = BlendMode.Clear)
}

private fun DrawScope.shield() {
    val d = size.width; val k = 0.5523f
    drawPath(Path().apply {
        moveTo(d * 0.12f, d * 0.17f); lineTo(d * 0.5f, d * 0.03f); lineTo(d * 0.88f, d * 0.17f); lineTo(d * 0.88f, d * 0.54f)
        cubicTo(d * 0.88f, d * (0.54f + 0.44f * k), d * (0.5f + 0.38f * k), d * 0.98f, d * 0.5f, d * 0.98f)
        cubicTo(d * (0.5f - 0.38f * k), d * 0.98f, d * 0.12f, d * (0.54f + 0.44f * k), d * 0.12f, d * 0.54f); close()
    }, Color.White)
    drawPath(Path().apply { moveTo(d * 0.33f, d * 0.5f); lineTo(d * 0.46f, d * 0.63f); lineTo(d * 0.69f, d * 0.36f) }, Color.White,
        style = Stroke(d * 0.095f, cap = StrokeCap.Round, join = StrokeJoin.Round), blendMode = BlendMode.Clear)
}

private fun DrawScope.info() {
    val d = size.width
    drawCircle(Color.White)
    drawCircle(Color.White, d * 0.07f, Offset(d / 2, d * 0.28f), blendMode = BlendMode.Clear)
    pill(d * 0.44f, d * 0.42f, d * 0.12f, d * 0.36f, BlendMode.Clear)
}
