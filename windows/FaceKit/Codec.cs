// SPDX-License-Identifier: MIT
// RLE «RLEReversed» і формати пікселів (порт кодеків зображень WatchfaceCompiler).

using System;
using System.Collections.Generic;

namespace BandFace.Faces
{
    static class Rle
    {
        public const uint Magic = 0x5AA521E0;

        /// <summary>Розпакування: c&amp;0x80 — c&amp;0x7F літеральних елементів, інакше повтор елемента c&amp;0x7F разів.</summary>
        public static byte[] Decompress(byte[] src, int start, int outSize, int E)
        {
            var o = new List<byte>(outSize);
            int i = start, n = src.Length;
            while (i < n)
            {
                int c = src[i]; i++;
                int k = c & 0x7F;
                if ((c & 0x80) != 0)
                {
                    int m = k * E;
                    o.AddRange(src.Slice(i, Math.Min(m, Math.Max(0, n - i))));
                    i += m;
                }
                else
                {
                    if (k > 0)
                    {
                        var el = src.Slice(i, E);
                        for (int r = 0; r < k; r++) o.AddRange(el);
                    }
                    i += E;
                }
            }
            var res = new byte[outSize];
            for (int j = 0; j < outSize && j < o.Count; j++) res[j] = o[j];
            return res;
        }

        /// <summary>Розбір потоку на токени як в оригінальних циферблатах (ULTRA, CHRONO: збіг на всіх унікальних блоках):
        /// серія [k, елемент] (k = minRun..127) або літерал [0x80|k, k елементів] (k = 1..127), мінімальна довжина всього потоку.
        /// Серія починається лише з початку максимальної серії однакових елементів (або продовжує її) і береться
        /// жадібними шматками (127, 127, ..., залишок: серія, якщо ≥ minRun, інакше літерал). При рівній вазі береться менше k.</summary>
        public static byte[] Compress(byte[] src, int E, int minRun = 3)
        {
            int n = src.Length;
            if (n == 0) return new byte[0];
            int N = (n + E - 1) / E;
            var s = new byte[N * E];                 // неповний останній елемент доповнюється нулями
            Array.Copy(src, s, n);
            bool Same(int a, int b) { for (int k = 0; k < E; k++) if (s[a * E + k] != s[b * E + k]) return false; return true; }
            // rl[i] — довжина серії однакових, що закінчується на елементі i-1; rs[j] — довжина серії, що починається з j
            var rl = new int[N + 1];
            for (int i = 1; i <= N; i++) rl[i] = (i >= 2 && Same(i - 1, i - 2)) ? rl[i - 1] + 1 : 1;
            var rs = new int[N + 1];
            for (int j = N - 1; j >= 0; j--) rs[j] = (j + 1 < N && Same(j, j + 1)) ? rs[j + 1] + 1 : 1;
            const int INF = 1 << 29;
            // стан 0: останній токен — літерал (або початок), стан 1: останній токен — серія
            var g = new[] { new int[N + 1], new int[N + 1] };
            var pk = new[] { new int[N + 1], new int[N + 1] };
            var ps = new[] { new int[N + 1], new int[N + 1] };
            for (int i = 1; i <= N; i++) { g[0][i] = INF; g[1][i] = INF; }
            for (int i = 1; i <= N; i++)
            {
                int best = INF, bk = 0, bs = 0;
                int maxLit = Math.Min(127, i);
                for (int k = 1; k <= maxLit; k++)
                {
                    int prev = Math.Min(g[0][i - k], g[1][i - k]);
                    if (prev >= INF) continue;
                    int c = prev + 1 + k * E;
                    if (c < best) { best = c; bk = k; bs = g[0][i - k] <= g[1][i - k] ? 0 : 1; }
                }
                g[0][i] = best; pk[0][i] = bk; ps[0][i] = bs;
                best = INF; bk = 0; bs = 0;
                int maxRun = Math.Min(127, rl[i]);
                for (int k = minRun; k <= maxRun; k++)
                {
                    int j = i - k;
                    if (k != Math.Min(127, rs[j])) continue;                  // жадібні шматки
                    bool start = j == 0 || !Same(j - 1, j);
                    for (int st = 0; st < 2; st++)
                    {
                        if (g[st][j] >= INF) continue;
                        if (!(start || (st == 1 && Same(j - 1, j)))) continue;   // не всередині серії, крім продовження ланцюга
                        int c = g[st][j] + 1 + E;
                        if (c < best) { best = c; bk = k; bs = st; }
                    }
                }
                g[1][i] = best; pk[1][i] = bk; ps[1][i] = bs;
            }
            var toks = new List<int>();               // k зі знаком типу: серія — k, літерал — -k
            int p = N, state = g[1][N] < g[0][N] ? 1 : 0;
            while (p > 0)
            {
                int k = pk[state][p];
                toks.Add(state == 1 ? k : -k);
                int ns = ps[state][p];
                p -= k; state = ns;
            }
            toks.Reverse();
            var o = new List<byte>(Math.Min(g[0][N], g[1][N]));
            int q = 0;
            foreach (var t in toks)
            {
                if (t > 0) { o.Add((byte)t); for (int j = 0; j < E; j++) o.Add(s[q * E + j]); q += t; }
                else { int k = -t; o.Add((byte)(0x80 | k)); for (int j = 0; j < k * E; j++) o.Add(s[q * E + j]); q += k; }
            }
            return o.ToArray();
        }

        /// <summary>Блок «E0 21 A5 5A, (E | size&lt;&lt;4), потік».</summary>
        public static byte[] Block(byte[] raw, int E)
        {
            var w = new ByteWriter();
            w.U32(Magic);
            w.U32(((uint)E & 0xF) | (((uint)raw.Length << 4) & 0x0FFFFFFF));
            w.Append(Compress(raw, E));
            return w.ToArray();
        }
    }

    /// <summary>Формати пікселів: 0 — RGBA32 (BGRA у файлі), 6 — RGB565A8, 0x10 — indexed8.</summary>
    public static class PixelFormat
    {
        public static string Name(byte f) => f == 0 ? "RGBA32" : f == 6 ? "RGB565A8" : f == 0x10 ? "indexed8" : null;
        public static int Bpp(byte f) => f == 0 ? 4 : (f == 6 ? 3 : 1);

        /// <summary>Сирі дані → RGBA8888.</summary>
        public static byte[] Decode(byte fmt, byte[] raw, int w, int h)
        {
            int n = w * h;
            var o = new byte[n * 4];
            switch (fmt)
            {
                case 0:
                    for (int i = 0; i < n; i++)
                    {
                        o[i * 4] = raw.U8(i * 4 + 2); o[i * 4 + 1] = raw.U8(i * 4 + 1);
                        o[i * 4 + 2] = raw.U8(i * 4); o[i * 4 + 3] = raw.U8(i * 4 + 3);
                    }
                    break;
                case 6:
                    for (int i = 0; i < n; i++)
                    {
                        int v = raw.U16(i * 3);
                        int r5 = v >> 11, g6 = (v >> 5) & 0x3F, b5 = v & 0x1F;
                        o[i * 4] = (byte)((r5 * 255 + 15) / 31);
                        o[i * 4 + 1] = (byte)((g6 * 255 + 31) / 63);
                        o[i * 4 + 2] = (byte)((b5 * 255 + 15) / 31);
                        o[i * 4 + 3] = raw.U8(i * 3 + 2);
                    }
                    break;
                case 0x10:
                    for (int i = 0; i < n; i++)
                    {
                        int p = raw.U8(1024 + i) * 4;
                        o[i * 4] = raw.U8(p + 2); o[i * 4 + 1] = raw.U8(p + 1);
                        o[i * 4 + 2] = raw.U8(p); o[i * 4 + 3] = raw.U8(p + 3);
                    }
                    break;
                default:
                    throw new FaceCompilerException("Unknown color format: " + fmt + " (" + Num.HexUpper(fmt, 2) + ")");
            }
            return o;
        }

        /// <summary>RGBA8888 → сирі дані формату.</summary>
        public static byte[] Encode(byte fmt, byte[] rgba, int w, int h)
        {
            int n = w * h;
            switch (fmt)
            {
                case 0:
                {
                    var o = new byte[n * 4];
                    for (int i = 0; i < n; i++)
                    {
                        o[i * 4] = rgba[i * 4 + 2]; o[i * 4 + 1] = rgba[i * 4 + 1];
                        o[i * 4 + 2] = rgba[i * 4]; o[i * 4 + 3] = rgba[i * 4 + 3];
                    }
                    return o;
                }
                case 6:
                {
                    var o = new byte[n * 3];
                    for (int i = 0; i < n; i++)
                    {
                        int r = (int)(rgba[i * 4] * 31.0 / 255.0);
                        int g = (int)(rgba[i * 4 + 1] * 63.0 / 255.0);
                        int b = (int)(rgba[i * 4 + 2] * 31.0 / 255.0);
                        int v = ((r << 6 | g) << 5 | b) & 0xFFFF;
                        o[i * 3] = (byte)(v & 0xFF); o[i * 3 + 1] = (byte)(v >> 8); o[i * 3 + 2] = rgba[i * 4 + 3];
                    }
                    return o;
                }
                case 0x10:
                {
                    var index = new Dictionary<uint, int>();
                    var cols = new List<uint>();
                    var idx = new byte[n];
                    for (int i = 0; i < n; i++)
                    {
                        uint c = rgba[i * 4] | (uint)rgba[i * 4 + 1] << 8 | (uint)rgba[i * 4 + 2] << 16 | (uint)rgba[i * 4 + 3] << 24;
                        if (index.TryGetValue(c, out var k)) { idx[i] = (byte)k; continue; }
                        if (cols.Count >= 256) throw new FaceCompilerException("Image has more than 256 colors!");
                        index[c] = cols.Count; idx[i] = (byte)cols.Count; cols.Add(c);
                    }
                    var pal = new byte[1024];
                    for (int k = 0; k < cols.Count; k++)
                    {
                        uint c = cols[k];
                        pal[k * 4] = (byte)((c >> 16) & 0xFF); pal[k * 4 + 1] = (byte)((c >> 8) & 0xFF);
                        pal[k * 4 + 2] = (byte)(c & 0xFF); pal[k * 4 + 3] = (byte)(c >> 24);
                    }
                    return Bytes.Concat(pal, idx);
                }
                default:
                    throw new FaceCompilerException("Unknown color format: " + fmt + " (" + Num.HexUpper(fmt, 2) + ")");
            }
        }
    }
}
