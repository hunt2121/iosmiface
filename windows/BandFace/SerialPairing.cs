// SPDX-License-Identifier: MIT
// Спарювання й робочий канал Band 10 і Band 11 (однаково, рішення автора 24 грудня):
// 1) BLE: команда входу, на ній браслет спарюється (BleTransport.StartPairing);
// 2) Serial Port: вхід із ключем і вітальне повідомлення; канал лишається відкритим для роботи;
// 3) наступні підключення: BLE, не відповідає — Serial Port; після обриву спершу канал, що працював (BleTransport.OpenPaired).
// Чому не лише BLE: одразу після нового спарювання Band 11 по BLE у Windows «недоступний» (журнали 263–265).
using System;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using BandFace.Protocol;

namespace BandFace
{
    /// <summary>Що потрібно для нового спарювання</summary>
    sealed class PairingPlan
    {
        /// <summary>Сесія; дії: вхід почався, ключ прийнято (обидві можуть бути null)</summary>
        public Func<IBandTransport, Action, Func<Task<bool>>, BandSession> Session;
        public Func<BandSession, Task> Login;
        /// <summary>Те, що йде одразу після входу: вітальне повідомлення</summary>
        public Func<BandSession, Task> Welcome;
        /// <summary>Спарювання цього браслета вже завершено раніше: не видаляємо його, лише підключаємося по BLE.
        /// Нове — коли браслет забули в Bluetooth Windows</summary>
        public bool Done;
        /// <summary>Спарювання завершено</summary>
        public Action Finished;
        /// <summary>Підтверджувати на браслеті вже нічого (напис на екрані)</summary>
        public Action Paired;
    }

    sealed class SerialLink : IBandTransport, IDisposable
    {
        readonly Socket _socket = new Socket((AddressFamily)32, SocketType.Stream, (ProtocolType)3);
        readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);

        readonly object _gate = new object();
        Action<byte[]> _data; Action<string> _lost; string _why;

        SerialLink() { }

        /// <summary>Другий крок спарювання. Канал повертається відкритим; не вийшло — виняток</summary>
        /// <param name="opened">канал, який треба закрити, якщо підключення скасували</param>
        public static async Task<SerialLink> FinishPairingAsync(ulong address, PairingPlan plan, Action check, Action<IDisposable> opened, Action<string> log)
        {
            SerialLink link = null;
            for (int i = 1; link == null; i++)
            {
                await Task.Delay(i == 1 ? 700 : 2000);
                check();
                try { link = await OpenAsync(address); }
                catch (Exception ex)
                {
                    log("pairing: serial port " + i + "/3: " + Describe(ex));
                    if (i == 3) throw new BandException(ErrorKind.NotConnected, "serial port");
                }
            }
            bool ok = false;
            opened(link);
            try
            {
                check();
                log("pairing: serial port opened");
                var s = plan.Session(link, null, null);
                try
                {
                    link.Attach(s.Receive, why => s.ConnectionLost());
                    await s.OpenAsync();
                    await plan.Login(s);
                    check();
                    await plan.Welcome(s);
                    check();
                    log("pairing: finished over the serial port");
                    await s.CloseAsync();   // лише сесія: канал лишається
                }
                finally { s.Dispose(); }
                check();
                ok = true;
                return link;
            }
            finally { opened(null); if (!ok) link.Dispose(); }
        }

        public static string Describe(Exception ex) => (ex is SocketException e ? e.ErrorCode + " " : "") + ex.Message;

        /// <summary>Windows сама чекає відповіді браслета близько 5 с</summary>
        public static async Task<SerialLink> OpenAsync(ulong address)
        {
            var link = new SerialLink();
            var t = Task.Run(() => link._socket.Connect(new BluetoothEndPoint(address)));
            if (await Task.WhenAny(t, Task.Delay(12000)) != t)
            {
                _ = t.ContinueWith(x => { var _ = x.Exception; }, TaskScheduler.Default);
                link._socket.Close();
                throw new TimeoutException("no answer");
            }
            try { await t; } catch (Exception) { link._socket.Close(); throw; }
            link.Read();
            return link;
        }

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

        readonly ManualResetEventSlim _ended = new ManualResetEventSlim(false);

        public async Task WriteAsync(byte[] frame)
        {
            await _lock.WaitAsync().ConfigureAwait(false);
            try { await Task.Run(() => { for (int off = 0; off < frame.Length;) off += _socket.Send(frame, off, frame.Length - off, SocketFlags.None); }).ConfigureAwait(false); }
            catch (Exception ex) { Abort(); throw new BandException(ErrorKind.Disconnected, "serial: " + ex.Message); }
            finally { _lock.Release(); }
        }

        /// <summary>Канал не працює: закриваємо, і читання саме повідомить про обрив</summary>
        public void Abort()
        {
            Task.Run(() => { try { _socket.Shutdown(SocketShutdown.Send); _ended.Wait(1000); } catch (Exception) { } _socket.Close(); });
        }

        /// <summary>Закриваємо по-людськи: кажемо браслету, що закінчили, і мить чекаємо, поки він закриє свій бік.
        /// Після різкого обриву він довго не приймає новий канал (журнал 24 грудня)</summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _closed, 1) != 0) return;
            try { _socket.Shutdown(SocketShutdown.Send); _ended.Wait(1000); } catch (Exception) { }
            _socket.Close();
        }
        int _closed;
    }
}
