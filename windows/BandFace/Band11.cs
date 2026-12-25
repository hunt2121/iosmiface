// SPDX-License-Identifier: MIT
// Band 11 у Windows працює каналом Serial Port: по BLE Windows після спарювання зависає (журнали 24 грудня).
// 1) спарювання — лише як звичайний Bluetooth, один раз; запису BLE у Windows бути не повинно, інакше вона сама тримає другий зв'язок;
// 2) підключення: Serial Port, запит версії, вхід; команди ті самі, що й по BLE. Сесія відкрита, доки є канал,
//    «сесію завершено» браслету не надсилаємо — лише закриваємо канал;
// 3) після обриву дзвонить браслет, а не ми: у його записі пульта (HID, служба 1124) HIDReconnectInitiate = 1, а на наші виклики він не відповідає
//    (журнали 25 грудня). Поки ноутбук сам викликає або слухає BLE, він може пропустити цей дзвінок, тому чекаємо мовчки.
//    Щойно звичайний зв'язок з'явився — одразу відкриваємо Serial Port через нього. Зрідка викликаємо й самі. Спарювання не чіпаємо.
// Інші браслети сюди не потрапляють (BandRoute): у них лише BLE з Ble.cs.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using BandFace.Protocol;
using Windows.Devices.Bluetooth;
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
                var link = await TrySerial(address, gen);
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
                var link = await TrySerial(address, gen);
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

        async Task<SerialLink> TrySerial(ulong address, int gen)
        {
            var clock = Stopwatch.StartNew();
            try
            {
                var link = await OpenSerial(address);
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
        async Task<SerialLink> OpenSerial(ulong address)
        {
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

        [DllImport("bluetoothapis.dll")] static extern bool BluetoothIsConnectable(IntPtr radio);
        [DllImport("bluetoothapis.dll", SetLastError = true)] static extern bool BluetoothEnableIncomingConnections(IntPtr radio, bool enabled);

        /// <summary>Чи приймає Windows дзвінки спарених пристроїв; якщо ні — дозволяємо. true — дозволили ми, після очікування повертаємо, як було</summary>
        bool AllowCalls()
        {
            try
            {
                if (BluetoothIsConnectable(IntPtr.Zero)) return false;
                bool ok = BluetoothEnableIncomingConnections(IntPtr.Zero, true);
                Info?.Invoke("band 11: incoming calls were off, allowed=" + ok);
                return ok;
            }
            catch (Exception ex) { Info?.Invoke("band 11: incoming calls: " + ex.Message); return false; }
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

        const int ListenMs = 15000;

        /// <summary>Обрив не з нашого боку або браслета ще немає поруч: мовчки чекаємо, поки він приєднається сам, і тоді одразу відкриваємо Serial Port.
        /// Раз на 15 с викликаємо й самі (близько 5 с), доки не під'єднаємося або не від'єднають</summary>
        async Task RestoreSerial(ulong address, string name, int run)
        {
            var clock = Stopwatch.StartNew(); var quiet = Stopwatch.StartNew();
            bool off = false, up = false, allowed = false; int calls = 0, tries = 0;
            BluetoothDevice dev = null;
            Info?.Invoke("band 11: waiting for its call");
            try
            {
                while (run == Volatile.Read(ref _run))
                {
                    if (!await BluetoothOn())
                    {
                        if (!off) Info?.Invoke("band 11: bluetooth is off");
                        off = true; up = false; dev?.Dispose(); dev = null;
                        await Task.Delay(500);
                        continue;
                    }
                    if (off) { Info?.Invoke("band 11: bluetooth is on"); off = false; clock.Restart(); quiet.Restart(); }   // час повернення рахуємо звідси
                    if (dev == null)
                    {
                        try { dev = await BluetoothDevice.FromBluetoothAddressAsync(address); } catch (Exception) { }
                        allowed |= AllowCalls();
                    }
                    bool now = dev != null && dev.ConnectionStatus == BluetoothConnectionStatus.Connected;
                    if (now != up)
                    {
                        up = now; tries = 0;
                        Info?.Invoke("band 11: classic link " + (up ? "up" : "down") + ", " + clock.ElapsedMilliseconds / 1000.0 + " s");
                        if (!up) quiet.Restart();
                    }
                    bool call = !up && quiet.ElapsedMilliseconds >= ListenMs;
                    if (call || up && tries < 5)
                    {
                        if (up) tries++; else calls++;
                        try
                        {
                            var link = await OpenSerial(address);
                            if (run != Volatile.Read(ref _run)) { _ = Task.Run(() => link.Dispose()); return; }
                            Info?.Invoke("band 11: back in " + clock.ElapsedMilliseconds / 1000.0 + " s, " + (call ? "our call " + calls : "its call, try " + tries));
                            Use(link, address, name, run);
                            if (_serial != null) Restored?.Invoke();
                            return;
                        }
                        catch (Exception ex)
                        {
                            if (up || calls <= 5 || calls % 10 == 0) Info?.Invoke("band 11: " + (up ? "link is up, serial port " + tries : "our call " + calls) + ": " + SerialLink.Describe(ex));
                        }
                        quiet.Restart();
                    }
                    await Task.Delay(200);
                }
            }
            finally
            {
                dev?.Dispose();
                if (allowed) try { BluetoothEnableIncomingConnections(IntPtr.Zero, false); } catch (Exception) { }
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
