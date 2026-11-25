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
    // bot settings sections
    val Person = line("M8,8 A4,4 0 1 1 16,8 A4,4 0 1 1 8,8 M4,20 C4,16 7.5,14 12,14 C16.5,14 20,16 20,20")
    val Spark = line("M12,3 C12.8,8.5 15.5,11.2 21,12 C15.5,12.8 12.8,15.5 12,21 C11.2,15.5 8.5,12.8 3,12 C8.5,11.2 11.2,8.5 12,3 Z M19,3.5 V6.5 M17.5,5 H20.5")
    val Book = line("M4,5 C6.5,4 9.5,4 12,6 C14.5,4 17.5,4 20,5 V19 C17.5,18 14.5,18 12,20 C9.5,18 6.5,18 4,19 Z M12,6 V20")
    val Memory = line("M12,4 C8,4 5,6.5 5,10 C5,12 6,13.5 7.5,14.5 V19 H16.5 V14.5 C18,13.5 19,12 19,10 C19,6.5 16,4 12,4 Z M9.5,19 V21 M14.5,19 V21 M12,8 V12 M10,10 H14")
    val Shelf = line("M4,4 V20 M8,4 V20 M12,5 L16,19 M17,4 H20 V20 H17 Z M3,20 H21")
    val Clock = line("M4,6 H20 V20 H4 Z M4,10 H20 M8,3 V7 M16,3 V7 M12,13 V15.5 L14,16.5")
    val Doors = line("M5,21 V4 H14 V21 M14,6 H19 V21 M3,21 H21 M11,12.5 H11.01")
    val Chip = line("M7,7 H17 V17 H7 Z M10,10 H14 V14 H10 Z M9.5,7 V4 M14.5,7 V4 M9.5,17 V20 M14.5,17 V20 M7,9.5 H4 M7,14.5 H4 M17,9.5 H20 M17,14.5 H20")
    val Bars = line("M4,20 H20 M6.5,20 V13 M11,20 V7 M15.5,20 V10 M20,20 V4")
    val Slash = line("M4,4 H20 V20 H4 Z M14.5,7.5 L9.5,16.5")
    val Gear = line("M12,9 A3,3 0 1 1 12,15 A3,3 0 1 1 12,9 M12,2.5 V5 M12,19 V21.5 M2.5,12 H5 M19,12 H21.5 M5.3,5.3 L7.1,7.1 M16.9,16.9 L18.7,18.7 M5.3,18.7 L7.1,16.9 M16.9,7.1 L18.7,5.3")
    val Trash = line("M4,7 H20 M9,7 V4.5 H15 V7 M6.5,7 L7.5,20 H16.5 L17.5,7 M10,11 V16 M14,11 V16")
    val Doc = line("M6,3 H14 L19,8 V21 H6 Z M14,3 V8 H19 M9,13 H16 M9,17 H14")
    val Undo = line("M9,6 L4,11 L9,16 M4,11 H14 A5,5 0 0 1 14,21 H11")
    val Upload = line("M12,16 V4 M7,9 L12,4 L17,9 M4,15 V20 H20 V15")
    val Lock = line("M6,11 H18 V21 H6 Z M8.5,11 V7.5 A3.5,3.5 0 0 1 15.5,7.5 V11")
    val Bell = line("M6,17 V11 A6,6 0 0 1 18,11 V17 L19.5,19 H4.5 Z M10,21.5 H14")
    val Chat = line("M4,5 H20 V16 H11 L6.5,20 V16 H4 Z")
    val Folder = line("M3,6 H10 L12,8 H21 V19 H3 Z")
    val Plug = line("M9,3 V8 M15,3 V8 M6,8 H18 V12 A6,6 0 0 1 6,12 Z M12,18 V21")
    val GitHub = line("M9,19 C4.5,20.5 4.5,16.5 3,16 M15,22 V18.5 C15,17.5 15.1,17 14.5,16.4 C17.3,16.1 20,15 20,10.4 C20,9.2 19.6,8.1 18.8,7.2 C19.2,6 19.1,4.8 18.7,4 C18.7,4 17.6,3.7 15,5.4 C13,4.9 11,4.9 9,5.4 C6.4,3.7 5.3,4 5.3,4 C4.9,4.8 4.8,6 5.2,7.2 C4.4,8.1 4,9.2 4,10.4 C4,15 6.7,16.1 9.5,16.4 C8.9,17 8.9,17.6 9,18.5 V22")
    val Globe = line("M12,3 A9,9 0 1 1 12,21 A9,9 0 1 1 12,3 M3,12 H21 M12,3 C15,6 15,18 12,21 M12,3 C9,6 9,18 12,21")
    val Waveform = line("M4,12 H4.01 M8,8 V16 M12,5 V19 M16,8 V16 M20,12 H20.01")
    val Play = line("M7,5 L19,12 L7,19 Z", 2f)
    val Pause = line("M8,5 V19 M16,5 V19", 2.4f)
    val Speaker = line("M11,5 L6,9 H2 V15 H6 L11,19 V5 Z M15.5,8.5 A4.5,4.5 0 0 1 15.5,15.5 M19,5 A9,9 0 0 1 19,19")
    val Stop = line("M6,6 H18 V18 H6 Z", 2.2f)
}
