// SPDX-License-Identifier: MIT
// Послідовний канал звичайного Bluetooth (Serial Port, RFCOMM): ним працюють і Band 10, і Band 11.
// Чому не BLE: після спарювання Windows сама читає всі характеристики, а Band 11 на читання однієї з них (0x39, служба cc353442-…)
// не відповідає. Поки Windows чекає (30 с), вона не випускає жодного нашого запису, і браслет розриває зв'язок (запис HCI 24 грудня).
// Канал Serial Port браслет оголошує сам, протокол у ньому той самий. Перевірено автором на Band 11 (збірка 259).
using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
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

    sealed class SerialLink : IDisposable
    {
        readonly Socket _socket;
        readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);
        SerialLink(Socket s) { _socket = s; }

        public static async Task<SerialLink> OpenAsync(ulong address, int timeoutMs)
        {
            var s = new Socket((AddressFamily)32, SocketType.Stream, (ProtocolType)3);
            var t = Task.Run(() => s.Connect(new BluetoothEndPoint(address)));
            if (await Task.WhenAny(t, Task.Delay(timeoutMs)).ConfigureAwait(false) != t)
            {
                _ = t.ContinueWith(x => { var _ = x.Exception; }, TaskScheduler.Default);
                s.Close();
                throw new TimeoutException("no answer, " + timeoutMs / 1000 + " s");
            }
            try { await t.ConfigureAwait(false); } catch (Exception) { s.Close(); throw; }
            return new SerialLink(s);
        }

        /// <summary>Читає до розриву; closed викликається один раз, із причиною для журналу</summary>
        public void Start(Action<byte[]> data, Action<string> closed)
        {
            new Thread(() =>
            {
                var buf = new byte[4096];
                string why = "closed by the band";
                try
                {
                    int n;
                    while ((n = _socket.Receive(buf)) > 0)
                    {
                        var b = new byte[n];
                        Buffer.BlockCopy(buf, 0, b, 0, n);
                        data(b);
                    }
                }
                catch (SocketException ex) { why = "error " + ex.ErrorCode + " " + ex.Message; }
                catch (Exception ex) { why = ex.GetType().Name + " " + ex.Message; }
                closed(why);
            }) { IsBackground = true, Name = "BandSerial" }.Start();
        }

        public async Task WriteAsync(byte[] frame)
        {
            await _lock.WaitAsync().ConfigureAwait(false);
            try
            {
                await Task.Run(() => { for (int off = 0; off < frame.Length;) off += _socket.Send(frame, off, frame.Length - off, SocketFlags.None); }).ConfigureAwait(false);
            }
            finally { _lock.Release(); }
        }

        public void Dispose() { try { _socket.Close(); } catch (Exception) { } }
    }
}
