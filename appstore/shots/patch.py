#!/usr/bin/env python3
"""Лише для знімків App Store в CI: змінює КОПІЮ коду на машині збірки (у репозиторій ці зміни не потрапляють).
Показує підключений Band 10, циферблат на Головній (картинкою), магазин із локального сервера і відкриває потрібний екран."""
import re
def sub(path, *pairs):
    s = open(path, encoding="utf-8").read()
    for a, b in pairs:
        assert s.count(a) >= 1, (path, a)
        s = s.replace(a, b, 1)
    open(path, "w", encoding="utf-8").write(s)

sub("project.yml", ('BandFaceStoreURL: "https://bandface-store.bfapp.workers.dev"',
    'BandFaceStoreURL: "http://127.0.0.1:8765"\n        NSAppTransportSecurity: {NSAllowsArbitraryLoads: true, NSAllowsLocalNetworking: true}'))
sub("Sources/StoreRemote.swift", ('base.appendingPathComponent("catalog.json")', 'base.appendingPathComponent("catalog\\(UserDefaults.standard.string(forKey: "shot") == "store2" ? "2" : "")-\\(UserDefaults.standard.string(forKey: "shotLang") ?? "en").json")'))
sub("Sources/BLEManager.swift", ("central = CBCentralManager(delegate: self, queue: .main)",
    "central = CBCentralManager(delegate: self, queue: .main, options: [CBCentralManagerOptionShowPowerAlertKey: false])"))
sub("Sources/ContentView.swift",
    ("                                    NewBadge()", "                                    EmptyView()"),   # без позначки NEW на знімках
    ('KeychainStore.load(account: "authKey") ?? ""', 'String(repeating: "0a", count: 16)'),
    ("private func syncDeviceFaces(force: Bool = false, retryOnce: Bool = false) async {", "private func syncDeviceFaces(force: Bool = false, retryOnce: Bool = false) async {\n        if Bool(true) { return }"),
    ("            bandPreview.attach(ble) { authKey }\n            autoFindKey()\n", "            Task { @MainActor in await shotSetup() }\n"),
    ("    // MARK: - Магазин і налаштування\n", '''    struct ShotWord: Decodable { let x, y: Int; let png: String }
    struct ShotHome: Decodable { let id, name, file, preview: String; let size: Int }
    @MainActor private func shotSetup() async {
        let d = UserDefaults.standard, lang = d.string(forKey: "shotLang") ?? "en", shot = d.string(forKey: "shot") ?? "home"
        func get(_ p: String) async -> Data? { try? await URLSession.shared.data(from: StoreServer.base!.appendingPathComponent(p)).0 }
        ble.connectedName = "Xiaomi Smart Band 10"; ble.connectedID = UUID(); ble.servicesReady = true
        if let h = await get("home-\\(lang).json").flatMap({ try? JSONDecoder().decode(ShotHome.self, from: $0) }) {
            var b = [UInt8](repeating: 0, count: h.size)
            b[0] = 0x5A; b[1] = 0xA5
            for (i, c) in h.id.utf8.enumerated() { b[0x28 + i] = c }
            for (i, c) in h.name.utf8.enumerated() { b[0x68 + i] = c }
            face = try? FaceFile(bytes: b); fileName = h.file
            if let p = await get(h.preview) { filePreview = UIImage(data: p, scale: 1) }
        }
        switch shot {
        case "home":   // імітація встановлення: 25 %
            busy = true; progress = 23.0 / 92.0
            progressText = String(localized: "Передача \\(String(23))/\\(String(92))")
        case "store", "store2": tab = .store
        case "face":
            tab = .store
            try? await Task.sleep(nanoseconds: 5_000_000_000)
            storeOpenKey = "arch"
        case "editor":
            if let data = await get("editor-\\(lang).bin"), let p = try? editorStore.importBin(data, name: "ORBIT") {
                // ORBIT інших мов: в англійський файл із магазину підставляються картинки «субота» і «травень» та їхнє місце
                if let j = await get("orbit-\\(lang).json").flatMap({ try? JSONDecoder().decode([String: ShotWord].self, from: $0) }),
                   let res = p.root.first("Resources") {
                    for def in res.all("DataItemImageValues") {
                        guard let w = j[def.string("source") ?? ""], let png = Data(base64Encoded: w.png), let name = def.string("name"),
                              let theme = p.root.all("Theme").first, let lay = theme.all("Layout").first(where: { $0.string("ref") == "@" + name }) else { continue }
                        lay.set("x", int: w.x); lay.set("y", int: w.y)
                        for arr in res.all("ImageArray") where "@" + (arr.string("name") ?? "") == def.string("ref") {
                            for img in arr.all("Image") { if let src = img.string("src") { p.setFile(src, png) } }
                        }
                    }
                    p.save()
                }
                tab = .editor
                try? await Task.sleep(nanoseconds: 800_000_000)
                editorProject = p
            }
        default: break
        }
    }

    // MARK: - Магазин і налаштування
'''))
sub("FaceEditor/Editor/Views/EditorView.swift", ("            if project.reloadFromDisk() { dropMissingSelection() }\n        }\n", '''            if project.reloadFromDisk() { dropMissingSelection() }
            // виділено день тижня (y ≈ 290)
            DispatchQueue.main.asyncAfter(deadline: .now() + 3) {
                selected = project.themes.first?.elements.filter { $0.tag == "Layout" }.min { abs($0.int("y") - 290) < abs($1.int("y") - 290) }
                tab = .position
            }
        }
'''))
