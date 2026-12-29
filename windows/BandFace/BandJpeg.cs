// SPDX-License-Identifier: LicenseRef-BandFace
// Картинка для екрана браслета: точний розмір і власне стиснення JPEG.
// Вбудований у Windows кодер зберігає колір удвічі меншим (кольорові краї літер розпливаються) і бере загальні таблиці кодів.
// Тут: колір у повному розмірі (4:4:4), таблиці кодів під саму картинку і вибір, які дрібниці не варті своїх бітів.
// Файл звичайний (baseline JPEG), його читає будь-який декодер. Тут немає нічого від WPF, тож код перевіряється тестами.
using System;
using System.Collections.Generic;
using System.IO;

namespace BandFace
{
    public static class BandJpeg
    {
        // ---------- Розмір ----------

        /// <summary>Картинку магазину вже збільшено з розміру екрана браслета. Звичайне зменшення її розмиває, тому шукаємо
        /// таку картинку розміру w×h, яка після збільшення дає саме цю. Вхід і вихід — RGB, по 3 байти на піксель</summary>
        public static byte[] Shrink(byte[] rgb, int sw, int sh, int w, int h)
        {
            if (sw == w && sh == h) return rgb;
            float[][] ux = Cubic(w, sw), uy = Cubic(h, sh), dx = Area(sw, w), dy = Area(sh, h);
            var src = new float[rgb.Length];
            for (int i = 0; i < src.Length; i++) src[i] = rgb[i];
            var x = Resize(src, sw, sh, w, h, Cubic(sw, w), Cubic(sh, h));
            // менше або понад удвічі більше джерело — не збільшена графіка браслета: відновлювати нічого
            bool enlarged = sw >= w && sh >= h && sw <= 2 * w && sh <= 2 * h;
            if (!enlarged) x = sw >= w && sh >= h ? Resize(src, sw, sh, w, h, dx, dy) : x;
            for (int step = 0; enlarged && step < 4; step++)
            {
                var up = Resize(x, w, h, sw, sh, ux, uy);
                for (int i = 0; i < up.Length; i++) up[i] = src[i] - up[i];
                var d = Resize(up, sw, sh, w, h, dx, dy);
                for (int i = 0; i < x.Length; i++) x[i] = Math.Max(0, Math.Min(255, x[i] + 1.2f * d[i]));
            }
            var o = new byte[x.Length];
            for (int i = 0; i < o.Length; i++) o[i] = (byte)Math.Max(0, Math.Min(255, (int)(x[i] + 0.5f)));
            return o;
        }

        /// <summary>Для кожного вихідного пікселя: номер першого вхідного, далі ваги</summary>
        static float[][] Cubic(int from, int to)
        {
            var r = new float[to][];
            for (int i = 0; i < to; i++)
            {
                double c = (i + 0.5) * from / to - 0.5, f = Math.Floor(c), t = c - f;
                r[i] = new[] { (float)f - 1, (float)(-0.5 * t * t * t + t * t - 0.5 * t), (float)(1.5 * t * t * t - 2.5 * t * t + 1), (float)(-1.5 * t * t * t + 2 * t * t + 0.5 * t), (float)(0.5 * t * t * t - 0.5 * t * t) };
            }
            return r;
        }

        static float[][] Area(int from, int to)
        {
            var r = new float[to][]; double k = (double)from / to;
            for (int i = 0; i < to; i++)
            {
                double a = i * k, b = a + k; int first = (int)a, last = Math.Min(from, (int)Math.Ceiling(b - 1e-9));
                r[i] = new float[1 + last - first]; r[i][0] = first;
                for (int j = first; j < last; j++) r[i][1 + j - first] = (float)((Math.Min(b, j + 1) - Math.Max(a, j)) / k);
            }
            return r;
        }

        static float[] Resize(float[] s, int sw, int sh, int w, int h, float[][] kx, float[][] ky)
        {
            var m = new float[w * sh * 3];
            for (int y = 0; y < sh; y++)
                for (int x = 0; x < w; x++)
                {
                    var k = kx[x]; float r = 0, g = 0, b = 0;
                    for (int j = 1; j < k.Length; j++)
                    {
                        int p = (y * sw + Math.Max(0, Math.Min(sw - 1, (int)k[0] + j - 1))) * 3;
                        r += s[p] * k[j]; g += s[p + 1] * k[j]; b += s[p + 2] * k[j];
                    }
                    int o = (y * w + x) * 3; m[o] = r; m[o + 1] = g; m[o + 2] = b;
                }
            var d = new float[w * h * 3];
            for (int y = 0; y < h; y++)
            {
                var k = ky[y];
                for (int j = 1; j < k.Length; j++)
                {
                    int p = Math.Max(0, Math.Min(sh - 1, (int)k[0] + j - 1)) * w * 3, o = y * w * 3; float v = k[j];
                    for (int i = 0; i < w * 3; i++) d[o + i] += m[p + i] * v;
                }
            }
            return d;
        }

        // ---------- Стиснення ----------

        static readonly int[] Zig =
        {
            0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5, 12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
            35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51, 58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63,
        };

        /// <summary>Наскільки грубо округлювати кожну частоту (таблиця N. Robidoux, як у mozjpeg; найдрібніші частоти бережемо: у циферблатах різкі краї)</summary>
        static readonly int[] Base =
        {
            16, 16, 16, 18, 25, 37, 56, 85, 16, 17, 20, 27, 34, 40, 53, 75, 16, 20, 24, 31, 43, 62, 91, 135, 18, 27, 31, 40, 53, 74, 106, 156,
            25, 34, 43, 53, 69, 94, 131, 189, 37, 40, 62, 74, 94, 124, 169, 238, 56, 53, 91, 106, 131, 169, 226, 311, 85, 75, 135, 156, 189, 238, 311, 418,
        };

        /// <summary>Найкраща якість, з якою файл уміщається в limit байтів</summary>
        public static byte[] Fit(byte[] rgb, int w, int h, int limit)
        {
            byte[] best = null;
            for (int from = 4, to = 95; from <= to;)
            {
                int q = (from + to) / 2; var file = Encode(rgb, w, h, q);
                if (file.Length <= limit) { best = file; from = q + 1; } else to = q - 1;
            }
            return best ?? Encode(rgb, w, h, 4);
        }

        /// <param name="rgb">по 3 байти на піксель</param>
        /// <param name="quality">1…100, шкала звична для JPEG</param>
        /// <param name="thrift">скільки похибки варта економія одного біта; 0 — лише округлення</param>
        public static byte[] Encode(byte[] rgb, int w, int h, int quality, double thrift = 0.12)
        {
            double scale = quality < 50 ? 5000.0 / quality : 200 - 2 * quality;
            var q = new int[2][];
            for (int t = 0; t < 2; t++)
            {
                q[t] = new int[64];
                for (int i = 0; i < 64; i++) q[t][i] = Math.Max(1, Math.Min(255, (int)((i == 0 ? 16 : Math.Min(30, Base[i])) * scale * (t == 0 ? 1 : 2) / 100 + 0.5)));
            }
            int bw = (w + 7) / 8, bh = (h + 7) / 8, n = bw * bh;
            var freq = new float[3][];
            var want = new float[rgb.Length];
            for (int i = 0; i < want.Length; i++) want[i] = rgb[i];
            for (int c = 0; c < 3; c++) freq[c] = Transform(want, w, h, c, bw, bh);

            // спершу коди за загальною оцінкою, далі — за тим, що справді трапилося в цій картинці
            var size = new[] { Guess(), Guess() };
            var coef = new short[3][];
            Table[] dc = null, ac = null;
            for (int pass = 0; pass < 4; pass++)
            {
                if (pass > 0) { Relax(rgb, want, coef, q, w, h, bw); for (int c = 0; c < 3; c++) freq[c] = Transform(want, w, h, c, bw, bh); }
                for (int c = 0; c < 3; c++) coef[c] = Quantize(freq[c], n, q[c == 0 ? 0 : 1], size[c == 0 ? 0 : 1], thrift);
                var fd = new[] { new long[257], new long[257] }; var fa = new[] { new long[257], new long[257] };
                Walk(coef, n, (t, isAc, sym, bits, len) => (isAc ? fa : fd)[t][sym]++);
                dc = new[] { new Table(fd[0]), new Table(fd[1]) }; ac = new[] { new Table(fa[0]), new Table(fa[1]) };
                for (int t = 0; t < 2; t++) for (int i = 0; i < 256; i++) size[t][i] = ac[t].Size[i] > 0 ? ac[t].Size[i] : 16;
            }

            var o = new MemoryStream();
            Action<int> u8 = v => o.WriteByte((byte)v), u16 = v => { o.WriteByte((byte)(v >> 8)); o.WriteByte((byte)v); };
            u16(0xFFD8);
            u16(0xFFE0); u16(16); foreach (var b in new byte[] { 0x4A, 0x46, 0x49, 0x46, 0, 1, 1, 0, 0, 1, 0, 1, 0, 0 }) u8(b);
            for (int t = 0; t < 2; t++) { u16(0xFFDB); u16(67); u8(t); foreach (var z in Zig) u8(q[t][z]); }
            u16(0xFFC0); u16(17); u8(8); u16(h); u16(w); u8(3);
            for (int c = 0; c < 3; c++) { u8(c + 1); u8(0x11); u8(c == 0 ? 0 : 1); }
            for (int t = 0; t < 2; t++) { dc[t].Write(o, t); ac[t].Write(o, 0x10 | t); }
            u16(0xFFDA); u16(12); u8(3); for (int c = 0; c < 3; c++) { u8(c + 1); u8(c == 0 ? 0 : 0x11); } u8(0); u8(63); u8(0);
            uint acc = 0; int have = 0;
            Action<int, int> put = (v, len) =>
            {
                for (int i = len - 1; i >= 0; i--)
                {
                    acc = acc << 1 | (uint)(v >> i & 1);
                    if (++have < 8) continue;
                    o.WriteByte((byte)acc); if ((byte)acc == 0xFF) o.WriteByte(0);
                    acc = 0; have = 0;
                }
            };
            Walk(coef, n, (t, isAc, sym, bits, len) => { var k = (isAc ? ac : dc)[t]; put(k.Code[sym], k.Size[sym]); put(bits, len); });
            while (have != 0) put(1, 1);
            u16(0xFFD9);
            return o.ToArray();
        }

        static readonly float[] Cos = MakeCos();
        static float[] MakeCos()
        {
            var c = new float[64];
            for (int u = 0; u < 8; u++) for (int x = 0; x < 8; x++) c[u * 8 + x] = (float)(Math.Cos((2 * x + 1) * u * Math.PI / 16) * (u == 0 ? Math.Sqrt(0.125) : 0.5));
            return c;
        }

        /// <summary>Канал (яскравість або один із двох кольорових) частотами, блоками 8×8</summary>
        static float[] Transform(float[] rgb, int w, int h, int c, int bw, int bh)
        {
            float kr = c == 0 ? 0.299f : c == 1 ? -0.168736f : 0.5f, kg = c == 0 ? 0.587f : c == 1 ? -0.331264f : -0.418688f, kb = c == 0 ? 0.114f : c == 1 ? 0.5f : -0.081312f;
            var o = new float[bw * bh * 64]; var s = new float[64]; var m = new float[64];
            for (int by = 0; by < bh; by++)
                for (int bx = 0; bx < bw; bx++)
                {
                    for (int y = 0; y < 8; y++)
                        for (int x = 0; x < 8; x++)
                        {
                            int p = (Math.Min(h - 1, by * 8 + y) * w + Math.Min(w - 1, bx * 8 + x)) * 3;
                            s[y * 8 + x] = rgb[p] * kr + rgb[p + 1] * kg + rgb[p + 2] * kb - (c == 0 ? 128 : 0);
                        }
                    for (int y = 0; y < 8; y++) for (int u = 0; u < 8; u++) { float v = 0; for (int x = 0; x < 8; x++) v += s[y * 8 + x] * Cos[u * 8 + x]; m[y * 8 + u] = v; }
                    int at = (by * bw + bx) * 64;
                    for (int u = 0; u < 8; u++) for (int v = 0; v < 8; v++) { float t = 0; for (int y = 0; y < 8; y++) t += m[y * 8 + u] * Cos[v * 8 + y]; o[at + v * 8 + u] = t; }
                }
            return o;
        }

        /// <summary>Чорніше за чорне й біліше за біле браслет покаже просто чорним і білим. Тож похибка в той бік нічого не псує:
        /// приймаємо її за бажане, і ті самі біти йдуть на точніші краї літер</summary>
        static void Relax(byte[] rgb, float[] want, short[][] coef, int[][] q, int w, int h, int bw)
        {
            var px = new float[3][]; for (int c = 0; c < 3; c++) px[c] = new float[64];
            var m = new float[64];
            for (int b = 0; b < coef[0].Length / 64; b++)
            {
                for (int c = 0; c < 3; c++)
                {
                    var t = q[c == 0 ? 0 : 1];
                    for (int v = 0; v < 8; v++) for (int x = 0; x < 8; x++) { float a = 0; for (int u = 0; u < 8; u++) a += coef[c][b * 64 + v * 8 + u] * t[v * 8 + u] * Cos[u * 8 + x]; m[v * 8 + x] = a; }
                    for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) { float a = 0; for (int v = 0; v < 8; v++) a += m[v * 8 + x] * Cos[v * 8 + y]; px[c][y * 8 + x] = a; }
                }
                for (int i = 0; i < 64; i++)
                {
                    int x = b % bw * 8 + i % 8, y = b / bw * 8 + i / 8;
                    if (x >= w || y >= h) continue;
                    float l = px[0][i] + 128, cb = px[1][i], cr = px[2][i]; int at = (y * w + x) * 3;
                    Loosen(rgb, want, at, l + 1.402f * cr); Loosen(rgb, want, at + 1, l - 0.344136f * cb - 0.714136f * cr); Loosen(rgb, want, at + 2, l + 1.772f * cb);
                }
            }
        }

        static void Loosen(byte[] rgb, float[] want, int i, float got)
        {
            want[i] = rgb[i] <= 2 ? Math.Min(rgb[i], Math.Max(got, -60)) : rgb[i] >= 253 ? Math.Max(rgb[i], Math.Min(got, 315)) : rgb[i];
        }

        static int Bits(int v) { v = Math.Abs(v); int n = 0; while (v > 0) { n++; v >>= 1; } return n; }

        /// <summary>Довжини кодів для першого проходу: короткі для малих чисел без пропусків</summary>
        static int[] Guess()
        {
            var s = new int[256];
            for (int i = 0; i < 256; i++) s[i] = Math.Min(16, 2 + (i >> 4) + (i & 15) * 3 / 2);
            s[0] = 3; s[0xF0] = 11;
            return s;
        }

        /// <summary>Округлення з вибором: для кожного блока знаходимо набір чисел із найменшою сумою «похибка + ціна в бітах»</summary>
        static short[] Quantize(float[] f, int n, int[] q, int[] size, double thrift)
        {
            var o = new short[n * 64];
            var cost = new double[64]; var from = new int[64]; var val = new int[64]; var zero = new double[65];
            for (int b = 0; b < n; b++)
            {
                int at = b * 64;
                o[at] = (short)Math.Round(f[at] / q[0]);
                zero[1] = 0;
                for (int i = 1; i < 64; i++) { double e = f[at + Zig[i]] / q[Zig[i]]; zero[i + 1] = zero[i] + e * e; }
                cost[0] = 0;
                double best = zero[64] + thrift * size[0]; int last = 0;
                for (int i = 1; i < 64; i++)
                {
                    double e = f[at + Zig[i]] / q[Zig[i]], a = Math.Abs(e);
                    int top = Math.Min(1023, (int)(a + 0.5));
                    cost[i] = double.MaxValue;
                    if (top == 0) continue;
                    for (int v = top; v >= Math.Max(1, top - 1); v--)
                    {
                        int len = Bits(v); double err = (a - v) * (a - v);
                        for (int j = i - 1; j >= 0; j--)
                        {
                            if (cost[j] == double.MaxValue) continue;
                            int run = i - j - 1;
                            double t = cost[j] + zero[i] - zero[j + 1] + err + thrift * ((run >> 4) * size[0xF0] + size[(run & 15) << 4 | len] + len);
                            if (t < cost[i]) { cost[i] = t; from[i] = j; val[i] = e < 0 ? -v : v; }
                        }
                    }
                    double end = cost[i] + zero[64] - zero[i + 1] + (i < 63 ? thrift * size[0] : 0);
                    if (end < best) { best = end; last = i; }
                }
                for (int i = last; i > 0; i = from[i]) o[at + Zig[i]] = (short)val[i];
            }
            return o;
        }

        delegate void Symbol(int table, bool ac, int symbol, int bits, int length);

        /// <summary>Усі числа картинки в порядку запису у файл</summary>
        static void Walk(short[][] coef, int n, Symbol each)
        {
            var prev = new int[3];
            for (int b = 0; b < n; b++)
                for (int c = 0; c < 3; c++)
                {
                    int t = c == 0 ? 0 : 1, at = b * 64, d = coef[c][at] - prev[c], len = Bits(d), run = 0;
                    prev[c] = coef[c][at];
                    each(t, false, len, d < 0 ? d + (1 << len) - 1 : d, len);
                    for (int i = 1; i < 64; i++)
                    {
                        int v = coef[c][at + Zig[i]];
                        if (v == 0) { run++; continue; }
                        for (; run > 15; run -= 16) each(t, true, 0xF0, 0, 0);
                        len = Bits(v);
                        each(t, true, run << 4 | len, v < 0 ? v + (1 << len) - 1 : v, len);
                        run = 0;
                    }
                    if (run > 0) each(t, true, 0, 0, 0);
                }
        }

        /// <summary>Коди Гаффмана за тим, як часто трапляється кожен символ (JPEG, додаток K.2: не довші за 16 бітів)</summary>
        sealed class Table
        {
            public readonly int[] Code = new int[256], Size = new int[256];
            readonly int[] _count = new int[33];
            readonly List<byte> _symbols = new List<byte>();

            public Table(long[] freq)
            {
                freq[256] = 1;   // щоб жоден код не складався із самих одиниць
                var size = new int[257]; var next = new int[257];
                for (int i = 0; i < 257; i++) next[i] = -1;
                while (true)
                {
                    int a = -1, b = -1;
                    for (int i = 0; i < 257; i++) if (freq[i] > 0 && (a < 0 || freq[i] <= freq[a])) a = i;
                    for (int i = 0; i < 257; i++) if (freq[i] > 0 && i != a && (b < 0 || freq[i] <= freq[b])) b = i;
                    if (b < 0) break;
                    freq[a] += freq[b]; freq[b] = 0;
                    for (size[a]++; next[a] >= 0; size[a]++) a = next[a];
                    next[a] = b;
                    for (size[b]++; next[b] >= 0; size[b]++) b = next[b];
                }
                var count = new int[258];
                for (int i = 0; i < 257; i++) if (size[i] > 0) count[size[i]]++;
                for (int i = 257; i > 16; i--)
                    while (count[i] > 0)
                    {
                        int j = i - 2;
                        while (count[j] == 0) j--;
                        count[i] -= 2; count[i - 1]++; count[j + 1] += 2; count[j]--;
                    }
                int top = 16;
                while (top > 0 && count[top] == 0) top--;
                if (top > 0) count[top]--;
                for (int len = 1; len < 258; len++) for (int i = 0; i < 256; i++) if (size[i] == len) _symbols.Add((byte)i);
                int code = 0, k = 0;
                for (int len = 1; len <= 16; len++, code <<= 1)
                    for (int i = 0; i < (_count[len] = count[len]); i++, k++) { Code[_symbols[k]] = code++; Size[_symbols[k]] = len; }
            }

            public void Write(Stream o, int id)
            {
                int n = 19 + _symbols.Count;
                foreach (var v in new[] { 0xFF, 0xC4, n >> 8, n & 255, id }) o.WriteByte((byte)v);
                for (int i = 1; i <= 16; i++) o.WriteByte((byte)_count[i]);
                foreach (var s in _symbols) o.WriteByte(s);
            }
        }
    }
}
