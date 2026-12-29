// SPDX-License-Identifier: LicenseRef-BandFace
// Картинки з іншого циферблата редактора: циферблат → набір → картинки. Це копії, джерело не змінюється.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using BandFace.Faces;

namespace BandFace.Creator
{
    static class FaceImagePicker
    {
        /// <summary>Вибір циферблата, потім набору, потім картинок; порожній список — скасовано</summary>
        public static List<RgbaImage> Pick(Window owner, IList<FaceProject> faces, int reject)
        {
            var none = new List<RgbaImage>();
            if (faces == null || faces.Count == 0) return none;
            var fi = ChoiceBox.Ask(owner, S.Get("srcFacePick"), faces.Select(p =>
            {
                p.EnsureLoaded();
                var sets = ImageSets.All(p);
                return new ChoiceBox.Item { Title = p.DisplayName, Sub = S.Get("srcFaceInfo", sets.Count, sets.Sum(x => ImageSets.Count(x))) };
            }).ToList());
            if (fi < 0) return none;
            var face = faces[fi];
            var arrs = ImageSets.All(face);
            if (arrs.Count == 0) { MessageBox.Show(owner, S.Get("srcNoSets"), "BandFace"); return none; }
            var si = ChoiceBox.Ask(owner, face.DisplayName, arrs.Select(a =>
            {
                var imgs = Load(face, a);
                var u = ImageSets.UsersFast(face, a).FirstOrDefault();
                var title = u == null ? (a.Str("name") ?? "") : Elements.Title(Elements.Of(u, face));
                var sz = imgs.Count > 0 ? imgs[0].W + "×" + imgs[0].H : "";
                return new ChoiceBox.Item { Title = title, Sub = S.Get("srcSetInfo", imgs.Count, sz), Preview = Strip(imgs) };
            }).ToList());
            if (si < 0) return none;
            var all = Load(face, arrs[si]);
            var chosen = new ImagesWindow(all, face.DisplayName) { Owner = owner }.Run();
            var o = new List<RgbaImage>();
            foreach (var img in chosen)
            {
                if (reject > 0 && Math.Max(img.W, img.H) > reject)
                {
                    MessageBox.Show(owner, S.Get("imageTooBig", face.DisplayName, img.W, img.H, reject), "BandFace");
                    continue;
                }
                o.Add(img);
            }
            return o;
        }

        static List<RgbaImage> Load(FaceProject p, XNode arr)
        {
            var o = new List<RgbaImage>();
            foreach (var im in arr.All("Image"))
            {
                try { var d = p.File(im.Str("src")); var img = d == null ? null : Imaging.Decode(d); if (img != null) o.Add(img); }
                catch (Exception) { }
            }
            return o;
        }

        static FrameworkElement Strip(List<RgbaImage> imgs)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var img in imgs.Take(4))
                sp.Children.Add(new Image { Source = img.ToBitmap(), Height = 28, Margin = new Thickness(2, 0, 0, 0), Stretch = Stretch.Uniform });
            return Ui.OnChecker(sp, 90);
        }

        /// <summary>Картинки набору мініатюрами: клік вибирає, «Додати вибрані» або «Взяти весь набір»</summary>
        sealed class ImagesWindow : Window
        {
            readonly List<RgbaImage> all;
            readonly List<ToggleButton> toggles = new List<ToggleButton>();
            List<RgbaImage> result = new List<RgbaImage>();

            public ImagesWindow(List<RgbaImage> imgs, string title)
            {
                all = imgs;
                Title = title;
                Width = 460; Height = 460;
                WindowStartupLocation = WindowStartupLocation.CenterOwner;
                ShowInTaskbar = false;
                FontFamily = new FontFamily("Segoe UI");
                SetResourceReference(BackgroundProperty, "Bg");
                SetResourceReference(ForegroundProperty, "Text");
                var root = new Grid { Margin = new Thickness(16) };
                root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var hint = new TextBlock { Text = S.Get("srcPickHint"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
                hint.SetResourceReference(TextBlock.ForegroundProperty, "Sub");
                root.Children.Add(hint);
                var wrap = new WrapPanel();
                for (int i = 0; i < all.Count; i++)
                {
                    var t = new ToggleButton
                    {
                        Style = (Style)FindResource("Chip"), Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(4), Width = 72, Height = 72,
                        Content = new Border { Background = Ui.Checker(), CornerRadius = new CornerRadius(4), Child = new Image { Source = all[i].ToBitmap(), Stretch = Stretch.Uniform, MaxWidth = 60, MaxHeight = 60 } },
                    };
                    toggles.Add(t);
                    wrap.Children.Add(t);
                }
                var sc = new ScrollViewer { Content = wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                Grid.SetRow(sc, 1);
                root.Children.Add(sc);
                var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
                var cancel = new Button { Content = S.Get("cancel"), Style = (Style)FindResource("Btn"), IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
                var whole = new Button { Content = S.Get("srcWholeSet"), Style = (Style)FindResource("Btn"), Margin = new Thickness(0, 0, 8, 0) };
                var some = new Button { Content = S.Get("srcAddChosen"), Style = (Style)FindResource("Btn") };
                whole.Click += (s, e) => { result = all.ToList(); DialogResult = true; };
                some.Click += (s, e) =>
                {
                    result = toggles.Select((t, i) => new { t, i }).Where(x => x.t.IsChecked == true).Select(x => all[x.i]).ToList();
                    DialogResult = true;
                };
                bar.Children.Add(cancel); bar.Children.Add(whole); bar.Children.Add(some);
                Grid.SetRow(bar, 2);
                root.Children.Add(bar);
                Content = root;
                SourceInitialized += (s, e) => Theme.Apply(this);
                Loaded += (s, e) => Theme.Apply(this);
            }

            public List<RgbaImage> Run() => ShowDialog() == true ? result : new List<RgbaImage>();
        }
    }
}
