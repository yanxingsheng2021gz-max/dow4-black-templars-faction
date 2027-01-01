#nullable disable
using System;
using System.Collections.Generic;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data.Conditions;
using KingArt.BattleLib.Entities;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Systems;
using Status=KingArt.BattleLib.Production.ProductionOptionModel.ProductionOptionStatus;
using Reason=KingArt.BattleLib.Production.ProductionOptionModel.ProductionOptionLockedReason;
using ProductionId=KingArt.BattleLib.Production.ProductionOptionId;
using Ids=Il2CppSystem.Collections.Generic.List<int>;

namespace KingArt.BattleLib.Factions{internal enum BattleSlotId{Foreign=1,Local=2}}
namespace KingArt.BattleLib.Production{
    internal enum ProductionOptionId{Invalid=-1}
    internal class ProductionOptionModel{
        internal enum ProductionOptionStatus{Visible,Hidden,Locked}
        internal enum ProductionOptionLockedReason{TemporarilyLocked,UnavailableThisMission,Crusades}
    }
}
namespace KingArt.BattleLib.Systems{
    internal enum StructureId{None=-1}
    internal enum StructurePhase{FinishedStructure,Site,Destroyed}
}
namespace KingArt.BattleLib.Data.Conditions{
    internal class OrConditionSimulationData:AbstractConditionData{
        internal Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<AbstractConditionData> Conditions;
    }
    internal class HasStructureConditionSimulationData:AbstractConditionData{
        internal string StructureIdentifier;
        internal int Amount;
        internal bool IncludesAllStructuresPhases,Inverse,ValidateTargetInstead;
        internal Il2CppSystem.Collections.Generic.List<StructureId> _finishedStructures;
    }
    internal class HasUnitAmountConditionSimulationData:AbstractConditionData{
        internal enum UnitSource{All,Spawned}
        internal enum CompareType{LessThan,GreaterThanEquals}
        internal UnitSource Source;
        internal CompareType Comparison;
        internal string UnitIdentifier;
        internal int Amount;
    }
}
namespace KingArt.Data{
    internal class StructureData:AbstractScriptableData<StructureData>{
        internal string Identifier;
        internal Faction Faction=Faction.SpaceMarine;
    }
    internal class OrConditionData:AbstractConditionConfigData{
        internal KingArt.ListWrapper.ConditionDataList OrConditions;
        internal OrConditionSimulationData SimulationData;
        internal bool DisplayInToolTip;
        internal override AbstractConditionData AbstractSimulationData=>SimulationData;
    }
    internal class HasStructureConditionData:AbstractConditionConfigData{
        internal StructureData Structure;
        internal HasStructureConditionSimulationData SimulationData;
        internal bool DisplayInToolTip;
        internal override AbstractConditionData AbstractSimulationData=>SimulationData;
    }
    internal class HasUnitAmountConditionData:AbstractConditionConfigData{
        internal bool DisplayInToolTip,OnlyDisplayTooltipWhenConditionFail,DisplayInTooltipIfOtherConditionsAreMet;
        internal HasUnitAmountConditionSimulationData SimulationData;
        internal UnitData UnitData;
        internal override AbstractConditionData AbstractSimulationData=>SimulationData;
    }
    internal class AbilityLinkData:IAbstractSystemData{}
    internal class UpgradeSlotsData:IAbstractSystemData{
        internal new EquipmentRules SimulationData=new();
        internal KingArt.ListWrapper.UpgradeSlotList UpgradeSlots=new(){new UpgradeSlotData()};
    }
    internal class EquipmentRules:Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase{
        internal Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<KingArt.BattleLib.Data.UpgradeSlotSimulationData> UpgradeSlots=new(1){[0]=new()};
    }
    internal class UpgradeSlotData{
        internal int SlotType=2;
        internal string SlotTag="equipment";
        internal object PreInstalledUpgradeData=null;
        internal bool IgnoreUpgradeActions=false;
        internal KingArt.ListWrapper.UpgradeOptionList AvailableUpgradeOptions=new();
    }
    internal class Weapon{
        internal Weapon Upgrade=>this;
        internal string Identifier;
        internal string UpgradeDataIdentifier=>Identifier;
    }
    internal class PopulationCostOptionData:IAbstractSystemData{
        internal class Population {internal int Amount=6;}
        internal new Population SimulationData=new();
    }
}
namespace KingArt.ListWrapper{
    internal class UpgradeSlotList:List<KingArt.Data.UpgradeSlotData>{internal List<KingArt.Data.UpgradeSlotData> _list;}
    internal class UpgradeOptionList:List<KingArt.Data.Weapon>{internal List<KingArt.Data.Weapon> _list;}
}
namespace KingArt.BattleLib.Data{
    internal class UpgradeSlotSimulationData{
        internal int SlotType=2;
        internal string SlotTag="equipment",PreInstalledUpgradeIdentifier="";
        internal bool IgnoreUpgradeActions=false;
        internal List<KingArt.Data.Weapon> AvailableUpgradeOptions=new();
    }
}
namespace KingArt.BattleLib.Entities{
    internal class Unit{
        internal int EntityId=77;
        internal BattleSlotId BattleSlotId=BattleSlotId.Local;
        internal string Identifier=BlackTemplars.Roster.Crusaders;
        internal bool IsMarkedForDelayedDeath=false;
    }
}
namespace KingArt.BattleLib.Control.Actions{
    internal class StartProductionAction{
        internal BattleSlotId _battleSlotId=BattleSlotId.Local;
        internal int _productionOptionId=31,_entityId=401;
    }
}
namespace KingArt.BattleLib{
    internal static class SimulationConversionUtil{internal static int SecondsToTicks(float seconds)=>(int)(10*seconds);}
    internal class Structures{
        internal readonly Dictionary<int,(string id,BattleSlotId owner,bool built,StructurePhase phase)> Rows=new();
        internal bool IsStructure(int id,out StructureId s){s=(StructureId)id;return Rows.ContainsKey(id);}
        internal BattleSlotId GetBattleSlotId(StructureId s)=>Rows[(int)s].owner;
        internal string GetIdentifier(StructureId s)=>Rows[(int)s].id;
        internal bool IsConstructionFinished(StructureId s)=>Rows[(int)s].built;
        internal StructurePhase GetCurrentPhase(StructureId s)=>Rows[(int)s].phase;
        internal void GetBattleSlotStructuresEntityIds(BattleSlotId side,Ids ids)=>ids.AddRange(Rows.Keys);
    }
    internal class World{
        internal BattleSlotId LocalBattleSlotId=BattleSlotId.Local;
        internal Faction PlayerFaction=Faction.SpaceMarine;
        internal Faction GetFaction(BattleSlotId side)=>side==LocalBattleSlotId?PlayerFaction:(Faction)7;
        internal Dictionary<string,int> Live=new(),Queued=new();
        internal int GetUnitCountForBattleSlotWithIdentifier(BattleSlotId side,string name)=>
            side==LocalBattleSlotId?Live.GetValueOrDefault(name):throw new InvalidOperationException("not our player");
        internal int GetUnitInProductionCountForBattleSlotWithIdentifier(BattleSlotId side,string name)=>
            side==LocalBattleSlotId?Queued.GetValueOrDefault(name):throw new InvalidOperationException("not our player");
        internal Unit Line=new();
        internal Dictionary<int,Unit> Troops=new();
        internal void GetBattleSlotUnitsEntityIds(BattleSlotId side,Ids ids){
            if(Line!=null)ids.Add(Line.EntityId);
            ids.AddRange(Troops.Keys);
        }
        internal bool TryGetUnit(int id,out Unit unit){
            if(Troops.TryGetValue(id,out unit))return true;
            unit=Line;return Line?.EntityId==id;
        }
        internal class Production{
            internal string Identifier="";
            internal BattleSlotId BattleSlotId=BattleSlotId.Local;
            internal int ProductionProviderId=111,EntityId=401;
            internal int ConditionsModelId=0;
            internal bool SpawnsBuildingInsteadOfUnit=false;
            internal Status Status=Status.Visible;
            internal Reason LockedReason=Reason.TemporarilyLocked;
        }
        internal Production Offer=new();
        internal Dictionary<int,Production> Providers=new(),Models=new();
        internal Dictionary<(int owner,string offer),int> Keys=new();
        internal HashSet<int> Blocked=new();
        internal List<(BattleSlotId side,string key,Status target)> Writes=new();
        internal bool DelayStatus=false;
        private readonly List<Action> deferred=new();
        internal void FlushStatus(){
            foreach(var apply in deferred)apply();
            deferred.Clear();
        }
        internal void AddKeep(int entity,BattleSlotId side,IEnumerable<string> offers){
            var source=Providers[entity]=new Production{EntityId=entity,ProductionProviderId=entity,BattleSlotId=side};
            foreach(string offer in offers){
                int key=nextModel++;
                Models[key]=new Production{EntityId=entity,ProductionProviderId=source.ProductionProviderId,BattleSlotId=side,
                    Identifier=offer,ConditionsModelId=key};
                Keys.Add((entity,offer),key);
            }
        }
        private int nextModel=1000;
        internal void RemoveKeep(int hq,IEnumerable<string> offers){
            foreach(var key in offers)if(Keys.Remove((hq,key),out int model))Models.Remove(model);
            Providers.Remove(hq);
        }
        internal bool TryGetActiveProductionOption(int id,out Production p){
            if(id==31){p=Offer;return true;}
            return Models.TryGetValue(id,out p);
        }
        internal bool TryGetActiveProductionOption(ProductionId id,out Production p)=>TryGetActiveProductionOption((int)id,out p);
        internal Production GetProductionProvider(int id)=>id==111?Offer:Providers.GetValueOrDefault(id);
        internal bool IsProductionProvider(int id,out int owner){owner=id;return Providers.ContainsKey(id);}
        internal bool VisibleOnly=false;
        internal bool TryGetProductionOptionModelId(int owner,string name,out ProductionId key){
            if(Keys.TryGetValue((owner,name),out int k)&&(!VisibleOnly||Models[k].Status==Status.Visible)){
                key=(ProductionId)k;return true;
            }
            key=ProductionId.Invalid;return false;
        }
        internal bool IsConditionValid(int key)=>!Blocked.Contains(key);
        internal void SetProductionOptionStatus(string key,BattleSlotId side,Status target,Reason reason){
            Writes.Add((side,key,target));
            void Apply(){
                foreach(var p in Models.Values)if(p.Identifier==key&&p.BattleSlotId==side){
                    p.Status=target;
                    p.LockedReason=reason;
                }
            }
            if(DelayStatus)deferred.Add(Apply);else Apply();
        }
    }
    internal partial class Battle{
        internal int CurrentTick=0;
        internal Structures _structureSystem=new();
        internal World _unitSystem=new();
        internal World _productionSystem=>_unitSystem;
        internal World _conditionSystem=>_unitSystem;
        internal World _battleParticipantSystem=>_unitSystem;
    }
}
