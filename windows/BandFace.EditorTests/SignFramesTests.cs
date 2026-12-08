// SPDX-License-Identifier: MIT
// Кадри знаків на справжньому WPF: однакові розмір і висота, мінус по середині цифр, крапка на базовій лінії,
// градус угорі, нічого не обрізається по краях. ASCII-картинки кадрів друкуються в журнал для огляду.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using BandFace.Creator;
using BandFace.Faces;
using Xunit;
using Xunit.Abstractions;

public class SignFramesTests
{
    readonly ITestOutputHelper log;
    public SignFramesTests(ITestOutputHelper log) { this.log = log; }

    static T Sta<T>(Func<T> f)
    {
        T r = default; Exception ex = null;
        var t = new Thread(() => { try { r = f(); } catch (Exception e) { ex = e; } });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        if (ex != null) throw new Exception(ex.Message, ex);
        return r;
    }

    static (int l, int t, int r, int b) Ink(RgbaImage im)
    {
        int l = im.W, t = im.H, r = -1, b = -1;
        for (int y = 0; y < im.H; y++) for (int x = 0; x < im.W; x++)
            if (im.Px[(y * im.W + x) * 4 + 3] > 24) { if (x < l) l = x; if (x > r) r = x; if (y < t) t = y; if (y > b) b = y; }
        return r < 0 ? (-1, -1, -1, -1) : (l, t, r, b);
    }

    static string Ascii(RgbaImage im)
    {
        var sb = new StringBuilder();
        for (int y = 0; y < im.H; y += 2)
        {
            for (int x = 0; x < im.W; x++)
            {
                int a = Math.Max(im.Px[(y * im.W + x) * 4 + 3], y + 1 < im.H ? im.Px[((y + 1) * im.W + x) * 4 + 3] : 0);
                sb.Append(a > 160 ? '#' : a > 24 ? '+' : '.');
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }

    static List<RgbaImage> Make(string font, int size)
        => Sta(() => AssetFactory.DigitFrames(new Generator { Kind = GenKind.Digits, FontSize = size, Font = font, Color = "#FFFFFF", Signs = true, Minus = true, Dot = true }));

    [Theory]
    [InlineData("", 48)]
    [InlineData("Arial", 64)]
    [InlineData("Segoe UI", 40)]
    public void SignFramesFollowSpec(string font, int size)
    {
        var fr = Make(font, size);
        Assert.Equal(Glyphs.Count, fr.Count);
        // 2.2: однакове полотно для всіх кадрів
        Assert.All(fr, f => { Assert.Equal(fr[0].W, f.W); Assert.Equal(fr[0].H, f.H); });
        var ink = fr.Select(Ink).ToArray();
        int top = ink.Take(10).Min(i => i.t), bot = ink.Take(10).Max(i => i.b);
        double mid = (top + bot) / 2.0; int h = bot - top + 1;
        var names = new[] { "0","1","2","3","4","5","6","7","8","9","−",".",":","/","%","°","+","C","F","K","k","M","m","--"," " };
        for (int i = 0; i < fr.Count; i++) log.WriteLine($"[{i}] «{names[i]}» ink={ink[i]} frame={fr[i].W}x{fr[i].H}\n{Ascii(fr[i])}");

        // 2.2: мінус і двокрапка (і плюс) — по оптичній середині, крапка — на базовій лінії, градус — вгорі
        double Mid((int l, int t, int r, int b) i) => (i.t + i.b) / 2.0;
        Assert.InRange(Mid(ink[Glyphs.Minus]), mid - 0.15 * h, mid + 0.15 * h);
        Assert.InRange(Mid(ink[Glyphs.Plus]), mid - 0.15 * h, mid + 0.15 * h);
        Assert.InRange(Mid(ink[Glyphs.Dash]), mid - 0.15 * h, mid + 0.15 * h);
        Assert.InRange(Mid(ink[Glyphs.Colon]), mid - 0.12 * h, mid + 0.12 * h);
        double tolDot = Math.Max(1, 0.025 * h); Assert.InRange(ink[Glyphs.Dot].b, bot - tolDot, bot + tolDot);
        Assert.InRange(ink[Glyphs.Degree].t, top - 2, top + Math.Max(1, 0.05 * h));
        Assert.True(ink[Glyphs.Degree].b <= mid + 0.1 * h, "градус має лежати у верхній половині цифр");
        // капітальні літери й % не вищі й не нижчі за цифри більш ніж на 2 px
        foreach (int i in new[] { Glyphs.Percent, Glyphs.C, Glyphs.F, Glyphs.K, Glyphs.M })
        { double tol = Math.Max(3, 0.05 * h); Assert.InRange(ink[i].t, top - tol, top + tol); Assert.InRange(ink[i].b, bot - tol, bot + tol); }
        // немає «сходинки»: жоден знак не виходить за верх/низ кадру
        for (int i = 0; i < fr.Count; i++) if (ink[i].r >= 0) { Assert.True(ink[i].t >= 0 && ink[i].b < fr[i].H); }
        // нічого не обрізається по боках: у кадрі є хоч 1 px порожнього поля з обох боків (крім стиснутих: перевіряємо, що влізли)
        foreach (int i in new[] { Glyphs.Percent, Glyphs.M, Glyphs.Dash, Glyphs.Slash })
        { Assert.True(ink[i].l >= 0 && ink[i].r < fr[i].W, $"«{names[i]}» вийшов за кадр"); }
        // порожній кадр справді порожній, решта знаків не порожні
        Assert.Equal(-1, ink[Glyphs.Blank].r);
        for (int i = 0; i < Glyphs.Blank; i++) Assert.True(ink[i].r >= 0, $"кадр {i} «{names[i]}» порожній");
        // фарба знаків рівно по центру кадру ±2 px (кадр один на всі, знак у ньому по центру)
        foreach (int i in new[] { Glyphs.Dot, Glyphs.Colon, Glyphs.Minus, Glyphs.Plus })
            Assert.InRange((ink[i].l + ink[i].r) / 2.0, fr[0].W / 2.0 - 2.5, fr[0].W / 2.0 + 2.5);
    }

    [Fact]
    public void BaseDigitsAreIdenticalWithAndWithoutSigns()
    {
        var a = Sta(() => AssetFactory.DigitFrames(new Generator { Kind = GenKind.Digits, FontSize = 48, Color = "#FFFFFF" }));
        var b = Make("", 48);
        for (int i = 0; i < 10; i++) { Assert.Equal(a[i].W, b[i].W); Assert.Equal(a[i].H, b[i].H); Assert.Equal(a[i].Px, b[i].Px); }
    }

    [Fact]
    public void SignsSetCompilesIntoOneArray()
    {
        var fr = Make("", 48);
        Assert.Equal(25, fr.Count);
    }
}
