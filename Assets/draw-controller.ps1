# Draws controller.png. Run it again after changing the artwork.
# Uses the same 1000 x 620 grid as ControllerMap.cs, so keep the two in step.
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase

function Fade($name, $stops) {
    $s = foreach ($k in $stops.Keys) { "<GradientStop Offset='$k' Color='$($stops[$k])'/>" }
    "<LinearGradientBrush x:Key='$name' StartPoint='0,0' EndPoint='0,1'>$s</LinearGradientBrush>"
}
function Shape($data, $fill, $stroke = '#474B51', $width = 1.5, $transform = '') {
    $t = if ($transform) { "<Path.RenderTransform>$transform</Path.RenderTransform>" }
    "<Path Data='$data' Fill='$fill' Stroke='$stroke' StrokeThickness='$width' StrokeLineJoin='Round' StrokeStartLineCap='Round' StrokeEndLineCap='Round'>$t</Path>"
}
function Circle($x, $y, $r, $fill, $stroke = '#474B51', $width = 1.5) {
    Shape "M$($x - $r),$y a$r,$r 0 1 0 $(2 * $r),0 a$r,$r 0 1 0 -$(2 * $r),0 Z" $fill $stroke $width
}
function Text($x, $y, $size, $text) {
    "<TextBlock Canvas.Left='$($x - 60)' Canvas.Top='$($y - $size * 0.6)' Width='120' TextAlignment='Center' FontFamily='Bahnschrift' FontSize='$size' Foreground='#A4AAB0'>$text</TextBlock>"
}
$mirror = "<MatrixTransform Matrix='-1,0,0,1,1000,0'/>"
function Turn($angle) { "<RotateTransform Angle='$angle' CenterX='235' CenterY='265'/>" }

$body = 'M500,146 L336,146 C310,130 208,128 184,164 C138,240 82,420 86,506 C89,574 152,602 198,560 C236,524 252,470 296,452 C318,474 346,484 372,482 C408,480 432,460 444,434 L556,434 C568,460 592,480 628,482 C654,484 682,474 704,452 C748,470 764,524 802,560 C848,602 911,574 914,506 C918,420 862,240 816,164 C792,128 690,130 664,146 Z'
$trigger = 'M196,98 C196,54 212,36 250,36 C288,36 304,54 304,98 Z'
$bumper = 'M184,146 C188,114 208,104 250,104 C292,104 312,114 316,146 Z'
$arm = 'M215,200 Q215,194 221,194 L249,194 Q255,194 255,200 L255,234 L235,256 L215,234 Z'

$solid = @(
    foreach ($t in '', $mirror) {
        Shape $trigger '{StaticResource trigger}' '#0F1012' 1.5 $t
        Shape $bumper '{StaticResource bumper}' '#121315' 1.5 $t
    }
    Shape $body '{StaticResource body}' '#4D5157'
)
$detail = @(
    Shape 'M336,148 C310,132 210,130 186,166 M664,148 C690,132 790,130 814,166' 'Transparent' '#8C6A6F76'
    Shape 'M384,147 H616 V280 Q616,296 600,296 H400 Q384,296 384,280 Z' '{StaticResource pad}' '#484C52'
    Circle 235 265 80 '#202226' '#34373C'
    Circle 765 265 80 '#202226' '#34373C'
    foreach ($a in 0, 90, 180, 270) {
        Shape $arm '{StaticResource key}' '#474B51' 1.5 (Turn $a)
        Shape 'M235,204 L242,215 L228,215 Z' '#8D939A' 'Transparent' 0 (Turn $a)
    }
    foreach ($c in @(765, 214), @(816, 265), @(765, 316), @(714, 265)) { Circle $c[0] $c[1] 25 '{StaticResource key}' }
    Shape 'M765,203 L776,222 L754,222 Z' 'Transparent' '#C9CDD1' 2.5
    Circle 816 265 11 'Transparent' '#C9CDD1' 2.5
    Shape 'M756,307 L774,325 M774,307 L756,325' 'Transparent' '#C9CDD1' 2.5
    Shape 'M704,255 H724 V275 H704 Z' 'Transparent' '#C9CDD1' 2.5
    foreach ($x in 345, 639) { Shape "M$x,184 a8,8 0 0 1 16,0 v20 a8,8 0 0 1 -16,0 Z" '{StaticResource key}' }
    Circle 500 394 19 '{StaticResource key}'
    foreach ($x in 372, 628) {
        Circle $x 396 70 '#17181B' '#43474D'
        Circle $x 396 52 '{StaticResource cap}' '#0D0E0F'
        Circle $x 396 38 '#1E2023' '#33363B'
    }
    foreach ($x in 464, 482, 500, 518, 536) { Circle $x 330 3.5 '#0E0F10' 'Transparent' 0 }
    Text 250 70 19 'L2'; Text 750 70 19 'R2'; Text 250 125 19 'L1'; Text 750 125 19 'R1'
    Text 372 396 19 'L3'; Text 628 396 19 'R3'; Text 500 394 12 'PS'
    Text 353 165 9.5 'SHARE'; Text 647 165 9.5 'OPTIONS'
)

$xaml = @"
<Canvas xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Width='1000' Height='620'>
  <Canvas.Resources>
    $(Fade body ([ordered]@{ '0' = '#3A3D42'; '.45' = '#2A2C30'; '1' = '#1B1D20' }))
    $(Fade pad ([ordered]@{ '0' = '#25272B'; '1' = '#1D1F22' }))
    $(Fade trigger ([ordered]@{ '0' = '#2B2D31'; '1' = '#17181B' }))
    $(Fade bumper ([ordered]@{ '0' = '#4A4E54'; '1' = '#2B2D31' }))
    $(Fade key ([ordered]@{ '0' = '#1F2124'; '1' = '#131416' }))
    $(Fade cap ([ordered]@{ '0' = '#3B3E43'; '1' = '#1D1F22' }))
  </Canvas.Resources>
  <Canvas Width='1000' Height='620'>
    <Canvas.Effect><DropShadowEffect BlurRadius='34' ShadowDepth='12' Direction='270' Opacity='.32' Color='#14171A'/></Canvas.Effect>
    $solid
  </Canvas>
  $detail
</Canvas>
"@

$scale = 2
$canvas = [Windows.Markup.XamlReader]::Parse($xaml)
$size = [Windows.Size]::new(1000, 620)
$canvas.Measure($size)
$canvas.Arrange([Windows.Rect]::new($size))
$canvas.UpdateLayout()
$image = [Windows.Media.Imaging.RenderTargetBitmap]::new(1000 * $scale, 620 * $scale, 96 * $scale, 96 * $scale, [Windows.Media.PixelFormats]::Pbgra32)
$image.Render($canvas)
$encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($image))
$file = [IO.File]::Create("$PSScriptRoot\controller.png")
$encoder.Save($file)
$file.Dispose()
