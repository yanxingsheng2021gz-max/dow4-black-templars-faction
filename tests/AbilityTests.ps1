param(
    [string]$Game='D:\Steam\steamapps\common\DawnOfWar4\DawnOfWar4',
    [string]$Pack="$PSScriptRoot\..\Content\blacktemplars.modkit.json",
    [string]$Python='python',
    [string]$Deps='$env:DOW4_DEPS_DIR'
)
$ErrorActionPreference='Stop'
$src=[IO.Path]::GetFullPath("$PSScriptRoot\..\src")
$results=@(& $Python -B "$PSScriptRoot\AbilityAssets.py" $Game $Pack $Deps --stdout)
if($LASTEXITCODE){throw 'Native ability table verification failed'}
if($results.Count -lt 2 -or !$results[-1].StartsWith('[')){throw 'Missing installed ability graph'}
$report=$results[-1]
$results[0..($results.Count-2)]
Add-Type -Path "$Game\BepInEx\core\Mono.Cecil.dll"
$battle=[Mono.Cecil.AssemblyDefinition]::ReadAssembly("$Game\BepInEx\interop\KingArt.BattleLib.Public.dll")
$kit=[Mono.Cecil.AssemblyDefinition]::ReadAssembly("$Game\BepInEx\plugins\DoW4.ModKit\DoW4.ModKit.dll")
try{
    $mode=$battle.MainModule.GetType('KingArt.BattleLib.Abilities.AbilityExecution')
    foreach($pair in @{Active=0;Passive=1;Hidden=2}.GetEnumerator()){
        if($mode.Fields.Where({$_.Name -ceq $pair.Key})[0].Constant -ne $pair.Value){throw 'Ability execution enum changed'}
    }
    $prepare=$kit.MainModule.GetType('DoW4.ModKit.Data.UnitClones').Methods.Where({$_.Name -ceq 'Prepare'})[0]
    $ops=$prepare.Body.Instructions
    $hero=@($ops.Where({$_.OpCode.Name -ceq 'isinst' -and $_.Operand.FullName -ceq 'KingArt.Data.HeroData'}))
    $author=@($ops.Where({$_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -ceq 'set_UnitySystemData'}))
    $apply=@($ops.Where({$_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -ceq 'Apply' -and $_.Operand.DeclaringType.Name -ceq 'UnitCloneStats'}))
    if($hero.Count -ne 2 -or $author.Count -ne 1 -or $apply.Count -ne 2 -or
       $hero[-1].Offset -ge $apply[0].Offset -or $apply[0].Offset -ge $author[0].Offset -or $author[0].Offset -ge $apply[-1].Offset){
        throw 'Recheck clone publication timing'
    }
    'ModKit: HeroData tests, preflight, private UI author assignment and published UnitCloneStats callback order verified.'
}finally{$kit.Dispose();$battle.Dispose()}
$files=@("$src\RosterAbilityAudit.cs","$src\Triad.cs","$src\RosterRules.cs","$PSScriptRoot\AbilityHost.cs","$PSScriptRoot\AbilityCases.cs")
Add-Type -Path ($files+@("$src\MarshalCry.cs","$PSScriptRoot\CryCases.cs")) -CompilerOptions '/nullable:enable'
"PASS: $([BlackTemplars.AbilityCases]::Run($report)) ability audit assertions using production callbacks, installed layouts and simulated engine objects."
"PASS: $([BlackTemplars.CryCases]::Run()) local War Cry state, timing and ownership assertions."
