// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace BandFace.Protocol
{
    public enum Phase { Connecting, Authenticating, RequestingInstall, RemovingOldVersion, Uploading, Activating, Closing, Done }

    public sealed class InstallProgress
    {
        public Phase Phase; public int Sent; public int Total; public bool AlreadyInstalled;
    }

    /// <summary>Сценарій: відкриття → автентифікація → 4/4 → 22/0 → файл → закриття.</summary>
    public sealed class WatchfaceInstaller
    {
        public string PhoneModel = "Windows";
        public string Region = "UK";
        /// <summary>Дані про телефон для автентифікації (null — старі типові).</summary>
        public byte[] PhoneInfo;
        /// <summary>Команди одразу після автентифікації, відповіді не обов'язкові.</summary>
        public System.Collections.Generic.List<byte[]> CommandsAfterAuth = new System.Collections.Generic.List<byte[]>();
        public int PauseAfterAuthMs = 500, PauseBeforeInstallMs = 300, WaitForInstallStatusMs = 1500;
        public int ActivationTimeoutMs = 4000, ActivationAttempts = 2;
        /// <summary>Якщо циферблат з таким ID уже є (навіть активний) — видалити його й встановити заново.
        /// Для активного спершу вмикається інший; після встановлення новий вмикається сам.</summary>
        public bool ReplaceExisting;

        // Експериментальні режими: за замовчуванням ВИМКНЕНО, поточна поведінка не змінюється.
        /// <summary>F. Низька затримка: перед 4/4 надіслати 2/67 з цим значенням (0/1/2); відповідь браслета — в журнал. null — вимкнено.</summary>
        public int? LowLatencyValue;
        /// <summary>D. Швидкий старт: без пауз після автентифікації й перед встановленням, 2/2 і 2/1 без очікування відповіді.</summary>
        public bool FastStart;
        /// <summary>G. Одна сесія на сценарій: якщо сесія вже відкрита й автентифікована, open і authenticate пропускаються.</summary>
        public bool ReuseOpenSession;
        /// <summary>Підсумок (таймінги етапів) після успішного встановлення.</summary>
        public Action<InstallTimings> OnSummary;

        enum Check { NeedsUpload, AlreadyInstalled, AlreadyActive }

        public async Task InstallAsync(FaceFile face, byte[] authKey, BandSession s, Action<InstallProgress> on, CancellationToken ct = default(CancellationToken))
        {
            var clock = new PhaseLog();
            bool reuse = ReuseOpenSession && s.State == SessionState.Authenticated;
            Action<Phase> ph = p => on?.Invoke(new InstallProgress { Phase = p });
            ph(Phase.Connecting);
            if (!reuse) await clock.Measure("open", () => s.OpenAsync()).ConfigureAwait(false);
            try
            {
                if (!reuse)
                {
                    ph(Phase.Authenticating);
                    await clock.Measure("auth", () => s.AuthenticateAsync(authKey, PhoneModel, Region, PhoneInfo)).ConfigureAwait(false);
                    foreach (var body in CommandsAfterAuth)
                    {
                        try { await s.CommandAsync(body, 3000).ConfigureAwait(false); } catch (BandException) { }
                    }
                }
                var info = Stopwatch.StartNew();
                if (FastStart)
                {
                    // 2/2 і 2/1 — без пауз і без очікування відповідей
                    try { await s.SendAsync(Command.DeviceInfoRequest()).ConfigureAwait(false); } catch (BandException) { }
                    try { await s.SendAsync(Command.BatteryRequest()).ConfigureAwait(false); } catch (BandException) { }
                }
                else
                {
                    await Task.Delay(PauseAfterAuthMs, ct).ConfigureAwait(false);
                    try { await s.CommandAsync(Command.DeviceInfoRequest()).ConfigureAwait(false); } catch (BandException) { }
                    try { await s.CommandAsync(Command.BatteryRequest()).ConfigureAwait(false); } catch (BandException) { }
                    await Task.Delay(PauseBeforeInstallMs, ct).ConfigureAwait(false);
                }
                clock.Add("2/2+2/1", info);

                if (LowLatencyValue.HasValue) await clock.Measure("lowlat", () => ProbeLowLatency(LowLatencyValue.Value, s)).ConfigureAwait(false);

                var check = await clock.Measure("4/4", () => RequestInstall(face, s, ph)).ConfigureAwait(false);
                if (check == Check.NeedsUpload)
                {
                    await Upload(face, s, on, ct, clock).ConfigureAwait(false);
                    await clock.Measure("4/5", async () =>
                    {
                        await s.WaitForAsync(Command.Watchface, 5, WaitForInstallStatusMs).ConfigureAwait(false);
                        var st = s.InstallStatus;
                        if (st.HasValue && st.Value != BandSession.InstalledStatus) throw new BandException(ErrorKind.InstallAborted, "", st.Value);
                    }).ConfigureAwait(false);
                }
                else if (check == Check.AlreadyInstalled)
                {
                    ph(Phase.Activating);
                    await Activate(face, s).ConfigureAwait(false);
                }
                ph(Phase.Closing);
                await clock.Measure("close", () => s.CloseAsync()).ConfigureAwait(false);
                var timings = clock.Finish();
                s.Note(timings.DetailLine());
                OnSummary?.Invoke(timings);
                on?.Invoke(new InstallProgress { Phase = Phase.Done, AlreadyInstalled = check != Check.NeedsUpload });
            }
            catch (Exception)
            {
                await s.CloseAsync().ConfigureAwait(false);
                s.Note("install failed: " + clock.Finish().DetailLine());
                throw;
            }
        }

        /// <summary>Експеримент F: 2/67 перед 4/4; відповідь у журнал, помилки не критичні.</summary>
        async Task ProbeLowLatency(int value, BandSession s)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                var r = await s.CommandAsync(Command.LowLatency(value), 1500).ConfigureAwait(false);
                s.Note("lowlat " + value + ": answered in " + sw.ElapsedMilliseconds + " ms, status " + (r.Root.Varint(100)?.ToString() ?? "-"));
            }
            catch (BandException e) when (e.Kind == ErrorKind.Timeout) { s.Note("lowlat " + value + ": no answer in 1500 ms"); }
            catch (Exception e) { s.Note("lowlat " + value + ": " + e.Message); }
        }

        async Task<Check> RequestInstall(FaceFile face, BandSession s, Action<Phase> ph)
        {
            ph(Phase.RequestingInstall);
            bool removed = false;
            while (true)
            {
                var r = await s.CommandAsync(Command.InstallRequest(face.Id, face.Size)).ConfigureAwait(false);
                long status = r.Root.VarintAt(6, 5) ?? 0;
                if (status == 0) return Check.NeedsUpload;
                if (status == 2 && !ReplaceExisting) return Check.AlreadyInstalled;
                if (removed) throw new BandException(ErrorKind.InstallRejected, "", status);
                var list = WatchfaceEntry.List(await s.CommandAsync(Command.WatchfaceListRequest()).ConfigureAwait(false));
                var old = list.FirstOrDefault(x => x.Id == face.Id);
                if (old == null)
                {
                    if (status == 2) return Check.AlreadyInstalled;
                    throw new BandException(ErrorKind.InstallRejected, "", status);
                }
                if (old.IsActive)
                {
                    if (!ReplaceExisting) return Check.AlreadyActive;
                    var other = list.FirstOrDefault(x => x.Id != face.Id);
                    if (other == null) return Check.AlreadyActive;
                    ph(Phase.RemovingOldVersion);
                    // активний видалити не можна: тимчасово вмикаємо інший
                    await s.CommandAsync(Command.ActivateWatchface(other.Id), ActivationTimeoutMs).ConfigureAwait(false);
                    await Task.Delay(500).ConfigureAwait(false);
                }
                else
                {
                    if (!old.CanDelete) throw new BandException(ErrorKind.InstallRejected, "", status);
                    ph(Phase.RemovingOldVersion);
                }
                await s.CommandAsync(Command.DeleteWatchface(face.Id)).ConfigureAwait(false);
                removed = true;
            }
        }

        async Task Activate(FaceFile face, BandSession s)
        {
            for (int a = 1; a <= Math.Max(ActivationAttempts, 1); a++)
            {
                try
                {
                    var r = await s.CommandAsync(Command.ActivateWatchface(face.Id), ActivationTimeoutMs).ConfigureAwait(false);
                    var res = r.Root.VarintAt(6, 4);
                    if (res.HasValue && res.Value != 1) throw new BandException(ErrorKind.ActivationFailed);
                    return;
                }
                catch (BandException e) when (e.Kind == ErrorKind.Timeout && a < ActivationAttempts) { }
            }
        }

        async Task Upload(FaceFile face, BandSession s, Action<InstallProgress> on, CancellationToken ct, PhaseLog clock)
        {
            var md5 = face.Md5;
            var resp = new UploadResponse(await clock.Measure("22/0", () => s.CommandAsync(Command.UploadRequest(md5, face.Size))).ConfigureAwait(false));
            if (resp.Status != 0) throw new BandException(ErrorKind.UploadRejected, "", resp.Status);
            if (resp.ChunkSize <= 4) throw new BandException(ErrorKind.MalformedResponse, "chunk size");
            var parts = FileTransfer.Parts(face.Data, md5, resp.ResumePosition, resp.ChunkSize);
            on?.Invoke(new InstallProgress { Phase = Phase.Uploading, Sent = 0, Total = parts.Count });
            clock.Transfer = await clock.Measure("transfer", () => s.SendFilePartsAsync(parts, (sent, total) =>
                on?.Invoke(new InstallProgress { Phase = Phase.Uploading, Sent = sent, Total = total }), ct)).ConfigureAwait(false);
        }
    }
}
