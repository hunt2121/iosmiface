// SPDX-License-Identifier: MIT
// Band 11 у Windows працює каналом Serial Port: по BLE Windows після спарювання зависає (журнали 24 грудня).
// 1) спарювання — лише як звичайний Bluetooth, один раз; запису BLE у Windows бути не повинно, інакше вона сама тримає другий зв'язок;
// 2) підключення: Serial Port, запит версії, вхід; команди ті самі, що й по BLE. Сесія відкрита, доки є канал,
//    «сесію завершено» браслету не надсилаємо — лише закриваємо канал;
// 3) після обриву Windows канал не відновлює, а браслет на виклик звичайного Bluetooth не відповідає (журнали 25 грудня), зате показує себе по BLE.
//    Тому будимо його коротким з'єднанням BLE без спарювання (WakeAsync), одразу відкриваємо Serial Port і BLE відпускаємо. Спарювання не чіпаємо.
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
            var (classic, le) = await PairedAsync(address);
            Chk(gen);
            if (classic && (!le || PairedByUs(address)))
            {
                var link = await TrySerial(address, gen, true);
                if (link != null) { Use(link, address, name, run); return; }
                if (!manual) throw new BandException(ErrorKind.NotConnected, "serial port");
                // Не відповів — спарювання лишається: наново без відповіді однаково не спаримося. Відповів, але не пустив — спарюємо наново
                if (_noAnswer) throw new BandException(ErrorKind.NotConnected, "no answer");
                Info?.Invoke("band 11: answers but refuses, pairing again");
            }
            else if (!manual) throw new BandException(ErrorKind.NotConnected, "pair again");   // спарений ще по-старому
            await ForgetAsync(address, classic, le);
            Chk(gen);
            Storage.SaveText("classic11", "");
            if (!await PairClassicAsync(address)) throw new BandException(ErrorKind.NotConnected, "pairing");
            Storage.SaveText("classic11", address.ToString("X12"));
            Chk(gen);
            for (int i = 1; i <= 3; i++)
            {
                var link = await TrySerial(address, gen, false);
                if (link != null) { Use(link, address, name, run); return; }
                await Task.Delay(1000);
                Chk(gen);
            }
            throw new BandException(ErrorKind.NotConnected, "serial port");
        }

        /// <summary>Спарений уже по-новому. Запис BLE, якщо він є, тоді додала сама Windows, і наново спарювати не треба</summary>
        static bool PairedByUs(ulong address) => Storage.LoadText("classic11") == address.ToString("X12");

        /// <summary>Чи є у Windows записи браслета і чи тримає вона зв'язок по BLE: у журналі видно, чи не кличе вона BLE сама</summary>
        async Task<(bool classic, bool le)> PairedAsync(ulong address)
        {
            bool classic, le, on;
            using (var d = await BluetoothDevice.FromBluetoothAddressAsync(address)) classic = d != null && d.DeviceInformation.Pairing.IsPaired;
            using (var d = await BluetoothLEDevice.FromBluetoothAddressAsync(address)) { le = d != null && d.DeviceInformation.Pairing.IsPaired; on = d != null && d.ConnectionStatus == BluetoothConnectionStatus.Connected; }
            Info?.Invoke("band 11: paired classic=" + classic + " ble=" + le + ", ble link=" + on);
            return (classic, le);
        }

        async Task<SerialLink> TrySerial(ulong address, int gen, bool wake)
        {
            var clock = Stopwatch.StartNew();
            try
            {
                var link = await OpenSerial(address, wake, () => gen != Volatile.Read(ref _gen));
                if (gen != Volatile.Read(ref _gen)) { _ = Task.Run(() => link.Dispose()); throw new OperationCanceledException(); }
                Info?.Invoke("band 11: serial port, " + clock.ElapsedMilliseconds + " ms");
                return link;
            }
            catch (Exception ex) when (!(ex is OperationCanceledException)) { Info?.Invoke("band 11: serial port " + SerialLink.Describe(ex) + ", " + clock.ElapsedMilliseconds + " ms"); }
            Chk(gen);
            return null;
        }

        volatile bool _noAnswer;   // останній виклик: браслет не відповів зовсім (а не відмовив)

        /// <summary>Відкрити канал і спитати версію; без відповіді на версію працюємо далі</summary>
        /// <param name="wake">спершу розбудити браслет по BLE; з'єднання BLE живе лише до кінця виклику</param>
        async Task<SerialLink> OpenSerial(ulong address, bool wake, Func<bool> stop)
        {
            using (wake ? await WakeAsync(address, stop) : null)
            {
                if (stop()) throw new OperationCanceledException();
                var clock = Stopwatch.StartNew();
                SerialLink link;
                _noAnswer = false;
                try { link = await SerialLink.OpenAsync(address); }
                catch (Exception ex)
                {
                    // без відповіді Windows чекає близько 5 с; відмова приходить швидше
                    _noAnswer = ex is TimeoutException || clock.ElapsedMilliseconds > 4500;
                    throw;
                }
                var v = await link.VersionAsync(1500);
                Info?.Invoke("band 11: version " + (v == null ? "no answer" : BitConverter.ToString(v)));
                return link;
            }
        }

        /// <summary>З'єднання BLE, яким будимо браслет: закрити — відпустити</summary>
        sealed class Wake : IDisposable
        {
            public BluetoothLEDevice Device; public GattSession Session;
            public void Dispose()
            {
                try { if (Session != null) { Session.MaintainConnection = false; Session.Dispose(); } } catch (Exception) { }
                try { Device?.Dispose(); } catch (Exception) { }
            }
        }

        /// <summary>Розбудити браслет: почути його по BLE (до 3 с) і з'єднатися без спарювання (до 4 с). Нічого не читаємо й не пишемо.
        /// null — браслета не чути або BLE не з'єдналося: тоді просто викликаємо</summary>
        async Task<Wake> WakeAsync(ulong address, Func<bool> stop)
        {
            var clock = Stopwatch.StartNew();
            var wake = new Wake();
            try
            {
                if (!await SeenAsync(address, 3000)) { Info?.Invoke("band 11: wake: not seen over ble"); return null; }
                long seen = clock.ElapsedMilliseconds;
                if (stop()) return null;
                wake.Device = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
                if (wake.Device == null) { Info?.Invoke("band 11: wake: no ble device"); return null; }
                wake.Session = await GattSession.FromDeviceIdAsync(wake.Device.BluetoothDeviceId);
                wake.Session.MaintainConnection = true;
                while (wake.Device.ConnectionStatus != BluetoothConnectionStatus.Connected)
                {
                    if (stop() || clock.ElapsedMilliseconds > seen + 4000) { Info?.Invoke("band 11: wake: seen in " + seen + " ms, ble did not connect"); wake.Dispose(); return null; }
                    await Task.Delay(50);
                }
                Info?.Invoke("band 11: wake: seen in " + seen + " ms, ble connected in " + (clock.ElapsedMilliseconds - seen) + " ms");
                return wake;
            }
            catch (Exception ex) { Info?.Invoke("band 11: wake: " + ex.Message); wake.Dispose(); return null; }
        }

        /// <summary>Чи браслет поруч і приймає підключення по BLE. Так він показує себе і після обриву, і в режимі спарювання. Лише слухаємо</summary>
        static async Task<bool> SeenAsync(ulong address, int ms)
        {
            var seen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var w = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
            w.Received += (s, a) => { if (a.BluetoothAddress == address && a.AdvertisementType == BluetoothLEAdvertisementType.ConnectableUndirected) seen.TrySetResult(true); };
            try { w.Start(); return await Task.WhenAny(seen.Task, Task.Delay(ms)) == seen.Task; }
            finally { try { w.Stop(); } catch (Exception) { } }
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

        /// <summary>Обрив не з нашого боку або браслета ще немає поруч: викликаємо, доки не відповість або не від'єднають.
        /// Перед кожним викликом будимо по BLE; виклик без відповіді триває близько 5 с, між спробами 1 с, після 2 хвилин — 5 с</summary>
        async Task RestoreSerial(ulong address, string name, int run)
        {
            var clock = Stopwatch.StartNew(); bool off = false;
            await Task.Delay(300);
            for (int i = 1; run == Volatile.Read(ref _run); i++)
            {
                if (!await BluetoothOn())
                {
                    if (!off) Info?.Invoke("band 11: bluetooth is off");
                    off = true; i = 0;
                    await Task.Delay(500);
                    continue;
                }
                if (off) { Info?.Invoke("band 11: bluetooth is on"); off = false; clock.Restart(); }   // час повернення рахуємо звідси
                try
                {
                    var link = await OpenSerial(address, true, () => run != Volatile.Read(ref _run));
                    if (run != Volatile.Read(ref _run)) { _ = Task.Run(() => link.Dispose()); return; }
                    Info?.Invoke("band 11: back in " + clock.ElapsedMilliseconds / 1000.0 + " s, try " + i);
                    Use(link, address, name, run);
                    if (_serial != null) Restored?.Invoke();
                    return;
                }
                catch (Exception ex)
                {
                    if (i <= 5 || i % 10 == 0)
                    {
                        Info?.Invoke("band 11: reconnect " + i + ": " + SerialLink.Describe(ex));
                        try { await PairedAsync(address); } catch (Exception) { }
                    }
                }
                await Task.Delay(clock.ElapsedMilliseconds < 120000 ? 1000 : 5000);
            }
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

        /// <summary>Під час запуску браслета поруч не було: пробуємо далі, поки програма відкрита. Лише якщо він уже спарений як звичайний Bluetooth</summary>
        public async Task KeepTrying(ulong address, string name)
        {
            int run = Volatile.Read(ref _run);
            try
            {
                var (classic, le) = await PairedAsync(address);
                if (!classic || le && !PairedByUs(address)) return;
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

        /// <summary>Спарити як звичайний Bluetooth. З боку Windows погоджуємося самі, без її вікна</summary>
        async Task<bool> PairClassicAsync(ulong address)
        {
            using (var d = await BluetoothDevice.FromBluetoothAddressAsync(address))
            {
                if (d == null) return false;
                var custom = d.DeviceInformation.Pairing.Custom;
                TypedEventHandler<DeviceInformationCustomPairing, DevicePairingRequestedEventArgs> h = (c, a) => { Info?.Invoke("band 11: pair request " + a.PairingKind); a.Accept(); };
                custom.PairingRequested += h;
                try
                {
                    var r = await custom.PairAsync(DevicePairingKinds.ConfirmOnly | DevicePairingKinds.ConfirmPinMatch, DevicePairingProtectionLevel.Default);
                    Info?.Invoke("band 11: pair: " + r.Status + " used=" + r.ProtectionLevelUsed);
                    return r.Status == DevicePairingResultStatus.Paired || r.Status == DevicePairingResultStatus.AlreadyPaired;
                }
                finally { custom.PairingRequested -= h; }
            }
        }
    }
}
