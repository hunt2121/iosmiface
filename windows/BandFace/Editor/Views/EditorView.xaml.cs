// SPDX-License-Identifier: LicenseRef-BandFace
// Редактор циферблата: шари, полотно з вибором і перетягуванням мишею (прив'язка до центру, країв і сітки),
// масштаб, кольорові варіанти, додавання елементів, перегляд і збирання .bin. Властивості — Inspector.cs.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using BandFace.Faces;
using Microsoft.Win32;

namespace BandFace.Creator
{
    public partial class EditorView : UserControl
    {
        FaceProject project;
        FaceRenderer renderer;
        int theme, variant;
        XNode selected;
        List<LayerBox> boxes = new List<LayerBox>();
        double zoom = 1;
        bool fit = false, snap = true, syncingList;
        int grid = 1;

        // перетягування
        XNode dragLayout;
        Point dragStart, mouseStart;
        Point? dragPos;
        bool moved, guideV, guideH;

        public event Action BackRequested;
        /// <summary>«Встановити на браслет»: зібраний .bin і назва; встановлює BandFace звичним шляхом.</summary>
        public event Action<byte[], string> InstallRequested;
        public event Action CancelInstallRequested;
        InstallPopup installPopup;
        bool installing;

        /// <summary>Прогрес встановлення: віконце під кнопкою і відсоток на самій кнопці</summary>
        public void ShowInstall(InstallUpdate u)
        {
            if (installPopup == null) MakeInstallPopup();
            bool wasOpen = installPopup.IsOpen;
            installing = u.State == InstallUpdate.Kind.Connecting || u.State == InstallUpdate.Kind.Uploading;
            InstallBtn.Content = !installing ? S.Get("installBand")
                : u.State == InstallUpdate.Kind.Uploading ? S.Get("instBtn", (int)Math.Floor(u.Fraction * 100)) : S.Get("instBtnConnect");
            // проміжні оновлення не відкривають віконце, якщо його закрили — передача йде далі
            installPopup.Show(u, wasOpen || u.State == InstallUpdate.Kind.Done || u.State == InstallUpdate.Kind.Failed);
        }

        void MakeInstallPopup()
        {
            installPopup = new InstallPopup(InstallBtn)
            {
                Cancel = () => CancelInstallRequested?.Invoke(),
                Retry = () => Install_Click(InstallBtn, null),
            };
        }

        public EditorView()
        {
            InitializeComponent();
            Rtl.Fixed(Workspace); Rtl.Digits(ZoomBox);   // полотно циферблата в арабській не перевертається
            foreach (var g in new[] { 1, 2, 4, 8 }) GridBox.Items.Add(new ComboBoxItem { Content = g.ToString(), Tag = g });
            GridBox.SelectedIndex = 0;
            ApplyTexts();
            // XML-редактор (AvalonEdit) при першому відкритті довго «прогрівається» — готуємо його заздалегідь, коли застосунок нічим не зайнятий
            Loaded += (s, e) => Dispatcher.BeginInvoke(new Action(WarmUpXmlEditor), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        Window Owner => Window.GetWindow(this);

        void ApplyTexts()
        {
            BackBtn.ToolTip = S.Get("back");
            UndoBtn.ToolTip = S.Get("undo") + " (Ctrl+Z)";
            RedoBtn.ToolTip = S.Get("redo") + " (Ctrl+Y)";
            PreviewBtn.Content = S.Get("preview");
            // текст і стрілка окремо: стрілка зі шрифту значків, по центру висоти (у спільному рядку вона «стрибала» вгору)
            var fileContent = new StackPanel { Orientation = Orientation.Horizontal };
            fileContent.Children.Add(new TextBlock { Text = S.Get("fileMenu"), VerticalAlignment = VerticalAlignment.Center });
            fileContent.Children.Add(new TextBlock { Text = "\uE70D", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 1, 0, 0) });
            FileBtn.Content = fileContent;
            InstallBtn.Content = S.Get("installBand");
            VisualMode.Content = S.Get("modeVisual");
            XmlMode.Content = "XML";
            LayersTab.Content = S.Get("layers");
            ImagesTab.Content = S.Get("imagesTab");
            ImagesHint.Text = S.Get("imagesHint");
            AddBtn.Content = "+ " + S.Get("add");
            UpBtn.ToolTip = S.Get("layerUp") + " (Ctrl+])";
            DownBtn.ToolTip = S.Get("layerDown") + " (Ctrl+[)";
            DupBtn.ToolTip = S.Get("duplicate") + " (Ctrl+D)";
            DelBtn.ToolTip = S.Get("delete") + " (Delete)";
            SnapText.Text = S.Get("snap");
            GridText.Text = S.Get("grid");
            FitBtn.Content = S.Get("fit");
            LockBtn.ToolTip = S.Get(locked ? "unlockMove" : "lockMove");
            ShotBtn.ToolTip = S.Get("faceShot");
            NameText.ToolTip = S.Get("faceProps");
            FaceRowTitle.Text = S.Get("face");
            FaceRowSub.Text = S.Get("faceRowSub");
            FaceRow.ToolTip = S.Get("faceProps") + " (Esc)";
        }

        // MARK: Відкриття

        public void Open(FaceProject p)
        {
            if (project != null) project.Changed -= OnChanged;
            project = p;
            p.Changed += OnChanged;
            Watch();
            renderer = new FaceRenderer(p);
            theme = 0; variant = 0; selected = null; fit = false; zoom = 1; // відкривається в 100%; «Вмістити» — кнопкою
            // новий проєкт відкривається у візуальному режимі
            xmlBase = null;
            xmlPreviewRoot = null; XmlPreview.Source = null;   // превʼю попереднього циферблата не показуємо
            VisualMode.IsChecked = true; XmlMode.IsChecked = false;
            XmlView.Visibility = Visibility.Collapsed; VisualView.Visibility = Visibility.Visible;
            if (p.Themes.Count == 0) p.Edit(x => x.Root.Add("Theme").Set("type", "normal").Set("name", "").Set("bgColor", "#000000"));
            RefreshAll();
            Focus();
        }

        bool saveWarned;

        void OnChanged()
        {
            if (project == null) return;
            // попередження про невдале збереження — один раз, доки знову не вдасться
            if (project.SaveFailed && !saveWarned) MessageBox.Show(Owner, S.Get("saveFail"), "BandFace", MessageBoxButton.OK, MessageBoxImage.Warning);
            saveWarned = project.SaveFailed;
            if (theme >= project.Themes.Count) theme = 0;
            if (selected != null && !project.Layouts(theme).Contains(selected)) selected = null;
            if (variant >= ColorVariants.Colors(project).Count) variant = 0;
            FixVariant();
            RefreshAll();
            XmlProjectChanged();
        }

        void RefreshAll()
        {
            if (project == null) return;
            NameText.Text = project.DisplayName;
            InfoText.Text = project.Meta.Device.Title + " · " + project.Meta.Device.Width + "×" + project.Meta.Device.Height;
            UndoBtn.IsEnabled = project.CanUndo;
            RedoBtn.IsEnabled = project.CanRedo;
            RefreshScreens();
            RefreshLayers();
            if (ImagesPane.Visibility == Visibility.Visible) RefreshImages();
            RefreshSwatches();
            Redraw();
            BuildInspector();
        }

        void RefreshScreens()
        {
            syncingList = true;
            ScreenBox.Items.Clear();
            var ts = project.Themes;
            for (int i = 0; i < ts.Count; i++)
            {
                // кілька стилів — «Стиль 2 · Спорт» і «Стиль 2 · Завжди на екрані»; один — як раніше
                bool many = project.StyleThemes().Count > 1;
                string label = project.IsAod(i)
                    ? (many ? S.Get("styleN", project.StyleNumber(i)) + " · " + S.Get("screenAod") : S.Get("screenAod"))
                    : (many ? project.StyleTitle(i) : S.Get("screenMain"));
                ScreenBox.Items.Add(new ComboBoxItem { Content = label, Tag = i });
            }
            ScreenBox.SelectedIndex = Math.Min(theme, ts.Count - 1);
            ScreenBox.IsEnabled = ts.Count > 1;
            syncingList = false;
        }

        void Screen_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (syncingList || !(ScreenBox.SelectedItem is ComboBoxItem it)) return;
            theme = (int)it.Tag;
            selected = null;
            FixVariant();
            RefreshAll();
        }

        /// <summary>Колір, якого немає в поточному стилі, на полотні не показуємо — повертаємо основний</summary>
        void FixVariant()
        {
            if (project != null && variant > 0 && !ColorVariants.StyleHas(project, project.StyleThemes().IndexOf(project.StyleOf(theme)), variant)) variant = 0;
        }

        public void ShowTheme(int t)
        {
            theme = Math.Max(0, Math.Min(t, project.Themes.Count - 1));
            selected = null;
            FixVariant();   // колір лишається, якщо є в новому стилі, інакше — основний
            RefreshAll();
        }

        // MARK: Шари

        static string Glyph(ElementKind k)
        {
            switch (k)
            {
                case ElementKind.Text: case ElementKind.Label: return "Aa";
                case ElementKind.Digits: return "12";
                case ElementKind.Image: return "▣";
                case ElementKind.Animation: return "▶";
                case ElementKind.Pointer: return "◷";
                case ElementKind.Arc: return "◔";
                case ElementKind.Line: return "▬";
                case ElementKind.Values: return "▦";
                case ElementKind.Widget: return "◫";
                case ElementKind.Slot: return "⬚";
                default: return "□";
            }
        }

        void RefreshLayers()
        {
            syncingList = true;
            LayersList.Items.Clear();
            var ls = project.Layouts(theme);
            for (int i = ls.Count - 1; i >= 0; i--)
            {
                var l = ls[i];
                if (AodDim.Is(project, l, theme)) continue;
                var res = project.ElementOf(l);
                var kind = Elements.Of(res, project);
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.Children.Add(new TextBlock
                {
                    Text = Glyph(kind), FontFamily = new FontFamily("Segoe UI Symbol"), FontSize = kind == ElementKind.Text || kind == ElementKind.Label || kind == ElementKind.Digits ? 12 : 15,
                    FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("Sub"),
                });
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock { Text = Elements.Title(kind), FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis });
                var src = res?.Str("source");
                var sub = src != null ? SampleData.Title(src)
                        : kind == ElementKind.Label ? "«" + project.Meta.Gen(res?.Str("name"))?.Text + "»" : res?.Str("name") ?? "";
                if (kind == ElementKind.Widget && WidgetSlots.IsUserWidget(project, res)) sub = res.Str("widgetName") ?? sub;
                if (kind == ElementKind.Slot) sub = string.Join(", ", WidgetSlots.Widgets(project, res).Select(x => x.Str("widgetName") ?? "?"));
                var app = ElementFactory.TapApp(project, l);
                if (app != null) sub += "  ↗ " + S.App(app);
                sp.Children.Add(new TextBlock { Text = sub, FontSize = 11, Foreground = (Brush)FindResource("Sub"), TextTrimming = TextTrimming.CharacterEllipsis });
                Grid.SetColumn(sp, 1);
                row.Children.Add(sp);
                var item = new ListBoxItem { Content = row, Tag = l };
                LayersList.Items.Add(item);
                if (l == selected) LayersList.SelectedItem = item;
            }
            bool has = selected != null;
            FaceRow.Background = has ? Brushes.Transparent : (Brush)FindResource("NavSel");
            UpBtn.IsEnabled = DownBtn.IsEnabled = DupBtn.IsEnabled = DelBtn.IsEnabled = has;
            syncingList = false;
        }

        void Layers_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (syncingList) return;
            var l = (LayersList.SelectedItem as ListBoxItem)?.Tag as XNode;
            if (l == selected) return;
            ClearInner();
            Select(l);
        }

        void Select(XNode l)
        {
            if (l != selected) ClearInner();
            selected = l;
            syncingList = true;
            LayersList.SelectedItem = LayersList.Items.Cast<ListBoxItem>().FirstOrDefault(i => i.Tag == l);
            LayersList.SelectedItem?.Let(it => LayersList.ScrollIntoView(it));
            syncingList = false;
            UpBtn.IsEnabled = DownBtn.IsEnabled = DupBtn.IsEnabled = DelBtn.IsEnabled = l != null;
            FaceRow.Background = l == null ? (Brush)FindResource("NavSel") : Brushes.Transparent;
            DrawOverlay();
            BuildInspector();
            // вкладка «Зображення» показує картинки вибраного шару — оновити після зміни вибору
            if (ImagesPane.Visibility == Visibility.Visible)
                Dispatcher.BeginInvoke(new Action(RefreshImages), System.Windows.Threading.DispatcherPriority.Background);
        }

        void MoveSelected(int delta)
        {
            if (selected == null) return;
            var ls = project.Layouts(theme);
            int i = ls.IndexOf(selected);
            if (i < 0) return;
            int t = Math.Max(0, Math.Min(ls.Count - 1, i + delta));
            if (t == i) return;
            var l = selected;
            project.Edit(p => ElementFactory.Move(p, l, theme, t));
        }

        void Up_Click(object sender, RoutedEventArgs e) => MoveSelected(1);
        void Down_Click(object sender, RoutedEventArgs e) => MoveSelected(-1);
        void Dup_Click(object sender, RoutedEventArgs e) => DuplicateSelected();
        void Del_Click(object sender, RoutedEventArgs e) => DeleteSelected();

        void DuplicateSelected()
        {
            if (InnerOpen) { DuplicateInner(); return; }
            if (selected == null) return;
            var l = selected;
            XNode copy = null;
            project.Edit(p => copy = ElementFactory.Duplicate(p, l, theme));
            if (copy != null) Select(copy);
        }

        void DeleteSelected()
        {
            if (InnerOpen) { DeleteInner(); return; }
            if (selected == null) return;
            var l = selected;
            selected = null;
            project.Edit(p => ElementFactory.Delete(p, l, theme));
        }

        // MARK: Полотно

        double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;

        /// <summary>Смуга прокрутки займає 12 px: розмір «області перегляду» для центрування й «Вмістити» беремо від розміру вікна
        /// мінус цей запас, а не від ViewportWidth/Height — інакше поява смуги міняє розмір, той — наявність смуги, і смуги безкінечно блимають</summary>
        const double BarReserve = 12;

        void Workspace_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            double w = Math.Max(0, Workspace.ActualWidth - BarReserve), h = Math.Max(0, Workspace.ActualHeight - BarReserve);
            if (Math.Abs(StageHost.MinWidth - w) > 0.5) StageHost.MinWidth = w;
            if (Math.Abs(StageHost.MinHeight - h) > 0.5) StageHost.MinHeight = h;
            if (fit && project != null) Redraw();
        }

        double FitZoom()
        {
            var dev = project.Meta.Device;
            double vw = Workspace.ActualWidth - BarReserve;
            // нижня смуга лежить поверх полотна — «Вмістити» ставить циферблат над нею
            double vh = Workspace.ActualHeight - BarReserve - BarHeight;
            if (vw <= 0 || vh <= 0) return 1;
            return Math.Max(0.4, Math.Min(6, Math.Min((vw - 40) / dev.Width, (vh - 40) / dev.Height)));
        }

        double BarHeight => BottomBar.ActualHeight + BottomBar.Margin.Top + BottomBar.Margin.Bottom;

        public void Redraw()
        {
            if (project == null) return;
            // місце під нижньою смугою: циферблат по центру видимої частини, а не під смугою
            Stage.Margin = new Thickness(16, 16, 16, 16 + BarHeight);
            if (fit) zoom = FitZoom();
            var dev = project.Meta.Device;
            renderer.ColorVariant = variant;
            renderer.Overrides.Clear();
            var r = renderer.Render(theme, zoom * Dpi);
            boxes = r.Boxes;
            ImgBelow.Source = r.Image;
            ImgLayer.Source = null; ImgAbove.Source = null; ImgLayer.RenderTransform = null;
            double w = dev.Width * zoom, h = dev.Height * zoom;
            Face.Width = w; Face.Height = h;
            Overlay.Width = w; Overlay.Height = h;
            double rad = dev.Corner * zoom;
            Face.Clip = new RectangleGeometry(new Rect(0, 0, w, h), rad, rad);
            Ring.CornerRadius = new CornerRadius(rad + 3);
            if (!ZoomBox.IsKeyboardFocused) ZoomBox.Text = Math.Round(zoom * 100) + " %";
            DrawOverlay();
        }

        void SetZoom(double z) { fit = false; zoom = Math.Max(0.25, Math.Min(8, z)); Redraw(); }

        /// <summary>Масштаб числом: «150», «150%» або «150 %», Enter — застосувати, Esc — повернути.</summary>
        void ZoomBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { ApplyZoomText(); Workspace.Focus(); e.Handled = true; }
            else if (e.Key == Key.Escape) { ZoomBox.Text = Math.Round(zoom * 100) + " %"; Workspace.Focus(); e.Handled = true; }
        }

        void ZoomBox_LostFocus(object sender, KeyboardFocusChangedEventArgs e) => ApplyZoomText();

        void ApplyZoomText()
        {
            var t = new string(ZoomBox.Text.Where(c => char.IsDigit(c) || c == '.' || c == ',').ToArray()).Replace(',', '.');
            if (double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0)
                SetZoom(Math.Max(25, Math.Min(800, v)) / 100.0);
            else ZoomBox.Text = Math.Round(zoom * 100) + " %";
        }

        void FaceRow_Click(object sender, MouseButtonEventArgs e) => Select(null);
        void ZoomIn_Click(object sender, RoutedEventArgs e) => SetZoom(zoom * 1.25);
        void ZoomOut_Click(object sender, RoutedEventArgs e) => SetZoom(zoom / 1.25);
        void Fit_Click(object sender, RoutedEventArgs e) { fit = true; Redraw(); }

        void Workspace_Wheel(object sender, MouseWheelEventArgs e)
        {
            if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
            SetZoom(zoom * (e.Delta > 0 ? 1.1 : 1 / 1.1));
            e.Handled = true;
        }

        void Snap_Click(object sender, RoutedEventArgs e) => snap = SnapBox.IsChecked == true;
        void Grid_Changed(object sender, SelectionChangedEventArgs e) => grid = (GridBox.SelectedItem as ComboBoxItem)?.Tag as int? ?? 1;

        Rect? SelectedBox()
        {
            if (selected == null) return null;
            return LeftIcon.GroupRect(project, selected, boxes);
        }

        void DrawOverlay()
        {
            Overlay.Children.Clear();
            if (project == null) return;
            var dev = project.Meta.Device;
            var sel = (Brush)FindResource("Select");
            var b0 = SelectedBox();
            if (b0.HasValue)
            {
                var b = b0.Value;
                if (dragPos.HasValue && moved) b.Offset(dragPos.Value.X - dragStart.X, dragPos.Value.Y - dragStart.Y);
                var r = new Rect(b.X * zoom, b.Y * zoom, Math.Max(b.Width * zoom, 6), Math.Max(b.Height * zoom, 6));
                System.Windows.Shapes.Shape rect;
                var dash = new DoubleCollection { 4, 2 };
                if (SizeTarget(out _, out _))
                {
                    // віджет і слот: форма екрана внизу, не виходить за край, кути м'які (як рамка вибору на браслеті)
                    double rr;
                    var core = WidgetSlots.SoftCore(r, 3, Tuple.Create(new Rect(0, 0, dev.Width * zoom, dev.Height * zoom), dev.Corner * zoom), WidgetSlots.CornerRadius * zoom, out rr);
                    Geometry g = WidgetSlots.Dilate(core, rr);
                    rect = new System.Windows.Shapes.Path { Data = g, Stroke = sel, StrokeThickness = 1.5, StrokeDashArray = dash };
                }
                else
                {
                    rect = new Rectangle { Width = r.Width, Height = r.Height, Stroke = sel, StrokeThickness = 1.5, StrokeDashArray = dash, RadiusX = 3, RadiusY = 3 };
                    Canvas.SetLeft(rect, r.X); Canvas.SetTop(rect, r.Y);
                }
                Overlay.Children.Add(rect);
                // у дуги й лінії — свої ручки на кінцях (DrawHandles), кутові не показуємо
                bool gauge = GaugeRes(out _) != null;
                if (!gauge) foreach (var pt in new[] { r.TopLeft, r.TopRight, r.BottomLeft, r.BottomRight })
                {
                    var hnd = new Ellipse { Width = 9, Height = 9, Fill = Brushes.White, Stroke = sel, StrokeThickness = 1.5 };
                    Canvas.SetLeft(hnd, pt.X - 4.5); Canvas.SetTop(hnd, pt.Y - 4.5);
                    Overlay.Children.Add(hnd);
                }
                // повернуте число: червона крапка рівно в точці повороту (точка макета)
                if (!gauge)
                {
                    var prs = project.Resource((selected.Str("ref") ?? "").TrimStart('@'));
                    if (prs != null && prs.Tag == "DataItemImageNumber" && prs.Int("rotation") != 0 && WidgetSlots.FlexParent(project, prs) == null)
                    {
                        double sx = dragPos.HasValue && moved ? dragPos.Value.X - dragStart.X : 0, sy = dragPos.HasValue && moved ? dragPos.Value.Y - dragStart.Y : 0;
                        var pv = new Point((selected.Int("x") + sx) * zoom, (selected.Int("y") + sy) * zoom);
                        // крапка рівно в центрі обертання, поверх кутової ручки (дотики вона не приймає)
                        var pd = new Ellipse { Width = 8, Height = 8, Fill = Brushes.Red, Stroke = Brushes.White, StrokeThickness = 1.5, IsHitTestVisible = false };
                        Canvas.SetLeft(pd, pv.X - 4); Canvas.SetTop(pd, pv.Y - 4);
                        Overlay.Children.Add(pd);
                    }
                }
                // повернуті числа в рамці (ряд/колонка): крапка в лівому верхньому куті слота, навколо якого браслет їх обертає
                if (!gauge && !(dragPos.HasValue && moved))
                {
                    var fw = project.Resource((selected.Str("ref") ?? "").TrimStart('@'));
                    if (fw != null && fw.Tag == "Widget" && WidgetSlots.Arrange(fw) != "free")
                    {
                        var fitems = fw.All("Item").ToList();
                        var frot = fitems.Select(it => { var fr = project.Resource((it.Str("ref") ?? "").TrimStart('@')); return fr != null && fr.Tag == "DataItemImageNumber" && fr.Int("rotation") % 360 != 0; }).ToList();
                        if (frot.Any(b => b))
                        {
                            var foffs = new FaceRenderer(project).WidgetOffsets(fw);
                            for (int fi = 0; fi < fitems.Count && fi < foffs.Count; fi++)
                            {
                                if (!frot[fi]) continue;
                                var fp = new Point((selected.Int("x") + foffs[fi].X) * zoom, (selected.Int("y") + foffs[fi].Y) * zoom);
                                var fd = new Ellipse { Width = 8, Height = 8, Fill = Brushes.Red, Stroke = Brushes.White, StrokeThickness = 1.5, IsHitTestVisible = false };
                                Canvas.SetLeft(fd, fp.X - 4); Canvas.SetTop(fd, fp.Y - 4);
                                Overlay.Children.Add(fd);
                            }
                        }
                    }
                }
                if (dragPos.HasValue && moved)
                {
                    var tag = new Border
                    {
                        Background = sel, CornerRadius = new CornerRadius(3), Padding = new Thickness(5, 1, 5, 1),
                        Child = new TextBlock { Text = "X " + (int)dragPos.Value.X + " · Y " + (int)dragPos.Value.Y, Foreground = Brushes.White, FontSize = 11, FontWeight = FontWeights.SemiBold },
                    };
                    Canvas.SetLeft(tag, r.X); Canvas.SetTop(tag, Math.Max(0, r.Y - 22));
                    Overlay.Children.Add(tag);
                }
            }
            DrawHandles(sel);
            DrawSizeHandles(sel);
            // пунктир навколо відкритого елемента всередині віджета
            if (!(dragPos.HasValue && moved) && InnerFrame() is Rect inr)
            {
                var fr = new Rectangle { Width = inr.Width * zoom + 6, Height = inr.Height * zoom + 6, Stroke = (Brush)FindResource("Accent"), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 3, 2 }, RadiusX = 3, RadiusY = 3, IsHitTestVisible = false };
                Canvas.SetLeft(fr, inr.X * zoom - 3); Canvas.SetTop(fr, inr.Y * zoom - 3);
                Overlay.Children.Add(fr);
            }
            var guide = (Brush)FindResource("Guide");
            if (guideV) Ui.GuideLine(Overlay, true, dev.Width * zoom / 2, dev.Height * zoom, guide);
            if (guideH) Ui.GuideLine(Overlay, false, dev.Height * zoom / 2, dev.Width * zoom, guide);
        }

        /// <summary>Дотик на іконці ліворуч вибирає число: вони одне ціле</summary>
        XNode Hit(Point pt)
        {
            var l = HitRaw(pt);
            return l == null ? null : LeftIcon.OwnerLayout(project, l) ?? l;
        }

        XNode HitRaw(Point pt)
        {
            // шари під точкою, згори донизу; приглушення AOD не вибирається — воно у властивостях циферблата
            var cands = new List<XNode>();
            for (int i = boxes.Count - 1; i >= 0; i--)
            {
                if (AodDim.Is(project, boxes[i].Layout, theme)) continue;
                var r = boxes[i].Rect; r.Inflate(4, 4);
                if (r.Contains(pt)) cands.Add(boxes[i].Layout);
            }
            // спершу — ті, що справді намальовані в цьому місці: прозора частина рамки (середина дуги, поля картинки)
            // не закриває шари під нею
            var rd = new FaceRenderer(project) { ColorVariant = variant };
            var solid = cands.Where(l => rd.OpaqueNear(l, pt)).ToList();
            if (selected != null && solid.Contains(selected)) return selected;
            if (solid.Count > 0) return solid[0];
            // у порожньому місці: вже вибраний (щоб його легко тягнути), далі — верхній шар
            if (selected != null)
            {
                var b = boxes.FirstOrDefault(x => x.Layout == selected);
                if (b != null) { var r = b.Rect; r.Inflate(6, 6); if (r.Contains(pt)) return selected; }
            }
            return cands.FirstOrDefault();
        }

        Point FacePoint(MouseEventArgs e) { var p = e.GetPosition(Face); return new Point(p.X / zoom, p.Y / zoom); }

        /// <summary>Замок: елементи не пересуваються; клік лише вибирає, перетягування прокручує полотно</summary>
        bool locked;
        Point? panFrom;
        double panH, panV;

        /// <summary>Кнопка знімка: меню, як у кнопки стилів — із закругленими кутами, без них, або набір кількох екранів</summary>
        void Shot_Click(object sender, RoutedEventArgs e)
        {
            if (project == null) return;
            var m = new ContextMenu();
            Ui.MenuAdd(m, S.Get("shotWithCorners"), "", () => SaveShot(true)).Icon = ShotIcon(0);
            Ui.MenuAdd(m, S.Get("shotSquare"), "", () => SaveShot(false)).Icon = ShotIcon(1);
            m.Items.Add(new Separator());
            Ui.MenuAdd(m, S.Get("shotSetMenu"), "", () => ShotSetWindow.Open(Window.GetWindow(this), project, theme, variant)).Icon = ShotIcon(2);
            Ui.MenuBelow(m, ShotBtn);
            m.IsOpen = true;
        }

        static Image ShotIcon(int kind) => new Image { Width = 18, Height = 18, Source = ShotComposer.MenuIcon(kind, (Brush)Application.Current.Resources["Text"]) };

        /// <summary>Знімок поточного екрана циферблата (з вибраним кольором) у PNG 2× — із закругленими кутами й прозорістю або прямокутний; одразу вибір, куди зберегти</summary>
        void SaveShot(bool rounded)
        {
            var name = new string((project.DisplayName ?? "").Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) ? '-' : c).ToArray()).Trim();
            var dlg = new SaveFileDialog { Filter = "PNG|*.png", DefaultExt = ".png", FileName = (name.Length > 0 ? name : "watchface") + ".png" };
            if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
            try
            {
                var rd = new FaceRenderer(project) { ColorVariant = variant };
                var img = rd.Render(theme, 2).Image;
                // як екран браслета: закруглені кути (як на превʼю), поза ними — прозорість
                int w = img.PixelWidth, h = img.PixelHeight;
                double r = rounded ? project.Meta.Device.Corner * w / project.Meta.Device.Width : 0;
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), r, r));
                    // екран браслета чорний: під картинкою — чорне, щоб усередині не лишалося напівпрозорих пікселів
                    dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, w, h));
                    dc.DrawImage(img, new Rect(0, 0, w, h));
                    dc.Pop();
                }
                var shot = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                shot.Render(dv);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(shot));
                using (var f = File.Create(dlg.FileName)) enc.Save(f);
            }
            catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), ex.Message, "BandFace", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        void Lock_Click(object sender, RoutedEventArgs e)
        {
            locked = LockBtn.IsChecked == true;
            LockBtn.Content = locked ? "\uE72E" : "\uE785";
            LockBtn.ToolTip = S.Get(locked ? "unlockMove" : "lockMove");
        }

        /// <summary>Натиск почався на вже вибраному шарі (другий клік відкриває елемент усередині віджета)</summary>
        bool tapOnSelected;
        Point pressPoint;

        void Stage_Down(object sender, MouseButtonEventArgs e)
        {
            if (project == null) return;
            Focus();
            var pt = FacePoint(e);
            if (locked)
            {
                var hit = Hit(pt);
                if (hit != selected) Select(hit);
                else OpenInner(pt, hit);
                panFrom = e.GetPosition(Workspace);
                panH = Workspace.HorizontalOffset; panV = Workspace.VerticalOffset;
                StageHost.CaptureMouse();
                StageHost.Cursor = Cursors.SizeAll;
                e.Handled = true;
                return;
            }
            pressPoint = pt;
            tapOnSelected = false;
            if (StartSizeDrag(pt)) { StageHost.CaptureMouse(); e.Handled = true; return; }
            if (StartHandleDrag(pt)) { StageHost.CaptureMouse(); e.Handled = true; return; }
            var l = Hit(pt);
            if (l == null) { if (selected != null) Select(null); return; }
            tapOnSelected = l == selected;
            if (l != selected) Select(l);
            dragLayout = l;
            dragStart = new Point(l.Int("x"), l.Int("y"));
            mouseStart = pt;
            moved = false;
            StageHost.CaptureMouse();
            e.Handled = true;
        }

        void Stage_Move(object sender, MouseEventArgs e)
        {
            if (panFrom.HasValue)
            {
                var p = e.GetPosition(Workspace);
                Workspace.ScrollToHorizontalOffset(panH - (p.X - panFrom.Value.X));
                Workspace.ScrollToVerticalOffset(panV - (p.Y - panFrom.Value.Y));
                return;
            }
            if (sizeHandle != null) { MoveSize(FacePoint(e)); return; }
            if (handle != null) { MoveHandle(FacePoint(e)); return; }
            if (dragLayout == null) return;
            var pt = FacePoint(e);
            double dx = pt.X - mouseStart.X, dy = pt.Y - mouseStart.Y;
            if (!moved)
            {
                if ((Math.Abs(dx) + Math.Abs(dy)) * zoom < 3) return;
                moved = true;
                MakeCache(dragLayout);
            }
            var dev = project.Meta.Device;
            double W = dev.Width, H = dev.Height;
            double x = dragStart.X + dx, y = dragStart.Y + dy;
            double g = Math.Max(1, grid);
            x = Math.Round(x / g) * g; y = Math.Round(y / g) * g;
            guideV = guideH = false;
            var bxr = LeftIcon.GroupRect(project, dragLayout, boxes);
            if (snap && bxr != null && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
            {
                var b = bxr.Value;
                double offX = b.X - dragStart.X, offY = b.Y - dragStart.Y;
                double cx = x + offX + b.Width / 2, cy = y + offY + b.Height / 2;
                if (Math.Abs(cx - W / 2) < 4) { x = W / 2 - b.Width / 2 - offX; guideV = true; }
                if (Math.Abs(cy - H / 2) < 4) { y = H / 2 - b.Height / 2 - offY; guideH = true; }
                if (Math.Abs(x + offX) < 4) x = -offX;
                if (Math.Abs(y + offY) < 4) y = -offY;
                if (Math.Abs(x + offX + b.Width - W) < 4) x = W - b.Width - offX;
                if (Math.Abs(y + offY + b.Height - H) < 4) y = H - b.Height - offY;
            }
            dragPos = new Point(Math.Round(x), Math.Round(y));
            ImgLayer.RenderTransform = new TranslateTransform((dragPos.Value.X - dragStart.X) * zoom, (dragPos.Value.Y - dragStart.Y) * zoom);
            DrawOverlay();
        }

        void Stage_Up(object sender, MouseButtonEventArgs e)
        {
            if (panFrom.HasValue) { panFrom = null; StageHost.ReleaseMouseCapture(); StageHost.Cursor = null; return; }
            if (sizeHandle != null)
            {
                StageHost.ReleaseMouseCapture(); EndSizeDrag();
                // клік без руху біля краю маленького віджета — теж відкриває елемент
                var up = FacePoint(e);
                if ((Math.Abs(up.X - pressPoint.X) + Math.Abs(up.Y - pressPoint.Y)) * zoom < 3) OpenInner(pressPoint, selected);
                return;
            }
            if (handle != null) { StageHost.ReleaseMouseCapture(); EndHandleDrag(); return; }
            if (dragLayout == null) return;
            StageHost.ReleaseMouseCapture();
            var l = dragLayout;
            var p = dragPos;
            bool wasMoved = moved;
            dragLayout = null; dragPos = null; moved = false; guideV = guideH = false;
            if (wasMoved && p.HasValue && (p.Value.X != l.Int("x") || p.Value.Y != l.Int("y")))
                project.Edit(x => LeftIcon.MoveTo(x, l, (int)p.Value.X, (int)p.Value.Y));
            else
            {
                Redraw();
                if (!wasMoved && tapOnSelected) OpenInner(mouseStart, l);
            }
        }

        /// <summary>Три шари для перетягування: під вибраним, сам шар і над ним (далі лише зсувається картинка шару)</summary>
        void MakeCache(XNode l)
        {
            var all = project.Layouts(theme);
            int i = all.IndexOf(l);
            if (i < 0) return;
            // число й іконка ліворуч — одне ціле: рухається лише готова картинка, варіанти іконки не перемальовуються
            var group = new HashSet<int>(new[] { l }.Concat(LeftIcon.IconLayouts(project, l)).Select(g => all.IndexOf(g)).Where(k => k >= 0));
            double s = zoom * Dpi;
            renderer.Overrides.Clear();
            ImgBelow.Source = renderer.Render(theme, s, j => j < i && !group.Contains(j)).Image;
            ImgLayer.Source = renderer.Render(theme, s, j => group.Contains(j), false).Image;
            ImgAbove.Source = renderer.Render(theme, s, j => j > i && !group.Contains(j), false).Image;
        }

        void Nudge(int dx, int dy)
        {
            if (selected == null || locked) return;
            if (InnerOpen) { MoveInner(dx, dy); return; }
            var l = selected;
            int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : Math.Max(1, grid);
            project.Edit(p => LeftIcon.Move(p, l, dx * step, dy * step));
        }

        /// <summary>Клавіші редактора (викликає вікно, коли фокус не в полі введення)</summary>
        public bool HandleKey(KeyEventArgs e)
        {
            // у режимі XML клавіші належать текстовому редактору
            if (project == null || XmlShown) return false;
            bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control), shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            switch (e.Key)
            {
                case Key.Z when ctrl && shift: project.Redo(); return true;
                case Key.Z when ctrl: project.Undo(); return true;
                case Key.Y when ctrl: project.Redo(); return true;
                case Key.D when ctrl: DuplicateSelected(); return true;
                case Key.S when ctrl: Export_Click(null, null); return true;
                case Key.OemCloseBrackets when ctrl: MoveSelected(1); return true;
                case Key.OemOpenBrackets when ctrl: MoveSelected(-1); return true;
                case Key.Delete: if (selected == null) return false; DeleteSelected(); return true;
                case Key.Escape: Select(null); return true;
                case Key.Left: Nudge(-1, 0); return selected != null;
                case Key.Right: Nudge(1, 0); return selected != null;
                case Key.Up: Nudge(0, -1); return selected != null;
                case Key.Down: Nudge(0, 1); return selected != null;
            }
            return false;
        }

        // MARK: Кольорові варіанти на полотні

        /// <summary>Бокові колонки (шари 284, властивості 370) звужуються до 200 і 260, щоб полотну лишалося ≥ 320 px —
        /// інакше нижня смуга (кольори, прив'язка, масштаб, замок) у вузькому вікні обрізалася</summary>
        void VisualView_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            const double layers = 284, inspector = 370, minLayers = 200, minInspector = 260, canvas = 320, gaps = 28;
            double free = e.NewSize.Width - gaps - canvas;
            double k = free >= layers + inspector ? 1 : Math.Max(0, (free - minLayers - minInspector) / (layers + inspector - minLayers - minInspector));
            LayersCol.Width = new GridLength(minLayers + (layers - minLayers) * k);
            InspectorCol.Width = new GridLength(minInspector + (inspector - minInspector) * k);
        }

        void RefreshSwatches()
        {
            Swatches.Children.Clear();
            var all = ColorVariants.Colors(project);
            if (all.Count < 2) return;
            var cols = ColorVariants.Colors(project, project.StyleOf(theme));
            Swatches.Children.Add(new TextBlock { Text = S.Get("colorShown"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            for (int i = 0; i < cols.Count; i++)
            {
                int idx = all.IndexOf(cols[i]);
                var b = new Border
                {
                    Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = Imaging.Brush(cols[i]), Margin = new Thickness(0, 2, 6, 2),
                    BorderThickness = new Thickness(2), BorderBrush = idx == variant ? (Brush)FindResource("Accent") : (Brush)FindResource("CardBorder"),
                    Cursor = Cursors.Hand, ToolTip = i == 0 ? S.Get("baseColor") : cols[i],
                };
                b.MouseLeftButtonUp += (s, e) => { variant = idx; RefreshSwatches(); Redraw(); };
                Swatches.Children.Add(b);
            }
        }

        // MARK: Додавання елементів

        /// <summary>Галерея «Додати елемент»: що додати, потім (для чисел і шкал) — що показувати</summary>
        void Add_Click(object sender, RoutedEventArgs e) => AddFromGallery(false);

        void AddFromGallery(bool plainOnly)
        {
            if (project == null) return;
            var c = AddGallery.Pick(Owner, plainOnly);
            if (c == null) return;
            Center(out var cx, out var cy);
            switch (c.Kind)
            {
                case "digits": AddWithSource(ElementKind.Digits, c.Source); break;
                case "values": AddWithSource(ElementKind.Values, c.Source); break;
                case "pointer": AddWithSource(ElementKind.Pointer, c.Source); break;
                case "arc": AddWithSource(ElementKind.Arc, c.Source); break;
                case "line": AddWithSource(ElementKind.Line, c.Source); break;
                case "clock": AddAndSelect(p => ElementFactory.AddAnalogClock(p, theme, cx, cy)); break;
                case "label": AddLabel(); break;
                case "image": AddImage(); break;
                case "animation": AddAnimation(); break;
                case "background": AddBackground(); break;
                case "widget": AddAndSelect(p => WidgetSlots.AddWidget(p, theme, cx, cy, S.Get("widgetDefault"))); break;
                case "slot": AddAndSelect(p => WidgetSlots.AddSlot(p, theme, cx, cy, S.Get("widgetDefault"))); break;
                case "cond":
                {
                    var r = CondPickWindow.Ask(Owner);
                    if (r?.Custom != null) AddAndSelect(p => CustomRule.Add(p, r.Custom, theme, cx, cy));
                    else if (r != null) AddAndSelect(p => ConditionalElement.Add(p, r.Preset, theme, cx, cy, r.Values));
                    break;
                }
            }
        }

        /// <summary>Стани редактора для знімків екрана в CI</summary>
        public Window DemoMode(string mode)
        {
            int w = project.Meta.Device.Width;
            project.Edit(p =>
            {
                ElementFactory.AddArc(p, "healthStepProgress", new Generator(GenKind.Arc) { Color = "#30B455", BgColor = "#3A3A3C", Radius = 70, Width = 12, Start = 225, Range = 270 }, theme, w / 2, 400);
                ElementFactory.AddLine(p, "systemStatusBattery", new Generator(GenKind.Line) { Color = "#0A6CF0", BgColor = "#3A3A3C", Width = 8, Length = 120, Angle = -45 }, theme, w / 2, 400);
            });
            var ls = project.Layouts(theme);
            XNode Find(ElementKind k) => ls.LastOrDefault(l => Elements.Of(project.ElementOf(l), project) == k);
            switch (mode)
            {
                case "arc": Select(Find(ElementKind.Arc)); break;
                case "line": Select(Find(ElementKind.Line)); break;
                case "digits":
                {
                    var d = Find(ElementKind.Digits);
                    var res = d != null ? project.ElementOf(d) : null;
                    var g = project.Meta.Gen(res?.Str("name"));
                    if (g != null) { var c = g.Copy(); c.Color = "#FFD60A"; c.Color2 = "#FF375F"; c.Outline = 2; c.OutlineColor = "#000000"; c.ShadowY = 3; project.Edit(p => ElementFactory.Regenerate(p, res.Str("name"), c)); }
                    Select(d);
                    break;
                }
                case "scroll": RunScrollProbe(Environment.GetEnvironmentVariable("BF_SCROLL_OUT") ?? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "scroll-probe.txt")); break;
                case "images": ShowImagesTab(true); break;
                case "xml": Dispatcher.BeginInvoke(new Action(() => SetXmlMode(true)), System.Windows.Threading.DispatcherPriority.Loaded); break;
                case "gallery": return AddGallery.Demo(Owner, 1);
                case "gallery2": return AddGallery.Demo(Owner, 2);
            }
            return null;
        }

        void Center(out int cx, out int cy) { cx = project.Meta.Device.Width / 2; cy = project.Meta.Device.Height / 2; }

        void AddAndSelect(Action<FaceProject> add)
        {
            project.Edit(add);
            var top = project.Layouts(theme).LastOrDefault(l => !AodDim.Is(project, l, theme));
            if (top != null) Select(top);
        }

        void AddWithSource(ElementKind k, string src)
        {
            if (src == null) return;
            Center(out var cx, out var cy);
            switch (k)
            {
                case ElementKind.Digits:
                {
                    // шрифт / свої картинки / набір, що вже є в циферблаті
                    var sets = ImageSets.ForDigits(project);
                    int how = AskHow(sets.Count > 0, sets.FirstOrDefault());
                    if (how < 0) break;
                    if (how == 0) { AddAndSelect(p => ElementFactory.AddDigits(p, src, new Generator(GenKind.Digits) { Color = "#FFFFFF", FontSize = 48, Weight = 700, Style = "rounded" }, theme, cx, cy)); break; }
                    if (how == 1)
                    {
                        var imgs = PickImages(true, double.MaxValue, MaxImageSide);
                        if (imgs.Count == 0) break;
                        if (imgs.Count < 10) { MessageBox.Show(Owner, S.Get("setNeed", 10, imgs.Count), "BandFace"); break; }
                        AddAndSelect(p => ElementFactory.AddDigitImages(p, src, imgs.Take(10).ToList(), theme, cx, cy));
                        break;
                    }
                    var arr = PickSet(sets);
                    var f0 = arr == null ? null : ElementFactory.FirstOf(project, arr);
                    if (f0 == null) break;
                    var an = arr.Str("name");
                    AddAndSelect(p => { ElementFactory.AddDigitImages(p, src, new List<RgbaImage> { f0 }, theme, cx, cy, an); ElementFactory.CopyGenFromSet(p, an); });
                    break;
                }
                case ElementKind.Pointer:
                    AddAndSelect(p => ElementFactory.AddPointer(p, src, new Generator(GenKind.Pointer) { Color = "#FFFFFF", Width = 6, Length = 80 }, theme, cx, cy));
                    break;
                case ElementKind.Arc:
                    AddAndSelect(p => ElementFactory.AddArc(p, src, new Generator(GenKind.Arc) { Color = "#30B455", BgColor = "#3A3A3C", Radius = 60, Width = 10 }, theme, cx, cy));
                    break;
                case ElementKind.Line:
                    AddAndSelect(p => ElementFactory.AddLine(p, src, new Generator(GenKind.Line) { Color = "#0A6CF0", BgColor = "#3A3A3C", Width = 8, Length = 140 }, theme, cx, cy));
                    break;
                case ElementKind.Values when src == WeatherIcons.Source:
                {
                    var picked = WeatherAddWindow.Show(Owner, AskWeatherIcon);
                    if (picked is (var on, var own)) AddAndSelect(p => WeatherIcons.Add(p, on, own, theme, cx, cy));
                    break;
                }
                case ElementKind.Values:
                {
                    // картинки — свої файли або намальовані шрифтом (дні тижня, місяці, AM/PM, числа)
                    var l = src.ToLowerInvariant();
                    int n = l.Contains("week") ? 7 : l.Contains("month") ? 12 : l.Contains("ampm") ? 2 : 5;
                    var sets = ImageSets.ForValues(project, n);
                    int how = AskHow(sets.Count > 0, sets.FirstOrDefault());
                    if (how < 0) break;
                    if (how == 1)
                    {
                        var imgs = PickImages(true, double.MaxValue, MaxImageSide);
                        if (imgs.Count > 0) AddAndSelect(p => ElementFactory.AddValues(p, src, imgs, theme, cx, cy));
                        break;
                    }
                    if (how == 2)
                    {
                        var arr = PickSet(sets);
                        var f0 = arr == null ? null : ElementFactory.FirstOf(project, arr);
                        if (f0 == null) break;
                        var an = arr.Str("name");
                        AddAndSelect(p => { ElementFactory.AddValues(p, src, new List<RgbaImage> { f0 }, theme, cx, cy, an); ElementFactory.CopyGenFromSet(p, an); });
                        break;
                    }
                    var blank = Enumerable.Range(0, n).Select(_ => new RgbaImage(40, 40, new byte[40 * 40 * 4])).ToList();
                    AddAndSelect(p => ElementFactory.AddValues(p, src, blank, theme, cx, cy));
                    var res = selected != null ? project.ElementOf(selected) : null;
                    // одразу — вікно «Намалювати шрифтом»; скасували — порожній елемент прибираємо
                    if (res != null && !FontArtWindow.Show(Owner, project, res)) { project.Undo(); Select(null); }
                    break;
                }
            }
        }

        /// <summary>Звідки картинки нового елемента: 0 — шрифт, 1 — свої файли, 2 — набір із цього циферблата; -1 — скасовано</summary>
        int AskHow(bool hasSets, XNode firstSet)
        {
            var items = new List<ChoiceBox.Item>
            {
                new ChoiceBox.Item { Title = S.Get("addHowFont"), Sub = S.Get("addHowFontSub") },
                new ChoiceBox.Item { Title = S.Get("addHowFiles"), Sub = S.Get("addHowFilesSub") },
                new ChoiceBox.Item { Title = S.Get("addHowSet"), Sub = S.Get("addHowSetSub"), Enabled = hasSets, Preview = firstSet != null ? SetPreview(firstSet, 4, 28) : null },
            };
            return ChoiceBox.Ask(Owner, S.Get("addHowTitle"), items);
        }

        /// <summary>Один набір — він і є; кілька — вибір мініатюрами</summary>
        XNode PickSet(List<XNode> sets)
        {
            if (sets.Count == 0) return null;
            if (sets.Count == 1) return sets[0];
            var items = sets.Select(a => new ChoiceBox.Item { Title = SetUsers(a, null), Sub = S.Get("setUses", ImageSets.Uses(project, a)), Preview = SetPreview(a, 5, 28) }).ToList();
            int i = ChoiceBox.Ask(Owner, S.Get("addHowSet"), items);
            return i < 0 ? null : sets[i];
        }

        public const string ImageFilter = "*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.ico";

        /// <summary>Вибір картинок (кілька — за назвою файла, як кадри); null у списку немає</summary>
        /// <summary>Найбільша сторона картинки, яку можна додати без стискання</summary>
        public const int MaxImageSide = 2000;

        /// <summary>Інші циферблати редактора (для «З іншого циферблата»); задає CreatorView</summary>
        public Func<FaceProject, IEnumerable<FaceProject>> OtherFaces;

        /// <summary>Значок погоди: своя картинка; для вже заміненого — ще й «Повернути типовий значок» (Image = null)</summary>
        (bool Changed, RgbaImage Image) AskWeatherIcon(int code, bool own)
        {
            // власник — активне вікно: при додаванні це «Стани погоди», а не головне
            var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Owner;
            if (own)
            {
                var c = ChoiceBox.Ask(owner, S.Get("wxAsk", WeatherIcons.Name(code), code), new List<ChoiceBox.Item>
                {
                    new ChoiceBox.Item { Title = S.Get("wxPick") },
                    new ChoiceBox.Item { Title = S.Get("wxRevert") },
                });
                if (c < 0) return (false, null);
                if (c == 1) return (true, null);
            }
            var imgs = PickImages(false, double.MaxValue, MaxImageSide, owner: owner);
            return imgs.Count == 0 ? (false, null) : (true, imgs[0]);
        }

        public List<RgbaImage> PickImages(bool many, double maxSide, int reject = 0, Window owner = null)
        {
            var top = owner ?? Owner;
            // джерело: Файли або інший циферблат редактора (якщо він є)
            var others = OtherFaces?.Invoke(project)?.ToList();
            if (others != null && others.Count > 0)
            {
                var c = ChoiceBox.Ask(top, S.Get("srcTitle"), new List<ChoiceBox.Item>
                {
                    new ChoiceBox.Item { Title = S.Get("srcFiles") },
                    new ChoiceBox.Item { Title = S.Get("srcFace"), Sub = S.Get("srcFaceSub") },
                });
                if (c < 0) return new List<RgbaImage>();
                if (c == 1)
                {
                    var got = FaceImagePicker.Pick(top, others, reject);
                    return many || got.Count <= 1 ? got : got.Take(1).ToList();
                }
            }
            var dlg = new OpenFileDialog { Multiselect = many, Filter = S.Get("images") + "|" + ImageFilter };
            var o = new List<RgbaImage>();
            if (dlg.ShowDialog(top) != true) return o;
            foreach (var f in dlg.FileNames.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase))
            {
                try
                {
                    var img = Imaging.Load(f, maxSide);
                    if (reject > 0 && Math.Max(img.W, img.H) > reject)
                    {
                        MessageBox.Show(top, S.Get("imageTooBig", System.IO.Path.GetFileName(f), img.W, img.H, reject), "BandFace");
                        continue;
                    }
                    o.Add(img);
                }
                catch (Exception ex) { MessageBox.Show(top, S.Get("imageFail", System.IO.Path.GetFileName(f), ex.Message), "BandFace"); }
            }
            return o;
        }

        /// <summary>Напис картинкою: одразу по центру, рядок і шрифт — у властивостях
        /// (текст, який малює сам браслет, не підтримується — на Smart Band 10 не перевірений)</summary>
        void AddLabel()
        {
            Center(out var cx, out var cy);
            var g = new Generator(GenKind.Label) { Color = "#FFFFFF", FontSize = 28, Weight = 600, Style = "rounded", Text = S.Get("labelDefault") };
            AddAndSelect(p => ElementFactory.AddLabel(p, g, theme, cx, cy));
        }

        void AddImage()
        {
            // не стискати до розміру полотна: частина картинок має виходити за нього (шестерня тощо);
            // більше за MaxImageSide — не додаємо (без стискання)
            var imgs = PickImages(false, double.MaxValue, MaxImageSide);
            if (imgs.Count == 0) return;
            Center(out var cx, out var cy);
            AddAndSelect(p => ElementFactory.AddImage(p, imgs[0], theme, cx, cy));
        }

        void AddAnimation()
        {
            var imgs = PickImages(true, double.MaxValue, MaxImageSide);
            if (imgs.Count == 0) return;
            // кадри одного розміру: як перший (без стискання)
            var f0 = imgs[0];
            var frames = imgs.Select(i => Imaging.Contain(i, f0.W, f0.H)).ToList();
            Center(out var cx, out var cy);
            AddAndSelect(p => ElementFactory.AddAnimation(p, frames, 100, theme, cx, cy));
        }

        void AddBackground()
        {
            // фон і так масштабується під екран (Cover), тому великі фото дозволені: лише зменшуються при читанні
            var imgs = PickImages(false, 2000);
            if (imgs.Count == 0) return;
            project.Edit(p => ElementFactory.AddBackground(p, imgs[0], theme));
        }

        // MARK: Верхня панель

        void Back_Click(object sender, RoutedEventArgs e) => BackRequested?.Invoke();
        void Undo_Click(object sender, RoutedEventArgs e) => project?.Undo();
        void Redo_Click(object sender, RoutedEventArgs e) => project?.Redo();
        void Name_Click(object sender, MouseButtonEventArgs e) { Select(null); focusName = true; BuildInspector(); }

        void Preview_Click(object sender, RoutedEventArgs e)
        {
            if (project == null) return;
            new PreviewWindow(project, theme, variant) { Owner = Owner }.Show();
        }

        void Export_Click(object sender, RoutedEventArgs e)
        {
            if (project != null) Actions.ExportBin(Owner, project);
        }

        async void Install_Click(object sender, RoutedEventArgs e)
        {
            var p = project;
            if (p == null) return;
            // під час встановлення кнопка лише знову показує віконце з прогресом
            if (installing) { installPopup?.Open(); return; }
            var bin = await Actions.BuildAsync(Owner, p);
            if (bin != null) InstallRequested?.Invoke(bin, p.DisplayName);
        }
    }

    static class LetExt
    {
        public static void Let<T>(this T v, Action<T> f) where T : class { if (v != null) f(v); }
    }
}
