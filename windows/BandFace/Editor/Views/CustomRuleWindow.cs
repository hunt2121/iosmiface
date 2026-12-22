// SPDX-License-Identifier: MIT
// «Змінюється сам» (BETA): вікно «Свої правила». Окремий файл: видалення функції = видалити файл.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BandFace.Creator
{
    sealed class CustomRuleWindow : Window
    {
        readonly CustomRule r = new CustomRule();
        readonly ComboBox src = new ComboBox(), op1 = new ComboBox(), op2 = new ComboBox();
        readonly TextBox v1 = new TextBox { Text = "9" }, v2 = new TextBox { Text = "18" };
        readonly CheckBox more = new CheckBox { Content = S.Get("crMore"), Margin = new Thickness(0, 8, 0, 0) };
        readonly TextBlock sentence = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        readonly TextBlock hint = Ui.Note("");
        readonly StackPanel second = new StackPanel();
        bool ready;

        readonly TextBlock warn = Ui.Note("");
        readonly Button ok;

        CustomRuleWindow(CustomRule initial)
        {
            Title = S.Get("crTitle");
            Width = 440; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI");
            SetResourceReference(BackgroundProperty, "Bg");
            SetResourceReference(ForegroundProperty, "Text");
            foreach (var s in CustomRule.Sources) src.Items.Add(CustomRule.SourceTitle(s));
            foreach (var o in CustomRule.Ops) { op1.Items.Add(CustomRule.OpTitle(o)); op2.Items.Add(CustomRule.OpTitle(o)); }
            var start = initial ?? new CustomRule();
            src.SelectedIndex = Math.Max(0, Array.IndexOf(CustomRule.Sources, start.Source));
            op1.SelectedIndex = Math.Max(0, Array.IndexOf(CustomRule.Ops, start.Op1));
            op2.SelectedIndex = Math.Max(0, Array.IndexOf(CustomRule.Ops, start.Op2));
            v1.Text = start.Val1.ToString(); v2.Text = start.Val2.ToString();
            more.IsChecked = start.UseSecond;
            var sp = new StackPanel { Margin = new Thickness(20) };
            sp.Children.Add(Ui.Header(S.Get("crWhat")));
            sp.Children.Add(src); sp.Children.Add(hint);
            sp.Children.Add(Ui.Header(S.Get("crCheck1")));
            sp.Children.Add(Pair(op1, v1));
            sp.Children.Add(more);
            second.Visibility = Visibility.Collapsed;
            second.Children.Add(Ui.Header(S.Get("crCheck2")));
            second.Children.Add(Pair(op2, v2));
            sp.Children.Add(second);
            sp.Children.Add(Ui.Header(S.Get("crWhen")));
            sp.Children.Add(sentence);
            warn.Foreground = Brushes.DarkOrange;
            sp.Children.Add(warn);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var cancel = new Button { Content = S.Get("cancel"), Style = (Style)FindResource("Btn"), IsCancel = true };
            ok = new Button { Content = S.Get("add"), Style = (Style)FindResource("PrimaryBtn"), IsDefault = true, Margin = new Thickness(10, 0, 0, 0) };
            ok.Click += (s, e) => { Sync(); DialogResult = true; };
            buttons.Children.Add(cancel); buttons.Children.Add(ok);
            sp.Children.Add(buttons);
            Content = sp;
            src.SelectionChanged += (s, e) => Sync();
            op1.SelectionChanged += (s, e) => Sync(); op2.SelectionChanged += (s, e) => Sync();
            v1.TextChanged += (s, e) => Sync(); v2.TextChanged += (s, e) => Sync();
            more.Checked += (s, e) => Sync(); more.Unchecked += (s, e) => Sync();
            ready = true; Sync();
            SourceInitialized += (s, e) => Theme.Apply(this);
            Loaded += (s, e) => Theme.Apply(this);
        }

        static FrameworkElement Pair(ComboBox op, TextBox v)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            v.Margin = new Thickness(8, 0, 0, 0); Grid.SetColumn(v, 1);
            g.Children.Add(op); g.Children.Add(v);
            return g;
        }

        void Sync()
        {
            if (!ready) return;
            r.Source = CustomRule.Sources[Math.Max(0, src.SelectedIndex)];
            int max = CustomRule.Max(r.Source);
            r.Op1 = CustomRule.Ops[Math.Max(0, op1.SelectedIndex)]; r.Op2 = CustomRule.Ops[Math.Max(0, op2.SelectedIndex)];
            r.Val1 = Math.Min(max, Math.Max(0, int.TryParse(v1.Text, out var a) ? a : 0));
            r.Val2 = Math.Min(max, Math.Max(0, int.TryParse(v2.Text, out var b) ? b : 0));
            r.UseSecond = more.IsChecked == true;
            second.Visibility = r.UseSecond ? Visibility.Visible : Visibility.Collapsed;
            var h = CustomRule.Hint(r.Source);
            hint.Text = h ?? ""; hint.Visibility = h == null ? Visibility.Collapsed : Visibility.Visible;
            sentence.Text = CustomRule.Sentence(r.Leaves());
            bool possible = r.IsPossible;
            warn.Text = possible ? "" : S.Get("crImpossible"); warn.Visibility = possible ? Visibility.Collapsed : Visibility.Visible;
            if (ok != null) ok.IsEnabled = possible;
        }

        public static CustomRule Ask(Window owner, CustomRule initial = null)
        {
            var w = new CustomRuleWindow(initial) { Owner = owner };
            return w.ShowDialog() == true ? w.r : null;
        }
    }
}
