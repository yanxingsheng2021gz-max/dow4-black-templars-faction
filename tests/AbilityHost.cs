#nullable disable
using System;
using System.Collections.Generic;
using KingArt.BattleLib;
using KingArt.BattleLib.Abilities;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Entities;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Public.Upgrades;
using KingArt.BattleLib.Upgrades;

// Native boundary only. The verifier and source-side ownership checks are
// compiled from the production files, and the tables come from AbilityAssets.py.
internal class Native {
    private static int next;
    internal IntPtr Pointer=new(++next);
    internal T TryCast<T>() where T:class=>this as T;
}
internal class Rows<T>:List<T>{
    internal IntPtr Pointer=new Native().Pointer;
}
namespace Il2CppSystem.Collections.Generic {
    internal class List<T>:System.Collections.Generic.List<T>{}
}
namespace KingArt.BattleLib.Factions {
    internal enum BattleSlotId { Local=1,Other=2 }
}
namespace KingArt.BattleLib.Config {
    internal enum Faction { SpaceMarine=1 }
}
namespace KingArt.BattleLib.Data {
    internal class AbstractSimulationData<T>:Native{
        internal static readonly Dictionary<string,T> Table=new();
        internal static bool TryGetEntry(string key,out T v)=>Table.TryGetValue(key,out v);
        internal string Identifier="";
    }
    internal class UnitSimulationData:AbstractSimulationData<UnitSimulationData>{
        internal Faction Faction=Faction.SpaceMarine;
        internal bool IsHeroUnit=false;
        internal Rows<Native> SystemData=new();
    }
    internal class UpgradeSimulationData:AbstractSimulationData<UpgradeSimulationData>{
        internal Native[] PauseUpgradeConditions=Array.Empty<Native>(),UpgradeEffects=Array.Empty<Native>();
    }
    internal class AbstractAbilitySimulationData:AbstractSimulationData<AbstractAbilitySimulationData>{
        internal Native[] ExecutionConditions=Array.Empty<Native>();
        internal int Type=2;
        internal AbilityExecution Execution=AbilityExecution.Active;
    }
    internal class SlotData{
        internal string SlotTag="equipment",PreInstalledUpgradeIdentifier="";
        internal int SlotType=0;
        internal bool IgnoreUpgradeActions=false;
        internal List<Option> AvailableUpgradeOptions=new();
    }
    internal class Option{
        internal Native[] Conditions=Array.Empty<Native>();
        internal string UpgradeDataIdentifier="";
    }
    internal class Gear:Native{internal SlotData[] UpgradeSlots=new SlotData[5];}
    internal class Grid{internal List<Native> Orders=new();}
    internal class UIEntitySimulationData:Native{
        internal string AttachAbilityIdentifier="attach";
        internal List<Grid> CommandGridElements=new();
    }
}
namespace KingArt.BattleLib.Data.Actions{
    internal class AssignAbilityActionConfigSimulationData:Native{
        internal string AbilityIdentifier="";
        internal int AbilityType=2;
    }
}
namespace KingArt.BattleLib.Data.EntityOrders{
    internal class ExecuteAbilityOrderSimulationData:Native{internal AbstractAbilitySimulationData SimulationAbilityData;}
}
namespace KingArt.Data{
    internal class AbstractScriptableData<T>:Native{
        internal static Dictionary<string,T> Table=new();
        internal static bool TryGetData(string k,out T v)=>Table.TryGetValue(k,out v);
    }
    internal class Tag{internal string ClassRef="";}
    internal class UnitData:AbstractScriptableData<UnitData>{
        internal string Identifier="";
        internal Rows<Native> UnitySystemData=new();
        internal UnitSimulationData SimulationData=new();
        internal List<Tag> SpawnlordTags=new();
    }
    internal class UIEntityData:Native{
        internal UIEntitySimulationData SimulationData=new();
        internal int HealthBarType=7;
    }
    internal class UpgradeSlotsData:Native{
        internal List<Slot> UpgradeSlots=new();
        internal Gear SimulationData=new();
    }
    internal class Slot{
        internal int SlotType=0;
        internal string SlotTag="equipment";
        internal bool IgnoreUpgradeActions=false;
        internal UpgradeData PreInstalledUpgradeData;
        internal List<Choice> AvailableUpgradeOptions=new();
    }
    internal class Choice{
        internal List<Native> UpgradeConditions=new();
        internal UpgradeData Upgrade;
    }
    internal class UpgradeData{
        internal string Identifier="";
        internal UpgradeSimulationData SimulationData=new();
        internal List<Native> UpgradeEffects=new(),PauseUpgradeConditions=new();
    }
    internal class AssignAbilityActionConfigData:Native{internal AbilityData Ability;}
    internal class AbilityData{
        internal string Identifier="";
        internal AbstractAbilitySimulationData Linked;
        internal bool ThrowOnRead=false;
        internal AbstractAbilitySimulationData GetSimulationData()=>ThrowOnRead?throw new NullReferenceException():Linked;
        internal List<Native> ExecutionConditions=new(),RegisterOnMessageActions=new();
    }
    internal class OnHeroMeleeDamageTriggeredActionData:Native{}
}
namespace KingArt.BattleLib.Abilities{
    internal static class AbilityState {
        internal const string ReadyToExecute="ReadyToExecute",Executing="Executing";
    }
    internal enum AbilityExecution { Active,Passive }
    internal class Ability{
        internal int OwnerEntityId=11;
        internal string Identifier="";
        internal string State="ReadyToExecute",AbilityDisableReason="Restricted";
        internal bool Enabled=true,ExecutionConditionsValid=true;
    }
    internal class Skills{
        internal Dictionary<string,Ability> Records=new();
        internal bool HasAbility(int type,int id,string name,out string handle,bool ignoreAttachment){
            handle=name;
            return ignoreAttachment&&Records.ContainsKey(name);
        }
        internal bool TryGetAbility(int type,string handle,out Ability live)=>Records.TryGetValue(handle,out live);
    }
}
namespace KingArt.BattleLib.Public.Upgrades{
    internal class EntityUpgrades:Native {
        internal int EntityId=11;
        internal BattleSlotId BattleSlotId=BattleSlotId.Local;
    }
}
namespace KingArt.BattleLib.Upgrades{
    internal class UpgradeOptionModel:Native{
        internal Faction Faction=Faction.SpaceMarine;
        internal enum UpgradeOptionStatus{Visible,Locked}
        internal string Identifier="",SlotTag="equipment",LockedReason="UnavailableThisMission";
        internal UpgradeOptionStatus Status=UpgradeOptionStatus.Visible;
    }
    internal class Installed{
        internal bool Equipped=true;
        internal string _installedUpgradeIdentifier="",SlotTag="equipment";
        internal bool IsInstalled()=>Equipped;
    }
    internal class UpgradeSystem{
        internal bool Record=true;
        internal int FailOn=-1;
        internal List<Installed> Slots=new();
        internal List<UpgradeOptionModel> All=new();
        internal Dictionary<int,EntityUpgrades> Owners=new();
        internal Dictionary<int,List<UpgradeOptionModel>> Menus=new();
        internal bool TryGetEntityUpgrades(int id,out EntityUpgrades entity){
            entity=Record?Owners.GetValueOrDefault(id)??new EntityUpgrades{EntityId=id}:null;
            return entity!=null;
        }
        internal Installed[] GetUpgradeSlots(int id)=>id==FailOn?throw new InvalidOperationException("slot read failed"):Slots.ToArray();
        internal bool TryGetAllUpgradeOptions(BattleSlotId side,int id,List<UpgradeOptionModel> rows){
            rows.AddRange(Menus.GetValueOrDefault(id)??All);return true;
        }
        internal bool TryGetAvailableUpgradeOptions(BattleSlotId side,int id,List<UpgradeOptionModel> rows){
            foreach(var o in Menus.GetValueOrDefault(id)??All)
                if(o.Status==UpgradeOptionModel.UpgradeOptionStatus.Visible&&o.Faction==Faction.SpaceMarine)rows.Add(o);
            return true;
        }
    }
}
namespace KingArt.BattleLib.Entities{
    internal class Unit{
        internal bool IsActive=true,SyncIsInReserve=false;
        internal int EntityId=11;
        internal string Identifier="";
        internal BattleSlotId BattleSlotId=BattleSlotId.Local;
        internal bool IsMarkedForDelayedDeath=false;
        internal UnitSimulationData Data;
    }
}
namespace KingArt.BattleLib{
    internal class Units{
        internal Dictionary<int,Unit> Map=new();
        internal bool Fail=false;
        internal int Reads=0;
        internal bool TryGetUnit(int id,out Unit u)=>Map.TryGetValue(id,out u);
        internal void GetBattleSlotUnitsEntityIds(BattleSlotId side,List<int> ids){
            Reads++;
            if(Fail)throw new InvalidOperationException("injected host read failure");
            ids.AddRange(Map.Keys);
        }
    }
    internal class Players{
        internal BattleSlotId LocalBattleSlotId=BattleSlotId.Local;
        internal Faction Faction=Faction.SpaceMarine;
        internal Faction GetFaction(BattleSlotId id)=>Faction;
    }
    internal class Battle:Native{
        internal class Heroes {
            internal bool Down=false;
            internal bool IsDownedHero(int id,out int slot,out int entity){slot=1;entity=id;return Down;}
        }
        internal Heroes _heroSystem=new();
        internal bool _isMultiplayerGame=false;
        internal Players _battleParticipantSystem=new();
        internal Units _unitSystem=new();
        internal UpgradeSystem _upgradeSystem=new();
        internal Skills _abilitySystem=new();
    }
}
namespace BlackTemplars{
    internal static class NativeChapter{
        public const string Captain="unit_spm_termcptuniq_default";
        public static bool Confirmed=true;
        public static bool Owns(Battle b,BattleSlotId side)=>Confirmed&&b==Session.Battle&&Session.Slot==(int)side;
    }
    internal static class Plugin{
        internal static List<string> Logs=new(),Warnings=new();
        internal static void Info(string s)=>Logs.Add(s);
        internal static void Warn(string s)=>Warnings.Add(s);
    }
    internal static class Session{
        internal static bool Active=true;
        internal static int Slot=1;
        internal static string Hero="";
        internal static Battle Battle;
    }
}
