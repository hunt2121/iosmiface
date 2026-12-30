@file:OptIn(ExperimentalMaterial3Api::class, ExperimentalMaterial3ExpressiveApi::class)

package com.bandface.app

import androidx.annotation.DrawableRes
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyGridState
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.text.TextAutoSize
import androidx.compose.material3.*
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.material3.pulltorefresh.PullToRefreshDefaults
import androidx.compose.material3.pulltorefresh.rememberPullToRefreshState
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.bandface.app.face.FacePreview
import kotlinx.coroutines.launch
import java.time.format.DateTimeFormatter

private val scheme @Composable get() = MaterialTheme.colorScheme
private val type @Composable get() = MaterialTheme.typography

/** До 999 — повністю; далі 1.1k, 15.5k, 120k, 1.2M (один знак до 100, округлення вниз) */
internal fun short(n: Int): String {
    fun cut(tenths: Int, suffix: String) = (if (tenths >= 1000 || tenths % 10 == 0) "${tenths / 10}" else "${tenths / 10}.${tenths % 10}") + suffix
    return if (n < 1000) "$n" else if (n < 1_000_000) cut(n / 100, "k") else cut(n / 100_000, "M")
}

private enum class Offer { INSTALLING, INSTALLED, UPDATE, INSTALL }

private fun MainViewModel.offer(f: StoreFace): Offer {
    val version = bandFaces.installed[f.id]
    return when {
        placing == f.key -> Offer.INSTALLING
        version == null -> Offer.INSTALL
        StoreFace.older(version, f.version) -> Offer.UPDATE
        else -> Offer.INSTALLED
    }
}

/** Прев'ю вигляду; доки новий готується, видно попередній */
@Composable
private fun picture(store: Store, face: StoreFace, path: String?, anim: String?): FacePreview? {
    var shown by remember(face.id) { mutableStateOf(store.pictures.ready(path)) }
    LaunchedEffect(face.id, path, store.round) { if (path == null) shown = null else store.pictures.load(path, anim)?.let { shown = it } }
    return shown
}

// region Список

@Composable
fun StoreList(vm: MainViewModel, grid: LazyGridState, inset: PaddingValues) {
    val store = vm.store
    val scope = rememberCoroutineScope()
    var pulling by remember { mutableStateOf(false) }
    val list = store.shown()
    val pull = rememberPullToRefreshState()
    // список починається під заголовком, а прокручується під його смугою; кружок оновлення — нижче смуги
    val top = inset.calculateTopPadding()
    PullToRefreshBox(pulling, { pulling = true; scope.launch { try { store.refresh(); vm.bandFaces.sync() } finally { pulling = false } } }, Modifier.fillMaxSize(), pull,
        indicator = { PullToRefreshDefaults.Indicator(pull, pulling, Modifier.align(Alignment.TopCenter).padding(top = top)) }) {
        LazyVerticalGrid(GridCells.Adaptive(150.dp), Modifier.fillMaxSize(), grid,
            PaddingValues(start = 16.dp, end = 16.dp, top = top + 7.dp, bottom = inset.calculateBottomPadding() + 24.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            if (list.isEmpty()) item(span = { androidx.compose.foundation.lazy.grid.GridItemSpan(maxLineSpan) }) {
                Box(Modifier.fillMaxWidth().padding(top = 40.dp), Alignment.Center) {
                    if (store.loading) LoadingIndicator() else Text(stringResource(R.string.store_empty), style = type.bodyLarge, color = scheme.onSurfaceVariant)
                }
            }
            items(list, { it.key }) { StoreCard(vm, it) }
        }
    }
}

/** Картка списку: однаково від букв до лінії, від лінії до цифр, від цифр до кнопки і від кнопки до країв картки */
private val CARD_GAP = 10.dp

@Composable
private fun StoreCard(vm: MainViewModel, f: StoreFace) = Card({ vm.store.open(f.key) }, shape = MaterialTheme.shapes.large, colors = CardDefaults.cardColors(containerColor = scheme.surfaceBright)) {
    // як в iOS: кнопка — 10 від країв картки, тексти й лінія — ще на 2 далі
    Column(Modifier.padding(start = CARD_GAP, end = CARD_GAP, top = PREVIEW_EDGE, bottom = CARD_GAP)) {
        val small = type.bodySmall
        val gray = scheme.onSurfaceVariant
        Box(Modifier.fillMaxWidth().padding(bottom = PREVIEW_EDGE), Alignment.Center) { FaceCapsule(picture(vm.store, f, f.main, f.styles.firstOrNull()?.anim), active = vm.bandFaces.active == f.id) }
        Row(Modifier.padding(horizontal = 2.dp), Arrangement.spacedBy(6.dp), Alignment.CenterVertically) {
            Text(f.name, Modifier.weight(1f).lettersOnly(type.titleMediumEmphasized), style = type.titleMediumEmphasized, maxLines = 1, overflow = TextOverflow.Ellipsis)
            // кружечки вищі за літери назви: рядок від них не росте
            Box(Modifier.height(8.dp).wrapContentHeight(unbounded = true)) { Dots(f.variant.colors, 15.dp, true) }
        }
        Row(Modifier.padding(start = 2.dp, end = 2.dp, top = 7.dp), Arrangement.spacedBy(6.dp)) {
            val size = BandFaces.size(LocalContext.current, f.variant.size)
            val old = vm.bandFaces.installed[f.id]?.takeIf { StoreFace.older(it, f.version) }
            Text(if (old == null) "$size · v${f.version}" else "$size · v$old → ${f.version}", Modifier.weight(1f).lettersOnly(small), gray, style = small, maxLines = 1, overflow = TextOverflow.Ellipsis)
            if (f.styles.size > 1) Text(pluralStringResource(R.plurals.styles, f.styles.size, f.styles.size), Modifier.lettersOnly(small), gray, style = small, maxLines = 1)
        }
        // як в iOS: від букв до лінії, від лінії до цифр і від цифр до кнопки — однаково
        HorizontalDivider(Modifier.padding(horizontal = 2.dp, vertical = CARD_GAP))
        val n = vm.store.stats[f.key]
        val digits = with(LocalDensity.current) { small.fontSize.toDp() * 0.711f }
        Box(Modifier.padding(bottom = CARD_GAP).height(digits).wrapContentHeight(unbounded = true)) { Numbers(short(n?.views ?: 0), short(n?.downloads ?: 0), Modifier.lettersOnly(small)) }
        CompositionLocalProvider(LocalMinimumInteractiveComponentSize provides 0.dp) { ActionButton(vm, f, Modifier.fillMaxWidth().height(36.dp), false) }
    }
}

@Composable
private fun Numbers(views: String, downloads: String, digits: Modifier = Modifier) = Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(20.dp, Alignment.CenterHorizontally), Alignment.CenterVertically) {
    for ((icon, text) in listOf(R.drawable.ic_eye to views, R.drawable.ic_download to downloads)) Row(horizontalArrangement = Arrangement.spacedBy(4.dp), verticalAlignment = Alignment.CenterVertically) {
        RowIcon(icon)
        Text(text, digits, style = type.bodySmall, color = scheme.onSurfaceVariant, maxLines = 1)
    }
}

/** До чотирьох кольорів, що перекривають один одного; `more` — скільки ще */
@Composable
private fun Dots(colors: List<String>, size: Dp, more: Boolean) {
    if (colors.size < 2) return
    val some = remember(colors) { colors.take(4).map { Color(android.graphics.Color.parseColor(it)) } }
    val edge = scheme.surfaceBright
    val line = scheme.onSurface.copy(alpha = 0.12f)
    Row(verticalAlignment = Alignment.CenterVertically) {
        Canvas(Modifier.size(size * some.size - 5.dp * (some.size - 1), size)) {
            val r = size.toPx() / 2
            for (i in some.indices.reversed()) {
                val c = Offset(r + i * (size - 5.dp).toPx(), r)
                drawCircle(edge, r, c)
                drawCircle(some[i], r - 1.5.dp.toPx(), c)
                drawCircle(line, r - 1.75.dp.toPx(), c, style = Stroke(0.5.dp.toPx()))
            }
        }
        if (more && colors.size > 4) Text("+${colors.size - 4}", Modifier.padding(start = 3.dp), style = type.labelSmall, color = scheme.onSurfaceVariant)
    }
}

/** «Встановити», хід встановлення, «Оновити» чи «Встановлено»; `large` — на сторінці циферблата */
@Composable
private fun ActionButton(vm: MainViewModel, f: StoreFace, modifier: Modifier, large: Boolean) {
    val padding = PaddingValues(horizontal = 8.dp)
    val font = if (large) type.titleMedium else type.labelLarge
    when (vm.offer(f)) {
        Offer.INSTALLING -> Column(modifier, Arrangement.Center) {
            val p = vm.progress ?: 0f
            LinearWavyProgressIndicator({ p }, Modifier.fillMaxWidth())
            Row(Modifier.padding(top = 4.dp)) {
                Text(vm.progressText, Modifier.weight(1f), style = type.bodySmall, color = scheme.onSurfaceVariant, maxLines = 1)
                Text("${(p * 100).toInt()}%", style = type.bodySmall, color = scheme.onSurfaceVariant)
            }
        }
        Offer.INSTALLED -> Done(R.string.store_installed, modifier)
        Offer.UPDATE -> Button({ vm.install(f) }, ButtonDefaults.shapes(), modifier, enabled = !vm.busy, contentPadding = padding) {
            Icon(painterResource(R.drawable.ic_download), null, Modifier.size(18.dp))
            Text(stringResource(R.string.store_update), Modifier.padding(start = 6.dp), style = font, maxLines = 1)
        }
        Offer.INSTALL -> Button({ vm.install(f) }, ButtonDefaults.shapes(), modifier, enabled = !vm.busy, contentPadding = padding) {
            Text(stringResource(if (f.price == null) R.string.install else R.string.store_price), style = font, maxLines = 1)
        }
    }
}

@Composable
private fun Done(text: Int, modifier: Modifier) = FilledTonalButton({}, ButtonDefaults.shapes(), modifier, enabled = false, contentPadding = PaddingValues(horizontal = 8.dp)) {
    Icon(painterResource(R.drawable.ic_check), null, Modifier.size(18.dp))
    Text(stringResource(text), Modifier.padding(start = 6.dp), maxLines = 1)
}

/** Заголовок списку — назва вибраної категорії */
@Composable
fun storeTitle(store: Store): String = when (store.filter) {
    "all" -> stringResource(R.string.tab_store)
    "paid" -> stringResource(R.string.filter_paid)
    "free" -> stringResource(R.string.filter_free)
    else -> store.categories.firstOrNull { it.first == store.filter }?.second ?: stringResource(R.string.tab_store)
}

/** Категорія й сортування. Вибір сортування лишає меню відкритим, повторне натискання міняє напрямок */
@Composable
fun FilterMenu(store: Store, changed: () -> Unit) = Box {
    var open by remember { mutableStateOf(false) }
    val icon = @Composable { Icon(painterResource(R.drawable.ic_filter), stringResource(R.string.filter), Modifier.size(24.dp)) }
    val place = Modifier.padding(end = 8.dp)
    if (store.filter == "all") FilledTonalIconButton({ open = true }, IconButtonDefaults.shapes(), place, colors = barButtonColors(), content = icon)
    else FilledIconButton({ open = true }, IconButtonDefaults.shapes(), place, content = icon)
    ScrollMenu(open, { open = false }) {
        val kinds = listOf("all" to stringResource(R.string.filter_all), "paid" to stringResource(R.string.filter_paid), "free" to stringResource(R.string.filter_free)) + store.categories
        DropdownMenuGroup(MenuDefaults.groupShape(0, 2)) {
            MenuDefaults.DropdownMenuGroupLabel { Text(stringResource(R.string.filter_kind)) }
            kinds.forEachIndexed { i, (key, name) -> Choice(name, null, store.filter == key, i, kinds.size) { store.filter = key; open = false; changed() } }
        }
        Spacer(Modifier.height(MenuDefaults.GroupSpacing))
        DropdownMenuGroup(MenuDefaults.groupShape(1, 2)) {
            MenuDefaults.DropdownMenuGroupLabel { Text(stringResource(R.string.sort)) }
            val sorts = listOf(
                Triple(StoreSort.DATE, R.string.sort_date, R.string.sort_new to R.string.sort_old),
                Triple(StoreSort.VIEWS, R.string.sort_views, R.string.sort_views_more to R.string.sort_views_less),
                Triple(StoreSort.DOWNLOADS, R.string.sort_downloads, R.string.sort_downloads_more to R.string.sort_downloads_less))
            sorts.forEachIndexed { i, (sort, name, ways) ->
                val on = store.sort == sort
                Choice(stringResource(name), if (on) stringResource(if (store.reversed) ways.second else ways.first) else null, on, i, sorts.size) {
                    store.reversed = on && !store.reversed
                    store.sort = sort
                    changed()
                }
            }
        }
    }
}

@Composable
private fun Choice(name: String, note: String?, on: Boolean, index: Int, count: Int, pick: () -> Unit) =
    SelectableDropdownMenuItem(on, pick, { Text(name) }, MenuDefaults.itemShape(index, count), leadingIcon = { Spacer(Modifier.size(24.dp)) },
        supportingText = note?.let { { Text(it) } }, selectedLeadingIcon = { Icon(painterResource(R.drawable.ic_check), null, Modifier.size(24.dp)) })

// endregion

// region Сторінка циферблата

@Composable
fun StorePage(vm: MainViewModel, f: StoreFace) {
    val store = vm.store
    val gray = scheme.onSurfaceVariant
    Previews(vm, f)
    Block {
        Row(Modifier.fillMaxWidth().padding(8.dp, 16.dp), verticalAlignment = Alignment.CenterVertically) {
            listOf(R.string.fact_size to BandFaces.size(LocalContext.current, f.variant.size), R.string.version to f.version, R.string.fact_devices to f.bandsText).forEachIndexed { i, (name, value) ->
                if (i > 0) VerticalDivider(Modifier.height(34.dp))
                Column(Modifier.weight(1f), Arrangement.spacedBy(8.dp), Alignment.CenterHorizontally) {
                    Text(stringResource(name), Modifier.lettersOnly(type.bodySmall), gray, style = type.bodySmall, maxLines = 1)
                    Text(value, Modifier.lettersOnly(type.titleMediumEmphasized), style = type.titleMediumEmphasized, maxLines = 1)
                }
            }
        }
        HorizontalDivider(Modifier.padding(horizontal = 16.dp))
        val n = store.stats[f.key]
        Box(Modifier.padding(vertical = 16.dp).height(10.dp).wrapContentHeight(unbounded = true)) { Numbers(counted(R.plurals.views, n?.views ?: 0), counted(R.plurals.downloads, n?.downloads ?: 0)) }
    }
    if (f.options.size > 1) Language(vm, f)
    Actions(vm, f)
    if (f.whatsNew.isNotEmpty() && vm.offer(f) == Offer.UPDATE) Block {
        Column(Modifier.padding(16.dp), Arrangement.spacedBy(8.dp)) {
            Text(stringResource(R.string.whats_new, f.version), Modifier.lettersOnly(type.titleMediumEmphasized), style = type.titleMediumEmphasized)
            Text(f.whatsNew, Modifier.lettersOnly(type.bodyMedium), gray, style = type.bodyMedium)
        }
    }
    if (f.about.isNotEmpty()) Text(f.about, Modifier.padding(16.dp, 4.dp), gray, style = type.bodyMedium)
    Information(f)
    val wide = Modifier.fillMaxWidth().height(ButtonDefaults.MediumContainerHeight)
    Tonal(stringResource(R.string.edit_face), wide, enabled = false) {}   // редактора на Android ще немає
    if (vm.bandFaces.installed[f.id] != null && vm.placing != f.key) {
        var asking by remember { mutableStateOf(false) }
        Tonal(stringResource(R.string.menu_delete), wide, !vm.busy && vm.deleting == null, danger = true, wait = vm.deleting == f.id) { asking = true }
        if (asking) DeleteDialog(f.name, { asking = false }) { vm.deleteFace(f.id) }
    }
}

/** «42 перегляди», «1.2k переглядів» */
@Composable
private fun counted(words: Int, n: Int) = pluralStringResource(words, if (n < 1000) n else 1000, short(n))

@Composable
private fun Previews(vm: MainViewModel, f: StoreFace) {
    val store = vm.store
    var style by remember(f.key) { mutableIntStateOf(0) }
    var picked by remember(f.key) { mutableIntStateOf(0) }
    // в іншій мові стилів чи кольорів може бути менше
    if (style > 0 && style >= f.styles.size) style = 0
    val colors = f.colors(style)
    val color = if (picked < colors.size) picked else 0
    val look = f.look(style, color)
    val main = picture(store, f, look?.main, f.styles.getOrNull(style)?.anim.takeIf { color == 0 })
    val aod = picture(store, f, look?.aod, null)
    LaunchedEffect(main) { store.look = main }
    // щойно відкрито — усі стилі й кольори разом, щоб перемикання було миттєвим
    LaunchedEffect(f.id, store.round) { store.pictures.prepare(f) }
    val choice = f.styles.size > 1 || colors.size > 1
    Block {
        Row(Modifier.fillMaxWidth().padding(top = PREVIEW_EDGE, bottom = if (choice) PREVIEW_GAP else PREVIEW_EDGE), Arrangement.spacedBy(28.dp, Alignment.CenterHorizontally)) {
            Captioned(R.string.look_normal, main, vm.bandPreview.shows(main))
            if (look?.aod != null) Captioned(R.string.look_aod, aod, false)
        }
        if (choice) LookPicker(f.styles.map { it.name }, colors, style, color, { next ->
            // колір лишається, якщо він є в новому стилі, інакше — перший
            picked = f.colors(next).indexOf(colors.getOrNull(color)).coerceAtLeast(0)
            style = next
        }) { picked = it }
    }
}

@Composable
private fun Captioned(text: Int, preview: FacePreview?, onBand: Boolean) = Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(PREVIEW_GAP)) {
    FaceCapsule(preview, onBand = onBand)
    Text(stringResource(text), Modifier.lettersOnly(type.labelLarge), scheme.onSurfaceVariant, style = type.labelLarge, maxLines = 1)
}

@Composable
private fun Language(vm: MainViewModel, f: StoreFace) = Box {
    var open by remember { mutableStateOf(false) }
    val free = vm.placing != f.key
    Item(0, 1, stringResource(R.string.language), { if (free) open = true }, trailing = { ValueAndIcon(f.options.firstOrNull { it.key == f.variant.key }?.label, R.drawable.ic_updown) })
    Box(Modifier.align(Alignment.BottomEnd)) {
        ScrollMenu(open, { open = false }) {
            DropdownMenuGroup(MenuDefaults.groupShape(0, 1)) {
                f.options.forEachIndexed { i, o -> Choice(o.label, null, o.key == f.variant.key, i, f.options.size) { open = false; vm.store.choose(f.key, o.key) } }
            }
        }
    }
}

@Composable
private fun Actions(vm: MainViewModel, f: StoreFace) {
    val high = Modifier.height(ButtonDefaults.MediumContainerHeight)
    if (vm.offer(f) != Offer.INSTALLED) return ActionButton(vm, f, high.fillMaxWidth(), true)
    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        Done(R.string.store_installed, high.weight(1f))
        if (vm.bandFaces.active == f.id) Done(R.string.store_active, high.weight(1f))
        else Button({ vm.selectFace(f.id) }, ButtonDefaults.shapes(), high.weight(1f), enabled = !vm.busy && vm.deleting == null) { Text(stringResource(R.string.menu_select), maxLines = 1) }
    }
}

@Composable
private fun Information(f: StoreFace) {
    val phone = LocalContext.current.resources.configuration.locales[0]
    Text(stringResource(R.string.info), Modifier.padding(start = 16.dp, top = 8.dp), scheme.heading, style = type.titleSmallEmphasized)
    Tiles({ Tile(R.drawable.ic_tile_band, stringResource(R.string.info_fits), f.bandsText, "Xiaomi Smart Band", it) }, {
        val styles = f.styles.size.coerceAtLeast(1)
        val colors = f.variant.colors
        Tile(R.drawable.ic_tile_look, stringResource(R.string.info_look), pluralStringResource(R.plurals.styles, styles, styles),
            if (colors.size > 1) pluralStringResource(R.plurals.colors, colors.size, colors.size) else stringResource(R.string.info_one_color), it, colors)
    })
    val language = @Composable { m: Modifier -> Tile(R.drawable.ic_tile_language, stringResource(R.string.language), f.language, stringResource(R.string.info_any_time), m) }
    val day = f.updated ?: f.added
    if (day == null) Tiles(language, { Spacer(it) })
    else Tiles(language, { Tile(R.drawable.ic_tile_date, stringResource(R.string.info_updated), remember(day, phone) { day.format(DateTimeFormatter.ofPattern(android.text.format.DateFormat.getBestDateTimePattern(phone, "dMMMM"), phone)) }, "${day.year}", it) })
    if (f.kinds.isNotEmpty()) Block {
        Column(Modifier.padding(16.dp), Arrangement.spacedBy(12.dp)) {
            TileTitle(R.drawable.ic_tile_tag, stringResource(R.string.info_kinds))
            CompositionLocalProvider(LocalMinimumInteractiveComponentSize provides 0.dp) {
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    f.kinds.forEach { kind -> SuggestionChip({}, { Text(kind, maxLines = 1) }) }
                }
            }
        }
    }
}

@Composable
private fun Tiles(first: @Composable (Modifier) -> Unit, second: @Composable (Modifier) -> Unit) = Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
    first(Modifier.weight(1f))
    second(Modifier.weight(1f))
}

@Composable
private fun TileTitle(@DrawableRes icon: Int, title: String) = Row(Modifier.height(12.dp).wrapContentHeight(unbounded = true), Arrangement.spacedBy(6.dp), Alignment.CenterVertically) {
    Icon(painterResource(icon), null, tint = scheme.primary)
    Text(title, style = type.labelMedium, color = scheme.onSurfaceVariant, maxLines = 1)
}

@Composable
private fun Tile(@DrawableRes icon: Int, title: String, value: String, note: String, modifier: Modifier, colors: List<String> = emptyList()) =
    Card(modifier, shape = MaterialTheme.shapes.large, colors = CardDefaults.cardColors(containerColor = scheme.surfaceBright)) {
        Column(Modifier.padding(16.dp)) {
            TileTitle(icon, title)
            Text(value, Modifier.padding(top = 12.dp, bottom = 8.dp).lettersOnly(type.titleMediumEmphasized), style = type.titleMediumEmphasized, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
                if (colors.size > 1) Box(Modifier.height(9.dp).wrapContentHeight(unbounded = true)) { Dots(colors, 13.dp, false) }
                // не вміщається — трохи дрібніше, як в iOS
                Text(note, Modifier.lettersOnly(type.bodySmall), scheme.onSurfaceVariant, autoSize = TextAutoSize.StepBased(9.sp, type.bodySmall.fontSize, 0.25.sp), style = type.bodySmall, maxLines = 1)
            }
        }
    }

@Composable
fun DeleteDialog(name: String, close: () -> Unit, note: Int = R.string.delete_note, delete: () -> Unit) = AlertDialog(close, {
    TextButton({ close(); delete() }, ButtonDefaults.shapes()) { Text(stringResource(R.string.delete), color = scheme.error) }
}, dismissButton = { TextButton(close, ButtonDefaults.shapes()) { Text(stringResource(R.string.cancel)) } },
    title = { Text(stringResource(R.string.delete_title, name)) }, text = { Text(stringResource(note)) })

// endregion
