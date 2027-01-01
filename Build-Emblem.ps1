using namespace System.Drawing
using namespace System.Drawing.Drawing2D
param([string]$Dest="$PSScriptRoot\Content\blacktemplars-icon.png",
      [string]$Preview)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing

# One continuous path prevents seams between arms. Four matching V notches,
# a 14-unit core and 36-unit flared ends in a 60-unit square.
$outline=[PointF[]]@(
    [PointF]::new(-18,-30), [PointF]::new(0,-23), [PointF]::new(18,-30), [PointF]::new(7,-7),
    [PointF]::new(30,-18), [PointF]::new(23,0), [PointF]::new(30,18), [PointF]::new(7,7),
    [PointF]::new(18,30), [PointF]::new(0,23), [PointF]::new(-18,30), [PointF]::new(-7,7),
    [PointF]::new(-30,18), [PointF]::new(-23,0), [PointF]::new(-30,-18), [PointF]::new(-7,-7)
)
$canvas=[Bitmap]::new(2048,2048)
$g=[Graphics]::FromImage($canvas)
$fill=[LinearGradientBrush]::new([Point]::new(0,-30),[Point]::new(0,30),
    [Color]::FromArgb(242,242,239),[Color]::FromArgb(178,181,186))
try {
    $g.SmoothingMode=[SmoothingMode]::AntiAlias
    $g.TranslateTransform(1024,1024)
    $g.ScaleTransform((1424/60),(1424/60))
    $g.FillPolygon($fill,$outline)
    function Render([string]$Path,[int]$Width,[int]$Height,[int[]]$Sizes){
        $bmp=[Bitmap]::new($Width,$Height)
        $ctx=[Graphics]::FromImage($bmp)
        try {
            if ($Sizes.Length -gt 1){$ctx.Clear([Color]::FromArgb(25,26,29))}
            $ctx.InterpolationMode=[InterpolationMode]::HighQualityBicubic
            $x=0
            foreach($size in $Sizes){
                $ctx.DrawImage($canvas,$x,[int](($Height-$size)/2),$size,$size)
                $x+=$size+12
            }
            $bmp.Save([IO.Path]::GetFullPath($Path),[Imaging.ImageFormat]::Png)
        }finally{$ctx.Dispose();$bmp.Dispose()}
    }
    Render $Dest 512 512 @(512)
    if($Preview){Render $Preview 388 176 @(176,74,53,32)}
}finally{$fill.Dispose();$g.Dispose();$canvas.Dispose()}
