using System;
using System.Diagnostics;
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

        /// <summary>Скільки тривало останнє підключення (FromBluetoothAddress → готовий GATT), мс: «gatt» у підсумку.</summary>
        public int LastConnectMs { get; private set; }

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
        public async Task ConnectAsync(ulong address, bool reusePairing = false, bool repairIfUnreachable = false)
        {
            // «Скасувати» під час підключення: чекаємо не саме підключення, а його або сигнал скасування.
            // Операції WinRT (спарювання, GATT) скасувати не можна: покинуту спробу довершуємо у фоні й прибираємо за нею.
            int gen = Interlocked.Increment(ref _connectGen);
            var abort = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _abort = abort;
            var run = ConnectCore(address, reusePairing, repairIfUnreachable);
            var done = await Task.WhenAny(run, abort.Task).ConfigureAwait(true);
            if (done == run) { await run; return; }
            var observed = run.ContinueWith(t =>
            {
                var ignore = t.Exception;                                       // помилку покинутої спроби не показуємо
                if (_connectGen == gen) { try { Disconnect(); } catch (Exception) { } }
            }, TaskScheduler.Default);
            Info?.Invoke("connect: cancelled");
            throw new OperationCanceledException("connect cancelled");
        }

        int _connectGen;
        TaskCompletionSource<bool> _abort;

        /// <summary>Перериває очікування підключення (кнопка «Скасувати»); викликається з потоку інтерфейсу й не блокує його.</summary>
        public void CancelConnect() { _abort?.TrySetResult(true); }

        async Task ConnectCore(ulong address, bool reusePairing, bool repairIfUnreachable)
        {
            int mode = DevSettings.PairMode;
            var total = Stopwatch.StartNew();
            LogEnvironment();
            Info?.Invoke("connect mode: " + mode + " (" + ModeName(mode) + "), reuse=" + reusePairing + " repair=" + repairIfUnreachable
                + (mode != 0 ? ", fallback to mode 0: " + (DevSettings.FallbackMode0 ? "on" : "off") : ""));
            if (mode == 0)
            {
                await ConnectMode0(address, reusePairing, repairIfUnreachable);
            }
            else
            {
                try
                {
                    switch (mode)
                    {
                        case 1: await ConnectAsIos(address); break;
                        case 2: await ConnectPairIfNeeded(address); break;
                        default: await ConnectExplicitOrdered(address); break;
                    }
                }
                catch (Exception ex)
                {
                    Info?.Invoke("connect mode " + mode + " failed after " + total.ElapsedMilliseconds + " ms: " + ex.GetType().Name + ": " + ex.Message);
                    if (!DevSettings.FallbackMode0) throw;
                    Info?.Invoke("connect fallback: mode 0");
                    await ConnectMode0(address, reusePairing, repairIfUnreachable);
                }
            }
            LastConnectMs = (int)total.ElapsedMilliseconds;
            Info?.Invoke("connect result: mode " + mode + " ok in " + LastConnectMs + " ms");
        }

        static string ModeName(int mode) =>
            mode == 1 ? "as iOS" : mode == 2 ? "pair only if not paired" : mode == 3 ? "explicit, correct order" : "current";

        /// <param name="reusePairing">Автопідключення: якщо браслет уже спарений, спершу пробуємо наявне спарювання
        /// (без запиту на браслеті); не вийшло — спарюємо наново, як під час ручного підключення.</param>
        /// <param name="repairIfUnreachable">ручне підключення: якщо зі старим спарюванням пристрій «недосяжний» — спарити наново.
        /// Після збою пристрій може забути спарювання, і тоді Windows зі старим не з'єднається, хоча браслет поруч.</param>
        async Task ConnectMode0(ulong address, bool reusePairing, bool repairIfUnreachable)
        {
            Disconnect();
            _dev = await FromAddress(address);
            if (_dev == null) throw new BandException(ErrorKind.NotConnected);
            await LogAdapter();
            bool ready = false;
            if (reusePairing && _dev.DeviceInformation.Pairing.IsPaired)
            {
                try { await OpenGatt(); ready = true; Info?.Invoke("connect: using existing pairing"); }
                catch (BandException be) when (be.Kind == ErrorKind.NotConnected && !repairIfUnreachable) { throw; }
                catch (Exception ex) { Info?.Invoke("connect existing pairing: " + ex.Message + " — pairing again"); }
            }
            if (!ready)
            {
                await EnsurePaired(address);
                // лише журнал: стан одразу після спарювання (для розбору «unreachable»)
                try
                {
                    var pr = _dev?.DeviceInformation.Pairing;
                    Info?.Invoke("connect after pairing: link=" + _dev?.ConnectionStatus + " paired=" + pr?.IsPaired + " protection=" + pr?.ProtectionLevel);
                }
                catch (Exception) { }
                // Одразу після нового спарювання Windows іноді ще не готовий (E_UNEXPECTED) — одна повторна спроба
                try { await OpenGatt(); }
                catch (Exception ex) when (!(ex is BandException))
                {
                    Info?.Invoke("connect gatt: " + ex.Message + " — retrying");
                    await Task.Delay(1500);
                    await OpenGatt();
                }
            }
            await FinishConnect();
        }

        /// <summary>Спільне завершення підключення: GattSession, розмір пакета, відстеження стану з'єднання.</summary>
        async Task FinishConnect()
        {
            try
            {
                // одна GattSession на все з'єднання: якщо її загубити, Windows сам розриває «непотрібне» з'єднання
                if (_session == null) _session = await GattSession.FromDeviceIdAsync(_dev.BluetoothDeviceId);
                _session.MaintainConnection = true;
                _chunk = Math.Max(_session.MaxPduSize - 3, 20);
                _session.MaxPduSizeChanged += (gs, o) => { _chunk = Math.Max(gs.MaxPduSize - 3, 20); Info?.Invoke("connect packet: " + _chunk + " bytes"); };
            }
            catch (Exception) { _chunk = 20; }
            Info?.Invoke("connect packet: " + _chunk + " bytes");
            _dev.ConnectionStatusChanged += (d, o) =>
            {
                if (d.ConnectionStatus == BluetoothConnectionStatus.Disconnected) { ConnectedName = null; Disconnected?.Invoke(); }
                else if (d.ConnectionStatus == BluetoothConnectionStatus.Connected && _tx != null) { ConnectedName = d.Name; Restored?.Invoke(); }
            };
            ConnectedName = _dev.Name;
            LogState("connected");
        }

        // ---------- Діагностика ----------

        /// <summary>Windows і параметри адаптера — раз на підключення.</summary>
        void LogEnvironment()
        {
            try { Info?.Invoke("connect windows: " + System.Runtime.InteropServices.RuntimeInformation.OSDescription + " (" + Environment.OSVersion.Version + ")"); }
            catch (Exception) { }
        }

        string SessionText()
        {
            try { return _session == null ? "none" : _session.SessionStatus + (_session.MaintainConnection ? "+maintain" : ""); }
            catch (Exception) { return "?"; }
        }

        /// <summary>Стан пристрою, спарювання, GattSession і розмір пакета (для розбору збоїв і порівняння режимів).</summary>
        public void LogState(string tag)
        {
            try
            {
                var p = _dev?.DeviceInformation.Pairing;
                string pdu; try { pdu = _session == null ? "-" : _session.MaxPduSize.ToString(); } catch (Exception) { pdu = "?"; }
                Info?.Invoke("connect state [" + tag + "]: addrType=" + _dev?.BluetoothAddressType + " paired=" + p?.IsPaired + " protection=" + p?.ProtectionLevel
                    + " link=" + _dev?.ConnectionStatus + " gattSession=" + SessionText() + " maxPdu=" + pdu + " chunk=" + _chunk);
            }
            catch (Exception) { }
        }

        /// <summary>Режим A: перечитати MaxPduSize перед передачею файлу й оновити _chunk.</summary>
        public void RefreshPdu()
        {
            try
            {
                if (_session == null) { Info?.Invoke("connect pdu refresh: no GattSession"); return; }
                int old = _chunk;
                _chunk = Math.Max(_session.MaxPduSize - 3, 20);
                Info?.Invoke("connect pdu refresh: pdu=" + _session.MaxPduSize + " chunk " + old + " -> " + _chunk);
            }
            catch (Exception ex) { Info?.Invoke("connect pdu refresh: " + ex.Message); }
        }

        static string Pe(byte? pe) => pe.HasValue ? "0x" + pe.Value.ToString("X2") : "-";

        async Task<BluetoothLEDevice> FromAddress(ulong address)
        {
            var sw = Stopwatch.StartNew();
            var dev = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
            Info?.Invoke("connect timing FromBluetoothAddress: " + sw.ElapsedMilliseconds + " ms" + (dev == null ? " (null)" : ", addrType=" + dev.BluetoothAddressType));
            return dev;
        }

        static async Task<bool> WithTimeout(Task t, int ms)
        {
            using (var cts = new CancellationTokenSource())
            {
                var delay = Task.Delay(ms, cts.Token);
                var done = await Task.WhenAny(t, delay).ConfigureAwait(false);
                if (done == t) { cts.Cancel(); return true; }
                return false;
            }
        }

        // ---------- Режими спарювання ----------

        /// <summary>Нова GattSession (MaintainConnection) для поточного _dev; стару закриваємо.</summary>
        async Task NewSession()
        {
            try { _session?.Dispose(); } catch (Exception) { }
            _session = await GattSession.FromDeviceIdAsync(_dev.BluetoothDeviceId);
            _session.MaintainConnection = true;
        }

        /// <summary>Режим 1, «як iOS»: без UnpairAsync і PairAsync. GattSession одразу, далі FE95, характеристики і сповіщення —
        /// Windows сам запускає зв'язування на CCCD. Помилка (0x05/0x0F/Unreachable) записується з точним статусом.</summary>
        async Task ConnectAsIos(ulong address)
        {
            Disconnect();
            _dev = await FromAddress(address);
            if (_dev == null) throw new BandException(ErrorKind.NotConnected);
            await LogAdapter();
            LogState("mode1 start");
            await NewSession();
            LogState("mode1 session");
            await OpenGatt();
            await FinishConnect();
        }

        /// <summary>Режим 2: спарений — використовуємо наявне (GattSession першою); ні — стандартне PairAsync() (системне вікно),
        /// потім заново BluetoothLEDevice і GattSession.</summary>
        async Task ConnectPairIfNeeded(ulong address)
        {
            Disconnect();
            _dev = await FromAddress(address);
            if (_dev == null) throw new BandException(ErrorKind.NotConnected);
            await LogAdapter();
            LogState("mode2 start");
            var pairing = _dev.DeviceInformation.Pairing;
            if (pairing.IsPaired)
            {
                Info?.Invoke("connect mode 2: already paired, using the existing pairing");
                await NewSession();
            }
            else
            {
                if (!pairing.CanPair) throw new InvalidOperationException("Pairing is not supported");
                var sw = Stopwatch.StartNew();
                var r = await pairing.PairAsync();
                Info?.Invoke("connect timing pairing: " + sw.ElapsedMilliseconds + " ms");
                Info?.Invoke("connect pair(default): " + r.Status + " used=" + r.ProtectionLevelUsed);
                if (r.Status != DevicePairingResultStatus.Paired && r.Status != DevicePairingResultStatus.AlreadyPaired)
                    throw new InvalidOperationException("Pairing: " + r.Status);
                try { _dev.Dispose(); } catch (Exception) { }
                _dev = await FromAddress(address);
                if (_dev == null) throw new BandException(ErrorKind.NotConnected);
                await NewSession();
            }
            LogState("mode2 ready");
            await OpenGatt();
            await FinishConnect();
        }

        /// <summary>Режим 3: поточне Custom ConfirmOnly (Encryption → EncryptionAndAuthentication), але GattSession (MaintainConnection)
        /// створюється ДО probe і PairAsync; після Paired — заново BluetoothLEDevice і нова GattSession; перед OpenGatt пауза 1,5 с
        /// і один Cached-запит, потім Uncached.</summary>
        async Task ConnectExplicitOrdered(ulong address)
        {
            Disconnect();
            _dev = await FromAddress(address);
            if (_dev == null) throw new BandException(ErrorKind.NotConnected);
            await LogAdapter();
            LogState("mode3 start");
            var pairing = _dev.DeviceInformation.Pairing;
            Info?.Invoke("connect pairing: paired=" + pairing.IsPaired + " canPair=" + pairing.CanPair);
            if (pairing.IsPaired)
            {
                var u = await pairing.UnpairAsync();
                Info?.Invoke("connect unpair: " + u.Status);
                try { _dev.Dispose(); } catch (Exception) { }
                _dev = await FromAddress(address);
                if (_dev == null) throw new BandException(ErrorKind.NotConnected);
                pairing = _dev.DeviceInformation.Pairing;
            }
            await NewSession();                                   // GattSession ДО probe і PairAsync
            LogState("mode3 session");
            var probe = await _dev.GetGattServicesAsync(BluetoothCacheMode.Uncached);
            Info?.Invoke("connect link: " + probe.Status + " protocolError=" + Pe(probe.ProtocolError) + " status=" + _dev.ConnectionStatus);
            if (!pairing.CanPair) throw new InvalidOperationException("Pairing is not supported");
            var sw = Stopwatch.StartNew();
            await CustomPair(pairing);
            Info?.Invoke("connect timing pairing: " + sw.ElapsedMilliseconds + " ms");
            // після Paired — заново пристрій і нова GattSession
            try { _dev.Dispose(); } catch (Exception) { }
            _dev = await FromAddress(address);
            if (_dev == null) throw new BandException(ErrorKind.NotConnected);
            await NewSession();
            LogState("mode3 after pairing");
            await Task.Delay(1500);
            await GattServicesLogged("cached", BluetoothCacheMode.Cached);
            await OpenGatt();
            await FinishConnect();
        }

        /// <summary>Один запит служб FE95 із таймаутом 20 с і повним логуванням (статус, ProtocolError, час, стан GattSession).</summary>
        async Task<GattDeviceServicesResult> GattServicesLogged(string tag, BluetoothCacheMode mode)
        {
            Info?.Invoke("connect gatt request [" + tag + "]: gattSession=" + SessionText() + " link=" + _dev.ConnectionStatus);
            var sw = Stopwatch.StartNew();
            var op = _dev.GetGattServicesForUuidAsync(Service, mode).AsTask();
            if (!await WithTimeout(op, 20000))
            {
                Info?.Invoke("connect gatt request [" + tag + "]: timeout 20000 ms, link=" + _dev.ConnectionStatus);
                throw new BandException(ErrorKind.Timeout, "GetGattServicesForUuidAsync: no answer in 20 s");
            }
            var svc = await op;
            Info?.Invoke("connect gatt request [" + tag + "]: status=" + svc.Status + " protocolError=" + Pe(svc.ProtocolError) + " time=" + sw.ElapsedMilliseconds + " ms link=" + _dev.ConnectionStatus);
            return svc;
        }

        /// <summary>Custom-спарювання ConfirmOnly: Encryption → EncryptionAndAuthentication (як у поточному режимі).</summary>
        async Task CustomPair(DeviceInformationPairing pairing)
        {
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
                    Info?.Invoke("connect pair(" + level + "): " + r.Status + " used=" + r.ProtectionLevelUsed);
                    if (r.Status == DevicePairingResultStatus.Paired && r.ProtectionLevelUsed != DevicePairingProtectionLevel.None) return;
                    if (r.Status == DevicePairingResultStatus.Paired && level == DevicePairingProtectionLevel.Encryption)
                    {
                        Info?.Invoke("connect pair: level None reported, continuing");
                        return;
                    }
                    if (r.Status == DevicePairingResultStatus.Paired || r.Status == DevicePairingResultStatus.AlreadyPaired)
                    {
                        await pairing.UnpairAsync();
                        await Task.Delay(500);
                        continue;
                    }
                    throw new InvalidOperationException("Pairing: " + r.Status);
                }
            }
            finally { custom.PairingRequested -= h; }
        }

        /// <summary>У журнал: що вміє Bluetooth-адаптер (для розбору збоїв: старі адаптери без LE Secure Connections)</summary>
        async Task LogAdapter()
        {
            try
            {
                var ad = await BluetoothAdapter.GetDefaultAsync();
                if (ad != null) Info?.Invoke("connect adapter: LE=" + ad.IsLowEnergySupported + " central=" + ad.IsCentralRoleSupported + " secureConnections=" + ad.AreLowEnergySecureConnectionsSupported
                    + " classic=" + ad.IsClassicSupported + " peripheral=" + ad.IsPeripheralRoleSupported + " address=" + ad.BluetoothAddress.ToString("X"));
            }
            catch (Exception) { }
        }

        async Task OpenGatt()
        {
            var total = Stopwatch.StartNew();
            if (_rx != null) { try { _rx.ValueChanged -= OnValue; } catch (Exception) { } }
            _rx = null; _tx = null;
            var svc = await GattServicesLogged("uncached", BluetoothCacheMode.Uncached);
            // браслета просто немає поруч — це не привід чіпати спарювання
            if (svc.Status == GattCommunicationStatus.Unreachable) throw new BandException(ErrorKind.NotConnected, "unreachable");
            if (svc.Status != GattCommunicationStatus.Success || svc.Services.Count == 0) throw new BandException(ErrorKind.CharacteristicNotFound);
            var s = svc.Services[0];
            Info?.Invoke("connect gatt request [characteristics]: gattSession=" + SessionText());
            var rx = await s.GetCharacteristicsForUuidAsync(RxUuid, BluetoothCacheMode.Uncached);
            var tx = await s.GetCharacteristicsForUuidAsync(TxUuid, BluetoothCacheMode.Uncached);
            Info?.Invoke("connect gatt request [characteristics]: rx=" + rx.Status + "/" + Pe(rx.ProtocolError) + " tx=" + tx.Status + "/" + Pe(tx.ProtocolError));
            if (rx.Characteristics.Count == 0 || tx.Characteristics.Count == 0) throw new BandException(ErrorKind.CharacteristicNotFound);
            _rx = rx.Characteristics[0];
            _rx.ValueChanged += OnValue;
            Info?.Invoke("connect gatt request [notify 0x5E]: gattSession=" + SessionText());
            var w = await _rx.WriteClientCharacteristicConfigurationDescriptorWithResultAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify);
            Info?.Invoke("connect gatt request [notify 0x5E]: status=" + w.Status + " protocolError=" + Pe(w.ProtocolError) + " link=" + _dev.ConnectionStatus);
            if (w.Status != GattCommunicationStatus.Success) throw new InvalidOperationException("notify: " + w.Status + " protocolError=" + Pe(w.ProtocolError));   // зазвичай — застаріле спарювання
            if (DevSettings.SubscribeBoth)
            {
                // режим B: як iOS — сповіщення й на 0x5F
                var w2 = await tx.Characteristics[0].WriteClientCharacteristicConfigurationDescriptorWithResultAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify);
                Info?.Invoke("connect gatt request [notify 0x5F]: status=" + w2.Status + " protocolError=" + Pe(w2.ProtocolError));
            }
            _tx = tx.Characteristics[0];
            Info?.Invoke("connect timing OpenGatt: " + total.ElapsedMilliseconds + " ms");
        }

        /// <summary>
        /// Зв'язування на рівні BLE (LE Secure Connections, Just Works) — те саме, що робить Mi Fitness.
        /// Браслет у цей момент показує запит «підключити новий пристрій».
        /// </summary>
        async Task EnsurePaired(ulong address)
        {
            var pairing = _dev.DeviceInformation.Pairing;
            Info?.Invoke("connect pairing: paired=" + pairing.IsPaired + " canPair=" + pairing.CanPair);
            if (pairing.IsPaired)
            {
                // Застаріле зв'язування (браслет міг бути скинутий) — забуваємо його й зв'язуємо наново
                var u = await pairing.UnpairAsync();
                Info?.Invoke("connect unpair: " + u.Status);
                try { _dev.Dispose(); } catch (Exception) { }
                _dev = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
                if (_dev == null) throw new BandException(ErrorKind.NotConnected);
                pairing = _dev.DeviceInformation.Pairing;
            }
            // Спершу відкриваємо справжнє GATT-з'єднання: зв'язування має відбутися на живому каналі
            var probe = await _dev.GetGattServicesAsync(BluetoothCacheMode.Uncached);
            Info?.Invoke("connect link: " + probe.Status + " status=" + _dev.ConnectionStatus);
            try { _session = await GattSession.FromDeviceIdAsync(_dev.BluetoothDeviceId); _session.MaintainConnection = true; } catch (Exception) { }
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
            try { if (_rx != null) _rx.ValueChanged -= OnValue; } catch (Exception) { }
            try { _session?.Dispose(); } catch (Exception) { }
            try { _dev?.Dispose(); } catch (Exception) { }
            _session = null; _dev = null; _rx = null; _tx = null; ConnectedName = null;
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
