// Managed fixture: compile the production consumer and receipt implementation,
// replacing only the engine, session gate and Harmony dispatch.
using System;
using System.Collections.Generic;
using System.Linq;
using KingArt.BattleLib;
using KingArt.BattleLib.Combat;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Entities;
using KingArt.BattleLib.Entities.Control;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Systems;
using KingArt.BattleLib.Public.Stats;
using KingArt.BattleLib.Public.Combat.Components;
using KingArt.BattleLib.Public.Entities.Entities.Components;
using KingArt.GameConfig.Public.Types;
using Health = KingArt.BattleLib.Entities.Entities.Components.Health;
using Effects = Il2CppSystem.Collections.Generic.List<KingArt.GameConfig.Public.Types.StatusEffectType>;

namespace HarmonyLib
{
    public class Harmony { public void Patch(object test, HarmonyMethod postfix) {} }
    public class HarmonyMethod { public HarmonyMethod(Type type, string name) {} }
    public class AccessTools { public static object Method(Type type, string name, Type[] args) => new(); }
}
namespace Il2CppSystem.Collections.Generic
{
    public class List<T> : System.Collections.Generic.List<T>
    {
        private static int next = 0;
        public IntPtr Pointer = ++next;
    }
}
namespace KingArt.GameConfig.Public.Types { public enum StatusEffectType { Electrocuted_Psyker, Other } }
namespace KingArt.BattleLib.Systems { public enum ReactionType { Stumble, Knockdown, Killed } }
namespace KingArt.BattleLib.Factions { public enum BattleSlotId { Local=1, Enemy=2 } }
namespace KingArt.BattleLib.Config { public enum Faction { SpaceMarine=1, Other=2 } }
namespace KingArt.BattleLib.Data
{
    public enum CombatStyleChange { Forbidden, Allowed }
    public class DataRow
    {
        public string Identifier = "";
        public Faction Faction = Faction.SpaceMarine;
        public bool IsHeroUnit;
        public CombatStyle DefaultStyle = CombatStyle.Melee;
        public CombatStyleChange CombatStyleChange = CombatStyleChange.Forbidden;
        public int Maximum=800,MemberCount=1;
        public int GetMaxHealth()=>Maximum;
        public int GetStaticMemberCount()=>MemberCount;
    }
}
namespace KingArt.BattleLib.Entities.Control
{
    public enum UnitStateType { Idle, MoveAndMelee }
    public class Behaviour
    {
        public UnitStateType State;
        public CombatStyle Style = CombatStyle.Melee;
        public bool TryGetCurrentCombatStyle(int id, out CombatStyle style) { style = Style; return true; }
        public bool TryGetCurrentCombatState(int id, out UnitStateType state) { state = State; return true; }
        public bool IsTryingToAttackInMelee(int id, out int enemy) { enemy=0; return false; }
    }
}
namespace KingArt.BattleLib.Public.Stats
{
    public readonly record struct Entity((int Id, ushort Generation) _Identity_k__BackingField)
    {
        public bool IsNone => _Identity_k__BackingField.Id <= 0;
        public bool IsAny => false;
    }
    public readonly record struct StatsHandle(Entity Entity)
    {
        public StatsHandle(int id) : this(new Entity((id,1))) { }
    }
    public class StatsSystem
    {
        public readonly Dictionary<(Entity, Type),object> Data = new();
        public readonly HashSet<Entity> Dead = new();
        public readonly HashSet<Entity> Writes = new();
        public StatsSystem World => this;
        public bool FailRead, FailWriteAfter;
        public bool LoseDamageReadback,CommitDamageWrite,DamageHidden;
        public bool IsAlive(Entity e) => !Dead.Contains(e);
        public bool IsAlive(ref StatsHandle h) => IsAlive(h.Entity);
        public void Put<T>(StatsHandle h, T value) where T:struct => Data[(h.Entity, typeof(T))]=value;
        public T Get<T>(StatsHandle h) where T:struct => (T)Data[(h.Entity,typeof(T))];
        public bool TryGet<T>(ref StatsHandle h,out T value) where T:struct
        {
            if(FailRead) throw new InvalidOperationException("stats path unavailable");
            return TryGetComponent(h.Entity, out value);
        }
        public bool TryGetComponent<T>(Entity e, out T value) where T:struct
        {
            value = default;
            if (DamageHidden && typeof(T) == typeof(Damage)) return false;
            if(!Data.TryGetValue((e,typeof(T)),out var data)) return false;
            value=(T)data;
            return true;
        }
        public void SetComponent<T>(Entity e,T value) where T:struct {Writes.Add(e);Put(new StatsHandle(e),value);}
        public void Set<T>(ref StatsHandle h,T value) where T:struct
        {
            Writes.Add(h.Entity);
            if (LoseDamageReadback && typeof(T) == typeof(Damage))
            {
                DamageHidden=true;
                LoseDamageReadback=false;
                if (CommitDamageWrite) Put(h,value);
                return;
            }
            Put(h,value);
            if(FailWriteAfter) throw new InvalidOperationException("wrapper threw after successful native set");
        }
    }
}
namespace KingArt.BattleLib.Public.Combat.Components
{
    public struct Damage { public float BaseValue,Value,AbsoluteModifier,VolatileAbsoluteModifier; public bool IsDirty; }
    public struct ArmorPenetration { public float BaseValue,Value,AbsoluteModifier; public bool IsDirty; }
    public struct FiringRate { public float BaseValue,Value,AbsoluteModifier,VolatileAbsoluteModifier; public bool IsDirty; }
    public struct AgainstHeroDamageMultiplier { public float BaseValue,Value,AbsoluteModifier,VolatileAbsoluteModifier; public bool IsDirty; }
    public struct AgainstHeavyInfantryDamageMultiplier { public float BaseValue,Value,AbsoluteModifier,VolatileAbsoluteModifier; public bool IsDirty; }
    public struct AgainstLightVehicleDamageMultiplier { public float BaseValue,Value,AbsoluteModifier,VolatileAbsoluteModifier; public bool IsDirty; }
    public struct AgainstVehicleDamageMultiplier { public float BaseValue,Value,AbsoluteModifier,VolatileAbsoluteModifier; public bool IsDirty; }
    public struct AgainstHeavyVehicleDamageMultiplier { public float BaseValue,Value,AbsoluteModifier,VolatileAbsoluteModifier; public bool IsDirty; }
}
namespace KingArt.BattleLib.Public.Entities.Entities.Components
{
    public struct AoEDamageTakenMultiplier { public float BaseValue,Value,AbsoluteModifier; public bool IsDirty; }
    public struct IncomingDamageMultiplier { public float BaseValue,Value,AbsoluteModifier,VolatileAbsoluteModifier; public bool IsDirty; }
    public struct MotionSpeed
    {
        public float BaseValue,Value,AbsoluteModifier,VolatileAbsoluteModifier;
        public bool IsDirty;
        public void SetBaseValue(float x) => BaseValue=x;
    }
}
namespace KingArt.BattleLib.Entities.Entities.Components
{
    public struct Health
    {
        public int _baseMax;
        public int BaseMax { set => _baseMax=value; }
        public float Current, Max;
        public bool IsDirty;
    }
}
namespace KingArt.BattleLib.Public.Entities.Entities.Systems
{
    public class FinalizeHealthSystem
    {
        public class UpdateValueProcess
        {
            public UpdateValueProcess(float scale) { }
            public void Execute(ref Health hp) => hp.Max=hp._baseMax;
        }
    }
}
namespace KingArt.BattleLib.Entities
{
    public class Member
    {
        public int EntityId, UnitEntityId;
        public bool IsDead, IsDying, IsAttached;
    }
    public class Unit
    {
        public int EntityId;
        public IntPtr Pointer => EntityId;
        public BattleSlotId BattleSlotId;
        public UnitId UnitId => (UnitId)EntityId;
        public DamageModelId DamageModelId => (DamageModelId)EntityId;
        public StatsHandle StatsHandle => new(EntityId);
        public bool IsMarkedForDelayedDeath;
        public bool IsActive=true,SyncIsInReserve;
        public DataRow Data = new();
        public string Identifier => Data.Identifier;
        public (float X,float Y) Position;
        public List<Member> Members = new();
        public bool TryGetMember(int id,out Member? member)
        {
            member = Members.Find(x=>x.EntityId==id);
            return member != null;
        }
    }
}
namespace KingArt.BattleLib.Combat
{
    public enum UnitId { Invalid }
    public enum DamageModelId { Invalid }
    public enum WeaponModelId { Invalid }
    public enum CombatInteractionType { Melee, Charge, Ranged, SecondaryRanged, Combat }
    public enum WeaponIterationMode { IncludeMembers }
    public enum UnitAttachmentTargeting { MainOnly }
    public enum CombatStyle { None, Melee, Ranged }
    public class UnitSystem
    {
        public IntPtr Pointer = 1;
        public Dictionary<int, Unit> Map = new();
        public HashSet<int> Attached = new();
        public void GetAllUnitEntityIds(List<int> ids) => ids.AddRange(Map.Keys);
        public bool CanModelEnterReaction(int id, ReactionType type, int source, bool charge) => true;
        public bool TryGetUnit(int id, out Unit u) => Map.TryGetValue(id, out u!);
        public bool TryGetMember(int id, out Member? m)
        {
            foreach(var u in Map.Values) if(u.TryGetMember(id,out m))return true;
            m=null;
            return false;
        }
        public bool IsUnitAttachedToAnotherUnit(int id, out int a, out int b){a=b=0;return Attached.Contains(id);}
        public bool IsAnotherUnitAttached(int id, out int a, out int b){a=b=0;return false;}
    }
    public class DamageModel
    {
        public enum DamageModelTag { Infantry, LightInfantry, HeavyInfantry, LightVehicle, Vehicle, HeavyVehicle }
        public DamageModelTag Tag;
        public int EntityId;
        public DamageModelId DamageModelId => (DamageModelId)EntityId;
        public ushort Generation=1;
        public StatsHandle StatsHandle => new(new Entity((EntityId,Generation)));
        public BattleSlotId BattleSlotId;
        public float CurrentHealth=400, MaxHealth=800;
        public float GetMaxHealthWithCurrentMembers()=>MaxHealth;
        public bool Invulnerable;
        public Effects? StatusEffectTypeImmunity;
    }
    public class WeaponModel
    {
        public int SourceUnitEntityId, OwningEntityId, Target;
        public WeaponModelId ModelId, ParentId;
        public DamageModelId DamageModelId => (DamageModelId)SourceUnitEntityId;
        public string Identifier="",OwnerIdentifier="";
        public CombatInteractionType WeaponType;
        public ushort Generation=1;
        public StatsHandle StatsHandle => new(new Entity(((int)ModelId,Generation)));
        public List<int> CurrentTargets=new(){1};
        public bool Enabled=true;
        public CombatStyle DisabledInCombatStyle;
    }
    public class Pool : Dictionary<WeaponModelId,WeaponModel>
    {
        public bool TryGetActive(WeaponModelId id,out WeaponModel? weapon)=>TryGetValue(id,out weapon);
    }
    public class CombatSystem
    {
        public Dictionary<DamageModelId,DamageModel> Models = new();
        public Pool _weaponModels = new();
        public int CommanderTarget;
        public Dictionary<int,int> Targets=new();
        public bool TryGetDamageModelId(int id, out DamageModelId mid){mid=(DamageModelId)id;return Models.ContainsKey(mid);}
        public bool TryGetDamageModel(DamageModelId mid,out DamageModel? dm)=>Models.TryGetValue(mid,out dm);
        public StatsHandle GetStatsHandle(DamageModelId id)=>Models[id].StatsHandle;
        public StatsHandle GetWeaponStatsHandle(WeaponModelId id)=>_weaponModels[id].StatsHandle;
        public int GetCurrentTargetEntityId(int id, WeaponIterationMode scope, CombatInteractionType mask, bool main)=>Targets.GetValueOrDefault(id,CommanderTarget);
        public void GetCurrentWeaponTargetInfo(WeaponModelId id, out int t, out int p){t=_weaponModels[id].Target;p=0;}
        public void ApplyHealing(DamageModelId id,float healing, UnitAttachmentTargeting which)=>Models[id].CurrentHealth+=healing;
        public void FillAllWeaponIdsInto(int id,WeaponIterationMode scope,List<WeaponModelId> list,bool clear)
        {
            if(clear) list.Clear();
            foreach(var w in _weaponModels.Values)
                if(w.SourceUnitEntityId==id){list.Add(w.ModelId);list.Add(w.ModelId);}
        }
    }
}
namespace KingArt.BattleLib
{
    public class SimulationConversionUtil { public static int SecondsToTicks(float n)=>(int)n*10; }
    public class Heroes
    {
        public bool Down;
        public bool IsDownedHero(int id, out string name, out int player){name="";player=0;return Down;}
    }
    public class Teams
    {
        public BattleSlotId LocalBattleSlotId=BattleSlotId.Local;
        public Faction LocalFaction=Faction.SpaceMarine;
        public Faction GetFaction(BattleSlotId side)=>side==LocalBattleSlotId?LocalFaction:Faction.Other;
        public bool IsNeutral(BattleSlotId a,BattleSlotId b)=>false;
        public bool IsEnemy(BattleSlotId a,BattleSlotId b)=>a!=b;
    }
    public class Battle
    {
        public static Battle? Instance;
        public int CurrentTick;
        public bool _isMultiplayerGame;
        public IntPtr Pointer=1;
        public Heroes _heroSystem=new();
        public Teams _battleParticipantSystem=new();
        public UnitSystem _unitSystem=new();
        public CombatSystem _combatSystem=new();
        public StatsSystem _statsSystem=new();
        public Behaviour _behaviourSystem=new();
    }
}
namespace BlackTemplars
{
    public static class Plugin
    {
        public static readonly List<string> Warnings=new();
        public static readonly List<string> ChampionLogs=new();
        public static void Info(string line){if(line.StartsWith("[BT Champion]"))ChampionLogs.Add(line);}
        public static void Warn(string line)=>Warnings.Add(line);
    }
    public static class Session
    {
        public static Battle? Battle=>KingArt.BattleLib.Battle.Instance;
        public static bool Active=true;
        public static bool WrathActive,WarCryActive;
        public static int Slot=1;
        public static string Hero="";
    }
    internal static class ChapterTech { internal static bool Advance,Discipline; }
    internal static partial class Roster { internal static bool Ready=true; }
    internal static partial class Combat
    {
        internal static bool Permit(UnitSystem units,int model,ReactionType type)
        {
            bool answer=true;
            Resist(units,model,type,45,ref answer);
            return answer;
        }
    }
    public static partial class CombatHarness
    {
        private static int checks;
        private static void Check(bool ok,string op)
        {
            if(!ok)throw new InvalidOperationException(op+"; "+string.Join(", ",Plugin.Warnings));
            checks++;
        }
        private static void Eq(float value,float target,string op)=>Check(Math.Abs(value-target)<.001f,$"{op}: {value}!={target}");
        private static Battle b=null!;
        private static StatsSystem s=>b._statsSystem;
        private static readonly Effects shared = new(){ StatusEffectType.Other };
        private static Unit Spawn(int id,string title,bool officer=false,BattleSlotId side=BattleSlotId.Local)
        {
            var u=new Unit{EntityId=id,BattleSlotId=side,Data=new DataRow{Identifier=title,IsHeroUnit=officer}};
            if(Triad.Find(title)?.Officer==Roster.Castellan)u.Data.Maximum=700;
            u.Data.MemberCount=title switch{Roster.Crusaders=>8,Roster.Brethren=>4,Roster.Terminators=>5,_=>1};
            u.Members.Add(new Member{EntityId=id*100,UnitEntityId=id});
            b._unitSystem.Map[id]=u;
            b._combatSystem.Models[(DamageModelId)id]=new DamageModel{
                EntityId=id,BattleSlotId=side,StatusEffectTypeImmunity=shared,
                MaxHealth=u.Data.Maximum,CurrentHealth=u.Data.Maximum/2f };
            var h=u.StatsHandle;
            s.Put(h,new MotionSpeed{BaseValue=10,Value=10});
            s.Put(h,new AoEDamageTakenMultiplier{BaseValue=1,Value=1});
            s.Put(h,new IncomingDamageMultiplier{BaseValue=1,Value=1});
            s.Put(h,new Health{_baseMax=u.Data.Maximum,Current=u.Data.Maximum/2f,Max=u.Data.Maximum});
            return u;
        }
        private static WeaponModel Equip(Unit u,int id,string title,bool ranged=false)
        {
            var w=new WeaponModel{ModelId=(WeaponModelId)id,SourceUnitEntityId=u.EntityId,
                OwningEntityId=u.EntityId,Identifier=title,
                WeaponType=ranged?CombatInteractionType.Ranged:CombatInteractionType.Melee};
            b._combatSystem._weaponModels[w.ModelId]=w;
            var h=w.StatsHandle;
            s.Put(h,new Damage{BaseValue=100,Value=100});
            s.Put(h,new FiringRate{BaseValue=1,Value=1});
            s.Put(h,new ArmorPenetration{BaseValue=5,Value=5});
            s.Put(h,new AgainstHeroDamageMultiplier{BaseValue=1,Value=1});
            s.Put(h,new AgainstHeavyInfantryDamageMultiplier{BaseValue=1,Value=1});
            s.Put(h,new AgainstLightVehicleDamageMultiplier{BaseValue=1,Value=1});
            s.Put(h,new AgainstVehicleDamageMultiplier{BaseValue=1,Value=1});
            s.Put(h,new AgainstHeavyVehicleDamageMultiplier{BaseValue=1,Value=1});
            return w;
        }
        private const string NativeMarshal="unit_spm_termcptuniq_default";
        private static void Scene(string present)
        {
            Combat.Reset();
            b=Battle.Instance=new Battle();
            Session.Hero=Roster.Helbrecht;
            Session.Slot=1;
            Session.Active=true;
            Session.WrathActive=Session.WarCryActive=false;
            ChapterTech.Advance=ChapterTech.Discipline=false;
            if(present==Roster.Helbrecht)Spawn(1,NativeMarshal,true);
            else Spawn(1,Alternate(present));
            Spawn(2,Roster.Champion);
            Spawn(3,Roster.Brethren);
            Spawn(4,Roster.Crusaders);
            Spawn(5,"unit_spm_bladeguard_default",false,BattleSlotId.Enemy);
        }
        private static Unit U(int id)=>b._unitSystem.Map[id];
        private static DamageModel D(int id)=>b._combatSystem.Models[(DamageModelId)id];
        private static float DamageOf(WeaponModel w)=>s.Get<Damage>(w.StatsHandle).BaseValue;

        // Two legal choices of secondary, with the captain entering the live
        // roster first, second or last. Always one fixed native primary.
        private static IEnumerable<Dictionary<string,Unit>> OfficerOrders()
        {
            foreach(string second in new[]{Roster.Grimaldus,Roster.Castellan})
            foreach(int position in new[]{0,1,2}){
                var order=new List<string>{second,second==Roster.Grimaldus?Roster.Castellan:Roster.Grimaldus};
                order.Insert(position,Roster.Helbrecht);
                Scene(order[0]);
                var team=new Dictionary<string,Unit>{{order[0],U(1)}};
                for(int i=1;i<3;i++){
                    string role=order[i];
                    team[role]=role==Roster.Helbrecht ? Spawn(5+i,NativeMarshal,true)
                        :Spawn(5+i,Alternate(role,role==second?2:3));
                }
                yield return team;
            }
        }
        public static int Run()
        {
            checks=0;
            Scene(Roster.Helbrecht);
            var marshal=Equip(U(1),11,"wpn_spm_termcptuniq_powersword");
            var blade=Equip(U(2),12,"wpn_spm_bladeguardsgt_powersword");
            var gun=Equip(U(2),13,"wpn_spm_bladeguardsgt_hvyboltpistol",true);
            var sword=Equip(U(3),14,"wpn_spm_bladeguard_powersword");
            var chain=Equip(U(4),15,"wpn_spm_asintercessor_chainsword");
            var foreign=Equip(U(5),16,"wpn_spm_bladeguard_powersword");
            var ability=Equip(U(2),17,"wpn_spm_bladeguard_abi_test");
            var bad=Equip(U(2),18,"wpn_spm_bladeguardsgt_powersword");bad.OwningEntityId=500;
            var x=blade.StatsHandle;
            Session.Active=false; Combat.Tick(1); Eq(DamageOf(blade),100,"inactive");
            Session.Active=true; b._isMultiplayerGame=true; Combat.Tick(1); Eq(DamageOf(blade),100,"multiplayer");
            b._isMultiplayerGame=false;Session.Slot=2;Combat.Tick(1);Eq(DamageOf(blade),100,"wrong local slot");
            Session.Slot=1; Combat.Tick(1);
            Eq(DamageOf(blade),288.96f,"champion plus marshal plus vow");
            Eq(DamageOf(sword),168,"brethren");
            Eq(DamageOf(chain),120f,"crusaders");
            Eq(DamageOf(gun),4.6f,"fallback sidearm");
            Check(gun.DisabledInCombatStyle==CombatStyle.Melee,"verified sidearm holster");
            Eq(DamageOf(foreign),100,"enemy excluded");
            Eq(DamageOf(ability),100,"ability excluded");
            Eq(DamageOf(bad),100,"mismatched owner");
            Eq(s.Get<Health>(U(2).StatsHandle)._baseMax,2800,"champion vitality");
            Eq(s.Get<Health>(U(2).StatsHandle).Current,1400,"champion wounds");
            Eq(s.Get<AgainstHeroDamageMultiplier>(x).Value,1.25f,"champion anti-hero");
            Eq(s.Get<FiringRate>(x).Value,1.15f,"strike frequency");
            Eq(s.Get<MotionSpeed>(U(3).StatsHandle).Value,10,"idle speed");
            Eq(s.Get<AoEDamageTakenMultiplier>(U(3).StatsHandle).Value,.85f,"AOE ward");
            Check(shared.Count==1 && D(5).StatusEffectTypeImmunity==shared && D(2).StatusEffectTypeImmunity?.Count==2,"list isolation");
            b._behaviourSystem.State=UnitStateType.MoveAndMelee;
            b._combatSystem.CommanderTarget=marshal.Target=5;
            b.CurrentTick=3; Combat.Tick(1);
            Eq(DamageOf(blade),288.96f,"duplicate weapon references do not stack");
            Eq(s.Get<MotionSpeed>(U(3).StatsHandle).Value,11.2f,"pursuit");
            Eq(DamageOf(marshal),218.75f,"duel capped before personal profile");
            marshal.Target=3; b.CurrentTick=6; Combat.Tick(1);
            Eq(DamageOf(marshal),168f,"strike restricted to duel target");
            U(3).Position=(23,0);
            b.CurrentTick=9; Combat.Tick(3);
            Eq(DamageOf(sword),125,"aura expiry");
            Eq(s.Get<ArmorPenetration>(x).Value,10,"AP limit");
            Eq(s.Get<AgainstVehicleDamageMultiplier>(x).Value,1.2f,"vehicle");
            Eq(s.Get<AgainstHeavyVehicleDamageMultiplier>(x).Value,1.2f,"heavy vehicle");
            Eq(s.Get<AgainstLightVehicleDamageMultiplier>(x).Value,1.2f,"light vehicle");
            Eq(s.Get<AgainstHeavyInfantryDamageMultiplier>(x).Value,1.2f,"heavy infantry");
            Eq(s.Get<FiringRate>(x).Value,1,"rate restored");
            Eq(s.Get<MotionSpeed>(U(3).StatsHandle).Value,10,"speed restored");
            b._heroSystem.Down=true;
            b._unitSystem.Attached.Add(2);
            b.CurrentTick=12; Combat.Tick(2);
            Eq(DamageOf(blade),215,"downed commander");
            Check(gun.DisabledInCombatStyle==CombatStyle.None,"merged sidearm restored");
            Eq(s.Get<AgainstVehicleDamageMultiplier>(x).Value,1,"heavy bonus removed");
            Eq(s.Get<IncomingDamageMultiplier>(U(3).StatsHandle).Value,.85f,"hold");
            Check(Combat.Permit(b._unitSystem,200,ReactionType.Killed),"lethal reactions untouched");
            Check(Combat.Permit(b._unitSystem,500,ReactionType.Stumble),"enemy reactions untouched");
            bool blocked=false;
            for(int i=13;i<40;i++){b.CurrentTick=i;blocked|=!Combat.Permit(b._unitSystem,200,ReactionType.Stumble);}
            Check(blocked,"live reaction filter");
            s.Put(x,new Damage{BaseValue=217,Value=217});
            U(3).BattleSlotId=D(3).BattleSlotId=BattleSlotId.Enemy;
            b.CurrentTick=40; Combat.Tick(1);
            Eq(DamageOf(blade),217,"foreign base preserved");
            Eq(DamageOf(sword),100,"side change restored");
            Check(D(3).StatusEffectTypeImmunity==shared,"side change ward expired");
            Eq(s.Get<IncomingDamageMultiplier>(U(3).StatsHandle).Value,1,"hold removed");
            Scene(Roster.Grimaldus);
            s.FailRead=true;
            s.FailWriteAfter=true;
            D(4).Tag=DamageModel.DamageModelTag.HeavyVehicle;
            Combat.Tick(2);
            Eq(s.Get<IncomingDamageMultiplier>(U(3).StatsHandle).Value,.782f,"world fallback and post-write exception");
            Eq(D(3).CurrentHealth,404,"healing");
            Eq(D(4).CurrentHealth,400,"vehicle not healed");
            b.CurrentTick=5;Combat.Tick(2);Eq(D(3).CurrentHealth,404,"no double healing");
            b.CurrentTick=10;Combat.Tick(2);Eq(D(3).CurrentHealth,408,"second pulse");
            Scene(Roster.Castellan);
            var follower=Equip(U(4),22,"wpn_spm_asintercessorsgt_chainsword");
            b._behaviourSystem.State=UnitStateType.MoveAndMelee;
            b._combatSystem.CommanderTarget=follower.Target=5;
            Combat.Tick(1);
            Eq(DamageOf(follower),120f,"mark focus");
            Eq(s.Get<MotionSpeed>(U(4).StatsHandle).Value,12f,"stacked pursuit cap");
            Eq(Combat.MarkedTarget,5,"marker identity");
            b._combatSystem.CommanderTarget=2;
            b.CurrentTick=3;Combat.Tick(0);
            Eq(Combat.MarkedTarget,0,"friendly marker rejected");
            Eq(DamageOf(follower),95,"mark expiry retains intrinsic crusader melee");
            foreach(var commanders in OfficerOrders()){
                var high=commanders[Roster.Helbrecht];
                var priest=commanders[Roster.Grimaldus];
                var captain=commanders[Roster.Castellan];
                var rally=Equip(U(4),41,"wpn_spm_asintercessor_chainsword");
                var duel=Equip(high,42,"wpn_spm_termcptuniq_powersword");
                var black=Equip(U(2),43,"wpn_spm_bladeguardsgt_powersword");
                b._behaviourSystem.State=UnitStateType.MoveAndMelee;
                b._combatSystem.CommanderTarget=duel.Target=rally.Target=black.Target=5;
                Combat.Tick(1);
                Eq(Combat.MarkedTarget,5,"active castellan");
                Eq(DamageOf(rally),120f,"vow+marshal+mark cap includes crusader melee");
                Eq(DamageOf(duel),218.75f,"duel plus focus capped");
                Eq(DamageOf(black),311.75f,"independent champion profile");
                Eq(DamageOf(black)*s.Get<AgainstHeroDamageMultiplier>(black.StatsHandle).Value,389.6875f,
                    "champion damage against hero before defence and attack rate");
                Eq(s.Get<MotionSpeed>(U(4).StatsHandle).Value,12,"pursuit capped");
                Eq(D(4).CurrentHealth,404,"one litany pulse for triad");
                b.CurrentTick=5;Combat.Tick(2);
                Eq(s.Get<IncomingDamageMultiplier>(U(4).StatsHandle).Value,.782f,"hold+litany");
                Eq(D(4).CurrentHealth,404,"no multiple healing");
                priest.Position=(22.1f,0f);
                b.CurrentTick=10;Combat.Tick(2);
                Eq(D(4).CurrentHealth,404,"litany out of range");
                Eq(s.Get<IncomingDamageMultiplier>(U(4).StatsHandle).Value,.85f,"litany expires independently");
                captain.IsMarkedForDelayedDeath=true;
                b.CurrentTick=15;Combat.Tick(1);
                Eq(Combat.MarkedTarget,0,"fallen castellan cannot mark");
                Eq(DamageOf(rally),120f,"marshal still present");
                high.IsMarkedForDelayedDeath=true;
                priest.Position=(0,0);
                b.CurrentTick=20;Combat.Tick(1);
                Eq(DamageOf(rally),114,"marshal removed");
                Eq(D(4).CurrentHealth,408,"litany restored");
                var spare=Spawn(8,priest.Identifier,priest.Data.IsHeroUnit);
                b.CurrentTick=30;Combat.Tick(2);
                Eq(D(4).CurrentHealth,408,"ambiguous duplicate cannot double heal");
                Eq(s.Get<IncomingDamageMultiplier>(U(4).StatsHandle).Value,.85f,"ambiguous bonus suspended");
                spare.BattleSlotId=BattleSlotId.Enemy;
                b.CurrentTick=40;Combat.Tick(2);
                Eq(D(4).CurrentHealth,412,"foreign duplicate ignored");
            }
            Combat.Reset();
            Check(Combat.MarkedTarget==0,"reset");
            Transitions();
            ChampionReadback();
            MarshalIdentity();
            Wrath();
            CastellanProfile();
            WarCryAndResearch();
            return checks;
        }

        private static void MarshalIdentity()
        {
            Scene(Roster.Helbrecht);
            var blade=Equip(U(1),51,Blade);
            var line=Equip(U(4),52,Chain);
            var ignored=new Dictionary<WeaponModel,string>();
            int next=60;
            void Ignore(string id,bool hero,BattleSlotId slot=BattleSlotId.Local){
                var outsider=Spawn(next++,id,hero,slot);
                ignored.Add(Equip(outsider,next+100,Blade),id);
            }
            Ignore(NativeMarshal,true,BattleSlotId.Enemy);
            Ignore(NativeMarshal,false);
            Ignore(Roster.Helbrecht,true);
            Ignore("unit_spm_chaplainuniq_default",true);
            Ignore("unit_bt_t2_helbrecht",false);
            Ignore("unit_bt_t3_helbrecht",false);
            Ignore("unit_um_calgar",true);
            Session.WrathActive=true;
            Session.Active=false;Combat.Tick(1);
            Eq(DamageOf(blade),100,"standard Space Marine captain has no BT session");
            Session.Active=true;Session.Hero=Roster.Grimaldus;Combat.Tick(1);
            Eq(DamageOf(line),100,"wrong session identity");
            Session.Hero=Roster.Helbrecht;
            Session.WrathActive=false;
            U(1).SyncIsInReserve=true;Combat.Tick(1);
            Eq(DamageOf(blade),100,"reserved captain is not active");
            Eq(DamageOf(line),114,"reserved captain grants no aura");
            U(1).SyncIsInReserve=false;
            U(1).IsActive=false;Combat.Tick(0);
            Eq(DamageOf(blade),100,"inactive primary excluded");
            U(1).IsActive=true;Combat.Tick(0);
            Eq(DamageOf(blade),140,"native captain uses personal profile and aura");
            Eq(s.Get<ArmorPenetration>(blade.StatsHandle).Value,6,"native captain personal AP");
            Eq(s.Get<AgainstHeroDamageMultiplier>(blade.StatsHandle).Value,1.15f,"native captain passive");
            Check(U(1).Identifier==NativeMarshal&&U(1).Data.Faction==Faction.SpaceMarine,"native identity not mutated");
            foreach(var pair in ignored)Eq(DamageOf(pair.Key),100,"excluded officer "+pair.Value);
            var rival=Spawn(77,NativeMarshal,true);
            var spare=Equip(rival,78,Blade);
            Session.WrathActive=true;Combat.Tick(0);
            Eq(DamageOf(line),95,"ambiguous captains suppress aura and strategy");
            Eq(DamageOf(blade),100,"first duplicate excluded");
            Eq(DamageOf(spare),100,"second duplicate excluded");
            rival.SyncIsInReserve=true;Combat.Tick(0);
            Eq(DamageOf(line),133,"sole active primary resumes");
            U(4).SyncIsInReserve=true;Combat.Tick(0);
            Eq(DamageOf(line),100,"reserved squad retired");
            Check(D(4).StatusEffectTypeImmunity==shared,"no reserve immunity or reaction bonus");
            Combat.Reset();
        }

        private static void Wrath()
        {
            Scene(Roster.Helbrecht);
            var marshal=Equip(U(1),51,Blade);
            var line=Equip(U(4),52,Chain);
            var champion=Equip(U(2),53,"wpn_spm_bladeguardsgt_powersword");
            var brethren=Equip(U(3),54,"wpn_spm_bladeguard_powersword");
            var gun=Equip(U(4),55,"wpn_spm_asintercessor_hvyboltpistol",true);
            var term=Equip(Spawn(6,Roster.Terminators),56,Chain);
            var enemy=Equip(Spawn(7,Roster.Crusaders,false,BattleSlotId.Enemy),57,Chain);
            var denied=new List<WeaponModel>();
            foreach(var id in new[]{Roster.Intercessors,Roster.Outriders,Roster.Redemptor,
                    Alternate(Roster.Grimaldus),Alternate(Roster.Castellan,3)}){
                int i=8+denied.Count;
                var u=Spawn(i,id);
                u.Position=(60,0);
                denied.Add(Equip(u,50+i,Chain));
            }
            U(4).Position=(24,0);
            Combat.Tick(0);
            float ranged=DamageOf(gun);
            Session.WrathActive=true;
            b.CurrentTick=1;Combat.Tick(0);Combat.Tick(0);
            Eq(DamageOf(line),118.75f,"24m boundary outside ordinary 22m aura");
            Eq(DamageOf(marshal),175,"marshal benefits from Wrath");
            Eq(DamageOf(champion),301,"champion stacks after personal factor");
            Eq(DamageOf(brethren),175,"brethren included");
            Eq(DamageOf(term),165.2f,"terminator included");
            Eq(DamageOf(gun),ranged,"no ranged Wrath");
            Eq(DamageOf(enemy),100,"foreign crusaders excluded");
            Eq(s.Get<MotionSpeed>(U(4).StatsHandle).Value,11.5f,"speed without pursuit");
            Eq(s.Get<ArmorPenetration>(line.StatsHandle).Value,7,"additional two AP");
            Eq(s.Get<ArmorPenetration>(gun.StatsHandle).Value,5,"no ranged AP");
            for(int tick=1;tick<100;tick++){
                b.CurrentTick=tick;
                Check(Combat.Permit(b._unitSystem,400,ReactionType.Stumble)!=CombatRules.BlockReaction(50,tick,400,45),"Wrath stagger");
                Check(!Combat.Permit(b._unitSystem,200,ReactionType.Knockdown),"champion always immune");
            }
            U(4).Position=(24.01f,0);Combat.Tick(0);
            Eq(DamageOf(line),95,"leaving Wrath range releases damage");
            Eq(s.Get<MotionSpeed>(U(4).StatsHandle).Value,10,"leaving range releases speed");
            Eq(s.Get<ArmorPenetration>(line.StatsHandle).Value,5,"leaving range releases AP");
            U(4).Position=(0,0);
            foreach(var weapon in denied)U(weapon.SourceUnitEntityId).Position=(0,0);
            var castellan=denied.Last();
            denied.RemoveAt(denied.Count-1);
            Session.WrathActive=false;Combat.Tick(0);
            float normalCastellan=DamageOf(castellan);
            var ordinary=denied.Select(DamageOf).ToArray();
            Session.WrathActive=true;Combat.Tick(0);
            Check(denied.Select(DamageOf).SequenceEqual(ordinary),"ranged, bikes and walker do not get Wrath");
            Eq(DamageOf(castellan),normalCastellan*1.25f,"Castellan participates in Wrath");
            for(int tick=100;tick<400;tick++){
                b.CurrentTick=tick;
                Check(Combat.Permit(b._unitSystem,400,ReactionType.Knockdown)!=CombatRules.BlockReaction(75,tick,400,45,true),"Wrath + litany exceeds ordinary cap");
            }
            b._behaviourSystem.State=UnitStateType.MoveAndMelee;
            b._combatSystem.CommanderTarget=line.Target=marshal.Target=champion.Target=term.Target=5;
            b.CurrentTick=410;Combat.Tick(1);Combat.Tick(1);
            Eq(DamageOf(line),145f,"challenge Wrath after focus cap");
            Eq(DamageOf(marshal),218.75f*1.35f,"challenge Wrath after duel cap");
            Eq(DamageOf(term),145*1.35f,"challenge Wrath after sidegrade cap");
            Eq(DamageOf(champion),311.75f*1.35f,"challenge Wrath does not compound");
            Eq(s.Get<MotionSpeed>(U(4).StatsHandle).Value,13.8f,"Wrath after pursuit cap");
            b.CurrentTick=420;Combat.Tick(2);
            for(int i=420;i<480;i++){
                b.CurrentTick=i;
                Check(!Combat.Permit(b._unitSystem,400,ReactionType.Stumble),"honour + Wrath reaches 100");
                Check(!Combat.Permit(b._unitSystem,400,ReactionType.Knockdown),"honour + Wrath prevents knockdown");
            }
            b.CurrentTick=480;Combat.Tick(3);
            Eq(s.Get<ArmorPenetration>(champion.StatsHandle).Value,10,"AP hard limit");
            Session.WrathActive=false;
            b.CurrentTick=490;Combat.Tick(1);
            Eq(DamageOf(line),120f,"strategy expiry restores ordinary support");
            Eq(s.Get<MotionSpeed>(U(4).StatsHandle).Value,12,"ordinary capped pursuit restored");
            Session.WrathActive=true;b.CurrentTick=500;Combat.Tick(1);
            b._heroSystem.Down=true;b.CurrentTick=501;Combat.Tick(1);
            Eq(DamageOf(line),120f,"downed marshal stops Wrath");
            Eq(DamageOf(marshal),100,"native captain restored");
            b._heroSystem.Down=false;D(1).CurrentHealth=0;b.CurrentTick=502;Combat.Tick(1);
            Eq(DamageOf(line),120f,"dead marshal stops Wrath");
            Combat.Reset();
            Session.WrathActive=false;
        }

        private static void ChampionReadback()
        {
            Scene(Roster.Castellan);
            var logs=Plugin.ChampionLogs;
            logs.Clear();
            var blade=Equip(U(2),24,"wpn_spm_bladeguardsgt_powersword");
            Equip(U(3),25,blade.Identifier);
            Equip(U(5),26,blade.Identifier);
            Equip(U(2),27,"wpn_spm_bladeguard_abi_test");
            var wrong=Equip(U(2),28,blade.Identifier);wrong.OwningEntityId=500;
            var h=blade.StatsHandle;
            b._isMultiplayerGame=true;Combat.Tick(0);
            Check(logs.Count==0,"no multiplayer readback");
            b._isMultiplayerGame=false;Combat.Tick(0);
            Check(logs.Count==1&&logs[0].Contains("entity=2")&&logs[0].Contains("weapon="+blade.Identifier)&&
                  logs[0].Contains("hp=1400/2800")&&logs[0].Contains("damage=100/100")&&logs[0].Contains("ap=5/5"),
                  "only verified local champion, original weapon and retained wounds");
            b.CurrentTick=9;Combat.Tick(0);
            Check(logs.Count==1,"wait for one simulation second");
            b.CurrentTick=10;Combat.Tick(0);
            Check(logs.Count==2&&logs[1].Contains("phase=follow-up")&&logs[1].Contains("damage=215/215[dirty]")&&
                  logs[1].Contains("hero=1.25/1.25[dirty]")&&logs[1].Contains("ap=8/8[dirty]"),"dirty values never presented as confirmed hits");
            b.CurrentTick=25;Combat.Tick(0);
            Check(logs.Count==2,"no repeated stable messages");
            s.Data.Remove((h.Entity,typeof(FiringRate)));
            b.CurrentTick=30;Combat.Tick(1);
            b.CurrentTick=40;Combat.Tick(1);
            Check(logs.Count==3&&logs[2].Contains("vow=1")&&logs[2].Contains("rate=unavailable")&&
                  !s.Data.ContainsKey((h.Entity,typeof(FiringRate))),"absent rate explicitly reported and never created");
            Check(Plugin.Warnings.Any(x=>x.Contains("FiringRate unavailable entity=2 stats=24:1")),"failure names owner and weapon handle");
            for(int i=0;i<20;i++){
                int vow=i%2;
                b.CurrentTick+=10;Combat.Tick(vow);
                b.CurrentTick+=10;Combat.Tick(vow);
            }
            Check(logs.Count==12,"battle readback budget");
            Combat.Reset();
        }
    }
}
