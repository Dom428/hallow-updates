# Draws src\hallow.ico (the app icon): a sky-blue refresh ring around a down arrow on the Hallow dark tile. Run once; the .ico is committed.
Add-Type -AssemblyName System.Drawing
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
function RoundRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $p.AddArc($x, $y, 2 * $r, 2 * $r, 180, 90); $p.AddArc($x + $w - 2 * $r, $y, 2 * $r, 2 * $r, 270, 90)
    $p.AddArc($x + $w - 2 * $r, $y + $h - 2 * $r, 2 * $r, 2 * $r, 0, 90); $p.AddArc($x, $y + $h - 2 * $r, 2 * $r, 2 * $r, 90, 90); $p.CloseFigure(); $p
}
$pngs = foreach ($s in $sizes) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.Clear([Drawing.Color]::Transparent)
    $w = [single]($s - 1)
    $dark = [Drawing.Color]::FromArgb(0x21, 0x1B, 0x2A)
    $g.FillPath((New-Object Drawing.SolidBrush $dark), (RoundRect 0 0 $w $w ([single]($s * 0.22))))
    $sky = [Drawing.Color]::FromArgb(0x7C, 0xC4, 0xF2); $deep = [Drawing.Color]::FromArgb(0x3F, 0x8F, 0xC8)
    # the ring (a refresh arc with a gap at the top right) and its arrow head
    $pen = New-Object Drawing.Pen $deep, ([single][Math]::Max(1.5, $s * 0.085)); $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $m = [single]($s * 0.17); $d = [single]($s - 2 * $m - 1)
    $g.DrawArc($pen, $m, $m, $d, $d, -50, 300)
    if ($s -ge 24) {
        $cx = $m + $d / 2 + ($d / 2) * [Math]::Cos(-50 * [Math]::PI / 180); $cy = $m + $d / 2 + ($d / 2) * [Math]::Sin(-50 * [Math]::PI / 180)
        $hd = [single]($s * 0.11)
        $tri = [Drawing.PointF[]]@((New-Object Drawing.PointF ([single]($cx + $hd)), ([single]($cy - $hd * 0.2))), (New-Object Drawing.PointF ([single]($cx - $hd * 0.5)), ([single]($cy - $hd * 1.1))), (New-Object Drawing.PointF ([single]($cx - $hd * 0.1)), ([single]($cy + $hd * 0.9))))
        $g.FillPolygon((New-Object Drawing.SolidBrush $deep), $tri)
    }
    # the down arrow in the middle
    $ap = New-Object Drawing.Pen $sky, ([single][Math]::Max(1.6, $s * 0.10)); $ap.StartCap = 'Round'; $ap.EndCap = 'Round'; $ap.LineJoin = 'Round'
    $c = [single]($s / 2)
    $g.DrawLine($ap, $c, [single]($s * 0.33), $c, [single]($s * 0.64))
    $g.DrawLines($ap, [Drawing.PointF[]]@((New-Object Drawing.PointF ([single]($s * 0.37)), ([single]($s * 0.52))), (New-Object Drawing.PointF $c, ([single]($s * 0.65))), (New-Object Drawing.PointF ([single]($s * 0.63)), ([single]($s * 0.52)))))
    $g.Dispose(); $ms = New-Object IO.MemoryStream; $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose(); , $ms.ToArray()
}
$out = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $out
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $bw.Write([byte]($s % 256)); $bw.Write([byte]($s % 256)); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$off); $off += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
$dest = Join-Path $PSScriptRoot '..\src\hallow.ico'
[IO.File]::WriteAllBytes($dest, $out.ToArray())
"Wrote $dest"
