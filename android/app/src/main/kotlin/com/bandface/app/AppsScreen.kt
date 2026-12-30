@file:OptIn(ExperimentalMaterial3Api::class, ExperimentalMaterial3ExpressiveApi::class)

package com.bandface.app

import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.FilterQuality
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.bandface.kit.BandApp

private val scheme @Composable get() = MaterialTheme.colorScheme
private val type @Composable get() = MaterialTheme.typography

/** «Застосунки», як в iOS: встановлення .rpk і список застосунків на браслеті */
@Composable
fun AppsPage(vm: MainViewModel) {
    val apps = vm.apps
    val ready = vm.keyValid && vm.connectedName != null && !vm.busy
    LaunchedEffect(ready, apps.loaded) { if (ready && !apps.loaded) vm.loadApps() }
    Section(stringResource(R.string.app_install)) { InstallCard(vm, ready) }
    var deleting by remember { mutableStateOf<BandApp?>(null) }
    Section(stringResource(R.string.apps_on_band)) {
        when {
            !apps.loaded -> Item(0, 1, stringResource(if (vm.keyValid && vm.connectedName != null) R.string.apps_loading else R.string.apps_connect), color = scheme.onSurfaceVariant)
            apps.list.isEmpty() -> Item(0, 1, stringResource(R.string.apps_none), color = scheme.onSurfaceVariant)
        }
        apps.list.forEachIndexed { i, a ->
            val shapes = if (apps.list.size == 1) ListItemDefaults.shapes(shape = MaterialTheme.shapes.large) else ListItemDefaults.segmentedShapes(i, apps.list.size)
            SegmentedListItem(shapes, leadingContent = { AppIcon(44.dp, 2.dp, apps.icons[a.id]) },
                supportingContent = { Text(a.id, maxLines = 1, overflow = TextOverflow.MiddleEllipsis) },
                trailingContent = if (a.sha.isEmpty()) null else { {
                    IconButton({ deleting = a }, IconButtonDefaults.shapes(), enabled = ready && apps.working == null) { Icon(painterResource(R.drawable.ic_trash), stringResource(R.string.delete), Modifier.size(24.dp)) }
                } },
                verticalAlignment = Alignment.CenterVertically, colors = ListItemDefaults.segmentedColors(containerColor = scheme.surfaceBright)) {
                Text(a.name, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
        }
    }
    deleting?.let { a -> DeleteDialog(a.name, { deleting = null }, R.string.app_delete_note) { vm.deleteApp(a) } }
}

/** Рядки тексту й ряд кнопок мають сталу висоту: прогрес і повідомлення нічого не зсувають */
@Composable
private fun InstallCard(vm: MainViewModel, ready: Boolean) = Block { Column(Modifier.padding(16.dp), Arrangement.spacedBy(16.dp)) {
    val apps = vm.apps
    val file = apps.file
    val picker = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { if (it != null) vm.pickApp(it) }
    val gray = scheme.onSurfaceVariant
    Row(horizontalArrangement = Arrangement.spacedBy(16.dp), verticalAlignment = Alignment.CenterVertically) {
        AppIcon(72.dp, 3.dp, remember(file) { file?.icon?.asImageBitmap() })
        Column(Modifier.weight(1f), Arrangement.spacedBy(9.dp)) {
            Text(file?.name ?: stringResource(R.string.app_no_file), Modifier.lettersOnly(type.titleMediumEmphasized), style = type.titleMediumEmphasized, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Text(if (file == null) stringResource(R.string.app_format) else stringResource(R.string.app_version, file.versionName, file.file.data.size / 1024), Modifier.lettersOnly(type.bodySmall), gray, style = type.bodySmall, maxLines = 1)
            val message = apps.message.takeIf { apps.working == null || apps.working == BandAppList.Work.READING }
            val small = type.bodySmall
            when {
                message != null -> Text(message, Modifier.lettersOnly(small), if (apps.messageIsError) scheme.error else scheme.ok, style = small, maxLines = 3)
                file == null -> Text(stringResource(R.string.app_pick_hint), Modifier.lettersOnly(small), gray, style = small, maxLines = 1)
                apps.offer == BandAppList.Offer.PRESENT -> Text(stringResource(R.string.app_present), Modifier.lettersOnly(small), gray, style = small, maxLines = 1)
                else -> Text(stringResource(when (file.fit) { Fit.YES -> R.string.app_fits; Fit.UNSURE -> R.string.app_unsure; Fit.NOT_BAND -> R.string.app_not_band }),
                    Modifier.lettersOnly(small), if (file.fit == Fit.YES) scheme.ok else scheme.tertiary, style = small, maxLines = 1)
            }
        }
    }
    CompositionLocalProvider(LocalMinimumInteractiveComponentSize provides 0.dp) { Box(Modifier.fillMaxWidth().height(40.dp), Alignment.Center) {
        if (apps.working == BandAppList.Work.INSTALLING || apps.working == BandAppList.Work.DELETING) Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
            // скільки триватиме видалення, браслет не каже
            if (apps.working == BandAppList.Work.DELETING) LinearWavyProgressIndicator(Modifier.fillMaxWidth()) else LinearWavyProgressIndicator({ apps.progress }, Modifier.fillMaxWidth())
            Row {
                Text(apps.progressText, Modifier.weight(1f), gray, style = type.bodySmall, maxLines = 1)
                if (apps.working == BandAppList.Work.INSTALLING) Text("${(apps.progress * 100).toInt()}%", color = gray, style = type.bodySmall)
            }
        } else Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            val pick = { vm.picking = true; picker.launch(arrayOf("*/*")) }
            val half = Modifier.weight(1f)
            val padding = PaddingValues(horizontal = 12.dp)
            if (file == null) Button(pick, ButtonDefaults.shapes(), half, contentPadding = padding) { Text(stringResource(R.string.app_pick), maxLines = 1) }
            else Tonal(stringResource(R.string.app_pick_other), half, onClick = pick)
            Button({ vm.installApp() }, ButtonDefaults.shapes(), half, enabled = ready && file != null && apps.loaded && apps.working == null && apps.offer != BandAppList.Offer.PRESENT, contentPadding = padding) {
                Text(stringResource(if (apps.offer == BandAppList.Offer.UPDATE) R.string.store_update else R.string.install), maxLines = 1)
            }
        }
    } }
} }

/** Значок застосунку — коло, як на браслеті; без картинки — чорне із сіткою 2×2. `rim` — рамка ззовні, як у капсули */
// Чорне під картинкою на 1 dp менше: інакше просвічує крізь її згладжений край темною лінією біля рамки
@Composable
internal fun AppIcon(size: Dp, rim: Dp, image: ImageBitmap? = null) = Surface(Modifier.size(size + rim * 2), CircleShape, scheme.rim) {
    Surface(Modifier.padding(rim), CircleShape, if (image == null) Color.Black else Color.Transparent) {
        if (image != null) Image(image, null, Modifier.fillMaxSize().drawBehind { drawCircle(Color.Black, this.size.minDimension / 2 - 1.dp.toPx()) }, contentScale = ContentScale.Crop, filterQuality = FilterQuality.High)
        else Canvas(Modifier.fillMaxSize()) {
            val cell = this.size.width * 0.15f
            val gap = this.size.width * 0.06f
            for (x in 0..1) for (y in 0..1) drawRoundRect(Color(0xFF575757), center + Offset((x - 1) * cell + (x - 0.5f) * gap, (y - 1) * cell + (y - 0.5f) * gap), Size(cell, cell), CornerRadius(cell * 0.25f))
        }
    }
}
