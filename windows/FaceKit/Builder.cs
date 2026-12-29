// SPDX-License-Identifier: LicenseRef-BandFace
// Збирання manifest.xml + ресурсів → .bin (порт WatchfaceCompiler 0.9.8: читач маніфесту, фабрика,
// обхід залежностей, серіалізатор).

using System;
using System.Collections.Generic;
using System.Linq;

namespace BandFace.Faces
{
    public sealed class FaceBuilder
    {
        internal readonly IFaceStorage Storage;
        internal readonly FaceCompilerOptions Options;
        internal readonly FaceCompilerLog Log;
        internal bool Quirks => Options.ExeQuirks;
        /// <summary>exeFlavor="2" (з розпакованого циферблата новішого exe): довжина ImageArray = сума кадрів, ImageValues без «прозорості»</summary>
        internal bool NewFlavor;
        byte[] headerTr; internal bool Ext; int Esz = 0xA0, FO = 0x9C, NO = 0x58;

        byte[] header = new byte[0xA8];
        internal List<uint> Colors = new List<uint>();
        readonly SortedDictionary<uint, string> registry = new SortedDictionary<uint, string>();
        readonly Dictionary<string, uint> byName = new Dictionary<string, uint>();
        readonly HashSet<uint> usedIds = new HashSet<uint>();
        readonly Dictionary<int, uint> counters = new Dictionary<int, uint>();
        readonly Dictionary<int, List<BuildItem>> lists = new Dictionary<int, List<BuildItem>>();
        readonly List<BuildTheme> themes = new List<BuildTheme>();

        public FaceBuilder(IFaceStorage storage, FaceCompilerOptions options = null, FaceCompilerLog log = null)
        {
            Storage = storage; Options = options ?? new FaceCompilerOptions(); Log = log ?? new FaceCompilerLog();
        }

        int NT => Ext ? 12 : 10;
        List<BuildItem> ListOf(int t) => lists.TryGetValue(t, out var l) ? l : null;

        // MARK: Реєстр імен

        /// <summary>LOOKUP_ID: "" → 0; перший символ відкидається без перевірки.</summary>
        internal uint Lookup(byte[] r, int want)
        {
            if (r.Length == 0) return 0;
            var key = Bytes.Str(r.Slice(1, r.Length - 1));
            if (!byName.TryGetValue(key, out var id)) throw new FaceCompilerException("Unknown resource with name=" + key);
            if (want != -1 && (int)(id >> 24) != want) throw new FaceCompilerException(key + " is not allowed to reference somewhere");
            return id;
        }

        /// <summary>Призначення id.</summary>
        uint Assign(BuildItem it)
        {
            int t = it.Type;
            if (it.PreId != null)
            {
                // оригінальний номер із імені «Тип_тема_номер» (розпакований циферблат): лишається як є
                uint pid = (uint)t << 24 | it.PreId.Value;
                if (byName.TryGetValue(it.Name, out var f0)) { uint fid0 = (uint)t << 24 | (f0 & 0x7FFFF); usedIds.Add(fid0); return fid0; }
                usedIds.Add(pid);
                if (!registry.ContainsKey(pid)) registry[pid] = it.Name;
                byName[it.Name] = pid;
                return pid;
            }
            if (t != 0 && byName.TryGetValue(it.Name, out var found))
            {
                uint fid = (uint)t << 24 | (found & 0x7FFFF);
                if (usedIds.Contains(fid)) Log.Warn("Found another element with same name: " + it.Name); else usedIds.Add(fid);
                return fid;
            }
            counters.TryGetValue(t, out var n);
            counters[t] = unchecked(n + 1);
            uint id = (uint)t << 24 | n;
            if (!registry.ContainsKey(id))
            {
                registry[id] = it.Name;
                if (byName.TryGetValue(it.Name, out var cur)) { if (id < cur) byName[it.Name] = id; }
                else byName[it.Name] = id;
            }
            return id;
        }

        // MARK: Обхід залежностей теми

        /// <summary>Ресурс за номером: спершу з тієї самої теми (номери діють у межах теми), потім без прив'язки до теми, потім будь-який.</summary>
        BuildItem FindDep(int ty, uint realId, int theme)
        {
            var l = ListOf(ty);
            if (l == null) return null;
            BuildItem any = null, free = null;
            foreach (var x in l)
            {
                if (x.RealId != realId) continue;
                if (x.NameTheme == theme) return x;
                if (x.NameTheme == null && free == null) free = x;
                if (any == null) any = x;
            }
            return free ?? any;
        }

        void Walk(BuildTheme ti, BuildItem it)
        {
            foreach (var dep in it.Deps())
            {
                int ty = (int)(dep >> 24);
                if (ty >= 12 || (ty >= 10 && !Ext)) throw new FaceCompilerException("Unknown resource with uid=" + dep.ToString("x"));
                var g = FindDep(ty, dep, ti.Index);
                if (!ti.Tables[ty].Any(x => x.RealId == dep))
                {
                    if (g == null) throw new FaceCompilerException("Unknown resource with uid=" + dep.ToString("x"));
                    ti.Tables[ty].Add(g);
                    Walk(ti, g);
                }
            }
            if (it.Type == 2 || it.Type == 3)
            {
                foreach (var c in ti.ColorGroups)
                {
                    if (c == 0) continue;
                    uint nid = (uint)it.Type << 24 | (c & 0xFF) << 19 | (it.Id & 0x7FFFF);
                    var g = FindDep(it.Type, nid, ti.Index);
                    if (g != null) ti.Tables[it.Type].Add(g);
                    else if (Options.ColorCopies) ti.Tables[it.Type].Add(it.Clone((byte)(c & 0xFF)));
                }
            }
        }

        static uint Get32(byte[] a, int o) => a.U32(o);

        // MARK: Читання маніфесту

        void Load()
        {
            Log.Info("Reading manifest.xml...");
            var data = Storage.Read("manifest.xml");
            if (data == null) throw new FaceCompilerException("Error opening manifest.xml! Aborting...");
            XNode w;
            try { w = Xml.Parse(data); }
            catch (XmlParseException e) { throw new FaceCompilerException("Error opening manifest.xml: " + e.Message); }
            if (w == null || w.Tag != "Watchface") throw new FaceCompilerException("Watchface should have id parameter!");
            header = new byte[0xA8];
            Bytes.Put32(header, 0, 0x1234A55A); Bytes.Put32(header, 4, 0x10000); Bytes.Put32(header, 8, 0x10000); Bytes.Put32(header, 0x10, 0x800);
            Colors = new List<uint>();
            if (w.Has("recolorTable")) Colors.AddRange(Num.ParseColorList(w.Raw("recolorTable")));
            int recolorCount = Colors.Count;
            header[0x1D] = (byte)recolorCount;
            if (w.Has("colorGroupTable")) Colors.AddRange(Num.ParseColorList(w.Raw("colorGroupTable")));
            // u32@0x18 — лише кольори colorGroupTable (в офіційному Gallery з recolorTable з 3 кольорів тут 0)
            Bytes.Put32(header, 0x18, (uint)(Colors.Count - recolorCount));
            // u32@8: з оригіналу (розпакувальник пише hdr8, якщо воно не 0x10000), для нових циферблатів — 0x10000
            NewFlavor = w.Str("exeFlavor") == "2";
            if (w.Has("hdr14")) { var h14 = Num.ToInt(w.Raw("hdr14")); if (h14 != null) Bytes.Put32(header, 0x14, (uint)h14.Value); }
            if (w.Has("hdr8")) { var h8 = Num.ToInt(w.Raw("hdr8")); if (h8 != null) Bytes.Put32(header, 8, (uint)h8.Value); }
            if (w.Has("hdr4")) { var h4 = Num.ToInt(w.Raw("hdr4")); if (h4 != null && h4.Value != 0) Bytes.Put32(header, 4, (uint)h4.Value); }
            if (w.Has("hdr10")) { var h10 = Num.ToInt(w.Raw("hdr10")); if (h10 != null) Bytes.Put32(header, 0x10, (uint)h10.Value); }
            Ext = (Get32(header, 4) & 0xFFFF) >= 3; Esz = Ext ? 0xB0 : 0xA0; FO = Ext ? 0xAC : 0x9C; NO = Ext ? 0x68 : 0x58;
            registry.Clear(); byName.Clear(); usedIds.Clear(); counters.Clear(); lists.Clear(); themes.Clear();
            var res = w.First("Resources");
            if (res != null)
            {
                var created = new List<BuildItem>();
                int listNo = 0;
                foreach (var e in res.Elements)
                {
                    var it = BuildItem.Create(this, e);
                    it.ListIndex = listNo++;
                    BuildItem.ParseSchemeName(it);
                    if (!lists.ContainsKey(it.Type)) lists[it.Type] = new List<BuildItem>();
                    lists[it.Type].Add(it);
                    created.Add(it);
                }
                // перший прохід: ресурси з оригінальними номерами; другий: решта (нові) — номер = найбільший збережений у цьому типі + 1
                foreach (var it in created) if (it.PreId != null) it.Id = Assign(it);
                foreach (var g in created.Where(x => x.PreId != null).GroupBy(x => x.Type))
                    counters[g.Key] = g.Max(x => x.PreId.Value & 0x7FFFF) + 1;
                foreach (var it in created) if (it.PreId == null) it.Id = Assign(it);
            }
            var themeEls = w.All("Theme");
            if (themeEls.Count == 0) throw new FaceCompilerException("No themes found in watchface!");
            for (int t = 0; t < themeEls.Count; t++)
            {
                var te = themeEls[t];
                var ti = new BuildTheme { Index = t };
                Bytes.Put32(ti.Entry, 0, Num.ParseColor(te.Raw("bgColor")));
                if (te.Str("type") == "AOD")
                {
                    Bytes.Put32(ti.Entry, FO, (Get32(ti.Entry, FO) & ~2u) | 1); header[0x1E] |= 4;
                }
                var cgt = te.Raw("colorGroupTable");
                if (cgt == null && !Quirks) cgt = te.Raw("colorGroup");   // виправлення: exe пише «colorGroup», а читає «colorGroupTable»
                if (cgt != null)
                {
                    foreach (var c in Num.ParseColorList(cgt))
                    {
                        int i = Colors.IndexOf(c);
                        if (i < 0) throw new FaceCompilerException("Color #" + Num.HexUpper(c, 6) + " is not specified in Watchface colorGroupTable!");
                        ti.ColorGroups.Add((uint)i);
                    }
                    Bytes.Put32(ti.Entry, FO, (Get32(ti.Entry, FO) & ~0x3FCu) | ((uint)(ti.ColorGroups.Count * 4) & 0x3FC));
                }
                // назва стилю — C-рядок UTF-8 у записі теми за +0x58 (до 64 байтів, обрізка по межі символа);
                // порожня: «AOD» для AOD-теми, «Style N» для нормальної
                var nm = te.Raw("name");
                if (nm != null && nm.Length > 0 && nm[0] == 0x40) throw new FaceCompilerException("translations in theme headers are not supported yet");
                if (nm == null || nm.Length == 0)
                    nm = Bytes.Utf8(te.Str("type") == "AOD" ? "AOD" : "Style " + (themeEls.Take(t + 1).Count(x => x.Str("type") != "AOD")));
                int nl = Math.Min(nm.Length, 0x40);
                while (nl < nm.Length && nl > 0 && (nm[nl] & 0xC0) == 0x80) nl--;   // не різати посеред символа
                for (int i = 0; i < nl; i++) ti.Entry[NO + i] = nm[i];
                var pv = te.Raw("preview");
                // превʼю — лише в першої нормальної теми; в інших і в AOD браслет генерує його сам
                if (pv != null && t == themeEls.FindIndex(x => x.Str("type") != "AOD"))
                {
                    if (pv.Length == 0 || pv[0] != 0x40) throw new FaceCompilerException("theme preview should be a reference, starts with @. Got: " + Bytes.Str(pv));
                    var key = Bytes.Str(pv.Slice(1, pv.Length - 1));
                    var g = ListOf(2)?.FirstOrDefault(x => x.Name == key);
                    if (g == null) throw new FaceCompilerException("Reference to theme " + t + " preview (" + Bytes.Str(pv) + ") not resolved!");
                    ti.Preview = g;
                }
                themes.Add(ti); header[0x1C] = (byte)themes.Count;
                uint layoutNo = 0;                   // номери Layout — по темі, з 0 (як в оригіналах)
                foreach (var le in te.All("Layout"))
                {
                    var it = new BuildItem(this, le, 0) { Theme = t };
                    it.Name = it.DefaultName(t);      // «Layout_t_0» (id ще не призначено)
                    it.ListIndex = (int)layoutNo; it.Id = layoutNo++;
                    uint lid = (uint)0 << 24 | it.Id;
                    if (!registry.ContainsKey(lid)) { registry[lid] = it.Name; if (!byName.ContainsKey(it.Name) || lid < byName[it.Name]) byName[it.Name] = lid; }
                    ti.Tables[0].Add(it);
                    Walk(ti, it);
                }
                // ресурси розпакованого циферблата лишаються в темі, з якої вони прийшли (ім'я «Тип_тема_номер»), навіть без посилань:
                // їх вибирає браслет (варіанти x000/x080/x100) — «невикористані» не видаляємо
                bool isAodTheme = (Get32(ti.Entry, FO) & 3) != 0;
                for (int ty = 2; ty < NT; ty++)
                {
                    var l = ListOf(ty);
                    if (l == null) continue;
                    foreach (var x in l)
                    {
                        bool mine = ty == 5 ? (x.NameTheme == null ? !isAodTheme : x.NameTheme == t) : x.NameTheme == t;
                        if (mine && !ti.Tables[ty].Contains(x)) ti.Tables[ty].Add(x);
                    }
                }
                // записи таблиць — у порядку маніфесту (розпакувальник пише їх у порядку таблиць оригіналу)
                for (int ty = 0; ty < NT; ty++)
                {
                    var sorted = ti.Tables[ty].OrderBy(x => x.ListIndex).ThenBy(x => x.ColorGroup).ToList();
                    ti.Tables[ty].Clear(); ti.Tables[ty].AddRange(sorted);
                }
            }
            var wid = w.Raw("id");
            if (wid == null) throw new FaceCompilerException("Watchface should have id parameter!");
            // у циферблатах інших авторів ID буває різної довжини; у заголовку під нього є 0x40 байтів
            if (wid.Length == 0 || wid.Length > 63) throw new FaceCompilerException("Watchface id must be 1 to 63 digits long!");
            if (!wid.All(c => c >= 0x30 && c <= 0x39)) throw new FaceCompilerException("Watchface id must use digits only!");
            for (int i = 0; i < wid.Length; i++) header[0x28 + i] = wid[i];
            var name = w.Raw("name") ?? new byte[0];
            headerTr = null;
            if (name.Length > 0 && name[0] == 0x40)
            {
                // назва-переклад (Band 11): у заголовку 0xFFFFFFFF, номер перекладу й за +0x74/+0x78 блок мов (з дочірнього елемента HeaderName)
                var digits = new string(Bytes.Str(name).Where(char.IsDigit).ToArray());
                uint.TryParse(digits, out var trId);
                var hn = w.First("HeaderName");
                if (hn != null)
                {
                    var strs = new byte[FaceTables.Languages.Length][];
                    for (int i = 0; i < strs.Length; i++) strs[i] = new byte[0];
                    foreach (var c in hn.All("Item"))
                    {
                        int li = Array.IndexOf(FaceTables.Languages, c.Str("language"));
                        if (li >= 0) strs[li] = c.Raw("str") ?? new byte[0];
                    }
                    var bw = new ByteWriter(); var lens = new ByteWriter(); var body = new List<byte>(); ulong mask = 0;
                    // як в офіційних файлах: у масці всі 33 мови, порожні мають довжину 0
                    for (int i = 0; i < 33; i++)
                    {
                        var sv = i < strs.Length ? strs[i] : new byte[0];
                        mask |= 1UL << i; lens.U32(sv.Length); body.AddRange(sv);
                    }
                    bw.U64(mask); bw.Buf.AddRange(lens.Buf); bw.Buf.AddRange(body);
                    headerTr = bw.Buf.ToArray();
                    Bytes.Put32(header, 0x68, 0xFFFFFFFF); Bytes.Put32(header, 0x6C, trId);
                    name = new byte[0];
                }
                else { Log.Warn("Watchface name is a translation without HeaderName: name left empty"); name = new byte[0]; }
            }
            for (int i = 0; i < name.Length && i < 0x40; i++) header[0x68 + i] = name[i];
            int anyAOD = (header[0x1E] >> 2) & 1;
            bool slots = themes.Any(x => x.Tables[8].Any(y => !y.IsCondSlot));
            int fl = header[0x1E] & ~2;
            if (themes.Count - anyAOD > 1 || slots || Colors.Count > 0) fl |= 2;
            if (w.Has("hdr1e")) { var h1e = Num.ToInt(w.Raw("hdr1e")); if (h1e != null) fl |= h1e.Value & 2; }   // біт 2 з оригіналу (прапорець вибору стилів/віджетів)
            header[0x1E] = (byte)fl;
        }

        // MARK: Серіалізація

        public byte[] Build()
        {
            Log.Info("Packing from project directory");
            Load();
            int off = 0xA8 + 4 * Colors.Count + themes.Sum(x => Esz + 4 * x.ColorGroups.Count);
            foreach (var ti in themes)
                for (int ty = 0; ty < NT; ty++)
                {
                    Bytes.Put32(ti.Entry, 8 + 8 * ty, (uint)ti.Tables[ty].Count); Bytes.Put32(ti.Entry, 12 + 8 * ty, (uint)off);
                    off += 16 * ti.Tables[ty].Count;
                }
            var blobs = new List<byte[]>();
            // однакові за байтами блоки пишуться один раз на весь файл (усі теми й стилі, normal і AOD);
            // записи (id, довжина) лишаються всі, зміщення вказує на спільний блок. Layout (0) — свій у кожній темі; превʼю не ділиться.
            var shared = new Dictionary<byte[], int>(new BlobEq());
            var own = themes.Select(_ => new Dictionary<byte[], int>(new BlobEq())).ToList();      // Layout — за темою
            int Place(int t, int ty, byte[] d)
            {
                var dict = ty == 0 ? own[t] : shared;
                if (dict.TryGetValue(d, out var at)) return at;
                dict[d] = off; blobs.Add(d);
                int r = off; off += d.Length; return r;
            }
            // превʼю теми — окремо, не ділиться
            int PlaceUnique(byte[] d) { blobs.Add(d); int r = off; off += d.Length; return r; }
            // порядок блоків у файлі, як в оригінальних циферблатах: за типом (0..9), усередині — за темою;
            // превʼю тем — на місці типу 1
            var ser = themes.Select(ti => Enumerable.Range(0, NT).Select(ty => ti.Tables[ty].Select(it => it.Serialize()).ToList()).ToArray()).ToArray();
            var at = themes.Select(ti => Enumerable.Range(0, NT).Select(ty => new int[ti.Tables[ty].Count]).ToArray()).ToArray();
            bool hasCond = themes.Any(x => x.Tables[10].Count > 0);
            // порядок груп даних: з умовами (контейнер v9) — …7, 10, 9, 8; інакше за зростанням
            var order = hasCond ? new[] { 0, 1, 2, 3, 4, 5, 6, 7, 10, 9, 8, 11 } : Enumerable.Range(0, NT).ToArray();
            foreach (int ty in order)
            {
                if (ty == 1)
                    for (int t = 0; t < themes.Count; t++)
                        if (themes[t].Preview != null)
                            Bytes.Put32(themes[t].Entry, 4, (uint)PlaceUnique(themes[t].Preview.Serialize()));
                for (int t = 0; t < themes.Count; t++)
                    for (int i = 0; i < ser[t][ty].Count; i++)
                        at[t][ty][i] = Place(t, ty, ser[t][ty][i]);
            }
            Bytes.Put32(header, 0x20, Get32(themes[0].Entry, 4));
            var recs = new ByteWriter();
            for (int t = 0; t < themes.Count; t++)
                for (int ty = 0; ty < NT; ty++)
                    for (int i = 0; i < themes[t].Tables[ty].Count; i++)
                    {
                        recs.U32(themes[t].Tables[ty][i].RealId); recs.U32(0); recs.U32(at[t][ty][i]); recs.U32(ser[t][ty][i].Length);
                    }
            if (headerTr != null)
            {
                Bytes.Put32(header, 0x74, (uint)off); Bytes.Put32(header, 0x78, (uint)headerTr.Length);
                blobs.Add(headerTr); off += headerTr.Length;
            }
            var o = new List<byte>(off);
            o.AddRange(header);
            foreach (var c in Colors) o.AddRange(Bytes.Le32(c));
            foreach (var ti in themes) { o.AddRange(ti.Entry.Take(Esz)); foreach (var c in ti.ColorGroups) o.AddRange(Bytes.Le32(c)); }
            o.AddRange(recs.Buf);
            foreach (var bl in blobs) o.AddRange(bl);
            Log.Info("Saved");
            return o.ToArray();
        }
    }

    /// <summary>Порівняння блоків даних за вмістом</summary>
    sealed class BlobEq : IEqualityComparer<byte[]>
    {
        public bool Equals(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
        public int GetHashCode(byte[] a)
        {
            unchecked
            {
                int h = (int)2166136261;
                for (int i = 0; i < a.Length; i += Math.Max(1, a.Length / 64)) h = (h ^ a[i]) * 16777619;
                return h ^ a.Length;
            }
        }
    }

    sealed class BuildTheme
    {
        public readonly byte[] Entry = new byte[0xB0];
        public readonly List<BuildItem>[] Tables = Enumerable.Range(0, 12).Select(_ => new List<BuildItem>()).ToArray();
        public readonly List<uint> ColorGroups = new List<uint>();
        public BuildItem Preview;
        public int Index;
    }
}
