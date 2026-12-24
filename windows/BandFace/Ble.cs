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
        volatile SerialLink _link;     // робочий канал Serial Port; null — працюємо по BLE
        int _gen;            // номер спроби підключення: нова спроба або «Скасувати» робить стару недійсною
        Task _active;        // остання спроба (щоб нова не йшла паралельно зі старою)

        public event Action<byte[]> Data;
        public event Action Disconnected;
        /// <summary>Windows сам відновив з'єднання (після короткого обриву).</summary>
        public event Action Restored;
        public event Action<string> Info;
        public string ConnectedName { get; private set; }
        public bool IsConnected => _link != null || _tx != null && _dev != null && _dev.ConnectionStatus == BluetoothConnectionStatus.Connected;

        public void StartScan(Action<FoundBand> found)
        {
            StopScan();
            _watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
            _watcher.Received += (w, a) =>
            {
                var name = a.Advertisement.LocalName;
                if (string.IsNullOrEmpty(name)) return;
                bool ours = a.Advertisement.ServiceUuids.Contains(Service) || LooksOurs(name);
                if (ours) found(new FoundBand { Name = name, Address = a.BluetoothAddress, Rssi = a.RawSignalStrengthInDBm });
            };
            _watcher.Start();
        }

        static bool LooksOurs(string name) => name.IndexOf("Band", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Xiaomi", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Браслети, спарені у Windows. Поки Windows тримає зв'язок, браслет себе не рекламує, і пошук його не знайде</summary>
        public static async Task<List<FoundBand>> PairedAsync()
        {
            var found = new List<FoundBand>();
            foreach (var d in await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)))
            {
                // Id: «BluetoothLE#BluetoothLE<адреса адаптера>-<адреса браслета>»
                var mac = d.Id.Substring(d.Id.LastIndexOf('-') + 1).Replace(":", "");
                if (string.IsNullOrEmpty(d.Name) || !LooksOurs(d.Name) || mac.Length != 12) continue;
                if (ulong.TryParse(mac, System.Globalization.NumberStyles.HexNumber, null, out var address)) found.Add(new FoundBand { Name = d.Name, Address = address });
            }
            return found;
        }

        public void StopScan()
        {
            try { _watcher?.Stop(); } catch (Exception) { }
            _watcher = null;
        }

        /// <param name="repairIfUnreachable">ручне підключення: якщо зі старим спарюванням пристрій «недосяжний» — спарити наново.
        /// Після збою пристрій може забути спарювання, і тоді Windows зі старим не з'єднається, хоча браслет поруч.</param>
        /// <param name="plan">вхід для нового спарювання (див. SerialPairing.cs); null — ключа немає</param>
        public async Task ConnectAsync(ulong address, bool repairIfUnreachable = false, PairingPlan plan = null)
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
            var t = ConnectCore(address, repairIfUnreachable, plan, gen);
            _active = t.ContinueWith(_ => { }, TaskContinuationOptions.ExecuteSynchronously);
            try { await t; }
            catch (Exception)
            {
                // невдала спроба не тримає браслет: поки Windows із ним з'єднаний, у пошуку його не видно
                if (gen == Volatile.Read(ref _gen)) Drop();
                throw;
            }
        }

        /// <summary>«Скасувати»: поточна спроба стає недійсною й нічого більше не робить (спарювання, GATT, статус).</summary>
        public void CancelConnect() { Interlocked.Increment(ref _gen); }

        void Chk(int gen) { if (gen != Volatile.Read(ref _gen)) throw new OperationCanceledException(); }

        async Task ConnectCore(ulong address, bool repairIfUnreachable, PairingPlan plan, int gen)
        {
            Drop();
            CanRetry = plan != null && plan.Done;
            var d0 = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
            if (gen != Volatile.Read(ref _gen)) { try { d0?.Dispose(); } catch (Exception) { } throw new OperationCanceledException(); }
            _dev = d0;
            if (_dev == null) throw new BandException(ErrorKind.NotConnected);
            await LogAdapter();
            Chk(gen);
            var name = _dev.Name;
            bool paired = _dev.DeviceInformation.Pairing.IsPaired;
            CanRetry = paired;
            if (paired)
            {
                plan?.Paired();
                if (await OpenPaired(address, name, 2, gen)) return;
                // Завершене спарювання не видаляємо. Незавершене (лишилося від старих збірок) під час ручного підключення робимо наново
                if (plan == null || plan.Done || !repairIfUnreachable) throw new BandException(ErrorKind.NotConnected, "serial, ble");
                Info?.Invoke("connect: unfinished pairing does not answer, pairing again");
                await Reopen(address, gen);
            }
            if (plan == null)
            {
                await EnsurePaired(address, gen);
                await OpenGatt(gen);
                await AttachBle(address, gen);
                return;
            }
            await StartPairing(address, plan, gen);
            var link = await SerialLink.FinishPairingAsync(address, plan, () => Chk(gen), l => _serial = l, m => Info?.Invoke(m));
            plan.Finished();
            plan.Paired();
            if (gen != Volatile.Read(ref _gen)) { link.Dispose(); throw new OperationCanceledException(); }
            Use(link, address, name, gen);   // спарювання завершено: працюємо цим самим каналом
        }

        /// <summary>Спарений браслет: спершу один канал, не відповідає — другий, і так rounds разів. false — не відповів ніде.
        /// Звичайно спершу BLE: на вже спареному Band 11 воно відкривається, а Serial Port мовчить (журнал 24 грудня, 16:38).
        /// Одразу після нового спарювання навпаки, тож після обриву Serial Port спершу пробуємо його ж</summary>
        async Task<bool> OpenPaired(ulong address, string name, int rounds, int gen, bool serialFirst = false, bool both = true)
        {
            for (int i = 1; i <= rounds; i++)
            {
                var label = i + "/" + rounds;
                if (serialFirst ? await TrySerial(address, name, label, gen) : await TryBle(address, label, gen)) return true;
                if (!both) continue;
                if (serialFirst ? await TryBle(address, label, gen) : await TrySerial(address, name, label, gen)) return true;
            }
            return false;
        }

        async Task<bool> TrySerial(ulong address, string name, string label, int gen)
        {
            Drop();
            await Task.Delay(300);
            Chk(gen);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var link = await SerialLink.OpenAsync(address);
                if (gen != Volatile.Read(ref _gen)) { link.Dispose(); throw new OperationCanceledException(); }
                Use(link, address, name, gen);
                Info?.Invoke("connect: serial port, " + clock.ElapsedMilliseconds + " ms");
                return true;
            }
            catch (Exception ex) when (!(ex is OperationCanceledException)) { Info?.Invoke("connect serial " + label + ": " + SerialLink.Describe(ex) + ", " + clock.ElapsedMilliseconds + " ms"); }
            Chk(gen);
            return false;
        }

        async Task<bool> TryBle(ulong address, string label, int gen)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                await Reopen(address, gen);
                // сесія з MaintainConnection — ще до пошуку служб: Windows тримає зв'язок і сама ловить мить, коли браслет подасть сигнал
                var gs = await GattSession.FromDeviceIdAsync(_dev.BluetoothDeviceId);
                if (gen != Volatile.Read(ref _gen)) { try { gs.Dispose(); } catch (Exception) { } throw new OperationCanceledException(); }
                gs.MaintainConnection = true;
                _session = gs;
                var t = OpenGattWhenReady(gen);
                if (await Task.WhenAny(t, Task.Delay(15000)) != t)
                {
                    _ = t.ContinueWith(x => { var _ = x.Exception; }, TaskScheduler.Default);
                    Chk(gen);
                    throw new BandException(ErrorKind.NotConnected, "no answer, 15 s");
                }
                await t;
                await AttachBle(address, gen);
                Info?.Invoke("connect: ble, " + clock.ElapsedMilliseconds + " ms");
                return true;
            }
            catch (Exception ex) when (!(ex is OperationCanceledException)) { Info?.Invoke("connect ble " + label + ": " + ex.Message + ", " + clock.ElapsedMilliseconds + " ms"); }
            Chk(gen);
            return false;
        }

        /// <summary>Незабаром після попереднього з'єднання Windows кілька секунд показує порожній список служб браслета
        /// (журнали: 13:12:35, 13:29:39, 16:39:34). Це не збій: чекаємо й питаємо ще, зв'язку не рвемо</summary>
        async Task OpenGattWhenReady(int gen)
        {
            var dev = _dev;
            for (int i = 1; ; i++)
            {
                try { await OpenGatt(gen); return; }
                catch (BandException e) when (e.Kind == ErrorKind.CharacteristicNotFound && i < 8) { Info?.Invoke("connect ble: services are not ready, " + i); }
                await Task.Delay(1500);
                Chk(gen);
                if (!ReferenceEquals(dev, _dev)) throw new OperationCanceledException();   // спробу вже покинули
            }
        }

        void Use(SerialLink link, ulong address, string name, int gen)
        {
            Drop();
            _link = link; ConnectedName = name;
            link.Attach(b => { if (ReferenceEquals(_link, link)) Data?.Invoke(b); }, why =>
            {
                if (!ReferenceEquals(_link, link)) return;   // від'єдналися самі
                _link = null; ConnectedName = null;
                link.Dispose();
                Info?.Invoke("serial lost: " + why);
                Disconnected?.Invoke();
                _ = RestoreAsync(address, name, gen, true);
            });
        }

        /// <summary>Короткий обрив BLE Windows відновлює сама (бачили й 11 с); за 20 с не відновила — пробуємо обидва канали</summary>
        async Task RestoreBleAsync(BluetoothLEDevice dev, ulong address, int gen)
        {
            string name = null;
            try { name = dev.Name; } catch (Exception) { }
            await Task.Delay(20000);
            if (gen != Volatile.Read(ref _gen) || !ReferenceEquals(dev, _dev) || IsConnected) return;
            await RestoreAsync(address, name, gen);
        }

        /// <summary>Обрив не з нашого боку: пробуємо обидва канали, доки не вийде або доки не від'єднають чи не підключать інший браслет.
        /// Водночас іде лише одне відновлення, і випадкова помилка його не припиняє</summary>
        async Task RestoreAsync(ulong address, string name, int gen, bool serialFirst = false)
        {
            if (Interlocked.CompareExchange(ref _restoring, gen, 0) == gen) return;
            Volatile.Write(ref _restoring, gen);
            Info?.Invoke("reconnect: started");
            for (int i = 1; gen == Volatile.Read(ref _gen); i++)
            {
                await Task.Delay(i <= 2 ? 3000 : i <= 5 ? 5000 : 10000);
                if (gen != Volatile.Read(ref _gen)) break;
                if (IsConnected) break;   // Windows уже відновила зв'язок сама: не чіпаємо
                bool ok = false;
                // другий канал — у першому колі й далі в кожному третьому: щоб не затримував той, що працював
                try { ok = await OpenPaired(address, name, 1, gen, serialFirst, i % 3 == 1); }
                catch (Exception ex) { if (gen == Volatile.Read(ref _gen)) Info?.Invoke("reconnect " + i + ": " + ex.GetType().Name + " " + ex.Message); }
                if (!ok || gen != Volatile.Read(ref _gen)) continue;
                Interlocked.CompareExchange(ref _restoring, 0, gen);
                Info?.Invoke("reconnect: done, try " + i);
                Restored?.Invoke();
                // обірвалося, поки ми ще вважалися зайнятими
                if (IsConnected || Interlocked.CompareExchange(ref _restoring, gen, 0) != 0) return;
                i = 0;
            }
            Interlocked.CompareExchange(ref _restoring, 0, gen);
        }
        int _restoring;   // номер підключення, яке зараз відновлюємо; 0 — жодного

        /// <summary>Підключитися не вдалося, але браслет спарений: можна пробувати далі у фоні (KeepTrying)</summary>
        public bool CanRetry { get; private set; }

        public void KeepTrying(ulong address, string name) { _ = RestoreAsync(address, name, Volatile.Read(ref _gen)); }

        /// <summary>Канал відкритий, але браслет на ньому мовчить: закриваємо його й підключаємося знову</summary>
        public void Relink()
        {
            var link = _link; var dev = _dev;
            if (link != null) { Info?.Invoke("serial: the band is silent, reconnecting"); link.Abort(); return; }
            if (dev == null || _tx == null) return;
            Info?.Invoke("ble: the band is silent, reconnecting");
            int gen = Volatile.Read(ref _gen);
            ulong address = dev.BluetoothAddress; string name = dev.Name;
            Drop();
            Disconnected?.Invoke();
            _ = RestoreAsync(address, name, gen);
        }

        /// <summary>BLE відкрито: розмір пакета й стеження за зв'язком</summary>
        async Task AttachBle(ulong address, int gen)
        {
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
                if (d.ConnectionStatus == BluetoothConnectionStatus.Disconnected) { ConnectedName = null; Disconnected?.Invoke(); _ = RestoreBleAsync(me, address, gen); }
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
            var dev = _dev;
            void Still() { Chk(gen); if (!ReferenceEquals(dev, _dev)) throw new OperationCanceledException(); }   // спробу вже покинули
            if (_rx != null) { try { _rx.ValueChanged -= OnValue; } catch (Exception) { } }
            _rx = null; _tx = null;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var svc = await dev.GetGattServicesForUuidAsync(Service, BluetoothCacheMode.Uncached);
            sw.Stop();
            Still();
            // браслета просто немає поруч — це не привід чіпати спарювання
            if (svc.Status != GattCommunicationStatus.Success)
            {
                // лише журнал: чому саме не вийшло (статус, протокольна помилка GATT, скільки тривав запит, стан з'єднання)
                string pe = "-";
                try { pe = svc.ProtocolError.HasValue ? "0x" + svc.ProtocolError.Value.ToString("X2") : "-"; } catch (Exception) { }
                Info?.Invoke("connect gatt services: status=" + svc.Status + " protocolError=" + pe + " time=" + sw.ElapsedMilliseconds + " ms link=" + dev.ConnectionStatus);
            }
            if (svc.Status == GattCommunicationStatus.Unreachable) throw new BandException(ErrorKind.NotConnected, "unreachable");
            if (svc.Status != GattCommunicationStatus.Success || svc.Services.Count == 0) throw new BandException(ErrorKind.CharacteristicNotFound);
            var s = svc.Services[0];
            var rx = await s.GetCharacteristicsForUuidAsync(RxUuid, BluetoothCacheMode.Uncached);
            var tx = await s.GetCharacteristicsForUuidAsync(TxUuid, BluetoothCacheMode.Uncached);
            Still();
            if (rx.Characteristics.Count == 0 || tx.Characteristics.Count == 0) throw new BandException(ErrorKind.CharacteristicNotFound);
            _rx = rx.Characteristics[0];
            _rx.ValueChanged += OnValue;
            var st = await _rx.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify);
            Still();
            if (st != GattCommunicationStatus.Success) throw new InvalidOperationException("notify: " + st);   // зазвичай — застаріле спарювання
            // як iPhone: сповіщення увімкнено на обох каналах
            try
            {
                var st2 = await tx.Characteristics[0].WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify);
                if (st2 != GattCommunicationStatus.Success) Info?.Invoke("connect notify 5F: " + st2);
            }
            catch (Exception ex) { Info?.Invoke("connect notify 5F: " + ex.Message); }
            Still();
            _tx = tx.Characteristics[0];
        }

        async Task Reopen(ulong address, int gen)
        {
            Drop();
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
            Drop();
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

        /// <summary>Від'єднатися: поточне підключення й відновлення після обриву теж припиняються</summary>
        /// <param name="wait">вихід із програми: дочекатися, поки Serial Port справді закриється, інакше браслет довго не прийме новий</param>
        public void Disconnect(bool wait = false)
        {
            Interlocked.Increment(ref _gen);
            var link = Drop();
            if (wait) try { link?.Wait(1500); } catch (Exception) { }
        }

        Task Drop()
        {
            _step?.ConnectionLost();
            var link = _link; var pairing = _serial; _link = null; _serial = null;
            var closing = link == null && pairing == null ? Task.CompletedTask : Task.Run(() => { link?.Dispose(); pairing?.Dispose(); });
            DropBle();
            return closing;
        }

        void DropBle()
        {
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
            var link = _link;
            if (link != null) { await link.WriteAsync(frame).ConfigureAwait(false); return; }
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
