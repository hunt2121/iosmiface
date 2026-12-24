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

    /// <summary>BLE: сервіс FE95, сповіщення з 0x5E, запис без відповіді в 0x5F.</summary>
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
        volatile bool _pairOnAuth;   // з'єднано без спарювання: браслет попросить його під час входу
        Task<bool> _pairing;
        bool _justPaired;
        volatile SerialLink _serial;
        int _gen;            // номер спроби підключення: нова спроба або «Скасувати» робить стару недійсною
        Task _active;        // остання спроба (щоб нова не йшла паралельно зі старою)

        public event Action<byte[]> Data;
        public event Action Disconnected;
        /// <summary>Windows сам відновив з'єднання (після короткого обриву).</summary>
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

        /// <summary>Якщо браслет уже спарений, спершу пробуємо наявне спарювання (без запиту на браслеті); не вийшло — спарюємо наново.</summary>
        /// <param name="repairIfUnreachable">ручне підключення: якщо зі старим спарюванням пристрій «недосяжний» — спарити наново.
        /// Після збою пристрій може забути спарювання, і тоді Windows зі старим не з'єднається, хоча браслет поруч.</param>
        public async Task ConnectAsync(ulong address, string name, bool repairIfUnreachable = false)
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
            var t = ConnectCore(address, name, repairIfUnreachable, gen);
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

        async Task ConnectCore(ulong address, string name, bool repairIfUnreachable, int gen)
        {
            Disconnect();
            var d0 = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
            if (gen != Volatile.Read(ref _gen)) { try { d0?.Dispose(); } catch (Exception) { } throw new OperationCanceledException(); }
            _dev = d0;
            if (_dev == null) throw new BandException(ErrorKind.NotConnected);
            await LogAdapter();
            Chk(gen);
            bool ready = false;
            // Band 11: спарюємося по BLE під час входу, а працюємо каналом Serial Port (чому — див. BleSerial.cs)
            if (System.Text.RegularExpressions.Regex.IsMatch(name ?? "", @"Band\s*11\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                bool fresh = _justPaired; _justPaired = false;
                if (_dev.DeviceInformation.Pairing.IsPaired)
                {
                    if (await OpenSerial(address, name, gen, fresh ? 3 : 2)) return;
                    // щойно спарилися або автопідключення: заново спарюватися немає сенсу
                    if (fresh || !repairIfUnreachable) throw new BandException(ErrorKind.NotConnected, "serial");
                }
                if (_dev == null) await Reopen(address, gen);   // після невдалого Serial Port
                await OpenDirect(address, gen);
                Info?.Invoke("connect: without pairing");
                ready = true;
            }
            else if (_dev.DeviceInformation.Pairing.IsPaired)
            {
                for (int attempt = 0; !ready; attempt++)
                {
                    try { await OpenGatt(gen, 12000); ready = true; Info?.Invoke("connect: using existing pairing"); }
                    catch (NoAnswerException ex) when (attempt == 0) { Info?.Invoke("connect existing pairing: " + ex.Message + " — reopening"); await Reopen(address, gen); }
                    catch (BandException be) when (be.Kind == ErrorKind.NotConnected && !repairIfUnreachable) { throw; }
                    catch (Exception ex) when (!(ex is OperationCanceledException)) { Info?.Invoke("connect existing pairing: " + ex.Message + " — pairing again"); break; }
                }
            }
            if (!ready)
            {
                await EnsurePaired(address, gen);
                Chk(gen);
                // лише журнал: стан одразу після спарювання (для розбору «unreachable»)
                try
                {
                    var pr = _dev?.DeviceInformation.Pairing;
                    Info?.Invoke("connect after pairing: link=" + _dev?.ConnectionStatus + " paired=" + pr?.IsPaired + " protection=" + pr?.ProtectionLevel);
                }
                catch (Exception) { }
                // Після нового спарювання запит GATT іноді зависає (Band 11: 73 с, хоча з'єднання є) або Windows ще не готовий (E_UNEXPECTED).
                // Відкриваємо пристрій заново з цим самим спарюванням: нове спарювання лише повторило б те саме
                for (int attempt = 0; ; attempt++)
                {
                    try { await OpenGatt(gen, attempt == 0 ? 20000 : 12000); break; }
                    catch (Exception ex) when (attempt < 2 && !(ex is OperationCanceledException))
                    {
                        Info?.Invoke("connect gatt: " + ex.Message + " — reopening");
                        await Reopen(address, gen);
                    }
                }
            }
            try
            {
                // одна GattSession на все з'єднання: якщо її загубити, Windows сам розриває «непотрібне» з'єднання
                if (_session == null)
                {
                    var gs = await GattSession.FromDeviceIdAsync(_dev.BluetoothDeviceId);
                    if (gen != Volatile.Read(ref _gen)) { try { gs.Dispose(); } catch (Exception) { } throw new OperationCanceledException(); }
                    _session = gs;
                }
                _session.MaintainConnection = true;
                _chunk = Math.Max(_session.MaxPduSize - 3, 20);
                _session.MaxPduSizeChanged += (gs, o) => { _chunk = Math.Max(gs.MaxPduSize - 3, 20); Info?.Invoke("connect packet: " + _chunk + " bytes"); };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { _chunk = 20; }
            Chk(gen);
            Info?.Invoke("connect packet: " + _chunk + " bytes");
            var me = _dev;
            _dev.ConnectionStatusChanged += (d, o) =>
            {
                if (!ReferenceEquals(me, _dev)) return;   // запізнілий сигнал попереднього браслета
                if (d.ConnectionStatus == BluetoothConnectionStatus.Disconnected) { ConnectedName = null; Disconnected?.Invoke(); }
                else if (d.ConnectionStatus == BluetoothConnectionStatus.Connected && _tx != null) { ConnectedName = d.Name; Restored?.Invoke(); }
            };
            ConnectedName = _dev.Name;
        }

        /// <summary>У журнал: що вміє Bluetooth-адаптер (для розбору збоїв: старі адаптери без LE Secure Connections)</summary>
        async Task LogAdapter()
        {
            try
            {
                var ad = await BluetoothAdapter.GetDefaultAsync();
                if (ad != null) Info?.Invoke("connect adapter: LE=" + ad.IsLowEnergySupported + " central=" + ad.IsCentralRoleSupported + " secureConnections=" + ad.AreLowEnergySecureConnectionsSupported);
            }
            catch (Exception) { }
        }

        /// <summary>Windows не відповів на запит GATT за відведений час</summary>
        sealed class NoAnswerException : BandException { public NoAnswerException(string what) : base(ErrorKind.NotConnected, "no answer: " + what) { } }

        static async Task<T> Limit<T>(IAsyncOperation<T> op, int ms, string what)
        {
            var t = op.AsTask();
            if (await Task.WhenAny(t, Task.Delay(ms)) == t) return await t;
            _ = t.ContinueWith(x => { var _ = x.Exception; }, TaskScheduler.Default);
            try { op.Cancel(); } catch (Exception) { }
            throw new NoAnswerException(what + ", " + ms / 1000 + " s");
        }

        /// <summary>З'єднання без спарювання Windows; наявне спарювання прибираємо</summary>
        async Task OpenDirect(ulong address, int gen)
        {
            Chk(gen);
            var pairing = _dev.DeviceInformation.Pairing;
            if (pairing.IsPaired)
            {
                var u = await pairing.UnpairAsync();
                Chk(gen);
                Info?.Invoke("connect unpair: " + u.Status);
                await Reopen(address, gen);
            }
            var gs = await GattSession.FromDeviceIdAsync(_dev.BluetoothDeviceId);
            if (gen != Volatile.Read(ref _gen)) { try { gs.Dispose(); } catch (Exception) { } throw new OperationCanceledException(); }
            gs.MaintainConnection = true;
            _session = gs;
            await OpenGatt(gen, 15000);
            _pairOnAuth = true;
        }

        /// <summary>Вхід почався без спарювання: браслет зараз попросить спаритися. Погоджуємося самі, без сповіщення Windows</summary>
        public void PairOnAuth()
        {
            if (_pairOnAuth && _pairing == null && _dev != null) _pairing = PairDuringAuth(_dev);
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
            if (!_pairOnAuth) return false;
            var p = _pairing;
            _justPaired = p != null && await Task.WhenAny(p, Task.Delay(15000)) == p && await p;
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
                    _serial = link; ConnectedName = name;
                    link.Start(b => { if (ReferenceEquals(_serial, link)) Data?.Invoke(b); }, () =>
                    {
                        if (!ReferenceEquals(_serial, link)) return;   // від'єдналися самі
                        _serial = null; ConnectedName = null;
                        link.Dispose();
                        Disconnected?.Invoke();
                    });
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

        /// <summary>Той самий пристрій із новим з'єднанням; спарювання не чіпаємо</summary>
        async Task Reopen(ulong address, int gen)
        {
            Chk(gen);
            Disconnect();
            await Task.Delay(1500);
            Chk(gen);
            var d = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
            if (gen != Volatile.Read(ref _gen)) { try { d?.Dispose(); } catch (Exception) { } throw new OperationCanceledException(); }
            _dev = d;
            if (_dev == null) throw new BandException(ErrorKind.NotConnected);
            Info?.Invoke("connect reopened: paired=" + _dev.DeviceInformation.Pairing.IsPaired + " link=" + _dev.ConnectionStatus);
        }

        async Task OpenGatt(int gen, int limitMs)
        {
            Chk(gen);
            if (_rx != null) { try { _rx.ValueChanged -= OnValue; } catch (Exception) { } }
            _rx = null; _tx = null;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var svc = await Limit(_dev.GetGattServicesForUuidAsync(Service, BluetoothCacheMode.Uncached), limitMs, "services");
            sw.Stop();
            Chk(gen);
            // браслета просто немає поруч — це не привід чіпати спарювання
            if (svc.Status != GattCommunicationStatus.Success)
            {
                // лише журнал: чому саме не вийшло (статус, протокольна помилка GATT, скільки тривав запит, стан з'єднання)
                string pe = "-";
                try { pe = svc.ProtocolError.HasValue ? "0x" + svc.ProtocolError.Value.ToString("X2") : "-"; } catch (Exception) { }
                Info?.Invoke("connect gatt services: status=" + svc.Status + " protocolError=" + pe + " time=" + sw.ElapsedMilliseconds + " ms link=" + _dev.ConnectionStatus);
            }
            if (svc.Status == GattCommunicationStatus.Unreachable) throw new BandException(ErrorKind.NotConnected, "unreachable");
            if (svc.Status != GattCommunicationStatus.Success || svc.Services.Count == 0) throw new BandException(ErrorKind.CharacteristicNotFound);
            var s = svc.Services[0];
            var rx = await Limit(s.GetCharacteristicsForUuidAsync(RxUuid, BluetoothCacheMode.Uncached), limitMs, "rx");
            var tx = await Limit(s.GetCharacteristicsForUuidAsync(TxUuid, BluetoothCacheMode.Uncached), limitMs, "tx");
            Chk(gen);
            if (rx.Characteristics.Count == 0 || tx.Characteristics.Count == 0) throw new BandException(ErrorKind.CharacteristicNotFound);
            _rx = rx.Characteristics[0];
            _rx.ValueChanged += OnValue;
            var st = await Limit(_rx.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify), limitMs, "notify");
            Chk(gen);
            if (st != GattCommunicationStatus.Success) throw new InvalidOperationException("notify: " + st);   // зазвичай — застаріле спарювання
            _tx = tx.Characteristics[0];
        }

        /// <summary>
        /// Зв'язування на рівні BLE (LE Secure Connections, Just Works) — те саме, що робить Mi Fitness.
        /// Браслет у цей момент показує запит «підключити новий пристрій».
        /// </summary>
        async Task EnsurePaired(ulong address, int gen)
        {
            Chk(gen);
            var pairing = _dev.DeviceInformation.Pairing;
            Info?.Invoke("connect pairing: paired=" + pairing.IsPaired + " canPair=" + pairing.CanPair);
            if (pairing.IsPaired)
            {
                // Застаріле зв'язування (браслет міг бути скинутий) — забуваємо його й зв'язуємо наново
                var u = await pairing.UnpairAsync();
                Chk(gen);
                Info?.Invoke("connect unpair: " + u.Status);
                try { _dev.Dispose(); } catch (Exception) { }
                var d1 = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
                if (gen != Volatile.Read(ref _gen)) { try { d1?.Dispose(); } catch (Exception) { } throw new OperationCanceledException(); }
                _dev = d1;
                if (_dev == null) throw new BandException(ErrorKind.NotConnected);
                pairing = _dev.DeviceInformation.Pairing;
            }
            // Спершу відкриваємо справжнє GATT-з'єднання: зв'язування має відбутися на живому каналі
            var probe = await _dev.GetGattServicesAsync(BluetoothCacheMode.Uncached);
            Chk(gen);
            Info?.Invoke("connect link: " + probe.Status + " status=" + _dev.ConnectionStatus);
            GattSession gs0 = null;
            try { gs0 = await GattSession.FromDeviceIdAsync(_dev.BluetoothDeviceId); gs0.MaintainConnection = true; } catch (Exception) { }
            if (gen != Volatile.Read(ref _gen)) { try { gs0?.Dispose(); } catch (Exception) { } throw new OperationCanceledException(); }
            if (gs0 != null) _session = gs0;
            if (!pairing.CanPair) throw new InvalidOperationException("Pairing is not supported");
            var custom = pairing.Custom;
            TypedEventHandler<DeviceInformationCustomPairing, DevicePairingRequestedEventArgs> h = (s, a) =>
            {
                Info?.Invoke("connect pair request: " + a.PairingKind);
                a.Accept();
            };
            custom.PairingRequested += h;
            try
            {
                foreach (var level in new[] { DevicePairingProtectionLevel.Encryption, DevicePairingProtectionLevel.EncryptionAndAuthentication })
                {
                    var r = await custom.PairAsync(DevicePairingKinds.ConfirmOnly, level);
                    Chk(gen);
                    Info?.Invoke("connect pair(" + level + "): " + r.Status + " used=" + r.ProtectionLevelUsed);
                    if (r.Status == DevicePairingResultStatus.Paired && r.ProtectionLevelUsed != DevicePairingProtectionLevel.None) return;
                    // Старі адаптери (Bluetooth 4.0) звітують «зв'язано, рівень None», а суворіший рівень не вміють узагалі.
                    // Браслет із таким з'єднанням працює (перевірено), тож продовжуємо.
                    if (r.Status == DevicePairingResultStatus.Paired && level == DevicePairingProtectionLevel.Encryption)
                    {
                        Info?.Invoke("connect pair: level None reported, continuing");
                        return;
                    }
                    if (r.Status == DevicePairingResultStatus.Paired || r.Status == DevicePairingResultStatus.AlreadyPaired)
                    {
                        // «зв'язано» без шифрування — скидаємо й пробуємо суворіший рівень
                        await pairing.UnpairAsync();
                        await Task.Delay(500);
                        Chk(gen);
                        continue;
                    }
                    throw new InvalidOperationException("Pairing: " + r.Status);
                }
            }
            finally { custom.PairingRequested -= h; }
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
            _session = null; _dev = null; _rx = null; _tx = null; ConnectedName = null; _pairOnAuth = false; _pairing = null;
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
