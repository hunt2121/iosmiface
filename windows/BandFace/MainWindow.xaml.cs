using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using BandFace.Creator;
using BandFace.Protocol;
using Microsoft.Win32;

namespace BandFace
{
    /// <summary>
    /// Головне вікно: вкладки як в iOS-версії — Циферблати, Магазин (поки неактивний), Редактор, Налаштування.
    /// У редакторі бічне меню згортається до смуги іконок.
    /// </summary>
    public partial class MainWindow : Window
    {
        const double SideWide = 228, SideNarrow = 62;

        readonly BleTransport _ble = new BleTransport();
        readonly StringBuilder _log = new StringBuilder();
        readonly HashSet<ulong> _seen = new HashSet<ulong>();
        BandSession _session;
        FaceFile _face;
        string _faceFile = "";
        bool _busy, _dev, _connecting, _compact, _flyout, _loadingSettings;
        string _version = "";

        public MainWindow()
        {
            InitializeComponent();
            if (Rtl.On) FlowDirection = FlowDirection.RightToLeft;
            Rtl.Fixed(LogText); Rtl.Digits(KeyBox);
            _dev = Storage.LoadDev();
            DevSwitch.IsChecked = _dev;
            {
                ulong sa; string sn;
                var legacy = Storage.LoadKey();
                if (SavedBand(out sa, out sn)) { _keyAddr = sa; var bk = Storage.LoadKeyFor(sa); KeyBox.Text = bk.Length > 0 ? bk : (Storage.HasAnyBandKey() ? "" : legacy); }
                else KeyBox.Text = legacy;
            }
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            _version = v.Major + "." + v.Minor + "." + v.Build;
            VersionText.Text = "v" + _version;
            VersionValue.Text = "BandFace " + _version;
            ApplyTexts();
            InitStore();
            InitApps();
            InitLooks();
            UpdateSidebar();
            FillSettings();
            RefreshBand();
            RefreshFace();
            RefreshKeyState();
            ApplyLayout();
            _ble.Info += m => Dispatcher.BeginInvoke(new Action(() => AddLog(m)));
            InitLink();
            InitBtTrace();   // тимчасово, див. BtTrace.cs
            _ble.Data += b => _session?.Receive(b);
            _ble.Disconnected += () => Dispatcher.BeginInvoke(new Action(() => { _link.ConnectionLost(); AddLog("disconnected"); SilentFromSaved(); RefreshBand(); if (_ble.Away && !_searching) _ = SearchAsync(false); }));
            _ble.Restored += () => Dispatcher.BeginInvoke(new Action(BandBack));
            WinNotifications.Arrived += OnWindowsNotification;
            WinNotifications.Log = AddLogSafe;
            if (Storage.LoadText("notifyForward") == "1") Loaded += async (s, e) => await StartForwardAsync();
            AddLog("BandFace " + _version + " started");

            EditorTab.EditorShownChanged += shown => UpdateSidebar();
            Creator.Actions.ConnectedBand = () =>
            {
                var m = System.Text.RegularExpressions.Regex.Match(_ble.ConnectedName ?? "", @"Band\s*(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                return m.Success && int.TryParse(m.Groups[1].Value, out var n) ? n : (int?)null;
            };
            EditorTab.InstallRequested += (bin, name) => InstallFromEditor(bin, name);
            EditorTab.CancelInstallRequested += CancelInstall;
            PreviewKeyDown += (s, e) => { if (NavEditor.IsChecked == true && EditorTab.HandleKey(e)) e.Handled = true; };
            DragEnter += Window_DragEnter; DragOver += Window_DragEnter; DragLeave += (s, e) => DropHint.Visibility = Visibility.Collapsed;
            Drop += Window_Drop;

            string shot = null, openFile = null, demoFace = null;
            bool demoDone = false, demoProgress = false;
            foreach (var a in Environment.GetCommandLineArgs().Skip(1))
            {
                if (a.StartsWith("--build-face=")) { Environment.Exit(BuildFace.Run(a.Substring(13))); }
                else if (a == "--page=settings") NavSettings.IsChecked = true;
                else if (a == "--page=key") { NavSettings.IsChecked = true; ShowSettingsPage(PageKey); }
                else if (a == "--page=log") { NavSettings.IsChecked = true; ShowSettingsPage(PageLog); }
                else if (a == "--page=editor") NavEditor.IsChecked = true;
                else if (a == "--page=apps") NavApps.IsChecked = true;
                else if (a == "--demo-app") AppsTab.Load(new RpkFile(LivePreview.Package()));
                else if (a == "--page=store") NavStore.IsChecked = true;
                else if (a.StartsWith("--store-face=")) { var id = a.Substring(13); NavStore.IsChecked = true; ContentRendered += async (s, e) => { await Task.Delay(1500); StoreTab.OpenById(id); }; }
                else if (a == "--page=fonts") { NavEditor.IsChecked = true; EditorTab.ShowFonts(); }
                else if (a == "--demo") { NavEditor.IsChecked = true; EditorTab.Demo(); }
                else if (a.StartsWith("--demo=")) { var m = a.Substring(7); NavEditor.IsChecked = true; ContentRendered += (s, e) => _shotWindow = EditorTab.Demo(m); }
                else if (a.StartsWith("--shot=")) shot = a.Substring(7);
                // для скріншотів на збірковому сервері: вибраний файл, «встановлено», прогрес
                else if (a.StartsWith("--face=")) demoFace = a.Substring(7);
                else if (a == "--demo-done") demoDone = true;
                else if (a == "--demo-progress") demoProgress = true;
                else if (a.StartsWith("--demo-installed=")) EditorTab.SetInstalledFaces(new[] { a.Substring(17) });
                else if (a.StartsWith("--editor-list=")) { var f = a.Substring(14); NavEditor.IsChecked = true; EditorTab.OpenPath(f); EditorTab.ShowList(); }
                else if (!a.StartsWith("--") && File.Exists(a)) openFile = a;
            }
            if (demoFace != null)
                ContentRendered += (s, e) =>
                {
                    LoadFaceFile(demoFace);
                    if (demoDone) { SetActiveId(_face?.Id); SetStatus(S.Get("doneNew"), false, true); }
                    if (demoProgress) { ProgressPanel.Visibility = Visibility.Visible; UpdateZone(); Bar.Value = 0.59; ProgressText.Text = S.Get("progress", 16, 27); ProgressPercent.Text = "59%"; }
                };
            if (shot != null)
                ContentRendered += async (s, e) =>
                {
                    await Task.Delay(2000);
                    try { SaveShot(shot); } catch (Exception ex) { File.WriteAllText(shot + ".txt", ex.ToString()); }
                    Application.Current.Shutdown();
                };
            else
                ContentRendered += async (s, e) =>
                {
                    // .bin, відкритий подвійним кліком: спитати, що з ним робити (як в iOS)
                    if (openFile != null) AskAboutFile(openFile);
                    await AutoConnectAsync();
                };
            SourceInitialized += (s, e) => { Theme.Apply(this); FitScreen(); RestorePlacement(); };
            Closing += Window_Closing;
            SmoothScroll.Attach(this);
            SystemEvents.UserPreferenceChanged += (s, e) => Dispatcher.BeginInvoke(new Action(() => Theme.Apply(this)));
            Closed += (s, e) => { StopSearch(); SystemEvents.PowerModeChanged -= OnPower; _ble.StopScan(); HidePreviewOnExit(); CloseSerialOnExit(); _link.ConnectionLost(); _ble.Disconnect(); _ble.WaitSerialClosed(); };
            // циферблат могли змінити на самому браслеті, поки вікно було неактивне
            Activated += (s, e) => { if (_ble.Away) _ = ReturnAsync(); else if (_launchSynced) _ = RefreshActiveFaceAsync(false); };
        }

        /// <summary>Вікна вже не видно; ще мить (до секунди) — прибрати превʼю з екрана браслета, інакше воно висіло б там</summary>
        void HidePreviewOnExit()
        {
            if (_live == null || !BandReady) return;
            var frame = new System.Windows.Threading.DispatcherFrame();
            async void Send()
            {
                // після запису — пауза: пакет має піти в ефір до розриву зв'язку
                try { await Task.WhenAny(_live.EndAsync(), Task.Delay(_link.PreviewLeft ? 1500 : 800)); await Task.Delay(200); }
                catch (Exception) { }
                finally { frame.Continue = false; }
            }
            Send();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }

        // ---------- Вікно: розмір і положення, закриття під час встановлення ----------

        /// <summary>Малий екран чи великий масштаб Windows (1920×1080 при 150 % — це 1280×720 без панелі завдань):
        /// вікно не більше за робочу область, щоб низ не ховався під панель завдань</summary>
        void FitScreen()
        {
            var a = SystemParameters.WorkArea;
            MinWidth = Math.Min(MinWidth, a.Width); MinHeight = Math.Min(MinHeight, a.Height);
            Width = Math.Min(Width, a.Width); Height = Math.Min(Height, a.Height);
            if (Left + Width > a.Right) Left = a.Right - Width;
            if (Top + Height > a.Bottom) Top = a.Bottom - Height;
        }

        void RestorePlacement()
        {
            var v = Storage.LoadText("window").Split(';');
            double l, t, w, h;
            if (v.Length < 5 || !double.TryParse(v[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out l)
                || !double.TryParse(v[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out t)
                || !double.TryParse(v[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out w)
                || !double.TryParse(v[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out h)) return;
            // вікно має лишитися на видимому екрані (монітор могли відключити)
            var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            if (!screen.IntersectsWith(new Rect(l + 40, t + 10, Math.Max(100, w - 80), 40))) return;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = l; Top = t; Width = Math.Max(MinWidth, w); Height = Math.Max(MinHeight, h);
            // на головному екрані — ще й не нижче панелі завдань
            if (new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight).Contains(new Point(l + Width / 2, t + Math.Min(Height, h) / 2))) FitScreen();
            if (v[4] == "1") WindowState = WindowState.Maximized;
        }

        void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // посеред встановлення — спершу спитати
            if (_busy && MessageBox.Show(this, S.Get(_appBusy ? "closeAppAsk" : "closeBusyAsk"), "BandFace", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            Storage.SaveText("window", string.Join(";", r.Left.ToString(ci), r.Top.ToString(ci), r.Width.ToString(ci), r.Height.ToString(ci), WindowState == WindowState.Maximized ? "1" : "0"));
        }

        /// <summary>Параметри відкриття сесії, як у Mi Fitness.</summary>
        SessionConfig NewConfig()
        {
            Func<int, byte[], KeyValuePair<int, byte[]>> kv = (k, v) => new KeyValuePair<int, byte[]>(k, v);
            return new SessionConfig
            {
                Log = m => Dispatcher.BeginInvoke(new Action(() => AddLog(m))),
                KeepOpen = _ble.IsSerialBand,
                // Band 11: один запит і довге очікування, як у Band Link. Після сну браслет відповідає не одразу; закрити канал
                // за 4 с і подзвонити знову означає завісити його Bluetooth так, що не підключиться ніхто
                SessionOpenAttempts = _ble.IsSerialBand ? 1 : 2,
                SessionOpenTimeoutMs = _ble.IsSerialBand ? 20000 : 4000,
                // Band 10 підтверджує 6 частин раз на ~3–4 с незалежно від адаптера (журнал: пакет 514 байтів, ~8 КБ/с) —
                // з тайм-аутом 3 с ми надсилали частини повторно й лише гальмували передачу. 10 с — лише затримка
                // відновлення, якщо частина справді загубилася.
                FileAckTimeoutMs = 10000,
                // Band 11 на Serial Port: представляємося як Android (Command.PhoneInfoSerial) і з такими самими параметрами, як Band Link.
                // «iPhone» нижче — лише для BLE: справжній iPhone каналом Serial Port не підключається
                OpenParameters = _ble.IsSerialBand ? null : new List<KeyValuePair<int, byte[]>>
                {
                    kv(1, new byte[] { 0x01, 0x00, 0x00 }), kv(7, new byte[] { 0x1b, 0x02, 0x00 }), kv(2, new byte[] { 0xff, 0xff }),
                    kv(5, new byte[] { 0x01 }), kv(6, Encoding.ASCII.GetBytes("iPhone")), kv(3, new byte[] { 0x10, 0x00 }), kv(4, new byte[] { 0x98, 0x3a }),
                },
            };
        }

        static string Region()
        {
            try { var r = System.Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName; return r.Length == 2 ? r : "UA"; }
            catch (Exception) { return "UA"; }
        }

        /// <summary>Список циферблатів на браслеті прочитано в цьому запуску</summary>
        bool _launchSynced;

        /// <summary>Після підключення: у полі ключ саме цього браслета. Невідомий браслет: старий єдиний ключ переходить до нього (якщо ключів за браслетами ще нема), інакше просимо ввести ключ.</summary>
        bool ApplyBandKey(ulong address, string name)
        {
            bool own = OldKeyBelongsTo(address);
            _keyAddr = address;
            _waitAddr = 0;
            var k = Storage.LoadKeyFor(address, name);
            if (k.Length > 0) Storage.SaveKeyFor(address, k);
            if (k.Length == 0 && own) { k = Bytes.ToHexLower(Bytes.ParseHex(KeyBox.Text)); Storage.SaveKeyFor(address, k); AddLog("key: old single key assigned to " + name); }
            if (k.Length == 0)
            {
                AddLog("key: no key for " + name + " (" + address.ToString("X") + ")");
                AskKey(address, name);
                return false;
            }
            if (KeyBox.Text != k) KeyBox.Text = k;
            AddLog("key: " + name + " → ..." + k.Substring(k.Length - 4));
            return true;
        }

        /// <summary>Ключа цього браслета ще немає: сторінка «Ключ» із поясненням, далі — KeyEntered</summary>
        void AskKey(ulong address, string name)
        {
            _waitAddr = address; _waitName = name;
            _keyAddr = address;
            KeyBox.Text = "";
            NavSettings.IsChecked = true;
            ShowSettingsPage(PageKey);
            KeyMessage.Text = S.Get("keyNewBand");
            KeyMessage.Foreground = (Brush)FindResource("Err");
        }

        /// <summary>Браслет, який чекає на ключ (новий або з невідповідним ключем): щойно ключ введено — продовжуємо самі</summary>
        ulong _waitAddr;
        string _waitName;

        void KeyEntered()
        {
            var address = _waitAddr;
            if (address == 0 || _connecting) return;
            _waitAddr = 0;
            if (_ble.IsConnected && _keyAddr == address) _ = ActivateAsync();
            else
            {
                NavFaces.IsChecked = true;   // там видно хід підключення й прохання підтвердити на браслеті
                _ = ConnectTo(address, _waitName, false, true);
            }
        }

        bool KeyValid { get { var k = Bytes.ParseHex(KeyBox.Text); return k != null && k.Length == 16; } }

        /// <summary>Одразу після підключення проходимо автентифікацію: браслет виходить з екрана налаштувань.</summary>
        async Task ActivateAsync()
        {
            var key = Bytes.ParseHex(KeyBox.Text);
            if (key == null || key.Length != 16 || !_ble.IsConnected) return;
            SetStatus(S.Get("phPair"), false);
            int my = _connectGen;
            try
            {
                // що на браслеті й котрий циферблат на екрані — одразу для редактора й магазину; сесія лишається відкритою для перших дій
                int before = _bandActions;
                var list = await FacesAsync(key);
                _refused = null;   // ключ підійшов
                if (before == _bandActions) ApplyFaces(list);
                _launchSynced = true;
                // Band 11: спершу дані на екран, усе за одне відкриття каналу; вітання наприкінці, бо воно тримає канал довше
                bool serial = _ble.IsSerialBand;
                if (serial) { SetStatus("", false); await ReadBandInfoAsync(); }
                await WelcomeAsync(key);
                AddLog("connect activate: ok");
                SetStatus("", false);
                _live.Connected();
                if (!serial) await ReadBandInfoAsync();
            }
            catch (Exception ex)
            {
                AddLog("connect activate: " + ex.Message);
                if (my == _connectGen) SetStatus(Describe(ex), true);   // інакше вже інший браслет: його ключа ця помилка не стосується
            }
        }

        bool _welcomed;

        /// <summary>Вітання на екрані пристрою: раз за запуск програми. Заодно видно, що зв'язок і вхід працюють</summary>
        async Task WelcomeAsync(byte[] key)
        {
            if (_welcomed || Storage.LoadText("notifyWelcome") == "0") return;
            _welcomed = true;
            await _link.RunAsync(key, async (session, reused) =>
            {
                var icons = new IconResponder(session, AddLogSafe);
                try
                {
                    await session.SendAsync(Command.Notification(NextNoteId(), NotifyIcons.OwnPackage, "BandFace", S.Get("welcomeTitle"), WelcomeLine(), DateTime.Now));
                    AddLog("welcome sent");
                    if (_ble.IsSerialBand) await icons.SettleAsync(500, 20000, 500); else await icons.SettleAsync(1500, 20000);
                }
                finally { icons.Detach(); }
                return true;
            }, () => false);
        }

        /// <summary>Окреме вікно для знімка (галерея «Додати елемент»)</summary>
        Window _shotWindow;

        void SaveShot(string path)
        {
            var root = (FrameworkElement)(_shotWindow ?? this).Content;
            int w = (int)root.ActualWidth, h = (int)root.ActualHeight;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle((Brush)FindResource("Bg"), null, new Rect(0, 0, w, h));
                if (Rtl.On) dc.PushTransform(new ScaleTransform(-1, 1, w / 2.0, 0));   // вміст вікна справа наліво намальовано дзеркально
                // 1:1 з вікном: без Viewbox пензель розтягує те, що намальовано, на весь знімок —
                // якщо праворуч порожньо, усе збільшується й обрізається правим краєм
                dc.DrawRectangle(new VisualBrush(root) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h), Stretch = Stretch.None,
                    AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, w, h));
            }
            var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(path)) enc.Save(f);
        }

        void ApplyTexts()
        {
            NavFacesText.Text = TitleFaces.Text = S.Get("home");
            NavStoreText.Text = S.Get("store");
            NavAppsText.Text = S.Get("apps");
            BandMenuBtn.ToolTip = S.Get("menuInstalled");
            NavEditorText.Text = S.Get("editor");
            NavSettingsText.Text = S.Get("more"); TitleSettings.Text = S.Get("settings");
            MenuBtn.ToolTip = S.Get("menu");
            KeyNoticeLabel.Text = LangPack.Upper(S.Get("key"));
            AddKeyBtn.Content = S.Get("addKey");
            KeyNoticeText.Text = S.Get("addKeyNote");
            DeviceSectionLabel.Text = LangPack.Upper(S.Get("device"));
            AppSectionLabel.Text = LangPack.Upper(S.Get("appSection"));
            NotifySectionLabel.Text = LangPack.Upper(S.Get("notifySection"));
            RowWelcomeText.Text = S.Get("welcomeRow");
            RowWelcomeDesc.Text = S.Get("welcomeDesc");
            RowForwardText.Text = S.Get("forwardRow");
            AppOther.Content = S.Get("otherApps");
            TgHint.Text = S.Get("tgHint");
            RowSignalText.Text = S.Get("signal");
            RowKeyText.Text = TitleKey.Text = S.Get("key");
            RowLogText.Text = TitleLog.Text = S.Get("log");
            RowThemeText.Text = S.Get("theme");
            RowLangText.Text = S.Get("language");
            RowBetaText.Text = S.Get("betaRow");
            RowBetaDesc.Text = S.Get("betaDesc");
            RowVersionText.Text = S.Get("about");
            RowPrivacyText.Text = S.Get("privacy");
            CompatNote.Text = S.Get("compatNote");
            RowKeyDesc.Text = S.Get("keyDesc");
            RowLogDesc.Text = S.Get("logDesc");
            RowThemeDesc.Text = S.Get("themeDesc");
            RowLangDesc.Text = string.Join(", ", LangPack.All.Select(l => l[1]));
            CancelConnectBtn.Content = S.Get("cloudCancel");
            DisconnectBtn.ToolTip = S.Get("disconnect");
            KeyBackBtn.ToolTip = LogBackBtn.ToolTip = S.Get("settings");
            BandLabel.Text = LangPack.Upper(S.Get("band"));
            InstallLabel.Text = LangPack.Upper(S.Get("installCard"));
            RefreshKeyOwner();
            ActivityLabel.Text = LangPack.Upper(S.Get("activity"));
            PasteBtn.Content = S.Get("paste");
            FromFileBtn.Content = S.Get("fromFile");
            KeyNote.Text = S.Get("keyNote");
            CloudLabel.Text = LangPack.Upper(S.Get("cloudTitle"));
            CloudBtn.Content = S.Get("cloudBtn");
            CloudCancelBtn.Content = S.Get("cloudCancel");
            CloudNote.Text = S.Get("cloudNote");
            DevLabel.Text = S.Get("dev");
            CopyBtn.Content = S.Get("copy");
            ClearBtn.Content = S.Get("clear");
            LogFileBtn.Content = S.Get("logFile");
            InstallBtn.Content = S.Get("install");
            DropText1.Text = S.Get("dropZone");
            DropText2.Text = S.Get("dropZoneSub");
            DropText.Text = S.Get("dropHint");
            Title = "BandFace";
        }

        // ---------- Вкладки й бічне меню ----------

        void Nav_Checked(object sender, RoutedEventArgs e)
        {
            // під час InitializeComponent (NavFaces IsChecked) решти елементів ще немає
            if (NavSettings == null || EditorTab == null) return;
            bool editor = NavEditor.IsChecked == true;
            PagesHost.Visibility = editor ? Visibility.Collapsed : Visibility.Visible;
            EditorTab.Visibility = editor ? Visibility.Visible : Visibility.Collapsed;
            if (editor) _ = RefreshActiveFaceAsync(false);
            if (NavFaces.IsChecked == true) { ShowPage(PageFaces); _ = RefreshActiveFaceAsync(false); }
            if (NavStore.IsChecked == true)
            {
                ShowPage(StoreTab);
                StoreTab.Refresh();
                // які циферблати на браслеті й котрий на екрані — для «Встановлено», «Оновити», «На екрані»
                _ = RefreshActiveFaceAsync(false);
            }
            if (NavApps.IsChecked == true) { ShowPage(AppsTab); AppsTab.Opened(); }
            if (NavSettings.IsChecked == true) ShowPage(PageSettings);
            UpdateLive();
            CloseFlyout();
            UpdateSidebar();
            NavInstall(null);
        }

        void ShowPage(FrameworkElement page)
        {
            foreach (var p in new FrameworkElement[] { PageFaces, PageSettings, PageKey, PageLog, StoreTab, AppsTab })
                if (p != null) p.Visibility = p == page ? Visibility.Visible : Visibility.Collapsed;
            CheckSignal();
        }

        void ShowSettingsPage(FrameworkElement page)
        {
            ShowPage(page);
            if (page == PageLog) LogText.Text = _log.ToString();
        }

        void OpenKey_Click(object sender, RoutedEventArgs e) => ShowSettingsPage(PageKey);
        void OpenLog_Click(object sender, RoutedEventArgs e) => ShowSettingsPage(PageLog);
        void SettingsBack_Click(object sender, RoutedEventArgs e) => ShowPage(PageSettings);

        void AddKey_Click(object sender, RoutedEventArgs e)
        {
            NavSettings.IsChecked = true;
            ShowSettingsPage(PageKey);
        }

        /// <summary>У відкритому редакторі меню — вузька смуга іконок; на інших вкладках — повне.</summary>
        void UpdateSidebar()
        {
            _compact = NavEditor.IsChecked == true && EditorTab.EditorShown;
            if (!_compact) _flyout = false;
            bool wide = !_compact || _flyout;
            Sidebar.Width = wide ? SideWide : SideNarrow;
            // значки стоять на тому самому місці, що й у повному меню (центр — 32 px від краю вікна);
            // вміст редактора одразу за підсвіткою пункту (у редактора свій відступ 18 px)
            ContentHost.Margin = new Thickness(_compact ? SideNarrow - 14 : SideWide, 0, 0, 0);
            SidebarPanel.Margin = new Thickness(10, 8, wide ? 10 : 8, 8);
            var textVis = wide ? Visibility.Visible : Visibility.Collapsed;
            foreach (var t in new FrameworkElement[] { NavFacesText, NavAppsText, AppsChip, NavStoreText, NavEditorText, NavSettingsText })
                t.Visibility = textVis;
            // однакові відступи на всіх вкладках: значки й ☰ в одній вертикалі, не стрибають при переході в редактор
            foreach (var n in new Control[] { NavFaces, NavApps, NavStore, NavEditor, NavSettings })
            {
                n.Padding = new Thickness(12, 0, 12, 0);
                n.HorizontalContentAlignment = HorizontalAlignment.Left;
            }
            MenuBtn.HorizontalAlignment = HorizontalAlignment.Left;
            MenuBtn.Margin = new Thickness(2, 0, 0, 6);
            VersionText.Text = wide ? "v" + _version : _version;
            VersionText.Width = wide ? double.NaN : 44;
            VersionText.TextAlignment = wide ? TextAlignment.Left : TextAlignment.Center;
            VersionText.HorizontalAlignment = HorizontalAlignment.Left;
            VersionText.Margin = new Thickness(wide ? 12 : 0, 0, 0, 6);
            VersionText.FontSize = wide ? 12 : 10;
            MenuBtn.Visibility = _compact ? Visibility.Visible : Visibility.Collapsed;
            Shade.Visibility = _flyout ? Visibility.Visible : Visibility.Collapsed;
            Sidebar.Effect = _flyout ? new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Direction = 0, Opacity = 0.25 } : null;
            // у вузькій смузі назва вкладки — підказкою
            NavFaces.ToolTip = wide ? null : S.Get("home");
            NavApps.ToolTip = wide ? null : S.Get("apps");
            NavEditor.ToolTip = wide ? null : S.Get("editor");
            NavSettings.ToolTip = wide ? null : S.Get("more");
        }

        void Menu_Click(object sender, RoutedEventArgs e) { _flyout = !_flyout; UpdateSidebar(); }
        void Shade_MouseDown(object sender, MouseButtonEventArgs e) => CloseFlyout();
        void CloseFlyout() { if (_flyout) { _flyout = false; UpdateSidebar(); } }

        // ---------- Налаштування: тема й мова ----------

        static readonly string[] ThemeKeys = { "system", "light", "dark" };
        static readonly string[] LangKeys = new[] { "" }.Concat(LangPack.All.Select(l => l[0])).ToArray();

        void FillSettings()
        {
            _loadingSettings = true;
            ThemeBox.Items.Clear();
            foreach (var k in new[] { "themeSystem", "themeLight", "themeDark" }) ThemeBox.Items.Add(S.Get(k));
            ThemeBox.SelectedIndex = Math.Max(0, Array.IndexOf(ThemeKeys, Theme.Mode));
            LangBox.Items.Clear();
            LangBox.Items.Add(S.Get("langSystem"));
            foreach (var l in LangPack.All) LangBox.Items.Add(l[1]);
            LangBox.SelectedIndex = Math.Max(0, Array.IndexOf(LangKeys, Storage.LoadText("lang")));
            WelcomeSwitch.IsChecked = Storage.LoadText("notifyWelcome") != "0";
            BandFace.Creator.ConditionalElement.EnabledFn = () => Storage.LoadText("beta") == "1";
            BetaSwitch.IsChecked = Storage.LoadText("beta") == "1";
            ForwardSwitch.IsChecked = Storage.LoadText("notifyForward") == "1";
            var apps = ForwardKinds();
            AppWa.IsChecked = apps.Contains("wa"); AppTg.IsChecked = apps.Contains("tg"); AppOther.IsChecked = apps.Contains("other");
            RefreshForward(null);
            _loadingSettings = false;
        }

        /// <summary>Тестові функції (BETA): зараз — елемент «Змінюється сам» у редакторі (Band 11)</summary>
        void Beta_Click(object sender, RoutedEventArgs e) => Storage.SaveText("beta", BetaSwitch.IsChecked == true ? "1" : "");

        void Theme_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loadingSettings || ThemeBox.SelectedIndex < 0) return;
            Theme.Mode = ThemeKeys[ThemeBox.SelectedIndex];
            Storage.SaveText("theme", Theme.Mode == "system" ? "" : Theme.Mode);
            Theme.Apply(this);
        }

        const string PrivacyUrl = "https://github.com/hunt2121/bandface/blob/main/PRIVACY.md";
        void Privacy_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(PrivacyUrl) { UseShellExecute = true }); } catch { }
        }

        void Lang_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loadingSettings || LangBox.SelectedIndex < 0) return;
            Storage.SaveText("lang", LangKeys[LangBox.SelectedIndex]);
            // тексти беруться під час запуску — пропонуємо перезапуститися
            if (_busy || MessageBox.Show(this, S.Get("restartAsk"), "BandFace", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try { Process.Start(Assembly.GetExecutingAssembly().Location); Application.Current.Shutdown(); } catch (Exception) { }
        }

        // ---------- Пристрій ----------

        /// <summary>«Xiaomi Smart Band 10 E3B4» → «Xiaomi Smart Band 10» (як в iOS): без службового суфікса.</summary>
        static string BandModel(string name)
        {
            if (string.IsNullOrEmpty(name)) return name ?? "";
            var m = Regex.Match(name, @"^.*?Band\s*\d+");
            return m.Success ? m.Value : name;
        }

        bool _scanning, _cancelConnect;
        int _connectGen;   // номер спроби: стара (скасована) спроба не чіпає стан нової
        string _connectingName;
        /// <summary>Чому не вдалося підключитися — у картці пристрою, на місці «Не підключено»</summary>
        string _connectError;
        readonly Dictionary<ulong, TextBlock> _rssi = new Dictionary<ulong, TextBlock>();

        ulong _silentAddr; string _silentName;   // Band 11, що не відповідає: картка пропонує спарити його заново

        /// <summary>Вибраний Band 11 не відповів на дію</summary>
        void SilentFromSaved()
        {
            if (_connecting || !_ble.Away || !_ble.NoAnswer || !SavedBand(out var address, out var name) || !BandRoute.Serial(name)) return;
            _silentAddr = address; _silentName = name;
        }

        /// <summary>Спарити заново: старе спарювання видаляємо самі, на браслеті підтверджує людина</summary>
        async void Repair_Click(object sender, RoutedEventArgs e)
        {
            if (_silentAddr == 0 || _connecting) return;
            ulong address = _silentAddr; var name = _silentName;
            AddLog("band 11: pair again");
            _link.Reset(); _ble.Disconnect();   // на виклики він не відповідає: попрощатися з ним уже не вийде
            await ConnectTo(address, name, false, true, true);
        }

        ulong _dataOf;   // якого браслета ці дані
        /// <summary>Прочитане з браслета: циферблати, котрий на екрані, заряд. Браслет від'єднали або вибрали інший</summary>
        void ForgetBandData()
        {
            EditorTab?.SetActiveFace(null); SetActiveId(null); _installedIds.Clear(); _bandFaces.Clear(); _facesRead = false; _battery = null; EditorTab?.SetInstalledFaces(null);
        }

        void RefreshBand()
        {
            CheckSignal();
            bool c = _ble.IsConnected && !_connecting;
            BandConnected.Visibility = c ? Visibility.Visible : Visibility.Collapsed;
            bool wait = _connecting && !_quiet;
            BandConnecting.Visibility = wait ? Visibility.Visible : Visibility.Collapsed;
            BandIdle.Visibility = !c && !wait ? Visibility.Visible : Visibility.Collapsed;
            // Band 11 не відповів на одну дію: прочитане лишається в пам'яті до наступного читання
            if (!c && !_connecting) { if (!_ble.Away) ForgetBandData(); _live?.Disconnected(); }
            BandName.Text = BandModel(_ble.ConnectedName);
            ConnectingText.Text = S.Get("autoConnecting", BandModel(_connectingName));
            bool silent = _silentAddr != 0 && !_searching;
            BandNone.Text = silent ? S.Get("bandSilent") : _connectError ?? S.Get("notConnected");
            BandNone.SetResourceReference(TextBlock.ForegroundProperty, !silent && _connectError != null ? "Err" : "Text");
            BandHint.Text = S.Get("bandSilentHint");
            RepairBtn.Content = S.Get("bandRepair");
            BandHint.Visibility = RepairBtn.Visibility = silent ? Visibility.Visible : Visibility.Collapsed;
            ScanBtn.Content = S.Get(_scanning ? "stopScan" : "scan");
            Spin(wait);
            RefreshButtons();
            StoreTab?.BandChanged();
            AppsTab?.BandChanged();
            UpdateLive();
            RefreshBandMenu();
        }

        /// <summary>Індикатор підключення: дуга, що обертається.</summary>
        void Spin(bool on)
        {
            if (on) SpinnerRotate.BeginAnimation(RotateTransform.AngleProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
            else SpinnerRotate.BeginAnimation(RotateTransform.AngleProperty, null);
        }

        void Scan_Click(object sender, RoutedEventArgs e)
        {
            if (_scanning) { _ble.StopScan(); _scanning = false; RefreshBand(); return; }
            // іде тихий пошук, а людина шукає сама: спробу, що триває, скасовуємо
            if (_searching)
            {
                StopSearch(); _silentAddr = 0;
                if (_connecting) { _cancelConnect = true; _connectGen++; _ble.CancelConnect(); _link.Reset(); _ble.Disconnect(); _connecting = false; }
            }
            // браслет не відповідає: знову дві хвилини пробуємо підключитися до нього; не вийде — та сама підказка
            if (_silentAddr != 0 && KeyValid && SavedBand(out var saved, out _) && saved == _silentAddr) { Storage.SaveText("auto", "1"); _ = SearchAsync(true, true); return; }
            _connectError = null;
            DeviceList.Children.Clear();
            _seen.Clear();
            _rssi.Clear();
            // Пристрої, з якими вже працювали, — одразу вгорі: після «Від'єднати» він може ще довго не з'являтися
            // в ефірі, а підключитися до нього можна й без пошуку (наявне спарювання, без запиту на браслеті)
            foreach (var known in SavedBands())
                if (_seen.Add(known.Key)) AddDeviceRow(known.Key, string.IsNullOrEmpty(known.Value) ? "Band" : known.Value, S.Get("savedBand"), true);
            try
            {
                _ble.StartScan(f => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!_scanning) return;
                    // уже в списку — лише оновлюємо силу сигналу
                    if (!_seen.Add(f.Address)) { if (_rssi.TryGetValue(f.Address, out var t)) t.Text = f.Rssi + " dBm"; return; }
                    AddDeviceRow(f.Address, f.Name, f.Rssi + " dBm", false);
                })));
                _scanning = true;
            }
            catch (Exception) { SetStatus(S.Get("noBle"), true); _scanning = false; }
            RefreshBand();
            _ = AddPairedAsync();
        }

        void AddDeviceRow(ulong address, string name, string right, bool saved)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var rs = new TextBlock { Text = right, Foreground = (Brush)FindResource("Sub"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            Grid.SetColumn(rs, 1);
            row.Children.Add(rs);
            _rssi[address] = rs;
            var b = new Button { Content = row, Style = (Style)FindResource("Btn"), Height = 36, HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(14, 0, 14, 0), MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 360 };
            b.Click += async (s, a) => await ConnectTo(address, name, false, saved);
            DeviceList.Children.Add(b);
        }

        void CancelConnect_Click(object sender, RoutedEventArgs e)
        {
            // як в iOS: «Скасувати» під час підключення. Скасований пошук — звичайна картка: можна вибрати й інший браслет
            if (_searching) { StopSearch(); _silentAddr = 0; }
            _cancelConnect = true;
            _connectGen++;
            _ble.CancelConnect();
            _link.Reset();
            _ble.Disconnect();   // Dispose іде у фоні — UI не чекає на Windows
            _connecting = false;
            SetStatus("", false);
            AddLog("connect: cancelled by user");
            RefreshBand();
        }

        /// <summary>auto — автопідключення під час запуску: тихо, з наявним спарюванням.</summary>
        /// <param name="reuse">спершу пробувати наявне спарювання (автопідключення й збережений пристрій)</param>
        /// <param name="repair">спершу видалити старе спарювання (Band 11 перестав відповідати)</param>
        async Task<bool> ConnectTo(ulong address, string name, bool auto, bool? reuse = null, bool repair = false)
        {
            if (_connecting) return false;
            // ключа немає — просимо одразу: без нього підключення нічого не дасть
            if (!auto && Storage.LoadKeyFor(address, name).Length == 0 && !OldKeyBelongsTo(address))
            {
                AddLog("connect: no key for " + name);
                _ble.StopScan(); _scanning = false; _connectError = null;
                RefreshBand();
                AskKey(address, name);
                return false;
            }
            if (!auto) StopSearch();   // людина підключається сама
            _connecting = true; _cancelConnect = false; _connectingName = name;
            int my = ++_connectGen;
            _connectError = null; _waitAddr = 0;
            if (_silentAddr != address) _silentAddr = 0;   // той самий браслет: підказка зникне, лише коли він відповість
            await GoodbyeSerialAsync();
            if (my != _connectGen) return false;
            _link.Reset();   // дії й ключ попереднього браслета до цього не належать
            if (_dataOf != address) { ForgetBandData(); _dataOf = address; }
            var ownKey = Storage.LoadKeyFor(address, name);
            if (ownKey.Length > 0) { _keyAddr = address; KeyBox.Text = ownKey; }   // свій ключ — ще до підключення
            _ble.StopScan(); _scanning = false;   // знайдені браслети лишаються у списку: не вдалося — можна спробувати ще раз
            RefreshBand();
            if (!auto) SetStatus(S.Get("phPair"), false);
            bool ok = false;
            try
            {
                if (repair) await _ble.ForgetAsync(address);
                if (my != _connectGen) return false;
                await _ble.ConnectAsync(address, reuse ?? (auto || Storage.LoadKeyFor(address, name).Length > 0), !auto, SerialName(name));
                if (my != _connectGen) return false;   // скасовано: стару спробу ігноруємо
                AddLog("connected " + name + (auto ? " (auto)" : ""));
                RememberBand(address, name);
                Storage.SaveText("auto", "1");
                SetStatus("", false);
                ok = true;
                _silentAddr = 0;
                _connecting = false;
                DeviceList.Children.Clear();
                RefreshBand();
                ApplyBandKey(address, name);
                await ActivateAsync();
            }
            catch (Exception ex)
            {
                if (my != _connectGen) { AddLog("connect: previous attempt ended (" + ex.GetType().Name + ")"); return false; }
                AddLog("connect: " + ex.Message);
                SetStatus("", false);
                if (!_cancelConnect && BandRoute.Serial(name) && _ble.NoAnswer) { _silentAddr = address; _silentName = name; }
                else if (_ble.RadioOff) _silentAddr = 0;   // річ не в браслеті
                // скасовано або під час запуску пристрою поруч немає — просто «Не підключено»
                if (!_cancelConnect && !auto)
                    _connectError = S.Get("connectFail", name) + " " + (ex is BandException be && be.Kind == ErrorKind.NotConnected ? S.Get("errTimeout") : Describe(ex));
                if (!_cancelConnect && BandRoute.Serial(name)) await _ble.RememberAwayAsync(address, name);
            }
            finally { if (my == _connectGen) { _connecting = false; RefreshBand(); } }
            return ok;
        }

        /// <summary>Як в iOS: під час запуску підключаємося до пристрою, з яким працювали минулого разу.</summary>
        async Task AutoConnectAsync()
        {
            if (Storage.LoadText("auto") != "1" || !KeyValid || _ble.IsConnected) return;
            ulong address; string name;
            if (!SavedBand(out address, out name)) return;
            if (BandRoute.Serial(name)) await SearchAsync(true, true); else await ConnectTo(address, name, true);
        }

        static bool SavedBand(out ulong address, out string name)
        {
            var saved = Storage.LoadText("band").Split('|');
            name = saved.Length > 1 ? saved[1] : "";
            address = 0;
            return saved.Length > 1 && ulong.TryParse(saved[0], System.Globalization.NumberStyles.HexNumber, null, out address);
        }

        async void Disconnect_Click(object sender, RoutedEventArgs e)
        {
            StopSearch();
            int my = ++_connectGen; _waitAddr = 0; _silentAddr = 0;
            await GoodbyeSerialAsync();
            if (my != _connectGen) return;
            _link.Reset();
            _ble.Disconnect();
            // «Від'єднати» вимикає автопідключення до наступного ручного підключення
            Storage.SaveText("auto", "");
            AddLog("disconnected by user");
            RefreshBand();
        }

        // ---------- Циферблат ----------
        void Pick_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Watch face (*.bin;*.face;*.zip)|*.bin;*.face;*.zip|*.*|*.*" };
            if (dlg.ShowDialog(this) != true) return;
            LoadFaceFile(dlg.FileName);
        }

        bool LoadFaceFile(string path)
        {
            try
            {
                var data = File.ReadAllBytes(path);
                // архів (за вмістом): один циферблат — відкривається одразу; кілька — рівно один за вибором
                var arc = ArchiveFaces.Resolve(data);
                if (arc.Kind == ArchiveFaces.Kind.Failed) { SetStatus(arc.Message, true); return false; }
                if (arc.Kind == ArchiveFaces.Kind.Single) return LoadFace(arc.Items[0].Data, arc.Items[0].Name);
                if (arc.Kind == ArchiveFaces.Kind.Choose)
                {
                    var one = ArchivePicker.Ask(this, Path.GetFileName(path), arc.Items, false).FirstOrDefault();
                    return one != null && LoadFace(one.Data, one.Name);
                }
                return LoadFace(data, Path.GetFileName(path));
            }
            catch (Exception) { return LoadFace(null, Path.GetFileName(path)); }
        }

        bool LoadFace(byte[] data, string fileName)
        {
            try
            {
                if (data == null) throw new InvalidDataException();
                _face = new FaceFile(data);
                _faceData = data;
                _faceFile = fileName;
                _faceHash = PreviewFiles.Name(data);
                _still = null;
                SetStatus("", false);
            }
            catch (Exception) { _face = null; _faceData = null; _faceHash = null; SetStatus(S.Get("errFace"), true); }
            RefreshFace();
            return _face != null;
        }

        byte[] _faceData;
        System.Windows.Threading.DispatcherTimer _anim;

        void RefreshFace()
        {
            StopAnimation();
            Sharp.Show(PreviewImage, null);
            if (_face == null)
            {
                FaceName.Text = S.Get("noFile");
                FaceInfo.Text = S.Get("format");
                FaceFileName.Text = S.Get("pickHint");
                PickBtn.Content = S.Get("pick");
                UpdateLooks();
            }
            else
            {
                FaceName.Text = _face.Name;
                FaceInfo.Text = "ID " + _face.Id + " · " + (_face.Size + 512) / 1024 + " " + S.Get("kb");
                FaceFileName.Text = _faceFile;
                PickBtn.Content = S.Get("pickOther");
                ShowPreview(_faceData);
                UpdateLooks();
            }
            PreviewPlaceholder.Visibility = _face == null ? Visibility.Visible : Visibility.Collapsed;
            RefreshButtons();
            UpdateLive();
            RefreshCapsuleBorder();
        }

        /// <summary>
        /// Як в iOS: превʼю малює сам BandFace з ресурсів циферблата (тим самим рушієм, що й редактор) —
        /// чітко й рівно під капсулу; якщо є анімація — кадри програються. Не вдалося — вбудоване превʼю файла.
        /// </summary>
        void ShowPreview(byte[] data)
        {
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleY;
            var shots = FacePreview.Render(data, Math.Max(328, CapsuleInner.Height * dpi * 1.5));
            if (shots != null && shots.Frames.Count > 0)
            {
                Sharp.Show(PreviewImage, _still = shots.Frames[0]);
                if (shots.Frames.Count > 1)
                {
                    // кадр за годинником, а не «по тіку»: справжній крок Sprite (17 мс тощо) менший за роздільність таймера,
                    // тож швидкість як на браслеті, а кадр не пропускається, доки таймер встигає
                    int i = 0;
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    _anim = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(5) };
                    _anim.Tick += (s, e) =>
                    {
                        int n = (int)(clock.ElapsedMilliseconds / Math.Max(1, shots.IntervalMs) % shots.Frames.Count);
                        if (n == i) return;
                        i = n; Sharp.Show(PreviewImage, shots.Frames[i]);
                    };
                    _anim.Start();
                }
                return;
            }
            try
            {
                var p = _face.DecodePreview();
                if (p == null) return;
                var bmp = BitmapSource.Create(p.Width, p.Height, 96, 96, PixelFormats.Bgra32, null, p.Bgra, p.Width * 4);
                bmp.Freeze();
                Sharp.Show(PreviewImage, _still = bmp);
            }
            catch (Exception) { }
        }

        void StopAnimation() { _anim?.Stop(); _anim = null; }

        /// <summary>Як в iOS: поки файл не вибрано, головна кнопка — «Вибрати файл», далі — «Встановити».</summary>
        void RefreshButtons()
        {
            PickBtn.Style = (Style)FindResource("Btn");
            PickBtn.IsEnabled = !_busy;
            InstallBtn.IsEnabled = !_busy && _face != null;
        }

        async void Install_Click(object sender, RoutedEventArgs e) => await InstallAsync();

        /// <summary>Циферблат з редактора — звичним шляхом вкладки «Циферблати» (як в iOS).</summary>
        /// <summary>Циферблат з редактора: встановлюється, не виходячи з редактора; прогрес — у віконці під кнопкою.</summary>
        /// <summary>Установка з редактора замінює вже наявний на браслеті циферблат з тим самим ID</summary>
        bool _replaceExisting;

        async void InstallFromEditor(byte[] bin, string name)
        {
            if (_busy) return;
            _replaceExisting = true;
            try { await InstallFromEditorCore(bin, name); }
            finally { _replaceExisting = false; }
        }

        async Task InstallFromEditorCore(byte[] bin, string name)
        {
            // і з редактора, і зі списку циферблатів редактора — лишаємося на місці; прогрес у віконці
            // у верхньому правому куті (CreatorView.ShowInstall), без переходу на вкладку «Циферблати»
            if (!LoadFace(bin, name + ".bin")) return;
            await InstallAsync(u => EditorTab.ShowInstall(u), name);
        }

        /// <summary>Скасування встановлення з редактора: закриваємо сесію — передача обривається</summary>
        bool _cancelInstall;
        public void CancelInstall()
        {
            if (!_busy) return;
            _cancelInstall = true;
            try { _session?.Dispose(); } catch (Exception) { }
        }

        async Task InstallAsync(Action<Creator.InstallUpdate> report = null, string name = null)
        {
            if (_busy || _face == null) return;
            var key = Bytes.ParseHex(KeyBox.Text);
            var started = DateTime.Now;
            long bytes = _face.Data?.Length ?? 0;
            double frac = 0;
            bool fromHome = report == null;
            string faceName = name ?? _face.Name;
            Action<Creator.InstallUpdate.Kind, string, string> send = (k, text, err) =>
            {
                var u = new Creator.InstallUpdate { State = k, Text = text, Error = err, Fraction = frac, Bytes = bytes, Seconds = (DateTime.Now - started).TotalSeconds, Name = faceName };
                report?.Invoke(u);
                // встановлення з головної: якщо перейшли на іншу вкладку — те саме мінівіконце, що й у редакторі
                if (fromHome) NavInstall(u);
            };
            if (key == null || key.Length != 16) { SetStatus(S.Get("keyInvalid"), true); send(Creator.InstallUpdate.Kind.Failed, null, S.Get("keyInvalid")); return; }
            if (!_ble.IsConnected) { SetStatus(S.Get("errConnect"), true); send(Creator.InstallUpdate.Kind.Failed, null, S.Get("errConnect")); return; }
            _busy = true; _cancelInstall = false; RefreshButtons();
            SetStatus("", false);
            ProgressPanel.Visibility = Visibility.Visible;
            UpdateZone();
            // етапи й тексти — точно як в iOS
            Action<string> stage = t => { ProgressText.Text = t; send(Creator.InstallUpdate.Kind.Connecting, t, null); };
            Bar.Value = 0; ProgressPercent.Text = ""; stage(S.Get("phStart"));
            bool installed = false;
            try
            {
                await _live.PauseAsync();   // на екрані браслета має лишитися новий циферблат, а не превʼю
                bool already;
                try { already = await InstallOnceAsync(key, stage, (f, t) => { frac = f; send(Creator.InstallUpdate.Kind.Uploading, t, null); }); }
                catch (BandException ex) when (ex.Kind == ErrorKind.SessionOpenFailed)
                {
                    // як в iOS: пристрій не відповідає — перепідключаємося й пробуємо ще раз
                    AddLog("install: no answer, reconnecting");
                    stage(S.Get("reconnecting"));
                    ulong address; string bandName;
                    if (!SavedBand(out address, out bandName)) throw;
                    await _ble.ConnectAsync(address, true, false, SerialName(bandName));
                    already = await InstallOnceAsync(key, stage, (f, t) => { frac = f; send(Creator.InstallUpdate.Kind.Uploading, t, null); });
                }
                installed = true;
                SetStatus(S.Get(already ? "doneOld" : "doneNew"), false, true);
                frac = 1;
                send(Creator.InstallUpdate.Kind.Done, S.Get(already ? "doneOld" : "doneNew"), null);
            }
            catch (Exception ex)
            {
                if (_cancelInstall) { SetStatus("", false); AddLog("install: cancelled"); send(Creator.InstallUpdate.Kind.Cancelled, null, null); }
                else { SetStatus(Describe(ex), true); AddLog("install: " + ex.Message); send(Creator.InstallUpdate.Kind.Failed, null, Describe(ex)); }
            }
            finally
            {
                ProgressPanel.Visibility = Visibility.Collapsed;
                UpdateZone();
                _busy = false; RefreshBand();
                if (!installed) _live.Resume(); else _ = AfterActionAsync(true);
            }
        }

        DateTime _lastFaceSync = DateTime.MinValue;

        /// <summary>Дізнається, який циферблат зараз на екрані браслета, і позначає його в редакторі (як у магазині iOS).</summary>
        async Task RefreshActiveFaceAsync(bool force)
        {
            var key = Bytes.ParseHex(KeyBox.Text);
            if (key == null || key.Length != 16 || !_ble.IsConnected || _connecting || _busy) return;
            // Band 11: читаємо під час запуску й після власних дій, а не щоразу, коли відкрили вкладку чи вікно
            if (!force && _ble.IsSerialBand && _launchSynced) return;
            if (!force && (DateTime.Now - _lastFaceSync).TotalSeconds < 3) return;
            if (_link.Busy) return;
            try
            {
                int before = _bandActions;
                var list = await FacesAsync(key);
                if (before == _bandActions) ApplyFaces(list);   // інакше тим часом перемкнули циферблат, і список уже застарів
            }
            catch (Exception ex) { AddLog("faces sync: " + ex.Message); }
        }

        async Task<bool> InstallOnceAsync(byte[] key, Action<string> stage, Action<double, string> upload)
        {
            var face = _face;
            var inst = new WatchfaceInstaller { ReplaceExisting = _replaceExisting };
            bool sending = false, already;
            Action<InstallProgress> on = p =>
            {
                if (p.Phase == Phase.Uploading) sending = true;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    switch (p.Phase)
                    {
                        // як в iOS: видалення старої версії текст не змінює, активація — смужка повна
                        case Phase.Connecting: stage(S.Get("phConnect")); break;
                        case Phase.Authenticating: stage(S.Get("phAuth")); break;
                        case Phase.RequestingInstall: stage(S.Get("phInstall")); break;
                        case Phase.Activating:
                            Bar.Value = 1; ProgressPercent.Text = "100%";
                            ProgressText.Text = S.Get("phActivate");
                            upload(1, S.Get("phActivate"));
                            break;
                        case Phase.Uploading:
                            if (p.Total <= 0) break;
                            double f = (double)p.Sent / p.Total;
                            Bar.Value = f;
                            ProgressText.Text = S.Get("progress", p.Sent, p.Total);
                            ProgressPercent.Text = (int)(f * 100) + "%";
                            upload(f, ProgressText.Text);
                            break;
                    }
                }));
            };
            _bandActions++;
            on(new InstallProgress { Phase = Phase.Connecting });
            try
            {
                already = await _link.RunAsync(key, async (session, reused) =>
                {
                    await _link.ProbeAsync(session, reused);
                    // ті самі запити, що й у разовій сесії (2/2, 2/1), тільки без довгого очікування
                    if (!_ble.IsSerialBand) await session.SendAsync(Command.DeviceInfoRequest());
                    if (!reused && !_ble.IsSerialBand) { try { await session.CommandAsync(Command.BatteryRequest(), 1000); } catch (BandException) { } }
                    return await inst.InstallOpenAsync(face, session, on);
                }, () => !sending && !_cancelInstall);
            }
            catch (Exception ex) when (sending && !_cancelInstall && BandLink.IsLinkProblem(ex))
            {
                // зв'язок обірвався після передачі: можливо, браслет циферблат уже прийняв
                List<WatchfaceEntry> list = null;
                try { list = await FacesAsync(key); } catch (Exception) { }
                if (list == null || !list.Any(x => x.Id == face.Id && x.IsActive)) throw;
                already = false;
            }
            // після установки браслет вмикає цей циферблат
            _bandActions++;
            _lastFaceSync = DateTime.Now;
            EditorTab.SetActiveFace(face.Id);
            if (!_installedIds.Contains(face.Id)) { _installedIds.Add(face.Id); EditorTab.SetInstalledFaces(_installedIds); }
            if (_bandFaces.All(f => f.Id != face.Id)) _bandFaces.Add(new WatchfaceEntry { Id = face.Id, CanDelete = true });
            SetOwnFace(face.Id, true);
            ThumbCache.Faces.Put(face.Id, _still);
            SetActiveId(face.Id);
            return already;
        }

        // ---------- Відкриття файлів: подвійний клік і перетягування ----------

        static string[] Dropped(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop) ? (string[])e.Data.GetData(DataFormats.FileDrop) : new string[0];

        static bool IsApp(string f) => f.EndsWith(".rpk", StringComparison.OrdinalIgnoreCase);

        static bool IsFace(string f) => f.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".face", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

        /// <summary>На вкладці «Циферблати» файл приймає лише поле перетягування в картці встановлення</summary>
        bool OnFacesPage => NavFaces.IsChecked == true && PageFaces.Visibility == Visibility.Visible;

        void Window_DragEnter(object sender, DragEventArgs e)
        {
            var app = Dropped(e).Any(IsApp);
            if (OnFacesPage && !app) { e.Effects = DragDropEffects.None; DropHint.Visibility = Visibility.Collapsed; e.Handled = true; return; }
            bool ok = app || Dropped(e).Any(f => IsFace(f) || Directory.Exists(f));
            DropText.Text = S.Get(app ? "dropApp" : "dropHint");
            e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
            DropHint.Visibility = ok ? Visibility.Visible : Visibility.Collapsed;
            e.Handled = true;
        }

        void Window_Drop(object sender, DragEventArgs e)
        {
            DropHint.Visibility = Visibility.Collapsed;
            var files = Dropped(e);
            var app = files.FirstOrDefault(IsApp);
            if (app != null) { OpenApp(app); return; }
            if (OnFacesPage) return;
            // один .bin — спитати, що з ним робити; тека розпакованого циферблата або кілька файлів — одразу в редактор
            if (files.Length == 1 && IsFace(files[0])) { AskAboutFile(files[0]); return; }
            foreach (var f in files.Where(f => IsFace(f) || Directory.Exists(f)))
            {
                NavEditor.IsChecked = true;
                EditorTab.OpenPath(f);
            }
        }

        void OpenApp(string path) { NavApps.IsChecked = true; AppsTab.Load(path); }

        /// <summary>Як в iOS: «Встановити на пристрій» / «Відкрити в редакторі» / «Скасувати».</summary>
        void AskAboutFile(string path)
        {
            if (IsApp(path)) { OpenApp(path); return; }
            switch (FileActionDialog.Ask(this, Path.GetFileName(path)))
            {
                case 1:
                    NavFaces.IsChecked = true;
                    if (LoadFaceFile(path) && _ble.IsConnected && KeyValid) _ = InstallAsync();
                    else if (_face != null && !_ble.IsConnected) SetStatus(S.Get("errConnect"), true);
                    break;
                case 2:
                    NavEditor.IsChecked = true;
                    EditorTab.OpenFile(path);
                    break;
            }
        }

        string Describe(Exception ex)
        {
            if (ex is RpkException rpk) return DescribeApp(rpk);
            var be = ex as BandException;
            if (be == null) return S.Get("errGeneric", ex.Message);
            switch (be.Kind)
            {
                case ErrorKind.AuthKeyMismatch:
                    // браслет каже, що ключ не його: перевіряємо ще раз і лише тоді стираємо (MainWindow.Bands.cs)
                    Dispatcher.BeginInvoke(new Action(KeyRefused));
                    return S.Get("errAuth");
                case ErrorKind.InvalidAuthKey:
                case ErrorKind.NotAuthenticated: return S.Get("errAuth");
                case ErrorKind.Timeout:
                case ErrorKind.SessionOpenFailed: return S.Get("errTimeout");
                case ErrorKind.NotConnected: return S.Get("errConnect");
                case ErrorKind.InvalidFaceFile:
                case ErrorKind.InvalidPreview: return S.Get("errFace");
                case ErrorKind.CharacteristicNotFound: return S.Get("errService");
                case ErrorKind.Disconnected: return S.Get("errLost");
                case ErrorKind.InstallRejected:
                case ErrorKind.UploadRejected:
                case ErrorKind.InstallAborted:
                case ErrorKind.ActivationFailed: return S.Get("errInstall", be.Status);
                default: return S.Get("errGeneric", be.Kind);
            }
        }

        void SetStatus(string text, bool error, bool ok = false)
        {
            StatusText.Text = text;
            StatusText.Foreground = (Brush)FindResource(error ? "Err" : ok ? "Ok" : "Sub");
            // повідомлення — на місці поля перетягування, 10 секунд (або до нового файла)
            _msgTimer?.Stop();
            _showMessage = !string.IsNullOrEmpty(text);
            if (_showMessage)
            {
                _msgTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
                _msgTimer.Tick += (s, e) => HideMessage();
                _msgTimer.Start();
            }
            UpdateZone();
        }

        // ---------- Поле під кнопками: перетягування файла / прогрес / повідомлення ----------

        System.Windows.Threading.DispatcherTimer _msgTimer;
        bool _showMessage;
        string _activeId;
        /// <summary>Циферблати на браслеті (зі списку браслета й щойно встановлені)</summary>
        List<string> _installedIds = new List<string>();

        void UpdateZone()
        {
            bool busy = ProgressPanel.Visibility == Visibility.Visible;
            MessagePanel.Visibility = !busy && _showMessage ? Visibility.Visible : Visibility.Collapsed;
            DropLayer.Visibility = !busy && !_showMessage ? Visibility.Visible : Visibility.Collapsed;
        }

        void HideMessage()
        {
            _msgTimer?.Stop();
            _showMessage = false;
            UpdateZone();
        }

        void Zone_DragEnter(object sender, DragEventArgs e)
        {
            if (Dropped(e).Any(IsApp)) return;   // застосунок приймає все вікно
            bool ok = !_busy && Dropped(e).Any(IsFace);
            e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
            DropHint.Visibility = Visibility.Collapsed;
            if (ok)
            {
                // новий файл над полем — повідомлення зникає одразу
                if (_showMessage) HideMessage();
                DropFrame.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Accent");
                DropFrame.Opacity = 1;
            }
            e.Handled = true;
        }

        void Zone_DragLeave(object sender, DragEventArgs e)
        {
            DropFrame.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Sub");
            DropFrame.Opacity = 0.7;
        }

        void Zone_Drop(object sender, DragEventArgs e)
        {
            Zone_DragLeave(sender, e);
            if (Dropped(e).Any(IsApp)) return;
            DropHint.Visibility = Visibility.Collapsed;
            e.Handled = true;
            var f = Dropped(e).FirstOrDefault(IsFace);
            if (f != null && !_busy) LoadFaceFile(f);
        }

        void Zone_Click(object sender, MouseButtonEventArgs e) { if (!_busy) Pick_Click(sender, e); }
        void Message_Click(object sender, MouseButtonEventArgs e) => HideMessage();

        /// <summary>Як у редакторі: циферблат увімкнений на браслеті — зелене обведення капсули</summary>
        void SetActiveId(string id) { _activeId = id; RefreshCapsuleBorder(); StoreTab?.BandChanged(); UpdateLive(); RefreshBandMenu(); }

        void RefreshCapsuleBorder()
        {
            bool on = _face != null && _activeId != null && _face.Id == _activeId;
            // синє — циферблат зараз видно на браслеті як превʼю
            Capsule.Background = _live?.Shown != null && _live.Shown == HomeLiveId ? PreviewCapsule.Live : PreviewCapsule.Ring(on);
        }

        // ---------- Ключ ----------
        static readonly Regex Hex32 = new Regex("(?<![0-9a-fA-F])[0-9a-fA-F]{32}(?![0-9a-fA-F])");

        /// <summary>Червоний «!» на вкладці Налаштування, підказка на Циферблатах, позначка в рядку «Ключ».</summary>
        void RefreshKeyState()
        {
            bool ok = KeyValid;
            KeyBadge.Visibility = ok ? Visibility.Collapsed : Visibility.Visible;
            KeyNotice.Visibility = ok ? Visibility.Collapsed : Visibility.Visible;
            KeyStateIcon.Text = ok ? "\uE73E" : "\uE783";   // ✓ або «!» у колі, як в iOS
            KeyStateIcon.Foreground = (Brush)FindResource(ok ? "Ok" : "Err");
        }

        void KeyBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            var b = Bytes.ParseHex(KeyBox.Text);
            if (b != null && b.Length == 16) { Storage.SaveKey(Bytes.ToHexLower(b)); if (_keyAddr != 0) Storage.SaveKeyFor(_keyAddr, Bytes.ToHexLower(b)); KeyMessage.Text = S.Get("keySaved"); KeyMessage.Foreground = (Brush)FindResource("Ok"); }
            else if (KeyBox.Text.Length > 0) { KeyMessage.Text = S.Get("keyInvalid"); KeyMessage.Foreground = (Brush)FindResource("Err"); }
            else KeyMessage.Text = "";
            if (KeyBadge != null) RefreshKeyState();
            if (b != null && b.Length == 16) KeyEntered();
        }

        void Paste_Click(object sender, RoutedEventArgs e)
        {
            try { if (Clipboard.ContainsText()) KeyBox.Text = Clipboard.GetText().Trim(); } catch (Exception) { }
        }

        void FromFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog();
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var bytes = File.ReadAllBytes(dlg.FileName);
                var m = Hex32.Match(Encoding.UTF8.GetString(bytes));
                if (m.Success) { KeyBox.Text = m.Value.ToLowerInvariant(); KeyMessage.Text = S.Get("keyFound"); KeyMessage.Foreground = (Brush)FindResource("Ok"); }
                else { KeyMessage.Text = S.Get("keyNone"); KeyMessage.Foreground = (Brush)FindResource("Err"); }
            }
            catch (Exception) { KeyMessage.Text = S.Get("keyNone"); KeyMessage.Foreground = (Brush)FindResource("Err"); }
        }

        // ---------- Ключ з акаунта Xiaomi ----------
        System.Threading.CancellationTokenSource _cloudCts;

        void CloudCancel_Click(object sender, RoutedEventArgs e) { _cloudCts?.Cancel(); }

        void CloudStatusSet(string t, bool err = false)
        {
            CloudStatus.Text = t;
            CloudStatus.Foreground = (Brush)FindResource(err ? "Err" : "Sub");
        }

        async void Cloud_Click(object sender, RoutedEventArgs e)
        {
            if (_cloudCts != null) return;
            _cloudCts = new System.Threading.CancellationTokenSource();
            CloudBtn.IsEnabled = false; CloudCancelBtn.Visibility = Visibility.Visible;
            CloudDevices.Children.Clear();
            try
            {
                var qr = await XiaomiCloud.StartAsync();
                var bmp = new BitmapImage();
                using (var ms = new MemoryStream(qr.Image))
                {
                    bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = ms; bmp.EndInit();
                }
                bmp.Freeze();
                QrImage.Source = bmp; QrImage.Visibility = Visibility.Visible;
                CloudStatusSet(S.Get("cloudScan"));
                var login = await XiaomiCloud.WaitAsync(qr, _cloudCts.Token);
                QrImage.Visibility = Visibility.Collapsed;
                CloudStatusSet(S.Get("cloudGet"));
                var devs = await XiaomiCloud.DevicesAsync(login, m => Dispatcher.BeginInvoke(new Action(() => AddLog("cloud " + m))));
                foreach (var dv in devs)
                {
                    ulong ma;
                    if (!string.IsNullOrEmpty(dv.Mac) && ulong.TryParse(dv.Mac.Replace(":", "").Replace("-", ""), System.Globalization.NumberStyles.HexNumber, null, out ma)) { Storage.SaveKeyFor(ma, dv.Key); AddLog("cloud key stored for ..." + dv.Mac.Substring(Math.Max(0, dv.Mac.Length - 5))); }
                }
                CloudDevice mine = null;
                if (_keyAddr != 0) foreach (var dv in devs) { ulong ma; if (!string.IsNullOrEmpty(dv.Mac) && ulong.TryParse(dv.Mac.Replace(":", "").Replace("-", ""), System.Globalization.NumberStyles.HexNumber, null, out ma) && ma == _keyAddr) mine = dv; }
                if (mine == null && _keyAddr != 0)
                {
                    // адреси немає серед пристроїв акаунта — за хвостом назви
                    var k = Storage.LoadKeyFor(_keyAddr, _waitName);
                    if (k.Length > 0) mine = devs.FirstOrDefault(d => string.Equals(d.Key, k, StringComparison.OrdinalIgnoreCase));
                }
                if (mine != null) { KeyBox.Text = mine.Key; CloudStatusSet(S.Get("keyFound")); }   // свій: за MAC або хвостом назви
                else if (devs.Count == 0) CloudStatusSet(S.Get("cloudNone"), true);
                else if (devs.Count == 1) UseCloudKey(devs[0]);
                else
                {
                    CloudStatusSet(S.Get("cloudPick"));
                    foreach (var d in devs)
                    {
                        var dev = d;
                        var b = new Button { Content = dev.ToString() + "  ·  " + dev.Model, Style = (Style)FindResource("Btn"), Height = 34, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(14, 0, 14, 0) };
                        b.Click += (s2, a2) => { UseCloudKey(dev); CloudDevices.Children.Clear(); };
                        CloudDevices.Children.Add(b);
                    }
                }
            }
            catch (OperationCanceledException) { CloudStatusSet(""); }
            catch (Exception ex) { CloudStatusSet(S.Get("cloudFail", ex.Message), true); AddLog("cloud: " + ex.Message); }
            finally
            {
                QrImage.Visibility = Visibility.Collapsed;
                _cloudCts = null; CloudBtn.IsEnabled = true; CloudCancelBtn.Visibility = Visibility.Collapsed;
            }
        }

        // ---------- Журнал ----------
        static readonly Random _welcomeRnd = new Random();
        /// <summary>Випадковий рядок вітання (варіанти в рядку «welcomeBody» через «|»)</summary>
        static string WelcomeLine()
        {
            var v = S.Get("welcomeBody").Split('|');
            return v[_welcomeRnd.Next(v.Length)];
        }

        /// <summary>Запис у журнал з будь-якого потоку</summary>
        void AddLogSafe(string m) => Dispatcher.BeginInvoke(new Action(() => AddLog(m)));

        void AddLog(string m)
        {
            if (!_dev && !m.StartsWith("connected") && !m.StartsWith("install") && !m.StartsWith("connect") && !m.StartsWith("disc") && !m.StartsWith("band 11") && !m.StartsWith("BandFace")) return;
            string line = DateTime.Now.ToString("HH:mm:ss") + " " + m;
            _log.AppendLine(line);
            Storage.AppendLog(DateTime.Now.ToString("yyyy-MM-dd ") + line);
            if (_log.Length > 60000) _log.Remove(0, 20000);
            if (PageLog.Visibility == Visibility.Visible) LogText.Text = _log.ToString();
        }

        void Dev_Click(object sender, RoutedEventArgs e) { _dev = DevSwitch.IsChecked == true; Storage.SaveDev(_dev); }
        void Copy_Click(object sender, RoutedEventArgs e) { try { Clipboard.SetText(_log.Length == 0 ? S.Get("logEmpty") : _log.ToString()); } catch (Exception) { } }
        void Clear_Click(object sender, RoutedEventArgs e) { _log.Clear(); LogText.Text = ""; }

        /// <summary>Показати файл журналу в провіднику (його можна надіслати).</summary>
        void LogFile_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start("explorer.exe", "/select,\"" + Storage.LogPath + "\""); } catch (Exception) { }
        }
    }

    /// <summary>Невелике вікно вибору дії для відкритого .bin (у кольорах теми).</summary>
    static class FileActionDialog
    {
        /// <returns>1 — встановити, 2 — відкрити в редакторі, 0 — скасувати.</returns>
        public static int Ask(Window owner, string fileName)
        {
            int result = 0;
            var w = new Window
            {
                Owner = owner, Title = "BandFace", SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
                Background = (Brush)owner.FindResource("Bg"), FontFamily = new FontFamily("Segoe UI"),
            };
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20), MinWidth = 380 };
            sp.Children.Add(new TextBlock { Text = fileName, FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 460 });
            sp.Children.Add(new TextBlock { Text = S.Get("fileAsk"), FontSize = 13, Margin = new Thickness(0, 6, 0, 18), Foreground = (Brush)owner.FindResource("Sub") });
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            Button B(string text, string style, int r)
            {
                var b = new Button { Content = text, Style = (Style)owner.FindResource(style), Height = 34, Padding = new Thickness(16, 0, 16, 0), Margin = new Thickness(0, 0, 10, 0) };
                b.Click += (s, e) => { result = r; w.Close(); };
                row.Children.Add(b);
                return b;
            }
            B(S.Get("installOnDevice"), "PrimaryBtn", 1).IsDefault = true;
            B(S.Get("openInEditor"), "Btn", 2);
            B(S.Get("cloudCancel"), "Btn", 0).IsCancel = true;
            sp.Children.Add(row);
            w.Content = sp;
            w.SourceInitialized += (s, e) => Theme.Apply(w);
            w.ShowDialog();
            return result;
        }
    }
}
