// SPDX-License-Identifier: LicenseRef-BandFace
// Застосунки .rpk на браслеті: перевірка файлу, список, встановлення й видалення (порт RpkFile.swift і RpkInstaller.swift).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace BandFace.Protocol
{
    public enum RpkErrorKind
    {
        /// <summary>Не .rpk; подробиці — лише для журналу</summary>
        InvalidFile, AlreadyInstalled, Rejected, TransferDenied, TooManyParts, MissingSha, BadResponse,
        /// <summary>Браслет сам повідомив, що не прийняв застосунок (код із 20/2)</summary>
        InstallFailed, InstallUnconfirmed, DeleteUnconfirmed,
    }

    public sealed class RpkException : Exception
    {
        public RpkErrorKind Kind { get; }
        public int Status { get; }
        public RpkException(RpkErrorKind kind, string detail = "", int status = 0) : base("rpk " + kind + " " + detail + (status != 0 ? " " + status : ""))
        {
            Kind = kind; Status = status;
        }
    }

    /// <summary>Наскільки пакет відповідає тому, що відомо про браслет (лише інформація, встановлення не блокує)</summary>
    public enum RpkCompatibility { Compatible, NotGuaranteed, NotForBand }

    /// <summary>Читаються лише manifest і значок; на браслет іде той самий підписаний архів без змін.</summary>
    public sealed class RpkFile
    {
        public byte[] Data { get; }
        public string Id { get; }
        public string Name { get; }
        public string VersionName { get; }
        public uint VersionCode { get; }
        /// <summary>PNG значка з пакета (null — немає)</summary>
        public byte[] Icon { get; }
        public List<string> Features { get; }
        public List<string> DeviceTypes { get; }
        public long? MinApiLevel { get; }
        public long? MinPlatformVersion { get; }
        public int Size => Data.Length;
        public byte[] Md5 { get { using (var m = MD5.Create()) return m.ComputeHash(Data); } }

        static readonly HashSet<string> KnownModules = new HashSet<string>(new[]
        {
            "fetch", "request", "uploadtask", "sensor", "geolocation", "router", "app", "configuration", "folme", "battery", "brightness",
            "interconnect", "vibrator", "cipher", "crypto", "device", "event", "file", "internal.messagecenter", "storage", "media",
            "prompt", "audio", "record",
        }.Select(x => "system." + x));
        const int KnownPlatformVersion = 1200, KnownApiLevel = 1;

        public RpkCompatibility Compatibility
        {
            get
            {
                if (!DeviceTypes.Contains("watch")) return DeviceTypes.Count == 0 ? RpkCompatibility.NotGuaranteed : RpkCompatibility.NotForBand;
                if (Features.Any(f => !KnownModules.Contains(f)) || MinApiLevel > KnownApiLevel || MinPlatformVersion > KnownPlatformVersion)
                    return RpkCompatibility.NotGuaranteed;
                return RpkCompatibility.Compatible;
            }
        }

        static RpkException Bad(string detail) => new RpkException(RpkErrorKind.InvalidFile, detail);

        public RpkFile(byte[] data)
        {
            if (data == null || data.Length < 22 || data.Length > 64 * 1024 * 1024) throw Bad("size must be 22 bytes to 64 MB");
            var manifest = RpkZip.Entry(data, "manifest.json", 1024 * 1024) ?? throw Bad("manifest.json missing");
            Dictionary<string, object> m;
            try
            {
                var text = new UTF8Encoding(false, true).GetString(manifest).TrimStart('\uFEFF');
                if (TooDeep(text)) throw Bad("manifest.json is nested too deep");
                m = MiniJson.Parse(text) as Dictionary<string, object>;
            }
            catch (Exception e) when (!(e is RpkException)) { throw Bad("cannot read manifest.json"); }
            if (m == null) throw Bad("cannot read manifest.json");
            string Str(string k) => m.TryGetValue(k, out var v) ? v as string : null;
            long? Num(string k) => long.TryParse(Str(k), out var v) ? v : (long?)null;
            List<object> Arr(string k) => m.TryGetValue(k, out var v) && v is List<object> l ? l : new List<object>();

            var id = Str("package"); var name = Str("name");
            if (string.IsNullOrEmpty(id) || id.Length > 255 || !Regex.IsMatch(id, @"\A[A-Za-z0-9_][A-Za-z0-9_.-]*\z") || string.IsNullOrWhiteSpace(name))
                throw Bad("manifest.json has no valid package or name");
            var code = Num("versionCode") ?? 1;
            if (code < 0 || code > uint.MaxValue) throw Bad("bad versionCode");
            Data = data; Id = id; Name = name;
            VersionName = Str("versionName") ?? ""; VersionCode = (uint)code;
            Features = Arr("features").Select(f => f is Dictionary<string, object> d && d.TryGetValue("name", out var n) ? n as string : null).Where(x => x != null).ToList();
            DeviceTypes = Arr("deviceTypeList").OfType<string>().ToList();
            MinApiLevel = Num("minAPILevel"); MinPlatformVersion = Num("minPlatformVersion");
            // значок необов'язковий: будь-яка проблема з ним — просто без значка
            var path = Str("icon")?.TrimStart('/');
            if (!string.IsNullOrEmpty(path))
                try
                {
                    var png = RpkZip.Entry(data, path, 512 * 1024);
                    if (png != null && png.Length > 8 && png[0] == 0x89 && png[1] == 0x50 && png[2] == 0x4E && png[3] == 0x47) Icon = png;
                }
                catch (RpkException) { }
        }

        /// <summary>Розбірник JSON рекурсивний: файл із безліччю вкладених дужок звалив би застосунок</summary>
        static bool TooDeep(string s)
        {
            int depth = 0; bool str = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (str) { if (c == '\\') i++; else if (c == '"') str = false; continue; }
                if (c == '"') str = true;
                else if (c == '{' || c == '[') { if (++depth > 64) return true; }
                else if (c == '}' || c == ']') depth--;
            }
            return false;
        }
    }

    /// <summary>Читання однієї назви з ZIP за центральним каталогом. ZIP64, багатотомні й зашифровані архіви не приймаються.</summary>
    static class RpkZip
    {
        static RpkException Bad(string detail) => new RpkException(RpkErrorKind.InvalidFile, detail);

        /// <summary>Вміст файлу з архіву (null — немає); розмір обмежено, контрольна сума перевіряється</summary>
        public static byte[] Entry(byte[] b, string target, int maxSize)
        {
            if (b.Length < 22) throw Bad("truncated ZIP");
            int floor = Math.Max(0, b.Length - 65557), end = -1;
            for (int i = b.Length - 22; i >= floor; i--)
                if (b.U32(i) == 0x06054b50 && i + 22 + b.U16(i + 20) == b.Length) { end = i; break; }
            if (end < 0) throw Bad("ZIP directory not found");
            int count = b.U16(end + 10);
            long length = b.U32(end + 12), start = b.U32(end + 16);
            if (b.U16(end + 4) != 0 || b.U16(end + 6) != 0 || b.U16(end + 8) != count || count == 65535 || start > end || length > end - start)
                throw Bad("ZIP64 or split ZIP unsupported");
            var name = Encoding.UTF8.GetBytes(target);
            long at = start, stop = start + length;
            byte[] result = null;
            for (int n = 0; n < count; n++)
            {
                if (at + 46 > stop || b.U32((int)at) != 0x02014b50) throw Bad("corrupt ZIP directory");
                int p = (int)at;
                int flags = b.U16(p + 8), method = b.U16(p + 10), nameLength = b.U16(p + 28);
                long crc = b.U32(p + 16), packed = b.U32(p + 20), size = b.U32(p + 24);
                long next = at + 46 + nameLength + b.U16(p + 30) + b.U16(p + 32);
                if (next > stop) throw Bad("truncated ZIP entry");
                if (Same(b, p + 46, nameLength, name))
                {
                    if (result != null) throw Bad("several entries " + target);
                    if ((flags & 1) != 0 || method != 0 && method != 8 || size <= 0 || size > maxSize || packed > 2L * maxSize)
                        throw Bad("unsupported or oversized " + target);
                    long local = b.U32(p + 42);
                    if (local + 30 > start || b.U32((int)local) != 0x04034b50 || b.U16((int)local + 8) != method || (b.U16((int)local + 6) & 1) != 0)
                        throw Bad("bad " + target + " header");
                    int localName = b.U16((int)local + 26);
                    long from = local + 30 + localName + b.U16((int)local + 28);
                    if (from > start || packed > start - from) throw Bad("truncated " + target);
                    if (!Same(b, (int)local + 30, localName, name)) throw Bad(target + " name mismatch");
                    var data = method == 0 ? b.Slice((int)from, (int)(from + packed)) : Inflate(b, (int)from, (int)packed, (int)size);
                    if (data.Length != size || Checksum.Crc32(data) != crc) throw Bad(target + " checksum mismatch");
                    result = data;
                }
                at = next;
            }
            if (at != stop) throw Bad("corrupt ZIP directory");
            return result;
        }

        static bool Same(byte[] b, int at, int length, byte[] name)
        {
            if (length != name.Length) return false;
            for (int i = 0; i < length; i++) if (b[at + i] != name[i]) return false;
            return true;
        }

        static byte[] Inflate(byte[] b, int from, int packed, int size)
        {
            try
            {
                using (var z = new DeflateStream(new MemoryStream(b, from, packed, false), CompressionMode.Decompress))
                {
                    // на байт більше за оголошений розмір: довше — архів зіпсовано
                    var r = new byte[size + 1];
                    int n = 0, k;
                    while (n < r.Length && (k = z.Read(r, n, r.Length - n)) > 0) n += k;
                    if (n != size) throw Bad("corrupt compressed data");
                    return r.Slice(0, size);
                }
            }
            catch (InvalidDataException) { throw Bad("corrupt compressed data"); }
        }
    }

    /// <summary>Застосунок зі списку браслета</summary>
    public sealed class RpkInfo
    {
        public string Id, Name;
        /// <summary>Байти від браслета: потрібні йому дослівно для запуску й видалення</summary>
        public byte[] Sha;
        /// <summary>null — браслет версії не віддав</summary>
        public uint? VersionCode;

        public static List<RpkInfo> List(Command c)
        {
            RpkOperations.CheckStatus(c);
            var list = c.Matches(20, 0) ? c.Root.MessageAt(22, 1) : null;
            if (list == null) throw new RpkException(RpkErrorKind.BadResponse, "no RPK list");
            return list.Messages(1).Select(m =>
            {
                var id = m.String(1);
                if (string.IsNullOrEmpty(id)) throw new RpkException(RpkErrorKind.BadResponse, "bad RPK list entry");
                var v = m.Varint(3);
                return new RpkInfo { Id = id, Name = m.String(5) ?? id, Sha = m.Bytes(2) ?? new byte[0], VersionCode = v.HasValue ? unchecked((uint)v.Value) : (uint?)null };
            }).ToList();
        }
    }

    /// <summary>Дії з застосунками у вже відкритій сесії</summary>
    public sealed class RpkOperations
    {
        readonly BandSession _s;
        public int InstallAttempts = 20, InstallDelayMs = 3000, DeleteAttempts = 12, DeleteDelayMs = 500, ResultWaitMs = 3000;
        public RpkOperations(BandSession session) { _s = session; }

        internal static void CheckStatus(Command c)
        {
            var status = c.Root.Varint(100);
            if (status.HasValue && status.Value != 0) throw new RpkException(RpkErrorKind.Rejected, "", unchecked((int)status.Value));
        }

        public async Task<List<RpkInfo>> ListAsync() => RpkInfo.List(await _s.CommandAsync(Command.RpkList(), 5000).ConfigureAwait(false));

        /// <param name="update">поверх встановленого: дозволено лише коли браслет віддав версію й у файлі вона новіша</param>
        public async Task<List<RpkInfo>> InstallAsync(RpkFile file, bool update, Action<int, int> progress)
        {
            // список — «по можливості»: якщо його формат інший, ніж очікуємо, встановлення все одно йде далі
            List<RpkInfo> current = null;
            try { current = await ListAsync().ConfigureAwait(false); }
            catch (RpkException) { }
            catch (BandException e) when (e.Kind != ErrorKind.Disconnected) { }
            var existing = current?.FirstOrDefault(x => x.Id == file.Id);
            if (existing != null && !(update && existing.VersionCode.HasValue && file.VersionCode > existing.VersionCode.Value))
                throw new RpkException(RpkErrorKind.AlreadyInstalled, file.Id);
            var start = await _s.CommandAsync(Command.RpkInstall(file.Id, file.VersionCode, file.Size)).ConfigureAwait(false);
            CheckStatus(start);
            var prepared = start.Root.VarintAt(22, 3, 1);
            if (prepared.HasValue && prepared.Value != 0) throw new RpkException(RpkErrorKind.Rejected, "", unchecked((int)prepared.Value));
            var md5 = file.Md5;
            var upload = await _s.CommandAsync(Command.UploadRequest(md5, file.Size, 0x40)).ConfigureAwait(false);
            CheckStatus(upload);
            var ack = upload.Root.MessageAt(24, 2);
            if (ack?.Varint(2) != 0) throw new RpkException(RpkErrorKind.TransferDenied);
            var echoed = ack.Bytes(1);
            if (echoed != null && !Protocol.Bytes.ConstantTimeEqual(echoed, md5)) throw new RpkException(RpkErrorKind.BadResponse, "MD5 mismatch");
            long resume = ack.Varint(4) ?? 0, chunk = ack.Varint(5) ?? 2048;
            if (resume < 0 || resume > file.Size || chunk <= 4 || chunk > 64000) throw new RpkException(RpkErrorKind.BadResponse, "bad transfer parameters");
            var parts = FileTransfer.Parts(file.Data, md5, (int)resume, (int)chunk, 0x40);
            if (parts.Count > 65535) throw new RpkException(RpkErrorKind.TooManyParts);
            await _s.SendFilePartsAsync(parts, progress).ConfigureAwait(false);
            // браслет розпаковує й реєструє застосунок і сам повідомляє про це (20/2); мовчить — далі все одно дивимось список
            await _s.WaitForAsync(20, 2, ResultWaitMs).ConfigureAwait(false);
            return await VerifyAsync(file.Id, true, update ? file.VersionCode : (uint?)null).ConfigureAwait(false);
        }

        public async Task<List<RpkInfo>> DeleteAsync(string id)
        {
            var current = await ListAsync().ConfigureAwait(false);
            var app = current.FirstOrDefault(x => x.Id == id);
            if (app == null) return current;
            if (app.Sha.Length == 0) throw new RpkException(RpkErrorKind.MissingSha);
            // на 20/3 браслет не відповідає: перевіряємо за списком
            await _s.SendAsync(Command.RpkDelete(app)).ConfigureAwait(false);
            return await VerifyAsync(id, false, null).ConfigureAwait(false);
        }

        async Task<List<RpkInfo>> VerifyAsync(string id, bool present, uint? version)
        {
            int failures = 0, total = present ? InstallAttempts : DeleteAttempts;
            for (int a = 0; a < total; a++)
            {
                if (a > 0) await Task.Delay(present ? InstallDelayMs : DeleteDelayMs).ConfigureAwait(false);
                if (present && _s.RpkResult is int result && result != 0) throw new RpkException(RpkErrorKind.InstallFailed, "", result);
                try
                {
                    var apps = await ListAsync().ConfigureAwait(false);
                    failures = 0;
                    if (apps.Any(x => x.Id == id && (version == null || x.VersionCode == version)) == present) return apps;
                }
                catch (Exception e) when (e is RpkException || e is BandException)
                {
                    if (e is BandException b && b.Kind == ErrorKind.Disconnected || ++failures >= 3) throw;
                }
            }
            throw new RpkException(present ? RpkErrorKind.InstallUnconfirmed : RpkErrorKind.DeleteUnconfirmed);
        }
    }
}
