using System;
using System.Collections.Generic;
using System.Threading;
using KingArt.BattleLib;
using KingArt.BattleLib.Combat;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Systems;
using KingArt.BattleLib.Upgrades;

namespace BlackTemplars;

// These samples describe what the map actually spawned. A missing captain
// is not an instruction to produce one or pay for him.
internal static class Opening
{
    private static readonly int[] Times={3,30,90,180};
    private sealed class Watch
    {
        internal readonly Battle Battle;
        internal readonly int Hz;
        internal readonly BattleSlotId Side;
        internal readonly bool Selected;
        internal int Index;
        internal Watch(Battle b,BattleSlotId side,bool selected){
            Battle=b;Side=side;Selected=selected;Hz=SimulationConversionUtil.SecondsToTicks(1);
        }
    }
    private static Watch? pending;
    internal static void Begin(Battle b)
    {
        Stop();
        try{
            var setup=b.BattleSetup;
            if(setup==null||b._isMultiplayerGame)return;
            int local=NativeChapter.Local(setup);
            var side=(BattleSlotId)local;
            if(local<=0||!NativeChapter.Owns(b,side)||!setup.TryGetBattleSlotByID(side,out var row)||
               row==null||row.BattleSlotId!=side||row.ChosenFaction!=Faction.SpaceMarine)return;
            var picks=row.ChosenHeroIdentifiers;
            if(picks?.Count>1||picks?.Count==1&&picks[0]!=NativeChapter.Captain)return;
            var probe=new Watch(b,side,picks?.Count==1);
            if(probe.Hz is >0 and <=1000)Volatile.Write(ref pending,probe);
        }catch(Exception e){Plugin.Warn("[BT Opening] observation unavailable: "+e.GetBaseException().Message);}
    }
    internal static void Stop()=>Interlocked.Exchange(ref pending,null);
    internal static void Dispose(Battle b){
        var probe=Volatile.Read(ref pending);
        if(probe?.Battle.Pointer==b.Pointer)Interlocked.CompareExchange(ref pending,null,probe);
    }
    internal static void Tick(UpgradeSystem caller)
    {
        var probe=Volatile.Read(ref pending);
        if(probe==null)return;
        try{
            var b=probe.Battle;
            if(probe.Index>=Times.Length||b._isMultiplayerGame){
                Interlocked.CompareExchange(ref pending,null,probe);return;
            }
            if(b._upgradeSystem?.Pointer!=caller.Pointer)return;
            int tick=b.CurrentTick;
            if(tick<probe.Hz*Times[probe.Index])return;
            while(probe.Index+1<Times.Length&&tick>=probe.Hz*Times[probe.Index+1])probe.Index++;
            int time=Times[probe.Index++];
            if(probe.Index>=Times.Length)Interlocked.CompareExchange(ref pending,null,probe);
            if(!NativeReadback.Local(b,probe.Side))return;
            if(time!=3)NativeReadback.Sample(b,probe.Side);
            Observe(probe,time,tick);
        }catch(Exception e){
            Plugin.Warn("[BT Opening] sample unavailable, gameplay unchanged: "+e.GetBaseException().Message);
        }
    }
    private static void Observe(Watch probe,int time,int tick)
    {
        var b=probe.Battle;
        var side=probe.Side;
        var units=b._unitSystem;
        var prod=b._productionSystem;
        var buildings=b._structureSystem;
        string prefix=$"[BT Opening] t={time}s slot={(int)side} tick={tick}";
        if(units==null||prod==null||buildings==null){
            Plugin.Warn(prefix+" check=systems-unavailable");return;
        }
        var ids=new Il2CppSystem.Collections.Generic.List<int>();
        units.GetBattleSlotUnitsEntityIds(side,ids);
        if(ids.Count is <0 or >8192)return;
        const string infiltrators="unit_spm_infiltrat_boltcarbine_default";
        string tracked=time==3?infiltrators:Roster.Crusaders;
        int cap=0,ready=0,squads=0,configured=0,living=0,heroes=0,marshal=0;
        var roster=new Dictionary<string,int>();
        for(int i=0;i<ids.Count;i++){
            int e=ids[i];
            if(e<=0||!units.TryGetUnit(e,out KingArt.BattleLib.Entities.Unit u)||u==null||
               u.EntityId!=e||u.BattleSlotId!=side||u.IsMarkedForDelayedDeath)continue;
            string name=u.Identifier;
            if(string.IsNullOrEmpty(name))continue;
            if(time==3)roster[name]=roster.GetValueOrDefault(name)+1;
            if(u.Data?.IsHeroUnit==true){
                heroes++;
                if(name==NativeChapter.Captain)marshal++;
            }
            if(name!=tracked)continue;
            squads++;
            configured+=u.Data?.GetStaticMemberCount()??0;
            living+=u.GetAliveMemberCount(UnitAttachmentTargeting.MainOnly);
            if(b._conquerSystem?.TryGetConquerorId(e,out _)==true)cap++;
            if(b._conquerSystem?.CanConquer(e)==true)ready++;
        }
        ids.Clear();
        buildings.GetBattleSlotStructuresEntityIds(side,ids);
        if(ids.Count is <0 or >4096)return;
        int cores=0;
        var sites=new Dictionary<string,int>();
        for(int i=0;i<ids.Count;i++){
            if(!buildings.IsStructure(ids[i],out var s)||buildings.GetBattleSlotId(s)!=side)continue;
            string key=buildings.GetIdentifier(s);
            if(string.IsNullOrEmpty(key)||!key.StartsWith("bdg_spm_",StringComparison.Ordinal))continue;
            sites[key]=sites.GetValueOrDefault(key)+1;
            if(buildings.IsConstructionFinished(s)&&buildings.GetCurrentPhase(s)==StructurePhase.FinishedStructure)
                cores|=Triad.Core(key);
        }
        int Field(string u)=>units.GetUnitCountForBattleSlotWithIdentifier(side,u);
        int Queue(string u)=>prod.GetUnitInProductionCountForBattleSlotWithIdentifier(side,u);
        int primary=Field(NativeChapter.Captain),second=0,third=0,pendingOrders=0;
        int primaryOrders=Queue(NativeChapter.Captain);
        foreach(var offer in Triad.All){
            if(offer.Tier==2)second+=Field(offer.Id);else third+=Field(offer.Id);
            pendingOrders+=Queue(offer.Id);
        }
        int line=Field(Roster.Crusaders),scouts=Field(infiltrators);
        bool? down=time==3&&marshal==1?b._heroSystem?.IsHeroDowned(side,NativeChapter.Captain):false;
        string check=time!=3?"snapshot":
            tick>=4*probe.Hz?"late":
            primary>1||heroes>1||scouts>1||squads>1?"duplicate":
            primary!=marshal||scouts!=squads||heroes!=marshal?"inconsistent":
            second!=0||third!=0||pendingOrders!=0?"paid-officers":
            primaryOrders!=0?"primary-order":
            line!=0?"unexpected-crusaders":
            squads==0?"no-infiltrators":
            configured!=5?"wrong-size":
            living!=configured?"not-full-strength":
            down==null?"unknown-hero-state":down==true?"downed":
            !probe.Selected?"no-selection":
            marshal==0?"not-on-field":"confirmed";
        static string Rows(Dictionary<string,int> counts){
            var list=new List<string>();
            foreach(var pair in counts)list.Add(pair.Key+"x"+pair.Value);
            return string.Join(",",list);
        }
        Plugin.Info(prefix+$" check={check} selected={(probe.Selected?NativeChapter.Captain:"none")} "+
            $"Helbrecht={marshal} heroes={heroes} primaryOrders={primaryOrders} heroGrant=native-only "+
            $"infiltrators={scouts} crusaders={line} queued={Queue(Roster.Crusaders)} tracked={tracked} conquerors={cap} canCapture={ready} "+
            $"cores={Triad.Count(cores)} officers={primary}/{second}/{third} officerOrders={pendingOrders} champion={Field(Roster.Champion)} "+
            $"squadEntities={squads} configuredMembers={configured} livingMembers={living} sites=[{Rows(sites)}]"+
            (time==3?$" field=[{Rows(roster)}]":""));
    }
}
