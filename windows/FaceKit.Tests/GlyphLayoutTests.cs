// SPDX-License-Identifier: MIT
// Знаки до цифр: мапінг, розкладка рядка в потоці, вирівнювання в 212 px, прочерк і безпечна заміна (специфікація, розділи 2–3).

using System.Linq;
using BandFace.Faces;
using Xunit;

public class GlyphLayoutTests
{
    const int Screen = 212;

    /// <summary>Набір зі змінними ширинами (вузькі «1», «.», «:» — як у шрифті з пропорційними цифрами)</summary>
    static int Prop(int f)
    {
        if (f == 1) return 14; if (f >= 0 && f <= 9) return 24;
        switch (f)
        {
            case Glyphs.Minus: return 14; case Glyphs.Dot: return 9; case Glyphs.Colon: return 9; case Glyphs.Slash: return 18;
            case Glyphs.Percent: return 34; case Glyphs.Degree: return 14; case Glyphs.Plus: return 20;
            case Glyphs.Dash: return 30; case Glyphs.Blank: return 10;
            default: return 26; // C F K k M m
        }
    }
    static int Full(int f) => f >= 0 && f < Glyphs.Count ? Prop(f) : 0;
    static int OnlyDigits(int f) => f >= 0 && f <= 11 ? Prop(f) : 0;
    static int Uniform(int f) => f >= 0 && f < Glyphs.Count ? 24 : 0;

    [Fact]
    public void MappingCoversEverySpecSymbol()
    {
        var expect = "0123456789".Select(c => (int)(c - '0')).ToArray();
        for (int i = 0; i < 10; i++) Assert.Equal(i, Glyphs.Index((char)('0' + i)));
        Assert.Equal(Glyphs.Minus, Glyphs.Index('-')); Assert.Equal(Glyphs.Minus, Glyphs.Index('−'));
        Assert.Equal(Glyphs.Dot, Glyphs.Index('.')); Assert.Equal(Glyphs.Colon, Glyphs.Index(':'));
        Assert.Equal(Glyphs.Slash, Glyphs.Index('/')); Assert.Equal(Glyphs.Percent, Glyphs.Index('%'));
        Assert.Equal(Glyphs.Degree, Glyphs.Index('°')); Assert.Equal(Glyphs.Plus, Glyphs.Index('+'));
        foreach (var (c, f) in new[] { ('C', 17), ('F', 18), ('K', 19), ('k', 20), ('M', 21), ('m', 22), (' ', 24) }) Assert.Equal(f, Glyphs.Index(c));
        Assert.Equal(-1, Glyphs.Index('Z')); Assert.Equal(Glyphs.Count - 1, Glyphs.Blank);
        Assert.Equal(Glyphs.Count - 12, Glyphs.Extra.Length);
    }

    [Theory]
    [InlineData("5%")] [InlineData("42%")] [InlineData("100%")] [InlineData("11%")] [InlineData("88%")]
    public void PercentFollowsDigitsWithoutGapOrOverlap(string s)
    {
        var l = GlyphLayout.Layout(s, Full, 0, Screen, 1);
        Assert.Empty(l.Missing); Assert.False(l.Overflow);
        for (int i = 1; i < l.Items.Count; i++) Assert.Equal(l.Items[i - 1].X + l.Items[i - 1].W, l.Items[i].X);   // впритул
        Assert.Equal(s.Sum(c => Prop(Glyphs.Index(c))), l.Width);                                               // ширина = сума ширин
        var pct = l.Items.Last(); Assert.Equal(Glyphs.Percent, pct.Frame);
        Assert.Equal(l.Items[l.Items.Count - 2].X + l.Items[l.Items.Count - 2].W, pct.X);
    }

    [Fact]
    public void NarrowDigitOneGivesShorterLineThanEight()
        => Assert.True(GlyphLayout.Layout("11%", Full, 0, Screen, 1).Width < GlyphLayout.Layout("88%", Full, 0, Screen, 1).Width);

    [Theory]
    [InlineData("-1°")] [InlineData("-15°")] [InlineData("0°")] [InlineData("+5°")]
    [InlineData("0.5")] [InlineData("12.8K")] [InlineData("10/25")] [InlineData("9:05")] [InlineData("12:48")] [InlineData("-4°")] [InlineData("24°")]
    public void LinesFitInOneContainerAndKeepOrder(string s)
    {
        foreach (int align in new[] { 0, 1, 2 })
        {
            var l = GlyphLayout.Layout(s, Full, 0, Screen, align);
            Assert.Empty(l.Missing); Assert.False(l.Overflow);
            Assert.Equal(s.Length, l.Items.Count);
            Assert.True(l.Items.First().X >= 0 && l.Items.Last().X + l.Items.Last().W <= Screen);
            Assert.Equal(s, new string(l.Items.Select(i => i.Ch).ToArray()));
            int free = Screen - l.Width;
            Assert.Equal(align == 0 ? 0 : align == 1 ? free / 2 : free, l.Left);
        }
    }

    [Fact]
    public void CenterWithDifferentLengths()
    {
        var a = GlyphLayout.Layout("-4°", Full, 0, Screen, 1); var b = GlyphLayout.Layout("24°", Full, 0, Screen, 1);
        // поля зліва й справа різняться не більш ніж на 1 px (ціле ділення)
        foreach (var l in new[] { a, b }) Assert.InRange(Screen - (l.Items.Last().X + l.Items.Last().W) - l.Items.First().X, -1, 1);
        var t1 = GlyphLayout.Layout("9:05", Full, 0, Screen, 1); var t2 = GlyphLayout.Layout("12:48", Full, 0, Screen, 1);
        Assert.NotEqual(t1.Left, t2.Left); Assert.True(t2.Left < t1.Left);
    }

    [Fact]
    public void SpacingIsBetweenGlyphsOnly()
    {
        var l = GlyphLayout.Layout("42", Full, 3, Screen, 0);
        Assert.Equal(24 + 3 + 24, l.Width); Assert.Equal(27, l.Items[1].X);
    }

    [Fact]
    public void NoDataShowsDashWithoutShift()
    {
        foreach (var s in new string[] { null, "" })
        {
            var d = GlyphLayout.Layout(s, Full, 0, Screen, 1);
            Assert.Single(d.Items); Assert.Equal(Glyphs.Dash, d.Items[0].Frame); Assert.Empty(d.Missing);
            Assert.Equal((Screen - d.Width) / 2, d.Items[0].X);
        }
        // набір без кадру прочерку: два мінуси
        var m = GlyphLayout.Layout(null, OnlyDigits, 0, Screen, 1);
        Assert.Equal(2, m.Items.Count); Assert.All(m.Items, i => Assert.Equal(Glyphs.Minus, i.Frame));
    }

    [Theory]
    [InlineData("12%")] [InlineData("-5°C")] [InlineData("8.4K")] [InlineData("Z9")] [InlineData("☃")]
    public void MissingSpriteNeverThrowsAndIsReported(string s)
    {
        var l = GlyphLayout.Layout(s, OnlyDigits, 0, Screen, 1);
        Assert.Equal(s.Count(c => Glyphs.Index(c) < 0 || Glyphs.Index(c) > 11), l.Missing.Count);
        Assert.All(l.Items, i => Assert.InRange(i.Frame, 0, 11));
        var none = GlyphLayout.Layout("12", f => 0, 0, Screen, 1); // зовсім порожній набір
        Assert.Empty(none.Items); Assert.Equal(0, none.Width);
    }

    [Fact]
    public void BlankGlyphKeepsGridWithFixedPositions()
    {
        // провідний нуль замінено порожнім кадром тієї ж ширини: позиції цифр не зсуваються
        var a = GlyphLayout.Layout(" 8", Uniform, 0, Screen, 0); var b = GlyphLayout.Layout("08", Uniform, 0, Screen, 0);
        Assert.Equal(b.Items[1].X, a.Items[1].X);
    }

    [Fact]
    public void WideLineIsFlaggedNotCropped()
    {
        var l = GlyphLayout.Layout("1234567890", Full, 0, 100, 1);
        Assert.True(l.Overflow); Assert.Equal(0, l.Left);
    }
}
