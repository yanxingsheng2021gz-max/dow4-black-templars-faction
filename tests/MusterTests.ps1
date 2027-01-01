param([string]$Game='D:\Steam\steamapps\common\DawnOfWar4\DawnOfWar4')
$ErrorActionPreference='Stop'
$src="$PSScriptRoot\..\src"
$root="$Game\BepInEx"
$kitPath="$root\plugins\DoW4.ModKit\DoW4.ModKit.dll"
if((Get-FileHash -LiteralPath $kitPath).Hash -cne '77F7D7B90C1A842F05EF7135263FD644FD6E7DDAED740B61EE0B114F2FFDA4DC'){
    throw 'Unexpected ModKit SHA-256'
}
Add-Type -Path "$root\core\Mono.Cecil.dll"
$kit=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($kitPath)
$battle=[Mono.Cecil.AssemblyDefinition]::ReadAssembly("$root\interop\KingArt.BattleLib.Public.dll")
$engine=[Mono.Cecil.AssemblyDefinition]::ReadAssembly("$root\interop\KingArt.GameLib.Public.dll")
try {
    $wave=$kit.MainModule.GetType('DoW4.ModKit.Data.StartingUnits').Methods.Where({$_.Name -ceq 'Queue'})[0]
    # Do not insert a second squad: the kit already gates the original wave
    # on a successful first starting structure for that particular player.
    $hooks=$kit.MainModule.GetType('DoW4.ModKit.Core.FactionHooks')
    $callers=@($hooks.NestedTypes | ForEach-Object Methods | Where-Object Name -like '<AfterStartingStructure>b__*')
    $site=@($callers | ForEach-Object { $_.Body.Instructions } | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.FullName -ceq $wave.FullName
    })
    if($callers.Count -ne 1 -or $site.Count -ne 1){throw 'Ambiguous starting structure dispatch'}
    $caller=$callers[0].Body.Instructions
    $k=$caller.IndexOf($site[0])
    $retire=$hooks.Methods.Where({$_.Name -ceq 'RetireBattle'})[0].Body.Instructions
    $clear=@($retire.Where({$_.Operand -is [Mono.Cecil.FieldReference] -and
        $_.Operand.Name -ceq 'Spawned' -and $_.Next.Operand.Name -ceq 'Clear'}))
    if($k -lt 14 -or $caller[$k-14].Operand.Name -cne '__result' -or
       $caller[$k-13].OpCode.Name -notin 'brfalse.s','brfalse' -or $caller[$k-13].Operand.Offset -le $site[0].Offset -or
       $caller[$k-12].Operand.Name -cne 'Spawned' -or $caller[$k-10].Operand.Name -cne 'battleSlotId' -or
       $caller[$k-9].Operand.Name -cne 'get_Item' -or $caller[$k-8].OpCode.Name -cne 'ldc.i4.1' -or
       $caller[$k-7].OpCode.Name -notin 'bne.un.s','bne.un' -or $caller[$k-7].Operand.Offset -le $site[0].Offset -or $clear.Count -ne 1){
        throw 'First-wave gate or disposal cleanup changed'
    }
    'Muster: original kit checks successful structure and Spawned[slot]==1 before Queue; RetireBattle clears receipts.'
    $il=$wave.Body.Instructions
    function One([string]$owner,[string]$name) {
        $found=@($il.Where({$_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -ceq $name -and
            $_.Operand.DeclaringType.FullName -ceq $owner}))
        if($found.Count -ne 1){throw "Expected one $owner $name"}
        return $found[0]
    }
    $strings='Il2CppSystem.Collections.Generic.List`1<System.String>'
    $add=One $strings 'Add'
    $ids=One 'KingArt.BattleLib.Entities.EntitySystem' 'NextEntityId'
    $make=One 'KingArt.BattleLib.Control.Actions.SpawnUnitByTagAction' '.ctor'
    $submit=One 'KingArt.BattleLib.Control.ActionLauncher' 'Add'
    $counts=@($il.Where({$_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -ceq 'get_Count' -and
        $_.Operand.DeclaringType.FullName -ceq $strings -and $_.Offset -lt $make.Offset}))
    if($counts.Count -ne 1 -or $add.Offset -ge $ids.Offset -or $ids.Offset -ge $counts[0].Offset -or
        $add.Previous.Previous.Operand.Index -ne $counts[0].Previous.Operand.Index -or
        $submit.Offset -le $make.Offset -or $make.Operand.Parameters.Count -ne 11 -or
        $submit.Operand.Parameters.Count -ne 1 -or $submit.Operand.Parameters[0].ParameterType.Name -cne 'IAction' -or
        $il.Where({$_.Offset -gt $add.Offset -and $_.Offset -lt $submit.Offset -and $_.OpCode.Name -ceq 'ret'}).Count -ne 0){
        throw 'Kit roster or dispatch shape changed'
    }
    $setup=$engine.MainModule.GetType('KingArt.GameLib.Game').Methods.Where({$_.Name -ceq 'SetupBattle'})[0]
    if($setup.Parameters[8].Name -cne 'startingTick' -or $setup.Parameters[8].ParameterType.FullName -cne 'System.Int32'){
        throw 'SetupBattle resume parameter changed'
    }
    $unit=$battle.MainModule.GetType('KingArt.BattleLib.Entities.Unit')
    $alive=$unit.Methods.Where({$_.Name -ceq 'GetAliveMemberCount'})[0]
    if($alive.Parameters[0].ParameterType.FullName -cne 'KingArt.BattleLib.Combat.UnitAttachmentTargeting' -or
        $alive.ReturnType.FullName -cne 'System.Int32'){throw 'Squad readback signature changed'}
    "Muster ABI: Kit 0.5.0 Queue Add=$($add.Offset), entity allocation=$($ids.Offset), matched list count=$($counts[0].Offset), spawn=$($make.Offset), submission=$($submit.Offset); startingTick and live squad readback signatures matched."
}finally{
    $engine.Dispose()
    $battle.Dispose()
    $kit.Dispose()
}
function Check-Start($ops){
    $faction=@($ops.Where({$_.op -ceq 'addFaction'}))
    $legacy=@($ops.Where({$_.op -cin 'startingUnits','aiProfile','addConstructionOption','setPointInfrastructure'}))
    $clones=@($ops.Where({$_.op -ceq 'cloneUnit' -and $_.unit -ceq 'unit_bt_crusaders'}))
    if($faction.Count -ne 1 -or $faction[0].value -ne 9 -or $faction[0].heroes.Count -ne 1 -or
       $faction[0].heroes[0] -cne 'unit_bt_helbrecht' -or $legacy.Count -ne 0 -or
       $clones.Count -ne 1 -or $clones[0].squadSize -ne 8 -or $clones[0].faction -cne 'SpaceMarine'){
        throw 'Unexpected starter roster'
    }
}
$source=Get-Content -LiteralPath "$PSScriptRoot\..\Content\blacktemplars.modkit.json" -Raw
Check-Start ($source|ConvertFrom-Json -Depth 64).ops
$reject=0
foreach($id in 'unit_bt_helbrecht','unit_bt_t2_helbrecht','unit_bt_grimaldus','unit_bt_castellan','unit_um_calgar','unit_bt_crusaders'){
    foreach($append in $true,$false){
        $copy=($source|ConvertFrom-Json -Depth 64).ops
        if($append){$copy+=@([pscustomobject]@{op='startingUnits';squads=@(@{unit=$id;count=1})})}
        else{$copy.Where({$_.op -ceq 'addFaction'})[0].heroes+=@($id)}
        try{Check-Start $copy}catch{
            if($_.Exception.Message -cne 'Unexpected starter roster'){throw}
            $reject++;continue
        }
        throw "Unexpected starter accepted: $id"
    }
}
"Opening: native starting squad, no additional wave; eight-model Crusaders for recruitment. $reject invalid starts refused."
