# Draws src/WiReWrap/app.ico and docs/icon.png: an old game in a protective wrapper.
Add-Type -AssemblyName System.Drawing
function Get-Brush($r, $g, $b) { New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb($r, $g, $b)) }
function Get-Points { , [Drawing.PointF[]]@($args | ForEach-Object { $x, $y = $_ -split ','; New-Object Drawing.PointF $x, $y }) }
function Add-Tile($g, $brush, $x, $y, $w, $h, $r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90); $p.CloseFigure()
    $g.FillPath($brush, $p)
}
$images = foreach ($n in 16, 20, 24, 32, 48, 64, 256) {
    $bmp = New-Object Drawing.Bitmap $n, $n
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.ScaleTransform($n / 256, $n / 256)
    $green = Get-Brush 17 94 89
    Add-Tile $g $green 8 8 240 240 52
    # the back of the wrapper, the gamepad in it, and the front in two shades
    $g.FillPolygon((Get-Brush 11 63 60), (Get-Points '28,92' '128,40' '228,92' '228,176' '128,228' '28,176'))
    Add-Tile $g (Get-Brush 240 253 250) 58 84 140 74 14
    $g.FillRectangle($green, 74, 114, 42, 14)
    $g.FillRectangle($green, 88, 100, 14, 42)
    $g.FillEllipse($green, 140, 117, 21, 21)
    $g.FillEllipse($green, 166, 103, 21, 21)
    $g.FillPolygon((Get-Brush 251 191 36), (Get-Points '28,132' '128,184' '228,132' '228,176' '128,228' '28,176'))
    $g.FillPolygon((Get-Brush 245 158 11), (Get-Points '28,132' '128,184' '128,228' '28,176'))
    $s = New-Object IO.MemoryStream
    $bmp.Save($s, [Drawing.Imaging.ImageFormat]::Png)
    , @($n, $s.ToArray())
}
$out = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
$at = 6 + 16 * $images.Count
foreach ($i in $images) {
    $w.Write([byte]($i[0] % 256)); $w.Write([byte]($i[0] % 256)); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$i[1].Length); $w.Write([uint32]$at); $at += $i[1].Length
}
foreach ($i in $images) { $w.Write([byte[]]$i[1]) }
[IO.File]::WriteAllBytes("$PSScriptRoot\..\src\WiReWrap\app.ico", $out.ToArray())
[IO.File]::WriteAllBytes("$PSScriptRoot\..\docs\icon.png", $images[-1][1])
