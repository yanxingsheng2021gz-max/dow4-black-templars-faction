using System;
using Assets.Code.Gameplay.Puppet;
using Assets.Code.Gameplay.Structures;
using KingArt.BattleLib;
using KingArt.BattleLib.Config;
using KingArt.Dow.Pool;
using Ids=Il2CppSystem.Collections.Generic.List<int>;

namespace BlackTemplars;

internal static partial class Regalia
{
    private static bool ChapterSite(string? name)=>name is
        "bdg_spm_hq_s1" or "bdg_spm_production1_s1" or "bdg_spm_production1_s2" or
        "bdg_spm_production2_s1" or "bdg_spm_production2_s2" or "bdg_spm_production3_s1" or
        "bdg_spm_production3_s2" or "bdg_spm_researchcenter_s1" or "bdg_spm_redeployment_s1" or
        "bdg_spm_turretsmall_base_s1" or "bdg_spm_turretsmall_twinlastalon_s1" or
        "bdg_spm_turretlarge_base_s1" or "bdg_spm_turretlarge_heavyflamer_s1" or
        "bdg_spm_listeningpost_s1" or "bdg_spm_listeningpost_s2" or "bdg_spm_listeningpost_s3" or
        "bdg_spm_powernode_open_s1" or "bdg_spm_powernode_edge_s1" or
        "bdg_spm_powernode_corner_s1" or "bdg_spm_powergenerator_s1" or
        "bdg_spm_droppod_stormbolter_s1" or "bdg_spm_droppod_unarmed_s1";

    private static bool ChapterSelected(BattleView view)
    {
        try{
            var local=view.LocalPlayerBattleSlotId;
            var setup=Session.Battle?.BattleSetup;
            if((int)local!=Session.Slot||setup==null||!setup.TryGetBattleSlotByID(local,out var row)||
               row==null||row.BattleSlotId!=local||row.ChosenFaction!=Faction.SpaceMarine)return false;
            bool use=row.SetSchemeIdentifier=="blacktemplars"&&row.SubFactionOverride=="blacktemplars";
            if(reports.Add(use?"default":"custom"))
                Plugin.Info($"[BT Paint] verified local slot={(int)local}, default chapter={use}; custom schemes preserved.");
            return use;
        }catch(Exception e){Notice("paint-owner","Unconfirmed local scheme: "+e.GetBaseException().Message);return false;}
    }

    private static bool IsBuildingModel(BattleView view,ModelInstance m,int entity)
    {
        var live=view._structureSystem?.TryCast<StructureSystem>();
        return live!=null&&live.TryGetStructurePuppet(entity,out var puppet)&&puppet!=null&&
            puppet.EntityId==entity&&puppet.ModelInstance?.Pointer==m.Pointer;
    }

    private static bool IsMemberModel(ModelInstance model,int entity)
    {
        var info=model.EntityInfo;
        if(info!=null&&info.EntityId>0)return info.EntityId==entity;
        var index=RunAndGunVisualPuppet.PuppetFactory?._modelFactory?.EntityIdToModelInstance;
        return index!=null&&index.TryGetValue(entity,out var mapped)&&mapped?.Pointer==model.Pointer;
    }

    private static void Track(ModelInstance? model,int entity)
    {
        if(model==null||model.WasCollected||entity<=0||model.Pointer==IntPtr.Zero)return;
        if(puppets.TryGetValue(model.Pointer,out var body)){
            if(body.Entity==entity)return;
            Release(model);
        }
        if(puppets.Count<384)puppets.Add(model.Pointer,new Body(model,entity));
    }

    // Startup models can predate the session receipt. Use existing owner and
    // render maps, not a whole-scene object search or a second spawn callback.
    private static void Discover(BattleView view)
    {
        var side=view.LocalPlayerBattleSlotId;
        if((int)side<=0||(int)side!=Session.Slot)return;
        try{
            var system=view._structureSystem?.TryCast<StructureSystem>();
            if(system!=null){
                var ids=new Ids();
                system.GetBattleSlotStructuresEntityIds(side,ids);
                if(ids.Count<=1024)
                    for(int i=0;i<ids.Count;i++){
                        int id=ids[i];
                        if(system.TryGetStructurePuppet(id,out var p)&&p!=null&&p.EntityId==id)Track(p.ModelInstance,id);
                    }
            }
        }catch(Exception e){Notice("sites","Structure discovery: "+e.GetBaseException().Message);}
        try{
            var map=RunAndGunVisualPuppet.PuppetFactory?._modelFactory?.EntityIdToModelInstance;
            var units=view.UnitSystemActor;
            var actors=view.EntitySystemActor;
            if(map==null||units==null||actors==null)return;
            var all=units.GetAllUnitEntityIDs();
            if(all==null||all.Count>8192)return;
            for(int i=0;i<all.Count;i++){
                int id=all[i];
                if(!actors.TryGetActor(id,out var a)||a==null||a.EntityId!=id||a.BattleSlotId!=side||
                   !units.IsUnit(id,out var unitId))continue;
                if(map.TryGetValue(id,out var model)&&model!=null&&IsMemberModel(model,id))Track(model,id);
                var members=units.GetUnitActor(unitId)?.MemberIds;
                if(members==null||members.Count>64)continue;
                for(int j=0;j<members.Count;j++){
                    int child=members[j];
                    if(child!=id&&map.TryGetValue(child,out var m)&&m!=null&&IsMemberModel(m,child))Track(m,child);
                }
            }
        }catch(Exception e){Notice("units","Unit discovery: "+e.GetBaseException().Message);}
    }
}
