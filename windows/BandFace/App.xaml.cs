using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using BandFace.Faces;

namespace BandFace
{
    public partial class App : Application
    {
        static void Crash(Exception e)
        {
            try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "bandface-crash.txt"), e?.ToString() ?? "?"); } catch (Exception) { }
        }

        static App()
        {
            // підказки всюди — через пів секунди; без «швидкого показу» наступної, коли мишу переводять з однієї на іншу
            // (інакше нова підказка з'являється миттєво й не там, де зупинилась миша)
            System.Windows.Controls.ToolTipService.InitialShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(500));
            System.Windows.Controls.ToolTipService.BetweenShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(0));
        }

        /// <summary>Арабські написи читаються справа наліво, а розташування вікна лишається як в інших мовах:
        /// напрямок має лише сам напис, вирівнювання (воно рахується від напрямку) міняється так, щоб напис стояв на тому ж місці</summary>
        static void ArabicText(object sender, SizeChangedEventArgs e)
        {
            var t = (TextBlock)sender;
            bool arabic = false;
            foreach (var c in t.Text) if (c >= '\u0620' && c <= '\u064a') { arabic = true; break; }
            // стрілки з боків напису показують напрямок на екрані («← від центру →») — такі написи не перевертати
            if (arabic && (t.Text.EndsWith("→") || t.Text.StartsWith("←"))) arabic = false;
            var dir = arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            if (t.FlowDirection == dir) return;
            t.FlowDirection = dir;
            if (t.TextAlignment == TextAlignment.Left) t.TextAlignment = TextAlignment.Right;
            else if (t.TextAlignment == TextAlignment.Right) t.TextAlignment = TextAlignment.Left;
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            DispatcherUnhandledException += (s, a) =>
            {
                Crash(a.Exception);
                a.Handled = true;
                // помилка в редакторі не має закривати весь застосунок
                MessageBox.Show(a.Exception.Message, "BandFace", MessageBoxButton.OK, MessageBoxImage.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, a) => Crash(a.ExceptionObject as Exception);
            // мова, вибрана в Налаштуваннях (порожньо — мова Windows); до першого звернення до текстів
            var lang = Storage.LoadText("lang");
            if (LangPack.Known(lang))
            {
                var c = new CultureInfo(lang);
                CultureInfo.DefaultThreadCurrentUICulture = c;
                Thread.CurrentThread.CurrentUICulture = c;
            }
            // китайські ієрогліфи й кандзі: Windows бере шрифт за мовою елемента
            if (LangPack.Active)
                FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
                    new FrameworkPropertyMetadata(System.Windows.Markup.XmlLanguage.GetLanguage(CultureInfo.CurrentUICulture.IetfLanguageTag)));
            if (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar")
                EventManager.RegisterClassHandler(typeof(TextBlock), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler(ArabicText));
            Theme.Mode = Storage.LoadText("theme", "system");
            Theme.Apply(null); // ресурси кольорів мають існувати до створення вікна
            Theme.HookAllWindows();
            // плавна прокрутка коліщатком — в усіх вікнах, діалоги теж (раніше лише в головному)
            SmoothScroll.AttachAll();
            // JPEG, BMP, GIF тощо в проєктах редактора — засобами Windows
            ImageDecoder.Fallback = BandFace.Creator.Imaging.Decode;
            base.OnStartup(e);
        }
    }
}
