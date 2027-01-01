#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using KingArt.BattleLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Production;
using KingArt.BattleLib.Public.Resources.FactionResourceBrokers;
using KingArt.BattleLib.Research;
using KingArt.BattleLib.Resources;

namespace KingArt.BattleLib.Config {
    internal enum Faction{SpaceMarine=1,Ork=2}
}
namespace KingArt.BattleLib.Data {
    internal class StructureSimulationData {
        public static readonly Dictionary<string,StructureSimulationData> Cards=new();
        public string Identifier;
        public Faction Faction=Faction.SpaceMarine;
        public List<ConstructionSitePhaseSimulationData> StructureSimPhases=new(){new()};
        public static bool TryGetEntry(string key,out StructureSimulationData card)=>Cards.TryGetValue(key,out card);
    }
    internal class ConstructionSitePhaseSimulationData {
        public float MaxConstructionPoints=20,AutoGainedConstructionPointsPerSecond=1;
        public T TryCast<T>()where T:class=>this as T;
    }
}
namespace KingArt.BattleLib.Production {
    internal class ConstructionOptionModel {
        internal enum ConstructionOptionStatus{Visible,Locked,Hidden}
        public string Identifier;
        public string StructureIdentifier;
        public ConstructionOptionStatus Status;
        public string LockedReason="TemporarilyLocked";
        public bool Hidden;
        public ConstructionOptionModel Data=>this;
        public int ConditionsModelId;
        public int[] Conditions=Array.Empty<int>();
        public Faction Faction=Faction.SpaceMarine;
    }
    internal class ConstructionSystem {
        public readonly Dictionary<string,ConstructionOptionModel> Cards=new();
        public void Add(string suffix,int gate=-1){
            var id="bdg_spm_"+suffix;
            var key="con_spm_"+suffix;
            Cards.Add(key,new ConstructionOptionModel{
                Identifier=key,StructureIdentifier=id,ConditionsModelId=gate,Status=ConstructionOptionModel.ConstructionOptionStatus.Visible,
                Hidden=false,Conditions=gate<0?Array.Empty<int>():new[]{gate}});
            StructureSimulationData.Cards[id]=new StructureSimulationData{Identifier=id};
        }
        public bool TryGetConstructionOptionByIdentifier(BattleSlotId id,string key,out ConstructionOptionModel model){
            if(id!=BattleSlotId.Player)throw new Exception("foreign menu read");
            return Cards.TryGetValue(key,out model);
        }
    }
    internal class Gate {
        public int ModelId;
        public BattleSlotId BattleSlotId=BattleSlotId.Player;
        public int[] Conditions={1};
        public bool IsValid;
    }
    internal sealed class ConditionSystem {
        public ConditionSystem _activeGlobalConditions=>this;
        public Dictionary<int,Gate> Items=new();
        public bool TryGetActive(int id,out Gate gate)=>Items.TryGetValue(id,out gate);
    }
}
namespace KingArt.BattleLib.Public.Resources.FactionResourceBrokers {
    internal class Broker {
        public BattleSlotId BattleSlotId=BattleSlotId.Player;
        public T TryCast<T>()where T:class=>this as T;
    }
    internal class SpaceMarineResourceBroker:Broker{public float _totalCommandPointDamage=352;}
}
namespace KingArt.BattleLib.Resources {
    internal enum ResourceType{CommandPoints}
    internal class Wallet {
        public BattleSlotId BattleSlotId=BattleSlotId.Player;
        public Broker FactionBroker=new SpaceMarineResourceBroker();
    }
    internal class ResourceSystem {
        public bool Enabled=true;
        public float Actual=0;
        public int Reads=0;
        public Wallet Mine=new();
        public Wallet Other=new(){BattleSlotId=BattleSlotId.Bot};
        public ResourceSystem _battleSlotResourceProductionModels=>this;
        public List<int> _activeList=new(){1,2};
        public bool TryGetActive(int id,out Wallet w){w=id==1?Mine:Other;return true;}
        public bool StratagemsEnabledForBattleSlot(BattleSlotId id)=>Enabled;
        public float GetResource(BattleSlotId id,ResourceType type){
            if(id!=BattleSlotId.Player||type!=ResourceType.CommandPoints)throw new Exception("foreign wallet read");
            Reads++;
            return Actual;
        }
    }
}
namespace KingArt.BattleLib.Research {
    internal class ResearchOptionModel{
        public BattleSlotId BattleSlotId=BattleSlotId.Player;
        public string Identifier="res_spm_productionspeed_prod1";
    }
    internal class ResearchSystem {
        public List<int> Providers=new(){12,13};
        public List<ResearchOptionModel> Models=new(){new(),new()};
        public int Lookups=0;
        public void GetResearchProviders(BattleSlotId id,List<int> ids)=>ids.AddRange(Providers);
        public void GetAvailableResearchOptions(int e,List<ResearchOptionModel> dst){
            if(e!=12)throw new Exception("foreign provider read");
            Lookups++;
            dst.AddRange(Models);
        }
    }
}
namespace KingArt.BattleLib {
    internal partial class Battle {
        public ConstructionSystem _constructionSystem=new();
        public ConditionSystem _conditionSystem=new();
        public ResourceSystem _resourceSystem=new();
        public ResearchSystem _researchSystem=new();
        public bool Verified=true;
    }
}
namespace BlackTemplars {
    internal static class NativeChapter {
        public const string Captain="unit_spm_termcptuniq_default";
        public static int Local(Setup setup)=>setup.Local;
        public static bool Owns(Battle b,BattleSlotId side)=>b.Verified&&side==BattleSlotId.Player&&Local(b.BattleSetup)==(int)side;
    }
}
