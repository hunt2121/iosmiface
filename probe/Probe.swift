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

    func run() {
        note(ProcessInfo.processInfo.operatingSystemVersionString)
        let k: CGFloat = 708.0 / 520.0
        let full = CGRect(x: 0, y: 0, width: 212, height: 520)
        let a = cg(212, 520, noise(212, 520, 1, alpha: false))
        let b = cg(212, 520, noise(212, 520, 2, alpha: true))
        shot("full") { _ in self.put(a, full) }
        shot("alpha") { _ in self.put(b, full) }
        shot("over") { _ in self.put(a, full); self.put(b, full) }
        shot("clear", opaque: false) { _ in self.put(b, full) }
        // лише по горизонталі й лише по вертикалі
        shot("horizontal") { _ in self.put(a, CGRect(x: 0, y: 0, width: 212, height: 520 / k)) }
        shot("vertical") { _ in self.put(a, CGRect(x: 0, y: 0, width: 212 / k, height: 520)) }
        // інші екрани
        for d in [2.0, 2.625, 2.75, 2.8125, 3.5, 4.0] as [CGFloat] { shot("density\(Int(d * 10000))", scale: 236 * d / 520) { _ in self.put(a, full) } }
        // малі картинки в різних місцях
        for (name, back, alpha) in [("small", false, false), ("smallAlpha", false, true), ("smallOver", true, true)] {
            shot(name) { _ in
                if back { self.put(a, full) }
                var y = 1, n: UInt32 = 100, w = 5, h = 7
                while y < 480 {
                    var x = 1
                    while x < 175 {
                        self.put(cg(w, h, noise(w, h, n, alpha: alpha)), CGRect(x: x, y: y, width: w, height: h))
                        x += w + 3; n += 1; w = 5 + Int(n * 7 % 29)
                    }
                    y += 40; h = 5 + Int(n * 11 % 31)
                }
            }
        }
        // дробові координати (крапка-індикатор, числа по центру)
        shot("fraction") { _ in
            var n: UInt32 = 300
            for j in 0..<12 { for i in 0..<5 {
                self.put(cg(30, 30, noise(30, 30, n, alpha: false)), CGRect(x: 2 + CGFloat(i) * 41 + CGFloat(i) * 0.37 + CGFloat(j) * 0.11, y: 2 + CGFloat(j) * 42 + CGFloat(i) * 0.21, width: 30, height: 30))
                n += 1
            } }
        }
        // повороти, як у стрілок
        for (name, w, h) in [("handNoise", 14, 120), ("handWhite", 14, 120), ("wide", 90, 60)] {
            for deg in [0, 1, 7, 30, 45, 57.5, 90, 133, 180, 211, 270, 297.5, 330] as [CGFloat] {
                shot("\(name)\(Int(deg * 10))") { c in
                    let px = name == "handWhite" ? solid(w, h, [255, 255, 255, 255]) : noise(w, h, 500, alpha: name == "wide")
                    c.saveGState()
                    c.translateBy(x: 106, y: 260); c.rotate(by: deg * .pi / 180)
                    self.put(cg(w, h, px), CGRect(x: -CGFloat(w) / 2, y: -CGFloat(h) + 7, width: CGFloat(w), height: CGFloat(h)))
                    c.restoreGState()
                }
            }
        }
        // вирізи: сектор, коло, смужка, прямокутник
        let white = cg(200, 200, solid(200, 200, [255, 255, 255, 255]))
        let r = CGRect(x: 6, y: 160, width: 200, height: 200)
        for (i, v) in ([(0, 90), (40, 224), (-140, 100), (220, -77.5), (10, 340)] as [(CGFloat, CGFloat)]).enumerated() {
            shot("sector\(i)") { c in
                let path = UIBezierPath()
                path.move(to: CGPoint(x: 106, y: 260))
                path.addArc(withCenter: CGPoint(x: 106, y: 260), radius: 94, startAngle: (v.0 - 90) * .pi / 180, endAngle: (v.0 + v.1 - 90) * .pi / 180, clockwise: v.1 >= 0)
                path.close()
                c.saveGState(); c.addPath(path.cgPath); c.clip(); self.put(white, r); c.restoreGState()
            }
            shot("ellipse\(i)") { c in
                let hw = 4 + CGFloat(i) * 1.5, t = v.0 * .pi / 180
                let q = CGPoint(x: 106 + 80 * sin(t), y: 260 - 80 * cos(t))
                c.saveGState(); c.addEllipse(in: CGRect(x: q.x - hw, y: q.y - hw, width: hw * 2, height: hw * 2)); c.clip(); self.put(white, r); c.restoreGState()
            }
            shot("line\(i)") { c in
                let t = v.0 * .pi / 180, ux = cos(t), uy = sin(t), big: CGFloat = 2000, len = 31.7 + CGFloat(i)
                func q(_ a: CGFloat, _ b: CGFloat) -> CGPoint { CGPoint(x: 106 + ux * a - uy * b, y: 260 + uy * a + ux * b) }
                c.saveGState(); c.addLines(between: [q(-big, -big), q(len, -big), q(len, big), q(-big, big)]); c.closePath(); c.clip(); self.put(white, r); c.restoreGState()
            }
            shot("rect\(i)") { c in
                c.saveGState(); c.clip(to: CGRect(x: 20 + CGFloat(i), y: 170 + CGFloat(i) * 3, width: 77 + CGFloat(i) * 5, height: 60)); self.put(white, r); c.restoreGState()
            }
        }
        shot("sectorNoise") { c in
            let path = UIBezierPath()
            path.move(to: CGPoint(x: 106, y: 260))
            path.addArc(withCenter: CGPoint(x: 106, y: 260), radius: 94, startAngle: -0.8, endAngle: 2.9, clockwise: true)
            path.close()
            self.put(a, full)
            c.saveGState(); c.addPath(path.cgPath); c.clip(); self.put(cg(200, 200, noise(200, 200, 900, alpha: true)), r); c.restoreGState()
        }
        note("готово")
    }
}
