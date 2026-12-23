// SPDX-License-Identifier: MIT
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
    public int? StallAfterParts;
    public HashSet<string> Mute = new HashSet<string>();

    public FakeBand(byte[] key) { _key = key; }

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
            if (code == 1) { Opens++; Forgot = false; _seq = 0; _keys = null; Send(new Frame(FrameType.Session, 0, new SessionControl(2).Payload)); }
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
            return;
        }
        var c = new Command(p.Opcode == DataOpcode.Encrypted ? BandCrypto.AesCtr(_keys.EncryptionKey, _keys.EncryptionKey, p.Body) : p.Body);
        Commands.Add(c.Name);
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
}
