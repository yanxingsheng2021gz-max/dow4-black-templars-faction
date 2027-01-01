using System;
using System.Collections.Generic;
using System.Threading;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using KingArt.BattleLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Data.Conditions;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Systems;
using KingArt.Data;
using KingArt.ListWrapper;
using Ids=Il2CppSystem.Collections.Generic.List<int>;
using ProductionId=KingArt.BattleLib.Production.ProductionOptionId;
using Status=KingArt.BattleLib.Production.ProductionOptionModel.ProductionOptionStatus;
using Reason=KingArt.BattleLib.Production.ProductionOptionModel.ProductionOptionLockedReason;
using Cards=KingArt.Data.AbstractScriptableData<KingArt.Data.UnitData>;
using Structures=KingArt.Data.AbstractScriptableData<KingArt.Data.StructureData>;
using Amount=KingArt.BattleLib.Data.Conditions.HasUnitAmountConditionSimulationData;

namespace BlackTemplars;

internal static class Commissions
{
    // The kit removes the HeroData component, but Patch 2 also carries a
    // separate root flag. Only change a detached clone. Never edit the donor.
    internal static void Specialize(Commission c,UnitSimulationData unit,UnitData card,bool publish)
    {
        string donor=Roster.Donor(c.Officer);
        if(!Cards.TryGetData(donor,out var source)||source==null||source.Identifier!=donor||
           source.SimulationData==null||!source.SimulationData.IsHeroUnit||source.SimulationData.Pointer==unit.Pointer||
           unit.Faction!=Faction.SpaceMarine||unit.GetVehicleMemberCount()!=1||unit.SystemData==null||
           unit.SystemData.Pointer==source.SimulationData.SystemData.Pointer)
            throw new InvalidOperationException("Unverified commander donor: "+c.Id);
        unit.IsHeroUnit=false;
        if(!publish)return;
        if(card==null||card.Pointer==source.Pointer||card.SimulationData?.Pointer!=unit.Pointer||
           card.Identifier!=c.Id||unit.IsHeroUnit||!source.SimulationData.IsHeroUnit||
           card.UnitySystemData?.Pointer==source.UnitySystemData?.Pointer||card.UnitySystemData==null)
            throw new InvalidOperationException("Unsafe officer card: "+c.Id);
        int upgrade=0,pop=0,links=0;
        for(int i=0;i<card.UnitySystemData.Count;i++){
            var part=card.UnitySystemData[i];
            if(part.TryCast<HeroData>()!=null)throw new InvalidOperationException("Secondary hero slot collision: "+c.Id);
            if(part.TryCast<UpgradeSlotsData>()!=null)upgrade++;
            if(part.TryCast<AbilityLinkData>()!=null)links++;
            if(part.TryCast<PopulationCostOptionData>()?.SimulationData?.Amount==6)pop++;
        }
        if(upgrade!=1||pop!=1)throw new InvalidOperationException("Missing officer equipment or population: "+c.Id);
        card.DisplayName=Roster.Title(c.Id,Plugin.Chinese);
        Plugin.Info($"[Triad] {c.Id}: non-hero, one private upgrade component, direct links={links}, population=6.");
    }

    private static ConditionDataList ListOfConditions()=>new(){
        _list=new Il2CppSystem.Collections.Generic.List<AbstractConditionConfigData>()
    };
    private static UnitData RequireUnit(string id)
    {
        if(!Cards.TryGetData(id,out var unit)||unit==null||unit.Identifier!=id||unit.Faction!=Faction.SpaceMarine||
           unit.SimulationData==null||unit.SimulationData.IsHeroUnit)
            throw new InvalidOperationException("Missing commander variant "+id);
        return unit;
    }
    internal static bool Bind(UnitBuildOptionData row,string primary,Commission c)
    {
        if(!Triad.AllowedRole(primary,c)||row.Id!=Roster.Keep+"_"+c.Id||row.Unit==null||
           row.Unit.Pointer!=RequireUnit(c.Id).Pointer)return false;
        var sim=row.SimulationData;
        if(sim==null||sim.UnitIdentifier!=c.Id||sim.SpawnsBuildingInsteadOfUnit||
           (sim.Conditions?.Length??0)!=0||(row.Conditions?.Count??0)!=0)return false;
        var labels=ListOfConditions();
        var rules=new List<AbstractConditionData>();
        string uid="bt5_"+Array.IndexOf(Triad.All,c)+"_";
        void Add(AbstractConditionConfigData card,AbstractConditionData rule)
        {
            if(card.AbstractSimulationData?.Pointer!=rule.Pointer)throw new InvalidOperationException("Unpaired commander rule.");
            labels.Add(card);rules.Add(rule);
        }
        for(int i=0;i<c.Tier;i++){
            // AND between building families; OR between the two stages of each family.
            var group=new OrConditionSimulationData{UniqueId=uid+"core"+i,Conditions=new(2)};
            var stages=ListOfConditions();
            for(int stage=0;stage<2;stage++){
                string id=stage==0?Triad.Cores[i]:Triad.Advanced[i];
                if(!Structures.TryGetData(id,out var building)||building==null||building.Identifier!=id||
                   building.Faction!=Faction.SpaceMarine)return false;
                var test=new HasStructureConditionSimulationData{
                    UniqueId=group.UniqueId+"_s"+(stage+1),Amount=1,StructureIdentifier=id,IncludesAllStructuresPhases=false,
                    Inverse=false,ValidateTargetInstead=false
                };
                test._finishedStructures??=new Il2CppSystem.Collections.Generic.List<StructureId>();
                stages.Add(new HasStructureConditionData{Id=test.UniqueId,Structure=building,SimulationData=test,DisplayInToolTip=false});
                group.Conditions[stage]=test;
                if(stages[stage].AbstractSimulationData?.Pointer!=group.Conditions[stage].Pointer)return false;
            }
            Add(new OrConditionData{Id=group.UniqueId,OrConditions=stages,SimulationData=group,DisplayInToolTip=false},group);
        }
        foreach(var other in Triad.All){
            if(other.Officer==primary||!Triad.Conflicts(c,other))continue;
            var test=new Amount{
                UniqueId=uid+"limit"+Array.IndexOf(Triad.All,other),UnitIdentifier=other.Id,Amount=1,
                Source=Amount.UnitSource.All,Comparison=Amount.CompareType.LessThan
            };
            Add(new HasUnitAmountConditionData{
                Id=test.UniqueId,UnitData=RequireUnit(other.Id),SimulationData=test,DisplayInToolTip=false
            },test);
        }
        row.Conditions=labels;
        sim.Conditions=new Il2CppReferenceArray<AbstractConditionData>(rules.ToArray());
        row.HideIfConditionsFail=true;
        return row.HideIfConditionsFail&&row.Conditions.Count==rules.Count&&sim.Conditions.Length==rules.Count;
    }

    private sealed class Progress
    {
        internal readonly IntPtr Battle;
        internal readonly BattleSlotId Side;
        internal readonly string Primary;
        internal readonly Ids Ids=new();
        internal readonly List<int> Keeps=new();
        internal readonly Dictionary<(int Hq,string Offer),ProductionId> Options=new();
        internal readonly int[] RetryAfter=new int[Triad.All.Length];
        internal Commission? Second;
        internal int Hidden,NextSync,IssuedSeats,IssuedTick=-1,Errors;
        internal Progress(IntPtr battle,BattleSlotId side,string primary){
            Battle=battle;Side=side;Primary=primary;
        }
    }
    private static Progress? current;
    internal static void Reset()=>Interlocked.Exchange(ref current,null);
    internal static void Forget(Battle b)
    {
        var p=Volatile.Read(ref current);
        if(p!=null&&p.Battle==b.Pointer)Interlocked.CompareExchange(ref current,null,p);
    }

    private static Progress? Local(Battle b,BattleSlotId side)
    {
        if(!Session.Active||!Triad.Primary(Session.Hero)||(int)side!=Session.Slot||b.Pointer==IntPtr.Zero||
           Session.Battle?.Pointer!=b.Pointer||Battle.Instance?.Pointer!=b.Pointer||b._isMultiplayerGame||
           b._battleParticipantSystem?.LocalBattleSlotId!=side||
           b._battleParticipantSystem.GetFaction(side)!=Faction.SpaceMarine)return null;
        var p=Volatile.Read(ref current);
        if(p==null||p.Battle!=b.Pointer){
            var next=new Progress(b.Pointer,side,Session.Hero);
            if(Interlocked.CompareExchange(ref current,next,p)!=p)return null;
            p=next;
        }
        return p.Side==side&&p.Primary==Session.Hero?p:null;
    }

    private static void ObserveSecond(Battle b,Progress p)
    {
        if(p.Second!=null)return;
        var units=b._unitSystem;
        Commission? candidate=null;
        foreach(var c in Triad.All){
            if(c.Tier!=2)continue;
            int count=units.GetUnitCountForBattleSlotWithIdentifier(p.Side,c.Id);
            if(count==0)continue;
            if(count!=1||candidate!=null||!Triad.AllowedRole(p.Primary,c))return;
            candidate=c;
        }
        if(candidate==null)return;
        // Never unlock III from a cached count, queued order or opponent's unit alone.
        p.Ids.Clear();
        units.GetBattleSlotUnitsEntityIds(p.Side,p.Ids);
        if(p.Ids.Count is <1 or >8192)return;
        for(int i=0;i<p.Ids.Count;i++){
            int id=p.Ids[i];
            if(id<=0||!units.TryGetUnit(id,out KingArt.BattleLib.Entities.Unit unit)||unit==null||unit.EntityId!=id||
               unit.BattleSlotId!=p.Side||unit.Identifier!=candidate.Id||unit.IsMarkedForDelayedDeath)continue;
            p.Second=candidate;
            p.NextSync=0;
            Plugin.Info($"[Triad] seat II confirmed: {candidate.Id}, entity={id}, slot={(int)p.Side}, tick={b.CurrentTick}.");
            return;
        }
    }

    private static int Scan(Battle b,Progress p)
    {
        var buildings=b._structureSystem;
        p.Keeps.Clear();
        p.Ids.Clear();
        buildings.GetBattleSlotStructuresEntityIds(p.Side,p.Ids);
        if(p.Ids.Count is <1 or >4096)return 0;
        int mask=0;
        for(int i=0;i<p.Ids.Count;i++){
            int id=p.Ids[i];
            if(!buildings.IsStructure(id,out var s)||buildings.GetBattleSlotId(s)!=p.Side||
               !buildings.IsConstructionFinished(s)||buildings.GetCurrentPhase(s)!=StructurePhase.FinishedStructure)continue;
            string key=buildings.GetIdentifier(s);
            if(key==Triad.NativeKeep)p.Keeps.Add(id);
            else mask|=Triad.Core(key);
        }
        return mask;
    }

    // A Terminator squad is not a duplicate of its single-model officer.
    private static string CombatId(string id)=>id!=Roster.Castellan&&Triad.Primary(id)?Roster.Donor(id):id;
    private static bool Available(Battle b,Progress p,int mask,Commission c)=>
        Triad.CanBuy(p.Primary,p.Second,c,mask,
            id=>b._unitSystem.GetUnitCountForBattleSlotWithIdentifier(p.Side,CombatId(id)),
            id=>b._productionSystem.GetUnitInProductionCountForBattleSlotWithIdentifier(p.Side,CombatId(id)));

    // Use player-scoped native status, never a shared definition. Buildings and
    // occupancy remain native conditions. Only release a hide this match owns.
    private static void Sync(Battle b,Progress p,int mask,int index)
    {
        var c=Triad.All[index];
        if(!Triad.AllowedRole(p.Primary,c)||b.CurrentTick<p.RetryAfter[index])return;
        bool show=Triad.Assigned(p.Primary,p.Second,c);
        int bit=1<<index;
        bool ours=(p.Hidden&bit)!=0;
        if(show&&(!ours||!Available(b,p,mask,c)))return;
        var production=b._productionSystem;
        bool change=false;
        foreach(int hq in p.Keeps){
            if(!production.IsProductionProvider(hq,out var owner)||(int)owner<0)return;
            var producer=production.GetProductionProvider(owner);
            if(producer==null||producer.EntityId!=hq||producer.BattleSlotId!=p.Side)return;
            // Some lookup paths enumerate only visible options. Revalidate the
            // prior model against its provider and private ID before reuse.
            if(!production.TryGetProductionOptionModelId(owner,c.Id,out var id)&&
               (!ours||!p.Options.TryGetValue((hq,c.Id),out id)))return;
            if(id==ProductionId.Invalid||!production.TryGetActiveProductionOption(id,out var opt)||opt==null||
               opt.ProductionProviderId!=owner||opt.Identifier!=c.Id||opt.SpawnsBuildingInsteadOfUnit||
               (int)opt.ConditionsModelId<0)return;
            p.Options[(hq,c.Id)]=id;
            if(show&&!b._conditionSystem.IsConditionValid(opt.ConditionsModelId))return;
            if(opt.Status==Status.Hidden){
                if(!ours||opt.LockedReason!=Reason.TemporarilyLocked)return;
                change|=show;
            }else if(opt.Status==Status.Visible)change|=!show;
            else return; // Never override a scenario or mission lock.
        }
        if(change){
            if(Volatile.Read(ref current)!=p||Session.Battle?.Pointer!=p.Battle)return;
            var target=show?Status.Visible:Status.Hidden;
            production.SetProductionOptionStatus(c.Id,p.Side,target,Reason.TemporarilyLocked);
            // Preserve the receipt if the native view applies our change at
            // the next simulation boundary, not synchronously with this call.
            if(!show)p.Hidden|=bit;
            foreach(int hq in p.Keeps){
                if(!production.TryGetActiveProductionOption(p.Options[(hq,c.Id)],out var updated)||
                   updated==null||updated.Identifier!=c.Id||updated.Status!=target){
                    p.RetryAfter[index]=b.CurrentTick+Math.Max(2,SimulationConversionUtil.SecondsToTicks(1f));
                    if(p.Errors++<3)Plugin.Warn($"[Triad] HQ status unconfirmed for {c.Id} on {hq}.");
                    return;
                }
            }
            Plugin.Info($"[Triad] HQ slot={(int)p.Side} {c.Id} shown={show}.");
        }
        if(show)p.Hidden&=~bit;
    }

    internal static void Observe(Battle b)
    {
        try{
            var p=Local(b,(BattleSlotId)Session.Slot);
            if(p==null)return;
            ObserveSecond(b,p);
            if(b.CurrentTick<p.NextSync)return;
            p.NextSync=b.CurrentTick+Math.Max(2,SimulationConversionUtil.SecondsToTicks(.5f));
            int mask=Scan(b,p);
            if(p.Keeps.Count==0)return;
            for(int i=0;i<Triad.All.Length;i++)Sync(b,p,mask,i);
        }catch(Exception e){
            if(Volatile.Read(ref current) is {} p&&p.Errors++<3)Plugin.Warn("[Triad] HQ status check: "+e.GetBaseException().Message);
        }
    }

    // Simulation-side authoritative recheck across every HQ, immediately
    // before native payment. No write to price, resources or refund counters.
    internal static bool CanOrder(Battle b,BattleSlotId side,int hq,Commission c)
    {
        var p=Local(b,side);
        if(p==null||!Triad.AllowedRole(p.Primary,c))return false;
        int seat=1<<c.Tier;
        if(p.IssuedTick==b.CurrentTick&&(p.IssuedSeats&seat)!=0)return false;
        ObserveSecond(b,p);
        int mask=Scan(b,p);
        if(!p.Keeps.Contains(hq)||!Available(b,p,mask,c)||Volatile.Read(ref current)!=p)return false;
        // Two buildings can issue in the same simulation tick before the
        // production count cache is refreshed. The native count takes over next tick.
        if(p.IssuedTick!=b.CurrentTick)p.IssuedSeats=0;
        p.IssuedTick=b.CurrentTick;
        p.IssuedSeats|=seat;
        Plugin.Info($"[Triad] authorized {c.Id} at tick {p.IssuedTick}, cores={Triad.Count(mask)}, base={c.Req}/{c.Power}/{c.Seconds}s.");
        return true;
    }
}
