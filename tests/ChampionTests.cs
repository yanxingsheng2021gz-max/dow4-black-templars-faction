// Host doubles for ChampionCap only. These do not simulate native timing,
// condition invalidation, resource expenditure or the game's rendering.
using System;
using System.Reflection;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Control.Actions;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Data.Conditions;
using KingArt.Data;
using KingArt.ListWrapper;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace BlackTemplars
{
    public static class ChampionTests
    {
        public static int Run()
        {
            int checks=0;
            void Test(bool result, string message) {
                if (!result) throw new Exception(message);
                checks++;
            }

            var sim = new UnitBuildOptionSimulationData { UnitIdentifier=Roster.Champion };
            var ui = new UnitBuildOptionData { Unit=new UnitData(), SimulationData=sim };
            var donor = new ConditionDataList();
            donor.Add(new AbstractConditionConfigData { Id="donor" });
            var existing = new Il2CppReferenceArray<AbstractConditionData>(1);
            existing[0]=new AbstractConditionData { UniqueId="donor" };
            sim.Conditions=existing;
            ui.Conditions=donor;
            bool Pass(string pack=Plugin.Pack, string unit=Roster.Champion, bool visible=true)
            {
                ChampionCap.PairConditions(pack,unit,ui,sim,ref visible);
                return visible;
            }
            Test(!Pass(visible:false) && ui.Conditions==donor,"research rejection lost");
            Test(Pass("other.json") && ui.Conditions==donor,"foreign roster");
            Test(Pass(unit:"unit_spm_test") && ui.Conditions==donor,"unrelated recruit");
            sim.Conditions=null!;
            Test(!Pass() && ui.Conditions==donor,"inconsistent source");
            sim.Conditions=existing;
            ui.Unit.Identifier="unit_spm_test";
            Test(!Pass() && ui.Conditions==donor,"stock donor");
            ui.Unit.Identifier=Roster.Champion;
            Test(Pass() && !ui.HideIfConditionsFail,"must stay visible");
            Test(donor.Count==1 && existing.Length==1 && ui.Conditions!=donor && existing!=sim.Conditions,"donor changed");
            Test(ui.Conditions.Count==2 && sim.Conditions.Length==2 && ui.Conditions[0]==donor[0] &&
                sim.Conditions[0]==existing[0],"lost inherited conditions");
            var rule=(HasUnitAmountConditionSimulationData)sim.Conditions[1];
            var row=(HasUnitAmountConditionData)ui.Conditions[1];
            Test(row.SimulationData==rule && row.UnitData==ui.Unit && row.Id==rule.UniqueId,"pair");
            Test(row.DisplayInToolTip && row.OnlyDisplayTooltipWhenConditionFail &&
                row.DisplayInTooltipIfOtherConditionsAreMet,"tooltip");
            Test(rule.Source==HasUnitAmountConditionSimulationData.UnitSource.All && rule.Amount==1 &&
                rule.Comparison==HasUnitAmountConditionSimulationData.CompareType.LessThan &&
                rule.UnitIdentifier==Roster.Champion,"wrong gate");
            Test(Pass() && ui.Conditions.Count==2 && sim.Conditions.Length==2,"duplicate cap");
            ui=new UnitBuildOptionData { Unit=new UnitData(), SimulationData=sim };
            sim.Conditions=null!;
            Test(Pass() && ui.Conditions.Count==1 && sim.Conditions.Length==1,"empty native list");
            var rank=typeof(Drill).GetMethod("Gate",BindingFlags.NonPublic|BindingFlags.Static)!;
            var second=new UnitBuildOptionData { Unit=new UnitData{Identifier=Roster.Brethren},
                SimulationData=new UnitBuildOptionSimulationData{UnitIdentifier=Roster.Brethren} };
            var batch=new System.Collections.Generic.List<UnitBuildOptionData>{ui,second};
            void Apply(string id=Roster.Barracks,bool publish=true)=>rank.Invoke(null,new object[]{id,Plugin.Pack,publish,batch});
            Apply(publish:false);
            Test(ui.Conditions.Count==1 && second.Conditions==null,"preflight unchanged");
            Apply("unrelated");
            Test(ui.Conditions.Count==1 && second.Conditions==null,"foreign barracks");
            Apply();
            Test(ui.Conditions.Count==2 && sim.Conditions[0] is HasUnitAmountConditionSimulationData,"cap survives tier");
            bool NativeArmoury(AbstractConditionConfigData card,AbstractConditionData sim){
                if(card is not OrConditionData pair || pair.SimulationData!=sim ||
                   pair.OrConditions.Count!=2 || pair.SimulationData.Conditions.Length!=2 || !pair.DisplayInToolTip)return false;
                for(int i=0;i<2;i++){
                    if(pair.OrConditions[i] is not HasStructureConditionData leaf ||
                       leaf.Structure.Identifier!="bdg_spm_production2_s"+(i+1) || leaf.Structure.Faction!=Faction.SpaceMarine ||
                       leaf.SimulationData!=pair.SimulationData.Conditions[i] || leaf.SimulationData.StructureIdentifier!=leaf.Structure.Identifier ||
                       leaf.SimulationData.Amount!=1 || leaf.SimulationData.Inverse || leaf.SimulationData.IncludesAllStructuresPhases)return false;
                }
                return true;
            }
            Test(NativeArmoury(ui.Conditions[1],sim.Conditions[1]),"champion native armoury stages");
            Test(NativeArmoury(second.Conditions![0],second.SimulationData.Conditions[0]),"brethren native armoury stages");
            Test(second.Conditions!.Count==1 && !second.HideIfConditionsFail &&
                second.SimulationData.Conditions[0].UniqueId==Roster.Brethren+"_tier","brethren armoury link");
            Apply();
            Test(ui.Conditions.Count==2 && second.Conditions.Count==1,"no double gate");
            var regular=new UnitBuildOptionData{Unit=new UnitData{Identifier="unit_bt_crusaders"},
                SimulationData=new UnitBuildOptionSimulationData{UnitIdentifier="unit_bt_crusaders"}};
            batch.Add(regular);
            AbstractScriptableData<StructureData>.Available=false;
            Apply();
            Test(batch.Count==1&&batch[0]==regular,"missing Armoury must not grant either elite or lose basic recruitment");
            AbstractScriptableData<StructureData>.Available=true;
            AbstractScriptableData<StructureData>.MissingAdvanced=true;
            batch.Add(second);Apply();
            Test(batch.Count==1&&batch[0]==regular,"missing upgraded armoury must not grant elite");
            AbstractScriptableData<StructureData>.MissingAdvanced=false;
            second.Unit.Faction=(Faction)9;
            batch.Add(second);Apply();
            Test(batch.Count==1&&batch[0]==regular,"unconverted elite template");
            second.Unit.Faction=Faction.SpaceMarine;
            batch.Add(second);
            second.SimulationData.Conditions=null!;
            Apply();
            Test(batch.Count==1&&batch[0]==regular,"mismatched tier link cannot unlock Brethren");

            Session.Battle=new Battle();
            var battle=Session.Battle;
            var p=battle._productionSystem;
            var units=battle._unitSystem;
            var order=new StartProductionAction();
            bool Can()=>ChampionCap.BeforeOrder(order);
            for(int alive=0;alive<=2;alive++)
            for(int queued=0;queued<=2;queued++)
            {
                battle.CurrentTick++;
                units.Alive=alive;
                p.Queued=queued;
                Test(Can()==(alive+queued<1),$"field={alive} queue={queued}");
            }
            units.Alive=p.Queued=0;
            battle.CurrentTick++;
            Test(Can(),"first order");
            p.Factory.EntityId=order._entityId=402;
            Test(!Can(),"same tick before queue readback");
            battle.CurrentTick++;
            p.Queued++;
            Test(!Can(),"other barracks");
            p.Queued--;
            Test(Can(),"cancel");
            battle.CurrentTick++;
            units.Alive++;
            Test(!Can(),"spawn");
            units.Alive--;
            Test(Can(),"death");
            battle.CurrentTick++;
            p.Factory.EntityId=403;
            Test(!Can(),"wrong factory");
            p.Factory.EntityId=402;
            p.Factory.BattleSlotId=3;
            Test(!Can(),"wrong factory owner");
            p.Factory.BattleSlotId=1;
            units.Throw=true;
            Test(!Can(),"champion count failed");
            units.Throw=false;
            units.Alive=1;
            p.Option.Identifier="other";
            Test(Can(),"other unit");
            p.Option.Identifier=Roster.Champion;
            order._battleSlotId=3;
            Test(Can(),"other player");
            order._battleSlotId=1;
            battle._isMultiplayerGame=true;
            Test(Can(),"multiplayer");
            battle._isMultiplayerGame=false;
            Session.Active=false;
            Test(Can(),"inactive");
            Session.Active=true;
            Session.Battle=new Battle();
            order._entityId=401;
            Test(Can(),"new battle");
            return checks;
        }
    }

    static class Roster {
        public const string Helbrecht=Triad.Marshal,Grimaldus=Triad.Chaplain,Castellan=Triad.Castellan;
        public static string Donor(string id)=>id switch{
            Helbrecht=>"unit_spm_termcptuniq_default",Grimaldus=>"unit_spm_chaplainuniq_default",
            Castellan=>"unit_spm_phoboscptuniq_default",_=>throw new ArgumentException(id)
        };
        public const string Champion="unit_bt_champion", Barracks="bdg_bt_barracks_s1", Brethren="unit_bt_brethren", Keep="bdg_bt_hq_s1";
        public static void FilterKeep(System.Collections.Generic.List<UnitBuildOptionData> items)=>throw new NotImplementedException();
    }
    static class Plugin
    {
        public const string Pack="blacktemplars.modkit.json";
        public static Assembly Kit=>throw new NotSupportedException();
        public static void Info(string message) {}
        public static void Warn(string message) {}
    }
    static class Session { public static bool Active=true; public static int Slot=>1; public static string Hero=>Triad.Marshal; public static Battle Battle=new(); }
    static class Commissions { public static bool CanOrder(Battle b,int side,int hq,Commission c)=>throw new InvalidOperationException("not a champion"); }
    class Battle { public bool _isMultiplayerGame; public int CurrentTick; public Systems _productionSystem=new(), _unitSystem=new(),_conditionSystem=new(); }
    class Producer { public int EntityId=401, BattleSlotId=1; }
    class ProductionOption {
        public string Identifier=Roster.Champion;
        public int ProductionProviderId=>11;
        public int ConditionsModelId=>1;
        public bool SpawnsBuildingInsteadOfUnit=>false;
        public KingArt.BattleLib.Production.ProductionOptionModel.ProductionOptionStatus Status=>0;
    }
    class Systems
    {
        public bool Throw;
        public int Alive,Queued;
        public Producer Factory=new();
        public ProductionOption Option=new();
        public bool TryGetActiveProductionOption(int id,out ProductionOption option){option=Option;return id==22;}
        public Producer GetProductionProvider(int id)=>id==11?Factory:throw new Exception();
        public bool IsConditionValid(int id)=>id==1;
        public int GetUnitCountForBattleSlotWithIdentifier(int slot,string id)=>
            !Throw && slot==1 && id==Roster.Champion ? Alive : throw new Exception();
        public int GetUnitInProductionCountForBattleSlotWithIdentifier(int slot,string id)=>
            slot==1 && id==Roster.Champion ? Queued : throw new Exception();
    }
}
namespace KingArt.BattleLib.Control.Actions { class StartProductionAction { public int _battleSlotId=1,_productionOptionId=22,_entityId=401; } }
namespace KingArt.BattleLib.Config { enum Faction {SpaceMarine=1} }
namespace KingArt.BattleLib.Production { class ProductionOptionModel { internal enum ProductionOptionStatus { Visible,Hidden,Locked } } }
namespace KingArt.BattleLib.Data
{
    class UnitBuildOptionSimulationData
    {
        public int Pointer=>42;
        public bool SpawnsBuildingInsteadOfUnit=>false;
        public string UnitIdentifier="";
        public Il2CppReferenceArray<AbstractConditionData> Conditions=null!;
    }
}
namespace KingArt.BattleLib.Data.Conditions
{
    class AbstractConditionData { public string UniqueId="";public int Pointer=>GetHashCode(); }
    class OrConditionSimulationData:AbstractConditionData {
        public Il2CppReferenceArray<AbstractConditionData> Conditions=null!;
    }
    class HasStructureConditionSimulationData:AbstractConditionData{
        public string StructureIdentifier="";
        public int Amount;
        public bool IncludesAllStructuresPhases,Inverse,ValidateTargetInstead;
        public Il2CppSystem.Collections.Generic.List<KingArt.BattleLib.Systems.StructureId>? _finishedStructures;
    }
    class HasUnitAmountConditionSimulationData : AbstractConditionData
    {
        public enum UnitSource { Spawned,All }
        public enum CompareType { GreaterThan,LessThan }
        public UnitSource Source;
        public CompareType Comparison;
        public int Amount;
        public string UnitIdentifier="";
    }
}
namespace KingArt.Data
{
    class UnitData { public string Identifier="unit_bt_champion";public Faction Faction=Faction.SpaceMarine; }
    class UnitBuildOptionData
    {
        public UnitData Unit=null!;
        public UnitBuildOptionSimulationData SimulationData=null!;
        public bool HideIfConditionsFail=true;
        public ConditionDataList Conditions=null!;
        public string Id=>"bdg_bt_barracks_s1_"+Unit.Identifier;
    }
    class AbstractConditionConfigData { public string Id=""; public virtual AbstractConditionData? AbstractSimulationData=>null; }
    class StructureData { public string Identifier=""; public Faction Faction=>Faction.SpaceMarine; }
    class AbstractScriptableData<T>{
        public static bool Available=true;
        public static bool MissingAdvanced;
        public static bool TryGetData(string id,out StructureData s){
            s=new(){Identifier=id};
            return Available&&(id=="bdg_spm_production2_s1"||!MissingAdvanced&&id=="bdg_spm_production2_s2");
        }
    }
    class OrConditionData:AbstractConditionConfigData{
        public ConditionDataList OrConditions=null!;
        public OrConditionSimulationData SimulationData=null!;
        public bool DisplayInToolTip,OnlyDisplayTooltipWhenConditionFail;
        public override AbstractConditionData AbstractSimulationData=>SimulationData;
    }
    class HasStructureConditionData:AbstractConditionConfigData{
        public StructureData Structure=null!;
        public HasStructureConditionSimulationData SimulationData=null!;
        public bool DisplayInToolTip,OnlyDisplayTooltipWhenConditionFail;
        public override AbstractConditionData AbstractSimulationData=>SimulationData;
    }
    class HasUnitAmountConditionData : AbstractConditionConfigData
    {
        public bool DisplayInToolTip,OnlyDisplayTooltipWhenConditionFail,DisplayInTooltipIfOtherConditionsAreMet;
        public HasUnitAmountConditionSimulationData SimulationData=null!;
        public UnitData UnitData=null!;
    }
}
namespace KingArt.ListWrapper
{
    class ConditionDataList
    {
        public Il2CppSystem.Collections.Generic.List<AbstractConditionConfigData> _list=new();
        public int Count=>_list.Count;
        public AbstractConditionConfigData this[int i]=>_list[i];
        public void Add(AbstractConditionConfigData d)=>_list.Add(d);
    }
}
namespace Il2CppSystem.Collections.Generic { class List<T> : System.Collections.Generic.List<T> {} }
namespace Il2CppInterop.Runtime.InteropTypes.Arrays
{
    class Il2CppReferenceArray<T>
    {
        private readonly T[] items;
        public Il2CppReferenceArray(int n){items=new T[n];}
        public int Length=>items.Length;
        public T this[int i] {get=>items[i];set=>items[i]=value;}
    }
}
namespace HarmonyLib
{
    class HarmonyMethod { public HarmonyMethod(Type t,string name) {} }
    class Harmony { public void Patch(object method,HarmonyMethod? prefix=null,HarmonyMethod? postfix=null) {} }
    static class AccessTools { public static object Method(Type t,string name,Type[]? args=null)=>throw new NotSupportedException(); }
}
namespace KingArt.BattleLib.Systems {enum StructureId {Invalid}}
