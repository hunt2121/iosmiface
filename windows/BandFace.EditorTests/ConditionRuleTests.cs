// SPDX-License-Identifier: LicenseRef-BandFace
// «Ніч», дні в «Робочих годинах» і «І/АБО» у «Своїх правилах»: правило пишеться в умову, читається назад і збирається.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BandFace.Creator;
using BandFace.Faces;
using Xunit;

[Collection("FaceWorker")]
public class ConditionRuleTests
{
    static FaceProject Project()
    {
        var u = FaceProject.Unpack(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Faces", "BigWatch_UA.bin")));
        var p = new FaceProject("rules", "rules", u.Item1, u.Item2, new ProjectMeta());
        p.Root.Set("hdr4", "0x10004");
        return p;
    }

    static XNode Slot(FaceProject p) => p.Resources.Elements.Last(ConditionalElement.IsCond);

    [Fact]
    public void Presets_WriteAndReadValuesBack()
    {
        var p = Project();
        ConditionalElement.Add(p, "night", 0, 106, 200);
        Assert.Equal(2, ConditionalElement.ReadRule(p.ResourceRef(Slot(p).Str("condRef"))).Count);
        var night = ConditionalElement.Values(p, Slot(p));
        Assert.Equal(22, night.NightFrom);
        Assert.Equal(7, night.NightTo);

        foreach (var days in new[] { new[] { 1, 2, 3, 4, 5 }, new[] { 0, 2, 4 }, new[] { 6 }, new[] { 0, 1, 2, 3, 4, 5, 6 } })
        {
            var v = new PresetValues { From = 8, To = 17, Days = new HashSet<int>(days) };
            ConditionalElement.ReplaceRule(p, Slot(p), "workHours", null, v);
            var back = ConditionalElement.Values(p, Slot(p));
            Assert.Equal(8, back.From);
            Assert.Equal(17, back.To);
            Assert.Equal(days.OrderBy(d => d), back.Days.OrderBy(d => d));
        }
        Assert.True(p.Compile().Item1.Length > 0);
    }

    [Fact]
    public void CustomRule_KeepsGroupsAndChecks()
    {
        var p = Project();
        var r = CustomRule.New();
        r.Groups[0].Add(new CustomRule.Check { Source = "dateWeek", Op = "==", Value = 0 });
        r.Groups.Add(new List<CustomRule.Check> { new CustomRule.Check { Source = "systemStatusBattery", Op = "<", Value = 20 } });
        Assert.True(r.IsPossible);
        CustomRule.Add(p, r, 0, 106, 200);
        var back = CustomRule.From(p, Slot(p));
        Assert.Equal(new[] { 2, 1 }, back.Groups.Select(g => g.Count));
        Assert.Equal("systemStatusBattery", back.Groups[1][0].Source);
        Assert.True(p.Compile().Item1.Length > 0);

        r.Groups[0].Add(new CustomRule.Check { Source = "timeHour", Op = "<", Value = 5 });
        Assert.False(r.IsPossible);
    }
}
