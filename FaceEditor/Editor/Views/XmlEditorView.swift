// SPDX-License-Identifier: LicenseRef-BandFace
// Режим XML: manifest.xml з підсвіткою й номерами рядків, рядок з помилкою червоним, мініатюра превʼю.
// «Застосувати» — одна зміна в історії (кнопка «Скасувати» в редакторі повертає).

import SwiftUI
import UIKit
import FaceCompiler

struct XmlEditorView: View {
    @ObservedObject var project: FaceProject
    let theme: Int
    var variant = 0
    @Environment(\.dismiss) private var dismiss
    @State private var text = ""
    @State private var base = ""
    @State private var errorLine = 0
    @State private var status = ""
    @State private var isError = false
    @State private var preview: UIImage?
    @State private var check: Task<Void, Never>?
    @State private var previewTask: Task<Void, Never>?
    @State private var askLeave = false
    @State private var showPreview = false
    /// клавіатура відкрита — нижню панель ховаємо, щоб тексту лишалось більше місця
    @State private var keyboard = false

    private var dirty: Bool { text != base }

    var body: some View {
        NavigationStack {
            VStack(spacing: 0) {
                CodeTextView(text: $text, errorLine: errorLine)
                Divider()
                if keyboard {
                    // над клавіатурою — лише один рядок стану, і тільки коли є помилка
                    if isError {
                        Text(verbatim: status).font(.caption).foregroundStyle(Color.red)
                            .lineLimit(1).frame(maxWidth: .infinity, alignment: .leading)
                            .padding(.horizontal, 14).padding(.vertical, 5)
                    }
                } else {
                HStack(spacing: 10) {
                    Button { showPreview = true } label: {
                        Group {
                            if let preview { Image(uiImage: preview).resizable().scaledToFit() } else { Color.black }
                        }
                        .frame(width: 26, height: 64)
                        .clipShape(Capsule())
                        .overlay(Capsule().stroke(Color.gray, lineWidth: 1.5))
                        // зона натискання ширша за мініатюру на 14 pt з усіх боків; вигляд і розкладка ті самі
                        .padding(14).contentShape(Rectangle()).padding(-14)
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel(Text("Превʼю"))
                    Text(verbatim: status).font(.caption).foregroundStyle(isError ? Color.red : Color.secondary)
                        .lineLimit(3).frame(maxWidth: .infinity, alignment: .leading)
                }
                .padding(.horizontal, 14).padding(.vertical, 8)
                }
            }
            .onReceive(NotificationCenter.default.publisher(for: UIResponder.keyboardWillShowNotification)) { _ in keyboard = true }
            .onReceive(NotificationCenter.default.publisher(for: UIResponder.keyboardWillHideNotification)) { _ in keyboard = false }
            .navigationTitle("manifest.xml")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Закрити") { if dirty { askLeave = true } else { dismiss() } }
                }
                ToolbarItem(placement: .primaryAction) {
                    Button("Застосувати") { apply() }.disabled(!dirty || isError).fontWeight(.semibold)
                }
                ToolbarItem(placement: .secondaryAction) {
                    Button("Скасувати зміни") { load() }.disabled(!dirty)
                }
                ToolbarItem(placement: .secondaryAction) {
                    Button { showPreview = true } label: { Label("Превʼю", systemImage: "eye") }
                }
            }
            .confirmationDialog("Застосувати зміни в XML?", isPresented: $askLeave, titleVisibility: .visible) {
                Button("Застосувати") { if apply() { dismiss() } }
                Button("Відкинути", role: .destructive) { dismiss() }
                Button("Скасувати", role: .cancel) {}
            }
            .sheet(isPresented: $showPreview) {
                VStack {
                    if let preview { Image(uiImage: preview).resizable().scaledToFit().clipShape(Capsule()).padding(30) }
                }
                .presentationDetents([.medium, .large])
            }
            .onAppear(perform: load)
            .onChange(of: text) { _ in
                check?.cancel()
                check = Task { @MainActor in
                    try? await Task.sleep(nanoseconds: 400_000_000)
                    if !Task.isCancelled { validate() }
                }
            }
        }
    }

    private func load() { load(render: true) }

    private func load(render: Bool) {
        let t = String(decoding: XML.print(project.root), as: UTF8.self)
        base = t; text = t
        validate(render: render)
    }

    @discardableResult private func validate(render: Bool = true) -> XNode? {
        do {
            guard let root = try XML.parse(Array(text.utf8)) else {
                errorLine = 0; isError = true; status = loc("Порожній документ"); return nil
            }
            guard root.tag == "Watchface" else {
                errorLine = 1; isError = true
                status = String(format: loc("Кореневий тег має бути <Watchface>, а не <%@>"), root.tag)
                return nil
            }
            errorLine = 0; isError = false
            status = loc(dirty ? "XML правильний. Натисніть «Застосувати», щоб зберегти." : "XML правильний. Змін немає.")
            if render { schedulePreview(root) }
            return root
        } catch {
            var msg = (error as? XML.ParseError)?.message ?? "\(error)"
            isError = true
            if let r = msg.range(of: #"[Ll]ine (number=)?(\d+)"#, options: .regularExpression),
               let n = Int(msg[r].filter(\.isNumber)) {
                errorLine = n
                msg = String(msg[..<r.lowerBound]).trimmingCharacters(in: .whitespaces)
                status = String(format: loc("Рядок %d: %@"), n, msg)
            } else { errorLine = 0; status = msg }
            return nil
        }
    }

    /// Превʼю малюється у фоні (не гальмує набір тексту); id як у проєкту — ті самі показані віджети, що на полотні
    private func schedulePreview(_ root: XNode) {
        previewTask?.cancel()
        let id = project.id, files = project.files, meta = project.meta, th = theme, v = variant
        let proj = project
        previewTask = Task.detached(priority: .userInitiated) {
            if Task.isCancelled { return }
            let p = FaceProject(id: id, folder: FileManager.default.temporaryDirectory, root: root, files: files, meta: meta)
            p.shareImages(from: proj)   // розпаковані картинки ті самі, що на полотні (файли не змінюються правкою XML)
            let rd = FaceRenderer(p); rd.colorVariant = v
            // розмір — рівно під капсулу у фізичних пікселях, як усі превʼю BandFace (а не фіксований масштаб)
            let img = rd.render(theme: min(th, max(0, p.themes.count - 1)), scale: FacePreviews.scale).0
            if Task.isCancelled { return }
            await MainActor.run { self.preview = img }
        }
    }

    @discardableResult private func apply() -> Bool {
        guard let root = validate(render: false) else { return false }
        project.edit { $0.setRoot(root) }
        load(render: false)
        schedulePreview(root)
        return true
    }
}

/// Текст із підсвіткою XML, номерами рядків і червоним рядком помилки
struct CodeTextView: UIViewRepresentable {
    @Binding var text: String
    var errorLine: Int

    func makeUIView(context: Context) -> GutterTextView {
        let v = GutterTextView()
        // код читається зліва направо в усіх мовах
        v.semanticContentAttribute = .forceLeftToRight
        v.textAlignment = .left
        v.font = .monospacedSystemFont(ofSize: 13, weight: .regular)
        v.autocorrectionType = .no
        v.autocapitalizationType = .none
        v.smartQuotesType = .no
        v.smartDashesType = .no
        v.spellCheckingType = .no
        v.keyboardType = .asciiCapable
        v.smartInsertDeleteType = .no
        if #available(iOS 17, *) { v.inlinePredictionType = .no }
        v.keyboardDismissMode = .interactive
        v.delegate = context.coordinator
        v.text = text
        v.highlight(errorLine: errorLine)
        return v
    }

    func updateUIView(_ v: GutterTextView, context: Context) {
        if v.text != text { v.text = text }
        v.highlight(errorLine: errorLine)
    }

    func makeCoordinator() -> Coordinator { Coordinator(self) }

    final class Coordinator: NSObject, UITextViewDelegate {
        var parent: CodeTextView
        init(_ p: CodeTextView) { parent = p }
        /// Змінений діапазон (для підсвітки лише зміненого рядка)
        private var edit: NSRange?
        func textViewDidChange(_ tv: UITextView) {
            parent.text = tv.text
            (tv as? GutterTextView)?.repaintEdited(edit ?? tv.selectedRange)
            edit = nil
        }

        /// Enter — новий рядок з тим самим відступом, що й поточний (як у редакторі коду)
        func textView(_ tv: UITextView, shouldChangeTextIn range: NSRange, replacementText t: String) -> Bool {
            edit = NSRange(location: range.location, length: (t as NSString).length)
            guard t == "\n" else { return true }
            let ns = tv.text as NSString
            let line = ns.lineRange(for: NSRange(location: range.location, length: 0))
            let head = ns.substring(with: NSRange(location: line.location, length: max(0, range.location - line.location)))
            let indent = String(head.prefix { $0 == " " || $0 == "\t" })
            guard !indent.isEmpty else { return true }
            edit = NSRange(location: range.location, length: 1 + (indent as NSString).length)
            if let r = tv.textRange(from: range) { tv.replace(r, withText: "\n" + indent) } else { return true }
            return false
        }
    }
}

final class GutterTextView: UITextView {
    private let gutter = Gutter()
    static let gutterWidth: CGFloat = 38

    override init(frame: CGRect, textContainer: NSTextContainer?) {
        super.init(frame: frame, textContainer: textContainer)
        textContainerInset = UIEdgeInsets(top: 8, left: Self.gutterWidth + 4, bottom: 8, right: 8)
        gutter.textView = self
        gutter.backgroundColor = .secondarySystemBackground
        gutter.contentMode = .redraw
        addSubview(gutter)
        // довгі рядки переносяться — текст гортається лише вгору-вниз, убік не «їздить»
        textContainer?.widthTracksTextView = true
        textContainer?.lineBreakMode = .byCharWrapping
        alwaysBounceHorizontal = false
        showsHorizontalScrollIndicator = false
        isDirectionalLockEnabled = true
    }
    required init?(coder: NSCoder) { fatalError() }

    override func layoutSubviews() {
        super.layoutSubviews()
        let f = CGRect(x: contentOffset.x, y: 0, width: Self.gutterWidth, height: max(contentSize.height, bounds.height))
        if gutter.frame != f {
            let resized = gutter.frame.size != f.size
            gutter.frame = f
            if resized { gutter.setNeedsDisplay() }
        }
        bringSubviewToFront(gutter)
    }

    private var lastHighlighted = ""
    private var lastError = -1
    private var lastLines = -1

    private static let rules: [(NSRegularExpression, UIColor)] = {
        let defs: [(String, UIColor)] = [
            (#"</?[\w:.\-]+|/?>"#, .systemBlue),
            (#"[\w:.\-]+(?=\s*=)"#, .systemOrange),
            (#""[^"]*""#, .systemGreen),
            (#"<\?.*?\?>"#, .systemPurple),
            (#"<!--.*?-->"#, .secondaryLabel),
        ]
        return defs.compactMap { d in (try? NSRegularExpression(pattern: d.0, options: [.dotMatchesLineSeparators])).map { ($0, d.1) } }
    }()

    /// Підсвітка діапазону: спершу скидання, потім правила
    private func paint(_ range: NSRange) {
        let s = textStorage
        let sel = selectedRange
        s.beginEditing()
        s.setAttributes([.font: UIFont.monospacedSystemFont(ofSize: 13, weight: .regular), .foregroundColor: UIColor.label], range: range)
        for (re, color) in Self.rules {
            for m in re.matches(in: s.string, range: range) { s.addAttribute(.foregroundColor, value: color, range: m.range) }
        }
        s.endEditing()
        selectedRange = sel
    }

    private func lineCount() -> Int {
        var n = 1
        for c in text.utf16 where c == 10 { n += 1 }
        return n
    }

    func highlight(errorLine: Int) {
        // уся підсвітка — лише коли текст замінено цілком (відкриття, «Скасувати зміни», «Застосувати»); набір тексту — repaintEdited
        if text != lastHighlighted {
            paint(NSRange(location: 0, length: textStorage.length))
            lastHighlighted = text; lastError = -1; lastLines = lineCount()
            gutter.setNeedsDisplay()
        }
        guard errorLine != lastError else { return }
        lastError = errorLine
        let s = textStorage
        let full = NSRange(location: 0, length: s.length)
        s.beginEditing()
        s.removeAttribute(.backgroundColor, range: full)
        if errorLine > 0 {
            var line = 1, start = 0
            let ns = s.string as NSString
            while line < errorLine && start < ns.length {
                let r = ns.range(of: "\n", range: NSRange(location: start, length: ns.length - start))
                if r.location == NSNotFound { break }
                start = r.location + 1; line += 1
            }
            if line == errorLine {
                let lr = ns.lineRange(for: NSRange(location: min(start, max(0, ns.length - 1)), length: 0))
                s.addAttribute(.backgroundColor, value: UIColor.systemRed.withAlphaComponent(0.25), range: lr)
            }
        }
        s.endEditing()
    }

    /// Набір тексту: підсвічуємо лише змінені рядки, а не весь файл
    func repaintEdited(_ r: NSRange) {
        let len = textStorage.length
        let loc = min(max(0, r.location), len)
        let line = (text as NSString).lineRange(for: NSRange(location: loc, length: min(r.length, len - loc)))
        paint(line)
        lastHighlighted = text
        lastError = -1   // скидання атрибутів прибрало червоний рядок у зміненому місці: помилку перемалюємо
        let n = lineCount()
        if n != lastLines { lastLines = n; gutter.setNeedsDisplay() }
    }

    final class Gutter: UIView {
        weak var textView: GutterTextView?
        override func draw(_ rect: CGRect) {
            guard let tv = textView else { return }
            let lm = tv.layoutManager
            let ns = tv.text as NSString
            let attrs: [NSAttributedString.Key: Any] = [.font: UIFont.monospacedDigitSystemFont(ofSize: 11, weight: .regular), .foregroundColor: UIColor.secondaryLabel]
            let top = tv.textContainerInset.top
            func number(_ n: Int, _ y: CGFloat) {
                let s = "\(n)" as NSString
                let w = s.size(withAttributes: attrs).width
                s.draw(at: CGPoint(x: GutterTextView.gutterWidth - 6 - w, y: y + 1), withAttributes: attrs)
            }
            guard ns.length > 0 else { number(1, top); return }
            // перший видимий абзац за областю перемальовування; номер рядка — кількість переведень рядка перед ним
            let box = CGRect(x: 0, y: max(0, rect.minY - top), width: max(1, tv.textContainer.size.width), height: rect.height)
            let gr = lm.glyphRange(forBoundingRect: box, in: tv.textContainer)
            let first = lm.characterRange(forGlyphRange: gr, actualGlyphRange: nil).location
            var idx = ns.paragraphRange(for: NSRange(location: min(first, ns.length - 1), length: 0)).location
            var line = 1
            var i = 0
            for c in tv.text.utf16 { if i >= idx { break }; if c == 10 { line += 1 }; i += 1 }
            while idx < ns.length {
                let pr = ns.paragraphRange(for: NSRange(location: idx, length: 0))
                let g = lm.glyphIndexForCharacter(at: pr.location)
                let frag = lm.lineFragmentRect(forGlyphAt: g, effectiveRange: nil)
                let y = frag.minY + top
                if y > rect.maxY { break }
                if y + frag.height >= rect.minY { number(line, y) }
                line += 1
                idx = NSMaxRange(pr)
            }
        }
    }
}

private extension UITextView {
    /// NSRange → UITextRange
    func textRange(from r: NSRange) -> UITextRange? {
        guard let s = position(from: beginningOfDocument, offset: r.location),
              let e = position(from: s, offset: r.length) else { return nil }
        return textRange(from: s, to: e)
    }
}
