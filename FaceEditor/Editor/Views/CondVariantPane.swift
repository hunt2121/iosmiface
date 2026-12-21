// SPDX-License-Identifier: MIT
// «Змінюється сам» (BETA): відкритий варіант умови. «Завантажити позначку» і «Текст», далі склад варіанта.
// Окремий файл: видалення функції = видалити файл і гілку condVariant у WidgetPane.swift.

import SwiftUI
import FaceCompiler

struct CondVariantPane: View {
    @ObservedObject var project: FaceProject
    let widget: XNode
    @State private var showMark = false
    @Environment(\.inputBar) private var bar

    var body: some View {
        let items = widget.all("Item").filter { !ConditionalElement.isPlaceholder($0) }
        VStack(alignment: .leading, spacing: 10) {
            Text(verbatim: loc("ДОДАТИ У ВАРІАНТ")).font(.caption.weight(.semibold)).foregroundStyle(.secondary)
            Button { showMark = true } label: {
                Text(verbatim: loc("Завантажити позначку")).font(.body.weight(.semibold)).foregroundStyle(.white)
                    .frame(maxWidth: .infinity).frame(height: 44)
                    .background(RoundedRectangle(cornerRadius: 12).fill(Color.accentColor))
            }
            .buttonStyle(.plain)
            Button {
                bar?.begin(loc("Текст"), "") { t in project.edit { ConditionalElement.addText($0, widget, t) } }
            } label: {
                Text(verbatim: loc("Текст")).font(.body.weight(.semibold))
                    .frame(maxWidth: .infinity).frame(height: 44)
                    .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
            }
            .buttonStyle(.plain)
            if items.isEmpty {
                Text(verbatim: loc("Порожньо. Завантажте позначку або додайте текст.")).font(.footnote).foregroundStyle(.secondary)
            } else {
                Text(verbatim: loc("СКЛАД ВАРІАНТА") + " · \(items.count)").font(.caption.weight(.semibold)).foregroundStyle(.secondary).padding(.top, 4)
                ForEach(Array(items.enumerated()), id: \.offset) { _, it in
                    HStack(spacing: 12) {
                        ResourceThumb(project: project, res: project.resource(ref: it.string("ref")))
                        Text(verbatim: loc("Позначка")).font(.body)
                        Spacer(minLength: 0)
                        Button(role: .destructive) { project.edit { ConditionalElement.removeItem($0, widget, it) } } label: {
                            Image(systemName: "trash").frame(width: 32, height: 32)
                        }
                    }
                    .padding(.horizontal, 12).frame(height: 56)
                    .background(RoundedRectangle(cornerRadius: 12).fill(Color.editorTile))
                }
            }
            Text(verbatim: loc("Позначка стає звичайною картинкою варіанта."))
                .font(.footnote).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
        }
        .imageSource(isPresented: $showMark, maxCount: 1, current: project) { imgs in
            guard let u = imgs.first else { return }
            let img = AssetFactory.fromUIImage(u, maxSide: 120)
            project.edit { ConditionalElement.addMark($0, widget, img) }
        }
    }
}
