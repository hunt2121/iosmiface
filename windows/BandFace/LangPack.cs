// SPDX-License-Identifier: MIT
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
        };

        static readonly Dictionary<string, string> Texts = Load(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

        /// <summary>Мова інтерфейсу — з файла Lang</summary>
        public static bool Active => Texts.Count > 0;

        public static bool Known(string code) => Array.Exists(All, l => l[0] == code);

        /// <summary>Текст із файла мови; null — немає</summary>
        public static string Get(string table, string key) => Texts.TryGetValue(table + "." + key, out var s) ? s : null;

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
    }
}
