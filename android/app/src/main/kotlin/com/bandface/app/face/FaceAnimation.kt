// SPDX-License-Identifier: LicenseRef-BandFace
// Анімація циферблата зі швидкістю браслета (той самий принцип, що в iOS FaceAnimationView): номер кадру визначає лише
// годинник екрана й interval із файла, паузи між кадрами не додаються й не накопичуються. Кадри готуються у фоні наперед,
// тож у мить показу кадр уже готовий. Малюється просто з файла: без GIF і без втрати кольорів.
package com.bandface.app.face

import android.graphics.Bitmap
import android.graphics.Canvas
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.runtime.withFrameNanos
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import com.bandface.kit.face.XNode
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlin.math.max

class FaceAnimation private constructor(private val r: FaceRenderer, private val theme: Int, private val width: Int, private val height: Int, private val sprites: List<Sprite>) {
    private class Sprite(val interval: Long, val count: Int, val repeats: Boolean)
    /** Частина кадру: шари без анімації складено в одну картинку, шар з анімацією малюється щоразу */
    private class Part(val still: Bitmap?, val layer: XNode?)
    private class Frame(val bitmap: Bitmap) { val image = bitmap.asImageBitmap(); val canvas = Canvas(bitmap); var start = 0L }

    /** Кадр, який зараз на екрані */
    var shown by mutableStateOf<ImageBitmap?>(null)
        private set

    /** Коло анімації, мс; null — кожен Sprite іде своїм колом без кінця */
    private val cycle: Long? = if (sprites.none { it.repeats }) null else sprites.maxOf { it.count } * sprites[0].interval

    private val parts: List<Part> by lazy(LazyThreadSafetyMode.NONE) {
        val out = ArrayList<Part>()
        var still: Bitmap? = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888)
        var c = canvas(still!!)
        r.draw(c, theme, opaque = true) { false }
        for (l in r.p.layouts(theme)) {
            if (moving(r.p, l.string("ref"), 0).isNotEmpty()) {
                still?.let { out.add(Part(it, null)) }
                still = null
                out.add(Part(null, l))
            } else {
                if (still == null) { still = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888); c = canvas(still) }
                r.draw(c, l)
            }
        }
        still?.let { out.add(Part(it, null)) }
        out
    }

    private fun canvas(b: Bitmap) = Canvas(b).also { fit(it, height) }

    /** Стан анімації на мить `ms` від початку */
    internal fun draw(c: Canvas, ms: Long) {
        r.timeMs = (if (cycle == null) ms else ms % cycle).toDouble()
        for (part in parts) {
            if (part.still != null) c.drawBitmap(part.still, 0f, 0f, null)
            else { c.save(); fit(c, height); r.draw(c, part.layer!!); c.restore() }
        }
    }

    /** Коли картинка зміниться наступного разу (частіше за 60 разів на секунду екран не показує) */
    internal fun next(ms: Long): Long {
        val base = if (cycle == null) 0 else ms - ms % cycle
        val t = ms - base
        var n = sprites.minOf { (t / it.interval + 1) * it.interval }
        if (cycle != null) n = minOf(n, cycle)
        return max(base + n, ms + 16)
    }

    private val playing = Mutex()

    /** Програє, доки не скасують: лише поки капсулу видно на екрані */
    suspend fun play() = playing.withLock {
        coroutineScope {
            val free = Channel<Frame>(Channel.UNLIMITED)
            val ready = Channel<Frame>(Channel.UNLIMITED)
            var now = 0L
            // один кадр на екрані, один щойно знятий з екрана, решта — готові наперед
            repeat(AHEAD + 2) { free.trySend(Frame(Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888))) }
            launch(Dispatchers.Default) {
                var at = 0L
                while (true) {
                    val f = free.receive()
                    draw(f.canvas, at)
                    f.start = at
                    ready.send(f)
                    at = next(at)
                    // телефон не встигає намалювати стільки кадрів — беремо той, що потрібен зараз, черги немає
                    if (at < now) at = now
                }
            }
            var current = ready.receive()
            shown = current.image
            var queued = ready.receive()
            var old: Frame? = null
            val begin = withFrameNanos { it }
            while (true) {
                val left = queued.start - now
                if (left > 60) delay(left - 40)   // до зміни далеко — екран не будимо
                val ms = (withFrameNanos { it } - begin) / 1_000_000
                now = ms
                old?.let { free.trySend(it) }
                old = null
                if (queued.start > ms) continue
                var pick = queued
                while (true) {
                    val f = ready.tryReceive().getOrNull() ?: break
                    if (f.start <= ms) { free.trySend(pick); pick = f; continue }
                    queued = f
                    break
                }
                old = current
                current = pick
                shown = pick.image
                if (queued === pick) { old?.let { free.trySend(it) }; old = null; queued = ready.receive() }
            }
        }
    }

    companion object {
        private const val AHEAD = 4

        private fun fit(c: Canvas, height: Int) { val k = height / FaceRenderer.HEIGHT.toFloat(); c.scale(k, k) }

        /** Sprite шару, зокрема всередині віджетів і слотів */
        private fun moving(p: FaceProject, ref: String?, depth: Int): List<XNode> {
            val res = p.resourceRef(ref) ?: return emptyList()
            if (depth > 5) return emptyList()
            return when (res.tag) {
                "Sprite" -> listOf(res)
                "Widget" -> res.all("Item").flatMap { moving(p, it.string("ref"), depth + 1) }
                "Slot" -> moving(p, res.first("Item")?.string("ref"), depth + 1)
                else -> emptyList()
            }
        }

        /** null — на екрані теми нічого не рухається */
        fun of(p: FaceProject, theme: Int, color: Int, width: Int, height: Int): FaceAnimation? {
            val r = FaceRenderer(p).apply { colorVariant = color }
            var pixels = 0L
            val sprites = p.layouts(theme).flatMap { moving(p, it.string("ref"), 0) }.mapNotNull { s ->
                val frames = r.frames(p.resourceRef(s.string("ref")))
                pixels += frames.sumOf { it.width.toLong() * it.height }
                if (frames.size < 2) null else Sprite(max(1, s.int("interval", 100)).toLong(), frames.size, s.int("repeatCount") > 0)
            }
            if (sprites.isEmpty()) return null
            r.reuseSpriteFrames = pixels * 4 > FaceProject.CACHE_BYTES / 2
            return FaceAnimation(r, theme, width, height, sprites)
        }
    }
}
