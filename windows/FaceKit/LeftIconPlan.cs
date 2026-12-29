// SPDX-License-Identifier: LicenseRef-BandFace
// Іконка ліворуч від числа: геометрія. Для числа змінної довжини редактор готує по картинці на кожну кількість цифр
// (так зроблено в ARCH), а браслет вибирає потрібну за значенням (пороги 0, 10, 100…). Тут лише обчислення, без WPF.

using System;
using System.Linq;

namespace BandFace.Faces
{
    public sealed class LeftIconPlan
    {
        /// <summary>true — іконка одна, на одному місці (число фіксованої довжини або вирівняне ліворуч)</summary>
        public bool Static;
        /// <summary>Зсув x числа, щоб група «іконка + число» була по центру (лише align=center і group)</summary>
        public int Shift;
        /// <summary>Static: x лівого краю іконки</summary>
        public int StaticLeft;
        /// <summary>Змінна довжина: положення іконки в заготовці для 1…N цифр (від лівого краю заготовки)</summary>
        public int[] Offsets = new int[0];
        public int TileWidth;
        /// <summary>Змінна довжина: x лівого краю заготовок</summary>
        public int TileLeft;

        public static int Width(int k, int digitW, int space) => k * digitW + (k - 1) * space;

        /// <summary>Пороги значення для 1…N цифр: 0, 10, 100…</summary>
        public static int[] Thresholds(int n) => Enumerable.Range(1, n).Select(k => k == 1 ? 0 : (int)Math.Pow(10, k - 1)).ToArray();

        public static LeftIconPlan Make(string align, bool fixedDigits, int count, int digitW, int space, int iconW, int gap, bool group, int x0)
        {
            align = align ?? "left";
            count = Math.Max(1, count);
            bool center = align == "center", centerGroup = center && group;
            var plan = new LeftIconPlan { Shift = centerGroup ? (iconW + gap) / 2 : 0 };
            if (fixedDigits || align == "left")
            {
                int total = Width(fixedDigits ? count : 1, digitW, space);
                int leftEdge = center ? x0 + plan.Shift - total / 2 : align == "right" ? x0 - total : x0;
                plan.Static = true;
                plan.StaticLeft = leftEdge - gap - iconW;
                return plan;
            }
            int n = Math.Min(count, 9);
            plan.Offsets = Enumerable.Range(1, n).Select(k => center ? (Width(n, digitW, space) - Width(k, digitW, space)) / 2 : Width(n, digitW, space) - Width(k, digitW, space)).ToArray();
            plan.TileWidth = plan.Offsets[0] + iconW;
            plan.TileLeft = center
                ? (centerGroup ? x0 - (iconW + gap + Width(n, digitW, space)) / 2 : x0 - Width(n, digitW, space) / 2 - gap - iconW)
                : x0 - Width(n, digitW, space) - gap - iconW;
            return plan;
        }
    }
}
