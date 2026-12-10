# Generates ultra-minimal monochrome satin-white & matte-graphite Taktos ICO and Microsoft Store PNG assets
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$repoRoot  = Split-Path -Parent $PSScriptRoot
$assetsDir = Join-Path $repoRoot "app\Assets"
$storeDir  = Join-Path $assetsDir "Store"
New-Item -ItemType Directory -Force -Path $storeDir | Out-Null

function Draw-TaktosIcon {
    param(
        [System.Drawing.Graphics]$g,
        [float]$cx,
        [float]$cy,
        [float]$size
    )

    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality

    $s = $size / 512.0

    # 1. Pure satin-white -> soft titanium outer ring (r = 230, refined 26px rim)
    $outerR = 230.0 * $s
    $outerRect = New-Object System.Drawing.RectangleF ($cx - $outerR), ($cy - $outerR), ($outerR * 2.0), ($outerR * 2.0)
    $ringBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF ($cx - $outerR * 1.2), ($cy - $outerR * 1.2)),
        (New-Object System.Drawing.PointF ($cx + $outerR * 1.2), ($cy + $outerR * 1.2)),
        [System.Drawing.Color]::FromArgb(255, 255, 255, 255),
        [System.Drawing.Color]::FromArgb(255, 210, 214, 220)
    )
    $ringBrush.WrapMode = [System.Drawing.Drawing2D.WrapMode]::TileFlipXY
    $ringBlend = New-Object System.Drawing.Drawing2D.ColorBlend 3
    $ringBlend.Colors = @(
        [System.Drawing.Color]::FromArgb(255, 255, 255, 255),
        [System.Drawing.Color]::FromArgb(255, 236, 238, 241),
        [System.Drawing.Color]::FromArgb(255, 210, 214, 220)
    )
    $ringBlend.Positions = @(0.0, 0.55, 1.0)
    $ringBrush.InterpolationColors = $ringBlend
    $g.FillEllipse($ringBrush, $outerRect)
    $ringBrush.Dispose()

    # 2. Deep matte graphite dial (r = 204)
    $innerR = 204.0 * $s
    $innerRect = New-Object System.Drawing.RectangleF ($cx - $innerR), ($cy - $innerR), ($innerR * 2.0), ($innerR * 2.0)
    $discBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF ($cx - $innerR * 1.2), ($cy - $innerR * 1.2)),
        (New-Object System.Drawing.PointF ($cx + $innerR * 1.2), ($cy + $innerR * 1.2)),
        [System.Drawing.Color]::FromArgb(255, 52, 53, 58),
        [System.Drawing.Color]::FromArgb(255, 19, 20, 24)
    )
    $discBrush.WrapMode = [System.Drawing.Drawing2D.WrapMode]::TileFlipXY
    $discBlend = New-Object System.Drawing.Drawing2D.ColorBlend 3
    $discBlend.Colors = @(
        [System.Drawing.Color]::FromArgb(255, 52, 53, 58),
        [System.Drawing.Color]::FromArgb(255, 32, 33, 38),
        [System.Drawing.Color]::FromArgb(255, 19, 20, 24)
    )
    $discBlend.Positions = @(0.0, 0.52, 1.0)
    $discBrush.InterpolationColors = $discBlend
    $g.FillEllipse($discBrush, $innerRect)
    $discBrush.Dispose()

    # 3. Four subtle cardinal ticks (12, 3, 6, 9) — omitted at tiny 16px so hands stay razor sharp
    if ($size -ge 28) {
        $tickPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 96, 99, 109), [Math]::Max(1.3, 14.0 * $s))
        $tickPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $tickPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $rOut = 164.0 * $s
        $rIn  = 144.0 * $s
        $g.DrawLine($tickPen, $cx, $cy - $rOut, $cx, $cy - $rIn)
        $g.DrawLine($tickPen, $cx + $rOut, $cy, $cx + $rIn, $cy)
        $g.DrawLine($tickPen, $cx, $cy + $rOut, $cx, $cy + $rIn)
        $g.DrawLine($tickPen, $cx - $rOut, $cy, $cx - $rIn, $cy)
        $tickPen.Dispose()
    }

    # 4. Balanced classic 10:10 minimalist white hands
    $pCenter = New-Object System.Drawing.PointF $cx, $cy
    $pHour   = New-Object System.Drawing.PointF ($cx - 68.0 * $s), ($cy - 50.0 * $s)
    $pMin    = New-Object System.Drawing.PointF ($cx + 84.0 * $s), ($cy - 84.0 * $s)

    $wHour = [Math]::Max(2.0, 26.0 * $s)
    $wMin  = [Math]::Max(1.8, 22.0 * $s)

    if ($size -ge 32) {
        $shadowLayers = @(
            @{ dy = 8.0 * $s; scale = 1.32; a = 20 },
            @{ dy = 6.0 * $s; scale = 1.16; a = 30 },
            @{ dy = 4.0 * $s; scale = 1.04; a = 36 }
        )
        foreach ($layer in $shadowLayers) {
            $dy = [float]$layer.dy
            $sc = [float]$layer.scale
            $shColor = [System.Drawing.Color]::FromArgb([int]$layer.a, 0, 0, 0)
            $shHour = New-Object System.Drawing.Pen($shColor, $wHour * $sc)
            $shHour.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
            $shHour.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
            $shMin = New-Object System.Drawing.Pen($shColor, $wMin * $sc)
            $shMin.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
            $shMin.EndCap = [System.Drawing.Drawing2D.LineCap]::Round

            $g.DrawLine($shHour, $pCenter.X, $pCenter.Y + $dy, $pHour.X, $pHour.Y + $dy)
            $g.DrawLine($shMin, $pCenter.X, $pCenter.Y + $dy, $pMin.X, $pMin.Y + $dy)
            $shHour.Dispose()
            $shMin.Dispose()
        }
    }

    $penHour = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $wHour)
    $penHour.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $penHour.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $penMin = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $wMin)
    $penMin.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $penMin.EndCap = [System.Drawing.Drawing2D.LineCap]::Round

    $g.DrawLine($penHour, $pCenter, $pHour)
    $g.DrawLine($penMin, $pCenter, $pMin)
    $penHour.Dispose()
    $penMin.Dispose()

    # 5. Precision center pivot
    $pivR = [Math]::Max(1.6, 20.0 * $s)
    $whiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $g.FillEllipse($whiteBrush, $cx - $pivR, $cy - $pivR, $pivR * 2.0, $pivR * 2.0)
    $whiteBrush.Dispose()

    if ($size -ge 36) {
        $dotR = 7.0 * $s
        $coreBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 30, 31, 36))
        $g.FillEllipse($coreBrush, $cx - $dotR, $cy - $dotR, $dotR * 2.0, $dotR * 2.0)
        $coreBrush.Dispose()
    }
}

function Save-Png {
    param([string]$path, [int]$width, [int]$height, [float]$scale = 0.96)
    $bmp = New-Object System.Drawing.Bitmap($width, $height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::Transparent)
    $iconSize = [Math]::Min($width, $height) * $scale
    Draw-TaktosIcon -g $g -cx ($width / 2.0) -cy ($height / 2.0) -size $iconSize
    $g.Dispose()
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

Save-Png (Join-Path $storeDir "StoreListingIcon300x300.png") 300 300 0.96
Save-Png (Join-Path $storeDir "StoreLogo.png") 50 50 0.96
Save-Png (Join-Path $storeDir "StoreLogo.scale-200.png") 100 100 0.96
Save-Png (Join-Path $storeDir "Square44x44Logo.png") 44 44 0.96
Save-Png (Join-Path $storeDir "Square44x44Logo.scale-200.png") 88 88 0.96
Save-Png (Join-Path $storeDir "Square44x44Logo.targetsize-48_altform-unplated.png") 48 48 0.96
Save-Png (Join-Path $storeDir "Square44x44Logo.targetsize-256_altform-unplated.png") 256 256 0.96
Save-Png (Join-Path $storeDir "Square150x150Logo.png") 150 150 0.72
Save-Png (Join-Path $storeDir "Square150x150Logo.scale-200.png") 300 300 0.72
Save-Png (Join-Path $storeDir "Wide310x150Logo.png") 310 150 0.68
Save-Png (Join-Path $storeDir "Wide310x150Logo.scale-200.png") 620 300 0.68
Save-Png (Join-Path $storeDir "SplashScreen.png") 620 300 0.60
Save-Png (Join-Path $storeDir "SplashScreen.scale-200.png") 1240 600 0.60

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$pngBlobs = @()
foreach ($sz in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap($sz, $sz, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::Transparent)
    Draw-TaktosIcon -g $g -cx ($sz / 2.0) -cy ($sz / 2.0) -size ($sz * 0.98)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $pngBlobs += ,$ms.ToArray()
    $ms.Dispose()
}

$icoPath = Join-Path $assetsDir "Taktos.ico"
$fs = [System.IO.File]::Open($icoPath, [System.IO.FileMode]::Create)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$sizes.Count)

$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $blob = $pngBlobs[$i]
    $dim = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
    $bw.Write($dim)
    $bw.Write($dim)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$blob.Length)
    $bw.Write([UInt32]$offset)
    $offset += $blob.Length
}
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $bw.Write($pngBlobs[$i])
}
$bw.Dispose()
$fs.Dispose()

Write-Host "TAKTOS_MONOCHROME_ICON_OK -> $icoPath"
