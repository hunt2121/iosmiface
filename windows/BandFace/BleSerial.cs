// SPDX-License-Identifier: MIT
// Адреса Serial Port (звичайний Bluetooth, RFCOMM) — для спарювання, див. SerialPairing.cs.
using System;
using System.Net;
using System.Net.Sockets;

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
}
