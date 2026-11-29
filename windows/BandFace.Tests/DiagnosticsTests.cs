using System.Collections.Generic;
using BandFace.Protocol;
using Xunit;

public class DiagnosticsTests
{
    static KeyValuePair<int, byte[]> Kv(int k, params byte[] v) => new KeyValuePair<int, byte[]>(k, v);

    [Fact]
    public void OpenResponseInfoParsesParameters()
    {
        var c = new SessionControl(SessionControl.OpenResponse, new List<KeyValuePair<int, byte[]>>
        {
            Kv(1, 3, 0, 65), Kv(2, 0x00, 0xFC), Kv(3, 0x20, 0x00), Kv(4, 0x10, 0x27),
        });
        var info = new OpenResponseInfo(c);
        Assert.Equal("3.0.65", info.Version);
        Assert.Equal(0xFC00, info.MaxFrameSize);
        Assert.Equal(32, info.Window);
        Assert.Equal(10000, info.TimeoutMs);
        Assert.Equal("version 3.0.65, maxFrameSize 64512, window 32, timeoutMs 10000", info.ToString());
    }

    [Fact]
    public void OpenResponseInfoWithMissingParameters() =>
        Assert.Equal("version ?, maxFrameSize ?, window ?, timeoutMs ?", new OpenResponseInfo(new SessionControl(SessionControl.OpenResponse)).ToString());

    [Fact]
    public void TransferStats()
    {
        var s = new FileTransferStats { Parts = 100, Bytes = 400 * 1024, ChunkSize = 4096, DurationMs = 2000, Resends = 1, AckIntervalsMs = new List<int> { 10, 30, 20 } };
        Assert.Equal(200, s.KbPerSecond, 3);
        Assert.Equal(50, s.PartsPerSecond, 3);
        Assert.Contains("ack interval ms min/avg/max 10/20/30", s.ToString());
        Assert.Contains("resends 1", s.ToString());
    }

    [Fact]
    public void SummaryLine()
    {
        var t = new InstallTimings
        {
            Phases = new List<KeyValuePair<string, int>>
            {
                new KeyValuePair<string, int>("open", 120), new KeyValuePair<string, int>("auth", 800), new KeyValuePair<string, int>("22/0", 50),
                new KeyValuePair<string, int>("transfer", 1000), new KeyValuePair<string, int>("close", 30),
            },
            TotalMs = 2300,
            Transfer = new FileTransferStats { Parts = 10, Bytes = 100 * 1024, ChunkSize = 4096, DurationMs = 1000 },
        };
        Assert.Equal("gatt 700 мс, open 120 мс, auth 800 мс, upload 1050 мс (100 КБ/с), total 2300 мс", t.SummaryLine(700));
        Assert.StartsWith("timing: open 120 мс, auth 800 мс", t.DetailLine());
        Assert.Equal("open 1 мс, auth 2 мс, upload 0 мс, total 5 мс",
            new InstallTimings { Phases = new List<KeyValuePair<string, int>> { new KeyValuePair<string, int>("open", 1), new KeyValuePair<string, int>("auth", 2) }, TotalMs = 5 }.SummaryLine());
    }

    [Fact]
    public void LowLatencyCommand()
    {
        var c = new Command(Command.LowLatency(2));
        Assert.Equal("2/67", c.Name);
        Assert.Equal(2, c.Root.VarintAt(4, 1));
    }

    [Fact]
    public async System.Threading.Tasks.Task PhaseLogMeasuresEvenOnError()
    {
        var log = new PhaseLog();
        await Assert.ThrowsAsync<System.InvalidOperationException>(() => log.Measure("x", () => System.Threading.Tasks.Task.FromException(new System.InvalidOperationException())));
        Assert.Single(log.Finish().Phases);
    }
}
