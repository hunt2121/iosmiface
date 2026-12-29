// SPDX-License-Identifier: LicenseRef-BandFace
// Сповіщення на пристрій: вітання при підключенні та пересилання сповіщень Windows (WhatsApp, Telegram, інші).
// Надсилаються у спільній сесії (BandLink), по черзі з рештою дій.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using BandFace.Protocol;

namespace BandFace
{
    public partial class MainWindow
    {
        readonly Queue<WinNotifications.Note> _notes = new Queue<WinNotifications.Note>();
        bool _sendingNotes;
        int _noteId = Environment.TickCount & 0xFFFF;

        int NextNoteId() => ++_noteId;

        static HashSet<string> ForwardKinds()
        {
            var v = Storage.LoadText("notifyApps");
            return new HashSet<string>((string.IsNullOrEmpty(v) ? "wa,tg" : v).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
        }

        void Welcome_Click(object sender, RoutedEventArgs e) => Storage.SaveText("notifyWelcome", WelcomeSwitch.IsChecked == true ? "" : "0");

        async void Forward_Click(object sender, RoutedEventArgs e)
        {
            bool on = ForwardSwitch.IsChecked == true;
            Storage.SaveText("notifyForward", on ? "1" : "");
            if (on) await StartForwardAsync();
            else { WinNotifications.Stop(); RefreshForward(null); }
        }

        void ForwardApps_Click(object sender, RoutedEventArgs e)
        {
            var l = new List<string>();
            if (AppWa.IsChecked == true) l.Add("wa");
            if (AppTg.IsChecked == true) l.Add("tg");
            if (AppOther.IsChecked == true) l.Add("other");
            Storage.SaveText("notifyApps", l.Count == 0 ? "," : string.Join(",", l));
        }

        async Task StartForwardAsync()
        {
            var err = await WinNotifications.StartAsync();
            AddLog("notifications: " + (err ?? "listening"));
            RefreshForward(err);
        }

        void RefreshForward(string err)
        {
            bool on = ForwardSwitch.IsChecked == true;
            ForwardApps.IsEnabled = on;
            RowForwardDesc.Text = err != null ? S.Get("forwardFail", err)
                                : on && WinNotifications.Running ? S.Get("forwardOn")
                                : S.Get("forwardDesc");
            RowForwardDesc.Foreground = (System.Windows.Media.Brush)FindResource(err != null ? "Err" : "Sub");
        }

        void OnWindowsNotification(WinNotifications.Note n)
        {
            // у журнал — кожне сповіщення Windows, яке побачили, навіть якщо його не пересилаємо
            AddLog("windows toast: «" + n.App + "» → " + WinNotifications.Kind(n.App) + (ForwardSwitch.IsChecked == true && ForwardKinds().Contains(WinNotifications.Kind(n.App)) ? "" : " (skip)"));
            if (ForwardSwitch.IsChecked != true) return;
            // власні сповіщення BandFace не пересилаємо
            if ((n.App ?? "").IndexOf("BandFace", StringComparison.OrdinalIgnoreCase) >= 0) return;
            if (!ForwardKinds().Contains(WinNotifications.Kind(n.App))) return;
            AddLog("notification from " + n.App);
            lock (_notes) { _notes.Enqueue(n); while (_notes.Count > 8) _notes.Dequeue(); }
            _ = SendNotesAsync();
        }

        /// <summary>Надсилає чергу одним сеансом; пристрій не підключений — сповіщення пропадають (як на телефоні без зв'язку)</summary>
        async Task SendNotesAsync(bool test = false)
        {
            if (_sendingNotes) return;
            var key = Bytes.ParseHex(KeyBox.Text);
            if (key == null || key.Length != 16 || !_ble.IsConnected && (!_ble.Away || !test && (_searching || _ble.JustFailed(SearchEvery))))
            {
                lock (_notes) _notes.Clear();
                if (test) SetStatus(S.Get(key == null || key.Length != 16 ? "needKey" : "needBand"), true);
                return;
            }
            _sendingNotes = true;
            try
            {
                await _link.RunAsync(key, async (session, reused) =>
                {
                    await _link.ProbeAsync(session, reused);
                    var icons = new IconResponder(session, AddLogSafe);
                    try
                    {
                        while (true)
                        {
                            WinNotifications.Note n;
                            lock (_notes) { if (_notes.Count == 0) break; n = _notes.Dequeue(); }
                            var kind = WinNotifications.Kind(n.App);
                            var appName = kind == "wa" ? "WhatsApp" : kind == "tg" ? "Telegram" : (string.IsNullOrEmpty(n.App) ? "Windows" : n.App);
                            await session.SendAsync(Command.Notification(NextNoteId(), n.Package ?? WinNotifications.PackageFor(kind, n.App), appName, Cut(BandText.Clean(n.Title), 64), Cut(BandText.Clean(n.Body), 400), n.Time));
                            AddLog("notification sent: " + appName);
                            await Task.Delay(250);
                        }
                        // пристрій має встигнути показати сповіщення й попросити значок
                        if (_ble.IsSerialBand) await icons.SettleAsync(500, 20000, 500); else await icons.SettleAsync(2500, 20000);
                    }
                    finally { icons.Detach(); }
                    return true;
                });
            }
            catch (Exception ex) { AddLog("notification: " + ex.Message); if (test) SetStatus(Describe(ex), true); }
            finally { _sendingNotes = false; }
            // поки надсилали, могли прийти нові
            bool more; lock (_notes) more = _notes.Count > 0;
            if (more) _ = SendNotesAsync();
        }

        static string Cut(string s, int max) => s == null ? "" : s.Length <= max ? s : s.Substring(0, max - 1) + "…";
    }
}
