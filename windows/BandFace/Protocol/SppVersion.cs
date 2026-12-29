// SPDX-License-Identifier: LicenseRef-BandFace
using System;

namespace BandFace.Protocol
{
    /// <summary>Перше, що надсилаємо в канал Serial Port: запит версії протоколу. Кадр: BA DC FE, канал, ознаки, довжина (дані + 3),
    /// дія, номер, вид даних, дані, EF. Далі каналом ідуть звичайні кадри A5 A5</summary>
    public static class SppVersion
    {
        public static byte[] Request() => new byte[] { 0xBA, 0xDC, 0xFE, 0x00, 0xC0, 0x03, 0x00, 0x00, 0x00, 0x00, 0xEF };

        /// <summary>Версія з відповіді браслета; null — цілої відповіді ще немає</summary>
        public static byte[] Parse(byte[] b)
        {
            for (int i = 0; i + 11 <= b.Length; i++)
            {
                if (b[i] != 0xBA || b[i + 1] != 0xDC || b[i + 2] != 0xFE) continue;
                int n = (b[i + 5] | b[i + 6] << 8) - 3;
                if (n < 0 || i + 11 + n > b.Length || b[i + 10 + n] != 0xEF) continue;
                var v = new byte[n];
                Buffer.BlockCopy(b, i + 10, v, 0, n);
                return v;
            }
            return null;
        }
    }
}
