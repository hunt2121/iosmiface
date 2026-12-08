// SPDX-License-Identifier: MIT
// Знаки до цифр: мапінг символів на кадри набору цифр і розкладка рядка (еталонна модель для редактора, перегляду й тестів).
// Кадри набору: 0–9 цифри, 10 мінус, 11 крапка (їх бере браслет сам), 12 і далі — додаткові знаки.

using System;
using System.Collections.Generic;

namespace BandFace.Faces
{
    public static class Glyphs
    {
        public const int Minus = 10, Dot = 11, Colon = 12, Slash = 13, Percent = 14, Degree = 15, Plus = 16,
            C = 17, F = 18, K = 19, SmallK = 20, M = 21, SmallM = 22, Dash = 23, Blank = 24;
        /// <summary>Кількість кадрів повного набору (0–24)</summary>
        public const int Count = 25;
        /// <summary>Знаки, що йдуть після мінуса й крапки: послідовність кадрів 12…24</summary>
        public static readonly string[] Extra = { ":", "/", "%", "°", "+", "C", "F", "K", "k", "M", "m", "−−", " " };

        /// <summary>Кадр для символу; -1, якщо символу в наборі немає</summary>
        public static int Index(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            switch (c)
            {
                case '-': case '−': case '–': return Minus;
                case '.': case ',': return Dot;
                case ':': return Colon;
                case '/': return Slash;
                case '%': return Percent;
                case '°': return Degree;
                case '+': return Plus;
                case 'C': return C;
                case 'F': return F;
                case 'K': return K;
                case 'k': return SmallK;
                case 'M': return M;
                case 'm': return SmallM;
                case ' ': return Blank;
                default: return -1;
            }
        }
    }

    public sealed class GlyphPlacement
    {
        public char Ch; public int Frame; public int X; public int W;
    }

    public sealed class GlyphLine
    {
        public readonly List<GlyphPlacement> Items = new List<GlyphPlacement>();
        /// <summary>Символи, яких немає в наборі (замінені на запасний кадр або пропущені)</summary>
        public readonly List<char> Missing = new List<char>();
        public int Width;
        /// <summary>Лівий край рядка в контейнері після вирівнювання</summary>
        public int Left;
        /// <summary>Рядок ширший за контейнер (обрізатиметься)</summary>
        public bool Overflow;
    }

    public static class GlyphLayout
    {
        /// <summary>Розкладка рядка в потоці: X наступного = X поточного + ширина гліфа + інтервал (ширина кожного свого, не найбільшої цифри).
        /// frameWidth(i) — ширина кадру i або ≤0, якщо кадру нема. Порожнє значення (null/"") дає прочерк.
        /// Символ без кадру замінюється запасним (мінус) або пропускається; винятків і зламаних кадрів немає.
        /// align: 0 — ліворуч, 1 — по центру, 2 — праворуч.</summary>
        public static GlyphLine Layout(string s, Func<int, int> frameWidth, int spacing, int container, int align)
        {
            var line = new GlyphLine();
            bool Has(int f) => f >= 0 && frameWidth(f) > 0;
            if (string.IsNullOrEmpty(s))
            {
                // «немає даних»: прочерк одним кадром, а якщо його нема, двома мінусами
                if (Has(Glyphs.Dash)) s = "\u0001";
                else s = "--";
            }
            int x = 0;
            foreach (char ch in s)
            {
                int f = ch == '\u0001' ? Glyphs.Dash : Glyphs.Index(ch);
                if (!Has(f))
                {
                    line.Missing.Add(ch);
                    f = Has(Glyphs.Minus) ? Glyphs.Minus : -1;
                    if (f < 0) continue;
                }
                int w = frameWidth(f);
                line.Items.Add(new GlyphPlacement { Ch = ch, Frame = f, X = x, W = w });
                x += w + spacing;
            }
            line.Width = line.Items.Count == 0 ? 0 : x - spacing;
            line.Overflow = line.Width > container;
            int free = container - line.Width;
            line.Left = align == 1 ? free / 2 : align == 2 ? free : 0;
            if (line.Left < 0) line.Left = 0;
            foreach (var it in line.Items) it.X += line.Left;
            return line;
        }
    }
}
