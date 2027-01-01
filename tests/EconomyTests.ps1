param(
    [string]$Game='D:\Steam\steamapps\common\DawnOfWar4\DawnOfWar4',
    [string]$Pack="$PSScriptRoot\..\Content\blacktemplars.modkit.json"
)
$ErrorActionPreference='Stop'
$src=[IO.Path]::GetFullPath("$PSScriptRoot\..\src")
$b=Join-Path $Game BepInEx
$kitFile=Join-Path $b 'plugins\DoW4.ModKit\DoW4.ModKit.dll'
if((Get-FileHash -LiteralPath $kitFile).Hash -cne '77F7D7B90C1A842F05EF7135263FD644FD6E7DDAED740B61EE0B114F2FFDA4DC'){
    throw 'Unaudited kit: check native economic binding before relying on this test'
}
Add-Type -Path "$b\core\Mono.Cecil.dll"
$kit=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($kitFile)
try{
    function Calls([string]$type,[string]$method){
        $fn=$kit.MainModule.GetType('DoW4.ModKit.Data.'+$type).Methods.Where({$_.Name -ceq $method})[0]
        return @($fn.Body.Instructions.Where({$_.Operand -is [Mono.Cecil.MethodReference]}))
    }
    $steps=Calls RecruitLists Prepare
    $stats=@($steps.Where({$_.Operand.Name -ceq 'StatsOf'}))
    $pricing=@($steps.Where({$_.Operand.Name -ceq 'ApplyRecruitCostTime'}))
    $gate=@($steps.Where({$_.Operand.Name -ceq 'GateRecruit'}))
    if($stats.Count -ne 1 -or $pricing.Count -ne 2 -or $gate.Count -ne 1 -or
       $stats[0].Offset -ge $pricing[0].Offset -or $pricing[1].Offset -ge $gate[0].Offset){throw 'Unexpected pricing order'}
    $apply=(Calls UnitCloneStats Apply).Operand.Name
    foreach($method in 'set__armor','get_Armor','set__requisitionUpkeep','get_RequisitionUpkeep'){
        if($method -cnotin $apply){throw "Missing native adjustment or readback: $method"}
    }
    $read=(Calls UnitCloneStats ReadPrices).Operand.Name
    if('IsEmpty' -cnotin $read){throw 'Resource override fallback changed'}
    $clone=(Calls UnitClones Prepare).Operand.Name
    if('set_Faction' -cnotin $clone -or 'get_Faction' -cnotin $clone -or 'GetValueOrDefault' -cnotin $clone){
        throw 'Missing assigned combat faction or native donor verification'
    }
    'ModKit 0.5.0 metadata: combat faction assignment/readback, clone pricing before order pricing; effective armour/upkeep readback and resource fallback present.'
}finally{$kit.Dispose()}
Add-Type -Path @("$src\Triad.cs","$src\RosterRules.cs","$src\CombatRules.cs","$PSScriptRoot\EconomyTests.cs") -CompilerOptions '/nullable:enable'
[BlackTemplars.EconomyTests]::Run((Get-Item -LiteralPath $Pack).FullName)
