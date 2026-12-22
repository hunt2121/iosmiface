// SPDX-License-Identifier: MIT
// «Змінюється сам» (BETA, лише Band 11): слот-умова. Браслет сам показує один із двох віджетів за умовою (AM/PM, заряд…).
// У маніфесті це <Condition> (гілки АБО з листками І) і <Slot type="condition">; перший віджет — «умова вірна», другий — «інакше».
// Лише умови, перевірені на Band 11: операції ==, >=, <, <=; не більше двох листків в одній умові, джерело в умові одне;
// вкладення умов у віджети не робимо (на браслеті не показується).

using System;
using System.Linq;
using BandFace.Faces;

namespace BandFace.Creator
{
    /// <summary>Значення, які можна міняти в готових прикладах</summary>
    sealed class PresetValues
    {
        public int From = 9, To = 18, Battery = 20;
    }

    static class ConditionalElement
    {
        /// <summary>Готові приклади (ключі для S.Get: cp_*, cpc_*, cpy_*, cpn_*, cpyt_*, cpnt_*)</summary>
        public static readonly string[] Presets = { "amPm", "dayNight", "sunEvent", "workHours", "lowBattery", "charging", "noConnection", "weekday", "tempUnit", "stepGoal" };

        public static bool HasValues(string id) => id == "workHours" || id == "lowBattery";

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
            var cmp = p.ResourceRef(slot.Str("condRef"))?.All("Compare").FirstOrDefault();
            if (cmp == null) return v;
            foreach (var q in cmp.All("Param"))
            {
                var key = (q.Str("source") ?? "") + (q.Str("operators") ?? "");
                if (key == "timeHour>=") v.From = q.Int("value");
                else if (key == "timeHour<") v.To = q.Int("value");
                else if (key == "systemStatusBattery<") v.Battery = q.Int("value");
            }
            return v;
        }

        /// <summary>Умова словами з вибраними значеннями</summary>
        public static string Describe(string id, PresetValues v)
            => id == "workHours" ? S.Get("cpd_workHours", v.From, v.To) : id == "lowBattery" ? S.Get("cpd_lowBattery", v.Battery) : S.Get("cpc_" + id);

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
            var cmp = cond.Add("Compare");
            cmp.Set("logic_op", "and").Set("type", "data");
            foreach (var lf in Leaves(preset, values)) cmp.Add("Param").Set("value", lf.Item3).Set("source", lf.Item1).Set("operators", lf.Item2);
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
            var leaves = preset != null ? Leaves(preset, values) : custom?.Leaves().ToArray();
            if (leaves == null || leaves.Length == 0) return;
            // назви варіантів ідуть за правилом; перейменовані вручну не чіпаються
            var old = c.Str("preset");
            var known = old != null && Presets.Contains(old);
            var was = new[] { known ? S.Get("cpy_" + old) : S.Get("crWhenYes"), known ? S.Get("cpn_" + old) : S.Get("crOtherwise") };
            var now = new[] { preset != null ? S.Get("cpy_" + preset) : S.Get("crWhenYes"), preset != null ? S.Get("cpn_" + preset) : S.Get("crOtherwise") };
            var ws = WidgetSlots.Widgets(p, slot);
            for (int i = 0; i < 2 && i < ws.Count; i++)
                if (ws[i].Str("widgetName") == was[i]) ws[i].Set("widgetName", now[i]);
            c.Kids.RemoveAll(k => !k.IsComment && k.Tag == "Compare");
            var cmp = c.Add("Compare");
            cmp.Set("logic_op", "and").Set("type", "data");
            foreach (var lf in leaves) cmp.Add("Param").Set("value", lf.Item3).Set("source", lf.Item1).Set("operators", lf.Item2);
            c.Set("preset", preset ?? "custom");
        }
    }
}
