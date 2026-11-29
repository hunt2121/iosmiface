using System;
using System.Globalization;

namespace BandFace
{
    /// <summary>
    /// Експериментальні режими (налаштування розробника), зберігаються між запусками (файли dev.*.txt поруч із ключем).
    /// Усе за замовчуванням ВИМКНЕНО: без них поведінка така, як була.
    /// </summary>
    static class DevSettings
    {
        static int Int(string name, int def)
        {
            int v;
            return int.TryParse(Storage.LoadText("dev." + name), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : def;
        }
        static bool Bool(string name) => Storage.LoadText("dev." + name) == "1";
        static void Set(string name, string value) => Storage.SaveText("dev." + name, value);
        static void SetBool(string name, bool on) => Set(name, on ? "1" : "");

        /// <summary>Порядок спарювання: 0 поточний, 1 «як iOS», 2 «лише якщо не спарений», 3 «явне з правильним порядком».</summary>
        public static int PairMode { get { var v = Int("pairMode", 0); return v < 0 || v > 3 ? 0 : v; } set { Set("pairMode", value.ToString(CultureInfo.InvariantCulture)); } }
        /// <summary>Якщо режим 1–3 не вдався — виконати режим 0.</summary>
        public static bool FallbackMode0 { get { return Bool("fallback0"); } set { SetBool("fallback0", value); } }
        /// <summary>A. Перечитувати MaxPduSize перед передачею файлу.</summary>
        public static bool RefreshPdu { get { return Bool("refreshPdu"); } set { SetBool("refreshPdu", value); } }
        /// <summary>B. Підписка на 0x5F разом із 0x5E.</summary>
        public static bool SubscribeBoth { get { return Bool("subscribeBoth"); } set { SetBool("subscribeBoth", value); } }
        /// <summary>C. Підтвердження браслету надсилати послідовною чергою.</summary>
        public static bool SequentialAck { get { return Bool("sequentialAck"); } set { SetBool("sequentialAck", value); } }
        /// <summary>D. Швидкий старт.</summary>
        public static bool FastStart { get { return Bool("fastStart"); } set { SetBool("fastStart", value); } }
        /// <summary>E. Вікно передачі файлу: 12 / 18 / 24.</summary>
        public static int FileWindow { get { var v = Int("fileWindow", 12); return v == 18 || v == 24 ? v : 12; } set { Set("fileWindow", value.ToString(CultureInfo.InvariantCulture)); } }
        /// <summary>F. Низька затримка: -1 вимкнено, 0/1/2 — значення 2/67.</summary>
        public static int LowLatency { get { var v = Int("lowLatency", -1); return v >= 0 && v <= 2 ? v : -1; } set { Set("lowLatency", value.ToString(CultureInfo.InvariantCulture)); } }
        /// <summary>G. Одна сесія на сценарій (стан/список + встановлення).</summary>
        public static bool OneSession { get { return Bool("oneSession"); } set { SetBool("oneSession", value); } }

        public static string LastSummary { get { return Storage.LoadText("dev.lastSummary"); } set { Set("lastSummary", value ?? ""); } }

        static string OnOff(bool b) => b ? "on" : "off";

        /// <summary>Поточні значення всіх режимів одним рядком (для підсумку й порівняння).</summary>
        public static string Describe() =>
            "pair=" + PairMode + (PairMode != 0 ? " fb0=" + OnOff(FallbackMode0) : "")
            + " A=" + OnOff(RefreshPdu) + " B=" + OnOff(SubscribeBoth) + " C=" + OnOff(SequentialAck) + " D=" + OnOff(FastStart)
            + " E=" + FileWindow + " F=" + (LowLatency < 0 ? "off" : LowLatency.ToString(CultureInfo.InvariantCulture)) + " G=" + OnOff(OneSession);
    }
}
