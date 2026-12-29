@file:OptIn(ExperimentalMaterial3Api::class, ExperimentalMaterial3ExpressiveApi::class)

package com.bandface.app

import androidx.annotation.DrawableRes
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.res.imageResource
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import java.time.temporal.ChronoUnit

/** Меню «Встановлені» на Головній: оновити, прев'ю на браслеті, циферблати з магазину й інші, сам пристрій. Дії з циферблатом — на другій сторінці меню.
 *  Усе — з бібліотеки Material 3 Expressive; лише мініатюри й значки кнопки, прев'ю та браслета свої */
@Composable
fun InstalledMenu(vm: MainViewModel) = Box {
    var open by remember { mutableStateOf(false) }
    /** Друга сторінка: ID циферблата або DEVICE */
    var page by remember { mutableStateOf<String?>(null) }
    var deleting by remember { mutableStateOf<BandFace?>(null) }
    val close = { open = false }
    FilledTonalIconButton({ page = null; open = true }, IconButtonDefaults.shapes(), Modifier.padding(end = 8.dp)) { MenuIcon(R.drawable.ic_installed, stringResource(R.string.menu_installed)) }
    DropdownMenuPopup(open, close) {
        val faces = vm.bandFaces
        val face = (faces.store + faces.others).firstOrNull { it.id == page }
        when {
            face != null -> FacePage(vm, face, face in faces.store, { page = null }, close) { deleting = face; close() }
            page == DEVICE -> DevicePage(vm) { page = null }
            else -> MainPage(vm, { page = it }, close)
        }
    }
    deleting?.let { f ->
        AlertDialog({ deleting = null }, {
            TextButton({ deleting = null; vm.deleteFace(f.id) }, ButtonDefaults.shapes()) { Text(stringResource(R.string.delete), color = MaterialTheme.colorScheme.error) }
        }, dismissButton = { TextButton({ deleting = null }, ButtonDefaults.shapes()) { Text(stringResource(R.string.cancel)) } },
            title = { Text(stringResource(R.string.delete_title, f.name)) }, text = { Text(stringResource(R.string.delete_note)) })
    }
    vm.menuError?.let { text ->
        AlertDialog({ vm.menuError = null }, { TextButton({ vm.menuError = null }, ButtonDefaults.shapes()) { Text(stringResource(R.string.ok)) } }, text = { Text(text) })
    }
}

private const val DEVICE = "device"

@Composable
private fun MenuIcon(@DrawableRes icon: Int, label: String? = null, tint: Color = LocalContentColor.current) = Icon(painterResource(icon), label, Modifier.size(24.dp), tint = tint)

@Composable
private fun MainPage(vm: MainViewModel, show: (String) -> Unit, close: () -> Unit) {
    val faces = vm.bandFaces
    val preview = vm.bandPreview
    val linked = vm.connectedName != null
    val count = if (faces.others.isEmpty()) 3 else 4
    DropdownMenuGroup(MenuDefaults.groupShape(0, count)) {
        DropdownMenuItem({ close(); vm.bandFaces.refresh() }, { Text(stringResource(R.string.menu_refresh)) }, MenuDefaults.itemShape(0, 2).shape, leadingIcon = { MenuIcon(R.drawable.ic_refresh) })
        CheckableDropdownMenuItem(preview.enabled, { close(); vm.showPreviews(it) }, {
            Text(stringResource(when (preview.working) {
                BandPreview.Work.INSTALLING -> R.string.menu_installing
                BandPreview.Work.REMOVING -> R.string.menu_removing
                null -> R.string.menu_preview
            }))
        }, MenuDefaults.itemShape(1, 2), enabled = preview.working == null, supportingText = { Text(stringResource(R.string.menu_preview_note)) },
            leadingIcon = { MenuIcon(R.drawable.ic_preview_off) }, checkedLeadingIcon = { MenuIcon(R.drawable.ic_preview_on) })
    }
    Spacer(Modifier.height(MenuDefaults.GroupSpacing))
    DropdownMenuGroup(MenuDefaults.groupShape(1, count)) {
        MenuDefaults.DropdownMenuGroupLabel { Text(stringResource(R.string.menu_store)) }
        if (faces.store.isEmpty()) DropdownMenuItem({ }, { Text(stringResource(R.string.menu_store_empty)) }, MenuDefaults.itemShape(0, 1).shape, enabled = false)
        faces.store.forEachIndexed { i, f -> FaceItem(vm, f, i, faces.store.size) { show(f.id) } }
    }
    Spacer(Modifier.height(MenuDefaults.GroupSpacing))
    if (faces.others.isNotEmpty()) {
        DropdownMenuGroup(MenuDefaults.groupShape(2, count)) {
            MenuDefaults.DropdownMenuGroupLabel { Text(stringResource(R.string.menu_others)) }
            faces.others.forEachIndexed { i, f -> FaceItem(vm, f, i, faces.others.size) { show(f.id) } }
        }
        Spacer(Modifier.height(MenuDefaults.GroupSpacing))
    }
    DropdownMenuGroup(MenuDefaults.groupShape(count - 1, count)) {
        val charge = charge(vm).takeIf { linked }
        DropdownMenuItem({ show(DEVICE) }, { Text(deviceName(vm)) }, MenuDefaults.itemShape(0, 1).shape, supportingText = charge?.let { { Text(it) } },
            leadingIcon = { MenuIcon(R.drawable.ic_tab_watch) }, trailingContent = { MenuIcon(R.drawable.ic_next) })
    }
}

@Composable
private fun FaceItem(vm: MainViewModel, f: BandFace, index: Int, count: Int, onClick: () -> Unit) {
    val icon = @Composable { FaceThumb(vm, f) }
    SelectableDropdownMenuItem(f.active, onClick, { Text(f.name, maxLines = 1, overflow = androidx.compose.ui.text.style.TextOverflow.Ellipsis) }, MenuDefaults.itemShape(index, count),
        supportingText = { Text(f.note) }, leadingIcon = icon, selectedLeadingIcon = icon, trailingContent = { MenuIcon(R.drawable.ic_next) })
}

@Composable
private fun BackItem(title: String, note: String?, back: () -> Unit, trailing: @Composable () -> Unit) =
    DropdownMenuGroup(MenuDefaults.groupShape(0, 2)) {
        DropdownMenuItem(back, { Text(title, maxLines = 1, overflow = androidx.compose.ui.text.style.TextOverflow.Ellipsis) }, MenuDefaults.itemShape(0, 1).shape,
            supportingText = note?.let { { Text(it) } }, leadingIcon = { MenuIcon(R.drawable.ic_back, stringResource(R.string.back)) }, trailingContent = trailing)
    }

@Composable
private fun FacePage(vm: MainViewModel, f: BandFace, store: Boolean, back: () -> Unit, close: () -> Unit, delete: () -> Unit) {
    BackItem(f.name, f.note, back) { FaceThumb(vm, f) }
    // активний вбудований: ні вибрати, ні видалити
    val count = (if (store) 1 else 0) + (if (f.active) 0 else 1) + (if (f.canDelete) 1 else 0)
    if (count == 0) return
    Spacer(Modifier.height(MenuDefaults.GroupSpacing))
    DropdownMenuGroup(MenuDefaults.groupShape(1, 2)) {
        var i = 0
        // магазину на Android ще немає
        if (store) DropdownMenuItem({ }, { Text(stringResource(R.string.menu_open)) }, MenuDefaults.itemShape(i++, count).shape, leadingIcon = { MenuIcon(R.drawable.ic_open) }, enabled = false)
        if (!f.active) DropdownMenuItem({ close(); vm.selectFace(f.id) }, { Text(stringResource(R.string.menu_select)) }, MenuDefaults.itemShape(i++, count).shape, leadingIcon = { MenuIcon(R.drawable.ic_choose) })
        val red = MaterialTheme.colorScheme.error
        if (f.canDelete) DropdownMenuItem(delete, { Text(stringResource(R.string.menu_delete), color = red) }, MenuDefaults.itemShape(i, count).shape, leadingIcon = { MenuIcon(R.drawable.ic_trash, tint = red) })
    }
}

@Composable
private fun DevicePage(vm: MainViewModel, back: () -> Unit) {
    val linked = vm.connectedName != null
    BackItem(deviceName(vm), charge(vm).takeIf { linked }, back) { MenuIcon(R.drawable.ic_tab_watch) }
    Spacer(Modifier.height(MenuDefaults.GroupSpacing))
    DropdownMenuGroup(MenuDefaults.groupShape(1, 2)) {
        DropdownMenuItem({ }, { Text(lastCharge(vm.bandFaces.info.lastCharge)) }, MenuDefaults.itemShape(0, 1).shape, enabled = false)
    }
}

/** «Smart Band 10» — без «Xiaomi» і службового суфікса, щоб вміщалось */
@Composable
private fun deviceName(vm: MainViewModel) = vm.connectedName?.let { model(it).removePrefix("Xiaomi ") } ?: stringResource(R.string.no_device)

@Composable
private fun charge(vm: MainViewModel): String? = vm.bandFaces.info.let { i ->
    if (i.charging) stringResource(R.string.charging) else i.battery?.let { stringResource(R.string.charge, it) }
}

@Composable
private fun lastCharge(seconds: Long?): String {
    if (seconds == null) return stringResource(R.string.charged_unknown)
    val days = ChronoUnit.DAYS.between(Instant.ofEpochSecond(seconds).atZone(ZoneId.systemDefault()).toLocalDate(), LocalDate.now()).toInt()
    return if (days <= 0) stringResource(R.string.charged_today) else if (days == 1) stringResource(R.string.charged_yesterday) else pluralStringResource(R.plurals.charged_days, days, days)
}

/** Капсула 13×30, як в iOS: світла риска по краю, в активного — зелена галочка; без картинки — сіра з годинником */
@Composable
private fun FaceThumb(vm: MainViewModel, f: BandFace) = Box(Modifier.size(24.dp, 30.dp)) {
    val image = if (f.id == BandFaces.STANDARD) ImageBitmap.imageResource(R.drawable.standard_face) else vm.bandFaces.thumbs[f.thumb] ?: vm.bandFaces.thumbs[f.id]
    val rim = remember { BorderStroke(0.4.dp, Brush.verticalGradient(listOf(Color.White.copy(alpha = 0.4f), Color.White.copy(alpha = 0.22f)))) }
    Surface(Modifier.align(Alignment.Center).size(13.dp, 30.dp), CircleShape, color = if (image == null) Color(0xFF1C1C1C) else Color.Black, border = rim) {
        if (image != null) Image(image, null, contentScale = ContentScale.Crop)
        else Canvas(Modifier.fillMaxSize()) {
            val hand = Color(0xFFC8C8C8)
            drawCircle(Color(0xFF969696), 4.33.dp.toPx(), style = Stroke(0.53.dp.toPx()))
            drawLine(hand, center, center - Offset(0f, 3.dp.toPx()), 0.6.dp.toPx(), StrokeCap.Round)
            drawLine(hand, center, center + Offset(2.dp.toPx(), 1.dp.toPx()), 0.6.dp.toPx(), StrokeCap.Round)
        }
    }
    if (f.active) Surface(Modifier.align(Alignment.BottomEnd).size(12.dp).offset(1.dp), CircleShape, color = MaterialTheme.colorScheme.surfaceContainerLow) {
        Icon(painterResource(R.drawable.ic_ok), null, tint = Color(0xFF30B455))
    }
}
