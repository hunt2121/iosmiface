// SPDX-License-Identifier: MIT
// Одна довга сесія на всі вікна й черга дій (те саме, що BandLink.swift в iOS). Вхід, шифрування й команди — ті самі,
// що в разових сесіях; тут лише те, коли сесія відкривається й закривається. Не вдалося у відкритій сесії — дія
// повторюється в новій; востаннє — з паузами, як раніше.
using System;
using System.Threading;
using System.Threading.Tasks;

namespace BandFace.Protocol
{
    public sealed partial class BandLink
    {
        /// <summary>Стільки часу без дій — і сесія закривається</summary>
        public int IdleMs = 30000;
        /// <summary>Довше мовчання у вже відкритій сесії означає, що сесії на браслеті вже немає</summary>
        public int ReusedTimeoutMs = 1000;
        public int FreshTimeoutMs = 4000;
        public int AfterAuthMs = 700, SlowAfterAuthMs = 3000, SlowPauseMs = 500;

        readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        readonly Func<BandSession> _make;
        readonly Action<BandSession> _current;
        readonly Func<BandSession, byte[], Task> _authenticate;
        BandSession _session;
        /// <summary>Ключ, який браслет прийняв востаннє</summary>
        byte[] _key;
        int _use;
        /// <summary>Номер браслета: дія, розпочата з попереднім, на новому не продовжується</summary>
        int _epoch, _runEpoch;

        /// <param name="make">нова сесія</param>
        /// <param name="current">сесія, якій передавати дані браслета (null — нікому)</param>
        /// <param name="authenticate">вхід ключем у щойно відкриту сесію</param>
        public BandLink(Func<BandSession> make, Action<BandSession> current, Func<BandSession, byte[], Task> authenticate)
        {
            _make = make; _current = current; _authenticate = authenticate;
        }

        /// <summary>Браслет не відповідає навіть на відкриття сесії: канал треба відкрити наново</summary>
        public event Action Silent;

        public bool Busy => _gate.CurrentCount == 0;

        public int Timeout(bool reused) => reused ? ReusedTimeoutMs : FreshTimeoutMs;

        public static bool IsLinkProblem(Exception e) => e is BandException b &&
            (b.Kind == ErrorKind.Timeout || b.Kind == ErrorKind.SessionNotOpen || b.Kind == ErrorKind.NotAuthenticated
             || b.Kind == ErrorKind.Cancelled || b.Kind == ErrorKind.Disconnected);

        /// <summary>Дія в сесії; другий аргумент body — чи сесія вже була відкрита. Дії виконуються по одній.
        /// Невдале відкриття сесії не повторюємо: перше спарювання чекає людину.</summary>
        /// <param name="background">дія не від людини: превʼю, що саме передається, не перериває</param>
        public async Task<T> RunAsync<T>(byte[] key, Func<BandSession, bool, Task<T>> body, Func<bool> canRetry = null, bool background = false)
        {
            int epoch = Volatile.Read(ref _epoch);
            if (!background) CancelPreview();
            // без ConfigureAwait(false): body торкається вікна
            await _gate.WaitAsync();
            if (epoch != Volatile.Read(ref _epoch)) { _gate.Release(); throw new BandException(ErrorKind.Disconnected); }
            _runEpoch = epoch;
            Interlocked.Increment(ref _use);
            try
            {
                Func<Exception, bool> again = e => epoch == Volatile.Read(ref _epoch) && IsLinkProblem(e) && (canRetry == null || canRetry());
                if (Ready())
                {
                    try { return await body(_session, true); }
                    catch (Exception e) when (again(e)) { }
                    Drop();
                }
                await OpenAsync(key, false);
                try { return await body(_session, false); }
                catch (Exception e) when (again(e)) { }
                await CloseSessionAsync();
                await OpenAsync(key, true);
                return await body(_session, false);
            }
            catch (PreviewException) { throw; }   // сесія справна: завадив лише застосунок або інша дія
            catch (Exception)
            {
                // невідомо, у якому стані браслет: наступна дія почне з чистої сесії
                await CloseSessionAsync();
                throw;
            }
            finally
            {
                int mine = Interlocked.Increment(ref _use);
                _gate.Release();
                if (_session != null) _ = CloseWhenIdleAsync(mine);
            }
        }

        async Task CloseWhenIdleAsync(int mine)
        {
            await Task.Delay(IdleMs).ConfigureAwait(false);
            if (Volatile.Read(ref _use) != mine) return;
            await _gate.WaitAsync().ConfigureAwait(false);
            try { if (_use == mine) await CloseSessionAsync().ConfigureAwait(false); }
            finally { _gate.Release(); }
        }

        /// <summary>Перед від'єднанням або виходом: попрощатися з браслетом (не довше ніж 2 с)</summary>
        public async Task GoodbyeAsync()
        {
            CancelPreview();
            if (!await _gate.WaitAsync(800).ConfigureAwait(false)) return;   // триває дія — просто закриваємо канал
            var t = CloseSessionAsync();
            _ = t.ContinueWith(x => _gate.Release(), TaskScheduler.Default);
            await Task.WhenAny(t, Task.Delay(1200)).ConfigureAwait(false);
        }

        /// <summary>З'єднання розірвано: сесії на браслеті вже немає</summary>
        public void ConnectionLost() => _session?.ConnectionLost();

        /// <summary>Підключаємося до іншого браслета або від'єдналися: ні ключ, ні незавершені дії попереднього до нового не належать</summary>
        public void Reset()
        {
            Interlocked.Increment(ref _epoch);
            _key = null;
            CancelPreview();
            ConnectionLost();
        }

        /// <summary>Перед довгою дією у відкритій сесії: чи браслет ще відповідає (інакше чекали б по 10 с на команду)</summary>
        public Task ProbeAsync(BandSession s, bool reused) =>
            reused ? s.CommandAsync(Command.BatteryRequest(), ReusedTimeoutMs) : Task.CompletedTask;

        /// <summary>Відкрита сесія спільна для всіх дій: браслет її вже прийняв, тож ключ удруге не звіряємо</summary>
        bool Ready() => _session != null && _session.State == SessionState.Authenticated && !_session.ClosedByBand
            && !_session.Disposed;

        /// <summary>Пауза перед повторним входом, якщо браслет відхилив ключ</summary>
        public int KeyRetryMs = 1500;

        /// <summary>Переданий ключ не підійшов — відкриваємо з тим, який браслет уже приймав. Відмова буває хибною: одразу після
        /// спарювання чи переходу з іншого браслета правильний ключ за мить підходить (Band 10, 24 грудня), тож пробуємо ще двічі</summary>
        async Task OpenAsync(byte[] key, bool slow)
        {
            var known = _key;
            for (int i = 1; ; i++)
            {
                try { await StartAsync(key, slow); return; }
                catch (BandException e) when (e.Kind == ErrorKind.AuthKeyMismatch)
                {
                    if (known != null && !Bytes.ConstantTimeEqual(known, key)) { await StartAsync(known, slow); return; }
                    if (i == 3) throw;
                }
                await Task.Delay(KeyRetryMs * i);
            }
        }

        async Task StartAsync(byte[] key, bool slow)
        {
            await CloseSessionAsync();
            if (_runEpoch != Volatile.Read(ref _epoch)) throw new BandException(ErrorKind.Disconnected);
            var s = _make();
            _session = s;
            _current(s);
            try { await s.OpenAsync(); }
            catch (BandException e) when (e.Kind == ErrorKind.SessionOpenFailed) { if (!s.Heard) Silent?.Invoke(); throw; }
            await _authenticate(s, key);
            _key = key;
            try { await s.CommandAsync(Command.AfterAuthMiFitness, slow ? SlowAfterAuthMs : AfterAuthMs); } catch (BandException) { }
            if (slow) await Task.Delay(SlowPauseMs);
        }

        async Task CloseSessionAsync()
        {
            var s = _session;
            if (s == null) return;
            await EndPreviewAsync(s).ConfigureAwait(false);
            try { await s.CloseAsync().ConfigureAwait(false); } catch (Exception) { }
            Drop();
        }

        void Drop()
        {
            var s = _session;
            _session = null;
            _previewApp = null; _previewOpen = false;
            _current(null);
            try { s?.Dispose(); } catch (Exception) { }
        }
    }
}
