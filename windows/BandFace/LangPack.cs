// SPDX-License-Identifier: LicenseRef-BandFace
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace BandFace
{
    /// <summary>Додаткові мови інтерфейсу. Українська, англійська й російська — у таблицях Strings.cs і EditorStrings.cs,
    /// решта — у файлах Lang/&lt;мова&gt;.txt: рядки «app.ключ=текст» і «editor.ключ=текст». Чого немає у файлі — англійською.</summary>
    static class LangPack
    {
        /// <summary>Мови в порядку меню: код (дві літери) і власна назва</summary>
        public static readonly string[][] All =
        {
            new[] { "uk", "Українська" }, new[] { "en", "English" }, new[] { "ru", "Русский" }, new[] { "ja", "日本語" },
            new[] { "fr", "Français" }, new[] { "de", "Deutsch" }, new[] { "pl", "Polski" }, new[] { "zh", "简体中文" },
            new[] { "es", "Español" }, new[] { "pt", "Português" }, new[] { "it", "Italiano" }, new[] { "tr", "Türkçe" },
            new[] { "ko", "한국어" }, new[] { "vi", "Tiếng Việt" }, new[] { "id", "Indonesia" }, new[] { "cs", "Čeština" },
            new[] { "ar", "العربية" },
        };

        // читаються при першому зверненні до текстів, а не разом зі списком мов:
        // App спершу питає Known() і лише потім ставить вибрану мову
        static class Current
        {
            internal static readonly string Lang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            internal static readonly Dictionary<string, string> Texts = Load(Lang);
            static Current() { }
        }

        /// <summary>Мова інтерфейсу — з файла Lang</summary>
        public static bool Active => Current.Texts.Count > 0;

        /// <summary>Мова інтерфейсу: одна з All, інша — англійська</summary>
        public static string Lang => Known(Current.Lang) ? Current.Lang : "en";

        public static bool Known(string code) => Array.Exists(All, l => l[0] == code);

        /// <summary>Текст із файла мови; null — немає</summary>
        public static string Get(string table, string key) => Current.Texts.TryGetValue(table + "." + key, out var s) ? s : null;

        /// <summary>Кінцівка ключа для кількості: «1» — «1 стиль», «2» — «3 стилі», «5» — «5 стилів» (за правилами мови інтерфейсу)</summary>
        public static string Form(long n)
        {
            long a = n % 10, b = n % 100;
            bool few = a >= 2 && a <= 4 && (b < 12 || b > 14);
            switch (Current.Lang)
            {
                case "uk": case "ru": return a == 1 && b != 11 ? "1" : few ? "2" : "5";
                case "pl": return n == 1 ? "1" : few ? "2" : "5";
                case "cs": return n == 1 ? "1" : n >= 2 && n <= 4 ? "2" : "5";
                case "ar": return n == 1 ? "1" : b >= 3 && b <= 10 ? "2" : "5";
                case "fr": case "pt": return n <= 1 ? "1" : "5";
                default: return n == 1 ? "1" : "5";
            }
        }

        static Dictionary<string, string> Load(string code)
        {
            var d = new Dictionary<string, string>();
            using (var s = typeof(LangPack).Assembly.GetManifestResourceStream("lang-" + code))
            {
                if (s == null) return d;
                using (var r = new StreamReader(s, Encoding.UTF8))
                    for (string line; (line = r.ReadLine()) != null;)
                    {
                        int i = line.IndexOf('=');
                        if (i > 0) d[line.Substring(0, i)] = line.Substring(i + 1).Replace("\\n", "\n");
                    }
            }
            return d;
        }

        /// <summary>Заголовок великими літерами за правилами мови інтерфейсу; назва Xiaomi — латиницею й у турецькій</summary>
        public static string Upper(string text) => text.ToUpper(CultureInfo.CurrentUICulture).Replace("X\u0130AOM\u0130", "XIAOMI");
    }
}
