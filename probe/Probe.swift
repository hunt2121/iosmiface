// Тимчасово: як iOS масштабує й змішує картинки (лише випадкові пікселі)
import UIKit

struct Rng {
    var s: UInt32
    mutating func next() -> UInt8 { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return UInt8(truncatingIfNeeded: s >> 11) }
}

func noise(_ w: Int, _ h: Int, _ seed: UInt32, alpha: Bool) -> [UInt8] {
    var r = Rng(s: seed)
    var px = [UInt8](repeating: 255, count: w * h * 4)
    for i in 0..<(w * h) {
        px[i * 4] = r.next(); px[i * 4 + 1] = r.next(); px[i * 4 + 2] = r.next()
        let a = r.next()
        if alpha { px[i * 4 + 3] = a }
    }
    return px
}

func solid(_ w: Int, _ h: Int, _ c: [UInt8]) -> [UInt8] {
    var px = [UInt8](repeating: 0, count: w * h * 4)
    for i in 0..<(w * h * 4) { px[i] = c[i % 4] }
    return px
}

/// Те саме, що RGBAImage.cgImage у редакторі
func cg(_ w: Int, _ h: Int, _ px: [UInt8]) -> CGImage {
    CGImage(width: w, height: h, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: w * 4, space: CGColorSpaceCreateDeviceRGB(),
            bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.last.rawValue), provider: CGDataProvider(data: Data(px) as CFData)!,
            decode: nil, shouldInterpolate: true, intent: .defaultIntent)!
}

/// Те саме, що FacePreviews.pixels
func rgba(_ img: CGImage) -> [UInt8] {
    let w = img.width, h = img.height
    var px = [UInt8](repeating: 0, count: w * h * 4)
    px.withUnsafeMutableBytes { p in
        let ctx = CGContext(data: p.baseAddress, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4,
                            space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
        ctx.draw(img, in: CGRect(x: 0, y: 0, width: w, height: h))
    }
    return px
}

final class Probe {
    let dir: URL
    var log = ""
    init(_ dir: URL) { self.dir = dir }

    func note(_ s: String) { log += s + "\n"; try? log.write(to: dir.appendingPathComponent("log.txt"), atomically: true, encoding: .utf8) }

    func shot(_ name: String, scale: CGFloat = 708.0 / 520.0, opaque: Bool = true, _ draw: (CGContext) -> Void) {
        let size = CGSize(width: 212, height: 520)
        let fmt = UIGraphicsImageRendererFormat()
        fmt.scale = scale
        fmt.opaque = opaque
        let img = UIGraphicsImageRenderer(size: size, format: fmt).image { ctx in
            let c = ctx.cgContext
            c.interpolationQuality = .high
            if opaque {
                c.setFillColor(UIColor(red: 0, green: 0, blue: 0, alpha: 1).cgColor)
                c.fill(CGRect(origin: .zero, size: size))
            }
            draw(c)
        }
        guard let g = img.cgImage else { note("\(name) немає"); return }
        try? Data(rgba(g)).write(to: dir.appendingPathComponent(name + ".rgba"))
        note("\(name) \(g.width) \(g.height) bpc \(g.bitsPerComponent) bpp \(g.bitsPerPixel) info \(g.bitmapInfo.rawValue) space \(String(describing: g.colorSpace?.name))")
    }

    func put(_ i: CGImage, _ r: CGRect) { UIImage(cgImage: i).draw(in: r) }

    var g = Rng(s: 1)
    /// 0…1 із кроком 1/65536
    func f() -> CGFloat { let a = Int(g.next()), b = Int(g.next()); return CGFloat(a * 256 + b) / 65536 }

    func run() {
        note("\(UIDevice.current.systemName) \(UIDevice.current.systemVersion)")
        let full = CGRect(x: 0, y: 0, width: 212, height: 520)
        let white = cg(212, 520, solid(212, 520, [255, 255, 255, 255]))
        let wide = cg(90, 60, noise(90, 60, 500, alpha: false)), wide1 = cg(90, 60, solid(90, 60, [255, 255, 255, 255]))
        let hand = cg(14, 120, noise(14, 120, 501, alpha: false)), hand1 = cg(14, 120, solid(14, 120, [255, 255, 255, 255]))
        // повороти: по дві картинки на знімок — кольорова (місце точки) і біла (покриття)
        g = Rng(s: 7001)
        for n in 0..<110 {
            let deg: CGFloat = n < 60 ? CGFloat(n * 6 + 1) : f() * 360
            let dx: CGFloat = n % 2 == 0 ? 0 : f(), dy: CGFloat = n % 2 == 0 ? 0 : f()
            shot("rot\(n)") { c in
                for (j, (a, w, h)) in [(wide, 90, 60), (wide1, 90, 60)].enumerated() {
                    c.saveGState(); c.translateBy(x: 106 + dx, y: 90 + dy + CGFloat(j) * 110); c.rotate(by: deg * .pi / 180)
                    self.put(a, CGRect(x: -CGFloat(w) / 2, y: -CGFloat(h) + 27, width: CGFloat(w), height: CGFloat(h))); c.restoreGState()
                }
                for (j, (a, w, h)) in [(hand, 14, 120), (hand1, 14, 120)].enumerated() {
                    c.saveGState(); c.translateBy(x: 54 + dx + CGFloat(j) * 104, y: 390 + dy); c.rotate(by: deg * .pi / 180)
                    self.put(a, CGRect(x: -CGFloat(w) / 2, y: -CGFloat(h) + 65, width: CGFloat(w), height: CGFloat(h))); c.restoreGState()
                }
            }
        }
        // вирізи: 12 фігур на знімок, кожна у своїй клітинці 70×130
        func cells(_ name: String, _ count: Int, _ seed: UInt32, _ path: @escaping (CGContext, CGFloat, CGFloat) -> Void) {
            g = Rng(s: seed)
            for n in 0..<count { shot("\(name)\(n)") { c in
                for j in 0..<12 {
                    c.saveGState(); path(c, CGFloat(j % 3) * 70 + 1, CGFloat(j / 3) * 130); c.clip(); self.put(white, full); c.restoreGState()
                }
            } }
        }
        cells("tri", 25, 7002) { c, x, y in
            let p = (0..<3).map { _ in CGPoint(x: x + 1 + self.f() * 67, y: y + 1 + self.f() * 127) }
            c.addLines(between: p); c.closePath()
        }
        cells("circle", 25, 7003) { c, x, y in
            let r = 2 + self.f() * 31, cx = x + 34.5 + self.f(), cy = y + 65 + self.f()
            c.addEllipse(in: CGRect(x: cx - r, y: cy - r, width: r * 2, height: r * 2))
        }
        cells("arc", 25, 7004) { c, x, y in
            let r = 2 + self.f() * 31, cx = x + 34.5 + self.f(), cy = y + 65 + self.f(), a = self.f() * 360, b = 5 + self.f() * 345
            let path = UIBezierPath()
            path.move(to: CGPoint(x: cx, y: cy))
            path.addArc(withCenter: CGPoint(x: cx, y: cy), radius: r, startAngle: a * .pi / 180, endAngle: (a + b) * .pi / 180, clockwise: true)
            path.close(); c.addPath(path.cgPath)
        }
        // великі сектори, як у круглих шкал
        g = Rng(s: 7005)
        for n in 0..<40 {
            let r = 60 + f() * 44, a = f() * 360, b = 5 + f() * 345
            shot("big\(n)") { c in
                let path = UIBezierPath()
                path.move(to: CGPoint(x: 106, y: 260))
                path.addArc(withCenter: CGPoint(x: 106, y: 260), radius: r, startAngle: a * .pi / 180, endAngle: (a + b) * .pi / 180, clockwise: true)
                path.close(); c.saveGState(); c.addPath(path.cgPath); c.clip(); self.put(white, full); c.restoreGState()
            }
        }
        note("готово")
    }
}
