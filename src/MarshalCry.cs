using System;
using KingArt.BattleLib;
using KingArt.BattleLib.Abilities;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Entities;
using KingArt.BattleLib.Factions;
using Skills=KingArt.BattleLib.Data.AbstractSimulationData<KingArt.BattleLib.Data.AbstractAbilitySimulationData>;
using Ids=Il2CppSystem.Collections.Generic.List<int>;

namespace BlackTemplars;

// Observe execution, not a button click: cancelled orders must give no bonus.
internal static class MarshalCry
{
    private const string Power="abi_spm_termcptuniq_battlecry";
    private static int owner,next;
    private static long until;
    private static bool wasExecuting,failed;
    private static Ids? members;
    internal static bool Active{get;private set;}
    internal static void Reset(){
        Active=wasExecuting=failed=false;
        owner=next=0;until=0;members=null;
    }
    internal static void Observe(Battle b,BattleSlotId side,int hz,int tick)
    {
        if(failed)return;
        if(tick>=until)Active=false;
        if(tick<next)return;
        next=tick+Math.Max(hz/8,1);
        try{
            if(!Session.Active || Session.Hero!=Roster.Helbrecht || Session.Battle?.Pointer!=b.Pointer ||
               !NativeChapter.Owns(b,side) || b._battleParticipantSystem?.GetFaction(side)!=Faction.SpaceMarine ||
               b._battleParticipantSystem.LocalBattleSlotId!=side||b._isMultiplayerGame||hz is <1 or >240){
                Reset();return;
            }
            int id=0;
            var units=b._unitSystem;
            var list=members??=new();
            list.Clear();
            units.GetBattleSlotUnitsEntityIds(side,list);
            for(int i=0;i<list.Count&&list.Count<=2048;i++){
                int e=list[i];
                if(e<=0||!units.TryGetUnit(e,out Unit unit)||unit==null||unit.BattleSlotId!=side||
                   unit.EntityId!=e||unit.Identifier!=NativeChapter.Captain||unit.Data?.IsHeroUnit!=true||
                   unit.IsMarkedForDelayedDeath||unit.SyncIsInReserve||!unit.IsActive||
                   b._heroSystem.IsDownedHero(e,out _,out _))continue;
                if(id!=0){id=0;break;}
                id=e;
            }
            var skills=b._abilitySystem;
            if(id==0||skills==null||!Skills.TryGetEntry(Power,out var asset)||asset?.Identifier!=Power||
               !skills.HasAbility(asset.Type,id,Power,out var handle,true)||
               !skills.TryGetAbility(asset.Type,handle,out var live)||live==null||
               live.OwnerEntityId!=id||live.Identifier!=Power){
                Active=false;until=0;return;
            }
            if(owner!=id){Active=wasExecuting=false;owner=id;until=0;}
            if(live.State==AbilityState.Executing){
                if(!wasExecuting&&tick>=until){
                    until=tick+8L*hz;
                    Active=true;
                    Plugin.Info($"[BT Cry] commander={owner} tick={tick} until={until} radius=22 melee-rate=1.08");
                }
                wasExecuting=true;
            }else if(live.State==AbilityState.ReadyToExecute)wasExecuting=false;
        }catch(Exception e){
            Active=false;failed=true;
            Plugin.Warn("[BT Cry] observation paused; original skill unchanged: "+e.GetBaseException().Message);
        }
    }
}
