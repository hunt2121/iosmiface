// SPDX-License-Identifier: MIT
// Band 11 у Windows працює каналом Serial Port: по BLE Windows після спарювання зависає (журнали 24 грудня).
// 1) перше підключення: BLE, команда входу, на ній — спарювання; далі BLE закриваємо;
// 2) робота й наступні підключення: лише Serial Port, вхід і команди ті самі, що й по BLE;
// 3) після обриву Windows канал, на відміну від BLE, не відновлює: викликаємо браслет самі й слухаємо, чи не дзвонить він (SerialListener.cs).
//    Спарювання при цьому не чіпаємо.
// Інші браслети сюди не потрапляють (BandRoute): у них лише BLE з Ble.cs.
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using BandFace.Protocol;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Foundation;

namespace BandFace
{
    /// <summary>Що потрібно Band 11 для нового спарювання</summary>
    sealed class SerialPlan
    {
        public string Name;
        /// <summary>Сесія; дії: вхід почався, ключ прийнято</summary>
        public Func<IBandTransport, Action, Func<Task<bool>>, BandSession> Session;
        public Func<BandSession, Task> Login;
    }

    sealed partial class BleTransport
    {
        volatile SerialLink _serial;    // робочий канал Band 11; null — браслет на BLE
        volatile BandSession _pairing;  // триває спарювання: дані BLE йдуть цій сесії
        Task _closing = Task.CompletedTask;
        SerialListener _listener;       // Serial Port цього комп'ютера: браслет може подзвонити сам
        volatile TaskCompletionSource<bool> _near;
        readonly object _backGate = new object();
        int _run;                       // змінюється з кожним «від'єднати»: відновлення попереднього зупиняється

        public bool OnSerial => _serial != null;

        async Task ConnectSerial(ulong address, bool manual, SerialPlan plan, int gen)
        {
            int run = Volatile.Read(ref _run);
            await _closing;   // попередній канал ще закривається
            Chk(gen);
            Listen(address, plan.Name, run);   // ще до спарювання: браслет одразу бачить наш Serial Port
            var dev = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
            if (gen != Volatile.Read(ref _gen)) { try { dev?.Dispose(); } catch (Exception) { } throw new OperationCanceledException(); }
            if (dev == null) throw new BandException(ErrorKind.NotConnected);
            bool paired = dev.DeviceInformation.Pairing.IsPaired;
            bool near = dev.ConnectionStatus == BluetoothConnectionStatus.Connected;
            dev.Dispose();
            if (paired)
            {
                var link = await TrySerial(address, gen);
                if (link != null) Back(link, address, plan.Name, run, null);
                if (_serial != null) return;
                if (!manual) throw new BandException(ErrorKind.NotConnected, "serial port");
                // Браслета поруч немає — спарювання лишається. Поруч, але на виклик не відповідає — спарюємо наново
                if (!near && !await SeenAsync(address, 3000)) throw new BandException(ErrorKind.NotConnected, "not nearby");
                Chk(gen);
                Info?.Invoke("band 11: nearby but silent, pairing again");
            }
            await PairOverBle(address, plan, gen);
            for (int i = 1; i <= 2; i++)
            {
                var link = await TrySerial(address, gen);
                if (link != null) Back(link, address, plan.Name, run, null);
                if (_serial != null) return;
            }
            throw new BandException(ErrorKind.NotConnected, "serial port");
        }

        async Task<SerialLink> TrySerial(ulong address, int gen)
        {
            var clock = Stopwatch.StartNew();
            try
            {
                var link = await SerialLink.OpenAsync(address);
                if (gen != Volatile.Read(ref _gen)) { _ = Task.Run(() => link.Dispose()); throw new OperationCanceledException(); }
                Info?.Invoke("band 11: serial port, " + clock.ElapsedMilliseconds + " ms");
                return link;
            }
            catch (Exception ex) when (!(ex is OperationCanceledException)) { Info?.Invoke("band 11: serial port " + SerialLink.Describe(ex) + ", " + clock.ElapsedMilliseconds + " ms"); }
            Chk(gen);
            return null;
        }

        /// <summary>Чи чути браслет поруч</summary>
        static async Task<bool> SeenAsync(ulong address, int ms)
        {
            var seen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var w = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
            w.Received += (s, a) => { if (a.BluetoothAddress == address) seen.TrySetResult(true); };
            try { w.Start(); return await Task.WhenAny(seen.Task, Task.Delay(ms)) == seen.Task; }
            finally { try { w.Stop(); } catch (Exception) { } }
        }

        void Use(SerialLink link, ulong address, string name, int run)
        {
            _serial = link; ConnectedName = name;
            if (_listener == null) Listen(address, name, run);
            link.Attach(b => { if (ReferenceEquals(_serial, link)) Data?.Invoke(b); }, why =>
            {
                if (!ReferenceEquals(_serial, link)) return;   // від'єдналися самі
                _serial = null; ConnectedName = null;
                link.Dispose();
                Info?.Invoke("band 11: serial port lost: " + why);
                Disconnected?.Invoke();
                _ = RestoreSerial(address, name, run);
            });
        }

        /// <summary>Обрив не з нашого боку або браслета ще немає поруч: по черзі викликаємо його й слухаємо, чи не дзвонить він сам
        /// (поки викликаємо, дзвінка до себе комп'ютер не чує). Так доти, доки не відповість або не від'єднають</summary>
        async Task RestoreSerial(ulong address, string name, int run)
        {
            var clock = Stopwatch.StartNew(); bool off = false;
            for (int i = 1; run == Volatile.Read(ref _run); i++)
            {
                if (!await BluetoothOn())
                {
                    if (!off) Info?.Invoke("band 11: bluetooth is off");
                    off = true; i = 0;
                    await Task.Delay(500);
                    continue;
                }
                if (off || _listener == null)
                {
                    // Bluetooth щойно ввімкнули: попередній Serial Port комп'ютера вже не діє, а час повернення рахуємо звідси
                    if (off) { Info?.Invoke("band 11: bluetooth is on"); off = false; clock.Restart(); }
                    Listen(address, name, run);
                }
                _listener?.AllowCalls();
                // перші 2 с лише слухаємо, далі 5 с виклик і 6 с слухання
                var near = _near = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                await Task.WhenAny(near.Task, Task.Delay(i == 1 ? 2000 : 6000));
                if (run != Volatile.Read(ref _run) || _serial != null) return;
                SerialLink link;
                try { link = await SerialLink.OpenAsync(address); }
                catch (Exception ex)
                {
                    if (_serial != null) return;   // тим часом він подзвонив сам
                    if (i <= 3 || i % 10 == 0) Info?.Invoke("band 11: reconnect " + i + ": " + SerialLink.Describe(ex));
                    continue;
                }
                Back(link, address, name, run, "we called, try " + i + ", " + clock.ElapsedMilliseconds / 1000.0 + " s");
                return;
            }
        }

        /// <summary>Канал знову є: працює лише перший, зайвий закриваємо</summary>
        void Back(SerialLink link, ulong address, string name, int run, string how)
        {
            lock (_backGate)
            {
                if (run != Volatile.Read(ref _run) || _serial != null) { _ = Task.Run(() => link.Dispose()); return; }
                if (how != null) Info?.Invoke("band 11: back, " + how);
                Use(link, address, name, run);
            }
            if (how != null && _serial != null) Restored?.Invoke();
        }

        void Listen(ulong address, string name, int run)
        {
            var l = new SerialListener(address, link =>
            {
                Back(link, address, name, run, "it called");
                SerialLink.CancelCall();
            }, () => _near?.TrySetResult(true), m => Info?.Invoke(m));
            Interlocked.Exchange(ref _listener, l)?.Dispose();
            if (run != Volatile.Read(ref _run)) { l.Dispose(); return; }
            _ = l.StartAsync();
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

        /// <summary>Під час запуску браслета поруч не було: пробуємо далі у фоні</summary>
        public void KeepTrying(ulong address, string name) { _ = RestoreSerial(address, name, Volatile.Read(ref _run)); }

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
            SerialLink.CancelCall();
            Interlocked.Exchange(ref _listener, null)?.Dispose();
            _near?.TrySetResult(false);
            _pairing?.ConnectionLost();
            var link = _serial; _serial = null;
            if (link == null) return;
            ConnectedName = null;
            _closing = Task.Run(() => link.Dispose());
        }

        /// <summary>Вихід із програми: дочекатися, поки канал справді закриється</summary>
        public void WaitSerialClosed() { try { _closing.Wait(1500); } catch (Exception) { } }

        // ---------- Нове спарювання ----------

        /// <summary>BLE без спарювання, команда входу, на ній — спарювання. Вхід завершується вже каналом Serial Port</summary>
        async Task PairOverBle(ulong address, SerialPlan plan, int gen)
        {
            await ForgetAsync(address);
            Chk(gen);
            var d = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
            if (gen != Volatile.Read(ref _gen)) { try { d?.Dispose(); } catch (Exception) { } throw new OperationCanceledException(); }
            if (d == null) throw new BandException(ErrorKind.NotConnected);
            _dev = d;
            try
            {
                var gs = await GattSession.FromDeviceIdAsync(d.BluetoothDeviceId);
                _session = gs;
                Chk(gen);
                gs.MaintainConnection = true;
                await OpenGatt(gen);
                _chunk = Math.Max(gs.MaxPduSize - 3, 20);
                Task<bool> pairing = null; bool accepted = false, paired = false;
                async Task<bool> Paired() => pairing != null && await Task.WhenAny(pairing, Task.Delay(15000)) == pairing && await pairing;
                var s = plan.Session(this, () => pairing = PairDuringAuth(d), async () =>
                {
                    accepted = true;
                    paired = await Paired();
                    return true;
                });
                TypedEventHandler<BluetoothLEDevice, object> lost = (x, o) => { if (x.ConnectionStatus == BluetoothConnectionStatus.Disconnected) s.ConnectionLost(); };
                d.ConnectionStatusChanged += lost;
                _pairing = s;
                try
                {
                    await s.OpenAsync();
                    await plan.Login(s);
                }
                catch (BandException) when (accepted) { }   // так і має бути
                finally { _pairing = null; try { d.ConnectionStatusChanged -= lost; } catch (Exception) { } s.Dispose(); }
                Chk(gen);
                if (!paired) throw new BandException(ErrorKind.NotConnected, "pairing");
            }
            finally { if (gen == Volatile.Read(ref _gen)) DropBle(); }
        }

        /// <summary>Старе спарювання (BLE і звичайного Bluetooth) більше не діє</summary>
        async Task ForgetAsync(ulong address)
        {
            try
            {
                using (var c = await BluetoothDevice.FromBluetoothAddressAsync(address))
                    if (c != null && c.DeviceInformation.Pairing.IsPaired) Info?.Invoke("band 11: unpair classic: " + (await c.DeviceInformation.Pairing.UnpairAsync()).Status);
            }
            catch (Exception ex) { Info?.Invoke("band 11: unpair classic: " + ex.Message); }
            using (var d = await BluetoothLEDevice.FromBluetoothAddressAsync(address))
            {
                if (d == null || !d.DeviceInformation.Pairing.IsPaired) return;
                Info?.Invoke("band 11: unpair: " + (await d.DeviceInformation.Pairing.UnpairAsync()).Status);
            }
            await Task.Delay(1000);
        }

        /// <summary>Браслет зараз попросить спаритися. Погоджуємося самі, без вікна Windows</summary>
        async Task<bool> PairDuringAuth(BluetoothLEDevice dev)
        {
            try
            {
                await Task.Delay(300);   // спершу має піти перша команда входу
                if (!ReferenceEquals(dev, _dev)) return false;
                var custom = dev.DeviceInformation.Pairing.Custom;
                TypedEventHandler<DeviceInformationCustomPairing, DevicePairingRequestedEventArgs> h = (c, a) => a.Accept();
                custom.PairingRequested += h;
                try
                {
                    var r = await custom.PairAsync(DevicePairingKinds.ConfirmOnly, DevicePairingProtectionLevel.Encryption);
                    Info?.Invoke("band 11: pair: " + r.Status + " used=" + r.ProtectionLevelUsed);
                    return r.Status == DevicePairingResultStatus.Paired || r.Status == DevicePairingResultStatus.AlreadyPaired;
                }
                finally { custom.PairingRequested -= h; }
            }
            catch (Exception ex) { Info?.Invoke("band 11: pair: " + ex.Message); return false; }
        }
    }
}
