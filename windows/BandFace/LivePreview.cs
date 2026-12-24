// SPDX-License-Identifier: MIT
// Показ на браслеті циферблата, відкритого на головній, у магазині чи в перегляді редактора (порт BandPreview з iOS).
// Увімкнули в меню браслета — на браслет ставиться наш міні-застосунок (Assets/preview.rpk), вимкнули — видаляється.
// На браслеті завжди лише останній вибраний циферблат: новий вибір перериває передачу попереднього. Усе — у потоці інтерфейсу.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using BandFace.Protocol;

namespace BandFace
{
    /// <summary>Циферблат, відкритий зараз у застосунку</summary>
    sealed class LiveTarget
    {
        public string Id;
        public Func<Task<BitmapSource>> Image;
        /// <summary>Кадри анімації цього ж вигляду; null — циферблат без анімації</summary>
        public Func<Task<List<GifFrame>>> Animation;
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
        Task<List<RpkInfo>> ListAppsAsync(byte[] key, bool background);
        Task<List<RpkInfo>> InstallAppAsync(byte[] key, RpkFile file, bool update, Action<int, int> progress);
        Task<List<RpkInfo>> DeleteAppAsync(byte[] key, string id);
    }

    sealed class LivePreview
    {
        public enum WorkKind { None, Installing, Removing }

        /// <summary>Один на застосунок (створює головне вікно)</summary>
        public static LivePreview Shared;

        readonly ILiveHost _host;
        /// <summary>Браслети, на яких показ увімкнено, і ті, з яких застосунок треба прибрати при наступному підключенні</summary>
        readonly HashSet<string> _devices, _leftovers;
        string _device;
        LiveTarget _target;
        /// <summary>Картинку якого циферблата браслет уже показав і з анімацією якого все вирішено (показано або не вийшло)</summary>
        string _sent, _moved;
        bool _running, _resting;
        /// <summary>Щойно встановили або перемкнули інший циферблат: на браслеті має бути видно його, а не превʼю</summary>
        bool _held;
        int _hideGen, _keepGen;
        DateTime _touch = DateTime.UtcNow;
        const int HideDelayMs = 1500, KeepMs = 3000, RestSeconds = 60;

        public bool Enabled => _device != null && _devices.Contains(_device);
        public WorkKind Working { get; private set; }
        /// <summary>Id циферблата, який зараз видно на браслеті</summary>
        public string Shown { get; private set; }
        /// <summary>Показувати й те, що відкрито в перегляді редактора</summary>
        public bool InEditor { get; private set; }
        /// <summary>Циферблат з відкритого вікна перегляду редактора</summary>
        public LiveTarget Editor { get; private set; }
        object _editorOwner;

        /// <summary>Змінився стан (увімкнено, що видно, що робиться)</summary>
        public event Action Changed;
        /// <summary>Треба наново визначити, що показувати</summary>
        public event Action SourceChanged;

        public LivePreview(ILiveHost host)
        {
            _host = host;
            _devices = Set("previewDevices");
            _leftovers = Set("previewLeftovers");
            _device = Storage.LoadText("previewDevice");
            if (_device.Length == 0) _device = null;
            InEditor = Storage.LoadText("previewInEditor") != "0";
            // будь-яка дія в будь-якому вікні застосунку (рух миші не рахуємо: Windows надсилає його й сам)
            EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler((s, e) => Touched()), true);
            EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler((s, e) => Touched()), true);
            EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewKeyDownEvent, new KeyEventHandler((s, e) => Touched()), true);
        }

        static HashSet<string> Set(string name) => new HashSet<string>(Storage.LoadText(name).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
        static void Save(string name, HashSet<string> set) => Storage.SaveText(name, string.Join(",", set.OrderBy(x => x)));

        // MARK: Увімкнення

        public void SetInEditor(bool on)
        {
            InEditor = on;
            Storage.SaveText("previewInEditor", on ? "" : "0");
            Changed?.Invoke();
            SourceChanged?.Invoke();
        }

        /// <summary>Перемикач у меню браслета. Не вдалося — виняток, і все лишається як було.</summary>
        public async Task SetEnabledAsync(bool on)
        {
            if (Working != WorkKind.None || on == Enabled) return;
            if (!on && !_host.Ready)
            {
                // браслета поруч немає: застосунок приберемо, коли підключиться
                _leftovers.Add(_device); Save("previewLeftovers", _leftovers);
                Turn(false, _device);
                return;
            }
            var key = _host.Key; var id = _host.Device;
            if (!_host.Ready || key == null || id == null) throw new BandException(ErrorKind.NotConnected);
            Working = on ? WorkKind.Installing : WorkKind.Removing;
            Changed?.Invoke();
            try
            {
                if (on) await InstallAsync(key); else await RemoveAsync(key);
                _device = id;
                if (_leftovers.Remove(id)) Save("previewLeftovers", _leftovers);
            }
            finally { Working = WorkKind.None; Changed?.Invoke(); }
            Turn(on, id);
        }

        void Turn(bool on, string id)
        {
            if (on) _devices.Add(id); else _devices.Remove(id);
            Save("previewDevices", _devices);
            Storage.SaveText("previewDevice", _device);
            InEditor = on;
            Storage.SaveText("previewInEditor", on ? "" : "0");
            if (!Enabled) { _target = null; _ = CloseAsync(); }
            Changed?.Invoke();
            SourceChanged?.Invoke();
        }

        internal static byte[] Package()
        {
            var info = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/preview.rpk"));
            using (var s = info.Stream) using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); }
        }

        async Task InstallAsync(byte[] key)
        {
            var file = new RpkFile(Package());
            var old = (await _host.ListAppsAsync(key, false)).FirstOrDefault(x => x.Id == file.Id);
            if (old != null)
            {
                if (old.VersionCode.HasValue && old.VersionCode.Value >= file.VersionCode) return;
                // стара версія: спершу прибираємо — так не важливо, чи прийме браслет оновлення поверх неї
                await _host.DeleteAppAsync(key, old.Id);
            }
            await _host.InstallAppAsync(key, file, false, null);
            _host.Link.ForgetPreviewApp();
            ThumbCache.Apps.Put(file.Id, ThumbCache.Load(file.Icon));
        }

        /// <summary>На браслеті старіша версія нашого застосунку: ставимо нову</summary>
        async Task UpdateAsync()
        {
            var key = _host.Key;
            if (key == null || !_host.Ready) return;
            Working = WorkKind.Installing;
            Changed?.Invoke();
            try { await CloseAsync(); await InstallAsync(key); }
            catch (Exception ex) { _host.Log("preview: " + ex.Message); }
            finally { Working = WorkKind.None; Changed?.Invoke(); }
            Start();
        }

        async Task RemoveAsync(byte[] key)
        {
            await CloseAsync();
            await _host.DeleteAppAsync(key, BandLink.PreviewAppId);
            _host.Link.ForgetPreviewApp();
        }

        /// <summary>Прочитано список застосунків браслета: перемикач має відповідати тому, що там насправді</summary>
        public async void ListRead(string device, List<RpkInfo> list)
        {
            if (Working != WorkKind.None || device == null) return;
            var app = list.FirstOrDefault(x => x.Id == BandLink.PreviewAppId);
            bool present = app != null;
            if (_devices.Contains(device) && !present) Turn(false, device);   // видалили в «Застосунках» чи на браслеті
            if (_devices.Contains(device) && present && app.VersionCode < new RpkFile(Package()).VersionCode) await UpdateAsync();
            if (!_leftovers.Contains(device)) return;
            var key = _host.Key;
            if (present)
            {
                if (key == null || !_host.Ready) return;
                Working = WorkKind.Removing;
                Changed?.Invoke();
                try { await RemoveAsync(key); }
                catch (Exception ex) { _host.Log("preview: " + ex.Message); return; }
                finally { Working = WorkKind.None; Changed?.Invoke(); }
            }
            _leftovers.Remove(device); Save("previewLeftovers", _leftovers);
        }

        // MARK: Показ

        public void SetEditor(object owner, LiveTarget target)
        {
            if (target == null && _editorOwner != owner) return;   // уже відкрито інше вікно перегляду
            _editorOwner = target == null ? null : owner;
            Editor = target;
            SourceChanged?.Invoke();
        }

        /// <summary>Що зараз відкрито (null — нічого). Можна викликати скільки завгодно разів</summary>
        public void Want(LiveTarget t)
        {
            if (!Enabled) t = null;
            if (t?.Id == _target?.Id) { if (t != null) Start(); return; }
            bool replacing = _target != null && _running;
            _target = t;
            _changed.TrySetResult(true);
            _changed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _held = false;
            _hideGen++;
            if (t == null) { _ = HideSoonAsync(_hideGen); return; }
            Wake();
            if (Shown != t.Id) SetShown(null);
            if (replacing) _host.Link.CancelPreview();
            Start();
        }

        /// <summary>Вибрали інший циферблат: чекання анімації попереднього уривається</summary>
        TaskCompletionSource<bool> _changed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        /// <summary>Анімації, які готуються зараз: повернулися до циферблата — друга така сама робота не потрібна</summary>
        readonly Dictionary<string, Task<byte[]>> _building = new Dictionary<string, Task<byte[]>>();

        async Task<byte[]> BuildAsync(LiveTarget t)
        {
            try
            {
                var frames = await t.Animation();
                var gif = frames == null ? null : await Task.Run(() => BandGif.Encode(frames));
                if (gif != null && t.Keep) PreviewFiles.Save(t.Id, gif);
                return gif;
            }
            finally { _building.Remove(t.Id); }
        }

        /// <summary>Наступний циферблат зазвичай відкривають одразу, тож застосунок на браслеті ще мить чекає</summary>
        async Task HideSoonAsync(int gen)
        {
            await Task.Delay(HideDelayMs);
            if (gen == _hideGen && _target == null) await CloseAsync();
        }

        /// <summary>Перед встановленням чи перемиканням циферблата</summary>
        public Task PauseAsync() { _held = true; return CloseAsync(); }

        /// <summary>Встановити чи перемкнути не вдалося: превʼю можна показувати далі</summary>
        public void Resume() { _held = false; Start(); }

        public void Connected()
        {
            var id = _host.Device;
            if (id == null) return;
            _device = id;
            Storage.SaveText("previewDevice", id);
            Wake();
            Changed?.Invoke();
            SourceChanged?.Invoke();
            Start();
        }

        public void Disconnected()
        {
            _sent = _moved = null;
            _keepGen++;
            SetShown(null);
        }

        /// <summary>Вікно закривають: прибрати картинку з браслета й більше нічого не показувати</summary>
        public Task EndAsync()
        {
            _held = true;
            Disconnected();
            return _host.Link == null ? Task.CompletedTask : _host.Link.HidePreviewNowAsync();
        }

        void Wake() { _touch = DateTime.UtcNow; _resting = false; }

        /// <summary>Дія в застосунку: превʼю світиться ще хвилину, а погашене вмикається знову</summary>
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
            _sent = _moved = null;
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

        /// <summary>Спершу картинка, а якщо циферблат анімований — далі його анімація</summary>
        async Task RunAsync()
        {
            while (true)
            {
                var t = _target; var key = _host.Key;
                if (t == null || t.Id == _sent && (t.Animation == null || t.Id == _moved)) return;
                if (_held || _resting || !Enabled || Working != WorkKind.None || !_host.Ready || key == null) return;
                bool moving = t.Id == _sent;
                try
                {
                    if (moving) await AnimateAsync(t, key);
                    else if (!await PictureAsync(t, key)) return;
                }
                catch (PreviewException e) when (e.Failure == PreviewFailure.Superseded)
                {
                    if (_target?.Id == t.Id) await Task.Delay(200);   // перервала дія користувача: вона йде першою; вибрали інший циферблат — не чекаємо
                }
                catch (PreviewException e) when (e.Failure == PreviewFailure.NotInstalled)
                {
                    if (Working == WorkKind.None && _device != null) Turn(false, _device);
                    return;
                }
                catch (Exception ex)
                {
                    _host.Log("preview: " + ex.Message);
                    if (_target?.Id != t.Id) continue;   // уже вибрали інший — показуємо його
                    if (!moving) return;                 // не вийшло — чекаємо наступного циферблата
                    await NoAnimationAsync(t);           // лишаємо картинку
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
                data = PreviewFiles.Make(t.Id, image, t.Keep);
            }
            var gif = t.Animation != null && t.Keep ? PreviewFiles.Stored(t.Id, ".gif") : null;
            bool moved = await _host.Link.ShowPreviewAsync(data, t.Keep ? PreviewFiles.Name(data) : null, key,
                gif == null ? null : PreviewFiles.Name(gif) + ".gif", t.Animation != null);
            if (_target?.Id != t.Id || _held) return true;
            _sent = t.Id;
            if (moved) _moved = t.Id;
            SetShown(t.Id);
            KeepAlive(++_keepGen);
            return true;
        }

        async Task AnimateAsync(LiveTarget t, byte[] key)
        {
            var gif = t.Keep ? PreviewFiles.Stored(t.Id, ".gif") : null;
            if (gif == null)
            {
                // не затримуємо наступний циферблат: вибрали інший — анімація доготується без нас
                var changed = _changed.Task;
                if (!_building.TryGetValue(t.Id, out var build))
                {
                    build = BuildAsync(t);
                    if (!build.IsCompleted) _building[t.Id] = build;
                }
                if (await Task.WhenAny(build, changed) != build)
                {
                    _ = build.ContinueWith(b => _host.Log("preview: " + b.Exception?.InnerException?.Message), System.Threading.CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.FromCurrentSynchronizationContext());
                    return;
                }
                gif = await build;
                if (_target?.Id != t.Id || _held) return;
                if (gif == null) { await NoAnimationAsync(t); return; }
            }
            else
            {
                // гортають швидко — анімацію не починаємо
                await Task.WhenAny(Task.Delay(500), _changed.Task);
                if (_target?.Id != t.Id || _held) return;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await _host.Link.ShowAnimationAsync(gif, t.Keep ? PreviewFiles.Name(gif) + ".gif" : null, key);
            _host.Log("preview: GIF " + gif.Length / 1024 + " KB, " + (clock.ElapsedMilliseconds / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s");
            if (_target?.Id != t.Id || _held) return;
            _moved = t.Id;
            KeepAlive(++_keepGen);
        }

        async Task NoAnimationAsync(LiveTarget t)
        {
            if (_target?.Id != t.Id) return;
            _moved = t.Id;
            await _host.Link.SkipAnimationAsync();
        }

        /// <summary>Застосунок на браслеті закривається після 11 с тиші: поки циферблат відкрито тут, нагадуємо про себе.
        /// За хвилину без дій гасимо, щоб не витрачати заряд браслета</summary>
        async void KeepAlive(int gen)
        {
            while (true)
            {
                await Task.Delay(KeepMs);
                var key = _host.Key;
                if (gen != _keepGen || key == null) return;
                if ((DateTime.UtcNow - _touch).TotalSeconds >= RestSeconds) { _resting = true; await CloseAsync(); return; }
                if (await _host.Link.KeepPreviewAsync(key)) continue;
                if (gen == _keepGen) { _sent = _moved = null; SetShown(null); }
                return;
            }
        }
    }
}
