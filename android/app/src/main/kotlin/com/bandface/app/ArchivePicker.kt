package com.bandface.app

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.bandface.app.face.FacePreview
import com.bandface.app.face.FacePreviews
import kotlinx.coroutines.launch

/** Кілька циферблатів в архіві: вибирається один, як в iOS */
@OptIn(ExperimentalMaterial3Api::class, ExperimentalMaterial3ExpressiveApi::class)
@Composable
fun ArchivePicker(vm: MainViewModel, archive: MainViewModel.Archive) {
    val colors = MaterialTheme.colorScheme
    val type = MaterialTheme.typography
    val sheet = rememberModalBottomSheetState(skipPartiallyExpanded = true)
    val scope = rememberCoroutineScope()
    var chosen by remember(archive) { mutableIntStateOf(0) }
    val pictures = remember(archive) { mutableStateMapOf<Int, FacePreview>() }
    val height = with(LocalDensity.current) { 98.dp.roundToPx() }
    LaunchedEffect(archive) { archive.items.forEachIndexed { i, item -> FacePreviews.get(item.face.data, height)?.let { pictures[i] = it } } }
    ModalBottomSheet(onDismissRequest = { vm.archive = null }, sheetState = sheet) {
        Column(Modifier.padding(horizontal = 16.dp)) {
            Text(stringResource(R.string.archive_title), Modifier.padding(horizontal = 16.dp), style = type.titleLarge)
            Text(stringResource(R.string.archive_note, archive.name, archive.items.size), Modifier.padding(16.dp, 4.dp, 16.dp, 16.dp), colors.onSurfaceVariant, style = type.bodyMedium)
            LazyColumn(Modifier.weight(1f, fill = false), verticalArrangement = Arrangement.spacedBy(ListItemDefaults.SegmentedGap)) {
                itemsIndexed(archive.items) { i, item ->
                    SegmentedListItem(selected = i == chosen, onClick = { chosen = i }, shapes = ListItemDefaults.segmentedShapes(i, archive.items.size),
                        verticalAlignment = Alignment.CenterVertically, colors = ListItemDefaults.segmentedColors(containerColor = colors.surfaceBright),
                        leadingContent = {
                            Surface(Modifier.size(46.dp, 104.dp), androidx.compose.foundation.shape.CircleShape, colors.outlineVariant) {
                                Surface(Modifier.padding(3.dp), androidx.compose.foundation.shape.CircleShape, Color.Black) {
                                    pictures[i]?.let { androidx.compose.foundation.Image(it.image.asImageBitmap(), null, contentScale = ContentScale.Crop) }
                                }
                            }
                        },
                        trailingContent = { RadioButton(i == chosen, null) },
                        supportingContent = { Text(stringResource(R.string.face_info, item.face.id, item.face.size / 1024)) }) {
                        Text(item.name, maxLines = 2, overflow = TextOverflow.Ellipsis)
                    }
                }
            }
            Button({ vm.pickFace(archive.items[chosen]); scope.launch { sheet.hide(); vm.archive = null } }, ButtonDefaults.shapes(),
                Modifier.fillMaxWidth().padding(vertical = 16.dp).height(56.dp)) { Text(stringResource(R.string.menu_select), style = type.titleMedium) }
        }
    }
}
