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
        readonly SemaphoreSlim _writeLock = new SemaphoreSlim(1, 1);
        int _chunk = 20;
        volatile BandSession _step;    // сесія першого кроку спарювання: дані йдуть їй
        volatile IDisposable _serial;  // канал другого кроку: закрити, якщо скасували
        int _gen;            // номер спроби підключення: нова спроба або «Скасувати» робить стару недійсною
        Task _active;        // остання спроба (щоб нова не йшла паралельно зі старою)

        public event Action<byte[]> Data;
        public event Action Disconnected;
        /// <summary>Windows сам відновив з'єднання (після короткого обриву).</summary>
        public event Action Restored;
        public event Action<string> Info;
        public string ConnectedName { get; private set; }
        public bool IsConnected => _tx != null && _dev != null && _dev.ConnectionStatus == BluetoothConnectionStatus.Connected;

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

        /// <param name="reusePairing">Автопідключення: якщо браслет уже спарений, спершу пробуємо наявне спарювання
        /// (без запиту на браслеті); не вийшло — спарюємо наново, як під час ручного підключення.</param>
        /// <param name="repairIfUnreachable">ручне підключення: якщо зі старим спарюванням пристрій «недосяжний» — спарити наново.
        /// Після збою пристрій може забути спарювання, і тоді Windows зі старим не з'єднається, хоча браслет поруч.</param>
        /// <param name="plan">нове спарювання зі входом і Serial Port (див. SerialPairing.cs); null — лише BLE</param>
        public async Task ConnectAsync(ulong address, bool reusePairing = false, bool repairIfUnreachable = false, PairingPlan plan = null)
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
            var t = ConnectCore(address, reusePairing, repairIfUnreachable, plan, gen);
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

        async Task ConnectCore(ulong address, bool reusePairing, bool repairIfUnreachable, PairingPlan plan, int gen)
        {
            Disconnect();
            var d0 = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
            if (gen != Volatile.Read(ref _gen)) { try { d0?.Dispose(); } catch (Exception) { } throw new OperationCanceledException(); }
            _dev = d0;
            if (_dev == null) throw new BandException(ErrorKind.NotConnected);
            await LogAdapter();
            Chk(gen);
            bool ready = false;
            if (plan != null && plan.Done && _dev.DeviceInformation.Pairing.IsPaired)
            {
                plan.Paired();
                await OpenGattPatiently(address, gen);
                ready = true;
                Info?.Invoke("connect: using finished pairing");
            }
            else if (reusePairing && _dev.DeviceInformation.Pairing.IsPaired)
            {
                try { await OpenGatt(gen); ready = true; Info?.Invoke("connect: using existing pairing"); }
                catch (BandException be) when (be.Kind == ErrorKind.NotConnected && !repairIfUnreachable) { throw; }
                catch (Exception ex) when (!(ex is OperationCanceledException)) { Info?.Invoke("connect existing pairing: " + ex.Message + " — pairing again"); }
            }
            if (!ready)
            {
                if (plan == null) await EnsurePaired(address, gen);
                else
                {
                    await StartPairing(address, plan, gen);
                    await SerialLink.FinishPairingAsync(address, plan, () => Chk(gen), l => _serial = l, m => Info?.Invoke(m));
                    plan.Finished();
                    Chk(gen);
                    plan.Paired();
                    await CloseAfterPairing(address, gen);
                }
                Chk(gen);
                // лише журнал: стан одразу після спарювання (для розбору «unreachable»)
                try
                {
                    var pr = _dev?.DeviceInformation.Pairing;
                    Info?.Invoke("connect after pairing: link=" + _dev?.ConnectionStatus + " paired=" + pr?.IsPaired + " protection=" + pr?.ProtectionLevel);
                }
                catch (Exception) { }
                // Одразу після нового спарювання Windows іноді ще не готовий (E_UNEXPECTED) — одна повторна спроба
                try { if (plan == null) await OpenGatt(gen); else await OpenGattPatiently(address, gen); }
                catch (Exception ex) when (!(ex is BandException) && !(ex is OperationCanceledException))
                {
                    Info?.Invoke("connect gatt: " + ex.Message + " — retrying");
                    await Task.Delay(1500);
                    Chk(gen);
                    await OpenGatt(gen);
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

        async Task OpenGatt(int gen)
        {
            Chk(gen);
            if (_rx != null) { try { _rx.ValueChanged -= OnValue; } catch (Exception) { } }
            _rx = null; _tx = null;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var svc = await _dev.GetGattServicesForUuidAsync(Service, BluetoothCacheMode.Uncached);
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
            var rx = await s.GetCharacteristicsForUuidAsync(RxUuid, BluetoothCacheMode.Uncached);
            var tx = await s.GetCharacteristicsForUuidAsync(TxUuid, BluetoothCacheMode.Uncached);
            Chk(gen);
            if (rx.Characteristics.Count == 0 || tx.Characteristics.Count == 0) throw new BandException(ErrorKind.CharacteristicNotFound);
            _rx = rx.Characteristics[0];
            _rx.ValueChanged += OnValue;
            var st = await _rx.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify);
            Chk(gen);
            if (st != GattCommunicationStatus.Success) throw new InvalidOperationException("notify: " + st);   // зазвичай — застаріле спарювання
            // як iPhone: сповіщення увімкнено на обох каналах
            try
            {
                var st2 = await tx.Characteristics[0].WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify);
                if (st2 != GattCommunicationStatus.Success) Info?.Invoke("connect notify 5F: " + st2);
            }
            catch (Exception ex) { Info?.Invoke("connect notify 5F: " + ex.Message); }
            Chk(gen);
            _tx = tx.Characteristics[0];
        }

        /// <summary>Після спарювання (рішення автора): закриваємо все повністю, 3 с чекаємо, далі лише BLE</summary>
        async Task CloseAfterPairing(ulong address, int gen)
        {
            Disconnect();
            await Task.Delay(3000);
            Chk(gen);
            var d = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
            if (gen != Volatile.Read(ref _gen)) { try { d?.Dispose(); } catch (Exception) { } throw new OperationCanceledException(); }
            _dev = d;
            if (_dev == null) throw new BandException(ErrorKind.NotConnected);
            // Windows сама може ще тримати старий зв'язок (до 30 с після спарювання): тоді спрацює одна з наступних спроб OpenGattPatiently
            Info?.Invoke("pairing: closed, opening ble, old link " + (d.ConnectionStatus == BluetoothConnectionStatus.Connected ? "still held by Windows" : "gone"));
        }

        /// <summary>По BLE із завершеним спарюванням: три спроби, спарювання не чіпаємо</summary>
        async Task OpenGattPatiently(ulong address, int gen)
        {
            for (int i = 1; ; i++)
            {
                try { await OpenGatt(gen); return; }
                catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    Info?.Invoke("connect ble " + i + "/3: " + ex.Message);
                    Chk(gen);
                    if (i == 3) throw new BandException(ErrorKind.NotConnected, "ble");
                }
                await Reopen(address, gen);
            }
        }

        async Task Reopen(ulong address, int gen)
        {
            Disconnect();
            await Task.Delay(1500);
            Chk(gen);
            var d = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
            if (gen != Volatile.Read(ref _gen)) { try { d?.Dispose(); } catch (Exception) { } throw new OperationCanceledException(); }
            _dev = d;
            if (_dev == null) throw new BandException(ErrorKind.NotConnected);
        }

        /// <summary>Перший крок спарювання (див. SerialPairing.cs): з'єднання без спарювання, команда входу, і на ній — спарювання</summary>
        async Task StartPairing(ulong address, PairingPlan plan, int gen)
        {
            if (_dev.DeviceInformation.Pairing.IsPaired)
            {
                Info?.Invoke("connect unpair: " + (await _dev.DeviceInformation.Pairing.UnpairAsync()).Status);
                Chk(gen);
                await Reopen(address, gen);
            }
            var gs = await GattSession.FromDeviceIdAsync(_dev.BluetoothDeviceId);
            if (gen != Volatile.Read(ref _gen)) { try { gs.Dispose(); } catch (Exception) { } throw new OperationCanceledException(); }
            gs.MaintainConnection = true;
            _session = gs;
            await OpenGatt(gen);
            _chunk = Math.Max(gs.MaxPduSize - 3, 20);
            var dev = _dev;
            Task<bool> pairing = null; bool accepted = false, paired = false;
            async Task<bool> Paired() => pairing != null && await Task.WhenAny(pairing, Task.Delay(15000)) == pairing && await pairing;
            var s = plan.Session(this, () => pairing = PairDuringAuth(dev), async () =>
            {
                accepted = true;
                paired = await Paired();
                return true;   // далі — Serial Port
            });
            TypedEventHandler<BluetoothLEDevice, object> lost = (d, o) => { if (d.ConnectionStatus == BluetoothConnectionStatus.Disconnected) s.ConnectionLost(); };
            dev.ConnectionStatusChanged += lost;
            _step = s;
            try
            {
                await s.OpenAsync();
                await plan.Login(s);
            }
            catch (BandException) when (accepted) { }   // так і має бути: вхід завершується через Serial Port
            catch (BandException e) when (e.Kind == ErrorKind.AuthKeyMismatch)
            {
                // Під час спарювання ця відповідь буває хибною: за мить той самий ключ підходить (Band 10, 24 грудня, 12:59 і 13:46).
                // Справжня перевірка ключа — через Serial Port
                Info?.Invoke("pairing: key answer ignored, checking over the serial port");
                paired = await Paired();
            }
            finally { _step = null; try { dev.ConnectionStatusChanged -= lost; } catch (Exception) { } s.Dispose(); }
            Chk(gen);
            Disconnect();
            if (!paired) throw new BandException(ErrorKind.NotConnected, "pairing");
        }

        /// <summary>Браслет зараз попросить спаритися. Погоджуємося самі, без вікна Windows</summary>
        async Task<bool> PairDuringAuth(BluetoothLEDevice dev)
        {
            try
            {
                await Task.Delay(300);   // спершу має піти перша команда входу
                if (!ReferenceEquals(dev, _dev)) return false;
                var custom = dev.DeviceInformation.Pairing.Custom;
                TypedEventHandler<DeviceInformationCustomPairing, DevicePairingRequestedEventArgs> h = (c, a) => { Info?.Invoke("auth pair request: " + a.PairingKind); a.Accept(); };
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
            var step = _step;
            if (step != null) step.Receive(b); else Data?.Invoke(b);
        }

        public void Disconnect()
        {
            _step?.ConnectionLost();
            _serial?.Dispose();
            // Поля обнуляємо одразу, а Dispose (його WinRT може чекати на незавершену операцію й вішати UI) — у фоні.
            var rx = _rx; var ses = _session; var dev = _dev;
            _session = null; _dev = null; _rx = null; _tx = null; ConnectedName = null;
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
            var tx = _tx;
            if (tx == null) throw new BandException(ErrorKind.NotConnected);
            await _writeLock.WaitAsync().ConfigureAwait(false);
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
            finally { _writeLock.Release(); }
        }
    }
}
