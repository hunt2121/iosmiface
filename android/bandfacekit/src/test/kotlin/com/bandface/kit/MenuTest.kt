// SPDX-License-Identifier: LicenseRef-BandFace
package com.bandface.kit

import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

/** Дії меню «Встановлені» в одному сеансі: список, батарея, вибір, видалення, застосунок прев'ю й показ картинки */
class MenuTest {
    private val key = ByteArray(16) { it.toByte() }
    private val rpk = AppFile(File("../app/src/main/res/raw/preview_app.rpk").readBytes())

    private fun band(test: suspend (FakeBand, BandSession) -> Unit) = runBlocking {
        val band = FakeBand(key)
        val session = BandSession(band)
        band.session = session
        session.open()
        session.authenticate(key)
        test(band, session)
        assertEquals(1, band.opens)
        assertTrue(session.isReady)
        session.dispose()
    }

    @Test fun faces() = band { band, session ->
        band.faces += listOf(WatchfaceEntry("1", true, true, "One"), WatchfaceEntry("2", false, true, "Two"))
        val state = BandState(session, 300)
        assertEquals(listOf("One", "Two"), state.faces().map { it.name })
        assertNull(state.activate("2"))
        assertEquals("2", state.faces().single { it.isActive }.id)
        assertEquals(2, state.activate("9")!!.size)   // браслет відмовив — ось що на ньому насправді
        assertEquals(listOf("2"), state.delete("1").map { it.id })
        val info = state.battery()
        assertEquals(80, info.battery)
        assertEquals(false, info.charging)
        assertEquals(1_700_000_000L, info.lastCharge)
    }

    @Test fun previewApp() = band { band, session ->
        assertEquals(PreviewShow.APP_ID, rpk.id)
        assertEquals(16L, rpk.version)
        val apps = BandApps(session)
        assertEquals(16L, apps.install(rpk).single().version)
        val sent = band.fileFrames
        apps.install(rpk)
        assertEquals(sent, band.fileFrames)   // та сама версія: файл удруге не передається
        band.apps[rpk.id] = 3
        assertEquals(16L, apps.install(rpk).single().version)   // стара версія замінюється
        assertTrue(apps.delete(apps.list().single()).isEmpty())
    }

    /** Застосунок, який вибрала людина: екран «Застосунки» */
    @Test fun chosenApp() = band { band, session ->
        val apps = BandApps(session)
        fun kind(block: suspend () -> Unit) = try { runBlocking { block() }; null } catch (e: BandError) { e.kind }
        var parts = 0
        assertEquals(rpk.id, apps.place(rpk, false) { done, all -> parts = done; assertTrue(done <= all) }.single().id)
        assertTrue(parts > 0)
        val sent = band.fileFrames
        assertEquals(ErrorKind.APP_PRESENT, kind { apps.place(rpk, false) { _, _ -> } })
        assertEquals(1, apps.place(rpk, true) { _, _ -> }.size)   // файл передано до обриву: застосунок уже в списку
        assertEquals(sent, band.fileFrames)
        band.apps[rpk.id] = 3
        assertEquals(16L, apps.place(rpk, false) { _, _ -> }.single().version)   // новіша версія стає поверх
        assertTrue(apps.remove(rpk.id).isEmpty())
        assertTrue(apps.remove(rpk.id).isEmpty())
        assertEquals(ErrorKind.APP_INVALID, kind { AppFile(ByteArray(100)) })
    }

    @Test fun show() = band { band, session ->
        band.apps[rpk.id] = 16
        val app = BandApps(session).list().single()
        val jpeg = ByteArray(9000) { (it * 7).toByte() }
        val saved = HashSet<String>()
        var name = ""
        var got = 0
        band.app = { t ->
            val n = t.drop(1).substringBefore(':')
            when (t[0]) {
                'S' -> listOf(if (t.substringAfter(':') in saved) "c$n" else "m$n")
                'P' -> listOf("p$n:")
                'I' -> { name = t.substringAfterLast(':'); got = 0; emptyList() }
                'D' -> { got += java.util.Base64.getDecoder().decode(t.substringAfter(':')).size; if (got == jpeg.size) { saved += name; listOf("c1") } else emptyList() }
                else -> emptyList()
            }
        }
        assertEquals(PreviewShow.Result.SHOWN, PreviewShow(session, app, 1, false) { true }.run(jpeg, "aa", false))
        assertEquals(3, band.texts.count { it[0] == 'D' })
        band.texts.clear()
        assertEquals(PreviewShow.Result.SHOWN, PreviewShow(session, app, 2, false) { true }.run(jpeg, "aa", true))
        assertTrue(band.texts.none { it[0] == 'D' })   // картинка лишилась на браслеті
        assertEquals(PreviewShow.Result.SUPERSEDED, PreviewShow(session, app, 3, false) { false }.run(jpeg, "bb", true))
    }
}
