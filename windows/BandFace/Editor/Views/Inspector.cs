// SPDX-License-Identifier: LicenseRef-BandFace
// Панель властивостей: без вибору — циферблат (назва, ID, пристрій, фон, екрани, кольори, розмір файла);
// з вибором — елемент (дані, вигляд, колір, кольорові варіанти, правило показу, дія натискання, позиція).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using BandFace.Faces;
using Microsoft.Win32;

namespace BandFace.Creator
{
    public partial class EditorView
    {
        bool focusName;
        int inspectorToken;
        /// <summary>Розмір .bin рахується один раз на версію проєкту</summary>
        string sizeKey, sizeText;
        DispatcherTimer sizeTimer;

        void Add(UIElement e) => InspectorPanel.Children.Add(e);
        void EditRes(Action a) => project.Edit(_ => a());
        static KeyValuePair<string, string> P(string k, string v) => Ui.P(k, v);

        void BuildInspector()
        {
            double offset = InspectorScroll.VerticalOffset;
            var keep = selected;
            InspectorPanel.Children.Clear();
            inspectorToken++;
            if (project == null) return;
            if (InnerOpen) BuildInner();
            else
            {
                ClearInner();
                if (selected != null && project.Layouts(theme).Contains(selected)) BuildElement(selected);
                else BuildFace();
            }
            // після зміни властивості панель лишається на тому ж місці
            // спершу компоновка нового вмісту — інакше зсув обмежується старою (чи нульовою) висотою вмісту
            InspectorScroll.UpdateLayout();
            if (keep == selected) InspectorScroll.ScrollToVerticalOffset(offset); else InspectorScroll.ScrollToTop();
        }

        TextBlock Title(string t) => new TextBlock { Text = t, FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 2), TextTrimming = TextTrimming.CharacterEllipsis };

        // MARK: Циферблат

        const int MaxNameBytes = 63;

        void BuildFace()
        {
            Add(Title(S.Get("face")));
            Add(Ui.Note(S.Get("faceHint")));

            Add(Ui.Header(S.Get("name")));
            var name = new TextBox { Text = project.Name };
            var bytes = Ui.Note("");
            void Count()
            {
                int n = Encoding.UTF8.GetByteCount(name.Text);
                bytes.Text = S.Get("nameBytes", n, MaxNameBytes);
                bytes.Foreground = n > MaxNameBytes ? (Brush)FindResource("Err") : (Brush)FindResource("Sub");
            }
            void CommitName()
            {
                var t = name.Text.Trim();
                if (t == project.Name || Encoding.UTF8.GetByteCount(t) > MaxNameBytes) return;
                project.Edit(p => p.Root.Set("name", t));
            }
            name.TextChanged += (s, e) => Count();
            name.KeyDown += (s, e) => { if (e.Key == Key.Enter) { CommitName(); e.Handled = true; } };
            name.LostKeyboardFocus += (s, e) => CommitName();
            Count();
            Add(name);
            Add(bytes);
            if (focusName)
            {
                focusName = false;
                Dispatcher.BeginInvoke(new Action(() => { name.Focus(); name.SelectAll(); }), DispatcherPriority.Input);
            }

            Add(Ui.Header(S.Get("faceId")));
            var idRow = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            idRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            idRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            // ID можна ввести вручну: від 7 до 15 цифр (у циферблатів інших авторів довжина різна), перша не 0
            var idBox = new TextBox { Text = project.Root.Str("id") ?? "", MaxLength = 15, FontFamily = new FontFamily("Consolas"), FontSize = 14, Margin = new Thickness(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
            Rtl.Digits(idBox);
            void CommitId()
            {
                var t = idBox.Text.Trim();
                if (t == (project.Root.Str("id") ?? "")) return;
                if (System.Text.RegularExpressions.Regex.IsMatch(t, "^[1-9][0-9]{6,14}$")) project.Edit(p => p.Root.Set("id", t));
                else { MessageBox.Show(Owner, S.Get("idInvalid"), "BandFace", MessageBoxButton.OK, MessageBoxImage.Warning); idBox.Text = project.Root.Str("id") ?? ""; }
            }
            idBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) { CommitId(); e.Handled = true; } };
            // лише цифри — і при наборі, і при вставці
            idBox.PreviewTextInput += (s, e) => { if (!e.Text.All(char.IsDigit)) e.Handled = true; };
            DataObject.AddPastingHandler(idBox, (s, e) =>
            {
                var txt = e.DataObject.GetData(typeof(string)) as string ?? "";
                if (!txt.Trim().All(char.IsDigit)) e.CancelCommand();
            });
            idBox.LostKeyboardFocus += (s, e) => CommitId();
            idRow.Children.Add(idBox);
            var newId = new Button { Content = S.Get("newId"), Style = (Style)FindResource("Btn") };
            newId.Click += (s, e) => project.Edit(p => p.Root.Set("id", ProjectStore.NewFaceId()));
            Grid.SetColumn(newId, 1);
            idRow.Children.Add(newId);
            Add(idRow);
            Add(Ui.Note(S.Get("faceIdHint")));

            Add(Ui.Header(S.Get("device")));
            Add(Ui.Combo(DeviceProfile.All.Select(d => P(d.Id, d.Title)), project.Meta.Device.Id,
                         id => project.Edit(p => p.Meta.Device = DeviceProfile.ById(id))));
            Add(Ui.Note(S.Get("deviceHint")));

            Add(Ui.Header(S.Get("background")));
            var th = project.Theme(theme);
            Add(Ui.ColorRow(S.Get("bgColor"), th?.Str("bgColor") ?? "#000000", h => project.Edit(p => p.Theme(theme)?.Set("bgColor", h))));
            Add(Ui.Button(S.Get("bgImage") + "…", AddBackground));
            Add(Ui.Note(S.Get("bgCropHint")));

            // Стилі: у кожного — звичайний екран і, за бажанням, свій «Завжди на екрані» з власним приглушенням.
            // Копія стилю використовує ті самі картинки — файли не дублюються.
            Add(Ui.Header(S.Get("styles")));
            int cur = project.StyleOf(theme);
            foreach (var st0 in project.StyleThemes())
            {
                int st = st0, aod = project.AodOf(st);
                var box = new StackPanel();
                box.Children.Add(new TextBlock { Text = project.StyleTitle(st), FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
                var nameBox = new TextBox { Text = project.Theme(st)?.Str("name") ?? "", VerticalContentAlignment = VerticalAlignment.Center };
                void CommitStyleName()
                {
                    var t = nameBox.Text.Trim();
                    if (t != (project.Theme(st)?.Str("name") ?? "")) project.Edit(p => p.Theme(st)?.Set("name", t));
                }
                nameBox.LostKeyboardFocus += (s2, e2) => CommitStyleName();
                nameBox.KeyDown += (s2, e2) => { if (e2.Key == System.Windows.Input.Key.Enter) CommitStyleName(); };
                box.Children.Add(Ui.Row(S.Get("styleName"), nameBox));
                // перемикач екранів стилю: звичайний / «Завжди на екрані»
                var screens = new List<KeyValuePair<string, string>> { Ui.P("n", S.Get("normalScreen")) };
                if (aod >= 0) screens.Add(Ui.P("a", S.Get("aodScreen")));
                box.Children.Add(Ui.Chips(null, screens, theme == st ? "n" : theme == aod ? "a" : "", k => ShowTheme(k == "a" ? aod : st)));
                if (aod >= 0)
                {
                    // приглушення всього екрана AOD — чорний напівпрозорий шар поверх
                    box.Children.Add(Ui.Slider(S.Get("aodDim") + ", %", AodDim.Percent(project, aod), 0, 90, 1, v =>
                    {
                        int pc = (int)Math.Round(v);
                        if (pc != AodDim.Percent(project, aod)) project.Edit(p => AodDim.Set(p, aod, pc));
                    }));
                    box.Children.Add(Ui.Button(S.Get("deleteAod"), () =>
                    {
                        if (MessageBox.Show(Owner, S.Get("deleteAodAsk"), "BandFace", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                        theme = st;
                        project.Edit(p => ElementFactory.DeleteTheme(p, aod));
                    }, "DangerBtn"));
                }
                else
                    box.Children.Add(Ui.Button(S.Get("addAod"), () =>
                    {
                        int t = st;
                        project.Edit(p => t = Styles.AddAod(p, st));
                        ShowTheme(t);
                    }));
                if (project.StyleThemes().Count > 1)
                    box.Children.Add(Ui.Button(S.Get("deleteStyle"), () =>
                    {
                        if (MessageBox.Show(Owner, S.Get("deleteStyleAsk"), "BandFace", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                        theme = 0;
                        project.Edit(p => Styles.DeleteStyle(p, st));
                        ShowTheme(0);
                    }, "DangerBtn"));
                foreach (FrameworkElement c in box.Children) if (c is Button) c.Margin = new Thickness(0, 6, 0, 0);
                var card = new Border { Child = box, Padding = new Thickness(12), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 10) };
                card.SetResourceReference(Border.BorderBrushProperty, "CardBorder");
                if (st == cur) card.SetResourceReference(Border.BackgroundProperty, "NavSel");   // поточний стиль підсвічено
                Add(card);
            }
            Add(Ui.ButtonsRow(new[] { "＋ " + S.Get("copyStyle"), "＋ " + S.Get("emptyStyle") }, i =>
            {
                int t = theme;
                project.Edit(p => t = Styles.AddStyle(p, i == 0 ? project.StyleOf(theme) : -1));
                ShowTheme(t);
            }));
            Add(Ui.Note(S.Get("stylesHint")));

            BuildColorVariants();

            Add(Ui.Header(S.Get("file")));
            var size = Ui.Note(S.Get("sizeCounting"));
            Add(size);
            Add(Ui.Button(S.Get("exportBin") + "…", () => Actions.ExportBin(Owner, project), "PrimaryBtn"));
            int token = inspectorToken;
            var key = project.Id + "#" + project.Revision;
            if (sizeKey == key) size.Text = sizeText;
            else
            {
                // розмір рахується повним збиранням — не після кожної зміни, а через ~400 мс після останньої
                sizeTimer?.Stop();
                sizeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                sizeTimer.Tick += async (tm, ev) =>
                {
                    ((DispatcherTimer)tm).Stop();
                    if (token != inspectorToken) return;
                    try
                    {
                        // збирання — поза потоком інтерфейсу, на копії проєкту
                        var r = await project.CompileAsync();
                        sizeText = S.Get("sizeIs", (r.Item1.Length + 1023) / 1024);
                    }
                    catch (Exception ex) { sizeText = S.Get("buildFail", ex.Message); }
                    sizeKey = key;
                    size.Text = sizeText;
                };
                sizeTimer.Start();
            }

            Add(Ui.Header(S.Get("keys")));
            Add(Ui.Note(S.Get("keysHint")));
        }

        static readonly string[] Suggested = { "#FF9500", "#30B455", "#0A84FF", "#FF375F", "#BF5AF2", "#FFD60A", "#64D2FF", "#FF453A", "#AC8E68", "#8E8E93" };

        void BuildColorVariants()
        {
            Add(Ui.Header(S.Get("faceColors")));
            var cols = ColorVariants.Colors(project);
            if (cols.Count < 2)
            {
                Add(Ui.Note(S.Get("cvIntro")));
                Add(Ui.Button(S.Get("cvEnable"), () =>
                {
                    var b = FirstGeneratorColor() ?? "#FFFFFF";
                    var next = Suggested.FirstOrDefault(c => c != b) ?? "#FF9500";
                    variant = 0;
                    project.Edit(p => ColorVariants.Enable(p, b, next));
                }));
                return;
            }
            int style = project.StyleOf(theme);
            // кольори вибраного (поточного) стилю; перемикач стилів — лише коли їх кілька
            var all = cols;
            cols = ColorVariants.Colors(project, style);
            var styles = project.StyleThemes();
            if (styles.Count > 1)
                {
                var pick = Ui.Combo(styles.Select(st => P(st.ToString(), project.StyleTitle(st))), style.ToString(), k => ShowTheme(int.Parse(k)));   // колір лишається, якщо є в новому стилі (FixVariant), інакше — основний
                pick.Margin = new Thickness(0, 0, 0, 10);
                Add(pick);
            }
            for (int i = 0; i < cols.Count; i++)
            {
                int idx = i;
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var colorRow = Ui.ColorRow(i == 0 ? S.Get("baseColor") : S.Get("colorN", i), cols[i], h =>
                {
                    var list = ColorVariants.Colors(project, style);
                    if (idx >= list.Count || list.Contains(ColorVariants.Normalize(h))) return;
                    list[idx] = h;
                    // таблиця повна й такого кольору в циферблаті ще нема — не приймаємо, рядок повертається як був
                    if (!ColorVariants.Accepts(project, style, list)) { Dispatcher.BeginInvoke(new Action(BuildInspector)); return; }
                    project.Edit(p => ColorVariants.SetColors(p, style, list));
                });
                // основний колір — лише для перегляду: це вигляд «як намальовано», змінювати його немає чого
                if (i == 0) colorRow.IsEnabled = false;
                row.Children.Add(colorRow);
                if (i > 0)
                {
                    var del = Ui.Icon("", S.Get("deleteColor"), () =>
                    {
                        var list = ColorVariants.Colors(project, style);
                        list.RemoveAt(idx);
                        variant = 0;
                        project.Edit(p => ColorVariants.SetColors(p, style, list));
                    });
                    del.Margin = new Thickness(8, 0, 0, 8);
                    del.Foreground = (Brush)FindResource("Err");
                    Grid.SetColumn(del, 1);
                    row.Children.Add(del);
                }
                Add(row);
            }
            if (cols.Count < ColorVariants.MaxColors)
            {
                var addBtn = Ui.Button("+ " + S.Get("addColor"), () =>
                {
                    var list = ColorVariants.Colors(project, style);
                    // новий колір: з палітри, якої ще немає в циферблаті; далі — колір іншого стилю, якого немає в цьому; інакше — новий відтінок
                    // таблиця повна — лише повтор кольору, який уже є в циферблаті (в іншому стилі)
                    var next = all.Count >= ColorVariants.MaxTotal
                        ? all.FirstOrDefault(c => !list.Contains(c))
                        : Suggested.FirstOrDefault(c => !all.Contains(c)) ?? all.FirstOrDefault(c => !list.Contains(c));
                    if (next == null)
                    {
                        var h = (all.Count * 47) % 360 / 360.0;
                        Func<double, int> ch = n => { var k = (n + h * 6) % 6; return (int)Math.Round(255 * (1 - 0.8 * Math.Max(0, Math.Min(1, Math.Min(k, 4 - k))))); };
                        next = "#" + ch(5).ToString("X2") + ch(3).ToString("X2") + ch(1).ToString("X2");
                    }
                    list.Add(next);
                    variant = all.Contains(next) ? all.IndexOf(next) : all.Count;
                    project.Edit(p => ColorVariants.SetColors(p, style, list));
                });
                Add(addBtn);
                if (all.Count >= ColorVariants.MaxTotal) Add(Ui.Note(S.Get("colorsFull")));
            }
            Add(Ui.Note(S.Get("cvHowTo")));
            Add(Ui.Button(S.Get("cvDisable"), () => { variant = 0; project.Edit(ColorVariants.Disable); }, "DangerBtn"));
        }

        string FirstGeneratorColor()
        {
            foreach (var l in project.Layouts(0))
            {
                var g = project.Meta.Gen(project.ResourceRef(l.Str("ref"))?.Str("name"));
                if (g != null && g.Drawn) return ColorVariants.Normalize(g.Color);
            }
            return null;
        }

        // MARK: Елемент

        void BuildElement(XNode layout)
        {
            var res = project.ElementOf(layout);
            var kind = Elements.Of(res, project);
            var resName = res?.Str("name") ?? "";
            var gen = project.Meta.Gen(resName);

            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var titles = new StackPanel();
            titles.Children.Add(Title(ConditionalElement.IsCond(res) ? S.Get("kind_cond") : Elements.Title(kind)));
            titles.Children.Add(new TextBlock { Text = resName, FontSize = 12, Foreground = (Brush)FindResource("Sub"), TextTrimming = TextTrimming.CharacterEllipsis });
            head.Children.Add(titles);
            var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            acts.Children.Add(Ui.Icon("", S.Get("duplicate") + " (Ctrl+D)", DuplicateSelected));
            var del = Ui.Icon("", S.Get("delete") + " (Delete)", DeleteSelected);
            del.Foreground = (Brush)FindResource("Err");
            del.Margin = new Thickness(6, 0, 0, 0);
            acts.Children.Add(del);
            Grid.SetColumn(acts, 1);
            head.Children.Add(acts);
            Add(head);
            if (res == null) { Add(Ui.Note(S.Get("missingRes"))); BuildPosition(layout); return; }
            bool inner = layout == innerItem;
            if (kind != ElementKind.Slot && !inner) slotWidget = null;
            // віджет і слот — власні налаштування (макет погоджено 9 листопада)
            if (kind == ElementKind.Widget && WidgetSlots.IsUserWidget(project, res))
            {
                WidgetSection(res, new Point(layout.Int("x"), layout.Int("y")), layout);
                BuildVariantRow(res);
                BuildPosition(layout);
                return;
            }
            if (kind == ElementKind.Slot)
            {
                SlotSection(res, layout);
                // відкритий варіант умови: колір — його, позиція — всього елемента
                if (!ConditionalElement.IsCond(res)) BuildVariantRow(res);
                else if (slotWidget != null && WidgetSlots.Widgets(project, res).Contains(slotWidget)) BuildVariantRow(slotWidget);
                BuildPosition(layout);
                return;
            }

            if (res.Has("source"))
            {
                Add(Ui.Header(S.Get("data")));
                var src = res.Str("source");
                var btn = new Button { Style = (Style)FindResource("Btn"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Height = double.NaN, Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 8) };
                // значок групи · назва (або технічне імʼя) і підпис · стрілка
                btn.Content = SourceRow(src, true);
                btn.HorizontalAlignment = HorizontalAlignment.Stretch;
                btn.Click += (s, e) =>
                {
                    var n = SourcePicker.Pick(Owner, src);
                    if (n != null && n != src) EditRes(() => res.Set("source", n));
                };
                Add(btn);
                DemoSection(src);
            }

            Add(Ui.Header(S.Get("look")));
            switch (kind)
            {
                case ElementKind.Digits: DigitsLook(layout, res, gen); break;
                case ElementKind.Label: LabelLook(res, gen); break;
                case ElementKind.Text: Add(Ui.Note(S.Get("textUnsupported"))); break;
                case ElementKind.Pointer: case ElementKind.Arc: case ElementKind.Line: GaugeLook(res, kind, gen); break;
                case ElementKind.Animation:
                    Add(Ui.Slider(S.Get("interval"), res.Int("interval", 100), 30, 2000, 10, v => EditRes(() => res.Set("interval", (int)v))));
                    Add(Ui.NumberRow(S.Get("repeats"), res.Int("repeatCount"), v => EditRes(() => res.Set("repeatCount", v)), 0, 1000));
                    Add(Ui.Button(S.Get("replaceFrames") + "…", () =>
                    {
                        var imgs = PickImages(true, double.MaxValue, MaxImageSide);
                        var arr = project.ResourceRef(res.Str("ref"));
                        if (imgs.Count == 0 || arr == null) return;
                        var f0 = imgs[0];
                        var frames = imgs.Select(i => Imaging.Contain(i, f0.W, f0.H)).ToList();
                        project.Edit(p =>
                        {
                            res.Remove("ref");
                            ElementFactory.Collect(p, "@" + (arr.Str("name") ?? ""));
                            res.Set("ref", "@" + ElementFactory.AddFrames(p, frames, "frames"));
                        });
                    }));
                    break;
                case ElementKind.Values when WeatherIcons.IsWeather(res):
                {
                    var (on, own) = WeatherIcons.Read(project, res);
                    Add(WeatherList.Build(on, own,
                        c => project.Edit(p => WeatherIcons.Toggle(p, res, c)),
                        c =>
                        {
                            var (changed, image) = AskWeatherIcon(c, own.ContainsKey(c));
                            if (changed) project.Edit(p => WeatherIcons.SetImage(p, res, c, image));
                        }));
                    break;
                }
                case ElementKind.Values:
                {
                    Add(Ui.Note(S.Get("valuesHint")));
                    var prm = res.All("Param");
                    for (int i = 0; i < prm.Count; i++)
                    {
                        var pr = prm[i];
                        Add(Ui.NumberRow(S.Get("threshold", i + 1), pr.Int("value"), v => EditRes(() => pr.Set("value", v))));
                    }
                    if (gen != null && gen.Kind == GenKind.Texts)
                        Add(Ui.ColorRow(S.Get("color"), gen.Color, h => Regen(res.Str("name") ?? "", gen, g => g.Color = h)));
                    Add(Ui.Button(S.Get("replaceImages") + "…", () =>
                    {
                        var imgs = PickImages(true, double.MaxValue, MaxImageSide);
                        if (imgs.Count > 0) project.Edit(p => { ElementFactory.ReplaceValueImages(p, res, imgs); p.Meta.Generators.Remove(res.Str("name") ?? ""); });
                    }));
                    break;
                }
                case ElementKind.Image:
                    // заміна картинки — у блоці «Зображення» нижче
                    if (res.Tag != "Image") Add(Ui.Note(S.Get("framesNote")));
                    break;
                default:
                    Add(Ui.Note(S.Get("otherNote")));
                    break;
            }

            if (!WeatherIcons.IsWeather(res)) BuildImageActions(res);
            BuildVariantRow(res);

            if (res.Tag.StartsWith("DataItem", StringComparison.Ordinal))
            {
                Add(Ui.Header(S.Get("showWhen")));
                Add(Ui.Chips(null, new[] { P("alwaysShow", S.Get("rrAlways")), P("hideWhenOutRange", S.Get("rrData")), P("hideWhenUnitMismatch", S.Get("rrUnit")) },
                             res.Str("renderRule") ?? "alwaysShow", v => EditRes(() => res.Set("renderRule", v))));
                if (res.Str("renderRule") == "hideWhenUnitMismatch") Add(Ui.Note(S.Get("rrUnitHint")));
            }

            if (inner) { BuildItemPosition(layout); return; }
            Add(Ui.Header(S.Get("tap")));
            var cur = ElementFactory.TapApp(project, layout) ?? "";
            var apps = new List<KeyValuePair<string, string>> { P("", S.Get("tapNone")) };
            apps.AddRange(ElementFactory.Apps.Select(a => P(a, S.App(a))).OrderBy(x => x.Value, StringComparer.CurrentCultureIgnoreCase));
            int t0 = theme;
            Add(Ui.Row(S.Get("tapOpens"), Ui.Combo(apps, cur, a => project.Edit(p => ElementFactory.SetTapApp(p, layout, t0, a.Length == 0 ? null : a))), 190));

            BuildPosition(layout);
        }

        /// <summary>Одиниця — своя картинка (Фото, Файл, інший циферблат): стоїть за числом, текст одиниці не діє</summary>
        void PickUnitImage(string name, Generator gen, XNode res)
        {
            var imgs = PickImages(false, double.MaxValue, MaxImageSide);
            if (imgs == null || imgs.Count == 0) return;
            var img = imgs[0];
            var g = gen.Copy(); g.UnitCustom = true; g.Unit = "";
            project.Edit(p => { ElementFactory.Regenerate(p, name, g); ElementFactory.SetUnitImage(p, res, img); });
        }

        void Regen(string name, Generator gen, Action<Generator> change)
        {
            var g = gen.Copy();
            change(g);
            project.Edit(p => ElementFactory.Regenerate(p, name, g));
        }

        // MARK: Цифри

        /// <summary>Рядок джерела даних: плитка зі значком групи, назва й технічне імʼя (якщо назва є), стрілка › (для кнопки)</summary>
        /// <summary>«Значення для перегляду»: однакове для всіх елементів з цим джерелом, на браслет не записується.
        /// Час і дата — свої або справжні (з комп'ютера).</summary>
        void DemoSection(string src)
        {
            var demo = project.Meta.Demo;
            if (src.StartsWith("time"))
            {
                bool real = demo.RealTime;
                if (!demo.TryTime(out var h, out var m)) { h = 10; m = 24; }
                Add(Ui.Chips(S.Get("demoTime"), new[] { Ui.P("own", S.Get("demoOwn")), Ui.P("real", S.Get("demoReal")) }, real ? "real" : "own",
                    k => project.Edit(p => p.Meta.Demo.RealTime = k == "real"), 2));
                if (!real)
                {
                    Add(Ui.NumberRow(S.Get("demoHours"), h, v => project.Edit(p => p.Meta.Demo.Time = $"{v:00}:{m:00}"), 0, 23));
                    Add(Ui.NumberRow(S.Get("demoMinutes"), m, v => project.Edit(p => p.Meta.Demo.Time = $"{h:00}:{v:00}"), 0, 59));
                }
                Add(Ui.Note(S.Get(real ? "demoRealTimeHint" : "demoTimeHint")));
                return;
            }
            if (src.StartsWith("date"))
            {
                bool real = demo.RealDate;
                if (!demo.TryDate(out var d, out var mo, out var y)) { d = 30; mo = 5; y = 2026; }
                Add(Ui.Chips(S.Get("demoDate"), new[] { Ui.P("own", S.Get("demoOwn")), Ui.P("real", S.Get("demoReal")) }, real ? "real" : "own",
                    k => project.Edit(p => p.Meta.Demo.RealDate = k == "real"), 2));
                if (!real)
                {
                    string Fmt(int dd, int mm, int yy) => $"{yy:0000}-{mm:00}-{dd:00}";
                    Add(Ui.NumberRow(S.Get("demoDay"), d, v => project.Edit(p => p.Meta.Demo.Date = Fmt(Math.Min(v, DateTime.DaysInMonth(y, mo)), mo, y)), 1, 31));
                    Add(Ui.NumberRow(S.Get("demoMonth"), mo, v => project.Edit(p => p.Meta.Demo.Date = Fmt(Math.Min(d, DateTime.DaysInMonth(y, v)), v, y)), 1, 12));
                    Add(Ui.NumberRow(S.Get("demoYear"), y, v => project.Edit(p => p.Meta.Demo.Date = Fmt(Math.Min(d, DateTime.DaysInMonth(v, mo)), mo, v)), 2000, 2099));
                }
                Add(Ui.Note(S.Get(real ? "demoRealDateHint" : "demoDateHint")));
                return;
            }
            var r = SampleData.DemoRange(src);
            int cur = SampleData.Value(src, false, demo);
            Add(Ui.Slider(S.Get("demoValue"), cur, Math.Min(r.Min, cur), Math.Max(r.Max, cur), 1, v => project.Edit(p => p.Meta.Demo.Values[src] = (int)Math.Round(v))));
            var note = Ui.Note(S.Get("demoHint"));
            if (demo.Values.ContainsKey(src))
            {
                var reset = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(S.Get("demoDefault")));
                reset.Click += (s, e) => project.Edit(p => p.Meta.Demo.Values.Remove(src));
                note.Inlines.Add(new System.Windows.Documents.Run(" "));
                note.Inlines.Add(reset);
            }
            Add(note);
        }

        internal static FrameworkElement SourceRow(string src, bool chevron, string status = null)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var tile = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            tile.SetResourceReference(Border.BackgroundProperty, "ChipBg");
            var glyph = new TextBlock { Text = SampleData.GroupGlyph(SampleData.GroupOf(src)), FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            glyph.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            tile.Child = glyph;
            g.Children.Add(tile);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock { Text = SampleData.Title(src), FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            if (SampleData.HasTitle(src))
            {
                var id = new TextBlock { Text = src, FontSize = 11, FontFamily = new FontFamily("Cascadia Mono, Consolas"), TextTrimming = TextTrimming.CharacterEllipsis };
                id.SetResourceReference(TextBlock.ForegroundProperty, "Sub");
                texts.Children.Add(id);
            }
            // розділ-статус (у результатах пошуку) і попередження для тиску й цукру
            var met = MetricsCatalog.ByName(src);
            var notes = new List<string>();
            if (status != null) notes.Add(status);
            if (met != null && met.Unreliable) notes.Add(S.Get("metUnreliable"));
            if (notes.Count > 0)
            {
                var st = new TextBlock { Text = string.Join(" · ", notes), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
                st.SetResourceReference(TextBlock.ForegroundProperty, "Sub");
                texts.Children.Add(st);
            }
            Grid.SetColumn(texts, 1); g.Children.Add(texts);
            if (chevron)
            {
                var ch = new TextBlock { Text = "\uE76C", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                ch.SetResourceReference(TextBlock.ForegroundProperty, "Sub");
                Grid.SetColumn(ch, 2); g.Children.Add(ch);
            }
            return g;
        }

        void DigitsLook(XNode layout, XNode res, Generator gen)
        {
            var name = res.Str("name") ?? "";
            if (gen != null && gen.Drawn)
            {
                // шрифт, розмір, ефекти — у вікні «Намалювати шрифтом» (блок «Зображення» нижче); тут лише швидкий колір
                Add(Ui.Note(S.Get("fontSummary", gen.Font.Length > 0 ? gen.Font : S.Get("st" + char.ToUpper(gen.Style[0]) + gen.Style.Substring(1)), (int)gen.FontSize)));
                Add(Ui.ColorRow(S.Get("color"), gen.Color, h => Regen(name, gen, g => g.Color = h)));
                if (!string.IsNullOrEmpty(gen.Color2)) Add(Ui.ColorRow(S.Get("gradientTo"), gen.Color2, h => Regen(name, gen, g => g.Color2 = h)));
                // одиниця після числа: браслет ставить її впритул за останньою цифрою (вирівнювання зліва, по центру, справа)
                string umode = gen.UnitCustom ? "img" : gen.Unit.Length > 0 ? "text" : "none";
                bool unitShown = (project.Meta.Extras.TryGetValue(name, out var exu) && exu.ShowUnit) || res.Has("unitIcon") || gen.Unit.Length > 0;
                if (unitShown) Add(Ui.Chips(S.Get("unit"), new[] { Ui.P("none", S.Get("unitNone")), Ui.P("text", S.Get("unitText")), Ui.P("img", S.Get("unitImg")) }, umode, k =>
                {
                    if (k == "none") Regen(name, gen, g => { g.Unit = ""; g.UnitCustom = false; });
                    else if (k == "text") Regen(name, gen, g => { g.UnitCustom = false; if (g.Unit.Length == 0) g.Unit = "%"; });
                    else PickUnitImage(name, gen, res);
                }, 3));
                if (umode == "text")
                {
                    var unit = new TextBox { Text = gen.Unit };
                    void CommitUnit(string u) { if (u != gen.Unit) Regen(name, gen, g => { g.Unit = u; g.UnitCustom = false; }); }
                    unit.KeyDown += (s, e) => { if (e.Key == Key.Enter) { CommitUnit(unit.Text.Trim()); e.Handled = true; } };
                    unit.LostKeyboardFocus += (s, e) => CommitUnit(unit.Text.Trim());
                    unit.Margin = new Thickness(0, 0, 0, 6);
                    Add(unit);
                    var up = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
                    foreach (var uu in new[] { "%", "\u00B0", "\u00B0C", "\u00B0F", "K", S.Get("unitKm"), S.Get("unitM"), "bpm" })
                    {
                        var b = new Button { Content = uu, Style = (Style)FindResource("Btn"), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 6) };
                        var u2 = uu;
                        b.Click += (s, e) => CommitUnit(u2);
                        up.Children.Add(b);
                    }
                    Add(up);
                    Add(Ui.NumberRow(S.Get("unitSize"), (int)gen.UnitSize, v => Regen(name, gen, g => g.UnitSize = v), 30, 200));
                    Add(Ui.ColorRow(S.Get("unitColor"), string.IsNullOrEmpty(gen.UnitColor) ? gen.Color : gen.UnitColor, h => Regen(name, gen, g => g.UnitColor = h)));
                    Add(Ui.Note(S.Get("unitNote")));
                }
                else if (umode == "img")
                {
                    Add(Ui.Button(S.Get("unitImgPick") + "\u2026", () => PickUnitImage(name, gen, res)));
                    Add(Ui.Note(S.Get("unitImgNote")));
                }
            }
            else Add(Ui.Note(S.Get("digitsNoGen")));
            if (gen != null && gen.Drawn)
            {
                // знаки — додаткові кадри того самого набору (10 — мінус, 11 — крапка): шрифт і вирівнювання спільні з цифрами
                Add(Ui.Switch(S.Get("signMinus"), gen.Minus || gen.Dot, v => Regen(name, gen, g => { g.Minus = v; if (!v) g.Dot = false; })));
                Add(Ui.Switch(S.Get("signDot"), gen.Dot, v => Regen(name, gen, g => { g.Dot = v; if (v) g.Minus = true; })));
                Add(Ui.Note(S.Get("signsNote")));
            }
            // «Число росте»: діє лише коли кількість цифр змінюється (без нулів попереду)
            bool fixedWidth = res.Bool("leadingZero") && res.Int("totalDigits") > 0;
            // у віджеті з розкладкою число центрує сам віджет: вирівнювання зафіксоване («праворуч» = align left)
            bool inFlex = WidgetSlots.FlexParent(project, res) != null;
            Add(Ui.GrowChips(S.Get("grow"), new[] { S.Get("growRight"), S.Get("growCenter"), S.Get("growLeft") },
                             inFlex ? "left" : (res.Str("align") ?? "left"), v => SetNumberAlign(layout, res, v), !fixedWidth && !inFlex,
                             inFlex ? S.Get("growInWidget") : fixedWidth ? S.Get("growNoEffect", res.Int("totalDigits")) : S.Get("growHint")));
            void EditNum(Action a) => project.Edit(p => { a(); LeftIcon.Refresh(p, res); });
            // «Кількість цифр» — справжні цифри; крапка (кадр 11) займає клітинку, тому в файлі totalDigits на 1 більше
            int dotCell() => res.Int("decimalDigits") > 0 ? 1 : 0;
            Add(Ui.NumberRow(S.Get("totalDigits"), Math.Max(1, res.Int("totalDigits") - dotCell()), v => EditNum(() => res.Set("totalDigits", v + dotCell())), 1, 9));
            // дробова частина: decimalDigits > 0; для згенерованих цифр заодно вмикається кадр крапки
            int decimals = res.Int("decimalDigits");
            Add(Ui.Switch(S.Get("fraction"), decimals > 0, v =>
            {
                EditNum(() =>
                {
                    bool was = res.Int("decimalDigits") > 0;
                    res.Set("decimalDigits", v ? 2 : 0);
                    // цифри лишаються тими самими (не менше трьох), крапка додає клітинку; при вимкненні клітинка забирається
                    if (v && !was) res.Set("totalDigits", Math.Max(3, res.Int("totalDigits")) + 1);
                    else if (!v && was) res.Set("totalDigits", Math.Max(1, res.Int("totalDigits") - 1));
                    if (!v) res.Set("decimalOffsetX", 0);
                });
                if (v && gen != null && gen.Drawn && !gen.Dot) Regen(name, gen, g => { g.Dot = true; g.Minus = true; });
                if (!v && gen != null && gen.Drawn && gen.Dot) Regen(name, gen, g => g.Dot = false);
            }));
            if (decimals > 0)
            {
                Add(Ui.NumberRow(S.Get("fractionDigits"), decimals, v => EditNum(() =>
                {
                    res.Set("decimalDigits", v);
                    res.Set("totalDigits", Math.Max(v + 2, res.Int("totalDigits")));
                }), 1, 3));
                Add(Ui.NumberRow(S.Get("fractionOffset"), res.Int("decimalOffsetX"), v => EditNum(() => res.Set("decimalOffsetX", v)), -20, 20));
            }
            Add(Ui.NumberRow(S.Get("digitSpace"), res.Int("space"), v => EditNum(() => res.Set("space", v)), -20, 60));
            bool rotLocked = WidgetSlots.FlexParent(project, res) != null;
            var rotRow = Ui.NumberRow(S.Get("rotation"), res.Int("rotation"), v => EditNum(() => res.Set("rotation", v)), 0, 359);
            if (rotLocked) { rotRow.IsEnabled = false; rotRow.Opacity = 0.4; }
            Add(rotRow);
            Add(Ui.Note(S.Get(rotLocked ? "rotationLocked" : "rotationHint")));
            Add(Ui.Switch(S.Get("leadingZero"), res.Bool("leadingZero"), v => EditNum(() => res.Set("leadingZero", v))));
            DigitExtrasLook(res, gen);
        }

        /// <summary>Одиниця виміру (праворуч) і іконка ліворуч: повзунки, а самі картинки — клітинками в блоці «Зображення»</summary>
        void DigitExtrasLook(XNode res, Generator gen)
        {
            var name = res.Str("name") ?? "";
            var ex = project.Meta.Extras.TryGetValue(name, out var e0) ? e0 : new DigitExtras();
            bool unitOn = ex.ShowUnit || res.Has("unitIcon");
            Add(Ui.Switch(S.Get("showUnit"), unitOn, v => project.Edit(p =>
            {
                var e = p.Meta.Extras.TryGetValue(name, out var cur) ? cur : new DigitExtras();
                e.ShowUnit = v; p.Meta.Extras[name] = e;
                if (p.Meta.Generators.TryGetValue(name, out var g))
                {
                    // цифри, намальовані шрифтом: одиниця — це текст, вимкнення її прибирає
                    if (!v)
                    {
                        var old = res.Str("unitIcon");
                        if (old != null) { res.Remove("unitIcon"); ElementFactory.Collect(p, old); }
                        g.Unit = ""; g.UnitCustom = false;
                    }
                }
                else if (!v)
                {
                    // свої картинки: одиницю лише ховаємо, картинка лишається в клітинці
                    var old = res.Str("unitIcon");
                    if (old != null) { res.Remove("unitIcon"); e.UnitRes = old.TrimStart('@'); }
                }
                else if (e.UnitRes.Length > 0 && p.Resource(e.UnitRes) != null)
                {
                    res.Set("unitIcon", "@" + e.UnitRes); e.UnitRes = "";
                }
            })));
            if (unitOn && res.Has("unitIcon"))
                Add(Ui.NumberRow(S.Get("unitGap"), ex.UnitGap, v => project.Edit(p => UnitGap.Set(p, res, v)), 0, 30));
            if (!InnerOpen) Add(Ui.Switch(S.Get("showLeftIcon"), ex.ShowLeft, v => project.Edit(p => LeftIcon.SetShow(p, res, v))));
            if (ex.ShowLeft)
            {
                Add(Ui.NumberRow(S.Get("leftIconGap"), ex.Gap, v => project.Edit(p =>
                {
                    var e = p.Meta.Extras.TryGetValue(name, out var cur) ? cur : new DigitExtras();
                    e.Gap = v; p.Meta.Extras[name] = e; LeftIcon.Refresh(p, res);
                }), 0, 30));
                if ((res.Str("align") ?? "left") == "center")
                    Add(Ui.Switch(S.Get("leftIconGroup"), ex.Group, v => project.Edit(p =>
                    {
                        var e = p.Meta.Extras.TryGetValue(name, out var cur) ? cur : new DigitExtras();
                        e.Group = v; p.Meta.Extras[name] = e; LeftIcon.Suspend(p, res); LeftIcon.Refresh(p, res);
                    })));
            }
        }

        /// <summary>x числа — точка прив'язки (лівий край / середина / правий край): при зміні вирівнювання число лишається на місці</summary>
        void SetNumberAlign(XNode layout, XNode res, string v)
        {
            if (layout == innerItem)
            {
                // усередині віджета: число лишається на місці
                var was = new FaceRenderer(project).VisibleBounds(res);
                project.Edit(p =>
                {
                    res.Set("align", v);
                    var now = new FaceRenderer(p).VisibleBounds(res);
                    if (was.HasValue && now.HasValue) layout.Set("x", layout.Int("x") + (int)Math.Round(was.Value.X - now.Value.X));
                });
                return;
            }
            // іконка ліворуч на час зміни прибирається, щоб рамка числа була без її зсуву
            project.Edit(p => LeftIcon.Suspend(p, res));
            var b = new FaceRenderer(project).Boxes(theme).FirstOrDefault(x => x.Layout == layout)?.Rect;
            project.Edit(p =>
            {
                res.Set("align", v);
                if (b != null)
                {
                    double x = v == "center" ? b.Value.X + b.Value.Width / 2 : v == "right" ? b.Value.Right : b.Value.X;
                    layout.Set("x", (int)Math.Round(x));
                }
                LeftIcon.Refresh(p, res);
            });
        }

        // MARK: Напис

        /// <summary>Напис: рядок, шрифт (будь-який Windows або доданий), розмір, товщина, колір</summary>
        void LabelLook(XNode res, Generator gen)
        {
            if (gen == null) return;
            var name = res.Str("name") ?? "";
            var text = new TextBox { Text = gen.Text };
            void Commit()
            {
                var t = text.Text.Trim();
                if (t.Length == 0) { text.Text = gen.Text; return; }
                if (t != gen.Text) Regen(name, gen, g => g.Text = t);
            }
            text.KeyDown += (s, e) => { if (e.Key == Key.Enter) { Commit(); e.Handled = true; } };
            text.LostKeyboardFocus += (s, e) => Commit();
            Add(new TextBlock { Text = S.Get("labelText"), FontSize = 13, Margin = new Thickness(0, 0, 0, 6) });
            Add(text);
            Add(Ui.Note(S.Get("labelHint")));
            Add(Ui.ColorRow(S.Get("color"), gen.Color, h => Regen(name, gen, g => g.Color = h)));
            if (!string.IsNullOrEmpty(gen.Color2)) Add(Ui.ColorRow(S.Get("gradientTo"), gen.Color2, h => Regen(name, gen, g => g.Color2 = h)));
        }

        // MARK: Стрілка, дуга, лінія

        void GaugeLook(XNode res, ElementKind kind, Generator gen)
        {
            var name = res.Str("name") ?? "";
            bool drawn = gen != null && gen.Drawn;
            if (kind == ElementKind.Arc && drawn) { ArcLook(res, ElementFactory.Synced(res, gen)); return; }
            if (kind == ElementKind.Line && drawn) { LineLook(res, ElementFactory.Synced(res, gen)); return; }
            if (kind == ElementKind.Arc || kind == ElementKind.Pointer)
                Add(Ui.Slider(S.Get("startAngle"), res.Int("angleStart"), -360, 360, 1, v => EditRes(() => res.Set("angleStart", (int)v))));
            if (kind == ElementKind.Arc)
                Add(Ui.Slider(S.Get("arcLength"), res.Int("angleRange"), -360, 360, 1, v => EditRes(() => res.Set("angleRange", (int)v))));
            if (kind == ElementKind.Pointer)
            {
                Add(Ui.Slider(S.Get("turnRange"), res.Int("angleRange"), -1440, 1440, 5, v => EditRes(() => res.Set("angleRange", (int)v))));
                Add(Ui.NumberRow(S.Get("pivotX"), res.Int("pivotX"), v => EditRes(() => res.Set("pivotX", v))));
                Add(Ui.NumberRow(S.Get("pivotY"), res.Int("pivotY"), v => EditRes(() => res.Set("pivotY", v))));
                Add(Ui.Note(S.Get("pivotHint")));
                Add(Ui.Button(S.Get("handImage") + "…", () =>
                {
                    var imgs = PickImages(false, double.MaxValue, MaxImageSide);
                    if (imgs.Count == 0) return;
                    var img = imgs[0];
                    project.Edit(p =>
                    {
                        var target = p.ResourceRef(res.Str("ref"));
                        if (target == null) return;
                        ElementFactory.ReplaceImage(p, target, img);
                        res.Set("pivotX", img.W / 2).Set("pivotY", img.H - img.W / 2);
                        // своя картинка — параметри малювання стрілки більше не діють
                        p.Meta.Generators.Remove(name);
                    });
                }));
            }
            if (kind == ElementKind.Arc || kind == ElementKind.Line)
                Add(Ui.Chips(S.Get("ends"), new[] { P("round", S.Get("endsRound")), P("normal", S.Get("endsFlat")) },
                             res.Str("endingStyle") == "normal" ? "normal" : "round", v => EditRes(() => res.Set("endingStyle", v))));
            if (!res.Has("valueRangeSource"))
                Add(Ui.NumberRow(S.Get("maxValue"), res.Int("valueRange"), v => EditRes(() => res.Set("valueRange", v)), 1, 1000000));
            if (drawn)
            {
                Add(Ui.Slider(S.Get("length"), gen.Length, 10, 400, 1, v => Regen(name, gen, g => g.Length = v)));
                Add(Ui.Slider(S.Get("thickness"), gen.Width, 2, 60, 1, v => Regen(name, gen, g => g.Width = v)));
                Add(Ui.ColorRow(S.Get("color"), gen.Color, h => Regen(name, gen, g => g.Color = h)));
            }
            else Add(Ui.Note(S.Get("colorByImages")));
        }

        void ArcLook(XNode res, Generator gen)
        {
            var name = res.Str("name") ?? "";
            // Довжина — повзунком; розріз дуги лишається на місці (дуга розтягується симетрично).
            // Середина дуги = Start + Range/2, розріз — навпроти неї.
            double sign = gen.Range < 0 ? -1 : 1;
            double mid = Norm(gen.Start + gen.Range / 2);
            Add(Ui.Slider(S.Get("arcLength"), Math.Abs(gen.Range), 10, 360, 1, v =>
            {
                Regen(name, gen, g => { g.Range = sign * v; g.Start = Norm(mid - sign * v / 2); });
            }));
            Add(Ui.Note(S.Get("arcLengthHint")));
            // Розріз: 8 напрямків — дуга стає симетрично, розрізом у вибраний бік (для 360° — звідки починається заповнення)
            double gap = Math.Abs(Math.Abs(gen.Range) - 360) < 0.5 ? Norm(gen.Start) : Norm(mid + 180);
            Add(Ui.DirectionPad(S.Get("arcGap"), gap, d =>
                Regen(name, gen, g =>
                {
                    double len = Math.Abs(g.Range);
                    g.Start = len >= 359.5 ? d : Norm(d + 180 - sign * len / 2);
                })));
            Add(Ui.NumberRow(S.Get("arcStart"), (int)Math.Round(Norm(gen.Start)), v => Regen(name, gen, g => g.Start = Norm(v)), 0, 359));
            Add(Ui.ButtonsRow(new[] { "−15°", "+15°" }, k => Regen(name, gen, g => g.Start = Norm(g.Start + (k == 0 ? -15 : 15)))));
            Add(Ui.Chips(S.Get("fillDirection"), new[] { P("cw", S.Get("dirCw")), P("ccw", S.Get("dirCcw")) }, gen.Range < 0 ? "ccw" : "cw",
                         v => Regen(name, gen, g =>
                         {
                             // зміна напрямку не зсуває дугу: та сама середина, інший бік заповнення
                             double len = Math.Abs(g.Range), s2 = v == "ccw" ? -1 : 1;
                             g.Range = s2 * len; g.Start = Norm(mid - s2 * len / 2);
                         })));
            Add(Ui.Note(S.Get("arcHandlesHint")));
            Add(Ui.Slider(S.Get("radius"), gen.Radius, 10, 300, 1, v => Regen(name, gen, g => g.Radius = v)));
            Add(Ui.Slider(S.Get("thickness"), gen.Width, 2, 60, 1, v => Regen(name, gen, g => g.Width = v)));
            Add(Ui.Chips(S.Get("ends"), new[] { P("round", S.Get("endsRound")), P("normal", S.Get("endsFlat")) }, gen.Round ? "round" : "normal",
                         v => Regen(name, gen, g => g.Round = v == "round")));
            Add(Ui.Switch(S.Get("endDot"), res.Has("indicatorImage"), v => project.Edit(p => ElementFactory.SetIndicator(p, res, v, gen.Width))));
            if (!res.Has("valueRangeSource"))
                Add(Ui.NumberRow(S.Get("maxValue"), res.Int("valueRange"), v => EditRes(() => res.Set("valueRange", v)), 1, 1000000));
            Add(Ui.ColorRow(S.Get("color"), gen.Color, h => Regen(name, gen, g => g.Color = h)));
            Add(Ui.ColorRow(S.Get("trackColor"), gen.BgColor, h => Regen(name, gen, g => g.BgColor = h)));
        }

        static double Norm(double a) { a %= 360; return a < 0 ? a + 360 : a; }

        static readonly Tuple<string, double>[] LineDirs =
            { Tuple.Create("→", 0.0), Tuple.Create("←", 180.0), Tuple.Create("↑", -90.0), Tuple.Create("↓", 90.0) };

        void LineLook(XNode res, Generator gen)
        {
            var name = res.Str("name") ?? "";
            var layout = InnerOpen ? null : selected;   // усередині віджета лінію не переставляємо на полотні
            double ang = Math.Round(gen.Angle, 1);
            var dir = LineDirs.FirstOrDefault(d => Math.Abs(Norm(d.Item2) - Norm(ang)) < 0.05)?.Item1 ?? "custom";
            var items = LineDirs.Select(d => P(d.Item1, d.Item1)).ToList();
            items.Add(P("custom", S.Get("customAngle")));
            Add(Ui.Chips(S.Get("direction"), items, dir, v =>
            {
                if (v == "custom") { Regen(name, gen, g => g.Angle = Math.Abs(Norm(ang) % 90) < 0.05 ? 45 : ang); return; }
                Regen(name, gen, g => g.Angle = LineDirs.First(d => d.Item1 == v).Item2);
            }));
            if (dir == "custom")
                Add(Ui.Slider(S.Get("angle"), ang > 180 ? ang - 360 : ang, -180, 180, 1, v => Regen(name, gen, g => g.Angle = v)));
            Add(Ui.Slider(S.Get("length"), gen.Length, 4, 600, 1, v => Regen(name, gen, g => g.Length = v)));
            Add(Ui.Slider(S.Get("thickness"), gen.Width, 2, 60, 1, v => Regen(name, gen, g => g.Width = v)));
            Add(Ui.Chips(S.Get("ends"), new[] { P("round", S.Get("endsRound")), P("normal", S.Get("endsFlat")) }, gen.Round ? "round" : "normal",
                         v => Regen(name, gen, g => g.Round = v == "round")));
            // кінці лінії в координатах циферблата
            if (layout != null)
            {
                double x1 = layout.Int("x") + res.Int("startX"), y1 = layout.Int("y") + res.Int("startY");
                double x2 = layout.Int("x") + res.Int("endX"), y2 = layout.Int("y") + res.Int("endY");
                var g4 = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 6) };
                FrameworkElement Cell(string label, double v, Action<int> set)
                {
                    var sp = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
                    sp.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = (Brush)FindResource("Sub"), Margin = new Thickness(0, 0, 0, 3) });
                    sp.Children.Add(Ui.Number((int)Math.Round(v), set));
                    return sp;
                }
                void Place(double a, double b, double c, double d) => project.Edit(p => ElementFactory.PlaceLine(p, res, layout, gen, a, b, c, d));
                g4.Children.Add(Cell("X1", x1, v => Place(v, y1, x2, y2)));
                g4.Children.Add(Cell("Y1", y1, v => Place(x1, v, x2, y2)));
                g4.Children.Add(Cell("X2", x2, v => Place(x1, y1, v, y2)));
                g4.Children.Add(Cell("Y2", y2, v => Place(x1, y1, x2, v)));
                Add(new TextBlock { Text = S.Get("lineEnds"), FontSize = 13, Margin = new Thickness(0, 0, 0, 6) });
                Add(g4);
                Add(Ui.Note(S.Get("lineHandlesHint")));
            }
            if (!res.Has("valueRangeSource"))
                Add(Ui.NumberRow(S.Get("maxValue"), res.Int("valueRange"), v => EditRes(() => res.Set("valueRange", v)), 1, 1000000));
            Add(Ui.ColorRow(S.Get("color"), gen.Color, h => Regen(name, gen, g => g.Color = h)));
            Add(Ui.ColorRow(S.Get("trackColor"), gen.BgColor, h => Regen(name, gen, g => g.BgColor = h)));
        }

        // MARK: Кольорові варіанти елемента

        void BuildVariantRow(XNode res)
        {
            // галочка «кольорові варіанти» — у кожного елемента; де неможливо, видно чому
            var avail = ColorVariants.Check(project, res, out var why);
            bool on = ColorVariants.IsOn(project, res) || ColorVariants.Wanted(project, res);
            Add(Ui.Header(S.Get("faceColors")));
            Add(Ui.Switch(S.Get("cvFollows"), on, v => project.Edit(p => ColorVariants.Set(p, res, v)),
                          avail != ColorVariants.Availability.Unavailable || on));
            if (why != null) Add(Ui.Note(why));
            else if (!ColorVariants.IsEnabled(project)) Add(Ui.Note(S.Get("cvOffHint")));
            else if (on) Add(Ui.Note(S.Get("cvOnHint")));
        }

        // MARK: Позиція

        void BuildPosition(XNode layout)
        {
            Add(Ui.Header(S.Get("position")));
            var box = LeftIcon.GroupRect(project, layout, new FaceRenderer(project).Boxes(theme)) ?? new Rect();
            var g = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 4) };
            FrameworkElement Cell(string label, FrameworkElement c)
            {
                var sp = new StackPanel { Margin = new Thickness(0, 0, 8, 8) };
                sp.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = (Brush)FindResource("Sub"), Margin = new Thickness(0, 0, 0, 3) });
                sp.Children.Add(c);
                return sp;
            }
            g.Children.Add(Cell("X", Ui.Number(layout.Int("x"), v => EditRes(() => LeftIcon.Move(project, layout, v - layout.Int("x"), 0)))));
            g.Children.Add(Cell("Y", Ui.Number(layout.Int("y"), v => EditRes(() => LeftIcon.Move(project, layout, 0, v - layout.Int("y"))))));
            g.Children.Add(Cell(S.Get("width"), new TextBox { Text = ((int)Math.Round(box.Width)).ToString(), IsReadOnly = true, Opacity = 0.7 }));
            g.Children.Add(Cell(S.Get("height"), new TextBox { Text = ((int)Math.Round(box.Height)).ToString(), IsReadOnly = true, Opacity = 0.7 }));
            Add(g);
            var dev = project.Meta.Device;
            var al = Rtl.Fixed(new UniformGrid { Columns = 3 });
            void A(string title, Func<int?> tx, Func<int?> ty)
            {
                var b = new Button { Content = title, Style = (Style)FindResource("Btn"), Margin = new Thickness(0, 0, 4, 4), Padding = new Thickness(4, 0, 4, 0), FontSize = 12 };
                b.Click += (s, e) =>
                {
                    var bx = LeftIcon.GroupRect(project, layout, new FaceRenderer(project).Boxes(theme));
                    if (bx == null) return;
                    int dx = tx() is int x ? x - (int)Math.Round(bx.Value.X) : 0;
                    int dy = ty() is int y ? y - (int)Math.Round(bx.Value.Y) : 0;
                    if (dx != 0 || dy != 0) EditRes(() => LeftIcon.Move(project, layout, dx, dy));
                };
                al.Children.Add(b);
            }
            A(S.Get("alLeft"), () => 0, () => null);
            A(S.Get("alHCenter"), () => (int)Math.Round((dev.Width - box.Width) / 2), () => null);
            A(S.Get("alRight"), () => dev.Width - (int)Math.Round(box.Width), () => null);
            A(S.Get("alTop"), () => null, () => 0);
            A(S.Get("alVCenter"), () => null, () => (int)Math.Round((dev.Height - box.Height) / 2));
            A(S.Get("alBottom"), () => null, () => dev.Height - (int)Math.Round(box.Height));
            Add(al);
            if (AodDim.Find(project, theme) != null)   // AOD з приглушенням: шар можна підняти над чорним шаром — тоді він не тьмяніє
                Add(Ui.Switch(S.Get("aboveDim"), AodDim.IsAbove(layout), v => project.Edit(p => AodDim.SetAbove(p, layout, v))));
            Add(Ui.Note(S.Get("nudgeHint")));
        }
    }
}
