// SPDX-License-Identifier: MIT
// Швидкість редактора на Windows: ліниве читання files/, збирання .bin на копії проєкту в окремому потоці.
// Головна вимога — .bin байт-в-байт той самий, що й у повністю завантаженого проєкту.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BandFace.Creator;
using BandFace.Faces;
using Xunit;
using Xunit.Abstractions;

public class EditorProjectTests : IDisposable
{
    readonly ITestOutputHelper log;
    readonly string root = Path.Combine(Path.GetTempPath(), "bf-editor-tests-" + Guid.NewGuid().ToString("N"));
    static string FacePath(string name) => Path.Combine(AppContext.BaseDirectory, "Faces", name);

    public EditorProjectTests(ITestOutputHelper log) { this.log = log; Directory.CreateDirectory(root); }
    public void Dispose() { try { Directory.Delete(root, true); } catch (Exception) { } }

    /// <summary>Проєкт у пам'яті (усе вже прочитано) і той самий проєкт на диску</summary>
    (FaceProject full, string folder) Make(string face, string sub = null)
    {
        var u = FaceProject.Unpack(File.ReadAllBytes(FacePath(face)));
        var folder = Path.Combine(root, sub ?? Guid.NewGuid().ToString("N"));
        var p = new FaceProject(Path.GetFileName(folder), folder, u.Item1, u.Item2, new ProjectMeta());
        AodDim.MarkFromOrder(p);
        p.Save();
        return (p, folder);
    }

    [Theory]
    [InlineData("BigWatch_UA.bin")]
    [InlineData("WhatTime_UA.bin")]
    public void LazyLoadedProject_GivesSameBin_AsFullyLoaded(string face)
    {
        var (full, folder) = Make(face);
        var expected = full.Compile().Item1;

        var lazy = FaceProject.Load(folder);
        Assert.True(lazy.FilesPending);                       // список читає лише маніфест і налаштування
        Assert.NotNull(lazy.Root);
        Assert.Equal(expected, lazy.Compile().Item1);
        Assert.False(lazy.FilesPending);
    }

    [Fact]
    public void UnloadedProject_ReadsFilesAgain_WithSameBin()
    {
        var (full, folder) = Make("WhatTime_UA.bin");
        var expected = full.Compile().Item1;
        var p = FaceProject.Load(folder);
        Assert.Equal(expected, p.Compile().Item1);
        Assert.True(p.UnloadFiles());
        Assert.True(p.FilesPending);
        Assert.Equal(expected, p.Compile().Item1);
    }

    [Fact]
    public void UnloadFiles_Refuses_WhenSomethingIsNotSavedOrUndoExists()
    {
        var (_, folder) = Make("BigWatch_UA.bin");
        var p = FaceProject.Load(folder);
        Assert.False(p.UnloadFiles());                              // ще не прочитано: нічого вивантажувати
        p.EnsureLoaded();
        p.SetFile("x.png", new byte[] { 1, 2, 3 });                 // не збережено на диск
        Assert.False(p.UnloadFiles());
        Assert.False(p.FilesPending);
    }

    [Fact]
    public void CompileOnCopy_DoesNotChangeTheOriginal()
    {
        var (_, folder) = Make("BigWatch_UA.bin");
        var p = FaceProject.Load(folder);
        p.EnsureLoaded();
        var xml = Xml.Print(p.Root);
        var files = p.Files.ToDictionary(kv => kv.Key, kv => kv.Value);
        var rev = p.Revision; var edited = p.Meta.Edited;

        var r = p.CompileAsync().GetAwaiter().GetResult();
        Assert.True(r.Item1.Length > 0);

        Assert.Equal(xml, Xml.Print(p.Root));
        Assert.Equal(files.Keys.OrderBy(k => k).ToArray(), p.Files.Keys.OrderBy(k => k).ToArray());
        foreach (var kv in files) Assert.Same(kv.Value, p.Files[kv.Key]);   // байти файлів не підмінялись
        Assert.Equal(rev, p.Revision);
        Assert.Equal(edited, p.Meta.Edited);
    }

    [Fact]
    public void Copy_DoesNotShareFilesImagesRootOrMeta()
    {
        var (_, folder) = Make("BigWatch_UA.bin");
        var p = FaceProject.Load(folder);
        var c = p.CopyForCompile();
        Assert.NotSame(p.Files, c.Files);
        Assert.NotSame(p.Images, c.Images);
        Assert.NotSame(p.Root, c.Root);
        Assert.NotSame(p.Meta, c.Meta);
        Assert.Equal(p.Files.Count, c.Files.Count);

        int n = p.Files.Count; var xml = Xml.Print(p.Root);
        c.Files.Clear();
        c.Root.Set("name", "changed");
        c.Meta.Edited = !c.Meta.Edited;
        Assert.Equal(n, p.Files.Count);
        Assert.Equal(xml, Xml.Print(p.Root));
    }

    [Fact]
    public void Snapshot_IsNotAffectedByEditsMadeWhileCompiling()
    {
        var (full, folder) = Make("WhatTime_UA.bin");
        var expected = full.Compile().Item1;
        var p = FaceProject.Load(folder);
        var job = p.CompileAsync();                  // знімок знято тут, у цьому потоці
        // поки збирається, проєкт змінюють: і маніфест, і файли
        p.Root.Set("name", "other name");
        p.SetFile("zzz.png", new byte[] { 9, 9, 9 });
        Assert.Equal(expected, job.GetAwaiter().GetResult().Item1);
    }

    [Fact]
    public void CompileQueue_ManyJobsFromManyThreads_AllGiveTheSameBin()
    {
        var (full, folder) = Make("BigWatch_UA.bin");
        var expected = full.Compile().Item1;
        var projects = Enumerable.Range(0, 6).Select(_ => FaceProject.Load(folder)).ToList();
        var tasks = new List<Task<Tuple<byte[], List<string>>>>();
        var gate = new object();
        var threads = projects.Select(pr => new Thread(() =>
        {
            var t = pr.CompileAsync();
            lock (gate) tasks.Add(t);
        })).ToList();
        foreach (var t in threads) t.Start();
        foreach (var t in threads) t.Join();
        Task.WaitAll(tasks.ToArray());
        Assert.Equal(6, tasks.Count);
        foreach (var t in tasks) Assert.Equal(expected, t.Result.Item1);
    }

    /// <summary>Заміри для звіту (без перевірки часу: він залежить від машини): список із 20 циферблатів і збирання</summary>
    [Fact]
    public void Measure_ListLoad_And_UiBlockingOfCompile()
    {
        var folders = new List<string>();
        for (int i = 0; i < 20; i++) folders.Add(Make(i % 2 == 0 ? "BigWatch_UA.bin" : "WhatTime_UA.bin", "m" + i).folder);

        double Time(Action a) { var sw = Stopwatch.StartNew(); a(); return sw.Elapsed.TotalMilliseconds; }
        long Mem() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); return GC.GetTotalMemory(true); }

        long m0 = Mem();
        List<FaceProject> eager = null;
        double tEager = Time(() => { eager = folders.Select(f => { var p = FaceProject.Load(f); p.EnsureLoaded(); return p; }).ToList(); });
        long mEager = Mem() - m0; GC.KeepAlive(eager); eager = null;

        m0 = Mem();
        List<FaceProject> lazy = null;
        double tLazy = Time(() => lazy = folders.Select(FaceProject.Load).ToList());
        long mLazy = Mem() - m0; GC.KeepAlive(lazy);

        var q = lazy[1];
        double tCompile = Time(() => q.Compile());
        double tSnapshot = Time(() => q.CopyForCompile());
        log.WriteLine("LIST of 20: files read at once " + tEager.ToString("0.0") + " ms, +" + mEager / 1024 + " KB; manifest only " + tLazy.ToString("0.0") + " ms, +" + mLazy / 1024 + " KB");
        log.WriteLine("COMPILE (WhatTime): whole " + tCompile.ToString("0.0") + " ms; UI thread blocked only by the snapshot " + tSnapshot.ToString("0.0") + " ms");
        Assert.True(tSnapshot >= 0);
    }
    /// <summary>Де йде час при відкритті списку з 20 циферблатів (без перевірки часу): читання, PNG, малювання, збирання</summary>
    [Fact]
    public void Measure_CardPipeline_Profile()
    {
        var folders = new List<string>();
        for (int i = 0; i < 20; i++) folders.Add(Make(i % 2 == 0 ? "BigWatch_UA.bin" : "WhatTime_UA.bin", "p" + i).folder);
        double load = 0, read = 0, png = 0, render = 0, compile = 0; long bytes = 0; int pngs = 0; string renderNote = "";
        foreach (var f in folders)
        {
            var sw = Stopwatch.StartNew();
            var p = FaceProject.Load(f);
            load += sw.Elapsed.TotalMilliseconds;

            sw.Restart(); p.EnsureLoaded(); read += sw.Elapsed.TotalMilliseconds;
            bytes += p.Files.Sum(kv => (long)kv.Value.Length);

            sw.Restart();
            foreach (var kv in p.Files) if (kv.Key.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) { Png.Decode(kv.Value); pngs++; }
            png += sw.Elapsed.TotalMilliseconds;

            // малювання картки (як у списку: перша тема, масштаб з запасом): розпакування картинок у WPF і саме малювання
            try
            {
                double t = 0;
                var th = new Thread(() => { var s2 = Stopwatch.StartNew(); new FaceRenderer(p).Render(0, 1.5); t = s2.Elapsed.TotalMilliseconds; });
                th.SetApartmentState(ApartmentState.STA); th.Start(); th.Join();
                render += t;
            }
            catch (Exception ex) { renderNote = " (render n/a: " + ex.GetType().Name + ")"; }

            sw.Restart(); p.Compile(); compile += sw.Elapsed.TotalMilliseconds;
        }
        log.WriteLine("PROFILE of 20 (" + bytes / 1024 + " KB of files, " + pngs + " PNG): Load " + load.ToString("0.0") + " ms; read files " + read.ToString("0.0")
            + " ms; PNG decode (compiler) " + png.ToString("0.0") + " ms; render card " + render.ToString("0.0") + " ms" + renderNote + "; Compile " + compile.ToString("0.0") + " ms");
        Assert.True(load >= 0);
    }
}
