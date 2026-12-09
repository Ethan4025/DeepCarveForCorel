# Renders the planned DeepCarve Quick row icons (owner, 2026-12-09) from ui\icons\toolbar\<id>.svg into
#   ui\icons\toolbar\png\<id>-16.png, -24.png, -32.png, -48.png   and   ui\icons\toolbar\ico\<id>.ico (all four sizes).
# Run again after changing a drawing:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-toolbar-icons.ps1
#
# No extra programs: it uses WPF, which comes with Windows. It reads only the simple SVG the icons are written in:
# <path d>, <circle>, <rect>, <line> and <polyline>, with stroke, fill, stroke-width and fill-opacity, on a 24 x 24 grid.
# Anything else in an .svg is skipped with a warning, so keep the drawings to those shapes.
#
# It also makes a light-line set for CorelDRAW's dark theme (owner, 2026-12-09): the same drawings with the navy lines
# swapped for a pale blue ("navyDark" in toolbar-plan.json), in ui\icons\toolbar\png-dark and ui\icons\toolbar\ico-dark.
# Navy on CorelDRAW's dark grey is too faint to see. The group colours stay the same in both sets.
param([string]$Only = '')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase
$root  = Split-Path $PSScriptRoot -Parent
$icons = Join-Path $root 'ui\icons\toolbar'
$plan  = Get-Content (Join-Path $icons 'toolbar-plan.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$themes = @(
  [pscustomobject]@{ Name = 'light'; Png = (Join-Path $icons 'png');      Ico = (Join-Path $icons 'ico');      Swap = @{} },
  [pscustomobject]@{ Name = 'dark';  Png = (Join-Path $icons 'png-dark'); Ico = (Join-Path $icons 'ico-dark'); Swap = @{ $plan.navy.ToUpperInvariant() = $plan.navyDark } }
)
foreach ($t in $themes) { New-Item -ItemType Directory -Force $t.Png, $t.Ico | Out-Null }
$script:Swap = @{}
$sizes = 16, 24, 32, 48
$inv = [Globalization.CultureInfo]::InvariantCulture

function Get-Num($node, $name, $default) {
  $v = $node.GetAttribute($name)
  if ([string]::IsNullOrEmpty($v)) { return $default }
  return [double]::Parse($v, $inv)
}
function Get-Attr($node, $root, $name, $default) {
  $v = $node.GetAttribute($name)
  if (-not [string]::IsNullOrEmpty($v)) { return $v }
  $v = $root.GetAttribute($name)
  if (-not [string]::IsNullOrEmpty($v)) { return $v }
  return $default
}
function New-Brush([string]$colour, [double]$opacity) {
  if ([string]::IsNullOrEmpty($colour) -or $colour -eq 'none') { return $null }
  if ($script:Swap.ContainsKey($colour.ToUpperInvariant())) { $colour = $script:Swap[$colour.ToUpperInvariant()] }
  $b = New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.ColorConverter]::ConvertFromString($colour))
  $b.Opacity = $opacity
  $b.Freeze()
  return $b
}

# One SVG element -> a WPF geometry on the 24 grid (or $null if the element is not a drawing)
function Get-Geometry($el) {
  switch ($el.LocalName) {
    'path'     { return [System.Windows.Media.Geometry]::Parse($el.GetAttribute('d')) }
    'circle'   { $r = Get-Num $el 'r' 0
                 return New-Object System.Windows.Media.EllipseGeometry ((New-Object System.Windows.Point (Get-Num $el 'cx' 0), (Get-Num $el 'cy' 0)), $r, $r) }
    'rect'     { $rx = Get-Num $el 'rx' 0
                 $rect = New-Object System.Windows.Rect (Get-Num $el 'x' 0), (Get-Num $el 'y' 0), (Get-Num $el 'width' 0), (Get-Num $el 'height' 0)
                 return New-Object System.Windows.Media.RectangleGeometry ($rect, $rx, $rx) }
    'line'     { return New-Object System.Windows.Media.LineGeometry ((New-Object System.Windows.Point (Get-Num $el 'x1' 0), (Get-Num $el 'y1' 0)), (New-Object System.Windows.Point (Get-Num $el 'x2' 0), (Get-Num $el 'y2' 0))) }
    'polyline' { return [System.Windows.Media.Geometry]::Parse('M ' + $el.GetAttribute('points')) }
    default    { return $null }
  }
}

function Get-Drawing([string]$file) {
  $xml = New-Object System.Xml.XmlDocument
  $xml.Load($file)
  $svg = $xml.DocumentElement
  $group = New-Object System.Windows.Media.DrawingGroup
  foreach ($el in $svg.ChildNodes) {
    if ($el.NodeType -ne [System.Xml.XmlNodeType]::Element) { continue }
    $geo = Get-Geometry $el
    if ($null -eq $geo) { Write-Warning "$([IO.Path]::GetFileName($file)): skipped <$($el.LocalName)>"; continue }
    $fill = New-Brush (Get-Attr $el $svg 'fill' 'none') (Get-Num $el 'fill-opacity' 1)
    $strokeBrush = New-Brush (Get-Attr $el $svg 'stroke' 'none') 1
    $pen = $null
    if ($strokeBrush) {
      $pen = New-Object System.Windows.Media.Pen ($strokeBrush, [double]::Parse((Get-Attr $el $svg 'stroke-width' '1'), $inv))
      $pen.StartLineCap = 'Round'; $pen.EndLineCap = 'Round'; $pen.LineJoin = 'Round'
      $pen.Freeze()
    }
    $group.Children.Add((New-Object System.Windows.Media.GeometryDrawing ($fill, $pen, $geo)))
  }
  return $group
}

function Get-PngBytes($drawing, [int]$size) {
  $visual = New-Object System.Windows.Media.DrawingVisual
  $dc = $visual.RenderOpen()
  $dc.PushTransform((New-Object System.Windows.Media.ScaleTransform ($size / 24.0), ($size / 24.0)))
  $dc.DrawDrawing($drawing)
  $dc.Pop(); $dc.Close()
  $bmp = New-Object System.Windows.Media.Imaging.RenderTargetBitmap ($size, $size, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
  $bmp.Render($visual)
  $enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
  $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bmp))
  $ms = New-Object IO.MemoryStream
  $enc.Save($ms)
  return ,$ms.ToArray()
}

# An .ico that holds PNG images (Windows Vista and later read these; CorelDRAW does too)
function Write-Ico([string]$path, $images) {
  $ms = New-Object IO.MemoryStream
  $w = New-Object IO.BinaryWriter $ms
  $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
  $offset = 6 + 16 * $images.Count
  foreach ($img in $images) {
    $s = $img.Size; if ($s -ge 256) { $s = 0 }
    $w.Write([byte]$s); $w.Write([byte]$s); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$img.Bytes.Length); $w.Write([uint32]$offset)
    $offset += $img.Bytes.Length
  }
  foreach ($img in $images) { $w.Write($img.Bytes) }
  $w.Flush()
  [IO.File]::WriteAllBytes($path, $ms.ToArray())
}

$files = Get-ChildItem $icons -Filter *.svg | Sort-Object Name
if ($Only) { $files = $files | Where-Object { $_.BaseName -eq $Only } }
foreach ($t in $themes) {
  $script:Swap = $t.Swap
  foreach ($f in $files) {
    $drawing = Get-Drawing $f.FullName
    $images = @()
    foreach ($s in $sizes) {
      $bytes = Get-PngBytes $drawing $s
      [IO.File]::WriteAllBytes((Join-Path $t.Png ("{0}-{1}.png" -f $f.BaseName, $s)), $bytes)
      $images += [pscustomobject]@{ Size = $s; Bytes = $bytes }
    }
    Write-Ico (Join-Path $t.Ico ($f.BaseName + '.ico')) $images
  }
}
"made {0} icons for the light and dark themes: PNG at {1} px and a .ico each, in {2}" -f @($files).Count, ($sizes -join ', '), $icons
