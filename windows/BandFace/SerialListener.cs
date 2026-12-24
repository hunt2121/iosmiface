// SPDX-License-Identifier: MIT
// Приймає дзвінок від Band 11: після обриву браслет не відповідає на наш виклик і, можливо, має подзвонити сам (Band11.cs).
using System;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;

namespace BandFace
{
    /// <summary>Serial Port цього комп'ютера, відкритий для одного браслета</summary>
    sealed class SerialListener : IDisposable
    {
        readonly ulong _address;
        readonly Action<SerialLink> _call;
        readonly Action _near;
        readonly Action<string> _log;
        RfcommServiceProvider _provider;
        StreamSocketListener _listener;
        BluetoothDevice _device;
        bool _opened;
        volatile bool _disposed;

        [DllImport("bluetoothapis.dll")] static extern bool BluetoothIsConnectable(IntPtr radio);
        [DllImport("bluetoothapis.dll", SetLastError = true)] static extern bool BluetoothEnableIncomingConnections(IntPtr radio, bool enabled);

        /// <param name="call">браслет відкрив канал</param>
        /// <param name="near">браслет з'єднався (ще без каналу): наш виклик тепер має вдатися одразу</param>
        public SerialListener(ulong address, Action<SerialLink> call, Action near, Action<string> log) { _address = address; _call = call; _near = near; _log = log; }

        public async Task StartAsync()
        {
            try
            {
                var p = await RfcommServiceProvider.CreateAsync(RfcommServiceId.SerialPort);
                var l = new StreamSocketListener();
                l.ConnectionReceived += Received;
                _provider = p; _listener = l;
                await l.BindServiceNameAsync(p.ServiceId.AsString(), SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication);
                if (_disposed) { Stop(); return; }
                p.StartAdvertising(l);
                _device = await BluetoothDevice.FromBluetoothAddressAsync(_address);
                if (_disposed) { Stop(); return; }
                if (_device != null) _device.ConnectionStatusChanged += Status;
                AllowCalls();
                _log("band 11: listening for its call");
            }
            catch (Exception ex) { _log("band 11: cannot listen: " + ex.Message); if (_disposed) Stop(); }
        }

        /// <summary>Дозволити спареним пристроям дзвонити цьому комп'ютеру; як було, повертаємо в Stop</summary>
        public void AllowCalls()
        {
            try
            {
                if (_disposed || BluetoothIsConnectable(IntPtr.Zero)) return;
                if (BluetoothEnableIncomingConnections(IntPtr.Zero, true)) { _opened = true; _log("band 11: incoming calls allowed"); }
                else _log("band 11: incoming calls not allowed: " + Marshal.GetLastWin32Error());
            }
            catch (Exception ex) { _log("band 11: incoming calls: " + ex.Message); }
        }

        void Status(BluetoothDevice d, object o)
        {
            if (_disposed) return;
            bool on = d.ConnectionStatus == BluetoothConnectionStatus.Connected;
            _log("band 11: classic link " + (on ? "up" : "down"));
            if (on) _near();
        }

        void Received(StreamSocketListener l, StreamSocketListenerConnectionReceivedEventArgs a)
        {
            var s = a.Socket;
            try
            {
                if (_disposed || AddressOf(s.Information.RemoteHostName?.RawName) != _address) { s.Dispose(); return; }
                _log("band 11: it called us");
                _call(SerialLink.From(s));
            }
            catch (Exception ex) { _log("band 11: call: " + ex.Message); s.Dispose(); }
        }

        /// <summary>«(74:FB:17:BE:4A:85)» → число</summary>
        static ulong AddressOf(string host)
        {
            var hex = new string((host ?? "").Where(Uri.IsHexDigit).ToArray());
            return hex.Length == 12 && ulong.TryParse(hex, NumberStyles.HexNumber, null, out var a) ? a : 0;
        }

        public void Dispose() { _disposed = true; Stop(); }

        void Stop()
        {
            try { _provider?.StopAdvertising(); } catch (Exception) { }
            try { _listener?.Dispose(); } catch (Exception) { }
            try { if (_device != null) _device.ConnectionStatusChanged -= Status; _device?.Dispose(); } catch (Exception) { }
            _provider = null; _listener = null; _device = null;
            if (_opened) { _opened = false; try { BluetoothEnableIncomingConnections(IntPtr.Zero, false); } catch (Exception) { } }
        }
    }
}
