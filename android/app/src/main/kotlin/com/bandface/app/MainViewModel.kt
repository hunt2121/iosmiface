package com.bandface.app

import android.app.Application
import android.content.ClipData
import android.content.ClipboardManager
import android.graphics.Bitmap
import android.net.Uri
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import com.bandface.app.face.FaceLooks
import com.bandface.app.face.FacePreview
import com.bandface.app.face.FacePreviews
import com.bandface.kit.ArchiveFaces
import com.bandface.kit.BandError
import com.bandface.kit.BandSession
import com.bandface.kit.ErrorKind
import com.bandface.kit.FaceFile
import com.bandface.kit.Hex
import com.bandface.kit.InstallPhase
import com.bandface.kit.ProtoWriter
import com.bandface.kit.SessionConfig
import com.bandface.kit.WatchfaceInstaller
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancelChildren
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

private val HEX32 = Regex("(?<![0-9a-fA-F])[0-9a-fA-F]{32}(?![0-9a-fA-F])")

class MainViewModel(app: Application) : AndroidViewModel(app), BandLine {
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
    var preview by mutableStateOf<FacePreview?>(null)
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
    /** Браслет, з яким працюємо */
    var target by mutableStateOf(prefs.getString("target", null)?.let { FoundDevice(prefs.getString("targetName", null) ?: it, it) })
    /** Застосунок згорнули під час підключення: відпустити браслет, щойно воно скінчиться */
    private var away = false
    /** Під назвою браслета — лише коли щось не так: ключ не підходить чи браслет мовчить */
    var bandNote by mutableStateOf<String?>(null)

    val versionLabel: String = runCatching {
        val i = app.packageManager.getPackageInfo(app.packageName, 0)
        i.versionName ?: ""
    }.getOrDefault("")

    private val ble = BleManager(app) { addLog(it) }
    private var job: Job? = null
    /** Єдиний сеанс на весь час зв'язку: входимо один раз, далі всі дії йдуть у ньому */
    @Volatile private var session: BandSession? = null
    /** Ключ, з яким увійшли в сеанс */
    private var sessionKey: ByteArray? = null
    /** Ключ, який браслет не прийняв: у фоні з ним більше не входимо */
    private var refused: ByteArray? = null

    /** Дії з браслетом — по одній: встановлення, меню, фонові запити, повернення зв'язку */
    private val lane = Mutex()
    private val actions = SupervisorJob()
    override val work = CoroutineScope(Dispatchers.Main.immediate + actions)
    /** Скільки дій з меню зараз виконується: доки вони тривають, браслет не відпускаємо */
    private var acting = 0
    val bandPreview = BandPreview(app, this)
    val store = Store(app, viewModelScope)
    val bandFaces = BandFaces(app, viewModelScope, this, store)
    val apps = BandAppList(app, viewModelScope, this)

    override suspend fun <T> act(tries: Int, action: suspend (BandSession) -> T): T {
        val key = authKey() ?: throw BandError(ErrorKind.INVALID_AUTH_KEY)
        acting++
        bandPreview.interrupt()
        try {
            return withBand(key, tries) { s, _ -> action(s!!) }
        } catch (e: BandError) {
            // зв'язок так і не повернувся: далі його повертає фон
            if (session?.isReady != true) restore()
            throw e
        } finally {
            acting--
            if (away && acting == 0 && !busy) { hangUp(); gone() }
        }
    }

    override suspend fun <T : Any> quiet(action: suspend (BandSession) -> T): T? = lane.withLock {
        val key = authKey()
        if (key == null || key.contentEquals(refused) || !ble.isConnected || connectedName == null) return null
        try { login(key)?.let { action(it) } }
        catch (e: BandError) {
            addLog("фон: $e")
            if (e.kind == ErrorKind.AUTH_KEY_MISMATCH) bandNote = describe(e)
            // браслет мовчить — сеансу на ньому вже немає: повертаємо канал
            else if (e.kind == ErrorKind.TIMEOUT || e.kind == ErrorKind.SESSION_OPEN_FAILED) restore()
            null
        }
    }

    private fun restore() { ble.disconnect(); bandPreview.lost(); keep() }

    /** Зв'язок з браслетом є: те, що показує меню, і прев'ю на браслеті */
    private fun ready(d: FoundDevice) { bandFaces.connected(d.address, d.name); bandPreview.connected(d.address) }
    private fun gone() { connectedName = null; bandFaces.gone(); apps.gone(); bandPreview.gone() }

    /** Чому дію з меню зараз не можна почати; null — можна */
    private fun obstacle(): String? = when {
        !keyValid -> s(R.string.key_first)
        connectedName == null -> s(R.string.err_connect)
        busy -> s(R.string.wait_install)
        else -> null
    }
    /** Чому дія не вийшла — окремим вікном; `go` — куди перейти, щоб це виправити */
    class Notice(val text: String, val go: Go? = null)
    enum class Go { KEY, HOME }
    var notice by mutableStateOf<Notice?>(null)
    private fun menu(action: suspend () -> String?) { notice = obstacle()?.let { Notice(it) }; if (notice == null) work.launch { action()?.let { notice = Notice(it) } } }
    fun selectFace(id: String) = menu { bandPreview.pause(); bandFaces.select(id) }
    /** ID циферблата, який зараз видаляється */
    var deleting by mutableStateOf<String?>(null); private set
    fun deleteFace(id: String) = menu { deleting = id; try { bandFaces.delete(id) } finally { deleting = null } }
    /** Вимкнути можна й без браслета: застосунок приберемо, коли підключиться */
    fun showPreviews(on: Boolean) { if (on || connectedName != null) menu { bandPreview.setEnabled(on) } else viewModelScope.launch { bandPreview.setEnabled(false) } }

    // Застосунки .rpk
    fun loadApps() { if (obstacle() == null) work.launch { apps.load() } }
    fun pickApp(uri: Uri) { viewModelScope.launch { apps.pick { read(uri) } } }
    fun installApp() = transfer { apps.install() }
    fun deleteApp(a: com.bandface.kit.BandApp) = transfer { apps.delete(a) }
    /** Поки працюємо із застосунком, циферблат не встановлюємо, і навпаки */
    private fun transfer(action: suspend () -> Unit) {
        if (obstacle() != null) return
        busy = true
        work.launch {
            try { bandPreview.pause(); action() }
            finally { busy = false; if (away) { hangUp(); gone() } else keep() }
        }
    }

    /** Що зараз показувати на браслеті: вигляд вибраного файла, якщо цього циферблата там ще немає */
    val bandLook: FacePreview? get() = preview?.takeIf { bandPreview.enabled && bandFaces.read && face?.id.let { it != null && it !in bandFaces.ids } }

    /** Те саме для сторінки магазину: встановлений на браслеті й так є */
    fun storeLook(f: StoreFace): FacePreview? = store.look?.takeIf { bandPreview.enabled && bandFaces.read && f.id !in bandFaces.ids }

    /** «Постійне підключення»: Mi Fitness забирає канал, ми одразу повертаємо його у фоні й знову входимо, без ліміту спроб.
     *  На екрані лишається «Підключено»; якщо браслет мовчить, про це каже рядок під назвою, а спроби тривають */
    private var keeper: Job? = null
    /** Лише щоб не крутити порожній цикл, коли Bluetooth вимкнено: сам виклик і так триває довше */
    private val HOLD_PAUSE_MS = 250L
    private fun keep() {
        if (connectedName == null || busy || away || ble.isConnected || keeper?.isActive == true) return
        val note = bandNote
        keeper = viewModelScope.launch {
            while (true) {
                try {
                    lane.withLock { login(authKey()) }
                    bandNote = note
                    addLog("фон: зв'язок повернуто")
                    bandFaces.restored()
                    target?.let { bandPreview.connected(it.address) }
                    return@launch
                } catch (e: BandError) {
                    addLog("фон: $e")
                    // ключ не підходить — повторювати вхід марно, канал лишаємо
                    if (e.kind == ErrorKind.AUTH_KEY_MISMATCH) { bandNote = describe(e); return@launch }
                    if (e.kind == ErrorKind.NOT_CONNECTED) bandNote = if (e.detail == "off") s(R.string.bluetooth_off) else s(R.string.band_waiting)
                    ble.disconnect()
                    kotlinx.coroutines.delay(HOLD_PAUSE_MS)
                }
            }
        }
    }

    /** Відкритий сеанс мовчить довше — його на браслеті вже немає: повертаємо канал і входимо знову */
    private val REUSED_TIMEOUT_MS = 3000L

    private fun authKey() = Hex.decode(keyText)?.takeIf { it.size == 16 }

    /** Сеанс, у який уже ввійшли; якщо його немає — канал, сеанс, вхід. Без ключа лише перевіряємо, що браслет відповідає */
    private suspend fun login(key: ByteArray?): BandSession? {
        session?.let { if (it.isReady && ble.isConnected && key != null && key.contentEquals(sessionKey)) return it }
        endSession()
        if (!ble.isConnected) ble.open(target ?: throw BandError(ErrorKind.NOT_CONNECTED))
        val fresh = BandSession(ble, SessionConfig().apply { if (devMode) log = { addLog(it) } })
        session = fresh
        var ok = false
        try {
            fresh.open()
            if (key == null) return null
            try { fresh.authenticate(key, "Android", "UK", phoneInfo()) }
            catch (e: BandError) { if (e.kind == ErrorKind.AUTH_KEY_MISMATCH) refused = key; throw e }
            sessionKey = key
            refused = null
            ok = true
            return fresh
        } finally {
            if (!ok) kotlinx.coroutines.withContext(kotlinx.coroutines.NonCancellable) { endSession() }
        }
    }

    private suspend fun endSession() {
        val old = session ?: return
        if (ble.isConnected) runCatching { old.close() }
        old.dispose()
        if (session === old) session = null
    }

    /** Відпустити браслет. Відкритий сеанс спершу закриваємо, як належить; під час дії канал просто обривається */
    private var leaving: Job? = null
    private var waking: Job? = null
    private fun letGo() {
        ble.disconnect()
        waking?.cancel()
        waking = target?.let { viewModelScope.launch { ble.wakeOthers(it.address) } }
    }
    private fun hangUp() {
        actions.cancelChildren()
        val old = session
        if (busy || keeper?.isActive == true || old == null || !old.isReady) { keeper?.cancel(); letGo(); return }
        leaving = viewModelScope.launch { lane.withLock { runCatching { bandPreview.bye(old) }; endSession() }; letGo() }
    }

    private val time = SimpleDateFormat("HH:mm:ss", Locale.US)

    private val logStore = LogFile(app)
    init {
        FacePreviews.start(app)
        log.addAll(logStore.load())
        addLog("== BandFace $versionLabel (${runCatching { androidx.core.content.pm.PackageInfoCompat.getLongVersionCode(app.packageManager.getPackageInfo(app.packageName, 0)) }.getOrDefault(0)}), ${SimpleDateFormat("dd.MM.yyyy", Locale.US).format(Date())}, Android ${android.os.Build.VERSION.RELEASE}, ${android.os.Build.MODEL}")
        ble.onFound = { d -> if (devices.none { it.address == d.address }) devices.add(d) }
        ble.onData = { session?.receive(it) }
        ble.onDisconnect = { session?.connectionLost(); viewModelScope.launch { bandPreview.lost(); keep() } }
        listBonded()
        val last = prefs.getString("lastDevice", null)
        bandFaces.start(last, prefs.getString("lastName", null))
        bandPreview.start(last)
        bandFaces.apps = apps::sync
        bandPreview.onRead = apps::show
        apps.onRead = bandPreview::listed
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
        if (keyValid && connectedName != null && !busy) { bandNote = null; target?.let { ready(it) } }
        if (cloudDevices.none { it.key == keyText.lowercase() }) keyMessage = null
    }

    fun pasteKey() {
        val cm = ctx.getSystemService(android.content.Context.CLIPBOARD_SERVICE) as ClipboardManager
        val t = cm.primaryClip?.getItemAt(0)?.text?.toString() ?: ""
        val m = HEX32.find(t)
        if (m != null) editKey(m.value.lowercase()) else { keyMessage = s(R.string.key_not_found); keyMessageIsError = true }
    }

    override fun addLog(text: String) {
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
        if (connecting != null) job?.cancel() else if (busy || acting > 0) return
        hangUp()
        gone()
    }

    fun choose(d: FoundDevice) {
        target = d
        prefs.edit().putString("target", d.address).putString("targetName", d.name).apply()
    }

    fun connect(d: FoundDevice) {
        stopScan()
        userDisconnected = false
        job = viewModelScope.launch {
            busy = true
            connecting = d.name
            leaving?.join()
            waking?.cancel()
            keeper?.join()
            choose(ble.bonded().firstOrNull { it.address == d.address } ?: d)
            addLog("== ${target?.name}")
            bandNote = null
            bandError = null
            try {
                checkBand()
                // «Підключено» — лише коли браслет справді відповів
                connectedName = target?.name
                prefs.edit().putString("lastDevice", d.address).putString("lastName", connectedName).apply()
                addLog(s(R.string.connected, connectedName ?: ""))
                if (!away) ready(FoundDevice(connectedName ?: d.name, d.address))
            } catch (e: kotlinx.coroutines.CancellationException) {
                throw e
            } catch (e: Exception) {
                bandError = describe(e)
                addLog("$bandError [$e]")
                ble.disconnect()
            } finally {
                connecting = null
                busy = false
                if (away) { hangUp(); gone() } else keep()
            }
        }
    }

    /** Одна дія з браслетом у спільному сеансі; другий аргумент дії — чи сеанс уже був відкритий.
     *  Якщо зв'язок перехопили посередині, дія починається знову; передачу файла браслет продовжує з того ж місця */
    private suspend fun <T> withBand(key: ByteArray?, tries: Int = Int.MAX_VALUE, action: suspend (BandSession?, Boolean) -> T): T = lane.withLock { repeated(key, tries, action) }

    private suspend fun <T> repeated(key: ByteArray?, tries: Int, action: suspend (BandSession?, Boolean) -> T): T {
        var attempt = 0
        while (true) {
            attempt++
            try {
                val before = session
                val now = login(key)
                return action(now, now != null && now === before)
            } catch (e: BandError) {
                // браслет сам відмовив (ключ, файл) — повторювати нема чого; обрив чи мовчання — повторюємо
                val cut = e.kind == ErrorKind.DISCONNECTED || e.kind == ErrorKind.TIMEOUT || e.kind == ErrorKind.SESSION_OPEN_FAILED
                val unreachable = e.kind == ErrorKind.NOT_CONNECTED
                val again = cut || (unreachable && !away && e.detail != "unpaired" && (attempt > 1 || e.detail != "off"))
                // відмова міні-застосунку сеансу не псує
                if (again || e.kind < ErrorKind.APP_REJECTED) endSession()
                if (!again || attempt >= tries) throw e
                ble.disconnect()
                if (unreachable) kotlinx.coroutines.delay(HOLD_PAUSE_MS)
                addLog("зв'язок перервано, спроба ${attempt + 1}: $e")
            } catch (e: kotlinx.coroutines.CancellationException) {
                kotlinx.coroutines.withContext(kotlinx.coroutines.NonCancellable) { endSession() }
                throw e
            }
        }
    }

    fun cancelConnect() { userDisconnected = true; job?.cancel(); hangUp(); gone() }

    private var pickJob: Job? = null

    /** Файл читається й малюється у фоні; на екрані все міняється одразу разом */
    fun pickFace(uri: Uri) {
        pickJob?.cancel()
        pickJob = viewModelScope.launch {
            try {
                val bytes = withContext(Dispatchers.IO) { read(uri) }
                val name = withContext(Dispatchers.IO) {
                    runCatching {
                        ctx.contentResolver.query(uri, arrayOf(android.provider.OpenableColumns.DISPLAY_NAME), null, null, null)
                            ?.use { c -> if (c.moveToFirst()) c.getString(0) else null }
                    }.getOrNull() ?: uri.lastPathSegment?.substringAfterLast('/')
                }
                val inside = if (ArchiveFaces.isZip(bytes)) withContext(Dispatchers.Default) { ArchiveFaces.faces(bytes) } ?: throw StoreError(R.string.archive_bad) else null
                when {
                    inside == null -> openFace(FaceFile(bytes), name)
                    inside.isEmpty() -> throw StoreError(R.string.archive_empty)
                    inside.size == 1 -> openFace(inside[0].face, inside[0].name)
                    else -> archive = Archive(name ?: "zip", inside)
                }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                face = null
                faceName = null
                clearLooks()
                preview = null
                fail(if (e is StoreError) s(e.text, *e.args) else describe(e))
            }
        }
    }

    /** Кілька циферблатів в архіві: на Головній вибирається один */
    class Archive(val name: String, val items: List<ArchiveFaces.Item>)
    var archive by mutableStateOf<Archive?>(null)

    fun pickFace(item: ArchiveFaces.Item) {
        pickJob?.cancel()
        pickJob = viewModelScope.launch { openFace(item.face, item.name) }
    }

    private suspend fun openFace(f: FaceFile, name: String?) {
        showFace(f, f.data, name)
        status = null
        addLog("${f.id} (${f.size / 1024} KB)")
    }

    /** Файл відкрито з іншого застосунку; число росте, щоб екран перейшов на Головну */
    var opened by mutableIntStateOf(0); private set
    fun openExternal(uri: Uri) { archive = null; opened++; pickFace(uri) }

    /** Найбільший архів, який читаємо: випадково вибране відео не має зайняти всю пам'ять */
    private fun read(uri: Uri): ByteArray = ctx.contentResolver.openInputStream(uri)!!.use { input ->
        val out = java.io.ByteArrayOutputStream()
        val part = ByteArray(65536)
        while (true) {
            val n = input.read(part)
            if (n < 0) break
            out.write(part, 0, n)
            if (out.size() > 64 shl 20) throw BandError(ErrorKind.INVALID_FACE_FILE, "too big")
        }
        out.toByteArray()
    }

    suspend fun showFace(f: FaceFile, bytes: ByteArray, name: String?) {
        // не вдалося намалювати — картинка, вбудована у файл
        val shown = FacePreviews.get(bytes, previewHeight) ?: runCatching {
            f.decodePreview()?.let { FacePreview(Bitmap.createBitmap(it.argb, it.width, it.height, Bitmap.Config.ARGB_8888)) }
        }.getOrNull()
        val found = FacePreviews.looks(bytes)
        clearLooks()
        looks = found
        faceBytes = bytes
        mainPreview = shown
        face = f
        faceName = f.name ?: s(R.string.face_label, f.id)
        faceInfo = s(R.string.face_info, f.id, f.size / 1024)
        fileName = name
        preview = shown
    }

    // Вибір стилю й кольору для перегляду, як в iOS (LookPicker); на браслеті вони вибираються після встановлення
    var looks by mutableStateOf<FaceLooks?>(null); private set
    var lookStyle by mutableIntStateOf(0); private set
    /** Номер у `lookColors` */
    var lookColor by mutableIntStateOf(0); private set
    /** Кольори вибраного стилю */
    val lookColors: List<String> get() = colorsOf(lookStyle)
    private var faceBytes: ByteArray? = null
    private var mainPreview: FacePreview? = null
    private var lookJob: Job? = null

    private fun colorsOf(style: Int): List<String> = looks?.let { l -> l.styles.getOrNull(style)?.colors?.ifEmpty { null } ?: l.colors } ?: emptyList()
    private fun clearLooks() {
        lookJob?.cancel()
        looks = null; lookStyle = 0; lookColor = 0; faceBytes = null; mainPreview = null
    }

    fun pickStyle(style: Int) {
        if (style == lookStyle) return
        // колір лишається, якщо він є в новому стилі, інакше — основний
        val color = lookColors.getOrNull(lookColor)
        lookStyle = style
        lookColor = colorsOf(style).indexOf(color).coerceAtLeast(0)
        renderLook()
    }
    fun pickColor(color: Int) {
        if (color == lookColor) return
        lookColor = color
        renderLook()
    }

    /** Основний вигляд — картинка й анімація файла; інші стилі й кольори — нерухома картинка */
    private fun renderLook() {
        lookJob?.cancel()
        val l = looks ?: return
        if (lookStyle == 0 && lookColor == 0) { preview = mainPreview; return }
        val data = faceBytes ?: return
        // рендер знає колір за номером у спільній таблиці
        val color = lookColors.getOrNull(lookColor)?.let { l.colors.indexOf(it) }?.coerceAtLeast(0) ?: 0
        val theme = l.styles.getOrNull(lookStyle)?.theme ?: 0
        lookJob = viewModelScope.launch { FacePreviews.look(data, previewHeight, theme, color)?.let { preview = it } }
    }

    /** Як в iOS: 289×708 на кожному телефоні, тож файл прев'ю той самий; під густоту екрана картинка масштабується лише під час показу */
    private val previewHeight = 708

    fun disconnect() { userDisconnected = true; job?.cancel(); hangUp(); gone(); bandNote = null; listBonded() }

    /** Вхід ключем: браслет відповів. Не той ключ — браслет усе одно підключено. Список циферблатів і заряд читаються вже після цього */
    private suspend fun checkBand() {
        selectKeyFor(target?.name)
        refused = null
        try { withBand(authKey()) { _, _ -> } }
        catch (e: BandError) {
            if (e.kind != ErrorKind.AUTH_KEY_MISMATCH) throw e
            bandNote = describe(e)
            addLog(bandNote ?: "")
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
        if (!keyValid) { fail(s(R.string.key_invalid)); return }
        status = null
        progressText = s(R.string.starting)
        place(null) { f }
    }

    /** Циферблат магазину, який зараз завантажується чи встановлюється */
    var placing by mutableStateOf<String?>(null); private set

    fun install(item: StoreFace) {
        val model = BandFaces.bandModel(connectedName)
        notice = when {
            !keyValid -> Notice(s(R.string.key_first), Go.KEY)
            connectedName == null -> Notice(s(R.string.store_connect), Go.HOME)
            busy -> Notice(s(R.string.wait_install))
            model != null && model !in item.bands -> Notice(s(R.string.store_other_band))
            // сервер віддає платні лише за покупкою в App Store
            item.price != null -> Notice(s(R.string.store_purchase))
            else -> null
        }
        if (notice != null) return
        placing = item.key
        progressText = s(R.string.store_loading)
        place(item) { store.download(item) }
    }

    private fun place(item: StoreFace?, file: suspend () -> FaceFile) {
        val key = authKey() ?: return
        busy = true
        progress = 0f
        val picture = mainPreview?.image.takeIf { item == null }   // поки йде встановлення, можуть відкрити інший файл
        job = viewModelScope.launch {
            val installer = WatchfaceInstaller()
            try {
                var sent = false
                var all = 0
                var done = 0
                val f = file()
                addLog("== ${s(R.string.install)}: ${target?.name}, ${item?.name ?: fileName ?: f.id}, ${f.size} байт")
                bandPreview.pause()
                keeper?.join()   // фон саме повертає канал — ним і скористаємося
                val onBand = withBand(key) { session, reused -> installer.install(f, session!!, if (reused) REUSED_TIMEOUT_MS else null) { phase ->
                    when (phase) {
                        is InstallPhase.Uploading -> {
                            sent = true
                            // після обриву браслет просить лише решту файла; смуга ніколи не відступає
                            all = maxOf(all, phase.total)
                            done = maxOf(done, all - phase.total + phase.sent)
                            if (all > 0) progress = done.toFloat() / all
                            progressText = s(if (item == null) R.string.progress else R.string.store_progress, done, all)
                        }
                        else -> Unit
                    }
                } }
                val already = onBand && !sent
                val text = s(if (already) R.string.done_already else R.string.done_installed)
                addLog(text)
                if (item == null) { statusIsError = false; status = text }
                work.launch { bandFaces.installed(f.id, item?.name ?: f.name, picture, item?.version) }
            } catch (e: kotlinx.coroutines.CancellationException) {
                throw e
            } catch (e: Exception) {
                val text = if (e is StoreError) s(e.text, *e.args) else describe(e)
                if (item == null) fail(text) else notice = Notice(text)
                addLog("$text [$e]")
                if (e is BandError && e.kind == ErrorKind.NOT_CONNECTED) gone()
            } finally {
                progress = null
                busy = false
                placing = null
                if (away) { hangUp(); gone() } else keep()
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

    override fun describe(e: Throwable): String = when (e) {
        is BandError -> when (e.kind) {
            ErrorKind.AUTH_KEY_MISMATCH, ErrorKind.NOT_AUTHENTICATED, ErrorKind.INVALID_AUTH_KEY -> s(R.string.err_auth)
            ErrorKind.TIMEOUT, ErrorKind.SESSION_OPEN_FAILED -> s(R.string.err_timeout)
            ErrorKind.NOT_CONNECTED -> when {
                e.detail == "off" -> s(R.string.bluetooth_off)
                e.detail == "unpaired" -> s(R.string.err_unpaired)
                e.detail == "busy" -> s(R.string.err_busy)
                e.detail == "silent" -> s(R.string.err_silent)
                else -> s(R.string.err_connect)
            }
            ErrorKind.DISCONNECTED, ErrorKind.CANCELLED -> s(R.string.err_disconnected)
            ErrorKind.APP_REJECTED -> when (e.status) {
                -1L -> s(R.string.app_busy)
                -3L -> s(R.string.app_no_space)
                -4L -> s(R.string.app_low_battery)
                else -> s(R.string.err_install, e.status.toInt())
            }
            ErrorKind.APP_DENIED -> s(R.string.app_denied)
            ErrorKind.APP_INVALID -> s(R.string.app_invalid)
            ErrorKind.APP_PRESENT -> s(R.string.app_present)
            ErrorKind.APP_NO_SHA -> s(R.string.app_no_sha)
            ErrorKind.APP_FAILED -> s(R.string.app_failed, e.status.toInt())
            ErrorKind.APP_UNCONFIRMED -> s(R.string.app_unconfirmed)
            ErrorKind.APP_NOT_DELETED -> s(R.string.app_not_deleted)
            ErrorKind.INVALID_FACE_FILE, ErrorKind.INVALID_PREVIEW -> s(R.string.err_face)
            ErrorKind.INSTALL_REJECTED, ErrorKind.UPLOAD_REJECTED, ErrorKind.INSTALL_ABORTED ->
                s(R.string.err_install, e.status.toInt())
            else -> s(R.string.err_generic, e.message ?: "")
        }
        else -> s(R.string.err_generic, e.message ?: e.javaClass.simpleName)
    }

    override fun onCleared() {
        actions.cancel()
        ble.disconnect()
    }
}
