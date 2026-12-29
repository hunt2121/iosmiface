// SPDX-License-Identifier: LicenseRef-BandFace
// Єдина форма циферблата в редакторі — як FaceCapsule у BandFace: капсула, рамка 3 pt ЗЗОВНІ
// (циферблат не перекривається). Однакова на списку, полотні й у перегляді.

import SwiftUI
import ImageIO

enum FaceFrame {
    /// Товщина рамки корпусу
    static let border: CGFloat = 3
    static let color = Color.gray.opacity(0.45)
    /// Рамка циферблата, який зараз на екрані браслета (той самий зелений #22A846, що й у магазині)
    /// Рамка циферблата, превʼю якого зараз видно на браслеті
    static let previewColor = Color.accentColor
    static let activeColor = Color(red: 34 / 255, green: 168 / 255, blue: 70 / 255)
}

extension View {
    /// Обрізає вміст капсулою і додає рамку корпусу назовні (розмір зростає на 2 × border).
    func faceCapsule(active: Bool = false, onBand: Bool = false) -> some View {
        self
            .clipShape(Capsule(style: .continuous))
            .padding(FaceFrame.border)
            .background(Capsule(style: .continuous).fill(onBand ? FaceFrame.previewColor : active ? FaceFrame.activeColor : FaceFrame.color))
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
/// Економія: годинник працює лише поки вигляд на екрані (у вікні), не частіше 60 Гц; кадр міняється лише коли змінився
/// його номер; декодування йде не в головному потоці, і якщо не встигає — береться найновіший кадр, черги немає.
struct FaceAnimationView: UIViewRepresentable {
    let gif: Data

    final class AnimatedImageView: UIImageView {
        var onWindow: ((Bool) -> Void)?
        override func didMoveToWindow() {
            super.didMoveToWindow()
            onWindow?(window != nil)
        }
    }

    final class Coordinator: NSObject {
        var playing: Data?
        weak var view: UIImageView?
        private var link: CADisplayLink?
        private var source: CGImageSource?
        private var ends: [Double] = []      // кінець кожного кадру в часі GIF, с
        private var scale = 1.0              // час GIF на секунду справжнього часу
        private var start: CFTimeInterval = 0
        private var last = -1                // номер кадру, що вже замовлено
        private var shown = -1               // номер кадру, що показано
        private var wanted = -1
        private var inFlight = false
        private var generation = 0
        private var visible = false
        private let queue = DispatchQueue(label: "bandface.gif", qos: .userInteractive)

        func play(_ data: Data, in v: UIImageView) {
            stop()
            view = v
            guard let src = CGImageSourceCreateWithData(data as CFData, [kCGImageSourceShouldCache: false] as CFDictionary) else { return }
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
            generation += 1
            last = -1; shown = -1; wanted = -1; inFlight = false; start = 0
            // перший кадр одразу, щоб не було порожнього місця до першого тіку
            if let cg = CGImageSourceCreateImageAtIndex(src, 0, nil) { v.image = UIImage(cgImage: cg); shown = 0; last = 0 }
            if n > 1, visible { startLink() }
        }

        /// Вигляд з'явився у вікні або зник: годинник лише поки його видно
        func setVisible(_ on: Bool) {
            visible = on
            if on, source != nil, ends.count > 1 { start = 0; startLink() } else { link?.invalidate(); link = nil }
        }

        private func startLink() {
            guard link == nil else { return }
            let l = CADisplayLink(target: self, selector: #selector(tick(_:)))
            l.preferredFrameRateRange = CAFrameRateRange(minimum: 30, maximum: 60, preferred: 60)   // кадри Sprite ≤ 60 на с: 120 Гц не потрібні
            l.add(to: .main, forMode: .common)
            link = l
        }

        @objc private func tick(_ l: CADisplayLink) {
            guard view != nil, source != nil, let total = ends.last else { stop(); return }
            if start == 0 { start = l.timestamp }
            let pos = ((l.timestamp - start) * scale).truncatingRemainder(dividingBy: total)
            let i = ends.firstIndex { $0 > pos } ?? ends.count - 1
            guard i != last else { return }
            last = i
            wanted = i
            pump()
        }

        /// Декодує замовлений кадр у фоні; поки йде декодування, нові замовлення лише оновлюють `wanted`
        private func pump() {
            guard !inFlight, wanted != shown, wanted >= 0, let src = source else { return }
            let i = wanted, gen = generation
            inFlight = true
            queue.async {
                let cg = CGImageSourceCreateImageAtIndex(src, i, nil)
                DispatchQueue.main.async { [weak self] in
                    guard let self, gen == self.generation else { return }
                    self.inFlight = false
                    if let cg, let v = self.view { v.image = UIImage(cgImage: cg); self.shown = i }
                    else { self.shown = i }
                    self.pump()
                }
            }
        }

        func stop() {
            generation += 1
            link?.invalidate(); link = nil
            source = nil
            inFlight = false
        }
        deinit { link?.invalidate() }
    }

    func makeCoordinator() -> Coordinator { Coordinator() }

    func makeUIView(context: Context) -> UIImageView {
        let v = AnimatedImageView()
        v.contentMode = .scaleAspectFill
        v.clipsToBounds = true
        v.setContentHuggingPriority(.defaultLow, for: .horizontal)
        v.setContentHuggingPriority(.defaultLow, for: .vertical)
        v.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        v.setContentCompressionResistancePriority(.defaultLow, for: .vertical)
        let c = context.coordinator
        v.onWindow = { [weak c] on in c?.setVisible(on) }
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
