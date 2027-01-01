$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$size=256
$out="$PSScriptRoot\Content"
[void][IO.Directory]::CreateDirectory($out)
$big=[Drawing.Bitmap]::new(1024,1024)
$canvas=[Drawing.Graphics]::FromImage($big)
$canvas.ScaleTransform(4,4)
$canvas.SmoothingMode='AntiAlias'
function Brush($hex){ [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml("#$hex")) }
function Poly($hex,[int[]]$xy) {
    $p=for($i=0;$i -lt $xy.Length;$i+=2){ [Drawing.Point]::new($xy[$i],$xy[$i+1]) }
    $b=Brush $hex
    try{$canvas.FillPolygon($b,[Drawing.Point[]]$p)}finally{$b.Dispose()}
}
function Dot($x,$y,$r,$hex){
    $b=Brush $hex
    try{$canvas.FillEllipse($b,($x-$r),($y-$r),(2*$r),(2*$r))}finally{$b.Dispose()}
}
function Shield($inset,$color) {
    $path=[Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddLines([Drawing.Point[]]@([Drawing.Point]::new(128,5+$inset),[Drawing.Point]::new(235-$inset,34+$inset)))
    $path.AddBezier(235-$inset,34+$inset,233-$inset,158,219-$inset,209,128,251-$inset)
    $path.AddBezier(128,251-$inset,37+$inset,209,23+$inset,158,21+$inset,34+$inset)
    $path.CloseFigure()
    $b=Brush $color
    try{$canvas.FillPath($b,$path)}finally{$b.Dispose();$path.Dispose()}
}
try{
    Shield 0 '100E0E'
    Shield 4 'ECD090'
    Shield 7 '825222'
    Shield 11 '1B1D20'
    Shield 16 'A12218'
    Shield 20 '451715'
    Shield 23 'E6E0D2'
    Poly 'C7C1B3' @(128,29,210,58,207,99,199,139,188,166,174,186,154,205,128,222)
    foreach($a in 0,90,180,270){
        $state=$canvas.Save()
        $canvas.TranslateTransform(128,120)
        $canvas.RotateTransform($a)
        Poly '111317' @(-12,0,-37,-69,0,-59,37,-69,12,0)
        Poly '313338' @(-31,-63,0,-55,0,-48,-16,-15)
        $canvas.Restore($state)
    }
    Poly '111317' @(96,120,128,88,160,120,128,152)
    Poly 'A77632' @(128,90,150,120,128,150,106,120)
    Poly '221915' @(128,97,144,120,128,143,112,120)
    Poly 'B13722' @(128,104,138,120,128,136,118,120)
    Poly 'FD9367' @(128,104,128,120,118,120)
    foreach($point in @(@(128,19),@(34,44),@(222,44),@(44,126),@(212,126),@(72,192),@(184,192),@(128,236))){
        Dot $point[0] $point[1] 4 '1C1714'
        Dot $point[0] $point[1] 2.5 'DBA75C'
    }
    $small=[Drawing.Bitmap]::new($size,$size)
    $g=[Drawing.Graphics]::FromImage($small)
    try{
        $g.InterpolationMode='HighQualityBicubic'
        $g.DrawImage($big,0,0,$size,$size)
        $small.Save("$out\blacktemplars-icon.png",[Drawing.Imaging.ImageFormat]::Png)
    }finally{$g.Dispose();$small.Dispose()}
}finally{$canvas.Dispose();$big.Dispose()}
