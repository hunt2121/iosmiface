// SPDX-License-Identifier: MIT
// Лампочка «Сигнал від браслета» зверху в налаштуваннях: застосунок «BT тест» на браслеті кожні 5 с надсилає команду,
// і якщо вона дійшла, лампочка зелена. Band 11 тримає канал лише на час дії, тож сигнал чекаємо після натискання.
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using BandFace.Protocol;

namespace BandFace
{
    public partial class MainWindow
    {
        const string SignalAppId = "com.bandface.bttest";
        const int SignalWaitMs = 15000;
        string _signal = "signalIdle", _signalAt = "";
        bool _signalBusy;

        void ShowSignal()
        {
            RowSignalDesc.Text = S.Get(_signal, _signalAt);
            SignalLamp.Fill = (Brush)FindResource(_signal == "signalOk" ? "Ok" : _signal == "signalNone" ? "Err" : "Track");
        }

        void SetSignal(string state) { _signal = state; ShowSignal(); }

        async void Signal_Click(object sender, RoutedEventArgs e)
        {
            if (_signalBusy || !KeyValid) return;
            _signalBusy = true;
            SetSignal("signalWait");
            try
            {
                StopSearch();
                while (_connecting) await Task.Delay(200);
                if (!_ble.IsConnected && SavedBand(out var address, out var name)) await ConnectTo(address, name, true);
                var key = BandKey;
                // не підключилося — удруге поспіль не викликаємо: від цього Bluetooth браслета зависає
                var got = key == null || !_ble.IsConnected ? "signalNone" : await _link.RunAsync(key, async (session, reused) =>
                {
                    var app = (await new RpkOperations(session).ListAsync()).FirstOrDefault(x => x.Id == SignalAppId);
                    if (app == null) return "signalNoApp";
                    return await session.WaitAppTextAsync(app, SignalWaitMs) != null ? "signalOk" : "signalNone";
                }, () => false);
                _signalAt = DateTime.Now.ToString("HH:mm:ss");
                SetSignal(got);
            }
            catch (Exception ex) { SetSignal("signalNone"); AddLog("signal: " + ex.Message); }
            finally { _signalBusy = false; AddLog("signal: " + _signal); }
        }
    }
}
