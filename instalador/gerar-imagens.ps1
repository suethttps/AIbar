# Recria o icone do programa e as imagens do instalador a partir do robo desenhado em Bandeja.cs.
# So precisa rodar (depois do compilar.ps1) quando o desenho mudar.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$app = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$PSScriptRoot\..\AIBar.exe"))
$desenhar = $app.GetType('Robo').GetMethod('Desenhar')
$fundo = [Drawing.Color]::FromArgb(32, 33, 40)

function Get-Robo([int]$n) { , $desenhar.Invoke($null, [object[]]@($n, [double]0, $false)) }

function New-Quadro([int]$w, [int]$h, [int]$robo, [int]$raio) {
    $b = New-Object Drawing.Bitmap $w, $h
    $g = [Drawing.Graphics]::FromImage($b)
    if ($raio -gt 0) {
        $g.SmoothingMode = 'AntiAlias'
        $p = New-Object Drawing.Drawing2D.GraphicsPath
        $d = 2 * $raio
        $p.AddArc(0, 0, $d, $d, 180, 90); $p.AddArc($w - $d - 1, 0, $d, $d, 270, 90)
        $p.AddArc($w - $d - 1, $h - $d - 1, $d, $d, 0, 90); $p.AddArc(0, $h - $d - 1, $d, $d, 90, 90)
        $p.CloseFigure()
        $g.FillPath((New-Object Drawing.SolidBrush $fundo), $p)
    } else { $g.Clear($fundo) }
    $r = Get-Robo $robo
    $g.DrawImage($r, [int][Math]::Floor(($w - $robo) / 2), [int][Math]::Floor(($h - $robo) / 2), $robo, $robo)
    $g.Dispose()
    , $b
}

# .ico com varias medidas: BMP de 32 bits nas pequenas, PNG na de 256.
$partes = @()
foreach ($n in 16, 20, 24, 32, 48, 64, 256) {
    $robo = if ($n -le 24) { $n - 2 } elseif ($n -eq 32) { 24 } else { [int]($n * 0.75) }
    $b = New-Quadro $n $n $robo ([Math]::Max(2, [int]($n / 6)))
    $m = New-Object IO.MemoryStream
    if ($n -eq 256) { $b.Save($m, [Drawing.Imaging.ImageFormat]::Png) }
    else {
        $w = New-Object IO.BinaryWriter $m
        $w.Write([int]40); $w.Write([int]$n); $w.Write([int](2 * $n)); $w.Write([int16]1); $w.Write([int16]32)
        foreach ($i in 1..6) { $w.Write([int]0) }
        for ($y = $n - 1; $y -ge 0; $y--) { for ($x = 0; $x -lt $n; $x++) { $w.Write($b.GetPixel($x, $y).ToArgb()) } }
        $w.Write((New-Object byte[] ([int]([Math]::Floor(($n + 31) / 32) * 4 * $n))))
        $w.Flush()
    }
    $partes += , @($n, $m.ToArray())
}
$s = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter $s
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$partes.Count)
$pos = 6 + 16 * $partes.Count
foreach ($p in $partes) {
    $t = [byte]($p[0] % 256)
    $w.Write($t); $w.Write($t); $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]32)
    $w.Write([int]$p[1].Length); $w.Write([int]$pos); $pos += $p[1].Length
}
foreach ($p in $partes) { $w.Write([byte[]]$p[1]) }
$w.Flush()
[IO.File]::WriteAllBytes("$PSScriptRoot\aibar.ico", $s.ToArray())

function Save-Bmp($b, $arquivo) {
    $c = $b.Clone((New-Object Drawing.Rectangle 0, 0, $b.Width, $b.Height), [Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $c.Save("$PSScriptRoot\$arquivo", [Drawing.Imaging.ImageFormat]::Bmp)
}
Save-Bmp (New-Quadro 116 116 80 0) 'topo.bmp'
Save-Bmp (New-Quadro 328 628 176 0) 'lateral.bmp'
