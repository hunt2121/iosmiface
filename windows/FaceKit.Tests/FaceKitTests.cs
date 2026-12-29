// SPDX-License-Identifier: LicenseRef-BandFace
// Перевірки C#-порту компілятора: ті самі, що в Swift-версії, і прогін справжніх циферблатів.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BandFace.Faces;
using Xunit;

public class FaceKitTests
{
    static byte[] U(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public void ToIntLikeTinyXml()
    {
        Assert.Equal(12, Num.ToInt(U(" 12px")));
        Assert.Equal(-7, Num.ToInt(U("-7")));
        Assert.Equal(31, Num.ToInt(U("0x1F")));
        Assert.Null(Num.ToInt(U("abc")));
        Assert.True(Num.ToBool(U("True")));
        Assert.True(Num.ToBool(U("2")));
    }

    [Fact]
    public void RleRoundtrip()
    {
        var raw = new List<byte>();
        for (int i = 0; i < 5000; i++) { raw.Add((byte)((i / 37) % 7)); raw.Add((byte)(i % 3)); raw.Add(9); }
        var block = Rle.Block(raw.ToArray(), 3);
        Assert.Equal(raw.ToArray(), Rle.Decompress(block, 8, raw.Count, 3));
    }

    [Fact]
    public void PngRoundtrip()
    {
        int w = 37, h = 23;
        var px = new byte[w * h * 4];
        for (int i = 0; i < px.Length; i++) px[i] = (byte)((i * 7 + i / 13) & 0xFF);
        var img = Png.Decode(Png.Encode(w, h, px));
        Assert.NotNull(img);
        Assert.Equal(w, img.W); Assert.Equal(h, img.H); Assert.Equal(px, img.Px);
    }

    [Fact]
    public void IndexedPngDecodes()
    {
        var idx = new byte[] { 0, 1, 1, 0 };
        var pal = new byte[] { 255, 0, 0, 0, 0, 255 };
        var img = Png.Decode(Png.EncodeIndexed(2, 2, idx, pal));
        Assert.Equal(new byte[] { 255, 0, 0, 255, 0, 0, 255, 255, 0, 0, 255, 255, 255, 0, 0, 255 }, img.Px);
    }

    /// <summary>Новий циферблат із нуля → .bin → розпакування → знову .bin: результат однаковий (як у Swift-тесті).</summary>
    [Fact]
    public void BuildUnpackBuild()
    {
        int w = 20, h = 10;
        var px = new byte[w * h * 4];
        for (int i = 0; i < px.Length; i += 4) { px[i] = 200; px[i + 1] = (byte)(i % 256); px[i + 2] = 40; px[i + 3] = 255; }
        var manifest = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Watchface id=""123456789"" name=""Test"">
    <Resources>
        <Image name=""bg"" src=""bg.png"" compressMethod=""RLEReversed"" format=""indexed8"" recolorEnable=""false""/>
        <ImageArray name=""digits"" compressMethod=""RLEReversed"" format=""indexed8"" recolorEnable=""false"">
            <Image src=""d/0.png""/>
            <Image src=""d/1.png""/>
        </ImageArray>
        <DataItemImageNumber name=""hour"" source=""timeHour"" ref=""@digits"" totalDigits=""2"" decimalDigits=""0"" align=""left"" leadingZero=""true"" trailingZero=""false"" renderRule=""alwaysShow"" rotation=""0"" decimalOffsetX=""0"" space=""1""/>
        <DataItemText name=""t"" color=""#FF8800"" opacity=""80"" fontId=""misans"" fontWeight=""bold"" letterSpace=""1"" align=""center"" longMode=""clip"" style=""normal"" lineSpace=""2"" w=""100"" h=""30"" rotation=""0"" string=""Hi %s"">
            <Content source=""timeHour""/>
        </DataItemText>
    </Resources>
    <Theme type=""normal"" name=""main"" bgColor=""#000000"">
        <Layout ref=""@bg"" x=""0"" y=""0""/>
        <Layout ref=""@hour"" x=""10"" y=""20""/>
        <Layout ref=""@t"" x=""0"" y=""50""/>
    </Theme>
</Watchface>";
        var png = Png.Encode(w, h, px);
        var st = new MemoryStorage(new Dictionary<string, byte[]> { ["manifest.xml"] = U(manifest), ["bg.png"] = png, ["d/0.png"] = png, ["d/1.png"] = png });
        var bin = WatchfaceCompiler.Build(st);
        var o = new MemoryStorage();
        WatchfaceCompiler.Unpack(bin, o);
        Assert.True(o.Files.ContainsKey("manifest.xml"));
        Assert.Equal(bin, WatchfaceCompiler.Build(o));
    }

    /// <summary>Формат умови, перевірений на Band 11 (тести 12А і 12Б): «АБО» з «І» та двома джерелами</summary>
    [Fact]
    public void ConditionBytesAsVerifiedOnBand()
    {
        var manifest = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Watchface id=""123456789"" name=""Test"" hdr4=""0x10004"" hdr10=""0x903"" hdr14=""0x10000"">
    <Resources>
        <Condition name=""c"" logic_op=""or"">
            <Compare logic_op=""and""><Param source=""timeHour"" operators="">="" value=""22""/></Compare>
            <Compare logic_op=""and""><Param source=""timeHour"" operators=""&lt;"" value=""7""/><Param source=""systemStatusBattery"" operators=""=="" value=""5""/></Compare>
        </Condition>
        <Widget name=""a"" widgetName=""a"" groupType=""general"" w=""1"" h=""1""/>
        <Widget name=""b"" widgetName=""b"" groupType=""general"" w=""1"" h=""1""/>
        <Slot name=""s"" type=""condition"" condRef=""@c""><Item ref=""@a""/><Item ref=""@b""/></Slot>
    </Resources>
    <Theme type=""normal"" name=""main"" bgColor=""#000000""><Layout ref=""@s"" x=""0"" y=""0""/></Theme>
</Watchface>";
        var bin = WatchfaceCompiler.Build(new MemoryStorage(new Dictionary<string, byte[]> { ["manifest.xml"] = U(manifest) }));
        var expected = new byte[] {
            0, 0, 2, 0, 2, 0, 0, 0, 0x08, 0x11, 0x08, 0x41,
            1, 0, 1, 0, 0, 0, 0, 0,  2, 0, 0x08, 0x11, 22, 0, 0, 0,
            1, 0, 2, 0, 0, 0, 0, 0,  3, 0, 0x08, 0x11, 7, 0, 0, 0,  0, 0, 0x08, 0x41, 5, 0, 0, 0 };
        Assert.True(Enumerable.Range(0, bin.Length - expected.Length + 1).Any(i => bin.Skip(i).Take(expected.Length).SequenceEqual(expected)));
    }

    /// <summary>«Схід і захід»: частини разом дають правильний блок у кожну хвилину доби</summary>
    [Fact]
    public void SunLayersShowNextEvent()
    {
        var layers = SunLayers.Build();
        Assert.All(layers, l => Assert.True(l.Branches.Count <= SunLayers.MaxBranches));
        var v = new Dictionary<string, int>();
        Func<System.Tuple<string, string, int>, bool> ok = x => x.Item2 == "==" ? v[x.Item1] == x.Item3 : x.Item2 == ">=" ? v[x.Item1] >= x.Item3 : v[x.Item1] < x.Item3;
        foreach (var (rh, rm, sh, sm) in new[] { (7, 27, 15, 36), (2, 0, 23, 59), (11, 59, 13, 0), (4, 55, 21, 1), (6, 30, 19, 30) })
            for (int t = 0; t < 1440; t++)
            {
                v["timeHour"] = t / 60; v["timeMinute"] = t % 60;
                v["weatherCurrentSunRiseHour"] = rh; v["weatherCurrentSunRiseMinute"] = rm;
                v["weatherCurrentSunSetHour"] = sh; v["weatherCurrentSunSetMinute"] = sm;
                bool rise = false;
                foreach (var l in layers) if (l.Branches.Any(b => b.All(ok))) rise = l.Rise;
                Assert.Equal(!(t >= rh * 60 + rm && t < sh * 60 + sm), rise);
            }
    }

    /// <summary>Назва-переклад у заголовку (Band 11): збирається, розпаковується в HeaderName і збирається знову тим самим файлом</summary>
    [Fact]
    public void HeaderTranslationNameRoundtrip()
    {
        var manifest = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Watchface id=""123456789"" name=""@Translation_100663296"" hdr4=""0x10004"" hdr10=""0x903"" hdr14=""0x10000"" hdr1e=""0x2"">
    <HeaderName>
        <Item language=""en_US"" str=""Hello""/>
        <Item language=""uk_UA"" str=""Привіт""/>
    </HeaderName>
    <Resources>
    </Resources>
    <Theme type=""normal"" name=""main"" bgColor=""#000000"">
    </Theme>
</Watchface>";
        var bin = WatchfaceCompiler.Build(new MemoryStorage(new Dictionary<string, byte[]> { ["manifest.xml"] = U(manifest) }));
        Assert.Equal(0xFFFFFFFFu, bin.U32(0x68));
        Assert.Equal(0x6000000u, bin.U32(0x6C));
        int off = (int)bin.U32(0x74), len = (int)bin.U32(0x78);
        Assert.Equal(8 + 33 * 4 + 5 + 12, len);
        Assert.Contains("Hello", Encoding.UTF8.GetString(bin, off, len));
        var o = new MemoryStorage();
        WatchfaceCompiler.Unpack(bin, o);
        var xml = Encoding.UTF8.GetString(o.Files["manifest.xml"]);
        Assert.Contains("<HeaderName>", xml);
        Assert.Contains("language=\"uk_UA\" str=\"Привіт\"", xml);
        Assert.Equal(bin, WatchfaceCompiler.Build(o));
    }

    /// <summary>Фото з прозорістю → не більше 256 кольорів, прозорі пікселі лишаються прозорими (Б-1)</summary>
    [Fact]
    public void To256KeepsAlpha()
    {
        int w = 212, h = 520;
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int o = (y * w + x) * 4;
                px[o] = (byte)x; px[o + 1] = (byte)(y / 2); px[o + 2] = (byte)((x + y) & 255);
                px[o + 3] = (byte)(x < 10 ? 0 : x < 40 ? x * 6 : 255);
            }
        Assert.True(FaceCatalog.ColorCount(px) > 256);
        var q = Band10.To256(new RgbaImage(w, h, px));
        Assert.True(FaceCatalog.ColorCount(q.Px) <= 256);
        Assert.Equal(0, q.Px[3]);                       // x = 0 — прозорий
        Assert.Equal(255, q.Px[(100 * w + 100) * 4 + 3]);
        Assert.True(System.Math.Abs(q.Px[(100 * w + 100) * 4] - 100) <= 48);   // колір приблизно той самий
    }

    /// <summary>RGB565A8 із ≤256 кольорів перед збиранням без втрат стає indexed8, і .bin збирається (раніше такий фон ламав Band 10)</summary>
    [Fact]
    public void FixImagesMakesIndexed8()
    {
        int w = 64, h = 64;
        var px = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++) { int c = i % 40; px[i * 4] = (byte)(c * 6); px[i * 4 + 1] = (byte)(c * 3); px[i * 4 + 2] = (byte)c; px[i * 4 + 3] = 255; }
        var manifest = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Watchface id=""123456789"" name=""Bg"">
    <Resources>
        <Image name=""bg"" src=""bg.png"" compressMethod=""RLEReversed"" format=""RGB565A8"" recolorEnable=""false""/>
    </Resources>
    <Theme type=""normal"" name="""" bgColor=""#000000"">
        <Layout ref=""@bg"" x=""0"" y=""0""/>
    </Theme>
</Watchface>";
        var st = new MemoryStorage(new Dictionary<string, byte[]> { ["manifest.xml"] = U(manifest), ["bg.png"] = Png.Encode(w, h, px) });
        Assert.Equal(1, Band10.FixImages(st));
        Assert.Contains("format=\"indexed8\"", Encoding.UTF8.GetString(st.Files["manifest.xml"]));
        var bin = WatchfaceCompiler.Build(st);
        var o = new MemoryStorage();
        WatchfaceCompiler.Unpack(bin, o);
        Assert.Contains("format=\"indexed8\"", Encoding.UTF8.GetString(o.Files["manifest.xml"]));
        Assert.Empty(Band10.Untested(Xml.Parse(st.Files["manifest.xml"])));
    }

    /// <summary>Справжні циферблати: після першого розпакування й збирання наступні кола дають той самий .bin
    /// (перше коло може змінитися — RGB565A8 у exe не ідемпотентний).</summary>
    [Theory]
    [InlineData("BigWatch_UA.bin")]
    [InlineData("WhatTime_UA.bin")]
    public void RealFacesAreStable(string file)
    {
        var src = File.ReadAllBytes(Path.Combine(System.AppContext.BaseDirectory, "Faces", file));
        var a = new MemoryStorage();
        WatchfaceCompiler.Unpack(src, a);
        var bin1 = WatchfaceCompiler.Build(a);
        Assert.Equal(0x1234A55Au, bin1.U32(0));
        var b = new MemoryStorage();
        WatchfaceCompiler.Unpack(bin1, b);
        var bin2 = WatchfaceCompiler.Build(b);
        var c = new MemoryStorage();
        WatchfaceCompiler.Unpack(bin2, c);
        Assert.Equal(bin2, WatchfaceCompiler.Build(c));
        // ті самі елементи в тому самому порядку (номери ресурсів можуть відрізнятися: exe лишає пропуски в нумерації)
        string Tags(MemoryStorage m) => string.Join(",", Xml.Parse(m.Files["manifest.xml"]).First("Resources").Elements.Select(e => e.Tag));
        Assert.Equal(Tags(a), Tags(b));
    }

    /// <summary>Імпорт BigWatch_UA.bin й перекомпіляція без змін: превʼю тем лишаються як були (тема 1 — без превʼю),
    /// розмір не більший за вихідний, набір записів ресурсів той самий.</summary>
    [Fact]
    public void BigWatchRoundTripKeepsPreviewsAsIs()
    {
        var src = File.ReadAllBytes(Path.Combine(System.AppContext.BaseDirectory, "Faces", "BigWatch_UA.bin"));
        Assert.Equal(104610, src.Length);
        var a = new MemoryStorage();
        WatchfaceCompiler.Unpack(src, a);
        var ra = Xml.Parse(a.Files["manifest.xml"]);
        var themes = ra.All("Theme");
        Assert.True(themes.Count >= 2);
        Assert.True(themes[0].Has("preview"));
        Assert.False(themes[1].Has("preview"));   // у BigWatch тема 1 — без превʼю
        var bin = WatchfaceCompiler.Build(a);
        Assert.True(bin.Length <= 104610, "розмір " + bin.Length);
        var b = new MemoryStorage();
        WatchfaceCompiler.Unpack(bin, b);
        var rb = Xml.Parse(b.Files["manifest.xml"]);
        Assert.Equal(ra.First("Resources").Elements.Count(), rb.First("Resources").Elements.Count());
        var tb = rb.All("Theme");
        Assert.True(tb[0].Has("preview"));
        Assert.False(tb[1].Has("preview"));
    }

    /// <summary>Однакові блоки даних (картинка) пишуться один раз на весь файл, зокрема між normal і AOD;
    /// Layout у кожній темі лишається окремим записом, записи не пропадають.</summary>
    [Fact]
    public void SameBlocksSharedAcrossNormalAndAod()
    {
        int w = 120, h = 120;
        var px = new byte[w * h * 4];
        var rnd = new System.Random(5);
        for (int i = 0; i < px.Length; i += 4) { px[i] = (byte)rnd.Next(256); px[i + 1] = (byte)rnd.Next(256); px[i + 2] = (byte)rnd.Next(256); px[i + 3] = 255; }
        var png = Png.Encode(w, h, px);
        string M(bool aod) => @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Watchface id=""123456789"" name=""Test"">
    <Resources>
        <Image name=""bg"" src=""bg.png"" compressMethod=""RLEReversed"" format=""RGB565"" recolorEnable=""false""/>
    </Resources>
    <Theme type=""normal"" name=""main"" bgColor=""#000000""><Layout ref=""@bg"" x=""0"" y=""0""/></Theme>" +
            (aod ? @"
    <Theme type=""AOD"" name=""aod"" bgColor=""#000000""><Layout ref=""@bg"" x=""0"" y=""0""/></Theme>" : "") + @"
</Watchface>";
        byte[] Bin(bool aod) => WatchfaceCompiler.Build(new MemoryStorage(new Dictionary<string, byte[]> { ["manifest.xml"] = U(M(aod)), ["bg.png"] = png }));
        var one = Bin(false); var two = Bin(true);
        // друга тема додає лише записи таблиць і заголовок теми (близько 0,2 КБ), а не ще одну копію картинки (~28 КБ)
        Assert.True(two.Length - one.Length < 1000, "різниця " + (two.Length - one.Length));
        var o = new MemoryStorage();
        WatchfaceCompiler.Unpack(two, o);
        var root = Xml.Parse(o.Files["manifest.xml"]);
        var themes = root.All("Theme");
        Assert.Equal(2, themes.Count);
        Assert.Single(themes[0].All("Layout"));
        Assert.Single(themes[1].All("Layout"));
        Assert.Equal("AOD", themes[1].Str("type"));
    }

    /// <summary>Оптимальний розбір RLE: розпакування дає ті самі байти, серій коротших за 3 немає,
    /// а розмір не гірший за жадібного стискача (мінімальна серія 5) на тих самих даних.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RleOptimalRoundtripAndSize(int E)
    {
        var rnd = new System.Random(E);
        var raw = new List<byte>();
        for (int i = 0; i < 4000; i++)
        {
            int kind = rnd.Next(4);
            int len = kind == 0 ? rnd.Next(1, 3) : kind == 1 ? rnd.Next(3, 9) : kind == 2 ? rnd.Next(100, 300) : rnd.Next(1, 40);
            var el = new byte[E]; rnd.NextBytes(el);
            if (kind == 3) { for (int j = 0; j < len; j++) { rnd.NextBytes(el); raw.AddRange(el); } }
            else for (int j = 0; j < len; j++) raw.AddRange(el);
        }
        var data = raw.ToArray();
        var packed = Rle.Compress(data, E);
        Assert.Equal(data, Rle.Decompress(packed, 0, data.Length, E));
        // не гірше жадібного розбору: літерал + серії від 5 (оцінка зверху)
        Assert.True(packed.Length <= data.Length + data.Length / (127 * E) + 8);
    }

    // ---- перевірки «розпакувати й зібрати без змін» на готових циферблатах ----

    static byte[] RoundTrip(byte[] src)
    {
        var st = new MemoryStorage();
        WatchfaceCompiler.Unpack(src, st);
        return WatchfaceCompiler.Build(st);
    }

    static string FacePath(string file) => Path.Combine(System.AppContext.BaseDirectory, "Faces", file);

    /// <summary>Записи (тема, тип) у тому самому порядку: кількість і довжини; повертає суму довжин за темами.</summary>
    static long[] RecordBytesPerTheme(byte[] b, out int records)
    {
        uint U(int o) => System.BitConverter.ToUInt32(b, o);
        int nc = (int)U(0x18), nt = b[0x1C], off = 0xA8 + 4 * nc;
        var sums = new long[nt]; records = 0;
        for (int t = 0; t < nt; t++)
        {
            int cg = (int)((U(off + 0x9C) >> 2) & 0xFF);
            for (int ty = 0; ty < 10; ty++)
            {
                int c = (int)U(off + 8 + 8 * ty), o = (int)U(off + 12 + 8 * ty);
                for (int i = 0; i < c; i++) { sums[t] += U(o + 16 * i + 12); records++; }
            }
            off += 0xA0 + 4 * cg;
        }
        return sums;
    }

    [Fact]
    public void BigWatchRebuildIsSmall()
    {
        var src = File.ReadAllBytes(FacePath("BigWatch_UA.bin"));
        var bin = RoundTrip(src);
        Assert.True(bin.Length <= 85000, "розмір " + bin.Length);
        int ra, rb;
        RecordBytesPerTheme(src, out ra); RecordBytesPerTheme(bin, out rb);
        Assert.Equal(ra, rb);
    }

    /// <summary>Чужі циферблати для локальної перевірки (не в репозиторії): без файлів тест просто пропускається.</summary>
    static string KitDir([System.Runtime.CompilerServices.CallerFilePath] string me = "") => Path.Combine(Path.GetDirectoryName(me), "Faces", "kit");

    /// <summary>Приймання за набором користувача (лише локально): збирання БЕЗ превʼю ≤ еталона, записів стільки ж, пікселі збігаються.</summary>
    [Theory]
    [InlineData("ULTRA-v1.bin", 567575)]
    [InlineData("CHRONO_V1.bin", 71491)]
    [InlineData("BigWatch_UA.bin", 88040)]
    [InlineData("VISUAL_UA_nopreview.bin", 159820)]
    [InlineData("SimpleNext_v3.3.face", 297318)]
    [InlineData("WhatTime_UA.bin", 479323)]
    [InlineData("ORBIT_UA.bin", 209901)]
    public void KitAcceptance(string file, int expected)
    {
        var path = Path.Combine(KitDir(), "inputs", file);
        if (!File.Exists(path)) return;
        var src = File.ReadAllBytes(path);
        var a = new MemoryStorage();
        WatchfaceCompiler.Unpack(src, a);
        var root = Xml.Parse(a.Files["manifest.xml"]);
        foreach (var t in root.All("Theme")) t.Remove("preview");
        var st = new MemoryStorage(new Dictionary<string, byte[]>(a.Files)); st.Files["manifest.xml"] = Xml.Print(root);
        var rep = Band10.FixImagesReport(st);         // як у редакторі: усе в палітру (to256)
        System.Console.WriteLine(file + ": " + rep);
        var bin = WatchfaceCompiler.Build(st);
        try { Directory.CreateDirectory("/tmp/kit_out"); File.WriteAllBytes("/tmp/kit_out/" + file + ".out", bin); } catch { }
        System.Console.WriteLine(file + ": " + src.Length + " -> " + bin.Length + " (еталон " + expected + ")");
        // SimpleNext: в оригіналі останній кадр кожного нестисненого ImageArray обрізаний на 12 байт (вада exe); ми пишемо повний кадр: +40 Б
        int slack = file.StartsWith("SimpleNext") ? 60 : 0;
        Assert.True(bin.Length <= expected + slack, file + ": " + bin.Length + " > " + expected);
        int r0, r1;
        RecordBytesPerTheme(src, out r0); RecordBytesPerTheme(bin, out r1);
        var b = new MemoryStorage();
        WatchfaceCompiler.Unpack(bin, b);
        int common = 0;
        foreach (var kv in a.Files)
        {
            if (kv.Key == "manifest.xml" || !b.Files.TryGetValue(kv.Key, out var other)) continue;
            if (!kv.Value.SequenceEqual(other))                                        // лише округлення кольорів палітри
            {
                var pa = Png.Decode(kv.Value); var pb = Png.Decode(other);
                Assert.NotNull(pa); Assert.NotNull(pb);
                Assert.Equal(pa.W, pb.W); Assert.Equal(pa.H, pb.H);
                int dev = 0; for (int q = 0; q < pa.Px.Length; q++) dev = System.Math.Max(dev, System.Math.Abs(pa.Px[q] - pb.Px[q]));
                Assert.True(dev <= rep.MaxDeviation, kv.Key + ": відхилення " + dev + " > " + rep.MaxDeviation);
            }
            common++;
        }
        Assert.True(common > 0);
    }

    /// <summary>Новий ресурс, доданий до імпорту, отримує номер без збігів; номери наявних не змінюються.</summary>
    [Theory]
    [InlineData("BigWatch_UA.bin")]
    [InlineData("CHRONO_V1.bin")]
    public void NewImageInImportKeepsIdsAndHasNoCollisions(string file)
    {
        if (!File.Exists(FacePath(file))) return;
        var src = File.ReadAllBytes(FacePath(file));
        var st = new MemoryStorage();
        WatchfaceCompiler.Unpack(src, st);
        var names0 = Xml.Parse(st.Files["manifest.xml"]).First("Resources").Elements.Select(e => e.Str("name")).ToList();
        var root = Xml.Parse(st.Files["manifest.xml"]);
        var px = new byte[16 * 16 * 4]; var rnd = new System.Random(9);
        for (int i = 0; i < px.Length; i += 4) { px[i] = (byte)rnd.Next(256); px[i + 1] = (byte)rnd.Next(256); px[i + 2] = (byte)rnd.Next(256); px[i + 3] = 255; }
        st.Files["new_img.png"] = Png.Encode(16, 16, px);
        root.First("Resources").Add("Image").Set("name", "brand_new").Set("src", "new_img.png").Set("compressMethod", "RLEReversed").Set("format", "RGB565").Set("recolorEnable", false);
        root.All("Theme")[0].Add("Layout").Set("ref", "@brand_new").Set("x", 0).Set("y", 0);
        st.Files["manifest.xml"] = Xml.Print(root);
        var bin = WatchfaceCompiler.Build(st);
        var st2 = new MemoryStorage();
        WatchfaceCompiler.Unpack(bin, st2);
        var names1 = Xml.Parse(st2.Files["manifest.xml"]).First("Resources").Elements.Select(e => e.Str("name")).ToList();
        Assert.Equal(names1.Count, names1.Distinct().Count());                      // без збігів
        Assert.Equal(names0.Count + 1, names1.Count);
        foreach (var n in names0) Assert.Contains(n, names1);                       // номери наявних ті самі
    }

    /// <summary>Назви стилів: за замовчуванням «Style N» / «AOD»; задана назва пишеться в запис теми й читається назад; обрізка по межі символа.</summary>
    [Fact]
    public void StyleNamesRoundTrip()
    {
        string M(string n1, string n2) => @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Watchface id=""123456789"" name=""T"">
    <Resources/>
    <Theme type=""normal"" name=""" + n1 + @""" bgColor=""#000000""/>
    <Theme type=""AOD"" bgColor=""#000000""/>
    <Theme type=""normal"" name=""" + n2 + @""" bgColor=""#000000""/>
</Watchface>";
        string[] Names(string a, string b)
        {
            var bin = WatchfaceCompiler.Build(new MemoryStorage(new Dictionary<string, byte[]> { ["manifest.xml"] = U(M(a, b)) }));
            var st = new MemoryStorage(); WatchfaceCompiler.Unpack(bin, st);
            return Xml.Parse(st.Files["manifest.xml"]).All("Theme").Select(t => t.Str("name")).ToArray();
        }
        Assert.Equal(new[] { "Style 1", "AOD", "Style 2" }, Names("", ""));
        Assert.Equal(new[] { "Спорт", "AOD", "OnlySteps" }, Names("Спорт", "OnlySteps"));
        var longName = new string('я', 40);                       // 80 байтів → не більше 64 і без розрізаного символа
        var n = Names(longName, "x")[0];
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(n) <= 64 && n.All(c => c == 'я') && n.Length == 32);
    }

    /// <summary>SimpleNext: превʼю першої теми замінене на 134×328 indexed8 → превʼю лише в ній, файл не більший за ~еталон + 50 КБ (а не +441 КБ).</summary>
    [Fact]
    public void SimpleNextPreviewReplacedByKitSpec()
    {
        var path = Path.Combine(KitDir(), "inputs", "SimpleNext_v3.3.face");
        if (!File.Exists(path)) return;
        var a = new MemoryStorage();
        WatchfaceCompiler.Unpack(File.ReadAllBytes(path), a);
        var root = Xml.Parse(a.Files["manifest.xml"]);
        var themes = root.All("Theme");
        Assert.True(themes[0].Has("preview"));
        string oldRef = themes[0].Str("preview").Substring(1);
        var img = root.First("Resources").Elements.First(e => e.Str("name") == oldRef);
        var px = new byte[134 * 328 * 4]; var rnd = new System.Random(3);
        for (int y = 0; y < 328; y++) for (int x = 0; x < 134; x++)
        { int o = (y * 134 + x) * 4; byte v = (byte)((x / 8 * 16 + y / 8 * 5 + rnd.Next(2)) & 0xFF); px[o] = v; px[o + 1] = (byte)(255 - v); px[o + 2] = (byte)(v / 2); px[o + 3] = 255; }
        a.Files[img.Str("src")] = Png.Encode(134, 328, px);
        img.Set("format", "indexed8").Set("compressMethod", "RLEReversed");
        for (int t = 1; t < themes.Count; t++) themes[t].Remove("preview");
        a.Files["manifest.xml"] = Xml.Print(root);
        var bin = WatchfaceCompiler.Build(a);
        Assert.InRange(bin.Length, 297318, 297318 + 60 + 50000);
        var b = new MemoryStorage(); WatchfaceCompiler.Unpack(bin, b);
        var th = Xml.Parse(b.Files["manifest.xml"]).All("Theme");
        Assert.True(th[0].Has("preview"));
        for (int t = 1; t < th.Count; t++) Assert.False(th[t].Has("preview"));
    }

    // ---- метрики (джерела даних) ----

    [Fact]
    public void MetricsCountsAndTable()
    {
        int N(MetricCategory c) => MetricsCatalog.All.Count(m => m.Category == c);
        Assert.Equal(205, MetricsCatalog.All.Length);
        Assert.Equal(134, N(MetricCategory.Supported));
        Assert.Equal(16, N(MetricCategory.LuaOnly));
        Assert.Equal(13, N(MetricCategory.Unknown));
        Assert.Equal(34, N(MetricCategory.Unsupported));
        Assert.Equal(8, N(MetricCategory.TableError));
        Assert.DoesNotContain(MetricsCatalog.Search(""), m => m.Category == MetricCategory.TableError);
        // таблиця компілятора: усі записи, крім хибних; ID за довідником (Yesterday 0x1328, Tomorrow 0x1330)
        var table = FaceCatalog.Sources.ToDictionary(x => x.Item1, x => x.Item2, System.StringComparer.Ordinal);
        foreach (var m in MetricsCatalog.All)
        {
            if (m.Category == MetricCategory.TableError) Assert.False(table.ContainsKey(m.Name), m.Name);
            else if (m.Name != "healthCalorie") Assert.Equal(m.Id, table[m.Name]);
        }
        Assert.Equal((ushort)0x1328, table["miscdateYestarday"]);
        Assert.Equal((ushort)0x1330, table["miscdateTomorrow"]);
        // попередження «Дані не гарантовані»: цукор; тиск крові зависає браслет (unsupported)
        Assert.True(MetricsCatalog.ByName("healthBloodSugarValue").Unreliable);
        Assert.Equal(MetricCategory.Unsupported, MetricsCatalog.ByName("healthBloodSystolicPressureMmhg").Category);
        Assert.False(MetricsCatalog.ByName("timeHour").Unreliable);
    }

    [Fact]
    public void MetricsSearch()
    {
        var pulse = MetricsCatalog.Search("пульс");
        Assert.NotEmpty(pulse);
        Assert.Contains(pulse, m => m.Name.StartsWith("healthHeartRate"));
        Assert.Contains(MetricsCatalog.Search("0x1108"), m => m.Name == "timeHour");
        Assert.Contains(MetricsCatalog.Search("1108"), m => m.Name == "timeHour");
        Assert.Contains(MetricsCatalog.Search("0X1108"), m => m.Name == "timeHour");
        var w = MetricsCatalog.Search("WEATHER");
        Assert.NotEmpty(w);
        Assert.All(w, m => Assert.True(m.Name.ToLowerInvariant().Contains("weather") || m.Group == "weather"));
        // шукає одразу по всіх розділах: Lua, невідомі, непідтримувані теж у результаті
        Assert.Contains(w, m => m.Category == MetricCategory.LuaOnly);
        Assert.Contains(MetricsCatalog.Search("24H"), m => m.Category == MetricCategory.Unsupported);
        Assert.Equal(MetricsCatalog.Search("").Count, 205 - 8);
    }

    static byte[] MetricFace(string srcA, string srcB, out byte[] manifestOut)
    {
        var px = new byte[8 * 8 * 4]; for (int i = 0; i < px.Length; i += 4) { px[i] = (byte)(i % 200); px[i + 3] = 255; }
        var png = Png.Encode(8, 8, px);
        string M = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Watchface id=""123456789"" name=""M"">
    <Resources>
        <ImageArray name=""d"" compressMethod=""RLEReversed"" format=""indexed8"" recolorEnable=""false""><Image src=""a.png""/><Image src=""a.png""/></ImageArray>
        <DataItemImageNumber name=""n1"" source=""" + srcA + @""" ref=""@d"" totalDigits=""2"" decimalDigits=""0"" align=""left"" leadingZero=""false"" trailingZero=""false"" renderRule=""alwaysShow"" rotation=""0"" decimalOffsetX=""0"" space=""0""/>
        <DataItemImageNumber name=""n2"" source=""" + srcB + @""" ref=""@d"" totalDigits=""2"" decimalDigits=""0"" align=""left"" leadingZero=""false"" trailingZero=""false"" renderRule=""alwaysShow"" rotation=""0"" decimalOffsetX=""0"" space=""0""/>
    </Resources>
    <Theme type=""normal"" name=""x"" bgColor=""#000000""><Layout ref=""@n1"" x=""0"" y=""0""/><Layout ref=""@n2"" x=""0"" y=""20""/></Theme>
</Watchface>";
        manifestOut = U(M);
        return WatchfaceCompiler.Build(new MemoryStorage(new Dictionary<string, byte[]> { ["manifest.xml"] = manifestOut, ["a.png"] = png }));
    }

    /// <summary>Метрики з розділів «не підтримуються» й невідомий ID: імпорт зберігає ID, збирання назад — байт у байт.</summary>
    [Fact]
    public void ImportKeepsUnsupportedAndUnknownMetricIds()
    {
        var bin = MetricFace("timeHour24H", "1241", out _);     // 0x1130 (не підтримується) і невідомий 0x1241
        var st = new MemoryStorage(); WatchfaceCompiler.Unpack(bin, st);
        var m = System.Text.Encoding.UTF8.GetString(st.Files["manifest.xml"]);
        Assert.Contains("source=\"timeHour24H\"", m);
        Assert.Contains("source=\"1241\"", m);                // невідомий ID — числом, не підміняється й не відкидається
        Assert.Equal("0x1241", MetricsCatalog.UnknownIdHex("1241"));
        Assert.Null(MetricsCatalog.UnknownIdHex("timeHour"));
        Assert.Equal(bin, WatchfaceCompiler.Build(st));
        // сам ID у записі DataItem (перші 2 байти) — 0x1130 і 0x1241
        var ids = new List<int>();
        for (int i = 0; i + 2 < bin.Length; i++) { int v = bin[i] | bin[i + 1] << 8; if (v == 0x1130 || v == 0x1241) ids.Add(v); }
        Assert.Contains(0x1130, ids); Assert.Contains(0x1241, ids);
    }

    [Fact]
    public void MetricSectionsRules()
    {
        // за замовчуванням: «підтримуються» відкрито (134), Lua — лише підпис, невідомі й непідтримувані сховані
        var d = MetricsCatalog.Sections("", false, false);
        Assert.Equal(134, d.First(x => x.Category == MetricCategory.Supported).Items.Count);
        var lua = d.First(x => x.Category == MetricCategory.LuaOnly);
        Assert.Empty(lua.Items); Assert.Equal(16, lua.Total);
        Assert.Empty(d.First(x => x.Category == MetricCategory.Unknown).Items);
        Assert.Empty(d.First(x => x.Category == MetricCategory.Unsupported).Items);
        var all = MetricsCatalog.Sections("", true, true);
        Assert.Equal(13, all.First(x => x.Category == MetricCategory.Unknown).Items.Count);
        Assert.Equal(34, all.First(x => x.Category == MetricCategory.Unsupported).Items.Count);
        Assert.All(all.SelectMany(x => x.Items).Where(m => m.Category == MetricCategory.LuaOnly), m => Assert.False(MetricsCatalog.Pickable(m)));
        // пошук іде по всіх розділах і ховає порожні
        var s = MetricsCatalog.Sections("24H", false, false);
        Assert.Contains(s, x => x.Category == MetricCategory.Unsupported && x.Items.Any(m => m.Name == "timeHour24H"));
        Assert.DoesNotContain(s, x => x.Items.Count == 0);
        Assert.True(MetricsCatalog.NeedsWarning(MetricsCatalog.ByName("timeHour24H")));
        Assert.False(MetricsCatalog.NeedsWarning(MetricsCatalog.ByName("timeHour")));
    }

    /// <summary>Еталонний повний перебір (rle_opt.c) — те саме, що швидкий розбір за O(N).</summary>
    static byte[] RleReference(byte[] src, int E)
    {
        int N = (src.Length + E - 1) / E; var s = new byte[N * E]; System.Array.Copy(src, s, src.Length);
        var rl = new int[N + 1];
        for (int i = N - 1; i >= 0; i--) { bool same = i + 1 < N; if (same) for (int k = 0; k < E; k++) if (s[i * E + k] != s[(i + 1) * E + k]) { same = false; break; } rl[i] = same ? rl[i + 1] + 1 : 1; }
        var f = new int[N + 1]; var ch = new int[N + 1];
        for (int i = N - 1; i >= 0; i--)
        {
            int best = int.MaxValue, bc = 0; int kmax = System.Math.Min(127, rl[i]);
            for (int k = 1; k <= kmax; k++) { int c = 1 + E + f[i + k]; if (c < best) { best = c; bc = k; } }
            for (int k = 1; k <= 127 && i + k <= N; k++) { int c = 1 + k * E + f[i + k]; if (c < best) { best = c; bc = -k; } }
            f[i] = best; ch[i] = bc;
        }
        var o = new List<byte>();
        for (int i = 0; i < N;) { int c = ch[i]; if (c > 0) { o.Add((byte)c); for (int j = 0; j < E; j++) o.Add(s[i * E + j]); i += c; } else { int k = -c; o.Add((byte)(0x80 | k)); for (int j = 0; j < k * E; j++) o.Add(s[i * E + j]); i += k; } }
        return o.ToArray();
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public void RleFastMatchesReference(int E)
    {
        var rnd = new System.Random(100 + E);
        for (int round = 0; round < 40; round++)
        {
            var raw = new List<byte>();
            int parts = rnd.Next(1, 60);
            for (int i = 0; i < parts; i++)
            {
                int kind = rnd.Next(5); int len = kind == 0 ? rnd.Next(1, 3) : kind == 1 ? rnd.Next(2, 9) : kind == 2 ? rnd.Next(100, 400) : kind == 3 ? rnd.Next(1, 200) : rnd.Next(120, 140);
                var el = new byte[E]; for (int j = 0; j < E; j++) el[j] = (byte)rnd.Next(rnd.Next(2) == 0 ? 3 : 256);
                for (int j = 0; j < len; j++) { if (kind == 3) for (int q = 0; q < E; q++) el[q] = (byte)rnd.Next(256); raw.AddRange(el); }
            }
            if (round % 5 == 0 && raw.Count > E) raw.RemoveRange(raw.Count - 1, 1);    // неповний останній елемент
            var data = raw.ToArray();
            Assert.Equal(RleReference(data, E), Rle.Compress(data, E));
        }
    }

    static Dictionary<(int, int), List<(uint id, byte[] data)>> Records(byte[] b)
    {
        uint U(int o) => System.BitConverter.ToUInt32(b, o);
        var res = new Dictionary<(int, int), List<(uint, byte[])>>();
        int nc = (int)U(0x18), nt = b[0x1C], off = 0xA8 + 4 * nc;
        for (int t = 0; t < nt; t++)
        {
            int cg = (int)((U(off + 0x9C) >> 2) & 0xFF);
            for (int ty = 0; ty < 10; ty++)
            {
                var l = new List<(uint, byte[])>();
                int c = (int)U(off + 8 + 8 * ty), o = (int)U(off + 12 + 8 * ty);
                for (int i = 0; i < c; i++) { int ro = (int)U(o + 16 * i + 8), rl = (int)U(o + 16 * i + 12); l.Add((U(o + 16 * i), b.Skip(ro).Take(rl).ToArray())); }
                res[(t, ty)] = l;
            }
            off += 0xA0 + 4 * cg;
        }
        return res;
    }

    /// <summary>Lua-циферблат MultiTool-V5 (локально): без змін після імпорту — ті самі розміри картинок, записи віджетів, номери й байти файлів;
    /// файлів в AOD немає, дублів File немає, «невикористані» картинки лишаються.</summary>
    [Theory]
    [InlineData("MultiTool-V5.bin")]
    [InlineData("MOSAIC_V2.bin")]
    public void LuaFaceRoundTripKeepsIdsSizesAndFiles(string file)
    {
        var path = FacePath(file);
        if (!File.Exists(path)) return;
        var src = File.ReadAllBytes(path);
        var bin = RoundTrip(src);
        var a = Records(src); var b = Records(bin);
        foreach (var k in a.Keys)
        {
            Assert.Equal(a[k].Select(x => x.id), b[k].Select(x => x.id));                       // ті самі номери й кількість, без дублів
            if (k.Item2 == 2)                                                                  // розміри зображень
                for (int i = 0; i < a[k].Count; i++)
                    Assert.Equal(new[] { a[k][i].data[4], a[k][i].data[5], a[k][i].data[6], a[k][i].data[7] }, new[] { b[k][i].data[4], b[k][i].data[5], b[k][i].data[6], b[k][i].data[7] });
            else if (k.Item2 != 3)                                                             // решта — байти як в оригіналі (різниця лише в RLE-блоках картинок)
                for (int i = 0; i < a[k].Count; i++) Assert.Equal(a[k][i].data, b[k][i].data);
        }
        foreach (var k in a.Keys.Where(k => k.Item2 == 5)) Assert.Equal(a[k].Count, b[k].Count);   // кількість File в кожній темі як в оригіналі (в AOD — 0)
        Assert.Equal(a[(0, 5)].Select(x => x.id).Distinct().Count(), b[(0, 5)].Select(x => x.id).Distinct().Count());
        Assert.True(bin.Length <= src.Length);
    }

    /// <summary>Кути з десятими («-130.9») і параметр поза 30..1000 переживають імпорт → збирання без змін</summary>
    [Fact]
    public void PointerAnglesWithTenthsAndParamAreKept()
    {
        var px = new byte[8 * 8 * 4]; for (int i = 0; i < px.Length; i += 4) { px[i] = (byte)(i % 200); px[i + 3] = 255; }
        string M = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Watchface id=""123456789"" name=""P"">
    <Resources>
        <Image name=""h"" src=""a.png"" compressMethod=""RLEReversed"" format=""indexed8"" recolorEnable=""false""/>
        <DataItemPointer name=""p"" source=""timeHour"" ref=""@h"" param=""0"" renderRule=""alwaysShow"" pivotX=""43"" pivotY=""43"" angleStart=""-130.9"" angleRange=""261.4""/>
    </Resources>
    <Theme type=""normal"" name=""x"" bgColor=""#000000""><Layout ref=""@p"" x=""0"" y=""0""/></Theme>
</Watchface>";
        var bin = WatchfaceCompiler.Build(new MemoryStorage(new Dictionary<string, byte[]> { ["manifest.xml"] = U(M), ["a.png"] = Png.Encode(8, 8, px) }));
        var st = new MemoryStorage(); WatchfaceCompiler.Unpack(bin, st);
        var m = System.Text.Encoding.UTF8.GetString(st.Files["manifest.xml"]);
        Assert.Contains("angleStart=\"-130.9\"", m);
        Assert.Contains("angleRange=\"261.4\"", m);
        Assert.Contains("param=\"0\"", m);
        Assert.Equal(bin, WatchfaceCompiler.Build(st));
    }

    /// <summary>Усі ARGB-зображення й масиви → палітра (to256): ≤256 кольорів — точно, інакше з округленням; звіт каже скільки й наскільки.</summary>
    [Fact]
    public void FixImagesReportsRounding()
    {
        byte[] Img(int colors, int seed)
        {
            var px = new byte[40 * 40 * 4]; var rnd = new System.Random(seed);
            for (int i = 0; i < 40 * 40; i++) { int c = rnd.Next(colors); px[i * 4] = (byte)(c * 7); px[i * 4 + 1] = (byte)(c >> 4); px[i * 4 + 2] = (byte)(c * 3); px[i * 4 + 3] = 255; }
            return Png.Encode(40, 40, px);
        }
        string M = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Watchface id=""123456789"" name=""F""><Resources>
<Image name=""few"" src=""few.png"" compressMethod=""RLEReversed"" format=""RGBA32"" recolorEnable=""false""/>
<Image name=""many"" src=""many.png"" compressMethod=""RLEReversed"" format=""RGBA32"" recolorEnable=""false""/>
<ImageArray name=""arrOk"" compressMethod=""RLEReversed"" format=""RGBA32"" recolorEnable=""false""><Image src=""few.png""/><Image src=""few.png""/></ImageArray>
</Resources><Theme type=""normal"" name=""x"" bgColor=""#000000""><Layout ref=""@few"" x=""0"" y=""0""/></Theme></Watchface>";
        var st = new MemoryStorage(new Dictionary<string, byte[]> { ["manifest.xml"] = U(M), ["few.png"] = Img(30, 1), ["many.png"] = Img(1000, 2) });
        var few0 = Png.Decode(st.Files["few.png"]);
        var rep = Band10.FixImagesReport(st);
        Assert.Equal(3, rep.Converted);                                   // усі три ресурси — у палітру
        Assert.Equal(1, rep.Rounded);                                     // округлення було лише в «many»
        Assert.InRange(rep.MaxDeviation, 1, 64);
        Assert.Equal(few0.Px, Png.Decode(st.Files["few.png"]).Px);        // ≤256 кольорів — точно
        Assert.Contains("з округленням кольорів: 1", rep.ToString());
    }

    /// <summary>To256: стабільне сортування (як у iOS) — однакові байти в C# і Swift. Контрольні суми зняті з поточної реалізації.</summary>
    [Theory]
    [InlineData(120, 120, 1u, "11BEDC5A3A7E75EA")]
    [InlineData(200, 150, 2u, "5D9C2BCED87105CF")]
    [InlineData(64, 64, 3u, "40BFB9A576839659")]
    public void To256OutputIsUnchanged(int w, int h, uint seed, string hash)
    {
        var px = new byte[w * h * 4]; uint s = seed;
        for (int i = 0; i < w * h; i++)
        {
            for (int k = 0; k < 4; k++) { s = unchecked(s * 1664525u + 1013904223u); px[i * 4 + k] = (byte)(s >> 24); }
            if (i % 7 == 0) px[i * 4 + 3] = (byte)(px[i * 4 + 3] % 8);
        }
        var q = Band10.To256(new RgbaImage(w, h, px));
        Assert.StartsWith(hash, System.Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(q.Px)));
    }

    /// <summary>SimpleNext (локально): час To256 для всіх зображень із понад 256 кольорами; тест лише вимірює й перевіряє, що вкладається в 5 с.</summary>
    [Fact]
    public void To256SimpleNextTiming()
    {
        var path = Path.Combine(KitDir(), "inputs", "SimpleNext_v3.3.face");
        if (!File.Exists(path)) return;
        var st = new MemoryStorage(); WatchfaceCompiler.Unpack(File.ReadAllBytes(path), st);
        var imgs = st.Files.Where(k => k.Key.EndsWith(".png")).Select(k => Png.Decode(k.Value)).Where(i => i != null && FaceCatalog.ColorCount(i.Px) > 256).ToList();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        foreach (var i in imgs) Band10.To256(i);
        System.Console.WriteLine("SimpleNext: To256 для " + imgs.Count + " зображень: " + sw.ElapsedMilliseconds + " мс");
        Assert.True(sw.ElapsedMilliseconds < 5000);
    }

    // ---- переклади Windows (BandFace/Strings.cs і BandFace/Editor/EditorStrings.cs) ----

    static string BandFaceDir([System.Runtime.CompilerServices.CallerFilePath] string me = "") => Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(me)), "BandFace");

    /// <summary>Записи виду ["ключ"] = new[] { "uk", "en", "ru" } (із урахуванням коментарів і екранованих лапок)</summary>
    static List<(string key, List<string> vals)> ParseStrings(string file)
    {
        var t = File.ReadAllText(file, Encoding.UTF8);
        var res = new List<(string, List<string>)>();
        var head = new System.Text.RegularExpressions.Regex(@"\[""([A-Za-z0-9_]+)""\]\s*=\s*new\[\]\s*\{");
        foreach (System.Text.RegularExpressions.Match m in head.Matches(t))
        {
            var vals = new List<string>();
            int i = m.Index + m.Length;
            while (i < t.Length && t[i] != '}')
            {
                if (t[i] == '"')
                {
                    var sb = new StringBuilder(); i++;
                    while (i < t.Length && t[i] != '"') { if (t[i] == '\\' && i + 1 < t.Length) { sb.Append(t[i + 1]); i += 2; } else sb.Append(t[i++]); }
                    vals.Add(sb.ToString()); i++;
                }
                else i++;
            }
            res.Add((m.Groups[1].Value, vals));
        }
        return res;
    }

    [Theory]
    [InlineData("Strings.cs")]
    [InlineData("Editor/EditorStrings.cs")]
    public void WindowsTranslationsAreComplete(string file)
    {
        var path = Path.Combine(BandFaceDir(), file);
        var entries = ParseStrings(path);
        Assert.True(entries.Count > 100, file + ": розібрано " + entries.Count);
        Assert.Equal(entries.Count, entries.Select(e => e.key).Distinct().Count());                 // без повторів ключів
        var ph = new System.Text.RegularExpressions.Regex(@"\{(\d+)\}");
        foreach (var (key, vals) in entries)
        {
            Assert.True(vals.Count == 3, file + ": «" + key + "» має " + vals.Count + " мов(и), потрібно 3 (uk, en, ru)");
            Assert.All(vals, v => Assert.False(string.IsNullOrWhiteSpace(v), file + ": порожнє значення в «" + key + "»"));
            var sets = vals.Select(v => string.Join(",", ph.Matches(v).Cast<System.Text.RegularExpressions.Match>().Select(x => x.Groups[1].Value).OrderBy(x => x))).Distinct().ToList();
            Assert.True(sets.Count == 1, file + ": плейсхолдери {n} у «" + key + "» не збігаються між мовами");
        }
    }

    /// <summary>Лише звіт: ключі, яких не видно в коді (складені ключі з префіксом на кшталт "grp2_" + x враховано). Нічого не видаляє.</summary>
    [Fact]
    public void ReportWindowsKeysMissingFromCode()
    {
        var dir = BandFaceDir();
        var codeFiles = Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)).ToList();
        // у файлах перекладів беремо лише код, а не самі записи (складені ключі на кшталт "app_" + назва складаються там же)
        bool IsStringsFile(string f) => f.EndsWith("Strings.cs");
        var code = string.Join("\n", codeFiles.SelectMany(f => File.ReadAllLines(f, Encoding.UTF8).Where(l => !IsStringsFile(f) || !System.Text.RegularExpressions.Regex.IsMatch(l, @"^\s*\[""[A-Za-z0-9_]+""\]\s*=\s*new\[\]\s*\{"))));
        var lits = new HashSet<string>(System.Text.RegularExpressions.Regex.Matches(code, @"""([A-Za-z0-9_]+)""").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value));
        var prefixes = lits.Where(l => l.EndsWith("_") && l.Length >= 3).ToList();           // складені ключі: "src_" + назва тощо
        var unused = new List<string>();
        foreach (var file in new[] { "Strings.cs", "Editor/EditorStrings.cs" })
            foreach (var (key, _) in ParseStrings(Path.Combine(dir, file)))
                if (!lits.Contains(key) && !prefixes.Any(p => key.StartsWith(p, System.StringComparison.Ordinal))) unused.Add(file + ": " + key);
        System.Console.WriteLine("Ключі перекладу, яких не видно в коді (" + unused.Count + "):\n" + string.Join("\n", unused));
    }

    /// <summary>Band 10: числове джерело в тексті браслета — «%d» (із «%s» прошивка падала), рядкове — «%s».</summary>
    [Fact]
    public void TextPlaceholdersMatchSourceType()
    {
        var manifest = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Watchface id=""123456789"" name=""T"">
    <Resources>
        <DataItemText name=""a"" color=""#FFFFFF"" opacity=""100"" fontId=""misans"" fontWeight=""normal"" fontSize=""18"" letterSpace=""0"" align=""left"" longMode=""clip"" style=""normal"" lineSpace=""0"" w=""100"" h=""20"" rotation=""0"" string=""Min %s"">
            <Content source=""timeMinute""/>
        </DataItemText>
        <DataItemText name=""b"" color=""#FFFFFF"" opacity=""100"" fontId=""misans"" fontWeight=""normal"" fontSize=""18"" letterSpace=""0"" align=""left"" longMode=""clip"" style=""normal"" lineSpace=""0"" w=""100"" h=""20"" rotation=""0"" string=""%d %d 100%%"">
            <Content source=""dateWeekStringShortPascalEN""/>
            <Content source=""timeHour""/>
        </DataItemText>
    </Resources>
    <Theme type=""normal"" name=""m"" bgColor=""#000000"">
        <Layout ref=""@a"" x=""0"" y=""0""/>
        <Layout ref=""@b"" x=""0"" y=""30""/>
    </Theme>
</Watchface>";
        var bin = WatchfaceCompiler.Build(new MemoryStorage(new Dictionary<string, byte[]> { ["manifest.xml"] = U(manifest) }));
        var o = new MemoryStorage();
        WatchfaceCompiler.Unpack(bin, o);
        var m = Encoding.UTF8.GetString(o.Files["manifest.xml"]);
        Assert.Contains("string=\"Min %d\"", m);
        Assert.Contains("string=\"%s %d 100%%\"", m);
    }

    /// <summary>Band 10: справжні ваги тексту браслета (перевірено на браслеті 12.12.2026).</summary>
    [Fact]
    public void BandFontRulesEffectiveWeights()
    {
        Assert.Equal("regular", BandFontRules.Effective("misans", "bold").Weight);
        Assert.Equal("regular", BandFontRules.Effective("misans", "heavy").Weight);
        Assert.Equal("demibold", BandFontRules.Effective("misans", "demibold").Weight);
        Assert.True(BandFontRules.Effective("misans", "semibold").Broken);
        Assert.False(BandFontRules.Effective("misanslatin", "semibold").Broken);
        Assert.Equal(new[] { "regular", "demibold" }, BandFontRules.WorkingWeights("misans"));
        Assert.Equal(new[] { "regular" }, BandFontRules.WorkingWeights("notosans"));
    }

    /// <summary>Старий формат (версія 0, запис теми 0x58): після збереження циферблат знову відкривається й нічого не губить;
    /// відкривається й файл, який редактор раніше зберіг із версією 0 і записами 0xA0.</summary>
    [Fact]
    public void OldFormatReopensAfterSave()
    {
        var manifest = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Watchface id=""123456789"" name=""Old"">
    <Resources><Image name=""a"" src=""a.png"" compressMethod=""none"" format=""indexed8"" recolorEnable=""false""/></Resources>
    <Theme type=""normal"" name=""main"" bgColor=""#000000"" preview=""@a""><Layout ref=""@a"" x=""3"" y=""4""/></Theme>
    <Theme type=""AOD"" name=""AOD"" bgColor=""#000000""><Layout ref=""@a"" x=""5"" y=""6""/></Theme>
</Watchface>";
        var px = new byte[8 * 6 * 4];
        for (int i = 0; i < px.Length; i++) px[i] = (byte)(i % 4 == 3 ? 255 : i);
        var modern = WatchfaceCompiler.Build(new MemoryStorage(new Dictionary<string, byte[]> { ["manifest.xml"] = U(manifest), ["a.png"] = Png.Encode(8, 6, px) }));
        var broken = (byte[])modern.Clone(); Bytes.Put32(broken, 4, 0);
        // справжній старий файл: записи тем по 0x58, усі зміщення менші на 2 × 0x48
        const int cut = 2 * 0x48;
        var old = modern.Take(0xA8 + 0x58).Concat(modern.Skip(0xA8 + 0xA0).Take(0x58)).Concat(modern.Skip(0xA8 + 2 * 0xA0)).ToArray();
        void Move(int o) { if (old.U32(o) != 0) Bytes.Put32(old, o, old.U32(o) - cut); }
        Bytes.Put32(old, 4, 0); Move(0x20);
        for (int t = 0; t < 2; t++)
        {
            int e = 0xA8 + 0x58 * t; Move(e + 4);
            for (int k = 0; k < 10; k++)
            {
                Move(e + 12 + 8 * k);
                for (int i = 0; i < (int)old.U32(e + 8 + 8 * k); i++) Move((int)old.U32(e + 12 + 8 * k) + 16 * i + 8);
            }
        }
        foreach (var src in new[] { old, broken })
        {
            var first = new MemoryStorage(); WatchfaceCompiler.Unpack(src, first);
            var saved = WatchfaceCompiler.Build(first);
            Assert.Equal(0x10000u, saved.U32(4));
            var again = new MemoryStorage(); WatchfaceCompiler.Unpack(saved, again);
            var m = Encoding.UTF8.GetString(again.Files["manifest.xml"]);
            Assert.Contains("type=\"AOD\"", m); Assert.Contains("x=\"3\" y=\"4\"", m); Assert.Contains("x=\"5\" y=\"6\"", m);
            foreach (var f in first.Files.Where(f => f.Key.EndsWith(".png"))) Assert.Equal(f.Value, again.Files[f.Key]);
            Assert.Equal(saved, WatchfaceCompiler.Build(again));
        }
        // проєкт, збережений раніше з hdr4="0x0", теж збирається правильно
        var p = new MemoryStorage(); WatchfaceCompiler.Unpack(modern, p);
        p.Files["manifest.xml"] = U(Encoding.UTF8.GetString(p.Files["manifest.xml"]).Replace("<Watchface ", "<Watchface hdr4=\"0x0\" "));
        Assert.Equal(modern, WatchfaceCompiler.Build(p));
    }
}
