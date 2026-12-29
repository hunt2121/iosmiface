package com.bandface.app

import android.Manifest
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.provider.Settings
import com.bandface.kit.FoundKey
import com.bandface.kit.KeyFile
import java.io.File

/** Журнали, які Mi Fitness вивантажує в Download/wearablelog. Читаємо лише цю папку */
class KeyFolder(private val context: Context) {
    private val folder get() = File(Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS), "wearablelog")

    /** Чужі файли Android дає читати лише з дозволом «Доступ до всіх файлів» (до Android 11 — звичайний дозвіл на сховище) */
    val allowed: Boolean get() = if (Build.VERSION.SDK_INT >= 30) Environment.isExternalStorageManager()
    else context.checkSelfPermission(Manifest.permission.READ_EXTERNAL_STORAGE) == PackageManager.PERMISSION_GRANTED

    /** Файли папки й підпапок, найновіші першими */
    fun files(): List<File> = folder.walkTopDown().maxDepth(5).filter { it.isFile }.sortedByDescending { it.lastModified() }.toList()

    /** Ключі з файлів, найновіші першими; зупиняємося, щойно знайдено потрібний */
    fun keys(files: List<File>, enough: (FoundKey) -> Boolean): List<FoundKey> {
        val found = LinkedHashMap<String, FoundKey>()
        for (f in files) {
            val list = runCatching { f.inputStream().use { KeyFile.scan(it) } }.getOrNull() ?: continue
            for (k in list) if (k.key !in found) found[k.key] = k
            if (list.any(enough)) break
        }
        return found.values.toList()
    }

    companion object {
        /** Сторінка з перемикачем дозволу саме для BandFace */
        @androidx.annotation.RequiresApi(30)
        fun settings(context: Context): Intent = Intent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION, Uri.parse("package:" + context.packageName))
    }
}
