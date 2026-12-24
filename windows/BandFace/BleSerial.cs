// SPDX-License-Identifier: MIT
// Один крок під час нового спарювання: коротке з'єднання звичайним Bluetooth (Serial Port, RFCOMM). Далі все йде по BLE.
// Навіщо: Band 11, спарений лише по BLE, у Windows зависав; після одного такого з'єднання він працює по BLE
// з тим самим спарюванням (знахідка автора, 24 грудня).
using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace BandFace
{
    /// <summary>Адреса SOCKADDR_BTH: пристрій і служба Serial Port</summary>
    sealed class BluetoothEndPoint : EndPoint
    {
        const AddressFamily Bth = (AddressFamily)32;
        static readonly Guid SerialPort = new Guid("00001101-0000-1000-8000-00805F9B34FB");
        readonly ulong _address;
        public BluetoothEndPoint(ulong address) { _address = address; }
        public override AddressFamily AddressFamily => Bth;
        public override EndPoint Create(SocketAddress a) => new BluetoothEndPoint(_address);
        public override SocketAddress Serialize()
        {
            var s = new SocketAddress(Bth, 30);   // family 2, адреса 8, служба 16, канал 4 (0 — знайти за службою)
            var a = BitConverter.GetBytes(_address); var g = SerialPort.ToByteArray();
            for (int i = 0; i < 8; i++) s[2 + i] = a[i];
            for (int i = 0; i < 16; i++) s[10 + i] = g[i];
            for (int i = 26; i < 30; i++) s[i] = 0;
            return s;
        }
    }

    static class SerialStep
    {
        /// <summary>З'єднатися й відключитися. Не вийшло — не помилка: повертає текст для журналу, підключення йде далі</summary>
        public static async Task<string> RunAsync(ulong address)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var s = new Socket((AddressFamily)32, SocketType.Stream, (ProtocolType)3);
            try
            {
                var t = Task.Run(() => s.Connect(new BluetoothEndPoint(address)));
                if (await Task.WhenAny(t, Task.Delay(12000)) != t)
                {
                    _ = t.ContinueWith(x => { var _ = x.Exception; }, TaskScheduler.Default);
                    return "no answer";
                }
                await t;
                await Task.Delay(500);
                return "ok, " + clock.ElapsedMilliseconds + " ms";
            }
            catch (Exception ex) { return (ex is SocketException e ? e.ErrorCode + " " : "") + ex.Message; }
            finally { s.Close(); }
        }
    }
}
