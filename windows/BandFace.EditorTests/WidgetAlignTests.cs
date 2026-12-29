// SPDX-License-Identifier: LicenseRef-BandFace
// Число у віджеті з розкладкою завжди вирівняне «ліворуч» (інакше браслет зсуває групу): при додаванні, зміні розкладки, відкритті.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using BandFace.Creator;
using BandFace.Faces;
using Xunit;

public class WidgetAlignTests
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
        var folder = Path.Combine(Path.GetTempPath(), "bf-walign-" + Guid.NewGuid().ToString("N"));
        return new FaceProject("t", folder, root, new Dictionary<string, byte[]>(), new ProjectMeta());
    }

    [Fact]
    public void NumberInRowWidgetBecomesLeft() => Sta(() =>
    {
        var p = Project();
        WidgetSlots.AddWidget(p, 0, 106, 100, "w");
        var w = p.Resources.All("Widget")[0];
        ElementFactory.AddDigits(p, "healthHeartRate", new Generator(GenKind.Digits) { FontSize = 40, Color = "#FFFFFF", Weight = 700 }, 0, 106, 200);
        var n = p.Resources.All("DataItemImageNumber")[0];
        n.Set("align", "center");
        var lay = p.Layouts(0).Last();
        WidgetSlots.AddToWidget(p, w, new System.Windows.Point(0, 0), lay, 0);
        // перший шар робить «вільно»: вирівнювання лишається
        Assert.Equal("center", n.Str("align"));
        Assert.Null(WidgetSlots.FlexParent(p, n));
        WidgetSlots.SetLayout(p, w, "row", "center", 0);
        Assert.Equal("left", n.Str("align"));
        Assert.Same(w, WidgetSlots.FlexParent(p, n));
    });

    [Fact]
    public void LoadNormalizesExistingFaces() => Sta(() =>
    {
        var p = Project();
        var n = p.Resources.Add("DataItemImageNumber"); n.Set("name", "n1").Set("align", "right");
        var w = p.Resources.Add("Widget"); w.Set("name", "w1").Set("flex_direction", "row").Set("justify_content", "center");
        w.Add("Item").Set("ref", "@n1").Set("x", 0).Set("y", 0);
        var free = p.Resources.Add("DataItemImageNumber"); free.Set("name", "n2").Set("align", "right");
        WidgetSlots.NormalizeNumberAlign(p);
        Assert.Equal("left", n.Str("align"));
        Assert.Equal("right", free.Str("align"));
    });
}
