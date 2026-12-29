// SPDX-License-Identifier: LicenseRef-BandFace
// Звідки взяти картинку для редактора: Фото, Файли або інший циферблат редактора (набір чи окрема картинка).
// Результат — UIImage без змін розміру: стискання немає, перевірка ліміту — у того, хто бере картинки.

import SwiftUI
import PhotosUI
import UIKit
import FaceCompiler

// MARK: Інші циферблати редактора (для вибору джерела)

private struct OtherFacesKey: EnvironmentKey { static let defaultValue: [FaceProject] = [] }

extension EnvironmentValues {
    /// Циферблати редактора, з яких можна взяти картинки
    var otherFaces: [FaceProject] {
        get { self[OtherFacesKey.self] }
        set { self[OtherFacesKey.self] = newValue }
    }
}

// MARK: Вибір джерела

struct ImageSourceModifier: ViewModifier {
    @Binding var isPresented: Bool
    var maxCount: Int
    var current: FaceProject?
    /// Інший заголовок вікна та «Повернути типовий значок» (значки погоди)
    var title: String? = nil
    var revert: (() -> Void)? = nil
    var onImages: ([UIImage]) -> Void
    @Environment(\.otherFaces) private var faces
    @State private var askSource = false
    @State private var showPhotos = false
    @State private var photos: [PhotosPickerItem] = []
    @State private var showFace = false

    private var others: [FaceProject] { faces.filter { $0 !== current } }

    func body(content: Content) -> some View {
        content
            .onChange(of: isPresented) { on in
                guard on else { return }
                isPresented = false
                askSource = true
            }
            .confirmationDialog(title ?? loc("Звідки взяти картинку?"), isPresented: $askSource, titleVisibility: .visible) {
                Button(loc("З Фото")) { showPhotos = true }
                Button(loc("З Файлів")) {
                    FilesPicker.pickImages { urls in
                        let imgs = urls.prefix(maxCount).compactMap { u in (try? Data(contentsOf: u)).flatMap { UIImage(data: $0) } }
                        if !imgs.isEmpty { onImages(imgs) }
                    }
                }
                if !others.isEmpty { Button(loc("З іншого циферблата")) { showFace = true } }
                if let revert { Button(loc("Повернути типовий значок")) { revert() } }
                Button(loc("Скасувати"), role: .cancel) {}
            }
            .photosPicker(isPresented: $showPhotos, selection: $photos, maxSelectionCount: max(1, maxCount), matching: .images)
            .onChange(of: photos) { items in
                guard !items.isEmpty else { return }
                photos = []
                Task { @MainActor in
                    var imgs: [UIImage] = []
                    for it in items {
                        if let d = try? await it.loadTransferable(type: Data.self), let img = UIImage(data: d) { imgs.append(img) }
                    }
                    if !imgs.isEmpty { onImages(imgs) }
                }
            }
            .sheet(isPresented: $showFace) {
                FaceImagePickerSheet(faces: others, multi: maxCount > 1) { imgs in
                    if !imgs.isEmpty { onImages(Array(imgs.prefix(max(1, maxCount)))) }
                }
            }
    }
}

extension View {
    /// Питає, звідки взяти картинки (Фото, Файли, інший циферблат), і віддає їх як UIImage
    func imageSource(isPresented: Binding<Bool>, maxCount: Int = 1, current: FaceProject? = nil, title: String? = nil, revert: (() -> Void)? = nil, onImages: @escaping ([UIImage]) -> Void) -> some View {
        modifier(ImageSourceModifier(isPresented: isPresented, maxCount: maxCount, current: current, title: title, revert: revert, onImages: onImages))
    }
}

// MARK: Інший циферблат → набір → картинки

struct FaceImagePickerSheet: View {
    let faces: [FaceProject]
    let multi: Bool
    let onPick: ([UIImage]) -> Void
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        NavigationStack {
            List(faces, id: \.id) { f in
                NavigationLink {
                    FaceSetsList(face: f, multi: multi) { imgs in onPick(imgs); dismiss() }
                } label: {
                    FaceRow(face: f)
                }
            }
            .navigationTitle(loc("Мої циферблати"))
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button(loc("Скасувати")) { dismiss() } } }
        }
    }
}

private struct FaceRow: View {
    let face: FaceProject
    @State private var thumb: UIImage?

    var body: some View {
        let sets = ImageSets.all(face)
        let n = sets.reduce(0) { $0 + ImageSets.count($1) }
        HStack(spacing: 12) {
            Group {
                if let thumb { Image(uiImage: thumb).resizable().scaledToFill() } else { Color.black }
            }
            .frame(width: 34, height: 76).clipShape(Capsule())
            VStack(alignment: .leading, spacing: 2) {
                Text(face.displayName).font(.body.weight(.semibold))
                Text(String(format: loc("%d наборів · %d картинок"), sets.count, n)).font(.caption).foregroundStyle(.secondary)
            }
        }
        .task {
            let f = face
            thumb = await f.onSnapshot(priority: .userInitiated) { FacePreviews.thumbnail($0) }
        }
    }
}

private struct FaceSetsList: View {
    let face: FaceProject
    let multi: Bool
    let onPick: ([UIImage]) -> Void

    var body: some View {
        let sets = ImageSets.all(face)
        List {
            if sets.isEmpty {
                Text(loc("У цьому циферблаті немає наборів картинок.")).foregroundStyle(.secondary)
            }
            ForEach(Array(sets.enumerated()), id: \.offset) { _, a in
                let imgs = FaceSetImages.of(face, a)
                NavigationLink {
                    FaceSetImagesGrid(title: title(a), images: imgs, multi: multi, onPick: onPick)
                } label: {
                    HStack(spacing: 10) {
                        HStack(spacing: 2) {
                            ForEach(Array(imgs.prefix(4).enumerated()), id: \.offset) { _, u in
                                Image(uiImage: u).resizable().interpolation(.high).scaledToFit().frame(height: 26)
                            }
                        }
                        .padding(.horizontal, 3).padding(.vertical, 2)
                        .frame(width: 110, alignment: .leading)
                        .background(CheckerBackground(cornerRadius: 6))
                        .clipped()
                        VStack(alignment: .leading, spacing: 2) {
                            Text(title(a)).font(.subheadline.weight(.semibold)).lineLimit(1)
                            Text(String(format: loc("%d кадрів · %@"), imgs.count, size(imgs))).font(.caption).foregroundStyle(.secondary)
                        }
                    }
                }
            }
        }
        .navigationTitle(face.displayName)
        .navigationBarTitleDisplayMode(.inline)
    }

    private func title(_ a: XNode) -> String {
        let who = ImageSets.usersTitle(face, a)
        return who.isEmpty ? (a.string("name") ?? "") : who
    }

    private func size(_ imgs: [UIImage]) -> String {
        guard let u = imgs.first else { return "" }
        return "\(Int(u.size.width * u.scale))×\(Int(u.size.height * u.scale))"
    }
}

private enum FaceSetImages {
    static func of(_ p: FaceProject, _ arr: XNode) -> [UIImage] {
        arr.all("Image").compactMap { $0.string("src").flatMap { ProjectImages.uiImage(p, $0) } }
    }
}

private struct FaceSetImagesGrid: View {
    let title: String
    let images: [UIImage]
    let multi: Bool
    let onPick: ([UIImage]) -> Void
    @State private var chosen: Set<Int> = []

    var body: some View {
        VStack(spacing: 0) {
            ScrollView {
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 64, maximum: 80), spacing: 8)], spacing: 8) {
                    ForEach(Array(images.enumerated()), id: \.offset) { i, u in
                        Image(uiImage: u).resizable().interpolation(.high).scaledToFit()
                            .padding(6).frame(height: 70).frame(maxWidth: .infinity)
                            .background(CheckerBackground(cornerRadius: 8))
                            .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(chosen.contains(i) ? Color.accentColor : Color.clear, lineWidth: 2))
                            .onTapGesture {
                                if multi { if chosen.contains(i) { chosen.remove(i) } else { chosen.insert(i) } }
                                else { onPick([u]) }
                            }
                    }
                }
                .padding(16)
            }
            if multi {
                VStack(spacing: 8) {
                    Text(String(format: loc("Вибрано: %d"), chosen.count)).font(.caption).foregroundStyle(.secondary)
                    Button { onPick(chosen.sorted().map { images[$0] }) } label: {
                        Text(loc("Додати вибрані")).font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 40)
                    }
                    .buttonStyle(.borderedProminent).disabled(chosen.isEmpty)
                    Button { onPick(images) } label: {
                        Text(loc("Взяти весь набір")).font(.subheadline.weight(.semibold)).frame(maxWidth: .infinity).frame(height: 40)
                    }
                    .buttonStyle(.bordered)
                }
                .padding(16)
            }
        }
        .navigationTitle(title)
        .navigationBarTitleDisplayMode(.inline)
    }
}
