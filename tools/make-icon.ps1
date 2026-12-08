# Gera assets\HeadsetDeck.ico: o ícone do executável, da janela, da barra de tarefas e do instalador.
# Desenhado aqui (formas simples, sem fontes nem imagens de terceiros), cada tamanho separadamente
# para ficar nítido. Rode de novo depois de mudar cores ou formas:
#   powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$out = Join-Path $PSScriptRoot '..\assets\HeadsetDeck.ico'

function New-RoundedRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    $p
}

function New-IconImage([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $s = [float]$size
    $small = $size -le 24

    # Fundo: quadrado arredondado em degradê. Nos tamanhos pequenos ocupa tudo, para não perder pixels.
    $m = if ($small) { 0 } else { [Math]::Round($s * 0.06) }
    $bg = New-RoundedRect $m $m ($s - 2 * $m) ($s - 2 * $m) (($s - 2 * $m) * 0.23)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF $s, $s),
        [System.Drawing.Color]::FromArgb(255, 0x2B, 0x8A, 0xF7),   # azul
        [System.Drawing.Color]::FromArgb(255, 0x7A, 0x3C, 0xE6))   # violeta
    $g.FillPath($grad, $bg)

    $white = [System.Drawing.Color]::White
    # Arco do headset.
    $band = if ($small) { 0.11 } else { 0.075 }
    $pen = New-Object System.Drawing.Pen $white, ($s * $band)
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $r = $s * 0.27
    $cx = $s * 0.5; $cy = $s * 0.53
    $g.DrawArc($pen, $cx - $r, $cy - $r, 2 * $r, 2 * $r, 180, 180)

    # Conchas.
    $cupW = $s * $(if ($small) { 0.2 } else { 0.17 })
    $cupTop = $s * 0.48; $cupH = $s * 0.29
    $brush = New-Object System.Drawing.SolidBrush $white
    foreach ($x in @(($cx - $r - $cupW / 2), ($cx + $r - $cupW / 2))) {
        $g.FillPath($brush, (New-RoundedRect $x $cupTop $cupW $cupH ($cupW * 0.4)))
    }

    # Barras de equalizador entre as conchas, só onde há espaço para elas serem legíveis.
    if ($size -ge 32) {
        $bar = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(235, 255, 255, 255))
        $bw = $s * 0.055; $bottom = $s * 0.77
        $bars = @(@(0.415, 0.13), @(0.5, 0.25), @(0.585, 0.17))
        foreach ($b in $bars) {
            $h = $s * $b[1]
            $g.FillPath($bar, (New-RoundedRect ($s * $b[0] - $bw / 2) ($bottom - $h) $bw $h ($bw / 2)))
        }
    }

    $g.Dispose()
    $bmp
}

# ICO com cada tamanho em PNG (aceito pelo Windows desde o Vista).
$images = foreach ($size in $sizes) {
    $bmp = New-IconImage $size
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    , $ms.ToArray()
}

New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null
$fs = [System.IO.File]::Create($out)
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }   # 0 = 256
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $w.Write($img) }
$w.Dispose()
Write-Host "Gerado: $((Resolve-Path $out).Path) ($($sizes -join ', ') px)"
