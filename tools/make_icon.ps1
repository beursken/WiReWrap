# Draws src/WiReWrap/app.ico: a source and its sound going out into a room.
Add-Type -AssemblyName System.Drawing
$images = foreach ($n in 16, 20, 24, 32, 48, 64, 256) {
    $bmp = New-Object Drawing.Bitmap $n, $n
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.ScaleTransform($n / 256, $n / 256)
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $p.AddArc(8, 8, 100, 100, 180, 90); $p.AddArc(148, 8, 100, 100, 270, 90)
    $p.AddArc(148, 148, 100, 100, 0, 90); $p.AddArc(8, 148, 100, 100, 90, 90); $p.CloseFigure()
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(17, 94, 89))), $p)
    foreach ($r in 66, 110, 154) {
        $a = 255 - ($r - 66) * 1.1
        $g.DrawArc((New-Object Drawing.Pen ([Drawing.Color]::FromArgb($a, 240, 253, 250)), 22), 74 - $r, 182 - $r, 2 * $r, 2 * $r, 270, 90)
    }
    $g.FillEllipse((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(251, 191, 36))), 46, 154, 56, 56)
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
