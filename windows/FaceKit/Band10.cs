// SPDX-License-Identifier: MIT
// Обмеження Xiaomi Smart Band 10 / 11, знайдені на справжніх циферблатах (Б-1: циферблат із фото-фоном зламав прошивку):
//  • у 11 циферблатах Band 10 (14 382 картинки) усі зображення — indexed8; RGB565A8 і RGBA32 не трапляються жодного разу;
//  • DataItemText немає в жодному з 400+ відомих циферблатів — на браслеті не перевірено.
// Тут: зменшення до 256 кольорів (разом із прозорістю), виправлення сховища перед збиранням і перелік ризиків.

using System;
using System.Collections.Generic;
using System.Linq;

namespace BandFace.Faces
{
    public static class Band10
    {
        /// <summary>Картинка, що вміщається в indexed8 (≤ 256 різних RGBA). Якщо вже вміщається — та сама.
        /// Медіанний поділ у просторі R5 G5 B5 A3; майже прозорі пікселі (альфа &lt; 8) — один прозорий колір.
        /// Пам'ять — лише по зайнятих комірках простору (раніше 6 масивів по 262 144 на кожен виклик); результат той самий.</summary>
        public static RgbaImage To256(RgbaImage img)
        {
            var px = img.Px;
            int n = img.W * img.H;
            if (n == 0 || FaceCatalog.ColorCount(px) <= 256) return img;
            // зайняті комірки: компактний індекс; ключ комірки, кількість і суми каналів
            var slot = new Dictionary<int, int>(4096);
            var keyOf = new List<int>(); var count = new List<long>();
            var sr = new List<long>(); var sg = new List<long>(); var sb = new List<long>(); var sa = new List<long>();
            var cell = new int[n];                    // комірка кожного пікселя (-1 — прозорий)
            bool clear = false;
            for (int i = 0; i < n; i++)
            {
                int o = i * 4, a = px[o + 3];
                if (a < 8) { clear = true; cell[i] = -1; continue; }
                int k = Key(px, o);
                if (!slot.TryGetValue(k, out int c))
                {
                    c = keyOf.Count; slot[k] = c;
                    keyOf.Add(k); count.Add(0); sr.Add(0); sg.Add(0); sb.Add(0); sa.Add(0);
                }
                count[c]++; sr[c] += px[o]; sg[c] += px[o + 1]; sb[c] += px[o + 2]; sa[c] += a;
                cell[i] = c;
            }
            // перший поділ — усі зайняті комірки за зростанням ключа (як при обході всього простору)
            var all = Enumerable.Range(0, keyOf.Count).ToList();
            all.Sort((x, y) => keyOf[x].CompareTo(keyOf[y]));
            var boxes = new List<List<int>> { all };
            int colors = clear ? 255 : 256;
            while (boxes.Count < colors)
            {
                int best = -1, bestCh = 0;
                long bestScore = 0;
                for (int i = 0; i < boxes.Count; i++)
                {
                    var box = boxes[i];
                    if (box.Count <= 1) continue;
                    int[] lo = { 99, 99, 99, 99 }, hi = { -1, -1, -1, -1 };
                    long w = 0;
                    foreach (var c in box)
                    {
                        int k = keyOf[c];
                        for (int q = 0; q < 4; q++) { int v = Ch(k, q); if (v < lo[q]) lo[q] = v; if (v > hi[q]) hi[q] = v; }
                        w += count[c];
                    }
                    int ch = 0, span = -1;
                    for (int q = 0; q < 4; q++)
                    {
                        // альфа має 8 рівнів проти 32 у кольорів — зважуємо, щоб її різниця важила так само
                        int s = (hi[q] - lo[q]) * (q == 3 ? 4 : 1);
                        if (s > span) { span = s; ch = q; }
                    }
                    long score = span * w;
                    if (score > bestScore) { bestScore = score; best = i; bestCh = ch; }
                }
                if (best < 0) break;
                int bc = bestCh;
                var sorted = boxes[best];
                sorted = sorted.OrderBy(x => Ch(keyOf[x], bc)).ToList();   // стабільне сортування (як у iOS): за рівності лишається попередній порядок
                long total = 0;
                foreach (var c in sorted) total += count[c];
                long acc = 0;
                int cut = 1;
                for (int j = 0; j < sorted.Count; j++)
                {
                    acc += count[sorted[j]];
                    if (acc * 2 >= total) { cut = Math.Max(1, Math.Min(sorted.Count - 1, j + 1)); break; }
                }
                boxes[best] = sorted.GetRange(0, cut);
                boxes.Add(sorted.GetRange(cut, sorted.Count - cut));
            }
            // середній колір кожного поділу
            var map = new int[keyOf.Count];
            var pal = new byte[boxes.Count * 4];
            for (int i = 0; i < boxes.Count; i++)
            {
                long r = 0, g = 0, b = 0, a = 0, w = 0;
                foreach (var c in boxes[i]) { r += sr[c]; g += sg[c]; b += sb[c]; a += sa[c]; w += count[c]; map[c] = i; }
                w = Math.Max(w, 1);
                pal[i * 4] = (byte)(r / w); pal[i * 4 + 1] = (byte)(g / w); pal[i * 4 + 2] = (byte)(b / w); pal[i * 4 + 3] = (byte)(a / w);
            }
            var outPx = new byte[px.Length];
            for (int i = 0; i < n; i++)
            {
                if (cell[i] < 0) continue;     // прозорий: 0,0,0,0
                int o = i * 4, q = map[cell[i]] * 4;
                outPx[o] = pal[q]; outPx[o + 1] = pal[q + 1]; outPx[o + 2] = pal[q + 2]; outPx[o + 3] = pal[q + 3];
            }
            return new RgbaImage(img.W, img.H, outPx);
        }

        static int Key(byte[] p, int o) => (p[o] >> 3) << 13 | (p[o + 1] >> 3) << 8 | (p[o + 2] >> 3) << 3 | p[o + 3] >> 5;
        static int Ch(int k, int c) => c == 0 ? k >> 13 : c == 1 ? (k >> 8) & 31 : c == 2 ? (k >> 3) & 31 : k & 7;

        /// <summary>Звіт про перетворення в палітру</summary>
        public sealed class FixReport
        {
            /// <summary>Скільки ресурсів (Image / ImageArray) перетворено в indexed8</summary>
            public int Converted;
            /// <summary>Скільки з них мали понад 256 кольорів (було округлення кольорів)</summary>
            public int Rounded;
            /// <summary>Найбільше відхилення каналу (R, G, B, A) серед усіх картинок; 0 — усе точно</summary>
            public int MaxDeviation;
            public override string ToString() => "Перетворено в палітру: " + Converted + " ресурсів, з округленням кольорів: " + Rounded + ", макс. відхилення каналу: " + MaxDeviation;
        }

        /// <summary>Перед збиранням для Band 10/11: кожне Image / ImageArray не у форматі indexed8 стає indexed8
        /// (кадри зменшуються до 256 кольорів алгоритмом To256; якщо кольорів ≤ 256 — результат точний). Змінює лише передане сховище.</summary>
        public static int FixImages(MemoryStorage st) => FixImagesReport(st).Converted;

        public static FixReport FixImagesReport(MemoryStorage st)
        {
            var rep = new FixReport();
            if (!st.Files.TryGetValue("manifest.xml", out var xml)) return rep;
            var root = Xml.Parse(xml);
            var res = root?.First("Resources");
            if (res == null) return rep;
            foreach (var e in res.Elements)
            {
                if (e.Tag != "Image" && e.Tag != "ImageArray") continue;
                if (e.Str("format") == "indexed8") continue;
                var srcs = e.Tag == "Image" ? new List<string> { e.Str("src") } : e.All("Image").Select(i => i.Str("src")).ToList();
                bool rounded = false;
                foreach (var s in srcs.Where(x => x != null))
                {
                    var d = st.Read(s);
                    var img = d == null ? null : ImageDecoder.Decode(d);
                    if (img == null) continue;
                    var q = To256(img);
                    if (!ReferenceEquals(q, img))
                    {
                        rounded = true;
                        for (int i = 0; i < img.Px.Length; i++) rep.MaxDeviation = Math.Max(rep.MaxDeviation, Math.Abs(img.Px[i] - q.Px[i]));
                    }
                    st.Write(s, Png.Encode(img.W, img.H, q.Px));
                }
                e.Set("format", "indexed8");
                rep.Converted++;
                if (rounded) rep.Rounded++;
            }
            if (rep.Converted > 0) st.Files["manifest.xml"] = Xml.Print(root);
            return rep;
        }

        /// <summary>Елементи, яких немає в жодному відомому циферблаті Band 10 (не перевірені на браслеті): назва тегу → кількість.</summary>
        public static Dictionary<string, int> Untested(XNode root)
        {
            var o = new Dictionary<string, int>();
            var res = root?.First("Resources");
            if (res == null) return o;
            foreach (var e in res.Elements)
                if (e.Tag == "DataItemText") o[e.Tag] = (o.TryGetValue(e.Tag, out var c) ? c : 0) + 1;
            return o;
        }
    }
}
