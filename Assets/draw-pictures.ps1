# Draws the four controller pictures and icon.ico. Run it again after changing the artwork.
# Uses the same 1000 x 620 grid as ControllerMap.cs, so keep the two in step.
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase

function Fade($name, $stops) {
    $s = foreach ($k in $stops.Keys) { "<GradientStop Offset='$k' Color='$($stops[$k])'/>" }
    "<LinearGradientBrush x:Key='$name' StartPoint='0,0' EndPoint='0,1'>$s</LinearGradientBrush>"
}
function Shape($data, $fill, $stroke = 'Transparent', $width = 1.5, $transform = '') {
    $t = if ($transform) { "<Path.RenderTransform>$transform</Path.RenderTransform>" }
    "<Path Data='$data' Fill='$fill' Stroke='$stroke' StrokeThickness='$width' StrokeLineJoin='Round' StrokeStartLineCap='Round' StrokeEndLineCap='Round'>$t</Path>"
}
function Circle($x, $y, $r, $fill, $stroke = 'Transparent', $width = 1.5) {
    Shape "M$($x - $r),$y a$r,$r 0 1 0 $(2 * $r),0 a$r,$r 0 1 0 -$(2 * $r),0 Z" $fill $stroke $width
}
function Text($x, $y, $size, $text, $color, $weight = 'SemiBold') {
    "<TextBlock Canvas.Left='$($x - 60)' Canvas.Top='$($y - $size * 0.6)' Width='120' TextAlignment='Center' FontFamily='Bahnschrift' FontWeight='$weight' FontSize='$size' Foreground='$color'>$text</TextBlock>"
}
$mirror = "<MatrixTransform Matrix='-1,0,0,1,1000,0'/>"
function Turn($angle, $x, $y) {
    "<TransformGroup><RotateTransform Angle='$angle' CenterX='235' CenterY='265'/><ScaleTransform ScaleX='.85' ScaleY='.85' CenterX='235' CenterY='265'/><TranslateTransform X='$($x - 235)' Y='$($y - 265)'/></TransformGroup>"
}

# A closed outline from its left half: a start at the top middle, then curves down to the bottom middle.
function Symmetric($start, $curves) {
    $points = @(, $start)
    foreach ($c in $curves) { $points += , @($c[0], $c[1]); $points += , @($c[2], $c[3]); $points += , @($c[4], $c[5]) }
    $path = "M$($start -join ',') C"
    for ($i = 1; $i -lt $points.Count; $i++) { $path += " $($points[$i] -join ',')" }
    for ($i = $points.Count - 2; $i -ge 0; $i--) { $path += " $(1000 - $points[$i][0]),$($points[$i][1])" }
    "$path Z"
}

$trigger = 'M186,132 C182,86 196,56 236,51 C278,47 304,62 309,92 L313,126 Z'
$bumper = 'M194,166 C178,132 202,106 240,102 C290,97 330,106 348,132 L352,160 Z'
$arm = 'M212,199 Q212,191 220,191 L250,191 Q258,191 258,199 L258,232 L235,256 L212,232 Z'
$arrow = 'M235,203 L243,215 L227,215 Z'

$bodies = @{
    ps4 = Symmetric @(500, 146) @(@(450, 146, 400, 146, 352, 146), @(318, 127, 232, 124, 196, 152), @(150, 196, 92, 390, 84, 492),
        @(78, 574, 148, 606, 196, 566), @(236, 530, 250, 474, 292, 456), @(312, 476, 344, 486, 372, 484), @(408, 482, 432, 464, 446, 440), @(464, 440, 482, 440, 500, 440))
    ps5 = Symmetric @(500, 140) @(@(450, 140, 410, 140, 366, 141), @(320, 124, 232, 122, 196, 150), @(146, 196, 76, 380, 68, 500),
        @(64, 590, 136, 612, 186, 572), @(232, 532, 262, 486, 322, 478), @(380, 472, 440, 472, 500, 472))
    xbox = Symmetric @(500, 136) @(@(440, 136, 400, 137, 356, 142), @(316, 124, 236, 122, 200, 150), @(156, 200, 86, 380, 76, 496),
        @(70, 582, 140, 608, 190, 568), @(240, 526, 268, 486, 330, 478), @(380, 472, 440, 472, 500, 472))
    standard = Symmetric @(500, 154) @(@(450, 154, 404, 152, 356, 150), @(316, 130, 234, 127, 198, 155), @(150, 204, 96, 380, 88, 484),
        @(82, 572, 148, 606, 198, 566), @(240, 530, 262, 480, 318, 472), @(380, 466, 440, 466, 500, 466))
}

# The parts under the shadow: triggers behind bumpers behind the body.
function Solid($kind) {
    foreach ($t in '', $mirror) {
        Shape $trigger '{StaticResource trigger}' '#0C0D0F' 1.5 $t
        Shape $bumper '{StaticResource bumper}' '#0C0D0F' 1.5 $t
    }
    Shape $bodies[$kind] '{StaticResource body}'
    Shape $bodies[$kind] 'Transparent' '{StaticResource rim}' 2.5
}
function Labels($two, $one) {
    foreach ($s in @(248, 'L'), @(752, 'R')) {
        Text $s[0] 78 19 ($two -replace 'x', $s[1]) '#C4C9CE'
        Text $s[0] 118 17 ($one -replace 'x', $s[1]) '{StaticResource bumperText}'
    }
}
function Dpad($x, $y, $well) {
    Circle $x $y 74 $well
    foreach ($a in 0, 90, 180, 270) {
        Shape $arm '{StaticResource key}' '{StaticResource edge}' 1.5 (Turn $a $x $y)
        Shape $arrow '{StaticResource sign}' 'Transparent' 0 (Turn $a $x $y)
    }
}
function Stick($x, $y, $label, $ring = '{StaticResource edge}') {
    Circle $x $y 66 '#101114' $ring 2
    Circle $x $y 52 '{StaticResource cap}' '#08090A'
    Circle $x $y 37 '{StaticResource dish}' '#3A3E44'
    Text $x $y 17 $label '#B4BAC0'
}
function Face($x, $y, $well) {
    Circle $x $y 82 $well
    foreach ($p in @(0, -51), @(51, 0), @(0, 51), @(-51, 0)) { Circle ($x + $p[0]) ($y + $p[1]) 25 '{StaticResource key}' '{StaticResource edge}' }
}
function PlayStationSigns($x, $y, $triangle, $circle, $cross, $square) {
    Shape "M$x,$($y - 63) L$($x + 11.5),$($y - 43) L$($x - 11.5),$($y - 43) Z" 'Transparent' $triangle 2.6
    Circle ($x + 51) $y 11 'Transparent' $circle 2.6
    Shape "M$($x - 9),$($y + 42) l18,18 M$($x + 9),$($y + 42) l-18,18" 'Transparent' $cross 2.6
    Shape "M$($x - 61),$($y - 10) h20 v20 h-20 Z" 'Transparent' $square 2.6
}
function Pill($x, $y) { Shape "M$($x - 8),$($y - 10) a8,8 0 0 1 16,0 v20 a8,8 0 0 1 -16,0 Z" '{StaticResource key}' '{StaticResource edge}' }
function Touchpad($data) { Shape $data '{StaticResource pad}' '{StaticResource edge}' }

$ps4 = @(
    Labels 'x2' 'x1'
    Touchpad 'M384,147 H616 V280 Q616,296 600,296 H400 Q384,296 384,280 Z'
    Dpad 235 265 '#1C1E21'
    Face 765 265 '#1C1E21'
    PlayStationSigns 765 265 '#5CC2A0' '#EC6A6A' '#7DA7E8' '#DC8FC6'
    Pill 353 194; Pill 647 194
    Text 353 168 9.5 'SHARE' '#A9AFB5'; Text 647 168 9.5 'OPTIONS' '#A9AFB5'
    foreach ($x in 464, 482, 500, 518, 536) { Circle $x 330 3.5 '#0E0F10' }
    Circle 500 394 19 '{StaticResource key}' '{StaticResource edge}'
    Text 500 394 12 'PS' '#C4C9CE'
    Stick 372 396 'L3'; Stick 628 396 'R3'
)

$insert = Symmetric @(500, 288) @(@(470, 288, 430, 288, 398, 288), @(330, 292, 296, 336, 296, 392), @(296, 432, 306, 462, 324, 477), @(380, 471, 440, 471, 500, 471))
$ps5 = @(
    Labels 'x2' 'x1'
    Shape $insert '#17181B'
    Shape 'M371,142 C373,200 380,262 398,288' 'Transparent' '#5B8DEF' 3
    Shape 'M371,142 C373,200 380,262 398,288' 'Transparent' '#5B8DEF' 3 $mirror
    Touchpad 'M376,141 H624 C622,200 616,250 606,274 Q602,284 590,284 H410 Q398,284 394,274 C384,250 378,200 376,141 Z'
    Dpad 232 262 '#00FFFFFF'
    Face 768 262 '#00FFFFFF'
    PlayStationSigns 768 262 '#7B828A' '#7B828A' '#7B828A' '#7B828A'
    Pill 340 186; Pill 660 186
    Text 340 161 9.5 'CREATE' '#5E656C'; Text 660 161 9.5 'OPTIONS' '#5E656C'
    foreach ($x in 476, 492, 508, 524) { Circle $x 318 3 '#060708' }
    Circle 500 384 19 '#2B2E33' '#4B5057'
    Text 500 384 12 'PS' '#DDE1E5'
    Stick 384 392 'L3' '#3A3E44'; Stick 616 392 'R3' '#3A3E44'
)

$xbox = @(
    Labels 'xT' 'xB'
    Dpad 388 385 '#D3D7DB'
    Face 738 245 '#00FFFFFF'
    Text 738 194 25 'Y' '#F2C94C' 'Bold'; Text 789 245 25 'B' '#F0605D' 'Bold'
    Text 738 296 25 'A' '#6CC76A' 'Bold'; Text 687 245 25 'X' '#5B9BF0' 'Bold'
    Circle 500 192 25 '#17181B' '#8E959C' 2
    Text 500 192 10.5 'GUIDE' '#E6E9EC'
    foreach ($x in 446, 554) { Circle $x 245 15 '{StaticResource key}' '{StaticResource edge}' }
    Shape 'M440,239 h8 v8 h-8 Z M444,243 h8 v8 h-8 Z' 'Transparent' '#E1E4E7' 1.5
    Shape 'M548,240 h12 M548,245 h12 M548,250 h12' 'Transparent' '#E1E4E7' 1.5
    Text 446 219 9.5 'VIEW' '#5E656C'; Text 554 219 9.5 'MENU' '#5E656C'
    Stick 262 245 'LS'; Stick 612 385 'RS'
)

$standard = @(
    Labels 'x2' 'x1'
    Dpad 235 265 '#33373C'
    Face 765 265 '#33373C'
    foreach ($p in @(0, -51), @(51, 0), @(0, 51), @(-51, 0)) { Circle (765 + $p[0]) (265 + $p[1]) 6 '#D4D8DC' }
    foreach ($x in 440, 560) { Shape "M$($x - 14),238 h28 a8,8 0 0 1 0,16 h-28 a8,8 0 0 1 0,-16 Z" '{StaticResource key}' '{StaticResource edge}' }
    Text 440 220 9.5 'SELECT' '#D4D8DC'; Text 560 220 9.5 'START' '#D4D8DC'
    Circle 500 320 21 '{StaticResource key}' '{StaticResource edge}'
    Text 500 320 10 'HOME' '#D4D8DC'
    Stick 376 392 'L3'; Stick 624 392 'R3'
)

$darkKeys = [ordered]@{ '0' = '#2A2D31'; '1' = '#15171A' }
$themes = @{
    ps4 = @{ body = [ordered]@{ '0' = '#52565D'; '.5' = '#3A3D42'; '1' = '#25272B' }; rim = [ordered]@{ '0' = '#8A9098'; '.6' = '#4A4E54'; '1' = '#34373C' }
        bumper = [ordered]@{ '0' = '#4A4E55'; '1' = '#26282C' }; bumperText = '#D0D4D8'; pad = [ordered]@{ '0' = '#33363B'; '1' = '#292B2F' }; key = $darkKeys; edge = '#5A5F66'; sign = '#A4AAB1' }
    ps5 = @{ body = [ordered]@{ '0' = '#FBFBFC'; '.5' = '#E9EBED'; '1' = '#C6CACE' }; rim = [ordered]@{ '0' = '#FFFFFF'; '1' = '#AEB3B9' }
        bumper = [ordered]@{ '0' = '#F2F3F4'; '1' = '#C3C7CC' }; bumperText = '#4A5057'; pad = [ordered]@{ '0' = '#F7F8F9'; '1' = '#E1E4E7' }
        key = [ordered]@{ '0' = '#FFFFFF'; '1' = '#DEE1E4' }; edge = '#A9AFB6'; sign = '#7B828A' }
    xbox = @{ body = [ordered]@{ '0' = '#F4F5F6'; '.5' = '#E0E3E6'; '1' = '#B9BEC4' }; rim = [ordered]@{ '0' = '#FFFFFF'; '1' = '#9FA5AC' }
        bumper = [ordered]@{ '0' = '#E9EBED'; '1' = '#B8BDC3' }; bumperText = '#3E444A'; pad = $darkKeys; key = $darkKeys; edge = '#6A7078'; sign = '#C4C9CE' }
    standard = @{ body = [ordered]@{ '0' = '#838A92'; '.5' = '#697078'; '1' = '#4B5057' }; rim = [ordered]@{ '0' = '#B9BFC6'; '1' = '#5C6269' }
        bumper = [ordered]@{ '0' = '#6D747C'; '1' = '#3F444A' }; bumperText = '#ECEEF0'; pad = $darkKeys; key = $darkKeys; edge = '#6A7078'; sign = '#C4C9CE' }
}

function Render($xaml, $width, $height, $pixelWidth) {
    $canvas = [Windows.Markup.XamlReader]::Parse($xaml)
    $size = [Windows.Size]::new($width, $height)
    $canvas.Measure($size); $canvas.Arrange([Windows.Rect]::new($size)); $canvas.UpdateLayout()
    $scale = $pixelWidth / $width
    $image = [Windows.Media.Imaging.RenderTargetBitmap]::new($pixelWidth, [int]($height * $scale), 96 * $scale, 96 * $scale, [Windows.Media.PixelFormats]::Pbgra32)
    $image.Render($canvas)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($image))
    $memory = [IO.MemoryStream]::new()
    $encoder.Save($memory)
    , $memory.ToArray()
}
$spaces = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'"

function Save-Controller($kind, $detail) {
    $t = $themes[$kind]
    $xaml = @"
<Canvas $spaces Width='1000' Height='620'>
  <Canvas.Resources>
    $(foreach ($k in 'body', 'rim', 'bumper', 'pad', 'key') { Fade $k $t[$k] })
    $(foreach ($k in 'bumperText', 'edge', 'sign') { "<SolidColorBrush x:Key='$k' Color='$($t[$k])'/>" })
    $(Fade trigger ([ordered]@{ '0' = '#3A3D42'; '1' = '#1A1C1F' }))
    $(Fade cap ([ordered]@{ '0' = '#4A4E54'; '1' = '#1F2124' }))
    $(Fade dish ([ordered]@{ '0' = '#1B1D20'; '1' = '#2C2F33' }))
  </Canvas.Resources>
  <Canvas Width='1000' Height='620'>
    <Canvas.Effect><DropShadowEffect BlurRadius='30' ShadowDepth='10' Direction='270' Opacity='.45' Color='Black'/></Canvas.Effect>
    $(Solid $kind)
  </Canvas>
  $detail
</Canvas>
"@
    [IO.File]::WriteAllBytes("$PSScriptRoot\controller-$kind.png", (Render $xaml 1000 620 2000))
}

Save-Controller 'ps4' $ps4
Save-Controller 'ps5' $ps5
Save-Controller 'xbox' $xbox
Save-Controller 'standard' $standard

# The edges of both letters fall on whole pixels at every size that is a multiple of 16.
$icon = @"
<Canvas $spaces Width='64' Height='64'>
  <Rectangle Width='64' Height='64' RadiusX='11' RadiusY='11' Fill='#17181B'/>
  <Path Data='M28,16 H8 V48 H28' Stroke='#E5343D' StrokeThickness='8' StrokeLineJoin='Round'/>
  <Path Data='M40,12 V52 M56,12 V52 M40,32 H56' Stroke='White' StrokeThickness='8'/>
</Canvas>
"@
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$pictures = foreach ($s in $sizes) { , (Render $icon 64 64 $s) }
$file = [IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\icon.ico"))
$file.Write([uint16]0); $file.Write([uint16]1); $file.Write([uint16]$sizes.Count)
$at = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $file.Write([byte]($sizes[$i] % 256)); $file.Write([byte]($sizes[$i] % 256)); $file.Write([uint16]0)
    $file.Write([uint16]1); $file.Write([uint16]32); $file.Write([uint32]$pictures[$i].Length); $file.Write([uint32]$at)
    $at += $pictures[$i].Length
}
foreach ($p in $pictures) { $file.Write([byte[]]$p) }
$file.Dispose()
