// SPDX-License-Identifier: LicenseRef-BandFace
// Малює тему циферблата так, як її покаже браслет (з пробними даними), і повертає рамки шарів для вибору й перетягування.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BandFace.Faces;

namespace BandFace.Creator
{
    public sealed class LayerBox
    {
        public XNode Layout;
        public Rect Rect;
    }

    public sealed class RenderResult
    {
        public BitmapSource Image;
        public List<LayerBox> Boxes;
    }

    sealed class FaceRenderer
    {
        readonly FaceProject p;
        public bool Live;
        /// <summary>Час анімації, с: який кадр показує кожен Sprite</summary>
        public double Time;
        /// <summary>Для виміру слота повернутого числа: малювати без повороту</summary>
        bool ignoreRotation;
        /// <summary>Тимчасові позиції шарів під час перетягування (без зміни маніфесту)</summary>
        public readonly Dictionary<XNode, Point> Overrides = new Dictionary<XNode, Point>();
        /// <summary>Кольоровий варіант: 0 — основний, далі за colorGroupTable</summary>
        public int ColorVariant;
        /// <summary>Значення для перегляду замість збережених у проєкті (знімки з іншим часом)</summary>
        public DemoValues Demo;
        /// <summary>Стани для знімків: Bluetooth від'єднано, низький заряд (15 %)</summary>
        public bool BluetoothOff, LowBattery;
        /// <summary>Який віджет показати в слоті (назва слота → номер віджета); без запису — як у редакторі</summary>
        public Dictionary<string, int> SlotChoice = new Dictionary<string, int>();

        public FaceRenderer(FaceProject p) { this.p = p; p.EnsureLoaded(); }   // файли читаються до малювання, а не посеред нього

        int Val(string src)
        {
            var l = (src ?? "").ToLowerInvariant();
            if (BluetoothOff && l.Contains("bluetooth")) return 0;
            if (LowBattery && l.Contains("battery")) return 15;
            return SampleData.Value(src ?? "", Live, Demo ?? p.Meta.Demo);
        }

        /// <summary>Ресурс за посиланням; для картинок — версія вибраного кольорового варіанта, якщо вона є</summary>
        XNode Pick(string r)
        {
            var b = p.ResourceRef(r);
            if (b == null || ColorVariant <= 0 || (b.Tag != "Image" && b.Tag != "ImageArray")) return b;
            return ColorVariants.Variant(p, b, ColorVariant) ?? b;
        }

        // MARK: Картинки

        public BitmapSource Image(string src)
        {
            if (src == null) return null;
            var path = MemoryStorage.Normalize(src);
            return p.Images.Get(path, () =>
            {
                var d = p.File(path);
                var png = d == null ? null : Png.Decode(d);
                return png?.ToBitmap();
            });
        }

        public List<BitmapSource> Frames(XNode arr)
        {
            var o = new List<BitmapSource>();
            if (arr == null) return o;
            var tint = Recolor(arr);
            if (arr.Tag == "Image") { var i = Image(arr.Str("src"), tint); if (i != null) o.Add(i); return o; }
            foreach (var c in arr.All("Image")) { var i = Image(c.Str("src"), tint); if (i != null) o.Add(i); }
            return o;
        }

        /// <summary>Перефарбування браслетом (recolorTable): колір вибраного варіанта для картинок з recolorEnable="true"</summary>
        string Recolor(XNode node)
        {
            if (ColorVariant <= 0 || node.Str("recolorEnable") != "true") return null;
            var raw = p.Root.Str("recolorTable");
            if (raw == null) return null;
            var list = raw.Split(',').Select(ColorVariants.Normalize).ToList();
            return ColorVariant < list.Count && list[ColorVariant].Length > 0 ? list[ColorVariant] : null;
        }

        /// <summary>Картинка, помножена на колір (біла стає кольоровою; прозорість зберігається)</summary>
        BitmapSource Image(string src, string hex)
        {
            if (hex == null) return Image(src);
            if (src == null) return null;
            var norm = MemoryStorage.Normalize(src);
            return p.Images.Get(norm + "#tint" + hex, () =>
            {
                var d = p.File(norm);
                var png = d == null ? null : Png.Decode(d);
                if (png == null) return null;
                double r = Convert.ToInt32(hex.Substring(1, 2), 16) / 255.0, g = Convert.ToInt32(hex.Substring(3, 2), 16) / 255.0, b = Convert.ToInt32(hex.Substring(5, 2), 16) / 255.0;
                var px = (byte[])png.Px.Clone();
                for (int i = 0; i + 3 < px.Length; i += 4)
                {
                    px[i] = (byte)Math.Round(px[i] * r); px[i + 1] = (byte)Math.Round(px[i + 1] * g); px[i + 2] = (byte)Math.Round(px[i + 2] * b);
                }
                return new RgbaImage(png.W, png.H, px).ToBitmap();
            });
        }

        // MARK: Малювання

        /// <summary>Тема на полотні розміру пристрою. layers — лише шари з цими номерами; opaque: false — без фону теми.</summary>
        public RenderResult Render(int theme, double scale, Func<int, bool> layers = null, bool opaque = true)
        {
            var dev = p.Meta.Device;
            var boxes = new List<LayerBox>();
            var dv = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
            TextOptions.SetTextRenderingMode(dv, TextRenderingMode.Grayscale);
            using (var dc = dv.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(scale, scale));
                if (opaque) dc.DrawRectangle(Imaging.Brush(p.Theme(theme)?.Str("bgColor") ?? "#000000"), null, new Rect(0, 0, dev.Width, dev.Height));
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, dev.Width, dev.Height)));
                var ls = p.Layouts(theme);
                for (int i = 0; i < ls.Count; i++)
                {
                    if (layers != null && !layers(i)) continue;
                    boxes.Add(Box(ls[i], dc));
                }
                dc.Pop();
                dc.Pop();
            }
            int w = Math.Max(1, (int)Math.Round(dev.Width * scale)), h = Math.Max(1, (int)Math.Round(dev.Height * scale));
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return new RenderResult { Image = rtb, Boxes = boxes };
        }

        /// <summary>Рамка видимих пікселів ресурсу (від точки 0,0): прозорі краї картинок не враховуються</summary>
        public Rect? VisibleBounds(XNode res)
        {
            var b0 = Draw(res, new Point(0, 0), null, 0);
            if (!b0.HasValue || b0.Value.Width < 1 || b0.Value.Height < 1 || b0.Value.Width > 4000 || b0.Value.Height > 4000) return b0;
            var b = b0.Value;
            int w = (int)Math.Ceiling(b.Width), h = (int)Math.Ceiling(b.Height);
            var img = Imaging.Render(w, h, dc => Draw(res, new Point(-b.X, -b.Y), dc, 0));
            int minX = w, maxX = -1, minY = h, maxY = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (img.Px[(y * w + x) * 4 + 3] > 12)
                    {
                        if (x < minX) minX = x; if (x > maxX) maxX = x;
                        if (y < minY) minY = y; if (y > maxY) maxY = y;
                    }
            if (maxX < 0) return b;
            return new Rect(b.X + minX, b.Y + minY, maxX - minX + 1, maxY - minY + 1);
        }

        LayerBox Box(XNode l, DrawingContext dc)
        {
            Point o;
            if (!Overrides.TryGetValue(l, out o)) o = new Point(l.Int("x"), l.Int("y"));
            var r = Draw(Pick(l.Str("ref")), o, dc, 0);
            return new LayerBox { Layout = l, Rect = r ?? new Rect(o.X, o.Y, 16, 16) };
        }

        /// <summary>Чи є видимі пікселі шару біля точки (у пікселях браслета). Для вибору клацанням: прозорі ділянки рамки
        /// (середина кільця дуги, поля картинки) не перекривають шари під ними.</summary>
        public bool OpaqueNear(XNode l, Point pt, int radius = 5)
        {
            Point o;
            if (!Overrides.TryGetValue(l, out o)) o = new Point(l.Int("x"), l.Int("y"));
            int n = radius * 2 + 1;
            var img = Imaging.Render(n, n, dc => Draw(Pick(l.Str("ref")), new Point(o.X - pt.X + radius, o.Y - pt.Y + radius), dc, 0));
            for (int i = 0; i < n * n; i++) if (img.Px[i * 4 + 3] > 24) return true;
            return false;
        }

        /// <summary>Рамки шарів теми без малювання — для інспектора й вирівнювання</summary>
        public List<LayerBox> Boxes(int theme) => p.Layouts(theme).Select(l => Box(l, null)).ToList();

        int Value(XNode res) => Val(res.Str("source"));

        static void Put(DrawingContext dc, ImageSource img, Rect r) { if (dc != null) dc.DrawImage(img, r); }

        static Rect Union(Rect? a, Rect b) => a.HasValue ? Rect.Union(a.Value, b) : b;

        /// <summary>Екран, який малює код циферблата (Lua). Малюється в пікселях браслета, як і картинки, далі збільшується разом з ними.</summary>
        Rect? DrawLua(XNode res, Point o, DrawingContext dc)
        {
            var name = res.Str("filename");
            if (name == null || !name.EndsWith(".lua")) return null;
            var dev = p.Meta.Device;
            var r = new Rect(o.X, o.Y, dev.Width, dev.Height);
            if (dc == null) return r;
            var items = LuaPreview.Run(MemoryStorage.Normalize(name), p.Files, dev.Width, dev.Height, ColorVariant, LangPack.Lang, Val);
            BitmapSource Make() => LuaPreview.Draw(items, dev.Width, dev.Height, path => { var d = p.File(path); return d == null ? null : Png.Decode(d); });
            // живий час дає щоразу новий вигляд: його не зберігаємо
            var img = string.IsNullOrEmpty(items) ? LuaFallback(res) : Live ? Make() : p.Images.Get("#lua" + items, Make);
            if (img != null) Put(dc, img, new Rect(o.X, o.Y, img.PixelWidth, img.PixelHeight));
            return r;
        }

        /// <summary>Код не вдалося показати, а крім нього в стилі нічого немає: готова картинка стилю з файла</summary>
        BitmapSource LuaFallback(XNode res)
        {
            var link = "@" + res.Str("name");
            int n = p.Themes.ToList().FindIndex(th => th.All("Layout").Any(l => l.Str("ref") == link));
            if (n < 0 || p.Layouts(n).Any(l => p.ResourceRef(l.Str("ref"))?.Tag != "File")) return null;
            return Image(p.ResourceRef(p.Theme(n)?.Str("preview"))?.Str("src"));
        }

        /// <summary>Малює ресурс; повертає рамку (dc == null — лише вимірювання).</summary>
        public Rect? Draw(XNode res, Point o, DrawingContext dc, int depth)
        {
            if (res == null || depth >= 6) return null;
            // «Показувати: Та сама одиниця»: браслет ховає елемент, якщо одиниця його джерела не збігається з налаштуванням
            // (у превʼю одиниця температури — °C, тож ховаються джерела °F; перевірено на браслеті)
            if (res.Str("renderRule") == "hideWhenUnitMismatch" && (res.Str("source") ?? "").Contains("Fahrenheit")) return null;
            switch (res.Tag)
            {
                case "Image":
                {
                    var img = Image(res.Str("src"));
                    if (img == null) return null;
                    var r = new Rect(o.X, o.Y, img.PixelWidth, img.PixelHeight);
                    Put(dc, img, r); return r;
                }
                case "ImageArray":
                {
                    var img = Frames(res).FirstOrDefault();
                    if (img == null) return null;
                    var r = new Rect(o.X, o.Y, img.PixelWidth, img.PixelHeight);
                    Put(dc, img, r); return r;
                }
                case "Sprite":
                {
                    var fr = Frames(Pick(res.Str("ref")));
                    if (fr.Count == 0) return null;
                    var img = fr[SpriteFrame(res, fr.Count, Time)];
                    var r = new Rect(o.X, o.Y, img.PixelWidth, img.PixelHeight);
                    Put(dc, img, r); return r;
                }
                case "File": return DrawLua(res, o, dc);
                case "DataItemImageNumber": return DrawNumber(res, o, dc);
                case "DataItemImageValues":
                {
                    var fr = Frames(Pick(res.Str("ref")));
                    if (fr.Count == 0) return null;
                    var prm = res.All("Param").Select(x => x.Int("value")).ToList();
                    int v = Value(res), idx = 0;
                    // без порогів (Param) браслет бере картинку за номером: значення 3 — картинка 3
                    if (prm.Count == 0) idx = Math.Max(0, v);
                    for (int i = 0; i < prm.Count; i++) if (v >= prm[i]) idx = i;
                    var img = fr[Math.Min(idx, fr.Count - 1)];
                    var r = new Rect(o.X, o.Y, img.PixelWidth, img.PixelHeight);
                    Put(dc, img, r); return r;
                }
                case "DataItemPointer": return DrawPointer(res, o, dc);
                case "DataItemArcProgressBar": return DrawArc(res, o, dc);
                case "DataItemLineProgressBar": return DrawLine(res, o, dc);
                case "DataItemText": return DrawText(res, o, dc);
                case "Widget":
                {
                    Rect? u = null;
                    var items = res.All("Item");
                    var offs = WidgetOffsets(res, depth);
                    // браслет обрізає вміст рядка/колонки межами віджета вздовж головної осі (поперек — ні)
                    var wdir = res.Str("flex_direction");
                    bool clipMain = dc != null && (wdir == "row" || wdir == "column") && res.Has("w") && res.Has("h");
                    if (clipMain)
                    {
                        const double big = 10000;
                        double cw = res.Int("w"), ch = res.Int("h");
                        dc.PushClip(new RectangleGeometry(wdir == "row" ? new Rect(o.X, o.Y - big, cw, 2 * big + ch) : new Rect(o.X - big, o.Y, 2 * big + cw, ch)));
                    }
                    for (int i = 0; i < items.Count; i++)
                    {
                        var r = Draw(Pick(items[i].Str("ref")), new Point(o.X + offs[i].X, o.Y + offs[i].Y), dc, depth + 1);
                        if (r.HasValue) u = Union(u, r.Value);
                    }
                    if (clipMain) dc.Pop();
                    if (res.Has("w") && res.Has("h")) u = new Rect(o.X, o.Y, Math.Max(0, res.Int("w")), Math.Max(0, res.Int("h")));
                    return u;
                }
                case "Slot":
                {
                    // у редакторі показуємо вибраний віджет слота (типово — перший)
                    var items = res.All("Item");
                    if (items.Count == 0) return null;
                    var choice = SlotChoice.TryGetValue(res.Str("name") ?? "", out var ci) ? ci : WidgetSlots.Shown(p, res);
                    var it = items[Math.Min(Math.Max(0, choice), items.Count - 1)];
                    return Draw(Pick(it.Str("ref")), o, dc, depth + 1);
                }
                default: return null;
            }
        }

        /// <summary>Зсуви елементів віджета від його лівого верхнього кута. Без flex_direction — x/y елементів;
        /// з flex_direction (row/column) — один за одним з проміжком gap, вирівнювання justify_content / align_items.</summary>
        public List<Point> WidgetOffsets(XNode w, int depth = 0)
        {
            var items = w.All("Item");
            var dir = w.Str("flex_direction");
            if (dir != "row" && dir != "column") return items.Select(i => new Point(i.Int("x"), i.Int("y"))).ToList();
            bool row = dir == "row";
            int gap = w.Int("gap");
            var rects = items.Select(i =>
            {
                var res = Pick(i.Str("ref"));
                if (res != null && res.Tag == "DataItemImageNumber" && res.Int("rotation") % 360 != 0)
                {
                    // як браслет: повернуте число займає в ряду/колонці власний слот, а саме малюється з поворотом навколо його лівого верхнього кута
                    bool was = ignoreRotation; ignoreRotation = true;
                    var bs = Draw(res, new Point(0, 0), null, depth + 1) ?? new Rect(0, 0, 0, 0);
                    ignoreRotation = was;
                    double fw = Frames(Pick(res.Str("ref"))).FirstOrDefault()?.PixelWidth ?? 0;
                    var (sw, sh) = RotatedSlot(bs.Width, bs.Height, fw, res.Int("rotation"));
                    return new Rect(0, 0, sw, sh);
                }
                var bb = Draw(res, new Point(0, 0), null, depth + 1) ?? new Rect(0, 0, 0, 0);
                // як браслет (фото Band 10 і Band 11, test-flex-complex): у рядку/колонці слот числа має його справжню ширину, а точка прив'язки
                // стоїть на лівому краї слота, тож число з align center/right малюється лівіше слота (центр/правий край числа — на лівому краї слота)
                if (res != null && res.Tag == "DataItemImageNumber") bb = new Rect(0, bb.Y, bb.Width, bb.Height);
                return bb;
            }).ToList();
            double main = rects.Sum(r => row ? r.Width : r.Height) + gap * Math.Max(0, rects.Count - 1);
            double cross = rects.Count == 0 ? 0 : rects.Max(r => row ? r.Height : r.Width);
            double W = w.Has("w") ? w.Int("w") : (row ? main : cross), H = w.Has("h") ? w.Int("h") : (row ? cross : main);
            double box = row ? W : H, boxCross = row ? H : W;
            string jc = w.Str("justify_content") ?? "flex-start", ai = w.Str("align_items") ?? "flex-start";
            // як на браслеті: align_content ставить усю групу (ширина = найширший елемент), align_items — елементи в групі
            string ac = w.Str("align_content") ?? "flex-start";
            double groupOff = ac == "center" ? (boxCross - cross) / 2 : (ac == "flex-end" || ac == "end" || ac == "right") ? boxCross - cross : 0;
            double pos = jc == "center" ? (box - main) / 2 : jc == "flex-end" ? box - main : 0;
            var outp = new List<Point>();
            foreach (var r in rects)
            {
                double len = row ? r.Width : r.Height, th = row ? r.Height : r.Width;
                double c = groupOff + (ai == "center" ? (cross - th) / 2 : (ai == "flex-end" || ai == "end" || ai == "right") ? cross - th : 0);
                outp.Add(row ? new Point(pos - r.X, c - r.Y) : new Point(c - r.X, pos - r.Y));
                pos += len + gap;
            }
            return outp;
        }

        /// <summary>Слот повернутого числа в рядку/колонці на браслеті (виміряно на Band 10, test-flex4): 0°–15° як є; до 45° вужчий на ~6;
        /// 90°: ширина ≈ цифри, висота = довжина числа; 180° і 270°: ширина ≈ цифри, висота = висота числа; між ними — лінійно</summary>
        public static (double, double) RotatedSlot(double w, double h, double fw, int degrees)
        {
            double a = ((degrees % 360) + 360) % 360;
            static double L(double x, double y, double t) => x + (y - x) * t;
            if (fw <= 0) fw = w;
            if (a < 15) return (w, h);
            if (a < 45) return (L(w, w - 6, (a - 15) / 30), h);
            if (a < 90) { var t = (a - 45) / 45; return (L(w - 6, fw, t), L(h, w, t)); }
            if (a < 180) return (fw, L(w, h, (a - 90) / 90));
            if (a < 270) return (fw, h);
            return (L(fw, w, (a - 270) / 90), h);
        }

        /// <summary>Кадр анімації: interval мс на кадр; repeatCount 0 — без кінця, інакше після повторів лишається останній</summary>
        public static int SpriteFrame(XNode res, int count, double time)
        {
            int step = (int)(time * 1000) / Math.Max(1, res.Int("interval", 100));
            int repeats = res.Int("repeatCount");
            if (repeats > 0 && step >= count * repeats) return count - 1;
            return step % count;
        }

        double Fraction(XNode res)
        {
            double v = Value(res);
            double start = res.Has("valueStartSource") ? 0 : res.Int("valueStart");
            double range = res.Has("valueRangeSource") ? 100 : res.Int("valueRange");
            if (range == 0) return 0;
            return Math.Min(Math.Max((v - start) / range, 0), 1);
        }

        Rect? DrawNumber(XNode res, Point o, DrawingContext dc)
        {
            var fr = Frames(Pick(res.Str("ref")));
            // кадрів може бути менше за 10: так роблять перемикачі стану (2 кадри для «не турбувати», Bluetooth)
            if (fr.Count == 0) return null;
            int total = res.Int("totalDigits");
            // від'ємне число: перед цифрами — кадр 10 набору (мінус), якщо він є; як на браслеті
            bool neg = Value(res) < 0 && fr.Count > 10;
            // дробова частина: прошивка форматує значення як справжнє число (4.941 км при 2 знаках → «4.94»),
            // кадр 11 — крапка, і вона займає клітинку, тому totalDigits рахує й її
            int dec = res.Int("decimalDigits");
            bool hasDot = dec > 0 && fr.Count > 11;
            double real = Math.Abs((double)Value(res)) / SampleData.Divisor(res.Str("source"));
            var s = hasDot ? (Math.Floor(real * Math.Pow(10, dec) + 1e-9) / Math.Pow(10, dec)).ToString("F" + dec, CultureInfo.InvariantCulture)
                           : ((long)real).ToString(CultureInfo.InvariantCulture);
            // trailingZero вимкнено і дробова частина вся з нулів: браслет показує лише ціле, без крапки й нулів (перевірено на браслеті)
            if (hasDot && !res.Bool("trailingZero")) { int dp = s.IndexOf('.'); if (dp >= 0 && s.Substring(dp + 1).Trim('0').Length == 0) s = s.Substring(0, dp); }
            if (res.Bool("leadingZero") && total > 0 && s.Length < total) s = new string('0', total - s.Length) + s;
            if (total > 0 && s.Length > total) s = s.Substring(s.Length - total);
            double dotShift = (sbyte)res.Int("decimalOffsetX");
            double space = (sbyte)res.Int("space");
            double fw = fr[0].PixelWidth, fh = fr[0].PixelHeight;
            var unit = Image(Pick(res.Str("unitIcon"))?.Str("src"));
            int cells = s.Length + (neg ? 1 : 0);
            double contentW = cells * fw + Math.Max(0, cells - 1) * space;
            if (unit != null) contentW += unit.PixelWidth;
            // x макета — точка прив'язки, як на браслеті: left — лівий край числа, center — середина, right — правий край
            double x = o.X;
            switch (res.Str("align"))
            {
                case "right": case "flex-end": x = o.X - contentW; break;
                case "center": x = o.X - contentW / 2; break;
            }
            var r = new Rect(x, o.Y, contentW, fh);
            // поворот: за годинниковою, навколо точки макета (x, y) — точки прив'язки (left: лівий край, center: середина,
            // right: правий край), як на браслеті (перевірено фото Band 10: left/center/right × 45/90/180/270)
            double rot = ignoreRotation ? 0 : res.Int("rotation");
            bool rotated = rot != 0 && dc != null;
            if (rotated) dc.PushTransform(new RotateTransform(rot, o.X, o.Y));
            try
            {
                if (neg) { Put(dc, fr[10], new Rect(x, o.Y, fw, fh)); x += fw + space; }
                foreach (var ch in s)
                {
                    if (ch == '.') { Put(dc, fr[11], new Rect(x + dotShift, o.Y, fw, fh)); x += fw + space; continue; }
                    int d = ch - '0';
                    if (d >= 0 && d < fr.Count) Put(dc, fr[d], new Rect(x, o.Y, fw, fh));
                    x += fw + space;
                }
                if (unit != null)
                {
                    var ur = new Rect(x - space, o.Y, unit.PixelWidth, unit.PixelHeight);
                    Put(dc, unit, ur);
                    return RotatedBounds(Rect.Union(r, ur), o, rot);
                }
                return RotatedBounds(r, o, rot);
            }
            finally { if (rotated) dc.Pop(); }
        }

        /// <summary>Рамка виділення повернутого елемента: обмежувальний прямокутник його кутів після повороту навколо точки макета</summary>
        static Rect RotatedBounds(Rect r, Point p, double degrees)
        {
            if (degrees == 0) return r;
            double a = degrees * Math.PI / 180, cs = Math.Cos(a), sn = Math.Sin(a);
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            foreach (var c in new[] { r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft })
            {
                double nx = p.X + (c.X - p.X) * cs - (c.Y - p.Y) * sn, ny = p.Y + (c.X - p.X) * sn + (c.Y - p.Y) * cs;
                x0 = Math.Min(x0, nx); y0 = Math.Min(y0, ny); x1 = Math.Max(x1, nx); y1 = Math.Max(y1, ny);
            }
            return new Rect(x0, y0, x1 - x0, y1 - y0);
        }

        Rect? DrawPointer(XNode res, Point o, DrawingContext dc)
        {
            var img = Frames(Pick(res.Str("ref"))).FirstOrDefault();
            if (img == null) return null;
            double px = res.Int("pivotX"), py = res.Int("pivotY");
            double a = res.Int("angleStart") + res.Int("angleRange") * Fraction(res);
            if (dc != null)
            {
                dc.PushTransform(new RotateTransform(a, o.X + px, o.Y + py));
                dc.DrawImage(img, new Rect(o.X, o.Y, img.PixelWidth, img.PixelHeight));
                dc.Pop();
            }
            // рамка — коло, яке описує стрілка
            double rad = Math.Max(Math.Sqrt(px * px + py * py), Math.Sqrt(Math.Pow(img.PixelWidth - px, 2) + Math.Pow(img.PixelHeight - py, 2)));
            return new Rect(o.X + px - rad, o.Y + py - rad, rad * 2, rad * 2);
        }

        /// <summary>Сектор кола: 0° — угорі, за годинниковою стрілкою</summary>
        static Geometry Pie(Point c, double r, double a0, double span)
        {
            if (Math.Abs(span) >= 360) return new EllipseGeometry(c, r, r);
            Point At(double deg) { double t = deg * Math.PI / 180; return new Point(c.X + r * Math.Sin(t), c.Y - r * Math.Cos(t)); }
            var fig = new PathFigure { StartPoint = c, IsClosed = true };
            fig.Segments.Add(new LineSegment(At(a0), false));
            fig.Segments.Add(new ArcSegment(At(a0 + span), new Size(r, r), 0, Math.Abs(span) > 180,
                                            span >= 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, false));
            var g = new PathGeometry();
            g.Figures.Add(fig);
            return g;
        }

        Rect? DrawArc(XNode res, Point o, DrawingContext dc)
        {
            Rect? u = null;
            var bg = Image(Pick(res.Str("bg"))?.Str("src"));
            if (bg != null) { var r0 = new Rect(o.X, o.Y, bg.PixelWidth, bg.PixelHeight); Put(dc, bg, r0); u = r0; }
            var fg = Frames(Pick(res.Str("ref"))).FirstOrDefault();
            if (fg == null) return u;
            var r = new Rect(o.X, o.Y, fg.PixelWidth, fg.PixelHeight);
            var c = new Point(o.X + res.Int("pivotX"), o.Y + res.Int("pivotY"));
            double rad = res.Int("barRadius") + res.Int("barWidth");
            double a0 = res.Int("angleStart"), span = res.Int("angleRange") * Fraction(res);
            if (dc != null && Math.Abs(span) > 0.01)
            {
                // круглі кінці: як на браслеті (endingStyle=round) — і на початку, і на кінці заповнення півколо
                // радіусом у пів товщини. Сектор + два кола; працює й для повного кільця, де в картинці кінців немає.
                Geometry clip = Pie(c, rad + 4, a0, span);
                bool round = res.Str("endingStyle") != "normal" && res.Int("barWidth") > 0;
                if (round)
                {
                    double br = res.Int("barRadius"), hw = res.Int("barWidth") / 2.0;
                    Point P(double deg) => new Point(c.X + br * Math.Sin(deg * Math.PI / 180), c.Y - br * Math.Cos(deg * Math.PI / 180));
                    // справжнє обʼєднання (напрям обходу сектора не «вирізає» перетин з колами)
                    clip = new CombinedGeometry(GeometryCombineMode.Union, clip,
                        new CombinedGeometry(GeometryCombineMode.Union, new EllipseGeometry(P(a0), hw, hw), new EllipseGeometry(P(a0 + span), hw, hw)));
                }
                dc.PushClip(clip);
                dc.DrawImage(fg, r);
                dc.Pop();
            }
            // крапка-індикатор на кінці заповнення
            var ind = Image(Pick(res.Str("indicatorImage"))?.Str("src"));
            if (ind != null)
            {
                double ir = res.Has("indicatorRadius") ? res.Int("indicatorRadius") : res.Int("barRadius");
                double a = (a0 + span) * Math.PI / 180;
                double ix = c.X + ir * Math.Sin(a), iy = c.Y - ir * Math.Cos(a);
                Put(dc, ind, new Rect(ix - ind.PixelWidth / 2.0, iy - ind.PixelHeight / 2.0, ind.PixelWidth, ind.PixelHeight));
            }
            return Union(u, r);
        }

        Rect? DrawLine(XNode res, Point o, DrawingContext dc)
        {
            Rect? u = null;
            var bg = Image(Pick(res.Str("bg"))?.Str("src"));
            if (bg != null) { var r0 = new Rect(o.X, o.Y, bg.PixelWidth, bg.PixelHeight); Put(dc, bg, r0); u = r0; }
            var fg = Frames(Pick(res.Str("ref"))).FirstOrDefault();
            if (fg == null) return u;
            var r = new Rect(o.X, o.Y, fg.PixelWidth, fg.PixelHeight);
            double f = Fraction(res);
            double sx = res.Int("startX"), ex = res.Int("endX"), sy = res.Int("startY"), ey = res.Int("endY");
            if (sx != ex && sy != ey)
            {
                // похила лінія: заповнення до точки start + (end − start)·f, межа — перпендикуляр до лінії
                double len = Math.Sqrt((ex - sx) * (ex - sx) + (ey - sy) * (ey - sy));
                double ux = (ex - sx) / len, uy = (ey - sy) / len, nx = -uy, ny = ux, big = 2000, t = len * f;
                if (dc != null && f > 0)
                {
                    Point Q(double a, double b) => new Point(o.X + sx + ux * a + nx * b, o.Y + sy + uy * a + ny * b);
                    var fig = new PathFigure { StartPoint = Q(-big, -big), IsClosed = true };
                    fig.Segments.Add(new LineSegment(Q(t, -big), false));
                    fig.Segments.Add(new LineSegment(Q(t, big), false));
                    fig.Segments.Add(new LineSegment(Q(-big, big), false));
                    var geo = new PathGeometry();
                    geo.Figures.Add(fig);
                    dc.PushClip(geo);
                    dc.DrawImage(fg, r);
                    dc.Pop();
                }
                return Union(u, r);
            }
            // заповнення від початку лінії: початковий кінець (заокруглений теж) лишається цілим, обрізається лише кінець за f
            Rect clip;
            if (Math.Abs(ex - sx) >= Math.Abs(ey - sy))
            {
                double e = o.X + sx + (ex - sx) * f;
                clip = ex >= sx ? new Rect(r.X, r.Y, Math.Max(0, e - r.X), r.Height) : new Rect(e, r.Y, Math.Max(0, r.Right - e), r.Height);
            }
            else
            {
                double e = o.Y + sy + (ey - sy) * f;
                clip = ey >= sy ? new Rect(r.X, r.Y, r.Width, Math.Max(0, e - r.Y)) : new Rect(r.X, e, r.Width, Math.Max(0, r.Bottom - e));
            }
            if (f <= 0) clip = Rect.Empty;
            if (dc != null && clip.Width > 0 && clip.Height > 0)
            {
                dc.PushClip(new RectangleGeometry(clip));
                dc.DrawImage(fg, r);
                dc.Pop();
            }
            return Union(u, r);
        }

        // MARK: Текст (браслет малює своїм шрифтом — на полотні наближено)

        static readonly Dictionary<string, FontWeight> Weights = new Dictionary<string, FontWeight>
        {
            ["thin"] = FontWeights.Thin, ["extralight"] = FontWeights.ExtraLight, ["light"] = FontWeights.Light,
            ["regular"] = FontWeights.Normal, ["normal"] = FontWeights.Normal, ["medium"] = FontWeights.Medium,
            ["semibold"] = FontWeights.SemiBold, ["demibold"] = FontWeights.Bold, ["bold"] = FontWeights.Bold, ["heavy"] = FontWeights.Heavy,
        };

        public static Typeface TextFont(string weight)
        {
            FontWeight w;
            if (!Weights.TryGetValue((weight ?? "regular").ToLowerInvariant(), out w)) w = FontWeights.Normal;
            return new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, w, FontStretches.Normal);
        }

        static FormattedText Fmt(string s, Typeface tf, double size, Brush b)
            => new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, size, b, 1.0);

        /// <summary>Значення джерела для тексту: числове — число, рядкове (назва містить «String») — назва дня/місяця англійською, як на браслеті.</summary>
        string TextVal(string src)
        {
            if (!src.Contains("String")) return Val(src).ToString();
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var now = DateTime.Now;
            string t;
            if (src.Contains("Week")) t = src.Contains("Full") ? now.ToString("dddd", ci) : now.ToString("ddd", ci);
            else if (src.Contains("Month")) t = src.Contains("Full") ? now.ToString("MMMM", ci) : now.ToString("MMM", ci);
            else return src;
            return src.Contains("Upper") ? t.ToUpperInvariant() : src.Contains("Lower") ? t.ToLowerInvariant() : t;
        }

        Rect? DrawText(XNode res, Point o, DrawingContext dc)
        {
            var s = res.Str("string") ?? "";
            foreach (var c in res.All("Content"))
            {
                var src = c.Str("source");
                if (src == null) continue;
                int i = s.IndexOf("%s", StringComparison.Ordinal), j = s.IndexOf("%d", StringComparison.Ordinal);
                if (i < 0 || (j >= 0 && j < i)) i = j;
                if (i >= 0) s = s.Substring(0, i) + TextVal(src) + s.Substring(i + 2);
            }
            bool arc = (res.Str("style") ?? "normal") != "normal";
            double h0 = Math.Max(res.Int("h"), 1);
            double size = res.Has("fontSize") ? Math.Max(res.Int("fontSize"), 1) : Math.Max(10, h0 * 0.8);
            // браслет малює лише ті ваги, що в нього є; збережена вага файла не змінюється (BandFontRules, BAND_TESTS.md)
            var eff = BandFontRules.Effective(res.Str("fontId"), res.Str("fontWeight"));
            if (eff.Broken) size = 18;
            var tf = TextFont(eff.Weight);
            var brush = Imaging.Brush(res.Str("color") ?? "#FFFFFF", Math.Max(0, Math.Min(100, res.Int("opacity", 100))) / 100.0);
            if (arc) return DrawArcText(s, res, o, dc, tf, size, brush);
            double w = Math.Max(res.Int("w"), 1), h = h0;
            var r = new Rect(o.X, o.Y, w, h);
            if (dc == null || s.Length == 0) return r;
            var ft = Fmt(s, tf, size, brush);
            bool wrap = res.Str("longMode") == "wrap";
            var align = res.Str("align");
            if (wrap)
            {
                ft.MaxTextWidth = w;
                ft.TextAlignment = align == "center" ? TextAlignment.Center : align == "right" ? TextAlignment.Right : TextAlignment.Left;
                int ls = res.Int("lineSpace");
                if (ls != 0) ft.LineHeight = Math.Max(1, size * 1.3 + ls);
            }
            double tw = wrap ? w : ft.WidthIncludingTrailingWhitespace, th = ft.Height;
            double dx = 0;
            if (!wrap) dx = align == "center" ? (w - tw) / 2 : align == "right" ? w - tw : 0;
            double rot = res.Int("rotation");
            if (rot != 0) dc.PushTransform(new RotateTransform(rot, r.X, r.Y));   // навколо лівого верхнього кута, як у документації
            dc.PushClip(new RectangleGeometry(r));
            dc.DrawText(ft, new Point(r.X + dx, r.Y + Math.Max(0, (h - th) / 2)));
            dc.Pop();
            if (rot != 0) dc.Pop();
            return r;
        }

        /// <summary>Текст дугою: коло радіуса radius, рамка — квадрат 2r від точки макета; 0° — угорі, за годинниковою</summary>
        Rect? DrawArcText(string s, XNode res, Point o, DrawingContext dc, Typeface tf, double size, Brush brush)
        {
            double r = Math.Max(res.Int("radius"), 1);
            var box = new Rect(o.X, o.Y, r * 2, r * 2);
            if (dc == null || s.Length == 0) return box;
            double cx = box.X + r, cy = box.Y + r, kern = res.Int("letterSpace");
            var glyphs = s.Select(ch => Fmt(ch.ToString(), tf, size, brush)).ToList();
            var widths = glyphs.Select(g => g.WidthIncludingTrailingWhitespace + kern).ToList();
            double total = widths.Sum();
            double lineH = glyphs.Count > 0 ? glyphs[0].Height : size;
            double ascent = glyphs.Count > 0 ? glyphs[0].Baseline : size * 0.8;
            var va = res.Str("verticalAlign") ?? "top";
            double mid = va == "center" ? r - lineH / 2 : va == "bottom" ? r - lineH : r;
            double rr = Math.Max(1, va == "top" ? r - ascent : mid);
            double a0 = res.Int("startAngle"), span = res.Int("span");
            double textAngle = total / rr * 180 / Math.PI;
            var al = res.Str("align") ?? "center";
            double a = al == "left" ? a0 : al == "right" ? a0 + span - textAngle : a0 + (span - textAngle) / 2;
            for (int i = 0; i < glyphs.Count; i++)
            {
                double wch = widths[i];
                double half = wch / 2 / rr * 180 / Math.PI;
                double ang = a + half, t = ang * Math.PI / 180;
                double px = cx + rr * Math.Sin(t), py = cy - rr * Math.Cos(t);
                dc.PushTransform(new RotateTransform(ang, px, py));
                dc.DrawText(glyphs[i], new Point(px - (wch - kern) / 2, py - ascent));
                dc.Pop();
                a += wch / rr * 180 / Math.PI;
            }
            return box;
        }
    }
}
