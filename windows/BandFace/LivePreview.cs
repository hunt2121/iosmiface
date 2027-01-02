// SPDX-License-Identifier: LicenseRef-BandFace
// Показ на браслеті циферблата, відкритого на головній чи в магазині (поки натиснуто кнопку «Превʼю»), або того, що в перегляді редактора
// (окремий перемикач). Порт BandPreview з iOS. Наш міні-застосунок (Assets/preview.rpk) ставиться сам при першому показі, прибрати його можна в «Застосунках».
// На браслеті завжди лише останній вибраний циферблат: новий вибір перериває передачу попереднього. Усе — у потоці інтерфейсу.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using BandFace.Protocol;

namespace BandFace
{
    /// <summary>Циферблат, відкритий зараз у застосунку</summary>
    sealed class LiveTarget
    {
        public string Id;
        /// <summary>Сам циферблат, однаковий для всіх його стилів, кольорів і мов</summary>
        public string Face;
        public Func<Task<BitmapSource>> Image;
        /// <summary>Тримати готову картинку на диску й на браслеті (у редакторі щоразу інша — ні)</summary>
        public bool Keep;
    }

    interface ILiveHost
    {
        BandLink Link { get; }
        /// <summary>Ключ підключеного браслета; null — немає</summary>
        byte[] Key { get; }
        bool Ready { get; }
        /// <summary>Підключений браслет (адреса)</summary>
        string Device { get; }
        void Log(string text);
        /// <summary>Показати не вдалося: повідомлення людині</summary>
        void Failed(Exception ex);
        Task<List<RpkInfo>> ListAppsAsync(byte[] key, bool background);
        Task<List<RpkInfo>> InstallAppAsync(byte[] key, RpkFile file, bool update, Action<int, int> progress);
        Task<List<RpkInfo>> DeleteAppAsync(byte[] key, string id);
    }

    sealed class LivePreview
    {
        /// <summary>Екран із кнопкою «Превʼю»</summary>
        public enum Screen { Home, Store }

        /// <summary>Один на застосунок (створює головне вікно)</summary>
        public static LivePreview Shared;

        readonly ILiveHost _host;
        /// <summary>Версія нашого застосунку на браслеті; запису немає — невідомо або не стоїть</summary>
        readonly Dictionary<string, long> _versions = new Dictionary<string, long>();
        /// <summary>Циферблат, для якого натиснуто кнопку</summary>
        LiveTarget _look;
        LiveTarget _target;
        /// <summary>Картинку якого циферблата браслет уже показав</summary>
        string _sent;
        bool _running, _resting;
        /// <summary>Щойно встановили або перемкнули інший циферблат: на браслеті має бути видно його, а не превʼю</summary>
        bool _held;
        int _keepGen;
        DateTime _touch = DateTime.UtcNow;
        const int HoldAgainSeconds = 45, KeepMs = 3000, RestSeconds = 60;

        /// <summary>Де кнопку зараз натиснуто; null — ніде</summary>
        public Screen? On { get; private set; }
        /// <summary>Застосунок саме ставиться на браслет</summary>
        public bool Installing { get; private set; }
        /// <summary>Id циферблата, який зараз видно на браслеті</summary>
        public string Shown { get; private set; }
        /// <summary>Показувати й те, що відкрито в перегляді редактора</summary>
        public bool InEditor { get; private set; }
        /// <summary>Циферблат з відкритого вікна перегляду редактора</summary>
        public LiveTarget Editor { get; private set; }
        object _editorOwner;

        /// <summary>Змінився стан кнопки або те, що видно на браслеті</summary>
        public event Action Changed;

        public LivePreview(ILiveHost host)
        {
            _host = host;
            InEditor = Storage.LoadText("previewInEditor") == "1";
            // будь-яка дія в будь-якому вікні застосунку (рух миші не рахуємо: Windows надсилає його й сам)
            EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler((s, e) => Touched()), true);
            EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler((s, e) => Touched()), true);
            EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewKeyDownEvent, new KeyEventHandler((s, e) => Touched()), true);
        }

        // MARK: Кнопка й перемикач редактора

        /// <summary>Перемикач у перегляді редактора: запамʼятовується й від кнопки не залежить</summary>
        public void SetInEditor(bool on)
        {
            InEditor = on;
            Storage.SaveText("previewInEditor", on ? "1" : "0");
            Retarget();
            Changed?.Invoke();
        }

        /// <summary>Чи можна натиснути кнопку для цього циферблата</summary>
        public bool CanToggle(LiveTarget look) => look != null && !Installing && _host.Ready;

        /// <summary>Натиснули кнопку: показати або прибрати</summary>
        public void Toggle(Screen screen, LiveTarget look)
        {
            if (Installing) return;
            if (On == screen) { Off(); return; }
            if (!CanToggle(look)) return;
            On = screen;
            _look = look;
            _held = false;
            Wake();
            Retarget();
            Changed?.Invoke();
        }

        /// <summary>Що зараз відкрито в програмі. Інший стиль, колір чи мова того самого циферблата — показуємо новий вигляд;
        /// інший екран, інший циферблат або його вже встановлено — кнопка вимикається. Можна викликати скільки завгодно разів</summary>
        public void Sync(Screen? screen, LiveTarget look)
        {
            if (On == null) { Retarget(); return; }
            if (On != screen || look == null || look.Face != _look.Face) { Off(); return; }
            _look = look;
            Retarget();
        }

        /// <summary>Вимкнути кнопку й одразу прибрати картинку з браслета</summary>
        public void Off()
        {
            if (On == null) return;
            Release();
            Retarget();
        }

        void Release()
        {
            if (On == null) return;
            On = null;
            _look = null;
            Changed?.Invoke();
        }

        // MARK: Міні-застосунок

        internal static byte[] Package()
        {
            var info = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/preview.rpk"));
            using (var s = info.Stream) using (var ms = new System.IO.MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); }
        }

        static RpkFile _file;
        static RpkFile File => _file ?? (_file = new RpkFile(Package()));
        bool Current => _host.Device != null && _versions.TryGetValue(_host.Device, out var v) && v >= File.VersionCode;

        /// <summary>Застосунку на браслеті немає або він старий — ставимо</summary>
        async Task PrepareAsync(byte[] key)
        {
            var old = (await _host.ListAppsAsync(key, true)).FirstOrDefault(x => x.Id == File.Id);
            if (Current) return;
            Installing = true;
            Changed?.Invoke();
            try
            {
                // стара версія: спершу прибираємо — так не важливо, чи прийме браслет оновлення поверх неї
                if (old != null) await _host.DeleteAppAsync(key, old.Id);
                await _host.InstallAppAsync(key, File, false, null);
                _host.Link.ForgetPreviewApp();
                ThumbCache.Apps.Put(File.Id, ThumbCache.Load(File.Icon));
            }
            finally
            {
                Installing = false;
                if (_host.Device == null && On != null) { Release(); _target = Wanted; }   // звʼязок зник, поки застосунок ставився
                Changed?.Invoke();
            }
        }

        /// <summary>Прочитано список застосунків браслета (тут чи в «Застосунках»): чи стоїть наш і якої він версії</summary>
        public void ListRead(string device, List<RpkInfo> list)
        {
            var app = list.FirstOrDefault(x => x.Id == BandLink.PreviewAppId);
            if (app == null) _versions.Remove(device); else _versions[device] = app.VersionCode ?? File.VersionCode;
        }

        // MARK: Показ

        public void SetEditor(object owner, LiveTarget target)
        {
            if (target == null && _editorOwner != owner) return;   // уже відкрито інше вікно перегляду
            _editorOwner = target == null ? null : owner;
            Editor = target;
            Retarget();
        }

        LiveTarget Wanted => On != null ? _look : InEditor ? Editor : null;

        void Retarget()
        {
            var t = Wanted;
            if (t?.Id == _target?.Id) { if (t != null) Start(); return; }
            bool replacing = _target != null && _running;
            _target = t;
            _held = false;
            if (t == null) { _ = CloseAsync(); return; }
            Wake();
            if (Shown != t.Id) SetShown(null);
            if (replacing) _host.Link.CancelPreview();
            Start();
        }

        /// <summary>Перед встановленням чи перемиканням циферблата</summary>
        public Task PauseAsync()
        {
            _held = true;
            Release();
            _target = Wanted;
            return CloseAsync();
        }

        /// <summary>Встановити чи перемкнути не вдалося: превʼю можна показувати далі</summary>
        public void Resume() { _held = false; Start(); }

        public void Connected()
        {
            if (_host.Device == null) return;
            Wake();
            Start();
        }

        public void Disconnected()
        {
            _sent = null;
            _keepGen++;
            SetShown(null);
            // поки ставиться застосунок, звʼязок може на мить зникнути: кнопка лишається натиснутою
            if (On != null && !Installing) { Release(); _target = Wanted; }
        }

        /// <summary>Вікно закривають: прибрати картинку з браслета й більше нічого не показувати</summary>
        public Task EndAsync()
        {
            _held = true;
            Disconnected();
            var key = _host.Key;
            return _host.Link == null ? Task.CompletedTask : key != null && _host.Link.PreviewLeft ? _host.Link.ClosePreviewAsync(key) : _host.Link.HidePreviewNowAsync();
        }

        void Wake() { _touch = DateTime.UtcNow; _resting = false; }

        /// <summary>Дія в застосунку: превʼю світиться ще хвилину, а погашене в редакторі вмикається знову</summary>
        async void Touched()
        {
            _touch = DateTime.UtcNow;
            if (!_resting) return;
            _resting = false;
            await Task.Delay(500);   // дія могла закрити циферблат: тоді вмикати вже нічого
            Start();
        }

        void SetShown(string id) { if (Shown == id) return; Shown = id; Changed?.Invoke(); }

        async Task CloseAsync()
        {
            _keepGen++;
            _sent = null;
            SetShown(null);
            var key = _host.Key;
            if (key != null && _host.Link != null) await _host.Link.ClosePreviewAsync(key);
        }

        async void Start()
        {
            if (_running) return;
            _running = true;
            try { await RunAsync(); }
            catch (Exception ex) { _host.Log("preview: " + ex.Message); }
            finally { _running = false; }
        }

        async Task RunAsync()
        {
            int installs = 0;
            while (true)
            {
                var t = _target; var key = _host.Key;
                if (t == null || t.Id == _sent) return;
                if (_held || _resting || !_host.Ready || key == null) return;
                try
                {
                    if (!Current)
                    {
                        if (++installs > 2) throw new PreviewException(PreviewFailure.NotInstalled);
                        await PrepareAsync(key);
                        continue;
                    }
                    if (!await PictureAsync(t, key)) { if (_target?.Id == t.Id) Off(); return; }
                }
                catch (PreviewException e) when (e.Failure == PreviewFailure.Superseded)
                {
                    if (_target?.Id == t.Id) await Task.Delay(200);   // перервала дія користувача: вона йде першою; вибрали інший циферблат — не чекаємо
                }
                catch (PreviewException e) when (e.Failure == PreviewFailure.NotInstalled && installs < 2)
                {
                    if (_host.Device != null) _versions.Remove(_host.Device);   // видалили на самому браслеті: ставимо знову
                }
                catch (Exception ex)
                {
                    _host.Log("preview: " + ex.Message);
                    if (_target?.Id != t.Id) continue;   // уже вибрали інший вигляд, показуємо його
                    if (On == null) return;
                    Off();
                    _host.Failed(ex);
                    return;
                }
            }
        }

        /// <summary>false — показувати нічого</summary>
        async Task<bool> PictureAsync(LiveTarget t, byte[] key)
        {
            var data = t.Keep ? PreviewFiles.Stored(t.Id) : null;
            if (data == null)
            {
                var image = await t.Image();
                if (_target?.Id != t.Id) return true;
                if (image == null) return false;
                data = await PreviewFiles.MakeAsync(t.Id, image, t.Keep);
                if (_target?.Id != t.Id) return true;
            }
            await _host.Link.ShowPreviewAsync(data, t.Keep ? PreviewFiles.Name(data) : null, key);
            if (_target?.Id != t.Id || _held) return true;
            _sent = t.Id;
            SetShown(t.Id);
            KeepAlive(++_keepGen);
            return true;
        }

        /// <summary>Застосунок на браслеті закривається після 11 с тиші: поки циферблат відкрито тут, нагадуємо про себе.
        /// За хвилину без дій гасимо, щоб не витрачати заряд браслета: кнопка вимикається, а в редакторі превʼю повернеться після дії.
        /// Band 11: канал закрито, застосунок світить картинку сам. Продовжуємо показ лише тоді, коли в програмі були дії</summary>
        async void KeepAlive(int gen)
        {
            var held = DateTime.UtcNow;
            while (true)
            {
                await Task.Delay(KeepMs);
                var key = _host.Key;
                if (gen != _keepGen || key == null) return;
                if ((DateTime.UtcNow - _touch).TotalSeconds >= RestSeconds)
                {
                    _resting = true;
                    if (On != null) Off(); else await CloseAsync();
                    return;
                }
                if (_host.Link.PreviewWithoutLink && ((DateTime.UtcNow - held).TotalSeconds < HoldAgainSeconds || _touch <= held)) continue;
                held = DateTime.UtcNow;
                if (await _host.Link.KeepPreviewAsync(key)) continue;
                if (gen == _keepGen) { _sent = null; SetShown(null); Release(); _target = Wanted; }   // застосунок на браслеті закрили або звʼязок зник
                return;
            }
        }
    }

    /// <summary>Кнопка «Превʼю»: з написом (Головна) або лише значок (сторінка циферблата)</summary>
    sealed class LiveButton : Button
    {
        readonly FrameworkElement _icon;
        readonly Path _spinner;
        readonly RotateTransform _angle = new RotateTransform();
        bool _spinning;

        public LiveButton(bool word)
        {
            Height = 36;
            VerticalAlignment = VerticalAlignment.Center;
            var text = S.Get("livePreview");
            System.Windows.Automation.AutomationProperties.SetName(this, text);
            var color = new Binding("Foreground") { Source = this };
            _icon = Icon(color);
            _spinner = new Path
            {
                Width = 20, Height = 20, Margin = new Thickness(-4, 0, -4, 0), Data = Geometry.Parse("M 10,1.5 A 8.5,8.5 0 1 1 1.5,10"), StrokeThickness = 2.4, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _angle, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center,
            };
            _spinner.SetBinding(Shape.StrokeProperty, color);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(_icon); row.Children.Add(_spinner);
            if (word)
            {
                var label = new TextBlock { Text = text, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                label.SetBinding(TextBlock.ForegroundProperty, color);
                row.Children.Add(label);
            }
            Content = row;
            Set(false, false, false);
            Padding = word ? new Thickness(11, 0, 13, 0) : new Thickness(0);
            if (!word) Width = 40;
        }

        /// <summary>Значок «Превʼю»: браслет із картинкою</summary>
        public static FrameworkElement Icon(Binding color)
        {
            var c = new Canvas { Width = 13.5, Height = 27 };
            foreach (var key in new[] { "PreviewBandGeometry", "PreviewPictureGeometry" })
            {
                var p = new Path { Data = (Geometry)Application.Current.FindResource(key) };
                if (color != null) p.SetBinding(Shape.FillProperty, color); else p.SetResourceReference(Shape.FillProperty, "Text");
                Canvas.SetLeft(p, -8.25); Canvas.SetTop(p, -1.5);
                c.Children.Add(p);
            }
            return new Viewbox { Width = 11, Height = 22, Child = c, VerticalAlignment = VerticalAlignment.Center };
        }

        public void Set(bool on, bool enabled, bool installing)
        {
            SetResourceReference(StyleProperty, on ? "PrimaryBtn" : "Btn");
            IsEnabled = on || enabled;
            bool spin = on && installing;
            _icon.Visibility = spin ? Visibility.Collapsed : Visibility.Visible;
            _spinner.Visibility = spin ? Visibility.Visible : Visibility.Collapsed;
            if (spin == _spinning) return;
            _spinning = spin;
            _angle.BeginAnimation(RotateTransform.AngleProperty, spin ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever } : null);
        }
    }
}
