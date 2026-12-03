# Genera los PNG placeholder del rol Benefactor (Town of plus+), color #FFD166.
# El usuario puede reemplazarlos por sus propios .png con los mismos nombres.
Add-Type -AssemblyName System.Drawing

$root    = Split-Path -Parent $PSScriptRoot
$color   = [System.Drawing.Color]::FromArgb(255, 255, 209, 102)
$oscuro  = [System.Drawing.Color]::FromArgb(255, 204, 160, 61)
$claro   = [System.Drawing.Color]::FromArgb(255, 255, 236, 191)
$blanco  = [System.Drawing.Color]::White
$icons   = Join-Path $root "Resources\Icons"
$banners = Join-Path $root "Resources\Banner"
New-Item -ItemType Directory -Force -Path $icons, $banners | Out-Null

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

# ── Icono del rol: anillo dorado con chispa central de cuatro puntas ─────────
New-Png (Join-Path $icons "Benefactor.png") 288 288 {
    param($g, $w, $h)
    $g.Clear([System.Drawing.Color]::Transparent)

    # Anillo exterior.
    $pen = New-Object System.Drawing.Pen($color, 10)
    $g.DrawEllipse($pen, 26, 26, 236, 236)
    $pen.Dispose()

    # Anillo interior.
    $pen = New-Object System.Drawing.Pen($claro, 6)
    $g.DrawEllipse($pen, 72, 72, 144, 144)
    $pen.Dispose()

    # Chispa central (estrella de cuatro puntas).
    $brush = New-Object System.Drawing.SolidBrush($blanco)
    $puntos = @(
        (New-Object System.Drawing.Point(144, 40)),
        (New-Object System.Drawing.Point(158, 128)),
        (New-Object System.Drawing.Point(248, 144)),
        (New-Object System.Drawing.Point(158, 160)),
        (New-Object System.Drawing.Point(144, 248)),
        (New-Object System.Drawing.Point(130, 160)),
        (New-Object System.Drawing.Point(40, 144)),
        (New-Object System.Drawing.Point(130, 128))
    )
    $g.FillPolygon($brush, $puntos)
    $brush.Dispose()

    # Brillos diagonales.
    $brush = New-Object System.Drawing.SolidBrush($oscuro)
    $g.FillEllipse($brush, 132, 132, 24, 24)
    $brush.Dispose()

    # Chispas fuera del anillo.
    $brush = New-Object System.Drawing.SolidBrush($claro)
    $g.FillEllipse($brush, 30, 52, 18, 18)
    $g.FillEllipse($brush, 236, 220, 18, 18)
    $g.FillEllipse($brush, 238, 34, 12, 12)
    $brush.Dispose()
}

# ── Banner placeholder (mismo formato que los demas: Resources/Banner/) ─────
New-Png (Join-Path $banners "benefactor.png") 372 232 {
    param($g, $w, $h)
    $g.Clear($color)

    $brush = New-Object System.Drawing.SolidBrush($oscuro)
    $g.FillRectangle($brush, 0, 0, 372, 34)
    $brush.Dispose()

    $brush = New-Object System.Drawing.SolidBrush($blanco)
    $font = New-Object System.Drawing.Font('Arial', 19, [System.Drawing.FontStyle]::Bold)
    $g.DrawString("BENEFACTOR", $font, $brush, 14, 3)
    $font.Dispose()

    $font2 = New-Object System.Drawing.Font('Arial', 11)
    $g.DrawString("Crewmate Afterlife", $font2, $brush, 14, 96)
    $font2.Dispose()

    # Chispa decorativa a la derecha.
    $puntos = @(
        (New-Object System.Drawing.Point(312, 92)),
        (New-Object System.Drawing.Point(322, 132)),
        (New-Object System.Drawing.Point(360, 142)),
        (New-Object System.Drawing.Point(322, 152)),
        (New-Object System.Drawing.Point(312, 192)),
        (New-Object System.Drawing.Point(302, 152)),
        (New-Object System.Drawing.Point(264, 142)),
        (New-Object System.Drawing.Point(302, 132))
    )
    $g.FillPolygon($brush, $puntos)
    $brush.Dispose()
}

Write-Host "Assets del Benefactor generados."
