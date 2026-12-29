// SPDX-License-Identifier: LicenseRef-BandFace
// «Змінюється сам» (BETA): вікно «Свої правила». Окремий файл: видалення функції = видалити файл.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace BandFace.Creator
{
    sealed class CustomRuleWindow : Window
    {
        readonly CustomRule r;
        readonly StackPanel body = new StackPanel();
        readonly StackPanel sentences = new StackPanel();
        readonly TextBlock warn = Ui.Note("");
        readonly Button ok;

        CustomRuleWindow(CustomRule initial)
        {
            r = initial ?? CustomRule.New();
            Title = S.Get("crTitle");
            Width = 440; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            MaxHeight = SystemParameters.WorkArea.Height;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI");
            SetResourceReference(BackgroundProperty, "Bg");
            SetResourceReference(ForegroundProperty, "Text");
            var root = new DockPanel { Margin = new Thickness(20) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var cancel = new Button { Content = S.Get("cancel"), Style = (Style)FindResource("Btn"), IsCancel = true };
            ok = new Button { Content = S.Get("add"), Style = (Style)FindResource("PrimaryBtn"), IsDefault = true, Margin = new Thickness(10, 0, 0, 0) };
            ok.Click += (s, e) => DialogResult = true;
            buttons.Children.Add(cancel); buttons.Children.Add(ok);
            DockPanel.SetDock(buttons, Dock.Bottom);
            root.Children.Add(buttons);
            root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body });
            Content = root;
            warn.Foreground = Brushes.DarkOrange;
            Build();
            SourceInitialized += (s, e) => Theme.Apply(this);
            Loaded += (s, e) => Theme.Apply(this);
        }

        /// <summary>Перелік перевірок перебудовується, коли міняється їх кількість або джерело</summary>
        void Build()
        {
            body.Children.Clear();
            for (int i = 0; i < r.Groups.Count; i++)
            {
                var group = r.Groups[i];
                if (r.Groups.Count > 1)
                {
                    if (i > 0) body.Children.Add(Ui.Header(S.Get("crOrHead")));
                    body.Children.Add(Head(string.Format(S.Get("crGroup"), i + 1), 17, () => r.Groups.Remove(group)));
                }
                else body.Children.Add(Ui.Header(S.Get("crCondition")));
                for (int j = 0; j < group.Count; j++)
                {
                    var check = group[j];
                    if (j > 0) body.Children.Add(Head(S.Get("crAndHead"), 11, () => group.Remove(check)));
                    Rows(check);
                }
            }
            var add = new UniformGrid { Columns = 2, Margin = new Thickness(0, 6, 0, 0) };
            var and = Ui.Button(S.Get("crAddAnd"), () => { r.Groups[r.Groups.Count - 1].Add(new CustomRule.Check()); Build(); });
            and.IsEnabled = r.Groups[r.Groups.Count - 1].Count < CustomRule.MaxChecks;
            and.Margin = new Thickness(0, 0, 4, 0);
            var or = Ui.Button(S.Get("crAddOr"), () => { r.Groups.Add(new System.Collections.Generic.List<CustomRule.Check> { new CustomRule.Check() }); Build(); });
            or.IsEnabled = r.Groups.Count < CustomRule.MaxGroups;
            or.Margin = new Thickness(4, 0, 0, 0);
            add.Children.Add(and); add.Children.Add(or);
            body.Children.Add(add);
            body.Children.Add(Ui.Header(S.Get("crWhen")));
            body.Children.Add(sentences);
            body.Children.Add(warn);
            Update();
        }

        FrameworkElement Head(string text, double size, Action remove)
        {
            var g = new Grid { Margin = new Thickness(0, 6, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = Ui.Label(text, size);
            t.FontWeight = FontWeights.SemiBold;
            var del = Ui.Icon("\uE74D", S.Get("crRemove"), () => { remove(); Build(); });
            del.FontFamily = new FontFamily("Segoe MDL2 Assets");
            del.Foreground = Brushes.IndianRed;
            Grid.SetColumn(del, 1);
            g.Children.Add(t); g.Children.Add(del);
            return g;
        }

        void Rows(CustomRule.Check c)
        {
            var src = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
            foreach (var s in CustomRule.Sources) src.Items.Add(CustomRule.SourceTitle(s));
            src.SelectedIndex = Math.Max(0, Array.IndexOf(CustomRule.Sources, c.Source));
            src.SelectionChanged += (s, e) =>
            {
                c.Source = CustomRule.Sources[Math.Max(0, src.SelectedIndex)];
                c.Value = Math.Min(c.Value, CustomRule.Max(c.Source));
                // після закриття списку: інакше він зникає посеред власної події
                Dispatcher.BeginInvoke(new Action(Build));
            };
            body.Children.Add(Ui.Note(S.Get("crWhat")));
            body.Children.Add(src);
            var h = CustomRule.Hint(c.Source);
            if (h != null) body.Children.Add(Ui.Note(h));
            body.Children.Add(Ui.Chips(S.Get("crCondition"), CustomRule.Ops.Select(o => Ui.P(o, CustomRule.OpTitle(o))), c.Op, o => { c.Op = o; Build(); }));
            Func<int, string> name = null;
            if (c.Source == "dateWeek") name = WeekDays.Full;
            body.Children.Add(CondPickWindow.Step(S.Get("crValue"), c.Value, 0, CustomRule.Max(c.Source), 1, "{0}", v => { c.Value = v; Update(); }, name));
        }

        void Update()
        {
            sentences.Children.Clear();
            var rules = r.Rules();
            for (int i = 0; i < rules.Count; i++)
            {
                if (i > 0) sentences.Children.Add(Ui.Note(S.Get("crOr")));
                sentences.Children.Add(new TextBlock { Text = CustomRule.Sentence(rules[i]), FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            }
            bool possible = r.IsPossible;
            warn.Text = possible ? "" : S.Get("crImpossible"); warn.Visibility = possible ? Visibility.Collapsed : Visibility.Visible;
            ok.IsEnabled = possible;
        }

        public static CustomRule Ask(Window owner, CustomRule initial = null)
        {
            var w = new CustomRuleWindow(initial) { Owner = owner };
            return w.ShowDialog() == true ? w.r : null;
        }
    }
}
