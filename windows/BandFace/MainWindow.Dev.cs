using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using BandFace.Protocol;

namespace BandFace
{
    /// <summary>Налаштування розробника: експериментальні режими (за замовчуванням вимкнені) і сесія для режиму G.</summary>
    public partial class MainWindow
    {
        // ---------- Режим G: сесія після оновлення стану лишається відкритою для встановлення ----------

        BandSession _kept;
        int _keptToken;

        /// <summary>Лишає відкриту автентифіковану сесію на 15 с; якщо встановлення не почнеться — закриваємо.</summary>
        void KeepOpen(BandSession session)
        {
            _kept = session;
            int token = ++_keptToken;
            AddLog("session kept open for the next install (mode G)", true);
            Task.Delay(15000).ContinueWith(_ => Dispatcher.BeginInvoke(new Action(async () =>
            {
                if (_keptToken == token && _kept == session) await CloseKeptAsync();
            })));
        }

        /// <summary>Закриває сесію, залишену режимом G (якщо є).</summary>
        async Task CloseKeptAsync()
        {
            var k = _kept;
            _kept = null; _keptToken++;
            if (k == null) return;
            try { await k.CloseAsync(); } catch (Exception) { }
            try { k.Dispose(); } catch (Exception) { }
            if (ReferenceEquals(_session, k)) _session = null;
        }

        // ---------- Панель режимів у «Налаштування → Журнал» ----------

        readonly List<KeyValuePair<TextBlock, string>> _devTexts = new List<KeyValuePair<TextBlock, string>>();
        ComboBox _devPair, _devWindow, _devLowLat;
        CheckBox _devFb0;
        Button _devCopy, _devSave;
        TextBlock _devSummary;
        bool _devLoading;

        TextBlock MakeDevLabel(string key, double size = 14, bool sub = false)
        {
            var t = new TextBlock { FontSize = size, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 16, 0) };
            if (sub) t.SetResourceReference(TextBlock.ForegroundProperty, "Sub");
            _devTexts.Add(new KeyValuePair<TextBlock, string>(t, key));
            return t;
        }

        Grid DevRow(string key, FrameworkElement control)
        {
            var g = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var l = MakeDevLabel(key);
            Grid.SetColumn(l, 0);
            control.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(control, 1);
            g.Children.Add(l); g.Children.Add(control);
            return g;
        }

        CheckBox MakeDevSwitch(Action<bool> set)
        {
            var c = new CheckBox { Style = (Style)FindResource("Switch"), HorizontalAlignment = HorizontalAlignment.Right };
            c.Click += (s, e) => { if (_devLoading) return; set(c.IsChecked == true); UpdateDevSummary(); };
            return c;
        }

        void BuildDevPanel()
        {
            DevPanel.Children.Clear(); _devTexts.Clear();
            DevPanel.Children.Add(MakeDevLabel("devPairTitle", 13, true));
            _devPair = new ComboBox { Margin = new Thickness(0, 6, 0, 0) };
            _devPair.SelectionChanged += (s, e) =>
            {
                if (_devLoading || _devPair.SelectedIndex < 0) return;
                DevSettings.PairMode = _devPair.SelectedIndex;
                _devFb0.IsEnabled = DevSettings.PairMode != 0;
                UpdateDevSummary();
            };
            DevPanel.Children.Add(_devPair);
            _devFb0 = MakeDevSwitch(v => DevSettings.FallbackMode0 = v);
            DevPanel.Children.Add(DevRow("devFb0", _devFb0));

            var spacer = MakeDevLabel("devSpeedTitle", 13, true); spacer.Margin = new Thickness(0, 18, 0, 0);
            DevPanel.Children.Add(spacer);
            var a = MakeDevSwitch(v => DevSettings.RefreshPdu = v); a.IsChecked = DevSettings.RefreshPdu; DevPanel.Children.Add(DevRow("devA", a));
            var b = MakeDevSwitch(v => DevSettings.SubscribeBoth = v); b.IsChecked = DevSettings.SubscribeBoth; DevPanel.Children.Add(DevRow("devB", b));
            var c = MakeDevSwitch(v => DevSettings.SequentialAck = v); c.IsChecked = DevSettings.SequentialAck; DevPanel.Children.Add(DevRow("devC", c));
            var d = MakeDevSwitch(v => DevSettings.FastStart = v); d.IsChecked = DevSettings.FastStart; DevPanel.Children.Add(DevRow("devD", d));

            _devWindow = new ComboBox { Width = 120 };
            foreach (var w in new[] { "12", "18", "24" }) _devWindow.Items.Add(w);
            _devWindow.SelectionChanged += (s, e) =>
            {
                if (_devLoading || _devWindow.SelectedIndex < 0) return;
                DevSettings.FileWindow = new[] { 12, 18, 24 }[_devWindow.SelectedIndex];
                UpdateDevSummary();
            };
            DevPanel.Children.Add(DevRow("devE", _devWindow));

            _devLowLat = new ComboBox { Width = 120 };
            _devLowLat.SelectionChanged += (s, e) =>
            {
                if (_devLoading || _devLowLat.SelectedIndex < 0) return;
                DevSettings.LowLatency = _devLowLat.SelectedIndex - 1;   // 0 — вимкнено, далі значення 0/1/2
                UpdateDevSummary();
            };
            DevPanel.Children.Add(DevRow("devF", _devLowLat));

            var g = MakeDevSwitch(v => DevSettings.OneSession = v); g.IsChecked = DevSettings.OneSession; DevPanel.Children.Add(DevRow("devG", g));

            _devCopy = new Button { Style = (Style)FindResource("Btn"), Height = 34, Padding = new Thickness(18, 0, 18, 0), Margin = new Thickness(0, 16, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            _devCopy.Click += (s, e) =>
            {
                try { Clipboard.SetText(CurrentSummaryText() + Environment.NewLine + Environment.NewLine + (_log.Length == 0 ? S.Get("logEmpty") : _log.ToString())); } catch (Exception) { }
            };
            DevPanel.Children.Add(_devCopy);
            _devSave = new Button { Style = (Style)FindResource("Btn"), Height = 34, Padding = new Thickness(18, 0, 18, 0), Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            _devSave.Click += (s, e) => SaveReport();
            DevPanel.Children.Add(_devSave);
            _devSummary = new TextBlock { FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
            _devSummary.SetResourceReference(TextBlock.ForegroundProperty, "Sub");
            DevPanel.Children.Add(_devSummary);
            DevPanel.Visibility = _dev ? Visibility.Visible : Visibility.Collapsed;
            ApplyDevTexts();
        }

        /// <summary>Тексти (мова) і поточні значення елементів панелі.</summary>
        void ApplyDevTexts()
        {
            if (_devPair == null) return;
            _devLoading = true;
            foreach (var p in _devTexts) p.Key.Text = S.Get(p.Value);
            _devPair.Items.Clear();
            for (int i = 0; i < 4; i++) _devPair.Items.Add(S.Get("devPair" + i));
            _devPair.SelectedIndex = DevSettings.PairMode;
            _devFb0.IsChecked = DevSettings.FallbackMode0;
            _devFb0.IsEnabled = DevSettings.PairMode != 0;
            _devWindow.SelectedIndex = Array.IndexOf(new[] { 12, 18, 24 }, DevSettings.FileWindow);
            _devLowLat.Items.Clear();
            _devLowLat.Items.Add(S.Get("devOff"));
            foreach (var v in new[] { "0", "1", "2" }) _devLowLat.Items.Add(v);
            _devLowLat.SelectedIndex = DevSettings.LowLatency + 1;
            _devCopy.Content = S.Get("devCopySummary");
            _devSave.Content = S.Get("devSaveReport");
            _devLoading = false;
            UpdateDevSummary();
        }

        string CurrentSummaryText()
        {
            var last = DevSettings.LastSummary;
            return (string.IsNullOrEmpty(last) ? S.Get("devNoSummary") : last) + Environment.NewLine + "now: " + DevSettings.Describe();
        }

        /// <summary>Один файл для відправки: версія, Windows, поточні режими, усі підсумки встановлень і журнал.</summary>
        void SaveReport()
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("BandFace report " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("version: " + _version);
                try { sb.AppendLine("windows: " + System.Runtime.InteropServices.RuntimeInformation.OSDescription + " (" + Environment.OSVersion.Version + ")"); } catch (Exception) { }
                sb.AppendLine("modes now: " + DevSettings.Describe());
                sb.AppendLine();
                sb.AppendLine("=== summaries of all installs (oldest first) ===");
                var all = Storage.ReadSummaries();
                sb.AppendLine(string.IsNullOrWhiteSpace(all) ? "(none)" : all.TrimEnd());
                sb.AppendLine();
                sb.AppendLine("=== log of this run ===");
                sb.AppendLine(_log.Length == 0 ? S.Get("logEmpty") : _log.ToString());
                var path = Storage.ReportPath("BandFace-report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
                System.IO.File.WriteAllText(path, sb.ToString(), System.Text.Encoding.UTF8);
                AddLog("report saved: " + path, true);
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\"");
            }
            catch (Exception ex) { AddLog("report: " + ex.Message, true); }
        }

        void UpdateDevSummary()
        {
            if (_devSummary != null) _devSummary.Text = CurrentSummaryText();
        }
    }
}
