// SPDX-License-Identifier: MIT
// Анімація для екрана браслета (порт GIFEncoder.swift): спільна палітра на всі кадри, перший кадр цілий,
// далі — лише прямокутник змін, де незмінні пікселі прозорі.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace BandFace.Protocol
{
    /// <summary>Кадр: BGRA (альфа ігнорується — превʼю непрозоре) і тривалість</summary>
    public sealed class GifFrame
    {
        public readonly byte[] Bgra; public readonly int Ms;
        public GifFrame(byte[] bgra, int ms) { Bgra = bgra; Ms = ms; }
    }

    public static class BandGif
    {
        public const int Width = 212, Height = 520;
        const int Transparent = 255;

        /// <summary>Завжди 32 кольори. Швидших за 20 мс кадрів GIF не вміє, а завелика анімація передавалася б надто довго —
        /// тоді лишаємо кожен другий кадр (цикл і швидкість ті самі)</summary>
        public static byte[] Encode(List<GifFrame> frames, int w = Width, int h = Height, int colors = 32, int budget = 400 << 10)
        {
            if (frames == null || frames.Count < 2 || frames.Any(f => f.Bgra.Length != w * h * 4)) return null;
            while (true)
            {
                if (frames.Count < 4 || frames.Sum(f => f.Ms) >= frames.Count * 20)
                {
                    var data = Write(frames, w, h, colors);
                    if (data.Length <= budget || frames.Count < 4) return data;
                }
                var half = new List<GifFrame>();
                for (int i = 0; i < frames.Count; i += 2)
                    half.Add(new GifFrame(frames[i].Bgra, frames[i].Ms + (i + 1 < frames.Count ? frames[i + 1].Ms : 0)));
                frames = half;
            }
        }

        /// <summary>Справжній цикл анімації, мс: iOS і Studio пишуть його коментарем «BFC=…»; null — немає</summary>
        public static int? CycleMs(byte[] gif)
        {
            var head = Encoding.ASCII.GetString(gif, 0, Math.Min(gif.Length, 2048));
            int at = head.IndexOf("BFC=", StringComparison.Ordinal), end = at < 0 ? -1 : head.IndexOf('\0', at);
            return end > 0 && int.TryParse(head.Substring(at + 4, end - at - 4), out var ms) && ms > 0 ? ms : (int?)null;
        }

        static int Bin(byte[] p, int i) => p[i + 2] >> 3 << 10 | p[i + 1] >> 3 << 5 | p[i] >> 3;

        /// <summary>Медіанний поділ гістограми 5-5-5 усіх кадрів</summary>
        static void Palette(List<GifFrame> frames, int colors, byte[] pal, byte[] map)
        {
            var n = new long[32768]; var sum = new long[3][] { new long[32768], new long[32768], new long[32768] };
            foreach (var f in frames)
                for (int i = 0; i < f.Bgra.Length; i += 4)
                {
                    int k = Bin(f.Bgra, i);
                    n[k]++; sum[0][k] += f.Bgra[i + 2]; sum[1][k] += f.Bgra[i + 1]; sum[2][k] += f.Bgra[i];
                }
            int Ch(int k, int c) => c == 0 ? k >> 10 : c == 1 ? k >> 5 & 31 : k & 31;
            var boxes = new List<List<int>> { Enumerable.Range(0, 32768).Where(k => n[k] > 0).ToList() };
            while (boxes.Count < colors)
            {
                int best = -1, bestCh = 0; long score = 0;
                for (int b = 0; b < boxes.Count; b++)
                {
                    if (boxes[b].Count < 2) continue;
                    long total = boxes[b].Sum(k => n[k]);
                    for (int c = 0; c < 3; c++)
                    {
                        long s = (boxes[b].Max(k => Ch(k, c)) - boxes[b].Min(k => Ch(k, c))) * total;
                        if (s > score) { score = s; best = b; bestCh = c; }
                    }
                }
                if (best < 0) break;
                var sorted = boxes[best].OrderBy(k => Ch(k, bestCh)).ToList();
                long all = sorted.Sum(k => n[k]), acc = 0; int cut = 1;
                for (int j = 0; j < sorted.Count; j++)
                {
                    acc += n[sorted[j]];
                    if (acc * 2 >= all) { cut = Math.Max(1, Math.Min(sorted.Count - 1, j + 1)); break; }
                }
                boxes[best] = sorted.GetRange(0, cut);
                boxes.Add(sorted.GetRange(cut, sorted.Count - cut));
            }
            for (int b = 0; b < boxes.Count; b++)
            {
                long total = Math.Max(1, boxes[b].Sum(k => n[k]));
                for (int c = 0; c < 3; c++) pal[b * 3 + c] = (byte)(boxes[b].Sum(k => sum[c][k]) / total);
                foreach (var k in boxes[b]) map[k] = (byte)b;
            }
        }

        static byte[] Write(List<GifFrame> frames, int w, int h, int colors)
        {
            var pal = new byte[768]; var map = new byte[32768];
            Palette(frames, colors, pal, map);
            var o = new MemoryStream();
            void Raw(params byte[] b) => o.Write(b, 0, b.Length);
            void U16(int v) { o.WriteByte((byte)v); o.WriteByte((byte)(v >> 8)); }
            Raw(Encoding.ASCII.GetBytes("GIF89a")); U16(w); U16(h);
            Raw(0xF7, 0, 0); Raw(pal);
            Raw(0x21, 0xFF, 0x0B); Raw(Encoding.ASCII.GetBytes("NETSCAPE2.0")); Raw(3, 1, 0, 0, 0);   // без кінця

            byte[] prev = null, px = null; int fx = 0, fy = 0, fw = w, fh = h, ms = 0; bool tr = false;
            void Flush()
            {
                Raw(0x21, 0xF9, 4, (byte)(1 << 2 | (tr ? 1 : 0))); U16(Math.Max(2, (ms + 5) / 10)); Raw((byte)(tr ? Transparent : 0), 0);
                Raw(0x2C); U16(fx); U16(fy); U16(fw); U16(fh); Raw(0, 8);
                var lz = Lzw(px);
                for (int i = 0; i < lz.Length; i += 255) { int c = Math.Min(255, lz.Length - i); o.WriteByte((byte)c); o.Write(lz, i, c); }
                o.WriteByte(0);
            }
            foreach (var f in frames)
            {
                var cur = new byte[w * h];
                for (int i = 0; i < cur.Length; i++) cur[i] = map[Bin(f.Bgra, i * 4)];
                if (prev == null) { prev = px = cur; ms = f.Ms; continue; }
                int x0 = w, y0 = h, x1 = -1, y1 = -1;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (cur[y * w + x] != prev[y * w + x]) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = y; }
                if (x1 < 0) { ms += f.Ms; continue; }   // кадр не змінився — довше показуємо попередній
                Flush();
                fx = x0; fy = y0; fw = x1 - x0 + 1; fh = y1 - y0 + 1; ms = f.Ms; tr = true;
                px = new byte[fw * fh];
                for (int y = 0; y < fh; y++)
                    for (int x = 0; x < fw; x++)
                    {
                        int s = (y0 + y) * w + x0 + x;
                        px[y * fw + x] = cur[s] != prev[s] ? cur[s] : (byte)Transparent;
                    }
                prev = cur;
            }
            Flush();
            o.WriteByte(0x3B);
            return o.ToArray();
        }

        /// <summary>LZW із мінімальним кодом 8 біт. Таблиця з «поколіннями»: очищення без перезапису 1 млн комірок</summary>
        static byte[] Lzw(byte[] px)
        {
            const int clear = 256, eoi = 257;
            var o = new MemoryStream(); int acc = 0, bits = 0, size = 9, next = eoi + 1, gen = 1;
            void Emit(int code) { acc |= code << bits; bits += size; while (bits >= 8) { o.WriteByte((byte)acc); acc >>= 8; bits -= 8; } }
            var table = new int[4096 * 256];
            Emit(clear);
            int prefix = px[0];
            for (int i = 1; i < px.Length; i++)
            {
                int slot = prefix << 8 | px[i], e = table[slot];
                if (e >> 12 == gen) { prefix = e & 4095; continue; }
                Emit(prefix);
                if (next < 4096)
                {
                    table[slot] = gen << 12 | next++;
                    if (next > 1 << size && size < 12) size++;
                }
                else { Emit(clear); gen++; size = 9; next = eoi + 1; }
                prefix = px[i];
            }
            Emit(prefix); Emit(eoi);
            if (bits > 0) o.WriteByte((byte)acc);
            return o.ToArray();
        }
    }
}
