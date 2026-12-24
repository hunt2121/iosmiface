// SPDX-License-Identifier: MIT
// Запам'ятовані браслети. Ключ прикріплений до кожного (Storage.SaveKeyFor) і під час переходу підставляється сам (ApplyBandKey).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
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

        /// <summary>Додати до списку браслети, спарені у Windows. Поки Windows тримає зв'язок, браслет себе не рекламує, і пошук його не знайде</summary>
        async Task AddPairedAsync()
        {
            try
            {
                foreach (var d in await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)))
                {
                    // Id: «BluetoothLE#BluetoothLE<адреса адаптера>-<адреса браслета>»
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
