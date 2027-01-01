using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using HarmonyLib;
using KingArt.BattleLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Production;
using KingArt.Data;
using Option=KingArt.BattleLib.Data.UnitBuildOptionSimulationData;
using OptionIds=Il2CppSystem.Collections.Generic.List<KingArt.BattleLib.Production.ProductionOptionId>;
using Status=KingArt.BattleLib.Production.ProductionOptionModel.ProductionOptionStatus;

namespace BlackTemplars;

// Keep the real Space Marine structure, provider, production slots, research
// and rally points. Only its ordinary unit-order components are substituted.
internal static class NativeProduction
{
    private sealed record Ticket(IntPtr World, BattleSlotId Side, string Native, string Owner,
        ProductionProviderId Provider, IntPtr Producer, bool Verified);
    private static readonly ConcurrentDictionary<(IntPtr System,int Entity),Ticket> tickets=new();

    internal static void Install(Harmony h)
    {
        var type=typeof(ProductionSystem);
        h.Patch(AccessTools.Method(type,"RegisterProducer",new[]{typeof(int),typeof(string),typeof(BattleSlotId),typeof(Option)}),
            prefix:new HarmonyMethod(typeof(NativeProduction),nameof(Register)){priority=Priority.Last});
        // Both RemoveProducer(..., option) and OnStructureRemoved call this
        // overload. It releases the producer as a whole, never once per order.
        h.Patch(AccessTools.Method(type,"RemoveProducer",new[]{typeof(int),typeof(BattleSlotId)}),
            postfix:new HarmonyMethod(typeof(NativeProduction),nameof(Removed)));
    }

    internal static void Reset()=>tickets.Clear();

    private static (string Key,int Size) Map(string id)=>id switch {
        "bdg_spm_hq_s1"=>("bdg_bt_hq_s1",6),
        "bdg_spm_production1_s1" or "bdg_spm_production1_s2"=>("bdg_bt_barracks_s1",4),
        "bdg_spm_production2_s1" or "bdg_spm_production2_s2"=>("bdg_bt_armoury_s1",4),
        "bdg_spm_production3_s1" or "bdg_spm_production3_s2"=>("bdg_bt_sanctum_s1",2),
        _=>("",0)
    };

    private static bool Local(Battle b,ProductionSystem system,int entity,BattleSlotId side,string native)
    {
        if(entity<0||(int)side<=0||b==null||b._isMultiplayerGame||b._productionSystem?.Pointer!=system.Pointer||
           !NativeChapter.Owns(b,side)||b._structureSystem is not {} structures)return false;
        return structures.IsStructure(entity,out var id)&&structures.GetBattleSlotId(id)==side&&
            structures.GetIdentifier(id)==native;
    }

    private static bool Current(ProductionSystem system,int entity,Ticket ticket)
    {
        if(!system.IsProductionProvider(entity,out var id)||id!=ticket.Provider)return false;
        var producer=system.GetProductionProvider(id);
        return producer!=null&&producer.Pointer==ticket.Producer&&producer.EntityId==entity&&producer.BattleSlotId==ticket.Side;
    }

    internal static bool TryPanel(ProductionSystem system,int entity,BattleSlotId side,string native,out string owner)
    {
        owner="";
        try{
            if(system==null||!tickets.TryGetValue((system.Pointer,entity),out var receipt)||
               !receipt.Verified||receipt.Native!=native||receipt.Side!=side||receipt.Owner!=Map(native).Key)return false;
            var b=Battle.Instance;
            if(b==null||receipt.World!=b.Pointer||!Local(b,system,entity,side,native)||
               !Current(system,entity,receipt))return false;
            owner=receipt.Owner;
            return true;
        }catch(Exception){return false;}
    }

    private static bool Member(string native,Option source)
    {
        if(source==null||source.SpawnsBuildingInsteadOfUnit||source.OwnerIdentifier!=native||
           !StructureSimulationData.TryGetEntry(native,out var data)||data==null||data.Identifier!=native||
           data.Faction!=Faction.SpaceMarine||data.SystemData is not {Count:>0 and <=256} parts)return false;
        for(int i=0;i<parts.Count;i++)if(parts[i]?.Pointer==source.Pointer)return true;
        return false;
    }

    // Validate a complete, paired list before making the first registration.
    // No shared table, option or condition is edited, including during removal.
    private static List<Option>? Orders(string owner,int expected)
    {
        if(!StructureSimulationData.TryGetEntry(owner,out var data)||data==null||data.Identifier!=owner||(int)data.Faction!=9||
           data.SystemData is not {Count:>0 and <=256} parts||
           !StructureData.TryGetData(owner,out var card)||card==null||card.Identifier!=owner||
           card.SimulationData?.Pointer!=data.Pointer||card.UnitySystemData is not {Count:>0 and <=256} labels)return null;
        var paired=new HashSet<IntPtr>();
        for(int i=0;i<labels.Count;i++){
            if(labels[i]?.TryCast<UnitBuildOptionData>() is not {} row)continue;
            var item=row.SimulationData;
            if(item==null||item.SpawnsBuildingInsteadOfUnit||row.Unit==null||row.Unit.Faction!=Faction.SpaceMarine||
               row.Unit.Identifier!=item.UnitIdentifier||row.Id!=owner+"_"+item.UnitIdentifier||
               (row.Conditions?.Count??0)!=(item.Conditions?.Length??0)||!paired.Add(item.Pointer))return null;
        }
        var result=new List<Option>(expected);
        var seen=new HashSet<string>(StringComparer.Ordinal);
        for(int i=0;i<parts.Count;i++){
            if(parts[i]?.TryCast<Option>() is not {} option)continue;
            if(option.OwnerIdentifier!=owner||string.IsNullOrEmpty(option.UnitIdentifier)||!paired.Remove(option.Pointer)||
               !seen.Add(option.UnitIdentifier))return null;
            result.Add(option);
        }
        return paired.Count==0&&result.Count==expected?result:null;
    }

    private static bool Register(ProductionSystem __instance,int __0,string __1,BattleSlotId __2,Option __3)
    {
        // Private orders are sent through the normal registration path. Their
        // owner IDs are deliberately outside Map, including nested callbacks.
        var (owner,size)=Map(__1);
        if(size==0)return true;
        bool submitted=false;
        var key=(__instance.Pointer,__0);
        try{
            var b=Battle.Instance;
            if(!Local(b,__instance,__0,__2,__1)||!Member(__1,__3))return true;
            if(tickets.TryGetValue(key,out var receipt)){
                if(receipt.World==b.Pointer&&receipt.Side==__2&&receipt.Native==__1&&Current(__instance,__0,receipt))return false;
                tickets.TryRemove(key,out _);
            }
            if(__instance.IsProductionProvider(__0,out var previous)){
                var old=__instance.GetProductionProvider(previous);
                if(old==null||old.EntityId!=__0||old.BattleSlotId!=__2)return true;
                var existing=new OptionIds();
                __instance.GetAvailableProductionOptionsFill(previous,existing);
                if(existing.Count!=0)return true;
            }
            var orders=Orders(owner,size);
            if(orders==null){Plugin.Warn("[BT Production] incomplete template "+owner+"; retained stock orders.");return true;}
            submitted=true;
            foreach(var option in orders)__instance.RegisterProducer(__0,owner,__2,option);
            if(!__instance.IsProductionProvider(__0,out var provider))return true;
            var producer=__instance.GetProductionProvider(provider);
            if(producer==null||producer.EntityId!=__0||producer.BattleSlotId!=__2)
                throw new InvalidOperationException("Mismatched production provider");
            var ids=new OptionIds();
            __instance.GetAvailableProductionOptionsFill(provider,ids);
            if(ids.Count==0){
                // Available IDs may exclude hidden rows. Never splice stock
                // orders into a producer which already accepted private rows.
                bool any=orders.Exists(o=>__instance.TryGetProductionOptionModelId(provider,o.UnitIdentifier,out _));
                if(!any)return true;
            }
            tickets[key]=new Ticket(b.Pointer,__2,__1,owner,provider,producer.Pointer,false);
            var seen=new HashSet<string>(StringComparer.Ordinal);
            int visible=0;
            for(int i=0;i<ids.Count;i++){
                var model=__instance.GetProductionOption(ids[i]);
                if(model==null||model.ProductionProviderId!=provider||model.SpawnsBuildingInsteadOfUnit||
                   !orders.Exists(x=>x.UnitIdentifier==model.Identifier)||!seen.Add(model.Identifier))
                    throw new InvalidOperationException("Unexpected registered order");
                if(model.Status==Status.Visible)visible++;
            }
            foreach(var option in orders){
                if(seen.Contains(option.UnitIdentifier))continue;
                if(!__instance.TryGetProductionOptionModelId(provider,option.UnitIdentifier,out var id)||
                   !__instance.TryGetActiveProductionOption(id,out var model)||model==null||
                   model.ProductionProviderId!=provider||model.Identifier!=option.UnitIdentifier||model.SpawnsBuildingInsteadOfUnit)
                    throw new InvalidOperationException("Missing registered order "+option.UnitIdentifier);
                seen.Add(option.UnitIdentifier);
                if(model.Status==Status.Visible)visible++;
            }
            tickets[key]=new Ticket(b.Pointer,__2,__1,owner,provider,producer.Pointer,true);
            Plugin.Info($"[BT Production] player={(int)__2} entity={__0} {__1} -> {owner} orders={seen.Count}/{size} visible={visible}");
            return false;
        }catch(Exception e){
            Plugin.Warn($"[BT Production] entity={__0} submitted={submitted}: {e.GetBaseException().Message}");
            if(!submitted)return true;
            // A failed, partial private registration must not be followed by a
            // second native roster on that same provider. Let the game tear it
            // down normally. Do not expose an unverified table to the UI.
            try{
                if(__instance.IsProductionProvider(__0,out var id)&&__instance.GetProductionProvider(id) is {} producer&&
                   producer.EntityId==__0&&producer.BattleSlotId==__2&&Battle.Instance is {} b)
                    tickets[key]=new Ticket(b.Pointer,__2,__1,owner,id,producer.Pointer,false);
            }catch(Exception){}
            return false;
        }
    }

    private static void Removed(ProductionSystem __instance,int __0,BattleSlotId __1)
    {
        var key=(__instance.Pointer,__0);
        if(tickets.TryGetValue(key,out var receipt)&&receipt.Side==__1)
            tickets.TryRemove(key,out _);
    }
}
