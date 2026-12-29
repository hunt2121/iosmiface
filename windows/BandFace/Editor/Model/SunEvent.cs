// SPDX-License-Identifier: LicenseRef-BandFace
// «Схід і захід» у «Змінюється сам» (BETA): у проєкті це один елемент із двома варіантами («Удень: захід», «Вночі: схід»),
// а під час збирання він розгортається в кілька слотів-умов один поверх одного (BandFace.Faces.SunLayers).
// Окремий файл: видалення функції = видалити файл і гілки Preset == SunEvent.Id.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BandFace.Faces;

namespace BandFace.Creator
{
    static class SunEvent
    {
        public const string Id = "sunEvent";

        // MARK: Додавання

        /// <summary>Два варіанти «значок + година:хвилина» і слот по центру</summary>
        public static void Add(FaceProject p, int theme, int cx, int cy)
        {
            var day = Variant(p, S.Get("cpy_" + Id), false);
            var night = Variant(p, S.Get("cpn_" + Id), true);
            var cond = new XNode("Condition");
            cond.Set("name", p.UniqueName("cond")).Set("logic_op", "or").Set("preset", Id);
            var cmp = cond.Add("Compare");
            cmp.Set("logic_op", "and").Set("type", "data");
            foreach (var lf in ConditionalElement.Leaves(Id)) cmp.Add("Param").Set("value", lf.Item3).Set("source", lf.Item1).Set("operators", lf.Item2);
            p.Resources.Kids.Add(cond);
            var cn = "@" + cond.Str("name");
            var slot = new XNode("Slot");
            slot.Set("name", p.UniqueName("slot")).Set("type", "condition").Set("condRef", cn);
            slot.Add("Item").Set("ref", "@" + day.Str("name")).Set("condition", cn).Set("selectMethod", "inOrder");
            slot.Add("Item").Set("ref", "@" + night.Str("name"));
            p.Resources.Kids.Add(slot);
            var layout = ElementFactory.AddLayout(p, slot.Str("name"), theme, cx - day.Int("w") / 2, cy - day.Int("h") / 2);
            WidgetSlots.SetAutoSlot(p, WidgetSlots.Widgets(p, slot), layout);
        }

        static XNode Variant(FaceProject p, string title, bool rise)
        {
            var w = WidgetSlots.NewWidget(p, title, 130, 40);
            var src = rise ? "weatherCurrentSunRise" : "weatherCurrentSunSet";
            Item(w, ElementFactory.AddImageResource(p, Icon(rise), rise ? "sunrise" : "sunset"));
            Item(w, Number(p, src + "Hour"));
            Item(w, ElementFactory.AddImageResource(p, Colon(), "colon"));
            Item(w, Number(p, src + "Minute"));
            WidgetSlots.Fit(p, w, null, true);
            return w;
        }

        static void Item(XNode w, string name) => w.Add("Item").Set("ref", "@" + name).Set("x", 0).Set("y", 0);

        static string Number(FaceProject p, string source)
        {
            var gen = new Generator(GenKind.Digits) { Color = "#FFFFFF", FontSize = 30, Weight = 700, Style = "rounded" };
            var arr = ElementFactory.AddFrames(p, AssetFactory.DigitFrames(gen), "digits");
            var name = p.UniqueName(source);
            var e = new XNode("DataItemImageNumber");
            e.Set("name", name).Set("source", source).Set("ref", "@" + arr).Set("totalDigits", 2).Set("decimalDigits", 0)
             .Set("align", "left").Set("leadingZero", true).Set("trailingZero", false).Set("renderRule", "alwaysShow")
             .Set("rotation", 0).Set("decimalOffsetX", 0).Set("space", 0);
            p.Resources.Kids.Add(e);
            p.Meta.Generators[name] = gen;
            return name;
        }

        static SolidColorBrush Hex(byte r, byte g, byte b) => new SolidColorBrush(Color.FromRgb(r, g, b));

        /// <summary>Значок: пів сонця над горизонтом і стрілка вгору (схід) чи вниз (захід)</summary>
        public static RgbaImage Icon(bool rise) => Imaging.Render(32, 32, dc =>
        {
            var c = rise ? Hex(0xFF, 0xCC, 0x00) : Hex(0xFF, 0x8C, 0x28);
            var sun = new StreamGeometry();
            using (var g = sun.Open())
            {
                g.BeginFigure(new Point(6, 27), true, true);
                g.ArcTo(new Point(26, 27), new Size(10, 10), 0, false, SweepDirection.Clockwise, true, false);
            }
            dc.DrawGeometry(c, null, sun);
            dc.DrawRectangle(c, null, new Rect(2, 28, 28, 2));
            var arrow = new StreamGeometry();
            using (var g = arrow.Open())
            {
                g.BeginFigure(rise ? new Point(16, 1) : new Point(16, 14), true, true);
                g.LineTo(rise ? new Point(22, 8) : new Point(10, 7), true, false);
                g.LineTo(rise ? new Point(10, 8) : new Point(22, 7), true, false);
            }
            dc.DrawGeometry(c, null, arrow);
            dc.DrawRectangle(c, null, new Rect(14.5, rise ? 7 : 1, 3, 7));
        });

        static RgbaImage Colon() => Imaging.Render(10, 32, dc =>
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(3, 10, 4, 4));
            dc.DrawRectangle(Brushes.White, null, new Rect(3, 20, 4, 4));
        });

        // MARK: Збирання

        /// <summary>Замінює кожен елемент «Схід і захід» у маніфесті збірки на нижній блок і частини поверх нього.
        /// Працює на копії (st); живий проєкт не змінюється.</summary>
        public static void Expand(MemoryStorage st, FaceProject p)
        {
            if (!st.Files.TryGetValue("manifest.xml", out var xml)) return;
            var root = Xml.Parse(xml);
            var res = root?.First("Resources");
            if (res == null) return;
            var slots = res.Elements.Where(s => ConditionalElement.IsCond(s) && ConditionalElement.PresetOf(p, s) == Id)
                .ToDictionary(s => "@" + s.Str("name"));
            if (slots.Count == 0) return;
            var layers = SunLayers.Build();
            var used = new HashSet<string>(res.Elements.Select(e => e.Str("name")).Where(n => n != null));
            Func<string, string> unique = b =>
            {
                for (int i = 0; ; i++) { var n = b + "_" + i; if (used.Add(n) && !st.Files.ContainsKey(n + ".png")) return n; }
            };
            Func<RgbaImage, string> image = img =>
            {
                var n = unique("sunfill");
                st.Files[n + ".png"] = img.Png();
                var e = new XNode("Image");
                e.Set("name", n).Set("src", n + ".png").Set("compressMethod", "RLEReversed").Set("format", img.BestFormat()).Set("recolorEnable", false);
                res.Kids.Add(e);
                return n;
            };
            var emptyImage = image(new RgbaImage(2, 2, new byte[16]));
            var empty = new XNode("Widget");
            var emptyName = unique("sunempty");
            empty.Set("name", emptyName).Set("widgetName", emptyName).Set("groupType", "general").Set("w", 2).Set("h", 2);
            empty.Add("Item").Set("ref", "@" + emptyImage).Set("x", 0).Set("y", 0);
            res.Kids.Add(empty);

            var themes = root.All("Theme");
            for (int t = 0; t < themes.Count; t++)
            {
                var layouts = themes[t].All("Layout");
                for (int i = 0; i < layouts.Count; i++)
                {
                    var layout = layouts[i];
                    if (!slots.TryGetValue(layout.Str("ref") ?? "", out var slot)) continue;
                    var items = slot.All("Item");
                    if (items.Count != 2) continue;
                    var day = p.ResourceRef(items[0].Str("ref"));
                    var night = p.ResourceRef(items[1].Str("ref"));
                    if (day == null || night == null) continue;
                    int lx = layout.Int("x"), ly = layout.Int("y");
                    int w = Math.Max(day.Int("w"), night.Int("w")), h = Math.Max(day.Int("h"), night.Int("h"));
                    var fill = image(Fill(p, t, i, lx, ly, w, h));
                    int at = themes[t].Kids.IndexOf(layout);
                    layout.Set("ref", items[0].Str("ref"));   // нижній шар — «Удень: захід», як є
                    foreach (var layer in layers)
                    {
                        var source = layer.Rise ? night : day;
                        var wd = Part(p, res, source, unique, fill, w, h);
                        var cond = new XNode("Condition");
                        var cn = unique("suncond");
                        cond.Set("name", cn).Set("logic_op", "or");
                        foreach (var br in layer.Branches)
                        {
                            var cmp = cond.Add("Compare");
                            cmp.Set("logic_op", "and").Set("type", "data");
                            foreach (var lf in br) cmp.Add("Param").Set("value", lf.Item3).Set("source", lf.Item1).Set("operators", lf.Item2);
                        }
                        res.Kids.Add(cond);
                        var sl = new XNode("Slot");
                        var sn = unique("sunslot");
                        sl.Set("name", sn).Set("type", "condition").Set("condRef", "@" + cn);
                        sl.Add("Item").Set("ref", "@" + wd).Set("condition", "@" + cn).Set("selectMethod", "inOrder");
                        sl.Add("Item").Set("ref", "@" + emptyName);
                        res.Kids.Add(sl);
                        var l = new XNode("Layout");
                        l.Set("ref", "@" + sn).Set("x", lx).Set("y", ly);
                        themes[t].Kids.Insert(++at, l);
                    }
                }
            }
            // самі слоти-заготовки й їхні умови браслету не потрібні
            foreach (var s in slots.Values)
            {
                res.Kids.Remove(s);
                var cr = s.Str("condRef");
                res.Kids.RemoveAll(k => !k.IsComment && k.Tag == "Condition" && "@" + k.Str("name") == cr);
            }
            st.Files["manifest.xml"] = Xml.Print(root);
        }

        /// <summary>Непрозорий блок поверх нижнього: заливка, а на ній елементи варіанта на тих самих місцях.
        /// Розташування — «вільне» (x, y), щоб заливка не зсувала елементи в ряду.</summary>
        static string Part(FaceProject p, XNode res, XNode source, Func<string, string> unique, string fill, int w, int h)
        {
            var offs = new FaceRenderer(p).WidgetOffsets(source);
            var name = unique("sunpart");
            var wd = new XNode("Widget");
            wd.Set("name", name).Set("widgetName", name).Set("groupType", "general").Set("w", w).Set("h", h);
            var jump = source.Str("jumpApp");
            if (jump != null) wd.Set("jumpApp", jump);
            wd.Add("Item").Set("ref", "@" + fill).Set("x", 0).Set("y", 0);
            var items = source.All("Item");
            for (int j = 0; j < items.Count; j++)
            {
                var item = items[j].Copy();
                var r = p.ResourceRef(item.Str("ref"));
                if (r != null && r.Tag.StartsWith("DataItem"))
                {
                    // у кожної частини свій запис числа (картинки цифр спільні)
                    var copy = r.Copy();
                    var cn = unique("sunnum");
                    copy.Set("name", cn);
                    res.Kids.Add(copy);
                    item.Set("ref", "@" + cn);
                }
                item.Set("x", (int)Math.Round(offs[j].X)).Set("y", (int)Math.Round(offs[j].Y));
                wd.Kids.Add(item);
            }
            res.Kids.Add(wd);
            return name;
        }

        /// <summary>Шматок фону циферблата під блоком: колір фону й картинки, що лежать нижче</summary>
        static RgbaImage Fill(FaceProject p, int theme, int index, int x, int y, int w, int h)
        {
            var layouts = p.Layouts(theme);
            var back = new FaceRenderer(p).Render(theme, 1, j => j < index && j < layouts.Count && p.ResourceRef(layouts[j].Str("ref"))?.Tag == "Image").Image;
            return Imaging.Render(Math.Max(1, w), Math.Max(1, h), dc =>
            {
                dc.DrawRectangle(Imaging.Brush(p.Theme(theme)?.Str("bgColor") ?? "#000000"), null, new Rect(0, 0, w, h));
                dc.DrawImage(back, new Rect(-x, -y, back.PixelWidth, back.PixelHeight));
            });
        }
    }
}
