param(
    [string]$Game='D:\Steam\steamapps\common\DawnOfWar4\DawnOfWar4',
    [string]$File="$PSScriptRoot\..\bin\BlackTemplars.dll",
    [string]$Pack="$PSScriptRoot\..\Content\blacktemplars.modkit.json"
)
# Only Cecil is imported. All other assemblies, including the candidate, are
# read as metadata/IL; no plugin initializer, native IL2CPP or game is started.
$ErrorActionPreference='Stop'
$b=Join-Path $Game BepInEx
$kitFile="$b\plugins\DoW4.ModKit\DoW4.ModKit.dll"
$native='0D9BB04EAFC04D13FD4D30C9CCD1EA6B1A33DAD3E3CDCAE10D43EB1BAA45E900'
$kitHash='77F7D7B90C1A842F05EF7135263FD644FD6E7DDAED740B61EE0B114F2FFDA4DC'
if((Get-FileHash -LiteralPath "$Game\GameAssembly.dll").Hash -cne $native -or
   (Get-FileHash -LiteralPath $kitFile).Hash -cne $kitHash){throw 'Wrong GameAssembly or ModKit build'}
Add-Type -Path "$b\core\Mono.Cecil.dll"
$resolver=[Mono.Cecil.DefaultAssemblyResolver]::new()
foreach($dir in $resolver.GetSearchDirectories()){$resolver.RemoveSearchDirectory($dir)}
$sibling=Split-Path -Parent ([IO.Path]::GetFullPath($File))
$library=if(Test-Path -LiteralPath "$sibling\SharpGLTF.Core.dll"){$sibling}else{[IO.Path]::GetFullPath("$PSScriptRoot\..\lib")}
if((Get-FileHash -LiteralPath "$library\SharpGLTF.Core.dll").Hash -cne 'C3B5E48F57D237D013FB4601671D90D9D4948EAEDDA23AAC3AB9ADEA4A16F3BC'){throw 'Wrong GLB reader'}
$dirs=@("$Game\dotnet","$b\core","$b\interop","$b\plugins\DoW4.ModKit",$library)
foreach($dir in $dirs){$resolver.AddSearchDirectory($dir)}
$reader=[Mono.Cecil.ReaderParameters]::new()
$reader.AssemblyResolver=$resolver
$owned=[Collections.Generic.List[Mono.Cecil.AssemblyDefinition]]::new()
function Open-Metadata([string]$path){
    $meta=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $path).ProviderPath,$reader)
    $owned.Add($meta)
    return $meta
}
function Check-References($module){
    $queue=[Collections.Generic.Queue[Mono.Cecil.MethodDefinition]]::new()
    $seen=[Collections.Generic.HashSet[string]]::new()
    $direct=0
    foreach($ref in $module.AssemblyReferences){
        $match=$resolver.Resolve($ref)
        if($match.Name.FullName -cne $ref.FullName -or
           [IO.Path]::GetDirectoryName($match.MainModule.FileName) -notin $dirs){
            throw "Unexpected dependency: $($ref.FullName) -> $($match.MainModule.FileName)"
        }
    }
    foreach($member in $module.GetMemberReferences()){
        if($member.DeclaringType.Scope.Name -match '^(System([.]|$)|mscorlib$|netstandard$)'){continue}
        $def=$member.Resolve()
        if(!$def){throw "Unresolved ABI: $($member.FullName)"}
        $direct++
        if($def -is [Mono.Cecil.MethodDefinition]){$queue.Enqueue($def)}
    }
    # Unity convenience methods sometimes call a stripped private overload,
    # even when the public wrapper and its C# signature both exist.
    $unity=0
    while($queue.Count){
        $method=$queue.Dequeue()
        if(!$seen.Add($method.FullName) -or !$method.HasBody){continue}
        $engine=$method.DeclaringType.FullName.StartsWith('UnityEngine.')
        if($engine){$unity++}
        foreach($i in $method.Body.Instructions){
            $arg=$i.Operand
            if($arg -is [string] -and $arg -match 'unstripping failed|not implemented|dummy method'){
                throw "Unavailable interop stub: $($method.FullName): $arg"
            }
            if($engine -and $arg -is [Mono.Cecil.MethodReference] -and
               $arg.DeclaringType.FullName.StartsWith('UnityEngine.')){
                $next=$arg.Resolve()
                if(!$next){throw "Unresolved Unity call: $($method.FullName) -> $($arg.FullName)"}
                $queue.Enqueue($next)
            }
        }
    }
    if(!$direct -or !$unity){throw 'Missing game or Unity bindings'}
    "ABI: $($module.AssemblyReferences.Count) assembly identities, $direct non-framework member refs, $unity distinct Unity wrappers (including transitive calls)."
}
function Find-Method($type,[string]$name,[int]$arity=-1){
    $matchesHere=@($type.Methods.Where({$_.Name -ceq $name -and ($arity -lt 0 -or $_.Parameters.Count -eq $arity)}))
    if($matchesHere.Count -ne 1 -or $matchesHere[0].HasGenericParameters -or !$matchesHere[0].HasBody){
        throw "Missing, ambiguous or open method: $($type.FullName)::$name/$arity"
    }
    return $matchesHere[0]
}
function Check-Hook($target,[string]$handler,[string]$returns='System.Void'){
    $owner,$method=$handler.Split('.')
    $fn=Find-Method ($mod.GetType("BlackTemplars.$owner")) $method
    if(!$fn.IsStatic -or $fn.ReturnType.FullName -cne $returns -or
       !$registration[$owner].Contains($method) -or !$registration[$owner].Contains($target.Name)){
        throw "Missing registration literals or wrong handler type: $handler -> $($target.FullName)"
    }
    if($target.Body.Instructions.Where({$_.Operand -is [string] -and $_.Operand -match 'unstripping failed|dummy method|not implemented'}).Count){
        throw "Hook would target an interop stub: $($target.FullName)"
    }
    # A by-value argument can have the right type and silently lose the edit.
    $writes=@{
        'Admission.Before'='__state'; 'ChampionCap.PairConditions'='__result'
        'Roster.SupplyHeroes'='__1'; 'Roster.Preflight'='__1','__result'
        'Roster.Translate'='__1'; 'Combat.Resist'='__result'
        'Regalia.LocalScheme'='__result'; 'Wrath.Before'='__state'; 'NativeProductionPanel.Enter'='__state'
    }
    foreach($key in $writes[$handler]){
        if($fn.Parameters.Where({$_.Name -ceq $key -and $_.ParameterType.IsByReference}).Count -ne 1){
            throw "Missing writable parameter: $handler $key"
        }
    }
    foreach($p in $fn.Parameters){
        $key=$p.Name
        $expected=switch -Regex ($key){
            '^__instance$' {
                if($target.IsStatic){throw "Static target: $handler"}
                if($handler -ceq 'ChapterTechText.SkillHover'){
                    $parent=$target.DeclaringType.BaseType.FullName
                    if($parent -cne 'KingArt.UI.DataBindingItems.InGameHud.UpgradeSlotItemViewModel'){throw "Unexpected slot type: $parent"}
                    $parent
                }else{$target.DeclaringType.FullName}
                break
            }
            '^__result$' {$target.ReturnType.FullName; break}
            '^__state$' {
                if($owner -eq 'NativeProductionPanel'){'BlackTemplars.NativeProductionPanel/Frame'}
                elseif($owner -eq 'RecruitText'){'BlackTemplars.RecruitText/Frame'}
                elseif($owner -eq 'Wrath'){'BlackTemplars.Wrath/Receipt'}
                else{'System.Boolean'}
                break
            }
            '^__exception$' { 'System.Exception'; break }
            '^__(\d+)$' {
                $n=[int]$Matches[1]
                if($n -ge $target.Parameters.Count){throw "Missing $key in $handler"}
                $target.Parameters[$n].ParameterType.FullName.TrimEnd('&')
                break
            }
            default {throw "Unexpected Harmony parameter: $handler $key"}
        }
        $actual=$p.ParameterType.FullName.TrimEnd('&')
        $privateRule=$handler -ceq 'Roster.VerifyPicker' -and $key -ceq '__1' -and
            $actual -ceq 'System.Object' -and $expected -clike 'DoW4.ModKit.Data.Factions/Rule'
        if($actual -cne $expected -and !$privateRule){
            throw "Harmony mismatch: $handler $key ($actual vs $expected)"
        }
    }
    $checked.Add("$handler -> $($target.FullName)")
}
function Check-Optional {
    $pc="$b\plugins\DoW4.Conquest\DoW4.Conquest.dll"
    if(Test-Path -LiteralPath $pc){
        $a=Open-Metadata $pc
        if($a.Name.Version.ToString() -cne '0.22.5.0'){throw 'Unverified Conquest version'}
        foreach($name in 'Mirror','Current'){
            $getter=Find-Method ($a.MainModule.GetType('DoW4.Conquest.Store')) "get_$name" 0
            if(!$getter.IsStatic -or $getter.ReturnType.FullName -cne 'DoW4.Conquest.Campaign'){
                throw "Conquest state getter changed: $name"
            }
        }
        foreach($contract in 'CoopLobby.Fighting','Skirmish.JoinCoop','Campaign.Battle'){
            $owner,$name=$contract.Split('.')
            $field=$a.MainModule.GetType("DoW4.Conquest.$owner").Fields.Where({$_.Name -ceq $name})
            if($field.Count -ne 1 -or ($name -eq 'Battle' -and $field[0].IsStatic) -or
               ($name -ne 'Battle' -and (!$field[0].IsStatic -or $field[0].FieldType.FullName -cne 'System.Boolean'))){
                throw "Conquest state field changed: $contract"
            }
        }
        'Conquest 0.22.5: five tactical exclusion members verified.'
    }
    $mcm="$b\plugins\Dow4.ModManager\Dow4.ModManager.dll"
    if(Test-Path -LiteralPath $mcm){
        $a=Open-Metadata $mcm
        $api=Find-Method ($a.MainModule.GetType('Dow4.ModManager.ModManagerPlugin')) GetMcmPresentationRegistration 2
        if($api.IsStatic -or ($api.Parameters.ParameterType.Name -join ',') -cne 'Int32,Int32' -or
           $api.ReturnType.FullName -cne 'System.Func`4<System.Object,BepInEx.Configuration.ConfigEntryBase,System.Collections.Generic.IReadOnlyDictionary`2<System.String,System.Object>,System.Boolean>'){
            throw 'Incompatible MCM registration delegate'
        }
        "MCM $($a.Name.Version): presentation registration delegate verified."
    }
}
function Check-Kit($kit){
    $loader=$kit.GetType('DoW4.ModKit.Packs.PackLoader')
    $load=Find-Method $loader Load 1
    Check-Hook $load Admission.Before System.Boolean
    Check-Hook $load Admission.After
    Check-Hook (Find-Method ($kit.GetType('DoW4.ModKit.Plugin')) Load 0) Admission.AfterKit
    if(@($load.Body.Instructions.Where({$_.Operand -is [Mono.Cecil.MethodReference] -and
        $_.Operand.FullName -ceq 'System.String System.IO.File::ReadAllText(System.String)'})).Count -ne 1){
        throw 'Expected one pack file read'
    }
    $validators=@('ResolveAddedFaction','ValidateDeclarations','ReadPointInfrastructure','ReadStartingUnits','ReadAiProfiles','ValidateAppearances' | ForEach-Object {
        if(!$literals.Contains($_)){throw "Missing declaration adapter: $_"}
        Find-Method $loader $_
    })
    $validators+=@($loader.NestedTypes | ForEach-Object Methods | Where-Object Name -clike '<ValidateTech>g__Require|*')
    if($validators.Count -ne 7){throw 'Wrong number of Kit validators'}
    foreach($validator in $validators){
        if(@($validator.Body.Instructions.Where({$_.Operand -is [Mono.Cecil.MethodReference] -and
             $_.Operand.FullName -ceq 'System.Boolean DoW4.ModKit.Diagnostics.GameBuild::get_IsCurrentAudited()'})).Count -ne 1){
            throw "Wrong audit call count: $($validator.Name)"
        }
    }
    foreach($name in 'WatchRead','Review'){
        $fn=Find-Method ($mod.GetType('BlackTemplars.Admission')) $name 1
        if(!$literals.Contains($name) -or $fn.Parameters[0].ParameterType.FullName -cne $fn.ReturnType.FullName -or
           $fn.ReturnType.FullName -cnotlike '*IEnumerable*<HarmonyLib.CodeInstruction>'){throw "Invalid transpiler: $name"}
    }
    $wave=Find-Method ($kit.GetType('DoW4.ModKit.Data.StartingUnits')) Queue 3
    if($mod.GetType('BlackTemplars.Muster') -or $literals.Contains('ExtendWave') -or $literals.Contains('DoW4.ModKit.Data.StartingUnits')){
        throw 'Do not append a commander to the stock kit wave'
    }
    $ops=$wave.Body.Instructions
    $list='Il2CppSystem.Collections.Generic.List`1<System.String>'
    $add=@($ops.Where({$_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -ceq 'Add' -and $_.Operand.DeclaringType.FullName -ceq $list}))
    $alloc=@($ops.Where({$_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.FullName -ceq 'System.Int32 KingArt.BattleLib.Entities.EntitySystem::NextEntityId(System.Int32)'}))
    $count=@($ops.Where({$_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -ceq 'get_Count' -and $_.Operand.DeclaringType.FullName -ceq $list}))
    if(!$wave.IsStatic -or ($wave.Parameters.ParameterType.Name -join ',') -cne 'BaseTemplatePlot,BattleSlotId,Faction' -or
       $add.Count -ne 1 -or $alloc.Count -ne 1 -or $count.Count -lt 1 -or
       $add[0].Offset -ge $alloc[0].Offset -or $count[0].Offset -le $alloc[0].Offset -or
       $add[0].Previous.Previous.Operand.VariableType.FullName -cne $list -or
       $count[0].Previous.Operand.Index -ne $add[0].Previous.Previous.Operand.Index){
        throw 'Stock kit starting roster allocation changed'
    }
    $phases=Find-Method ($kit.GetType('DoW4.ModKit.Core.AiProfiles')) CopyPhase
    $buy=@($phases.Body.Instructions.Where({$_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -ceq 'set_PurchaseHero'}))
    if($buy.Count -ne 1 -or $buy[0].Previous.OpCode.Name -cne 'ldc.i4.0'){throw 'AI native hero purchase not disabled'}
    'Opening: no commander injection, stock kit roster allocation unchanged. Kit CopyPhase sets PurchaseHero=false.'
    $gate=Find-Method ($kit.GetType('DoW4.ModKit.Data.FactionResearch')) GateRecruit 4
    Check-Hook $gate ChampionCap.PairConditions
    $path=Find-Method ($kit.GetType('DoW4.ModKit.Data.RecruitLists')) Prepare 3
    if(@($path.Body.Instructions.Where({$_.Operand -is [Mono.Cecil.MethodReference] -and
        $_.Operand.FullName -ceq $gate.FullName})).Count -ne 1){throw 'GateRecruit not called by Prepare'}
    Check-Hook $path Drill.Gate
    $factions=$kit.GetType('DoW4.ModKit.Data.Factions')
    Check-Hook (Find-Method $factions MakeSelectable 3) Roster.SupplyHeroes
    Check-Hook (Find-Method $factions EnsureHeroes 2) Roster.VerifyPicker
    Check-Hook (Find-Method ($kit.GetType('DoW4.ModKit.Data.StartingStructures')) Preflight 2) Roster.Preflight System.Boolean
    Check-Hook (Find-Method ($kit.GetType('DoW4.ModKit.Data.UnitCloneStats')) Apply 5) Roster.Specialize
    Check-Hook (Find-Method ($kit.GetType('DoW4.ModKit.Visuals.Texts')) TryGetText 2) Roster.Translate
    $slot=Find-Method ($kit.GetType('DoW4.ModKit.Gate.SkirmishSetupGate')) IsPackFactionSlot 3
    if(!$slot.IsStatic -or $slot.ReturnType.FullName -cne 'System.Boolean' -or
        ($slot.Parameters.ParameterType.Name -join ',') -cne 'BattleSlotId,Faction,String&'){throw 'ModKit slot gate mismatch'}
    'ModKit: individual pack reader, seven reviewed validator sites, private recruit gate and faction slot ABI matched.'
}
try{
    $plugin=Open-Metadata $File
    $mod=$plugin.MainModule
    $digest=(Get-FileHash -LiteralPath $Pack).Hash
    $info=@($plugin.CustomAttributes.Where({$_.AttributeType.Name -ceq 'AssemblyInformationalVersionAttribute'}))
    $stamp=@($plugin.CustomAttributes.Where({$_.AttributeType.Name -ceq 'AssemblyMetadataAttribute' -and $_.ConstructorArguments[0].Value -ceq 'BT.Content'}))
    if($plugin.Name.Name -cne 'BlackTemplars' -or $plugin.Name.Version.ToString() -cne '1.0.0.0' -or
       $info.Count -ne 1 -or $info[0].ConstructorArguments[0].Value -cne '1.0.0' -or
       $stamp.Count -ne 1 -or $stamp[0].ConstructorArguments[1].Value -cne $digest){throw 'Version or BT.Content SHA256 mismatch'}
    $entry=$mod.GetType('BlackTemplars.Plugin')
    $id=@($entry.CustomAttributes.Where({$_.AttributeType.Name -ceq 'BepInPlugin'}))
    $process=@($entry.CustomAttributes.Where({$_.AttributeType.Name -ceq 'BepInProcess'}))
    if($entry.BaseType.FullName -cne 'BepInEx.Unity.IL2CPP.BasePlugin' -or $id.Count -ne 1 -or
       $id[0].ConstructorArguments[0].Value -cne '00.yan.dow4.blacktemplars' -or
       $id[0].ConstructorArguments[2].Value -cne '1.0.0' -or $process.Count -ne 1 -or
       $process[0].ConstructorArguments[0].Value -cne 'DawnOfWar4.exe'){throw 'Plugin identity/process mismatch'}
    if($mod.GetType('BlackTemplars.RegaliaArt') -or $mod.GetType('BlackTemplars.Ornament')){throw 'Old mesh factory present'}
    if(!$mod.GetType('BlackTemplars.GlbReader') -or !$mod.GetType('BlackTemplars.Parts')){throw 'Missing external part loader'}
    "Metadata: BlackTemplars 1.0.0, BepInEx entry point and process; no old mesh factory. BT.Content=$digest"
    $literals=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $registration=@{}
    $checked=[Collections.Generic.List[string]]::new()
    $blocked='Apply(?:Non)?HitDamage|ApplyArmorAndInvulnerabilitySave|DamageCause'
    $sites=[Collections.Generic.List[string]]::new()
    foreach($t in $mod.GetTypeReferences()){
        if($t.FullName -match $blocked){throw "Excluded type: $($t.FullName)"}
    }
    foreach($t in $mod.GetTypes()){
        if(!$registration.ContainsKey($t.Name)){$registration[$t.Name]=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)}
        foreach($m in $t.Methods){
            if(!$m.HasBody){continue}
            foreach($i in $m.Body.Instructions){
                $x=$i.Operand
                if($x -is [string]){
                    if($x -match $blocked){throw "Forbidden patch string in $($m.FullName): $x"}
                    [void]$literals.Add($x)
                    [void]$registration[$t.Name].Add($x)
                }elseif($x -is [Mono.Cecil.MemberReference]){
                    if($x.FullName -match $blocked){throw "Forbidden reference in $($m.FullName): $($x.FullName)"}
                    if($x.Name -ceq 'Patch' -and $x.DeclaringType.FullName -ceq 'HarmonyLib.Harmony'){
                        $sites.Add($t.Name+'.'+$m.Name)
                    }
                }
            }
        }
    }
    if(!$literals.Contains($native) -or !$literals.Contains($kitHash)){throw 'Missing reviewed host checksums'}
    $attach=Find-Method $entry Attach 1
    $modules=@($attach.Body.Instructions.Where({$_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -ceq 'Install'}) |
        ForEach-Object {$_.Operand.DeclaringType.Name})
    foreach($name in 'Admission','Roster','ChampionCap','Drill','Session','Combat','Regalia','CommanderArt','NativeNames','RecruitText','NativeProduction','NativeProductionPanel','Wrath','WrathArt','ChapterTechText'){
        if($name -cnotin $modules){throw "Missing entry-point registration: $name"}
    }
    $expectedSites=@{Admission=3;ChampionCap=2;Session=5;Combat=1;Regalia=4;Roster=6;Drill=1;VowHud=1;CommanderArt=2;NativeNames=4;RecruitText=2;NativeProduction=2;NativeProductionPanel=1;Wrath=2;WrathArt=1;ChapterTechText=4}
    foreach($removed in 'BuildMenu','ChapterGear','ChapterResearch','ChapterCommands','ChapterPoints','ConstructionTier','ConstructionRange','GearView'){
        if($mod.GetType("BlackTemplars.$removed")){throw "Legacy faction-specific workaround still compiled: $removed"}
    }
    foreach($component in $expectedSites.Keys){
        if(@($sites.Where({$_.StartsWith($component+'.')})).Count -ne $expectedSites[$component]){
            throw "Unexpected registration count for $component"
        }
    }
    if($sites.Count -ne ($expectedSites.Values | Measure-Object -Sum).Sum){throw 'Unreviewed Harmony patch site'}
    "Guards: no global damage bridge or DamageCause reference; Harmony.Patch call sites=$($sites.Count) ($($sites | Sort-Object -Unique | Join-String -Separator ', '))."
    Check-References $mod
    Check-Optional
    $kit=(Open-Metadata $kitFile).MainModule
    Check-Kit $kit
    $battle=(Open-Metadata "$b\interop\KingArt.BattleLib.Public.dll").MainModule
    $methods=$mod.GetTypes().Methods.Where({$_.HasBody})
    $calls=@($methods.Body.Instructions|Where-Object {$_.Operand -is [Mono.Cecil.MethodReference]}|ForEach-Object {$_.Operand})
    foreach($api in 'SetActiveScheme','RefreshActiveScheme','ClearActiveScheme','set_PortraitData','set_ShowArt','set_ShowCutOutImage',
        'set_ConstructionWhitelist','SetConstructionOptionStatus','ToggleFactionBuildMenu','ActivateFactionBuildMenu','ToggleStratagems',
        'ForceTriggerStratagem','TriggerStratagem','RegisterStratagem','RegisterStratagemToBattleSlot','ResetStratagemsCooldown',
        'GrantResource','PayResource','CreateFactionBroker','set_CurrentCooldown','set_BattleSlotFaction','set_EntityFaction'){
        if($api -cin $calls.Name){throw "Unexpected replacement of native rules: $api"}
    }
    foreach($api in 'set_SubFactionOverride','set_SetSchemeIdentifier','set_ChosenFaction','get_ChosenHeroIdentifiers','get_FactionBroker',
        'TryGetStructurePuppet','GetAllUnitEntityIDs','RefreshID','RegisterProducer','GetAvailableProductionOptionsFill'){
        if($api -cnotin $calls.Name){throw "Missing native binding: $api"}
    }
    if($mod.GetType('BlackTemplars.CommanderArt').Methods.Where({$_.Name -ceq 'FitPane'}).Count -or
       !$literals.Contains('SelectedKey')){throw 'Custom selected portrait panel must stay disabled'}
    if($mod.GetType('BlackTemplars.NativeStart') -or
       $mod.GetTypeReferences().Where({$_.Name -cin 'SpawnUnitByTagAction','SpawnUnitByTagScriptingAction'}).Count -or
       $calls.Where({$_.Name -cin 'set__spawnList','GetSpawnUnitByTagIdentifierList','CreateSpawnAction'}).Count -or
       $literals.Contains('GetSpawnUnitByTagIdentifierList') -or $literals.Contains('CreateSpawnAction')){
        throw 'Native starting squad must not be intercepted'
    }
    'PASS: no tagged spawn hooks or starting list writes in BlackTemplars.dll.'
    $lockGear=Find-Method ($mod.GetType('BlackTemplars.Roster')) LockCastellanWeapons 2
    $setters=$lockGear.Body.Instructions.Where({$_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -eq 'set_UpgradeSlots'}).Operand
    if('UpgradeSlotsSimulationData' -notin $setters.DeclaringType.Name -or 'UpgradeSlotsData' -notin $setters.DeclaringType.Name -or
       !$literals.Contains('upg_spm_terminator_assaultcannon') -or !$literals.Contains('upg_spm_terminator_hvyflamer')){
        throw 'Missing paired fixed Castellan loadout'
    }
    'PASS: Castellan has separate simulation and authoring loadout writes.'
    if($calls.Where({$_.Name -ceq 'Localize' -and $_.DeclaringType.FullName.StartsWith('KingArt.Localization.')}).Count -or
       'LocalizeString' -cnotin $calls.Name -or 'get__textManager' -cnotin $calls.Name){
        throw 'Broken Patch 2 TextReplacement wrapper or missing text manager'
    }
    'PASS: stock research and building text uses LocalizeString without the TextReplacement wrapper.'
    $wrathCalls=$mod.GetTypes().Where({$_.FullName -match '^BlackTemplars\.Wrath(/|$)'}).Methods.Where({$_.HasBody}).Body.Instructions.Where({$_.Operand -is [Mono.Cecil.MethodReference]}).Operand
    if($wrathCalls.Where({$_.Name -cmatch '^(PayResource|GrantResource|set_CurrentCooldown|TriggerStratagem|ForceTriggerStratagem|NextEntityId|SpawnUnit)$'}).Count){
        throw 'Wrath must rely on native payment and cooldown'
    }
    'Native battle: stock broker, upgrades, research, structures and menu. No forced cast, added command points or direct payment.'
    $gameType=(Open-Metadata "$b\interop\KingArt.GameLib.Public.dll").MainModule.GetType('KingArt.GameLib.Game')
    $ui=(Open-Metadata "$b\interop\Assembly-CSharp.dll").MainModule
    Check-Hook (Find-Method $gameType StartReplay 7) Session.Replay
    Check-Hook (Find-Method $gameType UnloadBattle 0) Session.Unload
    $setup=Find-Method $gameType SetupBattle 9
    if(($setup.Parameters.Name -join ',') -cne 'relayMessageLog,scenarioConfig,battlefieldConfig,battlePlanConfig,battleSetup,isMultiplayerGame,isSavegame,randomSeed,startingTick'){
        throw 'SetupBattle parameter positions changed'
    }
    Check-Hook $setup Session.BeforeSetup
    Check-Hook $setup Session.Setup
    Check-Hook (Find-Method ($battle.GetType('KingArt.BattleLib.Battle')) Dispose 0) Session.Dispose
    Check-Hook (Find-Method ($battle.GetType('KingArt.BattleLib.Upgrades.UpgradeSystem')) Prepare 0) Session.Tick
    Check-Hook (Find-Method ($battle.GetType('KingArt.BattleLib.Control.Actions.StartProductionAction')) Execute 0) ChampionCap.BeforeOrder System.Boolean
    $reaction=Find-Method ($battle.GetType('KingArt.BattleLib.Combat.UnitSystem')) CanModelEnterReaction 4
    if(($reaction.Parameters.Name -join ',') -cne 'modelEntityId,reactionType,sourceEntityId,isModelCharging'){
        throw 'Reaction target/source mismatch'
    }
    Check-Hook $reaction Combat.Resist
    $system=$battle.GetType('KingArt.BattleLib.Production.ProductionSystem')
    Check-Hook (Find-Method $system RegisterProducer 4) NativeProduction.Register System.Boolean
    Check-Hook (Find-Method $system RemoveProducer 2) NativeProduction.Removed
    $panel=Find-Method ($ui.GetType('KingArt.UI.DataBindingItems.InGameHud.ProductionModuleViewModel')) RefreshProductionOptions 0
    Check-Hook $panel NativeProductionPanel.Enter
    Check-Hook $panel NativeProductionPanel.Leave
    $offer=$ui.GetType('KingArt.UI.DataBindingItems.InGameHud.ProductionUnitsViewModel')
    Check-Hook (Find-Method $offer OnHovered 1) RecruitText.Hover
    Check-Hook (Find-Method $offer OnHovered 1) RecruitText.Leave
    Check-Hook (Find-Method $offer UpdateToolTip 0) RecruitText.Refresh
    Check-Hook (Find-Method $offer UpdateToolTip 0) RecruitText.Leave
    $wrath=Find-Method ($battle.GetType('KingArt.BattleLib.Control.Actions.TriggerStratagemAction')) Execute 0
    Check-Hook $wrath Wrath.Before System.Boolean
    Check-Hook $wrath Wrath.After
    $voiceDb=$ui.GetType('KingArt.Audio.ShoutDatabase')
    Check-Hook (Find-Method ($ui.GetType('KingArt.Audio.ShoutTriggerListener')) StratagemExecuted 1) Wrath.Voice System.Boolean
    foreach($api in 'TryGetUnitShoutAssignment','TryGetShoutItem','RequestPlayEntityShout'){
        if($api -cnotin $wrathCalls.Name){throw "Missing captain voice path: $api"}
    }
    if('RequestAbilityShout' -cin $wrathCalls.Name){throw 'Unexpected active ability voice lookup'}
    $skill=$ui.GetType('KingArt.UI.DataBindingItems.InGameHud.Strategem.StratagemSkillViewModel')
    Check-Hook (Find-Method $skill Update 1) WrathArt.Observe
    Check-Hook (Find-Method $skill UpdateTooltip 0) WrathArt.Changed
    Check-Hook (Find-Method $skill OnHovered 1) WrathArt.Hover
    Check-Hook (Find-Method $skill Cleanup 0) WrathArt.Gone
    $card=$ui.GetType('KingArt.UI.DataBindingItems.InGameHud.InfoCard.InfoCardViewModel')
    Check-Hook (Find-Method $card RefreshSelection 0) NativeNames.Selected
    foreach($endpoint in 'Cleanup','Reset'){Check-Hook (Find-Method $card $endpoint 0) NativeNames.Release}
    $building=$ui.GetType('KingArt.UI.DataBindingItems.InGameHud.Construction.ConstructionItemViewModel')
    Check-Hook (Find-Method $building OnHovered 1) NativeNames.Hovered
    Check-Hook (Find-Method $building UpdateToolTip 1) NativeNames.AllowRefresh System.Boolean
    Check-Hook (Find-Method $building UpdateToolTip 1) NativeNames.Refreshed
    $research=$ui.GetType('KingArt.UI.DataBindingItems.InGameHud.Research.ResearchItemViewModel')
    Check-Hook (Find-Method $research Update 1) ChapterTechText.Updated
    Check-Hook (Find-Method $research OnHovered 1) ChapterTechText.Hover
    Check-Hook (Find-Method $research UpdateToolTip 0) ChapterTechText.Redrawn
    foreach($slotType in 'SingleUpgradeSlotItemViewModel','AbilityUpgradeSlotItemViewModel'){
        Check-Hook (Find-Method ($ui.GetType("KingArt.UI.DataBindingItems.InGameHud.$slotType")) OnHovered 1) ChapterTechText.SkillHover
    }
    Check-Hook (Find-Method ($ui.GetType('KingArt.UI.DataBindingItems.InGameHud.SelectedEntityContextMenuViewModel')) UpdateInfo 1) VowHud.Native
    Check-Hook (Find-Method ($ui.GetType('Assets.Code.UI.com.kingart.dow.ui.Party.PlayerSlotViewModel')) RefreshFactionHeroes 1) Roster.Refresh
    Check-Hook (Find-Method ($ui.GetType('Assets.Code.UI.com.kingart.dow.ui.Party.PlayerSlotViewModel')) RefreshFactionHeroes 1) CommanderArt.Refresh
    $model=$ui.GetType('KingArt.Dow.Pool.ModelInstance')
    Check-Hook (Find-Method $model RefreshID 3) Regalia.Assigned
    Check-Hook (Find-Method $model RefreshID 1) Regalia.Refreshed
    Check-Hook (Find-Method ($ui.GetType('Assets.Code.ArmyPainter.ArmyPainterSchemeService')) GetSchemeFromBattleSlotConfig 4) Regalia.LocalScheme
    Check-Hook (Find-Method $model OnReturnInstance 0) Regalia.Release
    "Hook ABI: $($checked.Count) target/callback pairs verified. Metadata only; no native detours exercised."
}finally{
    foreach($meta in $owned){$meta.Dispose()}
    $resolver.Dispose()
}
