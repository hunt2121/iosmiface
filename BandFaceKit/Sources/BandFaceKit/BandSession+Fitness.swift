// SPDX-License-Identifier: MIT
//
// Високорівневі виклики SpO2 і даних здоров'я поверх BandSession.

import Foundation

extension BandSession {
    /// (8,8): прочитати налаштування SpO2.
    public func readSpO2Settings() async throws -> SpO2Settings {
        let response = try await command(SpO2Settings.readRequest())
        guard let settings = SpO2Settings(response: response) else {
            throw BandError.malformedResponse("8/8 without zxa")
        }
        return settings
    }

    /// Читає конфіг, змінює одне поле, надсилає весь конфіг (8,9) і перечитує (8,8):
    /// повертає те, що справді стоїть на браслеті.
    public func changeSpO2(_ change: SpO2Settings.Change) async throws -> SpO2Settings {
        let current = try await readSpO2Settings()
        let body = try current.writeRequest(change)
        _ = try await command(body)
        return try await readSpO2Settings()
    }

    /// (8,1) + (8,2): ID даних, з яких читаємо SpO2 (разові вимірювання й поминутні записи), без повторів.
    public func listSpO2DataIDs() async throws -> [FitnessDataID] {
        let today = try await command(FitnessCommands.todayIDs())
        let history = try await command(FitnessCommands.historyIDs())
        var seen = Set<FitnessDataID>()
        return (FitnessCommands.parseIDList(today) + FitnessCommands.parseIDList(history))
            .filter { $0.carriesSpO2 && seen.insert($0).inserted }
    }
}
