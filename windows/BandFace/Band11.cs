// SPDX-License-Identifier: LicenseRef-BandFace
// Band 11 у Windows працює лише каналом Serial Port (звичайний Bluetooth), без BLE.
// Канал відкривається на час дії й одразу закривається (BandLink, IBandPort): якщо Bluetooth зникає, коли канал відкритий, браслет
// зависає й на виклики більше не відповідає (журнал 25 грудня), а закритому каналу обривати нічого. Так само працює Band Link.
// «Підключено» означає: браслет вибрано й на останню дію він відповів. Не відповів — «Не підключено»; наступна дія пробує знову.
// Інші браслети сюди не потрапляють (BandRoute): у них лише BLE з Ble.cs.
using System;
using System.Diagnostics;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using BandFace.Protocol;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Foundation;

namespace BandFace
{
    sealed partial class BleTransport : IBandPort
    {
        sealed class Band { public ulong Address; public string Name; }

        volatile Band _band;            // вибраний Band 11; null — браслет на BLE
        volatile bool _away;            // на останню дію не відповів
        volatile SerialLink _serial;    // канал, відкритий саме зараз
        Task _closing = Task.CompletedTask;
        readonly Stopwatch _openFor = new Stopwatch();
        volatile bool _taken;           // відкритий канал уже взяла дія, і вона його закриє
        /// <summary>Band 11 зовсім не відповідає на виклик або не спарюється: картка пропонує спарити його заново</summary>
        public bool NoAnswer { get; private set; }
        /// <summary>Остання спроба не вдалася, бо на комп'ютері вимкнено Bluetooth</summary>
        public bool RadioOff { get; private set; }
        long _failedAt = -1;
        static readonly Stopwatch Clock = Stopwatch.StartNew();
        /// <summary>Щойно не відповів: програма сама (сповіщення, повернення у вікно) стільки секунд його не викликає</summary>
        public bool JustFailed(int seconds) { long t = Interlocked.Read(ref _failedAt); return t >= 0 && Clock.ElapsedMilliseconds - t < seconds * 1000L; }

        /// <summary>Остання спроба: у Windows цей браслет не спарений</summary>
        public bool NotPaired { get; private set; }
        volatile bool _refused;         // останній виклик: браслет відповів, але не пустив

        /// <summary>Вибрано Band 11 (канал може бути й закритий)</summary>
        public bool IsSerialBand => _band != null;
        /// <summary>Канал відкритий саме зараз</summary>
        public bool OnSerial => _serial != null;
        /// <summary>Band 11 вибрано, але на останню дію він не відповів</summary>
        public bool Away => _band != null && _away;
        /// <summary>Канал для наступної дії; null — браслет на BLE</summary>
        public IBandPort Port => _band != null ? this : null;
        /// <summary>Канал урвався посеред дії</summary>
        public event Action PortLost;
        /// <summary>Bluetooth на комп'ютері ввімкнули</summary>
        public event Action TurnedOn;

        async Task ConnectSerial(ulong address, bool manual, string name, int gen)
        {
            await _closing;   // попередній канал ще закривається
            Chk(gen);
            NoAnswer = false; RadioOff = false; NotPaired = false;
            WatchRadio();   // Bluetooth увімкнуть пізніше — дізнаємося
            if (!await BluetoothOn()) { RadioOff = true; throw new BandException(ErrorKind.NotConnected, "bluetooth is off"); }
            bool paired = await PairedAsync(address);
            Chk(gen);
            if (!paired)
            {
                if (!manual) { NoAnswer = true; NotPaired = true; throw new BandException(ErrorKind.NotConnected, "not paired"); }
                await PairAsync(address);
                Chk(gen);
            }
            bool fresh = !paired;
            for (int left = fresh ? 3 : 1; left > 0; left--)   // один виклик, як у Band Link; кілька — лише одразу після спарювання
            {
                SerialLink link = null;
                try { link = await OpenSerial(address); }
                catch (Exception) { }   // причина вже в журналі
                if (gen != Volatile.Read(ref _gen))
                {
                    if (link != null) _ = Task.Run(() => link.Dispose());
                    throw new OperationCanceledException();
                }
                if (link != null) { Select(address, name, false); Use(link); CloseUnused(link); return; }
                if (_refused && manual && !fresh)
                {
                    // браслет відповів, але не пустив: спарювання він уже не пам'ятає
                    Info?.Invoke("band 11: refused");
                    await ForgetAsync(address);
                    Chk(gen);
                    await PairAsync(address);
                    Chk(gen);
                    fresh = true; left = 4;
                }
                else if (!await BluetoothOn()) break;
                else if (left > 1) await Task.Delay(1000);
            }
            throw new BandException(ErrorKind.NotConnected, "no answer");
        }

        void Select(ulong address, string name, bool away)
        {
            _away = away; _band = new Band { Address = address, Name = name };
            ConnectedName = away ? null : name;
            WatchRadio();
        }

        /// <summary>Браслет зараз не відповів, але він спарений: пам'ятаємо його, і наступна дія спробує знову</summary>
        public async Task RememberAwayAsync(ulong address, string name)
        {
            int gen = Volatile.Read(ref _gen);
            bool paired;
            try { paired = await PairedAsync(address); } catch (Exception) { return; }
            if (paired && gen == Volatile.Read(ref _gen) && _band == null && _dev == null) Select(address, name, true);
        }

        // ---- Канал на час дії (його відкриває й закриває BandLink)

        async Task IBandPort.OpenAsync()
        {
            var band = _band;
            if (band == null) throw new BandException(ErrorKind.Disconnected);
            _taken = true;
            if (_serial != null) return;   // щойно відкритий під час підключення
            await _closing;
            if (!await BluetoothOn()) { NoAnswer = false; Info?.Invoke("band 11: bluetooth is off"); throw new BandException(ErrorKind.NotConnected, "bluetooth is off"); }
            SerialLink link;
            try { link = await OpenSerial(band.Address); }
            catch (Exception ex) { throw new BandException(ErrorKind.NotConnected, "serial: " + ex.Message); }
            if (!ReferenceEquals(band, _band)) { _ = Task.Run(() => link.Dispose()); throw new BandException(ErrorKind.Disconnected); }
            Use(link);
        }

        async Task IBandPort.CloseAsync()
        {
            var link = _serial; _serial = null;
            if (link == null) return;
            _closing = Task.Run(() => link.Dispose());
            await _closing.ConfigureAwait(false);
            Info?.Invoke("band 11: port closed, was open " + _openFor.ElapsedMilliseconds + " ms");
        }

        void IBandPort.Answered(bool yes)
        {
            var band = _band;
            if (!yes) Interlocked.Exchange(ref _failedAt, Clock.ElapsedMilliseconds);
            if (band == null || _away == !yes) return;
            _away = !yes;
            ConnectedName = yes ? band.Name : null;
            if (yes) Restored?.Invoke(); else Disconnected?.Invoke();
        }

        /// <summary>Після підключення жодна дія не почалася (немає ключа): відкритим канал не лишаємо</summary>
        async void CloseUnused(SerialLink link)
        {
            _taken = false;
            await Task.Delay(1000);
            if (!_taken && ReferenceEquals(_serial, link)) await ((IBandPort)this).CloseAsync();
        }

        void Use(SerialLink link)
        {
            _openFor.Restart();
            _serial = link;
            link.Attach(b => { if (ReferenceEquals(_serial, link)) Data?.Invoke(b); }, why =>
            {
                if (!ReferenceEquals(_serial, link)) return;   // закрили самі
                _serial = null;
                link.Dispose();
                Info?.Invoke("band 11: port lost: " + why);
                PortLost?.Invoke();
            });
        }

        /// <summary>Відкрити канал і надіслати запит версії, не чекаючи відповіді</summary>
        async Task<SerialLink> OpenSerial(ulong address)
        {
            var clock = Stopwatch.StartNew();
            _refused = false;
            try
            {
                var link = await SerialLink.OpenAsync(address);
                try { await link.HelloAsync(); } catch (Exception) { link.Dispose(); throw; }
                NoAnswer = false; Interlocked.Exchange(ref _failedAt, -1);
                Info?.Invoke("band 11: port open, " + clock.ElapsedMilliseconds + " ms");
                return link;
            }
            catch (Exception ex)
            {
                Interlocked.Exchange(ref _failedAt, Clock.ElapsedMilliseconds);
                _refused = ex is SocketException s && (s.SocketErrorCode == SocketError.ConnectionRefused || s.SocketErrorCode == SocketError.AccessDenied);
                if (ex is TimeoutException || ex is SocketException t && t.SocketErrorCode == SocketError.TimedOut) NoAnswer = true;
                else if (_refused) NoAnswer = false;
                Info?.Invoke("band 11: port: " + SerialLink.Describe(ex) + ", " + clock.ElapsedMilliseconds + " ms");
                throw;
            }
        }

        void DropSerial()
        {
            _band = null; _away = false;
            SerialLink.CancelCall();
            var link = _serial; _serial = null;
            if (link != null) _closing = Task.Run(() => link.Dispose());
        }

        /// <summary>Вихід із програми: дочекатися, поки канал справді закриється</summary>
        public void WaitSerialClosed() { try { _closing.Wait(1000); } catch (Exception) { } }

        // ---- Bluetooth комп'ютера

        static async Task<Radio> RadioAsync()
        {
            var a = await BluetoothAdapter.GetDefaultAsync();
            return a == null ? null : await a.GetRadioAsync();
        }

        static async Task<bool> BluetoothOn()
        {
            try { var r = await RadioAsync(); return r != null && r.State == RadioState.On; }
            catch (Exception) { return true; }   // не дізналися: поводимося, ніби ввімкнено
        }

        Radio _radio; bool _watching;
        async void WatchRadio()
        {
            if (_watching) return;
            _watching = true;
            try
            {
                _radio = await RadioAsync();
                if (_radio == null) { _watching = false; return; }
                _radio.StateChanged += (r, o) => { if (r.State == RadioState.On) TurnedOn?.Invoke(); };
            }
            catch (Exception) { _watching = false; }
        }

        // ---- Спарювання: лише як звичайний Bluetooth

        async Task<bool> PairedAsync(ulong address)
        {
            using (var d = await BluetoothDevice.FromBluetoothAddressAsync(address))
            {
                bool yes = d != null && d.DeviceInformation.Pairing.IsPaired;
                Info?.Invoke("band 11: paired=" + yes);
                return yes;
            }
        }

        /// <summary>Видалити спарювання у Windows, без запитань</summary>
        public async Task ForgetAsync(ulong address)
        {
            using (var d = await BluetoothDevice.FromBluetoothAddressAsync(address))
                if (d != null) Info?.Invoke("band 11: unpair: " + (await d.DeviceInformation.Pairing.UnpairAsync()).Status);
            await Task.Delay(1000);
        }

        /// <summary>З боку Windows погоджуємося самі, без її вікна; на браслеті підтверджує людина</summary>
        async Task PairAsync(ulong address)
        {
            using (var d = await BluetoothDevice.FromBluetoothAddressAsync(address))
            {
                if (d == null) { NoAnswer = true; throw new BandException(ErrorKind.NotConnected, "not found"); }
                var custom = d.DeviceInformation.Pairing.Custom;
                TypedEventHandler<DeviceInformationCustomPairing, DevicePairingRequestedEventArgs> h = (c, a) => { Info?.Invoke("band 11: pair request " + a.PairingKind); a.Accept(); };
                custom.PairingRequested += h;
                try
                {
                    var r = await custom.PairAsync(DevicePairingKinds.ConfirmOnly | DevicePairingKinds.ConfirmPinMatch, DevicePairingProtectionLevel.Default);
                    Info?.Invoke("band 11: pair: " + r.Status + " used=" + r.ProtectionLevelUsed);
                    if (r.Status != DevicePairingResultStatus.Paired && r.Status != DevicePairingResultStatus.AlreadyPaired)
                    {
                        NoAnswer = true;
                        throw new BandException(ErrorKind.NotConnected, "pairing");
                    }
                }
                finally { custom.PairingRequested -= h; }
            }
        }
    }
}
