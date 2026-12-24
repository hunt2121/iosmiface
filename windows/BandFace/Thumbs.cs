// SPDX-License-Identifier: MIT
// Невеликі картинки на диску (%LocalAppData%\BandFace): мініатюри циферблатів для меню браслета, значки застосунків .rpk
// і готові до передачі превʼю. Те саме, що FaceThumbCache, RpkIconCache і PreviewFiles в iOS.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BandFace
{
    sealed class ThumbCache
    {
        /// <summary>Мініатюри циферблатів, встановлених через BandFace: браслет картинок не віддає</summary>
        public static readonly ThumbCache Faces = new ThumbCache("FaceThumbs", 100, 20);
        /// <summary>Значки застосунків: єдине джерело — пакет під час встановлення</summary>
        public static readonly ThumbCache Apps = new ThumbCache("RpkIcons", 88, 100);

        readonly string _folder; readonly int _height, _limit;
        readonly Dictionary<string, BitmapSource> _memory = new Dictionary<string, BitmapSource>();

        ThumbCache(string folder, int height, int limit) { _folder = folder; _height = height; _limit = limit; }

        internal static string Folder(string name)
        {
            var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BandFace", name);
            Directory.CreateDirectory(d);
            return d;
        }

        /// <summary>Ім'я файла з id: лише літери, цифри, «.», «-», «_» — вийти за теку не можна</summary>
        string PathOf(string id) => Path.Combine(Folder(_folder), new string(id.Select(c => c < 128 && char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_' ? c : '_').ToArray()) + ".png");

        public BitmapSource Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (_memory.TryGetValue(id, out var b)) return b;
            try { var p = PathOf(id); b = File.Exists(p) ? Load(File.ReadAllBytes(p)) : null; }
            catch (Exception) { b = null; }
            return _memory[id] = b;
        }

        public void Put(string id, BitmapSource image)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (image == null) { Remove(id); return; }
            try
            {
                var small = Pictures.Scale(image, Math.Max(1, (int)Math.Round((double)image.PixelWidth * _height / image.PixelHeight)), _height, false);
                _memory[id] = small;
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(small));
                using (var f = File.Create(PathOf(id))) enc.Save(f);
                Pictures.Prune(Folder(_folder), _limit);
            }
            catch (Exception) { }
        }

        public void Remove(string id)
        {
            _memory.Remove(id);
            try { File.Delete(PathOf(id)); } catch (Exception) { }
        }

        /// <summary>Картинка з байтів файла; null — не вдалося прочитати</summary>
        public static BitmapSource Load(byte[] data)
        {
            if (data == null) return null;
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = new MemoryStream(data);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch (Exception) { return null; }
        }
    }

    static class Pictures
    {
        public static BitmapSource Scale(BitmapSource image, int w, int h, bool black)
        {
            var dv = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
            using (var dc = dv.RenderOpen())
            {
                if (black) dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, w, h));
                dc.DrawImage(image, new Rect(0, 0, w, h));
            }
            var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            r.Render(dv);
            r.Freeze();
            return r;
        }

        /// <summary>Зайві — ті, які найдовше не потрібні</summary>
        public static void Prune(string folder, int limit)
        {
            foreach (var f in new DirectoryInfo(folder).GetFiles().OrderByDescending(f => f.LastWriteTimeUtc).Skip(limit))
                try { f.Delete(); } catch (Exception) { }
        }
    }

    /// <summary>Готові до передачі превʼю: JPEG розміру екрана браслета. Останні 40 лежать на диску — як і на браслеті.</summary>
    static class PreviewFiles
    {
        const int Width = 212, Height = 520, Quality = 90, Limit = 40;

        public static string Name(byte[] data)
        {
            using (var m = MD5.Create()) return string.Concat(m.ComputeHash(data).Take(8).Select(b => b.ToString("x2")));
        }

        static string PathOf(string id) => Path.Combine(ThumbCache.Folder("Previews"), Name(Encoding.UTF8.GetBytes(Quality + "/" + id)) + ".jpg");

        /// <summary>Уже готова картинка; null — ще не робили</summary>
        public static byte[] Stored(string id)
        {
            try
            {
                var p = PathOf(id);
                if (!File.Exists(p)) return null;
                var data = File.ReadAllBytes(p);
                if (data.Length == 0) return null;
                File.SetLastWriteTimeUtc(p, DateTime.UtcNow);
                return data;
            }
            catch (Exception) { return null; }
        }

        public static async Task<byte[]> MakeAsync(string id, BitmapSource image, bool keep)
        {
            // без прозорості: на браслеті фон чорний
            var px = new byte[Width * Height * 4];
            Pictures.Scale(image, Width, Height, true).CopyPixels(px, Width * 4, 0);
            var data = await EncodeAsync(px);
            if (keep) try { File.WriteAllBytes(PathOf(id), data); Pictures.Prune(ThumbCache.Folder("Previews"), Limit); } catch (Exception) { }
            return data;
        }

        /// <summary>Кодувальник WPF завжди зменшує колір удвічі (4:2:0), і кольорові цифри та риски розмиваються; цей зберігає колір повністю (4:4:4)</summary>
        static async Task<byte[]> EncodeAsync(byte[] bgra)
        {
            var options = new Windows.Graphics.Imaging.BitmapPropertySet
            {
                { "ImageQuality", new Windows.Graphics.Imaging.BitmapTypedValue(Quality / 100f, Windows.Foundation.PropertyType.Single) },
                { "JpegYCrCbSubsampling", new Windows.Graphics.Imaging.BitmapTypedValue((byte)3, Windows.Foundation.PropertyType.UInt8) },   // 3 — 4:4:4
            };
            using (var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream())
            {
                var enc = await Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(Windows.Graphics.Imaging.BitmapEncoder.JpegEncoderId, stream, options);
                enc.SetPixelData(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Ignore, Width, Height, 96, 96, bgra);
                await enc.FlushAsync();
                var data = new byte[stream.Size];
                using (var reader = new Windows.Storage.Streams.DataReader(stream.GetInputStreamAt(0)))
                {
                    await reader.LoadAsync((uint)data.Length);
                    reader.ReadBytes(data);
                }
                return data;
            }
        }
    }
}
