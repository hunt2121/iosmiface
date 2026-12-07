// SPDX-License-Identifier: MIT
// Єдина форма циферблата в редакторі — як FaceCapsule у BandFace: капсула, рамка 3 pt ЗЗОВНІ
// (циферблат не перекривається). Однакова на списку, полотні й у перегляді.

import SwiftUI
import ImageIO

enum FaceFrame {
    /// Товщина рамки корпусу
    static let border: CGFloat = 3
    static let color = Color.gray.opacity(0.45)
    /// Рамка циферблата, який зараз на екрані браслета (той самий зелений #22A846, що й у магазині)
    static let activeColor = Color(red: 34 / 255, green: 168 / 255, blue: 70 / 255)
}

extension View {
    /// Обрізає вміст капсулою і додає рамку корпусу назовні (розмір зростає на 2 × border).
    func faceCapsule(active: Bool = false) -> some View {
        self
            .clipShape(Capsule(style: .continuous))
            .padding(FaceFrame.border)
            .background(Capsule(style: .continuous).fill(active ? FaceFrame.activeColor : FaceFrame.color))
    }
}

/// Картинка циферблата, що програє анімацію (UIImage з кадрами); звичайну показує як є.
/// SwiftUI Image анімованих UIImage не відтворює, тому UIImageView.
struct FaceImageView: UIViewRepresentable {
    let image: UIImage?

    func makeUIView(context: Context) -> UIImageView {
        let v = UIImageView()
        v.contentMode = .scaleAspectFill
        v.clipsToBounds = true
        v.setContentHuggingPriority(.defaultLow, for: .horizontal)
        v.setContentHuggingPriority(.defaultLow, for: .vertical)
        v.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        v.setContentCompressionResistancePriority(.defaultLow, for: .vertical)
        return v
    }

    func updateUIView(_ v: UIImageView, context: Context) {
        guard v.image !== image else { return }
        v.image = image
        if image?.images != nil { v.startAnimating() }
    }
}

/// Програє GIF покадрово (ImageIO декодує кадр перед показом), тож у пам'яті лише поточний кадр.
/// Час рахується за годинником екрана, а не за затримками GIF: затримка менше 20 мс у GIF неможлива, тож справжній цикл
/// анімації (BFC у коментарі файла) масштабує час. Усі кадри показуються по порядку, швидкість як на браслеті.
struct FaceAnimationView: UIViewRepresentable {
    let gif: Data

    final class Coordinator: NSObject {
        var playing: Data?
        weak var view: UIImageView?
        var link: CADisplayLink?
        var source: CGImageSource?
        var ends: [Double] = []      // кінець кожного кадру в часі GIF, с
        var scale = 1.0              // час GIF на секунду справжнього часу
        var start: CFTimeInterval = 0
        var last = -1

        func play(_ data: Data, in v: UIImageView) {
            stop()
            view = v
            guard let src = CGImageSourceCreateWithData(data as CFData, nil) else { return }
            let n = CGImageSourceGetCount(src)
            guard n > 0 else { return }
            var t = 0.0
            ends = (0..<n).map { i in
                let g = (CGImageSourceCopyPropertiesAtIndex(src, i, nil) as? [CFString: Any])?[kCGImagePropertyGIFDictionary] as? [CFString: Any]
                let d = (g?[kCGImagePropertyGIFUnclampedDelayTime] as? Double) ?? (g?[kCGImagePropertyGIFDelayTime] as? Double) ?? 0.1
                t += max(0.01, d)
                return t
            }
            let real = GIFEncoder.cycleMs(in: data).map { Double($0) / 1000 } ?? t
            scale = real > 0 ? t / real : 1
            source = src
            last = -1
            start = 0
            if n == 1 { v.image = CGImageSourceCreateImageAtIndex(src, 0, nil).map { UIImage(cgImage: $0) }; return }
            let l = CADisplayLink(target: self, selector: #selector(tick(_:)))
            l.add(to: .main, forMode: .common)
            link = l
        }

        @objc func tick(_ l: CADisplayLink) {
            guard let v = view, let src = source, let total = ends.last else { stop(); return }
            if start == 0 { start = l.timestamp }
            let pos = ((l.timestamp - start) * scale).truncatingRemainder(dividingBy: total)
            let i = ends.firstIndex { $0 > pos } ?? ends.count - 1
            guard i != last else { return }
            last = i
            if let cg = CGImageSourceCreateImageAtIndex(src, i, nil) { v.image = UIImage(cgImage: cg) }
        }

        func stop() { link?.invalidate(); link = nil; source = nil }
        deinit { link?.invalidate() }
    }

    func makeCoordinator() -> Coordinator { Coordinator() }

    func makeUIView(context: Context) -> UIImageView {
        let v = UIImageView()
        v.contentMode = .scaleAspectFill
        v.clipsToBounds = true
        v.setContentHuggingPriority(.defaultLow, for: .horizontal)
        v.setContentHuggingPriority(.defaultLow, for: .vertical)
        v.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        v.setContentCompressionResistancePriority(.defaultLow, for: .vertical)
        return v
    }

    func updateUIView(_ v: UIImageView, context: Context) {
        let c = context.coordinator
        guard c.playing != gif else { return }
        c.playing = gif
        c.play(gif, in: v)
    }

    static func dismantleUIView(_ v: UIImageView, coordinator: Coordinator) {
        coordinator.stop()
    }
}
