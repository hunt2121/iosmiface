using System;
using Windows.Foundation;
using System.Collections.Generic;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using System.Threading;
using BandFace.Protocol;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace BandFace
{
    sealed class FoundBand
    {
        public string Name; public ulong Address; public short Rssi;
        public override string ToString() => Name;
    }

    /// <summary>Зв'язок із браслетом. BLE (сервіс FE95, сповіщення з 0x5E, запис у 0x5F) — лише для першого входу зі спарюванням,
    /// далі все йде каналом Serial Port (чому — див. BleSerial.cs).</summary>
    sealed class BleTransport : IBandTransport
    {
        static readonly Guid Service = Guid.Parse("0000fe95-0000-1000-8000-00805f9b34fb");
        static readonly Guid RxUuid = Guid.Parse("0000005e-0000-1000-8000-00805f9b34fb");
        static readonly Guid TxUuid = Guid.Parse("0000005f-0000-1000-8000-00805f9b34fb");

        BluetoothLEDevice _dev;
        GattSession _session;
        GattCharacteristic _rx, _tx;
        BluetoothLEAdvertisementWatcher _watcher;
        SemaphoreSlim _writeLock = new SemaphoreSlim(1, 1);
        int _chunk = 20;
        Task<bool> _pairing;            // спарювання, що йде під час входу
        ulong _justPaired;              // адреса браслета, що спарився щойно
        volatile SerialLink _serial;
        int _life;                      // змінюється з кожним «Від'єднати»: відновлення старого з'єднання припиняється
        int _gen;            // номер спроби підключення: нова спроба або «Скасувати» робить стару недійсною
        Task _active;        // остання спроба (щоб нова не йшла паралельно зі старою)

        public event Action<byte[]> Data;
        public event Action Disconnected;
        /// <summary>З'єднання відновлено після обриву (браслет відходив далеко).</summary>
        public event Action Restored;
        public event Action<string> Info;
        public string ConnectedName { get; private set; }
        public bool IsConnected => _serial != null || _tx != null && _dev != null && _dev.ConnectionStatus == BluetoothConnectionStatus.Connected;

        public void StartScan(Action<FoundBand> found)
        {
            StopScan();
            _watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
            _watcher.Received += (w, a) =>
            {
                var name = a.Advertisement.LocalName;
                if (string.IsNullOrEmpty(name)) return;
                bool ours = a.Advertisement.ServiceUuids.Contains(Service)
                    || name.IndexOf("Band", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Xiaomi", StringComparison.OrdinalIgnoreCase) >= 0;
                if (ours) found(new FoundBand { Name = name, Address = a.BluetoothAddress, Rssi = a.RawSignalStrengthInDBm });
            };
            _watcher.Start();
        }

        public void StopScan()
        {
            try { _watcher?.Stop(); } catch (Exception) { }
            _watcher = null;
        }

        /// <summary>Спарений браслет — одразу Serial Port. Неспарений — BLE: під час входу він спарюється (LeaveBleAfterKey), і вхід повторюється.</summary>
        /// <param name="repair">спарений браслет не відповідає — спарити наново (браслет попросить підтвердження); false — лише помилка</param>
        public async Task ConnectAsync(ulong address, string name, bool repair = false)
        {
            int gen = Interlocked.Increment(ref _gen);
            var prev = _active;
            if (prev != null && !prev.IsCompleted)
            {
                // Windows не вміє перервати виклик спарювання/GATT: стара спроба доробляє у фоні й після цього нічого не робить.
                // Нову запускаємо після неї (не довше 10 с), щоб вони не змагались за один пристрій.
                Info?.Invoke("connect: waiting for the previous attempt");
                await Task.WhenAny(prev, Task.Delay(10000));
                Chk(gen);
            }
            var t = ConnectCore(address, name, repair, gen);
            _active = t.ContinueWith(_ => { }, TaskContinuationOptions.ExecuteSynchronously);
            try { await t; }
            catch (Exception)
            {
                // невдала спроба не тримає браслет: поки Windows із ним з'єднаний, у пошуку його не видно
                if (gen == Volatile.Read(ref _gen)) Disconnect();
                throw;
            }
        }

        /// <summary>«Скасувати»: поточна спроба стає недійсною й нічого більше не робить (спарювання, GATT, статус).</summary>
        public void CancelConnect() { Interlocked.Increment(ref _gen); }

        void Chk(int gen) { if (gen != Volatile.Read(ref _gen)) throw new OperationCanceledException(); }

        async Task ConnectCore(ulong address, string name, bool repair, int gen)
        {
            Disconnect();
            bool fresh = _justPaired == address; _justPaired = 0;
            await OpenDevice(address, gen);
            if (_dev.DeviceInformation.Pairing.IsPaired)
            {
                if (await OpenSerial(address, name, gen, fresh || !repair ? 3 : 2)) return;
                // спарювання не стираємо без потреби: нове просить підтвердження на браслеті
                if (fresh || !repair) throw new BandException(ErrorKind.NotConnected, "serial");
                await OpenDevice(address, gen);
                var u = await _dev.DeviceInformation.Pairing.UnpairAsync();
                Chk(gen);
                Info?.Invoke("connect unpair: " + u.Status);
                Disconnect();
                await Task.Delay(1500);
                await OpenDevice(address, gen);
            }
            var gs = await GattSession.FromDeviceIdAsync(_dev.BluetoothDeviceId);
            if (gen != Volatile.Read(ref _gen)) { try { gs.Dispose(); } catch (Exception) { } throw new OperationCanceledException(); }
            gs.MaintainConnection = true;
            _session = gs;
            await OpenGatt(gen);
            _chunk = Math.Max(gs.MaxPduSize - 3, 20);
            var me = _dev;
            me.ConnectionStatusChanged += (d, o) =>
            {
                if (ReferenceEquals(me, _dev) && d.ConnectionStatus == BluetoothConnectionStatus.Disconnected) { Disconnect(); Disconnected?.Invoke(); }
            };
            ConnectedName = me.Name;
            Info?.Invoke("connect: pairing over BLE");
        }

        async Task OpenDevice(ulong address, int gen)
        {
            Chk(gen);
            var d = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
            if (gen != Volatile.Read(ref _gen)) { try { d?.Dispose(); } catch (Exception) { } throw new OperationCanceledException(); }
            _dev = d ?? throw new BandException(ErrorKind.NotConnected);
        }

        static async Task<T> Limit<T>(IAsyncOperation<T> op, string what)
        {
            var t = op.AsTask();
            if (await Task.WhenAny(t, Task.Delay(15000)) == t) return await t;
            _ = t.ContinueWith(x => { var _ = x.Exception; }, TaskScheduler.Default);
            try { op.Cancel(); } catch (Exception) { }
            throw new BandException(ErrorKind.NotConnected, "no answer: " + what);
        }

        /// <summary>Вхід почався без спарювання: браслет зараз попросить спаритися. Погоджуємося самі, без сповіщення Windows</summary>
        public void PairOnAuth()
        {
            if (_pairing == null && _dev != null) _pairing = PairDuringAuth(_dev);
        }

        async Task<bool> PairDuringAuth(BluetoothLEDevice dev)
        {
            try
            {
                await Task.Delay(300);   // спершу має піти перша команда входу
                if (!ReferenceEquals(dev, _dev)) return false;
                var custom = dev.DeviceInformation.Pairing.Custom;
                TypedEventHandler<DeviceInformationCustomPairing, DevicePairingRequestedEventArgs> h = (s, a) => { Info?.Invoke("auth pair request: " + a.PairingKind); a.Accept(); };
                custom.PairingRequested += h;
                try
                {
                    var r = await custom.PairAsync(DevicePairingKinds.ConfirmOnly, DevicePairingProtectionLevel.Encryption);
                    Info?.Invoke("auth pair: " + r.Status + " used=" + r.ProtectionLevelUsed);
                    return r.Status == DevicePairingResultStatus.Paired || r.Status == DevicePairingResultStatus.AlreadyPaired;
                }
                finally { custom.PairingRequested -= h; }
            }
            catch (Exception ex) { Info?.Invoke("auth pair: " + ex.Message); return false; }
        }

        /// <summary>Браслет прийняв ключ і спарився: BLE далі не потрібен, вхід повторюється каналом Serial Port. false — канал не міняємо</summary>
        public async Task<bool> LeaveBleAfterKey()
        {
            if (_serial != null) return false;
            var p = _pairing;
            ulong address = _dev?.BluetoothAddress ?? 0;
            _justPaired = p != null && await Task.WhenAny(p, Task.Delay(15000)) == p && await p ? address : 0;
            Info?.Invoke("auth: key accepted, moving to the serial port");
            Disconnect();
            return true;
        }

        async Task<bool> OpenSerial(ulong address, string name, int gen, int attempts)
        {
            Disconnect();   // BLE не тримаємо
            for (int i = 1; i <= attempts; i++)
            {
                await Task.Delay(i == 1 ? 700 : 2000);
                Chk(gen);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    var link = await SerialLink.OpenAsync(address, 12000);
                    if (gen != Volatile.Read(ref _gen)) { link.Dispose(); throw new OperationCanceledException(); }
                    Use(link, address, name);
                    Info?.Invoke("connect: serial port, " + sw.ElapsedMilliseconds + " ms");
                    return true;
                }
                catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    var se = ex as System.Net.Sockets.SocketException;
                    Info?.Invoke("connect serial " + i + "/" + attempts + ": " + (se != null ? se.ErrorCode + " " : "") + ex.Message + " (" + sw.ElapsedMilliseconds + " ms)");
                }
            }
            return false;
        }

        void Use(SerialLink link, ulong address, string name)
        {
            _serial = link; ConnectedName = name;
            int life = Volatile.Read(ref _life);
            link.Start(b => { if (ReferenceEquals(_serial, link)) Data?.Invoke(b); }, why =>
            {
                if (!ReferenceEquals(_serial, link)) return;   // від'єдналися самі
                _serial = null; ConnectedName = null;
                link.Dispose();
                Info?.Invoke("serial lost: " + why);
                Disconnected?.Invoke();
                _ = RestoreAsync(address, name, life);
            });
        }

        /// <summary>Обрив не з нашого боку: пробуємо з'єднатися знову, доки не вийде або доки не від'єднають чи не підключать інший браслет</summary>
        async Task RestoreAsync(ulong address, string name, int life)
        {
            while (true)
            {
                await Task.Delay(8000).ConfigureAwait(false);
                if (life != Volatile.Read(ref _life)) return;
                SerialLink link;
                try { link = await SerialLink.OpenAsync(address, 12000).ConfigureAwait(false); } catch (Exception) { continue; }
                if (life != Volatile.Read(ref _life)) { link.Dispose(); return; }
                Use(link, address, name);
                Restored?.Invoke();
                return;
            }
        }

        async Task OpenGatt(int gen)
        {
            var svc = await Limit(_dev.GetGattServicesForUuidAsync(Service, BluetoothCacheMode.Uncached), "services");
            Chk(gen);
            if (svc.Status == GattCommunicationStatus.Unreachable) throw new BandException(ErrorKind.NotConnected, "unreachable");
            if (svc.Status != GattCommunicationStatus.Success || svc.Services.Count == 0) throw new BandException(ErrorKind.CharacteristicNotFound);
            var s = svc.Services[0];
            var rx = await Limit(s.GetCharacteristicsForUuidAsync(RxUuid, BluetoothCacheMode.Uncached), "rx");
            var tx = await Limit(s.GetCharacteristicsForUuidAsync(TxUuid, BluetoothCacheMode.Uncached), "tx");
            Chk(gen);
            if (rx.Characteristics.Count == 0 || tx.Characteristics.Count == 0) throw new BandException(ErrorKind.CharacteristicNotFound);
            _rx = rx.Characteristics[0];
            _rx.ValueChanged += OnValue;
            var st = await Limit(_rx.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify), "notify");
            Chk(gen);
            if (st != GattCommunicationStatus.Success) throw new BandException(ErrorKind.NotConnected, "notify: " + st);
            _tx = tx.Characteristics[0];
        }

        void OnValue(GattCharacteristic c, GattValueChangedEventArgs e)
        {
            var r = DataReader.FromBuffer(e.CharacteristicValue);
            var b = new byte[e.CharacteristicValue.Length];
            r.ReadBytes(b);
            Data?.Invoke(b);
        }

        public void Disconnect()
        {
            // Поля обнуляємо одразу, а Dispose (його WinRT може чекати на незавершену операцію й вішати UI) — у фоні.
            var rx = _rx; var ses = _session; var dev = _dev;
            _session = null; _dev = null; _rx = null; _tx = null; ConnectedName = null; _pairing = null; _chunk = 20;
            Interlocked.Increment(ref _life);
            _writeLock = new SemaphoreSlim(1, 1);   // завислий запис старого з'єднання не тримає нове
            var serial = _serial; _serial = null;
            if (serial != null) Task.Run(() => serial.Dispose());
            if (rx == null && ses == null && dev == null) return;
            Task.Run(() =>
            {
                try { if (rx != null) rx.ValueChanged -= OnValue; } catch (Exception) { }
                try { ses?.Dispose(); } catch (Exception) { }
                try { dev?.Dispose(); } catch (Exception) { }
            });
        }

        public async Task WriteAsync(byte[] frame)
        {
            var serial = _serial;
            if (serial != null)
            {
                try { await serial.WriteAsync(frame).ConfigureAwait(false); return; }
                catch (Exception ex) { throw new BandException(ErrorKind.Disconnected, "serial: " + ex.Message); }
            }
            var tx = _tx; var gate = _writeLock;
            if (tx == null) throw new BandException(ErrorKind.NotConnected);
            await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                for (int off = 0; off < frame.Length; off += _chunk)
                {
                    int n = Math.Min(_chunk, frame.Length - off);
                    var part = new byte[n];
                    System.Buffer.BlockCopy(frame, off, part, 0, n);
                    var st = await tx.WriteValueAsync(part.AsBuffer(), GattWriteOption.WriteWithoutResponse);
                    if (st != GattCommunicationStatus.Success) throw new BandException(ErrorKind.Disconnected, "write");
                }
            }
            finally { gate.Release(); }
        }
    }
}
