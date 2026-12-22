// SPDX-License-Identifier: MIT
// Значки погоди за кодом (weatherCurrentWeather): повний список кодів, типові значки (Weather/wx_<код>.png),
// вмикання, вимикання й заміна. У циферблат ідуть лише ввімкнені; свої картинки (і вимкнених теж) лежать
// у проєкті (weather.json + weather/*.png) — компілятор їх не бере, бо на них немає посилань.
// Той самий формат — у Windows (Editor/Model/WeatherIcons.cs).

import Foundation
import UIKit
import FaceCompiler

enum WeatherIcons {
    static let source = "weatherCurrentWeather"
    private static let stateFile = "weather.json"
    /// Сторона типового значка, поки своїх картинок немає
    static let defaultSide = 48

    static let names: [(code: Int, name: String)] = [
        (0, "Ясно"), (1, "Мінлива хмарність"), (2, "Хмарно"), (3, "Злива"), (4, "Гроза"), (5, "Гроза з градом"),
        (6, "Дощ зі снігом"), (7, "Слабкий дощ"), (8, "Помірний дощ"), (9, "Сильний дощ"), (10, "Шторм"),
        (11, "Сильний шторм"), (12, "Ураган"), (13, "Снігопад"), (14, "Невеликий сніг"), (15, "Помірний сніг"),
        (16, "Сильний сніг"), (17, "Заметіль"), (18, "Туман"), (19, "Крижаний дощ"), (20, "Піщана буря"),
        (21, "Невеликий або помірний дощ"), (22, "Помірний або сильний дощ"), (23, "Сильний дощ, перехід у зливу"),
        (24, "Злива, перехід у шторм"), (25, "Шторм, перехід у сильний"), (26, "Невеликий або помірний сніг"),
        (27, "Помірний або сильний сніг"), (28, "Сильний сніг, перехід у заметіль"), (29, "Пил у повітрі"),
        (30, "Поземок"), (31, "Сильна піщана буря"), (32, "Густий туман"), (33, "Сніг"), (49, "Дуже сильний туман"),
        (53, "Імла"), (54, "Помірна імла"), (55, "Сильна імла"), (56, "Смог"), (57, "Щільний туман"),
        (58, "Надзвичайно густий туман"), (99, "Невідомо"), (301, "Дощ"),
    ]
    /// Увімкнені в новому елементі (коди зі справжніх циферблатів Xiaomi для Band 11)
    static let defaultOn: Set<Int> = [0, 1, 2, 4, 5, 6, 7, 8, 9, 13, 15, 16, 18, 19, 20, 29, 53, 99]
    /// Через 99 браслет показує всі невідомі коди — увімкнений не вимикається
    static let fallback = 99

    static func name(_ code: Int) -> String {
        names.first { $0.code == code }.map { loc($0.name) } ?? String(format: loc("Код %d"), code)
    }

    static func isWeather(_ res: XNode) -> Bool { res.tag == "DataItemImageValues" && res.string("source") == source }

    static func defaultImage(_ code: Int) -> UIImage? {
        UIImage(named: "wx_\(code)") ?? UIImage(named: "wx_\(fallback)")
    }

    // MARK: Стан

    /// За назвою набору картинок елемента (копія елемента бере той самий набір — і той самий стан)
    private struct State: Codable {
        /// свої картинки: код -> файл у проєкті
        var own: [String: String] = [:]
        /// відбиток кадру, записаного в набір: якщо кадр інший — його замінили деінде, і це своя картинка
        var wrote: [String: String] = [:]
    }

    private static func states(_ p: FaceProject) -> [String: State] {
        p.file(stateFile).flatMap { try? JSONDecoder().decode([String: State].self, from: $0) } ?? [:]
    }

    private static func stamp(_ d: Data) -> String {
        var h: UInt64 = 0xcbf29ce484222325
        for b in d { h = (h ^ UInt64(b)) &* 0x100000001b3 }
        return String(h, radix: 16)
    }

    /// Увімкнені коди з їхніми кадрами (без Param браслет бере кадр за номером)
    private static func frames(_ p: FaceProject, _ res: XNode) -> [Int: Data] {
        guard let arr = p.resource(ref: res.string("ref")) else { return [:] }
        let imgs = arr.all("Image")
        var codes = res.all("Param").map { Int($0.int("value")) }
        if codes.isEmpty { codes = Array(imgs.indices) }
        var out: [Int: Data] = [:]
        for (i, c) in codes.enumerated() where i < imgs.count {
            if let s = imgs[i].string("src"), let d = p.file(s) { out[c] = d }
        }
        return out
    }

    /// Увімкнені коди та свої картинки (вимкнених теж)
    static func read(_ p: FaceProject, _ res: XNode) -> (on: Set<Int>, own: [Int: Data]) {
        let st = states(p)[String((res.string("ref") ?? "@").dropFirst())] ?? State()
        var own: [Int: Data] = [:]
        for (k, path) in st.own { if let c = Int(k), let d = p.file(path) { own[c] = d } }
        let fr = frames(p, res)
        for (c, d) in fr where st.wrote[String(c)] != stamp(d) { own[c] = d }
        return (Set(fr.keys), own)
    }

    // MARK: Зміни (викликати всередині project.edit)

    static func toggle(_ p: FaceProject, _ res: XNode, code: Int) {
        var (on, own) = read(p, res)
        if on.contains(code) {
            guard code != fallback, on.count > 1 else { return }
            on.remove(code)
        } else { on.insert(code) }
        rebuild(p, res, on: on, own: own)
    }

    /// Своя картинка для коду; nil — повернути типовий значок
    static func set(_ p: FaceProject, _ res: XNode, code: Int, image: RGBAImage?) {
        var (on, own) = read(p, res)
        own[code] = image?.png
        rebuild(p, res, on: on, own: own)
    }

    static func add(_ p: FaceProject, on: Set<Int>, own: [Int: Data], theme: Int, center: (Int, Int)) {
        let name = p.uniqueName(source + "Icons")
        let e = XNode("DataItemImageValues")
        e.set("name", name).set("source", source).set("renderRule", "alwaysShow").set("rotation", int: 0)
        p.resources.kids.append(e)
        rebuild(p, e, on: on, own: own)
        let size = frameSize(p, e)
        ElementFactory.addLayout(p, ref: name, theme: theme, x: center.0 - size.0 / 2, y: center.1 - size.1 / 2)
    }

    private static func image(_ d: Data) -> RGBAImage? {
        UIImage(data: d).map { AssetFactory.fromUIImage($0, maxSide: CGFloat(AssetFactory.maxImageSide)) }
    }

    private static func frameSize(_ p: FaceProject, _ res: XNode) -> (Int, Int) {
        guard let d = frames(p, res).values.first, let i = image(d) else { return (0, 0) }
        return (i.w, i.h)
    }

    /// Новий набір картинок із увімкнених кодів. Розмір клітинки — найбільша своя картинка (інакше типовий);
    /// свої не стискаються (менші стають по центру), типові значки підганяються під клітинку.
    private static func rebuild(_ p: FaceProject, _ res: XNode, on: Set<Int>, own: [Int: Data]) {
        let codes = on.sorted()
        let decoded = own.compactMapValues { image($0) }
        let mine = codes.compactMap { decoded[$0] }
        let w = mine.map { $0.w }.max() ?? defaultSide, h = mine.map { $0.h }.max() ?? defaultSide
        var list: [RGBAImage] = []
        for c in codes {
            if let i = decoded[c] {
                if i.w == w && i.h == h { list.append(i); continue }
                list.append(AssetFactory.render(w, h) { _ in
                    if let cg = i.cgImage { UIImage(cgImage: cg).draw(in: CGRect(x: (w - i.w) / 2, y: (h - i.h) / 2, width: i.w, height: i.h)) }
                })
            } else {
                let icon = defaultImage(c)
                let s = min(w, h)
                let rect = CGRect(x: (w - s) / 2, y: (h - s) / 2, width: s, height: s)
                list.append(AssetFactory.render(w, h) { _ in if let icon { icon.draw(in: rect) } })
            }
        }
        let old = res.string("ref"), before = frameSize(p, res)
        var all = states(p)
        var st = old.flatMap { all[String($0.dropFirst())] } ?? State()
        // свої картинки — окремими файлами (зокрема вимкнених кодів)
        var files: [String: String] = [:]
        for (c, d) in own {
            let path = "weather/\(stamp(d)).png"
            if p.file(path) == nil { p.setFile(path, d) }
            files[String(c)] = path
        }
        st.own = files
        let arr = ElementFactory.addFrames(p, list, base: "weather")
        st.wrote = [:]
        for (c, f) in zip(codes, list) where own[c] == nil { st.wrote[String(c)] = stamp(f.png) }
        res.set("ref", "@" + arr)
        if let old { ElementFactory.collect(p, ref: old) }
        res.kids.removeAll { $0.tag == "Param" }
        for c in codes { res.add("Param").set("value", int: c) }
        all[arr] = st
        if let d = try? JSONEncoder().encode(all) { p.setFile(stateFile, d) }
        // розмір змінився — елемент лишається з тим самим центром
        if before.0 > 0, before != (w, h), let name = res.string("name") {
            for t in p.themes.indices {
                for l in p.layouts(t) where l.string("ref") == "@" + name {
                    l.set("x", int: Int(l.int("x")) + (before.0 - w) / 2)
                    l.set("y", int: Int(l.int("y")) + (before.1 - h) / 2)
                }
            }
        }
    }
}
