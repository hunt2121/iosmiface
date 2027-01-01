package com.bandface.app

import android.app.Application
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.Rect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.bandface.app.face.FacePreview
import com.bandface.kit.AppFile
import com.bandface.kit.BandApp
import com.bandface.kit.BandApps
import com.bandface.kit.BandSession
import com.bandface.kit.Command
import com.bandface.kit.PreviewShow
import com.bandface.kit.appMessage
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.ByteArrayOutputStream
import java.security.MessageDigest

/** Показує на браслеті циферблат, відкритий на Головній чи на сторінці магазину, поки натиснуто кнопку «Прев'ю». Міні-застосунок ставиться сам
 *  при першому натисканні, прибрати його можна в «Застосунках». Поведінка — як в iOS */
class BandPreview(private val app: Application, private val line: BandLine) {
    /** Екран із кнопкою */
    enum class Screen { HOME, STORE }
    /** Де кнопку зараз натиснуто; null — ніде */
    var screen by mutableStateOf<Screen?>(null); private set
    /** Міні-застосунок саме ставиться на браслет */
    var installing by mutableStateOf(false); private set
    private var failed: ((String) -> Unit)? = null

    private var address: String? = null
    private var online = false
    private var target: FacePreview? = null
    /** Вигляд, який зараз видно на браслеті */
    var sent by mutableStateOf<FacePreview?>(null); private set
    fun shows(p: FacePreview?) = p != null && sent === p
    private var touchedAt = 0L

    // стан застосунку на браслеті в цьому сеансі
    private var installed: BandApp? = null
    private var open = false
    private var busy = false
    private var number = 0
    /** Росте, коли картинку, що передається, треба кинути */
    @Volatile private var turn = 0

    private var loop: Job? = null
    private var keeping: Job? = null

    fun interrupt() { turn++ }

    // region Кнопка

    /** Натиснули кнопку: показати або прибрати. `failed` — показати не вийшло, кнопка вже вимкнулась */
    fun toggle(on: Screen, look: FacePreview, failed: (String) -> Unit) {
        if (installing) return
        if (screen == on) { off(); return }
        screen = on
        this.failed = failed
        show(look)
    }

    /** Той самий циферблат у іншому стилі, кольорі чи мові: якщо кнопку натиснуто, показати новий вигляд */
    fun update(on: Screen, look: FacePreview) { if (screen == on) show(look) }

    /** Вийшли з екрана або змінили циферблат */
    fun off() {
        if (screen == null) return
        release()
        line.work.launch { close() }
    }

    private fun release() { screen = null; failed = null; target = null }

    private fun fail(text: String) { val report = failed; release(); report?.invoke(text) }

    /** Перед встановленням чи перемиканням циферблата: на браслеті має бути видно його, а не прев'ю */
    suspend fun pause() { release(); close() }

    // endregion

    // region Міні-застосунок

    private var pack: AppFile? = null
    private suspend fun file() = pack ?: withContext(Dispatchers.IO) { AppFile(app.resources.openRawResource(R.raw.preview_app).use { it.readBytes() }) }.also { pack = it }
    /** Список прочитав цей клас — він потрібен і екрану «Застосунки» */
    var onRead: ((List<BandApp>) -> Unit)? = null
    /** Список прочитав екран «Застосунки» */
    fun listed(now: List<BandApp>) { installed = now.mine() }
    private fun List<BandApp>.mine() = firstOrNull { it.id == PreviewShow.APP_ID }
    private fun take(now: List<BandApp>) { installed = now.mine(); onRead?.invoke(now) }

    /** Версію браслет може не назвати: тоді вважаємо, що вона поточна */
    private fun BandApp?.current(file: AppFile) = this != null && (version ?: file.version) >= file.version

    /** Застосунку на браслеті немає або він старий — ставимо. false — зв'язку зараз немає */
    private suspend fun prepare(): Boolean {
        val file = file()
        if (installed.current(file)) return true
        take(line.quiet { BandApps(it).list() } ?: return false)
        if (installed.current(file)) return true
        installing = true
        try { take(line.act { BandApps(it).install(file) }) } finally { installing = false }
        return true
    }

    // endregion

    // region Показ

    private fun show(p: FacePreview) {
        touched()
        if (target === p && sent === p) return
        if (target !== p) turn++
        target = p
        sent = null
        startLoop()
    }

    fun connected(id: String) {
        if (id != address) { lost(); installed = null; release() }
        address = id
        online = true
        if (screen != null && rested()) release()
        startLoop()
    }

    /** Канал забрав Mi Fitness: до повернення нічого не показуємо, кнопка лишається натиснутою */
    fun lost() {
        online = false
        sent = null
        open = false
        keeping?.cancel()
    }

    /** Браслет відпущено */
    fun gone() { lost(); installed = null; release() }

    private fun now() = android.os.SystemClock.elapsedRealtime()
    private fun rested() = now() - touchedAt >= 60_000

    /** Дотик до телефона: прев'ю світиться ще хвилину */
    fun touched() { touchedAt = now() }

    private suspend fun close() {
        keeping?.cancel()
        sent = null
        turn++
        if (open || loop?.isActive == true) line.quiet { bye(it) }
    }

    /** Закрити застосунок на браслеті; викликати, коли інших дій у сеансі немає */
    suspend fun bye(session: BandSession) {
        val a = installed
        if (open && a != null) { open = false; session.send(Command.appMessage(a, "X")) }
    }

    private fun startLoop() {
        if (loop?.isActive == true || target == null) return
        loop = line.work.launch {
            var misses = 0
            while (true) {
                val t = target ?: break
                if (t === sent || !online) break
                try {
                    when (if (prepare()) send(t) else null) {
                        PreviewShow.Result.SHOWN -> if (target === t) { sent = t; keepAlive() }
                        PreviewShow.Result.SUPERSEDED -> if (target === t) delay(200)   // перервала дія користувача: вона йде першою
                        // null — зв'язок зник (його повертає «постійне підключення») або браслет промовчав; NOT_SHOWN — застосунок могли видалити на браслеті
                        else -> if (target === t) {
                            delay(300)
                            if (target === t && online && ++misses >= 2) { fail(app.getString(R.string.err_timeout)); break }
                        }
                    }
                } catch (e: CancellationException) { throw e }
                catch (e: Exception) {
                    line.addLog("preview: $e")
                    if (target === t) { fail(line.describe(e)); break }   // вже вибрали інший вигляд — показуємо його
                }
            }
        }
    }

    /** Готові до передачі картинки: той самий вигляд удруге не стискаємо */
    private val ready = java.util.WeakHashMap<FacePreview, Pair<ByteArray, String>>()

    private suspend fun send(t: FacePreview): PreviewShow.Result? {
        val (jpeg, key) = ready[t] ?: withContext(Dispatchers.Default) { jpeg(t.image) }.also { ready[t] = it }
        return line.quiet { s ->
            val a = installed
            if (target !== t || a == null) return@quiet PreviewShow.Result.SUPERSEDED
            val mine = turn
            val was = open
            open = false
            val result = PreviewShow(s, a, ++number, busy) { mine == turn }.run(jpeg, key, was)
            open = true   // міг і відкритися: тоді його ще треба закрити
            busy = result == PreviewShow.Result.SUPERSEDED
            if (result == PreviewShow.Result.NOT_SHOWN) installed = null   // могли видалити на браслеті: перевіримо список
            result
        }
    }

    /** Застосунок на браслеті закривається після 11 с тиші: поки циферблат відкрито, нагадуємо про себе.
     *  За хвилину без дотиків вимикаємо разом із кнопкою, щоб не витрачати заряд браслета */
    private fun keepAlive() {
        keeping?.cancel()
        keeping = line.work.launch {
            while (true) {
                delay(3000)
                if (rested()) { off(); return@launch }
                val a = installed
                if (line.quiet { s -> if (open && a != null) { s.send(Command.appMessage(a, "K")); true } else false } == true) continue
                sent = null
                delay(300)
                if (online) startLoop()   // зв'язок є: показуємо знову
                return@launch
            }
        }
    }

    /** Розмір екрана браслета, чорне тло. Ім'я картинки на браслеті — з її вмісту, тож оновлений циферблат передається заново */
    private fun jpeg(image: Bitmap): Pair<ByteArray, String> {
        val b = Bitmap.createBitmap(212, 520, Bitmap.Config.ARGB_8888)
        Canvas(b).apply { drawColor(Color.BLACK); drawBitmap(image, null, Rect(0, 0, 212, 520), Paint(Paint.FILTER_BITMAP_FLAG)) }
        val data = ByteArrayOutputStream().also { b.compress(Bitmap.CompressFormat.JPEG, 45, it) }.toByteArray()
        return data to MessageDigest.getInstance("MD5").digest(data).take(8).joinToString("") { "%02x".format(it) }
    }

    // endregion
}
