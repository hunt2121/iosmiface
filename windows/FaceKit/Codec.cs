// SPDX-License-Identifier: LicenseRef-BandFace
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

        /// <summary>Оптимальний розбір потоку (еталон rle_opt.c): серія [k, елемент] (k = 1..127) або літерал [0x80|k, k елементів] (k = 1..127),
        /// DP справа наліво; при рівній вазі — серія перед літералом, серед серій менше k.</summary>
        public static byte[] Compress(byte[] src, int E)
        {
            int n = src.Length;
            if (n == 0) return new byte[0];
            int N = (n + E - 1) / E;
            var s = new byte[N * E];                 // неповний останній елемент доповнюється нулями
            Array.Copy(src, s, n);
            // rl[i] — довжина серії однакових елементів, що починається в i
            var rl = new int[N + 1];
            for (int i = N - 1; i >= 0; i--)
            {
                bool same = i + 1 < N;
                if (same) for (int k = 0; k < E; k++) if (s[i * E + k] != s[(i + 1) * E + k]) { same = false; break; }
                rl[i] = same ? rl[i + 1] + 1 : 1;
            }
            var f = new int[N + 1];
            var ch = new int[N + 1];                 // >0 — серія k, <0 — літерал -k
            // Мінімум по вікну за O(1) (монотонні черги), результат той самий, що в повному переборі k = 1..127:
            // літерал: min f[j] + (j-i)*E, j = i+1..i+127; серія: min f[j], j = i+1..min(i+127, кінець серії).
            // При рівній вазі — менше j (менше k); серія перед літералом.
            var dl = new int[N + 2]; int dlh = 0, dlt = 0;     // черга літералів: індекси j (нові — в кінці), значення зростають до кінця
            var dr = new int[N + 2]; int drh = 0, drt = 0;     // черга серій
            for (int i = N - 1; i >= 0; i--)
            {
                int j0 = i + 1;
                // у вікно входить j0 (для літерала: f[j0] + j0*E)
                long vl = (long)f[j0] + (long)j0 * E;
                while (dlt > dlh && (long)f[dl[dlt - 1]] + (long)dl[dlt - 1] * E >= vl) dlt--;
                dl[dlt++] = j0;
                while (dlt > dlh && dl[dlh] > i + 127) dlh++;
                if (rl[i] == 1) { drh = drt = 0; }                 // нова серія: вікно — лише j0
                while (drt > drh && f[dr[drt - 1]] >= f[j0]) drt--;
                dr[drt++] = j0;
                while (drt > drh && dr[drh] > i + Math.Min(127, rl[i])) drh++;
                int best = int.MaxValue, bc = 0;
                if (drt > drh) { int j = dr[drh]; best = 1 + E + f[j]; bc = j - i; }
                if (dlt > dlh) { int j = dl[dlh]; int c = 1 + (j - i) * E + f[j]; if (c < best) { best = c; bc = -(j - i); } }
                f[i] = best; ch[i] = bc;
            }
            var o = new List<byte>(f[0]);
            for (int i = 0; i < N;)
            {
                int c = ch[i];
                if (c > 0) { o.Add((byte)c); for (int j = 0; j < E; j++) o.Add(s[i * E + j]); i += c; }
                else { int k = -c; o.Add((byte)(0x80 | k)); for (int j = 0; j < k * E; j++) o.Add(s[i * E + j]); i += k; }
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
            if ((long)w * h > 16_000_000) throw new FaceCompilerException("Image too large: " + w + "x" + h);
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
