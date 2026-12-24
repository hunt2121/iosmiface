// SPDX-License-Identifier: MIT
// Вибір джерела даних (пошук + групи), живий перегляд циферблата, спільні дії (експорт .bin, додавання шрифтів).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using BandFace.Faces;
using Microsoft.Win32;

namespace BandFace.Creator
{
    /// <summary>Що показує елемент: усі джерела компілятора, згруповані, з пошуком</summary>
    sealed class SourcePicker : Window
    {
        readonly TextBox search = new TextBox();
        readonly ListBox list = new ListBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent };
        readonly string current;
        string result;
        /// <summary>Вибрана група ("" — усі)</summary>
        string group = "";
        bool showUnknown, showUnsupported;

        SourcePicker(string current)
        {
            this.current = current;
            Title = S.Get("pickSource");
            Width = 480; Height = 660; MinWidth = 380; MinHeight = 400;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI");
            SetResourceReference(BackgroundProperty, "Bg");
            var root = new DockPanel { Margin = new Thickness(16) };
            var top = new StackPanel();
            DockPanel.SetDock(top, Dock.Top);
            top.Children.Add(new TextBlock { Text = S.Get("pickSource"), FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
            top.Children.Add(search);
            // перемикачі груп: «Усе» і групи за префіксом
            var chips = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            void Chip(string id, string title)
            {
                var c = new System.Windows.Controls.Primitives.ToggleButton { Content = title, Style = (Style)FindResource("Chip"), Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 6, 6), IsChecked = id == group };
                c.Click += (s, e) => { group = id; foreach (var o in chips.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>()) o.IsChecked = o == c; Fill(); };
                chips.Children.Add(c);
            }
            Chip("", S.Get("grpAll"));
            foreach (var g in MetricsCatalog.Groups) Chip(g, S.Get("grp_" + g));
            top.Children.Add(chips);
            // невідомі й непідтримувані метрики сховані, поки їх не ввімкнуть
            var cbUnknown = new CheckBox { Content = S.Get("metShowUnknown"), Margin = new Thickness(0, 0, 0, 4) };
            var cbUnsupported = new CheckBox { Content = S.Get("metShowUnsupported"), Margin = new Thickness(0, 0, 0, 4) };
            cbUnknown.Click += (s, e) =>
            {
                if (cbUnknown.IsChecked == true && MessageBox.Show(this, S.Get("metWarnUnknown"), S.Get("pickSource"), MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) cbUnknown.IsChecked = false;
                showUnknown = cbUnknown.IsChecked == true; Fill();
            };
            cbUnsupported.Click += (s, e) => { showUnsupported = cbUnsupported.IsChecked == true; Fill(); };
            top.Children.Add(cbUnknown); top.Children.Add(cbUnsupported);
            top.Children.Add(new TextBlock { Text = S.Get("sourcesCount", FaceCatalog.Sources.Select(x => x.Item1).Distinct().Count()), FontSize = 12, Margin = new Thickness(0, 6, 0, 8) });
            root.Children.Add(top);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            DockPanel.SetDock(buttons, Dock.Bottom);
            var cancel = new Button { Content = S.Get("cancel"), Style = (Style)FindResource("Btn"), IsCancel = true };
            var ok = new Button { Content = S.Get("choose"), Style = (Style)FindResource("PrimaryBtn"), Margin = new Thickness(10, 0, 0, 0), IsDefault = true };
            ok.Click += (s, e) => Accept();
            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);
            root.Children.Add(buttons);
            list.ItemContainerStyle = (Style)FindResource("LayerItem");
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            list.MouseDoubleClick += (s, e) => Accept();
            root.Children.Add(new Border { Style = (Style)FindResource("CardBox"), Padding = new Thickness(6), Margin = new Thickness(0), Child = list });
            Content = root;
            search.TextChanged += (s, e) => Fill();
            Fill();
            // темний заголовок вікна ставиться до показу — інакше Windows лишає його білим до перемикання вікон
            SourceInitialized += (s, e) => Theme.Apply(this);
            Loaded += (s, e) => { search.Focus(); Theme.Apply(this); };
        }

        void Fill()
        {
            list.Items.Clear();
            var q = search.Text.Trim();
            bool searching = q.Length > 0;
            ListBoxItem sel = null;
            void Header(string text, bool sub)
            {
                var h = new TextBlock { Text = sub ? text : LangPack.Upper(text), FontSize = sub ? 11 : 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, sub ? 4 : 10, 0, 2) };
                h.SetResourceReference(TextBlock.ForegroundProperty, "Sub");
                list.Items.Add(new ListBoxItem { Content = h, IsEnabled = false, Focusable = false });
            }
            foreach (var sec in MetricsCatalog.Sections(q, showUnknown, showUnsupported, group))
            {
                var titleKey = sec.Category == MetricCategory.Supported ? "metSupported" : sec.Category == MetricCategory.LuaOnly ? "metLua"
                             : sec.Category == MetricCategory.Unknown ? "metUnknown" : "metUnsupported";
                if (sec.Category == MetricCategory.LuaOnly && sec.Items.Count == 0)
                {
                    Header(S.Get("metLuaCount", sec.Total), false);          // лише підпис: Lua-метрики бінарним циферблатам не доступні
                    continue;
                }
                Header(S.Get(titleKey), false);
                string lastGroup = null;
                foreach (var m in sec.Items)
                {
                    if (m.Group != lastGroup && !searching) { Header(S.Get("grp_" + m.Group), true); }
                    lastGroup = m.Group;
                    var it = new ListBoxItem { Content = EditorView.SourceRow(m.Name, false, searching ? S.Get("metStatus_" + m.Category) : null), Tag = m.Name, IsEnabled = MetricsCatalog.Pickable(m) };
                    list.Items.Add(it);
                    if (m.Name == current) sel = it;
                }
            }
            if (sel != null) { list.SelectedItem = sel; list.ScrollIntoView(sel); }
        }

        void Accept()
        {
            if (!((list.SelectedItem as ListBoxItem)?.Tag is string s)) return;
            var m = MetricsCatalog.ByName(s);
            if (m != null && MetricsCatalog.NeedsWarning(m))
            {
                var msg = S.Get(m.Category == MetricCategory.Unknown ? "metPickUnknown" : "metPickUnsupported");
                if (MessageBox.Show(this, msg, S.Get("pickSource"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            }
            result = s;
            DialogResult = true;
        }

        public static string Pick(Window owner, string current)
        {
            var w = new SourcePicker(current) { Owner = owner };
            return w.ShowDialog() == true ? w.result : null;
        }
    }

    /// <summary>Живий перегляд: поточний час, анімації, вибраний колір. Клік або Esc — закрити.</summary>
    /// <summary>Для кого зберегти .bin (циферблат зі слотами): Band 10, Band 11 або обидва (за замовчуванням обидва)</summary>
    sealed class BandPicker : Window
    {
        readonly CheckBox b10 = new CheckBox { Content = "Smart Band 10", IsChecked = true, Margin = new Thickness(0, 0, 0, 6), FontSize = 15 };
        readonly CheckBox b11 = new CheckBox { Content = "Smart Band 11", IsChecked = true, Margin = new Thickness(0, 0, 0, 6), FontSize = 15 };
        bool ok;

        BandPicker(Window owner)
        {
            Owner = owner;
            Title = S.Get("exportBin");
            Width = 440; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI");
            SetResourceReference(BackgroundProperty, "Bg");
            var root = new StackPanel { Margin = new Thickness(20) };
            root.Children.Add(new TextBlock { Text = S.Get("exportBin"), FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });
            root.Children.Add(b10); root.Children.Add(b11);
            root.Children.Add(new TextBlock { Text = S.Get("bandsPick"), TextWrapping = TextWrapping.Wrap, Opacity = 0.7, Margin = new Thickness(0, 6, 0, 16) });
            var save = new Button { Content = S.Get("bandSave"), Style = (Style)FindResource("PrimaryBtn"), Margin = new Thickness(10, 0, 0, 0), IsDefault = true };
            var cancel = new Button { Content = S.Get("cancel"), IsCancel = true };
            void Sync() => save.IsEnabled = b10.IsChecked == true || b11.IsChecked == true;
            b10.Click += (s, e) => Sync(); b11.Click += (s, e) => Sync();
            save.Click += (s, e) => { ok = true; DialogResult = true; };
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            row.Children.Add(cancel); row.Children.Add(save);
            root.Children.Add(row);
            Content = root;
        }

        /// <summary>null — скасовано</summary>
        public static Tuple<bool, bool> Ask(Window owner)
        {
            var w = new BandPicker(owner);
            return w.ShowDialog() == true && w.ok ? Tuple.Create(w.b10.IsChecked == true, w.b11.IsChecked == true) : null;
        }
    }

    /// Установка циферблата, що збирається по-різному, коли модель підключеного браслета невідома: вибір одного з двох
    sealed class BandInstallPicker : Window
    {
        readonly RadioButton b10 = new RadioButton { Content = "Smart Band 10", Margin = new Thickness(0, 0, 0, 6), FontSize = 15, GroupName = "band" };
        readonly RadioButton b11 = new RadioButton { Content = "Smart Band 11", Margin = new Thickness(0, 0, 0, 6), FontSize = 15, GroupName = "band" };

        BandInstallPicker(Window owner, bool defaultBand11)
        {
            Owner = owner;
            Title = S.Get("installBand");
            Width = 440; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI");
            SetResourceReference(BackgroundProperty, "Bg");
            (defaultBand11 ? b11 : b10).IsChecked = true;
            var root = new StackPanel { Margin = new Thickness(20) };
            root.Children.Add(new TextBlock { Text = S.Get("installBand"), FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });
            root.Children.Add(b10); root.Children.Add(b11);
            root.Children.Add(new TextBlock { Text = S.Get("bandInstallPick"), TextWrapping = TextWrapping.Wrap, Opacity = 0.7, Margin = new Thickness(0, 6, 0, 16) });
            var ok = new Button { Content = S.Get("install"), Style = (Style)FindResource("PrimaryBtn"), Margin = new Thickness(10, 0, 0, 0), IsDefault = true };
            var cancel = new Button { Content = S.Get("cancel"), IsCancel = true };
            ok.Click += (s, e) => DialogResult = true;
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            row.Children.Add(cancel); row.Children.Add(ok);
            root.Children.Add(row);
            Content = root;
        }

        /// <summary>true — Band 11, false — Band 10, null — скасовано</summary>
        public static bool? Ask(Window owner, bool defaultBand11)
        {
            var w = new BandInstallPicker(owner, defaultBand11);
            return w.ShowDialog() == true ? w.b11.IsChecked == true : (bool?)null;
        }
    }

    sealed class PreviewWindow : Window
    {
        readonly FaceProject project;
        readonly FaceRenderer renderer;
        readonly int theme;
        readonly Image image = new Image { Stretch = Stretch.Fill };
        readonly DispatcherTimer timer = new DispatcherTimer();
        readonly DateTime start = DateTime.Now;

        public PreviewWindow(FaceProject p, int theme, int variant)
        {
            project = p; this.theme = theme;
            renderer = new FaceRenderer(p) { Live = true, ColorVariant = variant };
            Title = S.Get("preview") + " — " + p.DisplayName;
            Background = Brushes.Black;
            Width = 420; Height = Math.Min(860, SystemParameters.WorkArea.Height);
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            var dev = p.Meta.Device;
            var face = new Grid { Width = dev.Width * 1.5, Height = dev.Height * 1.5 };
            face.Children.Add(image);
            face.Clip = new RectangleGeometry(new Rect(0, 0, face.Width, face.Height), dev.Corner * 1.5, dev.Corner * 1.5);
            var ring = new Border
            {
                BorderThickness = new Thickness(3), BorderBrush = new SolidColorBrush(Color.FromRgb(0x8A, 0x8A, 0x8A)),
                CornerRadius = new CornerRadius(dev.Corner * 1.5 + 3), Child = face, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            var bar = LiveBar(ring);
            DockPanel.SetDock(bar, Dock.Bottom);
            var root = new DockPanel();
            root.Children.Add(bar);
            root.Children.Add(new Viewbox { Child = ring, Margin = new Thickness(24), Stretch = Stretch.Uniform });
            Content = root;
            // крок: найшвидша анімація на екрані, але не рідше ніж раз на секунду (живий час)
            int ms = 1000;
            foreach (var l in p.Layouts(theme))
            {
                var r = p.ResourceRef(l.Str("ref"));
                if (r?.Tag == "Sprite") ms = Math.Min(ms, Math.Max(30, r.Int("interval", 100)));
            }
            timer.Interval = TimeSpan.FromMilliseconds(ms);
            timer.Tick += (s, e) => Draw();
            Loaded += (s, e) => { Draw(); timer.Start(); };
            Closed += (s, e) => timer.Stop();
            MouseLeftButtonUp += (s, e) => Close();
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
        }

        // MARK: Показ на браслеті

        static readonly System.Windows.Media.Color Idle = Color.FromRgb(0x8A, 0x8A, 0x8A);

        /// <summary>Нижня смуга «Показувати на пристрої». Вікно завжди чорне, тож і кольори смуги завжди темні</summary>
        Border LiveBar(Border ring)
        {
            var live = LivePreview.Shared;
            // у кожного вікна перегляду свій номер: картинка щоразу інша, на браслеті її не зберігаємо
            var id = "editor/" + Guid.NewGuid().ToString("N");
            var target = new LiveTarget { Id = id, Image = () => System.Threading.Tasks.Task.FromResult(renderer.Render(theme, 520.0 / project.Meta.Device.Height).Image as System.Windows.Media.Imaging.BitmapSource) };
            if (project.Layouts(theme).Any(l => project.ResourceRef(l.Str("ref"))?.Tag == "Sprite"))
                target.Animation = () => BandAnimation.FromProject(project, theme, renderer.ColorVariant);
            var sw = new CheckBox { Style = (Style)Application.Current.FindResource("Switch"), VerticalAlignment = VerticalAlignment.Center };
            var icon = MainWindow.PreviewIcon(20);
            var title = new TextBlock { Text = BandFace.S.Get("liveOnBand"), FontSize = 14 };
            var hint = new TextBlock { Text = BandFace.S.Get("liveFirst"), FontSize = 12, TextWrapping = TextWrapping.Wrap };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Sub");
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 14, 0) };
            text.Children.Add(title); text.Children.Add(hint);
            var row = new DockPanel();
            DockPanel.SetDock(sw, Dock.Right);
            row.Children.Add(sw);
            icon.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(icon); row.Children.Add(text);
            var bar = new Border { MinHeight = 66, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(24, 0, 24, 24), Child = row };
            foreach (var c in new[] { "Card #2B2B2B", "CardBorder #3A3A3A", "Text #F2F2F2", "Sub #A8A8A8", "Accent #7AA2F0", "AccentText #F2F2F2" })
                bar.Resources[c.Split(' ')[0]] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c.Split(' ')[1]));
            bar.SetResourceReference(Border.BackgroundProperty, "Card");
            bar.SetResourceReference(Border.BorderBrushProperty, "CardBorder");
            // клік по вікну закриває його, по смузі — ні
            bar.MouseLeftButtonUp += (s, e) => e.Handled = true;

            Action refresh = () =>
            {
                bool on = live != null && live.Enabled;
                sw.IsEnabled = on; sw.IsChecked = on && live.InEditor;
                icon.Opacity = on ? 1 : 0.5;
                hint.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
                ring.BorderBrush = live?.Shown == id ? PreviewCapsule.Live : new SolidColorBrush(Idle);
            };
            refresh();
            if (live == null) return bar;
            sw.Click += (s, e) => live.SetInEditor(sw.IsChecked == true);
            live.Changed += refresh;
            Loaded += (s, e) => live.SetEditor(this, target);
            Closed += (s, e) => { live.Changed -= refresh; live.SetEditor(this, null); };
            return bar;
        }

        void Draw()
        {
            renderer.Time = (DateTime.Now - start).TotalSeconds;
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            Sharp.Show(image, renderer.Render(theme, 1.5 * dpi * 1.4).Image);
        }
    }

    static class Actions
    {
        static string SafeName(string n)
        {
            var bad = Path.GetInvalidFileNameChars();
            var s = new string((n ?? "").Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim();
            return s.Length == 0 ? "watchface" : s;
        }

        /// <summary>Збирає .bin і зберігає у вибране місце; попередження компілятора — у повідомленні</summary>
        /// <summary>Елементи, не перевірені на браслеті: попередження й підтвердження. false — користувач відмовився.</summary>
        public static bool ConfirmUntested(Window owner, FaceProject p)
        {
            var u = Band10.Untested(p.Root);
            if (u.Count == 0) return true;
            var list = string.Join(", ", u.Select(kv => S.Get(kv.Key == "DataItemText" ? "elText" : "elOther") + " × " + kv.Value));
            return MessageBox.Show(owner, S.Get("untestedAsk", list), "BandFace", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        /// <summary>Збирання .bin триває (повторні натискання ігноруються, як в iOS)</summary>
        static bool compiling;

        /// <summary>Модель підключеного браслета (10 або 11); null — невідома. Задає головне вікно</summary>
        public static Func<int?> ConnectedBand;

        /// <summary>Циферблат має слоти з віджетами (на Band 10 і Band 11 вони влаштовані по-різному)</summary>
        static bool HasSlots(FaceProject p) => p.Resources.Elements.Any(e => e.Tag == "Slot" && e.All("Item").Count > 0);   // слоти: для Band 11 збираються інакше

        /// <summary>Збирає .bin для заданого браслета. Band 10 — як раніше (мініатюри на проєкті, збирання на копії);
        /// Band 11 — окрема копія: рамка й мініатюра 1:1, заголовок Band 11, віджети слотів огорнуті. Живий проєкт не змінюється. Потік інтерфейсу.</summary>
        static async System.Threading.Tasks.Task<Tuple<byte[], List<string>>> CompileFor(FaceProject p, bool band11)
        {
            if (!band11) { WidgetSlots.RefreshPreviews(p); return await p.CompileAsync(); }
            var c = p.CopyForWorker();
            c.EnsureLoaded();
            WidgetSlots.RefreshPreviews(c, true);
            WidgetSlots.PrepareBand11(c);
            return await c.CompileAsync();
        }

        /// <summary>Збирає .bin для встановлення на браслет (поза потоком інтерфейсу, на копії проєкту; профіль проєкту визначає Band 10 чи 11);
        /// null — помилка (показано), користувач відмовився або збирання вже триває. Викликати з потоку інтерфейсу.</summary>
        public static async System.Threading.Tasks.Task<byte[]> BuildAsync(Window owner, FaceProject p)
        {
            if (compiling || !ConfirmUntested(owner, p)) return null;
            // модель підключеного браслета відома — версія для нього без вибору; невідома — питаємо (лише для циферблатів, що збираються по-різному)
            bool band11 = p.Meta.Device.Id == "band11";
            var model = ConnectedBand?.Invoke();
            if (model != null) band11 = model == 11;
            else if (HasSlots(p))
            {
                var pick = BandInstallPicker.Ask(owner, band11);
                if (pick == null) return null;
                band11 = pick.Value;
            }
            compiling = true;
            try { owner.Cursor = Cursors.Wait; return (await CompileFor(p, band11 && HasSlots(p))).Item1; }
            catch (Exception ex)
            {
                MessageBox.Show(owner, S.Get("buildFail", ex.Message), "BandFace", MessageBoxButton.OK, MessageBoxImage.Error);
                return null;
            }
            finally { owner.Cursor = null; compiling = false; }
        }

        public static async void ExportBin(Window owner, FaceProject p)
        {
            if (compiling || !ConfirmUntested(owner, p)) return;
            // зі слотами — вибір браслета (за замовчуванням обидва); без слотів — один файл, як раніше
            bool slots = HasSlots(p), want10 = true, want11 = false;
            if (slots)
            {
                var pick = BandPicker.Ask(owner);
                if (pick == null) return;
                want10 = pick.Item1; want11 = pick.Item2;
            }
            var results = new List<Tuple<string, Tuple<byte[], List<string>>>>();   // суфікс, дані
            compiling = true;
            try
            {
                owner.Cursor = Cursors.Wait;
                if (want10) results.Add(Tuple.Create(slots ? "-B10" : "", await CompileFor(p, false)));
                if (want11) results.Add(Tuple.Create("-B11", await CompileFor(p, true)));
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, S.Get("buildFail", ex.Message), "BandFace", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            finally { owner.Cursor = null; compiling = false; }
            var dlg = new SaveFileDialog { FileName = SafeName(p.DisplayName) + results[0].Item1 + ".bin", Filter = S.Get("binFilter") + "|*.bin", DefaultExt = ".bin" };
            if (dlg.ShowDialog(owner) != true) return;
            var dir = Path.GetDirectoryName(dlg.FileName);
            var stem = Path.GetFileNameWithoutExtension(dlg.FileName);
            var warnings = new List<string>(); var names = new List<string>(); int kb = 0;
            try
            {
                foreach (var r in results)
                {
                    // перший файл — під вибраним іменем; другий — те саме ім'я з іншою позначкою браслета
                    var path = r == results[0] ? dlg.FileName : Path.Combine(dir, stem.Replace(results[0].Item1, "") + r.Item1 + ".bin");
                    File.WriteAllBytes(path, r.Item2.Item1);
                    names.Add(Path.GetFileName(path)); kb += (r.Item2.Item1.Length + 1023) / 1024;
                    warnings.AddRange(r.Item2.Item2);
                }
            }
            catch (Exception ex) { MessageBox.Show(owner, ex.Message, "BandFace", MessageBoxButton.OK, MessageBoxImage.Error); return; }
            // однакові імена — це кольорові варіанти однієї картинки, так і має бути
            var shown = warnings.Where(w => !w.Contains("same name")).Distinct().Take(5).ToList();
            var msg = S.Get("saved", string.Join(", ", names), kb);
            if (shown.Count > 0) msg += "\n\n" + S.Get("warnings") + "\n" + string.Join("\n", shown);
            MessageBox.Show(owner, msg, "BandFace", MessageBoxButton.OK, shown.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
        }

        /// <summary>Додає файли шрифтів у бібліотеку; повертає назви нових сімейств</summary>
        public static List<string> AddFonts(Window owner)
        {
            var dlg = new OpenFileDialog { Multiselect = true, Filter = S.Get("fontFilter") + "|*.ttf;*.otf;*.ttc" };
            var added = new List<string>();
            if (dlg.ShowDialog(owner) != true) return added;
            foreach (var f in dlg.FileNames)
            {
                try { added.AddRange(FontLibrary.Add(f)); }
                catch (Exception ex) { MessageBox.Show(owner, S.Get("fontFail", Path.GetFileName(f), ex.Message), "BandFace"); }
            }
            if (added.Count == 0 && dlg.FileNames.Length > 0) MessageBox.Show(owner, S.Get("fontKnown"), "BandFace");
            return added;
        }
    }
}
