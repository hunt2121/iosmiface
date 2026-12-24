using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace BandFace
{
    /// <summary>Ключ браслета: файл у %AppData%\BandFace, зашифрований DPAPI (лише для цього користувача Windows).</summary>
    static class Storage
    {
        static string PathOf(string name)
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BandFace");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, name);
        }

        public static string LoadKey()
        {
            try
            {
                var p = PathOf("key.bin");
                if (!File.Exists(p)) return "";
                return Encoding.ASCII.GetString(ProtectedData.Unprotect(File.ReadAllBytes(p), null, DataProtectionScope.CurrentUser));
            }
            catch (Exception) { return ""; }
        }

        public static void SaveKey(string hex)
        {
            try { File.WriteAllBytes(PathOf("key.bin"), ProtectedData.Protect(Encoding.ASCII.GetBytes(hex), null, DataProtectionScope.CurrentUser)); }
            catch (Exception) { }
        }

        // ---- Ключі за браслетами: «адреса(hex)=ключ» по рядку, усе під DPAPI ----
        static System.Collections.Generic.Dictionary<string, string> LoadKeys()
        {
            var d = new System.Collections.Generic.Dictionary<string, string>();
            try
            {
                var p = PathOf("keys.bin");
                if (!File.Exists(p)) return d;
                var text = Encoding.ASCII.GetString(ProtectedData.Unprotect(File.ReadAllBytes(p), null, DataProtectionScope.CurrentUser));
                foreach (var line in text.Split('\n'))
                {
                    var kv = line.Trim().Split('=');
                    if (kv.Length == 2 && kv[0].Length > 0 && kv[1].Length == 32) d[kv[0]] = kv[1];
                }
            }
            catch (Exception) { }
            return d;
        }

        /// <summary>Ключ цього браслета (порожньо, якщо невідомий)</summary>
        public static string LoadKeyFor(ulong address)
        {
            string k; return LoadKeys().TryGetValue(address.ToString("X"), out k) ? k : "";
        }

        /// <summary>Те саме, а якщо за адресою немає — за хвостом назви («Xiaomi Smart Band 11 4A85» — останні 4 символи MAC), як в iOS</summary>
        public static string LoadKeyFor(ulong address, string name)
        {
            var k = LoadKeyFor(address);
            if (k.Length > 0) return k;
            var m = System.Text.RegularExpressions.Regex.Match(name ?? "", " ([0-9a-fA-F]{4})$");
            if (!m.Success) return "";
            string found = "";
            foreach (var kv in LoadKeys())
            {
                if (!kv.Key.PadLeft(12, '0').EndsWith(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase)) continue;
                if (found.Length > 0) return "";   // таких кілька — не вгадуємо
                found = kv.Value;
            }
            return found;
        }

        /// <summary>Чи збережено ключ хоч для одного браслета</summary>
        public static bool HasAnyBandKey() { return LoadKeys().Count > 0; }

        public static void SaveKeyFor(ulong address, string hex)
        {
            try
            {
                var d = LoadKeys();
                var a = address.ToString("X");
                if (string.IsNullOrEmpty(hex)) d.Remove(a); else d[a] = hex;
                var sb = new StringBuilder();
                foreach (var kv in d) sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\n');
                File.WriteAllBytes(PathOf("keys.bin"), ProtectedData.Protect(Encoding.ASCII.GetBytes(sb.ToString()), null, DataProtectionScope.CurrentUser));
            }
            catch (Exception) { }
        }

        public static string LogPath => PathOf("log.txt");

        /// <summary>Журнал дописується у файл, щоб його можна було надіслати й після закриття програми.</summary>
        public static void AppendLog(string line)
        {
            try
            {
                var p = PathOf("log.txt");
                var fi = new FileInfo(p);
                if (fi.Exists && fi.Length > 2_000_000)
                {
                    var old = PathOf("log.old.txt");
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(p, old);
                }
                File.AppendAllText(p, line + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception) { }
        }

        /// <summary>Невеликі налаштування (тема, мова, останній браслет) — текстові файли поруч із ключем.</summary>
        public static string LoadText(string name, string fallback = "")
        {
            try { var p = PathOf(name + ".txt"); return File.Exists(p) ? File.ReadAllText(p).Trim() : fallback; }
            catch (Exception) { return fallback; }
        }

        public static void SaveText(string name, string value)
        {
            try
            {
                var p = PathOf(name + ".txt");
                if (string.IsNullOrEmpty(value)) { if (File.Exists(p)) File.Delete(p); }
                else File.WriteAllText(p, value);
            }
            catch (Exception) { }
        }

        public static bool LoadDev()
        {
            try { return File.Exists(PathOf("dev.flag")); } catch (Exception) { return false; }
        }

        public static void SaveDev(bool on)
        {
            try { var p = PathOf("dev.flag"); if (on) File.WriteAllText(p, "1"); else if (File.Exists(p)) File.Delete(p); }
            catch (Exception) { }
        }
    }
}
