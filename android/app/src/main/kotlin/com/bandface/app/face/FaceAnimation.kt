// SPDX-License-Identifier: LicenseRef-BandFace
// Анімація прев'ю як в iOS: кадри циферблата один раз малюються у файл кешу (`file`), далі програється цей файл.
// Номер кадру визначає лише годинник екрана, тож швидкість — як на браслеті. Кадри розпаковуються у фоні наперед,
// у мить показу кадр уже готовий.
package com.bandface.app.face

import android.graphics.Bitmap
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.runtime.withFrameNanos
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import com.bandface.kit.face.GifEncoder
import com.bandface.kit.face.GifReader
import com.bandface.kit.face.Sheet
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import java.nio.IntBuffer
import java.util.concurrent.atomic.AtomicInteger
import kotlin.math.ceil
import kotlin.math.max

class FaceAnimation(private val file: ByteArray) {
    private class Frame(width: Int, height: Int) {
        val bitmap: Bitmap = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888).apply { setHasAlpha(false) }
        val image = bitmap.asImageBitmap()
        var start = 0L
    }

    /** Кадр, який зараз на екрані */
    var shown by mutableStateOf<ImageBitmap?>(null)
        private set

    /** Стан програвання: живе, лише поки анімацію видно */
    internal class Player(file: ByteArray) {
        val gif = GifReader(file)
        private val colors = IntArray(256) { val r = gif.palette(it * 3); val g = gif.palette(it * 3 + 1); val b = gif.palette(it * 3 + 2)
            (255 shl 24) or (g shl 8) or if (Picture.RED_FIRST) (b shl 16) or r else (r shl 16) or b }
        private val out = IntArray(gif.width * gif.height)
        private val cycle = gif.ends.last()

        private fun frame(ms: Long): Int { val pos = ms % cycle; return gif.ends.indexOfFirst { it > pos }.let { if (it < 0) gif.count - 1 else it } }

        /** Кадр на мить `ms` від початку */
        fun draw(b: Bitmap, ms: Long) {
            gif.seek(frame(ms))
            val px = gif.pixels; val a = gif.touched
            for (y in a.y0 until a.y1) for (i in y * gif.width + a.x0 until y * gif.width + a.x1) out[i] = colors[px[i].toInt() and 255]
            a.clean()
            b.copyPixelsFromBuffer(IntBuffer.wrap(out))
        }

        /** Коли картинка зміниться наступного разу (частіше за 60 разів на секунду екран не показує) */
        fun next(ms: Long): Long = max(ceil((ms / cycle).toLong() * cycle + gif.ends[frame(ms)] - 1e-6).toLong(), ms + 16)
    }

    private val playing = Mutex()

    /** Програє, доки не скасують: лише поки капсулу видно на екрані */
    suspend fun play() = playing.withLock {
        val player = Player(file)
        if (player.gif.count < 2) return@withLock
        coroutineScope {
            val free = Channel<Frame>(Channel.UNLIMITED)
            val ready = Channel<Frame>(Channel.UNLIMITED)
            var now = 0L
            // один кадр на екрані, один щойно знятий з екрана, решта — готові наперед
            repeat(AHEAD + 2) { free.trySend(Frame(player.gif.width, player.gif.height)) }
            launch(Dispatchers.Default) {
                var at = 0L
                while (true) {
                    val f = free.receive()
                    player.draw(f.bitmap, at)
                    f.start = at
                    ready.send(f)
                    at = player.next(at)
                    // телефон не встигає показати стільки кадрів — беремо той, що потрібен зараз, черги немає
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

        /** Sprite шару, зокрема всередині віджетів і слотів */
        private fun moves(p: FaceProject, ref: String?, depth: Int): Boolean {
            val res = p.resourceRef(ref) ?: return false
            if (depth > 5) return false
            return when (res.tag) {
                "Sprite" -> true
                "Widget" -> res.all("Item").any { moves(p, it.string("ref"), depth + 1) }
                "Slot" -> moves(p, res.first("Item")?.string("ref"), depth + 1)
                else -> false
            }
        }

        /** Файл анімації теми; null — на екрані нічого не рухається. Кадри з кроком першого Sprite, не більше 120, як в iOS */
        suspend fun file(p: FaceProject, height: Int, theme: Int = 0, color: Int = 0): ByteArray? {
            val r = FaceRenderer(p).apply { colorVariant = color }
            val layers = p.layouts(theme)
            val sprites = layers.mapNotNull { p.resourceRef(it.string("ref")) }.filter { it.tag == "Sprite" }
            val first = sprites.firstOrNull() ?: return null
            var pixels = 0L
            val count = sprites.maxOf { s -> r.frames(p.resourceRef(s.string("ref"))).also { f -> pixels += f.sumOf { it.width.toLong() * it.height } }.size }
            if (count < 2) return null
            r.reuseSpriteFrames = pixels * 4 > FaceProject.CACHE_BYTES / 2
            val step = max(1, first.int("interval", 100))
            val stride = (count + 119) / 120

            val c = r.sheet(height / FaceRenderer.HEIGHT.toDouble())
            // `under` — усе, що під першим рухомим шаром; `still` — усі нерухомі шари разом. Кадр перемальовується лише там,
            // де рухомі шари справді щось малюють, решта береться зі `still`
            val moving = BooleanArray(layers.size) { moves(p, layers[it].string("ref"), 0) }
            val from = moving.indexOf(true).coerceAtLeast(0)
            r.draw(c, theme) { it < from }
            val under = c.pixels.copyOf()
            for (i in from until layers.size) if (!moving[i]) r.draw(c, layers[i])
            val still = c.pixels.copyOf()
            val total = (count + stride - 1) / stride
            val gif = GifEncoder(c.width, c.height, still, total)
            // Кадри не залежать один від одного: їх малюють кілька ядер, у кожного своє полотно
            val turn = AtomicInteger()
            fun draw(r: FaceRenderer, c: Sheet) {
                var last = Sheet.Area(0, 0, c.width, c.height)
                while (true) {
                    val i = turn.getAndIncrement()
                    if (i >= total) return
                    r.timeMs = Math.floor((i * stride + 0.5) * step / 1000 * 1000)
                    c.copy(still, last)
                    last = c.reach { for (l in layers.indices) if (moving[l]) r.draw(c, layers[l]) }
                    c.copy(under, last)
                    c.within(last) { for (l in from until layers.size) r.draw(c, layers[l]) }
                    gif.add(i, c.pixels, last, step * stride)
                }
            }
            coroutineScope {
                repeat(GifEncoder.cores - 1) {
                    launch(Dispatchers.Default) {
                        val other = FaceRenderer(p).apply { colorVariant = color; reuseSpriteFrames = r.reuseSpriteFrames }
                        draw(other, other.sheet(height / FaceRenderer.HEIGHT.toDouble()))
                    }
                }
                draw(r, c)
            }
            return gif.encode(count * step)
        }
    }
}
