# Draws the TolkienAI app icon (the ring-and-T mark on the app's dark background) and writes
# TolkienAI.Windows\Assets\tolkienai.ico. Original artwork, drawn here; no downloaded assets.
# Run with Windows PowerShell:  powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot '..\TolkienAI.Windows\Assets\tolkienai.ico'
New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null

function Draw([int]$n) {
    $bmp = New-Object System.Drawing.Bitmap($n, $n, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $n / 24.0   # same 24-unit grid as the BrandMark drawing in App.xaml
    # rounded dark tile
    $r = 5.2 * $s; $d = 2 * $r; $w = $n - 0.01
    $tile = New-Object System.Drawing.Drawing2D.GraphicsPath
    $tile.AddArc(0, 0, $d, $d, 180, 90); $tile.AddArc($w - $d, 0, $d, $d, 270, 90)
    $tile.AddArc($w - $d, $w - $d, $d, $d, 0, 90); $tile.AddArc(0, $w - $d, $d, $d, 90, 90); $tile.CloseFigure()
    $bg = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(0x15, 0x17, 0x1a))
    $g.FillPath($bg, $tile)
    # sage ring
    $ring = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(0x6f, 0xb3, 0x9f), [float](2.1 * $s))
    $g.DrawEllipse($ring, [float](4.2 * $s), [float](4.2 * $s), [float](15.6 * $s), [float](15.6 * $s))
    # the T
    $t = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(0xe8, 0xeb, 0xe9), [float](2.3 * $s))
    $t.StartCap = 'Round'; $t.EndCap = 'Round'
    $g.DrawLine($t, [float](8.6 * $s), [float](9.0 * $s), [float](15.4 * $s), [float](9.0 * $s))
    $g.DrawLine($t, [float](12 * $s), [float](9.0 * $s), [float](12 * $s), [float](16.2 * $s))
    $g.Dispose()
    $bmp
}

$sizes = 16, 24, 32, 48, 64, 256
$images = foreach ($n in $sizes) {
    $bmp = Draw $n
    $ms = New-Object System.IO.MemoryStream
    if ($n -eq 256) {
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    } else {
        # classic 32-bit DIB entry: header, bottom-up BGRA rows, then an all-zero AND mask
        $bw = New-Object System.IO.BinaryWriter($ms)
        $bw.Write([int]40); $bw.Write([int]$n); $bw.Write([int]($n * 2)); $bw.Write([int16]1); $bw.Write([int16]32)
        $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0)
        for ($y = $n - 1; $y -ge 0; $y--) { for ($x = 0; $x -lt $n; $x++) { $bw.Write([int]$bmp.GetPixel($x, $y).ToArgb()) } }
        $maskRow = [int]([math]::Ceiling($n / 32.0) * 4)
        $bw.Write((New-Object byte[] ($maskRow * $n)))
        $bw.Flush()
    }
    $bmp.Dispose()
    , $ms.ToArray()
}

$fs = [System.IO.File]::Create($out)
$w = New-Object System.IO.BinaryWriter($fs)
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $n = $sizes[$i]; $len = $images[$i].Length
    $w.Write([byte]($n % 256)); $w.Write([byte]($n % 256)); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$len); $w.Write([int]$offset)
    $offset += $len
}
foreach ($img in $images) { $w.Write($img) }
$w.Close()
"wrote $((Resolve-Path $out).Path) ($((Get-Item $out).Length) bytes)"
