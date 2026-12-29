// SPDX-License-Identifier: LicenseRef-BandFace
// Картинка для браслета з невеликою палітрою. Циферблат — це здебільшого рівні кольори, тож до 256 влучно підібраних кольорів
// виглядають як оригінал: навколо літер немає шуму, як у JPEG такої самої ваги. Для фото не годиться: там BandJpeg.
// Тут немає нічого від WPF, тож код перевіряється тестами.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BandFace
{
    public static class BandPng
    {
        static readonly int[] Tries = { 256, 208, 160, 128, 96, 64, 48, 32, 16 };

        /// <summary>Найбільше кольорів, з якими файл уміщається в limit байтів; null — картинка надто багатоколірна (фото, градієнт)</summary>
        /// <param name="rgb">по 3 байти на піксель</param>
        public static byte[] Encode(byte[] rgb, int w, int h, int limit, double maxError = 26)
        {
            var count = new Dictionary<int, int>();
            var px = new int[w * h];
            for (int i = 0; i < px.Length; i++)
            {
                int c = px[i] = rgb[i * 3] << 16 | rgb[i * 3 + 1] << 8 | rgb[i * 3 + 2];
                count.TryGetValue(c, out int n); count[c] = n + 1;
            }
            // майже однакові відтінки рахуємо одним, найчастішим із них: на око те саме, а палітра підбирається вдесятеро швидше
            int near = count.Count <= 256 ? 0xFFFFFF : 0xFCFCFC;   // 256 кольорів і менше вміщаються точно
            var same = count.Keys.GroupBy(c => c & near).Select(g => g.OrderByDescending(c => count[c]).ThenBy(c => c).ToArray()).OrderBy(g => g[0]).ToArray();
            var colors = same.Select(g => g[0]).ToArray();
            var uses = same.Select(g => g.Sum(c => count[c])).ToArray();
            byte[] best = null;
            for (int from = 0, to = Tries.Length; from < to;)
            {
                int middle = from == 0 && to == Tries.Length ? 0 : (from + to) / 2;   // зазвичай одразу вміщається найбільша палітра
                var palette = Palette(colors, uses, Tries[middle], out var nearest);
                double error = 0;
                for (int i = 0; i < colors.Length; i++) error += (double)Plain(colors[i], palette[nearest[i]]) * uses[i];
                byte[] file = null;
                if (error / (3.0 * px.Length) <= maxError)
                {
                    var index = new Dictionary<int, byte>();
                    for (int i = 0; i < same.Length; i++) foreach (int c in same[i]) index[c] = (byte)nearest[i];
                    file = Write(px, index, palette, w, h);
                }
                else if (middle == 0) return null;
                if (file == null) { to = middle; continue; }          // кольорів мало: треба більше
                if (file.Length > limit) { from = middle + 1; continue; }
                best = file; to = middle;
            }
            return best;
        }

        // ---------- Палітра ----------

        static int Plain(int a, int b)
        {
            int r = (a >> 16) - (b >> 16), g = (a >> 8 & 255) - (b >> 8 & 255), l = (a & 255) - (b & 255);
            return r * r + g * g + l * l;
        }

        /// <summary>Відстань між кольорами; зміна відтінку помітніша за зміну яскравості (сірий не має ставати зеленуватим)</summary>
        static double Far(int a, int b)
        {
            int r = (a >> 16) - (b >> 16), g = (a >> 8 & 255) - (b >> 8 & 255), l = (a & 255) - (b & 255);
            return r * r + g * g + l * l + 0.5 * ((r - g) * (r - g) + (l - g) * (l - g));
        }

        static int[] Palette(int[] colors, int[] uses, int k, out int[] nearest)
        {
            int n = colors.Length;
            var weight = uses.Select(u => Math.Pow(u, 0.6)).ToArray();
            nearest = new int[n];
            var p = new List<int> { colors[Array.IndexOf(uses, uses.Max())] };
            var far = colors.Select(c => Far(c, p[0])).ToArray();
            while (p.Count < Math.Min(k, n))
            {
                int best = 0;
                for (int i = 1; i < n; i++) if (far[i] * weight[i] > far[best] * weight[best]) best = i;
                p.Add(colors[best]);
                for (int i = 0; i < n; i++) far[i] = Math.Min(far[i], Far(colors[i], colors[best]));
            }
            for (int step = 0; ; step++)
            {
                bool moved = false;
                for (int i = 0; i < n; i++)
                {
                    int best = 0; double d = double.MaxValue;
                    for (int j = 0; j < p.Count; j++) { double t = Far(colors[i], p[j]); if (t < d) { d = t; best = j; } }
                    if (nearest[i] != best) { nearest[i] = best; moved = true; }
                }
                if (step > 0 && !moved || step == 8) break;
                for (int j = 0; j < p.Count; j++)
                {
                    double r = 0, g = 0, b = 0, s = 0; long all = 0; int main = -1;
                    for (int i = 0; i < n; i++)
                    {
                        if (nearest[i] != j) continue;
                        r += (colors[i] >> 16) * weight[i]; g += (colors[i] >> 8 & 255) * weight[i]; b += (colors[i] & 255) * weight[i];
                        s += weight[i]; all += uses[i];
                        if (main < 0 || uses[i] > uses[main]) main = i;
                    }
                    if (main < 0) continue;
                    // рівний колір (фон, цифри, поділки) лишається точно таким, як був
                    p[j] = uses[main] * 4L >= all ? colors[main] : (int)(r / s + 0.5) << 16 | (int)(g / s + 0.5) << 8 | (int)(b / s + 0.5);
                }
            }
            return p.ToArray();
        }

        // ---------- Файл ----------

        static byte[] Write(int[] px, Dictionary<int, byte> index, int[] palette, int w, int h)
        {
            int bits = palette.Length <= 2 ? 1 : palette.Length <= 4 ? 2 : palette.Length <= 16 ? 4 : 8;
            int row = 1 + (w * bits + 7) / 8;
            var raw = new byte[row * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    raw[y * row + 1 + x * bits / 8] |= (byte)(index[px[y * w + x]] << (8 - bits - x * bits % 8));
            var o = new MemoryStream();
            var sign = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
            o.Write(sign, 0, 8);
            Chunk(o, "IHDR", new byte[] { (byte)(w >> 24), (byte)(w >> 16), (byte)(w >> 8), (byte)w, (byte)(h >> 24), (byte)(h >> 16), (byte)(h >> 8), (byte)h, (byte)bits, 3, 0, 0, 0 });
            Chunk(o, "PLTE", palette.SelectMany(c => new[] { (byte)(c >> 16), (byte)(c >> 8), (byte)c }).ToArray());
            Chunk(o, "IDAT", Deflate(raw));
            Chunk(o, "IEND", new byte[0]);
            return o.ToArray();
        }

        static readonly uint[] Crc = Enumerable.Range(0, 256).Select(i => { uint c = (uint)i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ c >> 1 : c >> 1; return c; }).ToArray();

        static void Chunk(Stream o, string name, byte[] data)
        {
            uint crc = 0xFFFFFFFF;
            Action<byte> put = b => { o.WriteByte(b); crc = Crc[(crc ^ b) & 255] ^ crc >> 8; };
            for (int s = 24; s >= 0; s -= 8) o.WriteByte((byte)(data.Length >> s));
            foreach (char c in name) put((byte)c);
            foreach (var b in data) put(b);
            crc ^= 0xFFFFFFFF;
            for (int s = 24; s >= 0; s -= 8) o.WriteByte((byte)(crc >> s));
        }

        // ---------- Стиснення (RFC 1950 і 1951) ----------

        static readonly int[] LenBase = { 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258 };
        static readonly int[] LenBits = { 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0 };
        static readonly int[] DistBase = { 1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577 };
        static readonly int[] DistBits = { 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13 };
        static readonly int[] LenCode = Enumerable.Range(0, 259).Select(n => Array.FindLastIndex(LenBase, b => b <= Math.Max(3, n))).ToArray();
        static int DistCode(int d) { int i = 29; while (DistBase[i] > d) i--; return i; }

        /// <summary>Повільніше за звичайне стиснення, зате легше: шукаємо найдешевший поділ на повтори, кілька разів уточнюючи ціни</summary>
        public static byte[] Deflate(byte[] s)
        {
            int n = s.Length;
            // повтори для кожного місця: пари «довжина, відстань», обидві зростають
            var found = new int[n][]; var head = new int[1 << 15]; var prev = new int[n];
            for (int i = 0; i < head.Length; i++) head[i] = -1;
            var pairs = new List<int>();
            for (int i = 0; i < n; i++)
            {
                pairs.Clear();
                int max = Math.Min(258, n - i), best = 2;
                if (max >= 3)
                {
                    int hash = (s[i] * 0x9E5F ^ s[i + 1] * 0x79B1 ^ s[i + 2] * 0x3D4D) & 0x7FFF;
                    for (int j = head[hash], tries = 0; j >= 0 && i - j <= 32768 && tries < 200 && best < max; j = prev[j], tries++)
                    {
                        if (s[j + best] != s[i + best]) continue;
                        int len = 0;
                        while (len < max && s[j + len] == s[i + len]) len++;
                        if (len > best) { best = len; pairs.Add(len); pairs.Add(i - j); }
                    }
                    prev[i] = head[hash]; head[hash] = i;
                }
                found[i] = pairs.ToArray();
            }

            double[] lit = new double[286], dist = new double[30];
            for (int i = 0; i < 286; i++) lit[i] = i < 256 ? 6 : 7;
            for (int i = 0; i < 30; i++) dist[i] = 4;
            var cost = new double[n + 1]; var len_ = new int[n + 1]; var dist_ = new int[n + 1];
            byte[] smallest = null;
            for (int pass = 0; pass < 4; pass++)
            {
                for (int i = 1; i <= n; i++) cost[i] = double.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    double c = cost[i] + lit[s[i]];
                    if (c < cost[i + 1]) { cost[i + 1] = c; len_[i + 1] = 1; }
                    int from = 3;
                    for (int p = 0; p < found[i].Length; p += 2)
                    {
                        int d = found[i][p + 1], dc = DistCode(d); double b = cost[i] + dist[dc] + DistBits[dc];
                        for (int l = from; l <= found[i][p]; l++)
                        {
                            c = b + lit[257 + LenCode[l]] + LenBits[LenCode[l]];
                            if (c < cost[i + l]) { cost[i + l] = c; len_[i + l] = l; dist_[i + l] = d; }
                        }
                        from = found[i][p] + 1;
                    }
                }
                var steps = new List<int>();
                for (int i = n; i > 0; i -= len_[i]) steps.Add(i);
                steps.Reverse();
                var fl = new int[286]; var fd = new int[30];
                fl[256] = 1;
                foreach (int e in steps)
                    if (len_[e] == 1) fl[s[e - 1]]++; else { fl[257 + LenCode[len_[e]]]++; fd[DistCode(dist_[e])]++; }
                int[] sl = Sizes(fl, 15), sd = Sizes(fd, 15);
                var data = Pack(s, steps, len_, dist_, sl, sd);
                if (smallest == null || data.Length < smallest.Length) smallest = data;
                for (int i = 0; i < 286; i++) lit[i] = sl[i] > 0 ? sl[i] : 13;
                for (int i = 0; i < 30; i++) dist[i] = sd[i] > 0 ? sd[i] : 9;
            }
            return smallest;
        }

        static byte[] Pack(byte[] s, List<int> steps, int[] len, int[] dist, int[] sl, int[] sd)
        {
            var o = new MemoryStream(); o.WriteByte(0x78); o.WriteByte(0xDA);
            uint acc = 0; int have = 0;
            Action<int, int> put = (v, bits) =>
            {
                for (int i = 0; i < bits; i++)
                {
                    acc |= (uint)(v >> i & 1) << have;
                    if (++have == 8) { o.WriteByte((byte)acc); acc = 0; have = 0; }
                }
            };
            int nl = 286, nd = 30;
            while (nl > 257 && sl[nl - 1] == 0) nl--;
            while (nd > 1 && sd[nd - 1] == 0) nd--;
            // довжини кодів, самі стиснені: 16 — повтор попередньої, 17 і 18 — нулі підряд
            var all = sl.Take(nl).Concat(sd.Take(nd)).ToArray();
            var ops = new List<int[]>();
            for (int i = 0; i < all.Length;)
            {
                int run = 1;
                while (i + run < all.Length && all[i + run] == all[i]) run++;
                int v = all[i]; i += run;
                if (v == 0)
                {
                    for (; run >= 11; ) { int r = Math.Min(138, run); ops.Add(new[] { 18, r - 11, 7 }); run -= r; }
                    if (run >= 3) { ops.Add(new[] { 17, run - 3, 3 }); run = 0; }
                }
                else
                {
                    ops.Add(new[] { v, 0, 0 }); run--;
                    for (; run >= 3; ) { int r = Math.Min(6, run); ops.Add(new[] { 16, r - 3, 2 }); run -= r; }
                }
                for (; run > 0; run--) ops.Add(new[] { v, 0, 0 });
            }
            var fc = new int[19];
            foreach (var op in ops) fc[op[0]]++;
            var sc = Sizes(fc, 7);
            var order = new[] { 16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15 };
            int nc = 19;
            while (nc > 4 && sc[order[nc - 1]] == 0) nc--;
            int[] cl = Codes(sl), cd = Codes(sd), cc = Codes(sc);
            put(1, 1); put(2, 2); put(nl - 257, 5); put(nd - 1, 5); put(nc - 4, 4);
            for (int i = 0; i < nc; i++) put(sc[order[i]], 3);
            foreach (var op in ops) { put(cc[op[0]], sc[op[0]]); put(op[1], op[2]); }
            foreach (int e in steps)
            {
                if (len[e] == 1) { put(cl[s[e - 1]], sl[s[e - 1]]); continue; }
                int l = LenCode[len[e]], d = DistCode(dist[e]);
                put(cl[257 + l], sl[257 + l]); put(len[e] - LenBase[l], LenBits[l]);
                put(cd[d], sd[d]); put(dist[e] - DistBase[d], DistBits[d]);
            }
            put(cl[256], sl[256]);
            if (have > 0) o.WriteByte((byte)acc);
            uint a = 1, b = 0;
            foreach (var x in s) { a = (a + x) % 65521; b = (b + a) % 65521; }
            foreach (var x in new[] { b >> 8, b, a >> 8, a }) o.WriteByte((byte)x);
            return o.ToArray();
        }

        /// <summary>Довжини кодів Гаффмана, не довші за limit. Кодів завжди щонайменше два: набір з одного не всі декодери читають</summary>
        static int[] Sizes(int[] freq, int limit)
        {
            var f = freq.Select(x => (long)x).ToArray();
            for (int i = 0; f.Count(x => x > 0) < 2; i++) if (f[i] == 0) f[i] = 1;
            while (true)
            {
                var size = new int[f.Length];
                var nodes = f.Select((x, i) => new KeyValuePair<long, int[]>(x, new[] { i })).Where(x => x.Key > 0).ToList();
                while (nodes.Count > 1)
                {
                    nodes = nodes.OrderBy(x => x.Key).ThenBy(x => x.Value.Length).ToList();
                    var both = nodes[0].Value.Concat(nodes[1].Value).ToArray();
                    foreach (int i in both) size[i]++;
                    nodes.Add(new KeyValuePair<long, int[]>(nodes[0].Key + nodes[1].Key, both));
                    nodes.RemoveRange(0, 2);
                }
                if (size.Max() <= limit) return size;
                for (int i = 0; i < f.Length; i++) if (f[i] > 0) f[i] = f[i] / 2 + 1;   // рідкісним — коротші коди
            }
        }

        /// <summary>Коди за довжинами, біти навпаки: так їх пише DEFLATE</summary>
        static int[] Codes(int[] size)
        {
            var o = new int[size.Length]; int code = 0;
            for (int len = 1; len <= 15; len++, code <<= 1)
                for (int i = 0; i < size.Length; i++)
                    if (size[i] == len) { int r = 0; for (int b = 0; b < len; b++) r = r << 1 | code >> b & 1; o[i] = r; code++; }
            return o;
        }
    }
}
