param([string]$Game='D:\Steam\steamapps\common\DawnOfWar4\DawnOfWar4',[string]$Package='')
$ErrorActionPreference='Stop'
$src=[IO.Path]::GetFullPath("$PSScriptRoot\..")
$rt=[IO.Path]::GetFullPath("$src\..\verify5\scratch\clr6")
$stage=[IO.Path]::GetFullPath("$src\..\verify5\scratch\drop-$([guid]::NewGuid().ToString('N'))")
$plugin="$stage\BepInEx\plugins\BlackTemplars"
if($Package){[IO.Compression.ZipFile]::ExtractToDirectory($Package,$stage)}
else{
    [void][IO.Directory]::CreateDirectory($plugin)
    Copy-Item -LiteralPath "$src\bin\BlackTemplars.dll","$src\lib\SharpGLTF.Core.dll" -Destination $plugin
}
[void][IO.Directory]::CreateDirectory($rt)
$refs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach($file in Get-ChildItem -LiteralPath "$Game\dotnet" -File -Filter '*.dll'){
    $out=Join-Path $rt $file.Name
    if(!(Test-Path -LiteralPath $out) -or (Get-FileHash -LiteralPath $file.FullName).Hash -cne (Get-FileHash -LiteralPath $out).Hash){
        Copy-Item -LiteralPath $file.FullName -Destination $out -Force
    }
    try{[void][Reflection.AssemblyName]::GetAssemblyName($out)}
    catch [BadImageFormatException]{continue}
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($out))
}
$trees=[Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach($unit in 'Net6Drop.cs','DropTests.cs','KitContext.cs','KitHost.cs','OpeningKit.cs'){
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\$unit")))
}
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
$assembly=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('StandaloneSlotTests',$trees,$refs,$opt)
$target="$rt\StandaloneSlotTests.dll"
$ms=[IO.MemoryStream]::new()
try{
    $emit=$assembly.Emit($ms)
    if(!$emit.Success){$emit.Diagnostics | ForEach-Object ToString;throw 'Test build failed.'}
    [IO.File]::WriteAllBytes($target,$ms.ToArray())
}finally{$ms.Dispose()}
& dotnet exec $target "$Game\BepInEx" $plugin ([IO.Path]::GetFullPath("$src\..\verify5\fixtures"))
if($LASTEXITCODE -ne 0){throw "Runtime test failed: $LASTEXITCODE"}
