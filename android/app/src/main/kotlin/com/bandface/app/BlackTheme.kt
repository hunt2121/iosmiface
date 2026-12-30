package com.bandface.app

import android.os.Build
import androidx.compose.material3.ColorScheme
import androidx.compose.material3.IconButtonDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.blur
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.blur.BlurRadiusSpec
import androidx.compose.ui.graphics.blur.BlurStop
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp

private val BLUE = Color(0xFF0091FF)
private val WHITE = Color.White
private val GRAY = Color(0xFF8D8D92)
private val CARD = Color(0xFF1C1C1E)
private val BUTTON = Color(0xFF39393C)
private val RED = Color(0xFFE8382F)
private val GREEN = Color(0xFF22A846)

/** «Чорна» тема: кольори темної теми iOS (виміряні на знімках BandFace для iPhone), однакові на всіх телефонах */
internal val BlackColors = darkColorScheme(
    primary = BLUE, onPrimary = WHITE, primaryContainer = BLUE, onPrimaryContainer = WHITE, inversePrimary = BLUE,
    secondary = GRAY, onSecondary = WHITE, secondaryContainer = BUTTON, onSecondaryContainer = WHITE,
    tertiary = Color(0xFFFF9230), onTertiary = WHITE, tertiaryContainer = BUTTON, onTertiaryContainer = WHITE,
    background = Color.Black, onBackground = WHITE, surface = Color.Black, onSurface = WHITE,
    // не такий самий, як картка: інакше бібліотека робить текст на картках сірим
    surfaceVariant = Color(0xFF2B2B2D), onSurfaceVariant = GRAY, surfaceTint = BLUE, inverseSurface = WHITE, inverseOnSurface = Color.Black,
    error = RED, onError = WHITE, errorContainer = Color(0xFF3A1A1A), onErrorContainer = RED,
    outline = Color(0xFF636366), outlineVariant = Color(0xFF38383A), scrim = Color.Black,
    surfaceBright = CARD, surfaceDim = Color.Black, surfaceContainerLowest = Color.Black, surfaceContainerLow = Color(0xFF2C2C2E),
    surfaceContainer = Color.Black, surfaceContainerHigh = Color(0xFF2C2C2E), surfaceContainerHighest = Color(0xFF2C2C2E),
)

private val ColorScheme.black get() = primary == BLUE
/** «Гаразд», «Сумісний», галочка ключа: у чорній темі зелений, як в iOS */
internal val ColorScheme.ok get() = if (black) GREEN else primary
/** Назва розділу: у чорній темі сіра, як в iOS */
internal val ColorScheme.heading get() = if (black) GRAY else primary
/** Рамка капсули й кола застосунку */
internal val ColorScheme.rim get() = if (black) Color(0xFF4F4F52) else outlineVariant
/** Вибрана вкладка внизу: у чорній темі синій значок, решта білі, як в iOS */
internal val ColorScheme.tab get() = if (black) BLUE else null

/** Чорна тема на Android 13+: панелі вгорі й унизу прозорі на 50 %, вміст під ними розмитий. Старіші версії розмиття змінної сили не мають */
internal val ColorScheme.blurred get() = black && Build.VERSION.SDK_INT >= 33
/** Тло кружечків угорі й овалу вибраної вкладки */
internal val ColorScheme.barButton get() = if (blurred) Color(0xFF6E6E73).copy(alpha = 0.5f) else secondaryContainer
@Composable
internal fun barButtonColors() = MaterialTheme.colorScheme.let { IconButtonDefaults.filledTonalIconButtonColors(containerColor = it.barButton, contentColor = it.onSecondaryContainer) }

/** Розмиває вміст під панелями заввишки `top` і `bottom`; між ними він чіткий */
internal fun Modifier.blurUnderBars(top: Dp, bottom: Dp) = blur {
    val h = size.height
    blurRadiusSpec = BlurRadiusSpec.verticalGradient(listOf(
        BlurStop(0f, 12.dp), BlurStop((top - 12.dp) / h, 12.dp), BlurStop(top / h, 0.dp),
        BlurStop((h - bottom) / h, 0.dp), BlurStop((h - bottom + 12.dp) / h, 12.dp), BlurStop(1f, 12.dp),
    ))
}
