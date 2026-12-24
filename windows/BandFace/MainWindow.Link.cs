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
            _link.Silent += () => _ble.Relink();
        }

        static Task LoginAsync(BandSession s, byte[] key) => s.AuthenticateAsync(key, "Windows PC", "UK", Command.PhoneInfoMiFitness(Region()));

        /// <summary>Нове спарювання (див. SerialPairing.cs); ключа немає — null</summary>
        PairingPlan PlanFor(ulong address, string name)
        {
            var saved = Storage.LoadKeyFor(address, name);
            var key = Bytes.ParseHex(saved.Length > 0 ? saved : KeyBox.Text);
            if (key == null || key.Length != 16) return null;
            var id = address.ToString("X");
            return new PairingPlan
            {
                Done = Storage.LoadText("pairedBands").Split('|').Contains(id),
                Finished = () => { var all = Storage.LoadText("pairedBands").Split('|').Where(x => x.Length > 0).ToList(); if (!all.Contains(id)) { all.Add(id); Storage.SaveText("pairedBands", string.Join("|", all)); } },
                Session = (t, started, accepted) => { var c = NewConfig(); c.AuthStarted = started; c.KeyAccepted = accepted; return new BandSession(t, c); },
                Paired = () => Dispatcher.BeginInvoke(new Action(() => { if (_connecting) SetStatus(S.Get("phAuth"), false); })),
                Login = s => LoginAsync(s, key),
                Welcome = async s =>
                {
                    try { await s.CommandAsync(Command.AfterAuthMiFitness, 2000); } catch (BandException) { }
                    await SendWelcomeAsync(s);
                    _welcomed = true;
                },
            };
        }

        bool _welcomed;   // вітання вже показано під час спарювання

        /// <summary>Вітання на екрані пристрою: заодно видно, що зв'язок і вхід працюють</summary>
        async Task SendWelcomeAsync(BandSession session)
        {
            var icons = new IconResponder(session, AddLogSafe);
            try
            {
                await session.SendAsync(Command.Notification(NextNoteId(), NotifyIcons.OwnPackage, "BandFace", S.Get("welcomeTitle"), WelcomeLine(), DateTime.Now));
                AddLog("welcome sent");
                await icons.SettleAsync(1500, 20000);
            }
            finally { icons.Detach(); }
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
