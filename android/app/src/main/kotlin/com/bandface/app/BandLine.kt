package com.bandface.app

import com.bandface.kit.BandSession
import kotlinx.coroutines.CoroutineScope

/** Дії з браслетом у спільному постійному сеансі; виконуються по одній */
interface BandLine {
    /** Живе, поки браслет підключено: відключення скасовує все розпочате */
    val work: CoroutineScope
    /** Дія користувача: перериває показ прев'ю; якщо зв'язок перехопили, повертає його й починає знову, до `tries` разів */
    suspend fun <T> act(tries: Int = 3, action: suspend (BandSession) -> T): T
    /** Фоновий запит: нічого не повторює; null — зв'язку зараз немає (його повертає «постійне підключення») або браслет промовчав */
    suspend fun <T : Any> quiet(action: suspend (BandSession) -> T): T?
    fun addLog(text: String)
    fun describe(e: Throwable): String
}
