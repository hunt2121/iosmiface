// SPDX-License-Identifier: LicenseRef-BandFace
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace BandFace
{
    /// <summary>Арабська: вікна йдуть справа наліво, розташування перевертає сама WPF (FlowDirection). Тут — винятки:
    /// намальовані значки, полотно циферблата, кнопки справжніх напрямків, числа. В інших мовах нічого з цього не діє.</summary>
    static class Rtl
    {
        /// <summary>Мова інтерфейсу читається справа наліво</summary>
        public static bool On => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";

        /// <summary>Полотно, у якому розрахунок місця вже йде за напрямком вікна (стрілка віконця встановлення)</summary>
        public const string Mirrored = "mirrored";

        /// <summary>Не перевертати: справжній бік екрана браслета (полотно, «ліворуч / праворуч»)</summary>
        public static T Fixed<T>(T element) where T : FrameworkElement
        {
            if (On) element.FlowDirection = FlowDirection.LeftToRight;
            return element;
        }

        /// <summary>Поле з числом, кодом чи ключем: символи зліва направо («-5», «#C8F04A»), а стоїть там само, де в дзеркальному рядку</summary>
        public static TextBox Digits(TextBox box)
        {
            if (!On) return box;
            box.FlowDirection = FlowDirection.LeftToRight;
            if (box.HorizontalContentAlignment == HorizontalAlignment.Right) box.HorizontalContentAlignment = HorizontalAlignment.Left;
            else if (box.HorizontalContentAlignment != HorizontalAlignment.Center) box.TextAlignment = TextAlignment.Right;
            return box;
        }

        /// <summary>Стрілка «назад» і «далі» в тексті кнопки</summary>
        public static string Back => On ? "→" : "←";
        public static string Forward => On ? "←" : "→";

        /// <summary>Викликати один раз під час запуску, коли мову вже вибрано</summary>
        public static void Start()
        {
            // меню й підказки — окремі вікна, від головного напрямок не успадковують (стилі в App.xaml)
            Application.Current.Resources["UiFlow"] = On ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            if (!On) return;
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) =>
            {
                if (s is Window w && e.OriginalSource == w) w.FlowDirection = FlowDirection.RightToLeft;
            }));
            EventManager.RegisterClassHandler(typeof(TextBlock), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler(Text));
            EventManager.RegisterClassHandler(typeof(Canvas), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler(Drawing));
            EventManager.RegisterClassHandler(typeof(Path), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler(Drawing));
        }

        /// <summary>Намальовані значки мають той самий вигляд, що й в інших мовах</summary>
        static void Drawing(object sender, SizeChangedEventArgs e)
        {
            var f = (FrameworkElement)sender;
            if (f.FlowDirection == FlowDirection.RightToLeft && !Equals(f.Tag, Mirrored)) f.FlowDirection = FlowDirection.LeftToRight;
        }

        /// <summary>Напис арабською — справа наліво, без арабських літер («186 KB · v1.0») — зліва направо. Вирівнювання
        /// (воно рахується від напрямку напису) міняється так, щоб напис стояв на тому ж місці</summary>
        static void Text(object sender, SizeChangedEventArgs e)
        {
            var t = (TextBlock)sender;
            // стрілки «далі», «назад», «скасувати», «повторити» дивляться в інший бік; у неперевернутих кнопках — як були
            if (t.FlowDirection == FlowDirection.RightToLeft && t.Text.Length == 1)
            {
                switch (t.Text[0])
                {
                    case '\uE76C': t.Text = "\uE76B"; break;
                    case '\uE72B': t.Text = "\uE72A"; break;
                    case '\uE7A7': t.Text = "\uE7A6"; break;
                    case '\uE7A6': t.Text = "\uE7A7"; break;
                }
            }
            if (t.Name == "LogText") return;   // журнал — зліва направо в усіх мовах
            bool arabic = false;
            foreach (var c in t.Text) if (c >= '\u0620' && c <= '\u064a') { arabic = true; break; }
            var dir = arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            if (t.FlowDirection == dir) return;
            t.FlowDirection = dir;
            if (t.TextAlignment == TextAlignment.Left) t.TextAlignment = TextAlignment.Right;
            else if (t.TextAlignment == TextAlignment.Right) t.TextAlignment = TextAlignment.Left;
        }
    }
}
