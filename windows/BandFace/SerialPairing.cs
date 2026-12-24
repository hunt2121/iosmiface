// SPDX-License-Identifier: MIT
// Нове спарювання Band 10 і Band 11: повністю через Serial Port — спарювання, підтвердження на браслеті, вхід із ключем. Потім канал закривається,
// і програма працює по BLE. Чому не по BLE одразу: після спарювання Windows сама читає всі дані браслета, Band 11 на комірку 0x39
// не відповідає, і наша команда входу застрягає в черзі (запис Bluetooth, 24 грудня).
using System;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using BandFace.Protocol;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Foundation;

namespace BandFace
{
    sealed class SerialPairing : IBandTransport, IDisposable
    {
        const int ConnectMs = 20000;
        readonly Socket _socket = new Socket((AddressFamily)32, SocketType.Stream, (ProtocolType)3);

        /// <summary>Не вийшло — виняток: по BLE тоді не підключаємося</summary>
        /// <param name="check">кидає виняток, якщо підключення скасували</param>
        public static async Task RunAsync(ulong address, Func<IBandTransport, BandSession> session, Func<BandSession, Task> login, Action check, Action<string> log)
        {
            await PairAsync(address, log);
            check();
            using (var link = new SerialPairing())
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                await link.ConnectAsync(address);
                check();
                log("serial pairing: connected, " + clock.ElapsedMilliseconds + " ms");
                var s = session(link);
                try
                {
                    link.Read(s);
                    await s.OpenAsync();
                    await login(s);      // тут браслет просить підтвердження
                    check();
                    log("serial pairing: done");
                    await s.CloseAsync();
                }
                finally { s.Dispose(); }
            }
        }

        /// <summary>Спарювання звичайного Bluetooth. Погоджуємося самі, без вікна Windows</summary>
        static async Task PairAsync(ulong address, Action<string> log)
        {
            using (var d = await BluetoothDevice.FromBluetoothAddressAsync(address))
            {
                if (d == null) { log("serial pairing: device unknown to Windows"); return; }   // тоді спарювання почне саме з'єднання
                var pairing = d.DeviceInformation.Pairing;
                if (pairing.IsPaired) log("serial pairing: unpair " + (await pairing.UnpairAsync()).Status);
                TypedEventHandler<DeviceInformationCustomPairing, DevicePairingRequestedEventArgs> h = (c, a) => { log("serial pairing: request " + a.PairingKind); a.Accept(); };
                pairing.Custom.PairingRequested += h;
                try
                {
                    var r = await pairing.Custom.PairAsync(DevicePairingKinds.ConfirmOnly | DevicePairingKinds.ConfirmPinMatch);
                    log("serial pairing: " + r.Status + " used=" + r.ProtectionLevelUsed);
                    if (r.Status != DevicePairingResultStatus.Paired && r.Status != DevicePairingResultStatus.AlreadyPaired)
                        throw new BandException(ErrorKind.NotConnected, "serial pairing: " + r.Status);
                }
                finally { pairing.Custom.PairingRequested -= h; }
            }
        }

        async Task ConnectAsync(ulong address)
        {
            var t = Task.Run(() => _socket.Connect(new BluetoothEndPoint(address)));
            if (await Task.WhenAny(t, Task.Delay(ConnectMs)) != t)
            {
                _ = t.ContinueWith(x => { var _ = x.Exception; }, TaskScheduler.Default);
                throw new BandException(ErrorKind.NotConnected, "serial: no answer");
            }
            try { await t; }
            catch (SocketException ex) { throw new BandException(ErrorKind.NotConnected, "serial: " + ex.ErrorCode + " " + ex.Message); }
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

        readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);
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
