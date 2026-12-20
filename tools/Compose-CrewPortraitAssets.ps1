param(
    [string]$SourceRoot = "ArtSource/Portraits/Crew/OfficeV1Parts",
    [string]$OutputRoot = "Assets/MilestonePrototype/RemoteAssets/Portraits/Crew/OfficeV1",
    [string]$PreviewPath = "ArtSource/Portraits/Crew/office-v1-composite-preview.png",
    [string]$FatiguePreviewPath = "ArtSource/Portraits/Crew/office-v1-fatigue-alignment-preview.png"
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
if (-not ("CrewPortraitHash" -as [type])) {
    Add-Type -TypeDefinition @"
public static class CrewPortraitHash
{
    public static int Variant(int seed, int salt, int count)
    {
        unchecked
        {
            uint value = (uint)seed + (uint)salt * 0x9e3779b9u;
            value ^= value >> 16;
            value *= 0x7feb352du;
            value ^= value >> 15;
            value *= 0x846ca68bu;
            value ^= value >> 16;
            return (int)(value % (uint)count) + 1;
        }
    }
}
"@
}

$canvasSize = 512
$eyeScale = 1.16
$eyeDownPixels = 28
$mouthDownPixels = 7
$hairTints = @(
    [System.Drawing.Color]::FromArgb(255, 238, 112, 94),
    [System.Drawing.Color]::FromArgb(255, 103, 68, 66),
    [System.Drawing.Color]::FromArgb(255, 76, 124, 134),
    [System.Drawing.Color]::FromArgb(255, 222, 160, 68),
    [System.Drawing.Color]::FromArgb(255, 48, 52, 70),
    [System.Drawing.Color]::FromArgb(255, 166, 126, 168),
    [System.Drawing.Color]::FromArgb(255, 148, 55, 76),
    [System.Drawing.Color]::FromArgb(255, 82, 48, 62)
)

function New-TransparentBitmap {
    $bitmap = New-Object System.Drawing.Bitmap $canvasSize, $canvasSize,
        ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.Clear([System.Drawing.Color]::Transparent)
    $graphics.Dispose()
    return $bitmap
}

function Save-Bitmap([System.Drawing.Bitmap]$bitmap, [string]$path) {
    $directory = Split-Path -Parent $path
    [System.IO.Directory]::CreateDirectory($directory) | Out-Null
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
}

function Get-NormalizedBitmap([string]$sourcePath) {
    if (-not (Test-Path -LiteralPath $sourcePath)) {
        throw "Missing portrait source: $sourcePath"
    }

    $source = [System.Drawing.Image]::FromFile((Resolve-Path -LiteralPath $sourcePath))
    $bitmap = New-TransparentBitmap
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
    $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.DrawImage($source, 0, 0, $canvasSize, $canvasSize)
    $graphics.Dispose()
    $source.Dispose()
    return $bitmap
}

function Normalize-Source([string]$sourcePath, [string]$destinationPath) {
    $bitmap = Get-NormalizedBitmap $sourcePath
    Save-Bitmap $bitmap $destinationPath
    $bitmap.Dispose()
}

function Normalize-ShiftedSource([string]$sourcePath, [string]$destinationPath,
    [int]$offsetY) {
    $source = Get-NormalizedBitmap $sourcePath
    $bitmap = New-TransparentBitmap
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
    $graphics.DrawImageUnscaled($source, 0, $offsetY)
    $graphics.Dispose()
    $source.Dispose()
    Save-Bitmap $bitmap $destinationPath
    $bitmap.Dispose()
}

function Normalize-HairSource([string]$sourcePath, [string]$destinationPath) {
    $bitmap = Get-NormalizedBitmap $sourcePath
    for ($y = 0; $y -lt $canvasSize; $y++) {
        for ($x = 0; $x -lt $canvasSize; $x++) {
            $pixel = $bitmap.GetPixel($x, $y)
            if ($pixel.A -eq 0) { continue }
            $luma = 0.2126 * $pixel.R + 0.7152 * $pixel.G + 0.0722 * $pixel.B
            $isDarkOutline = $pixel.R -lt 90 -and $pixel.G -lt 45 -and $pixel.B -lt 45
            if (-not $isDarkOutline) {
                $gray = [math]::Max(215, [math]::Min(250, [int](215 + $luma * 0.137)))
                $bitmap.SetPixel($x, $y, [System.Drawing.Color]::FromArgb($pixel.A, $gray, $gray, $gray))
            }
        }
    }
    Save-Bitmap $bitmap $destinationPath
    $bitmap.Dispose()
}

function Get-NormalizedEyeBitmap([string]$sourcePath) {
    $source = Get-NormalizedBitmap $sourcePath
    $bitmap = New-TransparentBitmap
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
    $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $scaledSize = [int]($canvasSize * $eyeScale)
    $offsetX = [int](($canvasSize - $scaledSize) / 2)
    $offsetY = $offsetX + $eyeDownPixels
    $graphics.DrawImage($source, $offsetX, $offsetY, $scaledSize, $scaledSize)
    $graphics.Dispose()
    $source.Dispose()
    return $bitmap
}

function Split-Bitmap([System.Drawing.Bitmap]$source, [string]$leftPath, [string]$rightPath) {
    $left = New-TransparentBitmap
    $leftGraphics = [System.Drawing.Graphics]::FromImage($left)
    $leftGraphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
    $leftGraphics.SetClip([System.Drawing.Rectangle]::new(0, 0, $canvasSize / 2, $canvasSize))
    $leftGraphics.DrawImageUnscaled($source, 0, 0)
    $leftGraphics.Dispose()
    Save-Bitmap $left $leftPath
    $left.Dispose()

    $right = New-TransparentBitmap
    $rightGraphics = [System.Drawing.Graphics]::FromImage($right)
    $rightGraphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
    $rightGraphics.SetClip([System.Drawing.Rectangle]::new($canvasSize / 2, 0, $canvasSize / 2, $canvasSize))
    $rightGraphics.DrawImageUnscaled($source, 0, 0)
    $rightGraphics.Dispose()
    Save-Bitmap $right $rightPath
    $right.Dispose()
}

function Split-Source([string]$sourcePath, [string]$leftPath, [string]$rightPath) {
    $source = Get-NormalizedBitmap $sourcePath
    Split-Bitmap $source $leftPath $rightPath
    $source.Dispose()
}

function Split-EyeSource([string]$sourcePath, [string]$leftPath, [string]$rightPath) {
    $source = Get-NormalizedEyeBitmap $sourcePath
    Split-Bitmap $source $leftPath $rightPath
    $source.Dispose()
}

function Compose-SuitSource([string]$suitSourcePath, [string]$neckSourcePath,
    [string]$destinationPath) {
    $neck = Get-NormalizedBitmap $neckSourcePath
    $suit = Get-NormalizedBitmap $suitSourcePath
    $bitmap = New-TransparentBitmap
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceOver
    $graphics.DrawImageUnscaled($suit, 0, 0)
    $neckCrop = [System.Drawing.Rectangle]::new(0, 0, $canvasSize, 410)
    $graphics.DrawImage($neck, $neckCrop, 0, 0, $canvasSize, 410,
        [System.Drawing.GraphicsUnit]::Pixel)
    $graphics.Dispose()
    $neck.Dispose()
    $suit.Dispose()
    Save-Bitmap $bitmap $destinationPath
    $bitmap.Dispose()
}

function Draw-TintedImage($graphics, [System.Drawing.Image]$image,
    [System.Drawing.Color]$tint) {
    $matrix = New-Object System.Drawing.Imaging.ColorMatrix
    $matrix.Matrix00 = $tint.R / 255.0
    $matrix.Matrix11 = $tint.G / 255.0
    $matrix.Matrix22 = $tint.B / 255.0
    $matrix.Matrix33 = 1.0
    $attributes = New-Object System.Drawing.Imaging.ImageAttributes
    $attributes.SetColorMatrix($matrix)
    $destination = [System.Drawing.Rectangle]::new(0, 0, $canvasSize, $canvasSize)
    $graphics.DrawImage($image, $destination, 0, 0, $canvasSize, $canvasSize,
        [System.Drawing.GraphicsUnit]::Pixel, $attributes)
    $attributes.Dispose()
}

function Write-Blank([string]$destinationPath) {
    $bitmap = New-TransparentBitmap
    Save-Bitmap $bitmap $destinationPath
    $bitmap.Dispose()
}

function Get-Variant([int]$seed, [int]$salt, [int]$count) {
    return [CrewPortraitHash]::Variant($seed, $salt, $count)
}

function Get-PartPath([string]$group, [int]$variant) {
    return Join-Path $OutputRoot ("{0}-{1:00}.png" -f $group, $variant)
}

function Compose-Portrait([int]$seed, [string]$destinationPath) {
    $hair = Get-Variant $seed 17 8
    $suit = Get-Variant $seed 31 4
    $eyes = Get-Variant $seed 61 4
    $brows = Get-Variant $seed 79 4
    $mouth = Get-Variant $seed 97 4
    $accessory = Get-Variant $seed 113 4
    $hairColor = Get-Variant $seed 131 $hairTints.Count
    $layers = @(
        [pscustomobject]@{ Path=(Get-PartPath "hair-back" $hair); Hair=$true },
        [pscustomobject]@{ Path=(Get-PartPath "suit" $suit); Hair=$false },
        [pscustomobject]@{ Path=(Get-PartPath "face" 1); Hair=$false },
        [pscustomobject]@{ Path=(Get-PartPath "hair-front" $hair); Hair=$true },
        [pscustomobject]@{ Path=(Get-PartPath "eyes-left" $eyes); Hair=$false },
        [pscustomobject]@{ Path=(Get-PartPath "eyes-right" $eyes); Hair=$false },
        [pscustomobject]@{ Path=(Get-PartPath "brows-left" $brows); Hair=$false },
        [pscustomobject]@{ Path=(Get-PartPath "brows-right" $brows); Hair=$false },
        [pscustomobject]@{ Path=(Get-PartPath "mouth" $mouth); Hair=$false },
        [pscustomobject]@{ Path=(Get-PartPath "cheek-left" $accessory); Hair=$false },
        [pscustomobject]@{ Path=(Get-PartPath "cheek-right" $accessory); Hair=$false },
        [pscustomobject]@{ Path=(Get-PartPath "accessory" $accessory); Hair=$false },
        [pscustomobject]@{ Path=(Get-PartPath "status-left" 1); Hair=$false },
        [pscustomobject]@{ Path=(Get-PartPath "status-right" 1); Hair=$false },
        [pscustomobject]@{ Path=(Get-PartPath "hair-decoration" $hair); Hair=$false }
    )

    $bitmap = New-TransparentBitmap
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceOver
    foreach ($layerInfo in $layers) {
        $layer = [System.Drawing.Image]::FromFile((Resolve-Path -LiteralPath $layerInfo.Path))
        if ($layerInfo.Hair) {
            Draw-TintedImage $graphics $layer $hairTints[$hairColor - 1]
        } else {
            $graphics.DrawImageUnscaled($layer, 0, 0)
        }
        $layer.Dispose()
    }
    $graphics.Dispose()
    Save-Bitmap $bitmap $destinationPath
    $bitmap.Dispose()
}

[System.IO.Directory]::CreateDirectory($OutputRoot) | Out-Null

1..8 | ForEach-Object {
    $backSource = Join-Path $SourceRoot ("hair-back-{0:00}.png" -f $_)
    Normalize-HairSource $backSource (Get-PartPath "hair-back" $_)
    Normalize-HairSource (Join-Path $SourceRoot ("hair-{0:00}.png" -f $_)) (Get-PartPath "hair-front" $_)
    $decorationSource = Join-Path $SourceRoot ("hair-decoration-{0:00}.png" -f $_)
    if (Test-Path -LiteralPath $decorationSource) {
        Normalize-Source $decorationSource (Get-PartPath "hair-decoration" $_)
    } else {
        Write-Blank (Get-PartPath "hair-decoration" $_)
    }
}

Normalize-Source (Join-Path $SourceRoot "face-01.png") (Get-PartPath "face" 1)
1..4 | ForEach-Object {
    Compose-SuitSource (Join-Path $SourceRoot ("suit-{0:00}.png" -f $_)) `
        (Join-Path $SourceRoot "neck-01.png") (Get-PartPath "suit" $_)
    Split-EyeSource (Join-Path $SourceRoot ("eyes-{0:00}.png" -f $_)) `
        (Get-PartPath "eyes-left" $_) (Get-PartPath "eyes-right" $_)
    Split-Source (Join-Path $SourceRoot ("brows-{0:00}.png" -f $_)) `
        (Get-PartPath "brows-left" $_) (Get-PartPath "brows-right" $_)
    Normalize-ShiftedSource (Join-Path $SourceRoot ("mouth-{0:00}.png" -f $_)) `
        (Get-PartPath "mouth" $_) $mouthDownPixels
}

1..4 | ForEach-Object {
    Write-Blank (Get-PartPath "accessory" $_)
    Write-Blank (Get-PartPath "cheek-left" $_)
    Write-Blank (Get-PartPath "cheek-right" $_)
    Write-Blank (Get-PartPath "status-left" $_)
    Write-Blank (Get-PartPath "status-right" $_)
}
Normalize-Source (Join-Path $SourceRoot "accessory-02.png") (Get-PartPath "accessory" 2)
3..4 | ForEach-Object {
    Split-Source (Join-Path $SourceRoot ("accessory-{0:00}.png" -f $_)) `
        (Get-PartPath "cheek-left" $_) (Get-PartPath "cheek-right" $_)
}
2..4 | ForEach-Object {
    Split-Source (Join-Path $SourceRoot ("status-{0:00}.png" -f $_)) `
        (Get-PartPath "status-left" $_) (Get-PartPath "status-right" $_)
}

1..12 | ForEach-Object {
    Compose-Portrait (1000 + $_) (Join-Path $OutputRoot ("complete-{0:00}.png" -f $_))
}

$previewWidth = $canvasSize * 4
$previewHeight = $canvasSize * 3
$preview = New-Object System.Drawing.Bitmap $previewWidth, $previewHeight,
    ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$previewGraphics = [System.Drawing.Graphics]::FromImage($preview)
$previewGraphics.Clear([System.Drawing.Color]::FromArgb(255, 246, 240, 227))
1..12 | ForEach-Object {
    $portrait = [System.Drawing.Image]::FromFile((Resolve-Path -LiteralPath (Join-Path $OutputRoot ("complete-{0:00}.png" -f $_))))
    $index = $_ - 1
    $previewGraphics.DrawImageUnscaled($portrait, ($index % 4) * $canvasSize, [math]::Floor($index / 4) * $canvasSize)
    $portrait.Dispose()
}
$previewGraphics.Dispose()
Save-Bitmap $preview $PreviewPath
$preview.Dispose()

$fatiguePreview = New-Object System.Drawing.Bitmap ($canvasSize * 4), $canvasSize,
    ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$fatigueGraphics = [System.Drawing.Graphics]::FromImage($fatiguePreview)
$fatigueGraphics.Clear([System.Drawing.Color]::FromArgb(255, 246, 240, 227))
$fatigueLeft = [System.Drawing.Image]::FromFile((Resolve-Path -LiteralPath (Get-PartPath "status-left" 3)))
$fatigueRight = [System.Drawing.Image]::FromFile((Resolve-Path -LiteralPath (Get-PartPath "status-right" 3)))
1..4 | ForEach-Object {
    $portrait = [System.Drawing.Image]::FromFile((Resolve-Path -LiteralPath (Join-Path $OutputRoot ("complete-{0:00}.png" -f $_))))
    $x = ($_ - 1) * $canvasSize
    $fatigueGraphics.DrawImageUnscaled($portrait, $x, 0)
    $fatigueGraphics.DrawImageUnscaled($fatigueLeft, $x, 0)
    $fatigueGraphics.DrawImageUnscaled($fatigueRight, $x, 0)
    $portrait.Dispose()
}
$fatigueLeft.Dispose()
$fatigueRight.Dispose()
$fatigueGraphics.Dispose()
Save-Bitmap $fatiguePreview $FatiguePreviewPath
$fatiguePreview.Dispose()

Write-Host "Composed 81 production PNGs plus roster and fatigue-alignment previews."
