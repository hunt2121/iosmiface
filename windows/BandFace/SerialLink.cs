// SPDX-License-Identifier: MIT
// Канал Serial Port (звичайний Bluetooth) для Band 11. Як ним підключаємося — Band11.cs.
using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using BandFace.Protocol;
using Windows.Networking.Sockets;

namespace BandFace
{
    sealed class SerialLink : IBandTransport, IDisposable
    {
        static readonly SemaphoreSlim One = new SemaphoreSlim(1, 1);   // два виклики одного браслета разом Windows не дозволяє (10048)

        readonly Func<byte[], int> _receive; readonly Action<byte[]> _send; readonly Action _finish, _end;
        readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);
        readonly ManualResetEventSlim _ended = new ManualResetEventSlim(false);
        readonly object _gate = new object();
        Action<byte[]> _data; Action<string> _lost; string _why;
        int _closed;

        /// <param name="finish">сказати браслету, що ми закінчили; null — канал цього не вміє</param>
        SerialLink(Func<byte[], int> receive, Action<byte[]> send, Action finish, Action end)
        {
            _receive = receive; _send = send; _finish = finish; _end = end;
            Read();
        }

        /// <summary>Канал, який відкрив сам браслет (SerialListener)</summary>
        public static SerialLink From(StreamSocket s)
        {
            var i = s.InputStream.AsStreamForRead(0); var o = s.OutputStream.AsStreamForWrite(0);
            return new SerialLink(b => i.Read(b, 0, b.Length), b => { o.Write(b, 0, b.Length); o.Flush(); }, null, s.Dispose);
        }

        public static string Describe(Exception ex) => (ex is SocketException e ? e.ErrorCode + " " : "") + ex.Message;

        /// <summary>Windows сама чекає відповіді браслета близько 5 с; довше за 8 с не чекаємо</summary>
        public static async Task<SerialLink> OpenAsync(ulong address)
        {
            await One.WaitAsync();
            Task t = null;
            try
            {
                var socket = new Socket((AddressFamily)32, SocketType.Stream, (ProtocolType)3);
                _calling = socket;
                t = Task.Run(() => socket.Connect(new BluetoothEndPoint(address)));
                if (await Task.WhenAny(t, Task.Delay(8000)) != t)
                {
                    socket.Close();
                    throw new TimeoutException("no answer");
                }
                try { await t; } catch (Exception) { socket.Close(); throw; }
                return new SerialLink(b => socket.Receive(b),
                    b => { for (int off = 0; off < b.Length;) off += socket.Send(b, off, b.Length - off, SocketFlags.None); },
                    () => socket.Shutdown(SocketShutdown.Send), socket.Close);
            }
            finally
            {
                _calling = null;
                if (t == null || t.IsCompleted) One.Release();
                else _ = t.ContinueWith(x => { var _ = x.Exception; One.Release(); }, TaskScheduler.Default);
            }
        }

        /// <summary>Виклик, що триває, більше не потрібен: наступний не чекатиме його кінця</summary>
        public static void CancelCall() { try { _calling?.Close(); } catch (Exception) { } }
        static volatile Socket _calling;

        /// <summary>Кому йдуть дані й звістка про обрив; обрив, що вже стався, повідомляється одразу</summary>
        public void Attach(Action<byte[]> data, Action<string> lost)
        {
            string why;
            lock (_gate) { _data = data; _lost = lost; why = _why; }
            if (why != null) lost(why);
        }

        void Read()
        {
            new Thread(() =>
            {
                var buf = new byte[4096];
                string why = "closed by the band";
                try
                {
                    int n;
                    while ((n = _receive(buf)) > 0)
                    {
                        var b = new byte[n];
                        Buffer.BlockCopy(buf, 0, b, 0, n);
                        Action<byte[]> data;
                        lock (_gate) data = _data;
                        data?.Invoke(b);
                    }
                }
                catch (Exception ex) { why = Describe(ex); }
                Action<string> lost;
                lock (_gate) { _why = why; lost = _lost; }
                _ended.Set();
                lost?.Invoke(why);
            }) { IsBackground = true, Name = "BandSerial" }.Start();
        }

        public async Task WriteAsync(byte[] frame)
        {
            await _lock.WaitAsync().ConfigureAwait(false);
            try { await Task.Run(() => _send(frame)).ConfigureAwait(false); }
            catch (Exception ex) { Abort(); throw new BandException(ErrorKind.Disconnected, "serial: " + ex.Message); }
            finally { _lock.Release(); }
        }

        /// <summary>Канал не працює: закриваємо, і читання саме повідомить про обрив</summary>
        public void Abort() => Task.Run(() => Close());

        /// <summary>Закриваємо правильно: кажемо браслету, що закінчили, і чекаємо, поки він закриє свій бік (до 1 с)</summary>
        public void Dispose() => Close();

        void Close()
        {
            if (Interlocked.Exchange(ref _closed, 1) != 0) return;
            try { if (_finish != null) { _finish(); _ended.Wait(1000); } } catch (Exception) { }
            try { _end(); } catch (Exception) { }
        }
    }
}
