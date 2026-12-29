// SPDX-License-Identifier: LicenseRef-BandFace
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using BandFace;
using BandFace.Protocol;
using Xunit;

public class PictureTests
{
    const int W = 212, H = 520;

    static byte[] Draw(Func<int, int, int> color)
    {
        var o = new byte[W * H * 3];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { int c = color(x, y), i = (y * W + x) * 3; o[i] = (byte)(c >> 16); o[i + 1] = (byte)(c >> 8); o[i + 2] = (byte)c; }
        return o;
    }

    /// <summary>Читає наш PNG (палітра, без фільтрів) незалежним розпакуванням</summary>
    static byte[] Read(byte[] png)
    {
        int bits = png[24]; byte[] palette = null; var data = new List<byte>();
        for (int at = 8; at < png.Length;)
        {
            int n = png[at] << 24 | png[at + 1] << 16 | png[at + 2] << 8 | png[at + 3];
            var name = System.Text.Encoding.ASCII.GetString(png, at + 4, 4); var body = png.Skip(at + 8).Take(n).ToArray();
            if (name == "PLTE") palette = body; if (name == "IDAT") data.AddRange(body);
            at += 12 + n;
        }
        var ms = new MemoryStream();
        using (var z = new ZLibStream(new MemoryStream(data.ToArray()), CompressionMode.Decompress)) z.CopyTo(ms);
        var raw = ms.ToArray(); int row = 1 + (W * bits + 7) / 8;
        Assert.Equal(row * H, raw.Length);
        return Draw((x, y) => { int i = raw[y * row + 1 + x * bits / 8] >> 8 - bits - x * bits % 8 & (1 << bits) - 1; return palette[i * 3] << 16 | palette[i * 3 + 1] << 8 | palette[i * 3 + 2]; });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(16)]
    [InlineData(200)]
    public void FewColorsStayExact(int colors)
    {
        var px = Draw((x, y) => (x / 20 + y / 30 * 11) % colors * 0x010305);
        var png = BandPng.Encode(px, W, H, 15360);
        Assert.NotNull(png);
        Assert.Equal(px, Read(png));
    }

    [Fact]
    public void PhotoIsJpegWithinLimit()
    {
        var r = new Random(1);
        var px = Draw((x, y) => (int)(128 + 100 * Math.Sin(x / 40.0)) + r.Next(20) << 16 | (int)(128 + 90 * Math.Cos(y / 60.0)) + r.Next(20) << 8 | (x + y) / 4 + r.Next(20));
        Assert.Null(BandPng.Encode(px, W, H, 15360));
        var jpg = BandJpeg.Fit(px, W, H, 15360);
        Assert.InRange(jpg.Length, 1000, 15360);
        Assert.Equal(new byte[] { 0xFF, 0xD8 }, jpg.Take(2));
    }

    [Fact]
    public void MessageNamesFormat()
    {
        Assert.StartsWith("I1:png:", PreviewShow.Messages(new byte[] { 0x89, 0x50 }, 1, null)[0]);
        Assert.StartsWith("I1:jpg:", PreviewShow.Messages(new byte[] { 0xFF, 0xD8 }, 1, null)[0]);
    }
}
