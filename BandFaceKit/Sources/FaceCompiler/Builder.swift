// SPDX-License-Identifier: LicenseRef-BandFace
// Збирання manifest.xml + ресурсів -> .bin (порт WatchfaceCompiler 0.9.8: читач 0x140025c70, фабрика 0x140041ba0,
// XML-конструктори класів, обхід залежностей 0x1400244f0, серіалізатор 0x140027190).

import Foundation

public final class FaceBuilder {
    let storage: FaceStorage
    let options: FaceCompilerOptions
    let log: FaceCompilerLog
    var quirks: Bool { options.exeQuirks }
    /// exeFlavor="2" (з розпакованого циферблата новішого exe): довжина ImageArray = сума кадрів, ImageValues без «прозорості»
    var newFlavor = false
    /// Band 11 (версія в u32@4 ≥ 3): запис теми 0xB0, прапорці +0xAC, назва +0x68, дві порожні додаткові таблиці
    var ext = false
    var nt: Int { ext ? 12 : 10 }   // кількість таблиць ресурсів теми: Band 11 — 12
    var esz = 0xA0, fo = 0x9C, no = 0x58

    // стан як у exe
    var header = [UInt8](repeating: 0, count: 0xA8)
    /// Назва-переклад у заголовку (Band 11): блок мов, який пишеться наприкінці файла
    var headerTr: [UInt8]?
    var colors: [UInt32] = []
    var registry: [UInt32: String] = [:]      // id -> ім'я (std::map, зростання id)
    var byName: [String: UInt32] = [:]        // ім'я -> найменший id
    var usedIds: Set<UInt32> = []
    var counters: [Int: UInt32] = [:]
    var lists: [Int: [BuildItem]] = [:]       // глобальні списки за типом
    var themes: [BuildTheme] = []

    public init(storage: FaceStorage, options: FaceCompilerOptions = .init(), log: FaceCompilerLog = .init()) {
        self.storage = storage; self.options = options; self.log = log
    }

    // MARK: Реєстр імен

    /// LOOKUP_ID (0x140041630): "" -> 0; перший символ відкидається без перевірки.
    func lookup(_ ref: [UInt8], _ want: Int = -1) throws -> UInt32 {
        if ref.isEmpty { return 0 }
        let key = str(Array(ref.dropFirst()))
        guard let id = byName[key] else { throw FaceCompilerError("Unknown resource with name=" + key) }
        if want != -1, Int(id >> 24) != want { throw FaceCompilerError("\(key) is not allowed to reference somewhere") }
        return id
    }

    /// Призначення id (0x140042010).
    func assign(_ it: BuildItem) -> UInt32 {
        let t = it.type
        if let pre = it.preId {
            // оригінальний номер із імені «Тип_тема_номер» (розпакований циферблат): лишається як є
            let pid = UInt32(t) << 24 | pre
            if let f0 = byName[it.name] { let fid0 = UInt32(t) << 24 | (f0 & 0x7FFFF); usedIds.insert(fid0); return fid0 }
            usedIds.insert(pid)
            if registry[pid] == nil { registry[pid] = it.name }
            byName[it.name] = pid
            return pid
        }
        if t != 0, let found = byName[it.name] {
            let id = UInt32(t) << 24 | (found & 0x7FFFF)
            if usedIds.contains(id) { log.warn("Found another element with same name: " + it.name) } else { usedIds.insert(id) }
            return id
        }
        let n = counters[t, default: 0]; counters[t] = n &+ 1
        let id = UInt32(t) << 24 | n
        if registry[id] == nil {
            registry[id] = it.name
            if let cur = byName[it.name] { if id < cur { byName[it.name] = id } } else { byName[it.name] = id }
        }
        return id
    }

    // MARK: Обхід залежностей теми (0x1400244f0)

    /// Ресурс за номером: спершу з тієї самої теми (номери діють у межах теми), потім без прив'язки до теми, потім будь-який.
    func findDep(_ ty: Int, _ realId: UInt32, _ theme: Int) -> BuildItem? {
        guard let l = lists[ty] else { return nil }
        var any: BuildItem? = nil, free: BuildItem? = nil
        for x in l where x.realId == realId {
            if x.nameTheme == theme { return x }
            if x.nameTheme == nil && free == nil { free = x }
            if any == nil { any = x }
        }
        return free ?? any
    }

    func walk(_ ti: BuildTheme, _ it: BuildItem) throws {
        for dep in try it.deps() {
            let ty = Int(dep >> 24)
            guard ty < 12, ty < 10 || ext else { throw FaceCompilerError("Unknown resource with uid=\(String(dep, radix: 16))") }
            let g = findDep(ty, dep, ti.index)
            if !ti.tables[ty].contains(where: { $0.realId == dep }) {
                guard let g else { throw FaceCompilerError("Unknown resource with uid=\(String(dep, radix: 16))") }
                ti.tables[ty].append(g)
                try walk(ti, g)
            }
        }
        if it.type == 2 || it.type == 3 {
            for c in ti.colorGroups where c != 0 {
                let nid = UInt32(it.type) << 24 | (c & 0xFF) << 19 | (it.id & 0x7FFFF)
                if let g = findDep(it.type, nid, ti.index) { ti.tables[it.type].append(g) }
                else if options.colorCopies { ti.tables[it.type].append(it.clone(colorGroup: UInt8(c & 0xFF))) }
            }
        }
    }

    // MARK: Читання маніфесту (0x140025c70)

    func load() throws {
        log.info("Reading manifest.xml...")
        guard let data = storage.read("manifest.xml") else { throw FaceCompilerError("Error opening manifest.xml! Aborting...") }
        let doc: XNode?
        do { doc = try XML.parse([UInt8](data)) } catch let e as XML.ParseError { throw FaceCompilerError("Error opening manifest.xml: " + e.message) }
        guard let w = doc, w.tag == "Watchface" else { throw FaceCompilerError("Watchface should have id parameter!") }
        header = [UInt8](repeating: 0, count: 0xA8)
        put32(&header, 0, 0x1234_A55A); put32(&header, 4, 0x10000); put32(&header, 8, 0x10000); put32(&header, 0x10, 0x800)
        colors = []
        if w.has("recolorTable") { colors += try parseColorList(w.raw("recolorTable")) }
        let recolorCount = colors.count
        header[0x1D] = UInt8(truncatingIfNeeded: recolorCount)
        if w.has("colorGroupTable") { colors += try parseColorList(w.raw("colorGroupTable")) }
        // u32@0x18 — лише кольори colorGroupTable (в офіційному Gallery з recolorTable з 3 кольорів тут 0)
        put32(&header, 0x18, UInt32(colors.count - recolorCount))
        // u32@8: з оригіналу (розпакувальник пише hdr8, якщо воно не 0x10000), для нових циферблатів — 0x10000
        newFlavor = w.string("exeFlavor") == "2"
        if w.has("hdr14"), let v = toInt(w.raw("hdr14")) { put32(&header, 0x14, UInt32(bitPattern: v)) }
        if w.has("hdr8"), let v = toInt(w.raw("hdr8")) { put32(&header, 8, UInt32(bitPattern: v)) }
        if w.has("hdr4"), let v = toInt(w.raw("hdr4")), v != 0 { put32(&header, 4, UInt32(bitPattern: v)) }
        if w.has("hdr10"), let v = toInt(w.raw("hdr10")) { put32(&header, 0x10, UInt32(bitPattern: v)) }
        ext = (get32(header, 4) & 0xFFFF) >= 3; esz = ext ? 0xB0 : 0xA0; fo = ext ? 0xAC : 0x9C; no = ext ? 0x68 : 0x58
        registry = [:]; byName = [:]; usedIds = []; counters = [:]; lists = [:]; themes = []
        var created: [BuildItem] = []
        for e in w.first("Resources")?.elements ?? [] {
            let it = try BuildItem.create(self, e)
            it.listIndex = created.count
            BuildItem.parseSchemeName(it)
            lists[it.type, default: []].append(it)
            created.append(it)
        }
        // перший прохід: ресурси з оригінальними номерами; другий: решта (нові) — номер = найбільший збережений у цьому типі + 1
        for it in created where it.preId != nil { it.id = assign(it) }
        for it in created { if let p = it.preId { counters[it.type] = max(counters[it.type, default: 0], (p & 0x7FFFF) &+ 1) } }
        for it in created where it.preId == nil { it.id = assign(it) }
        let themeEls = w.all("Theme")
        if themeEls.isEmpty { throw FaceCompilerError("No themes found in watchface!") }
        for (t, te) in themeEls.enumerated() {
            let ti = BuildTheme(); ti.index = t
            put32(&ti.entry, 0, try parseColor(te.raw("bgColor")))
            if te.string("type") == "AOD" {
                put32(&ti.entry, fo, (get32(ti.entry, fo) & ~2) | 1); header[0x1E] |= 4
            }
            var cgt = te.raw("colorGroupTable")
            if cgt == nil, !quirks { cgt = te.raw("colorGroup") }    // виправлення: exe пише «colorGroup», а читає «colorGroupTable»
            if let cgt {
                for c in try parseColorList(cgt) {
                    guard let i = colors.firstIndex(of: c) else { throw FaceCompilerError("Color #\(hexUpper(c, width: 6)) is not specified in Watchface colorGroupTable!") }
                    ti.colorGroups.append(UInt32(i))
                }
                put32(&ti.entry, fo, (get32(ti.entry, fo) & ~0x3FC) | (UInt32(ti.colorGroups.count * 4) & 0x3FC))
            }
            // назва стилю — C-рядок UTF-8 у записі теми за +0x58 (до 64 байтів, обрізка по межі символа);
            // порожня: «AOD» для AOD-теми, «Style N» для нормальної
            var nm = te.raw("name") ?? []
            if nm.first == 0x40 { throw FaceCompilerError("translations in theme headers are not supported yet") }
            if nm.isEmpty {
                let isAod = te.string("type") == "AOD"
                nm = Array((isAod ? "AOD" : "Style \(themeEls.prefix(t + 1).filter { $0.string("type") != "AOD" }.count)").utf8)
            }
            var nl = min(nm.count, 0x40)
            while nl < nm.count, nl > 0, nm[nl] & 0xC0 == 0x80 { nl -= 1 }   // не різати посеред символа
            for i in 0..<nl { ti.entry[no + i] = nm[i] }
            // превʼю — лише в першої нормальної теми; в інших і в AOD браслет генерує його сам
            if let pv = te.raw("preview"), t == themeEls.firstIndex(where: { $0.string("type") != "AOD" }) {
                guard pv.first == 0x40 else { throw FaceCompilerError("theme preview should be a reference, starts with @. Got: " + str(pv)) }
                let key = str(Array(pv.dropFirst()))
                guard let g = lists[2]?.first(where: { $0.name == key }) else {
                    throw FaceCompilerError("Reference to theme \(t) preview (\(str(pv))) not resolved!")
                }
                ti.preview = g
            }
            themes.append(ti); header[0x1C] = UInt8(truncatingIfNeeded: themes.count)
            var layoutNo: UInt32 = 0                   // номери Layout — по темі, з 0 (як в оригіналах)
            for le in te.all("Layout") {
                let it = try BuildItem(self, le, type: 0)
                it.theme = t
                it.name = it.defaultName(theme: t)      // «Layout_t_0» (id ще не призначено)
                it.listIndex = Int(layoutNo); it.id = layoutNo; layoutNo += 1
                if registry[it.id] == nil {
                    registry[it.id] = it.name
                    if let cur = byName[it.name] { if it.id < cur { byName[it.name] = it.id } } else { byName[it.name] = it.id }
                }
                ti.tables[0].append(it)
                try walk(ti, it)
            }
            // ресурси розпакованого циферблата лишаються в темі, з якої вони прийшли (ім'я «Тип_тема_номер»), навіть без посилань:
            // їх вибирає браслет (варіанти x000/x080/x100) — «невикористані» не видаляємо
            let isAodTheme = get32(ti.entry, fo) & 3 != 0
            for ty in 2..<nt {
                for x in lists[ty] ?? [] {
                    let mine = ty == 5 ? (x.nameTheme == nil ? !isAodTheme : x.nameTheme == t) : x.nameTheme == t
                    if mine && !ti.tables[ty].contains(where: { $0 === x }) { ti.tables[ty].append(x) }
                }
            }
            // записи таблиць — у порядку маніфесту (розпакувальник пише їх у порядку таблиць оригіналу)
            for ty in 0..<nt {
                ti.tables[ty] = ti.tables[ty].enumerated().sorted {
                    ($0.element.listIndex, $0.element.colorGroup, $0.offset) < ($1.element.listIndex, $1.element.colorGroup, $1.offset)
                }.map { $0.element }
            }
        }
        guard let wid = w.raw("id") else { throw FaceCompilerError("Watchface should have id parameter!") }
        // у циферблатах інших авторів ID буває різної довжини; у заголовку під нього є 0x40 байтів
        if wid.isEmpty || wid.count > 63 { throw FaceCompilerError("Watchface id must be 1 to 63 digits long!") }
        if !wid.allSatisfy({ $0 >= 0x30 && $0 <= 0x39 }) { throw FaceCompilerError("Watchface id must use digits only!") }
        for (i, c) in wid.enumerated() { header[0x28 + i] = c }
        let name = w.raw("name") ?? []
        var shownName = name
        headerTr = nil
        if name.first == 0x40 {
            // назва-переклад (Band 11): у заголовку 0xFFFFFFFF, номер перекладу й за +0x74/+0x78 блок мов (з дочірнього елемента HeaderName)
            let trId = UInt32(String(decoding: name.filter { $0 >= 0x30 && $0 <= 0x39 }, as: UTF8.self)) ?? 0
            if let hn = w.first("HeaderName") {
                var strs = [[UInt8]](repeating: [], count: FaceTables.languages.count)
                for c in hn.all("Item") {
                    if let li = FaceTables.languages.firstIndex(of: str(c.raw("language") ?? [])) { strs[li] = c.raw("str") ?? [] }
                }
                // як в офіційних файлах: у масці всі 33 мови, порожні мають довжину 0
                var lens = ByteWriter(), body: [UInt8] = [], mask: UInt64 = 0
                for i in 0..<33 {
                    let sv = i < strs.count ? strs[i] : []
                    mask |= UInt64(1) << UInt64(i); lens.u32(sv.count); body += sv
                }
                var bw = ByteWriter()
                bw.u64(mask); bw.append(lens.bytes); bw.append(body)
                headerTr = bw.bytes
                put32(&header, 0x68, 0xFFFF_FFFF); put32(&header, 0x6C, trId)
            } else {
                log.warn("Watchface name is a translation without HeaderName: name left empty")
            }
            shownName = []
        }
        for (i, c) in shownName.prefix(0x40).enumerated() { header[0x68 + i] = c }
        let anyAOD = Int((header[0x1E] >> 2) & 1)
        let slots = themes.contains { $0.tables[8].contains { !$0.isCondSlot } }
        var fl = header[0x1E] & ~2
        if themes.count - anyAOD > 1 || slots || !colors.isEmpty { fl |= 2 }
        if w.has("hdr1e"), let v = toInt(w.raw("hdr1e")) { fl |= UInt8(truncatingIfNeeded: v & 2) }   // біт 2 з оригіналу (прапорець вибору стилів/віджетів)
        header[0x1E] = fl
    }

    // MARK: Серіалізація (0x140027190)

    public func build() throws -> Data {
        log.info("Packing from project directory")
        try load()
        var off = 0xA8 + 4 * colors.count + themes.reduce(0) { $0 + esz + 4 * $1.colorGroups.count }
        for ti in themes {
            for ty in 0..<nt {   // Band 11: 12 таблиць (10 і 11 — умови й порожня додаткова; зміщення 0x5C/0x64 виходять самі)
                put32(&ti.entry, 8 + 8 * ty, UInt32(ti.tables[ty].count)); put32(&ti.entry, 12 + 8 * ty, UInt32(off))
                off += 16 * ti.tables[ty].count
            }
        }
        var blobs: [[UInt8]] = []
        // однакові за байтами блоки пишуться один раз на весь файл (усі теми й стилі, normal і AOD);
        // записи (id, довжина) лишаються всі, зміщення вказує на спільний блок. Layout (0) — свій у кожній темі; превʼю не ділиться.
        var shared: [[UInt8]: Int] = [:]
        var own = [[[UInt8]: Int]](repeating: [:], count: themes.count)      // Layout — за темою
        func place(_ t: Int, _ ty: Int, _ d: [UInt8]) -> Int {
            if ty == 0 { if let at = own[t][d] { return at } } else if let at = shared[d] { return at }
            if ty == 0 { own[t][d] = off } else { shared[d] = off }
            blobs.append(d)
            defer { off += d.count }
            return off
        }
        // превʼю теми — окремо, не ділиться
        func placeUnique(_ d: [UInt8]) -> Int {
            blobs.append(d)
            defer { off += d.count }
            return off
        }
        // порядок блоків у файлі, як в оригінальних циферблатах: за типом (0..9), усередині — за темою;
        // превʼю тем — на місці типу 1
        let ser: [[[[UInt8]]]] = try themes.map { ti in try (0..<nt).map { ty in try ti.tables[ty].map { try $0.serialize() } } }
        var at: [[[Int]]] = themes.map { ti in (0..<nt).map { ty in [Int](repeating: 0, count: ti.tables[ty].count) } }
        // порядок груп даних: з умовами (контейнер v9) — …7, 10, 9, 8; інакше за зростанням
        let hasCond = themes.contains { !$0.tables[10].isEmpty }
        let order: [Int] = hasCond ? [0, 1, 2, 3, 4, 5, 6, 7, 10, 9, 8, 11] : Array(0..<nt)
        for ty in order {
            if ty == 1 {
                for ti in themes {
                    if let p = ti.preview { put32(&ti.entry, 4, UInt32(placeUnique(try p.serialize()))) }
                }
            }
            for t in 0..<themes.count {
                for i in 0..<ser[t][ty].count { at[t][ty][i] = place(t, ty, ser[t][ty][i]) }
            }
        }
        put32(&header, 0x20, get32(themes[0].entry, 4))
        var recs = ByteWriter()
        for (t, ti) in themes.enumerated() {
            for ty in 0..<nt {
                for (i, it) in ti.tables[ty].enumerated() {
                    recs.u32(it.realId); recs.u32(0); recs.u32(UInt32(at[t][ty][i])); recs.u32(UInt32(ser[t][ty][i].count))
                }
            }
        }
        if let tr = headerTr {
            put32(&header, 0x74, UInt32(off)); put32(&header, 0x78, UInt32(tr.count))
            blobs.append(tr); off += tr.count
        }
        var out = header
        for c in colors { out += le32(c) }
        for ti in themes { out += ti.entry.prefix(esz); for c in ti.colorGroups { out += le32(c) } }
        out += recs.bytes
        for bl in blobs { out += bl }
        log.info("Saved")
        return Data(out)
    }

    /// Реєстр (--uidmap): «name: hex» із CR LF, лише записи з типом.
    public func uidMap() -> [UInt8] {
        var out = [UInt8]()
        for id in registry.keys.sorted() where id & 0x0F00_0000 != 0 {
            out += Array("\(registry[id]!): \(String(id, radix: 16))\r\n".utf8)
        }
        return out
    }
}

final class BuildTheme {
    var entry = [UInt8](repeating: 0, count: 0xB0)
    var tables: [[BuildItem]] = Array(repeating: [], count: 12)
    var colorGroups: [UInt32] = []
    var preview: BuildItem?
    var index = 0
}

func put32(_ a: inout [UInt8], _ o: Int, _ v: UInt32) {
    a[o] = UInt8(v & 0xFF); a[o + 1] = UInt8((v >> 8) & 0xFF); a[o + 2] = UInt8((v >> 16) & 0xFF); a[o + 3] = UInt8(v >> 24)
}
func get32(_ a: [UInt8], _ o: Int) -> UInt32 { a.u32(o) }
func le32(_ v: UInt32) -> [UInt8] { [UInt8(v & 0xFF), UInt8((v >> 8) & 0xFF), UInt8((v >> 16) & 0xFF), UInt8(v >> 24)] }
