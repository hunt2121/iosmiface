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


        void Wheel(int delta)
        {
            var src = (UIElement)InspectorPanel.Children[Math.Min(2, InspectorPanel.Children.Count - 1)];
            var e = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, delta)
            { RoutedEvent = UIElement.PreviewMouseWheelEvent, Source = src };
            src.RaiseEvent(e);
        }

        async Task WheelTest(StringBuilder sb, string label, int clicks = 40)
        {
            InspectorScroll.ScrollToTop(); InspectorScroll.UpdateLayout();
            for (int i = 0; i < clicks; i++) { Wheel(-120); await Task.Delay(15); }
            await Task.Delay(2500);
            bool atEnd = InspectorScroll.VerticalOffset >= InspectorScroll.ScrollableHeight - 1.0;
            sb.AppendLine(string.Format("{0,-32} offset={1:F0} scrollable={2:F0} reachedEnd={3}", label, InspectorScroll.VerticalOffset, InspectorScroll.ScrollableHeight, atEnd));
        }

        public void RunScrollProbe(string outFile)
        {
            Dispatcher.BeginInvoke(new Action(async () =>
            {
                var sb = new StringBuilder();
                try
                {
                    int w = project.Meta.Device.Width;
                    sb.AppendLine("project: " + project.DisplayName + " layouts=" + project.Layouts(theme).Count + " folder=" + (project.Folder != null));
                    Select(null);
                    sb.AppendLine(ProbeState("START face panel"));
                    await WheelTest(sb, "START wheel face panel");
                    foreach (var l0 in project.Layouts(theme).Take(6)) { Select(l0); sb.AppendLine(ProbeState("START element " + (project.ElementOf(l0)?.Tag ?? "?"))); await WheelTest(sb, "START wheel element", 30); }
                    Select(null);
                    // навантаження як у відео: тягнемо елемент багато разів, дивимось чи росте час правки й чи лишається панель прокручуваною
                    {
                        var dl = project.Layouts(theme).FirstOrDefault(l => Elements.Of(project.ElementOf(l), project) == ElementKind.Digits) ?? project.Layouts(theme).First();
                        Select(dl);
                        int x0 = dl.Int("x"), y0 = dl.Int("y");
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        for (int i = 0; i < 60; i++)
                        {
                            sw.Restart();
                            int k = i;
                            project.Edit(p => LeftIcon.MoveTo(p, dl, x0 + (k % 7), y0 + (k % 5)));
                            double ms = sw.Elapsed.TotalMilliseconds;
                            sw.Restart(); await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background); double lag = sw.Elapsed.TotalMilliseconds;
                            if (i % 6 == 0 || i == 59) sb.AppendLine(string.Format("STRESS move {0,2}: Edit+refresh={1,6:F1} ms  dispatcher-idle={2,6:F1} ms  mem={3} MB  rendering-handlers~", i, ms, lag, GC.GetTotalMemory(false) / 1048576));
                            await Task.Delay(30);
                        }
                        Select(null);
                        sb.AppendLine(ProbeState("AFTER stress face panel"));
                        await WheelTest(sb, "AFTER stress wheel");
                    }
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
                    await WheelTest(sb, "wheel after ungroup (face panel)");
                    // колесо, коли вміст змінюється: докрутити до кінця вузької панелі, обрати довшу, знову колесо
                    Select(null); await WheelTest(sb, "wheel on face panel", 40);
                    var anyL = project.Layouts(theme).First();
                    Select(anyL);
                    await WheelTest(sb, "wheel on element 1 (longer)", 60);
                    sb.AppendLine("-- wheel while content changes under it --");
                    Select(null);
                    InspectorScroll.ScrollToTop(); InspectorScroll.UpdateLayout();
                    for (int i = 0; i < 5; i++) Wheel(-120);
                    await Task.Delay(60);
                    Select(anyL);   // довша панель під час руху
                    for (int i = 0; i < 80; i++) { Wheel(-120); await Task.Delay(15); }
                    await Task.Delay(2500);
                    sb.AppendLine(string.Format("final: offset={0:F0} scrollable={1:F0} extent={2:F0}", InspectorScroll.VerticalOffset, InspectorScroll.ScrollableHeight, InspectorScroll.ExtentHeight));
                    sb.AppendLine("-- LineDown --");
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
