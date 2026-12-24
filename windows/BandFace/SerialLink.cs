// SPDX-License-Identifier: MIT
// Канал Serial Port (звичайний Bluetooth) для Band 11. Як ним підключаємося — Band11.cs.
using System;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using BandFace.Protocol;

namespace BandFace
{
    sealed class SerialLink : IBandTransport, IDisposable
    {
        static readonly SemaphoreSlim One = new SemaphoreSlim(1, 1);   // два виклики одного браслета разом Windows не дозволяє (10048)

        readonly Socket _socket;
        readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);
        readonly ManualResetEventSlim _ended = new ManualResetEventSlim(false);
        readonly object _gate = new object();
        Action<byte[]> _data; Action<string> _lost; string _why;
        int _closed;

        SerialLink(Socket socket) { _socket = socket; Read(); }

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
                return new SerialLink(socket);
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

        /// <summary>Спитати версію протоколу (перше, що йде каналом); null — браслет не відповів</summary>
        public async Task<byte[]> VersionAsync(int ms)
        {
            var got = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            var all = new byte[0];
            Attach(b => { all = Bytes.Concat(all, b); var v = SppVersion.Parse(all); if (v != null) got.TrySetResult(v); }, why => got.TrySetResult(null));
            await WriteAsync(SppVersion.Request());
            return await Task.WhenAny(got.Task, Task.Delay(ms)) == got.Task ? await got.Task : null;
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
                    while ((n = _socket.Receive(buf)) > 0)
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
            try { await Task.Run(() => { for (int off = 0; off < frame.Length;) off += _socket.Send(frame, off, frame.Length - off, SocketFlags.None); }).ConfigureAwait(false); }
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
            try { _socket.Shutdown(SocketShutdown.Send); _ended.Wait(1000); } catch (Exception) { }
            _socket.Close();
        }
    }
}
