# Genera los PNG placeholder del rol Anomalia (Town of plus+), color #8064B8.
# El usuario puede reemplazarlos por sus propios .png con los mismos nombres.
Add-Type -AssemblyName System.Drawing

$root    = Split-Path -Parent $PSScriptRoot
$color   = [System.Drawing.Color]::FromArgb(255, 128, 100, 184)
$oscuro  = [System.Drawing.Color]::FromArgb(255, 74, 56, 110)
$claro   = [System.Drawing.Color]::FromArgb(255, 201, 187, 238)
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

# ── Icono del rol: anillo anomalo con rayo central ──────────────────────────
New-Png (Join-Path $icons "Anomalia.png") 288 288 {
    param($g, $w, $h)
    $g.Clear([System.Drawing.Color]::Transparent)

    # Anillo exterior.
    $pen = New-Object System.Drawing.Pen($color, 10)
    $g.DrawEllipse($pen, 26, 26, 236, 236)
    $pen.Dispose()

    # Anillo interior.
    $pen = New-Object System.Drawing.Pen($claro, 7)
    $g.DrawEllipse($pen, 72, 72, 144, 144)
    $pen.Dispose()

    # Rayo central.
    $puntos = @(
        (New-Object System.Drawing.Point(168, 66)),
        (New-Object System.Drawing.Point(124, 150)),
        (New-Object System.Drawing.Point(158, 150)),
        (New-Object System.Drawing.Point(126, 226)),
        (New-Object System.Drawing.Point(196, 132)),
        (New-Object System.Drawing.Point(160, 132))
    )
    $brush = New-Object System.Drawing.SolidBrush($blanco)
    $g.FillPolygon($brush, $puntos)
    $brush.Dispose()

    # Particulas fuera del anillo.
    $brush = New-Object System.Drawing.SolidBrush($claro)
    $g.FillEllipse($brush, 34, 56, 18, 18)
    $g.FillEllipse($brush, 232, 216, 18, 18)
    $brush.Dispose()
}

# ── Banner placeholder (mismo formato que los demas: Resources/Banner/) ─────
New-Png (Join-Path $banners "anomalia.png") 372 232 {
    param($g, $w, $h)
    $g.Clear($color)

    $brush = New-Object System.Drawing.SolidBrush($oscuro)
    $g.FillRectangle($brush, 0, 0, 372, 34)
    $brush.Dispose()

    $brush = New-Object System.Drawing.SolidBrush($blanco)
    $font = New-Object System.Drawing.Font('Arial', 20, [System.Drawing.FontStyle]::Bold)
    $g.DrawString("ANOMALIA", $font, $brush, 14, 2)
    $font.Dispose()

    $font2 = New-Object System.Drawing.Font('Arial', 11)
    $g.DrawString("Neutral Outlier", $font2, $brush, 14, 96)
    $font2.Dispose()

    # Rayo decorativo a la derecha.
    $puntos = @(
        (New-Object System.Drawing.Point(312, 78)),
        (New-Object System.Drawing.Point(270, 154)),
        (New-Object System.Drawing.Point(306, 154)),
        (New-Object System.Drawing.Point(276, 214)),
        (New-Object System.Drawing.Point(342, 126)),
        (New-Object System.Drawing.Point(308, 126))
    )
    $g.FillPolygon($brush, $puntos)
    $brush.Dispose()
}

Write-Host "Assets de la Anomalia generados."
