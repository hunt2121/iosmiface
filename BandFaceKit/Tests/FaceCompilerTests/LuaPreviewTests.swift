// SPDX-License-Identifier: LicenseRef-BandFace
import XCTest
@testable import FaceCompiler

final class LuaPreviewTests: XCTestCase {
    private func run(_ code: String, color: Int = 0) -> [LuaPreview.Item]? {
        LuaPreview.run("lua/main.lua", files: ["lua/main.lua": Data(code.utf8)], width: 212, height: 520, color: color) { $0 == "timeHour24H" ? 9 : 55 }?.items
    }

    func testDraws() throws {
        let items = try XCTUnwrap(run("""
        local lvgl, dataman = require("lvgl"), require("dataman")
        local root = lvgl.Object(nil, { w = lvgl.HOR_RES(), h = lvgl.VER_RES(), bg_color = 0 })
        local box = root:Object({ x = 10, y = 20, w = 30, h = 5, bg_color = "#FF0000", radius = 2 })
        dataman.subscribe("timeHour24H", root, function(_, v) box:set({ w = v // 256 }) end)
        """))
        let box = items.compactMap { i -> LuaPreview.Item.Box? in if case .box(let b) = i { return b }; return nil }.last
        XCTAssertEqual(box?.w, 9)
        XCTAssertEqual(box?.x, 10)
        XCTAssertEqual(box?.color, 0xFF0000)
    }

    /// Вибраний колір код читає з config.json
    func testColor() throws {
        let items = try XCTUnwrap(run("""
        local s = io.open("/data/app/watchface/market/1/config.json"):read("a")
        require("lvgl").Object(nil, { x = tonumber(s:match('color_group_index":%s*"(%d+)')), w = 1, h = 1, bg_color = 1 })
        """, color: 7))
        XCTAssertTrue(items.contains { if case .box(let b) = $0 { return b.x == 7 }; return false })
    }

    /// Помилки, вічний цикл і незнайомі віджети — nil (тоді показується готова картинка), порожній екран — порожній список
    func testBad() {
        XCTAssertNil(run("this is not lua"))
        XCTAssertNil(run("while true do pcall(function() while true do end end) end"))
        XCTAssertNil(run("local t = {} while true do t[#t + 1] = string.rep('x', 1000000) .. #t end"))
        XCTAssertNil(run("require('lvgl').Chart(nil, {})"))
        XCTAssertEqual(run("local x = 1")?.count, 0)
    }
}
