// SPDX-License-Identifier: LicenseRef-BandFace
// Файли циферблатів у zip-архіві: визначення за вмістом, один/кілька/жодного, пошкоджений архів, службові файли.

using System;
using System.IO;
using System.IO.Compression;
using BandFace.Creator;
using Xunit;

namespace BandFace.EditorTests
{
    public class ArchiveFacesTests
    {
        static byte[] Face(string file) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Faces", file));

        static byte[] Zip(params (string name, byte[] data)[] files)
        {
            using (var ms = new MemoryStream())
            {
                using (var za = new ZipArchive(ms, ZipArchiveMode.Create, true))
                    foreach (var (name, data) in files)
                        using (var s = za.CreateEntry(name).Open()) s.Write(data, 0, data.Length);
                return ms.ToArray();
            }
        }

        [Fact]
        public void PlainFace_IsNotAnArchive()
        {
            var r = ArchiveFaces.Resolve(Face("BigWatch_UA.bin"));
            Assert.Equal(ArchiveFaces.Kind.Plain, r.Kind);
        }

        [Fact]
        public void FileNamedZipButNotAnArchive_IsOpenedAsPlain()
        {
            // розширення нічого не вирішує: вміст без підпису PK — звичайний файл
            var r = ArchiveFaces.Resolve(System.Text.Encoding.UTF8.GetBytes("це не архів"));
            Assert.Equal(ArchiveFaces.Kind.Plain, r.Kind);
        }

        [Fact]
        public void ArchiveWithOneFace_GivesThatFace()
        {
            var bin = Face("BigWatch_UA.bin");
            var r = ArchiveFaces.Resolve(Zip(("readme.txt", new byte[] { 1, 2, 3 }), ("kit/BigWatch.bin", bin)));
            Assert.Equal(ArchiveFaces.Kind.Single, r.Kind);
            Assert.Single(r.Items);
            Assert.Equal("BigWatch.bin", r.Items[0].Name);
            Assert.Equal(bin, r.Items[0].Data);
            Assert.False(string.IsNullOrEmpty(r.Items[0].FaceId));
        }

        [Fact]
        public void ArchiveWithSeveralFaces_AsksToChoose()
        {
            var a = Face("BigWatch_UA.bin");
            var b = Face("WhatTime_UA.bin");
            var r = ArchiveFaces.Resolve(Zip(("a.bin", a), ("b.face", b)));
            Assert.Equal(ArchiveFaces.Kind.Choose, r.Kind);
            Assert.Equal(2, r.Items.Count);
        }

        [Fact]
        public void ArchiveWithoutFaces_Fails()
        {
            var r = ArchiveFaces.Resolve(Zip(("readme.txt", new byte[] { 1 }), ("pic.png", new byte[] { 2, 3 })));
            Assert.Equal(ArchiveFaces.Kind.Failed, r.Kind);
            Assert.False(string.IsNullOrEmpty(r.Message));
        }

        [Fact]
        public void SystemAndNonFaceBinFiles_AreIgnored()
        {
            var bin = Face("BigWatch_UA.bin");
            var r = ArchiveFaces.Resolve(Zip(("__MACOSX/._a.bin", bin), ("junk.bin", new byte[] { 9, 9, 9, 9 }), ("good.bin", bin)));
            Assert.Equal(ArchiveFaces.Kind.Single, r.Kind);
            Assert.Equal("good.bin", r.Items[0].Name);
        }

        [Fact]
        public void DamagedArchive_Fails()
        {
            var r = ArchiveFaces.Resolve(new byte[] { 0x50, 0x4B, 3, 4, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22 });
            Assert.Equal(ArchiveFaces.Kind.Failed, r.Kind);
        }
    }
}
