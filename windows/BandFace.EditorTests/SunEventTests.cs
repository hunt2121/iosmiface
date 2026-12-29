// SPDX-License-Identifier: LicenseRef-BandFace
// «Схід і захід»: проєкт із цим елементом збирається в .bin, а в проєкті редактора лишається один слот.

using System;
using System.IO;
using System.Linq;
using BandFace.Creator;
using BandFace.Faces;
using Xunit;

[Collection("FaceWorker")]
public class SunEventTests
{
    [Fact]
    public void SunEvent_Compiles_AndKeepsOneSlotInProject()
    {
        var u = FaceProject.Unpack(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Faces", "BigWatch_UA.bin")));
        var p = new FaceProject("sun", "sun", u.Item1, u.Item2, new ProjectMeta());
        p.Root.Set("hdr4", "0x10004");
        ConditionalElement.Add(p, SunEvent.Id, 0, 106, 200);
        var xml = Xml.Print(p.Root);

        var st = p.Storage();
        SunEvent.Expand(st, p);
        var built = Xml.Parse(st.Files["manifest.xml"]).First("Resources").Elements.ToList();
        Assert.Equal(SunLayers.Build().Count, built.Count(x => x.Tag == "Slot" && x.Str("type") == "condition"));
        Assert.All(built.Where(x => x.Tag == "Condition"), c => Assert.True(c.All("Compare").Count <= SunLayers.MaxBranches));

        Assert.True(p.Compile().Item1.Length > 0);
        Assert.Equal(xml, Xml.Print(p.Root));
    }
}
