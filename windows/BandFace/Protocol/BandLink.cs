// SPDX-License-Identifier: MIT
// Одна довга сесія на всі вікна й черга дій (те саме, що BandLink.swift в iOS). Вхід, шифрування й команди — ті самі,
// що в разових сесіях; тут лише те, коли сесія відкривається й закривається. Не вдалося у відкритій сесії — дія
// повторюється в новій; востаннє — з паузами, як раніше.
using System;
using System.Threading;
using System.Threading.Tasks;

namespace BandFace.Protocol
{
    /// <summary>Канал, який відкривають лише на час дії (Band 11, Serial Port). У браслетів на BLE його немає</summary>
    public interface IBandPort
    {
        Task OpenAsync();
        Task CloseAsync();
        /// <summary>Чи відповів браслет на дію (false — після всіх спроб)</summary>
        void Answered(bool yes);
    }

    public sealed partial class BandLink
    {
        /// <summary>Стільки часу без дій — і сесія закривається</summary>
        public int IdleMs = 30000;
        /// <summary>Довше мовчання у вже відкритій сесії означає, що сесії на браслеті вже немає</summary>
        public int ReusedTimeoutMs = 1000;
        public int FreshTimeoutMs = 4000;
        public int AfterAuthMs = 700, SlowAfterAuthMs = 3000, SlowPauseMs = 500;

        /// <summary>Канал на час дії; null — з'єднання тримає BLE</summary>
        public Func<IBandPort> Port;
        /// <summary>Канал закривається одразу після дії; ця мить — щоб дії, що йдуть одна за одною, пройшли за одне відкриття</summary>
        public int PortIdleMs = 200;
        /// <summary>Пауза після входу перед першою командою, як у Band Link (там 1 с): після сеансу на 0,3 с браслет перестав відповідати (журнал 279)</summary>
        public int PortAfterAuthMs = 500;
        IBandPort _open;
        volatile bool _hold;

        /// <summary>Не закривати сесію й канал після дії: чекаємо, що браслет щось надішле сам. false — закрити, як завжди</summary>
        public void Hold(bool on)
        {
            _hold = on;
            if (!on && _session != null) _ = CloseWhenIdleAsync(Volatile.Read(ref _use));
        }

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

        public bool Busy => _gate.CurrentCount == 0;

        /// <summary>Канал відкрито на час дії: як Band Link, терпляче чекаємо відповіді, а не кидаємо канал і дзвонимо знову</summary>
        public int PortTimeoutMs = 10000;
        public int Timeout(bool reused) => _open != null ? PortTimeoutMs : reused ? ReusedTimeoutMs : FreshTimeoutMs;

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
                // Band 11: один виклик на дію, як у Band Link; негайний повторний виклик вішає Bluetooth браслета
                bool once = Port?.Invoke() != null;
                Func<Exception, bool> again = e => !once && epoch == Volatile.Read(ref _epoch) && IsLinkProblem(e) && (canRetry == null || canRetry());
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
                if (_session != null && (!_session.KeepOpen || _open != null)) _ = CloseWhenIdleAsync(mine);
            }
        }

        async Task CloseWhenIdleAsync(int mine)
        {
            await Task.Delay(_open != null ? PortIdleMs : IdleMs).ConfigureAwait(false);
            if (_hold || Volatile.Read(ref _use) != mine) return;
            await _gate.WaitAsync().ConfigureAwait(false);
            try { if (!_hold && _use == mine) await CloseSessionAsync().ConfigureAwait(false); }
            finally { _gate.Release(); }
        }

        /// <summary>Перед від'єднанням або виходом: дочекатися дії та завершити сесію (не довше ніж 2 с)</summary>
        public async Task GoodbyeAsync()
        {
            CancelPreview();
            if (!await _gate.WaitAsync(800).ConfigureAwait(false)) return;   // триває дія — просто закриваємо канал
            async Task Close() { try { await CloseSessionAsync().ConfigureAwait(false); } finally { _gate.Release(); } }
            await Task.WhenAny(Close(), Task.Delay(1200)).ConfigureAwait(false);
        }

        /// <summary>З'єднання розірвано: сесії на браслеті вже немає</summary>
        public void ConnectionLost() => _session?.ConnectionLost();

        /// <summary>Підключаємося до іншого браслета або від'єдналися: ні ключ, ні незавершені дії попереднього до нового не належать</summary>
        public void Reset()
        {
            Interlocked.Increment(ref _epoch);
            _key = null;
            _previewApp = null; _previewOpen = false;
            CancelPreview();
            ConnectionLost();
        }

        /// <summary>Перед довгою дією у відкритій сесії: чи браслет ще відповідає (інакше чекали б по 10 с на команду)</summary>
        public Task ProbeAsync(BandSession s, bool reused) =>
            reused && _open == null ? s.CommandAsync(Command.BatteryRequest(), ReusedTimeoutMs) : Task.CompletedTask;

        /// <summary>Відкрита сесія спільна для всіх дій: браслет її вже прийняв, тож ключ удруге не звіряємо</summary>
        bool Ready() => _session != null && _session.State == SessionState.Authenticated && !_session.ClosedByBand
            && !_session.Disposed;

        /// <summary>Переданий ключ не підійшов — відкриваємо з тим, який браслет уже приймав</summary>
        async Task OpenAsync(byte[] key, bool slow)
        {
            var known = _key;
            try { await StartAsync(key, slow); }
            catch (BandException e) when (e.Kind == ErrorKind.AuthKeyMismatch && known != null && !Bytes.ConstantTimeEqual(known, key))
            {
                await StartAsync(known, slow);
            }
        }

        async Task StartAsync(byte[] key, bool slow)
        {
            var port = Port?.Invoke();
            if (port == null) { await BeginAsync(key, slow, null); return; }
            try { await BeginAsync(key, false, port); }
            catch (BandException e) when (NoAnswer(e))
            {
                await CloseSessionAsync();
                if (_runEpoch == Volatile.Read(ref _epoch)) port.Answered(false);
                throw;
            }
            port.Answered(true);
        }

        static bool NoAnswer(BandException e) => e.Kind == ErrorKind.NotConnected || e.Kind == ErrorKind.SessionOpenFailed || e.Kind == ErrorKind.Disconnected;

        async Task BeginAsync(byte[] key, bool slow, IBandPort port)
        {
            await CloseSessionAsync();
            if (_runEpoch != Volatile.Read(ref _epoch)) throw new BandException(ErrorKind.Disconnected);
            if (port != null) { _open = port; await port.OpenAsync(); }
            var s = _make();
            _session = s;
            _current(s);
            await s.OpenAsync();
            await _authenticate(s, key);
            _key = key;
            if (port != null) { await Task.Delay(PortAfterAuthMs); return; }   // команду нижче Band 11 каналом Serial Port лишає без відповіді
            try { await s.CommandAsync(Command.AfterAuthMiFitness, slow ? SlowAfterAuthMs : AfterAuthMs); } catch (BandException) { }
            if (slow) await Task.Delay(SlowPauseMs);
        }

        async Task CloseSessionAsync()
        {
            var s = _session;
            if (s != null)
            {
                await EndPreviewAsync(s).ConfigureAwait(false);
                try { await s.CloseAsync().ConfigureAwait(false); } catch (Exception) { }
                Drop();
            }
            var port = _open; _open = null;
            if (port != null) try { await port.CloseAsync().ConfigureAwait(false); } catch (Exception) { }
        }

        void Drop()
        {
            var s = _session;
            _session = null;
            if (_open == null) { _previewApp = null; _previewOpen = false; }   // Band 11: застосунок лишається відкритим і між сеансами
            _current(null);
            try { s?.Dispose(); } catch (Exception) { }
        }
    }
}
