using System;
using System.Collections.Generic;
using KingArt.BattleLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Production;
using KingArt.BattleLib.Public.Resources.FactionResourceBrokers;
using KingArt.BattleLib.Resources;
using Models=Il2CppSystem.Collections.Generic.List<KingArt.BattleLib.Research.ResearchOptionModel>;
using Ids=Il2CppSystem.Collections.Generic.List<int>;

namespace BlackTemplars;

// Observers only. Keep construction status separate from prerequisites, a
// valid placement, affordability and research availability at a built site.
internal static class NativeReadback
{
    private static readonly (string Name,string Suffix)[] Menu={
        ("barracks","production1_s1"),("armoury","production2_s1"),("sanctum","production3_s1"),
        ("chapterhouse","researchcenter_s1"),("redeployment","redeployment_s1"),
        ("turret","turretsmall_base_s1"),("tower","turretlarge_base_s1")
    };

    internal static bool Local(Battle b,BattleSlotId side)=>!b._isMultiplayerGame&&(int)side>0&&
        b._battleParticipantSystem?.LocalBattleSlotId==side&&
        b._battleParticipantSystem.GetFaction(side)==Faction.SpaceMarine&&NativeChapter.Owns(b,side);

    internal static void Inspect(Battle b,BattleSlotId side)=>Sample(b,side,true);

    internal static void Sample(Battle b,BattleSlotId side,bool initial=false)
    {
        try{
            if(!Local(b,side))return;
            string tag=$"slot={(int)side} tick={b.CurrentTick}";
            var rows=new List<string>();
            foreach(var (name,suffix) in Menu){
                if(!initial&&name is not ("sanctum" or "tower"))continue;
                try{rows.Add(name+"="+Build(b,side,suffix,initial));}
                catch(Exception e){rows.Add(name+"=unconfirmed:"+e.GetBaseException().GetType().Name);}
            }
            Plugin.Info($"[BT Build] {tag} native "+string.Join(" ",rows));
            try{Plugin.Info($"[BT Points] {tag} "+Points(b,side));}
            catch(Exception e){Plugin.Warn($"[BT Points] {tag} unconfirmed: "+e.GetBaseException().Message);}
            try{Plugin.Info($"[BT Research] {tag} "+Research(b,side));}
            catch(Exception e){Plugin.Warn($"[BT Research] {tag} unconfirmed: "+e.GetBaseException().Message);}
        }catch(Exception e){Plugin.Warn("[BT Build] readback unavailable: "+e.GetBaseException().Message);}
    }

    private static string Build(Battle b,BattleSlotId side,string suffix,bool initial)
    {
        string key="con_spm_"+suffix,structure="bdg_spm_"+suffix;
        if(b._constructionSystem is not {} system)return "unavailable";
        if(!system.TryGetConstructionOptionByIdentifier(side,key,out var model)||model==null)return "absent";
        if(model.Identifier!=key||model.StructureIdentifier!=structure||model.Data is not {} data||
           data.Faction!=Faction.SpaceMarine||data.StructureIdentifier!=structure)return "unpaired";
        string state=model.Hidden?"Hidden":model.Status.ToString();
        if(model.Status==ConstructionOptionModel.ConstructionOptionStatus.Locked)state+="/"+model.LockedReason;
        string condition="?";
        var rules=data.Conditions;
        if(rules!=null){
            condition=rules.Length==0?"none":rules.Length+"-unknown";
            var pool=b._conditionSystem?._activeGlobalConditions;
            var id=model.ConditionsModelId;
            if(rules.Length>0&&(int)id>=0&&pool!=null&&pool.TryGetActive(id,out var gate)&&gate!=null&&
               gate.ModelId==id&&gate.BattleSlotId==side&&gate.Conditions?.Length==rules.Length)
                condition=rules.Length+(gate.IsValid?"-met":"-unmet");
        }
        state+="/gate:"+condition;
        if(!initial)return state;
        // Base auto-construction only, not an estimate of elapsed player time.
        if(StructureSimulationData.TryGetEntry(structure,out var native)&&native!=null&&
           native.Identifier==structure&&native.Faction==Faction.SpaceMarine&&
           native.StructureSimPhases is {Count:>0 and <=32} phases){
            for(int i=0;i<phases.Count;i++){
                if(phases[i]?.TryCast<ConstructionSitePhaseSimulationData>() is not {} phase||
                   !(phase.AutoGainedConstructionPointsPerSecond>0))continue;
                float seconds=phase.MaxConstructionPoints/phase.AutoGainedConstructionPointsPerSecond;
                if(float.IsFinite(seconds)&&seconds>0)return state+$"/auto:{seconds:0.##}s";
            }
        }
        return state+"/auto:?";
    }

    private static string Points(Battle b,BattleSlotId side)
    {
        if(b._resourceSystem is not {} system)return "resources unavailable";
        if(!system.StratagemsEnabledForBattleSlot(side))return "stratagems disabled";
        float balance=system.GetResource(side,ResourceType.CommandPoints);
        string current=float.IsFinite(balance)?$"CP={balance:0.##}":"CP=?";
        var pool=system._battleSlotResourceProductionModels;
        if(pool?._activeList is not {Count:>0 and <=64} active)return current+" broker=unconfirmed";
        int own=0;
        SpaceMarineResourceBroker? spm=null;
        for(int i=0;i<active.Count;i++){
            if(!pool.TryGetActive(active[i],out var model)||model==null||model.BattleSlotId!=side)continue;
            own++;
            spm=model.FactionBroker?.TryCast<SpaceMarineResourceBroker>();
        }
        return own==1&&spm!=null&&spm.BattleSlotId==side?
            current+$" broker=SpaceMarine damage={spm._totalCommandPointDamage:0.##}":
            current+$" broker=unconfirmed models={own}";
    }

    private static string Research(Battle b,BattleSlotId side)
    {
        if(b._researchSystem is not {} research||b._structureSystem is not {} sites)return "providers=unavailable";
        var providers=new Ids();
        research.GetResearchProviders(side,providers);
        if(providers.Count is <0 or >256)return "providers=unconfirmed";
        var models=new Models();
        var rows=new List<string>();
        var seen=new HashSet<int>();
        for(int i=0;i<providers.Count;i++){
            int e=providers[i];
            if(e<=0||!seen.Add(e)||!sites.IsStructure(e,out var site)||sites.GetBattleSlotId(site)!=side)continue;
            string name=sites.GetIdentifier(site);
            if(name==null||!name.StartsWith("bdg_spm_",StringComparison.Ordinal))continue;
            models.Clear();
            research.GetAvailableResearchOptions(e,models);
            int count=0;
            if(models.Count<=128)for(int j=0;j<models.Count;j++)
                if(models[j] is {} option&&option.BattleSlotId==side&&!string.IsNullOrEmpty(option.Identifier))count++;
            rows.Add(name+"#"+e+":"+(count==models.Count?count.ToString():"?"));
        }
        return $"native providers={rows.Count}/{providers.Count} returned options "+string.Join(" ",rows);
    }
}
