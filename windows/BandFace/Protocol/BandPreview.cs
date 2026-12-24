// SPDX-License-Identifier: MIT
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
        /// <param name="animation">ім'я анімації цього ж циферблата: якщо вона вже є на браслеті, картинка не потрібна (результат — true)</param>
        /// <param name="more">далі буде анімація: браслет лишає кільце завантаження</param>
        public async Task<bool> RunAsync(byte[] data, string key, bool open, bool gif = false, string animation = null, bool more = false)
        {
            bool alive = false;
            if (open)
            {
                // ключ сам є перевіркою, що застосунок відкритий; без ключа — коротке запитання
                var saved = await AskSavedAsync(key, animation, more).ConfigureAwait(false);
                if (saved == Saved.Picture || saved == Saved.Animation) return saved == Saved.Animation;
                alive = saved == Saved.Missing;
            }
            Check();
            if (!alive)
            {
                await LaunchAsync().ConfigureAwait(false);
                Check();
                if (key != null || animation != null)
                {
                    var saved = await AskSavedAsync(key, animation, more).ConfigureAwait(false);
                    if (saved == Saved.Picture || saved == Saved.Animation) return saved == Saved.Animation;
                    Check();
                }
            }
            var messages = Messages(data, Number, key, gif, more).Select(m => Command.MessageToApp(App, m)).ToList();
            // анімація в кільканадцять разів більша за картинку: вдруге її не передаємо
            for (int attempt = 0; attempt < (gif ? 1 : 2); attempt++)
            {
                // вже надіслані частини браслет допрацьовує навіть після переривання: для довгої анімації їх менше, щоб наступний циферблат не чекав
                if (!await Session.SendWindowAsync(messages, gif ? 2 : 3, 1500, IsCurrent).ConfigureAwait(false)) throw new PreviewException(PreviewFailure.Superseded);
                var r = await AnswerAsync(gif ? ImageWaitMs * 5 / 2 : ImageWaitMs, "ce").ConfigureAwait(false);
                if (r != null && r[0] == 'c') return gif;
                Check();
                if (r == null) break;   // «e…» — картинка зіпсувалась у дорозі: ще раз
            }
            throw new PreviewException(PreviewFailure.NotShown);
        }

        enum Saved { Silent, Missing, Picture, Animation }

        /// <summary>Чи є на браслеті анімація, а якщо ні — картинка; що є, те він одразу й показує</summary>
        async Task<Saved> AskSavedAsync(string key, string animation, bool more)
        {
            var questions = new List<KeyValuePair<string, Saved>>();
            if (animation != null) questions.Add(new KeyValuePair<string, Saved>("S" + Number + ":" + animation, Saved.Animation));
            if (key != null) questions.Add(new KeyValuePair<string, Saved>("S" + Number + ":" + key + (more ? ":1" : ""), Saved.Picture));
            if (questions.Count == 0) questions.Add(new KeyValuePair<string, Saved>("P0:", Saved.Picture));
            foreach (var q in questions)
            {
                await SayAsync(q.Key).ConfigureAwait(false);
                var a = await AnswerAsync(PingWaitMs, "cmep").ConfigureAwait(false);
                if (a == null) return Saved.Silent;
                if (a[0] == 'c') return q.Value;
                Check();
            }
            return Saved.Missing;
        }

        void Check() { if (!IsCurrent()) throw new PreviewException(PreviewFailure.Superseded); }
        Task SayAsync(string text) => Session.SendAsync(Command.MessageToApp(App, text));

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

        /// <summary>Відповідь саме про цю картинку: «c&lt;n&gt;», «m&lt;n&gt;», «e&lt;n&gt;:…», а на «P0:» — «p0:…»</summary>
        async Task<string> AnswerAsync(int timeoutMs, string kinds)
        {
            int end = Environment.TickCount + timeoutMs, left;
            while ((left = unchecked(end - Environment.TickCount)) > 0)
            {
                var text = await NextAsync(left).ConfigureAwait(false);
                if (string.IsNullOrEmpty(text)) { if (text == null) return null; continue; }
                var id = text.Substring(1).Split(':')[0];
                if (kinds.IndexOf(text[0]) >= 0 && (id == Number.ToString() || text.StartsWith("p0:", StringComparison.Ordinal))) return text;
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

        public static List<string> Messages(byte[] data, int number, string key, bool gif = false, bool more = false)
        {
            const int step = (MessageSize - 16) / 4 * 3;
            var all = new List<string> { "I" + number + (gif ? ":gif:" : ":jpg:") + data.Length + (key != null || more ? ":" + key : "") + (more ? ":1" : "") };
            for (int at = 0; at < data.Length; at += step)
                all.Add("D" + at + ":" + Convert.ToBase64String(data, at, Math.Min(step, data.Length - at)));
            return all;
        }
    }

    public sealed partial class BandLink
    {
        public const string PreviewAppId = "com.bandface.preview";
        public int PreviewPingMs = 1200, PreviewLaunchMs = 4000, PreviewImageMs = 6000;

        RpkInfo _previewApp;
        volatile bool _previewOpen, _previewShowing;
        int _previewTurn, _previewNumber;

        /// <summary>Кинути картинку, що передається зараз (вибрали інший циферблат або почалася дія користувача)</summary>
        public void CancelPreview() => Interlocked.Increment(ref _previewTurn);

        /// <summary>Застосунок перевстановили чи видалили: його дані треба прочитати знову</summary>
        public void ForgetPreviewApp() { _previewApp = null; _previewOpen = false; }

        /// <summary>Показує JPEG (розмір екрана браслета). Повертається, коли браслет підтвердив, що картинку видно.</summary>
        /// <param name="animation">як у PreviewShow; результат true — на браслеті вже була анімація, і видно її</param>
        public Task<bool> ShowPreviewAsync(byte[] jpeg, string key, byte[] authKey, string animation = null, bool more = false) =>
            ShowAsync(authKey, (show, open) => show.RunAsync(jpeg, key, open, false, animation, more));

        /// <summary>Замінює показану картинку анімацією (GIF розміру екрана браслета)</summary>
        public Task<bool> ShowAnimationAsync(byte[] gif, string key, byte[] authKey) =>
            ShowAsync(authKey, (show, open) => show.RunAsync(gif, key, open, true));

        /// <summary>Анімації не буде: прибрати кільце завантаження</summary>
        public Task SkipAnimationAsync() => TellAsync("F");

        Task<bool> ShowAsync(byte[] authKey, Func<PreviewShow, bool, Task<bool>> body)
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
                    PingWaitMs = PreviewPingMs, LaunchWaitMs = PreviewLaunchMs, ImageWaitMs = PreviewImageMs,
                };
                _previewShowing = true;
                bool moving;
                try { moving = await body(show, open).ConfigureAwait(false); }
                catch (PreviewException) { _previewOpen = true; throw; }   // застосунок відкрито (або міг відкритися), лише картинку не показано
                finally { _previewShowing = false; }
                _previewOpen = true;
                return moving;
            }, null, true);
        }

        /// <summary>Циферблат ще відкрито на комп'ютері. Нової сесії не відкриває: false — сесії вже немає, застосунок закриється сам.</summary>
        public Task<bool> KeepPreviewAsync(byte[] authKey) => TellAsync("K");

        /// <summary>Закрити застосунок на браслеті. Без сесії він закриється сам після тиші (SILENCE у tools/preview_app).</summary>
        public async Task ClosePreviewAsync(byte[] authKey)
        {
            await HidePreviewNowAsync().ConfigureAwait(false);
            await TellAsync("X").ConfigureAwait(false);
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

        /// <summary>Разом із сесією закриваємо й застосунок: інакше картинка висіла б ще кілька секунд</summary>
        async Task EndPreviewAsync(BandSession s)
        {
            if (!_previewOpen || _previewApp == null || s.State != SessionState.Authenticated) return;
            _previewOpen = false;
            try { await s.SendAsync(Command.MessageToApp(_previewApp, "X")).ConfigureAwait(false); } catch (Exception) { }
        }
    }
}
