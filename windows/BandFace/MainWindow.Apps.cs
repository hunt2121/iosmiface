// SPDX-License-Identifier: MIT
// Застосунки .rpk і показ превʼю на браслеті: дії з браслетом у спільній сесії та меню браслета на вкладці «Головна».
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using BandFace.Creator;
using BandFace.Protocol;

namespace BandFace
{
    public partial class MainWindow : ILiveHost, IAppsHost
    {
        AppsView AppsTab;
        LivePreview _live;

        void InitApps()
        {
            AppsTab = new AppsView(this) { Visibility = Visibility.Collapsed };
            PagesHost.Children.Add(AppsTab);
            LivePreview.Shared = _live = new LivePreview(this);
            _live.Changed += () => { RefreshCapsuleBorder(); StoreTab.RefreshLive(); RefreshBandMenu(); };
            _live.SourceChanged += UpdateLive;
            StoreTab.LookChanged += UpdateLive;
        }

        // MARK: Дії в сесії

        BandLink ILiveHost.Link => _link;
        byte[] BandKey { get { var k = Bytes.ParseHex(KeyBox.Text); return k != null && k.Length == 16 ? k : null; } }
        byte[] ILiveHost.Key => BandKey;
        bool BandReady => _ble.IsConnected && !_connecting && KeyValid;
        bool ILiveHost.Ready => BandReady && !_busy;
        bool IAppsHost.Connected => BandReady;
        bool IAppsHost.Busy => _busy || _live != null && _live.Working != LivePreview.WorkKind.None;
        string Device => _ble.IsConnected && _keyAddr != 0 ? _keyAddr.ToString("X") : null;
        string ILiveHost.Device => Device;
        void ILiveHost.Log(string text) => AddLog(text);
        string IAppsHost.Describe(Exception ex) { AddLog("apps: " + ex.Message); return Describe(ex); }

        /// <summary>Застосунки на підключеному браслеті; null — список ще не прочитано</summary>
        List<RpkInfo> IAppsHost.Apps => Device != null && _bandApps.TryGetValue(Device, out var l) ? l : null;
        readonly Dictionary<string, List<RpkInfo>> _bandApps = new Dictionary<string, List<RpkInfo>>();

        List<RpkInfo> AppsRead(string device, List<RpkInfo> list)
        {
            if (device == null || device != Device) return list;
            _bandApps[device] = list;
            AppsTab.BandChanged();
            _live.ListRead(device, list);
            return list;
        }

        async Task<List<RpkInfo>> ReadAppsAsync(byte[] key, bool background)
        {
            var device = Device;
            return AppsRead(device, await _link.RunAsync(key, (session, reused) => new RpkOperations(session).ListAsync(), null, background));
        }

        async Task<List<RpkInfo>> PutAppAsync(byte[] key, RpkFile file, bool update, Action<int, int> progress)
        {
            var device = Device;
            bool sending = false, sentAll = false;
            try
            {
                return AppsRead(device, await _link.RunAsync(key, async (session, reused) =>
                {
                    await _link.ProbeAsync(session, reused);
                    return await new RpkOperations(session).InstallAsync(file, update, (sent, total) =>
                    {
                        sending = true;
                        if (sent >= total) sentAll = true;
                        if (progress != null) Dispatcher.BeginInvoke(new Action(() => progress(sent, total)));
                    });
                }, () => !sending));
            }
            catch (Exception ex) when (sentAll && BandLink.IsLinkProblem(ex))
            {
                // файл передано, а зв'язок обірвався (браслет реєструє застосунок): перевіряємо, щойно Windows його відновить
                AddLog("apps: " + ex.Message + ", checking the list");
                for (int i = 0; i < 8; i++)
                {
                    await Task.Delay(5000);
                    if (!_ble.IsConnected || Device != device) continue;
                    try
                    {
                        var list = await ReadAppsAsync(key, false);
                        if (list.Any(x => x.Id == file.Id && (!update || x.VersionCode == file.VersionCode))) return list;
                    }
                    catch (Exception e) { AddLog("apps: " + e.Message); }
                }
                throw new RpkException(RpkErrorKind.InstallUnconfirmed);
            }
        }

        async Task<List<RpkInfo>> DropAppAsync(byte[] key, string id)
        {
            var device = Device;
            return AppsRead(device, await _link.RunAsync(key, (session, reused) => new RpkOperations(session).DeleteAsync(id)));
        }

        Task<List<RpkInfo>> ILiveHost.ListAppsAsync(byte[] key, bool background) => ReadAppsAsync(key, background);
        Task<List<RpkInfo>> ILiveHost.InstallAppAsync(byte[] key, RpkFile file, bool update, Action<int, int> progress) => PutAppAsync(key, file, update, progress);
        Task<List<RpkInfo>> ILiveHost.DeleteAppAsync(byte[] key, string id) => DropAppAsync(key, id);

        bool _appBusy;

        /// <summary>Дія зі сторінки «Застосунки»: поки триває, інші дії з браслетом чекають</summary>
        async Task AppActionAsync(Func<byte[], Task> action)
        {
            var key = BandKey;
            if (!BandReady || key == null) throw new BandException(ErrorKind.NotConnected);
            _busy = _appBusy = true;
            RefreshBand();
            try { await action(key); }
            finally { _busy = _appBusy = false; RefreshBand(); }
        }

        Task IAppsHost.RefreshAsync() => BandReady && BandKey != null ? ReadAppsAsync(BandKey, true) : Task.CompletedTask;
        Task IAppsHost.InstallAsync(RpkFile file, bool update, Action<int, int> progress) => AppActionAsync(async key =>
        {
            await PutAppAsync(key, file, update, progress);
            ThumbCache.Apps.Put(file.Id, ThumbCache.Load(file.Icon));
            if (file.Id == BandLink.PreviewAppId) _link.ForgetPreviewApp();
        });
        Task IAppsHost.DeleteAsync(RpkInfo app) => AppActionAsync(async key =>
        {
            await DropAppAsync(key, app.Id);
            ThumbCache.Apps.Remove(app.Id);
            if (app.Id == BandLink.PreviewAppId) _link.ForgetPreviewApp();
        });

        static string DescribeApp(RpkException ex)
        {
            switch (ex.Kind)
            {
                case RpkErrorKind.InvalidFile: return S.Get("rpkBad");
                case RpkErrorKind.AlreadyInstalled: return S.Get("rpkAlready");
                case RpkErrorKind.Rejected:
                    return ex.Status == -1 ? S.Get("rpkBusy") : ex.Status == -2 ? S.Get("rpkExists") : ex.Status == -3 ? S.Get("rpkSpace")
                        : ex.Status == -4 ? S.Get("rpkBattery") : S.Get("rpkRejected", ex.Status);
                case RpkErrorKind.TransferDenied: return S.Get("rpkDenied");
                case RpkErrorKind.TooManyParts: return S.Get("rpkTooBig");
                case RpkErrorKind.MissingSha: return S.Get("rpkNoSha");
                case RpkErrorKind.InstallFailed: return S.Get("rpkFailed", ex.Status);
                case RpkErrorKind.InstallUnconfirmed: return S.Get("rpkUnconfirmed");
                case RpkErrorKind.DeleteUnconfirmed: return S.Get("rpkDeleteUnconfirmed");
                default: return S.Get("rpkResponse");
            }
        }

        // MARK: Показ превʼю на браслеті

        /// <summary>Відбиток вибраного файла й те, що зараз у капсулі: для показу на браслеті</summary>
        bool _facesRead;
        string _faceHash;
        BitmapSource _still;
        string HomeLiveId => _face == null || _faceHash == null ? null : _faceHash + "/" + _lookStyle + "/" + _lookColor;

        /// <summary>Перегляд редактора важливіший; далі — відкрита вкладка. Циферблати, які вже є на браслеті, не показуємо</summary>
        void UpdateLive()
        {
            if (_live == null) return;
            LiveTarget t = null;
            if (_live.Editor != null) t = _live.InEditor ? _live.Editor : null;
            else if (!_facesRead) t = null;   // ще не знаємо, що вже є на браслеті
            else if (OnFacesPage)
            {
                if (HomeLiveId != null && _still != null && !_installedIds.Contains(_face.Id))
                {
                    var still = _still;
                    t = new LiveTarget { Id = HomeLiveId, Keep = true, Image = () => Task.FromResult(still) };
                }
            }
            else if (NavStore.IsChecked == true && StoreTab.Visibility == Visibility.Visible) t = StoreTab.LiveLook;
            _live.Want(t);
            RefreshCapsuleBorder();
            StoreTab.RefreshLive();
        }

        // MARK: Меню браслета

        const string StandardFace = "120917353510";
        ContextMenu _bandMenu;
        List<WatchfaceEntry> _bandFaces = new List<WatchfaceEntry>();
        int? _battery; bool _charging; DateTime? _lastCharge;

        /// <summary>Циферблати, встановлені через BandFace (решта — з Mi Fitness)</summary>
        static HashSet<string> OwnFaces() => new HashSet<string>(Storage.LoadText("ownFaces").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
        static void SetOwnFace(string id, bool own)
        {
            var set = OwnFaces();
            if (own ? set.Add(id) : set.Remove(id)) Storage.SaveText("ownFaces", string.Join(",", set));
        }

        /// <summary>Заряд і список застосунків: після підключення та з меню «Оновити»</summary>
        async Task ReadBandInfoAsync()
        {
            var key = BandKey;
            if (!BandReady || key == null) return;
            try
            {
                var info = await _link.RunAsync(key, async (session, reused) =>
                    (await session.CommandAsync(Command.BatteryRequest(), _link.Timeout(reused))).Root.MessageAt(4, 2, 1), null, true);
                var level = info?.Varint(1);
                _battery = level.HasValue && level.Value <= 100 ? (int)level.Value : (int?)null;
                _charging = info?.Varint(2) == 1;
                var seconds = info?.Message(3)?.Varint(2) ?? 0;
                _lastCharge = seconds > 0 && seconds < 4102444800 ? DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime : (DateTime?)null;
                RefreshBandMenu();
                await ReadAppsAsync(key, true);
            }
            catch (Exception ex) { AddLog("band info: " + ex.Message); }
        }

        void BandMenu_Click(object sender, RoutedEventArgs e)
        {
            _bandMenu = new ContextMenu();
            FillBandMenu();
            Ui.MenuBelow(_bandMenu, BandMenuBtn, alignRight: true);
            _bandMenu.IsOpen = true;
        }

        void RefreshBandMenu()
        {
            // відкрите підменю не чіпаємо: людина саме вибирає
            if (_bandMenu == null || !_bandMenu.IsOpen || _bandMenu.Items.OfType<MenuItem>().Any(m => m.IsSubmenuOpen)) return;
            FillBandMenu();
        }

        void FillBandMenu()
        {
            var items = _bandMenu.Items;
            items.Clear();
            items.Add(MenuRow(MenuGlyph("\uE72C"), S.Get("refresh"), null, null, async () =>
            {
                StoreTab.Refresh();
                await RefreshActiveFaceAsync(true);
                await ReadBandInfoAsync();
            }));

            var work = _live.Working;
            var sw = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = _live.Enabled, IsHitTestVisible = false, Focusable = false, VerticalAlignment = VerticalAlignment.Center };
            var show = MenuRow(PreviewIcon(20), S.Get(work == LivePreview.WorkKind.Installing ? "liveInstalling" : work == LivePreview.WorkKind.Removing ? "liveRemoving" : "liveShow"),
                S.Get("liveHint"), sw, ToggleLive);
            show.StaysOpenOnClick = true;
            show.IsEnabled = work == LivePreview.WorkKind.None && (BandReady || _live.Enabled);
            items.Add(show);

            items.Add(new Separator());
            items.Add(MenuHeading(S.Get("menuInstalled")));
            var store = StoreTab.InstalledEntries();
            var active = _activeId ?? (_bandFaces.Count > 0 && _bandFaces.All(f => f.Id != StandardFace) ? StandardFace : null);
            if (store.Count == 0)
                items.Add(new MenuItem { Header = new TextBlock { Text = S.Get("menuNone"), Foreground = (Brush)FindResource("Sub"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 0) },
                    Style = (Style)FindResource("BandMenuItem"), IsHitTestVisible = false, Focusable = false });
            foreach (var entry in store)
            {
                var e = entry; var id = StoreTab.InstalledId(e); var name = StoreTab.NameOf(e);
                bool on = id == active;
                var row = MenuRow(StoreTab.MenuThumb(e, on), name, "v" + StoreTab.InstalledVersion(e) + (on ? " · " + S.Get("onScreen") : ""), null, null);
                Ui.MenuAdd(row, S.Get("menuOpenPage"), "\uE8A7", () => { NavStore.IsChecked = true; StoreTab.OpenEntry(e); });
                FaceActions(row, id, name, on, true, "storeDeleteAsk");
                items.Add(row);
            }

            var known = new HashSet<string>(store.SelectMany(e => e.Variants.Values).Select(v => v.FaceId));
            var others = _bandFaces.Where(f => !known.Contains(f.Id)).ToList();
            // стандартний циферблат браслет інколи не повертає у списку, хоча він є завжди
            if (_bandFaces.Count > 0 && _bandFaces.All(f => f.Id != StandardFace)) others.Insert(0, new WatchfaceEntry { Id = StandardFace });
            if (others.Count > 0) items.Add(MenuHeading(S.Get("menuOthers")));
            var own = OwnFaces();
            foreach (var f in others)
            {
                bool standard = f.Id == StandardFace, on = f.Id == active;
                var name = standard ? S.Get("standardFace") : string.IsNullOrEmpty(f.Name) ? S.Get("faceN", f.Id) : f.Name;
                var thumb = PreviewCapsule.Make(20, 49, on, out var img, 2);
                var pic = standard ? new BitmapImage(new Uri("pack://application:,,,/Assets/StandardFace.png")) : ThumbCache.Faces.Get(f.Id);
                if (pic != null) Sharp.Show(img, pic);
                else ((Grid)thumb.Child).Children.Add(new Viewbox { Width = 12, Height = 12, Child = Picture("BandGeometry", 26, (Brush)new SolidColorBrush(Color.FromRgb(0x66, 0x66, 0x66))) });
                var row = MenuRow(thumb, name, (standard ? S.Get("builtIn") : own.Contains(f.Id) ? "BandFace" : "Mi Fitness") + (on ? " · " + S.Get("onScreen") : ""), null, null);
                FaceActions(row, f.Id, name, on, !standard, "menuDeleteAsk");
                if (row.Items.Count > 0) items.Add(row);
            }

            items.Add(new Separator());
            bool c = _ble.IsConnected && !_connecting;
            var band = MenuRow(new Viewbox { Width = 20, Height = 20, Child = Picture("BandGeometry", 26, (Brush)FindResource("Text")) },
                c ? BandModel(_ble.ConnectedName) : S.Get("notConnected"),
                !c || _battery == null ? null : S.Get("battery", _battery) + (_charging ? " · " + S.Get("charging") : ""), null, null);
            if (c && _battery != null)
                band.Items.Add(new MenuItem { Header = LastChargeText(_lastCharge), Icon = MenuGlyph("\uE83E"), IsHitTestVisible = false, Focusable = false });
            items.Add(band);
        }

        void FaceActions(MenuItem row, string id, string name, bool on, bool canDelete, string ask)
        {
            bool can = BandReady && !_busy && _live.Working == LivePreview.WorkKind.None;
            var select = Ui.MenuAdd(row, S.Get(on ? "storeOnScreen" : "menuSelect"), "\uE73E", async () => MenuError(await BandFaceActionAsync(id, false)));
            select.IsEnabled = can && !on;
            if (!canDelete) return;
            var delete = Ui.MenuAdd(row, S.Get("menuDelete"), "\uE74D", async () =>
            {
                if (!ConfirmDialog.Ask(this, S.Get("appDeleteAsk", name), S.Get(ask == "storeDeleteAsk" ? "againStore" : "againFile"), S.Get("delete"))) return;
                var error = await BandFaceActionAsync(id, true);
                if (error == null) { Store.StoreClient.SetInstalled(id, null); ThumbCache.Faces.Remove(id); SetOwnFace(id, false); }
                MenuError(error);
            }, danger: true);
            delete.IsEnabled = can;
        }

        void MenuError(string text)
        {
            if (!string.IsNullOrEmpty(text)) MessageBox.Show(this, text, "BandFace", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        async void ToggleLive()
        {
            if (_busy) { MenuError(S.Get("waitInstall")); return; }
            try { await _live.SetEnabledAsync(!_live.Enabled); }
            catch (Exception ex) { AddLog("preview: " + ex.Message); MenuError(Describe(ex)); }
        }

        static string LastChargeText(DateTime? at)
        {
            if (at == null) return S.Get("chargeUnknown");
            int n = (DateTime.Today - at.Value.Date).Days;
            if (n <= 0) return S.Get("chargeToday");
            if (n == 1) return S.Get("chargeYesterday");
            int a = n % 10, b = n % 100;
            return S.Get(a == 1 && b != 11 ? "chargeDays1" : a >= 2 && a <= 4 && (b < 12 || b > 14) ? "chargeDays2" : "chargeDays5", n);
        }

        MenuItem MenuRow(FrameworkElement icon, string title, string note, FrameworkElement right, Action click)
        {
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = title, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis });
            if (note != null) text.Children.Add(new TextBlock { Text = note, FontSize = 12, Foreground = (Brush)FindResource("Sub"), TextTrimming = TextTrimming.CharacterEllipsis });
            var row = new DockPanel();
            if (right != null) { DockPanel.SetDock(right, Dock.Right); row.Children.Add(right); }
            row.Children.Add(text);
            var m = new MenuItem { Header = row, Icon = icon, Style = (Style)FindResource("BandMenuItem") };
            if (click != null) m.Click += (s, e) => { if (e.OriginalSource == m) click(); };
            return m;
        }

        MenuItem MenuHeading(string text) => new MenuItem
        {
            IsHitTestVisible = false, Focusable = false,
            Template = HeadingTemplate(text),
        };

        static ControlTemplate HeadingTemplate(string text)
        {
            var t = new FrameworkElementFactory(typeof(TextBlock));
            t.SetValue(TextBlock.TextProperty, text);
            t.SetValue(TextBlock.FontSizeProperty, 12.0);
            t.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 8, 10, 3));
            t.SetResourceReference(TextBlock.ForegroundProperty, "Sub");
            return new ControlTemplate(typeof(MenuItem)) { VisualTree = t };
        }

        TextBlock MenuGlyph(string glyph) => new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 15, Foreground = (Brush)FindResource("Text"), VerticalAlignment = VerticalAlignment.Center };

        static Canvas Picture(string geometry, double size, Brush fill)
        {
            var c = new Canvas { Width = size, Height = size };
            c.Children.Add(new Path { Data = (Geometry)Application.Current.FindResource(geometry), Fill = fill });
            return c;
        }

        /// <summary>Значок «Показувати превʼю»: браслет з оком</summary>
        internal static FrameworkElement PreviewIcon(double size)
        {
            var band = new Path { Data = (Geometry)Application.Current.FindResource("PreviewBandGeometry"), StrokeThickness = 1.9, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            band.SetResourceReference(Shape.StrokeProperty, "Text");
            var eye = new Path { Data = (Geometry)Application.Current.FindResource("PreviewEyeGeometry") };
            eye.SetResourceReference(Shape.FillProperty, "Text");
            var c = new Canvas { Width = 26, Height = 26 };
            c.Children.Add(band); c.Children.Add(eye);
            return new Viewbox { Width = size, Height = size, Child = c };
        }
    }
}
