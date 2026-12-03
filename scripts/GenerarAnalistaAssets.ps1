# Genera los PNG placeholder del rol Analista (Town of plus+), color #089BDC.
# El usuario puede reemplazarlos por sus propios .png con los mismos nombres.
Add-Type -AssemblyName System.Drawing

$root    = Split-Path -Parent $PSScriptRoot
$color   = [System.Drawing.Color]::FromArgb(255, 8, 155, 220)
$oscuro  = [System.Drawing.Color]::FromArgb(255, 5, 95, 135)
$claro   = [System.Drawing.Color]::FromArgb(255, 244, 251, 255)
$blanco  = [System.Drawing.Color]::White
$icons   = Join-Path $root "Resources\Icons"
$buttons = Join-Path $root "Resources\Buttons"
$banners = Join-Path $root "Resources\Banner"
New-Item -ItemType Directory -Force -Path $icons, $buttons, $banners | Out-Null

function New-Png($path, $w, $h, $draw) {
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    & $draw $g $w $h
    $g.Dispose()
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Host "OK: $path"
}

function Dibuja-Lupa($g, $cx, $cy, $radio, $grosor, $color) {
    $pen = New-Object System.Drawing.Pen($color, $grosor)
    $g.DrawEllipse($pen, $cx - $radio, $cy - $radio, $radio * 2, $radio * 2)
    $pen.Dispose()
}

# ── Icono del rol: lupa con líneas de código dentro ─────────────────────────
New-Png (Join-Path $icons "Analista.png") 288 288 {
    param($g, $w, $h)
    $g.Clear([System.Drawing.Color]::Transparent)

    # Círculo del rol.
    $pen = New-Object System.Drawing.Pen($color, 10)
    $g.DrawEllipse($pen, 26, 26, 236, 236)
    $pen.Dispose()

    # Lente.
    Dibuja-Lupa $g 120 112 48 13 $color

    # Mango.
    $pen = New-Object System.Drawing.Pen($color, 19)
    $pen.StartCap = 'Round'
    $pen.EndCap = 'Round'
    $g.DrawLine($pen, 156, 148, 216, 208)
    $pen.Dispose()

    # Código dentro de la lente.
    $pen = New-Object System.Drawing.Pen($blanco, 5)
    $g.DrawLine($pen, 96, 98, 144, 98)
    $g.DrawLine($pen, 96, 112, 136, 112)
    $g.DrawLine($pen, 96, 126, 128, 126)
    $pen.Dispose()
}

# ── Botón Indagar ───────────────────────────────────────────────────────────
New-Png (Join-Path $buttons "Indagar.png") 110 110 {
    param($g, $w, $h)
    $g.Clear([System.Drawing.Color]::Transparent)

    Dibuja-Lupa $g 45 66 27 8 $color

    $pen = New-Object System.Drawing.Pen($color, 12)
    $pen.StartCap = 'Round'
    $pen.EndCap = 'Round'
    $g.DrawLine($pen, 65, 46, 94, 17)
    $pen.Dispose()

    $pen = New-Object System.Drawing.Pen($blanco, 3)
    $g.DrawLine($pen, 31, 59, 59, 59)
    $g.DrawLine($pen, 31, 67, 55, 67)
    $g.DrawLine($pen, 31, 75, 51, 75)
    $pen.Dispose()
}

# ── Banner placeholder (mismo formato que los demás: Resources/Banner/) ─────
New-Png (Join-Path $banners "analista.png") 372 232 {
    param($g, $w, $h)
    $g.Clear($color)

    $brush = New-Object System.Drawing.SolidBrush($oscuro)
    $g.FillRectangle($brush, 0, 0, 372, 34)
    $brush.Dispose()

    $brush = New-Object System.Drawing.SolidBrush($blanco)
    $font = New-Object System.Drawing.Font('Arial', 20, [System.Drawing.FontStyle]::Bold)
    $g.DrawString("ANALISTA", $font, $brush, 14, 2)
    $font.Dispose()

    $font2 = New-Object System.Drawing.Font('Arial', 11)
    $g.DrawString("Crewmate Investigative", $font2, $brush, 14, 96)
    $font2.Dispose()
    $brush.Dispose()

    # Lupa grande decorativa a la derecha.
    $pen = New-Object System.Drawing.Pen($blanco, 9)
    $g.DrawEllipse($pen, 262, 86, 76, 76)
    $pen.Dispose()
    $pen = New-Object System.Drawing.Pen($blanco, 14)
    $pen.StartCap = 'Round'
    $pen.EndCap = 'Round'
    $g.DrawLine($pen, 324, 148, 356, 184)
    $pen.Dispose()
}

# ── PNG que cubre SOLO el nombre del jugador indagado ───────────────────────
New-Png (Join-Path $root "Resources\code_overlay.png") 512 128 {
    param($g, $w, $h)
    $g.Clear([System.Drawing.Color]::Transparent)

    $brush = New-Object System.Drawing.SolidBrush($claro)
    $g.FillRectangle($brush, 8, 8, 496, 112)
    $brush.Dispose()

    $pen = New-Object System.Drawing.Pen($color, 6)
    $g.DrawRectangle($pen, 8, 8, 496, 112)
    $pen.Dispose()
}

Write-Host "Assets del Analista generados."
