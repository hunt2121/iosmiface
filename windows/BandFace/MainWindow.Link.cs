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

        void InitLink() => _link = new BandLink(
            () => new BandSession(_ble, NewConfig()),
            s => _session = s,
            LoginAsync);

        static Task LoginAsync(BandSession s, byte[] key) => s.AuthenticateAsync(key, "Windows PC", "UK", Command.PhoneInfoMiFitness(Region()));

        /// <summary>Нове спарювання через Serial Port; ключа немає — null (по BLE)</summary>
        Func<Action, Task> SerialPairingFor(ulong address, string name)
        {
            var saved = Storage.LoadKeyFor(address, name);
            var key = Bytes.ParseHex(saved.Length > 0 ? saved : KeyBox.Text);
            if (key == null || key.Length != 16) return null;
            return check => SerialPairing.RunAsync(address, t => new BandSession(t, NewConfig()), s => LoginAsync(s, key), check, AddLogSafe);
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
