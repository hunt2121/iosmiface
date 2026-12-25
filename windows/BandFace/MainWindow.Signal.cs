// SPDX-License-Identifier: MIT
// Лампочка «Сигнал від браслета» зверху в налаштуваннях: кнопка в застосунку «BT тест» на браслеті надсилає команду,
// і лампочка на 5 с стає зеленою. Команда доходить лише відкритим каналом, тож поки видно налаштування, канал не закриваємо.
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Shapes;
using BandFace.Protocol;

namespace BandFace
{
    public partial class MainWindow
    {
        const string SignalAppId = "com.bandface.bttest";
        bool _listening, _asleep; int _signalGen;

        /// <summary>Чи треба зараз слухати браслет. Викликається, коли змінилася сторінка або стан браслета</summary>
        void CheckSignal()
        {
            bool want = _link != null && !_asleep && BandReady && PageSettings.Visibility == Visibility.Visible;
            if (want == _listening) return;
            _listening = want;
            if (want) _ = ListenAsync(); else _link.Hold(false);
        }

        async Task ListenAsync()
        {
            try
            {
                await _link.RunAsync(BandKey, async (session, reused) =>
                {
                    var app = (await new RpkOperations(session).ListAsync()).FirstOrDefault(x => x.Id == SignalAppId);
                    if (app == null || !_listening) return false;   // слухати нічого: канал закриється, як завжди
                    session.Incoming += c =>
                    {
                        if (c.TextFromApp(SignalAppId) != null) Dispatcher.BeginInvoke(new Action(Signal));
                        else if (c.Matches(20, 6)) _ = Hello(session, app);   // застосунок щойно відкрили
                    };
                    await Hello(session, app);
                    if (_listening) _link.Hold(true);
                    return true;
                }, null, true);
            }
            catch (Exception ex) { AddLog("signal: " + ex.Message); }
        }

        /// <summary>«Телефон на зв'язку»: без цього браслет не передає команд застосунку</summary>
        static async Task Hello(BandSession session, RpkInfo app)
        {
            try { await session.SendAsync(Command.PhoneAppStatus(app)); } catch (Exception) { }
        }

        async void Signal()
        {
            int my = ++_signalGen;
            AddLog("signal from the band");
            SignalLamp.SetResourceReference(Shape.FillProperty, "Ok");
            await Task.Delay(5000);
            if (my == _signalGen) SignalLamp.SetResourceReference(Shape.FillProperty, "Track");
        }
    }
}
