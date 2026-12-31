// SPDX-License-Identifier: LicenseRef-BandFace
// Превʼю циферблата, написаного на Lua: виконує його код і малює результат у пікселях браслета
// (як в iOS: LuaPreview.swift, FaceRenderer.drawLua). Формат списку — на початку BandLua/preview.lua.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BandFace.Faces;

namespace BandFace.Creator
{
    static class LuaPreview
    {
        [DllImport("bandlua", CallingConvention = CallingConvention.Cdecl)]
        static extern int bandlua_preview(IntPtr[] keys, IntPtr[] vals, UIntPtr[] lens, int n, out IntPtr result, out UIntPtr length);
        [DllImport("bandlua", CallingConvention = CallingConvention.Cdecl)]
        static extern void bandlua_free(IntPtr p);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibrary(string path);

        /// <summary>Бібліотека лежить поруч із програмою, окрема для 64 і 32 біт. Немає її — превʼю показує готову картинку.</summary>
        static readonly bool Ready = LoadLibrary(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lua", IntPtr.Size == 8 ? "x64" : "x86", "bandlua.dll")) != IntPtr.Zero;

        /// <summary>Список для малювання; null — код не вдалося виконати або в ньому є те, чого превʼю не вміє; порожній рядок — на екрані нічого немає</summary>
        public static string Run(string main, Dictionary<string, byte[]> files, int width, int height, int color, string language, Func<string, int> value)
        {
            if (!Ready) return null;
            byte[] Text(object o) => Encoding.UTF8.GetBytes(Convert.ToString(o, CultureInfo.InvariantCulture));
            var input = new List<KeyValuePair<string, byte[]>>
            {
                new KeyValuePair<string, byte[]>("main", Text(main)), new KeyValuePair<string, byte[]>("w", Text(width)),
                new KeyValuePair<string, byte[]>("h", Text(height)), new KeyValuePair<string, byte[]>("index", Text(color)), new KeyValuePair<string, byte[]>("lang", Text(language)),
            };
            // від картинок потрібен лише розмір
            foreach (var f in files) input.Add(new KeyValuePair<string, byte[]>("f:" + f.Key, f.Key.EndsWith(".png") ? f.Value.Take(24).ToArray() : f.Value));
            // код сам каже, яких значень йому бракує
            for (int i = 0; i < 4; i++)
            {
                var s = Call(input);
                if (s == null) return null;
                if (s == "EMPTY") return "";
                if (!s.StartsWith("NEED ", StringComparison.Ordinal)) return s;
                foreach (var n in s.Split(' ').Skip(1)) input.Add(new KeyValuePair<string, byte[]>("v:" + n, Text(value(n))));
            }
            return null;
        }

        static string Call(List<KeyValuePair<string, byte[]>> input)
        {
            int n = input.Count;
            IntPtr[] keys = new IntPtr[n], vals = new IntPtr[n];
            var lens = new UIntPtr[n];
            try
            {
                for (int i = 0; i < n; i++)
                {
                    var k = Encoding.UTF8.GetBytes(input[i].Key + "\0");
                    keys[i] = Marshal.AllocHGlobal(k.Length);
                    Marshal.Copy(k, 0, keys[i], k.Length);
                    var v = input[i].Value;
                    vals[i] = Marshal.AllocHGlobal(Math.Max(1, v.Length));
                    Marshal.Copy(v, 0, vals[i], v.Length);
                    lens[i] = (UIntPtr)(uint)v.Length;
                }
                int rc = bandlua_preview(keys, vals, lens, n, out var p, out var len);
                if (p == IntPtr.Zero) return null;
                try
                {
                    if (rc != 0) return null;
                    var o = new byte[(int)len];
                    Marshal.Copy(p, o, 0, o.Length);
                    return Encoding.UTF8.GetString(o);
                }
                finally { bandlua_free(p); }
            }
            finally
            {
                foreach (var p in keys) Marshal.FreeHGlobal(p);
                foreach (var p in vals) Marshal.FreeHGlobal(p);
            }
        }

        public static BitmapSource Draw(string items, int width, int height, Func<string, RgbaImage> file)
        {
            var dv = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
            TextOptions.SetTextRenderingMode(dv, TextRenderingMode.Grayscale);
            var pictures = new Dictionary<string, BitmapSource>();
            Color Argb(int rgb, int opa) => Color.FromArgb((byte)opa, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            Brush Fill(int rgb, int opa) { var b = new SolidColorBrush(Argb(rgb, opa)); b.Freeze(); return b; }
            using (var dc = dv.RenderOpen())
            {
                foreach (var line in items.Split('\n'))
                {
                    var t = line.Split(' ');
                    int I(int k) => int.Parse(t[k], CultureInfo.InvariantCulture);
                    switch (t[0])
                    {
                        case "C":
                            dc.PushClip(new RectangleGeometry(new Rect(I(1), I(2), Math.Max(0, I(3)), Math.Max(0, I(4))), I(5), I(5)));
                            break;
                        case "E": dc.Pop(); break;
                        case "B":
                        {
                            if (I(3) <= 0 || I(4) <= 0) break;
                            var r = new Rect(I(1), I(2), I(3), I(4));
                            double k = Math.Min(I(5), Math.Min(r.Width, r.Height) / 2);
                            if (I(7) > 0) dc.DrawRoundedRectangle(Fill(I(6), I(7)), null, r, k, k);
                            int b = I(8);
                            if (b <= 0 || I(10) <= 0) break;
                            var ring = new GeometryGroup { FillRule = FillRule.EvenOdd };
                            ring.Children.Add(new RectangleGeometry(r, k, k));
                            if (r.Width > 2 * b && r.Height > 2 * b)
                                ring.Children.Add(new RectangleGeometry(new Rect(r.X + b, r.Y + b, r.Width - 2 * b, r.Height - 2 * b), Math.Max(0, k - b), Math.Max(0, k - b)));
                            dc.DrawGeometry(Fill(I(9), I(10)), null, ring);
                            break;
                        }
                        case "I":
                        {
                            if (I(3) <= 0 || I(5) <= 0) break;
                            var img = Tinted(pictures, string.Join(" ", t.Skip(10)), I(8), I(9), file);
                            if (img == null) break;
                            var m = Matrix.Identity;
                            m.Translate(-I(6), -I(7)); m.Scale(I(5) / 256.0, I(5) / 256.0); m.Rotate(I(4) / 10.0); m.Translate(I(1) + I(6), I(2) + I(7));
                            dc.PushTransform(new MatrixTransform(m));
                            dc.PushOpacity(I(3) / 255.0);
                            dc.DrawImage(img, new Rect(0, 0, img.PixelWidth, img.PixelHeight));
                            dc.Pop(); dc.Pop();
                            break;
                        }
                        case "T":
                        {
                            var f = new FormattedText(Uri.UnescapeDataString(t[10]), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, FaceRenderer.TextFont(t[5]), I(4), Fill(I(6), I(7)), 1.0);
                            dc.DrawText(f, new Point(I(1) - f.WidthIncludingTrailingWhitespace * I(8) / 2, I(2) - f.Height * I(9) / 2));
                            break;
                        }
                    }
                }
            }
            var o = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            o.Render(dv);
            o.Freeze();
            return o;
        }

        /// <summary>Картинка, замішана з кольором (opa: 0 — без кольору, 255 — лише колір); прозорість не змінюється</summary>
        static BitmapSource Tinted(Dictionary<string, BitmapSource> done, string path, int rgb, int opa, Func<string, RgbaImage> file)
        {
            var key = opa > 0 ? path + "#" + rgb + "#" + opa : path;
            if (done.TryGetValue(key, out var ready)) return ready;
            var src = file(path);
            if (src != null && opa > 0)
            {
                var px = (byte[])src.Px.Clone();
                int[] c = { rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255 };
                for (int i = 0; i + 3 < px.Length; i += 4)
                    for (int k = 0; k < 3; k++) px[i + k] = (byte)((px[i + k] * (255 - opa) + c[k] * opa + 127) / 255);
                src = new RgbaImage(src.W, src.H, px);
            }
            return done[key] = src?.ToBitmap();
        }
    }
}
