// SPDX-License-Identifier: LicenseRef-BandFace
// Превʼю циферблата на екрані браслета через наш міні-застосунок (порт BandPreview.swift). Показ іде у спільній сесії
// BandLink як фонова дія: будь-яка дія користувача перериває передачу картинки між повідомленнями.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace BandFace.Protocol
{
    public enum PreviewFailure
    {
        /// <summary>Передачу перервала інша дія</summary>
        Superseded,
        /// <summary>Застосунку на браслеті немає</summary>
        NotInstalled,
        /// <summary>Застосунок не відкрився або не підтвердив показ</summary>
        NotShown,
    }

    public sealed class PreviewException : Exception
    {
        public PreviewFailure Failure { get; }
        public PreviewException(PreviewFailure f) : base("preview " + f) { Failure = f; }
    }

    /// <summary>Один показ у відкритій сесії</summary>
    sealed class PreviewShow
    {
        /// <summary>Найбільше перевірене повідомлення, байтів (Band 11, 23 грудня)</summary>
        const int MessageSize = 4096;

        public BandSession Session; public RpkInfo App; public int Number; public Func<bool> IsCurrent;
        public int PingWaitMs = 1200, LaunchWaitMs = 4000, ImageWaitMs = 6000;

        /// <param name="key">ім'я, під яким картинка лишається на браслеті на наступні рази (null — не зберігати)</param>
        /// <param name="open">застосунок, найімовірніше, вже відкрито</param>
        public async Task RunAsync(byte[] picture, string key, bool open)
        {
            bool alive = false;
            if (open)
            {
                // разом із ключем питаємо, чи застосунок відкритий: на це він відповідає одразу, навіть коли ще готує картинку
                if (key != null) await SayAsync("S" + Number + ":" + key).ConfigureAwait(false);
                await SayAsync("P" + Number + ":").ConfigureAwait(false);
                var a = await AnswerAsync(PingWaitMs, "cmep").ConfigureAwait(false);
                if (a != null && a[0] == 'p' && key != null) a = await SavedAsync(key, false).ConfigureAwait(false);
                if (a != null) { if (a[0] == 'c') return; alive = true; }
            }
            Check();
            if (!alive)
            {
                await LaunchAsync().ConfigureAwait(false);
                Check();
                if (key != null)
                {
                    var a = await SavedAsync(key, true).ConfigureAwait(false);
                    if (a != null && a[0] == 'c') return;
                    Check();
                }
            }
            var messages = Messages(picture, Number, key).Select(m => Command.MessageToApp(App, m)).ToList();
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (!await Session.SendWindowAsync(messages, 3, 1500, IsCurrent).ConfigureAwait(false)) throw new PreviewException(PreviewFailure.Superseded);
                var r = await AnswerAsync(ImageWaitMs, "ce").ConfigureAwait(false);
                if (r != null && r[0] == 'c') return;
                Check();
                if (r == null) break;   // «e…» — картинка зіпсувалась у дорозі: ще раз
            }
            throw new PreviewException(PreviewFailure.NotShown);
        }

        /// <summary>Чи є картинка на браслеті: «c…» — уже видно, «m…» — немає, «e…» — зіпсована. Застосунок відкритий, тож мовчання
        /// ще не означає, що картинки немає: питаємо знову, а не передаємо її вдруге. null — так і не відповів</summary>
        async Task<string> SavedAsync(string key, bool ask)
        {
            for (int i = 0; i < 4; i++, ask = true)
            {
                if (ask) await SayAsync("S" + Number + ":" + key).ConfigureAwait(false);
                var a = await AnswerAsync(PingWaitMs, "cme").ConfigureAwait(false);
                if (a != null) return a;
                Check();
            }
            return null;
        }

        void Check() { if (!IsCurrent()) throw new PreviewException(PreviewFailure.Superseded); }
        Task SayAsync(string text) => Session.SendAsync(Command.MessageToApp(App, text));

        /// <summary>Застосунок відкрито в попередньому сеансі: у новому спершу кажемо, що телефон на зв'язку</summary>
        public Task HelloAsync() { Session.ClearAppEvents(); return Session.SendAsync(Command.PhoneAppStatus(App)); }

        /// <summary>Далі канал закриється: застосунок лишається відкритим без зв'язку стільки секунд. Чекаємо, поки він підтвердить</summary>
        public async Task HoldAsync(int seconds)
        {
            await SayAsync("H" + seconds).ConfigureAwait(false);
            int end = Environment.TickCount + PingWaitMs, left;
            while ((left = unchecked(end - Environment.TickCount)) > 0)
            {
                var text = await NextAsync(left).ConfigureAwait(false);
                if (text == null || text.StartsWith("h", StringComparison.Ordinal)) return;
            }
        }

        /// <summary>Відкрити застосунок і дочекатися, поки він відповість</summary>
        async Task LaunchAsync()
        {
            Session.ClearAppEvents();
            await Session.SendAsync(Command.PhoneAppStatus(App)).ConfigureAwait(false);
            await Session.SendAsync(Command.LaunchApp(App)).ConfigureAwait(false);
            int end = Environment.TickCount + LaunchWaitMs;
            while (unchecked(end - Environment.TickCount) > 0)
            {
                if (await NextAsync(500).ConfigureAwait(false) != null) return;
                Check();
                await Session.SendAsync(Command.PhoneAppStatus(App)).ConfigureAwait(false);
                await SayAsync("P0:").ConfigureAwait(false);
            }
            throw new PreviewException(PreviewFailure.NotShown);
        }

        /// <summary>Відповідь саме про цю картинку: «c&lt;n&gt;», «m&lt;n&gt;», «e&lt;n&gt;:…», «p&lt;n&gt;:…»</summary>
        async Task<string> AnswerAsync(int timeoutMs, string kinds)
        {
            int end = Environment.TickCount + timeoutMs, left;
            while ((left = unchecked(end - Environment.TickCount)) > 0)
            {
                var text = await NextAsync(left).ConfigureAwait(false);
                if (string.IsNullOrEmpty(text)) { if (text == null) return null; continue; }
                var id = text.Substring(1).Split(':')[0];
                if (kinds.IndexOf(text[0]) >= 0 && id == Number.ToString()) return text;
            }
            return null;
        }

        /// <summary>Наступний текст застосунку; на запитання браслета про стан телефона відповідаємо «на звʼязку».
        /// Чекаємо короткими частками: показ скасували (закрили застосунок) — далі не чекаємо</summary>
        async Task<string> NextAsync(int timeoutMs)
        {
            int end = Environment.TickCount + timeoutMs, left;
            while ((left = unchecked(end - Environment.TickCount)) > 0)
            {
                var c = await Session.NextAppEventAsync(Math.Min(left, 200)).ConfigureAwait(false);
                if (c == null)
                {
                    if (Session.State != SessionState.Authenticated || !IsCurrent()) return null;
                    continue;
                }
                var text = c.TextFromApp(App.Id);
                if (text != null) return text;
                if (c.Matches(20, 6)) await Session.SendAsync(Command.PhoneAppStatus(App)).ConfigureAwait(false);
            }
            return null;
        }

        public static List<string> Messages(byte[] picture, int number, string key)
        {
            const int step = (MessageSize - 16) / 4 * 3;
            var all = new List<string> { "I" + number + (picture.Length > 0 && picture[0] == 0x89 ? ":png:" : ":jpg:") + picture.Length + (key != null ? ":" + key : "") };
            for (int at = 0; at < picture.Length; at += step)
                all.Add("D" + at + ":" + Convert.ToBase64String(picture, at, Math.Min(step, picture.Length - at)));
            return all;
        }
    }

    public sealed partial class BandLink
    {
        public const string PreviewAppId = "com.bandface.preview";
        /// <summary>Band 11: стільки секунд превʼю світиться без зв'язку, далі застосунок на браслеті закривається сам</summary>
        public const int PreviewHoldSeconds = 60;
        /// <summary>Канал відкривається лише на команду, тож превʼю лишається на браслеті без зв'язку</summary>
        public bool PreviewWithoutLink => Port?.Invoke() != null;
        /// <summary>Превʼю лишилося на браслеті, а канал закрито</summary>
        public bool PreviewLeft => _previewOpen && PreviewWithoutLink;

        public int PreviewPingMs = 1200, PreviewLaunchMs = 4000, PreviewImageMs = 6000;

        RpkInfo _previewApp;
        volatile bool _previewOpen, _previewShowing;
        /// <summary>Застосунок на браслеті може відповісти не одразу: дожовує кинуту передачу</summary>
        volatile bool _previewBusy;
        int _previewTurn, _previewNumber;

        /// <summary>Кинути картинку, що передається зараз (вибрали інший циферблат або почалася дія користувача)</summary>
        public void CancelPreview() => Interlocked.Increment(ref _previewTurn);

        /// <summary>Застосунок перевстановили чи видалили: його дані треба прочитати знову</summary>
        public void ForgetPreviewApp() { _previewApp = null; _previewOpen = false; }

        /// <summary>Показує PNG чи JPEG (розмір екрана браслета). Повертається, коли браслет підтвердив, що картинку видно.</summary>
        public Task ShowPreviewAsync(byte[] picture, string key, byte[] authKey)
        {
            int turn = Volatile.Read(ref _previewTurn);
            return RunAsync(authKey, async (session, reused) =>
            {
                if (turn != Volatile.Read(ref _previewTurn)) throw new PreviewException(PreviewFailure.Superseded);
                if (_previewApp == null)
                    _previewApp = (await new RpkOperations(session).ListAsync().ConfigureAwait(false)).FirstOrDefault(x => x.Id == PreviewAppId);
                if (_previewApp == null) throw new PreviewException(PreviewFailure.NotInstalled);
                bool open = _previewOpen;
                _previewOpen = false;
                var show = new PreviewShow
                {
                    Session = session, App = _previewApp, Number = ++_previewNumber, IsCurrent = () => turn == Volatile.Read(ref _previewTurn),
                    // мовчання зайнятого застосунку — не привід відкривати його вдруге: це довго, і від цього гасне екран
                    PingWaitMs = _previewBusy ? PreviewPingMs * 4 : PreviewPingMs, LaunchWaitMs = PreviewLaunchMs, ImageWaitMs = PreviewImageMs,
                };
                _previewShowing = true;
                try
                {
                    if (open && _open != null) await show.HelloAsync().ConfigureAwait(false);
                    await show.RunAsync(picture, key, open).ConfigureAwait(false);
                    if (_open != null) await show.HoldAsync(PreviewHoldSeconds).ConfigureAwait(false);
                }
                catch (PreviewException e) { _previewOpen = true; if (e.Failure == PreviewFailure.Superseded) _previewBusy = true; else if (_open != null) _previewApp = null; throw; }   // застосунок відкрито (або міг відкритися), лише картинку не показано
                finally { _previewShowing = false; }
                _previewOpen = true;
                _previewBusy = false;
                return true;
            }, null, true);
        }

        /// <summary>Циферблат ще відкрито на комп'ютері. Нової сесії не відкриває: false — сесії вже немає, застосунок закриється сам.</summary>
        public Task<bool> KeepPreviewAsync(byte[] authKey) => PreviewWithoutLink ? TellOnceAsync(authKey, "H" + PreviewHoldSeconds) : TellAsync("K");

        /// <summary>Band 11: коротко відкрити канал лише заради однієї команди застосунку</summary>
        async Task<bool> TellOnceAsync(byte[] authKey, string text)
        {
            if (!_previewOpen || _previewApp == null) return false;
            try
            {
                return await RunAsync(authKey, async (session, reused) =>
                {
                    var app = _previewApp;
                    if (!_previewOpen || app == null) return false;
                    if (!reused) await session.SendAsync(Command.PhoneAppStatus(app)).ConfigureAwait(false);
                    await session.SendAsync(Command.MessageToApp(app, text)).ConfigureAwait(false);
                    if (text == "X") _previewOpen = false;
                    return true;
                }, null, true).ConfigureAwait(false);
            }
            catch (Exception) { return false; }   // браслет не відповів: застосунок закриється сам
            finally { if (text == "X") _previewOpen = false; }
        }

        /// <summary>Закрити застосунок на браслеті. Без сесії він закриється сам після тиші (SILENCE у tools/preview_app).</summary>
        public async Task ClosePreviewAsync(byte[] authKey)
        {
            await HidePreviewNowAsync().ConfigureAwait(false);
            if (PreviewWithoutLink) await TellOnceAsync(authKey, "X").ConfigureAwait(false); else await TellAsync("X").ConfigureAwait(false);
        }

        /// <summary>Прибрати превʼю з браслета негайно, не чекаючи, поки закінчиться поточна дія</summary>
        public async Task HidePreviewNowAsync()
        {
            CancelPreview();
            var app = _previewApp; var s = _session;
            if (!_previewOpen && !_previewShowing || app == null || s == null || !Ready()) return;
            _previewOpen = false;
            try { await s.SendAsync(Command.MessageToApp(app, "X")).ConfigureAwait(false); } catch (Exception) { }
        }

        async Task<bool> TellAsync(string text)
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            Interlocked.Increment(ref _use);
            try
            {
                if (!_previewOpen || _previewApp == null || !Ready()) return false;
                if (text == "X") _previewOpen = false;
                await _session.SendAsync(Command.MessageToApp(_previewApp, text)).ConfigureAwait(false);
                return true;
            }
            catch (Exception) { return false; }
            finally
            {
                int mine = Interlocked.Increment(ref _use);
                _gate.Release();
                if (_session != null) _ = CloseWhenIdleAsync(mine);
            }
        }

        /// <summary>Разом із сесією закриваємо й застосунок: інакше картинка висіла б ще кілька секунд.
        /// Канал на час дії (Band 11) — навпаки: картинка лишається, сеанс закінчився лише в нас</summary>
        async Task EndPreviewAsync(BandSession s)
        {
            if (_open != null || !_previewOpen || _previewApp == null || s.State != SessionState.Authenticated) return;
            _previewOpen = false;
            try { await s.SendAsync(Command.MessageToApp(_previewApp, "X")).ConfigureAwait(false); } catch (Exception) { }
        }
    }
}
