// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace BandFace.Protocol
{
    /// <summary>Параметри з відповіді браслета на відкриття сесії (TLV: версія, макс. кадр, вікно, тайм-аут). Лише журнал.</summary>
    public sealed class OpenResponseInfo
    {
        public string Version; public int? MaxFrameSize, Window, TimeoutMs;

        public OpenResponseInfo(SessionControl c)
        {
            byte[] Get(int key) { foreach (var p in c.Parameters) if (p.Key == key) return p.Value; return null; }
            int? Num(int key) { var v = Get(key); return v != null && v.Length >= 2 ? v[0] | (v[1] << 8) : (int?)null; }
            var ver = Get(1);
            Version = ver == null ? null : string.Join(".", ver.Select(b => b.ToString(CultureInfo.InvariantCulture)));
            MaxFrameSize = Num(2); Window = Num(3); TimeoutMs = Num(4);
        }

        static string F(object v) => v == null ? "?" : Convert.ToString(v, CultureInfo.InvariantCulture);

        public override string ToString() =>
            "version " + (Version ?? "?") + ", maxFrameSize " + F(MaxFrameSize) + ", window " + F(Window) + ", timeoutMs " + F(TimeoutMs);
    }

    /// <summary>Статистика передачі файлу каналом 2.</summary>
    public sealed class FileTransferStats
    {
        public int Parts, Bytes, ChunkSize, DurationMs, Resends;
        /// <summary>Інтервали між підтвердженнями браслета, мс.</summary>
        public List<int> AckIntervalsMs = new List<int>();

        public double KbPerSecond => DurationMs > 0 ? Bytes / 1024.0 / (DurationMs / 1000.0) : 0;
        public double PartsPerSecond => DurationMs > 0 ? Parts / (DurationMs / 1000.0) : 0;

        public override string ToString()
        {
            var ci = CultureInfo.InvariantCulture;
            string range = AckIntervalsMs.Count == 0 ? "-" :
                AckIntervalsMs.Min() + "/" + (int)AckIntervalsMs.Average() + "/" + AckIntervalsMs.Max();
            return "file: " + Parts + " parts, " + Bytes + " B, chunk " + ChunkSize + ", " + DurationMs + " ms, "
                + PartsPerSecond.ToString("0.0", ci) + " parts/s, " + KbPerSecond.ToString("0.0", ci) + " KB/s"
                + ", ack interval ms min/avg/max " + range + " (" + AckIntervalsMs.Count + " acks), resends " + Resends;
        }
    }

    /// <summary>Таймінги етапів сценарію.</summary>
    public sealed class InstallTimings
    {
        public List<KeyValuePair<string, int>> Phases = new List<KeyValuePair<string, int>>();
        public int TotalMs;
        public FileTransferStats Transfer;

        public int Ms(string name)
        {
            foreach (var p in Phases) if (p.Key == name) return p.Value;
            return 0;
        }

        /// <summary>«open Y, auth Z, upload W мс (N КБ/с), total T» (без gatt: його знає лише BLE-рівень).</summary>
        public string SummaryLine(int? gattMs = null)
        {
            int upload = Ms("22/0") + Ms("transfer");
            string s = (gattMs.HasValue ? "gatt " + gattMs.Value + " мс, " : "")
                + "open " + Ms("open") + " мс, auth " + Ms("auth") + " мс, upload " + upload + " мс";
            if (Transfer != null) s += " (" + (int)Math.Round(Transfer.KbPerSecond) + " КБ/с)";
            return s + ", total " + TotalMs + " мс";
        }

        public string DetailLine() =>
            "timing: " + string.Join(", ", Phases.Select(p => p.Key + " " + p.Value + " мс")) + ", total " + TotalMs + " мс";
    }

    /// <summary>Накопичує таймінги етапів (використовується послідовно в одному сценарії).</summary>
    public sealed class PhaseLog
    {
        readonly Stopwatch _total = Stopwatch.StartNew();
        readonly List<KeyValuePair<string, int>> _phases = new List<KeyValuePair<string, int>>();
        public FileTransferStats Transfer;

        public async Task<T> Measure<T>(string name, Func<Task<T>> body)
        {
            var sw = Stopwatch.StartNew();
            try { return await body().ConfigureAwait(false); }
            finally { _phases.Add(new KeyValuePair<string, int>(name, (int)sw.ElapsedMilliseconds)); }
        }

        public async Task Measure(string name, Func<Task> body)
        {
            var sw = Stopwatch.StartNew();
            try { await body().ConfigureAwait(false); }
            finally { _phases.Add(new KeyValuePair<string, int>(name, (int)sw.ElapsedMilliseconds)); }
        }

        public void Add(string name, Stopwatch since) => _phases.Add(new KeyValuePair<string, int>(name, (int)since.ElapsedMilliseconds));

        public InstallTimings Finish() => new InstallTimings { Phases = _phases.ToList(), TotalMs = (int)_total.ElapsedMilliseconds, Transfer = Transfer };
    }
}
