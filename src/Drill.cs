using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data.Conditions;
using KingArt.BattleLib.Systems;
using KingArt.Data;
using KingArt.ListWrapper;
using Buildings=KingArt.Data.AbstractScriptableData<KingArt.Data.StructureData>;

namespace BlackTemplars;

// The private armoury table is not an entity. Both stock stages satisfy
// the requirement, but neither a site nor a different military building does.
internal static class Drill
{
    internal const string Armoury="bdg_bt_armoury_s1";
    internal static void Install(Harmony h)
    {
        var type=Plugin.Kit.GetType("DoW4.ModKit.Data.RecruitLists",true)!;
        h.Patch(AccessTools.Method(type,"Prepare"),postfix:new HarmonyMethod(typeof(Drill),nameof(Gate)));
    }
    private static void Gate(string __0,string __1,bool __2,List<UnitBuildOptionData>? __result)
    {
        if(!__2 || __0 is not (Roster.Barracks or Roster.Keep) || __result==null || !Integrity.Same(__1,Plugin.Pack))return;
        if(__0==Roster.Keep){Roster.FilterKeep(__result);return;}
        static bool Elite(UnitBuildOptionData? row)=>row?.SimulationData?.UnitIdentifier is Roster.Brethren or Roster.Champion;
        try{
            var buildings=new StructureData[2];
            for(int stage=0;stage<2;stage++){
                string id=stage==0?Triad.Cores[1]:Triad.Advanced[1];
                if(!Buildings.TryGetData(id,out var structure)||structure==null||structure.Identifier!=id||
                   structure.Faction!=Faction.SpaceMarine)throw new InvalidOperationException("Armoury unavailable: "+id);
                buildings[stage]=structure;
            }
            foreach(var view in __result){
                if(!Elite(view))continue;
                var sim=view.SimulationData;
                if(view.Unit?.Identifier!=sim.UnitIdentifier || view.Unit?.Faction!=Faction.SpaceMarine ||
                   view.Id!=Roster.Barracks+"_"+sim.UnitIdentifier)
                    throw new InvalidOperationException("Unpaired elite unit.");
                string key=sim.UnitIdentifier+"_tier";
                var a=view.Conditions;var b=sim.Conditions;
                int n=a?.Count??0;
                if((b?.Length??0)!=n||n>64)throw new InvalidOperationException("Unpaired elite conditions.");
                if(n>0&&b![n-1].UniqueId==key){
                    if(a![n-1].Id!=key || a[n-1].AbstractSimulationData?.Pointer!=b[n-1].Pointer)
                        throw new InvalidOperationException("Damaged elite conditions.");
                    continue;
                }
                var ui=new ConditionDataList{_list=new Il2CppSystem.Collections.Generic.List<AbstractConditionConfigData>()};
                var conditions=new Il2CppReferenceArray<AbstractConditionData>(n+1);
                for(int i=0;i<n;i++){ui.Add(a![i]);conditions[i]=b![i];}
                var gate=new OrConditionSimulationData{UniqueId=key,Conditions=new(2)};
                var choices=new ConditionDataList{_list=new()};
                for(int stage=0;stage<buildings.Length;stage++){
                    var test=new HasStructureConditionSimulationData{
                        UniqueId=key+"_s"+(stage+1),StructureIdentifier=buildings[stage].Identifier,Amount=1,
                        IncludesAllStructuresPhases=false,Inverse=false,ValidateTargetInstead=false
                    };
                    test._finishedStructures??=new Il2CppSystem.Collections.Generic.List<StructureId>();
                    gate.Conditions[stage]=test;
                    choices.Add(new HasStructureConditionData{Structure=buildings[stage],SimulationData=test,
                        Id=test.UniqueId,DisplayInToolTip=true,OnlyDisplayTooltipWhenConditionFail=true});
                    if(choices[stage].AbstractSimulationData?.Pointer!=gate.Conditions[stage].Pointer)
                        throw new InvalidOperationException("Unpaired Armoury stage.");
                }
                var card=new OrConditionData{
                    OrConditions=choices,SimulationData=gate,Id=key,DisplayInToolTip=true,OnlyDisplayTooltipWhenConditionFail=true
                };
                ui.Add(card);
                conditions[n]=gate;
                try{
                    view.Conditions=ui;sim.Conditions=conditions;
                    if(view.Conditions.Count!=n+1 || sim.Conditions.Length!=n+1 ||
                       view.Conditions[n].AbstractSimulationData?.Pointer!=sim.Conditions[n].Pointer)
                        throw new InvalidOperationException("Unpaired tier condition.");
                    view.HideIfConditionsFail=false;
                    Plugin.Info(sim.UnitIdentifier+" requires "+Triad.Cores[1]+" or "+Triad.Advanced[1]);
                }catch{view.Conditions=a!;sim.Conditions=b!;throw;}
            }
        }catch(Exception e){
            // A missing prerequisite must not turn elite units into opening troops.
            __result.RemoveAll(Elite);
            Plugin.Warn("Elite offers withheld; basic training intact: "+e.GetBaseException().Message);
        }
    }
}
