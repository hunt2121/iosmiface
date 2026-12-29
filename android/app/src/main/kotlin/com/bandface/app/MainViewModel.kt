package com.bandface.app

import android.app.Application
import android.content.ClipData
import android.content.ClipboardManager
import android.graphics.Bitmap
import android.net.Uri
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import com.bandface.kit.BandError
import com.bandface.kit.BandSession
import com.bandface.kit.Command
import com.bandface.kit.ErrorKind
import com.bandface.kit.FaceFile
import com.bandface.kit.Hex
import com.bandface.kit.InstallPhase
import com.bandface.kit.ProtoWriter
import com.bandface.kit.SessionConfig
import com.bandface.kit.WatchfaceInstaller
import kotlinx.coroutines.Job
import kotlinx.coroutines.launch
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

private val HEX32 = Regex("(?<![0-9a-fA-F])[0-9a-fA-F]{32}(?![0-9a-fA-F])")

/** До якого кроку дійшов спосіб: 0 — ні з'єднання, 1 — з'єднання, 2 — сеанс, 3 — ключ, 4 — дані, 5 — циферблат встановлено */
data class RouteResult(val step: Int, val running: Boolean = false, val seconds: Int = 0)

class MainViewModel(app: Application) : AndroidViewModel(app) {
    private val prefs = app.getSharedPreferences("bandface", 0)
    private val ctx = app

    val log = mutableStateListOf<String>()
    val devices = mutableStateListOf<FoundDevice>()

    var keyText by mutableStateOf(prefs.getString("key", "") ?: "")
    var faceName by mutableStateOf<String?>(null)
    var face by mutableStateOf<FaceFile?>(null)
    var busy by mutableStateOf(false)
    var progress by mutableStateOf<Float?>(null)
    var status by mutableStateOf<String?>(null)
    var connectedName by mutableStateOf<String?>(null)
    var preview by mutableStateOf<Bitmap?>(null)
    var faceInfo by mutableStateOf("")
    var fileName by mutableStateOf<String?>(null)
    var progressText by mutableStateOf("")
    /** Результат пошуку ключа; null — текст за станом ключа (`keyLine`) */
    var keyMessage by mutableStateOf<String?>(null)
    var keyMessageIsError by mutableStateOf(false)
    var scanning by mutableStateOf(false)
    /** Користувач натиснув «Відключити» чи «Скасувати» — самі більше не підключаємось */
    private var userDisconnected = false
    /** Відкрито вибір файла чи вхід у Xiaomi: застосунок не на екрані, але браслет не відпускаємо */
    var picking = false
    var devMode by mutableStateOf(prefs.getBoolean("dev", false))
    /** Браслети з акаунта Xiaomi після входу */
    private var cloudDevices = listOf<CloudDevice>()
    var cloudLoading by mutableStateOf(false)
    /** Підключитися не вдалося, бо браслет, схоже, тримає Mi Fitness */
    var bandBusy by mutableStateOf(false)
    /** Вигляд: system, light або dark */
    var theme by mutableStateOf(prefs.getString("theme", "system") ?: "system")
    /** Браслет, до якого зараз підключаємось; помилка підключення; чи `status` — помилка */
    var connecting by mutableStateOf<String?>(null)
    var bandError by mutableStateOf<String?>(null)
    var statusIsError by mutableStateOf(false)
    /** Вибраний спосіб підключення і чим закінчилась остання спроба кожного */
    var route by mutableStateOf(Route.entries.firstOrNull { it.name == prefs.getString("route", null) } ?: Route.USUAL)
    val routeResults = androidx.compose.runtime.mutableStateMapOf<Route, RouteResult>()
    /** Браслет, з яким працюємо: для нього перевіряються способи */
    var target by mutableStateOf(prefs.getString("target", null)?.let { FoundDevice(prefs.getString("targetName", null) ?: it, it) })
    /** Застосунок згорнули під час підключення: відпустити браслет, щойно воно скінчиться */
    private var away = false
    /** Після підключення: ключ підходить і заряд, або чому ні */
    var bandInfo by mutableStateOf<String?>(null)

    val versionLabel: String = runCatching {
        val i = app.packageManager.getPackageInfo(app.packageName, 0)
        i.versionName ?: ""
    }.getOrDefault("")

    private val ble = BleManager(app) { addLog(it) }
    private var job: Job? = null
    /** Браслет обірвав зв'язок сам */
    private val lost: () -> Unit = { viewModelScope.launch { if (!ble.isConnected && !route.port) connectedName = null } }
    private val time = SimpleDateFormat("HH:mm:ss", Locale.US)

    init {
        ble.onFound = { d -> if (devices.none { it.address == d.address }) devices.add(d) }
        ble.onDisconnect = lost
        listBonded()
    }

    private fun listBonded() = ble.bonded().forEach { d -> if (devices.none { it.address == d.address }) devices.add(label(d)) }

    private fun label(d: FoundDevice) = if (ble.systemConnected(d.address)) d.copy(name = d.name + " " + s(R.string.system_connected)) else d

    fun chooseTheme(v: String) { theme = v; prefs.edit().putString("theme", v).apply() }

    val keyValid: Boolean get() = Hex.decode(keyText)?.size == 16

    fun setDev(v: Boolean) { devMode = v; prefs.edit().putBoolean("dev", v).apply() }

    fun copyLog() {
        val cm = ctx.getSystemService(android.content.Context.CLIPBOARD_SERVICE) as ClipboardManager
        cm.setPrimaryClip(ClipData.newPlainText("log", log.joinToString("\n")))
    }

    /** Рядок під кнопками ключа, як в iOS: завжди заповнений */
    val keyLine: String get() = keyMessage ?: s(if (keyValid) R.string.key_manual else R.string.key_enter)

    /** Ключ зберігається з кожною зміною; старе «Ключ знайдено…» вже не про нього */
    fun editKey(text: String) {
        keyText = text.trim()
        prefs.edit().putString("key", keyText).apply()
        if (cloudDevices.none { it.key == keyText.lowercase() }) keyMessage = null
    }

    fun pasteKey() {
        val cm = ctx.getSystemService(android.content.Context.CLIPBOARD_SERVICE) as ClipboardManager
        val t = cm.primaryClip?.getItemAt(0)?.text?.toString() ?: ""
        val m = HEX32.find(t)
        if (m != null) editKey(m.value.lowercase()) else { keyMessage = s(R.string.key_not_found); keyMessageIsError = true }
    }

    fun addLog(text: String) {
        viewModelScope.launch { log.add("${time.format(Date())}  $text") }
    }

    private fun s(id: Int, vararg a: Any) = ctx.getString(id, *a)

    fun scan() {
        devices.clear()
        listBonded()
        scanning = ble.startScan()
        addLog(s(if (scanning) R.string.searching else R.string.bluetooth_off))
    }

    fun stopScan() { ble.stopScan(); scanning = false }

    /** Браслет, з яким працювали минулого разу: при запуску й поверненні в застосунок підключаємося самі */
    fun reconnectLast() {
        picking = false
        away = false
        if (userDisconnected || busy || connectedName != null) return
        val address = prefs.getString("lastDevice", null) ?: return
        if (ble.bonded().isEmpty() && android.os.Build.VERSION.SDK_INT >= 31 &&
            ctx.checkSelfPermission(android.Manifest.permission.BLUETOOTH_CONNECT) != android.content.pm.PackageManager.PERMISSION_GRANTED) return
        connect(FoundDevice(prefs.getString("lastName", null) ?: address, address))
    }

    /** Застосунок згорнули: відпускаємо браслет, щоб він вільно працював з Mi Fitness */
    fun release() {
        stopScan()
        if (picking) return
        away = true
        if (connecting != null) job?.cancel() else if (busy) return
        ble.disconnect()
        connectedName = null
    }

    /** Вибрати спосіб і одразу пройти ним увесь шлях: з'єднання, сеанс, ключ, дані */
    fun tryRoute(r: Route) {
        if (busy) return
        if (target == null) ble.bonded().firstOrNull()?.let { choose(it) }
        val d = target ?: return
        ble.disconnect()
        connectedName = null
        route = r
        prefs.edit().putString("route", r.name).apply()
        connect(d)
    }

    fun choose(d: FoundDevice) {
        if (target?.address != d.address) routeResults.clear()
        target = d
        prefs.edit().putString("target", d.address).putString("targetName", d.name).apply()
    }

    private fun step(n: Int, running: Boolean = true) { routeResults[route] = RouteResult(n, running, ((System.nanoTime() - began) / 1_000_000_000).toInt()) }
    private var began = 0L

    fun connect(d: FoundDevice) {
        stopScan()
        userDisconnected = false
        job = viewModelScope.launch {
            busy = true
            connecting = d.name
            choose(ble.bonded().firstOrNull { it.address == d.address } ?: d)
            began = System.nanoTime()
            step(0)
            addLog("== " + s(route.title))
            try {
                bandBusy = false
                bandInfo = null
                bandError = null
                ble.connect(d.address, route)
                connectedName = ble.connectedName
                connecting = null
                step(1)
                prefs.edit().putString("lastDevice", d.address).putString("lastName", connectedName).apply()
                selectKeyForConnected()
                addLog(s(R.string.connected, connectedName ?: ""))
                checkBand()
            } catch (e: kotlinx.coroutines.CancellationException) {
                throw e
            } catch (e: Exception) {
                // браслет не відповідає на підключення (147 / таймаут) — найчастіше його тримає Mi Fitness
                bandBusy = e is BandError && (e.kind == ErrorKind.TIMEOUT || e.detail.startsWith("status") || e.detail == "spp")
                bandError = if (bandBusy) s(R.string.err_busy) else describe(e)
                addLog(bandError!!)
            } finally {
                connecting = null
                busy = false
                routeResults[route]?.let { routeResults[route] = it.copy(running = false) }
                if (away) { ble.disconnect(); connectedName = null }
            }
        }
    }

    /** Налаштування сеансу для вибраного способу */
    private fun sessionConfig() = SessionConfig().apply {
        if (devMode) log = { addLog(it) }
        if (route.port) {
            keepOpen = true
            // один запит і довге очікування: повторний виклик може завісити Bluetooth браслета (перевірено у Windows)
            sessionOpenAttempts = 1
            sessionOpenTimeoutMs = 20_000
            afterAuthDelayMs = 500
            fileAckTimeoutMs = 10_000
        }
    }

    /** Канал класичного Bluetooth закриваємо після кожної дії: так ним може користуватися й Mi Fitness */
    private suspend fun closePort() {
        if (!route.port) return
        kotlinx.coroutines.withContext(kotlinx.coroutines.NonCancellable) { kotlinx.coroutines.delay(1_000); ble.disconnect() }
    }

    fun cancelConnect() { userDisconnected = true; job?.cancel(); ble.disconnect(); connectedName = null }

    fun pickFace(uri: Uri) {
        try {
            val bytes = ctx.contentResolver.openInputStream(uri)!!.use { it.readBytes() }
            val f = FaceFile(bytes)
            face = f
            faceName = f.name ?: s(R.string.face_label, f.id)
            faceInfo = s(R.string.face_info, f.id, f.size / 1024)
            fileName = runCatching {
                ctx.contentResolver.query(uri, arrayOf(android.provider.OpenableColumns.DISPLAY_NAME), null, null, null)
                    ?.use { c -> if (c.moveToFirst()) c.getString(0) else null }
            }.getOrNull()
            preview = runCatching {
                f.decodePreview()?.let { Bitmap.createBitmap(it.argb, it.width, it.height, Bitmap.Config.ARGB_8888) }
            }.getOrNull()
            status = null
            addLog("${f.id} (${f.size / 1024} KB)")
        } catch (e: Exception) {
            face = null
            faceName = null
            preview = null
            fail(describe(e))
        }
    }

    fun disconnect() { userDisconnected = true; ble.disconnect(); connectedName = null; bandInfo = null; listBonded() }

    /** Після підключення, як в iOS: вхід ключем і заряд — одразу видно, чи ключ підходить */
    private suspend fun checkBand() {
        val key = Hex.decode(keyText)
        if (key == null || key.size != 16) { bandInfo = s(R.string.band_no_key); closePort(); return }
        val session = BandSession(ble, sessionConfig())
        ble.onData = { session.receive(it) }
        ble.onDisconnect = { session.connectionLost(); lost() }
        try {
            session.open()
            step(2)
            session.authenticate(key, "Android", "UK", phoneInfo())
            step(3)
            val r = runCatching { session.command(Command.batteryRequest(), 2000) }.getOrNull()
            val level = r?.root?.message(listOf(4, 2, 1))?.varint(1)?.takeIf { it in 0..100 }
            if (r != null) step(4)
            bandInfo = if (level != null) s(R.string.band_ok_battery, level.toInt()) else s(R.string.band_ok)
            addLog(bandInfo!!)
        } catch (e: Exception) {
            bandInfo = describe(e)
            addLog(bandInfo!!)
        } finally {
            kotlinx.coroutines.withContext(kotlinx.coroutines.NonCancellable) { runCatching { session.close() } }
            ble.onData = null
            ble.onDisconnect = lost
            session.dispose()
            closePort()
        }
    }

    /** Вхід на сайті Xiaomi завершено: беремо браслети з ключами з хмари Mi Fitness */
    fun loadCloud(cookies: String) {
        viewModelScope.launch {
            cloudLoading = true
            keyMessage = s(R.string.key_searching)
            keyMessageIsError = false
            try {
                val list = kotlinx.coroutines.withContext(kotlinx.coroutines.Dispatchers.IO) {
                    XiaomiCloud.devices(cookies) { addLog(it) }
                }
                cloudDevices = list
                if (list.isEmpty()) { keyMessage = s(R.string.cloud_empty); keyMessageIsError = true }
                else {
                    // той самий вибір, що в iOS: підключений браслет, далі поточний ключ, далі будь-який Band
                    val d = keyDevice() ?: list.firstOrNull { it.key == keyText.lowercase() }
                        ?: list.firstOrNull { "band" in it.name.lowercase() } ?: list[0]
                    editKey(d.key)
                    keyMessage = if (d.name.isEmpty()) s(R.string.key_found) else s(R.string.key_found_for, d.name)
                }
            } catch (e: Exception) {
                addLog("xiaomi: ${e.message}")
                keyMessage = s(R.string.cloud_failed)
                keyMessageIsError = true
            } finally {
                cloudLoading = false
            }
        }
    }

    /** Ключ саме для підключеного браслета: за кінцем MAC у назві, інакше за моделлю, якщо вона одна */
    private fun keyDevice(): CloudDevice? {
        val name = connectedName?.lowercase() ?: return null
        Regex(" ([0-9a-f]{4})$").find(name)?.groupValues?.get(1)?.let { tail ->
            val same = cloudDevices.filter { d -> d.mac.lowercase().filter { it in "0123456789abcdef" }.endsWith(tail) }
            (same.firstOrNull { it.key == keyText.lowercase() } ?: same.firstOrNull())?.let { return it }
        }
        fun plain(n: String) = n.lowercase().replace(Regex(" [0-9a-f]{4}$"), "").replace(" ", "")
        return cloudDevices.filter { it.name.isNotEmpty() && "band" in plain(name) && plain(it.name) == plain(name) }.singleOrNull()
    }

    private fun selectKeyForConnected() {
        val d = keyDevice() ?: return
        if (d.key == keyText.lowercase()) return
        editKey(d.key)
        keyMessage = s(R.string.cloud_chosen, d.name)
        keyMessageIsError = false
    }

    fun install() {
        val f = face ?: return
        if (connectedName == null || (!route.port && !ble.isConnected)) { fail(s(R.string.err_connect)); return }
        val key = Hex.decode(keyText)
        if (key == null || key.size != 16) { fail(s(R.string.key_invalid)); return }
        job = viewModelScope.launch {
            busy = true
            status = null
            progress = 0f
            progressText = s(R.string.starting)
            val session = BandSession(ble, sessionConfig())
            ble.onData = { session.receive(it) }
            ble.onDisconnect = { session.connectionLost(); lost() }
            val installer = WatchfaceInstaller()
            installer.phoneModel = "Android"
            installer.phoneInfo = phoneInfo()
            try {
                var already = false
                began = System.nanoTime()
                if (route.port) ble.connect(target?.address ?: throw BandError(ErrorKind.NOT_CONNECTED), route)
                installer.install(f, key, session) { phase ->
                    when (phase) {
                        is InstallPhase.Uploading -> {
                            if (phase.total > 0) progress = phase.sent.toFloat() / phase.total
                            progressText = s(R.string.progress, phase.sent, phase.total)
                        }
                        is InstallPhase.Done -> already = phase.alreadyInstalled
                        else -> Unit
                    }
                }
                statusIsError = false
                step(5, false)
                status = s(if (already) R.string.done_already else R.string.done_installed)
            } catch (e: Exception) {
                fail(describe(e))
            } finally {
                addLog(status ?: "")
                ble.onData = null
                ble.onDisconnect = lost
                session.dispose()
                closePort()
                progress = null
                busy = false
            }
        }
    }

    private fun fail(text: String) { status = text; statusIsError = true }

    private fun phoneInfo(): ByteArray {
        // класичним каналом представляємося так, як перевірено у Windows; інакше — як Mi Fitness
        if (route.port) return ProtoWriter().apply { varint(1, 0); float(2, 34.0f); string(3, "Android"); varint(4, 224) }.output
        val w = ProtoWriter()
        w.varint(1, 1)
        w.float(2, 27.2f)
        w.string(3, "Unknown")
        w.varint(4, 25_183_776)
        w.string(5, Locale.getDefault().country.ifEmpty { "UA" })
        return w.output
    }

    private fun describe(e: Throwable): String = when (e) {
        is BandError -> when (e.kind) {
            ErrorKind.AUTH_KEY_MISMATCH, ErrorKind.NOT_AUTHENTICATED, ErrorKind.INVALID_AUTH_KEY -> s(R.string.err_auth)
            ErrorKind.TIMEOUT, ErrorKind.SESSION_OPEN_FAILED -> s(R.string.err_timeout)
            // обрив під час підключення — з кодом Android, а не «спочатку підключіть»
            ErrorKind.NOT_CONNECTED -> if (e.detail.startsWith("status")) s(R.string.err_link, e.detail.removePrefix("status ").trim()) else s(R.string.err_connect)
            ErrorKind.DISCONNECTED, ErrorKind.CANCELLED -> s(R.string.err_disconnected)
            ErrorKind.INVALID_FACE_FILE, ErrorKind.INVALID_PREVIEW -> s(R.string.err_face)
            ErrorKind.INSTALL_REJECTED, ErrorKind.UPLOAD_REJECTED, ErrorKind.INSTALL_ABORTED ->
                s(R.string.err_install, e.status.toInt())
            else -> s(R.string.err_generic, e.message ?: "")
        }
        else -> s(R.string.err_generic, e.message ?: e.javaClass.simpleName)
    }

    override fun onCleared() {
        ble.disconnect()
    }
}
