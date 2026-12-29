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
    /** Вигляд: system, light або dark */
    var theme by mutableStateOf(prefs.getString("theme", "system") ?: "system")
    /** Браслет, до якого зараз підключаємось; помилка підключення; чи `status` — помилка */
    var connecting by mutableStateOf<String?>(null)
    var bandError by mutableStateOf<String?>(null)
    var statusIsError by mutableStateOf(false)
    /** Вибраний спосіб (null — ще не вибирали: класичний, а якщо його в браслета немає — BLE) */
    private var chosen by mutableStateOf(Route.entries.firstOrNull { it.name == prefs.getString("route3", null) })
    /** Браслет, з яким працюємо */
    var target by mutableStateOf(prefs.getString("target", null)?.let { FoundDevice(prefs.getString("targetName", null) ?: it, it) })
    val route: Route get() = chosen ?: if (target?.let { ble.hasClassic(it.address) } != false) Route.CLASSIC else Route.BLE
    /** Способи для цього браслета: з класичним каналом BLE не потрібен, без нього — навпаки */
    val routes: List<Route> get() = if (target?.let { ble.hasClassic(it.address) } != false) Route.entries - Route.BLE else listOf(Route.BLE)
    /** Чим закінчилась остання спроба кожного способу */
    val routeResults = androidx.compose.runtime.mutableStateMapOf<Route, RouteResult>()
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
    private val revived = ArrayDeque<Long>()
    /** Зв'язок між діями зник. Звичайні способи: видиме повторне підключення, до п'яти за хвилину (Mi Fitness обриває через 2, 4 і 8 с); «короткі сеанси» й так відкривають канал щоразу */
    private val lost: () -> Unit = { viewModelScope.launch { keep() } }

    private fun keep() {
        if (connectedName == null || busy || ble.isConnected || route.short) return
        if (route.hold) { holdOn(); return }
        connectedName = null
        bandInfo = null
        val now = System.nanoTime() / 1_000_000
        while (revived.isNotEmpty() && now - revived.first() > 60_000) revived.removeFirst()
        if (!away && !userDisconnected && revived.size < 5) { revived.addLast(now); target?.let { connect(it) } }
    }

    /** «Постійне підключення»: Mi Fitness забирає канал, ми одразу повертаємо його у фоні, без ліміту спроб.
     *  На екрані лишається «Підключено»; якщо браслет мовчить, про це каже рядок під назвою, а спроби тривають */
    private var keeper: Job? = null
    /** Лише щоб не крутити порожній цикл, коли Bluetooth вимкнено: сам виклик і так триває довше */
    private val HOLD_PAUSE_MS = 250L
    private fun holdOn() {
        if (away || keeper?.isActive == true) return
        val band = target ?: return
        val info = bandInfo
        keeper = viewModelScope.launch {
            while (!ble.isConnected) {
                try { ble.open(band, route) } catch (e: BandError) {
                    addLog("фон: $e")
                    bandInfo = if (e.detail == "off") s(R.string.bluetooth_off) else s(R.string.band_waiting)
                    kotlinx.coroutines.delay(HOLD_PAUSE_MS)
                }
            }
            bandInfo = info
            addLog("фон: зв'язок повернуто")
        }
    }

    private val time = SimpleDateFormat("HH:mm:ss", Locale.US)

    private val logStore = LogFile(app)
    init {
        log.addAll(logStore.load())
        addLog("== BandFace $versionLabel, ${SimpleDateFormat("dd.MM.yyyy", Locale.US).format(Date())}, Android ${android.os.Build.VERSION.RELEASE}, ${android.os.Build.MODEL}")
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

    fun clearLog() { log.clear(); logStore.clear() }

    /** Меню «Поділитися» з файлом журналу */
    fun shareLog(activity: android.content.Context) {
        val uri = androidx.core.content.FileProvider.getUriForFile(ctx, ctx.packageName + ".files", logStore.ready())
        val send = android.content.Intent(android.content.Intent.ACTION_SEND).setType("text/plain")
            .putExtra(android.content.Intent.EXTRA_STREAM, uri).addFlags(android.content.Intent.FLAG_GRANT_READ_URI_PERMISSION)
        send.clipData = ClipData.newRawUri("", uri)
        activity.startActivity(android.content.Intent.createChooser(send, null))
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
        val line = "${time.format(Date())}  $text"
        logStore.add(line)
        viewModelScope.launch { log.add(line) }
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
        if (keyWanted) keyAccess() else findKey(quiet = !keyHelp)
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
        keeper?.cancel()
        ble.disconnect()
        connectedName = null
    }

    /** Вибрати спосіб і одразу пройти ним увесь шлях: з'єднання, сеанс, ключ, дані */
    fun tryRoute(r: Route) {
        if (busy) return
        if (target == null) ble.bonded().firstOrNull()?.let { choose(it) }
        val d = target ?: return
        keeper?.cancel()
        ble.disconnect()
        connectedName = null
        chosen = r
        prefs.edit().putString("route3", r.name).apply()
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
            keeper?.join()
            choose(ble.bonded().firstOrNull { it.address == d.address } ?: d)
            began = System.nanoTime()
            step(0)
            addLog("== ${s(route.title)}, ${target?.name}")
            bandInfo = null
            bandError = null
            try {
                checkBand()
                // «Підключено» — лише коли браслет справді відповів
                connectedName = target?.name
                prefs.edit().putString("lastDevice", d.address).putString("lastName", connectedName).apply()
                addLog(s(R.string.connected, connectedName ?: ""))
            } catch (e: kotlinx.coroutines.CancellationException) {
                throw e
            } catch (e: Exception) {
                bandError = describe(e)
                addLog("$bandError [$e]")
                ble.disconnect()
            } finally {
                connecting = null
                busy = false
                routeResults[route]?.let { routeResults[route] = it.copy(running = false) }
                if (away) { ble.disconnect(); connectedName = null } else keep()
            }
        }
    }

    /** Одна дія з браслетом: відкрити зв'язок (якщо його немає), сеанс, дія, закрити сеанс.
     *  Якщо зв'язок перехопили посередині, дія починається знову; передачу файла браслет продовжує з того ж місця */
    private suspend fun <T> withBand(action: suspend (BandSession) -> T): T {
        var attempt = 0
        while (true) {
            attempt++
            val session = BandSession(ble, SessionConfig().apply { if (devMode) log = { addLog(it) } })
            var broken = false
            try {
                if (!ble.isConnected) ble.open(target ?: throw BandError(ErrorKind.NOT_CONNECTED), route)
                step(1)
                ble.onData = { session.receive(it) }
                ble.onDisconnect = { session.connectionLost() }
                return action(session)
            } catch (e: BandError) {
                // браслет сам відмовив (ключ, файл) — повторювати нема чого; обрив чи мовчання — повторюємо
                val cut = e.kind == ErrorKind.DISCONNECTED || e.kind == ErrorKind.TIMEOUT || e.kind == ErrorKind.SESSION_OPEN_FAILED
                val unreachable = e.kind == ErrorKind.NOT_CONNECTED
                val again = if (route.hold) cut || (unreachable && !away && e.detail != "unpaired" && (attempt > 1 || e.detail != "off"))
                else attempt < 8 && (cut || (attempt > 1 && (e.detail == "busy" || e.detail == "silent")))
                if (!again) throw e
                if (unreachable) kotlinx.coroutines.delay(HOLD_PAUSE_MS)
                addLog("зв'язок перервано, спроба ${attempt + 1}: $e")
                broken = true
            } finally {
                kotlinx.coroutines.withContext(kotlinx.coroutines.NonCancellable) { finish(session) }
                if (route.short || broken) ble.disconnect()
            }
        }
    }

    private suspend fun finish(session: BandSession) {
        if (ble.isConnected) runCatching { session.close() }
        ble.onData = null
        ble.onDisconnect = lost
        session.dispose()
    }

    fun cancelConnect() { userDisconnected = true; job?.cancel(); keeper?.cancel(); ble.disconnect(); connectedName = null }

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

    fun disconnect() { userDisconnected = true; job?.cancel(); keeper?.cancel(); ble.disconnect(); connectedName = null; bandInfo = null; listBonded() }

    /** Як в iOS: вхід ключем і заряд — одразу видно, чи ключ підходить. Не той ключ — браслет усе одно підключено */
    private suspend fun checkBand() {
        val name = target?.name
        selectKeyFor(name)
        val key = Hex.decode(keyText)?.takeIf { it.size == 16 }
        try {
            withBand { session ->
                session.open()
                step(2)
                if (key == null) { bandInfo = s(R.string.band_no_key); return@withBand }
                session.authenticate(key, "Android", "UK", phoneInfo())
                step(3)
                val r = runCatching { session.command(Command.batteryRequest(), 3000) }.getOrNull()
                val level = r?.root?.message(listOf(4, 2, 1))?.varint(1)?.takeIf { it in 0..100 }
                if (r != null) step(4)
                bandInfo = if (level != null) s(R.string.band_ok_battery, level.toInt()) else s(R.string.band_ok)
            }
        } catch (e: BandError) {
            if (e.kind != ErrorKind.AUTH_KEY_MISMATCH) throw e
            bandInfo = describe(e)
        }
        addLog(bandInfo ?: "")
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

    private val keyFolder = KeyFolder(app)
    val keyFilesAllowed: Boolean get() = keyFolder.allowed
    /** Ключа у файлах немає: показуємо, як їх вивантажити з Mi Fitness */
    var keyHelp by mutableStateOf(false)
    /** Пішли вмикати дозвіл: щойно повернемося, шукаємо ключ */
    var keyWanted = false

    fun keyAccess() {
        keyWanted = false
        if (keyFolder.allowed) findKey(quiet = false) else { keyMessage = s(R.string.key_access); keyMessageIsError = true }
    }

    /** Ключ із журналів Mi Fitness, як в iOS. quiet — повернулися в застосунок: дивимось лише, чи з'явилися новіші файли */
    fun findKey(quiet: Boolean) {
        if (cloudLoading || !keyFolder.allowed) return
        viewModelScope.launch {
            cloudLoading = true
            if (!quiet) { keyMessage = s(R.string.key_searching); keyMessageIsError = false }
            try {
                val tail = Regex(" ([0-9A-Fa-f]{4})$").find(connectedName ?: target?.name ?: "")?.groupValues?.get(1)?.lowercase()
                val seen = prefs.getLong("keyFilesAt", 0)
                val (newest, list) = kotlinx.coroutines.withContext(kotlinx.coroutines.Dispatchers.IO) {
                    val files = keyFolder.files()
                    val time = files.firstOrNull()?.lastModified() ?: 0
                    time to if (quiet && time <= seen) null
                    else keyFolder.keys(files) { tail != null && it.mac.replace(":", "").lowercase().endsWith(tail) }.map { CloudDevice(it.name, "", it.key, it.mac) }
                }
                if (list == null) return@launch
                prefs.edit().putLong("keyFilesAt", newest).apply()
                addLog("ключі з файлів: ${list.size}, з адресою ${list.count { it.mac.isNotEmpty() }}")
                if (list.isEmpty()) { if (!quiet) { keyMessage = s(R.string.key_files_empty); keyMessageIsError = true; keyHelp = true } }
                else {
                    cloudDevices = list
                    val d = keyDevice() ?: list[0]
                    editKey(d.key)
                    keyMessage = if (d.name.isEmpty()) s(R.string.key_found) else s(R.string.key_found_for, d.name)
                    keyMessageIsError = false
                    keyHelp = false
                }
            } catch (e: Exception) {
                addLog("ключі з файлів: $e")
                if (!quiet) { keyMessage = s(R.string.key_files_empty); keyMessageIsError = true; keyHelp = true }
            } finally {
                cloudLoading = false
            }
        }
    }

    /** Ключ саме для підключеного браслета: за кінцем MAC у назві, інакше за моделлю, якщо вона одна */
    private fun keyDevice(band: String? = connectedName ?: target?.name): CloudDevice? {
        val name = band?.lowercase() ?: return null
        Regex(" ([0-9a-f]{4})$").find(name)?.groupValues?.get(1)?.let { tail ->
            val same = cloudDevices.filter { d -> d.mac.lowercase().filter { it in "0123456789abcdef" }.endsWith(tail) }
            (same.firstOrNull { it.key == keyText.lowercase() } ?: same.firstOrNull())?.let { return it }
        }
        fun plain(n: String) = n.lowercase().replace(Regex(" [0-9a-f]{4}$"), "").replace(" ", "")
        return cloudDevices.filter { it.name.isNotEmpty() && "band" in plain(name) && plain(it.name) == plain(name) }.singleOrNull()
    }

    private fun selectKeyFor(band: String?) {
        val d = keyDevice(band) ?: return
        if (d.key == keyText.lowercase()) return
        editKey(d.key)
        keyMessage = s(R.string.cloud_chosen, d.name)
        keyMessageIsError = false
    }

    fun install() {
        val f = face ?: return
        if (connectedName == null) { fail(s(R.string.err_connect)); return }
        val key = Hex.decode(keyText)
        if (key == null || key.size != 16) { fail(s(R.string.key_invalid)); return }
        job = viewModelScope.launch {
            busy = true
            status = null
            progress = 0f
            progressText = s(R.string.starting)
            val installer = WatchfaceInstaller()
            installer.phoneModel = "Android"
            installer.phoneInfo = phoneInfo()
            // команди одразу після входу браслет приймає (перевірка заряду робить так завжди)
            if (route.hold) { installer.pauseAfterAuthMs = 0; installer.pauseBeforeInstallMs = 0 }
            try {
                var already = false
                var sent = false
                var all = 0
                var done = 0
                addLog("== ${s(R.string.install)}: ${s(route.title)}, ${target?.name}, ${fileName ?: f.id}, ${f.size} байт")
                began = System.nanoTime()
                keeper?.join()   // фон саме повертає канал — ним і скористаємося
                withBand { session -> installer.install(f, key, session) { phase ->
                    when (phase) {
                        is InstallPhase.Uploading -> {
                            sent = true
                            // після обриву браслет просить лише решту файла; смуга ніколи не відступає
                            all = maxOf(all, phase.total)
                            done = maxOf(done, all - phase.total + phase.sent)
                            if (all > 0) progress = done.toFloat() / all
                            progressText = s(R.string.progress, done, all)
                        }
                        is InstallPhase.Done -> already = phase.alreadyInstalled && !sent
                        else -> Unit
                    }
                } }
                statusIsError = false
                step(5, false)
                status = s(if (already) R.string.done_already else R.string.done_installed)
            } catch (e: kotlinx.coroutines.CancellationException) {
                throw e
            } catch (e: Exception) {
                fail(describe(e))
                addLog("install: $e")
                if (e is BandError && e.kind == ErrorKind.NOT_CONNECTED) connectedName = null
            } finally {
                addLog(status ?: "")
                progress = null
                busy = false
                if (away) { ble.disconnect(); connectedName = null } else keep()
            }
        }
    }

    private fun fail(text: String) { status = text; statusIsError = true }

    private fun phoneInfo(): ByteArray {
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
            ErrorKind.NOT_CONNECTED -> when {
                e.detail == "off" -> s(R.string.bluetooth_off)
                e.detail == "unseen" -> s(R.string.err_unseen)
                e.detail == "unpaired" -> s(R.string.err_unpaired)
                e.detail == "busy" -> s(R.string.err_busy)
                e.detail == "silent" -> s(R.string.err_silent)
                e.detail.startsWith("status") -> s(R.string.err_link, e.detail.removePrefix("status ").trim())
                else -> s(R.string.err_connect)
            }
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
