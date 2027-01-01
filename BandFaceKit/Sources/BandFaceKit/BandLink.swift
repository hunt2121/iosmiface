// SPDX-License-Identifier: LicenseRef-BandFace
//
// Одна довга сесія на всі екрани й черга дій. Перевірка ключа, шифрування й команди — ті самі, що в разових
// сесіях (`WatchfaceInstaller`, `RpkInstaller`): тут лише те, коли сесія відкривається й закривається.
// Не вдалося у відкритій сесії — вона закривається, і дія повторюється в новій; востаннє — з паузами, як раніше.

import Foundation

public actor BandLink {
    public struct Configuration: Sendable {
        public var phoneInfo: [UInt8]?
        /// Команди після автентифікації (як Mi Fitness)
        public var commandsAfterAuth: [[UInt8]] = []
        /// Стільки часу без дій — і сесія закривається, щоб не заважати Mi Fitness
        public var idleTimeout: Duration = .seconds(30)
        /// Відповідь на команду у вже відкритій сесії: довше мовчання означає, що сесії на браслеті вже немає
        public var reusedTimeout: Duration = .seconds(1)
        public var freshTimeout: Duration = .seconds(4)
        /// Очікування відповіді на команди після автентифікації: звичайний і повільний (запасний) шлях
        public var afterAuthTimeout: Duration = .milliseconds(700)
        public var slowAfterAuthTimeout: Duration = .seconds(3)
        public var slowPause: Duration = .milliseconds(500)
        /// Передача циферблата обірвалася: скільки разів продовжити самим і через скільки після обриву
        public var transferRetries = 5
        public var transferPause: Duration = .seconds(1)
        /// Браслет тримає обірвану передачу до 30 с (WatchfaceInstaller.busyWait)
        public var transferBusyWait: Duration = .seconds(35)
        public var log: (@Sendable (String) -> Void)?
        public init() {}
    }

    public enum LinkError: Error, Sendable, Equatable {
        /// Перемикання скасовано новішим натисканням
        case superseded
    }

    private let makeSession: @Sendable () async throws -> BandSession
    private let onSessionEnd: @Sendable () async -> Void
    private let configuration: Configuration

    private var session: BandSession?
    /// Ключ, який браслет прийняв востаннє
    private var sessionKey: [UInt8] = []
    /// На браслеті працює інший застосунок (Mi Fitness): після поточної дії сесію не використовуємо
    private var yielding = false
    private var idleTask: Task<Void, Never>?
    private var activation = 0
    /// Превʼю на браслеті (BandPreview.swift): наш застосунок на цьому браслеті, чи відкрито його, номер картинки.
    /// `previewTurn` зростає, коли картинку, що передається, треба кинути: користувач щось натиснув або вибрав інший циферблат
    var previewApp: RpkInfo?
    var previewOpen = false
    var previewShowing = false
    var previewNumber = 0
    var previewTurn = 0
    /// Застосунок на браслеті може відповісти не одразу: дожовує кинуту передачу
    var previewBusy = false

    /// `makeSession` створює сесію й підписує її на дані браслета (кожен виклик — нова сесія).
    /// `onSessionEnd` — відписати: закрита сесія не повинна підтверджувати кадри, призначені Mi Fitness.
    public init(configuration: Configuration = Configuration(), onSessionEnd: @escaping @Sendable () async -> Void = {},
                makeSession: @escaping @Sendable () async throws -> BandSession) {
        self.configuration = configuration
        self.onSessionEnd = onSessionEnd
        self.makeSession = makeSession
    }

    // MARK: - Черга

    private var running = false
    private var userQueue: [CheckedContinuation<Void, Never>] = []
    private var backgroundQueue: [CheckedContinuation<Void, Never>] = []

    /// Дії виконуються по одній; дія користувача йде перед фоновим читанням, що ще не почалося.
    func acquire(user: Bool) async {
        if user { previewTurn += 1 }
        idleTask?.cancel()
        idleTask = nil
        guard running else { running = true; return }
        await withCheckedContinuation { c in
            if user { userQueue.append(c) } else { backgroundQueue.append(c) }
        }
    }

    func release() {
        if !userQueue.isEmpty { userQueue.removeFirst().resume(); return }
        if !backgroundQueue.isEmpty { backgroundQueue.removeFirst().resume(); return }
        running = false
        guard session != nil else { return }
        // Поруч працює Mi Fitness — не тримаємо браслет, закриваємо одразу після дії, як раніше
        let timeout: Duration = yielding ? .zero : configuration.idleTimeout
        idleTask = Task { [weak self] in
            try? await Task.sleep(for: timeout)
            guard !Task.isCancelled else { return }
            await self?.closeIfIdle()
        }
    }

    private func closeIfIdle(silently: Bool = false) async {
        guard !running, session != nil else { return }
        await acquire(user: true)
        await drop(silently: silently)
        release()
    }

    // MARK: - Сесія

    /// Mi Fitness почав працювати з браслетом. Без дій — відпускаємо сесію, не закриваючи: на браслеті вже його сесія,
    /// і закриття розірвало б її. Посеред дії — закінчуємо й закриваємо, як у разових сесіях.
    public func yieldToOtherApp() async {
        yielding = true
        await closeIfIdle(silently: true)
    }

    /// Закриває сесію після поточної дії (згортання застосунку, відключення).
    public func close() async {
        await hidePreviewNow()
        await acquire(user: true)
        await drop()
        release()
    }

    private func drop(silently: Bool = false) async {
        guard let old = session else { return }
        session = nil
        // превʼю на браслеті закриваємо разом із сесією: інакше воно висіло б там ще кілька секунд
        if previewOpen, !silently, let previewApp {
            try? await old.sendCommandWithoutReply(Command.messageToApp(previewApp, "X"))
        }
        previewApp = nil
        previewOpen = false
        if silently { await old.connectionLost() } else { await old.close() }
        await onSessionEnd()
    }

    /// Відкрита сесія спільна для всіх дій: браслет її вже прийняв, тож ключ удруге не звіряємо
    func ready() async -> BandSession? {
        guard let session, !yielding else { return nil }
        guard await session.state == .authenticated, await !session.closedByBand else { return nil }
        return session
    }

    /// Переданий ключ не підійшов — відкриваємо з тим, який браслет уже приймав
    private func open(authKey: [UInt8], slow: Bool) async throws -> BandSession {
        do { return try await start(authKey: authKey, slow: slow) }
        catch BandError.authKeyMismatch where !sessionKey.isEmpty && sessionKey != authKey {
            return try await start(authKey: sessionKey, slow: slow)
        }
    }

    private func start(authKey: [UInt8], slow: Bool) async throws -> BandSession {
        await drop()
        yielding = false
        let fresh = try await makeSession()
        do {
            try await fresh.open()
            try await fresh.authenticate(authKey: authKey, phoneInfo: configuration.phoneInfo)
        } catch {
            await fresh.close()
            await onSessionEnd()
            throw error
        }
        for body in configuration.commandsAfterAuth {
            _ = try? await fresh.command(body, timeout: slow ? configuration.slowAfterAuthTimeout : configuration.afterAuthTimeout)
        }
        if slow { try? await Task.sleep(for: configuration.slowPause) }
        session = fresh
        sessionKey = authKey
        return fresh
    }

    /// Помилки зв'язку, після яких є сенс повторити дію в новій сесії. Відмову самого браслета не повторюємо.
    private static func isLinkProblem(_ error: Error) -> Bool {
        switch error as? BandError {
        case .timeout, .sessionNotOpen, .notAuthenticated, .cancelled, .disconnected: return true
        default: return false
        }
    }

    /// Дія у відкритій сесії; сесії вже немає — у новій; не вийшло й там — у новій з паузами, як раніше.
    /// `retry` — чи можна ще повторювати. Невдале відкриття сесії не повторюємо: перше спарювання чекає людину.
    func perform<T: Sendable>(
        authKey: [UInt8], user: Bool, retry: @Sendable () -> Bool = { true },
        _ body: @Sendable (_ session: BandSession, _ reused: Bool) async throws -> T
    ) async throws -> T {
        await acquire(user: user)
        defer { release() }
        if let session = await ready() {
            do { return try await body(session, true) }
            catch where Self.isLinkProblem(error) && retry() && !Task.isCancelled { await drop(silently: true) }
            catch { return try await fail(error) }
        }
        do { return try await body(try await open(authKey: authKey, slow: false), false) }
        catch where session != nil && Self.isLinkProblem(error) && retry() && !Task.isCancelled {}
        catch { return try await fail(error) }
        do { return try await body(try await open(authKey: authKey, slow: true), false) }
        catch { return try await fail(error) }
    }

    /// Після невдалої дії невідомо, у якому стані браслет: наступна почне з чистої сесії.
    private func fail<T>(_ error: Error) async throws -> T {
        if error as? LinkError != .superseded, !(error is BandPreview.Failure) { await drop() }
        throw error
    }

    private func timeout(_ reused: Bool) -> Duration { reused ? configuration.reusedTimeout : configuration.freshTimeout }

    /// Перед довгою дією у вже відкритій сесії: чи браслет ще відповідає (інакше чекали б по 10 с на команду).
    private func probe(_ session: BandSession, _ reused: Bool) async throws {
        if reused { _ = try await session.command(Command.batteryRequest(), timeout: configuration.reusedTimeout) }
    }

    // MARK: - Дії

    /// Циферблати на браслеті.
    public func faces(authKey: [UInt8]) async throws -> [WatchfaceInfo] {
        try await perform(authKey: authKey, user: false) { session, reused in try await Self.faces(session, await self.timeout(reused)) }
    }

    /// Батарея й список застосунків: окремо від циферблатів, щоб дія користувача не чекала на них.
    public func details(authKey: [UInt8]) async throws -> (info: BandInfo, apps: [RpkInfo]?) {
        try await perform(authKey: authKey, user: false) { session, _ in
            let info = await session.batteryInfo()
            let apps = try? await RpkOperations(session: session).list()
            return (info, apps)
        }
    }

    private static func faces(_ session: BandSession, _ timeout: Duration) async throws -> [WatchfaceInfo] {
        WatchfaceEntry.list(from: try await session.command(Command.watchfaceListRequest(), timeout: timeout)).map(WatchfaceInfo.init(entry:))
    }

    /// Перемикає циферблат. nil — браслет підтвердив, список не читали; інакше — прочитаний список.
    /// Кілька натискань поспіль: браслет отримує лише останнє, решта — `LinkError.superseded`.
    public func activate(id: String, authKey: [UInt8]) async throws -> [WatchfaceInfo]? {
        activation += 1
        let mine = activation
        return try await perform(authKey: authKey, user: true) { session, reused in
            let timeout = await self.timeout(reused)
            guard await self.activation == mine else { throw LinkError.superseded }
            do {
                try await session.activateWatchface(id: id, timeout: timeout)
                return nil
            } catch BandError.activationFailed {
                return try await Self.faces(session, timeout)
            }
        }
    }

    /// Видаляє циферблат і повертає новий список: за ним видно, чи браслет справді його видалив.
    public func delete(id: String, authKey: [UInt8]) async throws -> [WatchfaceInfo] {
        try await perform(authKey: authKey, user: true) { session, reused in
            let timeout = await self.timeout(reused)
            _ = try? await session.command(Command.deleteWatchface(id: id), timeout: timeout)
            return try await Self.faces(session, timeout)
        }
    }

    /// Обрив посеред передачі, після якого її можна продовжити: збій зв'язку або браслет сам кинув прийом.
    private static func isInterruption(_ error: Error) -> Bool {
        if isLinkProblem(error) { return true }
        switch error as? BandError {
        case .installAborted, .uploadRejected, .sessionOpenFailed, .notConnected, .characteristicNotFound: return true
        default: return false
        }
    }

    /// Встановлює циферблат. Збій до початку передачі — повтор у новій сесії. Обрив посеред передачі — до
    /// `transferRetries` разів продовжуємо з місця, яке пам'ятає браслет; про це `onPhase` не повідомляє.
    /// `canResume` — перед кожним продовженням: відновити зв'язок; false — не продовжувати.
    public func install(_ face: FaceFile, authKey: [UInt8], replaceExisting: Bool = false,
                        canResume: @Sendable () async -> Bool = { true },
                        onPhase: (@Sendable (InstallPhase) -> Void)? = nil) async throws {
        let transfer = Transfer(onPhase: onPhase)
        let id = face.id
        var options = WatchfaceInstaller()
        options.replaceExisting = replaceExisting
        activation += 1   // перемикання, що ще чекає в черзі, вже неактуальне: новий циферблат увімкнеться сам
        onPhase?(.connecting)
        var already = false
        var tries = 0
        var broken: Error?
        while true {
            let installer = options
            do {
                already = try await send(face, authKey: authKey, installer: installer, transfer: transfer) && tries == 0
                break
            } catch {
                // Нова сесія не відкрилася — причина однаково в обриві, про нього й кажемо
                let error = (error as? BandError) == .sessionOpenFailed ? broken ?? error : error
                broken = error
                guard transfer.interrupted, Self.isInterruption(error) else { throw error }
                if tries < configuration.transferRetries, !Task.isCancelled {
                    tries += 1
                    configuration.log?("file: interrupted (\(error)), resuming \(tries)/\(configuration.transferRetries)")
                    try? await Task.sleep(until: transfer.brokenAt + configuration.transferPause, clock: .continuous)
                    if !Task.isCancelled, await canResume() {
                        // стару версію вже видалено: якщо циферблат є, його щойно прийнято
                        options.replaceExisting = false
                        options.busyWait = configuration.transferBusyWait
                        continue
                    }
                }
                guard Self.isLinkProblem(error), let list = try? await faces(authKey: authKey),
                      list.contains(where: { $0.id == id && $0.isActive }) else { throw error }
                break
            }
        }
        onPhase?(.done(alreadyInstalled: already))
    }

    private func send(_ face: FaceFile, authKey: [UInt8], installer: WatchfaceInstaller, transfer: Transfer) async throws -> Bool {
        try await perform(authKey: authKey, user: true, retry: { !transfer.started }) { session, reused in
            do {
                try await self.probe(session, reused)
                // Ті самі запити, що й у разовій сесії (2/2, 2/1), тільки без довгого очікування
                try await session.sendCommandWithoutReply(Command.deviceInfoRequest())
                if !reused { _ = try? await session.command(Command.batteryRequest(), timeout: .seconds(1)) }
                return try await installer.installOpen(face, session: session, onDelivered: { transfer.delivered() }) { transfer.report($0) }
            } catch {
                transfer.stopped()
                throw error
            }
        }
    }

    // MARK: - Застосунки .rpk

    public func rpkList(authKey: [UInt8]) async throws -> [RpkInfo] {
        try await perform(authKey: authKey, user: true) { session, _ in try await RpkOperations(session: session).list() }
    }

    public func installRpk(_ file: RpkFile, update: Bool = false, authKey: [UInt8],
                           progress: (@Sendable (Int, Int) -> Void)? = nil) async throws -> [RpkInfo] {
        let sending = LockedFlag()
        previewApp = nil
        return try await perform(authKey: authKey, user: true, retry: { !sending.value }) { session, reused in
                try await self.probe(session, reused)
            return try await RpkOperations(session: session).install(file, update: update) { sent, total in
                sending.set()
                progress?(sent, total)
            }
        }
    }

    public func deleteRpk(_ app: RpkInfo, authKey: [UInt8]) async throws -> [RpkInfo] {
        previewApp = nil
        previewOpen = false
        return try await perform(authKey: authKey, user: true) { session, _ in try await RpkOperations(session: session).delete(app) }
    }
}

/// Хід передачі циферблата крізь усі продовження: обриви назовні не видно, показане не йде назад.
private final class Transfer: @unchecked Sendable {
    private let lock = NSLock()
    private let onPhase: (@Sendable (InstallPhase) -> Void)?
    private var total = 0, shown = 0, began = false, done = false
    private var time = ContinuousClock.now

    init(onPhase: (@Sendable (InstallPhase) -> Void)?) { self.onPhase = onPhase }

    var started: Bool { lock.withLock { began } }
    /// Передача почалася, але браслет підтвердив не весь файл
    var interrupted: Bool { lock.withLock { began && !done } }
    var brokenAt: ContinuousClock.Instant { lock.withLock { time } }
    func delivered() { lock.withLock { done = true } }
    func stopped() { lock.withLock { time = .now } }

    func report(_ phase: InstallPhase) {
        let visible: InstallPhase? = lock.withLock {
            switch phase {
            case .uploading(let sent, let left):
                guard began else { began = true; total = left; shown = sent; return phase }
                // Після обриву лишається менше частин: рахуємо від початкової кількості
                let now = total - left + sent
                guard now > shown else { return nil }
                shown = now
                return .uploading(sent: now, total: total)
            case .requestingInstall, .removingOldVersion: return began ? nil : phase
            default: return phase
            }
        }
        if let visible { onPhase?(visible) }
    }
}

private final class LockedFlag: @unchecked Sendable {
    private let lock = NSLock()
    private var flag = false
    var value: Bool { lock.lock(); defer { lock.unlock() }; return flag }
    func set() { lock.lock(); flag = true; lock.unlock() }
}
