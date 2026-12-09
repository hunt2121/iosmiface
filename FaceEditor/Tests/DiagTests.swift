import XCTest
import FaceCompiler
@testable import BandFace

/// Тимчасова діагностика: чому на Xcode 27 не знаходиться preview_0.png. Результат — у повідомленнях XCTFail (DIAG).
@MainActor
final class DiagTests: XCTestCase {
    func testDiagPreview() throws {
        let store = ProjectStore()
        let p = store.create(name: "Diag")
        defer { store.delete(p) }
        let (frame, _) = FaceRenderer(p).render(theme: 0, scale: 1)
        var d = "frame=\(frame.size) cg=\(frame.cgImage != nil)"
        let size = FaceProject.previewSize
        let small = AssetFactory.render(size.w, size.h) { ctx in
            ctx.interpolationQuality = .high
            frame.draw(in: CGRect(x: 0, y: 0, width: size.w, height: size.h))
        }
        let nonzero = small.px.enumerated().filter { $0.offset % 4 != 3 && $0.element != 0 }.count
        d += " small=\(small.w)x\(small.h) nonzeroRGB=\(nonzero)"
        let q = small.quantized()
        d += " quantPx=\(q.px.count)"
        let png = q.png
        d += " pngBytes=\(png.count)"
        let dec = PNG.decode([UInt8](png))
        d += " pngDecode=\(dec == nil ? "nil" : "\(dec!.w)x\(dec!.h)")"
        let st = p.storageWithFreshPreviews()
        let names = st.files.keys.filter { $0.contains("preview") }.sorted()
        d += " storageKeys=\(names)"
        if let f = st.files["preview_0.png"] {
            d += " file=\(f.count) decode=\(PNG.decode([UInt8](f)) == nil ? "nil" : "ok") imgDecoder=\(ImageDecoder.decode([UInt8](f)) == nil ? "nil" : "ok")"
        }
        d += " themes=\(p.themes.count) firstNormal=\(p.firstNormalTheme)"
        XCTFail("DIAG: \(d)")
    }
}
