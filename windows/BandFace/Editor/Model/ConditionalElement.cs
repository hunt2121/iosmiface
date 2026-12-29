// SPDX-License-Identifier: LicenseRef-BandFace
// «Змінюється сам» (BETA, лише Band 11): слот-умова. Браслет сам показує один із двох віджетів за умовою (AM/PM, заряд…).
// У маніфесті це <Condition> (гілки АБО з листками І) і <Slot type="condition">; перший віджет — «умова вірна», другий — «інакше».
// Лише умови, перевірені на Band 11: операції ==, >=, <, <=; до 4 листків у гілці й до 6 гілок («Свої правила»);
// вкладення умов у віджети не робимо (на браслеті не показується).

using System;
using System.Collections.Generic;
using System.Linq;
using BandFace.Faces;

namespace BandFace.Creator
{
    /// <summary>Значення, які можна міняти в готових прикладах</summary>
    sealed class PresetValues
    {
        public int From = 9, To = 18, Battery = 20, NightFrom = 22, NightTo = 7;
        /// <summary>Дні робочих годин, як у браслета: 0 неділя … 6 субота</summary>
        public HashSet<int> Days = new HashSet<int> { 1, 2, 3, 4, 5 };
    }

    static class WeekDays
    {
        /// <summary>Порядок на екрані: з понеділка</summary>
        public static readonly int[] Order = { 1, 2, 3, 4, 5, 6, 0 };
        public static string Short(int d) => S.Get("wd_s" + Math.Max(0, Math.Min(6, d)));
        public static string Full(int d) => S.Get("wd_f" + Math.Max(0, Math.Min(6, d)));

        /// <summary>«Пн–Пт» для днів поспіль, інакше «Пн, Ср»</summary>
        public static string Text(ICollection<int> days)
        {
            var list = Order.Where(days.Contains).ToList();
            if (list.Count == 0) return "";
            int a = Array.IndexOf(Order, list[0]), b = Array.IndexOf(Order, list[list.Count - 1]);
            if (list.Count >= 3 && b - a == list.Count - 1) return Short(list[0]) + "–" + Short(list[list.Count - 1]);
            return string.Join(", ", list.Select(Short));
        }
    }

    static class ConditionalElement
    {
        /// <summary>Готові приклади (ключі для S.Get: cp_*, cpc_*, cpy_*, cpn_*, cpyt_*, cpnt_*)</summary>
        public static readonly string[] Presets = { "amPm", "dayNight", "sunEvent", "night", "workHours", "lowBattery", "charging", "noConnection", "weekday", "tempUnit", "stepGoal" };

        public static bool HasValues(string id) => id == "night" || id == "workHours" || id == "lowBattery";

        /// <summary>Налаштування → «Тестові функції (BETA)»</summary>
        public static Func<bool> EnabledFn = () => false;   // ставить MainWindow (Storage недоступний тестам редактора)
        public static bool Enabled => EnabledFn();

        public static bool IsCond(XNode n) => n != null && n.Tag == "Slot" && n.Str("type") == "condition";

        /// <summary>Листки умови (І): (джерело, операція, значення) — лише перевірене на Band 11</summary>
        public static Tuple<string, string, int>[] Leaves(string id, PresetValues v = null)
        {
            v = v ?? new PresetValues();
            switch (id)
            {
                case SunEvent.Id: return new[] { Tuple.Create("weatherCurrentSunSetHour", ">=", 0) };   // позначка; справжні умови пише SunEvent.Expand
                case "night": return new[] { Tuple.Create("timeHour", ">=", v.NightFrom) };   // справжні гілки дає Rules()
                case "amPm": return new[] { Tuple.Create("miscIsAM", "==", 1) };
                case "dayNight": return new[] { Tuple.Create("miscTimeSection", ">=", 1), Tuple.Create("miscTimeSection", "<", 7) };
                case "workHours": return new[] { Tuple.Create("timeHour", ">=", v.From), Tuple.Create("timeHour", "<", v.To) };
                case "lowBattery": return new[] { Tuple.Create("systemStatusBattery", "<", v.Battery) };
                case "charging": return new[] { Tuple.Create("systemStatusCharge", "==", 1) };
                case "weekday": return new[] { Tuple.Create("dateWeek", ">=", 1), Tuple.Create("dateWeek", "<=", 5) };
                case "stepGoal": return new[] { Tuple.Create("healthStepProgress", ">=", 100) };
                case "tempUnit": return new[] { Tuple.Create("weatherTemperatureUnit", "==", 0) };
                default: return new[] { Tuple.Create("systemStatusBluetooth", "==", 0) };   // noConnection
            }
        }

        /// <summary>Правило: «АБО» з груп, у кожній групі всі перевірки разом («І»)</summary>
        public static List<Tuple<string, string, int>[]> Rules(string id, PresetValues v = null)
        {
            v = v ?? new PresetValues();
            if (id == "night")
            {
                // через північ (22–7) — «АБО»: від 22 або до 7
                var from = Tuple.Create("timeHour", ">=", v.NightFrom);
                var to = Tuple.Create("timeHour", "<", v.NightTo);
                return v.NightFrom > v.NightTo ? new List<Tuple<string, string, int>[]> { new[] { from }, new[] { to } }
                    : new List<Tuple<string, string, int>[]> { new[] { from, to } };
            }
            if (id == "workHours")
            {
                var hours = Leaves(id, v);
                var days = v.Days.OrderBy(d => d).ToList();
                if (days.Count == 0 || days.Count >= 7) return new List<Tuple<string, string, int>[]> { hours };
                int a = days[0], b = days[days.Count - 1];
                if (days.Count == 1) return new List<Tuple<string, string, int>[]> { hours.Concat(new[] { Tuple.Create("dateWeek", "==", a) }).ToArray() };
                if (b - a == days.Count - 1)
                    return new List<Tuple<string, string, int>[]> { hours.Concat(new[] { Tuple.Create("dateWeek", ">=", a), Tuple.Create("dateWeek", "<=", b) }).ToArray() };
                return days.Select(d => hours.Concat(new[] { Tuple.Create("dateWeek", "==", d) }).ToArray()).ToList();
            }
            return new List<Tuple<string, string, int>[]> { Leaves(id, v) };
        }

        public static bool Possible(string id, PresetValues v)
            => id == "night" ? v.NightFrom != v.NightTo : id != "workHours" || (v.From < v.To && v.Days.Count > 0);

        public static List<Tuple<string, string, int>[]> ReadRule(XNode cond)
            => cond.All("Compare").Select(cmp => cmp.All("Param").Select(q =>
                Tuple.Create(q.Str("source") ?? "", q.Str("operators") ?? "==", int.TryParse(q.Str("value"), out var v) ? v : 0)).ToArray()).ToList();

        /// <summary>Замінює перевірки умови: по одному Compare на кожну гілку «АБО»</summary>
        public static void WriteRule(XNode cond, IEnumerable<Tuple<string, string, int>[]> rule)
        {
            cond.Kids.RemoveAll(k => !k.IsComment && k.Tag == "Compare");
            foreach (var group in rule)
            {
                var cmp = cond.Add("Compare");
                cmp.Set("logic_op", "and").Set("type", "data");
                foreach (var lf in group) cmp.Add("Param").Set("value", lf.Item3).Set("source", lf.Item1).Set("operators", lf.Item2);
            }
        }

        /// <summary>Який готовий приклад задає умову слота</summary>
        public static string PresetOf(FaceProject p, XNode slot)
        {
            var c = p.ResourceRef(slot.Str("condRef"));
            var id = c?.Str("preset");
            return id != null && Presets.Contains(id) ? id : null;
        }

        /// <summary>Чинні значення умови слота (для «Змінити»)</summary>
        public static PresetValues Values(FaceProject p, XNode slot)
        {
            var v = new PresetValues();
            var c = p.ResourceRef(slot.Str("condRef"));
            if (c == null) return v;
            var id = c.Str("preset");
            var days = new HashSet<int>();
            foreach (var group in ReadRule(c))
            {
                int lo = -1, hi = -1;
                foreach (var q in group)
                {
                    var key = q.Item1 + q.Item2;
                    if (key == "timeHour>=") { if (id == "night") v.NightFrom = q.Item3; else v.From = q.Item3; }
                    else if (key == "timeHour<") { if (id == "night") v.NightTo = q.Item3; else v.To = q.Item3; }
                    else if (key == "systemStatusBattery<") v.Battery = q.Item3;
                    else if (key == "dateWeek==") days.Add(q.Item3);
                    else if (key == "dateWeek>=") lo = q.Item3;
                    else if (key == "dateWeek<=") hi = q.Item3;
                }
                if (lo >= 0) for (int d = lo; d <= hi; d++) days.Add(d);
            }
            // робочі години без перевірки дня — щодня
            if (id == "workHours") v.Days = days.Count > 0 ? days : new HashSet<int>(Enumerable.Range(0, 7));
            return v;
        }

        /// <summary>Умова словами з вибраними значеннями</summary>
        public static string Describe(string id, PresetValues v)
        {
            if (id == "night") return S.Get("cpd_workHours", v.NightFrom, v.NightTo);
            if (id == "workHours")
                return v.Days.Count == 7 || v.Days.Count == 0 ? S.Get("cpd_workHours", v.From, v.To) : S.Get("cpd_workDays", WeekDays.Text(v.Days), v.From, v.To);
            return id == "lowBattery" ? S.Get("cpd_lowBattery", v.Battery) : S.Get("cpc_" + id);
        }

        /// <summary>Варіанти міняються місцями: той, що був «інакше», стає «умова вірна»</summary>
        public static void SwapVariants(XNode slot)
        {
            var items = slot.All("Item");
            if (items.Count != 2) return;
            string a = items[0].Str("ref"), b = items[1].Str("ref");
            if (a == null || b == null) return;
            items[0].Set("ref", b);
            items[1].Set("ref", a);
        }

        /// <summary>Прибирає з варіанта все (лишається прозора заглушка)</summary>
        public static void ClearVariant(FaceProject p, XNode w)
        {
            for (int i = w.All("Item").Count - 1; i >= 0; i--)
                if (!IsPlaceholder(w.All("Item")[i])) WidgetSlots.DeleteItem(p, w, i);
            WidgetSlots.Refit(p, w);
        }

        /// <summary>Вміст одного варіанта копіюється в інший (замість того, що там було)</summary>
        public static void CopyVariant(FaceProject p, XNode slot, int from)
        {
            var ws = WidgetSlots.Widgets(p, slot);
            if (ws.Count != 2 || from < 0 || from > 1) return;
            XNode src = ws[from], dst = ws[1 - from];
            var old = dst.All("Item").Select(i => i.Str("ref")).Where(r => r != null).ToList();
            dst.Kids.RemoveAll(k => !k.IsComment && k.Tag == "Item");
            foreach (var r in old) ElementFactory.Collect(p, r);
            foreach (var key in new[] { "flex_direction", "justify_content", "align_content", "align_items", "gap" })
            {
                var val = src.Str(key);
                if (val != null) dst.Set(key, val); else dst.Remove(key);
            }
            foreach (var it in src.All("Item"))
            {
                var c = it.Copy();
                var res = p.ResourceRef(it.Str("ref"));
                if (res != null) c.Set("ref", "@" + ElementFactory.Clone(p, res));
                dst.Kids.Add(c);
            }
            WidgetSlots.Refit(p, dst);
        }

        internal static RgbaImage LabelImage(string text) => Label(text);

        static RgbaImage Label(string text)
            => AssetFactory.LabelImage(new Generator(GenKind.Label) { Color = "#FFFFFF", FontSize = 22, Weight = 700, Style = "rounded", Text = text });

        static RgbaImage EmptyImage() => new RgbaImage(2, 2, new byte[16]);   // віджет без елементів на браслеті не перевірявся
        public static bool IsPlaceholder(XNode it) => (it.Str("ref") ?? "").StartsWith("@cond_empty");
        public static bool IsEmptyVariant(XNode w) => w.All("Item").All(IsPlaceholder);
        public static XNode EmptyVariant(FaceProject p, string title) => Variant(p, title, EmptyImage(), 2, 2, "cond_empty");

        internal static XNode Variant(FaceProject p, string title, RgbaImage img, int w, int h, string baseName = "cond_label")
        {
            var name = ElementFactory.AddImageResource(p, img, baseName);
            var wd = WidgetSlots.NewWidget(p, title, w, h);
            wd.Add("Item").Set("ref", "@" + name).Set("x", 0).Set("y", 0);
            return wd;
        }

        /// <summary>Додає елемент «Змінюється сам» по центру: умова, два варіанти й слот</summary>
        public static void Add(FaceProject p, string preset, int theme, int cx, int cy, PresetValues values = null)
        {
            if (preset == SunEvent.Id) { SunEvent.Add(p, theme, cx, cy); return; }
            var yes = EmptyVariant(p, S.Get("cpy_" + preset));
            var no = EmptyVariant(p, S.Get("cpn_" + preset));
            int w = 40, h = 40;
            var cond = new XNode("Condition");
            cond.Set("name", p.UniqueName("cond")).Set("logic_op", "or").Set("preset", preset);
            WriteRule(cond, Rules(preset, values));
            p.Resources.Kids.Add(cond);
            var cn = "@" + cond.Str("name");
            var slot = new XNode("Slot");
            slot.Set("name", p.UniqueName("slot")).Set("type", "condition").Set("condRef", cn);
            slot.Add("Item").Set("ref", "@" + yes.Str("name")).Set("condition", cn).Set("selectMethod", "inOrder");
            slot.Add("Item").Set("ref", "@" + no.Str("name"));
            p.Resources.Kids.Add(slot);
            ElementFactory.AddLayout(p, slot.Str("name"), theme, cx - w / 2, cy - h / 2);
        }

        /// <summary>Для Band 10 (умов там немає): слот-умова замінюється на свій другий («інакше») віджет, умова зникає.
        /// Працює на маніфесті збірки, живий проєкт не змінюється.</summary>
        public static void FlattenForBand10(MemoryStorage st)
        {
            if (!st.Files.TryGetValue("manifest.xml", out var xml)) return;
            var root = Xml.Parse(xml);
            var res = root?.First("Resources");
            if (res == null) return;
            var slots = res.Elements.Where(IsCond).ToList();
            if (slots.Count == 0) return;
            foreach (var s in slots)
            {
                var name = s.Str("name");
                // «Схід і захід» на Band 10 показує захід (перший варіант), решта умов — «інакше»
                var cond = res.Elements.FirstOrDefault(k => k.Tag == "Condition" && "@" + k.Str("name") == s.Str("condRef"));
                var items = s.All("Item");
                var dflt = (cond?.Str("preset") == SunEvent.Id ? items.FirstOrDefault() : items.LastOrDefault())?.Str("ref");
                if (name == null || dflt == null) continue;
                foreach (var th in root.All("Theme"))
                    foreach (var l in th.All("Layout").Where(l => l.Str("ref") == "@" + name)) l.Set("ref", dflt);
                var cr = s.Str("condRef");
                if (cr != null) res.Kids.RemoveAll(k => !k.IsComment && k.Tag == "Condition" && "@" + k.Str("name") == cr);
                res.Kids.Remove(s);
            }
            st.Files["manifest.xml"] = Xml.Print(root);
        }

        /// <summary>Кладе картинку у варіант (заглушку прибирає) і підганяє розмір слота</summary>
        public static void AddMark(FaceProject p, XNode w, RgbaImage img)
        {
            w.Kids.RemoveAll(k => !k.IsComment && k.Tag == "Item" && IsPlaceholder(k));
            var name = ElementFactory.AddImageResource(p, img, "mark");
            w.Add("Item").Set("ref", "@" + name).Set("x", 0).Set("y", 0);
            Refit(p, w);
        }

        /// <summary>Текст, який ввів сам користувач: білий напис картинкою</summary>
        public static void AddText(FaceProject p, XNode w, string text)
        {
            var t = (text ?? "").Trim();
            if (t.Length == 0) return;
            AddMark(p, w, Label(t));
        }

        public static void RemoveItem(FaceProject p, XNode w, XNode it)
        {
            w.Kids.Remove(it);
            if (w.All("Item").Count == 0)
            {
                var name = ElementFactory.AddImageResource(p, EmptyImage(), "cond_empty");
                w.Add("Item").Set("ref", "@" + name).Set("x", 0).Set("y", 0);
            }
            Refit(p, w);
        }

        static void Refit(FaceProject p, XNode w)
        {
            WidgetSlots.Fit(p, w);
            var s = WidgetSlots.SlotsOf(p, w).FirstOrDefault();
            var l = s == null ? null : p.Themes.SelectMany(t => t.All("Layout")).FirstOrDefault(x => x.Str("ref") == "@" + s.Str("name"));
            if (l != null) WidgetSlots.SetAutoSlot(p, WidgetSlots.Widgets(p, s), l);
        }

        /// <summary>Міняє правило слота на місці: варіанти лишаються. preset або custom</summary>
        public static void ReplaceRule(FaceProject p, XNode slot, string preset, CustomRule custom, PresetValues values = null)
        {
            var c = p.ResourceRef(slot.Str("condRef"));
            if (c == null) return;
            var rule = preset != null ? Rules(preset, values) : custom?.Rules();
            if (rule == null || rule.Count == 0 || rule.Any(g => g.Length == 0)) return;
            // назви варіантів ідуть за правилом; перейменовані вручну не чіпаються
            var old = c.Str("preset");
            var known = old != null && Presets.Contains(old);
            var was = new[] { known ? S.Get("cpy_" + old) : S.Get("crWhenYes"), known ? S.Get("cpn_" + old) : S.Get("crOtherwise") };
            var now = new[] { preset != null ? S.Get("cpy_" + preset) : S.Get("crWhenYes"), preset != null ? S.Get("cpn_" + preset) : S.Get("crOtherwise") };
            var ws = WidgetSlots.Widgets(p, slot);
            for (int i = 0; i < 2 && i < ws.Count; i++)
                if (ws[i].Str("widgetName") == was[i]) ws[i].Set("widgetName", now[i]);
            WriteRule(c, rule);
            c.Set("preset", preset ?? "custom");
        }
    }
}
