using System;
using System.Collections.Generic;
using HarmonyLib;
using KingArt.BattleLib.Actors.Production;
using KingArt.BattleLib.Production;
using KingArt.Data;
using KingArt.UI.DataBindingItems.InGameHud;
using Buildings=KingArt.Data.AbstractScriptableData<KingArt.Data.StructureData>;

namespace BlackTemplars;

// A Marine building stays a Marine building. Only the production item's
// lookup of unit cards needs to see the table registered for this producer.
internal static class NativeProductionPanel
{
    private delegate ProductionOptionActor Resolve(ProducerActor actor,ProductionOptionId id,string owner,string unit);
    private sealed record Scope(int Entity,StructureData? Previous,StructureData Private);
    private sealed record Keep(ProductionModuleViewModel Panel,int Entity,IntPtr World,IntPtr Table);
    private readonly record struct Frame(Keep? Outer,Scope? Scope);
    [ThreadStatic] private static Keep? keep;
    internal static bool WritingKeep=>keep is {} k&&Session.Active&&Session.Battle?.Pointer==k.World&&
        k.Panel._currentlySelectedStructureEntityId==k.Entity&&k.Panel._producerActor?.EntityId==k.Entity&&
        k.Panel._selectedStructureData?.Pointer==k.Table;
    private static Resolve resolve=null!;
    private static int main;
    private static IntPtr lastBattle;
    private static readonly HashSet<string> reported=new(StringComparer.Ordinal);

    internal static void Install(Harmony h)
    {
        main=Environment.CurrentManagedThreadId;
        var kit=Plugin.Kit.GetType("DoW4.ModKit.Core.RecruitVisibility",true)!;
        var find=AccessTools.Method(kit,"FindOrCreatePanelActor",
            new[]{typeof(ProducerActor),typeof(ProductionOptionId),typeof(string),typeof(string)});
        resolve=find.CreateDelegate<Resolve>();
        var hook=new HarmonyMethod(typeof(NativeProductionPanel),nameof(Enter)){
            priority=Priority.Last,after=new[]{"dow4.modkit.recruitVisibility"}};
        h.Patch(AccessTools.Method(typeof(ProductionModuleViewModel),nameof(ProductionModuleViewModel.RefreshProductionOptions),Type.EmptyTypes),
            prefix:hook,finalizer:new HarmonyMethod(typeof(NativeProductionPanel),nameof(Leave)));
    }

    private static void Report(string text)
    {
        if(reported.Count<48&&reported.Add(text))Plugin.Info("[BT Production UI] "+text);
    }

    private static void Enter(ProductionModuleViewModel __instance,out Frame __state)
    {
        // Even an unrelated nested refresh must mask the outer HQ temporarily.
        __state=new Frame(keep,null);
        keep=null;
        if(Environment.CurrentManagedThreadId!=main||!Session.Active)return;
        try{
            var b=Session.Battle;
            var view=Session.View;
            if(b==null||view==null||b._isMultiplayerGame||!NativeChapter.Owns(b,view.LocalPlayerBattleSlotId))return;
            if(lastBattle!=b.Pointer){lastBattle=b.Pointer;reported.Clear();}
            int entity=__instance._currentlySelectedStructureEntityId;
            var actor=__instance._producerActor;
            var system=b._productionSystem;
            var structures=b._structureSystem;
            if(entity<0||actor==null||actor.EntityId!=entity||system==null||structures==null||
               !structures.IsStructure(entity,out var structure)||
               !system.IsProductionProvider(entity,out var liveId)||liveId!=actor.SimulationId||
               view.ProductionSystemActor?.GetProducerActor(entity)?.Pointer!=actor.Pointer)return;
            string native=structures.GetIdentifier(structure);
            var provider=system.GetProductionProvider(actor.SimulationId);
            if(provider==null||provider.EntityId!=entity||provider.BattleSlotId!=view.LocalPlayerBattleSlotId||
               !NativeProduction.TryPanel(system,entity,provider.BattleSlotId,native,out string owner))return;
            var previous=__instance._selectedStructureData;
            if(previous!=null&&previous.Identifier!=native&&previous.Identifier!=owner)return;
            if(!Buildings.TryGetData(owner,out var table)||table==null||table.Identifier!=owner||
               table.SimulationData?.Identifier!=owner||table.UnitySystemData==null){
                Report("missing roster: "+owner);return;
            }
            int count=Sync(system,actor,table);
            // Do not overwrite a newer selection if another UI callback ran.
            if(entity!=__instance._currentlySelectedStructureEntityId||actor.Pointer!=__instance._producerActor?.Pointer||
               __instance._selectedStructureData?.Pointer!=previous?.Pointer||
               !NativeProduction.TryPanel(system,entity,provider.BattleSlotId,native,out var confirmed)||confirmed!=owner)return;
            __state=new Frame(__state.Outer,new Scope(entity,previous,table));
            __instance._selectedStructureData=table;
            if(native=="bdg_spm_hq_s1"&&owner=="bdg_bt_hq_s1")
                keep=new Keep(__instance,entity,b.Pointer,table.Pointer);
            Report($"entity={entity} {native}->{owner} options={count}");
        }catch(Exception e){Report("native fallback: "+e.GetBaseException().Message);}
    }

    private static int Sync(ProductionSystem system,ProducerActor actor,StructureData table)
    {
        string owner=table.Identifier;
        var declared=new HashSet<string>(StringComparer.Ordinal);
        var components=table.UnitySystemData;
        if(components.Count is <1 or >256)throw new InvalidOperationException("invalid roster: "+owner);
        for(int i=0;i<components.Count;i++){
            if(components[i]?.TryCast<UnitBuildOptionData>() is not {} card)continue;
            var row=card.SimulationData;
            if(row==null||row.SpawnsBuildingInsteadOfUnit||string.IsNullOrEmpty(row.UnitIdentifier)||
               row.OwnerIdentifier!=owner||card.Unit?.Identifier!=row.UnitIdentifier||
               card.Id!=owner+"_"+row.UnitIdentifier||!declared.Add(row.UnitIdentifier))
                throw new InvalidOperationException("unpaired roster: "+owner);
        }
        if(declared.Count==0)throw new InvalidOperationException("empty roster: "+owner);
        var ids=new Il2CppSystem.Collections.Generic.List<ProductionOptionId>();
        system.GetAvailableProductionOptionsFill(actor.SimulationId,ids);
        if(ids.Count>64)throw new InvalidOperationException("unexpected option count: "+owner);
        int synced=0;
        for(int i=0;i<ids.Count;i++){
            var id=ids[i];
            var model=system.GetProductionOption(id);
            if(model==null||model.ProductionProviderId!=actor.SimulationId||model.SpawnsBuildingInsteadOfUnit||
               !declared.Contains(model.Identifier))continue;
            // Reuse the Kit's pool/index reconciliation. The model, not the UI,
            // determines costs, visibility, conditions and production time.
            var option=resolve(actor,id,owner,model.Identifier);
            if(option==null||option.ProductionOptionModelId!=id||option._entityId!=actor.EntityId)continue;
            if(option.Identifier!=model.Identifier||option.Status!=model.Status||option.LockedReason!=model.LockedReason)
                option.SetDirty();
            if(option._dirty)option.SyncWithSimulation(system.Cast<IProductionSystem>());
            if(option.Identifier==model.Identifier&&option.Status==model.Status)synced++;
        }
        return synced;
    }

    private static void Leave(ProductionModuleViewModel __instance,Frame __state)
    {
        keep=__state.Outer;
        if(__state.Scope is not {} scope)return;
        try{
            if(__instance._selectedStructureData?.Pointer!=scope.Private.Pointer)return;
            int now=__instance._currentlySelectedStructureEntityId;
            if(now==scope.Entity){__instance._selectedStructureData=scope.Previous;return;}
            // A nested selection may have already installed its own data. Only
            // unwind our private pointer, never reinstate the old building.
            __instance._selectedStructureData=null;
            var structures=Session.Battle?._structureSystem;
            if(now>=0&&structures!=null&&structures.IsStructure(now,out var structure)&&
               Buildings.TryGetData(structures.GetIdentifier(structure),out var card))
                __instance._selectedStructureData=card;
        }catch(Exception e){Report("restore: "+e.GetBaseException().Message);}
    }
}
