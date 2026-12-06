import UIKit
import ImageIO

/// Мініатюри значків застосунків .rpk (78 × 78, PNG — стиснений формат), щоб показувати їх у списку встановлених.
/// Браслет значків не віддає (RPK.md), тож єдине джерело — пакет під час встановлення. Ключ — id застосунку.
/// Диск: Application Support (не Caches, щоб систему не очищала), поза резервними копіями.
///
/// Швидкодія (як у кеші превʼю магазину): екран читає лише з памʼяті (`image(for:)`) — у `body` немає ні диска, ні
/// декодування. Значки підвантажуються з диска у фоні й декодуються наперед (`preload`) до показу списку; запис і
/// видалення файлів — у послідовній фоновій черзі, головний потік їх не чекає.
enum RpkIconCache {
    static let side = 78  // 44 pt × 128 / 72: ті ж пікселі на pt, що й у картці встановлення

    /// Звичайний словник, а не NSCache: система не вичищає його при згортанні застосунку (значків мало, ~25 КБ кожен)
    private static let lock = NSLock()
    private static var memory: [String: UIImage] = [:]
    private static func cached(_ id: String) -> UIImage? { lock.lock(); defer { lock.unlock() }; return memory[id] }
    private static func put(_ image: UIImage?, _ id: String) { lock.lock(); memory[id] = image; lock.unlock() }
    /// Послідовна черга запису/видалення: порядок «видалити → записати» для одного id не плутається
    private static let writes = DispatchQueue(label: "RpkIconCache.writes", qos: .utility)

    private static let directory: URL? = {
        guard var url = try? FileManager.default.url(for: .applicationSupportDirectory, in: .userDomainMask,
                                                     appropriateFor: nil, create: true) else { return nil }
        // стара тека 64 px більше не використовується
        try? FileManager.default.removeItem(at: url.appendingPathComponent("RpkIcons", isDirectory: true))
        url.appendPathComponent("RpkIcons78", isDirectory: true)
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

    /// Лише з памʼяті — безпечно викликати з `body`
    static func image(for id: String) -> UIImage? { cached(id) }

    /// Підвантажує з диска в памʼять відсутні значки (фоновий потік, декодування наперед).
    /// Викликати до того, як список покаже ці застосунки.
    static func preload(_ ids: [String]) async {
        let missing = Array(Set(ids)).filter { cached($0) == nil }
        guard !missing.isEmpty else { return }
        await Task.detached(priority: .utility) {
            for id in missing {
                guard let url = file(id), let data = try? Data(contentsOf: url), let image = UIImage(data: data) else { continue }
                put(image.preparingForDisplay() ?? image, id)
            }
        }.value
    }

    /// Мініатюра `side` × `side` без декодування повного зображення (ImageIO), зі збереженням прозорості
    private static func thumbnail(_ png: [UInt8]) -> (image: UIImage, data: Data)? {
        let options: [CFString: Any] = [
            kCGImageSourceCreateThumbnailFromImageAlways: true,
            kCGImageSourceCreateThumbnailWithTransform: true,
            kCGImageSourceShouldCacheImmediately: true,
            kCGImageSourceThumbnailMaxPixelSize: side,
        ]
        guard let source = CGImageSourceCreateWithData(Data(png) as CFData, nil),
              let cg = CGImageSourceCreateThumbnailAtIndex(source, 0, options as CFDictionary) else { return nil }
        let image = UIImage(cgImage: cg, scale: 1, orientation: .up)
        guard let data = image.pngData() else { return nil }
        return (image, data)
    }

    /// Зберігає мініатюру значка з пакета: у памʼять одразу (список бачить її в тому ж оновленні), на диск — у фоні.
    /// Без значка (або якщо його не прочитати) старий значок цього id прибирається.
    static func store(id: String, png: [UInt8]?) {
        guard let url = file(id) else { return }
        guard let png, let thumb = thumbnail(png) else { remove(id: id); return }
        put(thumb.image, id)
        let data = thumb.data
        writes.async { try? data.write(to: url, options: .atomic) }
    }

    /// Видалення застосунку — видаляємо й значок
    static func remove(id: String) {
        put(nil, id)
        guard let url = file(id) else { return }
        writes.async { try? FileManager.default.removeItem(at: url) }
    }
}
