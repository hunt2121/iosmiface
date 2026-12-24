// SPDX-License-Identifier: MIT
// Застосунки .rpk і превʼю: файл, команди 20/x і робота на імітації браслета.
using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using BandFace.Protocol;
using Xunit;

public class RpkTests
{
    static readonly byte[] Key = Enumerable.Range(0, 16).Select(x => (byte)x).ToArray();

    static byte[] Zip(string manifest, byte[] icon = null)
    {
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Add(string n, byte[] d) { using (var s = z.CreateEntry(n).Open()) s.Write(d, 0, d.Length); }
            if (manifest != null) Add("manifest.json", Encoding.UTF8.GetBytes(manifest));
            if (icon != null) Add("common/logo.png", icon);
        }
        return ms.ToArray();
    }
    static string Manifest(string id = "com.test.app", int code = 3, string extra = "") =>
        "{\"package\":\"" + id + "\",\"name\":\"Тест\",\"versionName\":\"1.2\",\"versionCode\":" + code + ",\"icon\":\"/common/logo.png\",\"deviceTypeList\":[\"watch\"],\"features\":[{\"name\":\"system.app\"}]" + extra + "}";
    static RpkFile File_(string id = "com.test.app", int code = 3) => new RpkFile(Zip(Manifest(id, code)));

    static BandLink Link(FakeBand band) => new BandLink(
        () => new BandSession(band, new SessionConfig { SessionOpenTimeoutMs = 300, SessionCloseTimeoutMs = 100, CommandTimeoutMs = 400, FileAckTimeoutMs = 80, FileResendAttempts = 1 }),
        s => band.Session = s, (s, key) => s.AuthenticateAsync(key))
        { ReusedTimeoutMs = 150, FreshTimeoutMs = 400, AfterAuthMs = 100, SlowAfterAuthMs = 100, SlowPauseMs = 10, PreviewPingMs = 100, PreviewLaunchMs = 700, PreviewImageMs = 300 };
    static RpkOperations Ops(BandSession s) => new RpkOperations(s) { InstallDelayMs = 10, DeleteDelayMs = 10, InstallAttempts = 4, DeleteAttempts = 4, ResultWaitMs = 100 };

    [Fact]
    public void ReadsManifestAndIcon()
    {
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4, 5, 6 };
        var f = new RpkFile(Zip(Manifest(), png));
        Assert.Equal("com.test.app", f.Id); Assert.Equal("Тест", f.Name); Assert.Equal("1.2", f.VersionName); Assert.Equal(3u, f.VersionCode);
        Assert.Equal(png, f.Icon);
        Assert.Equal(RpkCompatibility.Compatible, f.Compatibility);
        Assert.Equal(RpkCompatibility.NotGuaranteed, new RpkFile(Zip(Manifest(extra: ",\"minAPILevel\":2"))).Compatibility);
        Assert.Equal(RpkCompatibility.NotForBand, new RpkFile(Zip("{\"package\":\"a.b\",\"name\":\"x\",\"deviceTypeList\":[\"phone\"]}")).Compatibility);
        Assert.Equal(RpkCompatibility.NotGuaranteed, new RpkFile(Zip("{\"package\":\"a.b\",\"name\":\"x\"}")).Compatibility);
    }

    [Fact]
    public void OurPreviewAppIsValid()
    {
        var dir = AppContext.BaseDirectory;
        string path = null;
        for (var d = new DirectoryInfo(dir); d != null && path == null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "BandFace", "Assets", "preview.rpk");
            if (System.IO.File.Exists(p)) path = p;
        }
        var f = new RpkFile(System.IO.File.ReadAllBytes(path));
        Assert.Equal(BandLink.PreviewAppId, f.Id);
        Assert.Equal(RpkCompatibility.Compatible, f.Compatibility);
        Assert.NotNull(f.Icon);
    }

    [Fact]
    public void RejectsBrokenFiles()
    {
        void Bad(byte[] d) => Assert.Equal(RpkErrorKind.InvalidFile, Assert.Throws<RpkException>(() => new RpkFile(d)).Kind);
        Bad(null); Bad(new byte[10]); Bad(new byte[500]);
        Bad(Zip(null)); Bad(Zip("{")); Bad(Zip("[]")); Bad(Zip("{\"package\":\"../x y\",\"name\":\"a\"}")); Bad(Zip("{\"package\":\"a.b\",\"name\":\" \"}"));
        Bad(Zip(new string('[', 200000)));   // розбірник не має впасти від вкладеності
        // будь-який зіпсований байт або обрізаний файл — зрозуміла помилка чи справний файл, але не падіння
        var good = Zip(Manifest());
        for (int i = 0; i < good.Length; i++)
        {
            var d = (byte[])good.Clone(); d[i] ^= 0xFF;
            try { new RpkFile(d); } catch (RpkException) { }
            try { new RpkFile(good.Take(i).ToArray()); } catch (RpkException) { }
        }
    }

    [Fact]
    public async Task InstallUpdateAndDelete()
    {
        var band = new FakeBand(Key); var link = Link(band);
        var list = await link.RunAsync(Key, (s, r) => Ops(s).InstallAsync(File_(), false, null));
        Assert.Equal(3u, list.Single().VersionCode);
        Assert.Equal(RpkErrorKind.AlreadyInstalled, (await Assert.ThrowsAsync<RpkException>(() => link.RunAsync(Key, (s, r) => Ops(s).InstallAsync(File_(), true, null)))).Kind);
        list = await link.RunAsync(Key, (s, r) => Ops(s).InstallAsync(File_(code: 4), true, null));
        Assert.Equal(4u, list.Single().VersionCode);
        Assert.Empty(await link.RunAsync(Key, (s, r) => Ops(s).DeleteAsync("com.test.app")));
    }

    [Fact]
    public async Task RefusedInstallReportsCode()
    {
        var band = new FakeBand(Key) { RpkResult = 5 }; var link = Link(band);
        var e = await Assert.ThrowsAsync<RpkException>(() => link.RunAsync(Key, (s, r) => Ops(s).InstallAsync(File_(), false, null)));
        Assert.Equal(RpkErrorKind.InstallFailed, e.Kind); Assert.Equal(5, e.Status);
    }

    static byte[] Picture(int n, int size = 9000) => Enumerable.Range(0, size).Select(i => (byte)(i * n)).ToArray();

    [Fact]
    public async Task PreviewIsShownCachedAndReopened()
    {
        var band = new FakeBand(Key); band.Rpk["com.bandface.preview"] = 2; var link = Link(band);
        await link.ShowPreviewAsync(Picture(1), "a", Key);
        await link.ShowPreviewAsync(Picture(2), "b", Key);
        Assert.Equal(new[] { Picture(1), Picture(2) }, band.Previews);
        Assert.Equal(1, band.Commands.Count(x => x == "20/4"));
        await link.ShowPreviewAsync(Picture(1), "a", Key);   // є в пам'яті застосунку: картинка не передається
        Assert.Equal(2, band.Previews.Count);
        band.AppRunning = false;
        await link.ShowPreviewAsync(Picture(3), "c", Key);
        Assert.Equal(3, band.Previews.Count);
        Assert.Equal(2, band.Commands.Count(x => x == "20/4"));
        Assert.True(await link.KeepPreviewAsync(Key));
        await link.ClosePreviewAsync(Key);
        Assert.False(band.AppRunning);
        Assert.False(await link.KeepPreviewAsync(Key));
        Assert.Equal(1, band.Opens);
    }

    [Fact]
    public async Task AnimationFollowsPictureAndIsReused()
    {
        var band = new FakeBand(Key); band.Rpk["com.bandface.preview"] = 4; var link = Link(band);
        Assert.False(await link.ShowPreviewAsync(Picture(1), "a", Key, "a.gif", true));
        Assert.Equal(1, band.More);
        Assert.True(await link.ShowAnimationAsync(Picture(2, 40000), "a.gif", Key));
        Assert.True(await link.ShowPreviewAsync(Picture(1), "a", Key, "a.gif", true));   // анімація вже на браслеті
        Assert.Equal(2, band.Previews.Count);
        await link.ShowPreviewAsync(Picture(1), null, Key, null, true);   // редактор: без ключів, але з кільцем
        Assert.Equal(2, band.More);
        await link.SkipAnimationAsync();
        await Task.Delay(50);
        Assert.Equal(1, band.Skipped);
    }

    [Fact]
    public void BandGifKeepsCycleAndSize()
    {
        List<GifFrame> Frames(int n, int ms) => Enumerable.Range(0, n).Select(k =>
        {
            var px = new byte[60 * 80 * 4];
            for (int i = 0; i < px.Length; i += 4) { px[i] = (byte)(i / 240 * 3); px[i + 1] = (byte)((i / 4 % 60 + k) * 4); px[i + 2] = (byte)(k * 9); }
            return new GifFrame(px, ms);
        }).ToList();
        int Delay(byte[] g) { int sum = 0; for (int i = 0; i + 7 < g.Length; i++) if (g[i] == 0x21 && g[i + 1] == 0xF9 && g[i + 2] == 4 && g[i + 7] == 0) sum += (g[i + 4] | g[i + 5] << 8) * 10; return sum; }
        var slow = BandGif.Encode(Frames(10, 60), 60, 80);
        Assert.Equal(600, Delay(slow));
        Assert.Equal(20 * 16, Delay(BandGif.Encode(Frames(20, 16), 60, 80)), 50.0);   // 16 мс GIF не вміє: кадрів удвічі менше, цикл той самий
        Assert.True(BandGif.Encode(Frames(10, 60), 60, 80, 32, slow.Length - 1).Length < slow.Length);
        Assert.Null(BandGif.Encode(Frames(1, 60), 60, 80));
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bandgif.gif"), slow);
    }

    [Fact]
    public async Task PreviewWithoutAppFailsAndSessionLives()
    {
        var band = new FakeBand(Key); var link = Link(band);
        Assert.Equal(PreviewFailure.NotInstalled, (await Assert.ThrowsAsync<PreviewException>(() => link.ShowPreviewAsync(Picture(1), "a", Key))).Failure);
        band.Rpk["com.bandface.preview"] = 2;
        await link.ShowPreviewAsync(Picture(1), "a", Key);
        Assert.Equal(1, band.Opens);
    }

    [Fact]
    public async Task UserActionInterruptsPreview()
    {
        var band = new FakeBand(Key) { AckDelayMs = 30 }; band.Rpk["com.bandface.preview"] = 2; var link = Link(band);
        await link.ShowPreviewAsync(Picture(1, 1000), "a", Key);
        var show = link.ShowPreviewAsync(Picture(2, 200000), "b", Key);
        await Task.Delay(120);
        var faces = await link.RunAsync(Key, async (s, r) => WatchfaceEntry.List(await s.CommandAsync(Command.WatchfaceListRequest(), 400)));
        Assert.Equal(3, faces.Count);
        Assert.Equal(PreviewFailure.Superseded, (await Assert.ThrowsAsync<PreviewException>(() => show)).Failure);
        Assert.Equal(1, band.Opens);
        await link.ShowPreviewAsync(Picture(3), "c", Key);
        Assert.Equal(Picture(3), band.Previews.Last());
    }

    [Fact]
    public async Task ClosingWindowHidesPreviewAtOnce()
    {
        var band = new FakeBand(Key) { AckDelayMs = 30 }; band.Rpk["com.bandface.preview"] = 2; var link = Link(band);
        await link.ShowPreviewAsync(Picture(1, 1000), "a", Key);
        await link.HidePreviewNowAsync();
        Assert.False(band.AppRunning);
        // посеред передачі картинки — теж одразу
        await link.ShowPreviewAsync(Picture(1, 1000), "a", Key);
        var show = link.ShowPreviewAsync(Picture(2, 200000), "b", Key);
        await Task.Delay(120);
        await link.HidePreviewNowAsync();
        Assert.False(band.AppRunning);
        Assert.Equal(PreviewFailure.Superseded, (await Assert.ThrowsAsync<PreviewException>(() => show)).Failure);
        Assert.False(band.AppRunning);
    }
}
