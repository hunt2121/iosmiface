// SPDX-License-Identifier: LicenseRef-BandFace
// Вкладка «Зображення»: усі картинки проєкту з мініатюрами; заміна по одній (кнопкою або перетягнувши PNG на рядок),
// «Показати в теці», «Зберегти як PNG…». Ті самі дії — в інспекторі вибраного елемента.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BandFace.Faces;
using Microsoft.Win32;

namespace BandFace.Creator
{
    public partial class EditorView
    {
        sealed class ImageRef { public string Src; public XNode Owner; public XNode Node; }

        /// <summary>У вкладці «Зображення» показати всі картинки, навіть коли вибрано шар</summary>
        bool imagesShowAll;

        /// <summary>Усі картинки, на які посилаються ресурси (для масиву кадрів — кожен кадр окремо)</summary>
        List<ImageRef> AllImages()
        {
            var o = new List<ImageRef>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Walk(XNode owner, XNode n)
            {
                var src = n.Str("src");
                if (src != null && project.File(src) != null && seen.Add(MemoryStorage.Normalize(src))) o.Add(new ImageRef { Src = src, Owner = owner, Node = n });
                foreach (var c in n.Elements) Walk(owner, c);
            }
            foreach (var r in project.Resources.Elements) Walk(r, r);
            foreach (var dim in AodDim.All(project))
            {
                var dimSrc = project.ElementOf(dim)?.Str("src");
                if (dimSrc != null) { var k = MemoryStorage.Normalize(dimSrc); o.RemoveAll(i => MemoryStorage.Normalize(i.Src) == k); }
            }
            return o;
        }

        /// <summary>Картинки ресурсу вибраного елемента (разом із фоном дуги/лінії, кадрами цифр тощо)</summary>
        List<ImageRef> ImagesOf(XNode res)
        {
            var names = new HashSet<string>();
            void Refs(XNode n)
            {
                foreach (var a in n.Attrs) { var v = n.Str(a.Key); if (v != null && v.StartsWith("@")) names.Add(v.Substring(1)); }
                foreach (var c in n.Elements) Refs(c);
            }
            if (res != null) { names.Add(res.Str("name") ?? ""); Refs(res); }
            return AllImages().Where(i => names.Contains(i.Owner.Str("name") ?? "")).ToList();
        }

        void LayersTab_Click(object sender, RoutedEventArgs e) => ShowImagesTab(false);
        void ImagesTab_Click(object sender, RoutedEventArgs e) => ShowImagesTab(true);

        void ShowImagesTab(bool images)
        {
            LayersTab.IsChecked = !images; ImagesTab.IsChecked = images;
            var v = images ? Visibility.Collapsed : Visibility.Visible;
            LayersList.Visibility = FaceRow.Visibility = FaceRowLine.Visibility = LayerButtons.Visibility = v;
            ImagesPane.Visibility = images ? Visibility.Visible : Visibility.Collapsed;
            if (images) RefreshImages();
        }

        void RefreshImages()
        {
            if (project == null) return;
            syncingList = true;
            ImagesList.Items.Clear();
            // вибрано шар — лише його картинки (з кнопкою «Показати всі»); нічого не вибрано — усі картинки циферблата
            var res = selected != null && !imagesShowAll ? project.ElementOf(selected) : null;
            var list = res != null ? ImagesOf(res) : AllImages();
            if (selected != null)
            {
                var head = new Grid { Margin = new Thickness(4, 2, 4, 6) };
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var title = imagesShowAll ? S.Get("imagesAll") : S.Get("imagesOfLayer", Elements.Title(Elements.Of(project.ElementOf(selected), project)));
                head.Children.Add(new TextBlock { Text = title, FontSize = 12, Foreground = (Brush)FindResource("Sub"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                var toggle = new Button { Content = S.Get(imagesShowAll ? "imagesOnlyLayer" : "imagesShowAll"), Style = (Style)FindResource("Btn"), Height = 26, Padding = new Thickness(10, 0, 10, 0), FontSize = 12 };
                toggle.Click += (s, e) => { imagesShowAll = !imagesShowAll; RefreshImages(); };
                Grid.SetColumn(toggle, 1); head.Children.Add(toggle);
                ImagesList.Items.Add(new ListBoxItem { Content = head, IsEnabled = true, Focusable = false, IsHitTestVisible = true, Background = Brushes.Transparent });
            }
            foreach (var im in list)
            {
                var data = project.File(im.Src);
                var bmp = project.Images.Get(MemoryStorage.Normalize(im.Src), () => Imaging.Decode(data)?.ToBitmap());
                var row = new Grid { Background = Brushes.Transparent };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                // мініатюра на «шаховому» фоні — видно прозорість
                var thumb = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(4), Background = Checker(), ClipToBounds = true,
                    Child = new Image { Source = bmp, Stretch = Stretch.Uniform, Margin = new Thickness(2) } };
                RenderOptions.SetBitmapScalingMode(thumb.Child, BitmapScalingMode.HighQuality);
                row.Children.Add(thumb);
                var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
                sp.Children.Add(new TextBlock { Text = im.Src, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = im.Src });
                sp.Children.Add(new TextBlock
                {
                    Text = (bmp != null ? bmp.PixelWidth + "×" + bmp.PixelHeight + " · " : "") + Math.Max(1, (data.Length + 512) / 1024) + " KB · " + (im.Owner.Str("name") ?? im.Owner.Tag),
                    FontSize = 11, Foreground = (Brush)FindResource("Sub"), TextTrimming = TextTrimming.CharacterEllipsis,
                });
                Grid.SetColumn(sp, 1);
                row.Children.Add(sp);
                var more = Ui.Icon("", S.Get("more"), () => { });
                more.Click += (s, e) => ImageMenu(im, (Button)s).IsOpen = true;
                Grid.SetColumn(more, 2);
                row.Children.Add(more);
                var item = new ListBoxItem { Content = row, Tag = im, AllowDrop = true, ToolTip = S.Get("imageRowTip") };
                item.ContextMenu = ImageMenu(im, item);
                item.MouseDoubleClick += (s, e) => ReplaceImageFile(im);
                item.DragEnter += ImageDragOver; item.DragOver += ImageDragOver;
                item.Drop += (s, e) =>
                {
                    var f = DroppedImage(e);
                    if (f != null) { ReplaceImageFile(im, f); e.Handled = true; }
                };
                ImagesList.Items.Add(item);
            }
            if (ImagesList.Items.Count == 0)
                ImagesList.Items.Add(new ListBoxItem { Content = Ui.Note(S.Get("noImages")), IsEnabled = false });
            syncingList = false;
        }

        static Brush checker;
        static Brush Checker()
        {
            if (checker != null) return checker;
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x5A, 0x5A, 0x5A)), null, new RectangleGeometry(new Rect(0, 0, 12, 12))));
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x46, 0x46, 0x46)), null, new GeometryGroup { Children = { new RectangleGeometry(new Rect(0, 0, 6, 6)), new RectangleGeometry(new Rect(6, 6, 6, 6)) } }));
            var b = new DrawingBrush(g) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 12, 12), ViewportUnits = BrushMappingMode.Absolute };
            b.Freeze();
            return checker = b;
        }

        ContextMenu ImageMenu(ImageRef im, FrameworkElement target)
        {
            var menu = new ContextMenu();
            Ui.MenuBelow(menu, target);
            Ui.MenuAdd(menu, S.Get("replaceImage") + "…", "\uE8AB", () => ReplaceImageFile(im));
            Ui.MenuAdd(menu, S.Get("showInFolderShort"), "\uE838", () => ShowImageInFolder(im.Src));
            Ui.MenuAdd(menu, S.Get("savePng"), "\uE74E", () => SaveImagePng(im.Src));
            return menu;
        }

        /// <summary>Клік по картинці — вибрати шар, що її показує</summary>
        void Images_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (syncingList || !((ImagesList.SelectedItem as ListBoxItem)?.Tag is ImageRef im)) return;
            var l = project.Layouts(theme).LastOrDefault(x => ImagesOf(project.ElementOf(x)).Any(i => i.Src == im.Src));
            if (l != null && l != selected) Select(l);
        }

        static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };

        static string DroppedImage(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return null;
            var f = (e.Data.GetData(DataFormats.FileDrop) as string[])?.FirstOrDefault();
            return f != null && ImageExt.Contains(Path.GetExtension(f).ToLowerInvariant()) ? f : null;
        }

        void ImageDragOver(object sender, DragEventArgs e)
        {
            e.Effects = DroppedImage(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        /// <summary>Замінити одну картинку; інший розмір — запитати, чи підігнати під старий</summary>
        void ReplaceImageFile(ImageRef im, string path = null)
        {
            if (path == null)
            {
                var dlg = new OpenFileDialog { Filter = S.Get("images") + "|" + ImageFilter };
                if (dlg.ShowDialog(Owner) != true) return;
                path = dlg.FileName;
            }
            RgbaImage img;
            try { img = Imaging.Load(path, double.MaxValue); }
            catch (Exception ex) { MessageBox.Show(Owner, S.Get("imageFail", Path.GetFileName(path), ex.Message), "BandFace"); return; }
            if (Math.Max(img.W, img.H) > MaxImageSide)
            {
                MessageBox.Show(Owner, S.Get("imageTooBig", Path.GetFileName(path), img.W, img.H, MaxImageSide), "BandFace");
                return;
            }
            var old = Imaging.Decode(project.File(im.Src));
            if (old != null && (old.W != img.W || old.H != img.H))
            {
                var r = MessageBox.Show(Owner, S.Get("imageSizeAsk", img.W, img.H, old.W, old.H), "BandFace", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                if (r == MessageBoxResult.Cancel) return;
                if (r == MessageBoxResult.Yes) img = Imaging.Contain(img, old.W, old.H);
            }
            var owner = im.Owner;
            var src = im.Src;
            project.Edit(p =>
            {
                p.SetFile(src, img.Png());
                // своя картинка — параметри малювання цього ресурсу більше не діють
                p.Meta.Generators.Remove(owner.Str("name") ?? "");
                ColorVariants.Refresh(p, owner);
            });
        }

        string DiskPath(string src) => Path.Combine(project.Folder, "files", MemoryStorage.Normalize(src).Replace('/', Path.DirectorySeparatorChar));

        void ShowImageInFolder(string src)
        {
            var f = DiskPath(src);
            try { Process.Start("explorer.exe", File.Exists(f) ? "/select,\"" + f + "\"" : "\"" + project.Folder + "\""); } catch (Exception) { }
        }

        void SaveImagePng(string src)
        {
            var img = Imaging.Decode(project.File(src));
            if (img == null) return;
            var dlg = new SaveFileDialog { Filter = "PNG|*.png", FileName = Path.GetFileNameWithoutExtension(src) + ".png" };
            if (dlg.ShowDialog(Owner) != true) return;
            try
            {
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(img.ToBitmap()));
                using (var fs = File.Create(dlg.FileName)) enc.Save(fs);
            }
            catch (Exception ex) { MessageBox.Show(Owner, ex.Message, "BandFace"); }
        }

        /// <summary>Мініатюри перших картинок набору (для списку наборів)</summary>
        FrameworkElement SetPreview(XNode arr, int max = 5, double h = 24)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var im in arr.All("Image").Take(max))
            {
                var src = im.Str("src");
                var data = project.File(src);
                if (data == null) continue;
                var bmp = project.Images.Get(MemoryStorage.Normalize(src), () => Imaging.Decode(data)?.ToBitmap());
                var img = new Image { Source = bmp, Height = h, MaxWidth = h * 1.6, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 2, 0) };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                row.Children.Add(img);
            }
            return Ui.OnChecker(row, 90);
        }

        /// <summary>Хто ще показує набір (крім цього шару): «Години, Хвилини (AOD)»</summary>
        string SetUsers(XNode arr, XNode except)
        {
            var names = new List<string>();
            foreach (var u in ImageSets.UsersFast(project, arr))
                foreach (var tl in ImageSets.LayoutsFast(project, u).Where(x => x.Item2 != except))
                    {
                        int t = tl.Item1;
                        var src = u.Str("source");
                        var n = src != null ? SampleData.Title(src) : Elements.Title(Elements.Of(u, project));
                        names.Add(n + (project.IsAod(t) ? " (AOD" + (project.StyleThemes().Count > 1 ? " " + project.StyleNumber(t) : "") + ")" : ""));
                    }
            return string.Join(", ", names.Distinct());
        }

        /// <summary>Набір картинок елемента: вибір іншого набору цього циферблата, «Окремі картинки», «Замінити всі…»</summary>
        void BuildSetRow(XNode res)
        {
            var arr = ImageSets.SetOf(project, res);
            var layout = InnerOpen ? null : selected;
            if (arr == null && (layout == null || ImageSets.LayoutsFast(project, res).Count < 2)) return;
            if (arr != null)
            {
                var sets = ImageSets.All(project).Where(a => ImageSets.Fits(project, res, a)).ToList();
                if (!sets.Contains(arr)) sets.Insert(0, arr);
                if (sets.Count > 1)
                {
                    var combo = new ComboBox { MaxDropDownHeight = 420, Margin = new Thickness(0, 0, 0, 8) };
                    foreach (var a in sets)
                    {
                        var row = new StackPanel { Orientation = Orientation.Horizontal };
                        row.Children.Add(SetPreview(a));
                        int uses = ImageSets.Uses(project, a);
                        row.Children.Add(new TextBlock { Text = "  " + S.Get("setUses", uses), VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("Sub"), FontSize = 12 });
                        combo.Items.Add(new ComboBoxItem { Content = row, Tag = a });
                    }
                    combo.SelectedIndex = sets.IndexOf(arr);
                    combo.SelectionChanged += (s, e) =>
                    {
                        if ((combo.SelectedItem as ComboBoxItem)?.Tag is XNode a && a != arr) project.Edit(p => ImageSets.Use(p, res, a));
                    };
                    Add(Ui.Row(S.Get("imageSet"), combo, 210));
                }
            }
            var others = arr != null ? SetUsers(arr, layout) : "";
            bool both = layout != null && ImageSets.LayoutsFast(project, res).Count > 1;
            if (others.Length > 0) Add(Ui.Note(S.Get("setShared", others)));
            else if (both) Add(Ui.Note(S.Get("setSharedScreens")));
            bool shared = ImageSets.IsShared(project, res);
            var acts = new System.Windows.Controls.Primitives.UniformGrid { Columns = shared && arr != null ? 2 : 1, Margin = new Thickness(0, 0, 0, 10) };
            if (shared && layout != null)
            {
                var own = new Button { Content = S.Get("setDetach"), Style = (Style)FindResource("Btn"), Margin = new Thickness(0, 0, arr != null ? 4 : 0, 0), ToolTip = S.Get("setDetachTip") };
                own.Click += (s, e) => project.Edit(p => ImageSets.Detach(p, layout));
                acts.Children.Add(own);
            }
            if (arr != null)
            {
                var all = new Button { Content = S.Get("setReplaceAll"), Style = (Style)FindResource("Btn"), Margin = new Thickness(shared ? 4 : 0, 0, 0, 0) };
                all.Click += (s, e) => ReplaceAllImages(res, arr);
                acts.Children.Add(all);
            }
            if (acts.Children.Count > 0) Add(acts);
        }

        /// <summary>Нові файли на весь набір: для числа — 10 цифр, для інших — стільки ж, скільки картинок зараз</summary>
        void ReplaceAllImages(XNode res, XNode arr)
        {
            var imgs = PickImages(true, double.MaxValue, MaxImageSide);
            if (imgs.Count == 0) return;
            int need = res.Tag == "DataItemImageNumber" ? 10 : ImageSets.Count(arr);
            if (res.Tag == "DataItemImageValues" && imgs.Count != need)
            {
                // інша кількість значків — новий набір лише для цього елемента
                project.Edit(p => ElementFactory.ReplaceValueImages(p, res, imgs));
                return;
            }
            if (imgs.Count < need) { MessageBox.Show(Owner, S.Get("setNeed", need, imgs.Count), "BandFace"); return; }
            // число: 10 цифр, далі 11-й кадр — мінус, 12-й — крапка
            if (res.Tag == "DataItemImageNumber" && imgs.Count > 12) imgs = imgs.Take(12).ToList();
            project.Edit(p => ImageSets.ReplaceAll(p, arr, imgs));
        }

        /// <summary>Клітинки числа: порожні місця під мінус, крапку, одиницю виміру й іконку ліворуч</summary>
        void BuildDigitExtraCells(XNode res)
        {
            if (res.Tag != "DataItemImageNumber") return;
            var name = res.Str("name") ?? "";
            bool hasGen = project.Meta.Generators.ContainsKey(name);
            var ex = project.Meta.Extras.TryGetValue(name, out var e0) ? e0 : new DigitExtras();
            // мінус і крапка (кадри 10 і 11) — фіксовані клітинки: завжди показані, з картинкою, якщо вона є
            RgbaImage Sign(int i)
            {
                var fr = project.ResourceRef(res.Str("ref"))?.All("Image");
                if (fr == null || fr.Count <= i) return null;
                var im = LeftIcon.DecodeImage(project, fr[i].Str("src"));
                return im == null || im.Px.All(b => b == 0) ? null : im;
            }
            // клітинки одиниці й іконки є завжди; перемикачі лише вмикають і вимикають показ
            bool showUnitCell = !hasGen;
            var unitRef = res.Str("unitIcon") ?? (ex.UnitRes.Length > 0 ? "@" + ex.UnitRes : null);
            RgbaImage unitImg = null;
            if (unitRef != null && unitRef.Length > 1) { var ur = project.Resource(unitRef.Substring(1)); if (ur != null) unitImg = LeftIcon.DecodeImage(project, ur.Str("src")); }
            // сітка з 10 рівних колонок: цифри по 2 колонки (5 в ряду), мінус і крапка по 2, одиниця й іконка по 3; висота однакова
            var wrap = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            for (int ci = 0; ci < 10; ci++) wrap.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int slotCol = 0;
            void Slot(string title, RgbaImage img, string mark, Action<FaceProject, RgbaImage> apply, Action<FaceProject> remove, int span = 2)
            {
                var bmp = img?.ToBitmap();
                var cell = new Border
                {
                    Height = 56, CornerRadius = new CornerRadius(6), Cursor = Cursors.Hand, BorderThickness = new Thickness(1),
                    BorderBrush = (Brush)FindResource("Sub"), Background = Checker(),
                };
                // заповнена клітинка: картинка 50% висоти по центру, без підпису; порожня: знак над підписом усередині
                var inner = new Grid();
                if (img != null)
                    inner.Children.Add(new Image { Source = bmp, Stretch = Stretch.Uniform, Height = 28, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                else
                {
                    inner.Children.Add(new TextBlock { Text = mark, FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Accent"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) });
                    inner.Children.Add(new TextBlock { Text = title, FontSize = 9, Foreground = (Brush)FindResource("Sub"), TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(2, 0, 2, 3), TextTrimming = TextTrimming.CharacterEllipsis });
                }
                cell.Child = inner;
                var item = new StackPanel { Margin = new Thickness(0, 0, 6, 6) };
                Grid.SetColumn(item, slotCol); Grid.SetColumnSpan(item, span); slotCol += span;
                item.Children.Add(cell);
                cell.MouseLeftButtonUp += (s, e) =>
                {
                    var m = new ContextMenu();
                    var add = new MenuItem { Header = S.Get(img == null ? "slotAdd" : "slotReplace") };
                    add.Click += (s2, e2) =>
                    {
                        var imgs = PickImages(false, double.MaxValue, MaxImageSide);
                        if (imgs != null && imgs.Count > 0) { var one = imgs[0]; project.Edit(p => apply(p, one)); }
                    };
                    m.Items.Add(add);
                    if (img != null && remove != null)
                    {
                        var rem = new MenuItem { Header = S.Get("slotRemove") };
                        rem.Click += (s2, e2) => project.Edit(p => remove(p));
                        m.Items.Add(rem);
                    }
                    cell.ContextMenu = m; m.PlacementTarget = cell; m.IsOpen = true;
                };
                wrap.Children.Add(item);
            }
            if (!hasGen)
            {
                Slot(S.Get("slotMinus"), Sign(10), "\u2212", (p, i) => DigitSigns.Set(p, res, 10, i), p => DigitSigns.Remove(p, res, 10));
                Slot(S.Get("slotDot"), Sign(11), "\u00B7", (p, i) => DigitSigns.Set(p, res, 11, i), p => DigitSigns.Remove(p, res, 11));
            }
            if (showUnitCell) Slot(S.Get("slotUnit"), unitImg, "+", (p, i) => ElementFactory.SetUnitImage(p, res, i), p => ElementFactory.RemoveUnitImage(p, res), 3);
            Slot(S.Get("slotLeft"), LeftIcon.Image(project, res), "+", (p, i) => LeftIcon.SetImage(p, res, i), p => LeftIcon.RemoveIcon(p, res), 3);
            Add(wrap);
            if (!hasGen) Add(Ui.Note(S.Get("slotsLegend")));
        }

        /// <summary>Блок «Зображення» в інспекторі будь-якого елемента: усі його картинки мініатюрами
        /// (клік — замінити, перетягування PNG — замінити), «Відкрити теку», «Намалювати шрифтом…»</summary>
        void BuildImageActions(XNode res)
        {
            var list = ImagesOf(res);
            // одиниця виміру — у власній клітинці під цифрами, не в списку
            var unitRef0 = res.Tag == "DataItemImageNumber" ? res.Str("unitIcon") : null;
            if (unitRef0 != null && unitRef0.Length > 1) { var un = unitRef0.Substring(1); list = list.Where(i => i.Owner?.Str("name") != un).ToList(); }
            if (res.Tag == "DataItemImageNumber" && !project.Meta.Generators.ContainsKey(res.Str("name") ?? ""))
            {
                // кадри мінуса й крапки мають власні клітинки
                var frs = project.ResourceRef(res.Str("ref"))?.All("Image");
                if (frs != null && frs.Count > 10)
                {
                    var hide = new HashSet<string>(frs.Skip(10).Select(f => MemoryStorage.Normalize(f.Str("src") ?? "")));
                    list = list.Where(i => !hide.Contains(MemoryStorage.Normalize(i.Src))).ToList();
                }
            }
            var kind = Elements.Of(res, project);
            // шрифтом малюються лише текстові елементи: числа, написи, значки за значенням (дні тижня, місяці, AM/PM);
            // фон, картинки, стрілки, шкали, анімації — лише свої картинки
            bool canFont = ElementFactory.SlotCount(project, res) > 0 &&
                           (kind == ElementKind.Digits || kind == ElementKind.Label || kind == ElementKind.Values);
            if (list.Count == 0 && !canFont) return;
            Add(Ui.Header(S.Get("imagesTab") + (list.Count > 1 ? " · " + list.Count : "")));
            BuildSetRow(res);
            if (list.Count > 0)
            {
                bool isNum = res.Tag == "DataItemImageNumber";
                Panel wrap;
                if (isNum)
                {
                    // цифри двома рядами по 5; 10 рівних колонок, як у третьому ряду клітинок
                    var g = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                    for (int ci = 0; ci < 10; ci++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    wrap = g;
                }
                else wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
                int cellNo = 0;
                foreach (var im in list)
                {
                    var data = project.File(im.Src);
                    var bmp = project.Images.Get(MemoryStorage.Normalize(im.Src), () => Imaging.Decode(data)?.ToBitmap());
                    var cell = new Border
                    {
                        Width = isNum ? double.NaN : 52, Height = isNum ? 56 : 52, Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(6), Background = Checker(),
                        Cursor = Cursors.Hand, AllowDrop = true, ClipToBounds = true,
                        ToolTip = im.Src + (bmp != null ? "\n" + bmp.PixelWidth + "×" + bmp.PixelHeight : "") + "\n" + S.Get("imageRowTip"),
                        Child = new Image { Source = bmp, Stretch = Stretch.Uniform, Height = isNum ? 28 : 46, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                    };
                    RenderOptions.SetBitmapScalingMode(cell.Child, BitmapScalingMode.HighQuality);
                    var r = im;
                    cell.MouseLeftButtonUp += (s, e) => { var m = ImageMenu(r, cell); m.IsOpen = true; };
                    cell.DragEnter += ImageDragOver; cell.DragOver += ImageDragOver;
                    cell.Drop += (s, e) => { var f = DroppedImage(e); if (f != null) { ReplaceImageFile(r, f); e.Handled = true; } };
                    if (isNum)
                    {
                        var g = (Grid)wrap;
                        int row = cellNo / 5;
                        while (g.RowDefinitions.Count <= row) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        Grid.SetRow(cell, row); Grid.SetColumn(cell, cellNo % 5 * 2); Grid.SetColumnSpan(cell, 2);
                    }
                    cellNo++;
                    wrap.Children.Add(cell);
                }
                Add(wrap);
                Add(Ui.Note(S.Get("elementImagesHint")));
            }
            BuildDigitExtraCells(res);
            var acts = new System.Windows.Controls.Primitives.UniformGrid { Columns = canFont && list.Count > 0 ? 2 : 1, Margin = new Thickness(0, 0, 0, 10) };
            if (list.Count > 0)
            {
                var open = new Button { Content = S.Get("openImagesFolder"), Style = (Style)FindResource("Btn"), Margin = new Thickness(0, 0, canFont ? 4 : 0, 0) };
                open.Click += (s, e) => ShowImageInFolder(list[0].Src);
                acts.Children.Add(open);
            }
            if (canFont)
            {
                var font = new Button { Content = S.Get("fontArtButton"), Style = (Style)FindResource(list.Count == 0 ? "PrimaryBtn" : "Btn"), Margin = new Thickness(list.Count > 0 ? 4 : 0, 0, 0, 0) };
                font.Click += (s, e) => FontArtWindow.Show(Owner, project, res);
                acts.Children.Add(font);
            }
            Add(acts);
        }
    }
}
