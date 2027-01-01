#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Data.Conditions;
using KingArt.Data;
using KingArt.ListWrapper;
using KingArt.Ui.Public.MVVM;

// Simulate pointer identity, shallow cloning, distinct registry indexes and
// delayed registration faults. No Unity or BepInEx process is involved.
namespace Il2CppInterop.Runtime.InteropTypes
{
    internal class Il2CppObjectBase
    {
        private static readonly Dictionary<IntPtr,Il2CppObjectBase> heap=new();
        internal IntPtr Pointer;
        internal Il2CppObjectBase(){Publish();}
        internal Il2CppObjectBase(IntPtr p){Pointer=p;}
        private void Publish(){Pointer=new IntPtr(heap.Count+1);heap.Add(Pointer,this);}
        internal Il2CppObjectBase Copy(){var copy=(Il2CppObjectBase)MemberwiseClone();copy.Publish();return copy;}
        internal T TryCast<T>() where T:class=>heap[Pointer] as T;
    }
}
namespace Il2CppInterop.Runtime.InteropTypes.Arrays
{
    internal class Il2CppReferenceArray<T>:List<T>
    {
        internal Il2CppReferenceArray(int length):base(Enumerable.Repeat(default(T),length)){}
        internal Il2CppReferenceArray(T[] entries):base(entries){}
        internal int Length=>Count;
    }
}
namespace Il2CppSystem.Collections.Generic {
    internal class List<T>:System.Collections.Generic.List<T>{
        internal IntPtr Pointer=>new IntPtr(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this));
    }
}
namespace UnityEngine
{
    internal enum HideFlags{DontUnloadUnusedAsset}
    internal class Object:Il2CppObjectBase{
        internal string name;
        internal HideFlags hideFlags;
        internal static Object Instantiate(Object x)=>(Object)x.Copy();
        internal static void Destroy(Object x){x.name="retired";}
    }
}
namespace KingArt.BattleLib.Config
{
    internal enum Faction{SpaceMarine}
    internal class ScenarioConfig{internal Dictionary<Faction,Il2CppSystem.Collections.Generic.List<string>> FactionsAvailableHeroes=new();}
    internal class Choice{internal Faction ChosenFaction=(Faction)9; internal Il2CppSystem.Collections.Generic.List<string> ChosenHeroIdentifiers=new();}
    internal class Setup{internal List<Choice> Slots=new();}
}
namespace KingArt.BattleLib
{
    internal partial class Battle:Il2CppObjectBase{internal static Battle Instance=new();internal bool _isMultiplayerGame=false;internal Setup BattleSetup=new();}
}
namespace KingArt.BattleLib.Combat {internal enum CombatStyle{Ranged,Melee}}
namespace KingArt.BattleLib.Data
{
    internal enum CombatStyleChange{Allowed,Forbidden}
    internal class AbstractSystemData:Il2CppObjectBase{
        internal AbstractSystemData(){}
        internal AbstractSystemData(IntPtr p):base(p){}
    }
    internal class AbstractSimulationData<T>:Il2CppObjectBase where T:AbstractSimulationData<T>
    {
        internal class Index{internal List<T> Writable=new();}
        internal static Index SortedData=new();
        internal static Dictionary<string,T> DataByName=new();
        internal static bool TryGetEntry(string id,out T row)=>DataByName.TryGetValue(id,out row);
        internal static bool HasEntry(string key)=>DataByName.ContainsKey(key);
        internal string Identifier;
        internal void Register(string key){
            Identifier=key;
            DataByName.Add(key,(T)this);
            SortedData.Writable.Add((T)this);
            if(key==BlackTemplars.Plugin.Fault)throw new InvalidOperationException("Injected partial publication failure");
        }
    }
    internal class UnitSimulationData:AbstractSimulationData<UnitSimulationData>{
        internal bool IsHeroUnit=true,IsMeleeSpecialist;
        internal KingArt.BattleLib.Combat.CombatStyle DefaultStyle;
        internal CombatStyleChange CombatStyleChange;
        internal Faction Faction=Faction.SpaceMarine;
        internal Il2CppSystem.Collections.Generic.List<AbstractSystemData> SystemData=new();
        internal Il2CppReferenceArray<ModelDataAmount> Models;
        internal int GetStaticMemberCount()=>Models.Sum(m=>m.Amount);
        internal int Vehicles=0;
        internal int GetVehicleMemberCount()=>Vehicles;
    }
    internal class ModelDataAmount{
        internal readonly string ModelDataIdentifier;
        internal readonly int BaseAmount;
        internal int Amount=>BaseAmount;
        internal ModelDataAmount(string key,int count){ModelDataIdentifier=key;BaseAmount=count;}
    }
    internal class UnitBuildOptionSimulationData:Il2CppObjectBase{
        internal bool SpawnsBuildingInsteadOfUnit=false;
        internal string UnitIdentifier;
        internal Il2CppReferenceArray<AbstractConditionData> Conditions;
    }
}
namespace KingArt.BattleLib.Data.Conditions
{
    internal class AbstractConditionData:Il2CppObjectBase{internal string UniqueId;}
    internal class IsHeroUnspawnedSimulationData:AbstractConditionData{internal string UnitIdentifier;}
}
namespace KingArt.ListWrapper
{
    internal class SystemDataList:Il2CppObjectBase{
        private readonly List<IAbstractSystemData> items=new();
        internal int Count=>items.Count;
        internal IAbstractSystemData this[int i]=>items[i];
        internal void Add(IAbstractSystemData t)=>items.Add(t);
    }
    internal class ConditionDataList{
        internal Il2CppSystem.Collections.Generic.List<AbstractConditionConfigData> _list=new();
        internal int Count=>_list.Count;
        internal AbstractConditionConfigData this[int i]=>_list[i];
        internal void Add(AbstractConditionConfigData entry)=>_list.Add(entry);
    }
}
namespace KingArt.Data
{
    internal class AbstractScriptableData<T>:UnityEngine.Object{
        internal static Dictionary<string,T> DataByName=new();
        internal static bool TryGetData(string key,out T row)=>DataByName.TryGetValue(key,out row);
    }
    internal class IAbstractSystemData:Il2CppObjectBase{
        public AbstractSystemData SimulationData{get;set;}
        internal IAbstractSystemData(){}
        internal IAbstractSystemData(IntPtr p):base(p){}
    }
    internal class HeroData:IAbstractSystemData{}
    internal class ReviverData:IAbstractSystemData{}
    internal class UIEntityData:IAbstractSystemData{}
    internal class UnitData:AbstractScriptableData<UnitData>{
        internal string Identifier,DisplayName;
        internal Faction Faction=>SimulationData.Faction;
        internal UnitSimulationData SimulationData=new();
        internal SystemDataList UnitySystemData=new();
        internal Il2CppSystem.Collections.Generic.List<ModelAmount> Models=new();
    }
    internal class ModelAmount{internal ModelData Model;internal int Amount;}
    internal class ModelData{internal string Identifier;}
    internal class AbstractConditionConfigData:Il2CppObjectBase{
        internal string Id;
        internal virtual AbstractConditionData AbstractSimulationData=>null;
    }
    internal class IsHeroUnspawnedConditionData:AbstractConditionConfigData{
        internal IsHeroUnspawnedSimulationData SimulationData;
        internal UnitData HeroUnit;
    }
    internal class UnitBuildOptionData{
        internal bool HideIfConditionsFail;
        internal string Id;
        internal UnitData Unit;
        internal UnitBuildOptionSimulationData SimulationData=new();
        internal ConditionDataList Conditions=new();
    }
}
namespace KingArt.Ui.Public.MVVM
{
    internal class DropDownImageEntry:Il2CppObjectBase{internal string Text,TooltipTitle="";}
}
namespace Assets.Code{internal enum GameSetupType{Skirmish}}
namespace Assets.Code.UI.com.kingart.dow.ui.Party
{
    internal class Slot:Il2CppObjectBase{
        internal bool IsOccupiedByLocalPlayer=true,IsOccupiedByAI=false,MayChangeProperties=true;
        internal Choice BattleSetup=new();
    }
    internal class SetupView{
        internal GameSetupType SetupType=GameSetupType.Skirmish;
        internal bool IsMultiplayer=false,IsRankedGame=false;
        internal ScenarioConfig Scenario=new();
    }
    internal class Service{internal Slot LocalSetupSlot;}
    internal class Picker{
        internal List<DropDownImageEntry> AvailableEntries=new();
        internal DropDownImageEntry Selected;
        internal void UpdateValues(List<DropDownImageEntry> list,DropDownImageEntry selected,bool locked){
            AvailableEntries=list;Selected=selected;
        }
    }
    internal class PlayerSlotViewModel{
        internal Slot AssignedSetupSlot=new();
        internal Service GameSetupService=new();
        internal SetupView ActiveSetup=new();
        internal bool IsLocalPlayerSlot=true;
        internal Picker FactionHeroSetting=new();
        internal void RefreshFactionHeroes(bool b){}
    }
}
namespace HarmonyLib{
    internal class HarmonyMethod{internal HarmonyMethod(Type t,string key){}}
    internal class Harmony{internal void Patch(MethodInfo m,HarmonyMethod prefix=null,HarmonyMethod postfix=null,HarmonyMethod transpiler=null){}}
    internal static class AccessTools{
        internal static MethodInfo Method(Type t,string name,Type[] args=null)=>
            t.GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static);
        internal static FieldInfo Field(Type t,string name)=>t.GetField(name);
    }
}
namespace DoW4.ModKit.Data
{
    internal class Factions{internal void MakeSelectable(){} internal void EnsureHeroes(){}}
    internal class StartingStructures{internal void Preflight(){}}
    internal class UnitCloneStats{internal void Apply(){}}
    internal static class UnitClones{internal static void DropStarterTags(UnitSimulationData unit,string id){}}
    internal static class EffectTree{
        internal static Il2CppObjectBase AsRealType(Il2CppObjectBase node)=>node.TryCast<Il2CppObjectBase>();
        internal static Il2CppObjectBase CloneAs(Il2CppObjectBase node)=>node.Copy();
    }
    internal class ComponentEntry{
        internal static int Balance;
        private bool added;
        internal ComponentEntry(Il2CppObjectBase copy,Il2CppObjectBase original,string path,string source,string id){
            if(copy.Pointer==original.Pointer)throw new InvalidOperationException("shared component");
        }
        internal static Action SnapshotOwners(IEnumerable<ComponentEntry> parts,string donor,string id)=>()=>{};
        internal void Add(){added=true;Balance++;}
        internal void Remove(){if(added)Balance--;added=false;}
        internal void Verify(){}
    }
}
namespace DoW4.ModKit.Visuals{
    internal static class Texts{
        internal static void BindCloneUi(UIEntityData view,string donor,string id){}
        internal static void TryGetText(){}
    }
}
namespace BlackTemplars
{
    internal static class Plugin{
        internal const string Pack="blacktemplars.modkit.json";
        internal static bool Chinese=false,OurPack=true;
        internal static string Fault="";
        internal static Assembly Kit=>typeof(Plugin).Assembly;
        internal static void Info(string text){}
        internal static void Warn(string text){}
    }
    internal static class Session{
        internal static bool Active=false;
        internal static int Slot=2;
        internal static string Hero="";
        internal static KingArt.BattleLib.Battle Battle=>KingArt.BattleLib.Battle.Instance;
        internal static string OfficerFor(Setup setup){
            var picked=setup.Slots.Single().ChosenHeroIdentifiers.SingleOrDefault();
            return Roster.Officers.Contains(picked)?picked:"";
        }
    }
    internal static class Admission{internal static bool Registered=>true;}
}
