// SPDX-License-Identifier: LicenseRef-BandFace
// Запам'ятовані браслети. Ключ прикріплений до кожного (Storage.SaveKeyFor) і під час переходу підставляється сам (ApplyBandKey).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using BandFace.Protocol;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace BandFace
{
    public partial class MainWindow
    {
        /// <summary>Браслети, з якими вже працювали: останній — перший</summary>
        static List<KeyValuePair<ulong, string>> SavedBands()
        {
            var all = new List<KeyValuePair<ulong, string>>();
            // «band» — останній (його й підключаємо під час запуску), «bands» — решта
            foreach (var line in (Storage.LoadText("band") + "\n" + Storage.LoadText("bands")).Split('\n'))
            {
                var p = line.Trim().Split('|');
                if (p.Length > 1 && ulong.TryParse(p[0], NumberStyles.HexNumber, null, out var a) && !all.Any(x => x.Key == a))
                    all.Add(new KeyValuePair<ulong, string>(a, p[1]));
            }
            return all;
        }

        static void RememberBand(ulong address, string name)
        {
            var rest = SavedBands().Where(x => x.Key != address);
            Storage.SaveText("bands", string.Join("\n", rest.Select(x => x.Key.ToString("X") + "|" + x.Value)));
            Storage.SaveText("band", address.ToString("X") + "|" + name);
        }

        ulong _keyOwner;
        /// <summary>Чий ключ зараз у полі: у кожного браслета свій, сюди ж він і зберігається (0 — браслета ще не було)</summary>
        ulong _keyAddr { get => _keyOwner; set { _keyOwner = value; RefreshKeyOwner(); } }

        /// <summary>Над полем ключа видно, якого він браслета</summary>
        void RefreshKeyOwner()
        {
            var name = _keyAddr == 0 ? null : SavedBands().FirstOrDefault(x => x.Key == _keyAddr).Value ?? (_waitAddr == _keyAddr ? _waitName : null);
            KeyLabel.Text = LangPack.Upper(S.Get("keyTitle")) + (string.IsNullOrEmpty(name) ? "" : "  ·  " + name);
        }

        /// <summary>Ключ, введений ще до першого підключення, стає ключем першого браслета й більше нікому не дістається</summary>
        bool OldKeyBelongsTo(ulong address) => KeyValid && !Storage.HasAnyBandKey() && (_keyAddr == 0 || _keyAddr == address);

        /// <summary>Ключ з акаунта належить браслету зі своїм MAC (як в iOS): іншому браслету його не даємо</summary>
        void UseCloudKey(CloudDevice d)
        {
            CloudStatusSet(d + ": " + S.Get("keyFound"));
            if (!string.IsNullOrEmpty(d.Mac) && ulong.TryParse(d.Mac.Replace(":", "").Replace("-", ""), NumberStyles.HexNumber, null, out var mac) && mac != _keyAddr)
            {
                if (_ble.IsConnected || _connecting || _waitAddr != 0) return;   // уже збережено за його MAC
                _keyAddr = mac;
            }
            KeyBox.Text = d.Key;
        }

        /// <summary>Браслет і ключ, від якого він уже раз відмовився</summary>
        string _refused;
        bool _checkingKey;

        /// <summary>Браслет відповів, що ключ не його. Посеред спарювання він інколи відмовляє й від правильного (журнал 24 грудня, 12:59:56 і 13:46:46),
        /// тому пробуємо ще раз; друга відмова поспіль — ключ справді не той: стираємо лише ключ цього браслета й просимо новий на стартовому екрані</summary>
        async void KeyRefused()
        {
            if (_checkingKey || _keyAddr == 0 || !KeyValid) return;
            var mine = _keyAddr.ToString("X") + KeyBox.Text;
            if (_refused != mine)
            {
                _refused = mine;
                AddLog("key: refused by the band, checking once more");
                int my = _connectGen;
                _checkingKey = true;
                try { await Task.Delay(2000); } finally { _checkingKey = false; }
                if (my == _connectGen && _ble.IsConnected && KeyValid && _refused == _keyAddr.ToString("X") + KeyBox.Text) await ActivateAsync();
                return;
            }
            _refused = null;
            AddLog("key: refused twice, removed");
            var address = _keyAddr;
            var name = _ble.ConnectedName ?? SavedBands().FirstOrDefault(x => x.Key == address).Value ?? "Band";
            Storage.SaveKey("");
            Storage.SaveKeyFor(address, "");
            KeyBox.Text = "";
            Storage.SaveText("auto", "0");
            try { _link.Reset(); if (_ble.IsConnected) _ble.Disconnect(); } catch (Exception) { }
            _waitAddr = address; _waitName = name;   // введуть новий — підключимося самі
            _connectError = BandModel(name) + ": " + S.Get("keyRejected");
            SetStatus("", false);
            NavFaces.IsChecked = true;   // там картка «Додати ключ»
            RefreshBand();
        }

        /// <summary>Додати до списку браслети, спарені у Windows. Поки Windows тримає зв'язок, браслет себе не рекламує, і пошук його не знайде</summary>
        async Task AddPairedAsync()
        {
            try
            {
                var found = (await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true))).ToList();
                // Band 11 спарений як звичайний Bluetooth
                found.AddRange((await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true))).Where(d => BandRoute.Serial(d.Name)));
                foreach (var d in found)
                {
                    // Id: «BluetoothLE#BluetoothLE<адреса адаптера>-<адреса браслета>», у звичайного — «Bluetooth#Bluetooth…»
                    var mac = d.Id.Substring(d.Id.LastIndexOf('-') + 1).Replace(":", "");
                    if (mac.Length != 12 || !ulong.TryParse(mac, NumberStyles.HexNumber, null, out var address)) continue;
                    if ((d.Name ?? "").IndexOf("Band", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (_scanning && _seen.Add(address)) AddDeviceRow(address, d.Name, S.Get("savedBand"), true);
                }
            }
            catch (Exception ex) { AddLog("connect: paired list: " + ex.Message); }
        }
    }
}
