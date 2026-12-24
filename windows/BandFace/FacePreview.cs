using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Imaging;
using BandFace.Creator;
using BandFace.Faces;

namespace BandFace
{
    sealed class PreviewShots
    {
        public readonly List<BitmapSource> Frames = new List<BitmapSource>();
        public int IntervalMs = 100;
    }

    /// <summary>
    /// Превʼю циферблата для вкладки «Циферблати», як в iOS: малюється з ресурсів .bin рушієм редактора,
    /// рівно під висоту капсули. Якщо на основному екрані є анімація (Sprite) — кадри з кроком її інтервалу (до 120).
    /// </summary>
    static class FacePreview
    {
        const int MaxFrames = 120;

        /// <returns>null — не вдалося намалювати (тоді показуємо вбудоване у файл превʼю).</returns>
        public static PreviewShots Render(byte[] bin, double heightPx)
        {
            try
            {
                var u = FaceProject.Unpack(bin);
                var p = new FaceProject("preview", null, u.Item1, u.Item2, new ProjectMeta());
                var r = new FaceRenderer(p);
                double scale = heightPx / p.Meta.Device.Height;
                var shots = new PreviewShots();

                bool animated = Steps(p, r, 0, out var count, out var stride, out var step);
                if (animated) shots.IntervalMs = step * stride;
                for (int i = 0; i < count; i++)
                {
                    r.Time = !animated ? 0 : (i * stride + 0.5) * step / 1000.0;
                    shots.Frames.Add(r.Render(0, scale).Image);
                }
                return shots;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Скільки кадрів малювати, через скільки кроків Sprite і крок у мс; false — анімації на темі немає</summary>
        internal static bool Steps(FaceProject p, FaceRenderer r, int theme, out int count, out int stride, out int step)
        {
            var sprites = p.Layouts(theme).Select(p.ElementOf).Where(e => e != null && e.Tag == "Sprite").ToList();
            int total = sprites.Count == 0 ? 1
                : sprites.Max(sp => Math.Max(1, r.Frames(p.ResourceRef(sp.Str("ref"))).Count));
            stride = (total + MaxFrames - 1) / MaxFrames;   // довші анімації проріджуємо, цикл лишається повним
            count = (total + stride - 1) / stride;
            step = sprites.Count == 0 ? 100 : Math.Max(1, sprites[0].Int("interval", 100));
            return sprites.Count > 0;
        }
    }
}
