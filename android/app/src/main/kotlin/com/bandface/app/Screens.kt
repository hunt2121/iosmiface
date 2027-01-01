@file:OptIn(ExperimentalMaterial3Api::class, ExperimentalMaterial3ExpressiveApi::class)

package com.bandface.app

import android.Manifest
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.annotation.DrawableRes
import androidx.compose.foundation.background
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.layout.FirstBaseline
import androidx.compose.ui.layout.LastBaseline
import androidx.compose.ui.layout.layout
import androidx.compose.foundation.relocation.bringIntoViewRequester
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.clickable
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.RoundRect
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.clipPath
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.FilterQuality
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.repeatOnLifecycle
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.foundation.lazy.grid.rememberLazyGridState
import com.bandface.app.face.FacePreview
import kotlin.math.roundToInt

// Увесь вигляд — з бібліотеки Material 3 Expressive: кольори системи, форми, шрифти й елементи без власних значень
private val scheme @Composable get() = MaterialTheme.colorScheme

private enum class Page { KEY, LOG, APPS }

/** Картки з прев'ю, як в iOS: від капсули чи останніх літер до верхнього й нижнього краю — більше, ніж між елементами */
internal val PREVIEW_EDGE = 22.dp
internal val PREVIEW_GAP = 18.dp

/** Циферблат, який зараз на екрані браслета */
internal val ACTIVE = Color(0xFF22A846)

@Composable
fun App(vm: MainViewModel) {
    val dark = when (vm.theme) { "light" -> false; "dark", "black" -> true; else -> isSystemInDarkTheme() }
    val activity = LocalContext.current as? ComponentActivity
    SideEffect {
        // значки рядка стану й нижньої смуги — темні на світлому, світлі на темному
        val none = android.graphics.Color.TRANSPARENT
        val style = if (dark) SystemBarStyle.dark(none) else SystemBarStyle.light(none, none)
        activity?.enableEdgeToEdge(style, style)
    }
    val ctx = LocalContext.current
    // Android 12+ — кольори системи (Material You), раніше — стандартні кольори бібліотеки
    val colors = when {
        vm.theme == "black" -> BlackColors
        Build.VERSION.SDK_INT >= 31 -> if (dark) dynamicDarkColorScheme(ctx) else dynamicLightColorScheme(ctx)
        dark -> darkColorScheme()
        else -> expressiveLightColorScheme()
    }
    // поки файл передається, екран не гасне, як в iOS
    val view = LocalView.current
    DisposableEffect(vm.busy) { view.keepScreenOn = vm.busy; onDispose { view.keepScreenOn = false } }
    MaterialExpressiveTheme(colorScheme = colors, motionScheme = MotionScheme.expressive()) {
        var tab by remember { mutableIntStateOf(0) }
        var page by remember { mutableStateOf<Page?>(null) }
        LaunchedEffect(vm.opened) { if (vm.opened > 0) { tab = 0; page = null } }
        vm.archive?.let { ArchivePicker(vm, it) }
        val store = vm.store
        val open = page?.takeIf { tab == if (it == Page.APPS) 0 else 3 }
        /** Відкрита сторінка циферблата: інша модель браслета — її може вже не бути */
        val face = if (tab == 1) store.faces.firstOrNull { it.key == store.page } else null
        BackHandler(tab != 0 || open != null) { if (open != null) page = null else if (face != null) store.page = null else tab = 0 }
        // список магазину лишається там, де його залишили
        val grid = rememberLazyGridState()
        // каталог оновлюється при запуску, для нового браслета й кнопкою «Оновити»; тут — лише якщо його ще немає
        LaunchedEffect(tab) { if (tab == 1) { if (!store.current) store.refreshCatalog(); store.loadStats() } }
        // кнопка «Прев'ю»: вийшли з екрана, відкрили інший файл чи циферблат — вимикається; інший стиль, колір чи мова — браслет одразу показує новий вигляд
        LaunchedEffect(tab, open, face?.key, vm.face) { vm.bandPreview.off() }
        val screen = if (face != null) BandPreview.Screen.STORE else BandPreview.Screen.HOME
        val look = if (face != null) vm.storeLook(face) else vm.bandLook.takeIf { tab == 0 && open == null }
        LaunchedEffect(look) {
            if (look != null) vm.bandPreview.update(screen, look)
            else if (face == null || face.id in vm.bandFaces.ids) vm.bandPreview.off()   // на сторінці магазину картинка нового вигляду може ще завантажуватись
        }
        vm.notice?.let { n ->
            AlertDialog({ vm.notice = null }, {
                TextButton({
                    vm.notice = null
                    when (n.go) { MainViewModel.Go.KEY -> { tab = 3; page = Page.KEY }; MainViewModel.Go.HOME -> tab = 0; null -> Unit }
                }, ButtonDefaults.shapes()) { Text(stringResource(R.string.ok)) }
            }, text = { Text(n.text) })
        }
        key(tab, open, face?.key) {
            val list = tab == 1 && face == null
            val inner = open != null || face != null
            val scroll = rememberScrollState()
            val title = when {
                face != null -> face.name
                list -> storeTitle(store)
                else -> stringResource(when { open == Page.KEY -> R.string.tab_key; open == Page.LOG -> R.string.tab_log; open == Page.APPS -> R.string.apps; tab == 0 -> R.string.tab_home; else -> R.string.settings })
            }
            Scaffold(
                containerColor = scheme.surfaceContainer,
                topBar = {
                    // закріплений угорі: на головних сторінках текст середнього розміру, на внутрішніх — звичайного
                    TopAppBar(
                        title = {
                            Text(title, maxLines = 1, overflow = TextOverflow.Ellipsis, style = if (inner) LocalTextStyle.current else MaterialTheme.typography.headlineMediumEmphasized)
                        },
                        navigationIcon = {
                            if (inner) FilledTonalIconButton({ if (face != null) store.page = null else page = null }, IconButtonDefaults.shapes(), Modifier.padding(start = 8.dp), colors = barButtonColors()) {
                                Icon(painterResource(R.drawable.ic_back), stringResource(R.string.back), Modifier.size(24.dp))
                            }
                        },
                        actions = {
                            if (tab == 0 && open == null || face != null) PreviewButton(vm, screen, look, title)
                            if (tab == 0 && open == null) InstalledMenu(vm) { f -> store.openInstalled(f.page!!, f.id); tab = 1 }
                            if (list) FilterMenu(store) { grid.requestScrollToItem(0) }
                        },
                        // колір тла, 85 %: вміст, що заїхав під заголовок, ледь просвічує; у чорній темі з розмиттям 50 %
                        colors = TopAppBarDefaults.topAppBarColors(containerColor = scheme.surfaceContainer.copy(alpha = if (scheme.blurred) 0.5f else 0.85f)),
                    )
                },
                bottomBar = { TabBar(tab, !vm.keyValid) { if (it == tab) { if (it == 1) store.page = null else page = null }; tab = it } },
            ) { inset ->
                Box(if (scheme.blurred) Modifier.blurUnderBars(inset.calculateTopPadding(), inset.calculateBottomPadding()) else Modifier) {
                if (list) StoreList(vm, grid, inset)
                else Column(Modifier.fillMaxSize().verticalScroll(scroll).padding(inset).padding(start = 16.dp, end = 16.dp, top = 7.dp, bottom = 24.dp), Arrangement.spacedBy(if (face != null) 12.dp else 29.dp)) {
                    when {
                        face != null -> StorePage(vm, face)
                        open == Page.KEY -> KeyPage(vm)
                        open == Page.LOG -> LogPage(vm)
                        open == Page.APPS -> AppsPage(vm)
                        tab == 0 -> HomeTab(vm, { page = Page.APPS }) { tab = 3; page = Page.KEY }
                        else -> SettingsTab(vm) { page = it }
                    }
                }
                }
            }
        }
    }
}

/** Кнопка «Прев'ю» вгорі екрана: показує вибраний циферблат на браслеті, поки її не натиснуть знову.
 *  На Головній — з написом (якщо він вміщається поруч із назвою екрана), на сторінці циферблата — лише значок */
@Composable
private fun PreviewButton(vm: MainViewModel, screen: BandPreview.Screen, look: FacePreview?, title: String) {
    val preview = vm.bandPreview
    val on = preview.screen == screen
    val enabled = on || look != null && vm.connectedName != null && !vm.busy && !preview.installing
    val word = stringResource(R.string.preview_button)
    val click = { if (look != null) vm.togglePreview(screen, look) else preview.off() }
    // поки на браслет ставиться міні-застосунок, на місці значка — індикатор
    val icon = @Composable { label: String? ->
        if (on && preview.installing) LoadingIndicator(Modifier.requiredSize(24.dp), LocalContentColor.current)
        else Icon(painterResource(R.drawable.ic_preview), label, Modifier.size(13.dp, 25.dp))
    }
    if (screen == BandPreview.Screen.HOME && previewWordFits(title, word)) {
        val colors = if (on) ButtonDefaults.buttonColors() else ButtonDefaults.filledTonalButtonColors(containerColor = scheme.barButton, contentColor = scheme.onSecondaryContainer)
        Button(click, ButtonDefaults.shapes(), Modifier.padding(end = 4.dp).height(40.dp).semantics { selected = on }, enabled, colors = colors, contentPadding = PaddingValues(16.dp, 0.dp)) {
            Box(Modifier.width(13.dp), Alignment.Center) { icon(null) }
            Spacer(Modifier.width(7.dp))
            Text(word, maxLines = 1, softWrap = false)
        }
    } else {
        val place = Modifier.padding(end = if (screen == BandPreview.Screen.HOME) 0.dp else 8.dp).semantics { selected = on }
        if (on) FilledIconButton(click, IconButtonDefaults.shapes(), place, enabled) { icon(word) }
        else FilledTonalIconButton(click, IconButtonDefaults.shapes(), place, enabled, barButtonColors()) { icon(word) }
    }
}

/** Напис є лише там, де він не заважає назві екрана: на збільшеному екрані чи шрифті місця може не бути */
@Composable
private fun previewWordFits(title: String, word: String): Boolean {
    val measurer = rememberTextMeasurer()
    val big = MaterialTheme.typography.headlineMediumEmphasized
    val small = MaterialTheme.typography.labelLarge
    val screen = androidx.compose.ui.platform.LocalConfiguration.current.screenWidthDp.dp
    return with(LocalDensity.current) {
        fun width(text: String, style: TextStyle) = measurer.measure(text, style, softWrap = false, maxLines = 1).size.width.toDp()
        // поля екрана, «Встановлені» з полями 56, кнопка без напису 52, проміжок до назви 12
        16.dp + width(title, big) + 12.dp + 52.dp + width(word, small) + 4.dp + 56.dp + 4.dp <= screen
    }
}

/** Нижнє меню; редактор поки недоступний */
@Composable
private fun TabBar(selected: Int, noKey: Boolean, onSelect: (Int) -> Unit) {
    val items = listOf(
        Triple(R.string.tab_home, R.drawable.ic_tab_watch, true), Triple(R.string.tab_store, R.drawable.ic_tab_store, true),
        Triple(R.string.tab_editor, R.drawable.ic_tab_editor, false), Triple(R.string.tab_more, R.drawable.ic_tab_more, true),
    )
    val blue = scheme.tab
    val colors = if (blue == null) ShortNavigationBarItemDefaults.colors()
    else ShortNavigationBarItemDefaults.colors().copy(selectedIndicatorColor = scheme.barButton, selectedIconColor = blue, selectedTextColorTopIconPosition = blue, selectedTextColorStartIconPosition = blue, unselectedIconColor = Color.White, unselectedTextColor = Color.White)
    ShortNavigationBar(containerColor = if (scheme.blurred) scheme.surfaceContainer.copy(alpha = 0.5f) else ShortNavigationBarDefaults.containerColor) {
        items.forEachIndexed { i, (label, icon, on) ->
            ShortNavigationBarItem(selected == i, { onSelect(i) }, {
                // ключа немає — на «Ще» знак «!», як в iOS
                BadgedBox({ if (i == 3 && noKey) Badge { Text("!") } }) { Icon(painterResource(icon), null, Modifier.size(24.dp)) }
            },
                { Text(stringResource(label), maxLines = 1) }, enabled = on, colors = colors)
        }
    }
}

/** Розділ (від заголовка сторінки й між розділами видно по 32 dp, як в iOS): назва, група рядків Material (`SegmentedListItem`), пояснення під нею */
@Composable
internal fun Section(title: String, footer: String? = null, footerColor: Color = scheme.onSurfaceVariant, content: @Composable ColumnScope.() -> Unit) = Column {
    Text(title, style = MaterialTheme.typography.titleSmallEmphasized, color = scheme.heading, maxLines = 1,
        modifier = Modifier.padding(start = 16.dp, end = 16.dp, bottom = 10.dp))
    Column(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(ListItemDefaults.SegmentedGap), content = content)
    if (footer != null) Text(footer, style = MaterialTheme.typography.bodyMedium, color = footerColor, modifier = Modifier.padding(start = 16.dp, end = 16.dp, top = 10.dp, bottom = 4.dp))
}

/** Рядок групи: `index` із `count` — кути групи заокруглені більше; під час натискання форма плавно змінюється */
@Composable
internal fun Item(index: Int, count: Int, title: String, onClick: (() -> Unit)? = null, color: Color = Color.Unspecified,
                 leading: @Composable (() -> Unit)? = null, trailing: @Composable (() -> Unit)? = null) =
    Item(index, count, listOf(title), onClick, color, leading, trailing)

@Composable
internal fun Item(index: Int, count: Int, titles: List<String>, onClick: (() -> Unit)? = null, color: Color = Color.Unspecified,
                 leading: @Composable (() -> Unit)? = null, trailing: @Composable (() -> Unit)? = null) {
    // один рядок — уся картка велика; у бібліотеці для одного рядка форма звичайного списку
    val big = MaterialTheme.shapes.large
    val shapes = if (count == 1) ListItemDefaults.shapes(shape = big) else ListItemDefaults.segmentedShapes(index, count)
    val colors = ListItemDefaults.segmentedColors(containerColor = scheme.surfaceBright)
    val text = @Composable { FitText(titles, color) }
    if (onClick != null) SegmentedListItem(onClick, shapes, Modifier.heightIn(min = 64.dp), leadingContent = leading, trailingContent = trailing,
        verticalAlignment = Alignment.CenterVertically, colors = colors, content = text)
    else SegmentedListItem(shapes, Modifier.heightIn(min = 64.dp), leadingContent = leading, trailingContent = trailing,
        verticalAlignment = Alignment.CenterVertically, colors = colors, content = text)
}

/** Картка з кнопками чи полем: форма й колір ті самі, що в рядків групи */
@Composable
internal fun Block(content: @Composable ColumnScope.() -> Unit) =
    Card(Modifier.fillMaxWidth(), shape = MaterialTheme.shapes.large, colors = CardDefaults.cardColors(containerColor = scheme.surfaceBright), content = content)

@Composable
internal fun RowIcon(@DrawableRes icon: Int, size: Dp = 16.dp, tint: Color = scheme.onSurfaceVariant) =
    Icon(painterResource(icon), null, Modifier.size(size), tint = tint)

@Composable
internal fun ValueAndIcon(value: String?, @DrawableRes icon: Int?) = Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
    if (value != null) Text(value, style = MaterialTheme.typography.bodyLarge, color = scheme.onSurfaceVariant, maxLines = 1)
    if (icon != null) RowIcon(icon, 18.dp)
}

@Composable
internal fun Tonal(text: String, modifier: Modifier = Modifier, enabled: Boolean = true, danger: Boolean = false, wait: Boolean = false, onClick: () -> Unit) =
    FilledTonalButton(onClick, ButtonDefaults.shapes(), modifier, enabled = enabled, contentPadding = PaddingValues(horizontal = 12.dp),
        colors = if (danger) ButtonDefaults.filledTonalButtonColors(scheme.errorContainer, scheme.onErrorContainer) else ButtonDefaults.filledTonalButtonColors()) { if (wait) LoadingIndicator(Modifier.size(28.dp)) else Text(text, maxLines = 1) }

@Composable
private fun Primary(text: String, modifier: Modifier = Modifier, enabled: Boolean = true, onClick: () -> Unit) =
    Button(onClick, ButtonDefaults.shapes(), modifier, enabled = enabled, contentPadding = PaddingValues(horizontal = 12.dp)) { Text(text, maxLines = 1) }

/** «Xiaomi Smart Band 10 E3B4» → «Xiaomi Smart Band 10» */
internal fun model(name: String) = name.replace(Regex(" [0-9A-Fa-f]{4}$"), "")

@Composable
private fun HomeTab(vm: MainViewModel, openApps: () -> Unit, openKey: () -> Unit) {
    if (!vm.keyValid) Section(stringResource(R.string.tab_key), stringResource(R.string.add_key_note)) {
        Item(0, 1, stringResource(R.string.add_key), openKey, leading = { RowIcon(R.drawable.ic_key_line, 26.dp, scheme.primary) })
    }
    DeviceSection(vm)
    InstallSection(vm)
    Section(stringResource(R.string.apps_card)) {
        Item(0, 1, stringResource(R.string.apps), openApps, leading = { AppIcon(44.dp, 2.dp) },
            trailing = { RowIcon(R.drawable.ic_next, 24.dp) })
    }
}

@Composable
private fun DeviceSection(vm: MainViewModel) {
    val permissions = if (Build.VERSION.SDK_INT >= 31) arrayOf(Manifest.permission.BLUETOOTH_SCAN, Manifest.permission.BLUETOOTH_CONNECT)
    else arrayOf(Manifest.permission.ACCESS_FINE_LOCATION)
    val launcher = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { if (it.values.all { ok -> ok }) vm.scan() }
    val ctx = LocalContext.current
    val name = vm.connectedName
    val connecting = vm.connecting
    val error = vm.bandError
    Section(stringResource(R.string.device),
        footer = if (name != null) vm.bandNote else if (error != null) error else null) {
        when {
            name != null -> Item(0, 1, model(name), leading = { RowIcon(R.drawable.ic_tab_watch, 26.dp, scheme.primary) },
                trailing = { Disconnect(R.string.disconnect) { vm.disconnect() } })
            connecting != null -> Item(0, 1, model(connecting).removePrefix("Xiaomi ").let { m ->
                // не вміщається — коротший текст, як в iOS: без «Smart», далі без назви
                listOf(stringResource(R.string.connecting, m), stringResource(R.string.connecting, m.replace("Smart ", "")), stringResource(R.string.connecting_short))
            }, leading = { LoadingIndicator(Modifier.size(32.dp)) },
                trailing = { Disconnect(R.string.cancel_connect) { vm.cancelConnect() } })
            else -> {
                val count = 1 + vm.devices.size
                Item(0, count, stringResource(if (vm.scanning) R.string.stop_scan else R.string.scan), { if (vm.scanning) vm.stopScan() else launcher.launch(permissions) }, scheme.primary)
                vm.devices.forEachIndexed { i, d -> Item(i + 1, count, d.name, { vm.connect(d) }, leading = { RowIcon(R.drawable.ic_tab_watch, 26.dp) }) }
            }
        }
    }
}

/** Червоний, як в iOS: системний колір помилки в темній темі рожевий */
private val DISCONNECT = Color(0xFFE8382F)

@Composable
private fun Disconnect(label: Int, enabled: Boolean = true, onClick: () -> Unit) =
    IconButton(onClick, IconButtonDefaults.shapes(), enabled = enabled) {
        Icon(painterResource(R.drawable.ic_disconnect), stringResource(label), Modifier.size(26.dp), tint = DISCONNECT)
    }

@Composable
private fun InstallSection(vm: MainViewModel) {
    val picker = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { if (it != null) vm.pickFace(it) }
    val gray = scheme.onSurfaceVariant
    Section(stringResource(R.string.install_card)) { Block { Column {
        Row(Modifier.padding(16.dp, PREVIEW_EDGE, 16.dp, if (vm.looks == null) PREVIEW_EDGE else PREVIEW_GAP), horizontalArrangement = Arrangement.spacedBy(16.dp), verticalAlignment = Alignment.CenterVertically) {
            FaceCapsule(vm.preview, onBand = vm.bandPreview.shows(vm.preview))
            // місце під назву, кнопки й прогрес постійне: нічого не стрибає
            Column(Modifier.weight(1f)) {
                Column(Modifier.fillMaxWidth().height(74.dp).padding(horizontal = 14.dp), verticalArrangement = Arrangement.spacedBy(3.dp)) {
                    Text(vm.faceName ?: stringResource(R.string.no_face), style = MaterialTheme.typography.titleMediumEmphasized, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    Text(if (vm.face != null) vm.faceInfo else stringResource(R.string.format_hint), style = MaterialTheme.typography.bodySmall, color = gray, maxLines = 1)
                    Text(if (vm.face != null) vm.fileName ?: " " else stringResource(R.string.pick_hint), style = MaterialTheme.typography.bodySmall, color = gray, maxLines = 1, overflow = TextOverflow.Ellipsis)
                }
                if (vm.face == null) Primary(stringResource(R.string.pick_face), Modifier.fillMaxWidth()) { vm.picking = true; picker.launch(arrayOf("*/*")) }
                else Tonal(stringResource(R.string.pick_other), Modifier.fillMaxWidth(), !vm.busy) { vm.picking = true; picker.launch(arrayOf("*/*")) }
                Primary(stringResource(R.string.install), Modifier.fillMaxWidth(), !vm.busy && vm.face != null && vm.connectedName != null) { vm.install() }
                Box(Modifier.fillMaxWidth().padding(top = 12.dp).height(36.dp).padding(horizontal = 14.dp)) {
                    val p = vm.progress
                    if (p != null) Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                        LinearWavyProgressIndicator({ p }, Modifier.fillMaxWidth())
                        Row {
                            Text(vm.progressText, Modifier.weight(1f), style = MaterialTheme.typography.bodySmall, color = gray, maxLines = 1)
                            Text("${(p * 100).toInt()}%", style = MaterialTheme.typography.bodySmall, color = gray)
                        }
                    } else vm.status?.let { Text(it, style = MaterialTheme.typography.bodySmall, color = if (vm.statusIsError) scheme.error else scheme.ok, maxLines = 2) }
                }
            }
        }
        vm.looks?.let { looks -> LookPicker(looks.styles.map { it.name }, vm.lookColors, vm.lookStyle, vm.lookColor, vm::pickStyle, vm::pickColor) }
    } } }
}

/** Вибір стилю й кольору під капсулою. Відступи як в iOS: між капсулою, стилями, кольорами й літерами підпису — однакові;
 *  від літер підпису до низу картки — стільки ж, скільки від верху картки до капсули */
@Composable
internal fun LookPicker(styles: List<String>, colors: List<String>, style: Int, color: Int, onStyle: (Int) -> Unit, onColor: (Int) -> Unit) {
    Column(Modifier.fillMaxWidth().padding(start = 16.dp, end = 16.dp, bottom = PREVIEW_EDGE), Arrangement.spacedBy(PREVIEW_GAP), Alignment.CenterHorizontally) {
        if (styles.size > 1) BoxWithConstraints(Modifier.widthIn(max = 110.dp * styles.size)) {
            val names = styles.mapIndexed { i, name -> name.ifEmpty { stringResource(R.string.style_n, i + 1) } }
            val measurer = rememberTextMeasurer()
            val font = MaterialTheme.typography.labelLarge
            val gap = ButtonGroupDefaults.ConnectedSpaceBetween
            val widths = with(LocalDensity.current) { names.map { measurer.measure(it, font, maxLines = 1).size.width.toDp() + 10.dp } }
            // рівна ширина; якщо якась назва не вміщається — ширина за довжиною назв
            val equal = widths.max() <= (maxWidth - gap * (styles.size - 1)) / styles.size
            // без прозорого поля 4 dp над і під кнопками: відступ — до самої кнопки (натискати можна й поруч)
            CompositionLocalProvider(LocalMinimumInteractiveComponentSize provides 0.dp) { Row(Modifier.selectableGroup(), Arrangement.spacedBy(gap)) {
                names.forEachIndexed { i, name ->
                    ToggleButton(i == style, { onStyle(i) }, Modifier.weight(if (equal) 1f else widths[i].value).semantics { role = Role.RadioButton },
                        shapes = when (i) {
                            0 -> ButtonGroupDefaults.connectedLeadingButtonShapes()
                            names.lastIndex -> ButtonGroupDefaults.connectedTrailingButtonShapes()
                            else -> ButtonGroupDefaults.connectedMiddleButtonShapes()
                        }, contentPadding = PaddingValues(horizontal = 4.dp)) {
                        Text(name, maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis)
                    }
                }
            } }
        }
        if (colors.size > 1) {
            // до 7 кольорів — один ряд; 8–12 — перший ряд 5, решта на другому; більше — по 7 у ряд, як в iOS
            val rows = when {
                colors.size <= 7 -> listOf(colors.indices.toList())
                colors.size <= 12 -> listOf((0..4).toList(), (5..colors.lastIndex).toList())
                else -> colors.indices.chunked(7)
            }
            Column(Modifier.selectableGroup(), Arrangement.spacedBy(12.dp), Alignment.CenterHorizontally) {
                rows.forEach { row -> Row(horizontalArrangement = Arrangement.spacedBy(if (row.size > 6 || colors.size > 12) 6.dp else 12.dp)) { row.forEach { i -> ColorDot(colors[i], i == color) { onColor(i) } } } }
            }
        }
        Text(stringResource(if (styles.size > 1 && colors.size > 1) R.string.look_both else if (styles.size > 1) R.string.look_style else R.string.look_color),
            Modifier.lettersOnly(MaterialTheme.typography.bodySmall), style = MaterialTheme.typography.bodySmall, color = scheme.onSurfaceVariant, textAlign = TextAlign.Center)
    }
}

/** Висота тексту — від верху великих літер першого рядка до низу літер останнього: порожнє місце рядка не додається до відступів */
@Composable
internal fun Modifier.lettersOnly(style: TextStyle): Modifier {
    val size = with(LocalDensity.current) { style.fontSize.toPx() }
    val capital = remember(size) { android.graphics.Rect().also { android.graphics.Paint().apply { textSize = size }.getTextBounds("H", 0, 1, it) }.height() }
    return layout { text, limits ->
        val p = text.measure(limits)
        val top = p[FirstBaseline] - capital
        layout(p.width, p[LastBaseline] - top) { p.place(0, -top) }
    }
}

/** Кружок 30 dp; у вибраного кільце його ж кольору, у світлій темі для дуже світлих — світло-сіре */
@Composable
private fun ColorDot(hex: String, selected: Boolean, onClick: () -> Unit) {
    val color = Color(android.graphics.Color.parseColor(hex))
    val light = 0.299f * color.red + 0.587f * color.green + 0.114f * color.blue > 0.85f && scheme.surface.luminance() > 0.5f
    val outline = scheme.onSurface.copy(alpha = 0.15f)
    Canvas(Modifier.size(36.dp).clip(CircleShape).selectable(selected, role = Role.RadioButton, onClick = onClick).semantics { contentDescription = hex }) {
        drawCircle(color, 15.dp.toPx())
        drawCircle(outline, 14.75.dp.toPx(), style = Stroke(0.5.dp.toPx()))
        if (selected) drawCircle(if (light) Color(0xFFC0C0C5) else color, 16.75.dp.toPx(), style = Stroke(2.5.dp.toPx()))
    }
}

/** Циферблат 96×236 з рамкою 3 dp назовні; форма — CircleShape з бібліотеки. Картинка завжди 289×708, анімація лише поки екран видно.
 *  Рамка, як в iOS: зелена — циферблат на екрані браслета, кольору теми — його прев'ю зараз видно на браслеті */
@Composable
internal fun FaceCapsule(preview: FacePreview?, active: Boolean = false, onBand: Boolean = false) =
    Surface(Modifier.size(102.dp, 242.dp), shape = CircleShape, color = if (onBand) scheme.primary else if (active) ACTIVE else scheme.rim) {
        Surface(Modifier.padding(3.dp), shape = CircleShape, color = if (preview == null) Color.Black else Color.Transparent) {
            if (preview == null) Box(contentAlignment = Alignment.Center) { RowIcon(R.drawable.ic_tab_watch, 30.dp, scheme.outline) }
            else {
                val still = remember(preview) { preview.image.asImageBitmap() }
                val owner = LocalLifecycleOwner.current
                LaunchedEffect(preview, preview.animation, owner) { preview.animation?.let { a -> owner.lifecycle.repeatOnLifecycle(Lifecycle.State.RESUMED) { a.play() } } }
                val inside = remember { Path() }
                Canvas(Modifier.fillMaxSize()) {
                    // кадр читається тут, тож нова картинка лише перемальовує капсулу
                    val image = preview.animation?.shown ?: still
                    if (!preview.reachesEdge) return@Canvas face(image, 0)
                    // Малюнок доходить до краю, і у файлі в нього свої чорні заокруглені кути: щоб вони не проступали вздовж рамки, останні
                    // 2 пікселі біля неї беруть колір трохи глибше (та сама картинка, більша на 4 пікселі з кожного боку), решта — без змін
                    val rim = 2f
                    face(image, 4)
                    inside.rewind()
                    inside.addRoundRect(RoundRect(rim, rim, size.width - rim, size.height - rim, CornerRadius(size.width / 2 - rim)))
                    clipPath(inside) { face(image, 0) }
                }
            }
        }
    }

/** Картинка по центру капсули; `grow` — на скільки пікселів більша з кожного боку */
private fun DrawScope.face(image: ImageBitmap, grow: Int) {
    if (grow == 0 && image.height == size.height.roundToInt()) {
        drawImage(image, Offset(((size.width - image.width) / 2).roundToInt().toFloat(), 0f))
        return
    }
    val k = maxOf(size.width / image.width, size.height / image.height)
    val w = (image.width * k).roundToInt() + 2 * grow; val h = (image.height * k).roundToInt() + 2 * grow
    drawImage(image, dstOffset = IntOffset(((size.width - w) / 2).roundToInt(), ((size.height - h) / 2).roundToInt()), dstSize = IntSize(w, h), filterQuality = FilterQuality.High)
}

@Composable
private fun SettingsTab(vm: MainViewModel, open: (Page) -> Unit) {
    val ctx = LocalContext.current
    Section(stringResource(R.string.device)) {
        Item(0, 2, stringResource(R.string.tab_key), { open(Page.KEY) }, leading = { TileIcon(SettingsTile.KEY) },
            trailing = { RowIcon(if (vm.keyValid) R.drawable.ic_ok else R.drawable.ic_bad, 24.dp, if (vm.keyValid) scheme.ok else scheme.error) })
        Item(1, 2, stringResource(R.string.tab_log), { open(Page.LOG) }, leading = { TileIcon(SettingsTile.LOG) })
    }
    Section(stringResource(R.string.app_section)) {
        var menu by remember { mutableStateOf(false) }
        val themes = listOf("system" to R.string.theme_system, "light" to R.string.theme_light, "dark" to R.string.theme_dark, "black" to R.string.theme_black)
        Item(0, 4, stringResource(R.string.theme), { menu = true }, leading = { TileIcon(SettingsTile.THEME) }, trailing = {
            ValueAndIcon(stringResource(themes.first { it.first == vm.theme }.second), R.drawable.ic_updown)
            DropdownMenuPopup(menu, { menu = false }) {
                DropdownMenuGroup(MenuDefaults.groupShape(0, 1)) {
                    themes.forEachIndexed { i, (id, label) ->
                        SelectableDropdownMenuItem(id == vm.theme, { vm.chooseTheme(id); menu = false }, { Text(stringResource(label)) }, MenuDefaults.itemShape(i, themes.size))
                    }
                }
            }
        })
        Item(1, 4, stringResource(R.string.language), {
            // мова застосунку в системних налаштуваннях (Android 13+), раніше — мова телефона
            val intent = if (Build.VERSION.SDK_INT >= 33) Intent(Settings.ACTION_APP_LOCALE_SETTINGS, Uri.parse("package:" + ctx.packageName)) else Intent(Settings.ACTION_LOCALE_SETTINGS)
            runCatching { ctx.startActivity(intent) }
        }, leading = { TileIcon(SettingsTile.LANGUAGE) }, trailing = { ValueAndIcon(stringResource(R.string.language_name), R.drawable.ic_out) })
        Item(2, 4, stringResource(R.string.privacy), {
            runCatching { ctx.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse("https://github.com/hunt2121/bandface/blob/main/PRIVACY.md"))) }
        }, leading = { TileIcon(SettingsTile.PRIVACY) }, trailing = { ValueAndIcon(null, R.drawable.ic_out) })
        Item(3, 4, stringResource(R.string.version), leading = { TileIcon(SettingsTile.VERSION) }, trailing = { ValueAndIcon(vm.versionLabel, null) })
    }
}

/** Де взяти файли з ключем: велика сторінка Mi Fitness із обведеною іконкою і три кроки; екран сам прокручується до неї */
@Composable
private fun KeyHelp() {
    val view = remember { androidx.compose.foundation.relocation.BringIntoViewRequester() }
    var size by remember { mutableStateOf(androidx.compose.ui.unit.IntSize.Zero) }
    val bar = with(androidx.compose.ui.platform.LocalDensity.current) { 96.dp.toPx() }   // низ екрана закриває панель вкладок
    androidx.compose.runtime.LaunchedEffect(Unit) {
        // удруге — коли заголовок уже згорнувся
        repeat(2) { kotlinx.coroutines.delay(100); view.bringIntoView(androidx.compose.ui.geometry.Rect(0f, 0f, size.width.toFloat(), size.height + bar)) }
    }
    Column(Modifier.bringIntoViewRequester(view).onSizeChanged { size = it }) { Section(stringResource(R.string.help_title)) {
        Block { Column(Modifier.padding(16.dp), Arrangement.spacedBy(12.dp)) {
            // сторінка завжди темна, як у самому Mi Fitness
            Column(Modifier.fillMaxWidth().background(Color.Black, MaterialTheme.shapes.large).padding(20.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                Text(stringResource(R.string.help_page), Modifier.fillMaxWidth(), color = Color.White, style = MaterialTheme.typography.titleLarge)
                androidx.compose.foundation.Canvas(Modifier.padding(vertical = 8.dp).size(156.dp)) {
                    val side = 92.dp.toPx(); val c = center
                    drawRoundRect(Color.White, androidx.compose.ui.geometry.Offset(c.x - side / 2, c.y - side / 2), androidx.compose.ui.geometry.Size(side, side), androidx.compose.ui.geometry.CornerRadius(23.dp.toPx()))
                    drawCircle(Color(0xFFFF6A2B), 24.dp.toPx(), c, style = androidx.compose.ui.graphics.drawscope.Stroke(13.dp.toPx()))
                    drawCircle(Color(0xFFFF3B30), 74.dp.toPx(), c, style = androidx.compose.ui.graphics.drawscope.Stroke(5.dp.toPx()))
                }
                Text("Mi Fitness", color = Color.White, style = MaterialTheme.typography.titleMedium, maxLines = 1)
                for (w in listOf(0.4f, 0.55f)) Box(Modifier.padding(top = 14.dp).fillMaxWidth(w).height(6.dp).align(Alignment.Start).background(Color(0xFF555555), MaterialTheme.shapes.small))
            }
            listOf(R.string.help_1, R.string.help_2, R.string.help_3).forEachIndexed { i, t ->
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text("${i + 1}.", style = MaterialTheme.typography.bodyMedium, color = scheme.primary)
                    Text(stringResource(t), style = MaterialTheme.typography.bodyMedium)
                }
            }
        } }
    } }
}

@Composable
private fun KeyPage(vm: MainViewModel) {
    // вхід на сайті Xiaomi (окреме вікно з браузером) → кукі акаунта → ключі з хмари Mi Fitness
    val login = rememberLauncherForActivityResult(ActivityResultContracts.StartActivityForResult()) { r ->
        val cookies = r.data?.getStringExtra(LoginActivity.COOKIES)
        if (r.resultCode == android.app.Activity.RESULT_OK && !cookies.isNullOrEmpty()) vm.loadCloud(cookies)
    }
    val storage = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { vm.keyAccess() }
    val ctx = LocalContext.current
    val gray = scheme.onSurfaceVariant
    Section(stringResource(R.string.key_title), stringResource(R.string.key_note)) {
        Block { Column(Modifier.padding(16.dp)) {
            TextField(vm.keyText, { vm.editKey(it) }, Modifier.fillMaxWidth().padding(bottom = 8.dp), singleLine = true,
                shape = TextFieldDefaults.roundedShape, colors = TextFieldDefaults.tonalColors(),
                placeholder = { Text(stringResource(R.string.key_hint), maxLines = 1) },
                trailingIcon = { RowIcon(if (vm.keyValid) R.drawable.ic_ok else R.drawable.ic_bad, 24.dp, if (vm.keyValid) scheme.ok else gray) })
            Primary(stringResource(R.string.key_files), Modifier.fillMaxWidth(), !vm.cloudLoading) {
                if (vm.keyFilesAllowed) vm.findKey(quiet = false)
                else if (Build.VERSION.SDK_INT >= 30) { vm.picking = true; vm.keyWanted = true; runCatching { ctx.startActivity(KeyFolder.settings(ctx)) } }
                else storage.launch(Manifest.permission.READ_EXTERNAL_STORAGE)
            }
            Tonal(stringResource(if (vm.cloudLoading) R.string.cloud_loading else R.string.xiaomi_login), Modifier.fillMaxWidth(), !vm.cloudLoading) {
                vm.picking = true; login.launch(Intent(ctx, LoginActivity::class.java))
            }
            Tonal(stringResource(R.string.paste), Modifier.fillMaxWidth()) { vm.pasteKey() }
            // стан ключа: рядок завжди заповнений, як в iOS
            Text(vm.keyLine, Modifier.fillMaxWidth().padding(top = 8.dp), style = MaterialTheme.typography.bodySmall, textAlign = TextAlign.Center, minLines = 1,
                color = if (vm.keyMessage != null && vm.keyMessageIsError) scheme.error else if (vm.keyValid) scheme.ok else gray)
        } }
    }
    if (vm.keyHelp) KeyHelp()
}

@Composable
private fun LogPage(vm: MainViewModel) = Section(stringResource(R.string.activity)) {
    val ctx = LocalContext.current
    Item(0, 1, stringResource(R.string.dev_mode), trailing = { Switch(vm.devMode, { vm.setDev(it) }) })
    Spacer(Modifier.height(8.dp))
    Block { Column(Modifier.padding(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        Primary(stringResource(R.string.share_log), Modifier.fillMaxWidth()) { vm.shareLog(ctx) }
        Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            Tonal(stringResource(R.string.copy), Modifier.weight(1f)) { vm.copyLog() }
            Tonal(stringResource(R.string.clear), Modifier.weight(1f), danger = true) { vm.clearLog() }
        }
        if (vm.log.isNotEmpty()) Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
            for (line in vm.log.takeLast(200)) Text(line, style = MaterialTheme.typography.bodySmall)
        }
    } }
}

/** Перший із текстів, що вміщається в один рядок (як ViewThatFits в iOS) */
@Composable
private fun FitText(options: List<String>, color: Color) {
    val style = MaterialTheme.typography.bodyLarge
    if (options.size == 1) { Text(options[0], color = color, maxLines = 1, overflow = TextOverflow.Ellipsis, style = style); return }
    val measurer = androidx.compose.ui.text.rememberTextMeasurer()
    androidx.compose.foundation.layout.BoxWithConstraints {
        val fits = options.firstOrNull { measurer.measure(it, style, softWrap = false, maxLines = 1).size.width <= constraints.maxWidth } ?: options.last()
        Text(fits, color = color, maxLines = 1, style = style)
    }
}
