package ai.tolkien.client.ui

import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.graphics.vector.addPathNodes
import androidx.compose.ui.unit.dp

/**
 * The app's line icons, 24 x 24, drawn here as paths. No icon library and no downloaded assets:
 * the same hand-drawn shapes as the Windows app, so the two look like one product.
 */
object Ico {
    private fun line(d: String, width: Float = 1.8f): ImageVector =
        ImageVector.Builder(defaultWidth = 24.dp, defaultHeight = 24.dp, viewportWidth = 24f, viewportHeight = 24f)
            .addPath(pathData = addPathNodes(d), fill = null, stroke = SolidColor(Color.Black), strokeLineWidth = width,
                strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round)
            .build()

    val Menu = line("M4,7 H20 M4,12 H20 M4,17 H20")
    val Back = line("M15,5 L8,12 L15,19")
    val Search = line("M4,10.5 A6.5,6.5 0 1 1 17,10.5 A6.5,6.5 0 1 1 4,10.5 M15.2,15.2 L20,20")
    val Inbox = line("M3,13 L6,5 H18 L21,13 V19 H3 Z M3,13 H8.5 L10,16 H14 L15.5,13 H21")
    val Team = line("M6,8 A3,3 0 1 1 12,8 A3,3 0 1 1 6,8 M3,19 C3,15.5 6,14 9,14 C12,14 15,15.5 15,19 M15.5,5.2 A3,3 0 0 1 15.5,10.8 M17.5,14.2 C19.6,14.9 21,16.4 21,19")
    val History = line("M3,12 A9,9 0 1 1 21,12 A9,9 0 1 1 3,12 M12,7 V12 L15.5,14.2")
    val Status = line("M3,12 H7 L10,5 L14,19 L17,12 H21")
    val Attach = line("M19,11.5 L12.2,18.3 A4.4,4.4 0 0 1 6,12.1 L13,5.1 A2.9,2.9 0 0 1 17.1,9.2 L10.6,15.7 A1.45,1.45 0 0 1 8.5,13.6 L14.6,7.5")
    val Mic = line("M12,3 A3,3 0 0 1 15,6 V11 A3,3 0 0 1 9,11 V6 A3,3 0 0 1 12,3 M6,11 A6,6 0 0 0 18,11 M12,17 V21")
    val Send = line("M12,19 V5 M6,11 L12,5 L18,11", 2.2f)
    val Plus = line("M12,5 V19 M5,12 H19", 2.2f)
    val Close = line("M6,6 L18,18 M18,6 L6,18")
    val Panel = line("M3,5 H21 V19 H3 Z M15,5 V19")
    val ChevronDown = line("M6,9 L12,15 L18,9")
    val ChevronRight = line("M9,6 L15,12 L9,18")
    val Check = line("M5,12.5 L10,17.5 L19,7", 2.2f)
    val Shield = line("M12,3 L19,6 V11.5 C19,16 16,19.5 12,21 C8,19.5 5,16 5,11.5 V6 Z M9,12 L11.2,14.2 L15,10")
    val Task = line("M9,4 H15 V7 H9 Z M9,5.5 H6 V20 H18 V5.5 H15 M9,12 H15 M9,16 H13")
    val Bot = line("M6,9 H18 V19 H6 Z M12,9 V5 M12,5 H12.01 M9.5,13.5 H9.51 M14.5,13.5 H14.51 M3.5,13 V16 M20.5,13 V16", 1.9f)
    val Unlink = line("M9.5,14.5 L14.5,9.5 M7.5,11 L5.5,13 A3.9,3.9 0 0 0 11,18.5 L13,16.5 M11,7.5 L13,5.5 A3.9,3.9 0 0 1 18.5,11 L16.5,13 M4,4 L20,20")
    val ArrowDown = line("M12,4 V19 M6.5,13.5 L12,19 L17.5,13.5")
}
