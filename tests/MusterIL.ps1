param([string]$Game='D:\Steam\steamapps\common\DawnOfWar4\DawnOfWar4')
$ErrorActionPreference='Stop'
$project=[IO.Path]::GetFullPath("$PSScriptRoot\..")
$install=Join-Path $Game BepInEx
if((Get-FileHash -LiteralPath "$install\plugins\DoW4.ModKit\DoW4.ModKit.dll").Hash -cne '77F7D7B90C1A842F05EF7135263FD644FD6E7DDAED740B61EE0B114F2FFDA4DC'){throw 'Unexpected ModKit'}
# Inspect the compiler stream only. No DLL is written and the game never starts.
. "$project\Build.ps1" -Game $Game -CheckOnly
$image=[IO.MemoryStream]::new($stream.ToArray())
Add-Type -Path "$install\core\Mono.Cecil.dll"
$compiled=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($image)
try {
    # The captured match appended a hero to the kit wave. Reject both that
    # path and the old fallback emitter even if the class name changes.
    if($compiled.MainModule.GetType('BlackTemplars.Muster')){throw 'Obsolete injector present'}
    $forbidden=@(
        'KingArt.BattleLib.Entities.EntitySystem::NextEntityId',
        'KingArt.BattleLib.Control.Actions.SpawnUnitByTagAction::set__spawnList',
        'KingArt.BattleLib.BattlePlan.SpawnUnitByTagScriptingAction::CreateSpawnAction',
        'KingArt.BattleLib.Util.BattlePlanUtil::GetSpawnUnitByTagIdentifierList',
        'KingArt.BattleLib.Control.Actions.SpawnUnitByTagAction::.ctor',
        'KingArt.BattleLib.Control.Actions.SpawnUnitByTagAction::Execute',
        'KingArt.BattleLib.Control.Actions.SpawnUnitByTagAction::set__entityIds',
        'KingArt.BattleLib.Control.ActionLauncher::Add(',
        'KingArt.BattleLib.Battle::get_Actions(',
        'DoW4.ModKit.Data.StartingUnits::Queue('
    )
    function Inspect-Opening([string]$method,[string]$reference) {

        foreach($fragment in $forbidden) {
            if($reference.Contains($fragment)){throw "Disallowed opening dispatch: $method -> $reference"}
        }
    }
    $scanned=0
    foreach($t in $compiled.MainModule.GetTypes()){
        foreach($method in $t.Methods.Where({$_.HasBody})){
            $scanned++
            foreach($op in $method.Body.Instructions){
                if($op.Operand -is [Mono.Cecil.MethodReference]){
                    Inspect-Opening $method.FullName $op.Operand.FullName
                }elseif($op.Operand -is [string] -and
                    $op.Operand -cin 'ExtendWave','AfterQueue','CreateSpawnAction','GetSpawnUnitByTagIdentifierList','SpawnUnitByTagAction','NextEntityId'){
                    throw "Obsolete wave hook or reflected spawn: $($method.FullName) -> $($op.Operand)"
                }
            }
        }
    }
    if($scanned -lt 100){throw 'Unexpectedly small assembly'}
    # Exercise negative controls without writing to or retargeting the kit.
    foreach($pattern in $forbidden){
        try{Inspect-Opening 'negative' "System.Void $pattern..."}catch{
            if(!$_.Exception.Message.StartsWith('Disallowed opening dispatch: negative')){throw}
            continue
        }
        throw "Missed negative control $pattern"
    }
    "PASS: $scanned managed methods. No new spawn, ID allocation or Kit Queue hook; $($forbidden.Count) negative controls."
}finally{
    $compiled.Dispose()
    $image.Dispose()
}
Add-Type -Path @("$project\tests\KitHost.cs","$project\tests\KitContext.cs","$project\tests\OpeningKit.cs")
$context=[KitContext]::new($install)
$kitStream=[IO.File]::OpenRead("$install\plugins\DoW4.ModKit\DoW4.ModKit.dll")
$assembly=[IO.MemoryStream]::new($stream.ToArray())
try{
    $context.Open($kitStream)
    $hostAssembly=$context.LoadFromStream($assembly)
    $harmony=$context.LoadFromAssemblyName([Reflection.AssemblyName]::new('0Harmony'))
    $flags=[Reflection.BindingFlags]'NonPublic,Instance'
    $context.GetType().GetField('host',$flags).SetValue($context,$hostAssembly)
    $context.GetType().GetField('code',$flags).SetValue($context,$harmony.GetType('HarmonyLib.CodeInstruction',$true))
    $context.GetType().GetMethod('CheckNativeWave',$flags).Invoke($context,$null)
}finally{
    $assembly.Dispose()
    $kitStream.Dispose()
    $context.Unload()
}
