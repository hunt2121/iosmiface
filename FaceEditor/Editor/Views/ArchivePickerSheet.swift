// SPDX-License-Identifier: LicenseRef-BandFace
// Вибір циферблата(ів) з архіву: на «Головній» рівно один («Вибрати»), у «Редакторі» кілька («Додати в редактор»).

import SwiftUI

struct ArchivePick: Identifiable {
    let id = UUID()
    let name: String
    let items: [ArchiveFaces.Item]
}

struct ArchivePickerSheet: View {
    let pick: ArchivePick
    let multi: Bool
    let confirmTitle: String
    let onConfirm: ([ArchiveFaces.Item]) -> Void
    @Environment(\.dismiss) private var dismiss
    @State private var selected: Set<UUID> = []
    @State private var thumbs: [UUID: UIImage] = [:]

    var body: some View {
        NavigationStack {
            VStack(spacing: 0) {
                List {
                    Section {
                        ForEach(pick.items) { item in row(item) }
                    } header: {
                        Text(String(format: loc("В архіві %@ знайдено файлів: %d. %@"), pick.name, pick.items.count,
                                    multi ? loc("Виберіть, скільки додати") : loc("Виберіть один")))
                            .textCase(nil)
                    }
                }
                Button {
                    onConfirm(pick.items.filter { selected.contains($0.id) })
                    dismiss()
                } label: {
                    Text(confirmTitle)
                        .font(.subheadline.weight(.semibold))
                        .frame(maxWidth: .infinity)
                        .frame(height: 36)
                        .foregroundStyle(.white)
                        .background(Capsule().fill(Color.accentColor))
                        .capsuleGlass(tint: Color.accentColor)
                }
                .buttonStyle(.plain)
                .disabled(selected.isEmpty)
                .opacity(selected.isEmpty ? 0.5 : 1)
                .padding(.horizontal, 16)
                .padding(.vertical, 12)
            }
            .navigationTitle(multi ? loc("Додати в редактор") : loc("Вибрати циферблат"))
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Скасувати") { dismiss() } }
                if multi {
                    ToolbarItem(placement: .primaryAction) {
                        let all = selected.count == pick.items.count
                        Button(all ? "Зняти все" : "Вибрати все") {
                            selected = all ? [] : Set(pick.items.map(\.id))
                        }
                    }
                }
            }
        }
        .task {
            if !multi, let first = pick.items.first { selected = [first.id] }
            for item in pick.items {
                let data = item.data
                let img = await Task.detached(priority: .userInitiated) { FacePreviews.get(for: data)?.main }.value
                if let img { thumbs[item.id] = img }
            }
        }
    }

    private func row(_ item: ArchiveFaces.Item) -> some View {
        let on = selected.contains(item.id)
        return Button {
            if multi { if on { selected.remove(item.id) } else { selected.insert(item.id) } }
            else { selected = [item.id] }
        } label: {
            HStack(spacing: 14) {
                ZStack {
                    Color.black
                    if let t = thumbs[item.id] { Image(uiImage: t).resizable().scaledToFill() }
                }
                .frame(width: 40, height: 98)
                .faceCapsule()
                VStack(alignment: .leading, spacing: 4) {
                    Text(verbatim: item.name).font(.body.weight(.semibold)).foregroundStyle(.primary).lineLimit(2)
                    Text(verbatim: ByteCountFormatter.string(fromByteCount: Int64(item.size), countStyle: .file) + " · ID " + item.faceID)
                        .font(.subheadline).foregroundStyle(.secondary)
                }
                Spacer(minLength: 0)
                Image(systemName: multi ? (on ? "checkmark.square.fill" : "square") : (on ? "largecircle.fill.circle" : "circle"))
                    .font(.title3)
                    .foregroundStyle(on ? Color.accentColor : Color.secondary)
            }
            .padding(.vertical, 4)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
    }
}
