// SPDX-License-Identifier: LicenseRef-BandFace
// «Змінюється сам» (BETA, Band 11): коли показувати інше — плитками, як «Додати елемент»; далі значення.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace BandFace.Creator
{
    sealed class CondPickWindow : Window
    {
        /// <summary>Вибір: готовий приклад зі значеннями або свої правила</summary>
        public sealed class Result { public string Preset; public PresetValues Values; public CustomRule Custom; }

        static readonly string[][] Filters =
        {
            ConditionalElement.Presets,
            new[] { "amPm", "dayNight", "sunEvent", "night", "workHours", "weekday" },
            new[] { "lowBattery", "charging", "noConnection", "stepGoal" },
            new[] { "tempUnit", "sunEvent" },
        };
        static readonly string[] FilterKeys = { "cpfAll", "cpfTime", "cpfBand", "cpfWeather" };
        static readonly Dictionary<string, string> Glyphs = new Dictionary<string, string>
        {
            ["amPm"] = "\uE793", ["dayNight"] = "\uE706", ["sunEvent"] = "\uE74A", ["night"] = "\uE708", ["workHours"] = "\uE821", ["lowBattery"] = "\uE851", ["charging"] = "\uE945",
            ["noConnection"] = "\uE71B", ["weekday"] = "\uE787", ["tempUnit"] = "\uE9CA", ["stepGoal"] = "\uE7C1", ["custom"] = "\uE713",
        };

        readonly StackPanel body = new StackPanel { Margin = new Thickness(20) };
        readonly PresetValues values;
        readonly CustomRule initialRule;
        int filter;
        Result result;

        CondPickWindow(PresetValues v, CustomRule rule)
        {
            values = v ?? new PresetValues();
            initialRule = rule;
            Title = S.Get("cpTitle");
            Width = 470; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI");
            SetResourceReference(BackgroundProperty, "Bg");
            SetResourceReference(ForegroundProperty, "Text");
            Content = body;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { DialogResult = false; e.Handled = true; } };
            SourceInitialized += (s, e) => Theme.Apply(this);
            Loaded += (s, e) => Theme.Apply(this);
        }

        void Tiles()
        {
            body.Children.Clear();
            var intro = Ui.Note(S.Get("cpIntro"));
            body.Children.Add(intro);
            body.Children.Add(Ui.Chips(null, FilterKeys.Select((k, i) => Ui.P(i.ToString(), S.Get(k))), filter.ToString(), k => { filter = int.Parse(k); Tiles(); }));
            var grid = new UniformGrid { Columns = 3 };
            foreach (var id0 in Filters[filter])
            {
                var id = id0;
                grid.Children.Add(Tile(Glyphs[id], S.Get("cp_" + id), S.Get("cps_" + id), () =>
                {
                    if (ConditionalElement.HasValues(id) || id == SunEvent.Id) Values(id);
                    else Done(new Result { Preset = id, Values = values });
                }));
            }
            if (filter == 0) grid.Children.Add(Tile(Glyphs["custom"], S.Get("crTitle"), S.Get("cpCustomSub"), () =>
            {
                var rule = CustomRuleWindow.Ask(this, initialRule);
                if (rule != null) Done(new Result { Custom = rule });
            }));
            body.Children.Add(grid);
            var cancel = new Button { Content = S.Get("cancel"), IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            cancel.SetResourceReference(StyleProperty, "Btn");
            body.Children.Add(cancel);
        }

        Button Tile(string glyph, string title, string sub, Action click)
        {
            var sp = new StackPanel();
            var g = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 24, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
            g.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            sp.Children.Add(g);
            sp.Children.Add(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
            var st = new TextBlock { Text = sub, FontSize = 11, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
            st.SetResourceReference(TextBlock.ForegroundProperty, "Sub");
            sp.Children.Add(st);
            var b = new Button { Content = sp, Height = 112, Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(6, 10, 6, 8) };
            b.SetResourceReference(StyleProperty, "Btn");
            b.Height = 112;
            b.Click += (s, e) => click();
            return b;
        }

        void Values(string id)
        {
            body.Children.Clear();
            var back = new TextBlock { Text = "‹ " + S.Get("cpTitle"), FontSize = 13, Cursor = Cursors.Hand };
            back.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            back.MouseLeftButtonUp += (s, e) => Tiles();
            body.Children.Add(back);
            body.Children.Add(new TextBlock { Text = S.Get("cp_" + id), FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0) });
            var how = new TextBlock { TextWrapping = TextWrapping.Wrap };
            var warn = Ui.Note(S.Get("crImpossible"));
            warn.Foreground = Brushes.DarkOrange;
            var ok = new Button { Content = S.Get("add"), IsDefault = true, Margin = new Thickness(10, 0, 0, 0) };
            ok.SetResourceReference(StyleProperty, "PrimaryBtn");
            Action update = () =>
            {
                how.Text = id == SunEvent.Id ? S.Get("cpc_" + id) : S.Get("cpHowText", ConditionalElement.Describe(id, values), S.Get("cpy_" + id), S.Get("cpn_" + id));
                bool possible = ConditionalElement.Possible(id, values);
                warn.Visibility = possible ? Visibility.Collapsed : Visibility.Visible;
                ok.IsEnabled = possible;
            };
            if (id == "workHours")
            {
                body.Children.Add(Ui.Header(S.Get("cpHours")));
                body.Children.Add(Step(S.Get("cpFrom"), values.From, 0, 23, 1, "{0}:00", v => { values.From = v; update(); }));
                body.Children.Add(Step(S.Get("cpTo"), values.To, 1, 23, 1, "{0}:00", v => { values.To = v; update(); }));
                body.Children.Add(Ui.Header(S.Get("cpDays")));
                var days = new UniformGrid { Columns = 7 };
                foreach (var d0 in WeekDays.Order)
                {
                    int d = d0;
                    var chip = new ToggleButton { Content = WeekDays.Short(d), IsChecked = values.Days.Contains(d), Margin = new Thickness(0, 0, 4, 0) };
                    chip.SetResourceReference(StyleProperty, "Chip");
                    chip.Click += (s, e) => { if (chip.IsChecked == true) values.Days.Add(d); else values.Days.Remove(d); update(); };
                    days.Children.Add(chip);
                }
                body.Children.Add(days);
            }
            else if (id == "night")
            {
                body.Children.Add(Ui.Header(S.Get("cpHours")));
                body.Children.Add(Step(S.Get("cpFrom"), values.NightFrom, 0, 23, 1, "{0}:00", v => { values.NightFrom = v; update(); }));
                body.Children.Add(Step(S.Get("cpTo"), values.NightTo, 0, 23, 1, "{0}:00", v => { values.NightTo = v; update(); }));
            }
            else if (id == "lowBattery")
            {
                body.Children.Add(Ui.Header(S.Get("cpCharge")));
                body.Children.Add(Step(S.Get("cpBelow"), values.Battery, 5, 95, 5, "{0} %", v => { values.Battery = v; update(); }));
            }
            body.Children.Add(Ui.Header(S.Get("cpHow")));
            body.Children.Add(how);
            body.Children.Add(warn);
            if (id == SunEvent.Id)
            {
                var samples = new UniformGrid { Columns = 2, Margin = new Thickness(0, 10, 0, 0) };
                samples.Children.Add(Sample(false, "15:36"));
                samples.Children.Add(Sample(true, "07:27"));
                body.Children.Add(samples);
                body.Children.Add(Ui.Header(S.Get("cpNeeds")));
                body.Children.Add(Ui.Note(S.Get("cpSunNeeds")));
            }
            ok.Click += (s, e) => Done(new Result { Preset = id, Values = values });
            var cancel = new Button { Content = S.Get("cancel"), IsCancel = true };
            cancel.SetResourceReference(StyleProperty, "Btn");
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            row.Children.Add(cancel); row.Children.Add(ok);
            body.Children.Add(row);
            update();
        }

        /// <summary>Приклад того, що буде на екрані: значок і час на чорному</summary>
        static FrameworkElement Sample(bool rise, string time)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var icon = SunEvent.Icon(rise);
            row.Children.Add(new Image { Source = icon.ToBitmap(), Width = 24, Height = 24, Margin = new Thickness(0, 0, 8, 0) });
            row.Children.Add(new TextBlock { Text = time, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            return new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(8), Padding = new Thickness(10), Margin = new Thickness(0, 0, 8, 0), Child = row };
        }

        /// <summary>Рядок «назва — значення» з кнопками «−» і «+»</summary>
        internal static FrameworkElement Step(string title, int value, int min, int max, int step, string format, Action<int> changed, Func<int, string> name = null)
        {
            string Show() => name != null ? name(value) : string.Format(format, value);
            var text = new TextBlock { Text = Show(), FontSize = 14, FontWeight = FontWeights.SemiBold, Width = name != null ? 90 : 60, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            text.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var d0 in new[] { -step, step })
            {
                int d = d0;
                var b = new Button { Content = d < 0 ? "−" : "+", Width = 32, Height = 30 };
                b.SetResourceReference(StyleProperty, "Btn");
                b.Click += (s, e) => { value = Math.Max(min, Math.Min(max, value + d)); text.Text = Show(); changed(value); };
                if (d < 0) { line.Children.Add(b); line.Children.Add(text); }
                else line.Children.Add(b);
            }
            return Ui.Row(title, line, name != null ? 160 : 130);
        }

        void Done(Result r)
        {
            result = r;
            DialogResult = true;
        }

        /// <summary>current — чинний приклад слота (відкривається одразу його екран значень)</summary>
        public static Result Ask(Window owner, string current = null, PresetValues v = null, CustomRule rule = null)
        {
            var w = new CondPickWindow(v, rule) { Owner = owner };
            if (current != null && (ConditionalElement.HasValues(current) || current == SunEvent.Id)) w.Values(current); else w.Tiles();
            return w.ShowDialog() == true ? w.result : null;
        }
    }
}
