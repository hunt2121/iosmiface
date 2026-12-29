// SPDX-License-Identifier: LicenseRef-BandFace
package com.bandface.kit

/** Батарея: заряд, чи заряджається, коли заряджали востаннє (секунди). null — браслет не повідомив */
class BandInfo(val battery: Int? = null, val charging: Boolean = false, val lastCharge: Long? = null)

/** Короткі запити й дії у відкритому сеансі: список циферблатів, батарея, вибір, видалення */
class BandState(private val session: BandSession, private val timeoutMs: Long = 3000) {
    suspend fun faces(): List<WatchfaceEntry> = WatchfaceEntry.list(session.command(Command.watchfaceListRequest(), timeoutMs))

    /** 2/1: System(4).power(2).battery(1): заряд(1), стан(2: 1 — заряджається), остання зарядка(3).час(2) */
    suspend fun battery(): BandInfo {
        val b = session.command(Command.batteryRequest(), timeoutMs).root.message(listOf(4, 2, 1)) ?: return BandInfo()
        return BandInfo(b.varint(1)?.takeIf { it in 0..100 }?.toInt(), b.varint(2) == 1L, b.message(3)?.varint(2)?.takeIf { it > 0 })
    }

    /** null — браслет підтвердив; інакше — що на ньому насправді */
    suspend fun activate(id: String): List<WatchfaceEntry>? {
        val result = session.command(Command.activateWatchface(id), timeoutMs).root.varint(listOf(6, 4))
        return if (result == null || result == 1L) null else faces()
    }

    /** Повертає новий список: за ним видно, чи браслет справді видалив. Відповідь на саму команду не обов'язкова */
    suspend fun delete(id: String): List<WatchfaceEntry> {
        try { session.command(Command.deleteWatchface(id), timeoutMs) } catch (e: BandError) { if (e.kind != ErrorKind.TIMEOUT) throw e }
        return faces()
    }
}
