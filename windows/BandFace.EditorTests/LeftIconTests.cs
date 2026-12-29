// SPDX-License-Identifier: LicenseRef-BandFace
// Іконка ліворуч від числа й мінус/крапка для готових цифр: на справжньому WPF (STA).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using BandFace.Creator;
using BandFace.Faces;
using Xunit;

public class LeftIconTests
{
    static void Sta(Action f)
    {
        Exception ex = null;
        var t = new Thread(() => { try { f(); } catch (Exception e) { ex = e; } });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        if (ex != null) throw new Exception(ex.Message, ex);
    }

    static FaceProject Project()
    {
        var root = new XNode("Watchface");
        root.Set("id", "1").Set("name", "t");
        root.Add("Resources");
        root.Add("Theme").Set("type", "normal").Set("name", "").Set("bgColor", "#000000");
        var folder = Path.Combine(Path.GetTempPath(), "bf-lefticon-" + Guid.NewGuid().ToString("N"));
        return new FaceProject("t", folder, root, new Dictionary<string, byte[]>(), new ProjectMeta());
    }

    static XNode Number(FaceProject p, string align)
    {
        ElementFactory.AddDigits(p, "healthHeartRate", new Generator(GenKind.Digits) { FontSize = 40, Color = "#FFFFFF", Weight = 700 }, 0, 106, 200);
        var n = p.Resources.All("DataItemImageNumber")[0];
        n.Set("totalDigits", 3).Set("leadingZero", false).Set("align", align);
        return n;
    }

    static RgbaImage Icon() => Imaging.Render(20, 18, dc => dc.DrawRectangle(Imaging.Brush("#FF453A"), null, new Rect(0, 0, 20, 18)));

    [Fact]
    public void CenterGroupShiftsNumberAndAddsTiles() => Sta(() =>
    {
        var p = Project(); var n = Number(p, "center");
        var l = ElementFactory.LayoutsOf(p, n)[0];
        int x0 = l.Int("x");
        LeftIcon.SetImage(p, n, Icon());
        LeftIcon.SetShow(p, n, true);
        Assert.Equal(x0 + (20 + 6) / 2, l.Int("x"));
        var v = p.Resources.All("DataItemImageValues");
        Assert.Single(v);
        Assert.Equal(new[] { 0, 10, 100 }, v[0].All("Param").Select(x => x.Int("value")).ToArray());
        Assert.Equal(3, p.ResourceRef(v[0].Str("ref")).All("Image").Count);
        LeftIcon.SetShow(p, n, false);
        Assert.Equal(x0, l.Int("x"));
        Assert.Empty(p.Resources.All("DataItemImageValues"));
    });

    [Fact]
    public void IconMovesWithNumber() => Sta(() =>
    {
        var p = Project(); var n = Number(p, "left");
        LeftIcon.SetImage(p, n, Icon());
        LeftIcon.SetShow(p, n, true);
        var l = ElementFactory.LayoutsOf(p, n)[0];
        var icons = LeftIcon.IconLayouts(p, l);
        Assert.Single(icons);
        Assert.Same(l, LeftIcon.OwnerLayout(p, icons[0]));
        int x0 = l.Int("x"), y0 = l.Int("y"), ix = icons[0].Int("x"), iy = icons[0].Int("y");
        LeftIcon.Move(p, l, 7, -4);
        Assert.Equal(x0 + 7, l.Int("x")); Assert.Equal(y0 - 4, l.Int("y"));
        Assert.Equal(ix + 7, icons[0].Int("x")); Assert.Equal(iy - 4, icons[0].Int("y"));
    });

    [Fact]
    public void LeftAlignedIsStaticImage() => Sta(() =>
    {
        var p = Project(); var n = Number(p, "left");
        LeftIcon.SetImage(p, n, Icon());
        LeftIcon.SetShow(p, n, true);
        Assert.Empty(p.Resources.All("DataItemImageValues"));
        Assert.Single(p.Meta.Extras[n.Str("name")].Built);
    });

    [Fact]
    public void SignFramesPadMinusBeforeDot() => Sta(() =>
    {
        var p = Project(); var n = Number(p, "left");
        p.Meta.Generators.Remove(n.Str("name"));
        DigitSigns.Set(p, n, 11, Icon());
        Assert.Equal(12, p.ResourceRef(n.Str("ref")).All("Image").Count);
    });

    [Fact]
    public void ExtrasSurviveJson()
    {
        var m = new ProjectMeta();
        m.Extras["n"] = new DigitExtras { ShowLeft = true, Gap = 9, Group = false, IconRes = "n_lefticon", Shift = 13, Built = new List<string> { "a", "b" } };
        var back = ProjectMeta.FromJson(m.ToJson()).Extras["n"];
        Assert.True(back.ShowLeft); Assert.Equal(9, back.Gap); Assert.False(back.Group);
        Assert.Equal("n_lefticon", back.IconRes); Assert.Equal(13, back.Shift); Assert.Equal(new[] { "a", "b" }, back.Built.ToArray());
    }
}
