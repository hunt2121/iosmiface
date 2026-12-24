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
            _link.Silent += () => _ble.RelinkSerial();
        }

        static Task LoginAsync(BandSession s, byte[] key) => s.AuthenticateAsync(key, "Windows PC", "UK", Command.PhoneInfoMiFitness(Region()));

        /// <summary>Band 11 працює каналом Serial Port (Band11.cs); для інших браслетів — null, тобто BLE</summary>
        SerialPlan SerialPlanFor(ulong address, string name)
        {
            if (!BandRoute.Serial(name)) return null;
            var saved = Storage.LoadKeyFor(address, name);
            var key = Bytes.ParseHex(saved.Length > 0 ? saved : KeyBox.Text);
            return new SerialPlan
            {
                Name = name,
                Session = (t, started, accepted) => { var c = NewConfig(); c.AuthStarted = started; c.KeyAccepted = accepted; return new BandSession(t, c); },
                Login = s => LoginAsync(s, key ?? new byte[0]),
            };
        }

        Action _whenBack;   // що зробити, коли Band 11, якого не було під час запуску, з'явиться

        /// <summary>Band 11: завершити сесію до закриття каналу. Для BLE — нічого</summary>
        Task GoodbyeSerialAsync() => _ble.OnSerial ? _link.GoodbyeAsync() : Task.CompletedTask;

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
