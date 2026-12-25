# Pixel grid for the table, written at native resolution. No game textures needed.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$destination = Join-Path $PSScriptRoot '../src/StardewHoldem.Mod/assets'
$canvas = [Drawing.Bitmap]::new(80,48)
function Paint-Pixels([int]$x,[int]$y,[int]$w,[int]$h,[string]$rgb) {
    $color=[Drawing.ColorTranslator]::FromHtml("#$rgb")
    for($v=$y;$v -lt $y+$h;$v++){ for($u=$x;$u -lt $x+$w;$u++){ $canvas.SetPixel($u,$v,$color) } }
}
function Paint-Rail([int]$y,[int]$offset,[string]$color) {
    $r= @(10,7,5,4,3,2,2,1,1,0,0,0,0,0,0,1,1,2,2,3,4,5,7,10)
    for($i=0;$i -lt $r.Length;$i++){
        $x=$offset+$r[$i]
        Paint-Pixels $x ($y+$i) (80-2*$x) 1 $color
    }
}
foreach($x in 9,61) {
    Paint-Pixels $x 30 10 17 '341a29'
    Paint-Pixels ($x+1) 36 7 10 '793728'
    Paint-Pixels ($x+2) 38 2 7 'c46b36'
    Paint-Pixels ($x-1) 44 12 3 '381e26'
    Paint-Pixels $x 44 10 2 'ad5831'
    Paint-Pixels ($x+1) 44 6 1 'f9aa53'
}
Paint-Pixels 22 34 36 7 '361b29'
Paint-Pixels 24 37 32 3 '793829'
foreach($i in 17,16,15,14,13,12,11,10) { Paint-Rail $i 1 '36182a' }
Paint-Rail 15 2 '77332a'
Paint-Rail 13 2 'ac542c'
Paint-Rail 11 2 '723024'
Paint-Rail 9 1 '371827'
Paint-Rail 8 1 '371827'
Paint-Rail 9 2 'e8893f'
Paint-Rail 7 2 '422032'
Paint-Rail 8 3 'ffbe61'
Paint-Rail 9 4 'aa4a2b'
Paint-Rail 8 5 '7c3428'
Paint-Rail 9 6 '412133'
for($y=11;$y -le 29;$y++) {
    $d=[Math]::Abs($y-20)
    $x=8+@(0,0,0,0,1,2,3,4,6,9)[$d]
    Paint-Pixels $x $y (80-2*$x) 1 'e9b956'
    Paint-Pixels ($x+1) $y (78-2*$x) 1 '143438'
    if($d -lt 9){ Paint-Pixels ($x+2) $y (76-2*$x) 1 '175443' }
    if($d -lt 8){ Paint-Pixels ($x+3) $y (74-2*$x) 1 '28765b' }
}
foreach($x in 13,23,33,45,55,65) {
    Paint-Pixels $x 32 2 1 'ffda80'
    Paint-Pixels $x 35 2 2 '733224'
    Paint-Pixels $x 35 1 1 'f9b055'
}
Paint-Pixels 31 36 18 4 '482334'
Paint-Pixels 32 36 16 3 'b95a31'
Paint-Pixels 35 37 10 1 'f6ac49'
Paint-Pixels 39 36 2 3 'ffe489'
foreach ($x in 26,32,38,44,50) {
    Paint-Pixels $x 17 6 9 '173b3a'
    Paint-Pixels $x 16 5 8 '633134'
    Paint-Pixels $x 16 5 7 'ffe3b1'
    Paint-Pixels ($x+1) 16 4 6 'fff4d8'
    $ink=if($x -in 32,44){'d43839'}else{'362433'}
    Paint-Pixels ($x+2) 18 1 3 $ink
    Paint-Pixels ($x+1) 19 3 1 $ink
}
foreach($p in @(@(15,21,'e04435'),@(20,19,'568ecc'),@(17,24,'f0ae38'),@(58,19,'e04435'),@(62,22,'568ecc'),@(57,24,'ffa83e'))) {
    $x=$p[0]; $y=$p[1]
    Paint-Pixels ($x-1) ($y-2) 7 5 '352231'
    Paint-Pixels $x ($y-3) 5 5 $p[2]
    Paint-Pixels $x $y 5 1 '6b3132'
    Paint-Pixels ($x+1) ($y-3) 3 1 'ffeeb9'
    Paint-Pixels $x ($y-1) 1 1 'fff1c6'
    Paint-Pixels ($x+4) ($y-1) 1 1 'fff1c6'
}
$canvas.Save((Join-Path $destination 'Felt.png'),[Drawing.Imaging.ImageFormat]::Png)
$canvas.Dispose()
# One shared 13px grid for face cards, seat miniatures, backs and the hand log.
# Preserve the gaps between the club's three lobes even at 1x scale.
$size=13
$canvas=[Drawing.Bitmap]::new((4*$size),$size)
$shapes=@(
'......#......
.....###.....
....#####....
...#######...
..#########..
.###########.
#############
#############
.###########.
..###.#.###..
......#......
.....###.....
....#####....'
'.###.....###.
#####...#####
######.######
#############
#############
#############
.###########.
..#########..
...#######...
....#####....
.....###.....
......#......
.............'
'......#......
.....###.....
....#####....
...#######...
..#########..
.###########.
#############
.###########.
..#########..
...#######...
....#####....
.....###.....
......#......'
'.....###.....
....#####....
....#####....
....#####....
.....###.....
.###..#..###.
#####.#.#####
#############
#####.#.#####
.###..#..###.
......#......
.....###.....
....#####....'
)
for($s=0;$s -lt 4;$s++){
    $pixels=$shapes[$s] -replace '\s',''
    if($pixels.Length -ne $size*$size){throw 'Invalid suit pattern'}
    for($i=0;$i -lt $pixels.Length;$i++){
        if($pixels[$i] -eq '#'){Paint-Pixels ($s*$size+$i%$size) ([Math]::Floor($i/$size)) 1 1 'ffffff'}
    }
}
$canvas.Save((Join-Path $destination 'Suits.png'),[Drawing.Imaging.ImageFormat]::Png)
$canvas.Dispose()
