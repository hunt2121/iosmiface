// SPDX-License-Identifier: LicenseRef-BandFace
// Редагування елементів усередині віджетів і слотів — без виймання.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BandFace.Faces;

namespace BandFace.Creator
{
    public partial class EditorView
    {
        /// <summary>Відкритий елемент: віджет (ресурс) і його Item</summary>
        XNode innerWidget, innerItem;

        /// <summary>Віджети вибраного шару: сам віджет або віджети слота</summary>
        List<XNode> InnerHosts()
        {
            var res = selected == null || project == null ? null : project.ElementOf(selected);
            if (res == null) return new List<XNode>();
            if (res.Tag == "Slot") return WidgetSlots.Widgets(project, res);
            return WidgetSlots.IsUserWidget(project, res) ? new List<XNode> { res } : new List<XNode>();
        }

        bool InnerOpen => innerItem != null && innerWidget != null && innerWidget.Kids.Contains(innerItem)
            && project != null && selected != null && project.Layouts(theme).Contains(selected) && InnerHosts().Contains(innerWidget);

        void ClearInner()
        {
            innerWidget = innerItem = null;
            if (project != null) project.InnerWidget = null;
        }

        void SetInner(XNode widget, XNode item)
        {
            if (item == null) ClearInner();
            else { innerWidget = widget; innerItem = item; project.InnerWidget = widget; }
            BuildInspector();
            DrawOverlay();
        }

        /// <summary>Панель відкритого елемента: та сама, що й у вийнятого</summary>
        void BuildInner()
        {
            project.InnerWidget = innerWidget;
            var back = new TextBlock { Text = "‹ " + S.Get("wBackTo", innerWidget.Str("widgetName") ?? S.Get("elWidget")), FontSize = 13, Cursor = Cursors.Hand, Margin = new Thickness(0, 6, 0, 0) };
            back.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            back.MouseLeftButtonUp += (s, e) => SetInner(null, null);
            Add(back);
            BuildElement(innerItem);
        }

        /// <summary>Рамки елементів віджета на полотні (пікселі браслета); порожня — заглушка чи нічого не намальовано</summary>
        List<Rect> InnerRects(XNode layout, XNode w)
        {
            var r = new FaceRenderer(project) { ColorVariant = variant };
            var offs = r.WidgetOffsets(w);
            return w.All("Item").Select((it, i) =>
            {
                var res = project.ResourceRef(it.Str("ref"));
                if (res == null || i >= offs.Count || ConditionalElement.IsPlaceholder(it)) return Rect.Empty;
                return r.Draw(res, new Point(layout.Int("x") + offs[i].X, layout.Int("y") + offs[i].Y), null, 0) ?? Rect.Empty;
            }).ToList();
        }

        /// <summary>Другий клік по вибраному віджету чи слоту: відкрити елемент під курсором</summary>
        void OpenInner(Point pt, XNode l)
        {
            if (l == null || l != selected) return;
            var res = project.ElementOf(l);
            XNode w = null;
            if (res != null && res.Tag == "Slot")
            {
                var ws = WidgetSlots.Widgets(project, res);
                if (ws.Count > 0) w = ws[Math.Max(0, Math.Min(WidgetSlots.Shown(project, res), ws.Count - 1))];
            }
            else if (res != null && WidgetSlots.IsUserWidget(project, res)) w = res;
            if (w == null) return;
            var rects = InnerRects(l, w);
            int i = rects.FindLastIndex(q => { if (q.IsEmpty) return false; q.Inflate(4, 4); return q.Contains(pt); });
            if (res.Tag == "Slot") slotWidget = w;
            SetInner(w, i < 0 ? null : w.All("Item")[i]);
        }

        Rect? InnerFrame()
        {
            if (!InnerOpen) return null;
            int i = innerWidget.All("Item").IndexOf(innerItem);
            var rects = InnerRects(selected, innerWidget);
            return i >= 0 && i < rects.Count && !rects[i].IsEmpty ? rects[i] : (Rect?)null;
        }

        void DuplicateInner()
        {
            var w = innerWidget;
            int i = w.All("Item").IndexOf(innerItem);
            project.Edit(p => WidgetSlots.DuplicateItem(p, w, i));
            var items = w.All("Item");
            if (i + 1 < items.Count) SetInner(w, items[i + 1]);
        }

        void DeleteInner()
        {
            var w = innerWidget;
            int i = w.All("Item").IndexOf(innerItem);
            ClearInner();
            project.Edit(p => { WidgetSlots.DeleteItem(p, w, i); WidgetSlots.Refit(p, w); });
        }

        void MoveInner(int dx, int dy)
        {
            if (WidgetSlots.Arrange(innerWidget) != "free") return;
            var it = innerItem;
            EditRes(() => it.Set("x", it.Int("x") + dx).Set("y", it.Int("y") + dy));
        }

        /// <summary>Місце елемента всередині віджета</summary>
        void BuildItemPosition(XNode item)
        {
            Add(Ui.Header(S.Get("position")));
            if (WidgetSlots.Arrange(innerWidget) != "free") { Add(Ui.Note(S.Get("wInnerOrder"))); return; }
            Add(Ui.NumberRow("X", item.Int("x"), v => MoveInner(v - item.Int("x"), 0), -2000, 2000));
            Add(Ui.NumberRow("Y", item.Int("y"), v => MoveInner(0, v - item.Int("y")), -2000, 2000));
            Add(Ui.Note(S.Get("nudgeHint")));
        }
    }
}
