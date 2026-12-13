# Draws the gear icons (PNG for the add-in, ICO for the exe). Run only when the design changes.
Add-Type -AssemblyName System.Drawing
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
function New-GearPng([int]$n) {
    $big = New-Object Drawing.Bitmap 512, 512
    $g = [Drawing.Graphics]::FromImage($big); $g.SmoothingMode = 'AntiAlias'; $g.Clear([Drawing.Color]::Transparent)
    $pts = New-Object 'System.Collections.Generic.List[Drawing.PointF]'
    $z = 10; $ra = 244; $rf = 180
    for ($i = 0; $i -lt $z; $i++) {
        foreach ($q in @(@(-0.30, $rf), @(-0.17, $ra), @(0.17, $ra), @(0.30, $rf))) {
            $a = 2 * [Math]::PI * ($i + $q[0]) / $z
            $pts.Add((New-Object Drawing.PointF ([single](256 + $q[1] * [Math]::Sin($a))), ([single](256 - $q[1] * [Math]::Cos($a)))))
        }
    }
    $path = New-Object Drawing.Drawing2D.GraphicsPath
    $path.AddPolygon($pts.ToArray()); $path.AddEllipse(176, 176, 160, 160)
    $b = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 35, 110, 190))
    $g.FillPath($b, $path); $g.Dispose()
    $out = New-Object Drawing.Bitmap $n, $n
    $g = [Drawing.Graphics]::FromImage($out); $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
    $g.DrawImage($big, 0, 0, $n, $n); $g.Dispose(); $big.Dispose()
    $ms = New-Object IO.MemoryStream; $out.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $out.Dispose()
    , $ms.ToArray()
}
foreach ($n in 20, 32, 40, 64, 96, 128) { [IO.File]::WriteAllBytes((Join-Path $here "icons\gear$n.png"), (New-GearPng $n)) }
$sizes = 16, 32, 48, 256; $png = @(); foreach ($n in $sizes) { $png += , (New-GearPng $n) }
$ms = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $ms
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count); $off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $d = [byte]($sizes[$i] % 256); $w.Write($d); $w.Write($d); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$png[$i].Length); $w.Write([uint32]$off); $off += $png[$i].Length
}
foreach ($p in $png) { $w.Write([byte[]]$p) }
[IO.File]::WriteAllBytes((Join-Path $here '..\GearGen\app.ico'), $ms.ToArray())
