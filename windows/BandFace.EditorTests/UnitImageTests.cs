// SPDX-License-Identifier: LicenseRef-BandFace
// Одиниця біля числа на справжньому WPF: та сама висота, що й цифри, базова лінія збігається, окремий розмір не зсуває її.

using System;
using System.Collections.Generic;
using System.Threading;
using BandFace.Creator;
using BandFace.Faces;
using Xunit;
using Xunit.Abstractions;

public class UnitImageTests
{
    readonly ITestOutputHelper log;
    public UnitImageTests(ITestOutputHelper log) { this.log = log; }

    static T Sta<T>(Func<T> f)
    {
        T r = default; Exception ex = null;
        var t = new Thread(() => { try { r = f(); } catch (Exception e) { ex = e; } });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        if (ex != null) throw new Exception(ex.Message, ex);
        return r;
    }

    static (int t, int b, int l, int r) Ink(RgbaImage im)
    {
        int t = im.H, b = -1, l = im.W, r = -1;
        for (int y = 0; y < im.H; y++) for (int x = 0; x < im.W; x++)
            if (im.Px[(y * im.W + x) * 4 + 3] > 24) { if (y < t) t = y; if (y > b) b = y; if (x < l) l = x; if (x > r) r = x; }
        return (t, b, l, r);
    }

    static Generator G(double size = 100, string color = "") => new Generator(GenKind.Digits) { FontSize = 48, Color = "#FFFFFF", Weight = 700, UnitSize = size, UnitColor = color };

    [Theory]
    [InlineData("%", 100)] [InlineData("°C", 100)] [InlineData("K", 100)] [InlineData("km", 100)]
    [InlineData("°C", 60)] [InlineData("K", 60)] [InlineData("m", 150)]
    public void UnitHasDigitHeightAndBaseline(string unit, double size)
    {
        var g = G(size);
        var digits = Sta(() => AssetFactory.DigitFrames(g));
        var u = Sta(() => AssetFactory.UnitImage(unit, g));
        Assert.NotNull(u);
        Assert.Equal(digits[0].H, u.H);                                   // висота кадру як у цифр
        var d = Ink(digits[8]); var k = Ink(u);
        Assert.True(k.r >= 0, "одиниця не порожня");
        if (unit == "K" || unit == "m" || unit == "km")                    // літери стоять на базовій лінії цифр
            Assert.InRange(k.b, d.b - 2, d.b + 2);
        if (size >= 100 && unit != "m") Assert.InRange(k.t, d.t - 3, d.t + 4);  // повнорозмірна одиниця — на висоті цифр
        Assert.True(k.t >= 0 && k.b < u.H);
        log.WriteLine($"«{unit}» {size}%: кадр {u.W}x{u.H}, фарба верх {k.t} низ {k.b}; цифри верх {d.t} низ {d.b}");
    }

    [Fact]
    public void UnitColorOverridesDigitColor()
    {
        var u = Sta(() => AssetFactory.UnitImage("%", G(100, "#FF0000")));
        int red = 0, white = 0;
        for (int i = 0; i < u.Px.Length; i += 4) if (u.Px[i + 3] > 200) { if (u.Px[i] > 200 && u.Px[i + 1] < 60) red++; else if (u.Px[i + 1] > 200) white++; }
        Assert.True(red > 0 && white == 0);
    }
}
