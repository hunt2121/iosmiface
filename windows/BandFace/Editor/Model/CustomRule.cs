// SPDX-License-Identifier: MIT
// «Змінюється сам» (BETA): власні правила й опис умови словами. Окремий файл: видалення функції = видалити файл
// (і Views/CustomRuleWindow.cs) та рядок «Свої правила» у EditorView.xaml.cs. Лише перевірене на Band 11:
// ==, >=, <, <=; одне джерело, до двох перевірок (І).

using System;
using System.Collections.Generic;
using System.Linq;
using BandFace.Faces;

namespace BandFace.Creator
{
    sealed class CustomRule
    {
        public static readonly string[] Sources = { "timeHour", "miscTimeSection", "dateWeek", "systemStatusBattery", "healthStepProgress" };
        public static readonly string[] Ops = { "==", ">=", "<", "<=" };
        public static string SourceTitle(string s) => Sources.Contains(s) ? S.Get("crs_" + s) : s;
        public static string OpTitle(string op) => S.Get("cro_" + (op == "==" ? "eq" : op == ">=" ? "ge" : op == "<" ? "lt" : "le"));
        public static int Max(string s) => s == "timeHour" ? 23 : s == "miscTimeSection" ? 8 : s == "dateWeek" ? 6 : 100;
        public static string Hint(string s) => s == "miscTimeSection" ? S.Get("crh_section") : s == "dateWeek" ? S.Get("crh_week") : null;

        public string Source = "timeHour", Op1 = ">=", Op2 = "<";
        public int Val1 = 9, Val2 = 18;
        public bool UseSecond;

        /// <summary>Чи є хоч одне значення, що проходить обидві перевірки</summary>
        public bool IsPossible => Enumerable.Range(0, Max(Source) + 1).Any(v => Ok(v, Op1, Val1) && (!UseSecond || Ok(v, Op2, Val2)));
        static bool Ok(int v, string op, int x) => op == "==" ? v == x : op == ">=" ? v >= x : op == "<" ? v < x : v <= x;

        /// <summary>Чинне правило слота, якщо його можна показати у вікні: одне джерело, одна-дві перевірки</summary>
        public static CustomRule From(FaceProject p, XNode slot)
        {
            var c = p.ResourceRef(slot.Str("condRef"));
            if (c == null || c.Str("raw") != null || c.All("Compare").Count != 1) return null;
            var q = c.All("Compare")[0].All("Param");
            if (q.Count < 1 || q.Count > 2) return null;
            var src = q[0].Str("source");
            if (!Sources.Contains(src) || q.Any(x => x.Str("source") != src)) return null;
            var r = new CustomRule { Source = src, Op1 = q[0].Str("operators") ?? "==", Val1 = q[0].Int("value") };
            if (q.Count == 2) { r.UseSecond = true; r.Op2 = q[1].Str("operators") ?? "=="; r.Val2 = q[1].Int("value"); }
            return r;
        }

        public IEnumerable<Tuple<string, string, int>> Leaves()
        {
            yield return Tuple.Create(Source, Op1, Val1);
            if (UseSecond) yield return Tuple.Create(Source, Op2, Val2);
        }

        /// <summary>«Година не менше 9 і менше ніж 18»</summary>
        public static string Sentence(IEnumerable<Tuple<string, string, int>> leaves)
        {
            var l = leaves.ToList();
            if (l.Count == 0) return "";
            // прапорці браслета (так/ні) — словами, без технічних назв
            if (l.Count == 1 && l[0].Item2 == "==")
            {
                var key = Flag(l[0].Item1, l[0].Item3);
                if (key != null) return S.Get(key);
            }
            var s = SourceTitle(l[0].Item1) + " " + OpTitle(l[0].Item2) + " " + l[0].Item3;
            foreach (var x in l.Skip(1)) s += " " + S.Get("crAnd") + " " + OpTitle(x.Item2) + " " + x.Item3;
            return s;
        }

        static string Flag(string source, int v)
        {
            if (v != 0 && v != 1) return null;
            switch (source)
            {
                case "miscIsAM": return v == 1 ? "crfAm" : "crfPm";
                case "systemStatusCharge": return v == 1 ? "crfCharging" : "crfNotCharging";
                case "systemStatusBluetooth": return v == 1 ? "crfPhone" : "crfNoPhone";
                case "weatherTemperatureUnit": return v == 0 ? "crfC" : "crfF";
                default: return null;
            }
        }

        /// <summary>Правило слота словами; viewOnly — складне (чуже) правило, яке редактор не змінює</summary>
        public static string RuleText(FaceProject p, XNode slot, out bool viewOnly)
        {
            viewOnly = false;
            var c = p.ResourceRef(slot.Str("condRef"));
            if (c == null) return null;
            if (c.Str("raw") != null) { viewOnly = true; return S.Get("crComplex"); }
            var parts = c.All("Compare").Select(cmp => Sentence(cmp.All("Param").Select(q =>
                Tuple.Create(q.Str("source") ?? "", q.Str("operators") ?? "==", int.TryParse(q.Str("value"), out var iv) ? iv : 0))));
            return string.Join(" " + S.Get("crOr") + " ", parts);
        }

        public static void Add(FaceProject p, CustomRule r, int theme, int cx, int cy)
        {
            var yes = ConditionalElement.EmptyVariant(p, S.Get("crWhenYes"));
            var no = ConditionalElement.EmptyVariant(p, S.Get("crOtherwise"));
            int w = 40, h = 40;
            var cond = new XNode("Condition");
            cond.Set("name", p.UniqueName("cond")).Set("logic_op", "or").Set("preset", "custom");
            var cmp = cond.Add("Compare");
            cmp.Set("logic_op", "and").Set("type", "data");
            foreach (var lf in r.Leaves()) cmp.Add("Param").Set("value", lf.Item3).Set("source", lf.Item1).Set("operators", lf.Item2);
            p.Resources.Kids.Add(cond);
            var cn = "@" + cond.Str("name");
            var slot = new XNode("Slot");
            slot.Set("name", p.UniqueName("slot")).Set("type", "condition").Set("condRef", cn);
            slot.Add("Item").Set("ref", "@" + yes.Str("name")).Set("condition", cn).Set("selectMethod", "inOrder");
            slot.Add("Item").Set("ref", "@" + no.Str("name"));
            p.Resources.Kids.Add(slot);
            ElementFactory.AddLayout(p, slot.Str("name"), theme, cx - w / 2, cy - h / 2);
        }
    }
}
