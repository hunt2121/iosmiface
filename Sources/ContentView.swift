import SwiftUI
import UIKit
import UniformTypeIdentifiers
import BandFaceKit

struct ContentView: View {
    enum Tab: Hashable { case faces, store, editor, settings }
    enum SettingsRoute: Hashable { case key, log }

    @EnvironmentObject var ble: BLEManager

    @State private var authKey: String = KeychainStore.load(account: "authKey") ?? ""
    @State private var showImporter = false
    @State private var importingFolder = false
    @State private var foundDevices: [MiFitnessKey.Device] = []
    @State private var keyStatus: String?
    @State private var keyStatusIsError = false
    @State private var showKeyHelp = false
    @State private var tab: Tab = .faces
    @State private var settingsPath: [SettingsRoute] = []
    @AppStorage("appTheme") private var appTheme = "system"
    // Магазин
    /// Каталог з сервера (або останній збережений, поки немає мережі)
    @State private var storeCatalog: RemoteCatalog? = StoreServer.cachedCatalog(band: { let b = UserDefaults.standard.integer(forKey: "lastBand"); return b > 0 ? b : nil }())
    /// Остання відома модель Smart Band (0 — ще не підключали)
    @AppStorage("lastBand") private var lastBand = 0
    @State private var storeFaces: [StoreFace] = []
    /// Варіанти, вибрані вручну на сторінці циферблата (запис: варіант). Лише до закриття застосунку: головна — мова телефона
    @State private var variantOverrides: [String: String] = [:]
    @State private var installingID: String?
    /// Встановлення з вкладки «Редактор» — прогрес під карткою циферблата
    @StateObject private var editorInstall = EditorInstallStatus()
    /// Покупки платних циферблатів (App Store)
    @StateObject private var purchases = StorePurchases()
    @State private var syncing = false
    @State private var archivePick: ArchivePick?
    /// Архів відкрито з іншого застосунку: після вибору питаємо, що робити з циферблатом
    @State private var archiveExternal = false
    /// Дані браслета (батарея, циферблати) прочитано в цьому запуску застосунку
    @State private var launchSynced = false
    @State private var lastSync = Date.distantPast
    /// ID циферблата, який зараз на екрані браслета (з останньої перевірки)
    @State private var activeFaceID: String?
    /// Те саме, але підтверджене браслетом: сюди повертаємо позначку, якщо перемкнути не вдалося
    @State private var confirmedFaceID: String?
    /// Лічильник дій з браслетом: список, прочитаний до дії, після неї вже застарілий
    @State private var bandActions = 0
    /// Циферблати на браслеті не з магазину (з останньої перевірки)
    @State private var otherFaces: [BandFace] = []
    /// Стан батареї браслета (з останньої перевірки)
    @State private var bandInfo = BandInfo()
    @AppStorage("installedFaceVersions") private var installedRaw = ""
    /// ID циферблатів, встановлених нашим застосунком не з магазину (з Головної чи редактора): у меню підпис «BandFace»
    @AppStorage("ownInstalledFaceIDs") private var ownInstalledRaw = ""
    @State private var storeAlert: String?
    @State private var storeAlertGoTo: Tab?
    @State private var storeAlertOpensKey = false
    /// Сторінка циферблата магазину, яку просять відкрити з меню «Встановлені» на Головній
    @State private var storeOpenKey: String?
    /// Меню «Встановлені»: циферблат, який просять видалити (підтвердження), і помилка дії
    @State private var menuDelete: BandFace?
    @State private var menuError: String?
    /// Результат «Відновити покупки»
    @State private var restoreMessage: String?
    @State private var face: FaceFile?
    @State private var fileName: String?
    @State private var progress: Double = 0
    @State private var progressText = ""
    @State private var busy = false
    @State private var message: String?
    @State private var messageIsError = false
    @State private var filePreview: UIImage?
    /// Анімоване превʼю вибраного файла (GIF), якщо циферблат анімований
    @State private var fileAnimation: Data?
    /// Стилі й кольори вибраного файла (nil — вибирати нічого) і вибране для превʼю
    @State private var fileLooks: FacePreviews.Looks?
    @State private var lookStyle = 0
    @State private var lookColor = 0
    /// Превʼю вибраного стилю й кольору; nil — основний вигляд (картинка й анімація файла)
    @State private var lookImage: UIImage?
    /// Показ на браслеті: вигляд, вибраний на картці, і основний вигляд файла
    @StateObject private var bandPreview = BandPreview()
    @State private var bandLook: BandLook?
    @State private var bandMainLook: BandLook?
    /// Головну прокручено: напис на кнопці «Превʼю» ховається, щоб зменшена назва екрана стояла по центру
    @State private var homeScrolled = false
    private struct BandLook { let id: String; let image: UIImage }
    /// Що покаже кнопка «Превʼю». Встановлений циферблат на браслеті й так є: для нього вона недоступна
    private var homeLook: BandLook? {
        guard let face, !editorInstall.onBand.contains(face.id) else { return nil }
        return bandLook
    }
    // Редактор циферблатів
    @StateObject private var editorStore = ProjectStore(deferLoad: true)
    /// Циферблат, відкритий у редакторі
    @State private var editorProject: FaceProject?
    /// Файл циферблата, відкритий у BandFace з «Файлів», AirDrop чи «Поділитися»
    @State private var openedFile: OpenedFace?

    struct OpenedFace: Identifiable {
        let id = UUID()
        let data: Data
        let name: String
        let face: FaceFile
    }
    @AppStorage("verboseLog") private var verboseLog = false
    @AppStorage("betaFeatures") private var betaFeatures = false
    @Environment(\.scenePhase) private var scenePhase

    private var keyValid: Bool {
        Hex.decode(authKey)?.count == 16
    }

    private var canOperate: Bool {
        keyValid && ble.connectedID != nil && ble.servicesReady && !busy
    }

    private static var buildNumber: String {
        Bundle.main.object(forInfoDictionaryKey: "CFBundleVersion") as? String ?? "?"
    }

    private static var versionString: String {
        Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "?"
    }

    var body: some View {
        TabView(selection: $tab) {
            facesTab
                .tabItem { Label("Головна", image: "TabWatch") }
                .tag(Tab.faces)

            StoreView(faces: storeFaces,
                      installed: InstalledFaces.parse(installedRaw),
                      installingID: installingID,
                      busy: busy,
                      progress: progress,
                      progressText: progressText,
                      onInstall: { storeInstall($0) },
                      onRefresh: {
                          await refreshCatalog()
                          await syncDeviceFaces(force: true)
                      },
                      activeID: activeFaceID,
                      onActivate: { await bandFaceAction($0, delete: false) },
                      onDelete: { await bandFaceAction($0, delete: true) },
                      openKey: storeOpenKey,
                      onOpened: { storeOpenKey = nil },
                      onEdit: { editCopy($0) },
                      onVariant: { item, key in chooseVariant(item, key) },
                      categories: storeCatalog?.categories.map { ($0.key, StoreVariants.text($0.name, variant: nil)) } ?? [])
                .equatable()
                .tabItem { Label("Магазин", image: "TabStore") }
                .tag(Tab.store)

            ProjectsView(store: editorStore, editing: $editorProject, title: "Редактор")
                .tabItem { Label("Редактор", image: "TabEditor") }
                .tag(Tab.editor)

            settingsTab
                .tabItem { Label("Ще", image: "TabSettings") }
                // Ключа немає — на іконці червоний знак «!»
                .badge(keyValid ? nil : Text("!"))
                .tag(Tab.settings)
        }
        // Редактор збирає .bin і передає сюди: встановлення йде звичним шляхом вкладки «Циферблати»
        .environment(\.faceInstall, FaceInstallAction(status: editorInstall, run: { data, name in installFromEditor(data, name: name) },
                                                                refresh: { await syncDeviceFaces(force: true) }, band: connectedModel,
                                                                preview: bandPreview))
        .environmentObject(bandPreview)
        .preferredColorScheme(appTheme == "light" ? .light : (appTheme == "dark" ? .dark : nil))
        .onChange(of: tab) { newTab in
            if newTab != .settings { Task { await syncDeviceFaces() } }
            bandPreview.off(.home)
            bandPreview.off(.store)
        }
        // Головна: інший стиль чи колір — браслет одразу показує новий вигляд; циферблата вже немає чи він встановлений — кнопка вимикається
        .onChange(of: homeLook?.id) { _ in
            if let homeLook { bandPreview.update(.home, homeLook.id, image: homeLook.image) } else { bandPreview.off(.home) }
        }
        .onChange(of: activeFaceID) { editorInstall.activeID = $0 }
        // магазин: інший браслет — інші варіанти; куплене — без ціни на кнопці
        .onChange(of: ble.connectedName) { _ in
            // інший браслет: список магазину одразу перемикається (зі збереженого каталогу цієї моделі), свіжий підтягується у фоні
            if let m = connectedModel, m != lastBand {
                lastBand = m
                storeCatalog = StoreServer.cachedCatalog(band: m) ?? storeCatalog   // немає збереженого — поки старий, відфільтрований за моделлю
                Task { await refreshCatalog() }
            }
            applyCatalog(); Task { await loadStorePreviews() }; selectKeyForConnected()
        }
        .onChange(of: purchases.owned) { _ in applyCatalog() }
        .onChange(of: ble.connectedID) { if $0 == nil { bandPreview.disconnected(); editorInstall.activeID = nil; editorInstall.onBand = [] } }
        .onChange(of: ble.servicesReady) { ready in
            // Щоразу після підключення: список циферблатів, активний циферблат, батарея; для неспареного браслета ця ж автентифікація викликає спарювання.
            // Заодно відкривається спільна сесія, тож перша дія користувача вже не чекає
            if ready { Task { await syncDeviceFaces(force: true, retryOnce: !launchSynced) }; bandPreview.connected() }
        }
        .onChange(of: scenePhase) { phase in
            if phase == .background { bandPreview.off(.home); bandPreview.off(.store) }
            // Відпускаємо браслет, щоб він вільно працював з Mi Fitness
            if phase == .background && !busy && !bandPreview.installing && (ble.connectedID != nil || ble.isConnecting) {
                bandPreview.disconnected()
                ble.disconnect(byUser: false)
            }
            // Повернулися в застосунок — знову підключаємося до запам'ятованого браслета
            if phase == .active { ble.reconnectLast() }
            // З'єднання лишилося (коротке згортання) — активний циферблат могли змінити на браслеті
            if phase == .active && ble.isLinked { Task { await syncDeviceFaces() }; bandPreview.connected() }
            // Ключ міг змінитися в Mi Fitness (наприклад, після нового спарювання)
            if phase == .active { autoFindKey() }
            // мініатюри циферблатів для меню — з диска, не чекаючи списку з браслета
            if phase == .active { Task { @MainActor in await FaceThumbCache.preloadStored(); otherFaces = otherFaces } }
        }
        .onAppear {
            bandPreview.attach(ble) { authKey }
            autoFindKey()
            Task { @MainActor in await FaceThumbCache.preloadStored(); otherFaces = otherFaces }
        }
        .onOpenURL { openExternal($0) }
        // діалог вспливає біля того елемента, до якого прикріплений: прикріплюємо до невидимої точки по центру екрана по горизонталі, під карткою встановлення
        .overlay(alignment: .top) {
            Color.clear.frame(width: 1, height: 1).padding(.top, 360)
                .confirmationDialog(openedFile.map { $0.name } ?? "", isPresented: Binding(get: { openedFile != nil }, set: { if !$0 { openedFile = nil } }),
                                    titleVisibility: .visible, presenting: openedFile) { f in
                    Button("Встановити на пристрій") { useOpened(f) }
                    Button("Відкрити в редакторі") { openInEditor(f) }
                    Button("Скасувати", role: .cancel) {}
                } message: { _ in
                    Text("Що зробити з цим циферблатом?")
                }
                .allowsHitTesting(false)
        }
        // Каталог з сервера: спершу збережений, потім свіжий
        .task {
            applyCatalog()
            await loadStorePreviews()
            await refreshCatalog()
        }
        .alert(storeAlert ?? "", isPresented: Binding(get: { storeAlert != nil },
                                                      set: { if !$0 { storeAlert = nil } })) {
            Button("Гаразд") {
                if storeAlertOpensKey { openKey(search: false) }
                else if let target = storeAlertGoTo { tab = target }
                storeAlertGoTo = nil
                storeAlertOpensKey = false
            }
        }
        // кілька циферблатів в архіві: на «Головній» вибирається рівно один і відкривається в превʼю
        .sheet(item: $archivePick) { pick in
            ArchivePickerSheet(pick: pick, multi: false, confirmTitle: String(localized: "Вибрати")) { chosen in
                guard let item = chosen.first else { return }
                if archiveExternal {
                    Task { @MainActor in
                        // вікно вибору має закритися, інакше наступне не з'явиться
                        try? await Task.sleep(nanoseconds: 500_000_000)
                        openExternal(item.data, name: item.name)
                    }
                    return
                }
                do { try openFace(item.data, fileName: item.name) } catch { show(error.localizedDescription, error: true) }
            }
        }
        .fileImporter(isPresented: $showImporter,
                      allowedContentTypes: importingFolder ? [.folder] : [.data]) { result in
            if importingFolder { folderPicked(result) } else { loadFace(result) }
        }
        .alert("Пошук ключа", isPresented: $showKeyHelp) {
            Button("Вибрати папку") {
                Task { @MainActor in
                    // Даємо алерту закритися, інакше вікно вибору може не відкритися
                    try? await Task.sleep(nanoseconds: 400_000_000)
                    importingFolder = true
                    showImporter = true
                }
            }
            Button("Скасувати", role: .cancel) {}
        } message: {
            Text("У вікні, що відкриється, перейдіть у розділ «На iPhone», виберіть папку «Mi Fitness» і натисніть «Відкрити». Застосунок сам знайде ключ і запам'ятає папку.")
        }
    }

    // MARK: - Магазин і налаштування

    private var facesTab: some View {
        NavigationStack {
            Form {
                if !keyValid {
                    Section {
                        Button {
                            // Ключ додається в налаштуваннях: переходимо туди й одразу починаємо пошук
                            openKey(search: true)
                        } label: {
                            Label("Додати ключ пристрою", systemImage: "key")
                        }
                    } header: {
                        // Стандартний відступ першої секції — як «Пристрій» і «Auth key» під заголовком екрана
                        Text("Ключ")
                    } footer: {
                        Text("Без ключа застосунок не зможе підключитися до пристрою. Його можна знайти автоматично в даних Mi Fitness.")
                    }
                }
                bandSection
                installSection
                if RpkFeature.enabled {
                    Section("Встановлення застосунків") {
                        NavigationLink {
                            RpkAppsView(authKey: authKey, busy: $busy)
                        } label: {
                            // значок→текст 18, як від капсули до кнопок у картці циферблата
                            HStack(spacing: 18) {
                                RpkAppIcon(size: 44, rim: 2)
                                Text("Застосунки")
                            }
                        }
                    }
                }
            }
            .navigationTitle("Головна")
            .inlineLargeTitle()
            .toolbar {
                ToolbarItem(placement: .navigationBarTrailing) {
                    BandPreviewButton(screen: .home, title: !homeScrolled, joined: homeScrolled, blocked: busy || homeLook == nil) {
                        guard let homeLook else { return }
                        bandPreview.toggle(.home, homeLook.id, image: homeLook.image) { menuError = $0 }
                    }
                }
                // угорі сторінки — окремі скляні кнопки, після прокрутки — одна спільна
                if #available(iOS 26, *) {
                    if !homeScrolled { ToolbarSpacer(.fixed, placement: .navigationBarTrailing) }
                }
                ToolbarItem(placement: .navigationBarTrailing) { installedMenu }
            }
            .modifier(ScrolledDown(isOn: $homeScrolled))
            .onDisappear { bandPreview.off(.home) }
            .alert(menuDelete.map { String(localized: "Видалити \($0.name) з пристрою?") } ?? "",
                   isPresented: Binding(get: { menuDelete != nil }, set: { if !$0 { menuDelete = nil } }),
                   presenting: menuDelete) { item in
                Button("Видалити", role: .destructive) { menuAction { await bandFaceAction(id: item.id, name: item.name, delete: true) } }
                Button("Скасувати", role: .cancel) {}
            } message: { _ in
                Text("Встановити його знову можна з магазину.")
            }
            .alert(menuError ?? "", isPresented: Binding(get: { menuError != nil }, set: { if !$0 { menuError = nil } })) {
                Button("OK", role: .cancel) {}
            }
        }
    }

    /// Системне меню «Встановлені» (було в магазині): оновити, циферблати на пристрої, сам пристрій
    private var installedMenu: some View {
        InstalledMenu(onRefresh: { Task { await refreshCatalog(); await syncDeviceFaces(force: true) } },
                      menuFaces: installedStoreFaces,
                      activeID: activeFaceID,
                      onOpen: { item in
                          // сторінка саме тієї версії, що на браслеті
                          if let key = item.variantKey { chooseVariant(item, key) }
                          tab = .store
                          storeOpenKey = item.storeKey
                      },
                      onSelect: { face in menuAction { await bandFaceAction(id: face.id, name: face.name, delete: false) } },
                      onDeleteRequest: { menuDelete = $0 },
                      otherFaces: otherFaces,
                      deviceName: ble.connectedName.map { Self.shortBandModel($0) } ?? String(localized: "Пристрій не підключено"),
                      deviceInfo: ble.connectedName == nil ? BandInfo() : bandInfo)
    }

    /// Дія з меню (вибрати, видалити); помилку показуємо окремим вікном
    private func menuAction(_ work: @escaping () async -> String?) {
        Task { @MainActor in
            if let error = await work() { menuError = error }
        }
    }

    private var settingsTab: some View {
        NavigationStack(path: $settingsPath) {
            Form {
                Section("Пристрій") {
                    NavigationLink(value: SettingsRoute.key) {
                        HStack {
                            SettingsLabel("Ключ", tile: .key)
                            Spacer()
                            // Та сама позначка, що всередині сторінки «Ключ»
                            Image(systemName: keyValid ? "checkmark.circle.fill" : "exclamationmark.circle.fill")
                                .foregroundStyle(keyValid ? Color.okGreen : Color.errorRed)
                                .font(.title3)
                        }
                    }
                    NavigationLink(value: SettingsRoute.log) {
                        SettingsLabel("Журнал", tile: .log)
                    }
                }
                Section {
                    Picker(selection: $appTheme) {
                        Text("Системна").tag("system")
                        Text("Світла").tag("light")
                        Text("Темна").tag("dark")
                    } label: {
                        SettingsLabel("Тема", tile: .theme)
                    }
                    Button {
                        if let url = URL(string: UIApplication.openSettingsURLString) {
                            UIApplication.shared.open(url)
                        }
                    } label: {
                        HStack {
                            SettingsLabel("Мова", tile: .language)
                            Spacer()
                            Text(Self.languageName).foregroundStyle(Color(.secondaryLabel))
                            // Стрілка переходу назовні (у системні налаштування), в стилі Apple
                            Image(systemName: "arrow.up.forward")
                                .font(.body)
                                .foregroundStyle(Color(.secondaryLabel))
                        }
                        .foregroundStyle(.primary)
                    }
                    .buttonStyle(.plain)
                    Button {
                        Task { await restorePurchases() }
                    } label: {
                        SettingsLabel("Відновити покупки", tile: .restore)
                            .foregroundStyle(.primary)
                    }
                    .buttonStyle(.plain)
                    Button {
                        if let url = URL(string: "https://github.com/hunt2121/bandface/blob/main/PRIVACY.md") {
                            UIApplication.shared.open(url)
                        }
                    } label: {
                        HStack {
                            SettingsLabel("Конфіденційність", tile: .privacy)
                            Spacer()
                            Image(systemName: "arrow.up.forward")
                                .font(.body)
                                .foregroundStyle(Color(.secondaryLabel))
                        }
                        .foregroundStyle(.primary)
                    }
                    .buttonStyle(.plain)
                    HStack {
                        SettingsLabel("Версія", tile: .version)
                        Spacer()
                        Text(verbatim: "\(Self.versionString).\(Self.buildNumber)")
                            .foregroundStyle(.secondary)
                    }
                } header: {
                    Text("Застосунок")
                } footer: {
                    Text("BandFace працює з Xiaomi Smart Band 10 і 11. Сумісність з іншими моделями браслетів і годинників не протестована.")
                }
                Section {
                    Toggle(isOn: $betaFeatures) { SettingsLabel("Тестові функції (BETA)", tile: .beta) }
                } footer: {
                    Text("Ранні можливості, які ще перевіряються на браслеті. Зараз: елемент «Змінюється сам» у редакторі (лише Band 11).")
                }
            }
            .navigationTitle("Налаштування")
            .inlineLargeTitle()
            .alert(restoreMessage ?? "", isPresented: Binding(get: { restoreMessage != nil }, set: { if !$0 { restoreMessage = nil } })) {
                Button("OK", role: .cancel) {}
            }
            .navigationDestination(for: SettingsRoute.self) { route in
                switch route {
                case .key:
                    Form { authSection }
                        .navigationTitle("Ключ")
                        .navigationBarTitleDisplayMode(.inline)
                case .log:
                    Form {
                        logSection
                    }
                    .navigationTitle("Журнал")
                    .navigationBarTitleDisplayMode(.inline)
                }
            }
        }
    }

    /// «Xiaomi Smart Band 10 E3B4» → «Xiaomi Smart Band 10»: без службового суфікса.
    /// «Smart Band 10» — без «Xiaomi», щоб вміщалось у меню
    static func shortBandModel(_ name: String) -> String {
        let model = bandModel(name)
        return model.hasPrefix("Xiaomi ") ? String(model.dropFirst("Xiaomi ".count)) : model
    }

    static func bandModel(_ name: String) -> String {
        if let r = name.range(of: #"^.*?Band\s*\d+"#, options: .regularExpression) { return String(name[r]) }
        return name
    }

    private static var languageName: String {
        let code = Locale.preferredLanguages.first ?? "en"
        return (Locale.current.localizedString(forLanguageCode: code) ?? code).capitalized
    }

    /// «Відновити покупки»: синхронізація з App Store, повідомлення про результат
    private func restorePurchases() async {
        do {
            try await purchases.restore()
            restoreMessage = String(localized: "Покупки відновлено")
        } catch {
            restoreMessage = error.localizedDescription
        }
    }

    /// Відкриває «Налаштування → Ключ»; `search` — одразу шукати ключ.
    private func openKey(search: Bool) {
        settingsPath = [.key]
        tab = .settings
        guard search else { return }
        Task { @MainActor in
            try? await Task.sleep(nanoseconds: 350_000_000)
            findKey()
        }
    }

    /// Звіряє циферблати магазину з тими, що зараз є на браслеті (за ID): видалений на браслеті
    /// знову отримує кнопку «Встановити», а встановлений поза застосунком позначається як наявний.
    @MainActor
    private func syncDeviceFaces(force: Bool = false, retryOnce: Bool = false) async {
        guard keyValid, ble.connectedID != nil, ble.servicesReady, !busy, !syncing,
              let key = Hex.decode(authKey), key.count == 16 else { return }
        if !force && Date().timeIntervalSince(lastSync) < 3 { return }
        syncing = true
        defer { syncing = false }
        let installer = FaceInstaller(ble: ble)
        var before = bandActions
        var faces = try? await installer.faces(authKey: key)
        if faces == nil, retryOnce, ble.connectedID != nil {
            // після спарювання браслет закриває сесію: ще одна спроба
            try? await Task.sleep(nanoseconds: 2_000_000_000)
            before = bandActions
            faces = try? await installer.faces(authKey: key)
        }
        guard let faces else { return }
        launchSynced = true
        // поки читали, користувач перемкнув чи встановив циферблат — цей список уже застарів
        if before == bandActions { applyDeviceList(faces) }
        guard force, let state = try? await installer.details(authKey: key) else { return }
        bandInfo = state.info
        // список застосунків прочитано тією ж сесією: екран «Застосунки» відкриється одразу зі списком
        if let apps = state.apps { RpkListCache.store(ble.connectedID.map { String(describing: $0) }, apps) }
        ble.debug("Батарея: \(state.info.battery.map { "\($0)%" } ?? "?"), заряджається: \(state.info.charging.map { $0 ? "так" : "ні" } ?? "?"), остання зарядка: \(state.info.lastCharge.map { "\($0)" } ?? "?")")
    }

    /// Переносить позначку активного циферблата на всіх екранах, не перечитуючи список.
    private func markActive(_ id: String?) {
        activeFaceID = id
        otherFaces = otherFaces.map {
            BandFace(id: $0.id, name: $0.name, isActive: $0.id == id, canDelete: $0.canDelete, note: $0.note)
        }
    }

    /// Запам'ятовує, що зараз на браслеті: які циферблати магазину встановлені й який на екрані.
    private func applyDeviceList(_ list: [WatchfaceInfo]) {
        lastSync = Date()
        // Стандартний циферблат браслет інколи не повертає в списку (зокрема коли він активний).
        // Він є на браслеті завжди, тож якщо в списку немає жодного активного — активний саме він
        let standardMissing = !list.contains { $0.id == BandFace.standardID }
        activeFaceID = list.first(where: \.isActive)?.id ?? (standardMissing ? BandFace.standardID : nil)
        confirmedFaceID = activeFaceID
        let ids = Set(list.map(\.id))
        editorInstall.onBand = ids
        // найдавніші мініатюри понад ліміт прибираємо; решту підвантажуємо в памʼять для меню
        if !list.isEmpty { FaceThumbCache.prune(keeping: ids) }
        Task { @MainActor in
            await FaceThumbCache.preload(Array(ids))
            otherFaces = otherFaces
        }
        let storeIDs = Set(storeFaces.flatMap(\.ids))
        otherFaces = list.filter { !storeIDs.contains($0.id) }.map { f in
            // Стандартний циферблат Smart Band 10 вбудований: назви браслет не передає, видалити його не можна.
            // Решту видаляти можна (прапорцю з браслета не довіряємо — Band 10 його не надсилає)
            if f.id == BandFace.standardID {
                return BandFace(id: f.id, name: String(localized: "Стандартний"), isActive: f.isActive,
                                canDelete: false, note: String(localized: "Вбудований"))
            }
            return BandFace(id: f.id, name: f.name?.isEmpty == false ? f.name! : String(localized: "Циферблат \(f.id)"),
                            isActive: f.isActive, canDelete: true,
                            note: ownInstalledRaw.split(separator: ",").contains(Substring(f.id)) ? "BandFace" : "Mi Fitness")
        }
        if standardMissing && !list.isEmpty {
            otherFaces.insert(BandFace(id: BandFace.standardID, name: String(localized: "Стандартний"),
                                       isActive: activeFaceID == BandFace.standardID, canDelete: false,
                                       note: String(localized: "Вбудований")), at: 0)
        }
        var map = InstalledFaces.parse(installedRaw)
        for f in storeFaces {
            // усі варіанти запису: на браслеті може бути інший, ніж вибраний зараз
            for id in f.ids {
                if ids.contains(id) {
                    if map[id] == nil { map[id] = f.version }
                } else {
                    map[id] = nil
                }
            }
        }
        installedRaw = InstalledFaces.encode(map)
        // варіант, що вже на браслеті, стає вибраним (оновлення — тією самою мовою)
        if storeCatalog != nil {
            applyCatalog()
            Task { await loadStorePreviews() }
        }
    }

    // MARK: - Каталог з сервера

    /// Циферблати з каталогу — вибраними варіантами, з уже завантаженими превʼю
    private func applyCatalog() {
        guard let c = storeCatalog else { return }
        storeFaces = StoreCatalog.faces(c, installed: InstalledFaces.parse(installedRaw), overrides: variantOverrides,
                                        band: knownBand, prices: purchases.prices, owned: purchases.owned)
    }

    /// Циферблати магазину на браслеті — саме тими варіантами, що встановлено (мова може бути інша, ніж у магазині)
    private var installedStoreFaces: [StoreFace] {
        guard let c = storeCatalog else { return [] }
        return StoreCatalog.faces(c, installed: InstalledFaces.parse(installedRaw), overrides: [:], band: knownBand,
                                  prices: purchases.prices, owned: purchases.owned, onBand: true)
    }

    /// Модель підключеного Smart Band (10, 11); немає підключення чи невідома — nil
    private var connectedModel: Int? {
        if let n = ble.connectedName, let r = n.range(of: #"Band\s*(\d+)"#, options: .regularExpression),
           let model = Int(n[r].filter(\.isNumber)) { return model }
        return nil
    }

    /// Модель для магазину: підключена, інакше остання відома; nil — новий користувач (показуємо все з позначками B10/B11)
    private var knownBand: Int? { connectedModel ?? (lastBand > 0 ? lastBand : nil) }

    /// На головній — основне превʼю й анімація вибраних варіантів (інші стилі й кольори — на сторінці циферблата)
    private func loadStorePreviews() async {
        if await StorePreviewCache.shared.loadGrid(storeFaces + installedStoreFaces) { applyCatalog() }
    }

    private func refreshCatalog() async {
        guard StoreServer.base != nil else { return }
        do {
            let band = knownBand
            let fresh = try await StoreServer.fetchCatalog(band: band)
            guard band == knownBand else { return }   // браслет змінили, поки йшов запит
            storeCatalog = fresh
            applyCatalog()
            await loadStorePreviews()
            // ціни й покупки платних циферблатів
            let ids = Set(storeCatalog?.faces.compactMap(\.price) ?? [])
            if !ids.isEmpty {
                await purchases.load(ids)
                applyCatalog()
            }
        } catch {
            // без мережі лишається збережений каталог
        }
    }

    /// Інша мова на сторінці циферблата
    private func chooseVariant(_ item: StoreFace, _ key: String) {
        variantOverrides[item.storeKey] = key
        applyCatalog()
        Task { await loadStorePreviews() }
    }

    /// Увімкнути або видалити циферблат магазину на пристрої (сторінка циферблата).
    /// Повертає текст помилки для користувача або nil, якщо все вдалося.
    @MainActor
    private func bandFaceAction(_ item: StoreFace, delete: Bool) async -> String? {
        await bandFaceAction(id: item.id, name: item.name, delete: delete)
    }

    /// Те саме для будь-якого циферблата на браслеті (зокрема з Mi Fitness)
    @MainActor
    private func bandFaceAction(id: String, name: String, delete: Bool) async -> String? {
        guard keyValid, let key = Hex.decode(authKey), key.count == 16 else {
            return String(localized: "Спершу додайте ключ пристрою")
        }
        guard ble.connectedID != nil, ble.servicesReady else {
            return String(localized: "Спершу підключіть пристрій на вкладці «Циферблати»")
        }
        guard !busy else { return String(localized: "Зачекайте, поки завершиться встановлення") }
        bandActions += 1
        let mine = bandActions
        // Позначка переходить одразу; браслет не перемкнувся — повертаємо
        if !delete { markActive(id) }
        ble.addLog(delete ? String(localized: "Видалення циферблата \(name)…")
                          : String(localized: "Увімкнення циферблата \(name)…"))
        do {
            let installer = FaceInstaller(ble: ble)
            if !delete { await bandPreview.pause() }
            if delete {
                let list = try await installer.deleteFace(id: id, authKey: key)
                applyDeviceList(list)
                if list.contains(where: { $0.id == id }) {
                    ble.addLog(String(localized: "Пристрій не видалив циферблат"))
                    return String(localized: "Пристрій не видалив циферблат")
                }
                ble.addLog(String(localized: "Циферблат видалено"))
            } else {
                if let list = try await installer.activateFace(id: id, authKey: key) {
                    // тим часом натиснули інший — його результат і покажемо
                    guard mine == bandActions else { return nil }
                    applyDeviceList(list)
                } else {
                    confirmedFaceID = id
                    lastSync = Date()
                }
                guard mine != bandActions || activeFaceID == id else {
                    ble.addLog(String(localized: "Пристрій не увімкнув циферблат"))
                    return String(localized: "Пристрій не увімкнув циферблат")
                }
                ble.addLog(String(localized: "Циферблат увімкнено"))
            }
            return nil
        } catch BandLink.LinkError.superseded {
            return nil
        } catch {
            if !delete && mine == bandActions { markActive(confirmedFaceID) }
            let text = (error as? LocalizedError)?.errorDescription ?? error.localizedDescription
            ble.addLog(text)
            return text
        }
    }

    private func storeInstall(_ item: StoreFace) {
        guard keyValid else {
            storeAlert = String(localized: "Спершу додайте ключ пристрою")
            storeAlertOpensKey = true
            return
        }
        guard ble.connectedID != nil && ble.servicesReady else {
            storeAlert = String(localized: "Спершу підключіть пристрій на вкладці «Циферблати»")
            storeAlertGoTo = .faces
            return
        }
        if let n = ble.connectedName, let r = n.range(of: #"Band\s*(\d+)"#, options: .regularExpression),
           let model = Int(n[r].filter(\.isNumber)), !item.bands.contains(model) {
            storeAlert = String(localized: "Цей циферблат не підтримує ваш пристрій")
            return
        }
        guard let variant = item.remote else { return }
        Task { @MainActor in
            do {
                // платний: наявна покупка або нова (вікно App Store); скасовано — нічого не робимо
                var transaction: String?
                if let product = item.price {
                    guard let t = try await purchases.transaction(for: product) else { return }
                    transaction = t
                    applyCatalog()
                }
                // файл з сервера завантажується лише зараз
                busy = true
                installingID = item.id
                progress = 0
                progressText = String(localized: "Завантаження циферблата…")
                let face = try await StoreServer.download(variant, transaction: transaction)
                busy = false
                install(face, store: item)
            } catch {
                busy = false
                installingID = nil
                ble.addLog(String(localized: "Помилка: \(error.localizedDescription)"))
                storeAlert = error.localizedDescription
            }
        }
    }

    // MARK: - Розділи

    /// Текст під кнопкою «Знайти автоматично»: результат пошуку або підказка, якщо ключа немає.
    private var keyStatusLine: (text: String, color: Color)? {
        if let keyStatus { return (keyStatus, keyStatusIsError ? Color.errorRed : Color.okGreen) }
        if !keyValid { return (String(localized: "Введіть ключ вручну або знайдіть його автоматично"), Color.secondary) }
        return (String(localized: "Ключ введено вручну"), Color.okGreen)
    }

    private var authSection: some View {
        Section {
            // Поле, кнопка й статус в одному рядку картки з однаковими відступами.
            // Статус має фіксоване місце на два рядки, тож поява тексту нічого не зсуває.
            VStack(alignment: .leading, spacing: 14) {
                // Поле ключа з позначкою: зелена галочка — ключ коректний
                HStack(spacing: 10) {
                    TextField("32 hex-символи", text: $authKey)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                        .font(.system(.body, design: .monospaced))
                        .onChange(of: authKey) { key in
                            KeychainStore.save(key, account: "authKey")
                            // Ключ змінили вручну — старе «Ключ знайдено…» вже не про нього
                            if !foundDevices.contains(where: { $0.key == key.lowercased() }) { keyStatus = nil }
                        }
                    Image(systemName: keyValid ? "checkmark.circle.fill" : "exclamationmark.circle")
                        .foregroundStyle(keyValid ? Color.okGreen : Color.secondary)
                        .font(.title3)
                }
                // Відступ від ключа до кнопки такий самий, як від верху картки до ключа
                .padding(.bottom, 7)
                Button {
                    findKey()
                } label: {
                    Text("Знайти автоматично").buttonText()
                }
                .glassProminentStyle()
                .buttonBorderShape(.capsule)
                // Статус — по центру місця між кнопкою і низом картки; висота фіксована
                Text(keyStatusLine?.text ?? " ")
                    .font(.footnote)
                    .foregroundStyle(keyStatusLine?.color ?? Color.secondary)
                    .multilineTextAlignment(.center)
                    .lineLimit(2)
                    .frame(maxWidth: .infinity, minHeight: 36, maxHeight: 36, alignment: .center)
                    .padding(.bottom, 0)
            }
            .padding(.top, 6)
        } header: {
            Text("Auth key пристрою")
        } footer: {
            // Обидва варіанти підпису займають місце, видно один — висота не змінюється
            ZStack(alignment: .topLeading) {
                Text("Папку Mi Fitness запам'ятовано: ключ перевіряється автоматично при кожному вході в застосунок.")
                    .opacity(MiFitnessKey.hasSavedFolder ? 1 : 0)
                Text("«Знайти автоматично» один раз попросить вибрати папку Mi Fitness, далі ключ шукатиметься сам.")
                    .opacity(MiFitnessKey.hasSavedFolder ? 0 : 1)
            }
        }
    }

    private var installSection: some View {
        Section("Встановлення циферблата") {
            // стилі й кольори файла — в тому самому рядку під капсулою, без роздільника, як на сторінці циферблата в магазині
            VStack(spacing: 16) {
            HStack(alignment: .center, spacing: 18) {
                // вибрано не основний стиль чи колір — його превʼю (без анімації)
                FaceCapsule(image: lookImage ?? filePreview, onBand: bandPreview.shown != nil && bandPreview.shown == bandLook?.id,
                            animation: lookImage == nil ? fileAnimation : nil)
                // Права колонка має фіксовані «слоти»: інформація, кнопки, прогрес.
                // Їхня висота не змінюється, тож нічого не стрибає.
                VStack(alignment: .leading, spacing: 8) {
                    infoBlock
                        .frame(height: 70, alignment: .topLeading)
                        .padding(.horizontal, 14)

                    // Перша кнопка завжди на тому самому місці; змінюються лише текст і стиль
                    Group {
                        if face == nil {
                            Button { pickFace() } label: { Text("Вибрати файл").buttonText() }
                                .glassProminentStyle()
                        } else {
                            Button { pickFace() } label: { Text("Вибрати інший файл").buttonText() }
                                .glassSecondaryStyle()
                                .disabled(busy)
                        }
                    }
                    Button {
                        if let face { install(face) }
                    } label: {
                        Text("Встановити").buttonText()
                    }
                    .glassProminentStyle()
                    .disabled(!canOperate || face == nil)

                    progressBlock
                        .frame(height: 36, alignment: .top)
                        .padding(.horizontal, 14)
                        .padding(.top, 12)
                }
                .buttonBorderShape(.capsule)
                .controlSize(.regular)
            }
            if let looks = fileLooks {
                looksRow(looks)
            }
            }
            .padding(.top, 8)
            // знизу від букв підпису до краю картки — стільки ж, скільки від верху картки до капсули
            .padding(.bottom, fileLooks == nil ? 8 : 8 + UIFont.preferredFont(forTextStyle: .caption1).descender)
        }
    }

    /// Перемикач стилів, кружечки кольорів і підпис — як на сторінці циферблата в магазині
    private func looksRow(_ looks: FacePreviews.Looks) -> some View {
        LookPicker(styles: looks.styles.map { $0.name }, colors: styleColors(looks), style: Binding(get: { lookStyle }, set: { n in
            // колір лишається, якщо він є в новому стилі, інакше — основний (перший) цього стилю
            let cur = styleColors(looks), next = styleColors(looks, style: n)
            let hex = cur.indices.contains(lookColor) ? cur[lookColor] : nil
            lookStyle = n
            lookColor = hex.flatMap { next.firstIndex(of: $0) } ?? 0
        }), color: $lookColor)
        // у іншому стилі може бути менше кольорів: вибраний колір, якого там немає, скидається на основний
        .onChange(of: lookStyle) { _ in
            if lookColor >= styleColors(looks).count { lookColor = 0 }
            renderLook()
        }
        .onChange(of: lookColor) { _ in renderLook() }
    }

    /// Кольори вибраного стилю (номер кольору в перемикачі — у цьому списку)
    private func styleColors(_ looks: FacePreviews.Looks, style: Int? = nil) -> [String] {
        let s = min(style ?? lookStyle, looks.styles.count - 1)
        return looks.styleColors.indices.contains(s) && !looks.styleColors[s].isEmpty ? looks.styleColors[s] : looks.colors
    }

    /// Превʼю вибраного стилю й кольору; основний (перший стиль, перший колір) — картинка й анімація файла
    private func renderLook() {
        guard let looks = fileLooks, let file = face else { lookImage = nil; bandLook = bandMainLook; return }
        let style = min(lookStyle, looks.styles.count - 1), color = lookColor
        guard style > 0 || color > 0 else { lookImage = nil; bandLook = bandMainLook; return }
        // рендер знає колір за номером у спільній таблиці, перемикач — за номером у списку стилю
        let own = styleColors(looks)
        let global = own.indices.contains(color) ? (looks.colors.firstIndex(of: own[color]) ?? color) : color
        let data = Data(file.data), theme = looks.styles[style].theme
        Task { @MainActor in
            let img = await Task.detached(priority: .userInitiated) { FacePreviews.look(for: data, theme: theme, color: global) }.value
            // за цей час могли вибрати інший файл чи інший вигляд
            guard face?.data == file.data, lookStyle == style, lookColor == color else { return }
            lookImage = img
            if let img, let main = bandMainLook { bandLook = BandLook(id: "\(main.id)/\(theme)/\(global)", image: img) }
        }
    }

    /// Назва, ID і файл — завжди три рядки однакової висоти.
    private var infoBlock: some View {
        VStack(alignment: .leading, spacing: 5) {
            Text(face.map { $0.name ?? String(localized: "Циферблат \($0.id)") } ?? String(localized: "Файл не вибрано"))
                .font(.title3.bold())
            Text(face.map { String(localized: "ID \($0.id) · \(String($0.size / 1024)) КБ") } ?? String(localized: "Формат: .bin або .face"))
                .font(.footnote).foregroundStyle(.secondary)
            Text(face == nil ? String(localized: "Натисніть «Вибрати файл»") : (fileName ?? " "))
                .font(.caption).foregroundStyle(.secondary)
                .truncationMode(.middle)
        }
        .lineLimit(1)
        .minimumScaleFactor(0.8)
    }

    /// Смужка прогресу під час встановлення, інакше — результат; місце зарезервоване завжди.
    @ViewBuilder
    private var progressBlock: some View {
        if busy {
            InstallProgress(progress: progress, text: progressText)
        } else if let message {
            Text(message).font(.footnote)
                .foregroundStyle(messageIsError ? Color.errorRed : Color.okGreen)
                .lineLimit(2)
                .minimumScaleFactor(0.8)
                .frame(maxWidth: .infinity, alignment: .leading)
        } else {
            Color.clear
        }
    }

    private func pickFace() {
        importingFolder = false
        showImporter = true
    }

    private var bandSection: some View {
        Section("Пристрій") {
            if ble.isLinked, let name = ble.connectedName {
                HStack {
                    Label { Text(Self.bandModel(name)).lineLimit(1).minimumScaleFactor(0.75) } icon: { Image("TabWatch").foregroundStyle(Color.accentColor) }
                    Spacer()
                    Button(role: .destructive) {
                        ble.disconnect()
                    } label: {
                        Image("IconDisconnect")
                            .renderingMode(.template)
                            .foregroundStyle(Color.errorRed)
                    }
                    .accessibilityLabel(Text("Відключити"))
                    .buttonStyle(.plain)
                    // Правий відступ такий самий, як зліва до значка браслета (в значку є власні поля)
                    .padding(.trailing, 8)
                }
            } else if ble.isLinking {
                // Підключення — від початку й до готовності сервісів — один і той самий рядок, тієї ж висоти, що й підключений стан
                // (раніше стани різнились: двохрядковий «Підключення…», потім рядок браслета з «Підготовка…»)
                HStack {
                    Label {
                        // Без стискання шрифту: не влізає — коротший текст (без «Smart», далі без назви)
                        let model = Self.shortBandModel(ble.linkTitle ?? String(localized: "пристрою"))
                        ViewThatFits(in: .horizontal) {
                            Text("Підключення до \(model)…").fixedSize(horizontal: true, vertical: false)
                            Text("Підключення до \(model.replacingOccurrences(of: "Smart ", with: ""))…").fixedSize(horizontal: true, vertical: false)
                            Text("Підключення…").fixedSize(horizontal: true, vertical: false)
                        }
                    } icon: {
                        // Місце під значок браслета те саме, що в підключеному стані
                        ZStack { Image("TabWatch").opacity(0); ProgressView() }
                    }
                    Spacer()
                    // Той самий значок відключення на тому самому місці, що в підключеному стані
                    Button(role: .destructive) {
                        ble.disconnect()
                    } label: {
                        Image("IconDisconnect")
                            .renderingMode(.template)
                            .foregroundStyle(Color.errorRed)
                    }
                    .accessibilityLabel(Text("Скасувати підключення"))
                    .buttonStyle(.plain)
                    .padding(.trailing, 8)
                }
            } else {
                Button(ble.isScanning ? String(localized: "Зупинити пошук") : String(localized: "Шукати пристрій")) {
                    ble.isScanning ? ble.stopScan() : ble.startScan()
                }
                ForEach(ble.devices) { d in
                    Button {
                        ble.connect(d.id)
                    } label: {
                        HStack {
                            Text(d.name)
                            Spacer()
                            if d.rssi != 0 {
                                Text(verbatim: "\(d.rssi) dBm").foregroundStyle(.secondary)
                            }
                        }
                    }
                }
            }
            if ble.state == .unauthorized {
                Text("Дозвольте Bluetooth для застосунку в Налаштуваннях iOS.")
                    .font(.footnote).foregroundStyle(Color.errorRed)
            }
        }
    }

    private var logSection: some View {
        Section {
            Toggle("Режим розробника", isOn: $verboseLog)
            HStack(spacing: 12) {
                Button {
                    UIPasteboard.general.string = ble.logStore.lines.joined(separator: "\n")
                } label: {
                    Text("Копіювати").buttonText()
                }
                .glassSecondaryStyle()
                Button(role: .destructive) {
                    ble.logStore.clear()
                } label: {
                    Text("Очистити").buttonText()
                }
                .glassSecondaryStyle()
                .tint(Color.errorRed)
            }
            .buttonBorderShape(.capsule)
            .padding(.top, 4)
            .padding(.bottom, 1)
            // Усі записи в одному рядку списку — щільно, без стандартної висоти рядків
            LogLinesView(store: ble.logStore)
        } header: {
            // Заголовок секції — на тій самій висоті й з тими самими параметрами, що «Пристрій» і «Auth key пристрою»
            Text("Активність")
        }
    }

    // MARK: - Дії

    /// Відкриває файл циферблата для встановлення (превʼю, назва)
    private func openFace(_ data: Data, fileName name: String) throws {
        let parsed = try FaceFile(data: data)
        face = parsed
        filePreview = parsed.previewImage()
        fileAnimation = nil
        fileName = name
        message = nil
        renderFilePreview(parsed)
    }

    private func loadFace(_ result: Result<URL, Error>) {
        switch result {
        case .failure(let e):
            show(e.localizedDescription, error: true)
        case .success(let url):
            let scoped = url.startAccessingSecurityScopedResource()
            defer { if scoped { url.stopAccessingSecurityScopedResource() } }
            do {
                let data = try Data(contentsOf: url)
                switch ArchiveFaces.resolve(data) {
                case .plain: try openFace(data, fileName: url.lastPathComponent)
                case .single(let item): try openFace(item.data, fileName: item.name)
                case .choose(let items):
                    archiveExternal = false
                    archivePick = ArchivePick(name: url.lastPathComponent, items: items)
                case .failed(let text): show(text, error: true)
                }
            } catch {
                face = nil
                filePreview = nil
                fileLooks = nil
                lookImage = nil
                fileAnimation = nil
                fileName = nil
                show(error is BandError ? error.localizedDescription
                     : String(localized: "Некоректний файл циферблата: \(error.localizedDescription)"), error: true)
            }
        }
    }

    /// Після першого вибору папки Mi Fitness ключ шукається сам при кожному вході.
    /// Пошук ключа вже йде — при запуску onAppear і повернення в застосунок спрацьовують майже одночасно
    private static var keyScanInFlight = false

    /// Пристрій з ключем для браслета, до якого підключено зараз. Основне правило: хвіст Bluetooth-назви
    /// («Xiaomi Smart Band 11 4A85») — це останні 4 символи MAC-адреси екземпляра, а в Mi Fitness для пристрою є MAC.
    /// Лише якщо MAC чи хвоста немає — за моделлю «Band N», і тільки коли така модель одна (кольори, NFC і назви різні).
    private func keyDevice(forConnected devices: [MiFitnessKey.Device]) -> MiFitnessKey.Device? {
        guard let name = ble.connectedName?.lowercased(), !name.isEmpty else { return nil }
        if let tail = Self.macTail(ofBandName: name) {
            let byMac = devices.filter { $0.mac.map { Self.macTail(ofMac: $0) == tail } ?? false }
            if let d = byMac.first(where: { $0.key == authKey.lowercased() }) ?? byMac.first { return d }
        }
        let model = Self.bandModel(name).replacingOccurrences(of: " ", with: "")
        guard model.contains("band") else { return nil }
        let sameModel = devices.filter { !$0.name.isEmpty && Self.bandModel($0.name.lowercased()).replacingOccurrences(of: " ", with: "") == model }
        return sameModel.count == 1 ? sameModel[0] : nil
    }

    /// Останні 4 символи MAC із назви Bluetooth: «xiaomi smart band 11 4a85» → «4a85»
    static func macTail(ofBandName name: String) -> String? {
        guard let r = name.range(of: #"[0-9a-fA-F]{4}$"#, options: .regularExpression), name[..<r.lowerBound].last == " " else { return nil }
        return String(name[r]).lowercased()
    }

    static func macTail(ofMac mac: String) -> String? {
        let hex = mac.lowercased().filter { $0.isHexDigit }
        return hex.count >= 4 ? String(hex.suffix(4)) : nil
    }

    /// Підключилися до іншого браслета, а ключі вже знайдено — вибираємо ключ саме для нього.
    private func selectKeyForConnected() {
        guard !foundDevices.isEmpty, let d = keyDevice(forConnected: foundDevices), d.key != authKey.lowercased() else { return }
        authKey = d.key
        keyStatus = String(localized: "Ключ для «\(d.name)» вибрано")
        keyStatusIsError = false
        ble.addLog(String(localized: "Auth key оновлено з даних Mi Fitness"))
        logKeyChoice(d)
    }

    /// У журнал: для якого пристрою вибрано ключ (лише хвости, не весь ключ)
    private func logKeyChoice(_ d: MiFitnessKey.Device) {
        let mac = d.mac.flatMap { Self.macTail(ofMac: $0) } ?? "?"
        let tail = String(d.key.suffix(4))
        ble.addLog(String(localized: "Auth key: «\(d.name)», MAC …\(mac), ключ …\(tail)"))
    }

    private func autoFindKey() {
        guard !busy, !Self.keyScanInFlight, let folder = MiFitnessKey.savedFolder() else { return }
        searchKey(in: folder, quiet: true)
    }

    private func findKey() {
        // Папку вже вибирали — шукаємо одразу, інакше показуємо коротку інструкцію
        guard let folder = MiFitnessKey.savedFolder() else {
            showKeyHelp = true
            return
        }
        searchKey(in: folder)
    }

    private func folderPicked(_ result: Result<URL, Error>) {
        switch result {
        case .failure(let e):
            keyStatus = e.localizedDescription
            keyStatusIsError = true
        case .success(let url):
            MiFitnessKey.saveFolder(url)
            searchKey(in: url)
        }
    }

    /// `quiet`: автоматична перевірка, коли ключ уже є — показуємо лише зміни й помилки.
    private func searchKey(in folder: URL, quiet: Bool = false) {
        if !quiet {
            keyStatus = String(localized: "Пошук…")
            keyStatusIsError = false
        }
        Self.keyScanInFlight = true
        DispatchQueue.global(qos: .userInitiated).async {
            let result = Result { try MiFitnessKey.findDevices(in: folder) }
            let scanLines = MiFitnessKey.lastScanLines
            DispatchQueue.main.async {
                Self.keyScanInFlight = false
                // Повне сканування папки (нестандартна структура даних) — лише в «Режимі розробника»
                for line in scanLines { ble.debug(line) }
                switch result {
                case .success(let devices):
                    foundDevices = devices
                    // Якщо браслет підключено, беремо ключ саме для нього (навіть коли вже вибрано ключ іншого браслета)
                    let match = keyDevice(forConnected: devices)
                        ?? devices.first { $0.key == authKey.lowercased() }
                        ?? devices.first { $0.name.lowercased().contains("band") }
                        ?? devices[0]
                    let changed = match.key != authKey.lowercased()
                    authKey = match.key
                    keyStatus = match.name.isEmpty ? String(localized: "Ключ знайдено") : String(localized: "Ключ знайдено для «\(match.name)»")
                    keyStatusIsError = false
                    if changed { ble.addLog(String(localized: "Auth key оновлено з даних Mi Fitness")); logKeyChoice(match) }
                case .failure(let error):
                    let folderLost = (error as? MiFitnessKey.SearchError).map { $0 != .noKey } ?? false
                    if folderLost {
                        // Папка недоступна (наприклад, iOS скинула дозвіл) — попросимо вибрати знову
                        MiFitnessKey.forgetFolder()
                    }
                    if quiet && folderLost {
                        keyStatus = String(localized: "Доступ до папки Mi Fitness втрачено. Натисніть «Знайти автоматично», щоб вибрати її знову")
                    } else {
                        keyStatus = error.localizedDescription
                    }
                    keyStatusIsError = true
                }
            }
        }
    }

    @MainActor
    private func install(_ face: FaceFile, store: StoreFace? = nil, fromEditor: Bool = false) {
        guard let key = Hex.decode(authKey), key.count == 16 else {
            show(BandError.invalidAuthKey.localizedDescription, error: true)
            return
        }
        busy = true
        bandActions += 1
        installingID = store?.id
        progress = 0
        progressText = String(localized: "Старт…")
        message = nil
        Task { @MainActor in
            do {
                // Оновлюємо екран лише при зміні на 1% або зміні етапу:
                // частин сотні-тисячі, і кожне оновлення перемальовує вкладки
                let throttle = ProgressThrottle()
                await bandPreview.pause()
                let text = try await FaceInstaller(ble: ble).install(face, authKey: key, replace: fromEditor) { value, text in
                    guard throttle.shouldUpdate(value: value, text: text) else { return }
                    progress = value
                    progressText = text
                    if fromEditor { editorInstall.progress = value; editorInstall.text = text }
                }
                // браслет сам вмикає встановлений циферблат — звідки б його не встановили
                bandActions += 1
                confirmedFaceID = face.id
                markActive(face.id)
                editorInstall.onBand.insert(face.id)
                if fromEditor { editorInstall.succeeded() }
                ble.addLog(String(localized: "Готово: \(text)"))
                show(text, error: false)
                if let store {
                    var map = InstalledFaces.parse(installedRaw)
                    map[store.id] = store.version
                    installedRaw = InstalledFaces.encode(map)
                } else {
                    let bytes = Data(face.data), id = face.id, embedded = face.previewImage()
                    Task.detached(priority: .utility) {
                        FaceThumbCache.store(id: id, image: FacePreviews.get(for: bytes)?.main ?? embedded)
                    }
                    var own = Set(ownInstalledRaw.split(separator: ",").map(String.init))
                    own.insert(face.id)
                    ownInstalledRaw = own.sorted().joined(separator: ",")
                }
            } catch {
                ble.addLog(String(localized: "Помилка: \(error.localizedDescription)"))
                show(error.localizedDescription, error: true)
                if store != nil || fromEditor { storeAlert = error.localizedDescription }
                if fromEditor { editorInstall.failed() }
            }
            busy = false
            installingID = nil
            // новий циферблат має з'явитися і в меню «Встановлені»; секунда — браслету на перемикання
            try? await Task.sleep(nanoseconds: 1_000_000_000)
            await syncDeviceFaces(force: true)
        }
    }

    private func show(_ text: String, error: Bool) {
        message = text
        messageIsError = error
    }

    // MARK: - Файли ззовні

    /// Файл .bin / .face / .zip, переданий у застосунок
    private func openExternal(_ url: URL) {
        let scoped = url.startAccessingSecurityScopedResource()
        defer {
            if scoped { url.stopAccessingSecurityScopedResource() }
            // копія в Documents/Inbox більше не потрібна
            if url.path.contains("/Inbox/") { try? FileManager.default.removeItem(at: url) }
        }
        let data = (try? Data(contentsOf: url)) ?? Data()
        switch ArchiveFaces.resolve(data) {
        case .plain: openExternal(data, name: url.lastPathComponent)
        case .single(let item): openExternal(item.data, name: item.name)
        case .choose(let items):
            archiveExternal = true
            archivePick = ArchivePick(name: url.lastPathComponent, items: items)
        case .failed(let text): storeAlert = text
        }
    }

    private func openExternal(_ data: Data, name: String) {
        guard let parsed = try? FaceFile(data: data) else {
            storeAlert = String(localized: "Це не файл циферблата Xiaomi")
            return
        }
        openedFile = OpenedFace(data: data, name: parsed.name ?? (name as NSString).deletingPathExtension, face: parsed)
    }

    private func useOpened(_ f: OpenedFace) {
        face = f.face
        fileName = f.name + ".bin"
        filePreview = f.face.previewImage()
        fileAnimation = nil
        message = nil
        renderFilePreview(f.face)
        tab = .faces
    }

    private func openInEditor(_ f: OpenedFace) {
        do {
            let p = try editorStore.importBin(f.data, name: f.name)
            tab = .editor
            Task { @MainActor in
                try? await Task.sleep(nanoseconds: 350_000_000)
                editorProject = p
            }
        } catch {
            storeAlert = String(localized: "Не вдалося відкрити: \(error.localizedDescription)")
        }
    }

    // MARK: - Редактор

    /// Превʼю вибраного файла з його ресурсів; поки малюється — вбудоване
    private func renderFilePreview(_ file: FaceFile) {
        bandPreview.off(.home)
        let data = Data(file.data)
        fileLooks = nil
        lookStyle = 0
        lookColor = 0
        lookImage = nil
        bandLook = nil
        bandMainLook = nil
        Task { @MainActor in
            let looks = await Task.detached(priority: .userInitiated) { FacePreviews.looks(for: data) }.value
            guard face?.data == file.data else { return }
            fileLooks = looks
        }
        Task { @MainActor in
            // один виклик: картинка й анімація з того самого кешу, що й у магазині
            let (shots, id) = await Task.detached(priority: .userInitiated) { (FacePreviews.get(for: data), PreviewFiles.name(data)) }.value
            // за цей час могли вибрати інший файл
            guard face?.data == file.data else { return }
            if let image = shots?.main ?? filePreview {
                bandMainLook = BandLook(id: "file/" + id, image: image)
                if lookStyle == 0 && lookColor == 0 { bandLook = bandMainLook } else { renderLook() }
            }
            guard let shots else { return }
            filePreview = shots.main
            fileAnimation = shots.gif
        }
    }

    /// Копія циферблата з магазину відкривається в редакторі (з власним ID — оригінал не зміниться)
    private func editCopy(_ item: StoreFace) {
        Task { @MainActor in
            do {
                guard let v = item.remote else { return }
                var transaction: String?
                if let product = item.price {
                    guard item.owned, let t = try await purchases.transaction(for: product) else {
                        storeAlert = String(localized: "Спершу купіть циферблат")
                        return
                    }
                    transaction = t
                }
                let face = try await StoreServer.download(v, transaction: transaction)
                let p = try editorStore.importBin(Data(face.data), name: item.name, asCopy: true)
                tab = .editor
                // спершу вкладка, потім редактор поверх неї
                try? await Task.sleep(nanoseconds: 350_000_000)
                editorProject = p
            } catch {
                storeAlert = String(localized: "Не вдалося відкрити: \(error.localizedDescription)")
            }
        }
    }

    /// Циферблат із редактора: стає вибраним файлом на вкладці «Циферблати» і одразу встановлюється,
    /// якщо пристрій готовий; інакше — підказка, що зробити
    /// Циферблат з вкладки «Редактор»: встановлюється одразу, прогрес — під його карткою (як у магазині), без переходу на іншу вкладку
    private func installFromEditor(_ data: Data, name: String) {
        guard let parsed = try? FaceFile(data: data) else {
            storeAlert = String(localized: "Не вдалося підготувати циферблат до встановлення")
            editorInstall.failed()
            return
        }
        guard !busy else {
            storeAlert = String(localized: "Зачекайте, поки завершиться встановлення")
            editorInstall.failed()
            return
        }
        guard keyValid else {
            storeAlert = String(localized: "Спершу додайте ключ пристрою")
            storeAlertOpensKey = true
            editorInstall.failed()
            return
        }
        guard ble.connectedID != nil && ble.servicesReady else {
            storeAlert = String(localized: "Спершу підключіть пристрій на вкладці «Циферблати»")
            storeAlertGoTo = .faces
            editorInstall.failed()
            return
        }
        install(parsed, fromEditor: true)
    }
}

private extension Text {
    /// Текст кнопки в блоці встановлення: один рядок, компактний шрифт, на всю ширину.
    func buttonText() -> some View {
        // без minimumScaleFactor: у картці зі стилями й кольорами SwiftUI зменшував написи (і кнопки) без потреби;
        // написи короткі й уміщаються повністю
        self.font(.subheadline.weight(.semibold))
            .lineLimit(1)
            .frame(maxWidth: .infinity)
            .padding(.vertical, 4)
    }
}

/// Рядок налаштувань зі значком у кольоровому квадраті (фіксована ширина — однакові відступи й роздільники).
/// Плитки налаштувань: колір (градієнт згори донизу) і значок.
/// Профіль градієнта виміряно з прикладу: світлий довше тримається вгорі, темніє ближче до низу.
/// Кольори однакові для світлої й темної теми; масиви створюються один раз.
enum SettingsTile {
    case key, log, theme, language, version, restore, privacy, beta

    private static func rgb(_ hex: UInt32) -> Color {
        Color(red: Double(hex >> 16 & 0xFF) / 255, green: Double(hex >> 8 & 0xFF) / 255, blue: Double(hex & 0xFF) / 255)
    }
    private static let keyColors = [rgb(0x31D059), rgb(0x31C857), rgb(0x2BAD4C)]
    private static let logColors = [rgb(0x2D94FF), rgb(0x2690FF), rgb(0x057FFF)]
    private static let themeColors = [rgb(0xFCBB30), rgb(0xF9AB2C), rgb(0xF89004)]   // яскравіший помаранчевий (насиченість +25%)
    private static let languageColors = [rgb(0xC777EF), rgb(0xC473EC), rgb(0xB756E8)]
    private static let versionColors = [rgb(0x9D9DA0), rgb(0x9A9A9C), rgb(0x89898C)]
    private static let restoreColors = [rgb(0xFF6483), rgb(0xFF5578), rgb(0xE93D66)]
    private static let privacyColors = [rgb(0x6B7CFF), rgb(0x5B6CF5), rgb(0x4452E0)]
    private static let betaColors = [rgb(0xFF8A4C), rgb(0xFF7A33), rgb(0xEC6419)]

    var colors: [Color] {
        switch self {
        case .key: return Self.keyColors
        case .log: return Self.logColors
        case .theme: return Self.themeColors
        case .language: return Self.languageColors
        case .version: return Self.versionColors
        case .restore: return Self.restoreColors
        case .privacy: return Self.privacyColors
        case .beta: return Self.betaColors
        }
    }

    /// Значок у плитці 30 pt; розміри в пікселях (3x) парні, тож він стоїть рівно по центру
    @ViewBuilder var glyph: some View {
        switch self {
        case .key: KeyGlyph().frame(width: 28.0 / 3, height: 58.0 / 3)
        case .log: DocGlyph().frame(width: 46.0 / 3, height: 58.0 / 3)
        case .theme: ThemeGlyph().frame(width: 20, height: 20)
        case .language: GlobeGlyph().frame(width: 20, height: 20)
        case .version: InfoGlyph().frame(width: 20, height: 20)
        case .restore: RestoreGlyph().frame(width: 20, height: 20)
        case .privacy: ShieldGlyph().frame(width: 20, height: 20)
        case .beta: Image(systemName: "wand.and.stars").font(.system(size: 15, weight: .semibold)).foregroundStyle(.white)
        }
    }
}

struct SettingsLabel: View {
    let title: LocalizedStringKey
    let tile: SettingsTile
    @Environment(\.displayScale) private var displayScale

    init(_ title: LocalizedStringKey, tile: SettingsTile) {
        self.title = title; self.tile = tile
    }

    private static let strokeGradient = LinearGradient(colors: [.white.opacity(0.4), .white.opacity(0.22)],
                                                       startPoint: .top, endPoint: .bottom)

    var body: some View {
        Label {
            Text(title)
        } icon: {
            ZStack {
                let shape = RoundedRectangle(cornerRadius: 8.3, style: .continuous)
                shape
                    .fill(LinearGradient(colors: tile.colors, startPoint: .top, endPoint: .bottom))
                    // Обводка в 1 фізичний піксель, майже рівномірна (як у прикладі)
                    .overlay(shape.strokeBorder(Self.strokeGradient, lineWidth: 1 / displayScale))
                tile.glyph.neverMirrored()
            }
            .frame(width: 30, height: 30)
        }
    }
}

/// Останні рядки журналу; сам стежить за змінами, тож решта екрана не перемальовується.
struct LogLinesView: View {
    @ObservedObject var store: BandLog

    var body: some View {
        if !store.lines.isEmpty {
            VStack(alignment: .leading, spacing: 4) {
                ForEach(Array(store.lines.suffix(200).enumerated()), id: \.offset) { _, line in
                    Text(line)
                }
            }
            .font(.system(.caption2, design: .monospaced))
            .textSelection(.enabled)
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.top, -14.6)
            .padding(.bottom, 2)
            .listRowSeparator(.hidden)
            // записи журналу — латиницею й кирилицею: зліва направо в усіх мовах
            .neverMirrored()
        }
    }
}

/// Суцільний глобус із прорізами (дві паралелі й меридіан) для плитки «Мова».
struct GlobeGlyph: View {
    var body: some View {
        GeometryReader { geo in
            let d = min(geo.size.width, geo.size.height)
            let gap = d * 0.085
            ZStack {
                Circle().fill(Color.white)
                // Паралелі
                ForEach([-0.19, 0.19], id: \.self) { k in
                    Rectangle()
                        .frame(width: d, height: gap)
                        .offset(y: d * k)
                        .blendMode(.destinationOut)
                }
                // Меридіан: вузький еліпс, ширший за висоту кола, щоб дуги йшли майже прямо
                Ellipse()
                    .stroke(lineWidth: gap)
                    .frame(width: d * 0.46, height: d * 1.16)
                    .blendMode(.destinationOut)
            }
            .frame(width: d, height: d)
            .compositingGroup()
        }
    }
}

/// Коло з лівою зафарбованою половиною (тема), точно 20×20 pt.
struct ThemeGlyph: View {
    var body: some View {
        GeometryReader { geo in
            let d = min(geo.size.width, geo.size.height)
            let ring = d * 0.1
            let gap = d * 0.09
            ZStack {
                Circle().strokeBorder(Color.white, lineWidth: ring)
                // Ліва половина внутрішнього кола
                Circle()
                    .fill(Color.white)
                    .frame(width: d - 2 * (ring + gap), height: d - 2 * (ring + gap))
                    .mask(
                        HStack(spacing: 0) {
                            Rectangle()
                            Color.clear
                        }
                    )
            }
            .frame(width: d, height: d)
        }
    }
}

/// Суцільне коло з прорізаною круговою стрілкою ↺ (відновити покупки), точно 20×20 pt.
/// Дуга починається зліва (180°) і йде проти годинникової; голівка на кінці, основа по центру дуги.
struct RestoreGlyph: View {
    var body: some View {
        GeometryReader { geo in
            let d = min(geo.size.width, geo.size.height)
            let c = d / 2, r = d * 0.27
            let headLen = d * 0.20, headHalf = d * 0.14
            let endAngle = 490.0 * .pi / 180 - headLen * 0.9 / r      // кут (математичний) кінця дуги, де основа голівки
            ZStack {
                Circle().fill(Color.white)
                ZStack {
                    Path { p in
                        var a = 180.0 * .pi / 180
                        p.move(to: CGPoint(x: c + r * cos(a), y: c - r * sin(a)))
                        while a < endAngle {
                            a = min(a + 0.03, endAngle)
                            p.addLine(to: CGPoint(x: c + r * cos(a), y: c - r * sin(a)))
                        }
                    }
                    .stroke(Color.white, style: StrokeStyle(lineWidth: d * 0.095, lineCap: .butt, lineJoin: .round))
                    Path { p in
                        let e = CGPoint(x: c + r * cos(endAngle), y: c - r * sin(endAngle))
                        let t = CGPoint(x: -sin(endAngle), y: -cos(endAngle))
                        let n = CGPoint(x: -t.y, y: t.x)
                        p.move(to: CGPoint(x: e.x + t.x * headLen, y: e.y + t.y * headLen))
                        p.addLine(to: CGPoint(x: e.x + n.x * headHalf, y: e.y + n.y * headHalf))
                        p.addLine(to: CGPoint(x: e.x - n.x * headHalf, y: e.y - n.y * headHalf))
                        p.closeSubpath()
                    }
                    .fill(Color.white)
                }
                .blendMode(.destinationOut)
            }
            .frame(width: d, height: d)
            .compositingGroup()
        }
    }
}

/// Суцільний щит із прорізаною галочкою (конфіденційність), точно 20×20 pt.
struct ShieldGlyph: View {
    var body: some View {
        GeometryReader { geo in
            let d = min(geo.size.width, geo.size.height)
            let k = 0.5523
            let pt: (Double, Double) -> CGPoint = { x, y in CGPoint(x: d * x, y: d * y) }
            ZStack {
                Path { p in
                    p.move(to: pt(0.12, 0.17))
                    p.addLine(to: pt(0.50, 0.03))
                    p.addLine(to: pt(0.88, 0.17))
                    p.addLine(to: pt(0.88, 0.54))
                    p.addCurve(to: pt(0.50, 0.98), control1: pt(0.88, 0.54 + 0.44 * k), control2: pt(0.50 + 0.38 * k, 0.98))
                    p.addCurve(to: pt(0.12, 0.54), control1: pt(0.50 - 0.38 * k, 0.98), control2: pt(0.12, 0.54 + 0.44 * k))
                    p.closeSubpath()
                }
                .fill(Color.white)
                Path { p in
                    p.move(to: pt(0.33, 0.50))
                    p.addLine(to: pt(0.46, 0.63))
                    p.addLine(to: pt(0.69, 0.36))
                }
                .stroke(Color.white, style: StrokeStyle(lineWidth: d * 0.095, lineCap: .round, lineJoin: .round))
                .blendMode(.destinationOut)
            }
            .frame(width: d, height: d)
            .compositingGroup()
        }
    }
}

/// Суцільне коло з прорізаною літерою «i» (версія), точно 20×20 pt.
struct InfoGlyph: View {
    var body: some View {
        GeometryReader { geo in
            let d = min(geo.size.width, geo.size.height)
            ZStack {
                Circle().fill(Color.white)
                // Крапка
                Circle()
                    .frame(width: d * 0.14, height: d * 0.14)
                    .offset(y: -d * 0.22)
                    .blendMode(.destinationOut)
                // Ніжка
                Capsule()
                    .frame(width: d * 0.12, height: d * 0.36)
                    .offset(y: d * 0.1)
                    .blendMode(.destinationOut)
            }
            .frame(width: d, height: d)
            .compositingGroup()
        }
    }
}

/// Ключ: кругла головка з отвором, стрижень і два зубці. Малюється точно у своїй рамці.
struct KeyGlyph: View {
    var body: some View {
        GeometryReader { geo in
            let w = geo.size.width, h = geo.size.height
            let s = w * 0.36, th = h * 0.085
            ZStack(alignment: .topLeading) {
                Circle().frame(width: w, height: w)
                RoundedRectangle(cornerRadius: s / 2)
                    .frame(width: s, height: h - w * 0.8)
                    .offset(x: w / 2 - s / 2, y: w * 0.8)
                Capsule()
                    .frame(width: w * 0.92 - w / 2, height: th)
                    .offset(x: w / 2, y: h * 0.60)
                Capsule()
                    .frame(width: w * 0.80 - w / 2, height: th)
                    .offset(x: w / 2, y: h * 0.77)
                Circle()
                    .frame(width: w * 0.34, height: w * 0.34)
                    .offset(x: w / 2 - w * 0.17, y: w * 0.42 - w * 0.17)
                    .blendMode(.destinationOut)
            }
            .foregroundStyle(Color.white)
            .frame(width: w, height: h, alignment: .topLeading)
            .compositingGroup()
        }
    }
}

/// Аркуш журналу: загнутий куточок і три рядки тексту. Малюється точно у своїй рамці.
struct DocGlyph: View {
    var body: some View {
        GeometryReader { geo in
            let w = geo.size.width, h = geo.size.height
            let f = w * 0.36, g = w * 0.07, r = w * 0.17
            let lh = h * 0.068, lx = w * 0.24, lw = w * 0.52
            ZStack(alignment: .topLeading) {
                // Аркуш із вирізом під куточок
                Path { p in
                    p.move(to: CGPoint(x: r, y: 0))
                    p.addLine(to: CGPoint(x: w - f - g, y: 0))
                    p.addLine(to: CGPoint(x: w - f - g, y: f + g))
                    p.addLine(to: CGPoint(x: w, y: f + g))
                    p.addLine(to: CGPoint(x: w, y: h - r))
                    p.addQuadCurve(to: CGPoint(x: w - r, y: h), control: CGPoint(x: w, y: h))
                    p.addLine(to: CGPoint(x: r, y: h))
                    p.addQuadCurve(to: CGPoint(x: 0, y: h - r), control: CGPoint(x: 0, y: h))
                    p.addLine(to: CGPoint(x: 0, y: r))
                    p.addQuadCurve(to: CGPoint(x: r, y: 0), control: CGPoint(x: 0, y: 0))
                    p.closeSubpath()
                }
                // Загнутий куточок
                Path { p in
                    p.move(to: CGPoint(x: w - f, y: 0))
                    p.addLine(to: CGPoint(x: w, y: f))
                    p.addLine(to: CGPoint(x: w - f + r * 0.6, y: f))
                    p.addQuadCurve(to: CGPoint(x: w - f, y: f - r * 0.6), control: CGPoint(x: w - f, y: f))
                    p.closeSubpath()
                }
                // Рядки тексту
                ForEach(Array([(0.5, 1.0), (0.66, 1.0), (0.82, 0.62)].enumerated()), id: \.offset) { _, line in
                    Capsule()
                        .frame(width: lw * line.1, height: lh)
                        .offset(x: lx, y: h * line.0 - lh / 2)
                        .blendMode(.destinationOut)
                }
            }
            .foregroundStyle(Color.white)
            .frame(width: w, height: h, alignment: .topLeading)
            .compositingGroup()
        }
    }
}

/// Пропускає дрібні оновлення прогресу: лише нові відсотки або новий етап.
final class ProgressThrottle {
    private var lastPercent = -1
    private var lastStage = ""

    func shouldUpdate(value: Double, text: String) -> Bool {
        let percent = Int(value * 100)
        // Етап — текст без лічильника частин («Передача 12/400» → «Передача»)
        let stage = text.split(separator: " ").first.map(String.init) ?? text
        defer { lastPercent = percent; lastStage = stage }
        return percent != lastPercent || stage != lastStage || value >= 1
    }
}

