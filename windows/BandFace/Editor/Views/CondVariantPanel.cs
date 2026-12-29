// SPDX-License-Identifier: LicenseRef-BandFace
// «Змінюється сам» (BETA): панель готового елемента й відкритий варіант (такий самий віджет).
// Окремий файл: видалення функції = видалити файли CondVariantPanel.cs і CondPickWindow.cs та виклики в SlotSection.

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
    public partial class EditorView
    {
        /// <summary>Готовий елемент: правило, два варіанти, дії</summary>
        void CondSlotSection(XNode slot, XNode layout)
        {
            var ws = WidgetSlots.Widgets(project, slot);
            int shown = Math.Max(0, Math.Min(WidgetSlots.Shown(project, slot), ws.Count - 1));
            var preset = ConditionalElement.PresetOf(project, slot);
            var ruleText = CustomRule.RuleText(project, slot, out var viewOnly);
            if (preset == SunEvent.Id) { ruleText = S.Get("cpr_" + preset); viewOnly = false; }
            if (ruleText is string rtext)
            {
                var card = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(12, 8, 8, 8), Margin = new Thickness(0, 12, 0, 0) };
                card.SetResourceReference(Border.BorderBrushProperty, "CardBorder");
                var dock = new DockPanel();
                if (!viewOnly)
                {
                    var change = new Button { Content = S.Get("cpEdit"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                    change.SetResourceReference(FrameworkElement.StyleProperty, "Btn");
                    change.Click += (s, e) => PickRule(slot);
                    DockPanel.SetDock(change, Dock.Right);
                    dock.Children.Add(change);
                }
                var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                texts.Children.Add(new TextBlock { Text = preset != null ? S.Get("cp_" + preset) : S.Get("crTitle"), FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
                var sub = new TextBlock { Text = preset != null && ConditionalElement.HasValues(preset) ? ConditionalElement.Describe(preset, ConditionalElement.Values(project, slot)) : rtext, FontSize = 12, TextWrapping = TextWrapping.Wrap };
                sub.SetResourceReference(TextBlock.ForegroundProperty, "Sub");
                texts.Children.Add(sub);
                dock.Children.Add(texts);
                card.Child = dock;
                Add(card);
            }
            Add(Ui.Header(S.Get("cpWhat")));
            for (int i = 0; i < ws.Count; i++)
            {
                int idx = i;
                var w = ws[i];
                int n = w.All("Item").Count(x => !ConditionalElement.IsPlaceholder(x));
                var count = n == 0 ? S.Get("cvNothing") : S.Get("cpCount", n);
                Add(Card(w, w.Str("widgetName") ?? S.Get("elWidget"), idx == shown ? S.Get("cpOnCanvas") + " · " + count : count, idx == shown, () =>
                {
                    WidgetSlots.Show(project, slot, idx);
                    slotWidget = w;
                    RefreshAll();
                }, null));
            }
            var row = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 8) };
            var swap = new Button { Content = S.Get("cpSwap"), Margin = new Thickness(0, 0, 4, 0) };
            swap.SetResourceReference(FrameworkElement.StyleProperty, "Btn");
            swap.Click += (s, e) => project.Edit(p => ConditionalElement.SwapVariants(slot));
            var copy = new Button { Content = S.Get("cpCopy"), Margin = new Thickness(4, 0, 0, 0), IsEnabled = ws.Count == 2 && !ConditionalElement.IsEmptyVariant(ws[shown]) };
            copy.SetResourceReference(FrameworkElement.StyleProperty, "Btn");
            copy.Click += (s, e) => project.Edit(p => ConditionalElement.CopyVariant(p, slot, shown));
            row.Children.Add(swap); row.Children.Add(copy);
            Add(row);
            var apps = new List<KeyValuePair<string, string>> { P("", S.Get("tapNone")) };
            apps.AddRange(ElementFactory.Apps.Select(a => P(a, S.App(a))).OrderBy(x => x.Value, StringComparer.CurrentCultureIgnoreCase));
            Add(Ui.Row(S.Get("tapOpens"), Ui.Combo(apps, ws.FirstOrDefault()?.Str("jumpApp") ?? "", a => project.Edit(p => { foreach (var w in ws) WidgetSlots.SetTap(w, a); })), 190));
            Add(Ui.Note(S.Get("cpHint")));
            SizeSection(ws, layout, true);
        }

        /// <summary>Відкритий варіант: такий самий віджет — додавати й редагувати можна будь-який елемент</summary>
        void CondVariantSection(XNode w, Point origin, XNode slotLayout)
        {
            Add(Title(w.Str("widgetName") ?? S.Get("elWidget")));
            var name = new TextBox { Text = w.Str("widgetName") ?? "", VerticalContentAlignment = VerticalAlignment.Center, Height = 32 };
            Action commitName = () => { var v = name.Text.Trim(); if (v.Length > 0 && v != w.Str("widgetName")) EditRes(() => w.Set("widgetName", v)); };
            name.LostFocus += (s, e) => commitName();
            name.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) commitName(); };
            Add(Ui.Row(S.Get("wName"), name, 220));

            // як стоять елементи варіанта — ті самі налаштування, що й у віджета
            Add(Ui.Header(S.Get("wLayout")));
            var arr = WidgetSlots.Arrange(w);
            Action<string, string, int> setLayout = (a, al, g) => project.Edit(p => { WidgetSlots.SetLayout(p, w, a, al, g, null); WidgetSlots.Refit(p, w); });
            Add(Ui.Chips(S.Get("wArrange"), new[] { P("row", S.Get("wRow")), P("column", S.Get("wColumn")), P("free", S.Get("wFree")) }, arr,
                v => setLayout(v, WidgetSlots.Align(w), Math.Max(WidgetSlots.Gap(w), v == "free" ? 0 : 4))));
            if (arr != "free")
            {
                Add(Ui.Chips(S.Get("wAlign"), new[] { P("start", S.Get("wLeft")), P("center", S.Get("wCenter")), P("end", S.Get("wRight")) }, WidgetSlots.Align(w),
                    v => setLayout(arr, v, WidgetSlots.Gap(w)), directions: true));
                Add(Ui.Slider(S.Get("wGap") + ", px", WidgetSlots.Gap(w), 0, 40, 1,
                    v => { int g = (int)Math.Round(v); if (g != WidgetSlots.Gap(w)) setLayout(arr, WidgetSlots.Align(w), g); }));
            }

            var all = w.All("Item");
            var items = all.Where(x => !ConditionalElement.IsPlaceholder(x)).ToList();
            Add(Ui.Header(S.Get("cvContent") + " · " + items.Count));
            if (items.Count == 0) Add(Ui.Note(S.Get("cvEmpty")));
            foreach (var it0 in items)
            {
                var item = it0;
                var child = project.ResourceRef(item.Str("ref"));
                Add(Card(child, ItemTitle(child), ItemSub(child), false, () => SetInner(w, item), cm =>
                    Ui.MenuAdd(cm, S.Get("cvRemove"), "", () => project.Edit(p => { WidgetSlots.DeleteItem(p, w, w.All("Item").IndexOf(item)); WidgetSlots.Refit(p, w); }), true)));
            }

            var row = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 8) };
            var add = new Button { Content = "+ " + S.Get("cvAddElement"), Margin = new Thickness(0, 0, 4, 0) };
            add.SetResourceReference(FrameworkElement.StyleProperty, "Btn");
            add.Click += (s, e) =>
            {
                var cm = new ContextMenu();
                Ui.MenuAdd(cm, S.Get("cvNewElement"), "", () => AddNewToVariant(w, origin, slotLayout));
                Ui.MenuAdd(cm, S.Get("cvMark"), "", () =>
                {
                    var imgs = PickImages(false, 120, MaxImageSide);
                    if (imgs != null && imgs.Count > 0) project.Edit(p => ConditionalElement.AddMark(p, w, imgs[0]));
                });
                Ui.MenuAdd(cm, S.Get("cvTextBtn"), "", () =>
                {
                    var t = InputBox.Ask(Owner, S.Get("cvTextBtn"), S.Get("cvTextAsk"));
                    if (!string.IsNullOrEmpty(t)) project.Edit(p => ConditionalElement.AddText(p, w, t));
                });
                Ui.MenuBelow(cm, add); cm.IsOpen = true;
            };
            var from = new Button { Content = "+ " + S.Get("cvFromFace"), Margin = new Thickness(4, 0, 0, 0) };
            from.SetResourceReference(FrameworkElement.StyleProperty, "Btn");
            from.Click += (s, e) =>
            {
                var cm = new ContextMenu();
                var cands = project.Layouts(theme).Where(l => l != slotLayout && !AodDim.Is(project, l, theme))
                    .Where(l => { var k = Elements.Of(project.ElementOf(l), project); return k != ElementKind.Slot && k != ElementKind.Widget; }).Reverse().ToList();
                if (cands.Count == 0) Ui.MenuAdd(cm, S.Get("wNoLayers"), "", () => { }).IsEnabled = false;
                foreach (var l0 in cands)
                {
                    var l = l0;
                    var res = project.ElementOf(l);
                    Ui.MenuAdd(cm, ItemTitle(res) + " — " + ItemSub(res), "", () => MoveToVariant(w, origin, slotLayout, new List<XNode> { l }));
                }
                Ui.MenuBelow(cm, from); cm.IsOpen = true;
            };
            row.Children.Add(add); row.Children.Add(from);
            Add(row);
            if (items.Count > 0) Add(Ui.Button(S.Get("cvClear"), () => project.Edit(p => ConditionalElement.ClearVariant(p, w))));
        }

        /// <summary>Шари циферблата переходять у варіант</summary>
        void MoveToVariant(XNode w, Point origin, XNode slotLayout, List<XNode> layouts)
        {
            if (layouts.Count == 0) return;
            int t0 = theme;
            project.Edit(p =>
            {
                foreach (var l in layouts) WidgetSlots.AddToWidget(p, w, origin, l, t0, null, slotLayout);
                w.Kids.RemoveAll(k => !k.IsComment && k.Tag == "Item" && ConditionalElement.IsPlaceholder(k));
                WidgetSlots.Refit(p, w);
            });
        }

        /// <summary>Новий елемент із галереї одразу стає частиною варіанта</summary>
        void AddNewToVariant(XNode w, Point origin, XNode slotLayout)
        {
            var before = new HashSet<XNode>(project.Layouts(theme));
            AddFromGallery(true);
            var made = project.Layouts(theme).Where(l => !before.Contains(l)).ToList();
            if (made.Count == 0) return;
            // вибраним лишається той самий слот і відкритий варіант
            slotWidget = w;
            Select(slotLayout);
            MoveToVariant(w, origin, slotLayout, made);
        }

        /// <summary>«Змінити» правило слота: той самий вибір, що й при додаванні</summary>
        void PickRule(XNode slot)
        {
            var preset = ConditionalElement.PresetOf(project, slot);
            var r = CondPickWindow.Ask(Owner, preset, ConditionalElement.Values(project, slot), preset == null ? CustomRule.From(project, slot) : null);
            if (r != null) project.Edit(p => ConditionalElement.ReplaceRule(p, slot, r.Preset, r.Custom, r.Values));
        }
    }
}
