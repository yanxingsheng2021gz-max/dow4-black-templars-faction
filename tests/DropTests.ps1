param([string]$Game='D:\Steam\steamapps\common\DawnOfWar4\DawnOfWar4',[string]$Package='')
$ErrorActionPreference='Stop'
$src=[IO.Path]::GetFullPath("$PSScriptRoot\..")
$root=[IO.Path]::GetFullPath("$PSScriptRoot\..\..\verify5\scratch\drop-$([guid]::NewGuid().ToString('N'))")
$plugin="$root\BepInEx\plugins\BlackTemplars"
if($Package){
    [IO.Compression.ZipFile]::ExtractToDirectory($Package,$root)
    if(@(Get-ChildItem "$plugin\Assets\Regalia" -Recurse -Filter 'part.json').Count -ne 4){throw 'Missing drop-in manifest'}
}else{
    [void][IO.Directory]::CreateDirectory($plugin)
    Copy-Item -LiteralPath "$src\bin\BlackTemplars.dll","$src\lib\SharpGLTF.Core.dll" -Destination $plugin
}
Add-Type -Path "$PSScriptRoot\DropTests.cs"
$ctx=[PartContext]::new("$Game\BepInEx",$plugin)
try{$ctx.Run([IO.Path]::GetFullPath("$src\..\verify5\fixtures"))}finally{$ctx.Unload()}
