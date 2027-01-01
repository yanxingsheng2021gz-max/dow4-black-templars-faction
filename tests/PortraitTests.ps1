param([string]$Plugins,[string]$Manifest)
$ErrorActionPreference='Stop'
$project=[IO.Path]::GetFullPath("$PSScriptRoot\..\..\..")
$proof="$project\outputs\V1.0-UI-Preview"
if($Plugins){
    $pack="$Plugins\DoW4.ModKit.Packs\BlackTemplars"
    $icons="$Plugins\BlackTemplars\Assets\Icons"
}else{
    $pack="$PSScriptRoot\..\Content"
    $icons="$pack\Icons"
}
if(!$Manifest){$Manifest="$pack\blacktemplars.modkit.json"}
elseif($Plugins){throw 'An installed pack must be verified against its own manifest'}
$doc=Get-Content -Raw -LiteralPath $Manifest | ConvertFrom-Json -Depth 64
$faction=@($doc.ops.Where({$_.op -ceq 'addFaction' -and $_.id -ceq 'blacktemplars'}))
if($faction[0].icon -cne 'blacktemplars-icon.png' -or
   (Get-FileHash -LiteralPath "$pack\blacktemplars-icon.png").Hash -cne '9DD824BD5D9BE109F6625575CB0473857447F7A8D97B64E32EBA02E151AEEAC9'){
    throw 'Wrong Black Templars lobby emblem or asset mapping'
}
Add-Type -AssemblyName System.Drawing
$emblem=[Drawing.Bitmap]::new("$pack\blacktemplars-icon.png")
try {
    if($emblem.Width -ne 512 -or $emblem.Height -ne 512){throw 'Expected a square 512px emblem'}
    foreach($point in @(@(0,0),@(511,511),@(256,94),@(94,256),@(420,256),@(256,420),@(180,180))){
        if($emblem.GetPixel($point[0],$point[1]).A -ne 0){throw 'Unexpected backdrop or filled notch'}
    }
    foreach($point in @(@(220,220),@(291,291),@(160,94),@(417,160),@(351,417),@(94,351))){
        if($emblem.GetPixel($point[0],$point[1]).A -ne 255){throw 'Broken cross core or arm'}
    }
    if($emblem.GetPixel(256,124).R -le $emblem.GetPixel(256,387).R){throw 'Inverted silver shading'}
}finally{$emblem.Dispose()}
'Faction: verified the 512x512 transparent silver cross for slot 9.'
if($faction.Count -ne 1 -or $faction[0].heroes.Count -ne 1 -or $faction[0].heroes[0] -cne 'unit_bt_helbrecht'){throw 'Expected exactly one lobby leader'}
$rows=@($doc.ops.Where({$_.op -ceq 'setUnitAppearance'}))
$sidegrades=@('unit_bt_redemptor','unit_bt_gladiator','unit_bt_repulsor','unit_bt_terminator')
$units=@($doc.ops.Where({$_.op -ceq 'cloneUnit'}).unit | Where-Object { $_ -cnotin $sidegrades })
if($rows.Count -ne 9 -or $units.Count -ne 9 -or
  ($doc.requires -cnotcontains 'setUnitAppearance') -or (Compare-Object $rows.unit $units -CaseSensitive)){throw 'Private appearance declarations'}
$heroes=@('unit_bt_helbrecht','unit_bt_grimaldus','unit_bt_castellan')
$ids=$heroes+@('unit_bt_champion','unit_bt_crusaders','unit_bt_brethren')
$known=@{}
foreach($ref in Get-ChildItem -LiteralPath "$project\docs\stars-handoff\bt-reference" -File -Recurse){
    $known[(Get-FileHash -LiteralPath $ref.FullName).Hash]=$true
}
$inputCount=$known.Count
function Verify([string]$asset,[string]$approved){
    $sha=(Get-FileHash -LiteralPath $asset).Hash
    if($known.Contains($sha) -or $sha -cne (Get-FileHash -LiteralPath $approved).Hash){throw "Unapproved or duplicate art $asset"}
    $known[$sha]=$true
    $bytes=[IO.File]::ReadAllBytes($asset)
    if($bytes[24] -ne 8 -or $bytes[25] -ne 6 -or [Convert]::ToHexString($bytes,$bytes.Length-12,12) -cne '0000000049454E44AE426082'){throw 'Invalid PNG'}
}
Add-Type -AssemblyName System.Drawing
Add-Type -Path "$PSScriptRoot\PortraitTests.cs" -ReferencedAssemblies @('System.Drawing.Common','System.Drawing.Primitives','System.Runtime','System.Private.Windows.Core','System.Private.Windows.GdiPlus','System.ComponentModel.Primitives')
foreach($row in $rows){
    $base=$row.unit -creplace '^unit_bt_t[23]_','unit_bt_'
    if($base -cnotin $ids -or $row.unit -cin $heroes -or $row.portrait -cne "portraits/$base.png" -or
       ($row.PSObject.Properties.Name -join ',') -cne 'op,unit,portrait'){throw 'Bad mapping or extra visual change'}
}
foreach($id in $ids){
    $full="$pack\portraits\$id.png"
    $face="$proof\square\$id.png"
    Verify $full "$proof\portrait\$id.png"
    if($id -ceq 'unit_bt_helbrecht'){
        $head="$icons\$id.png"
        $hash=(Get-FileHash -LiteralPath $head).Hash
        if($hash -cne 'D88FA7D2C2E095E6FFFC6368C3231C8CE5C4423EAD42F370A00C0369EB3D24D0' -or $known.Contains($hash)){
            throw 'Unexpected Helbrecht lobby headshot'
        }
        $image=[System.Drawing.Bitmap]::new($head)
        try{
            if($image.Width -ne 384 -or $image.Height -ne 333 -or $image.PixelFormat.ToString() -cne 'Format32bppArgb'){throw 'Lobby source size or format'}
        }finally{$image.Dispose()}
        $known[$hash]=$true
        'Lobby only: user-supplied Helbrecht 384x333 RGBA; centered 333x333 source region at 25,0.'
    }elseif($id -cin $heroes){Verify "$icons\$id.png" $face}
    $diff=[CardPixels]::Verify($full,$face)
    "Card $id : 496x824 / 512x512 approved; native 124x206, top-square mean delta $diff / 255."
}
if($known.Count -ne $inputCount+9){throw 'Wrong total'}
'PASS: 9 portrait declarations, 6 unique full images, 3 lobby faces; no structure, scale or material overrides.'
