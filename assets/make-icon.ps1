# Generates the KeyFix application icon and logo without external tools.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$outIcon = Join-Path $root 'src\KeyFix.App\Assets\app.ico'
$outLogo = Join-Path $root 'assets\logo-512.png'
$outLogoSmall = Join-Path $root 'assets\logo-128.png'
New-Item -ItemType Directory -Force (Split-Path $outIcon) | Out-Null

function New-KeyFixBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [Math]::Max(1.0, $size * 0.035)
    $rect = New-Object System.Drawing.RectangleF($pad, $pad, ($size - 2 * $pad), ($size - 2 * $pad))
    $radius = [Math]::Max(3.0, $size * 0.24)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $radius * 2
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc(($rect.Right - $d), $rect.Y, $d, $d, 270, 90)
    $path.AddArc(($rect.Right - $d), ($rect.Bottom - $d), $d, $d, 0, 90)
    $path.AddArc($rect.X, ($rect.Bottom - $d), $d, $d, 90, 90)
    $path.CloseFigure()

    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF(0, 0)),
        (New-Object System.Drawing.PointF($size, $size)),
        [System.Drawing.Color]::FromArgb(255, 9, 92, 76),
        [System.Drawing.Color]::FromArgb(255, 22, 163, 127))
    $g.FillPath($brush, $path)

    # A subtle inner highlight along the top edge.
    $highlight = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(55, 255, 255, 255), [Math]::Max(1.0, $size * 0.012))
    $g.DrawArc($highlight, $rect.X + $size * 0.06, $rect.Y + $size * 0.055, $size * 0.88, $size * 0.88, 190, 110)

    # White K, optically centered.
    $fontSize = $size * 0.58
    $font = New-Object System.Drawing.Font('Segoe UI', $fontSize, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $fmt = New-Object System.Drawing.StringFormat
    $fmt.Alignment = [System.Drawing.StringAlignment]::Center
    $fmt.LineAlignment = [System.Drawing.StringAlignment]::Center
    $textRect = New-Object System.Drawing.RectangleF(0, ($size * 0.02), $size, $size)
    $g.DrawString('K', $font, [System.Drawing.Brushes]::White, $textRect, $fmt)

    # Small accent bar suggesting a caret/fix.
    $barW = $size * 0.075
    $barH = $size * 0.24
    $barX = $size * 0.735
    $barY = $size * 0.62
    $barBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 251, 191, 36))
    $barPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $r = $barW * 0.45
    $barRect = New-Object System.Drawing.RectangleF($barX, $barY, $barW, $barH)
    $barPath.AddArc($barRect.X, $barRect.Y, $barW, $barW, 180, 90)
    $barPath.AddArc(($barRect.Right - $barW), $barRect.Y, $barW, $barW, 270, 90)
    $barPath.AddArc(($barRect.Right - $barW), ($barRect.Bottom - $barW), $barW, $barW, 0, 90)
    $barPath.AddArc($barRect.X, ($barRect.Bottom - $barW), $barW, $barW, 90, 90)
    $barPath.CloseFigure()
    $g.FillPath($barBrush, $barPath)

    $font.Dispose(); $fmt.Dispose(); $brush.Dispose(); $highlight.Dispose(); $barBrush.Dispose(); $path.Dispose(); $barPath.Dispose(); $g.Dispose()
    return $bmp
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$pngs = @()
foreach ($s in $sizes) {
    $bmp = New-KeyFixBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += ,@($s, $ms.ToArray())
    if ($s -eq 512 -or $s -eq 256) { }
    $bmp.Dispose(); $ms.Dispose()
}

# ICO container with PNG-compressed frames (supported on Windows Vista and later).
$fs = [System.IO.File]::Create($outIcon)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$pngs.Count)
$offset = 6 + 16 * $pngs.Count
foreach ($entry in $pngs) {
    $s = [int]$entry[0]; $data = [byte[]]$entry[1]
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length); $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($entry in $pngs) { $bw.Write([byte[]]$entry[1]) }
$bw.Flush(); $bw.Dispose(); $fs.Dispose()

foreach ($pair in @(@(512, $outLogo), @(128, $outLogoSmall))) {
    $bmp = New-KeyFixBitmap ([int]$pair[0])
    $bmp.Save($pair[1], [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}
Write-Output "Created $outIcon and logo PNGs"
