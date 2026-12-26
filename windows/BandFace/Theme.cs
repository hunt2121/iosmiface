using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace BandFace
{
    /// <summary>Світла/темна тема: за Windows або вибрана в Налаштуваннях (system / light / dark).</summary>
    static class Theme
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        /// <summary>"system", "light" або "dark".</summary>
        public static string Mode = "system";

        public static bool SystemIsDark()
        {
            if (Mode == "dark") return true;
            if (Mode == "light") return false;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return k != null && Convert.ToInt32(k.GetValue("AppsUseLightTheme", 1)) == 0;
            }
            catch (Exception) { return false; }
        }

        static SolidColorBrush B(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

        public static void Apply(Window window)
        {
            bool dark = SystemIsDark();
            var r = Application.Current.Resources;
            r["Bg"] = B(dark ? "#202020" : "#F3F3F3");
            r["Card"] = B(dark ? "#2B2B2B" : "#FFFFFF");
            r["CardBorder"] = B(dark ? "#3A3A3A" : "#E3E3E3");
            r["Text"] = B(dark ? "#F2F2F2" : "#1B1B1B");
            r["Sub"] = B(dark ? "#A8A8A8" : "#5D5D5D");
            r["Accent"] = B(dark ? "#7AA2F0" : "#2D5DA8");
            r["AccentText"] = B(dark ? "#F2F2F2" : "#FFFFFF"); // світлий текст на синьому і в темній темі
            r["BtnBg"] = B(dark ? "#383838" : "#FDFDFD");
            r["BtnHover"] = B(dark ? "#444444" : "#F0F0F0");
            r["BtnBorder"] = B(dark ? "#4A4A4A" : "#D1D1D1");
            r["Track"] = B(dark ? "#444444" : "#E1E1E1");
            r["NavSel"] = B(dark ? "#333333" : "#E6E6E6");
            r["Ok"] = B(dark ? "#6CCB6C" : "#107C10");
            r["Err"] = B(dark ? "#FF8A80" : "#B3261E");
            r["Field"] = B(dark ? "#323232" : "#FFFFFF");
            // редактор
            r["Workspace"] = B(dark ? "#1A1A1A" : "#E9E9EB");
            r["Select"] = B(dark ? "#4C8DFF" : "#2563EB");
            r["Guide"] = B("#FF2D78");
            // тонкі смуги прокрутки як у Windows 11
            r["ScrollThumb"] = B(dark ? "#8C8C8C" : "#8A8A8A");
            // підказка «Незабаром» і бічна панель-шторка
            r["ChipBg"] = B(dark ? "#3A3A3A" : "#EAEAEA");
            IsDark = dark;
            if (window != null) TitleBar(window, dark);
            foreach (Window w in Application.Current.Windows) if (w != window) TitleBar(w, dark);
        }

        /// <summary>Темна чи світла тема зараз (для заголовків нових вікон)</summary>
        public static bool IsDark;

        /// <summary>Будь-яке вікно застосунку (діалоги теж) — з заголовком у кольорах теми, щойно зʼявилося</summary>
        public static void HookAllWindows()
        {
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) =>
            {
                if (s is Window w && e.OriginalSource == w) TitleBar(w, IsDark);
            }));
        }

        static void TitleBar(Window window, bool dark)
        {
            var h = new WindowInteropHelper(window).Handle;
            if (h == IntPtr.Zero) return;
            int v = dark ? 1 : 0;
            DwmSetWindowAttribute(h, 20, ref v, 4);
            var icon = WindowIcon();
            if (window.Icon != icon) window.Icon = icon;
        }

        static BitmapFrame iconDark, iconLight;

        /// <summary>Значок вікна й панелі завдань: світлий чи темний за темою самої Windows (не за вибором у застосунку).
        /// Файл програми та ярлики завжди з темним: їхній значок Windows за темою не міняє.</summary>
        static BitmapFrame WindowIcon()
        {
            bool light = false;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    light = k != null && Convert.ToInt32(k.GetValue("SystemUsesLightTheme", 0)) == 1;
            }
            catch (Exception) { }
            return light ? (iconLight ??= LoadIcon("app-light.ico")) : (iconDark ??= LoadIcon("app.ico"));
        }

        static BitmapFrame LoadIcon(string name) => BitmapFrame.Create(new Uri("pack://application:,,,/Assets/" + name), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    }
}
