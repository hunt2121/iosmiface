import UIKit
import ImageIO

/// Мініатюри циферблатів, встановлених не з магазину, для меню «Встановлено» (39 × 90 px: капсула 13 × 30 pt × 3).
/// Лише для цього меню; у магазині й на Головній свої превʼю. Браслет превʼю не віддає, тож єдине джерело — файл
/// у момент встановлення. Ключ — ID циферблата. Диск: Application Support, поза резервними копіями, PNG.
///
/// Швидкодія як у `RpkIconCache`: екран читає лише з памʼяті (`image(for:)`), диск і декодування — у фоні
/// (`preload`), запис і видалення — у послідовній черзі.
enum FaceThumbCache {
    static let height = 90

    /// Звичайний словник, а не NSCache: система не вичищає його при згортанні застосунку (мініатюр мало, ~14 КБ кожна)
    private static let lock = NSLock()
    private static var memory: [String: UIImage] = [:]
    private static func cached(_ id: String) -> UIImage? { lock.lock(); defer { lock.unlock() }; return memory[id] }
    private static func put(_ image: UIImage?, _ id: String) { lock.lock(); memory[id] = image; lock.unlock() }
    private static let writes = DispatchQueue(label: "FaceThumbCache.writes", qos: .utility)

    private static let directory: URL? = {
        guard var url = try? FileManager.default.url(for: .applicationSupportDirectory, in: .userDomainMask,
                                                     appropriateFor: nil, create: true) else { return nil }
        url.appendPathComponent("FaceThumbs90", isDirectory: true)
        try? FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        var values = URLResourceValues(); values.isExcludedFromBackup = true
        try? url.setResourceValues(values)
        return url
    }()

    private static func name(_ id: String) -> String? { id.isEmpty ? nil : id.addingPercentEncoding(withAllowedCharacters: .alphanumerics) }
    private static func file(_ id: String) -> URL? { name(id).flatMap { directory?.appendingPathComponent($0 + ".png") } }

    /// Лише з памʼяті — безпечно з `body`
    static func image(for id: String) -> UIImage? { cached(id) }

    /// Підвантажує з диска в памʼять відсутні мініатюри (фон, декодування наперед)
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

    /// Підвантажує в памʼять усі збережені на диску мініатюри (запуск і повернення в застосунок), не чекаючи списку з браслета
    static func preloadStored() async {
        guard let directory else { return }
        let ids: [String] = ((try? FileManager.default.contentsOfDirectory(atPath: directory.path)) ?? [])
            .compactMap { ($0 as NSString).deletingPathExtension.removingPercentEncoding }
        await preload(ids)
    }

    /// Зменшує превʼю до `height` px заввишки (ImageIO, без повного декодування) і зберігає: у памʼять одразу, на диск у фоні
    static func store(id: String, image source: UIImage?) {
        guard let url = file(id) else { return }
        guard let png = source?.pngData(),
              let src = CGImageSourceCreateWithData(png as CFData, nil),
              let cg = CGImageSourceCreateThumbnailAtIndex(src, 0, [
                  kCGImageSourceCreateThumbnailFromImageAlways: true,
                  kCGImageSourceShouldCacheImmediately: true,
                  kCGImageSourceThumbnailMaxPixelSize: height,
              ] as CFDictionary) else { remove(id: id); return }
        let image = UIImage(cgImage: cg, scale: 1, orientation: .up)
        guard let data = image.pngData() else { remove(id: id); return }
        put(image, id)
        writes.async { try? data.write(to: url, options: .atomic) }
    }

    static func remove(id: String) {
        put(nil, id)
        guard let url = file(id) else { return }
        writes.async { try? FileManager.default.removeItem(at: url) }
    }

    /// Прибирає мініатюри циферблатів, яких уже немає на браслеті (видалені на екрані годинника чи іншим застосунком).
    /// Викликати лише з успішного непорожнього списку.
    static func prune(keeping ids: Set<String>) {
        guard let directory else { return }
        let keep = Set(ids.compactMap(name))
        writes.async {
            for file in (try? FileManager.default.contentsOfDirectory(atPath: directory.path)) ?? [] {
                let base = (file as NSString).deletingPathExtension
                guard !keep.contains(base) else { continue }
                try? FileManager.default.removeItem(at: directory.appendingPathComponent(file))
                if let id = base.removingPercentEncoding { put(nil, id) }
            }
        }
    }
}
