# Draws src\rcmd.ico: the command sign of rcmd-kde's icon on a blue key.
# Usage: powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1 [-Preview sheet.png]
param($Preview)
Add-Type -AssemblyName PresentationCore, WindowsBase
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
# rcmd-kde/plasmoid/contents/icons/rcmd.svg, 22 x 22, from 3 to 19
$sign = [Windows.Media.Geometry]::Parse('M8 8V5.5A2.5 2.5 0 1 0 5.5 8H16.5A2.5 2.5 0 1 0 14 5.5V16.5A2.5 2.5 0 1 0 16.5 14H5.5A2.5 2.5 0 1 0 8 16.5Z')

function Color($hex) { [Windows.Media.ColorConverter]::ConvertFromString($hex) }
function Render($n) {
    $small = $n -le 24
    $visual = New-Object Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    $edge = if ($small) { 0 } else { $n * 0.04 }
    $key = New-Object Windows.Rect $edge, $edge, ($n - 2 * $edge), ($n - 2 * $edge)
    $round = $n * $(if ($small) { 0.2 } else { 0.22 })
    if ($small) {
        $dc.DrawRoundedRectangle((New-Object Windows.Media.SolidColorBrush (Color '#1F74DB')), $null, $key, $round, $round)
    } else {
        # A darker edge below, like the side of a key
        $side = New-Object Windows.Media.SolidColorBrush (Color '#124A97')
        $dc.DrawRoundedRectangle($side, $null, $key, $round, $round)
        $key.Height -= $n * 0.055
        $top = New-Object Windows.Media.LinearGradientBrush (Color '#4DA3FF'), (Color '#1B66CC'), 90
        $dc.DrawRoundedRectangle($top, $null, $key, $round, $round)
    }
    # Larger and thicker when there are few pixels
    $scale = $n * $(if ($small) { 0.76 } elseif ($n -le 40) { 0.67 } else { 0.6 }) / 17.6
    $pen = New-Object Windows.Media.Pen ([Windows.Media.Brushes]::White), $(if ($n -le 20) { 2 } elseif ($small) { 1.9 } else { 1.7 })
    $dc.PushTransform((New-Object Windows.Media.TranslateTransform ($key.X + $key.Width / 2), ($key.Y + $key.Height / 2)))
    $dc.PushTransform((New-Object Windows.Media.ScaleTransform $scale, $scale))
    $dc.PushTransform((New-Object Windows.Media.TranslateTransform -11, -11))
    $dc.DrawGeometry($null, $pen, $sign)
    $dc.Close()
    $bitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap $n, $n, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $bitmap
}
function Png($bitmap) {
    $encoder = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = New-Object IO.MemoryStream
    $encoder.Save($stream)
    , $stream.ToArray()
}

$images = @{}
foreach ($n in $sizes) { $images[$n] = Render $n }
$file = Join-Path $PSScriptRoot '..\src\rcmd.ico'
$w = New-Object IO.BinaryWriter ([IO.File]::Create([IO.Path]::GetFullPath($file)))
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$data = foreach ($n in $sizes) { , (Png $images[$n]) }
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $w.Write([byte]($sizes[$i] % 256)); $w.Write([byte]($sizes[$i] % 256)); $w.Write([uint16]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$data[$i].Length); $w.Write([uint32]$offset)
    $offset += $data[$i].Length
}
foreach ($d in $data) { $w.Write([byte[]]$d) }
$w.Close()

if ($Preview) {
    # Every size on a light and a dark background; the small ones also enlarged
    $visual = New-Object Windows.Media.DrawingVisual
    [Windows.Media.RenderOptions]::SetBitmapScalingMode($visual, 'NearestNeighbor')
    $dc = $visual.RenderOpen()
    foreach ($row in 0, 1) {
        $y = $row * 300
        $back = New-Object Windows.Media.SolidColorBrush (Color $(if ($row) { '#202020' } else { '#EEEEEE' }))
        $dc.DrawRectangle($back, $null, (New-Object Windows.Rect 0, $y, 1180, 300))
        $x = 20
        foreach ($n in 256, 128, 64, 48, 32, 24, 20, 16) {
            $dc.DrawImage($images[$n], (New-Object Windows.Rect $x, ($y + 20), $n, $n)); $x += $n + 14
        }
        $x = 310
        foreach ($n in 16, 24, 32) {
            $dc.DrawImage($images[$n], (New-Object Windows.Rect $x, ($y + 160), ($n * 4), ($n * 4))); $x += $n * 4 + 20
        }
    }
    $dc.Close()
    $sheet = New-Object Windows.Media.Imaging.RenderTargetBitmap 1180, 600, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $sheet.Render($visual)
    [IO.File]::WriteAllBytes($Preview, (Png $sheet))
}
