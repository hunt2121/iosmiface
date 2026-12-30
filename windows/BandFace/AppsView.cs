// SPDX-License-Identifier: LicenseRef-BandFace
// Вкладка «Застосунки»: встановлення .rpk на браслет і список того, що на ньому вже є (як екран «Застосунки» в iOS).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using BandFace.Creator;
using BandFace.Protocol;
using Microsoft.Win32;

namespace BandFace
{
    interface IAppsHost
    {
        bool Connected { get; }
        bool Busy { get; }
        /// <summary>null — список ще не прочитано</summary>
        List<RpkInfo> Apps { get; }
        Task RefreshAsync();
        Task InstallAsync(RpkFile file, bool update, Action<int, int> progress);
        Task DeleteAsync(RpkInfo app);
        string Describe(Exception ex);
    }

    sealed class AppsView : UserControl
    {
        readonly IAppsHost _host;
        readonly StackPanel _page = new StackPanel { Margin = new Thickness(0, 0, 0, 24) };
        RpkFile _file;
        BitmapSource _icon;
        string _message, _progressText;
        bool _error, _reading, _unread;
        /// <summary>Частка передачі; null — встановлення не йде</summary>
        double? _progress;
        string _deleting;

        public AppsView(IAppsHost host)
        {
            _host = host;
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 1000 });
            grid.Children.Add(_page);
            Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 26, 0), Content = grid };
            Render();
        }

        static Style StyleOf(string key) => (Style)Application.Current.FindResource(key);
        static T With<T>(T e, DependencyProperty p, string key) where T : FrameworkElement { e.SetResourceReference(p, key); return e; }
        static TextBlock Text(string text, double size, string color = "Text") =>
            With(new TextBlock { Text = text, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis }, TextBlock.ForegroundProperty, color);

        /// <summary>Вкладку відкрито</summary>
        public void Opened() { Render(); Read(); }

        /// <summary>Змінився браслет, список на ньому або він зайнятий</summary>
        public void BandChanged() { Render(); if (IsVisible) Read(); }

        /// <summary>Читає список, якщо його ще немає</summary>
        async void Read()
        {
            if (_reading || !_host.Connected || _host.Busy || _host.Apps != null) return;
            _reading = true;
            try { await _host.RefreshAsync(); _unread = false; }
            catch (Exception ex) { _host.Describe(ex); _unread = true; }
            finally { _reading = false; }
            Render();
        }

        public void Load(string path)
        {
            if (_progress != null) return;
            _message = null;
            try { Load(new RpkFile(File.ReadAllBytes(path))); }
            catch (Exception) { _file = null; _icon = null; _message = S.Get("rpkBad"); _error = true; Render(); }
        }

        internal void Load(RpkFile file)
        {
            _file = file;
            _icon = ThumbCache.Load(file.Icon);
            Render();
        }

        void Pick()
        {
            var dlg = new OpenFileDialog { Filter = "RPK (*.rpk)|*.rpk|*.*|*.*" };
            if (dlg.ShowDialog(Window.GetWindow(this)) == true) Load(dlg.FileName);
        }

        async void Install(bool update)
        {
            var file = _file;
            if (file == null || _host.Busy) return;
            _message = null; _progress = 0; _progressText = S.Get("appOpening");
            Render();
            try
            {
                await _host.InstallAsync(file, update, (sent, total) =>
                {
                    if (_progress == null) return;
                    _progress = (double)sent / Math.Max(1, total);
                    _progressText = sent >= total ? S.Get("appVerifying") : S.Get("progress", sent, total);
                    Render();
                });
                _message = S.Get(update ? "appUpdated" : "appInstalled"); _error = false;
            }
            catch (Exception ex) { _message = _host.Describe(ex); _error = true; }
            _progress = null;
            Render();
        }

        async void Delete(RpkInfo app)
        {
            if (!_host.Connected || _host.Busy || !ConfirmDialog.Ask(Window.GetWindow(this), S.Get("appDeleteAsk", app.Name), S.Get("againFile"), S.Get("delete"))) return;
            _message = null; _deleting = app.Id;
            Render();
            try { await _host.DeleteAsync(app); _message = S.Get("appDeleted"); _error = false; }
            catch (Exception ex) { _message = _host.Describe(ex); _error = true; }
            _deleting = null;
            Render();
        }

        // MARK: Вигляд

        void Render()
        {
            _page.Children.Clear();
            var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 18) };
            var h = Text(S.Get("apps"), 28); h.FontWeight = FontWeights.SemiBold;
            title.Children.Add(h);
            var chip = Text("NEW", 11, "Ok"); chip.FontWeight = FontWeights.SemiBold;
            title.Children.Add(new Border { Style = StyleOf("NewChip"), Margin = new Thickness(12, 4, 0, 0), Child = chip });
            _page.Children.Add(title);
            _page.Children.Add(InstallCard());
            _page.Children.Add(ListCard());
        }

        Border Card(string caption, UIElement content)
        {
            var sp = new StackPanel();
            var c = Text(LangPack.Upper(caption), 13, "Sub"); c.Margin = new Thickness(0, 0, 0, 12);
            sp.Children.Add(c);
            sp.Children.Add(content);
            return new Border { Style = StyleOf("CardBox"), Child = sp };
        }

        /// <summary>Круглий значок, як на браслеті; немає — чотири сірі квадратики</summary>
        static FrameworkElement Icon(BitmapSource image, double size, double rim)
        {
            var g = new Grid { Width = size + 2 * rim, Height = size + 2 * rim, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(new Ellipse { Fill = new SolidColorBrush(Color.FromRgb(0x7A, 0x7A, 0x7A)) });
            // Під картинкою на 1 менше: інакше чорне просвічує крізь її згладжений край темною лінією біля рамки
            g.Children.Add(new Ellipse { Margin = new Thickness(image == null ? rim : rim + 1), Fill = Brushes.Black });
            if (image != null)
            {
                var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
                g.Children.Add(new Ellipse { Margin = new Thickness(rim), Fill = brush });
            }
            else
            {
                var c = new Canvas { Width = 26, Height = 26 };
                c.Children.Add(new Path { Data = (Geometry)Application.Current.FindResource("AppsGeometry"), Fill = new SolidColorBrush(Color.FromRgb(0x57, 0x57, 0x57)) });
                g.Children.Add(new Viewbox { Width = size * 0.42, Height = size * 0.42, Child = c });
            }
            return g;
        }

        Border InstallCard()
        {
            var existing = _file == null ? null : _host.Apps?.FirstOrDefault(a => a.Id == _file.Id);
            bool update = existing?.VersionCode != null && _file.VersionCode > existing.VersionCode.Value;
            bool already = existing != null && !update;

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(400) });
            g.Children.Add(Icon(_icon, 72, 3));

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 0, 20, 0) };
            var name = Text(_file?.Name ?? S.Get("noFile"), 18); name.FontWeight = FontWeights.SemiBold;
            info.Children.Add(name);
            var size = _file == null ? S.Get("appFormat")
                : (_file.VersionName.Length > 0 ? S.Get("appVersion", _file.VersionName) + " · " : "") + (_file.Size + 512) / 1024 + " " + S.Get("kb");
            var second = Text(size, 12, "Sub"); second.Margin = new Thickness(0, 4, 0, 2);
            info.Children.Add(second);
            TextBlock line;
            if (_message != null && _progress == null) line = Text(_message, 12, _error ? "Err" : "Ok");
            else if (_file == null) line = Text(S.Get("pickHint"), 12, "Sub");
            else if (already && _progress == null) line = Text(S.Get("rpkAlready"), 12, "Sub");
            else if (_file.Compatibility == RpkCompatibility.Compatible) line = Text("✓ " + S.Get("compatible"), 12, "Ok");
            else
            {
                line = Text(S.Get(_file.Compatibility == RpkCompatibility.NotForBand ? "notForBand" : "notGuaranteed"), 12);
                line.Foreground = new SolidColorBrush(Color.FromRgb(0xE0, 0x8A, 0x1E));
            }
            line.TextTrimming = TextTrimming.None; line.TextWrapping = TextWrapping.Wrap;
            info.Children.Add(line);
            Grid.SetColumn(info, 1);
            g.Children.Add(info);

            FrameworkElement right;
            if (_progress != null)
            {
                var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                p.Children.Add(new ProgressBar { Minimum = 0, Maximum = 1, Value = _progress.Value });
                var row = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                row.Children.Add(Text(_progressText, 12, "Sub"));
                var pct = Text((int)(_progress.Value * 100) + "%", 12, "Sub"); pct.HorizontalAlignment = HorizontalAlignment.Right;
                row.Children.Add(pct);
                p.Children.Add(row);
                right = p;
            }
            else
            {
                var b = new Grid { VerticalAlignment = VerticalAlignment.Center };
                b.ColumnDefinitions.Add(new ColumnDefinition());
                b.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
                b.ColumnDefinitions.Add(new ColumnDefinition());
                var pick = new Button { Style = StyleOf(_file == null ? "PrimaryBtn" : "Btn"), Height = 40, Content = S.Get(_file == null ? "pick" : "pickOtherShort"), IsEnabled = !_host.Busy };
                pick.Click += (s, e) => Pick();
                var put = new Button { Style = StyleOf("PrimaryBtn"), Height = 40, Content = S.Get(update ? "storeUpdate" : "install"), IsEnabled = _file != null && !already && _host.Connected && !_host.Busy };
                if (_file != null && !_host.Connected) { put.ToolTip = S.Get("storeConnect"); ToolTipService.SetShowOnDisabled(put, true); }
                put.Click += (s, e) => Install(update);
                Grid.SetColumn(put, 2);
                b.Children.Add(pick); b.Children.Add(put);
                right = b;
            }
            Grid.SetColumn(right, 2);
            g.Children.Add(right);
            return Card(S.Get("appInstallCard"), g);
        }

        Border ListCard()
        {
            var apps = _host.Apps;
            if (apps == null || apps.Count == 0)
                return Card(S.Get("appListCard"), Text(S.Get(!_host.Connected ? "appListConnect" : apps == null ? (_unread && !_reading ? "appListUnread" : "appListLoading") : "appListEmpty"), 14, "Sub"));
            var sp = new StackPanel();
            for (int i = 0; i < apps.Count; i++)
            {
                var app = apps[i];
                if (i > 0) sp.Children.Add(With(new Border { Height = 1, Margin = new Thickness(0, 11, 0, 11) }, Border.BackgroundProperty, "CardBorder"));
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(Icon(ThumbCache.Apps.Get(app.Id), 44, 2));
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 12, 0) };
                text.Children.Add(Text(app.Name, 15));
                var id = Text(app.Id, 12, "Sub"); id.Margin = new Thickness(0, 2, 0, 0);
                text.Children.Add(id);
                Grid.SetColumn(text, 1);
                row.Children.Add(text);
                FrameworkElement end;
                if (_deleting == app.Id) { end = Text(S.Get("appDeleting"), 12, "Sub"); end.VerticalAlignment = VerticalAlignment.Center; }
                else
                {
                    var more = new Button { Style = StyleOf("IconBtn"), Content = "\uE712", Height = 34, BorderThickness = new Thickness(0), Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center, IsEnabled = _host.Connected && !_host.Busy };
                    more.Click += (s, e) =>
                    {
                        var menu = new ContextMenu();
                        Ui.MenuAdd(menu, S.Get("delete"), "\uE74D", () => Delete(app), danger: true);
                        Ui.MenuBelow(menu, more, alignRight: true);
                        menu.IsOpen = true;
                    };
                    end = more;
                }
                Grid.SetColumn(end, 2);
                row.Children.Add(end);
                sp.Children.Add(row);
            }
            return Card(S.Get("appListCard"), sp);
        }
    }

    /// <summary>Підтвердження видалення в кольорах теми</summary>
    static class ConfirmDialog
    {
        public static bool Ask(Window owner, string title, string text, string action)
        {
            bool yes = false;
            var w = new Window
            {
                Owner = owner, Title = "BandFace", SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, FontFamily = new FontFamily("Segoe UI"),
                Background = (Brush)Application.Current.FindResource("Bg"),
            };
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20), Width = 380 };
            sp.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(new TextBlock { Text = text, FontSize = 13, Margin = new Thickness(0, 6, 0, 18), Foreground = (Brush)Application.Current.FindResource("Sub"), TextWrapping = TextWrapping.Wrap });
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var no = new Button { Content = S.Get("cloudCancel"), Style = (Style)Application.Current.FindResource("Btn"), Height = 40, IsCancel = true };
            var ok = new Button { Content = action, Style = (Style)Application.Current.FindResource("DangerBtn"), Height = 40 };
            ok.Click += (s, e) => { yes = true; w.Close(); };
            Grid.SetColumn(ok, 2);
            row.Children.Add(no); row.Children.Add(ok);
            sp.Children.Add(row);
            w.Content = sp;
            w.ShowDialog();
            return yes;
        }
    }
}
