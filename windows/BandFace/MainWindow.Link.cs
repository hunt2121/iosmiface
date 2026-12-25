// SPDX-License-Identifier: MIT
// Спільна довга сесія з браслетом: через неї працюють усі вкладки, встановлення й сповіщення (див. Protocol/BandLink.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;
using BandFace.Protocol;

namespace BandFace
{
    public partial class MainWindow
    {
        BandLink _link;
        /// <summary>Лічильник дій з браслетом: список, прочитаний до дії, після неї вже застарілий</summary>
        int _bandActions;

        void InitLink()
        {
            _link = new BandLink(() => new BandSession(_ble, NewConfig()), s => _session = s, LoginAsync);
            _link.Port = () => _ble.Port;
            _ble.PortLost += () => _link.ConnectionLost();
            _ble.TurnedOn += () => Dispatcher.BeginInvoke(new Action(async () => { await Task.Delay(1000); await SearchAsync(true); }));
            SystemEvents.PowerModeChanged += OnPower;
        }

        Task LoginAsync(BandSession s, byte[] key) => s.AuthenticateAsync(key, "Windows PC", "UK",
            _ble.IsSerialBand ? Command.PhoneInfoSerial("BandFace") : Command.PhoneInfoMiFitness(Region()));

        /// <summary>Band 11 працює каналом Serial Port (Band11.cs); для інших браслетів — null, тобто BLE</summary>
        static string SerialName(string name) => BandRoute.Serial(name) ? name : null;

        bool _searching, _quiet; int _searchGen;   // _quiet — спроба, якої картка не показує
        const int SearchSeconds = 120, SearchEvery = 20;

        /// <summary>Band 11 не відповідає (після сну чи перезавантаження комп'ютера він деякий час мовчить): дві хвилини тихо пробуємо
        /// підключитися кожні 20 с, картка каже лише «Не підключено». Не вийшло — підказка, як спарити заново, і кнопка нового пошуку</summary>
        /// <param name="now">перша спроба одразу; false — браслет щойно не відповів, перша спроба через 20 с</param>
        /// <param name="show">запуск програми або кнопка: першу спробу видно на картці, решта тихі</param>
        async Task SearchAsync(bool now, bool show = false)
        {
            if (_ble.IsConnected || _connecting || _scanning && !show || _waitAddr != 0 || !KeyValid || Storage.LoadText("auto") != "1") return;
            if (!SavedBand(out var address, out var name) || !BandRoute.Serial(name)) return;
            int my = ++_searchGen;
            _searching = true;
            _ble.StopScan(); _scanning = false; DeviceList.Children.Clear();
            AddLog("band 11: searching");
            RefreshBand();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double next = now ? 0 : SearchEvery;
            int notPaired = 0;
            while (my == _searchGen && clock.Elapsed.TotalSeconds < SearchSeconds && !_ble.IsConnected && _waitAddr == 0)
            {
                if (clock.Elapsed.TotalSeconds < next || _connecting || _busy || _link.Busy) { await Task.Delay(250); continue; }
                next = clock.Elapsed.TotalSeconds + SearchEvery;
                _quiet = !show; show = false;
                await ConnectTo(address, name, true);
                if (my != _searchGen) return;
                _quiet = false;
                // одразу після запуску Windows може ще не бачити спарювання; двічі поспіль — його справді немає
                if (!_ble.IsConnected && _ble.NotPaired) { if (++notPaired == 2) break; } else notPaired = 0;
            }
            if (my != _searchGen) return;
            _searching = false;
            if (!_ble.IsConnected && _waitAddr == 0 && !_ble.RadioOff) { _silentAddr = address; _silentName = name; }
            AddLog("band 11: search ended, connected=" + _ble.IsConnected);
            RefreshBand();
        }

        void StopSearch() { _searchGen++; _searching = _quiet = false; }

        /// <summary>Комп'ютер прокинувся: перевіряємо, чи браслет відповідає; ні — починається тихий пошук</summary>
        void OnPower(object sender, PowerModeChangedEventArgs e)
        {
            // сон з відкритим каналом вішає Bluetooth браслета: закриваємо до сну
            if (e.Mode == PowerModes.Suspend) Dispatcher.Invoke(() => { _asleep = true; CheckSignal(); });
            if (e.Mode != PowerModes.Resume) return;
            Dispatcher.BeginInvoke(new Action(async () =>
            {
                AddLog("computer woke up");
                await Task.Delay(2000);
                if (_ble.IsSerialBand && _ble.IsConnected) await RefreshActiveFaceAsync(true);
                else if (!_searching) await SearchAsync(true);
                _asleep = false; CheckSignal();
            }));
        }

        bool _returning; DateTime _lastReturn = DateTime.MinValue;

        /// <summary>Band 11 на останню дію не відповів: одна тиха спроба, коли вікно знову активне або ввімкнули Bluetooth. Вдалася — далі BandBack</summary>
        async Task ReturnAsync()
        {
            if (_searching || !_ble.Away || _returning || _connecting || _busy || _link.Busy || !KeyValid || (DateTime.Now - _lastReturn).TotalSeconds < SearchEvery || _ble.JustFailed(SearchEvery)) return;
            _returning = true;
            try { await FacesAsync(Bytes.ParseHex(KeyBox.Text)); }
            catch (Exception ex) { AddLog("band 11: " + ex.Message); SilentFromSaved(); RefreshBand(); }
            finally { _returning = false; _lastReturn = DateTime.Now; }
        }

        /// <summary>Браслет знову відповідає</summary>
        void BandBack()
        {
            AddLog("connected again");
            _silentAddr = 0;
            if (_ble.IsSerialBand)
            {
                _connectError = null;
                Storage.SaveText("auto", "1");
                RefreshBand();
                _ = ActivateAsync();
                return;
            }
            RefreshBand(); _live.Connected(); _ = RefreshActiveFaceAsync(true);
        }

        /// <summary>Band 11: прибрати превʼю з браслета й дати дії завершитися до закриття каналу. Для BLE — нічого</summary>
        async Task GoodbyeSerialAsync()
        {
            var key = BandKey;
            if (_link.PreviewLeft && key != null) await Task.WhenAny(_link.ClosePreviewAsync(key), Task.Delay(1500));
            if (_ble.OnSerial) await _link.GoodbyeAsync();
        }

        /// <summary>Вихід: вікна вже не видно, програма ще мить чекає, поки канал Band 11 закриється правильно</summary>
        void CloseSerialOnExit()
        {
            if (!_ble.OnSerial) return;
            var frame = new System.Windows.Threading.DispatcherFrame();
            async void Run()
            {
                try { await Task.WhenAny(GoodbyeSerialAsync(), Task.Delay(2200)); }
                catch (Exception) { }
                finally { frame.Continue = false; }
            }
            Run();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }

        Task<List<WatchfaceEntry>> FacesAsync(byte[] key) => _link.RunAsync(key, async (session, reused) =>
            WatchfaceEntry.List(await session.CommandAsync(Command.WatchfaceListRequest(), _link.Timeout(reused))), null, true);   // сам список показу превʼю не перериває

        /// <summary>Що зараз на браслеті й котрий циферблат на екрані — для магазину, редактора й головної</summary>
        void ApplyFaces(List<WatchfaceEntry> list)
        {
            _lastFaceSync = DateTime.Now;
            var active = list.FirstOrDefault(x => x.IsActive)?.Id;
            _facesRead = true;
            _bandFaces = list;
            _installedIds = list.Select(x => x.Id).ToList();
            EditorTab.SetActiveFace(active);
            EditorTab.SetInstalledFaces(_installedIds);
            SetActiveId(active);
        }
    }
}
