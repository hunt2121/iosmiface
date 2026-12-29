// SPDX-License-Identifier: LicenseRef-BandFace
// Картки списку циферблатів поза потоком інтерфейсу: мініатюра з фонового потоку піксель у піксель збігається з намальованою
// «у потоці інтерфейсу», вага картки — з вагою звичайного збирання, стрес-перевірки черги (скасування, зміна проєкту, помилки),
// один потік, порядок «що на екрані — першим». Потік інтерфейсу тут — окремий STA-потік зі своїм SynchronizationContext.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BandFace.Creator;
using BandFace.Faces;
using Xunit;
using Xunit.Abstractions;

/// <summary>Імітація потоку інтерфейсу: STA-потік, що виконує чергу дій; продовження await повертаються в нього</summary>
sealed class UiThread : IDisposable
{
    readonly BlockingCollection<Action> queue = new BlockingCollection<Action>();
    public readonly Thread Thread;
    public readonly SynchronizationContext Context;
    /// <summary>Найдовша дія в цьому потоці, мс (довгий «кадр»)</summary>
    public double LongestMs;

    sealed class Ctx : SynchronizationContext
    {
        readonly UiThread ui;
        public Ctx(UiThread ui) { this.ui = ui; }
        public override void Post(SendOrPostCallback cb, object state) => ui.queue.Add(() => cb(state));
        public override void Send(SendOrPostCallback cb, object state) => ui.Invoke(() => cb(state));
    }

    public UiThread()
    {
        Context = new Ctx(this);
        Thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(Context);
            foreach (var a in queue.GetConsumingEnumerable())
            {
                var sw = Stopwatch.StartNew();
                a();
                var ms = sw.Elapsed.TotalMilliseconds;
                if (ms > LongestMs) LongestMs = ms;
            }
        }) { IsBackground = true, Name = "test UI" };
        try { Thread.SetApartmentState(ApartmentState.STA); } catch (PlatformNotSupportedException) { }
        Thread.Start();
    }

    public void Invoke(Action a)
    {
        if (Thread.CurrentThread == Thread) { a(); return; }
        Exception err = null;
        using (var done = new ManualResetEventSlim())
        {
            queue.Add(() => { try { a(); } catch (Exception e) { err = e; } finally { done.Set(); } });
            done.Wait();
        }
        if (err != null) throw new InvalidOperationException("UI: " + err.Message, err);
    }

    public T Invoke<T>(Func<T> f) { T r = default; Invoke((Action)(() => { r = f(); })); return r; }
    public void Post(Action a) => queue.Add(a);
    public void Dispose() => queue.CompleteAdding();
}

[Collection("FaceWorker")]
public class CardLoaderTests : IDisposable
{
    readonly ITestOutputHelper log;
    readonly UiThread ui = new UiThread();
    readonly string root = Path.Combine(Path.GetTempPath(), "bf-card-tests-" + Guid.NewGuid().ToString("N"));
    static string FacePath(string name) => Path.Combine(AppContext.BaseDirectory, "Faces", name);
    readonly List<Exception> unobserved = new List<Exception>();

    public CardLoaderTests(ITestOutputHelper log)
    {
        this.log = log;
        Directory.CreateDirectory(root);
        TaskScheduler.UnobservedTaskException += OnUnobserved;
    }

    void OnUnobserved(object s, UnobservedTaskExceptionEventArgs e) { lock (unobserved) unobserved.Add(e.Exception); }

    public void Dispose()
    {
        TaskScheduler.UnobservedTaskException -= OnUnobserved;
        ui.Dispose();
        try { Directory.Delete(root, true); } catch (Exception) { }
    }

    string MakeFolder(string face)
    {
        var u = FaceProject.Unpack(File.ReadAllBytes(FacePath(face)));
        var folder = Path.Combine(root, Guid.NewGuid().ToString("N"));
        var p = new FaceProject(Path.GetFileName(folder), folder, u.Item1, u.Item2, new ProjectMeta());
        AodDim.MarkFromOrder(p);
        p.Save();
        return folder;
    }

    static byte[] Pixels(BitmapSource b)
    {
        var c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
        var px = new byte[c.PixelWidth * c.PixelHeight * 4];
        c.CopyPixels(px, c.PixelWidth * 4, 0);
        return px;
    }

    static string Key() => "k" + Guid.NewGuid().ToString("N");

    /// <summary>Запит мініатюри через CardLoader; чекає результат (null — не показано)</summary>
    BitmapSource ThumbVia(CardLoader loader, FaceProject p, string key, double scale)
    {
        var got = new TaskCompletionSource<BitmapSource>();
        ui.Invoke(() =>
        {
            var t = loader.Thumb(p, key, scale, 0, b => got.TrySetResult(b));
        });
        return got.Task.Wait(20000) ? got.Task.Result : null;
    }

    // MARK: 1. Піксель у піксель

    [Theory]
    [InlineData("BigWatch_UA.bin", 1.0)]
    [InlineData("BigWatch_UA.bin", 1.6189)]
    [InlineData("WhatTime_UA.bin", 1.0)]
    [InlineData("WhatTime_UA.bin", 1.6189)]
    public void ThumbFromWorkerThread_IsPixelIdentical_ToRenderInUiThread(string face, double scale)
    {
        var folder = MakeFolder(face);
        // еталон — те, що робив старий код списку: малювання живого проєкту прямо в потоці інтерфейсу
        var live = FaceProject.Load(folder);
        var (refPx, w, h, dpiX) = ui.Invoke(() =>
        {
            var img = new FaceRenderer(live).Render(0, scale).Image;
            return (Pixels(img), img.PixelWidth, img.PixelHeight, img.DpiX);
        });

        // новий шлях: проєкт у списку ще не читав файлів (їх читає й малює сама копія у фоновому потоці)
        var pending = FaceProject.Load(folder);
        Assert.True(pending.FilesPending);
        var loader = new CardLoader();
        var bmp = ThumbVia(loader, pending, Key(), scale);
        Assert.NotNull(bmp);
        Assert.True(bmp.IsFrozen);
        Assert.True(pending.FilesPending);                         // живий проєкт файлів не читав
        var (px, w2, h2, dpi2) = ui.Invoke(() => (Pixels(bmp), bmp.PixelWidth, bmp.PixelHeight, bmp.DpiX));
        Assert.Equal(w, w2); Assert.Equal(h, h2); Assert.Equal(dpiX, dpi2);
        Assert.Equal(refPx, px);

        // той самий результат, коли проєкт уже прочитано (знімок із пам'яті, а не з диска)
        var loaded = FaceProject.Load(folder); loaded.EnsureLoaded();
        var bmp2 = ThumbVia(loader, loaded, Key(), scale);
        Assert.Equal(refPx, ui.Invoke(() => Pixels(bmp2)));
    }

    [Fact]
    public void ThumbFromDiskCache_HasSameSize_AndPixels_AsTheRenderedOne()
    {
        var folder = MakeFolder("BigWatch_UA.bin");
        var p = FaceProject.Load(folder);
        var key = Key();
        var loader = new CardLoader();
        var first = ThumbVia(loader, p, key, 1.0);          // намальовано й збережено в кеш
        Assert.True(CardCache.HasThumb(p.Id, key));
        var second = ThumbVia(loader, p, key, 1.0);         // з кешу на диску
        Assert.NotNull(first); Assert.NotNull(second);
        Assert.Equal(first.PixelWidth, second.PixelWidth);
        Assert.Equal(first.PixelHeight, second.PixelHeight);
        Assert.Equal(ui.Invoke(() => Pixels(first)), ui.Invoke(() => Pixels(second)));   // фон непрозорий: PNG без втрат
    }

    // MARK: 2. Вага картки

    [Theory]
    [InlineData("BigWatch_UA.bin")]
    [InlineData("WhatTime_UA.bin")]
    public void CardSize_FromWorker_EqualsSizeOfOrdinaryCompile(string face)
    {
        var folder = MakeFolder(face);
        var expected = FaceProject.Load(folder).Compile().Item1.Length;   // як рахував старий код: на живому проєкті
        var pending = FaceProject.Load(folder);
        var got = new TaskCompletionSource<int>();
        var loader = new CardLoader();
        ui.Invoke(() => loader.Size(pending, "size-" + Key(), 0, n => got.TrySetResult(n)));
        Assert.True(got.Task.Wait(30000));
        Assert.Equal(expected, got.Task.Result);
        Assert.True(pending.FilesPending);
    }

    // MARK: 3. Стрес

    [Fact]
    public void Stress_OpenAndCloseListQuickly_NoStaleResults_NoLeaks()
    {
        var folders = Enumerable.Range(0, 12).Select(i => MakeFolder(i % 2 == 0 ? "BigWatch_UA.bin" : "WhatTime_UA.bin")).ToList();
        var loader = new CardLoader();
        int generation = 0, staleCalls = 0, calls = 0;
        var rnd = new Random(7);
        for (int round = 0; round < 25; round++)
        {
            int g = ++generation;
            ui.Invoke(() =>
            {
                foreach (var f in folders)
                {
                    var p = FaceProject.Load(f);
                    loader.Thumb(p, Key(), 1.0, 0, b => { Interlocked.Increment(ref calls); if (g != Volatile.Read(ref generation)) Interlocked.Increment(ref staleCalls); });
                    loader.Size(p, "size-" + Key(), 0, n => { Interlocked.Increment(ref calls); if (g != Volatile.Read(ref generation)) Interlocked.Increment(ref staleCalls); });
                }
            });
            Thread.Sleep(rnd.Next(0, 60));
            ui.Invoke(() => { Interlocked.Increment(ref generation); loader.CancelAll(); });   // список закрили чи перебудували
        }
        // останній, повний прогін
        int expected = folders.Count * 2, before = Volatile.Read(ref calls);
        ui.Invoke(() =>
        {
            int g = Volatile.Read(ref generation);
            foreach (var f in folders)
            {
                var p = FaceProject.Load(f);
                loader.Thumb(p, Key(), 1.0, 0, b => Interlocked.Increment(ref calls));
                loader.Size(p, "size-" + Key(), 0, n => Interlocked.Increment(ref calls));
            }
        });
        SpinWait.SpinUntil(() => Volatile.Read(ref calls) - before >= expected, 120000);
        Assert.Equal(expected, Volatile.Read(ref calls) - before);   // кожен запит дав рівно один результат (без подвійного малювання)
        Assert.Equal(0, staleCalls);                                  // застарілих результатів не було
        Assert.Equal(0, loader.Pending);                              // квитки не тече
        GC.Collect(); GC.WaitForPendingFinalizers();
        lock (unobserved) Assert.Empty(unobserved);                   // жодного необробленого виняткy
    }

    [Fact]
    public void ProjectChangedWhileRendering_StaleThumbIsNotShown()
    {
        var folder = MakeFolder("WhatTime_UA.bin");
        var p = FaceProject.Load(folder);
        p.EnsureLoaded();
        int shown = 0;
        var loader = new CardLoader();
        var gate = new ManualResetEventSlim();
        // чергу займаємо, щоб запит точно стояв, поки проєкт змінюють
        var block = FaceWorker.Run(() => { gate.Wait(20000); return 0; }, WorkClass.Compile);
        ui.Invoke(() => loader.Thumb(p, Key(), 1.0, 0, b => Interlocked.Increment(ref shown)));
        ui.Invoke(() => p.Edit(x => x.Root.Set("name", "changed while queued")));       // проєкт змінили
        gate.Set(); block.Wait(20000);
        SpinWait.SpinUntil(() => loader.Pending == 0, 30000);
        Assert.Equal(0, shown);
    }

    [Fact]
    public void CardRemovedWhileQueued_JobIsDropped_AndNeverRuns()
    {
        var folder = MakeFolder("BigWatch_UA.bin");
        var p = FaceProject.Load(folder);
        int shown = 0;
        var loader = new CardLoader();
        var gate = new ManualResetEventSlim();
        var block = FaceWorker.Run(() => { gate.Wait(20000); return 0; }, WorkClass.Compile);
        WorkTicket ticket = null;
        ui.Invoke(() => ticket = loader.Thumb(p, Key(), 1.0, 0, b => Interlocked.Increment(ref shown)));
        ui.Invoke(() => ticket.Cancel());                                                   // картку прибрали
        gate.Set(); block.Wait(20000);
        SpinWait.SpinUntil(() => loader.Pending == 0, 30000);
        Assert.Equal(0, shown);
    }

    [Fact]
    public void RenderFailure_DoesNotCrash_AndTheQueueKeepsWorking()
    {
        var broken = MakeFolder("BigWatch_UA.bin");
        var p = FaceProject.Load(broken);                       // файли ще не прочитано
        Directory.Delete(broken, true);                         // теку прибрали, поки картка чекала: малювання не вдасться
        var loader = new CardLoader();
        int shown = 0;
        ui.Invoke(() => loader.Thumb(p, Key(), 1.0, 0, b => Interlocked.Increment(ref shown)));
        SpinWait.SpinUntil(() => loader.Pending == 0, 30000);
        Assert.Equal(0, shown);                                 // картка лишається як є: нічого не показано, без винятків
        // після помилки черга працює
        var good = FaceProject.Load(MakeFolder("BigWatch_UA.bin"));
        Assert.NotNull(ThumbVia(loader, good, Key(), 1.0));
        lock (unobserved) Assert.Empty(unobserved);
    }

    // MARK: 4. Один потік, порядок

    [Fact]
    public void AllWork_RunsInOneBackgroundStaThread()
    {
        var ids = new ConcurrentBag<int>();
        var tasks = Enumerable.Range(0, 300).Select(i => FaceWorker.Run(() => { ids.Add(Thread.CurrentThread.ManagedThreadId); return i; }, (WorkClass)(i % 3))).ToArray();
        Task.WaitAll(tasks);
        Assert.Single(ids.Distinct());
        var w = FaceWorker.Worker;
        Assert.NotNull(w);
        Assert.True(w.IsBackground);                              // не тримає процес після закриття застосунку
        Assert.Equal(w.ManagedThreadId, ids.First());
        if (OperatingSystem.IsWindows()) Assert.Equal(ApartmentState.STA, w.GetApartmentState());
    }

    [Fact]
    public void Queue_RunsUserWorkFirst_ThenVisibleCards_ThenTheRest_InListOrder()
    {
        var order = new List<string>();
        var gate = new ManualResetEventSlim();
        var block = FaceWorker.Run(() => { gate.Wait(20000); return 0; }, WorkClass.Compile);
        var tasks = new List<Task>();
        void Add(string name, WorkClass c, int rank) => tasks.Add(FaceWorker.Run(() => { lock (order) order.Add(name); return 0; }, c, new WorkTicket { Rank = rank }));
        Add("hiddenThumb3", WorkClass.Thumb, WorkOrder.Rank(false, 3));
        Add("visSize1", WorkClass.Size, WorkOrder.Rank(true, 1));
        Add("hiddenThumb2", WorkClass.Thumb, WorkOrder.Rank(false, 2));
        Add("visThumb1", WorkClass.Thumb, WorkOrder.Rank(true, 1));
        Add("visThumb0", WorkClass.Thumb, WorkOrder.Rank(true, 0));
        tasks.Add(FaceWorker.Run(() => { lock (order) order.Add("compile"); return 0; }, WorkClass.Compile));
        gate.Set();
        Task.WaitAll(tasks.ToArray()); block.Wait();
        Assert.Equal(new[] { "compile", "visThumb0", "visThumb1", "visSize1", "hiddenThumb2", "hiddenThumb3" }, order.ToArray());
    }

    [Fact]
    public void RankChangedWhileQueued_ChangesTheOrder_AndCancelledJobsNeverRun()
    {
        var order = new List<string>();
        var gate = new ManualResetEventSlim();
        var block = FaceWorker.Run(() => { gate.Wait(20000); return 0; }, WorkClass.Compile);
        var a = new WorkTicket { Rank = WorkOrder.Rank(true, 0) };
        var b = new WorkTicket { Rank = WorkOrder.Rank(false, 1) };
        var c = new WorkTicket { Rank = WorkOrder.Rank(true, 2) };
        var tasks = new[]
        {
            FaceWorker.Run(() => { lock (order) order.Add("a"); return 0; }, WorkClass.Thumb, a),
            FaceWorker.Run(() => { lock (order) order.Add("b"); return 0; }, WorkClass.Thumb, b),
            FaceWorker.Run(() => { lock (order) order.Add("c"); return 0; }, WorkClass.Thumb, c),
        };
        b.Rank = WorkOrder.Rank(true, 0);      // прокрутили: b тепер на екрані й попереду
        a.Rank = WorkOrder.Rank(false, 5);     // a пішла за екран
        c.Cancel();                            // c прибрали
        gate.Set(); block.Wait();
        Assert.ThrowsAny<OperationCanceledException>(() => tasks[2].GetAwaiter().GetResult());
        Task.WaitAll(tasks[0], tasks[1]);
        Assert.Equal(new[] { "b", "a" }, order.ToArray());
    }

    [Fact]
    public void VisibleFirst_KeepsListOrderInsideBothGroups()
    {
        var r = WorkOrder.VisibleFirst(new[] { 0, 1, 2, 3, 4, 5, 6 }, i => i == 2 || i == 3 || i == 4);
        Assert.Equal(new[] { 2, 3, 4, 0, 1, 5, 6 }, r.ToArray());
        Assert.Empty(WorkOrder.VisibleFirst(new int[0], i => true));
    }

    // MARK: 5. UI не підвисає

    [Fact]
    public void Measure_UiThread_LongFrames_BeforeAndAfter()
    {
        var folders = Enumerable.Range(0, 20).Select(i => MakeFolder(i % 2 == 0 ? "BigWatch_UA.bin" : "WhatTime_UA.bin")).ToList();
        double scale = 1.6189;

        // ДО: мініатюри малюються в потоці інтерфейсу одна за одною (як було)
        var before = new List<double>();
        var swAll = Stopwatch.StartNew();
        foreach (var f in folders)
        {
            var p = FaceProject.Load(f);
            before.Add(ui.Invoke(() => { var sw = Stopwatch.StartNew(); new FaceRenderer(p).Render(0, scale); return sw.Elapsed.TotalMilliseconds; }));
        }
        double beforeAll = swAll.Elapsed.TotalMilliseconds;

        // ПІСЛЯ: запити в чергу, потік інтерфейсу вільний; міряємо його найдовшу дію
        ui.LongestMs = 0;
        int done = 0;
        var loader = new CardLoader();
        swAll.Restart();
        ui.Invoke(() =>
        {
            foreach (var f in folders)
            {
                var p = FaceProject.Load(f);
                loader.Thumb(p, Key(), scale, 0, b => Interlocked.Increment(ref done));
            }
        });
        SpinWait.SpinUntil(() => Volatile.Read(ref done) >= folders.Count, 120000);
        double afterAll = swAll.Elapsed.TotalMilliseconds;
        double afterLongest = ui.LongestMs;
        log.WriteLine("UI THUMBS of 20: before — in UI thread, total " + beforeAll.ToString("0") + " ms, longest frame " + before.Max().ToString("0") + " ms, frames >50 ms: " + before.Count(x => x > 50)
            + "; after — all thumbnails in " + afterAll.ToString("0") + " ms, longest UI-thread action " + afterLongest.ToString("0.0") + " ms");
        Assert.Equal(folders.Count, Volatile.Read(ref done));
        Assert.True(afterLongest < 250, "дія в потоці інтерфейсу тривала " + afterLongest + " мс");
    }
}
