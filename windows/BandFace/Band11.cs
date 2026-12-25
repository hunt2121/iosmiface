// SPDX-License-Identifier: MIT
// Band 11 у Windows працює каналом Serial Port: по BLE Windows після спарювання зависає (журнали 24 грудня).
// 1) спарювання — по BLE; Windows сама створює з нього й запис звичайного Bluetooth. Потрібні обидва записи;
// 2) підключення: Serial Port, запит версії, вхід; команди ті самі, що й по BLE. По BLE жодних команд не шлемо.
//    Сесія відкрита, доки є канал, «сесію завершено» браслету не надсилаємо — лише закриваємо канал;
// 3) на виклик звичайного Bluetooth браслет відповідає, коли є спарений (зашифрований) зв'язок BLE: у журналах 24–25 грудня після розриву
//    37 відповідей із 39 викликів, без BLE — жодної. Тому спершу піднімаємо BLE, одразу викликаємо Serial Port і відпускаємо BLE.
//    Після обриву робимо це без пауз, доки не під'єднаємося. Спарювання при цьому не чіпаємо.
// Інші браслети сюди не потрапляють (BandRoute): у них лише BLE з Ble.cs.
using System;
using System.Diagnostics;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using BandFace.Protocol;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Foundation;

namespace BandFace
{
    sealed partial class BleTransport
    {
        volatile SerialLink _serial;    // робочий канал Band 11; null — браслет на BLE
        Task _closing = Task.CompletedTask;
        int _run;                       // змінюється з кожним «від'єднати»: відновлення попереднього зупиняється

        public bool OnSerial => _serial != null;
        volatile string _lost;
        /// <summary>Браслет, з яким урвався зв'язок і який зараз викликаємо; null — нікого не викликаємо</summary>
        public string Reconnecting => _lost;

        async Task ConnectSerial(ulong address, bool manual, string name, int gen)
        {
            int run = Volatile.Read(ref _run);
            await _closing;   // попередній канал ще закривається
            Chk(gen);
            if (!await BluetoothOn()) throw new BandException(ErrorKind.NotConnected, "bluetooth is off");
            Func<bool> stop = () => gen != Volatile.Read(ref _gen);
            var (classic, le) = await PairedAsync(address);
            Chk(gen);
            LeHold hold = null;
            if (classic && le)
            {
                var link = await CallSerial(address, stop, manual ? 20000 : 12000, null);
                Chk(gen, link);
                if (link != null) { Use(link, address, name, run); return; }
                // Не відповів — спарювання лишається. Наново спарюємо, лише коли браслет відповів і прямо відмовив
                if (!manual || !_refused || !await BluetoothOn()) throw new BandException(ErrorKind.NotConnected, "no answer");
                Info?.Invoke("band 11: answers but refuses, pairing again");
            }
            else if (!manual) throw new BandException(ErrorKind.NotConnected, "pair again");   // одного із записів немає
            await ForgetAsync(address, classic, le);
            Chk(gen);
            try
            {
                hold = await PairAsync(address, gen);
                Chk(gen);
            }
            catch (Exception) { hold?.Dispose(); throw; }
            var first = await CallSerial(address, stop, 20000, hold);
            Chk(gen, first);
            if (first == null) throw new BandException(ErrorKind.NotConnected, "serial port");
            Use(first, address, name, run);
        }

        /// <summary>Спробу скасовано: канал, що встиг відкритися, закриваємо</summary>
        void Chk(int gen, SerialLink link)
        {
            if (gen == Volatile.Read(ref _gen)) return;
            if (link != null) _ = Task.Run(() => link.Dispose());
            throw new OperationCanceledException();
        }

        /// <summary>Чи є у Windows записи браслета і чи тримає вона зв'язок по BLE: у журналі видно, чи не кличе вона BLE сама</summary>
        async Task<(bool classic, bool le)> PairedAsync(ulong address)
        {
            bool classic, le, on;
            using (var d = await BluetoothDevice.FromBluetoothAddressAsync(address)) classic = d != null && d.DeviceInformation.Pairing.IsPaired;
            using (var d = await BluetoothLEDevice.FromBluetoothAddressAsync(address)) { le = d != null && d.DeviceInformation.Pairing.IsPaired; on = d != null && d.ConnectionStatus == BluetoothConnectionStatus.Connected; }
            Info?.Invoke("band 11: paired classic=" + classic + " ble=" + le + ", ble link=" + on);
            return (classic, le);
        }

        volatile bool _refused;   // останній виклик: браслет відповів, але не пустив

        /// <summary>Відкрити канал і спитати версію; без відповіді на версію працюємо далі</summary>
        async Task<SerialLink> OpenSerial(ulong address)
        {
            SerialLink link;
            _refused = false;
            try { link = await SerialLink.OpenAsync(address); }
            catch (SocketException ex) { _refused = ex.SocketErrorCode == SocketError.ConnectionRefused || ex.SocketErrorCode == SocketError.AccessDenied; throw; }
            var v = await link.VersionAsync(1500);
            Info?.Invoke("band 11: version " + (v == null ? "no answer" : BitConverter.ToString(v)));
            return link;
        }

        /// <summary>Просить Windows тримати зв'язок BLE зі спареним браслетом: вона сама його шукає, під'єднує й шифрує</summary>
        sealed class LeHold : IDisposable
        {
            BluetoothLEDevice _le; GattSession _ses;
            public BluetoothLEDevice Device => _le;
            public bool Connected => _le.ConnectionStatus == BluetoothConnectionStatus.Connected;

            public static async Task<LeHold> OpenAsync(ulong address)
            {
                var d = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
                if (d == null) return null;
                var h = new LeHold { _le = d };
                try { h._ses = await GattSession.FromDeviceIdAsync(d.BluetoothDeviceId); h._ses.MaintainConnection = true; }
                catch (Exception) { h.Dispose(); throw; }
                return h;
            }

            /// <summary>У фоні: Windows може чекати на незавершений запит</summary>
            public void Dispose()
            {
                var s = _ses; var d = _le; _ses = null;
                Task.Run(() =>
                {
                    try { s?.Dispose(); } catch (Exception) { }
                    try { d?.Dispose(); } catch (Exception) { }
                });
            }
        }

        const int AloneMs = 10000;   // стільки BLE не з'являється — раз викликаємо й без нього

        /// <summary>Підняти BLE, одразу викликати Serial Port через звичайний Bluetooth і відпустити BLE. Між спробами не чекаємо.</summary>
        /// <param name="limitMs">скільки пробувати; 0 — доки не скасують, і вимкнений Bluetooth тоді перечікуємо</param>
        /// <param name="hold">зв'язок BLE, що вже є (одразу після спарювання)</param>
        /// <returns>null — не вийшло за відведений час або скасовано</returns>
        async Task<SerialLink> CallSerial(ulong address, Func<bool> stop, int limitMs, LeHold hold)
        {
            var clock = Stopwatch.StartNew(); var alone = Stopwatch.StartNew();
            bool off = false, up = false; int calls = 0, failed = 0;
            try
            {
                while (!stop() && (limitMs == 0 || clock.ElapsedMilliseconds < limitMs))
                {
                    if (!await BluetoothOn())
                    {
                        if (limitMs != 0) return null;
                        if (!off) Info?.Invoke("band 11: bluetooth is off");
                        off = true; up = false; hold?.Dispose(); hold = null;
                        await Task.Delay(300);
                        continue;
                    }
                    if (off) { Info?.Invoke("band 11: bluetooth is on"); off = false; clock.Restart(); alone.Restart(); }   // час повернення рахуємо звідси
                    if (hold == null)
                    {
                        up = false; failed = 0;
                        try { hold = await LeHold.OpenAsync(address); }
                        catch (Exception ex) { Info?.Invoke("band 11: ble: " + ex.Message); }
                    }
                    bool now = hold != null && hold.Connected;
                    if (now != up)
                    {
                        up = now; alone.Restart();
                        if (calls <= 10) Info?.Invoke("band 11: ble " + (up ? "up" : "down") + ", " + clock.ElapsedMilliseconds + " ms");
                    }
                    if (!up && alone.ElapsedMilliseconds < AloneMs) { await Task.Delay(100); continue; }
                    calls++;
                    var call = Stopwatch.StartNew();
                    try
                    {
                        var link = await OpenSerial(address);
                        Info?.Invoke("band 11: serial port, call " + calls + (up ? " over ble" : " without ble") + ", " + call.ElapsedMilliseconds + " ms, total " + clock.ElapsedMilliseconds + " ms");
                        if (!stop()) return link;
                        _ = Task.Run(() => link.Dispose());
                        return null;
                    }
                    catch (Exception ex)
                    {
                        if (calls <= 10 || calls % 10 == 0) Info?.Invoke("band 11: call " + calls + (up ? " over ble" : " without ble") + ": " + SerialLink.Describe(ex) + ", " + call.ElapsedMilliseconds + " ms");
                        if (limitMs != 0 && _refused) return null;
                    }
                    alone.Restart();
                    // BLE є, а браслет не відповідає: просимо Windows під'єднати BLE наново
                    if (up && ++failed == 3) { hold?.Dispose(); hold = null; }
                    if (call.ElapsedMilliseconds < 1000) await Task.Delay(300);   // Windows відмовила одразу
                }
                return null;
            }
            finally { hold?.Dispose(); }
        }

        void Use(SerialLink link, ulong address, string name, int run)
        {
            _serial = link; ConnectedName = name; _lost = null;
            link.Attach(b => { if (ReferenceEquals(_serial, link)) Data?.Invoke(b); }, why =>
            {
                if (!ReferenceEquals(_serial, link)) return;   // від'єдналися самі
                _serial = null; ConnectedName = null; _lost = name;
                link.Dispose();
                Info?.Invoke("band 11: serial port lost: " + why);
                Disconnected?.Invoke();
                _ = RestoreSerial(address, name, run);
            });
        }

        /// <summary>Обрив не з нашого боку або браслета ще немає поруч: пробуємо, доки не під'єднаємося або не від'єднають</summary>
        async Task RestoreSerial(ulong address, string name, int run)
        {
            var clock = Stopwatch.StartNew();
            var link = await CallSerial(address, () => run != Volatile.Read(ref _run), 0, null);
            if (link == null) return;
            if (run != Volatile.Read(ref _run)) { _ = Task.Run(() => link.Dispose()); return; }
            Info?.Invoke("band 11: back, " + clock.ElapsedMilliseconds / 1000.0 + " s after the loss");
            Use(link, address, name, run);
            if (_serial != null) Restored?.Invoke();
        }

        static async Task<bool> BluetoothOn()
        {
            try
            {
                var a = await BluetoothAdapter.GetDefaultAsync();
                if (a == null) return false;
                var r = await a.GetRadioAsync();
                return r == null || r.State == Windows.Devices.Radios.RadioState.On;
            }
            catch (Exception) { return true; }   // не дізналися: поводимося, ніби ввімкнено
        }

        /// <summary>Під час запуску браслета поруч не було: пробуємо далі, поки програма відкрита. Лише якщо він уже спарений</summary>
        public async Task KeepTrying(ulong address, string name)
        {
            int run = Volatile.Read(ref _run);
            try
            {
                var (classic, le) = await PairedAsync(address);
                if (!classic || !le) return;
            }
            catch (Exception ex) { Info?.Invoke("band 11: " + ex.Message); return; }
            await RestoreSerial(address, name, run);
        }

        /// <summary>Канал відкритий, але браслет на ньому мовчить: закриваємо, далі RestoreSerial. Для BLE не робить нічого</summary>
        public void RelinkSerial()
        {
            var link = _serial;
            if (link == null) return;
            Info?.Invoke("band 11: silent, opening the serial port again");
            link.Abort();
        }

        void DropSerial()
        {
            Interlocked.Increment(ref _run);
            _lost = null;
            SerialLink.CancelCall();
            var link = _serial; _serial = null;
            if (link == null) return;
            ConnectedName = null;
            _closing = Task.Run(() => link.Dispose());
        }

        /// <summary>Вихід із програми: дочекатися, поки канал справді закриється</summary>
        public void WaitSerialClosed() { try { _closing.Wait(1500); } catch (Exception) { } }

        /// <summary>Старе спарювання (BLE і звичайного Bluetooth) більше не діє</summary>
        async Task ForgetAsync(ulong address, bool classic, bool le)
        {
            if (classic)
                using (var d = await BluetoothDevice.FromBluetoothAddressAsync(address))
                    if (d != null) Info?.Invoke("band 11: unpair classic: " + (await d.DeviceInformation.Pairing.UnpairAsync()).Status);
            if (le)
                using (var d = await BluetoothLEDevice.FromBluetoothAddressAsync(address))
                    if (d != null) Info?.Invoke("band 11: unpair ble: " + (await d.DeviceInformation.Pairing.UnpairAsync()).Status);
            if (classic || le) await Task.Delay(1000);
        }

        /// <summary>Спарити по BLE; запис звичайного Bluetooth Windows створює з нього сама, а як ні — спарюємо і його.
        /// З боку Windows погоджуємося самі, без її вікна</summary>
        /// <returns>зв'язок BLE, що лишився відкритим: через нього одразу викликаємо Serial Port</returns>
        async Task<LeHold> PairAsync(ulong address, int gen)
        {
            var hold = await LeHold.OpenAsync(address);
            if (hold == null) throw new BandException(ErrorKind.NotConnected, "not found");
            try
            {
                // спарювання має йти вже відкритим зв'язком
                var clock = Stopwatch.StartNew();
                while (!hold.Connected && clock.ElapsedMilliseconds < 15000) { await Task.Delay(100); Chk(gen); }
                Info?.Invoke("band 11: ble " + (hold.Connected ? "up" : "not found") + ", " + clock.ElapsedMilliseconds + " ms");
                if (!hold.Connected) throw new BandException(ErrorKind.NotConnected, "not found");
                if (!await PairAsync("ble", hold.Device.DeviceInformation.Pairing.Custom, DevicePairingKinds.ConfirmOnly, DevicePairingProtectionLevel.Encryption))
                    throw new BandException(ErrorKind.NotConnected, "pairing");
                Chk(gen);
                bool classic = false;
                for (int i = 0; i < 15 && !classic; i++)
                {
                    if (i > 0) await Task.Delay(200);
                    Chk(gen);
                    using (var d = await BluetoothDevice.FromBluetoothAddressAsync(address)) classic = d != null && d.DeviceInformation.Pairing.IsPaired;
                }
                Info?.Invoke("band 11: windows made the classic pairing=" + classic);
                if (!classic)
                    using (var d = await BluetoothDevice.FromBluetoothAddressAsync(address))
                        if (d == null || !await PairAsync("classic", d.DeviceInformation.Pairing.Custom, DevicePairingKinds.ConfirmOnly | DevicePairingKinds.ConfirmPinMatch, DevicePairingProtectionLevel.Default))
                            throw new BandException(ErrorKind.NotConnected, "pairing");
                return hold;
            }
            catch (Exception) { hold.Dispose(); throw; }
        }

        async Task<bool> PairAsync(string what, DeviceInformationCustomPairing custom, DevicePairingKinds kinds, DevicePairingProtectionLevel level)
        {
            TypedEventHandler<DeviceInformationCustomPairing, DevicePairingRequestedEventArgs> h = (c, a) => { Info?.Invoke("band 11: pair " + what + " request " + a.PairingKind); a.Accept(); };
            custom.PairingRequested += h;
            try
            {
                var r = await custom.PairAsync(kinds, level);
                Info?.Invoke("band 11: pair " + what + ": " + r.Status + " used=" + r.ProtectionLevelUsed);
                return r.Status == DevicePairingResultStatus.Paired || r.Status == DevicePairingResultStatus.AlreadyPaired;
            }
            finally { custom.PairingRequested -= h; }
        }
    }
}
