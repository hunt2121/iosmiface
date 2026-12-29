// SPDX-License-Identifier: LicenseRef-BandFace
// Довга сесія на імітації браслета: повторне використання, збої й відновлення.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BandFace.Protocol;
using Xunit;

public sealed class FakeBand : IBandTransport
{
    static readonly byte[] BandNonce = Enumerable.Range(0x20, 16).Select(x => (byte)x).ToArray();
    readonly byte[] _key;
    readonly FrameParser _parser = new FrameParser();
    SessionKeys _keys, _pending;
    byte[] _phoneNonce;
    int _seq;

    public volatile BandSession Session;
    public readonly List<string> Commands = new List<string>();
    public List<string> Faces = new List<string> { "1", "2", "3" };
    public string Active = "1";
    public int Opens, Closes, FileParts;
    public bool Forgot;
    /// <summary>Перед відповіддю на відкриття надійшов кадр попередньої сесії</summary>
    public bool Leftover;
    public int? StallAfterParts;
    public HashSet<string> Mute = new HashSet<string>();

    // застосунки .rpk і превʼю
    public readonly Dictionary<string, uint> Rpk = new Dictionary<string, uint>();
    public int RpkResult, AckDelayMs, AppDelayMs;
    /// <summary>Застосунок відкривається не одразу (команди чекають у черзі); збережену картинку показує не одразу</summary>
    public int AppStartMs, ShowDelayMs; List<string> _waiting;
    public bool AppRunning; public int Holds, Launches;
    public readonly List<byte[]> Previews = new List<byte[]>();
    readonly Dictionary<string, byte[]> _cache = new Dictionary<string, byte[]>();
    string _installing, _picKey, _picNo; uint _installingVersion; byte[] _pic; int _got;

    public FakeBand(byte[] key) { _key = key; }

    static ProtoWriter Id(ProtoWriter m, string id) => m.WriteMessage(1, a => a.WriteString(1, id).WriteBytes(2, new byte[] { 1, 2 }));
    void Say(string text) => SendCommand(Build(20, 9, w => w.WriteMessage(22, r => r.WriteMessage(9, m => Id(m, BandLink.PreviewAppId).WriteString(2, "{\"t\":\"" + text + "\"}")))), true);

    /// <summary>Те, що робить міні-застосунок на браслеті</summary>
    void AppMessage(string t)
    {
        if (_waiting != null) { _waiting.Add(t); return; }
        if (!AppRunning) return;
        if (t == "X") { AppRunning = false; return; }
        if (t[0] == 'P') { Say("p" + t.Substring(1)); return; }
        if (t[0] == 'H') { Holds++; Say("h" + t.Substring(1)); return; }
        if (t[0] == 'S') { var p = t.Substring(1).Split(':'); var a = (_cache.ContainsKey(p[1]) ? "c" : "m") + p[0]; if (ShowDelayMs > 0) Task.Delay(ShowDelayMs).ContinueWith(_ => { lock (_parser) Say(a); }); else Say(a); return; }
        if (t[0] == 'I') { var p = t.Substring(1).Split(':'); _picNo = p[0]; _pic = new byte[int.Parse(p[2])]; _picKey = p.Length > 3 ? p[3] : null; _got = 0; return; }
        if (t[0] != 'D') return;
        int c = t.IndexOf(':'), at = int.Parse(t.Substring(1, c - 1));
        var d = Convert.FromBase64String(t.Substring(c + 1));
        d.CopyTo(_pic, at); _got += d.Length;
        if (_got == _pic.Length) { Previews.Add(_pic); if (_picKey != null) _cache[_picKey] = _pic; Say("c" + _picNo); }
    }

    static byte[] Build(long t, long s, Action<ProtoWriter> fill = null)
    {
        var w = new ProtoWriter().WriteVarint(1, t).WriteVarint(2, s);
        fill?.Invoke(w);
        return w.Output;
    }

    public Task WriteAsync(byte[] frame)
    {
        lock (_parser) foreach (var f in _parser.Append(frame)) Handle(f);
        return Task.CompletedTask;
    }

    void Handle(Frame f)
    {
        if (f.Type == FrameType.Session)
        {
            int code = SessionControl.Parse(f.Payload).Code;
            if (code == 1) { Opens++; Forgot = false; _seq = 0; _keys = null; if (Leftover) Send(new Frame(FrameType.Data, 8, new byte[] { 1, 1, 0 })); Send(new Frame(FrameType.Session, 0, new SessionControl(2).Payload)); }
            if (code == 3 && !Forgot) { Closes++; _keys = null; Send(new Frame(FrameType.Session, 0, new SessionControl(4).Payload)); }
            return;
        }
        if (f.Type != FrameType.Data || Forgot) return;
        var p = DataPacket.Parse(f.Payload);
        if (p.Channel == DataChannel.File)
        {
            if (StallAfterParts.HasValue && FileParts >= StallAfterParts) return;
            FileParts++;
            Send(Frame.Ack(f.Sequence));
            if (_installing != null && BitConverter.ToUInt16(p.Body, 0) == BitConverter.ToUInt16(p.Body, 2))
            {
                if (RpkResult == 0) Rpk[_installing] = _installingVersion;
                _installing = null;
                SendCommand(Build(20, 2, w => w.WriteMessage(22, r => r.WriteMessage(4, m => m.WriteVarint(1, RpkResult)))), true);
            }
            return;
        }
        var c = new Command(p.Opcode == DataOpcode.Encrypted ? BandCrypto.AesCtr(_keys.EncryptionKey, _keys.EncryptionKey, p.Body) : p.Body);
        Commands.Add(c.Name);
        if (c.Name == "20/8")
        {
            if (AckDelayMs > 0) { var seq = f.Sequence; Task.Delay(AckDelayMs).ContinueWith(_ => { lock (_parser) Send(Frame.Ack(seq)); }); } else Send(Frame.Ack(f.Sequence));
            var text = c.Root.MessageAt(22, 9).String(2);
            if (AppDelayMs > 0) Task.Delay(AppDelayMs).ContinueWith(_ => { lock (_parser) AppMessage(text); }); else AppMessage(text);
            return;
        }
        if (!Mute.Contains(c.Name)) { var r = Reply(c); if (r != null) SendCommand(r, c.Type != 1); }
    }

    void SendCommand(byte[] body, bool encrypted) =>
        Send(new Frame(FrameType.Data, _seq++ & 0xFF, new DataPacket(DataChannel.Protobuf, encrypted ? DataOpcode.Encrypted : DataOpcode.Plain,
            encrypted ? BandCrypto.AesCtr(_keys.DecryptionKey, _keys.DecryptionKey, body) : body).Payload));

    void Send(Frame f) => Session?.Receive(f.Encoded());

    byte[] Reply(Command c)
    {
        switch (c.Name)
        {
            case "1/26":
                _phoneNonce = c.Root.BytesAt(3, 30, 1);
                _pending = new SessionKeys(_key, _phoneNonce, BandNonce);
                return Build(1, 26, w => w.WriteMessage(3, a => a.WriteMessage(31, m => m.WriteBytes(1, BandNonce).WriteBytes(2, _pending.ExpectedBandHmac(_phoneNonce, BandNonce)))));
            case "1/27": _keys = _pending; return Build(1, 27);
            case "4/0":
                return Build(4, 0, w => w.WriteMessage(6, x => x.WriteMessage(1, l =>
                {
                    foreach (var id in Faces) l.WriteMessage(1, e => e.WriteString(1, id).WriteVarint(3, id == Active ? 1 : 0));
                })));
            case "4/1":
                var want = c.Root.MessageAt(6)?.String(2);
                bool known = Faces.Contains(want);
                if (known) Active = want;
                return Build(4, 1, w => w.WriteMessage(6, m => m.WriteVarint(4, known ? 1 : 0)));
            case "4/4": return Build(4, 4, w => w.WriteMessage(6, m => m.WriteVarint(5, 0)));
            case "22/0": return Build(22, 0, w => w.WriteMessage(24, d => d.WriteMessage(2, m => m.WriteVarint(2, 0).WriteVarint(4, 0).WriteVarint(5, 4096))));
            case "20/0":
                return Build(20, 0, w => w.WriteMessage(22, r => r.WriteMessage(1, l =>
                {
                    foreach (var a in Rpk) l.WriteMessage(1, m => m.WriteString(1, a.Key).WriteBytes(2, new byte[] { 1, 2 }).WriteVarint(3, a.Value).WriteString(5, a.Key));
                })));
            case "20/1":
                _installing = c.Root.MessageAt(22, 2).String(1); _installingVersion = (uint)c.Root.VarintAt(22, 2, 2);
                return Build(20, 1, w => w.WriteMessage(22, r => r.WriteMessage(3, m => m.WriteVarint(1, 0))));
            case "20/3": Rpk.Remove(c.Root.MessageAt(22, 5).String(1)); return null;
            case "20/4":
                Launches++; AppRunning = true;
                if (AppStartMs == 0) { Say("p0:"); return null; }
                _waiting = new List<string>();
                Task.Delay(AppStartMs).ContinueWith(_ => { lock (_parser) { var all = _waiting; _waiting = null; Say("hello"); all.ForEach(AppMessage); } });
                return null;
            case "20/7": return null;
            default: return Build(c.Type, c.Subtype);
        }
    }
}

public class BandLinkTests
{
    static readonly byte[] Key = Enumerable.Range(0, 16).Select(x => (byte)x).ToArray();

    static BandLink Link(FakeBand band, int idle = 30000) => new BandLink(
        () => new BandSession(band, new SessionConfig { SessionOpenTimeoutMs = 300, SessionCloseTimeoutMs = 100, CommandTimeoutMs = 400, FileAckTimeoutMs = 80, FileResendAttempts = 1 }),
        s => band.Session = s,
        (s, key) => s.AuthenticateAsync(key))
        { IdleMs = idle, ReusedTimeoutMs = 150, FreshTimeoutMs = 400, AfterAuthMs = 100, SlowAfterAuthMs = 100, SlowPauseMs = 10 };

    static Task<List<WatchfaceEntry>> Faces(BandLink link) => link.RunAsync(Key, async (s, reused) =>
        WatchfaceEntry.List(await s.CommandAsync(Command.WatchfaceListRequest(), link.Timeout(reused))));

    static Task<long?> Activate(BandLink link, string id) => link.RunAsync(Key, async (s, reused) =>
        (await s.CommandAsync(Command.ActivateWatchface(id), link.Timeout(reused))).Root.VarintAt(6, 4));

    [Fact]
    public async Task ActionsShareOneSession()
    {
        var band = new FakeBand(Key); var link = Link(band);
        Assert.Equal("1", (await Faces(link)).First(x => x.IsActive).Id);
        Assert.Equal(1, await Activate(link, "2"));
        Assert.Equal("2", band.Active);
        Assert.Equal(1, band.Opens);
        Assert.Equal(new[] { "1/26", "1/27", "2/92", "4/0", "4/1" }, band.Commands);
    }

    [Fact]
    public async Task ParallelActionsDoNotCollide()
    {
        var band = new FakeBand(Key); var link = Link(band);
        await Task.WhenAll(Enumerable.Range(0, 12).Select(i => i % 2 == 0 ? (Task)Faces(link) : Activate(link, "3")));
        Assert.Equal(1, band.Opens);
        Assert.Equal("3", band.Active);
    }

    [Fact]
    public async Task ForgottenSessionIsReopened()
    {
        var band = new FakeBand(Key); var link = Link(band);
        await Faces(link);
        band.Forgot = true;
        await Activate(link, "2");
        Assert.Equal("2", band.Active);
        Assert.Equal(2, band.Opens);
    }

    [Fact]
    public async Task SwitchingBandsDropsOldKeyAndActions()
    {
        var key11 = Enumerable.Range(0, 16).Select(x => (byte)(200 - x)).ToArray();
        var first = new FakeBand(Key); var second = new FakeBand(key11); var now = first;
        var link = new BandLink(
            () => new BandSession(now, new SessionConfig { SessionOpenTimeoutMs = 300, SessionCloseTimeoutMs = 100, CommandTimeoutMs = 400 }),
            s => now.Session = s, (s, key) => s.AuthenticateAsync(key))
            { ReusedTimeoutMs = 150, FreshTimeoutMs = 400, AfterAuthMs = 100, SlowAfterAuthMs = 100, SlowPauseMs = 10 };
        await Faces(link);
        // дія на першому браслеті ще йде, друга чекає черги — і тут підключаємося до іншого
        first.Mute.Add("4/1");
        var stuck = Activate(link, "2"); var queued = Activate(link, "3");
        link.Reset(); now = second;
        Assert.Equal(ErrorKind.Disconnected, (await Assert.ThrowsAsync<BandException>(() => stuck)).Kind);
        Assert.Equal(ErrorKind.Disconnected, (await Assert.ThrowsAsync<BandException>(() => queued)).Kind);
        Assert.Equal(0, second.Opens);
        // ключ першого до другого не підходить; власний — підходить
        Assert.Equal(ErrorKind.AuthKeyMismatch, (await Assert.ThrowsAsync<BandException>(() => Faces(link))).Kind);
        Assert.Equal(1, second.Opens);
        var list = await link.RunAsync(key11, async (s, reused) => WatchfaceEntry.List(await s.CommandAsync(Command.WatchfaceListRequest(), 400)));
        Assert.Equal(3, list.Count);
    }

    [Fact]
    public async Task LostConnectionStartsClean()
    {
        var band = new FakeBand(Key); var link = Link(band);
        await Faces(link);
        link.ConnectionLost();
        await Faces(link);
        Assert.Equal(2, band.Opens);
    }

    [Fact]
    public async Task SilentActivationFailsAfterOneRetry()
    {
        var band = new FakeBand(Key); var link = Link(band);
        band.Mute.Add("4/1");
        var e = await Assert.ThrowsAsync<BandException>(() => Activate(link, "2"));
        Assert.Equal(ErrorKind.Timeout, e.Kind);
        Assert.Equal(2, band.Commands.Count(x => x == "4/1"));
        band.Mute.Clear();
        await Activate(link, "2");
        Assert.Equal("2", band.Active);
    }

    [Fact]
    public async Task IdleSessionIsClosed()
    {
        var band = new FakeBand(Key); var link = Link(band, 60);
        await Faces(link);
        await Task.Delay(500);
        Assert.Equal(1, band.Closes);
        Assert.Null(band.Session);
        await Faces(link);
        Assert.Equal(2, band.Opens);
    }

    [Fact]
    public async Task WrongKeyIsNotRetried()
    {
        var band = new FakeBand(Key); var link = Link(band);
        var e = await Assert.ThrowsAsync<BandException>(() => link.RunAsync(new byte[16], (s, r) => Task.FromResult(true)));
        Assert.Equal(ErrorKind.AuthKeyMismatch, e.Kind);
        Assert.Equal(1, band.Opens);
        await Faces(link);
    }

    /// <summary>Дія з іншим ключем не розриває відкриту сесію, а нову відкриває з ключем, який браслет уже приймав</summary>
    [Fact]
    public async Task OtherKeyUsesProvenSession()
    {
        var band = new FakeBand(Key); var link = Link(band);
        await Faces(link);
        Assert.True(await link.RunAsync(new byte[16], (s, r) => Task.FromResult(r)));
        Assert.Equal(1, band.Opens);
        link.ConnectionLost();
        Assert.False(await link.RunAsync(new byte[16], (s, r) => Task.FromResult(r)));
        await Activate(link, "2");
        Assert.Equal("2", band.Active);
    }

    [Fact]
    public async Task LeftoverFrameDoesNotBreakNewSession()
    {
        var band = new FakeBand(Key) { Leftover = true }; var link = Link(band);
        Assert.Equal(3, (await Faces(link)).Count);
        Assert.Equal(1, band.Opens);
    }

    static FaceFile Face(int extra)
    {
        var b = new byte[0x100 + extra];
        b[0] = 0x5A; b[1] = 0xA5;
        var id = System.Text.Encoding.ASCII.GetBytes("266235369"); id.CopyTo(b, 0x28);
        System.Text.Encoding.ASCII.GetBytes("Test").CopyTo(b, 0x68);
        return new FaceFile(b);
    }

    [Fact]
    public async Task TwoInstallsInOneSessionAndBrokenTransferIsNotRepeated()
    {
        var band = new FakeBand(Key); var link = Link(band);
        var inst = new WatchfaceInstaller { WaitForInstallStatusMs = 10 };
        bool sending = false;
        Func<int, Task<bool>> install = size => { sending = false; return link.RunAsync(Key, async (s, reused) =>
        {
            await link.ProbeAsync(s, reused);
            return await inst.InstallOpenAsync(Face(size), s, p => { if (p.Phase == Phase.Uploading) sending = true; });
        }, () => !sending); };
        Assert.False(await install(9000));
        Assert.False(await install(60000));
        Assert.Equal(1, band.Opens);
        band.StallAfterParts = band.FileParts + 1;
        await Assert.ThrowsAsync<BandException>(() => install(60000));
        Assert.Equal(3, band.Commands.Count(x => x == "22/0"));
    }

    /// <summary>Рішення автора: Serial Port лише для Band 11, Band 10 — тільки BLE</summary>
    [Theory]
    [InlineData("Xiaomi Smart Band 11 4A85", true)]
    [InlineData("Xiaomi Smart Band 11", true)]
    [InlineData("Xiaomi Smart Band 10 E3B4", false)]
    [InlineData("Xiaomi Smart Band 10 1111", false)]
    [InlineData("Xiaomi Smart Band 9 Pro", false)]
    [InlineData("Band", false)]
    [InlineData(null, false)]
    public void OnlyBand11UsesSerialPort(string name, bool serial) => Assert.Equal(serial, BandRoute.Serial(name));

    /// <summary>Перед закриттям каналу сесія завершується, і наступна дія входить заново</summary>
    [Fact]
    public async Task GoodbyeClosesSession()
    {
        var band = new FakeBand(Key); var link = Link(band);
        await Faces(link);
        await link.GoodbyeAsync();
        Assert.False(link.Busy);
        await Faces(link);
        Assert.Equal(2, band.Opens);
    }

    /// <summary>Band 11: сесія лишається відкритою й без дій, а «сесію завершено» браслет не отримує навіть під час виходу</summary>
    [Fact]
    public async Task KeepOpenNeverSendsClose()
    {
        var band = new FakeBand(Key);
        var link = new BandLink(() => new BandSession(band, new SessionConfig { KeepOpen = true, CommandTimeoutMs = 400 }), s => band.Session = s, (s, k) => s.AuthenticateAsync(k)) { IdleMs = 50, AfterAuthMs = 50 };
        await Faces(link);
        await Task.Delay(200);
        await Faces(link);
        Assert.Equal(1, band.Opens);
        await link.GoodbyeAsync();
        Assert.Equal(0, band.Closes);
        await Faces(link);
        Assert.Equal(2, band.Opens);
    }

    sealed class FakePort : IBandPort
    {
        public int Opens, Closes, Fail; public readonly List<bool> Answers = new List<bool>();
        public Task OpenAsync() { Opens++; if (Fail > 0) { Fail--; throw new BandException(ErrorKind.NotConnected); } return Task.CompletedTask; }
        public Task CloseAsync() { Closes++; return Task.CompletedTask; }
        public void Answered(bool yes) => Answers.Add(yes);
    }

    static BandLink PortLink(FakeBand band, FakePort port, int pauseMs = 0) => new BandLink(
        () => new BandSession(band, new SessionConfig { KeepOpen = true, SessionOpenAttempts = 1, SessionOpenTimeoutMs = 200, CommandTimeoutMs = 400 }),
        s => band.Session = s, (s, k) => s.AuthenticateAsync(k)) { Port = () => port, PortIdleMs = 60, PortAfterAuthMs = pauseMs };

    /// <summary>Band 11: дії поспіль — одне відкриття каналу, далі він закривається сам, без зайвих команд</summary>
    [Fact]
    public async Task PortClosesRightAfterActions()
    {
        var band = new FakeBand(Key); var port = new FakePort(); var link = PortLink(band, port);
        await Faces(link);
        await Activate(link, "2");
        Assert.Equal(1, port.Opens);
        await Task.Delay(300);
        Assert.Equal(1, port.Closes);
        Assert.Equal(0, band.Closes);
        Assert.Equal(new[] { "1/26", "1/27", "4/0", "4/1" }, band.Commands);
        await Faces(link);
        Assert.Equal(2, port.Opens);
        Assert.Equal(2, band.Opens);
    }

    /// <summary>Картинка вже збережена на браслеті: вдруге не передається, хоч застосунок відкривається повільно
    /// (запізніла відповідь «відкрито» — не «картинки немає») і показує її не одразу</summary>
    [Theory]
    [InlineData(700, 60, false)]
    [InlineData(0, 300, false)]
    [InlineData(0, 300, true)]
    public async Task SavedPreviewIsNotSentAgain(int startMs, int showMs, bool open)
    {
        var band = new FakeBand(Key); band.Rpk[BandLink.PreviewAppId] = 6; var link = Link(band); link.PreviewPingMs = 100;
        await link.ShowPreviewAsync(new byte[3000], "a", Key);
        if (open) await link.ShowPreviewAsync(new byte[2000], "b", Key); else await link.ClosePreviewAsync(Key);
        int sent = band.Previews.Count, launches = band.Launches;
        band.AppStartMs = startMs; band.ShowDelayMs = showMs;
        await link.ShowPreviewAsync(new byte[3000], "a", Key);
        await Task.Delay(400);
        Assert.Equal(sent, band.Previews.Count);
        Assert.Equal(launches + (open ? 0 : 1), band.Launches);
    }

    /// <summary>Band 11: після входу пауза, і лише тоді перша команда; у вже відкритому каналі паузи немає</summary>
    [Fact]
    public async Task PortWaitsAfterLogin()
    {
        var band = new FakeBand(Key); var port = new FakePort(); var link = PortLink(band, port, 400);
        var first = Faces(link);
        await Task.Delay(200);
        Assert.Equal(new[] { "1/26", "1/27" }, band.Commands);
        await first;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await Faces(link);
        Assert.True(clock.ElapsedMilliseconds < 300);
        Assert.Equal(1, port.Opens);
    }

    /// <summary>Band 11: канал відкривається лише на команду, а застосунок на браслеті лишається відкритим між сеансами</summary>
    [Fact]
    public async Task PreviewStaysWithoutPort()
    {
        var band = new FakeBand(Key); band.Rpk[BandLink.PreviewAppId] = 6; var port = new FakePort(); var link = PortLink(band, port);
        var a = new byte[] { 1, 2, 3 }; var b = new byte[] { 4, 5, 6 };
        await link.ShowPreviewAsync(a, "a", Key);
        await Task.Delay(300);
        Assert.Equal(1, port.Closes);
        Assert.True(band.AppRunning); Assert.Equal(1, band.Holds); Assert.True(link.PreviewLeft);
        await link.ShowPreviewAsync(b, "b", Key);
        await Task.Delay(300);
        Assert.Equal(new[] { a, b }, band.Previews);
        Assert.Equal(1, band.Commands.Count(x => x == "20/4"));   // удруге застосунок не запускаємо
        Assert.Equal(2, port.Closes); Assert.Equal(2, band.Holds);
        Assert.True(await link.KeepPreviewAsync(Key));
        Assert.Equal(3, band.Holds);
        await Task.Delay(300);
        await link.ClosePreviewAsync(Key);
        Assert.False(band.AppRunning); Assert.False(link.PreviewLeft);
        await Task.Delay(300);
        Assert.Equal(port.Opens, port.Closes);
        Assert.Equal(4, port.Opens);
        await link.ClosePreviewAsync(Key);   // закривати вже нічого: канал не чіпаємо
        Assert.Equal(4, port.Opens);
    }

    /// <summary>Один виклик на дію, як у Band Link: негайний повторний виклик вішає Bluetooth браслета. Далі пробує наступна дія</summary>
    [Fact]
    public async Task PortIsCalledOncePerAction()
    {
        var band = new FakeBand(Key); var port = new FakePort { Fail = 1 }; var link = PortLink(band, port);
        await Assert.ThrowsAsync<BandException>(() => Faces(link));
        Assert.Equal(1, port.Opens);
        Assert.Equal(new[] { false }, port.Answers);
        await Faces(link);
        Assert.Equal(2, port.Opens);
        Assert.Equal(new[] { false, true }, port.Answers);
        // канал відкрився, а команда лишилася без відповіді: теж без повторного виклику
        await link.GoodbyeAsync();
        await Assert.ThrowsAsync<BandException>(() => link.RunAsync<bool>(Key, (s, r) => throw new BandException(ErrorKind.Timeout)));
        Assert.Equal(3, port.Opens);
        Assert.Equal(port.Opens, port.Closes);
    }

    [Fact]
    public void SerialVersionReply()
    {
        Assert.Equal("BADCFE00C00300000000EF", BitConverter.ToString(SppVersion.Request()).Replace("-", ""));
        var reply = new byte[] { 1, 0xBA, 0xDC, 0xFE, 0, 0x40, 6, 0, 0, 0, 0, 2, 1, 0, 0xEF, 0xA5 };
        Assert.Equal(new byte[] { 2, 1, 0 }, SppVersion.Parse(reply));
        for (int n = 0; n < 15; n++) Assert.Null(SppVersion.Parse(reply.Take(n).ToArray()));
    }
}
