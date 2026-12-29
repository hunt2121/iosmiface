// SPDX-License-Identifier: LicenseRef-BandFace
// Вибір циферблата(ів) з архіву: на «Головній» рівно один («Вибрати»), у «Редакторі» кілька («Додати в редактор»).

using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace BandFace.Creator
{
    static class ArchivePicker
    {
        /// <returns>Обрані файли; порожній список — скасовано</returns>
        public static List<ArchiveFaces.Item> Ask(Window owner, string archiveName, List<ArchiveFaces.Item> items, bool multi)
        {
            var chosen = new List<ArchiveFaces.Item>();
            var w = new Window
            {
                Owner = owner, Title = S.Get(multi ? "zipTitleMany" : "zipTitleOne"), Width = 500, SizeToContent = SizeToContent.Height, MaxHeight = 620,
                ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
                Background = (Brush)owner.FindResource("Bg"), FontFamily = new FontFamily("Segoe UI"),
            };
            var root = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            root.Children.Add(new TextBlock
            {
                Text = S.Get("zipHeader", archiveName, items.Count, S.Get(multi ? "zipPickMany" : "zipPickOne")),
                FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12), Foreground = (Brush)owner.FindResource("Sub"),
            });
            var list = new StackPanel();
            var boxes = new List<(ToggleButton box, ArchiveFaces.Item item)>();
            foreach (var it in items)
            {
                ToggleButton b = multi ? (ToggleButton)new CheckBox() : new RadioButton { GroupName = "zip" };
                var text = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
                text.Children.Add(new TextBlock { Text = it.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = (Brush)owner.FindResource("Text") });
                text.Children.Add(new TextBlock { Text = (it.Size / 1024) + " KB · ID " + it.FaceId, FontSize = 12, Foreground = (Brush)owner.FindResource("Sub") });
                b.Content = text;
                b.Margin = new Thickness(0, 0, 0, 12);
                b.VerticalContentAlignment = VerticalAlignment.Center;
                list.Children.Add(b);
                boxes.Add((b, it));
            }
            if (!multi && boxes.Count > 0) boxes[0].box.IsChecked = true;
            root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 360 });
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            Button B(string text, string style)
            {
                var b = new Button { Content = text, Style = (Style)owner.FindResource(style), Height = 34, Padding = new Thickness(16, 0, 16, 0), Margin = new Thickness(10, 0, 0, 0) };
                row.Children.Add(b);
                return b;
            }
            if (multi)
            {
                var all = B(S.Get("zipSelectAll"), "Btn");
                all.Click += (s, e) => { bool on = boxes.Any(x => x.box.IsChecked != true); foreach (var x in boxes) x.box.IsChecked = on; };
            }
            var ok = B(S.Get(multi ? "zipTitleMany" : "zipChoose"), "PrimaryBtn");
            ok.IsDefault = true;
            ok.Click += (s, e) => { chosen = boxes.Where(x => x.box.IsChecked == true).Select(x => x.item).ToList(); w.Close(); };
            B(S.Get("cancel"), "Btn").IsCancel = true;
            root.Children.Add(row);
            w.Content = root;
            w.SourceInitialized += (s, e) => Theme.Apply(w);
            w.ShowDialog();
            return chosen;
        }
    }
}
