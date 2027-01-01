param([string]$Game='D:\Steam\steamapps\common\DawnOfWar4\DawnOfWar4',
      [ValidateSet("All","Roster","Combat","Host")] [string]$Only='All',
      [switch]$CheckOnly)
$ErrorActionPreference='Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) {throw 'Use pwsh 7.4 or later'}
$refs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
$names=@{}
$glb="$PSScriptRoot\lib\SharpGLTF.Core.dll"
if((Get-FileHash -LiteralPath $glb).Hash -cne 'C3B5E48F57D237D013FB4601671D90D9D4948EAEDDA23AAC3AB9ADEA4A16F3BC'){throw 'Wrong SharpGLTF.Core 1.0.6 / net6.0'}
$refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($glb))
foreach($dir in 'dotnet','BepInEx\core','BepInEx\interop','BepInEx\plugins\DoW4.ModKit'){
    foreach($file in Get-ChildItem -LiteralPath "$Game\$dir" -Filter '*.dll' -File | Sort-Object Name){
        try{$name=[Reflection.AssemblyName]::GetAssemblyName($file.FullName).Name}
        catch [BadImageFormatException]{continue}
        if(!$names.ContainsKey($name)){
            $names[$name]=$file.FullName
            $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($file.FullName))
        }
    }
}
$parse=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp10)
$trees=[Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
function Source($path,$code){
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code,$parse,$path,[Text.Encoding]::UTF8))
}
$pack="$PSScriptRoot\Content\blacktemplars.modkit.json"
if($Only -eq 'All' -or (Test-Path -LiteralPath $pack)){
    $hash=(Get-FileHash -LiteralPath $pack).Hash
    Source 'Content.g.cs' ('[assembly:System.Reflection.AssemblyMetadata("BT.Content","{0}")]' -f $hash)
}
if($Only -in 'All','Host'){
    $thumb="$PSScriptRoot\Content\Icons\crusaders_wrath.png"
    if((Get-FileHash -LiteralPath $thumb).Hash -cne '22026DA070E10EB19F8603030C123390A9494353FE26D104968EA0D40F9A2EFE'){throw 'Wrong strategy thumbnail'}
    $encoded=[Convert]::ToBase64String([IO.File]::ReadAllBytes($thumb))
    Source 'WrathIcon.g.cs' ('namespace BlackTemplars; internal static class WrathIcon { internal static byte[] Read()=>System.Convert.FromBase64String("'+$encoded+'"); }')
}
foreach($f in Get-ChildItem "$PSScriptRoot\src\*.cs" -File | Sort-Object Name){
    if($Only -eq 'Host' -and $f.Name -match '^(Roster|Combat)'){continue}
    if($Only -in 'Roster','Combat' -and !$f.Name.StartsWith($Only) -and $f.Name -ne 'Triad.cs'){continue}
    Source $f.Name ([IO.File]::ReadAllText($f.FullName))
}
if($Only -ne 'All'){
    $stubs=[IO.File]::ReadAllText("$PSScriptRoot\tests\Interfaces.cs")
    Source 'Interfaces.cs' ("#define $($Only.ToUpperInvariant())" + [Environment]::NewLine + $stubs)
}
$opts=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$opts=$opts.WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithNullableContextOptions([Microsoft.CodeAnalysis.NullableContextOptions]::Enable).WithDeterministic($true)
$dll=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('BlackTemplars',$trees,$refs,$opts)
$stream=[IO.MemoryStream]::new()
try{
    $result=$dll.Emit($stream)
    $issues=@($result.Diagnostics | Where-Object Severity -in 'Error','Warning')
    $issues | ForEach-Object ToString
    if(!$result.Success -or $issues.Count){throw "Compile $Only failed or produced warnings."}
    if($Only -eq 'All' -and !$CheckOnly){
        [void][IO.Directory]::CreateDirectory("$PSScriptRoot\bin")
        [IO.File]::WriteAllBytes("$PSScriptRoot\bin\BlackTemplars.dll",$stream.ToArray())
    }
    "Compiled $Only : $($trees.Count) syntax trees, $($refs.Count) references, $($stream.Length) bytes; 0 errors, 0 warnings"
}finally{$stream.Dispose()}
