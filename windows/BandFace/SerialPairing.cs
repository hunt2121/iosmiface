// SPDX-License-Identifier: MIT
// Нове спарювання Band 10 і Band 11, послідовність зі збірки 260 (перевірено автором на Band 11):
// 1) BLE: команда входу, на ній браслет просить підтвердження і спарюється (BleTransport.StartPairing);
// 2) Serial Port: повний вхід із ключем і вітальне повідомлення — без цього спарювання не завершується;
// 3) Serial Port закривається, далі програма працює по BLE.
// Чому не лише BLE: після спарювання Windows сама читає всі дані браслета, Band 11 на комірку 0x39 не відповідає,
// і наші команди застрягають у черзі (запис Bluetooth, 24 грудня).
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

        /// <summary>Другий крок спарювання. Не вийшло — виняток: по BLE тоді не підключаємося</summary>
        /// <param name="opened">канал, який треба закрити, якщо підключення скасували</param>
        public static async Task FinishPairingAsync(ulong address, PairingPlan plan, Action check, Action<IDisposable> opened, Action<string> log)
        {
            using (var link = await OpenAsync(address, check, log))
            {
                opened(link);
                var s = plan.Session(link, null, null);
                try
                {
                    link.Read(s);
                    await s.OpenAsync();
                    await plan.Login(s);
                    check();
                    await plan.Welcome(s);
                    check();
                    log("pairing: finished over the serial port");
                    await Task.Delay(3000);   // браслет має спокійно завершити спарювання (рішення автора)
                    check();
                    await s.CloseAsync();
                }
                finally { opened(null); s.Dispose(); }
            }
        }

        static async Task<SerialLink> OpenAsync(ulong address, Action check, Action<string> log)
        {
            for (int i = 1; ; i++)
            {
                await Task.Delay(i == 1 ? 700 : 2000);
                check();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var link = new SerialLink();
                try
                {
                    var t = Task.Run(() => link._socket.Connect(new BluetoothEndPoint(address)));
                    if (await Task.WhenAny(t, Task.Delay(12000)) != t)
                    {
                        _ = t.ContinueWith(x => { var _ = x.Exception; }, TaskScheduler.Default);
                        throw new TimeoutException("no answer");
                    }
                    await t;
                    check();
                    log("pairing: serial port opened, " + clock.ElapsedMilliseconds + " ms");
                    return link;
                }
                catch (Exception ex)
                {
                    link.Dispose();
                    if (ex is OperationCanceledException) throw;
                    log("pairing: serial port " + i + "/3: " + (ex is SocketException e ? e.ErrorCode + " " : "") + ex.Message);
                    if (i == 3) throw new BandException(ErrorKind.NotConnected, "serial port");
                }
            }
        }

        void Read(BandSession s)
        {
            new Thread(() =>
            {
                var buf = new byte[4096];
                try
                {
                    int n;
                    while ((n = _socket.Receive(buf)) > 0)
                    {
                        var b = new byte[n];
                        Buffer.BlockCopy(buf, 0, b, 0, n);
                        s.Receive(b);
                    }
                }
                catch (Exception) { }
                s.ConnectionLost();
            }) { IsBackground = true, Name = "BandSerial" }.Start();
        }

        public async Task WriteAsync(byte[] frame)
        {
            await _lock.WaitAsync().ConfigureAwait(false);
            try { await Task.Run(() => { for (int off = 0; off < frame.Length;) off += _socket.Send(frame, off, frame.Length - off, SocketFlags.None); }).ConfigureAwait(false); }
            catch (Exception ex) { throw new BandException(ErrorKind.Disconnected, "serial: " + ex.Message); }
            finally { _lock.Release(); }
        }

        public void Dispose() => _socket.Close();
    }
}
