// SPDX-License-Identifier: MIT
// Діагностика прокрутки правого стовпця (лише для CI: --demo=scroll): чи можна докрутити панель властивостей до кінця
// після різних дій (віджет, розгрупування, вибір елементів). Результат — текстовий звіт.

using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using BandFace.Faces;

namespace BandFace.Creator
{
    public partial class EditorView
    {
        string ProbeState(string label)
        {
            InspectorScroll.UpdateLayout();
            var sv = InspectorScroll;
            var kids = InspectorPanel.Children.Cast<UIElement>().Where(k => k.Visibility == Visibility.Visible).ToList();
            double contentH = InspectorPanel.ActualHeight;
            sv.ScrollToBottom(); sv.UpdateLayout();
            double offAfter = sv.VerticalOffset;
            // нижній край останнього елемента в координатах області перегляду
            double lastBottom = double.NaN;
            if (kids.Count > 0)
            {
                var last = (FrameworkElement)kids[kids.Count - 1];
                var p = last.TransformToAncestor(sv).Transform(new Point(0, last.ActualHeight));
                lastBottom = p.Y;
            }
            bool reachable = double.IsNaN(lastBottom) || lastBottom <= sv.ViewportHeight + 1.0;
            return string.Format("{0,-32} children={1,3} panelH={2,7:F0} extent={3,7:F0} viewport={4,6:F0} scrollable={5,7:F0} offsetAtBottom={6,7:F0} lastBottom={7,7:F0} reachable={8}",
                label, kids.Count, contentH, sv.ExtentHeight, sv.ViewportHeight, sv.ScrollableHeight, offAfter, lastBottom, reachable);
        }

        public void RunScrollProbe(string outFile)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var sb = new StringBuilder();
                try
                {
                    int w = project.Meta.Device.Width;
                    // віджет із кількома шарами й кілька окремих чисел
                    project.Edit(p => WidgetSlots.AddWidget(p, theme, w / 2, 100, "Probe"));
                    var wl = project.Layouts(theme).Last();
                    var wres = project.ElementOf(wl);
                    string[] src = { "systemStatusBattery", "healthStepCount", "healthHeartRate", "dateDay", "weatherCurrentTemperature", "healthStepKiloMeter" };
                    for (int i = 0; i < src.Length; i++)
                    {
                        int k = i;
                        project.Edit(p => ElementFactory.AddDigits(p, src[k], new Generator(GenKind.Digits) { FontSize = 30, Color = "#FFFFFF", Weight = 700 }, theme, 20 + k * 10, 150 + k * 40));
                        var lay = project.Layouts(theme).Last();
                        project.Edit(p => WidgetSlots.AddToWidget(p, wres, new Point(wl.Int("x"), wl.Int("y")), lay, theme, wl));
                    }
                    sb.AppendLine(ProbeState("face (no selection)"));
                    Select(null); sb.AppendLine(ProbeState("face again"));
                    wl = project.Layouts(theme).First(l => project.ElementOf(l) == wres);
                    Select(wl); sb.AppendLine(ProbeState("widget selected"));
                    InspectorScroll.ScrollToBottom(); InspectorScroll.UpdateLayout();
                    sb.AppendLine("-- scrolled to bottom, now Ungroup (as the button does) --");
                    selected = null;
                    var ownLayout = wl;
                    project.Edit(p => WidgetSlots.Ungroup(p, ownLayout, theme));
                    sb.AppendLine(ProbeState("after ungroup"));
                    sb.AppendLine("-- scroll wheel: try to reach the end --");
                    InspectorScroll.ScrollToVerticalOffset(0); InspectorScroll.UpdateLayout();
                    for (int i = 0; i < 400; i++) InspectorScroll.LineDown();
                    InspectorScroll.UpdateLayout();
                    sb.AppendLine(string.Format("after 400 LineDown: offset={0:F0} scrollable={1:F0}", InspectorScroll.VerticalOffset, InspectorScroll.ScrollableHeight));
                    int n = 0;
                    foreach (var l in project.Layouts(theme).ToList())
                    {
                        Select(l);
                        sb.AppendLine(ProbeState("element " + (++n) + " " + (project.ElementOf(l)?.Tag ?? "?")));
                    }
                }
                catch (Exception ex) { sb.AppendLine("ERROR: " + ex); }
                System.IO.File.WriteAllText(outFile, sb.ToString());
                Application.Current.Shutdown();
            }), DispatcherPriority.ContextIdle);
        }
    }
}
