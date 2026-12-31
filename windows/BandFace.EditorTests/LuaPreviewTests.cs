// SPDX-License-Identifier: LicenseRef-BandFace
// Превʼю циферблатів на Lua: код виконується, малюється на справжньому WPF, помилки не зависають.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using BandFace.Creator;
using Xunit;

public class LuaPreviewTests
{
    static string Run(string code, int color = 0, string language = "en") =>
        LuaPreview.Run("lua/main.lua", new Dictionary<string, byte[]> { ["lua/main.lua"] = Encoding.UTF8.GetBytes(code) }, 212, 520, color, language, s => s == "timeHour24H" ? 9 : 55);

    [Fact]
    public void DrawsBox()
    {
        var items = Run(@"
local lvgl, dataman = require('lvgl'), require('dataman')
local root = lvgl.Object(nil, { w = lvgl.HOR_RES(), h = lvgl.VER_RES(), bg_color = 0 })
local box = root:Object({ x = 10, y = 20, w = 30, h = 5, bg_color = '#FF0000' })
dataman.subscribe('timeHour24H', root, function(_, v) box:set({ w = v // 256 }) end)");
        Assert.False(string.IsNullOrEmpty(items));
        byte[] px = null; Exception ex = null;
        var t = new Thread(() =>
        {
            try { var b = LuaPreview.Draw(items, 212, 520, _ => null); px = new byte[212 * 520 * 4]; b.CopyPixels(px, 212 * 4, 0); }
            catch (Exception e) { ex = e; }
        });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        Assert.Null(ex);
        int Red(int x, int y) => px[(y * 212 + x) * 4 + 2];
        Assert.Equal(255, Red(10, 20)); Assert.Equal(255, Red(18, 24)); Assert.Equal(0, Red(19, 20)); Assert.Equal(0, Red(9, 20));
    }

    /// <summary>Вибраний колір код читає з config.json</summary>
    [Fact]
    public void ReadsColorIndex() => Assert.Contains("B 7 ", Run(@"
local s = io.open('/data/app/watchface/market/1/config.json'):read('a')
require('lvgl').Object(nil, { x = tonumber(s:match('color_group_index"":%s*""(%d+)')), w = 1, h = 1, bg_color = 1 })", 7));

    /// <summary>Мову код читає з бази налаштувань браслета</summary>
    [Theory]
    [InlineData("uk", "uk_UA")] [InlineData("pt", "pt_BR")] [InlineData("fr", "fr_FR")]
    public void ReadsLanguage(string language, string tag) => Assert.EndsWith(" " + tag, Run(@"
local f = io.open('/data/persist.db', 'rb')
local first, page = f:read(4096), f:read(4096)
assert(string.unpack('>I4', first, 20) == 4096 and #page == 4096)
local _, k, v = string.unpack('>I4I4I8', page, string.unpack('>I2', page) + 1)
require('lvgl').Label(nil, { text = page:sub(39 + k, 38 + k + v - 1) })", 0, language).TrimEnd());

    /// <summary>Помилки, вічний цикл і незнайомі віджети — null (тоді показується готова картинка), порожній екран — порожній рядок</summary>
    [Fact]
    public void BadCodeIsNull()
    {
        Assert.Null(Run("this is not lua"));
        Assert.Null(Run("while true do pcall(function() while true do end end) end"));
        Assert.Null(Run("local t = {} while true do t[#t + 1] = string.rep('x', 1000000) .. #t end"));
        Assert.Null(Run("require('lvgl').Chart(nil, {})"));
        Assert.Equal("", Run("local x = 1"));
    }
}
