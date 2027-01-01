using System;
using System.Collections.Generic;
using System.Threading;
using KingArt.BattleLib;
using KingArt.BattleLib.Abilities;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Data.Actions;
using KingArt.BattleLib.Data.EntityOrders;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Upgrades;
using KingArt.Data;
using Cards=KingArt.Data.AbstractScriptableData<KingArt.Data.UnitData>;
using Skills=KingArt.BattleLib.Data.AbstractSimulationData<KingArt.BattleLib.Data.AbstractAbilitySimulationData>;
using Upgrades=KingArt.BattleLib.Data.AbstractSimulationData<KingArt.BattleLib.Data.UpgradeSimulationData>;

namespace BlackTemplars;

internal static class RosterAbilityAudit
{
    // The native hero's attack, equipment, innate power and attachment slots
    // are separate from its lobby registration. Validate both halves of each
    // slot before looking at the battle's actual installed abilities.
    internal static void Inspect(Commission c, UnitSimulationData unit, UnitData card)
    {
        string phase="publication";
        try {
            string donor=Roster.Donor(c.Id);
            bool sergeant=c.Officer==Triad.Castellan;
            if (Triad.Find(c.Id)!=c || card.Identifier!=c.Id || unit.IsHeroUnit || unit.Faction!=Faction.SpaceMarine ||
                !Cards.TryGetData(donor,out var stock) || stock==null || stock.Identifier!=donor ||
                stock.SimulationData==null || stock.SimulationData.Faction!=Faction.SpaceMarine ||
                stock.SimulationData.IsHeroUnit==sergeant || card.Pointer==stock.Pointer ||
                (sergeant&&donor!="unit_spm_terminator_stormbolter_default") ||
                card.SimulationData?.Pointer!=unit.Pointer || unit.Pointer==stock.SimulationData.Pointer ||
                card.UnitySystemData==null || card.UnitySystemData.Pointer==stock.UnitySystemData?.Pointer ||
                unit.SystemData==null || unit.SystemData.Pointer==stock.SimulationData.SystemData?.Pointer)
                throw new InvalidOperationException("unverified officer pair");

            var (original,sourceUi)=Parts(stock);
            var (gear,ui)=Parts(card);
            if(gear.Pointer==original.Pointer || ui.Pointer==sourceUi.Pointer ||
               gear.SimulationData.Pointer==original.SimulationData.Pointer ||
               ui.SimulationData.Pointer==sourceUi.SimulationData.Pointer)
                throw new InvalidOperationException("shared officer components");
            string report=CheckLayout(c,gear,original,ui,sourceUi,ref phase);
            phase="classification";
            Plugin.Info($"[Triad] {c.Id} paired declarations: {report}; healthBar={ui.HealthBarType}; not a live ability check.");
        }catch(Exception e){
            var cause=e.GetBaseException();
            Plugin.Warn($"[Triad] {c.Id} ability declarations unconfirmed at {phase}: {cause.Message} ({cause.TargetSite?.Name})");
        }
    }

    private static (UpgradeSlotsData,UIEntityData) Parts(UnitData card)
    {
        UpgradeSlotsData? gear=null;
        UIEntityData? ui=null;
        var rows=card.UnitySystemData;
        if(rows==null || rows.Count is <1 or >64)throw new InvalidOperationException("component list");
        for(int i=0;i<rows.Count;i++){
            var p=rows[i];
            if(p?.TryCast<UpgradeSlotsData>() is {} g)
                gear=gear==null?g:throw new InvalidOperationException("ambiguous equipment");
            if(p?.TryCast<UIEntityData>() is {} view)
                ui=ui==null?view:throw new InvalidOperationException("ambiguous UI");
        }
        if(gear?.SimulationData==null||ui?.SimulationData==null)
            throw new InvalidOperationException("missing equipment or UI simulation");
        var sims=card.SimulationData.SystemData;
        if(sims==null||sims.Count is <1 or >64)throw new InvalidOperationException("simulation list");
        int gearLinks=0,uiLinks=0;
        for(int i=0;i<sims.Count;i++){
            var pointer=sims[i]?.Pointer;
            if(pointer==gear.SimulationData.Pointer)gearLinks++;
            if(pointer==ui.SimulationData.Pointer)uiLinks++;
        }
        if(gearLinks!=1||uiLinks!=1)throw new InvalidOperationException("unpaired upgrade or UI simulation");
        return (gear,ui);
    }

    private static string CheckLayout(Commission c,UpgradeSlotsData gear,UpgradeSlotsData original,UIEntityData ui,UIEntityData sourceUi,ref string phase)
    {
        phase="declared slot arrays";
        var slots=gear.UpgradeSlots;
        var sims=gear.SimulationData.UpgradeSlots;
        var donor=original.UpgradeSlots;
        bool sergeant=c.Officer==Triad.Castellan;
        int expected=sergeant?1:5;
        if(slots?.Count!=expected||sims?.Length!=expected||donor?.Count!=expected)
            throw new InvalidOperationException("slot count");
        var seen=new HashSet<string>(StringComparer.Ordinal);
        var active=new List<string>();
        var heroEvents=new List<string>();
        var notes=new List<string>();
        int preinstalled=0,choices=0,grants=0,pending=0;
        void CheckUpgrade(UpgradeData? data,string? id,string? template)
        {
            if(string.IsNullOrEmpty(id) || id!=template || data?.Identifier!=id || data.SimulationData==null)
                throw new InvalidOperationException("upgrade mismatch: "+id);
            if(!seen.Add(id))return; // Default weapons may also be available options.
            var root=data.SimulationData;
            if((root.PauseUpgradeConditions?.Length??0)!=(data.PauseUpgradeConditions?.Count??0))
                throw new InvalidOperationException("pause condition count: "+id);
            var effects=root.UpgradeEffects;
            if((effects?.Length??0)!=(data.UpgradeEffects?.Count??0)||(effects?.Length??0)>64)
                throw new InvalidOperationException("effect count: "+id);
            for(int k=0;k<(effects?.Length??0);k++){
                var assign=effects![k]?.TryCast<AssignAbilityActionConfigSimulationData>();
                var author=data.UpgradeEffects![k]?.TryCast<AssignAbilityActionConfigData>();
                if(assign==null&&author==null)continue;
                var ability=author?.Ability;
                string location=$"ability assignment: {id}[{k}]";
                if(assign==null || string.IsNullOrEmpty(assign.AbilityIdentifier))
                    throw new InvalidOperationException(location+" missing simulation grant");
                string name=assign.AbilityIdentifier;
                if(ability==null)notes.Add(name+":author unavailable");
                else if(ability.Identifier!=name)
                    throw new InvalidOperationException($"{location} author={ability.Identifier}, grant={name}");
                grants++;
                // Some authoring objects are only partially alive during publication.
                // Prefer the battle registry; never dereference a Unity fake-null.
                AbstractAbilitySimulationData? power=null;
                if(Skills.TryGetEntry(name,out var entry)&&entry!=null){
                    if(entry.Identifier!=name)
                        throw new InvalidOperationException($"{location} {name}: index={entry.Identifier}/{entry.Type}");
                    power=entry;
                }else{
                    notes.Add(name+":not indexed");
                    try{if(ability!=null)power=ability.GetSimulationData();}
                    catch(Exception e){notes.Add(name+":linked read "+e.GetBaseException().GetType().Name);}
                    if(power==null){pending++;notes.Add(name+":no linked or indexed record");continue;}
                }
                if(power.Identifier!=name||power.Type!=assign.AbilityType)
                    throw new InvalidOperationException($"{location} grant={name}/{assign.AbilityType}, simulation={power.Identifier}/{power.Type}");
                if(power.Execution==AbilityExecution.Active)active.Add(power.Identifier);
                if(ability==null)continue;
                try{
                    int authored=ability.ExecutionConditions?.Count??0, simulated=power.ExecutionConditions?.Length??0;
                    if(authored!=simulated)notes.Add($"{name}:conditions={authored}/{simulated}");
                    var events=ability.RegisterOnMessageActions;
                    if(events!=null&&events.Count<=64)
                        for(int j=0;j<events.Count;j++)
                            if(events[j]?.TryCast<OnHeroMeleeDamageTriggeredActionData>()!=null)heroEvents.Add(power.Identifier);
                }catch(Exception e){notes.Add(name+":author metadata "+e.GetBaseException().GetType().Name);}
            }
        }
        for(int i=0;i<slots.Count;i++){
            phase=$"slot {i}";
            var slot=slots[i];var native=sims[i];var source=donor[i];
            if(slot==null||native==null||source==null||slot.SlotTag!=native.SlotTag||slot.SlotTag!=source.SlotTag||
               slot.SlotType!=native.SlotType||slot.SlotType!=source.SlotType||
               slot.IgnoreUpgradeActions!=native.IgnoreUpgradeActions||slot.IgnoreUpgradeActions!=source.IgnoreUpgradeActions)
                throw new InvalidOperationException("slot pair "+i);
            if(sergeant&&(slot.SlotTag!="equipment"||(int)slot.SlotType!=2))
                throw new InvalidOperationException("expected Terminator equipment loadout");
            if(slot.PreInstalledUpgradeData!=null || source.PreInstalledUpgradeData!=null ||
               !string.IsNullOrEmpty(native.PreInstalledUpgradeIdentifier)){
                phase=$"slot {i} preset {native.PreInstalledUpgradeIdentifier}";
                CheckUpgrade(slot.PreInstalledUpgradeData,native.PreInstalledUpgradeIdentifier,source.PreInstalledUpgradeData?.Identifier);
                preinstalled++;
            }
            phase=$"slot {i} choices";
            int n=slot.AvailableUpgradeOptions?.Count??0;
            if(n>32||n!=(native.AvailableUpgradeOptions?.Count??0)||
               (sergeant ? n!=0||source.AvailableUpgradeOptions?.Count!=2 : n!=(source.AvailableUpgradeOptions?.Count??0)))
                throw new InvalidOperationException("option count "+i);
            for(int j=0;j<n;j++){
                phase=$"slot {i} choice {j}";
                var option=slot.AvailableUpgradeOptions![j];
                var rule=native.AvailableUpgradeOptions![j];
                var originalOption=source.AvailableUpgradeOptions![j];
                if(option==null||rule==null||originalOption==null)
                    throw new InvalidOperationException($"missing upgrade option slot={i}, choice={j}");
                if((option.UpgradeConditions?.Count??0)!=(rule.Conditions?.Length??0))
                    throw new InvalidOperationException("option conditions "+rule.UpgradeDataIdentifier);
                CheckUpgrade(option.Upgrade,rule.UpgradeDataIdentifier,originalOption.Upgrade?.Identifier);
                choices++;
            }
        }
        phase="command grid";
        var commands=ui.SimulationData.CommandGridElements;
        if(commands==null||commands.Count>32||commands.Count!=sourceUi.SimulationData.CommandGridElements?.Count||
           string.IsNullOrEmpty(ui.SimulationData.AttachAbilityIdentifier)!=sergeant||
           (!sergeant&&ui.SimulationData.AttachAbilityIdentifier!=sourceUi.SimulationData.AttachAbilityIdentifier))
            throw new InvalidOperationException("command grid mismatch");
        var orders=new HashSet<string>(StringComparer.Ordinal);
        for(int i=0;i<commands.Count;i++){
            phase=$"command row {i}";
            // Empty cells and unused command entries may be null placeholders.
            // The two required native orders are still verified below.
            var row=commands[i]?.Orders;
            if(row==null||row.Count>32)continue;
            for(int j=0;j<row.Count;j++)
                if(row[j]?.TryCast<ExecuteAbilityOrderSimulationData>()?.SimulationAbilityData?.Identifier is {} name)
                    orders.Add(name);
        }
        phase="grant summary";
        if(pending>0)throw new InvalidOperationException($"slots={slots.Count}, grants={grants}, pending={pending}: "+string.Join(",",notes));
        if(sergeant){
            if(preinstalled!=0||choices!=0||grants!=0||seen.Count!=0||
               !orders.SetEquals(new[]{"abi_com_retreat","abi_spm_general_unit_reinforcement_slow"}))
                throw new InvalidOperationException($"unexpected Terminator loadout: choices={choices}, grants={grants}, orders={orders.Count}");
            return "Terminator sergeant: slots=1, preset=0, options=0, grants=0, nativeOrders=2";
        }
        if(preinstalled!=3 || seen.Count!=11 || grants!=9 || active.Count!=(c.Officer==Triad.Marshal?4:3) ||
           choices!=(c.Officer==Triad.Chaplain?8:9) ||
           !orders.Contains("abi_com_retreat")||!orders.Contains("abi_com_general_hero_reinforcement"))
            throw new InvalidOperationException($"unexpected layout: preset={preinstalled}, options={choices}, unique={seen.Count}, grants={grants}, active={active.Count}, orders={orders.Count}");
        return $"slots={slots.Count}, preset={preinstalled}, options={choices}, unique={seen.Count}, grants={grants}, "+
            $"activeCandidates=[{string.Join(",",active)}], heroMeleeEvent=[{string.Join(",",heroEvents)}], nativeOrders={orders.Count}, "+
            $"unconfirmed=[{string.Join(",",notes)}]";
    }

    private sealed class Monitor
    {
        internal readonly IntPtr Battle;
        internal Il2CppSystem.Collections.Generic.List<int>? Ids;
        internal Il2CppSystem.Collections.Generic.List<UpgradeOptionModel>? All,Available;
        internal readonly Dictionary<string,string> Last=new(StringComparer.Ordinal);
        internal int Next,Lines;
        internal Monitor(IntPtr battle){Battle=battle;}
    }
    private static Monitor? monitor;
    internal static void Reset()=>Interlocked.Exchange(ref monitor,null);

    // Simulation thread only. No activation, condition evaluation, purchases
    // or native object writes. A change in the live loadout emits one receipt.
    internal static void Observe(Battle b,int slot,int hz,int tick)
    {
        try{
            if(hz is <1 or >1000 || tick<0 || !Session.Active || Session.Hero!=Roster.Helbrecht || Session.Slot!=slot ||
               slot<=0 || b._isMultiplayerGame || Session.Battle?.Pointer!=b.Pointer)return;
            var m=Volatile.Read(ref monitor);
            if(m==null||m.Battle!=b.Pointer)Volatile.Write(ref monitor,m=new Monitor(b.Pointer));
            if(tick<m.Next||m.Lines>=48)return;
            m.Next=tick+3*hz;
            var side=(BattleSlotId)slot;
            if(b._battleParticipantSystem?.LocalBattleSlotId!=side ||
               b._battleParticipantSystem.GetFaction(side)!=Faction.SpaceMarine ||
               b._upgradeSystem==null||b._unitSystem==null)return;
            m.Ids??=new();
            m.Ids.Clear();
            b._unitSystem.GetBattleSlotUnitsEntityIds(side,m.Ids);
            if(m.Ids.Count is <1 or >8192)return;
            // The lobby alias is not a battlefield entity. Retain one receipt per
            // officer, plus the lowest and highest Crusader IDs for new recruits.
            string primaryId=Roster.Donor(Roster.Helbrecht);
            var sample=new Dictionary<string,KingArt.BattleLib.Entities.Unit>(StringComparer.Ordinal);
            KingArt.BattleLib.Entities.Unit? newest=null;
            for(int i=0;i<m.Ids.Count;i++){
                int id=m.Ids[i];
                if(id<0||!b._unitSystem.TryGetUnit(id,out KingArt.BattleLib.Entities.Unit u)||u==null||u.EntityId!=id||
                   u.BattleSlotId!=side||u.IsMarkedForDelayedDeath)continue;
                string key=u.Identifier;
                bool primary=key==primaryId;
                if(!primary && key!=Roster.Crusaders && (Triad.Find(key) is not {} c||!Triad.AllowedRole(Session.Hero,c)))continue;
                if(u.Data==null||u.Data.Identifier!=key||u.Data.IsHeroUnit!=primary||u.Data.Faction!=Faction.SpaceMarine)continue;
                if(!sample.TryGetValue(key,out var previous)||id<previous.EntityId)sample[key]=u;
                if(key==Roster.Crusaders&&(newest==null||id>newest.EntityId))newest=u;
            }
            if(newest!=null&&newest.EntityId!=sample[Roster.Crusaders].EntityId)
                sample[Roster.Crusaders+":latest"]=newest;
            foreach(var pair in sample){
                if(m.Lines>=48)break;
                var u=pair.Value;
                string state;
                try{state=$"entity={u.EntityId} "+LiveState(m,b,side,u.EntityId,u.Data);}
                catch(Exception e){state=$"entity={u.EntityId} read unavailable: "+e.GetBaseException().Message;}
                if(m.Last.TryGetValue(pair.Key,out string? before)&&before==state)continue;
                m.Last[pair.Key]=state;m.Lines++;
                Plugin.Info($"[Triad] live {u.Identifier} tick={tick} {state}; UI and target not tested.");
            }
        }catch(Exception e){
            var m=Volatile.Read(ref monitor);
            if(m!=null)m.Next=int.MaxValue;
            Plugin.Warn("[Triad] live ability sampling suspended: "+e.GetBaseException().Message);
        }
    }

    private static string LiveState(Monitor m,Battle b,BattleSlotId side,int id,UnitSimulationData data)
    {
        var upgrades=b._upgradeSystem;
        if(!upgrades.TryGetEntityUpgrades(id,out var entity)||entity==null||entity.EntityId!=id||entity.BattleSlotId!=side)
            return "no local entity upgrade record";
        var slots=upgrades.GetUpgradeSlots(id);
        if(slots==null||slots.Length is <1 or >32)return "no verified slots";
        var all=m.All??=new();
        var available=m.Available??=new();
        all.Clear();available.Clear();
        bool listed=upgrades.TryGetAllUpgradeOptions(side,id,all);
        bool offered=upgrades.TryGetAvailableUpgradeOptions(side,id,available);
        var current=new List<string>();
        var powers=new List<string>();
        var locked=new List<string>();
        var catalog=new List<string>();
        var choices=new List<string>();
        var foreign=new List<string>();
        if(listed && all.Count<=64)
            for(int i=0;i<all.Count;i++){
                var option=all[i];
                if(option==null)continue;
                catalog.Add(option.SlotTag+":"+option.Identifier);
                if(option.Faction!=Faction.SpaceMarine)foreign.Add(option.Identifier+":"+option.Faction);
                if(option.Status!=UpgradeOptionModel.UpgradeOptionStatus.Visible)
                    locked.Add(option.Identifier+":"+option.Status+
                        (option.Status==UpgradeOptionModel.UpgradeOptionStatus.Locked?"/"+option.LockedReason:""));
            }
        if(offered && available.Count<=64)
            for(int i=0;i<available.Count;i++)
                if(available[i] is {} choice&&!choices.Contains(choice.Identifier))choices.Add(choice.Identifier);
        var skills=b._abilitySystem;
        void ReadPower(string name, AssignAbilityActionConfigSimulationData? grant=null)
        {
            if(skills==null || string.IsNullOrEmpty(name))return;
            bool indexed=Skills.TryGetEntry(name,out var asset)&&asset!=null&&asset.Identifier==name;
            if(!indexed&&grant==null){powers.Add(name+":unresolved");return;}
            if(indexed&&asset!.Execution!=AbilityExecution.Active && name!="abi_spm_termcptuniq_aoc_onhit_new")return;
            var type=grant?.AbilityType??asset!.Type;
            string status="not observed on owner";
            if(skills.HasAbility(type,id,name,out var handle,true)&&
               skills.TryGetAbility(type,handle,out var live)&&live!=null&&
               live.OwnerEntityId==id&&live.Identifier==name){
                status=$"{live.State}, enabled={live.Enabled}, conditions={live.ExecutionConditionsValid}";
                if(!live.Enabled)status+=", reason="+live.AbilityDisableReason;
            }
            powers.Add(name+":"+status+(!indexed?" (not indexed)":asset!.Execution==AbilityExecution.Active?"":" (passive; event delivery not tested)"));
        }
        for(int i=0;i<slots.Length;i++){
            var s=slots[i];
            if(s==null)continue;
            if(!s.IsInstalled()){current.Add(s.SlotTag+":empty");continue;}
            string key=s._installedUpgradeIdentifier;
            if(string.IsNullOrEmpty(key)){current.Add(s.SlotTag+":unresolved");continue;}
            current.Add(s.SlotTag+":"+key);
            if(!Upgrades.TryGetEntry(key,out var up)||up?.UpgradeEffects==null||up.UpgradeEffects.Length>64)continue;
            var effects=up.UpgradeEffects;
            for(int j=0;j<effects.Length;j++){
                if(effects[j]?.TryCast<AssignAbilityActionConfigSimulationData>() is {} grant)ReadPower(grant.AbilityIdentifier,grant);
            }
        }
        if(skills==null)powers.Add("ability system unavailable");
        if(Triad.Find(data.Identifier)?.Officer==Triad.Castellan)ReadPower("abi_spm_general_unit_reinforcement_slow");
        else if(data.Identifier!=Roster.Crusaders)ReadPower("abi_com_general_hero_reinforcement");
        ReadPower("abi_com_retreat");
        var components=data.SystemData;
        if(components!=null&&components.Count<=64)
            for(int i=0;i<components.Count;i++)
                if(components[i]?.TryCast<UIEntitySimulationData>()?.AttachAbilityIdentifier is { Length:>0 } attach)
                    ReadPower(attach);
        return $"slots={slots.Length}, options={(listed?all.Count:"n/a")}, available={(offered&&available.Count<=64?choices.Count:"n/a")}, "+
            $"catalog=[{string.Join(",",catalog)}], choices=[{string.Join(",",choices)}], nonMarine=[{string.Join(",",foreign)}], "+
            $"restricted=[{string.Join(",",locked)}], installed=[{string.Join(",",current)}], abilities=[{string.Join("; ",powers)}]";
    }
}
