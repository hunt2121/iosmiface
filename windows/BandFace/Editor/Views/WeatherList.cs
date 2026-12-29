// SPDX-License-Identifier: LicenseRef-BandFace
// Значки погоди: усі коди з перемикачами; клацання значка — поставити свій. Той самий список при додаванні й редагуванні.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BandFace.Faces;

namespace BandFace.Creator
{
    static class WeatherList
    {
        static Brush Res(string k) => (Brush)Application.Current.Resources[k];

        public static FrameworkElement Build(HashSet<int> on, Dictionary<int, byte[]> own, Action<int> toggle, Action<int> pick)
        {
            var root = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            var tip = Ui.Note(S.Get("wxTip"));
            tip.FontWeight = FontWeights.SemiBold;
            tip.Margin = new Thickness(0, 0, 0, 8);
            root.Children.Add(tip);
            foreach (var c in WeatherIcons.Codes.Union(on).Union(own.Keys).OrderBy(c => c))
                root.Children.Add(Row(c, on.Contains(c), own.TryGetValue(c, out var d) ? d : null, on.Count, toggle, pick));
            return root;
        }

        static FrameworkElement Row(int c, bool enabled, byte[] own, int count, Action<int> toggle, Action<int> pick)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var img = own != null ? Imaging.Decode(own) : WeatherIcons.DefaultImage(c);
            var picture = new Image { Source = img.ToBitmap(), Stretch = Stretch.Uniform, Margin = new Thickness(5) };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            var tile = new Border
            {
                Width = 40, Height = 40, CornerRadius = new CornerRadius(8), Background = Ui.Checker(), Child = picture,
                BorderBrush = Res("Accent"), BorderThickness = new Thickness(enabled ? 1 : 0),
            };
            var holder = new Grid { Width = 44, Height = 44, Background = Brushes.Transparent };
            holder.Children.Add(tile);
            if (enabled)
                holder.Children.Add(new Border
                {
                    Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = Res("Accent"),
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                    Child = new TextBlock { Text = "\uE70F", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 9, Foreground = Res("AccentText"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                });
            else holder.Opacity = 0.4;
            if (enabled)
            {
                holder.Cursor = System.Windows.Input.Cursors.Hand;
                holder.ToolTip = S.Get("wxReplace");
                holder.MouseLeftButtonUp += (s, e) => pick(c);
            }
            g.Children.Add(holder);

            var texts = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var name = new TextBlock { Text = WeatherIcons.Name(c), FontSize = 13, TextWrapping = TextWrapping.Wrap };
            if (!enabled) name.Foreground = Res("Sub");
            texts.Children.Add(name);
            var sub = new TextBlock { FontSize = 11.5, Foreground = Res("Sub"), Text = S.Get("wxCode", c) };
            if (own != null) sub.Inlines.Add(new System.Windows.Documents.Run(" · " + S.Get("wxOwn")) { Foreground = Res("Accent") });
            texts.Children.Add(sub);
            Grid.SetColumn(texts, 1);
            g.Children.Add(texts);

            var sw = new CheckBox
            {
                Style = (Style)Application.Current.Resources["Switch"], IsChecked = enabled, VerticalAlignment = VerticalAlignment.Center,
                IsEnabled = !(enabled && (c == WeatherIcons.Fallback || count < 2)),
            };
            if (!sw.IsEnabled) sw.Opacity = 0.45;
            sw.Click += (s, e) => toggle(c);
            Grid.SetColumn(sw, 2);
            g.Children.Add(sw);
            return g;
        }
    }

    /// <summary>«Додати» → погода: спершу вибір станів і значків, тоді «Додати»</summary>
    sealed class WeatherAddWindow : Window
    {
        readonly HashSet<int> on = new HashSet<int>(WeatherIcons.DefaultOn);
        readonly Dictionary<int, byte[]> own = new Dictionary<int, byte[]>();
        readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        readonly Func<int, bool, (bool Changed, RgbaImage Image)> ask;

        WeatherAddWindow(Func<int, bool, (bool, RgbaImage)> ask)
        {
            this.ask = ask;
            Title = S.Get("wxTitle");
            Width = 420; Height = 640;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI");
            SetResourceReference(BackgroundProperty, "Bg");
            SetResourceReference(ForegroundProperty, "Text");
            var dock = new DockPanel { Margin = new Thickness(16) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var cancel = new Button { Content = S.Get("cancel"), Style = (Style)FindResource("Btn"), IsCancel = true };
            var ok = new Button { Content = S.Get("add"), Style = (Style)FindResource("PrimaryBtn"), IsDefault = true, Margin = new Thickness(10, 0, 0, 0) };
            ok.Click += (s, e) => DialogResult = true;
            buttons.Children.Add(cancel); buttons.Children.Add(ok);
            DockPanel.SetDock(buttons, Dock.Bottom);
            dock.Children.Add(buttons);
            dock.Children.Add(scroll);
            Content = dock;
            Fill();
            SourceInitialized += (s, e) => Theme.Apply(this);
            Loaded += (s, e) => Theme.Apply(this);
        }

        void Fill()
        {
            var at = scroll.VerticalOffset;
            scroll.Content = WeatherList.Build(on, own,
                c => { if (!on.Remove(c)) on.Add(c); Fill(); },
                c =>
                {
                    var (changed, image) = ask(c, own.ContainsKey(c));
                    if (!changed) return;
                    if (image == null) own.Remove(c); else own[c] = image.Png();
                    Fill();
                });
            scroll.ScrollToVerticalOffset(at);
        }

        /// <summary>null — скасували; ask — вибір картинки для коду (null-картинка = типовий значок)</summary>
        public static (HashSet<int> On, Dictionary<int, byte[]> Own)? Show(Window owner, Func<int, bool, (bool, RgbaImage)> ask)
        {
            var w = new WeatherAddWindow(ask) { Owner = owner };
            return w.ShowDialog() == true ? (w.on, w.own) : ((HashSet<int>, Dictionary<int, byte[]>)?)null;
        }
    }
}
