// SPDX-License-Identifier: LicenseRef-BandFace
using System.Text.RegularExpressions;

namespace BandFace.Protocol
{
    /// <summary>Яким каналом працює браслет: Band 11 — Serial Port, усі інші — BLE (рішення автора 24 грудня)</summary>
    public static class BandRoute
    {
        public static bool Serial(string name) => Regex.IsMatch(name ?? "", @"\bBand\s*11(?!\d)", RegexOptions.IgnoreCase);
    }
}
