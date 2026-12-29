// SPDX-License-Identifier: LicenseRef-BandFace
// Кольори циферблата: список кольорів (перший — основний вигляд), показ варіанта на полотні,
// зміна, додавання й видалення кольорів. Які елементи змінюють колір — вирішується в інспекторі елемента.

import SwiftUI
import FaceCompiler

struct ColorVariantsPanel: View {
    @ObservedObject var project: FaceProject
    /// Варіант, який зараз показує полотно
    @Binding var variant: Int
    /// Стиль, кольори якого редагуються (тема стилю)
    @State private var style: Int? = nil

    /// Кольори, що пропонуються для нового варіанта (перший ще не використаний)
    private static let palette = ["#FF9500", "#30B455", "#0A84FF", "#FF375F", "#BF5AF2", "#FFD60A",
                                  "#64D2FF", "#FF453A", "#AC8E68", "#8E8E93"]

    private var curStyle: Int {
        if let s = style, project.styleThemes.contains(s) { return s }
        return project.styleThemes.first ?? 0
    }
    /// Кольори вибраного стилю
    private var colors: [String] { ColorVariants.colors(project, style: curStyle) }
    private var allColors: [String] { ColorVariants.colors(project) }
    /// Новий колір: з палітри, якого ще немає в циферблаті; далі — колір іншого стилю, якого немає в цьому; інакше — новий відтінок
    private var newColor: String {
        // таблиця повна — лише повтор кольору, який уже є в циферблаті (в іншому стилі)
        if allColors.count >= ColorVariants.maxTotal { return allColors.first { !colors.contains($0) } ?? "#FFFFFF" }
        if let c = Self.palette.first(where: { !allColors.contains($0) }) { return c }
        if let c = allColors.first(where: { !colors.contains($0) }) { return c }
        let h = Double((allColors.count * 47) % 360) / 360
        let ui = UIColor(hue: h, saturation: 0.8, brightness: 1, alpha: 1)
        var r: CGFloat = 0, g: CGFloat = 0, b: CGFloat = 0, a: CGFloat = 0
        ui.getRed(&r, green: &g, blue: &b, alpha: &a)
        return String(format: "#%02X%02X%02X", Int((r * 255).rounded()), Int((g * 255).rounded()), Int((b * 255).rounded()))
    }
    private var enabled: Bool { ColorVariants.isEnabled(project) }

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("Кольори циферблата").font(.headline)
            if !enabled {
                Text("На браслеті можна буде вибрати колір циферблата. Для кожного елемента окремо вмикається, чи змінюється він разом із кольором.")
                    .font(.footnote).foregroundStyle(.secondary)
                Button {
                    let base = firstGeneratorColor ?? "#FFFFFF"
                    let next = Self.palette.first { $0 != base } ?? "#FF9500"
                    project.edit { ColorVariants.enable($0, base: base, first: next) }
                    variant = 0
                } label: {
                    Label("Додати кольорові варіанти", systemImage: "paintpalette")
                        .font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 44)
                        .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
                }
                .buttonStyle(.plain)
            } else {
                if project.styleThemes.count > 1 {
                    // стилів може бути багато: системне меню зі списком (галочка — поточний), капсула як решта кнопок редактора
                    HStack {
                        Menu {
                            Picker("", selection: Binding(get: { curStyle }, set: { n in
                                // колір на полотні лишається, якщо він є в новому стилі, інакше — основний
                                let cur = allColors.indices.contains(variant) ? allColors[variant] : nil
                                style = n
                                if variant > 0, let c = cur, !ColorVariants.colors(project, style: n).contains(c) { variant = 0 }
                            })) {
                                ForEach(project.styleThemes, id: \.self) { Text(project.styleTitle($0)).tag($0) }
                            }
                        } label: {
                            HStack(spacing: 8) {
                                Text(project.styleTitle(curStyle))
                                Image(systemName: "chevron.up.chevron.down").font(.system(size: 12, weight: .semibold))
                            }
                            .font(.subheadline.weight(.medium)).foregroundStyle(.primary)
                            .padding(.horizontal, 16).frame(height: 40)
                            .background(Capsule().fill(Color.editorTile))
                        }
                        Spacer(minLength: 0)
                    }
                }
                // як у Windows: кожен колір — рядок; квадратик (дотик — палітра) і поле з кодом, дотик по назві — показати на полотні
                ForEach(Array(colors.enumerated()), id: \.offset) { i, c in
                    HStack(spacing: 8) {
                        Button { variant = allColors.firstIndex(of: c) ?? 0 } label: {
                            let on = (allColors.firstIndex(of: c) ?? 0) == variant
                            Image(systemName: on ? "eye.fill" : "eye").font(.system(size: 14))
                                .foregroundStyle(on ? Color.accentColor : Color.secondary).frame(width: 26)
                        }
                        .buttonStyle(.plain)
                        .accessibilityLabel(Text("Показати на полотні"))
                        if i == 0 {
                            // основний колір — лише для перегляду: це вигляд «як намальовано», змінювати його немає чого
                            HStack(spacing: 10) {
                                Text("Основний колір").font(.subheadline).lineLimit(2)
                                Spacer(minLength: 6)
                                RoundedRectangle(cornerRadius: 8).fill(Color(AssetFactory.color(c)))
                                    .frame(width: 32, height: 32)
                                    .overlay(RoundedRectangle(cornerRadius: 8).stroke(Color.primary.opacity(0.25), lineWidth: 1))
                                Text(verbatim: c).font(.system(.subheadline, design: .monospaced)).foregroundStyle(.secondary)
                                    .frame(width: 96, alignment: .leading).neverMirrored().padding(.horizontal, 8).frame(height: 34)
                            }
                        } else {
                            ColorRow(title: String(format: loc("Колір %d"), i), hex: c) { h in setColor(i, h) }
                        }
                        if i > 0 {
                            Button(role: .destructive) {
                                var list = colors
                                list.remove(at: i)
                                let st = curStyle
                                project.edit { ColorVariants.setColors($0, style: st, list) }
                                variant = min(variant, allColors.count - 1)
                            } label: { Image(systemName: "trash").font(.system(size: 14)) }
                            .buttonStyle(.plain).foregroundStyle(.red)
                            .accessibilityLabel(Text("Видалити цей колір"))
                        } else {
                            Color.clear.frame(width: 14)
                        }
                    }
                }
                if colors.count < ColorVariants.maxColors {
                    Button {
                        let next = newColor
                        let list = colors + [next]
                        let st = curStyle
                        project.edit { ColorVariants.setColors($0, style: st, list) }
                        variant = allColors.firstIndex(of: next) ?? 0
                    } label: {
                        Label("Додати колір", systemImage: "plus").font(.subheadline.weight(.semibold))
                    }
                    .buttonStyle(.plain)
                    .foregroundStyle(Color.accentColor)
                    if allColors.count >= ColorVariants.maxTotal {
                        Text("Досягнуто 32 різні кольори. Можна повторювати вже наявні")
                            .font(.footnote).foregroundStyle(.secondary)
                    }
                }
                Text("Основний — вигляд, як намальовано; він показується у виборі кольору на браслеті. Око — показати колір на полотні.")
                    .font(.footnote).foregroundStyle(.secondary)
                Text("Елементам, які мають змінювати колір, увімкніть «Змінюється з кольором циферблата» на вкладці «Колір».")
                    .font(.footnote).foregroundStyle(.secondary)
                Button(role: .destructive) {
                    project.edit { ColorVariants.disable($0) }
                    variant = 0
                } label: {
                    Text("Вимкнути кольорові варіанти").font(.subheadline)
                }
                .buttonStyle(.plain)
                .foregroundStyle(.red)
            }
        }
        .onChange(of: allColors.count) { n in if variant >= n { variant = max(0, n - 1) } }
    }

    private func setColor(_ i: Int, _ hex: String) {
        var list = colors
        guard list.indices.contains(i), !list.contains(ColorVariants.normalize(hex)) else { return }
        list[i] = hex
        let st = curStyle
        // таблиця повна й такого кольору в циферблаті ще нема — не приймаємо (рядок лишається як був)
        guard ColorVariants.accepts(project, style: st, list) else { return }
        project.edit { ColorVariants.setColors($0, style: st, list) }
    }

    /// Колір першого елемента, намальованого редактором (зазвичай колір цифр) — як основний
    private var firstGeneratorColor: String? {
        for l in project.layouts(0) {
            if let n = project.resource(ref: l.string("ref"))?.string("name"), let g = project.meta.generators[n],
               g.kind != .image, g.kind != .frames { return ColorVariants.normalize(g.color) }
        }
        return nil
    }
}
