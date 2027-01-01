using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using KingArt.BattleLib.Combat;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Entities.Control;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Public.Combat.Components;
using KingArt.BattleLib.Public.Entities.Entities.Components;
using KingArt.BattleLib.Public.Stats;
using KingArt.BattleLib.Systems;
using Health = KingArt.BattleLib.Entities.Entities.Components.Health;

namespace BlackTemplars;

public static partial class CombatHarness
{
    public static int VerifyMenu(string path)
    {
        int start=checks;
        using var doc=JsonDocument.Parse(System.IO.File.ReadAllBytes(path));
        var ops=doc.RootElement.GetProperty("ops").EnumerateArray().ToArray();
        var menus=ops.Where(op=>op.GetProperty("op").GetString()=="setRecruits")
            .ToDictionary(op=>op.GetProperty("structure").GetString()!);
        string[] Menu(string id)=>menus[id].GetProperty("recruits").EnumerateArray()
            .Select(r=>r.GetProperty("unit").GetString()!).ToArray();
        var hq=Menu("bdg_bt_hq_s1");
        bool native=hq.Contains(NativeMarshal);
        if(native){
            var expected=new[]{Roster.Crusaders,NativeMarshal}.Concat(Triad.All.Select(x=>x.Id));
            Check(hq.SequenceEqual(expected),"private HQ has the stock captain and commission declarations");
            Check(!ops.Any(o=>o.GetProperty("op").GetString()=="startingUnits"),"no extra opening grant");
            Check(Menu("bdg_bt_barracks_s1").SequenceEqual(new[]{Roster.Crusaders,Roster.Brethren,Roster.Champion,Roster.Intercessors}),
                "barracks roster");
            var costs=new Dictionary<string,(int Req,int Power,int Seconds)>{
                [Roster.Crusaders]=(440,0,19),[Roster.Brethren]=(520,30,24),[Roster.Champion]=(500,40,28),
                [Roster.Outriders]=(415,15,18),[Roster.Redemptor]=(565,65,30),[Roster.Gladiator]=(630,70,30),
                [Roster.Repulsor]=(735,90,45),[Roster.Terminators]=(585,40,30)
            };
            foreach(var c in Triad.All)costs.Add(c.Id,(c.Req,c.Power,c.Seconds));
            foreach(var row in menus.Values.SelectMany(m=>m.GetProperty("recruits").EnumerateArray())){
                string id=row.GetProperty("unit").GetString()!;
                if(costs.TryGetValue(id,out var quote)){
                    var cost=row.GetProperty("cost");
                    Check((cost.GetProperty("Requisition").GetInt32(),cost.GetProperty("Power").GetInt32(),
                        row.GetProperty("buildTime").GetInt32())==quote,"unchanged quote for "+id);
                }else{
                    Check(row.GetProperty("template").GetString()==id&&!row.TryGetProperty("cost",out _)&&
                        !row.TryGetProperty("buildTime",out _),"native price retained: "+id);
                }
            }
        }
        var all=new[]{"unit_spm_eradic_meltarifle_default"};
        Check(Menu("bdg_bt_sanctum_s1").SequenceEqual(new[]{all[0],Roster.Terminators}),"sanctum roster");
        Check(Menu("bdg_bt_armoury_s1").SequenceEqual(new[]{Roster.Outriders,Roster.Redemptor,Roster.Gladiator,Roster.Repulsor}),"armoury roster");
        var other=menus.Values.SelectMany(m=>m.GetProperty("recruits").EnumerateArray())
            .Select(row=>row.GetProperty("unit").GetString()!)
            .Where(id=>id.StartsWith("unit_spm_",StringComparison.Ordinal)&&!all.Contains(id)&&id!=NativeMarshal).ToArray();
        Check(other.Length==2&&other.ToHashSet().SetEquals(new[]{Roster.Intercessors,Roster.Outriders}),
            "only rifle squad and bikes can receive support via stock non-hero IDs");
        foreach(var faction in new[]{Faction.SpaceMarine,(Faction)9}){
            ExerciseNative(all,faction);
            VerifyNativeBike(faction);
        }
        Sidegrades();
        return checks-start;
    }

    private static void VerifyNativeBike(Faction faction){
        Scene(Roster.Helbrecht);
        U(1).Position=(50,0);
        var bike=Spawn(8,"unit_spm_outrider_standard_default");
        bike.Data.Faction=faction;
        var enemy=Spawn(9,bike.Identifier,false,BattleSlotId.Enemy);
        enemy.Data.Faction=faction;
        var blade=Equip(bike,91,"wpn_spm_outrider_melee_codi");
        var rifle=Equip(bike,92,"wpn_spm_outrider_twinboltrifle",true);
        var rival=Equip(enemy,93,"wpn_spm_outrider_melee_codi");
        void Tick(){
            b.CurrentTick+=10;
            Combat.Tick(1);
            Eq(DamageOf(rival),100,"enemy Outrider excluded");
        }
        foreach(var side in new[]{Faction.SpaceMarine,(Faction)7,(Faction)9,Faction.SpaceMarine,(Faction)9}){
            b._battleParticipantSystem.LocalFaction=side;
            Tick();
            bool ours=side==Faction.SpaceMarine&&faction==Faction.SpaceMarine;
            Eq(DamageOf(blade),ours?115:100,"local native bike melee");
            Eq(DamageOf(rifle),ours?90:100,"local native bike ranged");
            Eq(s.Get<MotionSpeed>(bike.StatsHandle).Value,ours?10.5f:10,"local native bike speed");
            Eq(s.Get<AgainstHeroDamageMultiplier>(blade.StatsHandle).Value,1,"no native bike antihero passive");
            Eq(s.Get<AoEDamageTakenMultiplier>(bike.StatsHandle).Value,1,"no native bike ward");
            Eq(s.Get<FiringRate>(blade.StatsHandle).Value,1,"no native bike vow haste");
        }
        bike.BattleSlotId=D(8).BattleSlotId=BattleSlotId.Enemy;
        b._battleParticipantSystem.LocalFaction=Faction.SpaceMarine;
        Tick();
        Eq(DamageOf(blade),100,"Outrider changed hands");
        Eq(DamageOf(rifle),100,"Outrider rifle restored");
        Eq(s.Get<MotionSpeed>(bike.StatsHandle).Value,10,"Outrider speed restored");
        bike.BattleSlotId=D(8).BattleSlotId=BattleSlotId.Local;
        bike.Data.Faction=(Faction)7;
        Tick();
        Eq(DamageOf(blade),100,"foreign template ignored");
    }

    private static void Sidegrades(){
        foreach(string id in new[]{Roster.Gladiator,Roster.Repulsor}){
            Scene(Roster.Helbrecht);
            Spawn(6,Alternate(Roster.Grimaldus));
            Spawn(7,Alternate(Roster.Castellan,3));
            var tankUnit=Spawn(8,id);
            var gun=Equip(tankUnit,81,"wpn_spm_main",true);
            var secondary=Equip(tankUnit,82,"wpn_spm_aux",true);
            var close=Equip(tankUnit,83,Chain);
            var distant=Spawn(9,"unit_spm_enemy",false,BattleSlotId.Enemy);
            distant.Position=(31,0);
            D(9).Tag=DamageModel.DamageModelTag.HeavyVehicle;
            secondary.Target=9;
            b._combatSystem.CommanderTarget=5;
            void Fire(int vow,bool near){
                b.CurrentTick+=10;Combat.Tick(vow);
                Eq(DamageOf(gun),near?118:88,"armour/range switch "+id);
                Eq(s.Get<ArmorPenetration>(gun.StatsHandle).Value,near?6:5,"armour-only penetration");
                Eq(s.Get<AgainstVehicleDamageMultiplier>(gun.StatsHandle).Value,1,"no second damage factor");
                Eq(DamageOf(secondary),88,"independent long range gun");
                Eq(DamageOf(close),100,"tank melee untouched");
                Eq(s.Get<AgainstHeroDamageMultiplier>(close.StatsHandle).Value,1,"no tank passive");
                Eq(s.Get<IncomingDamageMultiplier>(tankUnit.StatsHandle).Value,1,"no tank aura");
                Check(D(8).StatusEffectTypeImmunity==shared,"no tank immunity");
            }
            foreach(int v in new[]{0,1,2,3})
            foreach(var tag in Enum.GetValues<DamageModel.DamageModelTag>()){
                bool heavy=tag is DamageModel.DamageModelTag.HeavyInfantry or DamageModel.DamageModelTag.LightVehicle
                    or DamageModel.DamageModelTag.Vehicle or DamageModel.DamageModelTag.HeavyVehicle;
                gun.Target=5;D(5).Tag=tag;
                foreach(float x in new[]{30f,18f,18.01f,5f,float.NaN}){
                    U(5).Position=(x,0);
                    Fire(v,heavy&&x<=18);
                }
            }
            D(5).Tag=DamageModel.DamageModelTag.Vehicle;
            U(5).Position=(5,0);gun.Target=500;Fire(1,true);
            U(5).Members[0].IsDead=true;Fire(1,false);
            gun.Target=5;Fire(1,true);gun.CurrentTargets.Clear();Fire(1,false);
            gun.CurrentTargets.Add(5);U(5).IsMarkedForDelayedDeath=true;Fire(1,false);
            gun.Target=3;D(3).Tag=DamageModel.DamageModelTag.HeavyVehicle;Fire(3,false);
        }
        foreach(var role in new[]{Roster.Redemptor,Roster.Outriders,Roster.Terminators}){
            bool walker=role==Roster.Redemptor,bike=role==Roster.Outriders;
            Scene(Roster.Helbrecht);
            Spawn(6,Alternate(Roster.Grimaldus));Spawn(7,Alternate(Roster.Castellan,3));
            var unit=Spawn(8,role);
            var sword=Equip(unit,88,Chain);
            var gun=Equip(unit,89,"wpn_spm_gun",true);
            float speed=walker?10.8f:bike?10.5f:10;
            unit.Position=(40,0);Combat.Tick(0);
            Eq(DamageOf(sword),walker?120:bike?115:118,"base melee");
            Eq(DamageOf(gun),walker?85:bike?90:88,"base gun");
            Eq(s.Get<ArmorPenetration>(sword.StatsHandle).Value,walker||bike?5:6,"base AP");
            Eq(s.Get<AgainstHeroDamageMultiplier>(sword.StatsHandle).Value,bike?1:1.15f,"vow-only passive");
            for(int i=1;i<=48;i++){
                b.CurrentTick=i;
                bool resist=!walker&&!bike&&CombatRules.BlockReaction(10,i,800,45);
                Check(!Combat.Permit(b._unitSystem,200,ReactionType.Knockdown)&&
                      !Combat.Permit(b._unitSystem,200,ReactionType.Stumble),"champion immunity");
                Check(Combat.Permit(b._unitSystem,800,ReactionType.Knockdown)!=resist,"intrinsic knockdown");
                Check(Combat.Permit(b._unitSystem,800,ReactionType.Stumble)!=resist,"intrinsic stumble");
            }
            unit.Position=(0,0);sword.Target=gun.Target=b._combatSystem.CommanderTarget=5;
            b.CurrentTick=60;Combat.Tick(1);
            Eq(s.Get<MotionSpeed>(unit.StatsHandle).Value,speed,"no idle pursuit");
            Eq(DamageOf(sword),walker?144:bike?144.256f:145,"support boundary");
            Eq(DamageOf(gun),walker?78.2f:bike?100.8f:90.6752f,"no wrong focus or vow");
            b._behaviourSystem.State=UnitStateType.MoveAndMelee;
            b.CurrentTick=70;Combat.Tick(1);
            Eq(s.Get<MotionSpeed>(unit.StatsHandle).Value,bike?11.55f:12,"pursuit limit");
            b.CurrentTick=80;Combat.Tick(2);
            Eq(s.Get<IncomingDamageMultiplier>(unit.StatsHandle).Value,walker?.85f:bike?.92f:.782f,"defensive eligibility");
            for(int tick=80;tick<160;tick++){
                b.CurrentTick=tick;
                int chance=bike?25:walker?50:70;
                Check(Combat.Permit(b._unitSystem,800,ReactionType.Knockdown)!=
                    CombatRules.BlockReaction(chance,tick,800,45),"hold + litany resistance cap");
            }
            Check((D(8).StatusEffectTypeImmunity==shared)==bike,"ward eligibility");
        }
        Combat.Reset();
    }

    private static void ExerciseNative(string[] ids,Faction faction)
    {
        Scene(Roster.Helbrecht);
        Spawn(6,Alternate(Roster.Grimaldus));
        Spawn(7,Alternate(Roster.Castellan,3));
        b._behaviourSystem.State=UnitStateType.MoveAndMelee;
        var rifle=Spawn(8,Roster.Intercessors);
        rifle.Data.Faction=Faction.SpaceMarine;
        var baseline=Equip(rifle,90,Chain);
        baseline.Target=b._combatSystem.CommanderTarget=5;
        var untouched=new HashSet<Entity>();
        var weapons=new List<WeaponModel>();
        for(int i=0;i<ids.Length;i++){
            var unit=Spawn(100+i,ids[i]);
            unit.Data.Faction=faction;
            // Deliberately mark every unit as infantry in the second run.
            // Exclusion must be by production identity, never by damage tag.
            D(100+i).Tag=faction!=Faction.SpaceMarine?DamageModel.DamageModelTag.Infantry:
                i<4?DamageModel.DamageModelTag.HeavyVehicle:DamageModel.DamageModelTag.HeavyInfantry;
            var melee=Equip(unit,200+i,Chain);
            var ranged=Equip(unit,300+i,"wpn_spm_intercessor_pistol",true);
            melee.Target=ranged.Target=5;
            weapons.Add(melee);weapons.Add(ranged);
            untouched.Add(unit.StatsHandle.Entity);
            untouched.Add(melee.StatsHandle.Entity);
            untouched.Add(ranged.StatsHandle.Entity);
        }
        var initial=s.Data.Where(x=>untouched.Contains(x.Key.Item1)).ToDictionary(x=>x.Key,x=>x.Value);
        foreach(int vow in new[]{0,1,2,3}){
            b.CurrentTick+=350;
            float health=D(8).CurrentHealth;
            Combat.Tick(vow);
            Eq(Combat.MarkedTarget,5,"castellan engaged");
            Eq(DamageOf(baseline),vow==1?145:125.44f,"intercessor mark and marshal");
            Eq(s.Get<AoEDamageTakenMultiplier>(rifle.StatsHandle).Value,.85f,"intercessor passive");
            Eq(s.Get<IncomingDamageMultiplier>(rifle.StatsHandle).Value,vow==2 ? .782f : .92f,"intercessor defence");
            Eq(D(8).CurrentHealth,health+4,"intercessor litany");
            Check(D(8).StatusEffectTypeImmunity?.Count==2,"intercessor psyker immunity");
            Check(!s.Writes.Overlaps(untouched),"no writes to any stock reinforcement or weapon");
            Check(initial.All(x=>x.Value.Equals(s.Data[x.Key])),"all original values and modifiers unchanged");
            Check(weapons.All(x=>x.DisabledInCombatStyle==CombatStyle.None),"no stock weapon restrictions");
            int tick=b.CurrentTick;
            for(int i=0;i<ids.Length;i++){
                int unit=100+i;
                Eq(D(unit).CurrentHealth,400,"no litany "+ids[i]);
                Check(D(unit).StatusEffectTypeImmunity==shared&&shared.Count==1,"no immunity "+ids[i]);
                for(int j=0;j<12;j++){
                    b.CurrentTick=tick+j;
                    Check(Combat.Permit(b._unitSystem,unit*100,ReactionType.Stumble)&&
                          Combat.Permit(b._unitSystem,unit*100,ReactionType.Knockdown),"no reaction prevention "+ids[i]);
                }
            }
            b.CurrentTick=tick;
        }
        // A stale roster entry must not carry a vow through a model swap.
        var swapped=U(4);
        var blade=Equip(swapped,410,Chain);
        blade.Target=5;
        b.CurrentTick+=350;
        Combat.Tick(2);
        Eq(s.Get<IncomingDamageMultiplier>(swapped.StatsHandle).Value,.782f,"prior support confirmed");
        swapped.Data.Identifier=ids.Last();
        swapped.Data.Faction=faction;
        int now=b.CurrentTick;
        for(int i=0;i<12;i++){
            b.CurrentTick=now+i;
            Check(Combat.Permit(b._unitSystem,400,ReactionType.Stumble),"no stale resistance after substitution");
        }
        Combat.Tick(2);
        Eq(DamageOf(blade),100,"no stale melee multiplier on substitution");
        Eq(s.Get<AgainstHeroDamageMultiplier>(blade.StatsHandle).Value,1,"no residual anti-hero");
        Eq(s.Get<IncomingDamageMultiplier>(swapped.StatsHandle).Value,1,"no residual defence");
        Check(D(4).StatusEffectTypeImmunity==shared,"prior immunity removed");
        Combat.Reset();
    }

    private static void Transitions()
    {
        var failed=new List<string>();
        foreach(var run in new Action[]{CachedDamage,CachedDefence,CachedReturn,ResearchChanges,
            RehiredMarshal,RecycledVictim,DeadTarget,ForeignUnit,ForeignSide,ChampionTransfer,SeparateTargets,
            CleanCache,RoleOverlap,RecycledWeapon,EffectOwnership,RotationMatrix,DeferredRollback,MarshalRevive,UnassistedProfiles}){
            try{run();}
            catch(Exception e){failed.Add(run.Method.Name+": "+e.Message.Split(';')[0]);}
        }
        Combat.Reset();
        if(failed.Count!=0)throw new InvalidOperationException(string.Join(" | ",failed));
    }

    private const string Chain="wpn_spm_asintercessor_chainsword",Blade="wpn_spm_termcptuniq_powersword";
    private static string Alternate(string officer,int tier=2)=>Triad.All.Single(c=>c.Officer==officer&&c.Tier==tier).Id;

    private static void CastellanProfile()
    {
        foreach(int tier in new[]{2,3}){
            Scene(Roster.Helbrecht);
            U(1).Position=(50,0);
            string key=Alternate(Roster.Castellan,tier);
            var leader=Spawn(6,key);
            var fist=Equip(leader,41,"wpn_spm_terminatorsgt_powerfist");
            var gun=Equip(leader,42,"wpn_spm_terminatorsgt_stormbolter",true);
            var line=Equip(U(4),43,Chain);
            var enemy=Spawn(7,key,false,BattleSlotId.Enemy);
            var squad=Spawn(8,Roster.Terminators);
            var original=Spawn(9,"unit_spm_terminator_stormbolter_default");
            Combat.Tick(0);Combat.Tick(0);
            var h=leader.StatsHandle;
            var hp=s.Get<Health>(h);
            Eq(hp._baseMax,2800,"Castellan unique 700 x4");
            Eq(hp.Current,1400,"Castellan retains wounds");
            Eq(DamageOf(fist),145,"power fist profile");
            Eq(s.Get<ArmorPenetration>(fist.StatsHandle).Value,6,"power fist AP");
            Eq(DamageOf(gun),100,"stock storm bolter damage");
            Check(gun.DisabledInCombatStyle==CombatStyle.None,"storm bolter not treated as sidearm");
            Eq(s.Get<Health>(enemy.StatsHandle)._baseMax,700,"foreign Castellan untouched");
            Eq(s.Get<Health>(squad.StatsHandle)._baseMax,800,"private five-model squad unchanged");
            Eq(s.Get<Health>(original.StatsHandle)._baseMax,800,"stock squad unchanged");
            b._behaviourSystem.State=UnitStateType.MoveAndMelee;
            b._combatSystem.CommanderTarget=line.Target=5;
            b.CurrentTick=5;Combat.Tick(0);
            Eq(Combat.MarkedTarget,5,"Castellan focus retained");
            Eq(DamageOf(line),106.4f,"focus factor");
            Eq(s.Get<MotionSpeed>(U(4).StatsHandle).Value,11,"Castellan pursuit aura");
            hp.Current=700;s.Put(h,hp);
            D(6).MaxHealth=hp.Max;D(6).CurrentHealth=hp.Current;
            leader.BattleSlotId=D(6).BattleSlotId=BattleSlotId.Enemy;
            b.CurrentTick=10;Combat.Tick(0);
            Eq(s.Get<Health>(h)._baseMax,700,"Castellan released after transfer");
            Eq(s.Get<Health>(h).Current,175,"transfer retains latest wound ratio");
            Eq(DamageOf(fist),100,"transfer restores fist");
            void Reject(Action<KingArt.BattleLib.Entities.Unit> mutate){
                Scene(Roster.Helbrecht);var u=Spawn(6,key);mutate(u);Combat.Tick(0);
                Eq(s.Get<Health>(u.StatsHandle)._baseMax,700,"invalid or merged leader not resized");
            }
            Reject(u=>u.Data.MemberCount=5);
            Reject(u=>u.Members.Add(u.Members[0]));
            Reject(u=>u.Members[0].IsAttached=true);
            Reject(u=>u.Data.Maximum=800);
            Reject(u=>u.Data.IsHeroUnit=true);
            Reject(u=>u.SyncIsInReserve=true);
        }
        Combat.Reset();
    }

    private static void WarCryAndResearch()
    {
        Scene(Roster.Helbrecht);
        Spawn(6,Alternate(Roster.Castellan,3));
        Spawn(7,Roster.Terminators);
        Spawn(8,Alternate(Roster.Grimaldus,2));
        Spawn(9,Roster.Intercessors);
        Spawn(10,Roster.Redemptor);
        Spawn(11,Roster.Outriders);
        var attacks=Enumerable.Range(1,11).ToDictionary(i=>i,i=>Equip(U(i),40+i,Chain));
        var gun=Equip(U(6),62,"wpn_spm_terminatorsgt_stormbolter",true);
        var ranged=Equip(U(4),63,"wpn_spm_asintercessor_hvyboltpistol",true);
        float Rate(WeaponModel w)=>s.Get<FiringRate>(w.StatsHandle).Value;
        float Speed(int id)=>s.Get<MotionSpeed>(U(id).StatsHandle).Value;
        float Taken(int id)=>s.Get<IncomingDamageMultiplier>(U(id).StatsHandle).Value;
        U(4).Position=(22,0);
        Combat.Tick(0);
        var values=attacks.ToDictionary(p=>p.Key,p=>(DamageOf(p.Value),Speed(p.Key),Taken(p.Key)));
        Session.WarCryActive=true;
        for(int i=0;i<9;i++){b.CurrentTick++;Combat.Tick(0);}
        foreach(var (id,w) in attacks){
            Eq(Rate(w),id is 1 or 2 or 3 or 4 or 6 or 7?1.08f:1,"war cry melee whitelist");
            Eq(DamageOf(w),values[id].Item1,"no extra damage from war cry");
            Eq(Speed(id),values[id].Item2,"no extra movement from war cry");
        }
        Eq(Rate(gun),1,"Castellan ranged rate");
        Eq(Rate(ranged),1,"Crusader ranged rate");
        ChapterTech.Advance=true;Combat.Tick(0);
        foreach(var id in attacks.Keys){
            Eq(Speed(id),values[id].Item2*(id is 3 or 4?1.05f:1),"Advance limited to line units");
            Eq(Taken(id),values[id].Item3,"Advance does not grant Discipline");
        }
        ChapterTech.Discipline=true;Combat.Tick(2);
        Eq(Taken(4),.782f*.94f,"Discipline after defensive floor");
        Eq(Taken(3),.782f*.94f,"four-model brethren Discipline");
        foreach(var id in new[]{1,2,6,7,8,9})Eq(Taken(id),.782f,"no Discipline on champion or non-line");
        Session.WrathActive=true;
        b._behaviourSystem.State=UnitStateType.MoveAndMelee;
        b.CurrentTick++;Combat.Tick(1);Combat.Tick(1);
        Eq(Speed(4),12*1.05f*1.15f,"Advance and Wrath after pursuit cap");
        Eq(Rate(attacks[4]),1.15f*1.08f,"war cry stacks once with challenge");
        Eq(Rate(attacks[6]),1.15f*1.08f,"Castellan melee rate");
        Eq(Rate(gun),1,"storm bolter never accelerated");
        U(4).Position=(22.01f,0);Combat.Tick(1);
        Eq(Rate(attacks[4]),1.15f,"leaving 22m retains only challenge");
        Eq(DamageOf(attacks[4]),145f,"Wrath still reaches 24m");
        U(4).Position=(0,0);Combat.Tick(1);
        Session.WarCryActive=false;Combat.Tick(1);
        Eq(Rate(attacks[4]),1.15f,"war cry expiry removes only its own contribution");
        Session.WarCryActive=true;Combat.Tick(0);
        b._heroSystem.Down=true;Combat.Tick(0);
        Eq(Rate(attacks[4]),1,"downed marshal grants no rate");
        ChapterTech.Advance=ChapterTech.Discipline=false;
        b._behaviourSystem.State=UnitStateType.Idle;
        Combat.Tick(0);
        Eq(Speed(4),10,"Advance reverted");
        Eq(Taken(4),.92f,"Discipline reverted independently of litany");
        U(3).Data.MemberCount=5;
        ChapterTech.Advance=ChapterTech.Discipline=true;Combat.Tick(0);
        Eq(Speed(3),10,"other formation cannot inherit Advance");
        Eq(Taken(3),.92f,"other formation cannot inherit Discipline");
        Session.WarCryActive=Session.WrathActive=ChapterTech.Advance=ChapterTech.Discipline=false;
        Combat.Reset();
    }

    private static void UnassistedProfiles()
    {
        Scene(Roster.Helbrecht);
        U(1).Position=(50,0);
        var squad=Equip(U(4),41,Chain);
        var elite=Equip(U(3),42,"wpn_spm_bladeguard_powersword");
        var champion=Equip(U(2),43,"wpn_spm_bladeguardsgt_powersword");
        Combat.Tick(0);
        Eq(DamageOf(squad),95,"crusader melee outside all auras");
        Eq(DamageOf(elite),125,"unchanged brethren melee");
        Eq(DamageOf(champion),215,"champion melee outside all auras");
        Eq(s.Get<AgainstHeroDamageMultiplier>(champion.StatsHandle).Value,1.25f,"champion personal challenge");
        Eq(s.Get<AgainstHeroDamageMultiplier>(squad.StatsHandle).Value,1.15f,"unchanged ordinary challenge");
        Eq(s.Get<ArmorPenetration>(elite.StatsHandle).Value,7,"unchanged brethren AP");
        Eq(s.Get<ArmorPenetration>(champion.StatsHandle).Value,8,"unchanged champion AP");
    }

    private static void CachedDamage()
    {
        Scene(Roster.Helbrecht);
        Spawn(6,Alternate(Roster.Castellan));
        var w=Equip(U(4),41,Chain);
        b._combatSystem.CommanderTarget=w.Target=5;
        var h=w.StatsHandle;
        s.Put(h,new Damage{BaseValue=100,Value=125});
        Combat.Tick(1);
        Eq(s.Get<Damage>(h).Value,150f,"existing multiplier preserved");
        for(int i=1;i<6;i++){
            // The ECS rebuilt BaseValue, but has not yet refreshed Value.
            var v=s.Get<Damage>(h);
            v.BaseValue=100;
            s.Put(h,v);
            b.CurrentTick=i*4;Combat.Tick(1);
            Eq(s.Get<Damage>(h).BaseValue,120f,"base reset keeps support cap");
            Eq(s.Get<Damage>(h).Value,150f,"dirty cache cannot compound attack");
        }
        U(1).IsMarkedForDelayedDeath=U(6).IsMarkedForDelayedDeath=true;
        b.CurrentTick=25;Combat.Tick(0);
        Eq(s.Get<Damage>(h).Value,118.75f,"crusader reduction retains research");
        U(4).IsMarkedForDelayedDeath=true;
        b.CurrentTick=29;Combat.Tick(0);
        Eq(s.Get<Damage>(h).Value,125,"restore research");
    }
    private static void CachedDefence()
    {
        Scene(Roster.Grimaldus);
        var h=U(4).StatsHandle;
        Combat.Tick(2);
        var v=s.Get<IncomingDamageMultiplier>(h);
        v.BaseValue=1;
        s.Put(h,v);
        b.CurrentTick=4;Combat.Tick(2);
        Eq(s.Get<IncomingDamageMultiplier>(h).Value,.782f,"dirty cache cannot compound defence");
        b.CurrentTick=8;Combat.Tick(0);
        Eq(s.Get<IncomingDamageMultiplier>(h).Value,.92f,"defence transition");
    }
    private static void CachedReturn()
    {
        Scene(Roster.Castellan);
        b._behaviourSystem.State=UnitStateType.MoveAndMelee;
        var h=U(4).StatsHandle;
        Combat.Tick(1);
        var speed=s.Get<MotionSpeed>(h);
        speed.BaseValue=10;
        s.Put(h,speed);
        b._behaviourSystem.State=UnitStateType.Idle;
        b.CurrentTick=4;Combat.Tick(0);
        Eq(s.Get<MotionSpeed>(h).Value,10,"restore stale speed cache");
    }
    private static void ResearchChanges()
    {
        Scene(Roster.Grimaldus);
        var h=Equip(U(4),41,Chain).StatsHandle;
        Combat.Tick(1);
        var v=s.Get<Damage>(h);
        v.Value=150;
        s.Put(h,v);
        b.CurrentTick=4;Combat.Tick(0);
        Eq(s.Get<Damage>(h).Value,125,"live relative research preserved");
        s.Put(h,new Damage{BaseValue=100,Value=127,AbsoluteModifier=27});
        b.CurrentTick=8;Combat.Tick(1);
        Eq(s.Get<Damage>(h).BaseValue,114,"attack modifies only the base");
        Eq(s.Get<Damage>(h).Value,127,"flat research left for engine");
        s.Put(h,new Damage{BaseValue=250,Value=290,AbsoluteModifier=40});
        for(int i=0;i<12;i++){
            b.CurrentTick+=4;Combat.Tick(i%4);
            Eq(s.Get<Damage>(h).BaseValue,250,"external base preserved");
            Eq(s.Get<Damage>(h).Value,290,"external cache preserved");
        }
    }
    private static void CleanCache()
    {
        Scene(Roster.Grimaldus);
        var h=Equip(Spawn(6,Roster.Intercessors),41,Chain).StatsHandle;
        Combat.Tick(1);
        // A fresh, finalized research bonus happens to equal the previous
        // attack cache. This is different from a dirty base-only refresh.
        var v=s.Get<Damage>(h);
        v.BaseValue=100;v.IsDirty=false;
        s.Put(h,v);
        b.CurrentTick=4;Combat.Tick(0);
        Eq(s.Get<Damage>(h).Value,120,"matching finalized external research retained");
    }
    private static void DeferredRollback()
    {
        foreach(bool committed in new[]{true,false})
        foreach(bool external in new[]{true,false}){
            Scene(Roster.Helbrecht);
            var w=Equip(U(4),41,Chain);
            Combat.Tick(1);
            s.LoseDamageReadback=true;
            s.CommitDamageWrite=committed;
            b.CurrentTick=4;Combat.Tick(3);
            Eq(DamageOf(w),committed?106.4f:120f,"fixture simulates uncertain readback after a vow change");
            if(external)s.Put(w.StatsHandle,new Damage{BaseValue=212,Value=225});
            s.DamageHidden=false;
            b.CurrentTick=8;Combat.Tick(0);
            Eq(DamageOf(w),external?212:100,"retire either confirmed precursor or unconfirmed successor");
            Eq(s.Get<Damage>(w.StatsHandle).Value,external?225:100,"preserve foreign effective values");
        }
    }
    private static void RecycledWeapon()
    {
        Scene(Roster.Helbrecht);
        var w=Equip(U(4),41,Chain);
        var old=w.StatsHandle;
        Combat.Tick(1);
        s.Put(old,new Damage{BaseValue=77,Value=77});
        b.CurrentTick=4;Combat.Tick(1);
        Eq(s.Get<Damage>(old).Value,77,"overridden generation retired");
        s.Dead.Add(old.Entity);
        w.Generation++;
        s.Put(w.StatsHandle,new Damage{BaseValue=200,Value=200});
        b.CurrentTick=8;Combat.Tick(1);
        Eq(DamageOf(w),240f,"recycled generation has separate base");
        U(4).IsMarkedForDelayedDeath=true;
        b.CurrentTick=12;Combat.Tick(0);
        Eq(DamageOf(w),200,"new generation restored without stale overwrite");
        Eq(s.Get<Damage>(old).Value,77,"dead generation never rewritten");
    }
    private static void RoleOverlap()
    {
        Scene(Roster.Grimaldus);
        Spawn(6,Alternate(Roster.Castellan,2));
        Spawn(7,Alternate(Roster.Castellan,3));
        var w=Equip(U(4),41,Chain);
        b._combatSystem.CommanderTarget=w.Target=5;
        Combat.Tick(0);
        Eq(Combat.MarkedTarget,0,"multiple seat aliases suppress ambiguous focus");
        Eq(DamageOf(w),95,"no duplicate focus");
        U(6).IsMarkedForDelayedDeath=true;
        b.CurrentTick=4;Combat.Tick(0);
        Eq(Combat.MarkedTarget,5,"single living alias resumes focus");
        Eq(DamageOf(w),106.4f,"focus applied once");
        U(7).Data.IsHeroUnit=true;
        b.CurrentTick=8;Combat.Tick(0);
        Eq(Combat.MarkedTarget,0,"invalid second native hero rejected");
        Eq(DamageOf(w),95,"invalid hero cannot apply focus");
    }
    private static void EffectOwnership()
    {
        Scene(Roster.Castellan);
        var h=U(2).StatsHandle;
        Equip(U(2),40,"wpn_spm_bladeguardsgt_powersword");
        var gun=Equip(U(2),41,"wpn_spm_bladeguardsgt_hvyboltpistol",true);
        Combat.Tick(2);
        var statuses=new Il2CppSystem.Collections.Generic.List<KingArt.GameConfig.Public.Types.StatusEffectType>();
        D(2).StatusEffectTypeImmunity=statuses;
        var hp=s.Get<Health>(h);
        hp._baseMax=1400;hp.Current=700;hp.Max=1400;
        D(2).MaxHealth=1400;D(2).CurrentHealth=700;
        s.Put(h,hp);
        U(2).BattleSlotId=D(2).BattleSlotId=BattleSlotId.Enemy;
        gun.SourceUnitEntityId=5;
        b.CurrentTick=4;Combat.Tick(0);
        Check(D(2).StatusEffectTypeImmunity==statuses&&statuses.Count==0,"foreign immunity replacement untouched");
        Eq(s.Get<Health>(h)._baseMax,1400,"foreign vitality base retained");
        Check(gun.DisabledInCombatStyle==CombatStyle.Melee,"do not overwrite rebound weapon owner");
    }
    private static void RotationMatrix()
    {
        foreach(var team in OfficerOrders()){
            var w=Equip(U(4),41,Chain);
            var gun=Equip(U(4),42,"wpn_spm_intercessor_pistol",true);
            var black=Equip(U(2),43,"wpn_spm_bladeguardsgt_powersword");
            var duel=Equip(team[Roster.Helbrecht],44,Blade);
            b._combatSystem.CommanderTarget=w.Target=gun.Target=black.Target=duel.Target=5;
            b._behaviourSystem.State=UnitStateType.MoveAndMelee;
            for(int mask=0;mask<8;mask++)
            for(int vow=0;vow<4;vow++){
                b.CurrentTick+=350;
                bool high=(mask&1)!=0,priest=(mask&2)!=0,captain=(mask&4)!=0;
                team[Roster.Helbrecht].Position=(high?22:23,0);
                team[Roster.Grimaldus].Position=(priest?22:23,0);
                team[Roster.Castellan].Position=(captain?22:23,0);
                float prior=D(4).CurrentHealth;
                Combat.Tick(vow);
                Combat.Tick(vow);
                float support=vow==1?(high?1.45f:1.344f):(high?1.2544f:1.12f);
                float mitigation=vow==2?(priest ? .782f : .85f):(priest ? .92f : 1);
                float chase=vow==1?(captain?1.2f:1.12f):(captain?1.1f:1);
                int resistance=vow==2?(priest?70:50):(priest?25:0);
                Eq(DamageOf(w),Math.Min(95*support,120f),"aura / focus / vow rotation");
                Eq(s.Get<Damage>(w.StatsHandle).Value,Math.Min(95*support,120f),"effective rotation");
                Eq(DamageOf(gun),vow==1?15.456f:16.8f,"ranged weapon receives mark and ranged vow only");
                Eq(s.Get<AgainstHeroDamageMultiplier>(gun.StatsHandle).Value,1,"no melee passive for a gun");
                Eq(DamageOf(black),215*support,"champion independent personal multiplier");
                Eq(DamageOf(duel),vow==1?218.75f:211.68f,"marshal duel with focus");
                Eq(s.Get<AgainstHeroDamageMultiplier>(w.StatsHandle).Value,1.15f,"ordinary passive");
                Eq(s.Get<AgainstHeroDamageMultiplier>(black.StatsHandle).Value,1.25f,"champion passive replaces ordinary");
                Eq(s.Get<AgainstHeavyInfantryDamageMultiplier>(w.StatsHandle).Value,vow==3?1.2f:1,"breach");
                Eq(s.Get<ArmorPenetration>(duel.StatsHandle).Value,vow==3?10:8,"dueling AP");
                Eq(s.Get<IncomingDamageMultiplier>(U(4).StatsHandle).Value,mitigation,"mitigation rotation");
                Eq(s.Get<AoEDamageTakenMultiplier>(U(4).StatsHandle).Value,.85f,"area separate");
                Eq(s.Get<MotionSpeed>(U(4).StatsHandle).Value,10*chase,"chase limited");
                Eq(D(4).CurrentHealth,prior+(priest?4:0),"no duplicate heal on same tick");
                Check(Combat.Permit(b._unitSystem,400,ReactionType.Stumble)!=CombatRules.BlockReaction(resistance,b.CurrentTick,400,45),"rotation resistance");
            }
        }
    }
    private static void RehiredMarshal()
    {
        Scene(Roster.Grimaldus);
        Spawn(6,NativeMarshal,true);
        var w=Equip(U(6),41,Blade);
        b._combatSystem.CommanderTarget=w.Target=5;
        Combat.Tick(1);
        Eq(DamageOf(w),218.75f,"native marshal duel");
        U(6).IsMarkedForDelayedDeath=true;
        b.CurrentTick=4;Combat.Tick(1);
        var replacement=Equip(Spawn(7,NativeMarshal,true),42,Blade);
        replacement.Target=5;
        b.CurrentTick=8;Combat.Tick(1);
        Eq(DamageOf(replacement),168f,"never transfer remaining burst to a replacement");
        b.CurrentTick=179;Combat.Tick(1);
        Eq(DamageOf(replacement),168f,"no cooldown reset exploit");
        b.CurrentTick=180;Combat.Tick(1);
        Eq(DamageOf(replacement),218.75f,"next duel available");
    }
    private static void RecycledVictim()
    {
        Scene(Roster.Helbrecht);
        var w=Equip(U(1),41,Blade);
        b._combatSystem.CommanderTarget=w.Target=5;
        Combat.Tick(1);
        D(5).Generation++;
        b.CurrentTick=4;Combat.Tick(1);
        Eq(DamageOf(w),168f,"reused enemy id not still in duel");
    }
    private static void MarshalRevive()
    {
        Scene(Roster.Helbrecht);
        var blade=Equip(U(1),41,Blade);
        b._combatSystem.CommanderTarget=blade.Target=5;
        Combat.Tick(1);
        b._heroSystem.Down=true;
        b.CurrentTick=4;Combat.Tick(1);
        Eq(DamageOf(blade),100,"downed primary weapon restored");
        b._heroSystem.Down=false;
        b.CurrentTick=8;Combat.Tick(1);
        Eq(DamageOf(blade),168f,"reviving the same entity does not resume a duel window");
        b.CurrentTick=180;Combat.Tick(1);
        Eq(DamageOf(blade),218.75f,"natural cooldown complete");
    }
    private static void DeadTarget()
    {
        Scene(Roster.Castellan);
        var w=Equip(U(4),41,Chain);
        b._combatSystem.CommanderTarget=w.Target=5;
        Combat.Tick(0);
        Eq(DamageOf(w),106.4f,"initial focus");
        U(5).IsMarkedForDelayedDeath=true;
        b.CurrentTick=4;Combat.Tick(0);
        Eq(Combat.MarkedTarget,0,"do not mark a target pending removal");
        Eq(DamageOf(w),95,"mark withdrawn");
        U(5).IsMarkedForDelayedDeath=false;
        U(5).Data.IsHeroUnit=true;
        b._heroSystem.Down=true;
        b.CurrentTick=8;Combat.Tick(0);
        Eq(Combat.MarkedTarget,0,"no focus on downed hero");
    }
    private static void ForeignUnit()
    {
        Scene(Roster.Helbrecht);
        var id=7;
        var probes=new Dictionary<WeaponModel,string>();
        foreach(var key in Roster.Forbidden.Concat(new[]{"unit_spm_unlisted_override","unit_um_calgar",Roster.Champion})){
            var outsider=Spawn(id,key);
            outsider.Data.Faction=key==Roster.Champion?(Faction)9:Faction.SpaceMarine;
            probes.Add(Equip(outsider,50+id,Chain),key);
            id++;
        }
        var local=Equip(Spawn(31,Roster.Intercessors),97,Chain);
        Combat.Tick(1);
        Eq(DamageOf(local),134.4f,"explicitly permitted stock recruit");
        foreach(var (w,key) in probes){
            Eq(DamageOf(w),100,"exclude unsupported or wrong faction "+key);
            Eq(s.Get<AoEDamageTakenMultiplier>(D(w.SourceUnitEntityId).StatsHandle).Value,1,"no shared ward "+key);
        }
    }
    private static void ForeignSide()
    {
        Scene(Roster.Castellan);
        var w=Equip(U(4),41,Chain);
        b._combatSystem.CommanderTarget=w.Target=5;
        Combat.Tick(1);
        b._battleParticipantSystem.LocalFaction=(Faction)7;
        b.CurrentTick=4;Combat.Tick(1);
        Eq(DamageOf(w),100,"stale session does not apply to another chapter");
        Eq(Combat.MarkedTarget,0,"stale marker cleared");
        Eq(s.Get<AoEDamageTakenMultiplier>(U(4).StatsHandle).Value,1,"stale ward restored");
        Check(D(4).StatusEffectTypeImmunity==shared,"stale immunity restored");
    }
    private static void ChampionTransfer()
    {
        Scene(Roster.Grimaldus);
        Combat.Tick(0);
        var h=U(2).StatsHandle;
        var hp=s.Get<Health>(h);
        hp.Current=700;
        s.Put(h,hp);
        D(2).MaxHealth=hp.Max;
        D(2).CurrentHealth=hp.Current;
        U(2).BattleSlotId=D(2).BattleSlotId=BattleSlotId.Enemy;
        b.CurrentTick=4;Combat.Tick(0);
        Eq(s.Get<Health>(h)._baseMax,800,"champion leaves BT side");
        Eq(s.Get<Health>(h).Current,200,"keep wound ratio on transfer");
    }
    private static void SeparateTargets()
    {
        Scene(Roster.Helbrecht);
        Spawn(6,Alternate(Roster.Castellan));
        Spawn(7,"unit_spm_intercessor_boltrifle_default",false,BattleSlotId.Enemy);
        var d=Equip(U(1),41,Blade);
        var w=Equip(U(4),42,Chain);
        b._combatSystem.Targets[1]=d.Target=5;
        b._combatSystem.Targets[6]=w.Target=7;
        Combat.Tick(0);
        Eq(Combat.MarkedTarget,7,"mixed opponents");
        Eq(DamageOf(d),189f,"duel receives no off-target mark");
        Eq(DamageOf(w),119.168f,"focus and aura");
        d.Target=7;
        w.Target=5;
        b.CurrentTick=4;Combat.Tick(0);
        Eq(DamageOf(d),156.8f,"switched blade receives focus but not duel");
        Eq(DamageOf(w),106.4f,"only the marked victim gets focus");
    }
}
