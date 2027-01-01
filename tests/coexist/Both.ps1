[CmdletBinding(DefaultParameterSetName='Package')]
param(
    [string]$Game='D:\Steam\steamapps\common\DawnOfWar4\DawnOfWar4',
    [Parameter(ParameterSetName='Installed',Mandatory)][switch]$Installed,
    [Parameter(ParameterSetName='Source',Mandatory)][switch]$SourceTree,
    [Parameter(ParameterSetName='Package')][string]$Package,
    [Parameter(ParameterSetName='Stage',Mandatory)][string]$Stage,
    [Parameter(ParameterSetName='Stage')][ValidatePattern('^[0-9A-Fa-f]{64}$')][string]$ExpectedDllHash,
    [switch]$WithArt=$true
)
$ErrorActionPreference='Stop'
if(!$WithArt){throw 'Native V1.0 requires all nine private unit portrait declarations.'}
$Game=(Get-Item -LiteralPath $Game).FullName
$tests=[IO.Path]::GetFullPath("$PSScriptRoot\..")
$source=[IO.Path]::GetFullPath("$tests\..")
$workspace=[IO.Path]::GetFullPath("$source\..\..")
$b=Join-Path $Game BepInEx
$plugins=Join-Path $b plugins
$kitPath=Join-Path $plugins 'DoW4.ModKit\DoW4.ModKit.dll'
function Verify($path,$expected){
    if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -cne $expected){throw "Version mismatch: $path"}
}
Verify $kitPath '77F7D7B90C1A842F05EF7135263FD644FD6E7DDAED740B61EE0B114F2FFDA4DC'
Verify "$plugins\Ultramar.Overhaul\Ultramar.Overhaul.dll" '34A60E6232EF87F5FECAD3C7CF5A1755062AF7A9F2045F1D1EF273D41A5C6AE7'
if(!$ExpectedDllHash){$ExpectedDllHash=(Get-FileHash -LiteralPath "$source\bin\BlackTemplars.dll" -Algorithm SHA256).Hash}
switch($PSCmdlet.ParameterSetName){
    'Source' {
        if(!$SourceTree){throw 'Expected -SourceTree'}
        $root=Join-Path "$workspace\work\verify5\coexist" ("source-"+[guid]::NewGuid().ToString('N'))
        $folder=Join-Path $root 'DoW4.ModKit.Packs\BlackTemplars'
        [void][IO.Directory]::CreateDirectory($folder)
        Copy-Item -LiteralPath "$source\Content\blacktemplars.modkit.json","$source\Content\blacktemplars-icon.png" -Destination $folder
        Copy-Item -LiteralPath "$source\Content\portraits" -Destination $folder -Recurse
    }
    'Installed' {
        if(!$Installed){throw 'Expected -Installed'}
        $root=$plugins
    }
    'Stage' {
        $folder=Get-Item -LiteralPath $Stage
        if(!$folder.PSIsContainer){throw 'Expected a staged BepInEx/plugins directory.'}
        $root=$folder.FullName
        if($root -eq $plugins){throw 'Use -Installed for the live plugin directory.'}
    }
    'Package' {
        if(!$Package){$Package="$workspace\outputs\BlackTemplars-1.0.0.zip"}
        $zip=(Get-Item -LiteralPath $Package).FullName
        $isolated=Join-Path "$workspace\work\verify5\coexist" ("pair-"+[guid]::NewGuid().ToString('N'))
        $archive=[IO.Compression.ZipFile]::OpenRead($zip)
        try{
            $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
            foreach($entry in $archive.Entries){
                $key=$entry.FullName.Replace('\','/')
                if(!$seen.Add($key) -or $key -notmatch '^BepInEx/plugins/(BlackTemplars|DoW4[.]ModKit[.]Packs/BlackTemplars)/' -or
                    $key -match '[:]|[.][.]|[.](ps1|bat|cmd|exe|vbs|bak|msi|scr|com|js)([.]|$)'){throw "Unexpected package path: $key"}
            }
            [IO.Compression.ZipFileExtensions]::ExtractToDirectory($archive,$isolated)
        }finally{$archive.Dispose()}
        $root=Join-Path $isolated 'BepInEx\plugins'
    }
}
$bt=if($SourceTree){"$source\bin\BlackTemplars.dll"}else{Join-Path $root 'BlackTemplars\BlackTemplars.dll'}
Verify $bt $ExpectedDllHash.ToUpperInvariant()
"Pair test: $($PSCmdlet.ParameterSetName), WithArt=$WithArt, verified BlackTemplars.dll $ExpectedDllHash. Native calls disabled."
Add-Type -Path "$b\core\Mono.Cecil.dll"
Add-Type -Path @("$tests\KitContext.cs","$tests\KitHost.cs","$tests\OpeningKit.cs","$PSScriptRoot\Both.cs")
$r=[Mono.Cecil.DefaultAssemblyResolver]::new()
foreach($dir in @("$b\core","$b\interop","$Game\dotnet")){$r.AddSearchDirectory($dir)}
$p=[Mono.Cecil.ReaderParameters]::new()
$p.AssemblyResolver=$r
$p.InMemory=$true
$kit=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($kitPath,$p)
$buf=[IO.MemoryStream]::new()
try{
    $module=$kit.MainModule
    # No native detours, no BepInEx plugins launched. Only an ephemeral IL model.
    $faction=$module.GetType('DoW4.ModKit.Core.IndependentFaction')
    foreach($name in 'InstallHooks','RemoveHooks'){
        $hook=$faction.Methods.Where({$_.Name -eq $name})[0]
        $hook.Body=[Mono.Cecil.Cil.MethodBody]::new($hook)
        $hook.Body.GetILProcessor().Emit([Mono.Cecil.Cil.OpCodes]::Ret)
    }
    $loader=$module.GetType('DoW4.ModKit.Packs.PackLoader')
    function Callback([string]$name,[type]$type){
        $attr=[Mono.Cecil.FieldAttributes]::Static -bor [Mono.Cecil.FieldAttributes]::Public
        $f=[Mono.Cecil.FieldDefinition]::new($name,$attr,$module.ImportReference($type))
        $loader.Fields.Add($f)
        return $f
    }
    $read=Callback PairRead ([Func[string,string]])
    $eval=Callback PairValidate ([Func[bool]])
    $point=Callback PairPoint ([Func[bool]])
    $heroType=[Func[int,Collections.Generic.IEnumerable[string],string,Collections.Generic.IEnumerable[string]]]
    $roster=Callback PairSupply $heroType
    $mk=$module.GetType('DoW4.ModKit.Data.Factions').Methods.Where({$_.Name -eq 'MakeSelectable'})[0]
    $il=$mk.Body.GetILProcessor()
    $start=$mk.Body.Instructions[0]
    $il.InsertBefore($start,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldsfld,$roster))
    foreach($op in [Mono.Cecil.Cil.OpCodes]::Ldarg_0,[Mono.Cecil.Cil.OpCodes]::Ldarg_1,[Mono.Cecil.Cil.OpCodes]::Ldarg_2){
        $il.InsertBefore($start,$il.Create($op))
    }
    $il.InsertBefore($start,$il.Create([Mono.Cecil.Cil.OpCodes]::Callvirt,$module.ImportReference($heroType.GetMethod('Invoke'))))
    $il.InsertBefore($start,$il.Create([Mono.Cecil.Cil.OpCodes]::Starg,$mk.Parameters[1]))
    $load=$loader.Methods.Where({$_.Name -eq 'Load'})[0]
    if($load.Body.Instructions[1].Operand.FullName -cne 'System.String System.IO.File::ReadAllText(System.String)'){throw 'Reader changed'}
    $il=$load.Body.GetILProcessor()
    $load.Body.Instructions[1].OpCode=[Mono.Cecil.Cil.OpCodes]::Callvirt
    $load.Body.Instructions[1].Operand=$module.ImportReference([Func[string,string]].GetMethod('Invoke'))
    $il.InsertBefore($load.Body.Instructions[0],$il.Create([Mono.Cecil.Cil.OpCodes]::Ldsfld,$read))
    # Audit all four BT-only sites, even when the new native pack has no
    # starting wave, AI profile or point configuration to publish.
    $btSites=@('ReadPointInfrastructure','ReadAiProfiles','ReadStartingUnits','ValidateAppearances')
    $validators=@($loader.Methods.Where({$_.Name -in 'ResolveAddedFaction','ValidateDeclarations' -or $_.Name -in $btSites}))
    $validators+=@($loader.NestedTypes | ForEach-Object Methods | Where-Object Name -like '<ValidateTech>g__Require|*')
    if($validators.Count -ne 7){throw 'Unexpected validators'}
    foreach($name in @('ResolveAddedFaction','ValidateDeclarations')+$btSites){
        if($validators.Where({$_.Name -ceq $name}).Count -ne 1){throw "Missing or ambiguous validator: $name"}
    }
    foreach($v in $validators){
        $a=@($v.Body.Instructions.Where({$_.OpCode.Name -eq 'call' -and $_.Operand.FullName -eq 'System.Boolean DoW4.ModKit.Diagnostics.GameBuild::get_IsCurrentAudited()'}))
        if($a.Count -ne 1){throw "Unexpected predicate site: $($v.FullName)"}
        $field=if($v.Name -in $btSites){$point}else{$eval}
        $a[0].OpCode=[Mono.Cecil.Cil.OpCodes]::Ldsfld
        $a[0].Operand=$field
        $il=$v.Body.GetILProcessor()
        $il.InsertAfter($a[0],$il.Create([Mono.Cecil.Cil.OpCodes]::Callvirt,$module.ImportReference([Func[bool]].GetMethod('Invoke'))))
    }
    "Verified $($validators.Count) isolated declaration sites, including $($btSites -join ', ')."
    $kit.Write($buf)
    foreach($first in $true,$false){
        foreach($hooks in $true,$false){
            $buf.Position=0
            $ctx=[KitContext]::new($b)
            try{
                $ctx.Roots($Game,$root)
                $ctx.Open($buf)
                $ctx.LoadBoth($Game,$root,$plugins,$bt,$first,$hooks,[bool]$WithArt)
            }finally{$ctx.Unload()}
        }
    }
    'PASS: all four independent JSON and callback orders (managed code only).'
} catch{
    throw $_.Exception.GetBaseException().ToString()
}finally{
    $buf.Dispose()
    $kit.Dispose()
    $r.Dispose()
}
