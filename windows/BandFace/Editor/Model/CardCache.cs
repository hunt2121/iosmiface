// SPDX-License-Identifier: LicenseRef-BandFace
// Кеш карток списку циферблатів на диску: вага готового .bin і мініатюри. Між запусками повне збирання й малювання
// кожного циферблата не повторюються, поки проєкт не змінили. Вага — лише з потоку інтерфейсу; мініатюри читає й пише
// потік FaceWorker (один), перевірка наявності (HasThumb) — з будь-якого.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;

namespace BandFace.Creator
{
    static class CardCache
    {
        /// <summary>Ревізія компілятора: змінюється, коли змінюється результат збирання (розмір .bin) — стара вага недійсна</summary>
        const string CompilerRev = "c4";
        /// <summary>Ревізія рендерера: змінюється, коли змінюється малювання циферблата — старі мініатюри недійсні</summary>
        const string RendererRev = "r3";
        const int MaxSizes = 400;

        static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BandFace", "Creator", "Cache");
        static string SizesFile => Path.Combine(Dir, "sizes-" + CompilerRev + ".txt");

        static Dictionary<string, int> sizes;

        static void Load()
        {
            if (sizes != null) return;
            sizes = new Dictionary<string, int>();
            try
            {
                if (!File.Exists(SizesFile)) return;
                foreach (var line in File.ReadAllLines(SizesFile, Encoding.UTF8))
                {
                    int t = line.LastIndexOf('\t');
                    if (t > 0 && int.TryParse(line.Substring(t + 1), out var n)) sizes[line.Substring(0, t)] = n;
                }
            }
            catch (Exception) { }
        }

        /// <summary>Вага з минулих запусків за ключем проєкту (id, дата зміни, висота картки)</summary>
        public static bool TryGetSize(string key, out int n) { Load(); return sizes.TryGetValue(key, out n); }

        public static void SetSize(string key, int n)
        {
            Load();
            sizes[key] = n;
            if (sizes.Count > MaxSizes) sizes = sizes.Skip(sizes.Count - 300).ToDictionary(k => k.Key, k => k.Value);   // старі версії проєктів не копимо
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllLines(SizesFile, sizes.Select(kv => kv.Key + "\t" + kv.Value), Encoding.UTF8);
            }
            catch (Exception) { }
        }

        static string ThumbPath(string projectId, string version)
        {
            var safe = new string(projectId.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
            var hash = BitConverter.ToString(SHA1.Create().ComputeHash(Encoding.UTF8.GetBytes(version))).Replace("-", "").Substring(0, 10).ToLowerInvariant();
            return Path.Combine(Dir, "thumbs", safe + "-" + hash + "-" + RendererRev + "-" + LangPack.Lang + ".png");
        }

        /// <summary>Мініатюра для цієї версії вже є на диску</summary>
        public static bool HasThumb(string projectId, string version)
        {
            try { return File.Exists(ThumbPath(projectId, version)); }
            catch (Exception) { return false; }
        }

        /// <summary>Мініатюра з диска (заморожена) або null</summary>
        public static BitmapSource LoadThumb(string projectId, string version)
        {
            try
            {
                var p = ThumbPath(projectId, version);
                if (!File.Exists(p)) return null;
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;       // файл не лишається відкритим
                bi.StreamSource = new MemoryStream(File.ReadAllBytes(p));
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Зберігає мініатюру; файли попередніх версій цього проєкту видаляються</summary>
        public static void SaveThumb(string projectId, string version, BitmapSource img)
        {
            try
            {
                var p = ThumbPath(projectId, version);
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                var prefix = Path.GetFileName(p).Substring(0, Path.GetFileName(p).IndexOf('-')) + "-";
                foreach (var old in Directory.GetFiles(Path.GetDirectoryName(p), prefix + "*.png")) File.Delete(old);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(img));
                using (var fs = File.Create(p)) enc.Save(fs);
            }
            catch (Exception) { }
        }
    }
}
