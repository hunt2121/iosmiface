package com.bandface.app

import android.annotation.SuppressLint
import android.bluetooth.BluetoothAdapter
import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothManager
import android.bluetooth.BluetoothProfile
import android.bluetooth.BluetoothSocket
import android.bluetooth.le.ScanCallback
import android.bluetooth.le.ScanResult
import android.content.Context
import android.os.Handler
import android.os.Looper
import com.bandface.kit.BandError
import com.bandface.kit.BandTransport
import com.bandface.kit.ErrorKind
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import java.util.UUID

data class FoundDevice(val name: String, val address: String) {
    /** У списку всі браслети й годинники Xiaomi (навушники, колонки й інше — ні); підтримуємо поки Band 10 і Band 11 */
    val isXiaomi: Boolean get() = Regex("(?i)xiaomi|redmi|mi smart band|mi band|smart band").containsMatchIn(name)
}

/**
 * Зв'язок із Band 10 і Band 11 через класичний Bluetooth, канал 1101 (serial). BLE тут лише шукає браслети поруч.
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
    private val main = Handler(Looper.getMainLooper())

    private val writeLock = Mutex()
    /** Відкритий канал класичного Bluetooth і той, що саме відкривається (його закриває «Скасувати») */
    @Volatile private var spp: BluetoothSocket? = null
    @Volatile private var opening: BluetoothSocket? = null

    var onData: ((ByteArray) -> Unit)? = null
    var onDisconnect: (() -> Unit)? = null
    var onFound: ((FoundDevice) -> Unit)? = null
    val isConnected: Boolean get() = spp != null

    private val serial = UUID.fromString("00001101-0000-1000-8000-00805f9b34fb")

    // region Пристрої

    private val scanCallback = object : ScanCallback() {
        override fun onScanResult(callbackType: Int, result: ScanResult) {
            val name = result.device.name ?: result.scanRecord?.deviceName ?: return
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

    // endregion

    suspend fun open(device: FoundDevice) {
        if (adapter?.isEnabled != true) throw BandError(ErrorKind.NOT_CONNECTED, "off")
        disconnect()
        openClassic(device.address)
    }

    // region Класичний Bluetooth

    private suspend fun openClassic(address: String) {
        val device = paired(address) ?: throw BandError(ErrorKind.NOT_CONNECTED, "unpaired")
        val began = System.nanoTime()
        fun ms() = (System.nanoTime() - began) / 1_000_000
        var calls = 0
        while (ms() < BUSY_LIMIT_MS) {
            calls++
            val start = ms()
            val error = call(device)
            if (error == null) {
                log("classic: підключено, виклик $calls, ${ms()} мс")
                return
            }
            val took = ms() - start
            log("classic: виклик $calls, $took мс: $error")
            // швидка відмова — канал зайнятий, повторюємо; довге мовчання — браслет далеко, повторювати нема чого
            if (took > SILENT_MS) throw BandError(ErrorKind.NOT_CONNECTED, "silent")
            delay(RETRY_PAUSE_MS)
        }
        throw BandError(ErrorKind.NOT_CONNECTED, "busy")
    }

    /** Один виклик; null — канал відкрито */
    private suspend fun call(device: BluetoothDevice): String? = withContext(Dispatchers.IO) {
        val job = coroutineContext
        runCatching { adapter?.cancelDiscovery() }
        val socket = try {
            device.createRfcommSocketToServiceRecord(serial)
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

    /** Після нас Mi Fitness сам не прокидається: поводиться так, ніби браслета немає. Коли телефон і браслет роз'єдналися,
     *  ненадовго з'єднуємо їх запитом послуг (канал даних не займаємо): Android сповіщає про це всі застосунки */
    suspend fun wakeOthers(address: String) {
        val device = paired(address) ?: return
        val apart = kotlinx.coroutines.CompletableDeferred<Unit>()
        val receiver = object : android.content.BroadcastReceiver() {
            override fun onReceive(c: Context, i: android.content.Intent) {
                @Suppress("DEPRECATION") val d = i.getParcelableExtra<BluetoothDevice>(BluetoothDevice.EXTRA_DEVICE)
                if (d?.address.equals(address, true)) apart.complete(Unit)
            }
        }
        androidx.core.content.ContextCompat.registerReceiver(context, receiver, android.content.IntentFilter(BluetoothDevice.ACTION_ACL_DISCONNECTED), androidx.core.content.ContextCompat.RECEIVER_EXPORTED)
        try {
            // з'єднання лишилося — отже, браслетом уже користується інший застосунок
            kotlinx.coroutines.withTimeoutOrNull(8_000) { apart.await() } ?: return
            delay(500)
            if (spp == null) log("фон: браслет вільний, сповіщаємо інші застосунки: " + runCatching { device.fetchUuidsWithSdp() }.getOrDefault(false))
        } finally { runCatching { context.unregisterReceiver(receiver) } }
    }

    fun disconnect() {
        opening?.let { runCatching { it.close() } }
        spp?.let { s -> spp = null; runCatching { s.close() } }
    }

    override suspend fun write(frame: ByteArray) {
        val socket = spp ?: throw BandError(ErrorKind.DISCONNECTED)
        writeLock.withLock {
            try {
                withContext(Dispatchers.IO) { socket.outputStream.write(frame); socket.outputStream.flush() }
            } catch (e: java.io.IOException) {
                throw BandError(ErrorKind.DISCONNECTED, "write")
            }
        }
    }

    private companion object {
        const val BUSY_LIMIT_MS = 12_000L
        const val RETRY_PAUSE_MS = 250L
        const val SILENT_MS = 3_500L
    }
}
