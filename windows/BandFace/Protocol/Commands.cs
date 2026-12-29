// SPDX-License-Identifier: LicenseRef-BandFace
using System.Collections.Generic;
using System.Linq;

namespace BandFace.Protocol
{
    /// <summary>Повідомлення «Команда» (protobuf).</summary>
    public sealed class Command
    {
        public const long Auth = 1, System = 2, Watchface = 4, Notify = 7, DataUpload = 22, UploadTypeWatchface = 16, UploadTypeNotificationIcon = 50;
        public long Type { get; }
        public long Subtype { get; }
        public ProtoMessage Root { get; }
        public string Name => Type + "/" + Subtype;

        public Command(byte[] body)
        {
            Root = ProtoMessage.Parse(body);
            var t = Root.Varint(1);
            if (!t.HasValue) throw new BandException(ErrorKind.MalformedResponse, "command without type");
            Type = t.Value;
            Subtype = Root.Varint(2) ?? 0;
        }

        public bool Matches(long type, params long[] subtypes) => Type == type && subtypes.Contains(Subtype);

        static byte[] Build(long type, long subtype, System.Action<ProtoWriter> fill = null)
        {
            var w = new ProtoWriter().WriteVarint(1, type).WriteVarint(2, subtype);
            fill?.Invoke(w);
            return w.Output;
        }

        public static byte[] AuthPhoneNonce(byte[] nonce) =>
            Build(Auth, 26, w => w.WriteMessage(3, a => a.WriteMessage(30, m => m.WriteBytes(1, nonce))));

        /// <summary>Підтвердження старту автентифікації: Mi Fitness шле його після відповіді «чекаю підтвердження».</summary>
        public static byte[] AuthStatus(int status) =>
            Build(Auth, 27, w => w.WriteMessage(3, a => a.WriteVarint(3, status)));

        public static byte[] AuthConfirm(byte[] confirmation, byte[] encryptedInfo) =>
            Build(Auth, 27, w => w.WriteMessage(3, a => a.WriteMessage(32, m => m.WriteBytes(1, confirmation).WriteBytes(2, encryptedInfo))));

        public static byte[] PhoneInfo(string model = "Windows", string region = "UK") =>
            new ProtoWriter().WriteVarint(1, 0).WriteFloat(2, 34.0f).WriteString(3, model).WriteVarint(4, 224).WriteString(5, region).Output;

        /// <summary>Дані про телефон точно як у Mi Fitness (з запису HCI; те саме надсилає iOS-версія, перевірено на Band 10).</summary>
        public static byte[] PhoneInfoMiFitness(string region) =>
            new ProtoWriter().WriteVarint(1, 1).WriteFloat(2, 27.2f).WriteString(3, "Unknown").WriteVarint(4, 25183776).WriteString(5, region).Output;

        /// <summary>Телефон на Android — так браслету представляються на Serial Port. iPhone цим каналом не користується (у нього BLE)</summary>
        public static byte[] PhoneInfoSerial(string name) =>
            new ProtoWriter().WriteVarint(1, 0).WriteFloat(2, 34.0f).WriteString(3, name).WriteVarint(4, 224).Output;

        /// <summary>Перша команда Mi Fitness після автентифікації (2/92: 4.59.1 = 2), як в iOS-версії.</summary>
        public static readonly byte[] AfterAuthMiFitness = { 0x08, 0x02, 0x10, 0x5C, 0x22, 0x05, 0xDA, 0x03, 0x02, 0x08, 0x02 };

        /// <summary>Сповіщення на екран пристрою (7/0). package — ідентифікатор застосунку (за ним пристрій вибирає значок),
        /// appName — назва над сповіщенням, час — «yyyyMMddTHHmmss» місцевого часу.</summary>
        public static byte[] Notification(int id, string package, string appName, string title, string body, global::System.DateTime time) =>
            Build(Notify, 0, w => w.WriteMessage(9, n => n.WriteMessage(3, n2 => n2.WriteMessage(1, n3 => n3
                .WriteString(1, package).WriteString(2, appName).WriteString(3, title ?? "")
                .WriteString(4, "") // порожнє поле 4 — пристрій чекає його в кожному сповіщенні
                .WriteString(5, body ?? "")
                .WriteString(6, time.ToString("yyyyMMdd'T'HHmmss", global::System.Globalization.CultureInfo.InvariantCulture))
                .WriteVarint(7, id & 0x7FFFFFFF)
                .WriteString(12, "0|" + package + "|" + (id & 0x7FFFFFFF) + "|null|12345")))));

        /// <summary>Відповідь на запит значка (7/16 → 7/15): «так, значок для цього застосунку є»; далі пристрій сам просить розмір і формат</summary>
        public static byte[] NotificationIconReply(string package) =>
            Build(Notify, 15, w => w.WriteMessage(9, n => n.WriteMessage(14, m => m.WriteString(1, package))));

        public static byte[] DeviceInfoRequest() => Build(System, 2);
        public static byte[] BatteryRequest() => Build(System, 1);
        public static byte[] WatchfaceListRequest() => Build(Watchface, 0);
        public static byte[] ActivateWatchface(string id) => Build(Watchface, 1, w => w.WriteMessage(6, m => m.WriteString(2, id)));
        public static byte[] DeleteWatchface(string id) => Build(Watchface, 2, w => w.WriteMessage(6, m => m.WriteString(2, id)));

        public static byte[] InstallRequest(string id, int size) =>
            Build(Watchface, 4, w => w.WriteMessage(6, f => f.WriteMessage(6, m => m.WriteString(1, id).WriteVarint(2, size))));

        public static byte[] UploadRequest(byte[] md5, int size, long type = UploadTypeWatchface) =>
            Build(DataUpload, 0, w => w.WriteMessage(24, d => d.WriteMessage(1, m => m.WriteVarint(1, type).WriteBytes(2, md5).WriteVarint(3, size))));

        // ---- Застосунки .rpk (тип 20)

        public static byte[] RpkList() => Build(20, 0);
        public static byte[] RpkInstall(string id, uint versionCode, int size) =>
            Build(20, 1, w => w.WriteMessage(22, r => r.WriteMessage(2, m => m.WriteString(1, id).WriteVarint(2, versionCode).WriteVarint(3, size))));
        /// <summary>Пристрій на неї не відповідає</summary>
        public static byte[] RpkDelete(RpkInfo app) => Build(20, 3, w => w.WriteMessage(22, r => r.WriteMessage(5, m => m.WriteString(1, app.Id).WriteBytes(2, app.Sha))));

        static byte[] ToApp(long subtype, int field, RpkInfo app, System.Action<ProtoWriter> more = null) =>
            Build(20, subtype, w => w.WriteMessage(22, r => r.WriteMessage(field, m =>
            {
                m.WriteMessage(1, a => a.WriteString(1, app.Id).WriteBytes(2, app.Sha));
                more?.Invoke(m);
            })));
        public static byte[] LaunchApp(RpkInfo app) => ToApp(4, 6, app);
        /// <summary>«Телефон на зв'язку»: без цього застосунок не отримує повідомлень</summary>
        public static byte[] PhoneAppStatus(RpkInfo app) => ToApp(7, 8, app, m => m.WriteVarint(2, 1));
        public static byte[] MessageToApp(RpkInfo app, string text) => ToApp(8, 9, app, m => m.WriteString(2, text));

        /// <summary>Текст від застосунку на браслеті (20/9). Номер вкладеного поля невідомий, тому шукаємо за нашим id.</summary>
        public string TextFromApp(string id)
        {
            var box = Matches(20, 9) ? Root.Message(22) : null;
            if (box == null) return null;
            foreach (var n in box.Fields.Select(f => f.Number).Distinct())
            {
                var m = box.Message(n);
                if (m?.Message(1)?.String(1) != id || !(m.String(2) is string text)) continue;
                try { if (MiniJson.Parse(text) is Dictionary<string, object> d && d.TryGetValue("t", out var t) && t is string v) return v; }
                catch (System.Exception) { }
                return text;
            }
            return null;
        }
    }

    public sealed class WatchfaceEntry
    {
        public string Id; public bool IsActive; public bool CanDelete;
        /// <summary>Назва, як її показує браслет (може бути відсутня)</summary>
        public string Name;

        static WatchfaceEntry From(ProtoMessage m)
        {
            var id = m.String(1);
            return id == null ? null : new WatchfaceEntry { Id = id, Name = m.String(2), IsActive = m.Bool(3) ?? false, CanDelete = m.Bool(4) ?? false };
        }

        public static List<WatchfaceEntry> List(Command c)
        {
            var container = c.Root.MessageAt(6, 1);
            if (container != null)
            {
                var e = container.Messages(1).Select(From).Where(x => x != null).ToList();
                if (e.Count > 0) return e;
            }
            var six = c.Root.Message(6);
            return six == null ? new List<WatchfaceEntry>() : six.Messages(1).Select(From).Where(x => x != null).ToList();
        }
    }

    public sealed class UploadResponse
    {
        public long Status; public int ResumePosition; public int ChunkSize;
        public UploadResponse(Command c)
        {
            Status = c.Root.VarintAt(24, 2, 2) ?? 0;
            ResumePosition = (int)(c.Root.VarintAt(24, 2, 4) ?? 0);
            ChunkSize = (int)(c.Root.VarintAt(24, 2, 5) ?? 4096);
        }
    }

    public static class FileTransfer
    {
        /// <param name="type">тип файла — той самий, що в запиті на завантаження (16 — циферблат, 50 — значок сповіщення)</param>
        public static byte[] Stream(byte[] file, byte[] md5, int resume = 0, byte type = 0x10)
        {
            int start = System.Math.Min(System.Math.Max(resume, 0), file.Length);
            var body = new ByteBuilder().U8(0x00).U8(type).Add(md5).Le32(file.Length).Add(file, start, file.Length).ToArray();
            return new ByteBuilder().Add(body).Le32(Checksum.Crc32(body)).ToArray();
        }

        public static List<byte[]> Parts(byte[] stream, int chunkSize)
        {
            int partLen = chunkSize - 4;
            int total = (stream.Length + partLen - 1) / partLen;
            var parts = new List<byte[]>(total);
            int off = 0, index = 1;
            while (off < stream.Length)
            {
                int end = System.Math.Min(off + partLen, stream.Length);
                parts.Add(new ByteBuilder().Le16(total).Le16(index).Add(stream, off, end).ToArray());
                off = end; index++;
            }
            return parts;
        }

        public static List<byte[]> Parts(byte[] file, byte[] md5, int resume, int chunkSize, byte type = 0x10) =>
            Parts(Stream(file, md5, resume, type), chunkSize);
    }
}
