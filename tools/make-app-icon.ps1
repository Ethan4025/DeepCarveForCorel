# Builds DeepCarve Files' app.ico from ui\assets\mark-blue.svg (the DeepCarve wave mark), drawn with WPF.
# The four wave paths and their gradients are copied from the SVG (gradientTransform worked out to plain
# top/bottom y values). Sizes 16-64 are 32-bit BMP frames, 256 is a PNG frame.
# Writes src\DeepCarveFiles\app.ico (the exe icon, the window icon, the taskbar and the shortcuts DeepCarveSetup makes).
# Run again after changing the mark:  powershell -NoProfile -File tools\make-app-icon.ps1 [-PngDir <folder for previews>]
param([string]$Out = (Join-Path $PSScriptRoot '..\src\DeepCarveFiles\app.ico'), [string]$PngDir)
Add-Type -AssemblyName PresentationCore, WindowsBase
$ErrorActionPreference = 'Stop'

$W = 337.53; $H = 294.71
# path data, gradient top y, bottom y, top color, bottom color (from mark-blue.svg)
$waves = @(
  @('M0,44.76c17.41-3.42,35.87-5.16,54.58-5.22,41.34,0,81.56,8.45,111.14,24.37,36.86,19.83,83.86,29.22,129.73,29.22,13.99,0,28.1-.87,42.02-2.67v-39.91c-13.61,1.99-27.72,3.05-42.02,3.05-41.21,0-81.37-8.52-111.02-24.49C147.63,9.26,100.51,0,54.52,0,36.3,0,17.9,1.49,0,4.54v40.22Z', 0.0, 93.19, '#01264e', '#013264'),
  @('M0,128.05c17.41-3.54,35.87-5.41,54.58-5.41,41.21,0,81.31,8.76,110.9,25.24,36.92,20.64,83.98,30.4,130.04,30.4,13.99,0,28.1-.93,42.02-2.74v-39.97c-13.61,2.05-27.72,3.17-42.02,3.17-41.09,0-81.12-8.83-110.71-25.36-36.92-20.64-84.1-30.33-130.23-30.27-18.21,0-36.68,1.55-54.52,4.72v40.28H0v-.06Z', 83.36, 178.44, '#01498f', '#0154a7'),
  @('M0,210.35c17.41-3.54,35.87-5.41,54.58-5.41,41.21,0,81.31,8.76,110.9,25.24,36.92,20.64,83.98,30.4,130.04,30.4,13.99,0,28.1-.93,42.02-2.74v-39.97c-13.61,2.05-27.72,3.17-42.02,3.17-41.09,0-81.12-8.83-110.71-25.36-36.92-20.64-84.1-30.33-130.23-30.27-18.21,0-36.68,1.55-54.52,4.72v40.28H0v-.06Z', 165.66, 260.73, '#2765a4', '#2b72b9'),
  @('M0,293.15c17.41-3.42,35.87-5.16,54.58-5.22,21.63,0,42.95,2.3,62.66,6.78h114c-17.16-4.1-33.07-9.88-46.75-17.22-36.86-19.83-83.98-29.15-129.98-29.09-18.21,0-36.68,1.49-54.52,4.54v40.22Z', 248.59, 294.93, '#a7c9f1', '#bcd9f6')
)

function Render([int]$size) {
  # small sizes use the whole width (thicker waves); bigger ones keep a little room around the mark
  $pad = if ($size -le 24) { 0.0 } elseif ($size -le 48) { $size * 0.03 } else { $size * 0.06 }
  $scale = ($size - 2 * $pad) / $W
  $offX = $pad; $offY = ($size - $H * $scale) / 2
  $dv = New-Object System.Windows.Media.DrawingVisual
  $dc = $dv.RenderOpen()
  $dc.PushTransform((New-Object System.Windows.Media.MatrixTransform($scale, 0, 0, $scale, $offX, $offY)))
  foreach ($w in $waves) {
    $g = [System.Windows.Media.Geometry]::Parse('F1 ' + $w[0])
    $b = New-Object System.Windows.Media.LinearGradientBrush
    $b.MappingMode = 'Absolute'
    $b.StartPoint = New-Object System.Windows.Point(0, $w[1]); $b.EndPoint = New-Object System.Windows.Point(0, $w[2])
    $c1 = $w[3]; $c2 = $w[4]
    # at 24 px and less the pale bottom wave is a little stronger, so it does not fade into the background
    if ($size -le 24 -and $c1 -eq '#a7c9f1') { $c1 = '#86b2e8'; $c2 = '#98bfee' }
    $b.GradientStops.Add((New-Object System.Windows.Media.GradientStop([System.Windows.Media.ColorConverter]::ConvertFromString($c1), 0)))
    $b.GradientStops.Add((New-Object System.Windows.Media.GradientStop([System.Windows.Media.ColorConverter]::ConvertFromString($c2), 1)))
    $dc.DrawGeometry($b, $null, $g)
  }
  $dc.Pop(); $dc.Close()
  $rtb = New-Object System.Windows.Media.Imaging.RenderTargetBitmap($size, $size, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
  $rtb.Render($dv)
  return $rtb
}

function PngBytes($bmp) {
  $e = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
  $e.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bmp))
  $ms = New-Object IO.MemoryStream; $e.Save($ms); return ,$ms.ToArray()
}

function BmpBytes($bmp, [int]$size) {
  # 32-bit BGRA, straight (not premultiplied) alpha, rows bottom-up, then the 1-bit AND mask
  $conv = New-Object System.Windows.Media.Imaging.FormatConvertedBitmap($bmp, [System.Windows.Media.PixelFormats]::Bgra32, $null, 0)
  $stride = $size * 4; $px = New-Object byte[] ($stride * $size)
  $conv.CopyPixels($px, $stride, 0)
  $ms = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter($ms)
  $bw.Write([int]40); $bw.Write([int]$size); $bw.Write([int]($size * 2)); $bw.Write([int16]1); $bw.Write([int16]32)
  $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0)
  for ($y = $size - 1; $y -ge 0; $y--) { $bw.Write($px, $y * $stride, $stride) }
  $maskStride = [int]([Math]::Ceiling($size / 32.0) * 4)
  for ($y = $size - 1; $y -ge 0; $y--) {
    $row = New-Object byte[] $maskStride
    for ($x = 0; $x -lt $size; $x++) { if ($px[$y * $stride + $x * 4 + 3] -eq 0) { $row[$x -shr 3] = $row[$x -shr 3] -bor (0x80 -shr ($x -band 7)) } }
    $bw.Write($row)
  }
  $bw.Flush(); return ,$ms.ToArray()
}

$sizes = 256, 64, 48, 40, 32, 24, 20, 16
$images = @()
foreach ($s in $sizes) {
  $bmp = Render $s
  if ($PngDir) { [IO.File]::WriteAllBytes((Join-Path $PngDir "new-$s.png"), (PngBytes $bmp)) }
  $images += ,@($s, $(if ($s -ge 256) { PngBytes $bmp } else { BmpBytes $bmp $s }))
}
$ms = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter($ms)
$bw.Write([int16]0); $bw.Write([int16]1); $bw.Write([int16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($im in $images) {
  $s = $im[0]; $data = $im[1]
  $bw.Write([byte]($s % 256)); $bw.Write([byte]($s % 256)); $bw.Write([byte]0); $bw.Write([byte]0)
  $bw.Write([int16]1); $bw.Write([int16]32); $bw.Write([int]$data.Length); $bw.Write([int]$offset)
  $offset += $data.Length
}
foreach ($im in $images) { $bw.Write([byte[]]$im[1]) }
$bw.Flush(); [IO.File]::WriteAllBytes($Out, $ms.ToArray())
"wrote $Out ($($ms.Length) bytes, sizes $($sizes -join ', '))"
