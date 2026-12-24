// SPDX-License-Identifier: MIT
// Кадри анімації циферблата в розмірі екрана браслета (212×520) для показу на ньому. Малювання — у потоці інтерфейсу
// з передиханнями, щоб вікно не завмирало; стискання (BandGif) — у фоні.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BandFace.Creator;
using BandFace.Protocol;

namespace BandFace
{
    static class BandAnimation
    {
        /// <summary>Уже готова анімація капсули на вкладці «Циферблати»</summary>
        public static async Task<List<GifFrame>> FromShots(PreviewShots shots)
        {
            var all = new List<GifFrame>();
            foreach (var image in shots.Frames) { all.Add(new GifFrame(Pixels(image), shots.IntervalMs)); await Breathe(); }
            return all;
        }

        /// <summary>Проєкт, відкритий у перегляді редактора; null — на темі немає анімації</summary>
        public static async Task<List<GifFrame>> FromProject(FaceProject p, int theme, int variant)
        {
            var r = new FaceRenderer(p) { Live = true, ColorVariant = variant };
            if (!FacePreview.Steps(p, r, theme, out var count, out var stride, out var step) || count < 2) return null;
            var all = new List<GifFrame>();
            for (int i = 0; i < count; i++)
            {
                r.Time = (i * stride + 0.5) * step / 1000.0;
                all.Add(new GifFrame(Pixels(r.Render(theme, (double)BandGif.Height / p.Meta.Device.Height).Image as BitmapSource), step * stride));
                await Breathe();
            }
            return all;
        }

        /// <summary>GIF із магазину: кадри в ньому — лише змінені частини, тож складаємо їх у цілі</summary>
        public static async Task<List<GifFrame>> FromGif(byte[] gif)
        {
            if (gif == null) return null;
            var d = new GifBitmapDecoder(new MemoryStream(gif), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (d.Frames.Count < 2) return null;
            int w = BitConverter.ToUInt16(gif, 6), h = BitConverter.ToUInt16(gif, 8);
            var canvas = new byte[w * h * 4];
            for (int i = 3; i < canvas.Length; i += 4) canvas[i] = 255;
            var ms = d.Frames.Select(f => Math.Max(10.0, 10 * Meta(f, "/grctlext/Delay"))).ToList();
            double speed = (BandGif.CycleMs(gif) ?? ms.Sum()) / ms.Sum();   // справжня швидкість записана у файлі окремо
            var all = new List<GifFrame>();
            for (int n = 0; n < d.Frames.Count; n++)
            {
                var f = new FormatConvertedBitmap(d.Frames[n], PixelFormats.Bgra32, null, 0);
                int fw = f.PixelWidth, fh = f.PixelHeight, x0 = Meta(d.Frames[n], "/imgdesc/Left"), y0 = Meta(d.Frames[n], "/imgdesc/Top");
                var part = new byte[fw * fh * 4];
                f.CopyPixels(part, fw * 4, 0);
                for (int y = 0; y < fh && y0 + y < h; y++)
                    for (int x = 0; x < fw && x0 + x < w; x++)
                    {
                        int s = (y * fw + x) * 4;
                        if (part[s + 3] > 127) Buffer.BlockCopy(part, s, canvas, ((y0 + y) * w + x0 + x) * 4, 4);
                    }
                all.Add(new GifFrame(Pixels(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, canvas, w * 4)), Math.Max(1, (int)Math.Round(ms[n] * speed))));
                await Breathe();
            }
            return all;
        }

        static int Meta(BitmapFrame f, string query)
        {
            try { return Convert.ToInt32((f.Metadata as BitmapMetadata)?.GetQuery(query) ?? 0); } catch (Exception) { return 0; }
        }

        static async Task Breathe() => await Dispatcher.Yield(DispatcherPriority.Background);

        static byte[] Pixels(BitmapSource image)
        {
            if (image.PixelWidth != BandGif.Width || image.PixelHeight != BandGif.Height || image.Format != PixelFormats.Pbgra32)
                image = Pictures.Scale(image, BandGif.Width, BandGif.Height, true);
            var px = new byte[BandGif.Width * BandGif.Height * 4];
            image.CopyPixels(px, BandGif.Width * 4, 0);
            return px;
        }
    }
}
