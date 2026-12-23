# Uygulama simgesini üretir: src/LivePreview/app.ico
Add-Type -AssemblyName System.Drawing
$images = foreach ($size in 16, 24, 32, 48, 256) {
    $bmp = New-Object Drawing.Bitmap $size, $size
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $s = $size / 32.0
    $path = New-Object Drawing.Drawing2D.GraphicsPath
    $d = 12 * $s; $w = 30 * $s; $x = 1 * $s
    $path.AddArc($x, $x, $d, $d, 180, 90); $path.AddArc($x + $w - $d, $x, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $x + $w - $d, $d, $d, 0, 90); $path.AddArc($x, $x + $w - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(37, 99, 235))), $path)
    $triangle = [Drawing.PointF[]]@((New-Object Drawing.PointF (12 * $s), (8.5 * $s)), (New-Object Drawing.PointF (24 * $s), (16 * $s)), (New-Object Drawing.PointF (12 * $s), (23.5 * $s)))
    $g.FillPolygon([Drawing.Brushes]::White, $triangle)
    $g.Dispose()
    $ms = New-Object IO.MemoryStream
    $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
    [pscustomobject]@{ Size = $size; Bytes = $ms.ToArray() }
}
$out = New-Object IO.BinaryWriter ([IO.File]::Create("$PSScriptRoot\..\src\LivePreview\app.ico"))
$out.Write([uint16]0); $out.Write([uint16]1); $out.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($i in $images) {
    $dim = [byte]($i.Size % 256)
    $out.Write($dim); $out.Write($dim); $out.Write([uint16]0); $out.Write([uint16]1); $out.Write([uint16]32)
    $out.Write([uint32]$i.Bytes.Length); $out.Write([uint32]$offset); $offset += $i.Bytes.Length
}
foreach ($i in $images) { $out.Write([byte[]]$i.Bytes) }
$out.Close()
