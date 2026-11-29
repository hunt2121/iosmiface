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

        public static string LogPath => PathOf("log.txt");

        /// <summary>Усі підсумки встановлень (з режимами) — один файл для порівняння запусків.</summary>
        public static string SummariesPath => PathOf("summaries.txt");

        public static void AppendSummary(string line)
        {
            try { File.AppendAllText(PathOf("summaries.txt"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + line + Environment.NewLine, Encoding.UTF8); }
            catch (Exception) { }
        }

        public static string ReadSummaries()
        {
            try { var p = PathOf("summaries.txt"); return File.Exists(p) ? File.ReadAllText(p) : ""; } catch (Exception) { return ""; }
        }

        /// <summary>Папка з файлами журналу, підсумків і звіту.</summary>
        public static string ReportPath(string name) => PathOf(name);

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
