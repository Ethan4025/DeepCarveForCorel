# Draws the DeepCarve toolbar icons (navy line glyphs on a transparent ground) and writes them as
# .ico files, each holding 16, 20, 24, 32 and 48 px images, into src\DeepCarveForCorel\Addon\icons.
# Run again after changing a glyph:  powershell -File tools\make-icons.ps1
Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot '..\src\DeepCarveForCorel\Addon\icons'
New-Item -ItemType Directory -Force $out | Out-Null
$navy = [System.Drawing.Color]::FromArgb(255, 0x17, 0x3C, 0x79)
$sizes = 16, 20, 24, 32, 48

# Each glyph is drawn on a 24 x 24 grid with a 2-unit round pen (the docker's own icon style).
$glyphs = @{
  orders = {                                   # a list of orders
    param($g, $pen, $brush)
    foreach ($y in 6, 12, 18) { $g.FillEllipse($brush, 3, $y - 1.5, 3, 3); $g.DrawLine($pen, 9, $y, 21, $y) }
  }
  proof = {                                    # a page with a tick
    param($g, $pen, $brush)
    $g.DrawLines($pen, [System.Drawing.PointF[]]@(
      (New-Object System.Drawing.PointF 14, 3), (New-Object System.Drawing.PointF 6, 3), (New-Object System.Drawing.PointF 6, 21),
      (New-Object System.Drawing.PointF 18, 21), (New-Object System.Drawing.PointF 18, 7), (New-Object System.Drawing.PointF 14, 3)))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@(
      (New-Object System.Drawing.PointF 9, 13.5), (New-Object System.Drawing.PointF 11.3, 16), (New-Object System.Drawing.PointF 15.2, 11)))
  }
  plot = {                                     # a cut path between two nodes
    param($g, $pen, $brush)
    $g.DrawBezier($pen, 5, 18, 5, 8, 19, 16, 19, 6)
    $g.FillRectangle($brush, 2.5, 15.5, 5, 5); $g.FillRectangle($brush, 16.5, 3.5, 5, 5)
  }
  save = {                                     # a disk
    param($g, $pen, $brush)
    $g.DrawLines($pen, [System.Drawing.PointF[]]@(
      (New-Object System.Drawing.PointF 4, 4), (New-Object System.Drawing.PointF 16, 4), (New-Object System.Drawing.PointF 20, 8),
      (New-Object System.Drawing.PointF 20, 20), (New-Object System.Drawing.PointF 4, 20), (New-Object System.Drawing.PointF 4, 4)))
    $g.DrawRectangle($pen, 8, 13, 8, 7); $g.DrawLine($pen, 8, 4, 8, 8); $g.DrawLine($pen, 8, 8, 14, 8)
  }
  menu = {                                     # the DeepCarve menu: a cut gem
    param($g, $pen, $brush)
    $g.DrawPolygon($pen, [System.Drawing.PointF[]]@(
      (New-Object System.Drawing.PointF 7, 4), (New-Object System.Drawing.PointF 17, 4), (New-Object System.Drawing.PointF 21, 9.5),
      (New-Object System.Drawing.PointF 12, 20.5), (New-Object System.Drawing.PointF 3, 9.5)))
    $g.DrawLine($pen, 3, 9.5, 21, 9.5)
    $g.DrawLines($pen, [System.Drawing.PointF[]]@(
      (New-Object System.Drawing.PointF 9, 9.5), (New-Object System.Drawing.PointF 12, 20.5), (New-Object System.Drawing.PointF 15, 9.5)))
  }
  files = {                                    # a folder
    param($g, $pen, $brush)
    $g.DrawPolygon($pen, [System.Drawing.PointF[]]@(
      (New-Object System.Drawing.PointF 3, 5.5), (New-Object System.Drawing.PointF 9.5, 5.5), (New-Object System.Drawing.PointF 12, 8.5),
      (New-Object System.Drawing.PointF 21, 8.5), (New-Object System.Drawing.PointF 21, 19), (New-Object System.Drawing.PointF 3, 19)))
  }
  settings = {                                 # three sliders
    param($g, $pen, $brush)
    foreach ($row in @(@(6, 15), @(12, 8), @(18, 13))) {
      $g.DrawLine($pen, 3, $row[0], 21, $row[0]); $g.FillEllipse($brush, $row[1] - 2.6, $row[0] - 2.6, 5.2, 5.2)
    }
  }
}

function New-Image([scriptblock]$draw, [int]$size) {
  $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
  $g.Clear([System.Drawing.Color]::Transparent)
  $g.ScaleTransform($size / 24.0, $size / 24.0)
  $pen = New-Object System.Drawing.Pen $navy, 2
  $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
  $brush = New-Object System.Drawing.SolidBrush $navy
  & $draw $g $pen $brush
  $g.Dispose(); $pen.Dispose(); $brush.Dispose()
  $bmp
}

# One icon image: a 32-bit bottom-up bitmap followed by an (empty) 1-bit mask, as .ico files hold them.
function Get-IconImage([System.Drawing.Bitmap]$bmp) {
  $n = $bmp.Width; $ms = New-Object System.IO.MemoryStream; $w = New-Object System.IO.BinaryWriter $ms
  $w.Write([int]40); $w.Write([int]$n); $w.Write([int]($n * 2)); $w.Write([int16]1); $w.Write([int16]32)
  $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0)
  for ($y = $n - 1; $y -ge 0; $y--) { for ($x = 0; $x -lt $n; $x++) {
    $c = $bmp.GetPixel($x, $y); $w.Write([byte]$c.B); $w.Write([byte]$c.G); $w.Write([byte]$c.R); $w.Write([byte]$c.A) } }
  $row = [int]([math]::Ceiling($n / 32.0) * 4)
  $w.Write((New-Object byte[] ($row * $n)))
  $w.Flush(); , $ms.ToArray()
}

foreach ($name in $glyphs.Keys) {
  $images = foreach ($s in $sizes) { $b = New-Image $glyphs[$name] $s; , (Get-IconImage $b); $b.Dispose() }
  $fs = [System.IO.File]::Create((Join-Path $out "$name.ico")); $w = New-Object System.IO.BinaryWriter $fs
  $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$sizes.Count)
  $offset = 6 + 16 * $sizes.Count
  for ($i = 0; $i -lt $sizes.Count; $i++) {
    $w.Write([byte]$sizes[$i]); $w.Write([byte]$sizes[$i]); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$images[$i].Length); $w.Write([int]$offset)
    $offset += $images[$i].Length
  }
  foreach ($img in $images) { $w.Write($img) }
  $w.Dispose(); $fs.Dispose()
  # a preview strip for checking the drawing by eye
  $p = New-Image $glyphs[$name] 96; $p.Save((Join-Path $out "..\..\..\..\dist\icon-$name.png")); $p.Dispose()
  "wrote $name.ico"
}
