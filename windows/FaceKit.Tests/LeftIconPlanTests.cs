// SPDX-License-Identifier: LicenseRef-BandFace
using System.Linq;
using BandFace.Faces;
using Xunit;

public class LeftIconPlanTests
{
    // для кожної кількості цифр k іконка має стояти рівно за gap до першої цифри числа
    static int FirstDigitLeft(string align, int k, int digitW, int space, int x, int shift)
    {
        int w = LeftIconPlan.Width(k, digitW, space);
        return align == "center" ? x + shift - w / 2 : align == "right" ? x - w : x;
    }

    [Theory]
    [InlineData("center", true)]
    [InlineData("center", false)]
    [InlineData("right", true)]
    public void IconIsGapBeforeFirstDigit(string align, bool group)
    {
        const int dw = 22, space = 2, iw = 20, gap = 6, x0 = 106;
        var plan = LeftIconPlan.Make(align, false, 3, dw, space, iw, gap, group, x0);
        Assert.False(plan.Static);
        Assert.Equal(3, plan.Offsets.Length);
        for (int k = 1; k <= 3; k++)
        {
            int iconLeft = plan.TileLeft + plan.Offsets[k - 1];
            int digitsLeft = FirstDigitLeft(align, k, dw, space, x0, plan.Shift);
            // ±1 px: ціле ділення навпіл у групі по центру
            Assert.InRange(digitsLeft - (iconLeft + iw), gap - 1, gap + 1);
        }
        Assert.Equal(plan.Offsets[0] + iw, plan.TileWidth);
    }

    [Fact]
    public void CenterGroupKeepsGroupCentred()
    {
        const int dw = 22, space = 0, iw = 24, gap = 6, x0 = 106;
        var plan = LeftIconPlan.Make("center", false, 3, dw, space, iw, gap, true, x0);
        for (int k = 1; k <= 3; k++)
        {
            int left = plan.TileLeft + plan.Offsets[k - 1];
            int right = x0 + plan.Shift + LeftIconPlan.Width(k, dw, space) / 2;
            Assert.InRange((left + right) / 2 - x0, -1, 1);   // центр групи — на x0
        }
    }

    [Fact]
    public void LeftAlignedOrFixedIsStatic()
    {
        var a = LeftIconPlan.Make("left", false, 3, 22, 0, 20, 6, true, 40);
        Assert.True(a.Static); Assert.Equal(40 - 6 - 20, a.StaticLeft); Assert.Equal(0, a.Shift);
        var f = LeftIconPlan.Make("center", true, 3, 22, 0, 20, 6, true, 100);
        Assert.True(f.Static); Assert.Equal(13, f.Shift);
        Assert.Equal(100 + 13 - 33 - 6 - 20, f.StaticLeft);
    }

    [Fact]
    public void Thresholds() => Assert.Equal(new[] { 0, 10, 100, 1000 }, LeftIconPlan.Thresholds(4));
}
