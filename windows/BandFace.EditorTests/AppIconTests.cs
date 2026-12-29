// SPDX-License-Identifier: LicenseRef-BandFace
// Значки програми мають відкриватися у WPF: інакше вікно не запускається (так було в 1.0.283).
using System;
using System.IO;
using System.Windows.Media.Imaging;
using Xunit;

public class AppIconTests
{
    [Theory]
    [InlineData("app.ico")]
    [InlineData("app-light.ico")]
    public void IconOpens(string name)
    {
        string path = null;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && path == null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "BandFace", "Assets", name);
            if (File.Exists(p)) path = p;
        }
        var bytes = File.ReadAllBytes(path);
        // кожен кадр — PNG RGBA (тип кольору 6), як у значках, що працювали
        for (int i = 0; i < BitConverter.ToUInt16(bytes, 4); i++)
            Assert.Equal(6, bytes[BitConverter.ToInt32(bytes, 18 + 16 * i) + 25]);
        // так само, як Icon="Assets/app.ico" у MainWindow.xaml і Theme.LoadIcon
        using var s = new MemoryStream(bytes);
        var frame = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Assert.True(frame.PixelWidth > 0);
        Assert.Contains(frame.Decoder.Frames, f => f.PixelWidth == 256);
    }
}
