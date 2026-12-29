package com.bandface.app

import android.content.Context
import android.net.Uri
import android.provider.DocumentsContract
import com.bandface.kit.FoundKey
import com.bandface.kit.KeyFile

/** Папка Download/wearablelog, куди Mi Fitness вивантажує журнали: вибирається один раз, доступ зберігається */
class KeyFolder(private val context: Context) {
    class Item(val uri: Uri, val time: Long)

    val saved: Uri? get() = context.contentResolver.persistedUriPermissions
        .firstOrNull { it.isReadPermission && DocumentsContract.isTreeUri(it.uri) }?.uri

    fun remember(tree: Uri) {
        for (old in context.contentResolver.persistedUriPermissions) if (old.uri != tree)
            runCatching { context.contentResolver.releasePersistableUriPermission(old.uri, android.content.Intent.FLAG_GRANT_READ_URI_PERMISSION) }
        context.contentResolver.takePersistableUriPermission(tree, android.content.Intent.FLAG_GRANT_READ_URI_PERMISSION)
    }

    fun forget() {
        for (old in context.contentResolver.persistedUriPermissions)
            runCatching { context.contentResolver.releasePersistableUriPermission(old.uri, android.content.Intent.FLAG_GRANT_READ_URI_PERMISSION) }
    }

    /** Файли папки й підпапок, найновіші першими */
    fun files(tree: Uri): List<Item> {
        val out = ArrayList<Item>()
        fun walk(id: String, depth: Int) {
            val columns = arrayOf(DocumentsContract.Document.COLUMN_DOCUMENT_ID, DocumentsContract.Document.COLUMN_MIME_TYPE, DocumentsContract.Document.COLUMN_LAST_MODIFIED)
            context.contentResolver.query(DocumentsContract.buildChildDocumentsUriUsingTree(tree, id), columns, null, null, null)?.use { c ->
                while (c.moveToNext()) {
                    val child = c.getString(0)
                    if (c.getString(1) == DocumentsContract.Document.MIME_TYPE_DIR) { if (depth < 4) walk(child, depth + 1) }
                    else out += Item(DocumentsContract.buildDocumentUriUsingTree(tree, child), c.getLong(2))
                }
            }
        }
        walk(DocumentsContract.getTreeDocumentId(tree), 0)
        return out.sortedByDescending { it.time }
    }

    /** Ключі з файлів, найновіші першими; зупиняємося, щойно знайдено потрібний */
    fun keys(files: List<Item>, enough: (FoundKey) -> Boolean): List<FoundKey> {
        val found = LinkedHashMap<String, FoundKey>()
        for (f in files) {
            val list = runCatching { context.contentResolver.openInputStream(f.uri)?.use { KeyFile.scan(it) } }.getOrNull() ?: continue
            for (k in list) if (k.key !in found) found[k.key] = k
            if (list.any(enough)) break
        }
        return found.values.toList()
    }
}
