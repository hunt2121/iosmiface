// SPDX-License-Identifier: MIT
// Спільна довга сесія з браслетом: через неї працюють усі вкладки, встановлення й сповіщення (див. Protocol/BandLink.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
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
            _ble.TurnedOn += () => Dispatcher.BeginInvoke(new Action(async () => { await Task.Delay(1000); await ReturnAsync(); }));
        }

        static Task LoginAsync(BandSession s, byte[] key) => s.AuthenticateAsync(key, "Windows PC", "UK", Command.PhoneInfoMiFitness(Region()));

        /// <summary>Band 11 працює каналом Serial Port (Band11.cs); для інших браслетів — null, тобто BLE</summary>
        static string SerialName(string name) => BandRoute.Serial(name) ? name : null;

        bool _returning; DateTime _lastReturn = DateTime.MinValue;

        /// <summary>Band 11 на останню дію не відповів: одна тиха спроба, коли вікно знову активне або ввімкнули Bluetooth. Вдалася — далі BandBack</summary>
        async Task ReturnAsync()
        {
            if (!_ble.Away || _returning || _connecting || _busy || _link.Busy || !KeyValid || (DateTime.Now - _lastReturn).TotalSeconds < 3) return;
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
