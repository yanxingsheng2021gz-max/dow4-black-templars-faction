$ErrorActionPreference='Stop'
$src="$PSScriptRoot\..\src"
$path=[IO.Path]::GetFullPath("$PSScriptRoot\..\..\verify5")
$isolated=[IO.Directory]::CreateDirectory("$path\regalia").FullName
$root=Join-Path $isolated ([guid]::NewGuid().ToString('N'))
$plugin=Join-Path $root 'BlackTemplars'
$reader=[IO.Path]::GetFullPath("$src\..\lib\SharpGLTF.Core.dll")
if((Get-FileHash -LiteralPath $reader).Hash -cne 'C3B5E48F57D237D013FB4601671D90D9D4948EAEDDA23AAC3AB9ADEA4A16F3BC'){throw 'Wrong GLB parser'}
$cs=@("VisualHost.cs","VisualCases.cs","VisualTriad.cs","VisualRecovery.cs")|ForEach-Object {"$PSScriptRoot\$_"}
$cs+=@('Regalia','RegaliaLookup','RegaliaPaint','RegaliaRig','Equipment','RosterRules','Triad','PartSpec','PartData','Palette','Parts','GlbReader','Integrity')|ForEach-Object {"$src\$_.cs"}
$ref=@(Get-ChildItem -LiteralPath "$PSHOME\ref" -Filter '*.dll' -File | ForEach-Object FullName)
# The test host is pwsh (.NET 8+); the pinned reader targets the game's .NET 6 runtime.
Add-Type -Path $cs -CompilerOptions '/nullable:enable','/nowarn:1701' -ReferencedAssemblies ($ref+$reader)
[void][IO.Directory]::CreateDirectory($plugin)
try{
    "V1.0 native paint, lease, external rig, private cuts and PBR: $([BlackTemplars.VisualCases]::Run($root)) checks (production code with simulated Unity host)."
    # Bind the verified parser from its stable path rather than locking an ephemeral copy.
    [void][Runtime.Loader.AssemblyLoadContext]::Default.LoadFromAssemblyPath($reader)
    Copy-Item -LiteralPath $reader -Destination $plugin
    [BlackTemplars.VisualCases]::Triad("$path\fixtures","$src\..\Content\blacktemplars.modkit.json")
    [BlackTemplars.PaintRecovery]::Run("$src\..\Content\blacktemplars.modkit.json")
}finally{
    $trial=(Resolve-Path -LiteralPath $root).ProviderPath
    if($trial -cne $root -or [IO.Path]::GetDirectoryName($trial) -cne $isolated -or
       [IO.Path]::GetFileName($trial) -cnotmatch '^[0-9a-f]{32}$' -or
       (Get-Item -LiteralPath $trial).Attributes -band [IO.FileAttributes]::ReparsePoint){
        throw 'Unexpected test cleanup target'
    }
    Remove-Item -LiteralPath $trial -Recurse -Force
}
