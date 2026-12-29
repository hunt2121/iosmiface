package com.bandface.app

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File
import kotlin.math.roundToInt

/** Мініатюри для меню «Встановлені», як в iOS: браслет картинок не віддає, тож беремо з файла в момент встановлення (ключ — ID)
 *  або з магазину (ключ — ім'я картинки). Екран читає лише з пам'яті; диск — у фоновому потоці, по черзі */
class FaceThumbs(private val ctx: Context, private val scope: CoroutineScope) {
    private val images = mutableStateMapOf<String, ImageBitmap>()
    private val disk = Dispatchers.IO.limitedParallelism(1)
    private val dir = File(ctx.filesDir, "FaceThumbs")
    /** Висота капсули 30 dp у пікселях цього екрана */
    private val height = (30 * ctx.resources.displayMetrics.density).roundToInt()

    /** Усі збережені — одразу на старті, не чекаючи браслета */
    init {
        scope.launch {
            val saved = withContext(disk) {
                dir.mkdirs()
                dir.listFiles().orEmpty().mapNotNull { f -> BitmapFactory.decodeFile(f.path)?.let { f.name to it.asImageBitmap() } }
            }
            for ((id, image) in saved) if (id !in images) images[id] = image
        }
    }

    operator fun get(id: String?): ImageBitmap? = id?.let { images[it] }

    suspend fun store(id: String, source: Bitmap) {
        val small = withContext(Dispatchers.Default) { Bitmap.createScaledBitmap(source, (source.width * height.toFloat() / source.height).roundToInt().coerceAtLeast(1), height, true) }
        images[id] = small.asImageBitmap()
        scope.launch(disk) { runCatching {
            val part = File(dir, "$id.part")
            part.outputStream().use { small.compress(Bitmap.CompressFormat.PNG, 100, it) }
            part.renameTo(File(dir, id))
        } }
    }

    /** Мініатюра з магазину: завантажується один раз, бо шлях — відбиток вмісту */
    suspend fun storeFrom(id: String, path: String) {
        if (id in images) return
        val image = withContext(Dispatchers.IO) { StoreCatalog.file(path)?.let { BitmapFactory.decodeByteArray(it, 0, it.size) } } ?: return
        store(id, image)
    }

    /** Лишає останні 40; ті, що зараз на браслеті, — завжди. Циферблат може бути на іншому браслеті, а взяти мініатюру вдруге нізвідки */
    fun prune(keep: Set<String>) { scope.launch(disk) {
        val files = dir.listFiles().orEmpty()
        for (f in files) if (f.name in keep) f.setLastModified(System.currentTimeMillis())
        for (f in files.sortedByDescending { it.lastModified() }.drop(40)) if (f.name !in keep) f.delete()
    } }
}
