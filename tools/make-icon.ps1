# Genera assets\MonkiClock.ico a partir de assets\monkey-128.png (o -Source).
# El icono del .exe, del instalador y de los accesos directos sale de aqui.
#
#   powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
param(
    [string]$Source = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$assets = Join-Path $root 'assets'
if (-not $Source) {
    $big = Join-Path $assets 'monkey-512.png'
    if (Test-Path $big) { $Source = $big } else { $Source = Join-Path $assets 'monkey-128.png' }
}
if (-not (Test-Path $Source)) { throw "No encuentro la imagen de origen: $Source" }

Add-Type -AssemblyName System.Drawing

$src = [System.Drawing.Bitmap]::FromFile($Source)
try {
    # Tamaños que Windows usa realmente: escritorio, tareas, menú Inicio, explorador.
    $sizes = 16, 24, 32, 48, 64, 128
    $blobs = New-Object System.Collections.Generic.List[byte[]]

    foreach ($s in $sizes) {
        $bmp = [System.Drawing.Bitmap]::new($s, $s)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)
        $g.DrawImage($src, 0, 0, $s, $s)
        $g.Dispose()

        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        $blobs.Add($ms.ToArray())
        $ms.Dispose()
    }

    # ICONDIR + N entradas (cada imagen va como PNG, que Windows acepta desde Vista).
    $out = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($out)
    $bw.Write([uint16]0)              # reserved
    $bw.Write([uint16]1)              # type: icon
    $bw.Write([uint16]$blobs.Count)
    $offset = 6 + (16 * $blobs.Count)
    for ($i = 0; $i -lt $blobs.Count; $i++) {
        $size = $blobs[$i].Length
        $dim = if ($sizes[$i] -ge 256) { 0 } else { [byte]$sizes[$i] }
        $bw.Write([byte]$dim)         # width
        $bw.Write([byte]$dim)         # height
        $bw.Write([byte]0)            # colors in palette
        $bw.Write([byte]0)            # reserved
        $bw.Write([uint16]1)          # color planes
        $bw.Write([uint16]32)         # bits per pixel
        $bw.Write([uint32]$size)
        $bw.Write([uint32]$offset)
        $offset += $size
    }
    foreach ($b in $blobs) { $bw.Write($b) }
    $bw.Flush()

    $ico = Join-Path $assets 'MonkiClock.ico'
    [System.IO.File]::WriteAllBytes($ico, $out.ToArray())
    $bw.Dispose(); $out.Dispose()
    "icono: $ico ($([math]::Round((Get-Item $ico).Length / 1KB, 1)) KB, $($sizes -join ', ') px)"
}
finally {
    $src.Dispose()
}
