param(
    [string]$Game='D:\Steam\steamapps\common\DawnOfWar4\DawnOfWar4',
    [string]$Pack="$PSScriptRoot\..\Content\blacktemplars.modkit.json",
    [ValidateSet('Before','After','Alone')][string]$Ultramar='Before',
    [switch]$NoAdapter,
    [switch]$CheckHost
)
# Run this file in a fresh pwsh -NoProfile -File process. The kit is never
# patched on disk. No Unity, game process, plugin Load or Harmony is started.
$ErrorActionPreference='Stop'
$b=Join-Path $Game 'BepInEx'
$dll="$b\plugins\DoW4.ModKit\DoW4.ModKit.dll"
$peer="$b\plugins\DoW4.ModKit.Packs\Ultramarines\ultramarines.modkit.json"
$Pack=[IO.Path]::GetFullPath($Pack)
if (!(Test-Path -LiteralPath $Pack)){throw 'Missing test pack'}
if ((Get-FileHash -LiteralPath $dll).Hash -ne '77F7D7B90C1A842F05EF7135263FD644FD6E7DDAED740B61EE0B114F2FFDA4DC') {throw 'Unexpected kit binary'}
$build=(Get-Content -LiteralPath "$Game\..\version.txt" -TotalCount 1).Split('.')[0..1] -join '.'
if ($build -ne '7153.120364'){throw 'Unexpected game build'}
Add-Type -Path "$b\core\Mono.Cecil.dll"
Add-Type -Path @("$PSScriptRoot\KitContext.cs","$PSScriptRoot\KitHost.cs","$PSScriptRoot\OpeningKit.cs")
$r=[Mono.Cecil.DefaultAssemblyResolver]::new()
foreach($dir in @("$b\core","$b\interop","$Game\dotnet")){$r.AddSearchDirectory($dir)}
$p=[Mono.Cecil.ReaderParameters]::new()
$p.AssemblyResolver=$r
$p.InMemory=$true
$kit=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($dll,$p)
$buf=[IO.MemoryStream]::new()
try{
    $module=$kit.MainModule
    # BepInEx.Paths is not initialized. Supply the same short build string.
    $read=$module.GetType('DoW4.ModKit.Diagnostics.GameBuild').Methods.Where({$_.Name -eq 'Read'})[0]
    $read.Body=[Mono.Cecil.Cil.MethodBody]::new($read)
    $il=$read.Body.GetILProcessor()
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldstr,[string]$build)
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
    # IndependentFaction.Install registers definitions in managed collections
    # but also calls Unity-facing hooks. Suppress ONLY hook installation/removal.
    $faction=$module.GetType('DoW4.ModKit.Core.IndependentFaction')
    foreach($name in 'InstallHooks','RemoveHooks'){
        $hook=$faction.Methods.Where({$_.Name -eq $name})[0]
        $hook.Body=[Mono.Cecil.Cil.MethodBody]::new($hook)
        $hook.Body.GetILProcessor().Emit([Mono.Cecil.Cil.OpCodes]::Ret)
    }
    # Mirror only the seven reviewed return values; leave every JSON check
    # and all other build predicates intact. No global build switch.
    $loader=$module.GetType('DoW4.ModKit.Packs.PackLoader')
    if($CheckHost){
        # Feed the real SupplyHeroes callback into the isolated MakeSelectable
        # invocation rather than accepting a separate method call as registration.
        $factions=$module.GetType('DoW4.ModKit.Data.Factions')
        $supplier=[Func[int,Collections.Generic.IEnumerable[string],string,Collections.Generic.IEnumerable[string]]]
        $attr=[Mono.Cecil.FieldAttributes]::Static -bor [Mono.Cecil.FieldAttributes]::Public
        $field=[Mono.Cecil.FieldDefinition]::new('HostSupply',$attr,$module.ImportReference($supplier))
        $factions.Fields.Add($field)
        $targets=@($factions.Methods.Where({$_.Name -eq 'MakeSelectable'}))
        if($targets.Count -ne 1 -or $targets[0].Parameters.Count -ne 3){throw 'Changed faction selector'}
        $mk=$targets[0]
        $il=$mk.Body.GetILProcessor()
        $first=$mk.Body.Instructions[0]
        $il.InsertBefore($first,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldsfld,$field))
        foreach($op in [Mono.Cecil.Cil.OpCodes]::Ldarg_0,[Mono.Cecil.Cil.OpCodes]::Ldarg_1,[Mono.Cecil.Cil.OpCodes]::Ldarg_2){
            $il.InsertBefore($first,$il.Create($op))
        }
        $il.InsertBefore($first,$il.Create([Mono.Cecil.Cil.OpCodes]::Callvirt,$module.ImportReference($supplier.GetMethod('Invoke'))))
        $il.InsertBefore($first,$il.Create([Mono.Cecil.Cil.OpCodes]::Starg,$mk.Parameters[1]))
    }
    $readSites=$loader.Methods.Where({$_.Name -eq 'Load'})[0].Body.Instructions.Where({
        $_.OpCode.Name -eq 'call' -and $_.Operand.FullName -eq 'System.String System.IO.File::ReadAllText(System.String)'
    })
    if($readSites.Count -ne 1){throw 'Unexpected PackLoader.Load read marker'}
    $validators=@($loader.Methods.Where({$_.Name -in 'ResolveAddedFaction','ValidateDeclarations','ReadPointInfrastructure','ReadStartingUnits','ReadAiProfiles','ValidateAppearances'}))
    $validators+=@($loader.NestedTypes | ForEach-Object Methods | Where-Object Name -like '<ValidateTech>g__Require|*')
    if($validators.Count -ne 7){throw 'Unexpected kit validators'}
    foreach($v in $validators){
        $calls=@($v.Body.Instructions.Where({$_.OpCode.Name -eq 'call' -and $_.Operand.FullName -eq 'System.Boolean DoW4.ModKit.Diagnostics.GameBuild::get_IsCurrentAudited()'}))
        if($calls.Count -ne 1){throw "Unexpected validator: $($v.FullName)"}
        if(!$NoAdapter){
            $calls[0].OpCode=[Mono.Cecil.Cil.OpCodes]::Ldc_I4_1
            $calls[0].Operand=$null
        }
    }
    $kit.Write($buf)
    $buf.Position=0
    $ctx=[KitContext]::new($b)
    $ctx.Open($buf)
    if($CheckHost){$ctx.BindSupplier()}
    if($Ultramar -ne 'Alone'){
        $um="$b\plugins\Ultramar.Overhaul\Ultramar.Overhaul.dll"
        if ((Get-FileHash -LiteralPath $um).Hash -ne '34A60E6232EF87F5FECAD3C7CF5A1755062AF7A9F2045F1D1EF273D41A5C6AE7'){throw 'Expected Ultramar 2.0.7 RC1, or use -Ultramar Alone'}
        $ctx.CheckUltramar($um,$peer,$Pack)
    }
    if($Ultramar -eq 'Before'){$ctx.Pack($peer)}
    if(!$NoAdapter){$ctx.Rejections($Pack,($Ultramar -eq 'Before'))}
    if($CheckHost){
        if($NoAdapter){throw 'Use -CheckHost or -NoAdapter, not both.'}
        $hostFile=[IO.Path]::GetFullPath("$PSScriptRoot\..\bin\BlackTemplars.dll")
        $testRoot=[IO.Path]::GetFullPath("$PSScriptRoot\..\..\verify5\scratch\stage-$([guid]::NewGuid().ToString('N'))")
        $folder="$testRoot\DoW4.ModKit.Packs\BlackTemplars"
        [void][IO.Directory]::CreateDirectory($folder)
        Copy-Item -LiteralPath $Pack -Destination "$folder\blacktemplars.modkit.json"
        Copy-Item -LiteralPath (Join-Path (Split-Path -Path $Pack) 'blacktemplars-icon.png') -Destination $folder
        Copy-Item -LiteralPath (Join-Path (Split-Path -Path $Pack) 'portraits') -Destination $folder -Recurse
        $Pack="$folder\blacktemplars.modkit.json"
        $ctx.PrepareHost($hostFile,$Game,$testRoot,$Pack,($Ultramar -ne 'Alone'))
    }
    $ctx.Pack($Pack)
    if($CheckHost){$ctx.ClosePack()}
    if($Ultramar -eq 'After'){$ctx.Pack($peer)}
    if($CheckHost){$ctx.VerifyHost()}
    $ctx.Summary()
}catch{
    throw $_.Exception.ToString()
}finally{
    if($null -ne $ctx){$ctx.Unload()}
    $buf.Dispose()
    $kit.Dispose()
    $r.Dispose()
}
