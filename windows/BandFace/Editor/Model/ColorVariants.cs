// SPDX-License-Identifier: LicenseRef-BandFace
// Кольорові варіанти циферблата (користувач вибирає колір циферблата на браслеті).
//  • <Watchface colorGroupTable="#C0,#C1,…"> — кольори; перший — основний вигляд;
//  • <Theme colorGroup="#C0,#C1,…"> — кольори теми (у нас — усі);
//  • картинка без colorGroup — основний вигляд, її варіанти — елементи з тим самим іменем і colorGroup="#Ci".
// Варіанти малюються заново для цифр, дуг, ліній і стрілок, створених редактором; одноколірні картинки перефарбовуються.

using System;
using System.Collections.Generic;
using System.Linq;
using BandFace.Faces;

namespace BandFace.Creator
{
    static class ColorVariants
    {
        /// <summary>Найбільше кольорів у стилі: основний + 9 додаткових (кольори різних стилів можуть повторюватися)</summary>
        public const int MaxColors = 10;
        /// <summary>Найбільше різних кольорів у спільній таблиці циферблата (індекс варіанта займає 5 біт)</summary>
        public const int MaxTotal = 32;

        /// <summary>Доступність: null — недоступно (з поясненням у why)</summary>
        public enum Availability { Generator, Tint, Unavailable }

        // MARK: Кольори

        public static List<string> Colors(FaceProject p)
        {
            // перефарбування браслетом (recolorTable, як в офіційному Gallery) — той самий вибір кольору в превʼю
            var raw = p.Root.Str("colorGroupTable") ?? p.Root.Str("recolorTable");
            if (raw == null) return new List<string>();
            return raw.Split(',').Select(Normalize).Where(s => s.Length > 0).ToList();
        }

        public static bool IsEnabled(FaceProject p) => Colors(p).Count > 1;

        public static string Normalize(string s)
        {
            var t = (s ?? "").Trim().ToUpperInvariant();
            var hex = t.StartsWith("#") ? t.Substring(1) : t.StartsWith("0X") ? t.Substring(2) : t;
            uint v;
            if (hex.Length != 6 || !uint.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out v)) return "";
            return "#" + hex;
        }

        public static void Enable(FaceProject p, string b, string first) => Write(p, new List<string> { Normalize(b), Normalize(first) });

        /// <summary>Нові кольори: варіанти увімкнених елементів малюються заново (варіанти прибраних кольорів видаляються)</summary>
        public static void SetColors(FaceProject p, List<string> list)
        {
            var old = Colors(p);
            var nw = list.Select(Normalize).Where(s => s.Length > 0).Take(MaxTotal).ToList();
            if (nw.SequenceEqual(old)) return;
            // варіанти беремо до запису таблиці; чіпаємо лише змінені й нові кольори, решта лишається як є
            var existing = TargetsWithVariants(p).Select(t => (t, Variants(p, t))).ToList();
            if (nw.Count < 2) { Write(p, nw); return; }
            // ресурси, позначені як основний колір, переходять на новий основний
            if (old.Count > 0 && old[0] != nw[0])
                foreach (var r in p.Resources.Elements)
                    if ((r.Tag == "Image" || r.Tag == "ImageArray") && Normalize(r.Str("colorGroup")) == old[0]) r.Set("colorGroup", nw[0]);
            Write(p, nw, old.Count > 0 ? old[0] : null);
            var keep = new HashSet<string>(nw.Skip(1));
            foreach (var (t, vs) in existing)
            {
                var have = new HashSet<string>();
                foreach (var v in vs)
                {
                    var c = Normalize(v.Str("colorGroup"));
                    if (keep.Contains(c)) have.Add(c); else Drop(p, v);
                }
                var missing = new HashSet<string>(keep.Where(c => !have.Contains(c)));
                if (missing.Count > 0 && CanRedraw(p, t)) Rebuild(p, t, null, missing);
            }
            // елементи з галочкою, у яких варіантів ще не було (кольори щойно з'явилися)
            foreach (var n in p.Meta.ColorFollow.ToList())
            {
                var el = p.Resource(n);
                if (el == null || Check(p, el, out _) == Availability.Unavailable) continue;
                foreach (var t in Targets(p, el)) if (Variants(p, t).Count == 0) Rebuild(p, t, el);
            }
        }

        /// <summary>Вимикає варіанти повністю</summary>
        public static void Disable(FaceProject p)
        {
            foreach (var t in TargetsWithVariants(p)) RemoveVariants(p, t);
            p.Root.Remove("colorGroupTable");
            foreach (var th in p.Themes) { th.Remove("colorGroup"); th.Remove("colorGroupTable"); }
            foreach (var r in p.Resources.Elements) if (r.Tag == "Image" || r.Tag == "ImageArray") r.Remove("colorGroup");
        }

        /// <summary>Таблиці тем за поточними кольорами: тема без списку отримує всі кольори, решта лише звіряється з таблицею</summary>
        public static void SyncThemes(FaceProject p)
        {
            // перефарбування браслетом (recolorTable) таблиці колірних груп не створює (інакше в заголовку зʼявляється зайвий colorGroupTable)
            if (p.Root.Str("colorGroupTable") == null && p.Root.Str("recolorTable") != null) return;
            var c = Colors(p);
            if (c.Count < 2) return;
            p.Root.Set("colorGroupTable", string.Join(",", c));
            bool plain = HasPlainStyle(p);
            foreach (var th in p.Themes)
            {
                if (plain && th.Str("colorGroup") == null) continue;
                var j = ThemeList(th, c, null);
                if (th.Str("colorGroup") != j) th.Set("colorGroup", j);
            }
        }

        // MARK: Кольори стилю (у кожного стилю свій список; таблиця циферблата — їх об'єднання)

        /// <summary>Списки кольорів є не в усіх стилів: на браслеті стиль без списку кольору не вибирає</summary>
        static bool HasPlainStyle(FaceProject p)
        {
            var st = p.StyleThemes();
            int own = st.Count(i => p.Theme(i)?.Str("colorGroup") != null);
            return own > 0 && own < st.Count;
        }

        /// <summary>Кольори стилю: основний перший, далі вибрані для цього стилю. Без списку — усі, а якщо він є в іншого стилю — лише основний</summary>
        public static List<string> Colors(FaceProject p, int style)
        {
            var all = Colors(p);
            var th = p.Theme(style);
            if (all.Count < 2 || th == null) return all;
            if (th.Str("colorGroup") == null && HasPlainStyle(p)) return new List<string> { all[0] };
            return ThemeList(th, all, null).Split(',').ToList();
        }

        /// <summary>Задає кольори стилю (і його «Завжди на екрані»). Нові кольори потрапляють у спільну таблицю (варіанти малюються),
        /// колір, який більше не потрібен жодному стилю, прибирається з таблиці разом з варіантами.</summary>
        public static void SetColors(FaceProject p, int style, List<string> list)
        {
            var all = Colors(p);
            if (all.Count < 2) return;
            var main = all[0];
            var nw = Unique(list.Select(Normalize).Where(s => s.Length > 0 && s != main)).Take(MaxColors - 1).ToList();   // у стилі: основний + до 9
            // кольори, які потрібні іншим стилям (колір, що був лише в цьому стилі й прибраний, звільняє місце в таблиці)
            var aod = p.AodOf(style);
            var mine = new[] { p.Theme(style), aod >= 0 ? p.Theme(aod) : null };
            var others = new HashSet<string>();
            foreach (var th in p.Themes) if (!mine.Contains(th)) foreach (var c in ThemeList(th, all, null).Split(',')) others.Add(c);
            var global = all.Where(c => c == main || others.Contains(c) || nw.Contains(c)).ToList();
            foreach (var c in nw) if (!global.Contains(c) && global.Count < MaxTotal) global.Add(c);
            nw = nw.Where(global.Contains).ToList();
            if (!global.SequenceEqual(all)) SetColors(p, global);
            var value = string.Join(",", new[] { main }.Concat(nw));
            p.Theme(style)?.Set("colorGroup", value);
            if (aod >= 0) p.Theme(aod)?.Set("colorGroup", value);
        }

        /// <summary>Чи вміщується список кольорів стилю в таблицю (до MaxTotal різних): новий колір при повній таблиці не приймається</summary>
        public static bool Accepts(FaceProject p, int style, List<string> list)
        {
            var all = Colors(p);
            if (all.Count < 2) return false;
            var main = all[0];
            var nw = Unique(list.Select(Normalize).Where(s => s.Length > 0 && s != main)).Take(MaxColors - 1).ToList();
            var aod = p.AodOf(style);
            var mine = new[] { p.Theme(style), aod >= 0 ? p.Theme(aod) : null };
            var others = new HashSet<string>();
            foreach (var th in p.Themes) if (!mine.Contains(th)) foreach (var c in ThemeList(th, all, null).Split(',')) others.Add(c);
            var kept = all.Where(c => c == main || others.Contains(c) || nw.Contains(c)).ToList();
            return kept.Count + nw.Count(c => !kept.Contains(c)) <= MaxTotal;
        }

        /// <summary>Чи є колір (номер у таблиці) серед кольорів стилю (номер стилю за порядком, без AOD)</summary>
        public static bool StyleHas(FaceProject p, int styleIndex, int colorIndex)
        {
            var all = Colors(p);
            var st = p.StyleThemes();
            if (all.Count < 2 || colorIndex < 0 || colorIndex >= all.Count || styleIndex < 0 || styleIndex >= st.Count) return true;
            return Colors(p, st[styleIndex]).Contains(all[colorIndex]);
        }

        /// <summary>Те саме, але за номером теми стилю у файлі</summary>
        public static bool ThemeHas(FaceProject p, int theme, int colorIndex)
        {
            var all = Colors(p);
            if (all.Count < 2 || colorIndex < 0 || colorIndex >= all.Count) return true;
            return Colors(p, theme).Contains(all[colorIndex]);
        }

        static IEnumerable<string> Unique(IEnumerable<string> l)
        {
            var seen = new HashSet<string>();
            return l.Where(seen.Add).ToList();
        }

        /// <summary>Список кольорів теми: без списку — усі; решта звіряється з таблицею (основний завжди перший)</summary>
        static string ThemeList(XNode th, List<string> all, string oldFirst)
        {
            var raw = th.Str("colorGroup");
            if (raw == null) return string.Join(",", all);
            var l = raw.Split(',').Select(Normalize).Where(s => s.Length > 0).ToList();
            if (oldFirst != null && all.Count > 0 && oldFirst != all[0]) l = l.Select(c => c == oldFirst ? all[0] : c).ToList();
            l = Unique(l.Where(all.Contains)).ToList();
            l = new[] { all[0] }.Concat(l.Where(c => c != all[0])).ToList();
            return string.Join(",", l);
        }

        static void Write(FaceProject p, List<string> list, string oldFirst = null)
        {
            if (list.Count < 2) { Disable(p); return; }
            p.Root.Set("colorGroupTable", string.Join(",", list));
            // у кожної теми свій список (підмножина таблиці); тема без списку отримує всі кольори
            bool plain = HasPlainStyle(p);
            foreach (var th in p.Themes) if (!plain || th.Str("colorGroup") != null) th.Set("colorGroup", ThemeList(th, list, oldFirst));
        }

        // MARK: Пошук

        /// <summary>Версія картинки для кольору з індексом index (null — немає)</summary>
        public static XNode Variant(FaceProject p, XNode b, int index)
        {
            var cols = Colors(p);
            var name = b.Str("name");
            if (index <= 0 || index >= cols.Count || name == null) return null;
            var c = cols[index];
            return p.Resources.Elements.FirstOrDefault(e => e.Tag == b.Tag && e.Str("name") == name && Normalize(e.Str("colorGroup")) == c);
        }

        public static List<XNode> Variants(FaceProject p, XNode b)
        {
            var name = b.Str("name");
            if (name == null) return new List<XNode>();
            var first = Colors(p).FirstOrDefault();
            return p.Resources.Elements.Where(e => e != b && e.Tag == b.Tag && e.Str("name") == name && e.Has("colorGroup")
                                                 && Normalize(e.Str("colorGroup")) != first).ToList();
        }

        static List<XNode> TargetsWithVariants(FaceProject p)
        {
            var seen = new HashSet<string>();
            var o = new List<XNode>();
            foreach (var r in p.Resources.Elements.ToList())
            {
                if (r.Tag != "Image" && r.Tag != "ImageArray") continue;
                var name = r.Str("name");
                if (name == null || !seen.Add(name)) continue;
                var b = p.Resource(name);
                if (b != null && Variants(p, b).Count > 0) o.Add(b);
            }
            return o;
        }

        /// <summary>Файл з перефарбуванням браслетом (recolorTable + recolorEnable, Band 11, Gallery) → наші колірні варіанти:
        /// браслет множить картинку на колір таблиці, тут те саме робиться наперед — копії на кожен колір (colorGroup).
        /// Викликати лише при відкритті чужого .bin.</summary>
        public static void FromRecolor(FaceProject p)
        {
            var raw = p.Root.Str("recolorTable");
            if (p.Root.Str("colorGroupTable") != null || raw == null) return;
            var cols = raw.Split(',').Select(Normalize).ToList();
            // порожній чи повторний колір не відобразити колірними групами — файл лишається як є
            if (cols.Count < 2 || cols.Any(c => c.Length == 0) || cols.Distinct().Count() != cols.Count) return;
            p.Root.Set("colorGroupTable", string.Join(",", cols));
            p.Root.Remove("recolorTable");
            foreach (var b in p.Resources.Elements.ToList())
            {
                if ((b.Tag != "Image" && b.Tag != "ImageArray") || b.Str("recolorEnable") != "true" || b.Has("colorGroup")) continue;
                var src = Frames(p, b);
                if (src.Count == 0) continue;
                // основний вигляд — перший колір таблиці (білий множення не змінює)
                if (cols[0] != "#FFFFFF")
                {
                    var own = b.Tag == "Image" ? new List<XNode> { b } : b.All("Image").ToList();
                    for (int n = 0; n < own.Count && n < src.Count; n++)
                        if (own[n].Str("src") is string path) p.SetFile(path, Multiplied(src[n], cols[0]).Png());
                }
                Rebuild(p, b, null, null, (frames, c) => frames.Select(f => Multiplied(f, c)).ToList());
                b.Set("recolorEnable", false);
            }
            SyncThemes(p);
        }

        /// <summary>Картинка, помножена на колір (так перефарбовує браслет): біла стає кольоровою, прозорість зберігається</summary>
        static RgbaImage Multiplied(RgbaImage img, string hex)
        {
            int v = Convert.ToInt32(hex.TrimStart('#'), 16);
            double r = (v >> 16 & 0xFF) / 255.0, g = (v >> 8 & 0xFF) / 255.0, bl = (v & 0xFF) / 255.0;
            var px = (byte[])img.Px.Clone();
            for (int i = 0; i < px.Length; i += 4)
            {
                px[i] = (byte)Math.Round(px[i] * r);
                px[i + 1] = (byte)Math.Round(px[i + 1] * g);
                px[i + 2] = (byte)Math.Round(px[i + 2] * bl);
            }
            return new RgbaImage(img.W, img.H, px);
        }

        // MARK: Елемент

        /// <summary>Картинки елемента, що міняють колір (для дуги й лінії — лише заповнення)</summary>
        public static List<XNode> Targets(FaceProject p, XNode res)
        {
            switch (res.Tag)
            {
                case "Image": case "ImageArray": return new List<XNode> { res };
                case "DataItemImageNumber": case "DataItemImageValues": case "Sprite": case "DataItemPointer":
                case "DataItemArcProgressBar": case "DataItemLineProgressBar":
                    var r = p.ResourceRef(res.Str("ref"));
                    return r == null ? new List<XNode>() : new List<XNode> { r };
                default: return new List<XNode>();
            }
        }

        public static Availability Check(FaceProject p, XNode res, out string why)
        {
            why = null;
            switch (res.Tag)
            {
                case "DataItemText": why = S.Get("cvText"); return Availability.Unavailable;
                case "Widget": case "Slot":
                    var ms = Members(p, res);
                    if (ms.Count == 0) { why = S.Get("cvWidgetEmpty"); return Availability.Unavailable; }
                    foreach (var m in ms) { var a = Check(p, m, out _); if (a != Availability.Unavailable) return a; }
                    why = S.Get("cvWidget"); return Availability.Unavailable;
            }
            var ts = Targets(p, res);
            if (ts.Count == 0) { why = S.Get("cvNone"); return Availability.Unavailable; }
            var g = p.Meta.Gen(res.Str("name"));
            if (g != null && g.Drawn) return Availability.Generator;
            foreach (var t in ts)
                if (!Frames(p, t).All(f => TintBase(f) != null)) { why = S.Get("cvMulti"); return Availability.Unavailable; }
            return Availability.Tint;
        }

        public static bool IsOn(FaceProject p, XNode res) =>
            res.Tag == "Widget" || res.Tag == "Slot" ? Members(p, res).Any(m => IsOn(p, m)) : Targets(p, res).Any(t => Variants(p, t).Count > 0);

        /// <summary>Елементи всередині віджета (і вкладених віджетів) або слота (усі його віджети)</summary>
        public static List<XNode> Members(FaceProject p, XNode res, int depth = 0)
        {
            var o = new List<XNode>();
            if (depth >= 6 || (res.Tag != "Widget" && res.Tag != "Slot")) return o;
            foreach (var it in res.All("Item"))
            {
                var c = p.ResourceRef(it.Str("ref"));
                if (c == null) continue;
                if (c.Tag == "Widget" || c.Tag == "Slot") o.AddRange(Members(p, c, depth + 1)); else o.Add(c);
            }
            return o;
        }

        public static void Set(FaceProject p, XNode res, bool on)
        {
            var n = res.Str("name") ?? "";
            if (on) p.Meta.ColorFollow.Add(n); else p.Meta.ColorFollow.Remove(n);
            if (res.Tag == "Widget" || res.Tag == "Slot")
            {
                foreach (var m in Members(p, res)) if (!on || Check(p, m, out _) != Availability.Unavailable) Set(p, m, on);
                return;
            }
            foreach (var t in Targets(p, res)) { if (on) Rebuild(p, t, res); else RemoveVariants(p, t); }
        }

        /// <summary>Галочку поставили, але кольорів у циферблата ще немає</summary>
        public static bool Wanted(FaceProject p, XNode res) => p.Meta.ColorFollow.Contains(res.Str("name") ?? "");

        /// <summary>Після зміни картинок елемента — варіанти малюються заново</summary>
        public static void Refresh(FaceProject p, XNode res)
        {
            if (!IsEnabled(p) || !IsOn(p, res)) return;
            Set(p, res, Check(p, res, out _) != Availability.Unavailable);
        }

        // MARK: Малювання варіантів

        /// <summary>Елемент, якому належить картинка (щоб знайти параметри малювання)</summary>
        static XNode Owner(FaceProject p, XNode target)
        {
            var name = target.Str("name");
            if (name == null) return null;
            var r = "@" + name;
            return p.Resources.Elements.FirstOrDefault(e => e.Str("ref") == r && p.Meta.Gen(e.Str("name")) != null);
        }

        public static void RemoveAll(FaceProject p, XNode b) => RemoveVariants(p, b);

        static void RemoveVariants(FaceProject p, XNode b) { foreach (var v in Variants(p, b)) Drop(p, v); }

        static void Drop(FaceProject p, XNode v)
        {
            var s = v.Str("src");
            if (s != null) p.RemoveFile(s);
            foreach (var i in v.All("Image")) { var x = i.Str("src"); if (x != null) p.RemoveFile(x); }
            p.Resources.Kids.Remove(v);
        }

        static bool CanRedraw(FaceProject p, XNode b)
        {
            var el = Owner(p, b);
            var g = el == null ? null : p.Meta.Gen(el.Str("name"));
            if (g != null && g.Drawn) return true;
            var fr = Frames(p, b);
            return fr.Count > 0 && fr.All(f => TintBase(f) != null);
        }

        /// <summary>Малює варіанти картинки для всіх кольорів, крім основного (старі прибираються)</summary>
        // colorsOnly — намалювати лише ці кольори, решту варіантів не чіпати
        static void Rebuild(FaceProject p, XNode b, XNode element, HashSet<string> colorsOnly = null,
            Func<List<RgbaImage>, string, List<RgbaImage>> custom = null)
        {
            if (colorsOnly == null) RemoveVariants(p, b);
            var cols = Colors(p);
            var name = b.Str("name");
            if (cols.Count < 2 || name == null) return;
            var el = element ?? Owner(p, b);
            var gen = el == null ? null : p.Meta.Gen(el.Str("name"));
            var src = Frames(p, b);
            if (src.Count == 0) return;
            var kids = p.Resources.Kids;
            int insertAt = kids.IndexOf(b);
            foreach (var v in Variants(p, b)) insertAt = Math.Max(insertAt, kids.IndexOf(v));
            insertAt = (insertAt < 0 ? kids.Count - 1 : insertAt) + 1;
            for (int i = 1; i < cols.Count; i++)
            {
                var c = cols[i];
                if (colorsOnly != null && !colorsOnly.Contains(c)) continue;
                List<RgbaImage> images;
                if (custom != null) images = custom(src, c);
                else if (gen != null && gen.Drawn)
                {
                    var g = gen.Copy(); g.Color = c;
                    switch (gen.Kind)
                    {
                        case GenKind.Digits: images = AssetFactory.DigitFrames(g); break;
                        // дуга й лінія — тієї ж форми, що й основна (кут, кінці), лише іншого кольору
                        case GenKind.Arc: images = new List<RgbaImage> { ElementFactory.ArcImage(ElementFactory.Synced(el, g), c) }; break;
                        case GenKind.Line: images = new List<RgbaImage> { ElementFactory.LineImage(ElementFactory.Synced(el, g), c, out _, out _) }; break;
                        case GenKind.Pointer: images = new List<RgbaImage> { AssetFactory.Hand(g.Length, g.Width, c) }; break;
                        case GenKind.Texts: images = AssetFactory.TextFrames(g, g.Texts); break;
                        case GenKind.Label: { var li = AssetFactory.LabelImage(g); images = li == null ? new List<RgbaImage>() : new List<RgbaImage> { li }; break; }
                        default: images = new List<RgbaImage>(); break;
                    }
                }
                else images = src.Select(f => Tint(f, c)).Where(f => f != null).ToList();
                if (images.Count == 0 || (images.Count != src.Count && b.Tag != "ImageArray")) continue;
                var tag = c.Substring(1).ToLowerInvariant();
                var v = new XNode(b.Tag);
                v.Set("name", name).Set("compressMethod", b.Str("compressMethod") ?? "RLEReversed");
                if (b.Tag == "Image")
                {
                    var file = name + "_" + tag + ".png";
                    p.SetFile(file, images[0].Png());
                    v.Set("src", file).Set("format", images[0].BestFormat());
                }
                else v.Set("format", images.Any(x => x.BestFormat() == "RGB565A8") ? "RGB565A8" : "indexed8");
                v.Set("recolorEnable", false).Set("colorGroup", c);
                if (b.Tag == "ImageArray")
                    for (int k = 0; k < images.Count; k++)
                    {
                        var file = name + "_" + tag + "/" + k + ".png";
                        p.SetFile(file, images[k].Png());
                        v.Add("Image").Set("src", file);
                    }
                kids.Insert(Math.Min(insertAt, kids.Count), v);
                insertAt++;
            }
        }

        /// <summary>Кадри картинки (Image — один)</summary>
        static List<RgbaImage> Frames(FaceProject p, XNode res)
        {
            var srcs = res.Tag == "Image" ? new List<string> { res.Str("src") } : res.All("Image").Select(i => i.Str("src")).ToList();
            var o = new List<RgbaImage>();
            foreach (var s in srcs)
            {
                var d = p.File(s);
                var png = d == null ? null : Png.Decode(d);
                if (png != null) o.Add(png);
            }
            return o;
        }

        // MARK: Перефарбування

        /// <summary>Колір одноколірної картинки (найяскравіший піксель), якщо всі видимі пікселі — його відтінки</summary>
        static int[] TintBase(RgbaImage img)
        {
            var px = img.Px;
            int[] best = { 0, 0, 0 };
            int bestL = -1;
            for (int i = 0; i < px.Length; i += 4)
            {
                if (px[i + 3] <= 32) continue;
                int l = px[i] + px[i + 1] + px[i + 2];
                if (l > bestL) { bestL = l; best = new[] { (int)px[i], px[i + 1], px[i + 2] }; }
            }
            if (bestL <= 30) return null;
            for (int i = 0; i < px.Length; i += 4)
            {
                if (px[i + 3] <= 32) continue;
                int r = px[i], g = px[i + 1], b = px[i + 2];
                double k = (double)(r + g + b) / bestL;
                if (Math.Abs(best[0] * k - r) > 28 || Math.Abs(best[1] * k - g) > 28 || Math.Abs(best[2] * k - b) > 28) return null;
            }
            return best;
        }

        public static RgbaImage Tint(RgbaImage img, string hex)
        {
            var b = TintBase(img);
            if (b == null) return null;
            var c = Imaging.ParseColor(hex);
            double baseL = b[0] + b[1] + b[2];
            var o = (byte[])img.Px.Clone();
            for (int i = 0; i < o.Length; i += 4)
            {
                if (o[i + 3] == 0) continue;
                double k = Math.Min(1, (o[i] + o[i + 1] + o[i + 2]) / baseL);
                o[i] = (byte)Math.Min(255, Math.Round(c.R * k));
                o[i + 1] = (byte)Math.Min(255, Math.Round(c.G * k));
                o[i + 2] = (byte)Math.Min(255, Math.Round(c.B * k));
            }
            return new RgbaImage(img.W, img.H, o);
        }
    }
}
