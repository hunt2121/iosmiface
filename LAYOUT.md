# LAYOUT.md — зафіксований розклад

Тут записано **усі поточні відступи, розміри, вирівнювання й позиції** застосунку (код екранів). Це затверджений стан.

## Правила

1. Кожен екран має статус: 🔒 (зафіксовано) або 🔓 (автор дозволив змінювати).
2. **Зміни в 🔒-екрані без дозволу автора заборонені.** Дозвіл — лише коли автор сам поставив 🔓 біля екрана в цьому файлі.
3. Перед кожним комітом запускається перевірка (`tools/layout_lock.py --check`): якщо в 🔒-екрані щось змінилось — коміт блокується, а зміна відкочується.
4. Після схваленої зміни: оновити знімок (`--update <файл>`) і повернути 🔒.
5. Нова стаття списку (новий екран чи файл) додається сюди лише зі згоди автора.

## Файл: FaceEditor/Editor/Views/CanvasView.swift — FaceEditor/Editor/Views/CanvasView.swift
Статус: 🔒

```
[var body] ZStack(alignment: .topLeading) {
[var body] Image(uiImage: r.0).resizable().frame(width: size.width, height: size.height)
[var body] Image(uiImage: cache.below).resizable().frame(width: size.width, height: size.height)
[var body] Image(uiImage: cache.layer).resizable().frame(width: size.width, height: size.height)
[var body] .offset(x: shift.width * scale, y: shift.height * scale)
[var body] Image(uiImage: cache.above).resizable().frame(width: size.width, height: size.height)
[var body] corner: CGFloat(project.meta.device.corner) * scale, softRadius: WidgetSlots.cornerRadius * scale)
[var body] .font(.system(size: 10, weight: .bold)).monospacedDigit()
[var body] .foregroundStyle(.white).padding(.horizontal, 5).padding(.vertical, 2)
[var body] .background(RoundedRectangle(cornerRadius: 4).fill(Color.blue))
[var body] .position(x: rect.midX, y: max(8, rect.minY - 12))
[var body] .frame(width: size.width, height: size.height)
[var body] .position(x: geo.size.width / 2 + pn.width, y: geo.size.height / 2 + pn.height)
[var body] .frame(width: geo.size.width, height: geo.size.height)
[func openInner] RoundedRectangle(cornerRadius: 3).stroke(Color.blue, style: StrokeStyle(lineWidth: 1.5, dash: [4, 3]))
[func openInner] .frame(width: r.width * scale + 6, height: r.height * scale + 6)
[func openInner] .position(x: r.midX * scale, y: r.midY * scale)
[func endSize] ZStack(alignment: .topLeading) {
[func endSize] Rectangle().fill(Color.blue.opacity(0.07)).frame(width: r.width, height: r.height).offset(x: r.minX, y: r.minY)
[func endSize] RoundedRectangle(cornerRadius: 6).fill(Color.white).overlay(RoundedRectangle(cornerRadius: 6).stroke(Color.blue, lineWidth: 2))
[func endSize] .frame(width: edge ? (horizontal ? 22 : 11) : 12, height: edge ? (horizontal ? 11 : 22) : 12)
[func endSize] .position(x: pt.x * scale, y: pt.y * scale)
[func endHandle] ZStack(alignment: .topLeading) {
[func dot] .frame(width: size, height: size).position(p)
[func guideLine] return ZStack(alignment: .topLeading) {
[func guideLine] .frame(width: vertical ? 3 : length, height: vertical ? length : 3)
[func guideLine] .offset(x: vertical ? p - 1 : 0, y: vertical ? 0 : p - 1)
[func guideLine] .frame(width: vertical ? 1 : length, height: vertical ? length : 1)
[func guideLine] .offset(x: vertical ? p : 0, y: vertical ? 0 : p)
[func tag] Text(verbatim: text).font(.system(size: 11, weight: .bold)).monospacedDigit().foregroundStyle(.white)
[func tag] .padding(.horizontal, 5).padding(.vertical, 2)
[func tag] .background(RoundedRectangle(cornerRadius: 4).fill(snapped ? Color.pink : Color.blue))
[func tag] .position(x: p.x + 30, y: p.y - 18)
[struct SelectionFrame] guard let screen else { return Path(roundedRect: r, cornerRadius: 4) }
[var body] ZStack(alignment: .topLeading) {
[var body] .frame(width: 9, height: 9)
[var body] .offset(x: (i % 2 == 0 ? rect.minX : rect.maxX) - 4.5, y: (i < 2 ? rect.minY : rect.maxY) - 4.5)
[var body] .frame(width: 8, height: 8)
[var body] .position(point)
```

## Файл: FaceEditor/Editor/Views/ColorVariantsPanel.swift — BandFace: кольори циферблата
Статус: 🔒

```
[var body] VStack(alignment: .leading, spacing: 10) {
[var body] Text("Кольори циферблата").font(.headline)
[var body] .font(.footnote).foregroundStyle(.secondary)
[var body] .font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 44)
[var body] .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
[var body] .buttonStyle(.plain)
[var body] HStack(spacing: 8) {
[var body] Image(systemName: "chevron.up.chevron.down").font(.system(size: 12, weight: .semibold))
[var body] .font(.subheadline.weight(.medium)).foregroundStyle(.primary)
[var body] .padding(.horizontal, 16).frame(height: 40)
[var body] Spacer(minLength: 0)
[var body] HStack(spacing: 8) {
[var body] Image(systemName: on ? "eye.fill" : "eye").font(.system(size: 14))
[var body] .foregroundStyle(on ? Color.accentColor : Color.secondary).frame(width: 26)
[var body] .buttonStyle(.plain)
[var body] HStack(spacing: 10) {
[var body] Text("Основний колір").font(.subheadline).lineLimit(2)
[var body] Spacer(minLength: 6)
[var body] RoundedRectangle(cornerRadius: 8).fill(Color(AssetFactory.color(c)))
[var body] .frame(width: 32, height: 32)
[var body] .overlay(RoundedRectangle(cornerRadius: 8).stroke(Color.primary.opacity(0.25), lineWidth: 1))
[var body] Text(verbatim: c).font(.system(.subheadline, design: .monospaced)).foregroundStyle(.secondary)
[var body] .frame(width: 96, alignment: .leading).neverMirrored().padding(.horizontal, 8).frame(height: 34)
[var body] } label: { Image(systemName: "trash").font(.system(size: 14)) }
[var body] .buttonStyle(.plain).foregroundStyle(.red)
[var body] Color.clear.frame(width: 14)
[var body] Label("Додати колір", systemImage: "plus").font(.subheadline.weight(.semibold))
[var body] .buttonStyle(.plain)
[var body] .font(.footnote).foregroundStyle(.secondary)
[var body] .font(.footnote).foregroundStyle(.secondary)
[var body] .font(.footnote).foregroundStyle(.secondary)
[var body] Text("Вимкнути кольорові варіанти").font(.subheadline)
[var body] .buttonStyle(.plain)
```

## Файл: FaceEditor/Editor/Views/DemoSection.swift — FaceEditor/Editor/Views/DemoSection.swift
Статус: 🔒

```
[var body] VStack(alignment: .leading, spacing: 8) {
[var body] return VStack(alignment: .leading, spacing: 8) {
[var body] HStack(alignment: .bottom) {
[var body] .frame(width: 130)
[var body] Spacer()
[var body] .font(.subheadline.weight(.semibold))
[func set] return VStack(alignment: .leading, spacing: 8) {
[func set] Text(loc("Час для перегляду")).font(.subheadline)
[func set] HStack(spacing: 8) {
[func setTime] return VStack(alignment: .leading, spacing: 8) {
[func setTime] Text(loc("Дата для перегляду")).font(.subheadline)
[func setTime] HStack(spacing: 8) {
[func hint] Text(loc(s)).font(.footnote).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
```

## Файл: FaceEditor/Editor/Views/EditorExtras.swift — FaceEditor/Editor/Views/EditorExtras.swift
Статус: 🔒

```
[var body] HStack(spacing: 10) {
[var body] Text(loc(title)).font(.subheadline).lineLimit(2)
[var body] Spacer(minLength: 6)
[var body] RoundedRectangle(cornerRadius: 8).fill(Color(AssetFactory.color(hex)))
[var body] .frame(width: 32, height: 32)
[var body] .overlay(RoundedRectangle(cornerRadius: 8).stroke(Color.primary.opacity(0.25), lineWidth: 1))
[var body] .buttonStyle(.plain)
[var body] Text(verbatim: hex).font(.system(.subheadline, design: .monospaced)).foregroundStyle(.primary)
[var body] .frame(width: 96, alignment: .leading).neverMirrored().padding(.horizontal, 8).frame(height: 34)
[var body] .background(RoundedRectangle(cornerRadius: 9).fill(Color.editorTile))
[var body] .buttonStyle(.plain)
[var body] LazyVGrid(columns: Array(repeating: GridItem(.fixed(36), spacing: 10), count: 5), spacing: 10) {
[var body] Circle().fill(Color(AssetFactory.color(h))).frame(width: 36, height: 36)
[var body] .buttonStyle(.plain)
[var body] .labelsHidden().frame(width: 36, height: 36)
[var body] .padding(14)
[extension View] sheet(isPresented: isPresented) { content().presentationDetents([.height(220)]) }
[var body] VStack(alignment: .leading, spacing: 12) {
[var body] Spacer()
[var body] Text(verbatim: gen.font.isEmpty ? loc("Вбудований") : family).foregroundStyle(.secondary).lineLimit(1)
[var body] Image(systemName: "chevron.forward").font(.caption.weight(.semibold)).foregroundStyle(.tertiary)
[var body] .buttonStyle(.plain)
[var body] .font(.footnote).foregroundStyle(.secondary)
[var body] VStack(alignment: .leading, spacing: 3) {
[var body] Text(verbatim: "0123 Aa Яя").font(Font(FontLibrary.font(f.name, size: 22) ?? .systemFont(ofSize: 22)))
[var body] Text(verbatim: f.family + (f.style.isEmpty ? "" : " · " + f.style)).font(.subheadline)
[var body] Text(verbatim: FontLibrary.coverage(f.name)).font(.caption).foregroundStyle(.secondary)
[var body] Spacer()
[var body] .buttonStyle(.plain)
[var body] .navigationBarTitleDisplayMode(.inline)
```

## Файл: FaceEditor/Editor/Views/EditorView.swift — BandFace: екран редагування циферблата
Статус: 🔒

```
[var body] VStack(spacing: 0) {
[var body] .frame(maxWidth: .infinity)
[var body] .frame(height: 340)
[var body] .background(RoundedRectangle(cornerRadius: 24, style: .continuous).fill(Color(.secondarySystemGroupedBackground)))
[var body] .overlay(alignment: .topTrailing) { canvasButtons }
[var body] .overlay(alignment: .topLeading) {
[var body] shotMenu.padding(12)
[var body] .overlay(alignment: .bottomLeading) { zoomChips }
[var body] .padding(.horizontal, 16)
[var body] .padding(.top, 12)
[var body] .background(Color(.systemGroupedBackground).ignoresSafeArea())
[var body] .presentationDetents([.large])
[var body] .presentationDetents([.medium, .large])
[var body] .presentationDetents([.medium])
[var body] .presentationDetents([.large])
[var body] .presentationDetents([.large])
[var body] titleButton.padding(.horizontal, 110)
[var body] Image(systemName: "xmark").font(.system(size: 16, weight: .bold))
[var body] .frame(width: 40, height: 40)
[var body] .buttonStyle(.plain)
[var body] Spacer()
[var body] Text("Готово").font(.subheadline.weight(.semibold)).foregroundStyle(.white)
[var body] .padding(.horizontal, 16).frame(height: 40)
[var body] .padding(10)
[var body] .padding(-10)
[var body] .padding(.horizontal, 16)
[var body] .padding(.top, 8)
[var body] HStack(spacing: 4) {
[var body] Text(project.displayName).font(.headline).foregroundStyle(.primary).lineLimit(1)
[var body] Image(systemName: "chevron.down.circle.fill").font(.system(size: 15)).foregroundStyle(.secondary)
[var body] .buttonStyle(.plain)
[var body] VStack(spacing: 8) {
[var body] Image(systemName: locked ? "lock.fill" : "lock.open").font(.system(size: 16, weight: .semibold))
[var body] .frame(width: 36, height: 36)
[var body] .padding(12)
[var body] .padding(-StyleButtonLabel.pad)
[func rounded] UIBezierPath(roundedRect: CGRect(origin: .zero, size: size), cornerRadius: r).addClip()
[func rounded] VStack(alignment: .leading, spacing: 6) {
[func rounded] Text(verbatim: "\(z)%").font(.caption.weight(.semibold)).monospacedDigit()
[func rounded] .frame(width: 52, height: 28)
[func rounded] .buttonStyle(.plain)
[func rounded] .padding(12)
[func dropMissingSelection] Image(systemName: "camera").font(.system(size: 16, weight: .semibold))
[func dropMissingSelection] .frame(width: 36, height: 36)
[func roundButton] Image(systemName: icon).font(.system(size: 16, weight: .semibold))
[func roundButton] .frame(width: 36, height: 36)
[func roundButton] VStack(spacing: 0) {
[func roundButton] Capsule().fill(Color(.systemGray4)).frame(width: 36, height: 5).padding(.top, 10).padding(.bottom, 10)
[func roundButton] HStack(spacing: 10) {
[func roundButton] .padding(.horizontal, 16)
[func roundButton] .padding(.bottom, 8)
[func roundButton] .padding(.top, 6)
[func roundButton] .frame(maxWidth: .infinity)
[func roundButton] .ignoresSafeArea(edges: .bottom)
[func roundButton] .padding(.top, 14)
[func bottomButton] HStack(spacing: 6) {
[func bottomButton] if let icon { Image(systemName: icon).font(.system(size: 14, weight: .bold)) }
[func bottomButton] Text(loc(title)).font(.subheadline.weight(.semibold)).lineLimit(1).fixedSize()
[func bottomButton] .frame(maxWidth: .infinity).frame(height: 44)
[func bottomButton] .buttonStyle(.plain)
[func bottomButton] VStack(alignment: .leading, spacing: 12) {
[func bottomButton] Text("Циферблат").font(.title3.weight(.bold))
[func bottomButton] .font(.subheadline).foregroundStyle(.secondary)
[func bottomButton] .font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 44)
[func bottomButton] .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
[func bottomButton] .buttonStyle(.plain)
[func bottomButton] .font(.footnote).foregroundStyle(.secondary)
[func bottomButton] .padding(.top, 6)
[func bottomButton] .padding(.horizontal, 16)
[func bottomButton] .frame(maxWidth: .infinity, alignment: .leading)
```

## Файл: FaceEditor/Editor/Views/FaceFrame.swift — FaceEditor/Editor/Views/FaceFrame.swift
Статус: 🔒

```
[func faceCapsule] .padding(FaceFrame.border)
```

## Файл: FaceEditor/Editor/Views/FacePropertiesSheet.swift — FaceEditor/Editor/Views/FacePropertiesSheet.swift
Статус: 🔒

```
[var body] .font(.body.monospacedDigit())
[var body] Text("ID — від 7 до 15 цифр, перша не 0.").font(.footnote).foregroundStyle(.red)
[var body] Spacer()
[var body] Spacer()
[var body] .navigationBarTitleDisplayMode(.inline)
[func row] Spacer()
```

## Файл: FaceEditor/Editor/Views/FilesPicker.swift — FaceEditor/Editor/Views/FilesPicker.swift
Статус: 🔒

```

```

## Файл: FaceEditor/Editor/Views/FontArtParts.swift — FaceEditor/Editor/Views/FontArtParts.swift
Статус: 🔒

```
[struct FontArtPreview] let space = CGFloat(g.tracking.rounded())
[var body] VStack(spacing: 6) {
[var body] .frame(width: CGFloat(img.w) * k, height: CGFloat(img.h) * k)
[var body] } else { Color.clear.frame(height: 30) }
[var body] .frame(width: w).padding(.vertical, 12)
[var body] .background(RoundedRectangle(cornerRadius: 26).fill(Color.black))
[var body] .overlay(RoundedRectangle(cornerRadius: 26).stroke(Color.white.opacity(0.18), lineWidth: 1))
[var body] .frame(maxWidth: .infinity)
[var body] .padding(.top, 4).padding(.bottom, 10)
[var body] VStack(spacing: 0) {
[var body] LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 8), count: 4), spacing: 8) {
[var body] VStack(spacing: 3) {
[var body] StyleSample(style: look(s.style)).frame(height: 30)
[var body] Text(verbatim: s.name).font(.caption2).foregroundStyle(.secondary)
[var body] .lineLimit(1).truncationMode(.tail)
[var body] .padding(.horizontal, 4)
[var body] .frame(maxWidth: .infinity).frame(height: 62)
[var body] .background(RoundedRectangle(cornerRadius: 10).fill(Color.black))
[var body] .overlay(RoundedRectangle(cornerRadius: 10).stroke(isCurrent(s.style) ? Color.accentColor : .clear, lineWidth: 2))
[var body] .buttonStyle(.plain)
[var body] .padding(.vertical, 4)
[var body] Divider().padding(.vertical, 8)
[var body] Text("Зберегти поточний стиль").frame(maxWidth: .infinity, alignment: .leading)
[var body] Image(decorative: cg, scale: 1).resizable().scaledToFit()
```

## Файл: FaceEditor/Editor/Views/FontArtSheet.swift — FaceEditor/Editor/Views/FontArtSheet.swift
Статус: 🔒

```
[func slider] VStack(spacing: 0) {
[func slider] slider(kind == .digits ? "Відстань між цифрами, px" : "Інтервал між літерами, px", g.tracking, -5...20, kind == .digits ? 1 : 0.5) { $0.tracking = $1 }
[func slider] .navigationBarTitleDisplayMode(.inline)
[func slider] if kind == .digits { g.tracking = Double(Int8(truncatingIfNeeded: Int(res.int("space")))) }
```

## Файл: FaceEditor/Editor/Views/ImagesPane.swift — FaceEditor/Editor/Views/ImagesPane.swift
Статус: 🔒

```
[var body] .font(.footnote).foregroundStyle(.secondary).lineLimit(1)
[var body] Spacer()
[var body] Button(showAll ? "Лише цього шару" : "Показати всі") { showAll.toggle() }.font(.footnote.weight(.semibold))
[var body] if list.isEmpty { Text("У проєкті ще немає картинок.").font(.footnote).foregroundStyle(.secondary) }
[var body] HStack(spacing: 12) {
[var body] Thumb(image: ProjectImages.uiImage(project, im.src)).frame(width: 44, height: 44)
[var body] VStack(alignment: .leading, spacing: 2) {
[var body] Text(verbatim: im.src).font(.subheadline).lineLimit(1)
[var body] Text(verbatim: info(im)).font(.caption).foregroundStyle(.secondary).lineLimit(1)
[var body] Spacer()
[var body] Image(systemName: "ellipsis.circle").font(.system(size: 20))
[struct CheckerBackground] var cornerRadius: CGFloat = 6
[var body] .clipShape(RoundedRectangle(cornerRadius: cornerRadius))
[var body] if let image { Image(uiImage: image).resizable().interpolation(.high).scaledToFit().padding(2).scaleEffect(imageScale) }
[var body] .clipShape(RoundedRectangle(cornerRadius: 6))
[var body] VStack(alignment: .leading, spacing: 8) {
[var body] Text(verbatim: loc("ЗОБРАЖЕННЯ") + (list.count > 1 ? " · \(list.count)" : "")).font(.caption.weight(.semibold)).foregroundStyle(.secondary)
[var body] LazyVGrid(columns: res.tag == "DataItemImageNumber" ? Array(repeating: GridItem(.flexible(), spacing: 8), count: 5) : [GridItem(.adaptive(minimum: 50, maximum: 60), spacing: 8)], alignment: .leading, spacing: 8) {
[var body] Thumb(image: ProjectImages.uiImage(project, im.src), imageScale: 0.5).frame(maxWidth: .infinity).aspectRatio(1, contentMode: .fit)
[var body] Thumb(image: ProjectImages.uiImage(project, im.src)).frame(width: 52, height: 52)
[var body] .font(.caption).foregroundStyle(.secondary)
[var body] Label("Намалювати шрифтом…", systemImage: "textformat").font(.subheadline.weight(.semibold))
[var body] .frame(maxWidth: .infinity).frame(height: 36)
[var body] .buttonStyle(.bordered)
[var body] VStack(alignment: .leading, spacing: 8) {
[var body] HStack(spacing: 8) {
[var body] Text("Набір").font(.subheadline).foregroundStyle(.primary)
[var body] Spacer()
[var body] Image(systemName: "chevron.up.chevron.down").font(.caption).foregroundStyle(.secondary)
[var body] .padding(.horizontal, 12).frame(height: 44)
[var body] .background(RoundedRectangle(cornerRadius: 10).fill(Color.editorTile))
[var body] .font(.caption).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
[var body] Text("Елемент показано на обох екранах — картинки спільні.").font(.caption).foregroundStyle(.secondary)
[var body] Text("Елемент показано на обох екранах — картинки спільні.").font(.caption).foregroundStyle(.secondary)
[var body] HStack(spacing: 8) {
[var body] Text("Окремі картинки").font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 36)
[var body] .buttonStyle(.bordered)
[var body] Text("Замінити всі…").font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 36)
[var body] .buttonStyle(.bordered)
[func setPreview] HStack(spacing: 2) {
[func setPreview] Image(uiImage: u).resizable().interpolation(.high).scaledToFit().frame(height: 22)
[func setPreview] .padding(.horizontal, 3).padding(.vertical, 2)
[func setPreview] .frame(width: 90, alignment: .leading)
[func setPreview] .background(CheckerBackground(cornerRadius: 5))
[func art] let path = UIBezierPath(roundedRect: CGRect(x: 0, y: 0, width: w, height: h), cornerRadius: 14).cgPath
[var body] VStack(alignment: .leading, spacing: 10) {
[var body] Text("Як це виглядає").font(.caption.weight(.semibold)).foregroundStyle(.secondary)
[var body] HStack(alignment: .top, spacing: 14) {
[var body] Image(uiImage: img).resizable().scaledToFit().frame(height: 220).clipShape(Capsule())
[var body] VStack(alignment: .leading, spacing: 6) {
[var body] Text(verbatim: title).font(.headline)
[var body] Text(verbatim: GalleryPreview.about(kind, clock: clock)).font(.footnote).foregroundStyle(.secondary)
[var body] .padding(16)
[var body] .frame(width: 320)
[var body] VStack(alignment: .leading, spacing: 8) {
[var body] Color.clear.frame(maxWidth: .infinity).frame(height: 0)
[var body] HStack(spacing: 8) {
[var body] VStack(alignment: .leading, spacing: 1) {
[var body] .font(.system(size: 11)).foregroundStyle(.secondary)
[var body] .frame(maxWidth: .infinity, alignment: .leading)
[func unitImage] ZStack(alignment: .bottom) {
[func unitImage] .overlay(RoundedRectangle(cornerRadius: 6).strokeBorder(style: StrokeStyle(lineWidth: 1.2, dash: [4])).foregroundStyle(Color.secondary))
[func unitImage] Text(mark).font(.title3.weight(.semibold)).foregroundStyle(Color.accentColor).frame(maxHeight: .infinity).padding(.bottom, 12)
[func unitImage] Text(verbatim: loc(title)).font(.system(size: 9)).foregroundStyle(Color(white: 0.75)).lineLimit(1).minimumScaleFactor(0.6)
[func unitImage] .padding(.bottom, 3).padding(.horizontal, 2)
[func unitImage] .frame(width: width, height: height)
```

## Файл: FaceEditor/Editor/Views/InlineLargeTitle.swift — FaceEditor/Editor/Views/InlineLargeTitle.swift
Статус: 🔒

```
[func body] if #available(iOS 17, *) { content.toolbarTitleDisplayMode(.inlineLarge) } else { content }
[func inlineLargeTitle] func inlineLargeTitle() -> some View { modifier(InlineLargeTitle()) }
```

## Файл: FaceEditor/Editor/Views/InputBar.swift — FaceEditor/Editor/Views/InputBar.swift
Статус: 🔒

```
[var body] ZStack(alignment: .bottom) {
[var body] Color.black.opacity(0.001).ignoresSafeArea().onTapGesture { finish() }
[var body] HStack(spacing: 10) {
[var body] .font(.body)
[var body] .padding(.horizontal, 16).frame(height: 44)
[var body] Image(systemName: "checkmark").font(.system(size: 17, weight: .semibold)).foregroundStyle(.primary)
[var body] .frame(width: 44, height: 44)
[var body] .buttonStyle(.plain)
[var body] .padding(.horizontal, 16).padding(.vertical, 8)
[func body] .ignoresSafeArea(.keyboard, edges: .bottom)
[func body] .overlay(alignment: .bottom) { InputBarView(model: model) }
[var body] .lineLimit(2)
[var body] Spacer()
[var body] .buttonStyle(.plain)
```

## Файл: FaceEditor/Editor/Views/InspectorView.swift — FaceEditor/Editor/Views/InspectorView.swift
Статус: 🔒

```
[func condVariantBody] VStack(alignment: .leading, spacing: 14) {
[func condVariantBody] Label(loc("Змінюється сам"), systemImage: "chevron.backward").font(.subheadline.weight(.semibold))
[func condVariantBody] Text(verbatim: w.string("widgetName") ?? loc("Віджет")).font(.title3.weight(.bold))
[func condVariantBody] Spacer()
[func condVariantBody] .padding(.horizontal, 16)
[func condVariantBody] .padding(.bottom, 12)
[func condVariantBody] VStack(alignment: .leading, spacing: 14) {
[func condVariantBody] VStack(alignment: .leading, spacing: 2) {
[func condVariantBody] Text(ConditionalElement.isCond(res) ? loc("Змінюється сам") : kind.title).font(.title3.weight(.bold))
[func condVariantBody] if let s = res?.string("source") { Text(SampleData.title(s)).font(.footnote).foregroundStyle(.secondary) }
[func condVariantBody] Spacer()
[func condVariantBody] .padding(.horizontal, 16)
[func condVariantBody] .padding(.bottom, 12)
[func circle] Image(systemName: icon).font(.system(size: 15, weight: .semibold)).foregroundStyle(tint)
[func circle] .frame(width: 36, height: 36).background(Circle().fill(Color.editorTile))
[func regen] .font(.footnote).foregroundStyle(.secondary)
[func regen] .font(.footnote).foregroundStyle(.secondary)
[func weatherLook] VStack(alignment: .leading, spacing: 6) {
[func weatherLook] Text(loc("Показується, лише якщо одиниця цього джерела збігається з налаштуванням браслета. Поставте на одне місце два числа, °C і °F: покажеться те, що відповідає налаштуванню.")).font(.footnote).foregroundStyle(.secondary)
[func weatherLook] Text("Натискання відкриває").font(.subheadline)
[func weatherLook] Spacer()
[func weatherLook] .font(.subheadline.weight(.semibold))
[func weatherLook] .padding(.horizontal, 14).frame(height: 44)
[func weatherLook] .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
[func setTap] .font(.caption).foregroundStyle(.secondary)
[func setTap] Text("Цифри — це картинки 0–9. Замінюйте їх по одній у блоці «Зображення» нижче.").font(.caption).foregroundStyle(.secondary)
[func setTap] Toggle("Мінус для від'ємних", isOn: Binding(get: { g.minus || g.dot }, set: { v in regen { $0.minus = v; if !v { $0.dot = false } } })).font(.subheadline)
[func setTap] Toggle("Десяткова крапка", isOn: Binding(get: { g.dot }, set: { v in regen { $0.dot = v; if v { $0.minus = true } } })).font(.subheadline)
[func setTap] Text("Мінус і крапка додаються до цифр того самого набору: той самий шрифт, колір і висота.").font(.caption).foregroundStyle(.secondary)
[func setTap] })).font(.subheadline)
[func setTap] .font(.caption).foregroundStyle(.secondary)
[func setTap] .font(.subheadline)
[func setTap] })).font(.subheadline)
[func setTap] if inWidget == nil { Toggle("Показати іконку ліворуч", isOn: Binding(get: { ex.showLeft }, set: { v in project.edit { LeftIcon.setShow($0, r, v) } })).font(.subheadline)
[func setTap] })).font(.subheadline)
[func styleTitle] HStack(spacing: 8) {
[func styleTitle] Text("Вісь — точка картинки стрілки, навколо якої вона обертається.").font(.caption).foregroundStyle(.secondary)
[func norm] Text("Розріз лишається на місці (спочатку — угорі).").font(.caption).foregroundStyle(.secondary)
[func norm] HStack(spacing: 8) {
[func norm] Button("−15°") { regen(from: g) { $0.start = Self.norm($0.start - 15) } }.buttonStyle(.bordered)
[func norm] Button("+15°") { regen(from: g) { $0.start = Self.norm($0.start + 15) } }.buttonStyle(.bordered)
[func norm] .font(.caption).foregroundStyle(.secondary)
[func norm] .font(.subheadline)
[func norm] Text("Кінці лінії").font(.subheadline)
[func norm] HStack(spacing: 6) {
[func norm] .font(.caption).foregroundStyle(.secondary)
[func place] Text("Колір цього елемента задається його картинками.").font(.footnote).foregroundStyle(.secondary)
[func place] VStack(alignment: .leading, spacing: 6) {
[func place] .font(.subheadline)
[func place] Text(why).font(.footnote).foregroundStyle(.secondary)
[func place] .font(.footnote).foregroundStyle(.secondary)
[func place] .font(.footnote).foregroundStyle(.secondary)
[func place] .padding(.bottom, 4)
[var body] VStack(alignment: .leading, spacing: 14) {
[var body] HStack(spacing: 8) {
[var body] HStack(alignment: .top, spacing: 12) {
[var body] LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 6), count: 3), spacing: 6) {
[var body] VStack(spacing: 0) {
[var body] .font(.subheadline).padding(.horizontal, 14).frame(height: 44)
[var body] Divider().padding(.horizontal, 14)
[var body] Toggle("Прив'язка до центру й країв", isOn: $snap).font(.subheadline).padding(.horizontal, 14).frame(height: 44)
[var body] Divider().padding(.horizontal, 14)
[var body] Text("Сітка").font(.subheadline)
[var body] Spacer()
[var body] .pickerStyle(.segmented).frame(width: 150)
[var body] .padding(.horizontal, 14).frame(height: 44)
[var body] .background(RoundedRectangle(cornerRadius: 14).fill(Color.editorTile))
[func align] Image(systemName: icon).font(.system(size: 16)).frame(maxWidth: .infinity).frame(height: 36)
[func align] .background(RoundedRectangle(cornerRadius: 10).fill(Color.editorTile))
[func align] .buttonStyle(.plain)
[func key] Image(systemName: icon).font(.system(size: 12, weight: .bold)).frame(width: 32, height: 26)
[func key] .background(RoundedRectangle(cornerRadius: 8).fill(Color.editorTile))
[func key] .buttonStyle(.plain).accessibilityLabel(Text(loc(label)))
[func key] VStack(spacing: 4) {
[func key] HStack(spacing: 4) {
[func key] Text(verbatim: "\(max(1, grid)) px").font(.system(size: 10, weight: .bold)).foregroundStyle(Color.accentColor).frame(width: 32)
[var body] VStack(alignment: .leading, spacing: 10) {
[var body] .font(.subheadline.weight(.semibold))
[var body] .padding(.horizontal, 16)
[var body] VStack(alignment: .leading, spacing: 10) {
[var body] HStack(spacing: 8) {
[var body] .font(.footnote).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
[func key] Image(systemName: icon).font(.system(size: 14, weight: .bold)).frame(maxWidth: .infinity).frame(height: 36)
[func key] .background(RoundedRectangle(cornerRadius: 10).fill(Color.editorTile))
[func key] .buttonStyle(.plain).accessibilityLabel(Text(loc(label)))
[var body] HStack(spacing: 6) {
[var body] VStack(alignment: .leading, spacing: 4) {
[var body] Text(loc(title)).font(.subheadline)
[var body] Spacer()
[var body] Text(verbatim: ltr("\(Int(local ?? value))")).font(.subheadline).monospacedDigit().foregroundStyle(.secondary)
[var body] HStack { Text(loc(title)).font(.subheadline); Spacer(); Text(verbatim: ltr("\(value)")).font(.subheadline).monospacedDigit().foregroundStyle(.secondary) }
[var body] VStack(alignment: .leading, spacing: 6) {
[var body] Text(loc("Число росте")).font(.subheadline)
[var body] HStack(spacing: 6) {
[var body] VStack(spacing: 5) {
[var body] HStack(spacing: 3) {
[var body] if k.0 != "left" { Image(systemName: "arrow.left").font(.system(size: 9, weight: .semibold)) }
[var body] Text(loc(k.1)).font(.caption2.weight(on ? .semibold : .medium)).lineLimit(1).minimumScaleFactor(0.7)
[var body] if k.0 != "right" { Image(systemName: "arrow.right").font(.system(size: 9, weight: .semibold)) }
[var body] .frame(maxWidth: .infinity).padding(.vertical, 7)
[var body] .background(RoundedRectangle(cornerRadius: 9).fill(on ? Color.accentColor : Color.editorTile))
[var body] .buttonStyle(.plain)
[var body] .font(.caption).foregroundStyle(.secondary)
[func schema] ZStack(alignment: .leading) {
[func schema] HStack(spacing: 2) {
[func schema] RoundedRectangle(cornerRadius: 2).strokeBorder(fg, style: StrokeStyle(lineWidth: 1, dash: [2, 2])).frame(width: 12, height: 18)
[func schema] RoundedRectangle(cornerRadius: 2).fill(fg).frame(width: 12, height: 18)
[func schema] RoundedRectangle(cornerRadius: 1).fill(Color.red).frame(width: 2, height: 22)
[func schema] .offset(x: CGFloat(key == "left" ? 0 : key == "center" ? 13 : 26) - 1)
[func schema] .frame(width: 26, height: 22)
[var body] VStack(alignment: .leading, spacing: 6) {
[var body] Text(loc(title)).font(.subheadline)
[var body] LazyVGrid(columns: Array(repeating: GridItem(.fixed(44), spacing: 6), count: 3), spacing: 6) {
[var body] Image(systemName: "arrow.up").font(.system(size: 15, weight: .semibold)).rotationEffect(.degrees(a))
[var body] .frame(width: 44, height: 44)
[var body] .background(RoundedRectangle(cornerRadius: 9).fill(on ? Color.accentColor : Color.editorTile))
[var body] .buttonStyle(.plain)
[var body] Color.clear.frame(width: 44, height: 44)
[var body] VStack(alignment: .leading, spacing: 6) {
[var body] HStack(spacing: 4) {
[var body] Text(loc(title)).font(.subheadline)
[var body] if let hint { Text(verbatim: "· " + loc(hint)).font(.footnote).foregroundStyle(.secondary) }
[var body] HStack(spacing: 6) {
[var body] Text(loc(item.1)).font(.caption.weight(item.0 == selected ? .semibold : .medium))
[var body] .lineLimit(1).minimumScaleFactor(0.7)
[var body] .frame(maxWidth: .infinity).frame(height: 30)
[var body] .background(RoundedRectangle(cornerRadius: 9).fill(item.0 == selected ? Color.accentColor : Color.editorTile))
[var body] .buttonStyle(.plain)
[var body] VStack(alignment: .leading, spacing: 0) {
[var body] Text(loc(title)).font(.caption).foregroundStyle(.secondary)
[var body] Text(verbatim: ltr("\(value)")).font(.system(size: 17, weight: .semibold)).monospacedDigit().foregroundStyle(.primary)
[var body] .frame(maxWidth: .infinity, alignment: .leading)
[var body] .padding(.horizontal, 10).padding(.vertical, 6)
[var body] .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
[var body] .contentShape(RoundedRectangle(cornerRadius: 12))
[var body] .buttonStyle(.plain)
[var body] VStack(alignment: .leading, spacing: 0) {
[var body] Text(loc(title)).font(.caption).foregroundStyle(.secondary)
[var body] Text(verbatim: ltr("\(value)")).font(.system(size: 17, weight: .semibold)).monospacedDigit().foregroundStyle(.secondary)
[var body] .frame(maxWidth: .infinity, alignment: .leading)
[var body] .padding(.horizontal, 10).padding(.vertical, 6)
[var body] .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
[var body] .font(.subheadline)
[var body] VStack(alignment: .leading, spacing: 6) {
[var body] Text("Текст напису").font(.subheadline)
[var body] .padding(.horizontal, 10).frame(height: 36)
[var body] .background(RoundedRectangle(cornerRadius: 8).fill(Color.editorTile))
[var body] .font(.caption).foregroundStyle(.secondary)
[var body] VStack(alignment: .leading, spacing: 8) {
[var body] Text("Одиниця виміру біля числа").font(.subheadline)
[var body] Spacer()
[var body] .padding(.horizontal, 10).frame(height: 36)
[var body] .background(RoundedRectangle(cornerRadius: 8).fill(Color.editorTile))
[var body] .buttonStyle(.plain)
[var body] HStack(spacing: 6) {
[var body] .font(.caption.weight(.semibold))
[var body] .buttonStyle(.bordered)
[var body] Label("Вибрати картинку одиниці…", systemImage: "photo").font(.subheadline.weight(.semibold))
[var body] Text("Картинка стане одразу після числа, низом на лінії низу цифр.").font(.caption).foregroundStyle(.secondary)
[var body] Label("Своя картинка стрілки", systemImage: "photo").font(.subheadline.weight(.semibold))
[var body] VStack(alignment: .leading, spacing: 8) {
[var body] Text("Картинка змінюється, коли значення досягає порогу.").font(.caption).foregroundStyle(.secondary)
[var body] Label("Замінити картинки", systemImage: "photo.stack").font(.subheadline.weight(.semibold))
[var body] VStack(alignment: .leading, spacing: 10) {
[var body] HStack(spacing: 10) {
[var body] Text(loc("Торкніться значка, щоб поставити свій.")).font(.footnote.weight(.semibold))
[var body] Spacer(minLength: 0)
[var body] .padding(.horizontal, 12).padding(.vertical, 9)
[var body] .background(RoundedRectangle(cornerRadius: 12).fill(Color.accentColor.opacity(0.16)))
[var body] LazyVStack(spacing: 0) {
[var body] if c != codes.first { Divider().padding(.leading, 66).padding(.trailing, 14) }
[var body] .background(RoundedRectangle(cornerRadius: 16).fill(Color.editorTile))
[func pencil] Image(systemName: "pencil").font(.system(size: size * 0.55, weight: .bold)).foregroundStyle(.white)
[func pencil] .frame(width: size, height: size).background(Circle().fill(Color.accentColor))
[func row] return HStack(spacing: 12) {
[func row] CheckerBackground(cornerRadius: 8)
[func row] if let image { Image(uiImage: image).resizable().scaledToFit().padding(5) }
[func row] .frame(width: 40, height: 40)
[func row] .overlay(RoundedRectangle(cornerRadius: 8).stroke(Color.accentColor, lineWidth: enabled ? 1 : 0))
[func row] .overlay(alignment: .bottomTrailing) { if enabled { pencil(size: 18).padding(.trailing, -5).padding(.bottom, -5) } }
[func row] .buttonStyle(.plain)
[func row] VStack(alignment: .leading, spacing: 1) {
[func row] HStack(spacing: 4) {
[func row] .font(.caption)
[func row] Spacer(minLength: 6)
[func row] .padding(.horizontal, 14).padding(.vertical, 8).frame(minHeight: 56)
[var body] .padding(16)
[var body] .navigationBarTitleDisplayMode(.inline)
```

## Файл: FaceEditor/Editor/Views/ProjectsView.swift — BandFace: Редактор — список циферблатів
Статус: 🔒

```
[struct ProjectsView] private let columns = [GridItem(.flexible(), spacing: 12), GridItem(.flexible(), spacing: 12)]
[var body] LazyVGrid(columns: columns, spacing: 12) {
[var body] .padding(.horizontal, 16)
[var body] .padding(.top, 4)
[var body] .padding(.bottom, 16)
[var body] .inlineLargeTitle()
[var body] .presentationDetents([.height(200)])
[var body] VStack(spacing: 14) {
[var body] Image("TabWatch").resizable().scaledToFit().frame(height: 48).foregroundStyle(.secondary)
[var body] Text("Тут будуть ваші циферблати").font(.headline)
[var body] .font(.subheadline).foregroundStyle(.secondary).multilineTextAlignment(.center)
[var body] VStack(spacing: 12) {
[var body] .font(.body.weight(.semibold))
[var body] .frame(maxWidth: .infinity)
[var body] .frame(height: 54)
[var body] .buttonStyle(.plain)
[var body] .font(.body.weight(.semibold))
[var body] .frame(maxWidth: .infinity)
[var body] .frame(height: 54)
[var body] .buttonStyle(.plain)
[var body] .padding(.top, 10)
[var body] .padding(.horizontal, 20)
[var body] .padding(.vertical, 32)
[var body] .frame(maxWidth: .infinity)
[var body] .padding(.top, 80)
[var body] return max(0, 22 - (f.ascender - f.capHeight))
[func card] VStack(alignment: .leading, spacing: 0) {
[func card] Image(uiImage: t).resizable().scaledToFill()
[func card] .frame(width: 96, height: 236)
[func card] .frame(maxWidth: .infinity)
[func card] .padding(.top, 12)
[func card] .padding(.bottom, Self.capsuleToName)
[func card] VStack(alignment: .leading, spacing: 0) {
[func card] HStack(spacing: 6) {
[func card] .font(.subheadline.weight(.semibold))
[func card] .lineLimit(1)
[func card] Spacer(minLength: 0)
[func card] HStack(spacing: 6) {
[func card] .lineLimit(1)
[func card] Spacer(minLength: 0)
[func card] if n > 1 { Text(Self.styles(n)).lineLimit(1) }
[func card] .font(.caption)
[func card] .padding(.horizontal, 2)
[func card] .padding(.top, 10)
[func card] .padding(10)
[func card] .background(RoundedRectangle(cornerRadius: 26, style: .continuous)
[func card] .contentShape(RoundedRectangle(cornerRadius: 26, style: .continuous))
[func card] .buttonStyle(.plain)
[var body] .navigationBarTitleDisplayMode(.inline)
[var body] .padding(.horizontal, 6)
[var body] .frame(height: 36)
[var body] .font(.subheadline.weight(.semibold))
[var body] .frame(maxWidth: .infinity)
[var body] .frame(height: 36)
[var body] .buttonStyle(.plain)
[var body] .font(.subheadline.weight(.semibold))
[var body] .frame(maxWidth: .infinity)
[var body] .frame(height: 36)
[var body] .buttonStyle(.plain)
[var body] HStack(spacing: -5) {
[var body] .frame(width: 15, height: 15)
[var body] .font(.caption2.weight(.semibold))
[var body] .padding(.leading, 8)
```

## Файл: FaceEditor/Editor/Views/Sheets.swift — FaceEditor/Editor/Views/Sheets.swift
Статус: 🔒

```
[var body] VStack(alignment: .leading, spacing: 16) {
[var body] HStack(spacing: 8) {
[var body] Text(loc(f.rawValue)).font(.subheadline.weight(filter == f ? .semibold : .medium))
[var body] .padding(.horizontal, 14).frame(height: 32)
[var body] .buttonStyle(.plain)
[var body] LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 10), count: 3), spacing: 10) {
[var body] .buttonStyle(.plain)
[var body] .font(.footnote).foregroundStyle(.secondary)
[var body] .padding(16)
[var body] .navigationBarTitleDisplayMode(.inline)
[func tile] VStack(spacing: 6) {
[func tile] ElementIcon(kind: t.kind).frame(height: 44)
[func tile] Text(t.title).font(.footnote.weight(.semibold)).foregroundStyle(.primary)
[func tile] .lineLimit(1).minimumScaleFactor(0.7)
[func tile] Text(loc(t.caption)).font(.caption2).foregroundStyle(.secondary).multilineTextAlignment(.center)
[func tile] .lineLimit(2, reservesSpace: true).minimumScaleFactor(0.9)
[func tile] .frame(maxWidth: .infinity)
[func tile] .padding(.vertical, 12).padding(.horizontal, 6)
[func tile] .background(RoundedRectangle(cornerRadius: 16).fill(Color.editorTile))
[var body] case .text, .label: Text("Aa").font(.system(size: 20, weight: .bold))
[var body] case .digits: Text("10 24").font(.system(size: 18, weight: .heavy)).tracking(-0.5)
[var body] case .image: Image(systemName: "photo").font(.system(size: 24))
[var body] case .animation: Image(systemName: "square.stack").font(.system(size: 24))
[var body] case .pointer: Image(systemName: "clock").font(.system(size: 26))
[var body] .rotationEffect(.degrees(135)).frame(width: 32, height: 32)
[var body] ZStack(alignment: .leading) {
[var body] Capsule().fill(Color(.systemGray4)).frame(width: 34, height: 7)
[var body] Capsule().fill(Color.accentColor).frame(width: 22, height: 7)
[var body] case .values: Image(systemName: "square.grid.2x2").font(.system(size: 24))
[var body] case .widget: Image(systemName: "plus.rectangle").font(.system(size: 24))
[var body] case .slot: Image(systemName: "rectangle.dashed").font(.system(size: 24))
[var body] case .other: Image(systemName: "square").font(.system(size: 24))
[func metricRow] HStack(spacing: 12) {
[func metricRow] VStack(alignment: .leading, spacing: 1) {
[func metricRow] Text(verbatim: s).font(.caption2).foregroundStyle(.secondary)
[func metricRow] HStack(spacing: 4) {
[func metricRow] }.font(.caption2)
[func metricRow] Spacer()
[func metricRow] Text(verbatim: Self.example(s)).font(.caption.weight(.semibold)).monospacedDigit()
[func metricRow] .padding(.horizontal, 7).padding(.vertical, 2)
[func metricRow] .background(RoundedRectangle(cornerRadius: 5).fill(Color.editorTile))
[func metricRow] if s == current { Image(systemName: "checkmark").font(.body.weight(.bold)).foregroundStyle(Color.accentColor) }
[func metricRow] .buttonStyle(.plain)
[func groupChip] Text(verbatim: title).font(.subheadline.weight(on ? .semibold : .regular))
[func groupChip] .padding(.horizontal, 12).padding(.vertical, 6)
[func groupChip] .buttonStyle(.plain)
[var body] HStack(spacing: 6) {
[var body] .padding(.vertical, 2)
[var body] .listRowInsets(EdgeInsets(top: 6, leading: 12, bottom: 6, trailing: 12))
[var body] Text(Self.groupTitle(g)).font(.caption.weight(.semibold)).foregroundStyle(.secondary)
[var body] .navigationBarTitleDisplayMode(.inline)
[var body] .font(.system(size: 15, weight: .medium))
[var body] .frame(width: 30, height: 30)
[var body] .background(RoundedRectangle(cornerRadius: 7).fill(Color.editorTile))
[var body] HStack(spacing: 12) {
[var body] VStack(alignment: .leading, spacing: 1) {
[var body] Text(verbatim: SampleData.title(source)).font(.subheadline.weight(.semibold)).foregroundStyle(.primary).lineLimit(1)
[var body] if SampleData.title(source) != source { Text(verbatim: source).font(.caption2.monospaced()).foregroundStyle(.secondary).lineLimit(1) }
[var body] if MetricsCatalog.byName(source)?.unreliable == true { Text(loc("Дані не гарантовані")).font(.caption2).foregroundStyle(.orange).lineLimit(1) }
[var body] Spacer(minLength: 6)
[var body] Text(verbatim: DataSourcePicker.example(source)).font(.caption.weight(.semibold)).monospacedDigit()
[var body] .padding(.horizontal, 7).padding(.vertical, 2)
[var body] .background(RoundedRectangle(cornerRadius: 5).fill(Color.editorTile))
[var body] Image(systemName: "chevron.forward").font(.footnote.weight(.semibold)).foregroundStyle(.tertiary)
[var body] .buttonStyle(.plain)
[var body] VStack(spacing: 0) {
[var body] .padding(.horizontal, 16).padding(.vertical, 8)
[var body] .navigationBarTitleDisplayMode(.inline)
[var body] HStack(spacing: 12) {
[var body] Image("TabWatch").renderingMode(.template).resizable().scaledToFit().frame(width: 24, height: 24).frame(width: 36).foregroundStyle(Color.accentColor)
[var body] VStack(alignment: .leading, spacing: 1) {
[var body] Text("Назва, фон, кольори, файл").font(.caption).foregroundStyle(.secondary)
[var body] Spacer()
[var body] .buttonStyle(.plain)
[var body] HStack(spacing: 12) {
[var body] ElementIcon(kind: ElementKind.of(res, in: project)).frame(width: 36).foregroundStyle(.secondary)
[var body] VStack(alignment: .leading, spacing: 1) {
[var body] Text(layerSubtitle(project, res)).font(.caption).foregroundStyle(.secondary)
[var body] Spacer()
[var body] .buttonStyle(.plain)
[var body] HStack(spacing: 14) {
[var body] if let img { Image(uiImage: img).resizable().scaledToFill() } else { Color.black }
[var body] .frame(width: 40, height: 100)
[var body] VStack(alignment: .leading, spacing: 2) {
[var body] .font(.footnote).foregroundStyle(.secondary)
[var body] .padding(.vertical, 4)
[var body] .navigationBarTitleDisplayMode(.inline)
[var body] let below: CGFloat = hasBand ? 82 + (hint ? max(0, 60 - 2 * geo.safeAreaInsets.bottom) : 0) : 0
[var body] Color.black.ignoresSafeArea()
[var body] VStack(spacing: 30) {
[var body] .frame(width: CGFloat(dev.width) * fit, height: CGFloat(dev.height) * fit)
[var body] .background(Color.black.ignoresSafeArea())
[func face] return ZStack(alignment: .topLeading) {
[func face] .frame(width: (s.frames.first?.size.width ?? 0) * fit, height: (s.frames.first?.size.height ?? 0) * fit)
[func face] .offset(x: s.x * fit, y: s.y * fit)
[func bandToggle] .padding(.leading, 20)
[func bandToggle] .padding(.trailing, 14)
[func bandToggle] .frame(height: 52)
[func bandToggle] .overlay(alignment: .top) {
[func bandToggle] .font(.footnote)
[func bandToggle] .multilineTextAlignment(.center)
[func bandToggle] .offset(y: 65)
[func bandToggle] .padding(.horizontal, 36)
```

## Файл: FaceEditor/Editor/Views/ShotSetSheet.swift — FaceEditor/Editor/Views/ShotSetSheet.swift
Статус: 🔒

```
[enum Field] private let columns = Array(repeating: GridItem(.flexible(), spacing: 4, alignment: .top), count: 4)
[var body] .navigationBarTitleDisplayMode(.inline)
[var body] Image(uiImage: preview).resizable().scaledToFit()
[var body] .frame(width: w, height: h)
[var body] ProgressView().frame(width: w, height: 240)
[var body] .frame(maxWidth: .infinity, minHeight: h, maxHeight: h)
[var body] .listRowInsets(EdgeInsets())
[var body] .frame(maxWidth: .infinity)
[var body] LazyVGrid(columns: columns, spacing: 16) {
[var body] .padding(.vertical, 6)
[func capsule] .frame(width: 53, height: 130)
[func capsule] .padding(2.5)
[func card] VStack(spacing: 0) {
[func card] .font(.footnote.weight(.medium)).lineLimit(1).multilineTextAlignment(.center)
[func card] .padding(.top, 8)
[func card] Circle().fill(ProjectColorDots.color(colors[min(sc.wrappedValue.color, colors.count - 1)])).frame(width: 12, height: 12)
[func card] .padding(.top, 4)
[func card] HStack(spacing: 6) {
[func card] .padding(.top, 8)
[func card] .frame(maxWidth: .infinity)
[func chip] .frame(width: 32, height: 32)
[func chip] .buttonStyle(.plain)
[func chip] VStack(spacing: 0) {
[func chip] Image(systemName: "plus").font(.system(size: 22, weight: .semibold))
[func chip] .frame(width: 58, height: 135)
[func chip] Text(loc("Додати")).font(.footnote.weight(.medium)).foregroundStyle(Color.accentColor).padding(.top, 8)
[func chip] .frame(maxWidth: .infinity)
[func dot] HStack(spacing: 10) {
[func dot] .padding(.vertical, 4)
[func formatButton] VStack(spacing: 7) {
[func formatButton] RoundedRectangle(cornerRadius: 3).strokeBorder(on ? Color.accentColor : Color.secondary, lineWidth: 1.8)
[func formatButton] .frame(width: icon.width, height: icon.height).frame(height: 24)
[func formatButton] Text(verbatim: f == .auto ? loc(title) : title).font(.caption.weight(.medium))
[func formatButton] .frame(maxWidth: .infinity).padding(.vertical, 10)
[func formatButton] .background(RoundedRectangle(cornerRadius: 14, style: .continuous).fill(Color(.tertiarySystemFill)))
[func formatButton] .overlay(RoundedRectangle(cornerRadius: 14, style: .continuous).strokeBorder(on ? Color.accentColor : .clear, lineWidth: 2))
[func formatButton] .buttonStyle(.plain)
[func formatButton] VStack(alignment: .leading, spacing: 10) {
[func formatButton] .padding(.vertical, 4)
[func formatButton] Spacer()
[func formatButton] .multilineTextAlignment(.trailing)
[func formatButton] .frame(maxWidth: 120)
[func commitTime] HStack(spacing: 0) {
[func commitTime] VStack(spacing: 6) {
[func commitTime] }), supportsOpacity: false).labelsHidden().frame(width: 30, height: 30)
[func commitTime] Text(loc("Свій")).font(.system(size: 10.5)).foregroundStyle(.secondary).lineLimit(1)
[func commitTime] .frame(maxWidth: .infinity)
[func commitTime] .padding(.vertical, 4)
[func swatch] VStack(spacing: 6) {
[func swatch] .frame(width: 30, height: 30)
[func swatch] .padding(2.5)
[func swatch] Text(loc(title)).font(.system(size: 10.5)).foregroundStyle(.secondary).lineLimit(1).minimumScaleFactor(0.7)
[func swatch] .frame(maxWidth: .infinity)
[func swatch] .buttonStyle(.plain)
[func textRow] Spacer(minLength: 15)
[func textRow] .multilineTextAlignment(.trailing)
[func textRow] .buttonStyle(.plain)
[var body] ZStack(alignment: .topLeading) {
[var body] }, onDrag: { d in withAnimation(.easeOut(duration: 0.15)) { dragging = d } }).ignoresSafeArea()
[var body] } else { Color.black.ignoresSafeArea() }
[var body] Image(systemName: "xmark").font(.system(size: 17, weight: .semibold)).foregroundStyle(.white)
[var body] .frame(width: 44, height: 44)
[var body] .padding(16)
[func body] if #available(iOS 17, *) { content.contentMargins(.top, 4, for: .scrollContent) } else { content }
```

## Файл: FaceEditor/Editor/Views/ShotShare.swift — FaceEditor/Editor/Views/ShotShare.swift
Статус: 🔒

```

```

## Файл: FaceEditor/Editor/Views/StyleButton.swift — BandFace: кнопка стилів
Статус: 🔒

```
[var body] .overlay(BandSilhouette().offset(x: -2 * dx, y: 2 * dy).blendMode(.destinationOut))
[var body] .offset(x: dx, y: -dy)
[var body] band.offset(x: -dx, y: dy)
[var body] .frame(width: size + 2 * dx, height: size + 2 * dy)
[var body] Image("TabWatch").renderingMode(.template).resizable().frame(width: size, height: size)
[var body] let off = GlyphCenter.offset(text, font: font)
[var body] .font(Font(font as CTFont))
[var body] .offset(x: -off.x, y: -off.y)
[var body] .frame(minWidth: 16, minHeight: 16)
[var body] .padding(.horizontal, text.count > 1 ? 4 : 0)
[var body] .background(Capsule().fill(ring).padding(-2))
[var body] .offset(x: 18 * 0.70711, y: 18 * 0.70711)
[var body] .frame(width: 36, height: 36)
[var body] .padding(Self.pad)
```

## Файл: FaceEditor/Editor/Views/WidgetPane.swift — FaceEditor/Editor/Views/WidgetPane.swift
Статус: 🔒

```
[var body] Image(uiImage: img).resizable().interpolation(.high).scaledToFit().padding(3)
[var body] .frame(width: 46, height: 36)
[var body] .clipShape(RoundedRectangle(cornerRadius: 8))
[var body] HStack(spacing: 12) {
[var body] VStack(alignment: .leading, spacing: 2) {
[var body] HStack(spacing: 6) {
[var body] Text(verbatim: title).font(.body).lineLimit(1)
[var body] Text(verbatim: badge).font(.caption2).foregroundStyle(Color.accentColor)
[var body] .padding(.horizontal, 6).padding(.vertical, 1)
[var body] Text(verbatim: sub).font(.caption).foregroundStyle(.secondary).lineLimit(1)
[var body] Spacer(minLength: 0)
[var body] Image(systemName: "ellipsis").font(.body.weight(.semibold)).foregroundStyle(.secondary).frame(width: 32, height: 32)
[var body] if chevron { Image(systemName: "chevron.forward").font(.footnote.weight(.semibold)).foregroundStyle(.tertiary) }
[var body] .padding(.horizontal, 12).frame(height: 56)
[var body] .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
[var body] .overlay(RoundedRectangle(cornerRadius: 12).stroke(selected ? Color.accentColor : .clear, lineWidth: 2))
[var body] .contentShape(RoundedRectangle(cornerRadius: 12))
[var body] VStack(alignment: .leading, spacing: 10) {
[var body] Text("Назва").font(.subheadline)
[var body] Spacer()
[var body] Text(verbatim: w.string("widgetName") ?? loc("Віджет")).font(.subheadline).foregroundStyle(.primary)
[var body] .lineLimit(1).frame(maxWidth: 200, alignment: .trailing)
[var body] .buttonStyle(.plain)
[var body] .padding(.horizontal, 14).frame(height: 44)
[var body] .background(RoundedRectangle(cornerRadius: 10).fill(Color.editorTile))
[var body] Text("Дія при натисканні").font(.subheadline)
[var body] Spacer()
[var body] Text(verbatim: appTitle(w.string("jumpApp"))).font(.subheadline.weight(.semibold))
[var body] .padding(.horizontal, 14).frame(height: 44)
[var body] .background(RoundedRectangle(cornerRadius: 10).fill(Color.editorTile))
[var body] Text("Розташування").font(.subheadline)
[var body] Text("Вирівнювання").font(.subheadline)
[var body] Text(verbatim: loc("СКЛАД ВІДЖЕТА") + " · \(items.count)").font(.caption.weight(.semibold)).foregroundStyle(.secondary).padding(.top, 4)
[var body] Text("Віджет порожній. Додайте в нього шари циферблата.").font(.footnote).foregroundStyle(.secondary)
[var body] HStack(spacing: 8) {
[var body] Text("+ Додати у віджет").font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 40)
[var body] Text("Розгрупувати").font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 40)
[var body] .buttonStyle(.plain)
[var body] .font(.footnote).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
[var body] VStack(alignment: .leading, spacing: 10) {
[var body] Button { project.innerItem = nil } label: { Label(isCond ? loc("Змінюється сам") : loc("До слота"), systemImage: "chevron.backward").font(.subheadline.weight(.semibold)) }
[var body] Text(verbatim: loc("ЩО МОЖНА ВИБРАТИ НА БРАСЛЕТІ") + " · \(ws.count)").font(.caption.weight(.semibold)).foregroundStyle(.secondary)
[var body] HStack(spacing: 8) {
[var body] Text("+ Новий віджет").font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 40)
[var body] .buttonStyle(.plain)
[var body] Text("+ Вибрати з готових").font(.subheadline.weight(.semibold)).lineLimit(1).minimumScaleFactor(0.8)
[var body] .frame(maxWidth: .infinity).frame(height: 40)
[var body] .font(.footnote).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
[var body] .font(.footnote).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
[var body] VStack(alignment: .leading, spacing: 10) {
[var body] Text(verbatim: loc("РАМКА ВИБОРУ НА БРАСЛЕТІ")).font(.caption.weight(.semibold)).foregroundStyle(.secondary).padding(.top, 6)
[var body] Image(decorative: cg, scale: 1).interpolation(.high).resizable().scaledToFit()
[var body] .frame(maxWidth: .infinity, maxHeight: 150)
[var body] .padding(10)
[var body] .background(RoundedRectangle(cornerRadius: 12).fill(Color(white: 0.11)))
[var body] HStack(spacing: 6) {
[var body] Text(verbatim: loc(pr.0)).font(.caption.weight(.semibold)).lineLimit(1).minimumScaleFactor(0.7)
[var body] .frame(maxWidth: .infinity).padding(.vertical, 8)
[var body] .buttonStyle(.plain)
[var body] .font(.footnote).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
[var body] Text("Скинути до стандартних").font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 40)
[var body] .buttonStyle(.plain)
[var body] VStack(alignment: .leading, spacing: 8) {
[var body] Text(verbatim: loc(isSlot ? "Розмір слота" : "Розмір віджета")).font(.subheadline)
[var body] HStack(spacing: 8) {
[var body] .font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 40)
[var body] .buttonStyle(.plain)
[var body] Text("За вмістом").font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 40)
[var body] .buttonStyle(.plain).disabled(!manual)
[var body] .font(.caption).foregroundStyle(.secondary)
[var body] .font(.caption).foregroundStyle(.secondary)
[var body] HStack(spacing: 8) {
[var body] Image(systemName: symbol).font(.system(size: 17, weight: .bold)).foregroundStyle(Color.accentColor)
[var body] .frame(width: 48, height: 48).background(Circle().fill(Color.editorTile))
```

## Файл: FaceEditor/Editor/Views/XmlEditorView.swift — FaceEditor/Editor/Views/XmlEditorView.swift
Статус: 🔒

```
[var body] VStack(spacing: 0) {
[var body] Text(verbatim: status).font(.caption).foregroundStyle(Color.red)
[var body] .lineLimit(1).frame(maxWidth: .infinity, alignment: .leading)
[var body] .padding(.horizontal, 14).padding(.vertical, 5)
[var body] HStack(spacing: 10) {
[var body] if let preview { Image(uiImage: preview).resizable().scaledToFit() } else { Color.black }
[var body] .frame(width: 26, height: 64)
[var body] .padding(14).contentShape(Rectangle()).padding(-14)
[var body] .buttonStyle(.plain)
[var body] Text(verbatim: status).font(.caption).foregroundStyle(isError ? Color.red : Color.secondary)
[var body] .lineLimit(3).frame(maxWidth: .infinity, alignment: .leading)
[var body] .padding(.horizontal, 14).padding(.vertical, 8)
[var body] .navigationBarTitleDisplayMode(.inline)
[var body] if let preview { Image(uiImage: preview).resizable().scaledToFit().clipShape(Capsule()).padding(30) }
[var body] .presentationDetents([.medium, .large])
```

## Файл: Sources/BLEManager.swift — Sources/BLEManager.swift
Статус: 🔒

```

```

## Файл: Sources/BandFaceApp.swift — Sources/BandFaceApp.swift
Статус: 🔒

```

```

## Файл: Sources/ContentView.swift — BandFace: Головна, вкладки, Налаштування
Статус: 🔒

```
[var body] .overlay(alignment: .top) {
[var body] Color.clear.frame(width: 1, height: 1).padding(.top, 360)
[var body] HStack(spacing: 18) {
[var body] HStack(alignment: .firstTextBaseline, spacing: 8) {
[var body] .inlineLargeTitle()
[func menuAction] Spacer()
[func menuAction] .font(.title3)
[func menuAction] Spacer()
[func menuAction] .font(.body)
[func menuAction] .buttonStyle(.plain)
[func menuAction] .buttonStyle(.plain)
[func menuAction] Spacer()
[func menuAction] .font(.body)
[func menuAction] .buttonStyle(.plain)
[func menuAction] Spacer()
[func menuAction] .inlineLargeTitle()
[func menuAction] .navigationBarTitleDisplayMode(.inline)
[func menuAction] .navigationBarTitleDisplayMode(.inline)
[func storeInstall] VStack(alignment: .leading, spacing: 14) {
[func storeInstall] HStack(spacing: 10) {
[func storeInstall] .font(.system(.body, design: .monospaced))
[func storeInstall] .font(.title3)
[func storeInstall] .padding(.bottom, 7)
[func storeInstall] .font(.footnote)
[func storeInstall] .multilineTextAlignment(.center)
[func storeInstall] .lineLimit(2)
[func storeInstall] .frame(maxWidth: .infinity, minHeight: 36, maxHeight: 36, alignment: .center)
[func storeInstall] .padding(.bottom, 0)
[func storeInstall] .padding(.top, 6)
[func storeInstall] ZStack(alignment: .topLeading) {
[func storeInstall] VStack(spacing: 16) {
[func storeInstall] HStack(alignment: .center, spacing: 18) {
[func storeInstall] VStack(alignment: .leading, spacing: 8) {
[func storeInstall] .frame(height: 70, alignment: .topLeading)
[func storeInstall] .padding(.horizontal, 14)
[func storeInstall] .frame(height: 36, alignment: .top)
[func storeInstall] .padding(.horizontal, 14)
[func storeInstall] .padding(.top, 12)
[func storeInstall] .controlSize(.regular)
[func storeInstall] .padding(.top, 8)
[func storeInstall] .padding(.bottom, fileLooks == nil ? 8 : 8 + UIFont.preferredFont(forTextStyle: .caption1).descender)
[func renderLook] VStack(alignment: .leading, spacing: 5) {
[func renderLook] .font(.title3.bold())
[func renderLook] .font(.footnote).foregroundStyle(.secondary)
[func renderLook] .font(.caption).foregroundStyle(.secondary)
[func renderLook] .lineLimit(1)
[func renderLook] .minimumScaleFactor(0.8)
[func renderLook] Text(message).font(.footnote)
[func renderLook] .lineLimit(2)
[func renderLook] .minimumScaleFactor(0.8)
[func renderLook] .frame(maxWidth: .infinity, alignment: .leading)
[func pickFace] Label { Text(Self.bandModel(name)).lineLimit(1).minimumScaleFactor(0.75) } icon: { Image("TabWatch").foregroundStyle(Color.accentColor) }
[func pickFace] Spacer()
[func pickFace] .buttonStyle(.plain)
[func pickFace] .padding(.trailing, 8)
[func pickFace] Spacer()
[func pickFace] .buttonStyle(.plain)
[func pickFace] .padding(.trailing, 8)
[func pickFace] Spacer()
[func pickFace] .font(.footnote).foregroundStyle(Color.errorRed)
[func pickFace] HStack(spacing: 12) {
[func pickFace] .padding(.top, 4)
[func pickFace] .padding(.bottom, 1)
[func buttonText] self.font(.subheadline.weight(.semibold))
[func buttonText] .lineLimit(1)
[func buttonText] .frame(maxWidth: .infinity)
[func buttonText] .padding(.vertical, 4)
[func rgb] case .key: KeyGlyph().frame(width: 28.0 / 3, height: 58.0 / 3)
[func rgb] case .log: DocGlyph().frame(width: 46.0 / 3, height: 58.0 / 3)
[func rgb] case .theme: ThemeGlyph().frame(width: 20, height: 20)
[func rgb] case .language: GlobeGlyph().frame(width: 20, height: 20)
[func rgb] case .version: InfoGlyph().frame(width: 20, height: 20)
[func rgb] case .restore: RestoreGlyph().frame(width: 20, height: 20)
[func rgb] case .privacy: ShieldGlyph().frame(width: 20, height: 20)
[func rgb] case .beta: Image(systemName: "wand.and.stars").font(.system(size: 15, weight: .semibold)).foregroundStyle(.white)
[var body] let shape = RoundedRectangle(cornerRadius: 8.3, style: .continuous)
[var body] .frame(width: 30, height: 30)
[var body] VStack(alignment: .leading, spacing: 4) {
[var body] .font(.system(.caption2, design: .monospaced))
[var body] .frame(maxWidth: .infinity, alignment: .leading)
[var body] .padding(.top, -14.6)
[var body] .padding(.bottom, 2)
[var body] .frame(width: d, height: gap)
[var body] .offset(y: d * k)
[var body] .frame(width: d * 0.46, height: d * 1.16)
[var body] .frame(width: d, height: d)
[var body] .frame(width: d - 2 * (ring + gap), height: d - 2 * (ring + gap))
[var body] HStack(spacing: 0) {
[var body] .frame(width: d, height: d)
[var body] .frame(width: d, height: d)
[var body] .frame(width: d, height: d)
[var body] .frame(width: d * 0.14, height: d * 0.14)
[var body] .offset(y: -d * 0.22)
[var body] .frame(width: d * 0.12, height: d * 0.36)
[var body] .offset(y: d * 0.1)
[var body] .frame(width: d, height: d)
[var body] ZStack(alignment: .topLeading) {
[var body] Circle().frame(width: w, height: w)
[var body] RoundedRectangle(cornerRadius: s / 2)
[var body] .frame(width: s, height: h - w * 0.8)
[var body] .offset(x: w / 2 - s / 2, y: w * 0.8)
[var body] .frame(width: w * 0.92 - w / 2, height: th)
[var body] .offset(x: w / 2, y: h * 0.60)
[var body] .frame(width: w * 0.80 - w / 2, height: th)
[var body] .offset(x: w / 2, y: h * 0.77)
[var body] .frame(width: w * 0.34, height: w * 0.34)
[var body] .offset(x: w / 2 - w * 0.17, y: w * 0.42 - w * 0.17)
[var body] .frame(width: w, height: h, alignment: .topLeading)
[var body] ZStack(alignment: .topLeading) {
[var body] .frame(width: lw * line.1, height: lh)
[var body] .offset(x: lx, y: h * line.0 - lh / 2)
[var body] .frame(width: w, height: h, alignment: .topLeading)
```

## Файл: Sources/FaceInstaller.swift — Sources/FaceInstaller.swift
Статус: 🔒

```

```

## Файл: Sources/Keychain.swift — Sources/Keychain.swift
Статус: 🔒

```

```

## Файл: Sources/MiFitnessKey.swift — Sources/MiFitnessKey.swift
Статус: 🔒

```

```

## Файл: Sources/Store.swift — BandFace: Магазин, сторінка циферблата
Статус: 🔒

```
[var body] Image("TabWatch").resizable().scaledToFit()
[var body] .frame(width: 30)
[var body] .frame(width: 96, height: 236)
[var body] .padding(3)
[struct StoreView] private let columns = [GridItem(.flexible(), spacing: 12), GridItem(.flexible(), spacing: 12)]
[var body] .frame(maxWidth: .infinity)
[var body] .padding(.top, 40)
[var body] LazyVGrid(columns: columns, spacing: 12) {
[var body] .buttonStyle(.plain)
[var body] .padding(.horizontal, 16)
[var body] .padding(.top, 4)
[var body] .padding(.bottom, 16)
[var body] .inlineLargeTitle()
[func card] VStack(alignment: .leading, spacing: 0) {
[func card] .frame(maxWidth: .infinity)
[func card] .padding(.top, 12)
[func card] .padding(.bottom, Self.capsuleToName)
[func card] VStack(alignment: .leading, spacing: 0) {
[func card] HStack(spacing: 6) {
[func card] .font(.subheadline.weight(.semibold))
[func card] .lineLimit(1)
[func card] Spacer(minLength: 0)
[func card] HStack(spacing: 6) {
[func card] Spacer(minLength: 0)
[func card] .font(.caption)
[func card] .lineLimit(1)
[func card] .padding(.horizontal, 2)
[func card] .padding(.bottom, 8)
[func card] Divider().padding(.horizontal, 2)
[func card] .padding(10)
[func card] .background(RoundedRectangle(cornerRadius: 26, style: .continuous)
[func card] .contentShape(RoundedRectangle(cornerRadius: 26, style: .continuous))
[func card] return max(0, 22 - (f.ascender - f.capHeight))
[var body] .padding(.horizontal, large ? 14 : 6)
[var body] .frame(height: height)
[var body] HStack(spacing: 6) {
[var body] .font(.subheadline.weight(.semibold))
[var body] .frame(maxWidth: .infinity)
[var body] .frame(height: height)
[var body] HStack(spacing: 6) {
[var body] .font(.subheadline.weight(.semibold))
[var body] .frame(maxWidth: .infinity)
[var body] .frame(height: height)
[var body] .buttonStyle(.plain)
[var body] .font(.subheadline.weight(.semibold))
[var body] .frame(maxWidth: .infinity)
[var body] .frame(height: height)
[var body] .buttonStyle(.plain)
[var body] VStack(alignment: .leading, spacing: 16) {
[var body] VStack(spacing: 0) {
[var body] HStack(spacing: 0) {
[var body] Divider().frame(height: 34)
[var body] Divider().frame(height: 34)
[var body] .padding(.vertical, 16)
[var body] Divider().padding(.horizontal, 8)
[var body] .padding(.vertical, 12)
[var body] .padding(.horizontal, 8)
[var body] .background(RoundedRectangle(cornerRadius: 26, style: .continuous)
[var body] HStack(spacing: 0) {
[var body] Spacer(minLength: 15)
[var body] .lineLimit(1)
[var body] .padding(.leading, 16)
[var body] .padding(.trailing, 6)
[var body] .frame(height: 52)
[var body] .background(RoundedRectangle(cornerRadius: 26, style: .continuous)
[var body] .font(.footnote)
[var body] .padding(.horizontal, 4)
[var body] VStack(alignment: .leading, spacing: 6) {
[var body] Text("Що нового у версії \(item.version)").font(.headline)
[var body] Text(item.whatsNew).font(.subheadline).foregroundStyle(.secondary)
[var body] .padding(16)
[var body] .frame(maxWidth: .infinity, alignment: .leading)
[var body] .background(RoundedRectangle(cornerRadius: 26, style: .continuous)
[var body] .font(.subheadline)
[var body] .padding(.horizontal, 4)
[var body] .padding(EdgeInsets(top: 4, leading: 16, bottom: 16, trailing: 16))
[var body] .navigationBarTitleDisplayMode(.inline)
[var body] HStack(spacing: 10) {
[var body] .font(.subheadline.weight(.semibold))
[var body] .frame(maxWidth: .infinity)
[var body] .frame(height: 52)
[var body] .buttonStyle(.plain)
[func slot] .font(.subheadline.weight(.semibold))
[func slot] .frame(maxWidth: .infinity)
[func slot] .frame(height: 52)
[func slot] VStack(spacing: 2) {
[func slot] HStack(spacing: 6) {
[func slot] Image("TabEditor").resizable().scaledToFit().frame(width: 18, height: 18)
[func slot] .offset(y: { let f = UIFont.preferredFont(forTextStyle: .body); return (f.ascender - f.capHeight / 2) - f.lineHeight / 2 }())
[func slot] .font(.body.weight(.semibold))
[func slot] .font(.caption)
[func slot] .frame(maxWidth: .infinity)
[func slot] .frame(height: 64)
[func slot] .background(RoundedRectangle(cornerRadius: 26, style: .continuous)
[func slot] .contentShape(RoundedRectangle(cornerRadius: 26, style: .continuous))
[func slot] .buttonStyle(.plain)
[func slot] .frame(maxWidth: .infinity)
[func slot] .frame(height: 52)
[func slot] .background(RoundedRectangle(cornerRadius: 26, style: .continuous)
[func slot] .contentShape(RoundedRectangle(cornerRadius: 26, style: .continuous))
[func slot] .buttonStyle(.plain)
[func run] return VStack(spacing: 18) {
[func run] HStack(alignment: .top, spacing: 28) {
[func run] VStack(spacing: 10) {
[func run] Text("Звичайний").font(.footnote.weight(.medium)).foregroundStyle(.secondary)
[func run] VStack(spacing: 10) {
[func run] Text("Завжди на екрані").font(.footnote.weight(.medium)).foregroundStyle(.secondary)
[func run] .frame(maxWidth: .infinity)
[func run] .padding(.top, 22)
[func run] .padding(.bottom, 22 + UIFont.preferredFont(forTextStyle: hasLooks ? .caption1 : .footnote).descender)
[func run] .background(RoundedRectangle(cornerRadius: 30, style: .continuous)
[func infoColumn] VStack(spacing: 4) {
[func infoColumn] .font(.caption)
[func infoColumn] .font(.callout.weight(.semibold))
[func infoColumn] .lineLimit(1)
[func infoColumn] .minimumScaleFactor(0.7)
[func infoColumn] .frame(maxWidth: .infinity)
[func body] .frame(width: 32, height: 32)
[var body] .frame(width: 23, height: 23)
[func image] let path = UIBezierPath(roundedRect: capsule, cornerRadius: capsule.width / 2)
[func image] cornerRadius: (capsule.width - line) / 2)
```

## Файл: Sources/StoreInfo.swift — Sources/StoreInfo.swift
Статус: 🔒

```
[var body] VStack(alignment: .leading, spacing: 10) {
[var body] Text("Інформація").font(.title3.weight(.bold)).padding(.horizontal, 4)
[var body] LazyVGrid(columns: [GridItem(.flexible(), spacing: 10), GridItem(.flexible(), spacing: 10)], spacing: 10) {
[var body] HStack(spacing: 6) {
[var body] VStack(alignment: .leading, spacing: 11) {
[var body] InfoFlow(spacing: 6) {
[var body] .padding(.horizontal, Self.inset)
[var body] .padding(.top, 15)
[var body] .padding(.bottom, 14)
[var body] .frame(maxWidth: .infinity, alignment: .leading)
[var body] .background(RoundedRectangle(cornerRadius: 22, style: .continuous).fill(Self.tileFill))
[func tile] VStack(alignment: .leading, spacing: 0) {
[func tile] Spacer(minLength: 6)
[func tile] .frame(height: 17, alignment: .leading)
[func tile] .padding(.top, 1)
[func tile] .padding(.horizontal, Self.inset)
[func tile] .padding(.top, 15)
[func tile] .padding(.bottom, 13)
[func tile] .frame(maxWidth: .infinity, minHeight: 96, maxHeight: 96, alignment: .leading)
[func tile] .background(RoundedRectangle(cornerRadius: 22, style: .continuous).fill(Self.tileFill))
[struct InkText] self.tracking = tracking
[var body] .font(Font(font as CTFont))
[var body] .tracking(tracking)
[var body] .lineLimit(1)
[var body] .minimumScaleFactor(0.75)
[var body] .padding(.leading, -ink)
[var body] HStack(alignment: .firstTextBaseline, spacing: 6) {
[var body] .offset(y: icon.nudge)
[var body] .alignmentGuide(.firstTextBaseline) { d in d.height / 2 + font.capHeight / 2 }
[var body] .font(Font(font as CTFont))
[var body] .tracking(InfoFont.captionTracking)
[var body] .lineLimit(1)
[var body] HStack(spacing: -3) {
[var body] .frame(width: 13, height: 13)
[var body] .background(Circle().fill(ring).padding(-1.5))
[var body] let visual = (font.capHeight + font.xHeight) / 4
[var body] let box = (font.ascender + font.descender) / 2
[var body] .font(Font(font as CTFont))
[var body] .lineLimit(1)
[var body] .padding(.leading, 12 - (direction == .rightToLeft ? b.right : b.left))
[var body] .padding(.trailing, 12 - (direction == .rightToLeft ? b.left : b.right))
[var body] .offset(y: visual - box)
[var body] .frame(height: 27)
[var body] var p = Path(roundedRect: CGRect(x: 3, y: 5, width: 18, height: 16), cornerRadius: 3)
[var body] .frame(width: b.width * s, height: h)
[struct InfoFlow] var spacing: CGFloat
```

## Файл: Sources/StorePurchases.swift — Sources/StorePurchases.swift
Статус: 🔒

```

```

## Файл: Sources/StoreRemote.swift — Sources/StoreRemote.swift
Статус: 🔒

```

```

## Файл: Sources/StoreViews.swift — BandFace: картки на Головній
Статус: 🔒

```
[var body] VStack(spacing: 16) {
[var body] .frame(maxWidth: CGFloat(styles.count) * 110)
[var body] .frame(maxWidth: .infinity)
[var body] .padding(.horizontal, pickerInset)
[var body] VStack(spacing: 12) {
[var body] HStack(spacing: 12) {
[var body] .frame(width: 30, height: 30)
[var body] .padding(3)
[var body] .buttonStyle(.plain)
[var body] .frame(maxWidth: .infinity)
[var body] .font(.caption).foregroundStyle(.secondary)
[var body] .multilineTextAlignment(.center)
[var body] .padding(.top, -4)
[var body] .frame(maxWidth: .infinity)
[var body] HStack(spacing: -5) {
[var body] .frame(width: 15, height: 15)
[var body] .font(.caption2.weight(.semibold))
[var body] .padding(.leading, 8)
[var body] HStack(spacing: 0) {
[var body] pair(lead(arrow), downloads, lead(dInk), dy: font.ascender - Self.digitHeight(font) / 2 - font.lineHeight / 2, extra: Self.onePixel)
[var body] .padding(.leading, gap - lead(vInk).right - lead(arrow).left)
[var body] .font(Font(font as CTFont))
[var body] .padding(.leading, (lead(dInk).right - lead(eye).left) / 2)
[var body] .padding(.trailing, -(lead(dInk).right - lead(eye).left) / 2)
[var body] .frame(maxWidth: .infinity)
[func digitHeight] guard CTFontGetGlyphsForCharacters(font as CTFont, &ch, &g, 1) else { return font.capHeight }
[func digitHeight] return r.maxY > 0 ? r.maxY : font.capHeight
[func iconShift] let digitsCenter = font.ascender - digitHeight(font) / 2 - font.lineHeight / 2
[func pair] HStack(spacing: 0) {
[func pair] Image(uiImage: icon.image).renderingMode(.template).offset(y: dy)
[func pair] .padding(.leading, Self.iconGap + extra - icon.right - ink.left)
[func pair] .lineLimit(1)
[var body] .frame(height: Self.font.lineHeight)
[var body] .padding(.top, Self.insets.top)
[var body] .padding(.bottom, Self.insets.bottom)
[var body] let gap = 8 + (f.lineHeight - f.ascender)
[var body] return (gap - (f.ascender - StoreStatsRow.digitHeight(f)), gap - (f.lineHeight - f.ascender))
[var body] .frame(minHeight: 18)
```

## Файл: Sources/Theme.swift — BandFace: спільні стилі
Статус: 🔒

```
[extension View] if #available(iOS 26, *) { self.buttonStyle(.glassProminent) } else { self.buttonStyle(.borderedProminent) }
[extension View] if #available(iOS 26, *) { self.buttonStyle(.glass) } else { self.buttonStyle(.bordered) }
[var body] VStack(spacing: 4) {
[var body] ZStack(alignment: .leading) {
[var body] .frame(width: max(large ? 12 : 8, geo.size.width * progress))
[var body] .frame(height: large ? 12 : 8)
[var body] Text(text).lineLimit(1)
[var body] Spacer()
[var body] .font(large ? .footnote : .caption2)
```

## Файл: FaceEditor/Editor/Views/ArchivePickerSheet.swift — FaceEditor/Editor/Views/ArchivePickerSheet.swift
Статус: 🔒

```
[var body] VStack(spacing: 0) {
[var body] .font(.subheadline.weight(.semibold))
[var body] .frame(maxWidth: .infinity)
[var body] .frame(height: 36)
[var body] .buttonStyle(.plain)
[var body] .padding(.horizontal, 16)
[var body] .padding(.vertical, 12)
[var body] .navigationBarTitleDisplayMode(.inline)
[func row] HStack(spacing: 14) {
[func row] if let t = thumbs[item.id] { Image(uiImage: t).resizable().scaledToFill() }
[func row] .frame(width: 40, height: 98)
[func row] VStack(alignment: .leading, spacing: 4) {
[func row] Text(verbatim: item.name).font(.body.weight(.semibold)).foregroundStyle(.primary).lineLimit(2)
[func row] .font(.subheadline).foregroundStyle(.secondary)
[func row] Spacer(minLength: 0)
[func row] .font(.title3)
[func row] .padding(.vertical, 4)
[func row] .buttonStyle(.plain)
```

## Файл: Sources/RpkAppsView.swift — Sources/RpkAppsView.swift
Статус: 🔒

```
[var body] core(stroke: false).padding(rim).background(Circle().fill(Color.gray.opacity(0.45)))
[var body] Image(uiImage: image).resizable().interpolation(.high).scaledToFill()
[var body] .frame(width: size, height: size)
[var body] VStack(spacing: gap) {
[var body] HStack(spacing: gap) {
[var body] RoundedRectangle(cornerRadius: cell * 0.25, style: .continuous)
[var body] .fill(Color(white: 0.34)).frame(width: cell, height: cell)
[var body] .frame(width: size, height: size)
[var body] .font(.system(size: 11, weight: .semibold))
[var body] .padding(.horizontal, 7).padding(.vertical, 2.5)
[enum InstallKind] VStack(spacing: 20) {
[enum InstallKind] HStack(spacing: 20) {
[enum InstallKind] info.frame(maxWidth: .infinity, alignment: .leading)
[enum InstallKind] .offset(y: -Self.inkShift)
[enum InstallKind] installActions.frame(height: 40)
[enum InstallKind] .padding(20)
[enum InstallKind] .background(RoundedRectangle(cornerRadius: 26, style: .continuous)
[enum InstallKind] .listRowInsets(EdgeInsets())
[enum InstallKind] return ((body.ascender - body.capHeight) + caption.descender) / 2
[enum InstallKind] return ((title.ascender - title.capHeight) + caption.descender) / 2
[enum InstallKind] HStack(spacing: 10) {
[enum InstallKind] .controlSize(.regular)
[enum InstallKind] HStack(spacing: 18) {
[enum InstallKind] VStack(alignment: .leading, spacing: 2) {
[enum InstallKind] Text(app.name).lineLimit(1)
[enum InstallKind] Text(app.id).font(.caption).foregroundStyle(.secondary).lineLimit(1).truncationMode(.middle)
[enum InstallKind] .offset(y: -Self.listInkShift)
[enum InstallKind] Spacer()
[enum InstallKind] HStack(spacing: 4.3) {
[enum InstallKind] ForEach(0..<3, id: \.self) { _ in Circle().fill(Color.primary).frame(width: 3.5, height: 3.5) }
[enum InstallKind] .frame(width: 36, height: 36)
[enum InstallKind] .listRowInsets(EdgeInsets(top: 15, leading: 20, bottom: 15, trailing: 20))
[var body] .navigationBarTitleDisplayMode(.inline)
[var body] HStack(alignment: .firstTextBaseline, spacing: 8) {
[var body] Text("Застосунки").font(.headline)
[func fileChosen] VStack(alignment: .leading, spacing: 5) {
[func fileChosen] Text(file?.name ?? String(localized: "Файл не вибрано")).font(.title3.bold())
[func fileChosen] .font(.footnote).foregroundStyle(.secondary)
[func fileChosen] Text(message).font(.footnote).foregroundStyle(messageIsError ? Color.errorRed : Color.okGreen)
[func fileChosen] Text("Вже встановлено").font(.footnote).foregroundStyle(.secondary)
[func fileChosen] .font(.caption).foregroundStyle(.secondary)
[func fileChosen] .lineLimit(1)
[func statusLine] HStack(spacing: 6) {
[func statusLine] Image(systemName: symbol).imageScale(.small).frame(width: 14, alignment: .leading)
[func statusLine] .font(.footnote).foregroundStyle(color)
[func rpkButtonText] self.font(.subheadline.weight(.semibold))
[func rpkButtonText] .lineLimit(1)
[func rpkButtonText] .frame(maxWidth: .infinity)
[func rpkButtonText] .padding(.vertical, 4)
```

## Файл: Sources/RpkIconCache.swift — Sources/RpkIconCache.swift
Статус: 🔒

```

```

## Файл: Sources/FaceThumbCache.swift — Sources/FaceThumbCache.swift
Статус: 🔒

```

```

## Файл: FaceEditor/Editor/Views/ImageSource.swift — FaceEditor/Editor/Views/ImageSource.swift
Статус: 🔒

```
[var body] .navigationBarTitleDisplayMode(.inline)
[var body] HStack(spacing: 12) {
[var body] if let thumb { Image(uiImage: thumb).resizable().scaledToFill() } else { Color.black }
[var body] .frame(width: 34, height: 76).clipShape(Capsule())
[var body] VStack(alignment: .leading, spacing: 2) {
[var body] Text(face.displayName).font(.body.weight(.semibold))
[var body] Text(String(format: loc("%d наборів · %d картинок"), sets.count, n)).font(.caption).foregroundStyle(.secondary)
[var body] HStack(spacing: 10) {
[var body] HStack(spacing: 2) {
[var body] Image(uiImage: u).resizable().interpolation(.high).scaledToFit().frame(height: 26)
[var body] .padding(.horizontal, 3).padding(.vertical, 2)
[var body] .frame(width: 110, alignment: .leading)
[var body] .background(CheckerBackground(cornerRadius: 6))
[var body] VStack(alignment: .leading, spacing: 2) {
[var body] Text(title(a)).font(.subheadline.weight(.semibold)).lineLimit(1)
[var body] Text(String(format: loc("%d кадрів · %@"), imgs.count, size(imgs))).font(.caption).foregroundStyle(.secondary)
[var body] .navigationBarTitleDisplayMode(.inline)
[var body] VStack(spacing: 0) {
[var body] LazyVGrid(columns: [GridItem(.adaptive(minimum: 64, maximum: 80), spacing: 8)], spacing: 8) {
[var body] Image(uiImage: u).resizable().interpolation(.high).scaledToFit()
[var body] .padding(6).frame(height: 70).frame(maxWidth: .infinity)
[var body] .background(CheckerBackground(cornerRadius: 8))
[var body] .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(chosen.contains(i) ? Color.accentColor : Color.clear, lineWidth: 2))
[var body] .padding(16)
[var body] VStack(spacing: 8) {
[var body] Text(String(format: loc("Вибрано: %d"), chosen.count)).font(.caption).foregroundStyle(.secondary)
[var body] Text(loc("Додати вибрані")).font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 40)
[var body] .buttonStyle(.borderedProminent).disabled(chosen.isEmpty)
[var body] Text(loc("Взяти весь набір")).font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 40)
[var body] .buttonStyle(.bordered)
[var body] .padding(16)
[var body] .navigationBarTitleDisplayMode(.inline)
```

## Файл: FaceEditor/Editor/Model/GlyphLayout.swift — FaceEditor/Editor/Model/GlyphLayout.swift
Статус: 🔒

```
[func layout] static func layout(_ s: String?, frameWidth: (Int) -> Int, spacing: Int, container: Int, align: Int) -> GlyphLine {
```

## Файл: FaceEditor/Editor/Model/AssetFactory.swift — FaceEditor/Editor/Model/AssetFactory.swift
Статус: 🔒

```
[func font] if !g.font.isEmpty, let uf = FontLibrary.font(g.font, size: size) { return uf }
[func badgeImage] UIBezierPath(roundedRect: CGRect(x: 0, y: 0, width: bw, height: bh), cornerRadius: r).fill()
[func withBadge] UIBezierPath(roundedRect: CGRect(x: 0, y: 0, width: bw, height: bh), cornerRadius: r).fill()
[func textAttrs] if g.tracking != 0 { a[.kern] = CGFloat(g.tracking) }
[func textWidth] return t.isEmpty ? w : w - CGFloat(g.tracking)
[func drawStyled] let line = CTLineCreateWithAttributedString(NSAttributedString(string: text, attributes: [.font: f, .kern: CGFloat(g.tracking)]))
[func drawStyled] let base = CGPoint(x: p.x, y: p.y + f.ascender)
[func strokeOutline] let top = p.y + f.ascender - f.capHeight, bottom = p.y + f.ascender
[func digitFrames] var c = g; c.badge = ""; c.tracking = 0
[func bar] ctx.addPath(UIBezierPath(roundedRect: r, cornerRadius: CGFloat(width) / 2).cgPath); ctx.fillPath()
[func hand] ctx.addPath(UIBezierPath(roundedRect: r, cornerRadius: CGFloat(width) / 2).cgPath); ctx.fillPath()
```

## Файл: FaceEditor/Editor/Model/FaceProject.swift — FaceEditor/Editor/Model/FaceProject.swift
Статус: 🔒

```
[enum Kind] tracking = s.tracking; widthPct = s.widthPct
[enum Kind] tracking = (try? c.decodeIfPresent(Double.self, forKey: .tracking)) ?? 0
```

## Файл: FaceEditor/Tests/GlyphLayoutTests.swift — FaceEditor/Tests/GlyphLayoutTests.swift
Статус: 🔒

```
[func testPercentFollowsDigits] let l = GlyphLayout.layout(s, frameWidth: full, spacing: 0, container: screen, align: 1)
[func testPercentFollowsDigits] XCTAssertLessThan(GlyphLayout.layout("11%", frameWidth: full, spacing: 0, container: screen, align: 1).width,
[func testPercentFollowsDigits] GlyphLayout.layout("88%", frameWidth: full, spacing: 0, container: screen, align: 1).width)
[func testLinesFitAndKeepOrder] let l = GlyphLayout.layout(s, frameWidth: full, spacing: 0, container: screen, align: align)
[func testSpacingBetweenGlyphsOnly] let l = GlyphLayout.layout("42", frameWidth: full, spacing: 3, container: screen, align: 0)
[func testNoDataShowsDash] let d = GlyphLayout.layout(s, frameWidth: full, spacing: 0, container: screen, align: 1)
[func testNoDataShowsDash] let m = GlyphLayout.layout(nil, frameWidth: onlyDigits, spacing: 0, container: screen, align: 1)
[func testMissingSpriteNeverCrashes] let l = GlyphLayout.layout(s, frameWidth: onlyDigits, spacing: 0, container: screen, align: 1)
[func testMissingSpriteNeverCrashes] let none = GlyphLayout.layout("12", frameWidth: { _ in 0 }, spacing: 0, container: screen, align: 1)
[func testBlankKeepsGrid] let a = GlyphLayout.layout(" 8", frameWidth: uniform, spacing: 0, container: screen, align: 0)
[func testBlankKeepsGrid] let b = GlyphLayout.layout("08", frameWidth: uniform, spacing: 0, container: screen, align: 0)
[func testWideLineFlagged] let l = GlyphLayout.layout("1234567890", frameWidth: full, spacing: 0, container: 100, align: 1)
```

## Файл: FaceEditor/Editor/Model/LeftIcon.swift — FaceEditor/Editor/Model/LeftIcon.swift
Статус: 🔒

```

```

## Файл: FaceEditor/Editor/Render/FaceRenderer.swift — FaceEditor/Editor/Render/FaceRenderer.swift
Статус: 🔒

```
[func drawText] let font = Self.font(eff.weight, size: size)
[func drawText] para.lineSpacing = CGFloat(res.int("lineSpace"))
[func drawArcText] let rr = max(1, va == "top" ? r - font.ascender : mid)
[func drawArcText] (String(ch) as NSString).draw(at: CGPoint(x: -(w - kern) / 2, y: -font.ascender), withAttributes: attrs)
```

## Файл: FaceEditor/Editor/Views/BandPickSheet.swift — FaceEditor/Editor/Views/BandPickSheet.swift
Статус: 🔒

```
[var body] .navigationBarTitleDisplayMode(.inline)
[var body] .presentationDetents([.medium])
[var body] .navigationBarTitleDisplayMode(.inline)
[var body] .presentationDetents([.medium])
[func row] Spacer()
```

## Файл: FaceEditor/Editor/Views/ConditionPresetSheet.swift — FaceEditor/Editor/Views/ConditionPresetSheet.swift
Статус: 🔒

```
[var body] VStack(alignment: .leading, spacing: 12) {
[var body] .font(.footnote).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
[var body] HStack(spacing: 8) {
[var body] Text(verbatim: loc(f.0)).font(.subheadline.weight(filter == i ? .semibold : .medium))
[var body] .padding(.horizontal, 14).frame(height: 32)
[var body] .buttonStyle(.plain)
[var body] LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 10), count: 3), spacing: 10) {
[var body] .padding(16)
[var body] .navigationBarTitleDisplayMode(.inline)
[var body] .presentationDetents([.large])
[func tile] VStack(spacing: 6) {
[func tile] Image(systemName: symbol).font(.system(size: 26)).foregroundStyle(Color.accentColor).frame(height: 34)
[func tile] Text(verbatim: title).font(.footnote.weight(.semibold)).multilineTextAlignment(.center).lineLimit(2).minimumScaleFactor(0.8)
[func tile] Text(verbatim: sub).font(.caption2).foregroundStyle(.secondary).multilineTextAlignment(.center).lineLimit(2).minimumScaleFactor(0.8)
[func tile] .frame(maxWidth: .infinity, minHeight: 112, alignment: .top)
[func tile] .padding(.vertical, 10).padding(.horizontal, 4)
[func tile] .background(RoundedRectangle(cornerRadius: 16).fill(Color.editorTile))
[func tile] .buttonStyle(.plain)
[var body] VStack(alignment: .leading, spacing: 10) {
[var body] .font(.subheadline).fixedSize(horizontal: false, vertical: true)
[var body] .frame(maxWidth: .infinity, alignment: .leading)
[var body] .padding(14)
[var body] .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
[var body] sample(rise: false, "15:36").frame(maxWidth: .infinity)
[var body] sample(rise: true, "07:27").frame(maxWidth: .infinity)
[var body] .padding(14)
[var body] .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
[var body] .font(.subheadline).fixedSize(horizontal: false, vertical: true)
[var body] .frame(maxWidth: .infinity, alignment: .leading)
[var body] .padding(14)
[var body] .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
[var body] Text(verbatim: loc("Так не буває: жодне значення не підходить під ці перевірки.")).font(.footnote).foregroundStyle(.orange)
[var body] .padding(16)
[var body] .navigationBarTitleDisplayMode(.inline)
[var body] HStack(spacing: 6) {
[var body] Text(verbatim: WeekDays.short(d)).font(.caption.weight(on ? .semibold : .medium))
[var body] .lineLimit(1).minimumScaleFactor(0.7)
[var body] .frame(maxWidth: .infinity).frame(height: 30)
[var body] .background(RoundedRectangle(cornerRadius: 9).fill(on ? Color.accentColor : Color.editorTile))
[var body] .buttonStyle(.plain)
[func sample] HStack(spacing: 6) {
[func sample] if let cg = SunEvent.icon(rise: rise).cgImage { Image(decorative: cg, scale: 1).resizable().frame(width: 24, height: 24) }
[func sample] Text(verbatim: time).font(.headline).monospacedDigit()
[func section] Text(verbatim: loc(s)).font(.caption.weight(.semibold)).foregroundStyle(.secondary).padding(.top, 4)
[var body] Text(verbatim: title).font(.subheadline)
[var body] Spacer()
[var body] Text(verbatim: format(value)).font(.subheadline).monospacedDigit().foregroundStyle(.secondary)
```

## Файл: FaceEditor/Editor/Views/CustomRuleSheet.swift — FaceEditor/Editor/Views/CustomRuleSheet.swift
Статус: 🔒

```
[func menuRow] Text(verbatim: title).font(.subheadline)
[func menuRow] Spacer()
[func menuRow] Label(name(sel.wrappedValue), systemImage: "chevron.up.chevron.down").labelStyle(.titleAndIcon)
[func menuRow] .font(.subheadline.weight(.semibold))
[func menuRow] .padding(.horizontal, 14).frame(height: 44)
[func menuRow] .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
[func binding] if let h = c.wrappedValue.source.hint { Text(verbatim: h).font(.footnote).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true) }
[func binding] Text(verbatim: loc("Умова")).font(.subheadline)
[func binding] HStack(spacing: 6) {
[func binding] Text(verbatim: RuleOp.title(op)).font(.caption.weight(on ? .semibold : .medium))
[func binding] .lineLimit(1).minimumScaleFactor(0.7)
[func binding] .frame(maxWidth: .infinity).frame(height: 30)
[func binding] .background(RoundedRectangle(cornerRadius: 9).fill(on ? Color.accentColor : Color.editorTile))
[func binding] .buttonStyle(.plain)
[func section] Text(verbatim: s).font(.caption.weight(.semibold)).foregroundStyle(.secondary).padding(.top, 4)
[func trash] Image(systemName: "trash").font(.system(size: 15, weight: .semibold)).foregroundStyle(.red)
[func trash] .frame(width: 36, height: 36).background(Circle().fill(Color.editorTile))
[func trash] .buttonStyle(.plain)
[func pill] Text(verbatim: title).font(.footnote.weight(.semibold)).lineLimit(1).minimumScaleFactor(0.7)
[func pill] .frame(maxWidth: .infinity).frame(height: 40)
[func pill] .buttonStyle(.plain)
[func pill] Text(verbatim: String(format: loc("Варіант %d"), number)).font(.title3.weight(.bold))
[func pill] Spacer()
[func pill] Spacer()
[var body] VStack(alignment: .leading, spacing: 10) {
[var body] HStack(spacing: 8) {
[var body] .padding(.top, 4)
[var body] VStack(alignment: .leading, spacing: 4) {
[var body] if i > 0 { Text(verbatim: loc("або")).font(.subheadline.weight(.semibold)).foregroundStyle(Color.accentColor) }
[var body] Text(verbatim: ConditionalElement.sentence(leaves: g.leaves)).font(.subheadline)
[var body] .frame(maxWidth: .infinity, alignment: .leading)
[var body] .padding(14)
[var body] .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
[var body] if !r.isPossible { Text(verbatim: loc("Так не буває: жодне значення не підходить під ці перевірки.")).font(.footnote).foregroundStyle(.orange) }
[var body] .padding(16)
[var body] .navigationBarTitleDisplayMode(.inline)
```

## Файл: FaceEditor/Editor/Views/CondVariantPane.swift — FaceEditor/Editor/Views/CondVariantPane.swift
Статус: 🔒

```
[var body] VStack(alignment: .leading, spacing: 10) {
[var body] HStack(alignment: .center) {
[var body] VStack(alignment: .leading, spacing: 2) {
[var body] Text(verbatim: preset?.title ?? loc("Свої правила")).font(.body.weight(.semibold))
[var body] .font(.caption).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
[var body] Spacer(minLength: 8)
[var body] if !rt.viewOnly { Button(loc("Змінити")) { showRule = true }.font(.subheadline.weight(.semibold)) }
[var body] .padding(.horizontal, 14).padding(.vertical, 10)
[var body] .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
[var body] Text(verbatim: loc("ЩО ПОКАЗУВАТИ")).font(.caption.weight(.semibold)).foregroundStyle(.secondary).padding(.top, 4)
[var body] HStack(spacing: 8) {
[var body] .font(.footnote).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
[func pill] Text(verbatim: loc(title)).font(.subheadline.weight(.semibold)).lineLimit(1).minimumScaleFactor(0.7)
[func pill] .frame(maxWidth: .infinity).frame(height: 40)
[func pill] .buttonStyle(.plain)
[func set] Text("Натискання відкриває").font(.subheadline)
[func set] Spacer()
[func set] Text(verbatim: title(current)).font(.subheadline.weight(.semibold))
[func set] .padding(.horizontal, 14).frame(height: 44)
[func set] .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
[var body] VStack(alignment: .leading, spacing: 10) {
[var body] Text("Назва").font(.subheadline)
[var body] Spacer()
[var body] Text(verbatim: w.string("widgetName") ?? loc("Віджет")).font(.subheadline).foregroundStyle(.primary).lineLimit(1)
[var body] .buttonStyle(.plain)
[var body] .padding(.horizontal, 14).frame(height: 44)
[var body] .background(RoundedRectangle(cornerRadius: 10).fill(Color.editorTile))
[var body] Text(verbatim: loc("СКЛАД ВАРІАНТА") + " · \(items.count)").font(.caption.weight(.semibold)).foregroundStyle(.secondary).padding(.top, 4)
[var body] Text(verbatim: loc("Порожньо. Додайте позначку, текст чи будь-який елемент.")).font(.footnote).foregroundStyle(.secondary)
[var body] HStack(spacing: 8) {
[var body] Text("Розташування").font(.subheadline)
[var body] Text("Вирівнювання").font(.subheadline)
[func pill] Text(verbatim: title).font(.subheadline.weight(.semibold)).lineLimit(1).minimumScaleFactor(0.7)
[func pill] .frame(maxWidth: .infinity).frame(height: 40)
```

## Файл: FaceEditor/Editor/Model/CustomRule.swift — FaceEditor/Editor/Model/CustomRule.swift
Статус: 🔒

```

```

## Файл: FaceEditor/Editor/Model/ConditionalElement.swift — FaceEditor/Editor/Model/ConditionalElement.swift
Статус: 🔒

```

```

## Файл: FaceEditor/Editor/Localization.swift — FaceEditor/Editor/Localization.swift
Статус: 🔒

```

```
