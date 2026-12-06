import UIKit

/// Мініатюри значків застосунків .rpk (64 × 64, PNG — стиснений формат), щоб показувати їх у списку встановлених.
/// Браслет значків не віддає (RPK.md), тож єдине джерело — пакет під час встановлення. Ключ — id застосунку.
/// Зберігається в Application Support (не в Caches, щоб систему не очищала), поза резервними копіями.
enum RpkIconCache {
    static let side = 64
    private static let memory = NSCache<NSString, UIImage>()

    private static let directory: URL? = {
        guard var url = try? FileManager.default.url(for: .applicationSupportDirectory, in: .userDomainMask,
                                                     appropriateFor: nil, create: true) else { return nil }
        url.appendPathComponent("RpkIcons", isDirectory: true)
        try? FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        var values = URLResourceValues(); values.isExcludedFromBackup = true
        try? url.setResourceValues(values)
        return url
    }()

    /// Ім'я файла з id: лише літери й цифри, решта кодується (шлях вийти за теку не може)
    private static func file(_ id: String) -> URL? {
        guard !id.isEmpty, let name = id.addingPercentEncoding(withAllowedCharacters: .alphanumerics) else { return nil }
        return directory?.appendingPathComponent(name + ".png")
    }

    /// Зберігає мініатюру значка з пакета. Без значка (або якщо його не прочитати) старий значок цього id прибирається.
    static func store(id: String, png: [UInt8]?) {
        guard let url = file(id) else { return }
        memory.removeObject(forKey: id as NSString)
        guard let png, let source = UIImage(data: Data(png)), source.size.width > 0, source.size.height > 0 else {
            try? FileManager.default.removeItem(at: url); return
        }
        let format = UIGraphicsImageRendererFormat()
        format.scale = 1; format.opaque = false
        let target = CGFloat(side)
        let thumb = UIGraphicsImageRenderer(size: CGSize(width: target, height: target), format: format).image { _ in
            // заповнити квадрат по меншій стороні (значок квадратний, але на всяк випадок)
            let k = max(target / source.size.width, target / source.size.height)
            let w = source.size.width * k, h = source.size.height * k
            source.draw(in: CGRect(x: (target - w) / 2, y: (target - h) / 2, width: w, height: h))
        }
        guard let data = thumb.pngData() else { return }
        try? data.write(to: url, options: .atomic)
    }

    static func image(for id: String) -> UIImage? {
        if let cached = memory.object(forKey: id as NSString) { return cached }
        guard let url = file(id), let data = try? Data(contentsOf: url), let image = UIImage(data: data) else { return nil }
        memory.setObject(image, forKey: id as NSString)
        return image
    }

    /// Видалення застосунку — видаляємо й значок
    static func remove(id: String) {
        memory.removeObject(forKey: id as NSString)
        if let url = file(id) { try? FileManager.default.removeItem(at: url) }
    }
}
