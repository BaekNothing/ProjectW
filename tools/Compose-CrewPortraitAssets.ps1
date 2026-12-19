param(
    [string]$SourceRoot = "ArtSource/Portraits/Crew/OfficeV1Parts",
    [string]$OutputRoot = "Assets/MilestonePrototype/RemoteAssets/Portraits/Crew/OfficeV1",
    [string]$PreviewPath = "ArtSource/Portraits/Crew/office-v1-composite-preview.png"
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

function Normalize-Source([string]$sourcePath, [string]$destinationPath) {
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
    Save-Bitmap $bitmap $destinationPath
    $bitmap.Dispose()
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
    $face = Get-Variant $seed 47 4
    $eyes = Get-Variant $seed 61 4
    $brows = Get-Variant $seed 79 4
    $mouth = Get-Variant $seed 97 4
    $accessory = Get-Variant $seed 113 4
    $layers = @(
        (Get-PartPath "hair-back" $hair),
        (Get-PartPath "suit" $suit),
        (Get-PartPath "face" $face),
        (Get-PartPath "hair-front" $hair),
        (Get-PartPath "eyes" $eyes),
        (Get-PartPath "brows" $brows),
        (Get-PartPath "mouth" $mouth),
        (Get-PartPath "accessory" $accessory),
        (Get-PartPath "status" 1)
    )

    $bitmap = New-TransparentBitmap
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceOver
    foreach ($layerPath in $layers) {
        $layer = [System.Drawing.Image]::FromFile((Resolve-Path -LiteralPath $layerPath))
        $graphics.DrawImageUnscaled($layer, 0, 0)
        $layer.Dispose()
    }
    $graphics.Dispose()
    Save-Bitmap $bitmap $destinationPath
    $bitmap.Dispose()
}

[System.IO.Directory]::CreateDirectory($OutputRoot) | Out-Null

1..8 | ForEach-Object {
    Write-Blank (Get-PartPath "hair-back" $_)
    Normalize-Source (Join-Path $SourceRoot ("hair-{0:00}.png" -f $_)) (Get-PartPath "hair-front" $_)
}

1..4 | ForEach-Object {
    Normalize-Source (Join-Path $SourceRoot ("suit-{0:00}.png" -f $_)) (Get-PartPath "suit" $_)
    Normalize-Source (Join-Path $SourceRoot "face-01.png") (Get-PartPath "face" $_)
    Normalize-Source (Join-Path $SourceRoot ("eyes-{0:00}.png" -f $_)) (Get-PartPath "eyes" $_)
    Normalize-Source (Join-Path $SourceRoot ("brows-{0:00}.png" -f $_)) (Get-PartPath "brows" $_)
    Normalize-Source (Join-Path $SourceRoot ("mouth-{0:00}.png" -f $_)) (Get-PartPath "mouth" $_)
}

Write-Blank (Get-PartPath "accessory" 1)
Write-Blank (Get-PartPath "status" 1)
2..4 | ForEach-Object {
    Normalize-Source (Join-Path $SourceRoot ("accessory-{0:00}.png" -f $_)) (Get-PartPath "accessory" $_)
    Normalize-Source (Join-Path $SourceRoot ("status-{0:00}.png" -f $_)) (Get-PartPath "status" $_)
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

Write-Host "Composed 56 production PNGs and preview from image-generated source parts."
