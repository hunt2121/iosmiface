// SPDX-License-Identifier: LicenseRef-BandFace
// Файли циферблатів у zip-архіві. Архів визначається за вмістом (підпис PK), а не за розширенням:
// файл із розширенням .zip, який насправді не архів, відкривається як звичайний. Вкладені архіви не відкриваємо.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace BandFace.Creator
{
    static class ArchiveFaces
    {
        public sealed class Item
        {
            public string Name;
            public byte[] Data;
            public string FaceId;
            public int Size => Data.Length;
        }

        public enum Kind { Plain, Single, Choose, Failed }

        public sealed class Result
        {
            public Kind Kind;
            public List<Item> Items = new List<Item>();
            public string Message;
        }

        /// <summary>Не більше, ніж приймає сервер магазину</summary>
        const int MaxFile = 4 << 20;

        public static Result Resolve(byte[] data)
        {
            if (!IsZip(data)) return new Result { Kind = Kind.Plain };
            var items = Faces(data);
            if (items == null) return new Result { Kind = Kind.Failed, Message = S.Get("zipBroken") };
            if (items.Count == 0) return new Result { Kind = Kind.Failed, Message = S.Get("zipEmpty") };
            return new Result { Kind = items.Count == 1 ? Kind.Single : Kind.Choose, Items = items };
        }

        /// <summary>Підпис zip: PK 03 04 (з файлами) або PK 05 06 (порожній)</summary>
        public static bool IsZip(byte[] d) =>
            d != null && d.Length >= 4 && d[0] == 0x50 && d[1] == 0x4B && ((d[2] == 3 && d[3] == 4) || (d[2] == 5 && d[3] == 6));

        /// <summary>ID циферблата з заголовка (підпис 5A A5 34 12, цифри з 0x28); null — це не файл циферблата</summary>
        public static string FaceId(byte[] d)
        {
            if (d == null || d.Length < 0xA8 || BitConverter.ToUInt32(d, 0) != 0x1234A55A) return null;
            var sb = new System.Text.StringBuilder();
            for (int i = 0x28; i < 0x68; i++)
            {
                if (d[i] == 0) break;
                if (d[i] < 0x30 || d[i] > 0x39) return null;
                sb.Append((char)d[i]);
            }
            return sb.Length == 0 ? null : sb.ToString();
        }

        /// <summary>Файли циферблатів в архіві (.bin, .face з правильним заголовком). null — архів пошкоджено</summary>
        static List<Item> Faces(byte[] data)
        {
            var items = new List<Item>();
            try
            {
                using (var ms = new MemoryStream(data))
                using (var za = new ZipArchive(ms, ZipArchiveMode.Read))
                {
                    foreach (var e in za.Entries)
                    {
                        var name = Path.GetFileName(e.FullName);
                        if (string.IsNullOrEmpty(name) || name.StartsWith("._") || e.FullName.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)) continue;
                        if (!name.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".face", StringComparison.OrdinalIgnoreCase)) continue;
                        if (e.Length <= 0 || e.Length > MaxFile) continue;
                        byte[] file;
                        using (var s = e.Open())
                        using (var o = new MemoryStream((int)e.Length))
                        {
                            s.CopyTo(o);
                            file = o.ToArray();
                        }
                        var id = FaceId(file);
                        if (id != null) items.Add(new Item { Name = name, Data = file, FaceId = id });
                    }
                }
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is IOException || ex is NotSupportedException) { return null; }
            return items;
        }
    }
}
