// SPDX-License-Identifier: LicenseRef-BandFace
// Іконка ліворуч від числа (серцебиття, кроки, календар…) і знаки набору цифр зі своїх картинок.
// Іконка тримається біля цифр: для числа з різною кількістю цифр редактор готує по картинці на кожну кількість
// (так зроблено в ARCH), а браслет вибирає потрібну за значенням (DataItemImageValues). Геометрія — FaceKit/LeftIconPlan.cs.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using BandFace.Faces;

namespace BandFace.Creator
{
    public static class LeftIcon
    {
        static DigitExtras Ex(FaceProject p, string name) => p.Meta.Extras.TryGetValue(name, out var e) ? e : new DigitExtras();

        public static RgbaImage DecodeImage(FaceProject p, string src)
        {
            var d = p.File(src);
            return d == null ? null : Imaging.Decode(d);
        }

        public static RgbaImage Image(FaceProject p, XNode number)
        {
            var e = Ex(p, number.Str("name") ?? "");
            var r = e.IconRes.Length > 0 ? p.Resource(e.IconRes) : null;
            return r == null ? null : DecodeImage(p, r.Str("src"));
        }

        /// <summary>Нова картинка іконки (замінює попередню) й перебудова</summary>
        public static void SetImage(FaceProject p, XNode number, RgbaImage img)
        {
            var n = number.Str("name") ?? "";
            var e = Ex(p, n);
            Teardown(p, number, e);
            if (e.IconRes.Length > 0 && p.Resource(e.IconRes) != null) ElementFactory.Collect(p, "@" + e.IconRes);
            e.IconRes = ElementFactory.AddImageResource(p, img, n + "_lefticon");
            p.Meta.Extras[n] = e;
            Rebuild(p, number);
        }

        public static void SetShow(FaceProject p, XNode number, bool on)
        {
            var n = number.Str("name") ?? "";
            var e = Ex(p, n); e.ShowLeft = on; p.Meta.Extras[n] = e;
            Rebuild(p, number);
        }

        /// <summary>Прибрати саму іконку (клітинка стає порожньою)</summary>
        public static void RemoveIcon(FaceProject p, XNode number)
        {
            var n = number.Str("name") ?? "";
            var e = Ex(p, n);
            Teardown(p, number, e);
            if (e.IconRes.Length > 0 && p.Resource(e.IconRes) != null) ElementFactory.Collect(p, "@" + e.IconRes);
            e.IconRes = "";
            p.Meta.Extras[n] = e;
        }

        /// <summary>Тимчасово прибрати іконку (перед зміною вирівнювання); Refresh поверне її</summary>
        public static void Suspend(FaceProject p, XNode number)
        {
            var n = number.Str("name") ?? "";
            if (!p.Meta.Extras.TryGetValue(n, out var e) || (e.Built.Count == 0 && e.Shift == 0)) return;
            Teardown(p, number, e);
        }

        /// <summary>Перебудова після зміни числа (розмір цифр, відступ, вирівнювання, кількість цифр)</summary>
        public static void Refresh(FaceProject p, XNode number)
        {
            if (p.Meta.Extras.TryGetValue(number.Str("name") ?? "", out var e) && (e.ShowLeft || e.Built.Count > 0)) Rebuild(p, number);
        }

        /// <summary>Прибрати створені елементи й повернути x числа</summary>
        static void Teardown(FaceProject p, XNode number, DigitExtras e)
        {
            foreach (var name in e.Built)
            {
                foreach (var th in p.Themes) th.Kids.RemoveAll(k => k.Tag == "Layout" && k.Str("ref") == "@" + name);
                ElementFactory.Collect(p, "@" + name);
            }
            e.Built.Clear();
            if (e.Shift != 0)
            {
                foreach (var l in ElementFactory.LayoutsOf(p, number)) l.Set("x", l.Int("x") - e.Shift);
                e.Shift = 0;
            }
        }

        static readonly Dictionary<string, List<RgbaImage>> TileCache = new Dictionary<string, List<RgbaImage>>();

        static long PxHash(RgbaImage img)
        {
            unchecked { long h = 1469598103934665603; foreach (var b in img.Px) h = (h ^ b) * 1099511628211; return h; }
        }

        // ── Число й іконка як одне ціле ──

        static XNode ThemeOf(FaceProject p, XNode layout) => p.Themes.FirstOrDefault(t => t.Kids.Contains(layout));

        /// <summary>Шари іконки ліворуч, що належать цьому шару числа (у тій самій темі)</summary>
        public static List<XNode> IconLayouts(FaceProject p, XNode layout)
        {
            var res = p.ElementOf(layout);
            var th = ThemeOf(p, layout);
            if (res == null || res.Tag != "DataItemImageNumber" || th == null) return new List<XNode>();
            if (!p.Meta.Extras.TryGetValue(res.Str("name") ?? "", out var e) || e.Built.Count == 0) return new List<XNode>();
            var refs = new HashSet<string>(e.Built.Select(b => "@" + b));
            return th.Kids.Where(k => k.Tag == "Layout" && refs.Contains(k.Str("ref") ?? "")).ToList();
        }

        /// <summary>Для шару іконки — шар числа, до якого вона прив'язана; для решти — null</summary>
        public static XNode OwnerLayout(FaceProject p, XNode layout)
        {
            var r = layout.Str("ref");
            var th = ThemeOf(p, layout);
            if (r == null || !r.StartsWith("@") || th == null) return null;
            var name = r.Substring(1);
            var owner = p.Meta.Extras.FirstOrDefault(kv => kv.Value.Built.Contains(name));
            if (owner.Key == null) return null;
            return th.Kids.FirstOrDefault(k => k.Tag == "Layout" && p.ElementOf(k)?.Str("name") == owner.Key);
        }

        /// <summary>Рамка числа разом з іконкою</summary>
        public static Rect? GroupRect(FaceProject p, XNode layout, IEnumerable<LayerBox> boxes)
        {
            var list = boxes.ToList();
            var b0 = list.FirstOrDefault(b => b.Layout == layout);
            if (b0 == null) return null;
            var r = b0.Rect;
            foreach (var l in IconLayouts(p, layout)) { var b = list.FirstOrDefault(q => q.Layout == l); if (b != null) r.Union(b.Rect); }
            return r;
        }

        /// <summary>Зсунути число й іконку разом</summary>
        public static void Move(FaceProject p, XNode layout, int dx, int dy)
        {
            if (dx == 0 && dy == 0) return;
            foreach (var l in new[] { layout }.Concat(IconLayouts(p, layout)))
                l.Set("x", l.Int("x") + dx).Set("y", l.Int("y") + dy);
        }

        public static void MoveTo(FaceProject p, XNode layout, int x, int y) => Move(p, layout, x - layout.Int("x"), y - layout.Int("y"));

        public static void Rebuild(FaceProject p, XNode number)
        {
            var n = number.Str("name") ?? "";
            var e = Ex(p, n);
            Teardown(p, number, e);
            p.Meta.Extras[n] = e;
            var icon = e.ShowLeft ? Image(p, number) : null;
            var arr = p.ResourceRef(number.Str("ref"));
            var digit = arr == null ? null : ElementFactory.FirstOf(p, arr);
            var layouts = ElementFactory.LayoutsOf(p, number);
            if (icon == null || digit == null || layouts.Count == 0) return;
            int space = number.Int("space"), count = Math.Max(1, number.Int("totalDigits"));
            bool fixedDigits = number.Bool("leadingZero") && number.Int("totalDigits") > 0;
            var align = number.Str("align") ?? "left";
            int ih = icon.H, iw = icon.W;
            var genBase = n + "_left";
            XNode values = null; string genName = null;
            LeftIconPlan first = null;
            foreach (var l in layouts)
            {
                int x0 = l.Int("x"), y0 = l.Int("y");
                var plan = LeftIconPlan.Make(align, fixedDigits, count, digit.W, space, iw, e.Gap, e.Group, x0);
                first = first ?? plan;
                var theme = p.Themes.FirstOrDefault(t => t.Kids.Contains(l));
                if (theme == null) continue;
                int y = y0 + (digit.H - ih) / 2;
                if (genName == null)
                {
                    if (plan.Static) genName = ElementFactory.AddImageResource(p, icon, genBase);
                    else
                    {
                        // готові заготовки під різну кількість цифр: повторна перебудова з тими самими даними нічого не малює
                        var key = iw + "x" + ih + "|" + PxHash(icon) + "|" + plan.TileWidth + "|" + string.Join(",", plan.Offsets);
                        if (!TileCache.TryGetValue(key, out var tiles))
                        {
                            tiles = new List<RgbaImage>();
                            foreach (var off in plan.Offsets)
                            {
                                int ox = off;
                                tiles.Add(Imaging.Render(plan.TileWidth, ih, dc => dc.DrawImage(icon.ToBitmap(), new Rect(ox, 0, iw, ih))));
                            }
                            if (TileCache.Count > 6) TileCache.Clear();
                            TileCache[key] = tiles;
                        }
                        var arrName = ElementFactory.AddFrames(p, tiles, genBase + "_tiles");
                        genName = p.UniqueName(genBase);
                        values = new XNode("DataItemImageValues");
                        values.Set("name", genName).Set("source", number.Str("source") ?? "").Set("ref", "@" + arrName).Set("renderRule", "alwaysShow").Set("rotation", 0);
                        foreach (var th2 in LeftIconPlan.Thresholds(plan.Offsets.Length)) values.Add("Param").Set("value", th2);
                        p.Resources.Kids.Add(values);
                    }
                    e.Built.Add(genName);
                }
                var node = new XNode("Layout");
                node.Set("ref", "@" + genName).Set("x", plan.Static ? plan.StaticLeft : plan.TileLeft).Set("y", y);
                int at = theme.Kids.IndexOf(l);
                if (at >= 0) theme.Kids.Insert(at + 1, node); else theme.Kids.Add(node);
                if (plan.Shift != 0) l.Set("x", x0 + plan.Shift);
            }
            e.Shift = first?.Shift ?? 0;
        }
    }

    /// <summary>Мінус і крапка для набору цифр зі своїх картинок: кадри 10 і 11 (браслет бере їх сам)</summary>
    public static class DigitSigns
    {
        static List<RgbaImage> Frames(FaceProject p, XNode arr) => arr.All("Image").Select(i => LeftIcon.DecodeImage(p, i.Str("src"))).Where(i => i != null).ToList();

        static RgbaImage Blank(RgbaImage f0) => new RgbaImage(f0.W, f0.H, new byte[f0.W * f0.H * 4]);

        /// <summary>index: 10 — мінус, 11 — крапка. Відсутній мінус перед крапкою заповнюється прозорим кадром.</summary>
        public static void Set(FaceProject p, XNode number, int index, RgbaImage image)
        {
            var arr = p.ResourceRef(number.Str("ref"));
            if (arr == null) return;
            var fr = Frames(p, arr);
            if (fr.Count == 0) return;
            while (fr.Count < index) fr.Add(Blank(fr[0]));
            var fitted = Imaging.Contain(image, fr[0].W, fr[0].H);
            if (fr.Count == index) fr.Add(fitted); else fr[index] = fitted;
            ImageSets.ReplaceAll(p, arr, fr);
            LeftIcon.Refresh(p, number);
        }

        /// <summary>Прибрати кадр: останній зникає, середній стає прозорим</summary>
        public static void Remove(FaceProject p, XNode number, int index)
        {
            var arr = p.ResourceRef(number.Str("ref"));
            if (arr == null) return;
            var fr = Frames(p, arr);
            var slots = arr.All("Image");
            if (fr.Count <= index || slots.Count <= index) return;
            if (index == fr.Count - 1)
            {
                var s = slots[index].Str("src"); if (s != null) p.RemoveFile(s);
                arr.Kids.Remove(slots[index]);
                while (arr.All("Image").Count > 10)
                {
                    var last = arr.All("Image").Last();
                    var img = LeftIcon.DecodeImage(p, last.Str("src"));
                    if (img == null || img.Px.Any(b => b != 0)) break;
                    var ls = last.Str("src"); if (ls != null) p.RemoveFile(ls);
                    arr.Kids.Remove(last);
                }
                return;
            }
            fr[index] = Blank(fr[0]);
            ImageSets.ReplaceAll(p, arr, fr);
        }
    }

    /// <summary>Відступ одиниці виміру від цифр: браслет ставить картинку впритул до числа,
    /// тож відступ — прозора смуга ліворуч у самій картинці.</summary>
    public static class UnitGap
    {
        public static RgbaImage Padded(RgbaImage img, int gap)
        {
            if (gap <= 0) return img;
            int w = img.W + gap;
            var px = new byte[w * img.H * 4];
            for (int y = 0; y < img.H; y++)
                Buffer.BlockCopy(img.Px, y * img.W * 4, px, (y * w + gap) * 4, img.W * 4);
            return new RgbaImage(w, img.H, px);
        }

        static RgbaImage Stripped(RgbaImage img, int pad)
        {
            if (pad <= 0 || pad >= img.W) return img;
            int w = img.W - pad;
            var px = new byte[w * img.H * 4];
            for (int y = 0; y < img.H; y++)
                Buffer.BlockCopy(img.Px, (y * img.W + pad) * 4, px, y * w * 4, w * 4);
            return new RgbaImage(w, img.H, px);
        }

        /// <summary>Змінити відступ: зняти стару смугу, додати нову</summary>
        public static void Set(FaceProject p, XNode number, int gap)
        {
            var n = number.Str("name") ?? "";
            var e = p.Meta.Extras.TryGetValue(n, out var cur) ? cur : new DigitExtras();
            e.UnitGap = Math.Max(0, gap);
            var attached = number.Str("unitIcon");
            var old = attached ?? (e.UnitRes.Length > 0 ? "@" + e.UnitRes : null);
            var r = old == null ? null : p.Resource(old.TrimStart('@'));
            var img = r == null ? null : LeftIcon.DecodeImage(p, r.Str("src"));
            if (img == null) { p.Meta.Extras[n] = e; return; }
            var baseImg = Stripped(img, e.UnitPad);
            number.Remove("unitIcon");
            ElementFactory.Collect(p, old);
            e.UnitPad = e.UnitGap;
            var name = ElementFactory.AddImageResource(p, Padded(baseImg, e.UnitGap), n + "_unit");
            if (attached != null) { number.Set("unitIcon", "@" + name); e.UnitRes = ""; } else e.UnitRes = name;
            p.Meta.Extras[n] = e;
        }
    }
}
