param(
    [string]$OutputIco = (Join-Path $PSScriptRoot '..\src\CastDeck\Assets\CastDeck.ico'),
    [string]$PreviewPng = (Join-Path $PSScriptRoot '..\src\CastDeck\Assets\CastDeck-256.png')
)

Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'

function New-RoundedRectPath {
    param([float]$X, [float]$Y, [float]$W, [float]$H, [float]$R)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $R * 2
    $path.AddArc($X, $Y, $d, $d, 180, 90)
    $path.AddArc($X + $W - $d, $Y, $d, $d, 270, 90)
    $path.AddArc($X + $W - $d, $Y + $H - $d, $d, $d, 0, 90)
    $path.AddArc($X, $Y + $H - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-IconBitmap {
    param([int]$Size)

    $bmp = [System.Drawing.Bitmap]::new($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = [float]$Size / 256.0
    $g.ScaleTransform($s, $s)

    # Gradient tile
    $tile = New-RoundedRectPath 8 8 240 240 56
    $rect = [System.Drawing.RectangleF]::new(0, 0, 256, 256)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(255, 92, 225, 195), [System.Drawing.Color]::FromArgb(255, 88, 132, 250), 55.0)
    $g.FillPath($brush, $tile)

    # Soft highlight in the top-left corner
    $g.SetClip($tile)
    $glow = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(34, 255, 255, 255))
    $g.FillEllipse($glow, -70, -95, 250, 190)
    $g.ResetClip()

    # Inner border sheen
    $sheen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(55, 255, 255, 255), 3)
    $g.DrawPath($sheen, (New-RoundedRectPath 12 12 232 232 52))

    $screen = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 11, 20, 34))
    $accent = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 92, 225, 195))
    $blue = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 110, 174, 255))
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 244, 248, 255))

    # Upper-left TV
    $g.FillPath($screen, (New-RoundedRectPath 38 50 80 56 13))
    $g.FillPath($accent, (New-RoundedRectPath 51 63 26 8 4))
    $g.FillPath($accent, (New-RoundedRectPath 51 79 44 7 3.5))
    $g.FillPath($accent, (New-RoundedRectPath 51 92 32 7 3.5))

    # Upper-right TV
    $g.FillPath($screen, (New-RoundedRectPath 138 50 80 56 13))
    $g.FillPath($blue, (New-RoundedRectPath 151 63 26 8 4))
    $g.FillPath($blue, (New-RoundedRectPath 151 79 44 7 3.5))
    $g.FillPath($blue, (New-RoundedRectPath 151 92 30 7 3.5))

    # Main lower TV
    $g.FillPath($screen, (New-RoundedRectPath 60 122 136 86 18))
    # Small stand
    $g.FillPath($screen, (New-RoundedRectPath 108 202 40 10 5))

    # Play triangle
    $points = @(
        ([System.Drawing.PointF]::new(114, 146)),
        ([System.Drawing.PointF]::new(114, 184)),
        ([System.Drawing.PointF]::new(150, 165))
    )
    $g.FillPolygon($white, $points)

    # Connectivity dots on the right of the main TV
    $g.FillEllipse($accent, 166, 154, 13, 13)
    $g.FillEllipse($blue, 166, 173, 13, 13)

    $g.Dispose()
    return $bmp
}

function Get-PngBytes {
    param([System.Drawing.Bitmap]$Bitmap)
    $ms = New-Object System.IO.MemoryStream
    $Bitmap.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    return $ms.ToArray()
}

$sizes = @(256, 64, 48, 32, 16)
$frames = @()
foreach ($size in $sizes) {
    $bmp = New-IconBitmap -Size $size
    $bytes = Get-PngBytes -Bitmap $bmp
    $frames += ,@($size, $bytes)
    if ($size -eq 256) {
        $bmp.Save($PreviewPng, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    $bmp.Dispose()
}

# Write an ICO containing PNG-compressed frames.
$outDir = Split-Path -Parent $OutputIco
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Force -Path $outDir | Out-Null }
$fs = [System.IO.File]::Create($OutputIco)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0)                # reserved
$bw.Write([uint16]1)                # type: icon
$bw.Write([uint16]$frames.Count)

$offset = 6 + (16 * $frames.Count)
foreach ($frame in $frames) {
    $size = [int]$frame[0]
    $bytes = [byte[]]$frame[1]
    $bw.Write([byte]($(if ($size -eq 256) { 0 } else { $size })))
    $bw.Write([byte]($(if ($size -eq 256) { 0 } else { $size })))
    $bw.Write([byte]0)              # palette count
    $bw.Write([byte]0)              # reserved
    $bw.Write([uint16]1)            # planes
    $bw.Write([uint16]32)           # bit depth
    $bw.Write([uint32]$bytes.Length)
    $bw.Write([uint32]$offset)
    $offset += $bytes.Length
}
foreach ($frame in $frames) {
    $bw.Write([byte[]]$frame[1])
}
$bw.Close()
$fs.Dispose()

Write-Output "Wrote $OutputIco ($((Get-Item $OutputIco).Length) bytes)"
Write-Output "Wrote $PreviewPng"

