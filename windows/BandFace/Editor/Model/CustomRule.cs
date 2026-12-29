// SPDX-License-Identifier: LicenseRef-BandFace
// «Змінюється сам» (BETA): власні правила й опис умови словами. Окремий файл: видалення функції = видалити файл
// (і Views/CustomRuleWindow.cs) та рядок «Свої правила» у EditorView.xaml.cs. Лише перевірене на Band 11:
// ==, >=, <, <=; до 4 перевірок разом (І) у варіанті й до 6 варіантів (АБО).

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

        /// <summary>Межі, перевірені на Band 11</summary>
        public const int MaxChecks = 4, MaxGroups = 6;

        /// <summary>Одна перевірка «джерело — операція — значення»</summary>
        public sealed class Check
        {
            public string Source = "timeHour", Op = ">=";
            public int Value = 9;
            public bool Passes(int v) => Op == "==" ? v == Value : Op == ">=" ? v >= Value : Op == "<" ? v < Value : v <= Value;
        }

        /// <summary>Варіанти («АБО»), у кожному — перевірки, що мають збігтись усі («І»)</summary>
        public readonly List<List<Check>> Groups = new List<List<Check>>();

        public static CustomRule New() { var r = new CustomRule(); r.Groups.Add(new List<Check> { new Check() }); return r; }

        /// <summary>Чи в кожному варіанті для кожного джерела є значення, що проходить усі його перевірки</summary>
        public bool IsPossible => Groups.Count > 0 && Groups.All(g => g.GroupBy(c => c.Source)
            .All(s => Enumerable.Range(0, Max(s.Key) + 1).Any(v => s.All(c => c.Passes(v)))));

        /// <summary>Чинне правило слота, якщо його можна показати у вікні</summary>
        public static CustomRule From(FaceProject p, XNode slot)
        {
            var c = p.ResourceRef(slot.Str("condRef"));
            if (c == null || c.Str("raw") != null) return null;
            var rule = ConditionalElement.ReadRule(c);
            if (rule.Count < 1 || rule.Count > MaxGroups) return null;
            if (rule.Any(g => g.Length < 1 || g.Length > MaxChecks || g.Any(x => !Sources.Contains(x.Item1) || !Ops.Contains(x.Item2)))) return null;
            var r = new CustomRule();
            foreach (var g in rule) r.Groups.Add(g.Select(x => new Check { Source = x.Item1, Op = x.Item2, Value = x.Item3 }).ToList());
            return r;
        }

        public List<Tuple<string, string, int>[]> Rules()
            => Groups.Select(g => g.Select(c => Tuple.Create(c.Source, c.Op, c.Value)).ToArray()).ToList();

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
            string Value(Tuple<string, string, int> x) => x.Item1 == "dateWeek" ? WeekDays.Full(x.Item3) : x.Item3.ToString();
            var s = SourceTitle(l[0].Item1) + " " + OpTitle(l[0].Item2) + " " + Value(l[0]);
            var last = l[0].Item1;
            foreach (var x in l.Skip(1))
            {
                s += " " + S.Get("crAnd") + " " + (x.Item1 == last ? "" : SourceTitle(x.Item1) + " ") + OpTitle(x.Item2) + " " + Value(x);
                last = x.Item1;
            }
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
            ConditionalElement.WriteRule(cond, r.Rules());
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
