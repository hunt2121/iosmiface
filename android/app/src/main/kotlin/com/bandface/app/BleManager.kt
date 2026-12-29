package com.bandface.app

import android.annotation.SuppressLint
import android.bluetooth.BluetoothAdapter
import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothGatt
import android.bluetooth.BluetoothGattCallback
import android.bluetooth.BluetoothGattCharacteristic
import android.bluetooth.BluetoothGattDescriptor
import android.bluetooth.BluetoothManager
import android.bluetooth.BluetoothProfile
import android.bluetooth.BluetoothSocket
import android.bluetooth.le.ScanCallback
import android.bluetooth.le.ScanResult
import android.bluetooth.le.ScanSettings
import android.content.Context
import android.os.Handler
import android.os.Looper
import android.os.ParcelUuid
import com.bandface.kit.BandError
import com.bandface.kit.BandTransport
import com.bandface.kit.ErrorKind
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.TimeoutCancellationException
import kotlinx.coroutines.delay
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeout
import kotlinx.coroutines.withTimeoutOrNull
import java.util.UUID

data class FoundDevice(val name: String, val address: String) {
    /** У списку лише браслети й годинники Xiaomi (навушники, колонки й інше — ні) */
    val isXiaomi: Boolean get() = Regex("(?i)xiaomi|redmi|mi smart band|mi band|smart band").containsMatchIn(name)
}

/** Способи підключення. Кожен діє сам, без переходу на інший.
 *  short: канал відкрито лише на час дії, між діями ним користується Mi Fitness */
enum class Route(val title: Int, val classic: Boolean, val short: Boolean = false, val secure: Boolean = true) {
    CLASSIC(R.string.route_classic, true),
    CLASSIC_SHORT(R.string.route_short, true, short = true),
    CLASSIC_OPEN(R.string.route_open, true, secure = false),
    CLASSIC_FE95(R.string.route_fe95, true),
    CLASSIC_OTHER(R.string.route_other, true),
    BLE(R.string.route_ble, false),
    BLE_SHARED(R.string.route_shared, false),
    BLE_RANDOM(R.string.route_random, false),
    BLE_WAIT(R.string.route_wait, false),
    GATT_CLASSIC(R.string.route_classic_gatt, false),
}

/**
 * Зв'язок із браслетом: класичний Bluetooth (канал 1101) або BLE (сервіс FE95: сповіщення 0x5E, запис 0x5F).
 *
 * Класичний канал у телефоні один на всі застосунки. Коли його тримає Mi Fitness, Android нам відмовляє, але водночас
 * закриває й те з'єднання (RFCOMM_CreateConnection повертає PORT_ALREADY_OPENED із чужим номером, bta_jv_rfcomm_connect
 * викликає для нього RFCOMM_RemoveConnection; Android 13–16). Тому відмову одразу повторюємо: канал уже вільний.
 */
@SuppressLint("MissingPermission")
@Suppress("DEPRECATION")
class BleManager(private val context: Context, private val log: (String) -> Unit) : BandTransport {
    private val manager = context.getSystemService(Context.BLUETOOTH_SERVICE) as BluetoothManager
    private val adapter: BluetoothAdapter? = manager.adapter
    /** Пристрої з пошуку: у них правильний тип адреси (Xiaomi — випадкова), а не лише рядок адреси */
    private val seen = HashMap<String, BluetoothDevice>()
    private val main = Handler(Looper.getMainLooper())

    private var gatt: BluetoothGatt? = null
    private var tx: BluetoothGattCharacteristic? = null
    private var mtu = 23
    private val writeLock = Mutex()
    @Volatile private var writeDone: CompletableDeferred<Unit>? = null
    @Volatile private var connectDone: CompletableDeferred<Unit>? = null
    /** Відкритий канал класичного Bluetooth і той, що саме відкривається (його закриває «Скасувати») */
    @Volatile private var spp: BluetoothSocket? = null
    @Volatile private var opening: BluetoothSocket? = null

    var onData: ((ByteArray) -> Unit)? = null
    var onDisconnect: (() -> Unit)? = null
    var onFound: ((FoundDevice) -> Unit)? = null
    val isConnected: Boolean get() = tx != null || spp != null

    private val serial = UUID.fromString("00001101-0000-1000-8000-00805f9b34fb")
    private val service = UUID.fromString("0000fe95-0000-1000-8000-00805f9b34fb")
    private val rx = UUID.fromString("0000005e-0000-1000-8000-00805f9b34fb")
    private val txUuid = UUID.fromString("0000005f-0000-1000-8000-00805f9b34fb")
    private val cccd = UUID.fromString("00002902-0000-1000-8000-00805f9b34fb")

    // region Пристрої

    private val scanCallback = object : ScanCallback() {
        override fun onScanResult(callbackType: Int, result: ScanResult) {
            val name = result.device.name ?: result.scanRecord?.deviceName ?: return
            seen[result.device.address] = result.device
            FoundDevice(name, result.device.address).takeIf { it.isXiaomi }?.let { onFound?.invoke(it) }
        }
    }

    private fun paired(address: String) =
        runCatching { adapter?.bondedDevices?.firstOrNull { it.address.equals(address, true) } }.getOrNull()

    /** Спарені пристрої. Без дозволу «Пристрої поблизу» (Android 12+) — порожньо, а не падіння застосунку:
     *  при першому запуску дозволу ще немає, список оновиться після «Шукати пристрій». */
    fun bonded(): List<FoundDevice> = runCatching {
        adapter?.bondedDevices?.map { FoundDevice(it.name ?: it.address, it.address) }?.filter { it.isXiaomi } ?: emptyList()
    }.getOrDefault(emptyList())

    /** false — Bluetooth вимкнено або пошук не почався. Пошук триває, поки його не зупинять, як в iOS */
    fun startScan(): Boolean {
        val scanner = adapter?.takeIf { it.isEnabled }?.bluetoothLeScanner ?: return false
        return runCatching { scanner.startScan(scanCallback) }.onFailure { log("scan: ${it.message}") }.isSuccess
    }

    fun stopScan() {
        runCatching { adapter?.bluetoothLeScanner?.stopScan(scanCallback) }
    }

    /** Браслет уже підключений до телефона іншим застосунком (Mi Fitness) */
    fun systemConnected(address: String): Boolean =
        runCatching { manager.getConnectedDevices(BluetoothProfile.GATT).any { it.address.equals(address, true) } }.getOrDefault(false)

    /** Браслет має канал класичного Bluetooth; інакше лишається тільки BLE */
    fun hasClassic(address: String): Boolean = runCatching { paired(address)?.uuids?.any { it.uuid == serial } }.getOrNull() ?: false

    // endregion

    /** Відкриває зв'язок саме вибраним способом */
    suspend fun open(device: FoundDevice, route: Route) {
        if (adapter?.isEnabled != true) throw BandError(ErrorKind.NOT_CONNECTED, "off")
        disconnect()
        if (route.classic) openClassic(device.address, route) else openBle(device, route)
    }

    // region Класичний Bluetooth

    private suspend fun openClassic(address: String, route: Route) {
        val device = paired(address) ?: throw BandError(ErrorKind.NOT_CONNECTED, "unpaired")
        val began = System.nanoTime()
        fun ms() = (System.nanoTime() - began) / 1_000_000
        var calls = 0
        val offered = runCatching { device.uuids?.map { it.uuid } }.getOrNull().orEmpty()
        log("classic: канали браслета ${offered.joinToString { short(it) }}")
        // «інші канали»: усе, що пропонує браслет, крім 1101, звуку й 1124 (клавіатура й кнопки, це не канал даних)
        val channels = when (route) {
            Route.CLASSIC_OTHER -> offered.filter { it != serial && short(it) !in NOT_DATA }
            Route.CLASSIC_FE95 -> listOf(service)
            else -> listOf(serial)
        }
        if (channels.isEmpty()) throw BandError(ErrorKind.NOT_CONNECTED, "nochannel")
        while (ms() < BUSY_LIMIT_MS) {
            val uuid = channels[calls++ % channels.size]
            val start = ms()
            val error = call(device, uuid, route.secure)
            if (error == null) {
                log("classic ${short(uuid)}: підключено, виклик $calls, ${ms()} мс")
                return
            }
            val took = ms() - start
            log("classic ${short(uuid)}: виклик $calls, $took мс: $error")
            // швидка відмова — канал зайнятий, повторюємо; довге мовчання — браслет далеко, повторювати нема чого
            if (took > SILENT_MS) throw BandError(ErrorKind.NOT_CONNECTED, "silent")
            delay(RETRY_PAUSE_MS)
        }
        throw BandError(ErrorKind.NOT_CONNECTED, "busy")
    }

    private fun short(u: UUID) = u.toString().let { if (it.endsWith("-0000-1000-8000-00805f9b34fb")) it.substring(4, 8) else it }

    /** Один виклик; null — канал відкрито */
    private suspend fun call(device: BluetoothDevice, uuid: UUID, secure: Boolean): String? = withContext(Dispatchers.IO) {
        val job = coroutineContext
        runCatching { adapter?.cancelDiscovery() }
        val socket = try {
            if (secure) device.createRfcommSocketToServiceRecord(uuid) else device.createInsecureRfcommSocketToServiceRecord(uuid)
        } catch (e: Exception) { return@withContext e.message ?: "socket" }
        // connect() блокує: закриваємо канал, якщо браслет мовчить
        val timeout = Runnable { runCatching { socket.close() } }
        main.postDelayed(timeout, 8_000)
        opening = socket
        val error = try { socket.connect(); null } catch (e: Exception) { e.message ?: e.javaClass.simpleName }
        main.removeCallbacks(timeout)
        opening = null
        if (error != null) runCatching { socket.close() }
        try { job.ensureActive() } catch (e: kotlinx.coroutines.CancellationException) { runCatching { socket.close() }; throw e }
        if (error == null) { spp = socket; read(socket) }
        error
    }

    private fun read(socket: BluetoothSocket) {
        Thread {
            val buf = ByteArray(4096)
            var why = "closed"
            try {
                val input = socket.inputStream
                while (true) {
                    val n = input.read(buf)
                    if (n < 0) break
                    if (n > 0) onData?.invoke(buf.copyOf(n))
                }
            } catch (e: Exception) { why = e.message ?: why }
            if (spp === socket) {
                spp = null
                runCatching { socket.close() }
                log("classic: зв'язок перервано: $why")
                onDisconnect?.invoke()
            }
        }.apply { isDaemon = true; name = "spp-reader" }.start()
    }

    // endregion

    // region BLE

    /** Як в iOS: браслет, що вже підключений до телефона, беремо одразу; інакше шукаємо його в ефірі й підключаємось
     *  до знайденого. За адресою класичного Bluetooth дзвонити марно: у BLE вона може бути іншою (код 147) */
    private suspend fun openBle(band: FoundDevice, route: Route) {
        val linked = runCatching { manager.getConnectedDevices(BluetoothProfile.GATT) }.getOrDefault(emptyList())
        log("ble: підключені до телефона: ${linked.size}")
        val shared = linked.firstOrNull { same(it, it.name, band) }
        val device = when (route) {
            Route.BLE_SHARED -> shared ?: throw BandError(ErrorKind.NOT_CONNECTED, "unshared")
            Route.BLE_RANDOM -> known(band.address, random = true)
            Route.BLE_WAIT -> shared ?: known(band.address, random = false)
            Route.GATT_CLASSIC -> paired(band.address)
            else -> shared ?: find(band)
        } ?: throw BandError(ErrorKind.NOT_CONNECTED, if (route == Route.GATT_CLASSIC) "unpaired" else "unseen")
        if (route == Route.BLE_WAIT) { connectGatt(device, wait = true); return }
        var last: BandError? = null
        for (attempt in 1..3) {
            try { connectGatt(device, classic = route == Route.GATT_CLASSIC); return } catch (e: BandError) {
                log("ble: спроба $attempt: ${e.message}")
                last = e
                if (e.kind == ErrorKind.CHARACTERISTIC_NOT_FOUND) throw e
                delay(500)   // перше підключення Android часто обриває (133)
            }
        }
        throw last!!
    }

    /** Пристрій за відомою адресою з явним типом адреси (Android 13+); раніше тип Android вибирає сам */
    private fun known(address: String, random: Boolean): BluetoothDevice? = runCatching {
        if (android.os.Build.VERSION.SDK_INT >= 33)
            adapter?.getRemoteLeDevice(address, if (random) BluetoothDevice.ADDRESS_TYPE_RANDOM else BluetoothDevice.ADDRESS_TYPE_PUBLIC)
        else adapter?.getRemoteDevice(address)
    }.getOrNull()

    /** Той самий браслет: адреса або чотири символи в кінці назви («… Band 11 50AF») */
    private fun same(d: BluetoothDevice, name: String?, band: FoundDevice): Boolean {
        if (d.address.equals(band.address, true)) return true
        val tail = Regex(" ([0-9A-Fa-f]{4})$")
        val own = tail.find(band.name)?.groupValues?.get(1) ?: band.address.replace(":", "").takeLast(4)
        return name != null && tail.find(name)?.groupValues?.get(1).equals(own, true)
    }

    private suspend fun find(band: FoundDevice): BluetoothDevice? {
        val scanner = adapter?.bluetoothLeScanner ?: return null
        val found = CompletableDeferred<BluetoothDevice>()
        val heard = HashSet<String>()
        val callback = object : ScanCallback() {
            override fun onScanResult(type: Int, r: ScanResult) {
                val name = r.scanRecord?.deviceName ?: r.device.name
                val fe95 = r.scanRecord?.serviceData?.containsKey(ParcelUuid(service)) == true ||
                    r.scanRecord?.serviceUuids?.contains(ParcelUuid(service)) == true
                val match = same(r.device, name, band)
                if ((fe95 || match) && heard.add(r.device.address))
                    log("ble: видно ${name ?: "без назви"} …${r.device.address.takeLast(5)}, ${r.rssi} dBm, приймає з'єднання: ${if (r.isConnectable) "так" else "ні"}")
                if (match && r.isConnectable) found.complete(r.device)
            }
            override fun onScanFailed(code: Int) { log("ble: пошук не почався ($code)"); found.cancel() }
        }
        val settings = ScanSettings.Builder().setScanMode(ScanSettings.SCAN_MODE_LOW_LATENCY).build()
        return try {
            scanner.startScan(null, settings, callback)
            withTimeoutOrNull(20_000) { runCatching { found.await() }.getOrElse { coroutineContext.ensureActive(); null } }
        } catch (e: SecurityException) {
            throw BandError(ErrorKind.NOT_CONNECTED, "permission")
        } finally {
            runCatching { scanner.stopScan(callback) }
        }
    }

    private suspend fun connectGatt(device: BluetoothDevice, wait: Boolean = false, classic: Boolean = false) {
        disconnect()
        val done = CompletableDeferred<Unit>()
        connectDone = done
        gatt = device.connectGatt(context, wait, callback, if (classic) BluetoothDevice.TRANSPORT_BREDR else BluetoothDevice.TRANSPORT_LE)
        try {
            withTimeout(if (wait) 60_000 else 40_000) { done.await() }   // тут може з'явитися системне вікно спарювання
        } catch (e: TimeoutCancellationException) {
            disconnect()
            throw BandError(ErrorKind.TIMEOUT, "ble")
        } catch (e: Exception) {
            disconnect()
            throw e
        }
    }

    private val callback = object : BluetoothGattCallback() {
        override fun onConnectionStateChange(g: BluetoothGatt, status: Int, newState: Int) {
            if (gatt != null && gatt !== g) return   // запізніла звістка від попередньої спроби
            log("ble: стан $newState, код $status")
            if (newState == BluetoothProfile.STATE_CONNECTED) {
                g.requestConnectionPriority(BluetoothGatt.CONNECTION_PRIORITY_HIGH)
                // розмір пакета не погоджується (деякі телефони) — одразу шукаємо служби, без зависання
                if (!g.requestMtu(517)) g.discoverServices()
            } else {
                val was = tx != null
                tx = null
                gatt = null
                connectDone?.completeExceptionally(BandError(ErrorKind.NOT_CONNECTED, "status $status"))
                writeDone?.completeExceptionally(BandError(ErrorKind.DISCONNECTED))
                runCatching { g.close() }
                if (was) onDisconnect?.invoke()
            }
        }

        override fun onMtuChanged(g: BluetoothGatt, newMtu: Int, status: Int) {
            log("ble: пакет $newMtu, код $status")
            if (status == BluetoothGatt.GATT_SUCCESS) mtu = newMtu
            if (tx == null) g.discoverServices()
        }

        override fun onServicesDiscovered(g: BluetoothGatt, status: Int) {
            val s = g.getService(service)
            val r = s?.getCharacteristic(rx)
            val t = s?.getCharacteristic(txUuid)
            val d = r?.getDescriptor(cccd)
            log("ble: служби, код $status, fe95 ${if (s != null) "є" else "немає"}")
            if (t == null || d == null) {
                connectDone?.completeExceptionally(BandError(ErrorKind.CHARACTERISTIC_NOT_FOUND))
                return
            }
            t.writeType = BluetoothGattCharacteristic.WRITE_TYPE_NO_RESPONSE
            g.setCharacteristicNotification(r, true)
            d.value = BluetoothGattDescriptor.ENABLE_NOTIFICATION_VALUE
            if (!g.writeDescriptor(d)) connectDone?.completeExceptionally(BandError(ErrorKind.NOT_CONNECTED, "notify"))
        }

        override fun onDescriptorWrite(g: BluetoothGatt, d: BluetoothGattDescriptor, status: Int) {
            log("ble: сповіщення, код $status")
            // без сповіщень відповідей браслета не буде — це не з'єднання
            if (status != BluetoothGatt.GATT_SUCCESS) {
                connectDone?.completeExceptionally(BandError(ErrorKind.NOT_CONNECTED, "status $status"))
                return
            }
            tx = g.getService(service)?.getCharacteristic(txUuid)
            connectDone?.complete(Unit)
        }

        override fun onCharacteristicChanged(g: BluetoothGatt, c: BluetoothGattCharacteristic) {
            if (c.uuid == rx) onData?.invoke(c.value.copyOf())
        }

        override fun onCharacteristicWrite(g: BluetoothGatt, c: BluetoothGattCharacteristic, status: Int) {
            writeDone?.complete(Unit)
        }
    }

    // endregion

    fun disconnect() {
        opening?.let { runCatching { it.close() } }
        spp?.let { s -> spp = null; runCatching { s.close() } }
        gatt?.let { g -> gatt = null; tx = null; runCatching { g.disconnect() }; runCatching { g.close() } }
        tx = null
        mtu = 23
        writeDone?.completeExceptionally(BandError(ErrorKind.DISCONNECTED))
    }

    override suspend fun write(frame: ByteArray) {
        spp?.let { socket ->
            writeLock.withLock {
                try {
                    withContext(Dispatchers.IO) { socket.outputStream.write(frame); socket.outputStream.flush() }
                } catch (e: java.io.IOException) {
                    throw BandError(ErrorKind.DISCONNECTED, "write")
                }
            }
            return
        }
        val g = gatt ?: throw BandError(ErrorKind.DISCONNECTED)
        val t = tx ?: throw BandError(ErrorKind.DISCONNECTED)
        val chunk = maxOf(mtu - 3, 20)
        writeLock.withLock {
            var offset = 0
            while (offset < frame.size) {
                val end = minOf(offset + chunk, frame.size)
                val done = CompletableDeferred<Unit>()
                writeDone = done
                t.value = frame.copyOfRange(offset, end)
                if (!g.writeCharacteristic(t)) throw BandError(ErrorKind.DISCONNECTED, "write")
                withTimeoutOrNull(5_000) { done.await() } ?: throw BandError(ErrorKind.DISCONNECTED, "write")
                offset = end
            }
        }
    }

    private companion object {
        val NOT_DATA = setOf("1124", "1108", "110a", "110b", "110c", "110d", "110e", "110f", "1112", "111e", "111f", "112f", "1132", "1200", "1203")
        const val BUSY_LIMIT_MS = 12_000L
        const val RETRY_PAUSE_MS = 250L
        const val SILENT_MS = 3_500L
    }
}
