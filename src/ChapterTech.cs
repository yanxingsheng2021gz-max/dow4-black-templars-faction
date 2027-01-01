using System;
using System.Collections.Generic;
using System.Threading;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using KingArt.BattleLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Public.Data.Actions;
using KingArt.BattleLib.Research;
using Levels=KingArt.BattleLib.Public.Data.Actions.RegisterVeterancyStartingLevelSimulationData;
using Effects=Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<KingArt.BattleLib.Data.AbstractActionConfigData>;

namespace BlackTemplars;

// The engine still owns research options, prerequisites, payment and timing.
// Replace only the local model's effect data, never the shared topic registry.
internal static class ChapterTech
{
    private static readonly string[] Topics={
        "res_spm_stealth_strength_1","res_spm_vanguard_armor_1",
        "res_spm_veterancy_production2_1","res_spm_veterancy_common_1"
    };
    private static readonly string[] Machines={Roster.Redemptor,Roster.Gladiator,Roster.Repulsor};
    private static readonly string[] Infantry={Roster.Crusaders,Roster.Brethren,Roster.Terminators};
    private sealed record Pair(ResearchOptionModel Model,ResearchSimulationData Stock,ResearchSimulationData Copy,Effects Actions);
    private sealed class Scope
    {
        internal readonly IntPtr World,System;
        internal readonly BattleSlotId Side;
        internal readonly Pair?[] Pairs=new Pair?[Topics.Length];
        internal int Next,Ready,Complete,Stopped;
        internal Scope(Battle b,ResearchSystem research,BattleSlotId side){
            World=b.Pointer;System=research.Pointer;Side=side;
        }
    }
    private static Scope? current;
    private static readonly object Sync=new();
    internal static bool Ready(string research){
        int i=Array.IndexOf(Topics,research);
        return i>=0 && Session.Active && Volatile.Read(ref current) is {} x &&
            (int)x.Side==Session.Slot && (Volatile.Read(ref x.Ready)&(1<<i))!=0;
    }
    private static bool Done(int bit)=>Session.Active && Volatile.Read(ref current) is {} x &&
        (int)x.Side==Session.Slot && (Volatile.Read(ref x.Complete)&bit)!=0;
    internal static bool Advance=>Done(1);
    internal static bool Discipline=>Done(2);

    private static T Fork<T>(T source) where T:Il2CppSystem.Object
    {
        var copy=source.MemberwiseClone()?.TryCast<T>();
        if(copy==null || copy.Pointer==IntPtr.Zero || copy.Pointer==source.Pointer)
            throw new InvalidOperationException("Research copy aliases donor");
        return copy;
    }

    private static Effects Replace(int index,Effects original)
    {
        if(original is not {Length:1})throw new InvalidOperationException("Unexpected research effect count");
        if(index<2){
            if(original[0]?.TryCast<CreateStatsEntityActionSimulationData>()==null)
                throw new InvalidOperationException("Unexpected Vanguard effect");
            // Combat reads native completion. Do not also fire the old tag buff.
            return new Effects(0);
        }
        var added=index==2?Machines:Infantry;
        if(original[0]?.TryCast<Levels>() is not {} levels || levels.StartingLevel!=1 ||
           levels.UnitIdentifiers is not {} native || native.Count!=(index==2?5:8))
            throw new InvalidOperationException("Unexpected starting-level action");
        var existing=new HashSet<string>(StringComparer.Ordinal);
        var names=new Il2CppSystem.Collections.Generic.List<string>();
        for(int i=0;i<native.Count;i++){
            string id=native[i];
            if(!id.StartsWith("unit_spm_",StringComparison.Ordinal)||!existing.Add(id))
                throw new InvalidOperationException("Non-stock starting-level list");
            names.Add(id);
        }
        foreach(string id in added){
            if(!existing.Contains(Roster.Donor(id)) || !UnitSimulationData.TryGetEntry(id,out var unit) ||
               unit==null || unit.Identifier!=id || unit.IsHeroUnit || unit.Faction!=Faction.SpaceMarine)
                throw new InvalidOperationException("Unverified target "+id);
            names.Add(id);
        }
        var action=Fork(levels);
        action.UnitIdentifiers=names;
        if(action.UnitIdentifiers?.Pointer!=names.Pointer || levels.UnitIdentifiers?.Pointer!=native.Pointer ||
           action.UnitIdentifiers.Count!=native.Count+added.Length || action.StartingLevel!=1)
            throw new InvalidOperationException("Starting-level list readback failed");
        return new Effects(1){[0]=action};
    }

    private static ResearchOptionModel? Lookup(ResearchSystem sys,BattleSlotId side,string id)
    {
        if(!sys._identifierToResearchOptionId.TryGetValue(side,id,out var key) || key==ResearchOptionId.Invalid ||
           !sys._researchOptions.TryGetValue(side,out var pool) || pool==null || !pool.TryGetActive(key,out var model) ||
           model==null || model.ModelId!=key || model.BattleSlotId!=side || model.Identifier!=id)return null;
        return model;
    }

    private static Pair Bind(int i,ResearchOptionModel model)
    {
        string id=Topics[i];
        if(!ResearchSimulationData.TryGetEntry(id,out var stock) || stock==null || stock.Identifier!=id ||
           stock.Faction!=Faction.SpaceMarine || model.Data?.Pointer!=stock.Pointer ||
           stock.ResearchEffects is not {} original || model.ResearchEffects?.Pointer!=original.Pointer)
            throw new InvalidOperationException("Foreign research model");
        var actions=Replace(i,original);
        var copy=Fork(stock);
        copy.ResearchEffects=actions;
        var pair=new Pair(model,stock,copy,actions);
        try{
            model._data=copy;
            if(model.Data?.Pointer!=copy.Pointer || model.ResearchEffects?.Pointer!=actions.Pointer ||
               stock.ResearchEffects?.Pointer!=original.Pointer || copy.Cost?.Pointer!=stock.Cost?.Pointer ||
               copy.Conditions?.Pointer!=stock.Conditions?.Pointer || copy.Duration!=stock.Duration)
                throw new InvalidOperationException("Private topic readback failed");
        }catch{Restore(pair);throw;}
        Plugin.Info($"[BT Tech] {id} slot={(int)model.BattleSlotId} bound; native duration={model.Duration}, "+ 
            $"cost entries={model.BuildCost?.Length??0}, "+(i<2?"completion gate":"starting level 1 +3 private units"));
        return pair;
    }
    private static void Restore(Pair? pair)
    {
        if(pair!=null && pair.Model.Data?.Pointer==pair.Copy.Pointer)pair.Model._data=pair.Stock;
    }

    internal static void Observe(Battle b,BattleSlotId side,int hz,int tick)
    {
        if(!Session.Active || !ReferenceEquals(Session.Battle,b) || Session.Slot!=(int)side ||
           (int)side<=0 || hz is <1 or >1000 || tick<0)return;
        var prior=Volatile.Read(ref current);
        if(prior!=null && tick<prior.Next && prior.World==b.Pointer)return;
        lock(Sync){
            try{
                if(b._isMultiplayerGame || !NativeChapter.Owns(b,side) || b._battleParticipantSystem?.LocalBattleSlotId!=side ||
                   b._battleParticipantSystem.GetFaction(side)!=Faction.SpaceMarine || b._researchSystem is not {} sys){Reset();return;}
                var x=current;
                if(x==null || x.World!=b.Pointer || x.System!=sys.Pointer || x.Side!=side){
                    Reset();
                    Volatile.Write(ref current,x=new Scope(b,sys,side));
                }
                x.Next=tick+Math.Max(1,hz/4);
                int ready=0,complete=0;
                for(int i=0;i<Topics.Length;i++){
                    string id=Topics[i];
                    int bit=1<<i;
                    if((x.Stopped&bit)!=0)continue;
                    try{
                        var model=Lookup(sys,side,id);
                        if(model==null && x.Pairs[i]==null && tick<hz*10)continue;
                        if(model==null)throw new InvalidOperationException("Missing option");
                        bool done=sys.IsResearched(side,id);
                        if(x.Pairs[i]==null && done)throw new InvalidOperationException("Already complete at registration");
                        var pair=x.Pairs[i]??=Bind(i,model);
                        if(pair.Model.Pointer!=model.Pointer || model.Data?.Pointer!=pair.Copy.Pointer ||
                           model.ResearchEffects?.Pointer!=pair.Actions.Pointer)
                            throw new InvalidOperationException("Private topic replaced");
                        ready|=bit;
                        if(done)complete|=bit;
                        if(done && (x.Complete&bit)==0)Plugin.Info($"[BT Tech] {id} complete tick={tick}");
                    }catch(Exception e){
                        x.Stopped|=bit;
                        Restore(x.Pairs[i]);
                        Plugin.Warn("[BT Tech] "+id+" unchanged: "+e.GetBaseException().Message);
                    }
                }
                Volatile.Write(ref x.Complete,complete);
                Volatile.Write(ref x.Ready,ready);
            }catch(Exception e){Reset();Plugin.Warn("[BT Tech] sample stopped: "+e.GetBaseException().Message);}
        }
    }

    internal static void Reset()
    {
        lock(Sync){
            var x=Interlocked.Exchange(ref current,null);
            if(x==null)return;
            foreach(var pair in x.Pairs)
                try{Restore(pair);}catch(Exception e){Plugin.Warn("[BT Tech] restore: "+e.GetBaseException().Message);}
        }
    }
}
