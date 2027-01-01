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
using KingArt.BattleLib.Upgrades;

namespace KingArt.BattleLib.Factions{internal enum BattleSlotId{Player=1,Bot=2,Other=3}}
namespace KingArt.BattleLib.Systems{internal enum StructurePhase{FinishedStructure,UnderConstruction}}
namespace KingArt.BattleLib.Combat{internal enum UnitAttachmentTargeting{MainOnly}}
namespace KingArt.BattleLib.Entities{
    internal class Unit{
        public int EntityId,Configured=8,Alive=8;
        public BattleSlotId BattleSlotId;
        public string Identifier;
        public bool IsMarkedForDelayedDeath=false,IsHeroUnit;
        public Unit Data=>this;
        public int GetStaticMemberCount()=>Configured;
        public int GetAliveMemberCount(Combat.UnitAttachmentTargeting target)=>Alive;
    }
}
namespace KingArt.BattleLib.Upgrades{internal class UpgradeSystem{public int Pointer=1;}}
namespace Il2CppSystem.Collections.Generic{internal class List<T>:System.Collections.Generic.List<T>{}}
namespace KingArt.BattleLib{
    internal class Slot {
        public Faction ChosenFaction=Faction.SpaceMarine;
        public BattleSlotId BattleSlotId=BattleSlotId.Player;
        public List<string> ChosenHeroIdentifiers=new(){BlackTemplars.NativeChapter.Captain};
    }
    internal class Setup {
        public int Local=1;
        public Slot Row=new();
        public bool TryGetBattleSlotByID(BattleSlotId id,out Slot slot){slot=Row;return slot.BattleSlotId==id;}
    }
    internal class Tables{
        public BattleSlotId LocalBattleSlotId=BattleSlotId.Player;
        public Faction Faction=Faction.SpaceMarine;
        public int PlayerSquads=1,PlayerHeroes=1,Alive=5,Configured=5,FieldAdjustment=0;
        public string Hero=BlackTemplars.NativeChapter.Captain;
        public string Line="unit_spm_infiltrat_boltcarbine_default";
        public bool HeroData=true,Down=false,CommanderOrdered=false,Secondary=false;
        public bool IsHeroDowned(BattleSlotId id,string u)=>Down;
        public Faction GetFaction(BattleSlotId id)=>Faction;
        public void GetBattleSlotUnitsEntityIds(BattleSlotId id,List<int> ids){
            if(id!=BattleSlotId.Player)throw new Exception("unexpected player read");
            for(int i=0;i<PlayerSquads;i++)ids.Add(i+1);
            for(int i=0;i<PlayerHeroes;i++)ids.Add(i+10);
            ids.Add(1000);
        }
        public bool TryGetUnit(int id,out Entities.Unit u){
            bool commander=id>=10&&id<100;
            u=new Entities.Unit{EntityId=id,BattleSlotId=id==1000?BattleSlotId.Other:BattleSlotId.Player,
                Identifier=commander?Hero:Line,Configured=Configured,Alive=Alive,IsHeroUnit=commander&&HeroData};
            return true;
        }
        public bool TryGetConquerorId(int id,out int a){a=id;return id!=1000;}
        public bool CanConquer(int id)=>id==1;
        public Dictionary<int,string> Sites=new(){
            [11]="bdg_spm_hq_s1",[12]="bdg_spm_production1_s1",[13]="bdg_spm_turretlarge_base_s1"
        };
        public HashSet<int> Building=new();
        public void GetBattleSlotStructuresEntityIds(BattleSlotId id,List<int> ids)=>ids.AddRange(Sites.Keys);
        public BattleSlotId GetBattleSlotId(int s)=>s==13?BattleSlotId.Bot:BattleSlotId.Player;
        public bool IsConstructionFinished(int s)=>!Building.Contains(s);
        public Systems.StructurePhase GetCurrentPhase(int s)=>Building.Contains(s)?
            Systems.StructurePhase.UnderConstruction:Systems.StructurePhase.FinishedStructure;
        public bool IsStructure(int e,out int s){s=e;return Sites.ContainsKey(e);}
        public string GetIdentifier(int id)=>Sites[id];
        public int GetUnitCountForBattleSlotWithIdentifier(BattleSlotId id,string u){
            if(Secondary&&u=="unit_bt_t2_grimaldus")return 1;
            if(u==Line)return PlayerSquads+FieldAdjustment;
            return u==Hero?PlayerHeroes:0;
        }
        public int GetUnitInProductionCountForBattleSlotWithIdentifier(BattleSlotId id,string u)=>CommanderOrdered&&u==Hero?1:0;
    }
    internal partial class Battle{
        public int Pointer=1,CurrentTick;
        public bool _isMultiplayerGame=false;
        public Setup BattleSetup=new();
        public UpgradeSystem _upgradeSystem=new();
        public Tables _unitSystem=new(),_productionSystem=new(),_structureSystem=new(),_conquerSystem=new(),_battleParticipantSystem=new(),_heroSystem=new();
    }
    internal static class SimulationConversionUtil{
        internal static int Hz=30;
        internal static int SecondsToTicks(int x)=>x*Hz;
    }
}
namespace BlackTemplars{
    internal static class Plugin{
        public static List<string> Lines=new();
        public static void Info(string s)=>Lines.Add(s);
        public static void Warn(string s)=>Lines.Add("WARNING "+s);
    }
    public static class ProbeCases{
        public static int Run(){
            int n=0;
            void Check(bool ok){
                n++;if(!ok)throw new Exception("Opening readback "+n+": "+string.Join(" / ",Plugin.Lines));
            }
            var b=new Battle();
            var units=b._unitSystem;
            var sites=b._structureSystem;
            var menu=b._constructionSystem;
            var wallet=b._resourceSystem;
            var topics=b._researchSystem;
            var selection=b.BattleSetup.Row.ChosenHeroIdentifiers;
            var lines=Plugin.Lines;
            void Advance(int sec){b.CurrentTick=SimulationConversionUtil.SecondsToTicks(sec);Opening.Tick(b._upgradeSystem);}
            string Sample(int sec=3){
                lines.Clear();Opening.Begin(b);Advance(sec);
                return lines.Single(l=>l.StartsWith("[BT Opening]"));
            }
            string Inspect(){
                lines.Clear();NativeReadback.Inspect(b,BattleSlotId.Player);return string.Join(" ",lines);
            }
            foreach(string site in new[]{"production1","production2","production3","researchcenter","redeployment","turretsmall_base","turretlarge_base"})
                menu.Add(site+"_s1",site=="production3"?1:site=="turretlarge_base"?2:-1);
            var gates=b._conditionSystem.Items;
            gates.Add(1,new Gate{ModelId=1,IsValid=false});
            gates.Add(2,new Gate{ModelId=2,IsValid=true});
            var initial=Inspect();
            Check(lines.Count==3&&initial.Contains("CP=0 broker=SpaceMarine damage=352"));
            Check(initial.Contains("sanctum=Visible/gate:1-unmet/auto:20s")&&initial.Contains("tower=Visible/gate:1-met"));
            Check(initial.Contains("providers=1/2")&&initial.Contains("bdg_spm_production1_s1#12:2")&&topics.Lookups==1);
            Check(lines[0].Split("auto:").Length==8);
            var tower=menu.Cards["con_spm_turretlarge_base_s1"];
            tower.Status=ConstructionOptionModel.ConstructionOptionStatus.Locked;
            Check(Inspect().Contains("tower=Locked/TemporarilyLocked"));
            tower.Status=ConstructionOptionModel.ConstructionOptionStatus.Visible;
            tower.Hidden=true;Check(Inspect().Contains("tower=Hidden"));tower.Hidden=false;
            tower.Faction=Faction.Ork;Check(Inspect().Contains("tower=unpaired"));tower.Faction=Faction.SpaceMarine;
            gates[2].BattleSlotId=BattleSlotId.Bot;Check(Inspect().Contains("tower=Visible/gate:1-unknown"));
            gates[2].BattleSlotId=BattleSlotId.Player;
            StructureSimulationData.Cards[tower.StructureIdentifier].StructureSimPhases[0].AutoGainedConstructionPointsPerSecond=0;
            Check(Inspect().Contains("tower=Visible/gate:1-met/auto:?"));
            menu.Cards.Remove(tower.Identifier);Check(Inspect().Contains("tower=absent"));menu.Cards.Add(tower.Identifier,tower);
            wallet.Actual=5;Check(Inspect().Contains("CP=5 broker=SpaceMarine"));
            wallet.Mine.FactionBroker=null;Check(Inspect().Contains("CP=5 broker=unconfirmed"));
            Check(wallet.Mine.FactionBroker==null&&wallet.Actual==5);
            wallet.Mine.FactionBroker=new Broker();Check(Inspect().Contains("broker=unconfirmed"));
            wallet.Mine.FactionBroker=new SpaceMarineResourceBroker{BattleSlotId=BattleSlotId.Bot};
            Check(Inspect().Contains("broker=unconfirmed"));
            wallet.Mine.FactionBroker=new SpaceMarineResourceBroker();
            wallet._activeList.Add(1);Check(Inspect().Contains("broker=unconfirmed models=2"));wallet._activeList.RemoveAt(2);
            wallet.Enabled=false;int before=wallet.Reads;
            Check(Inspect().Contains("stratagems disabled")&&wallet.Reads==before);wallet.Enabled=true;
            b._researchSystem=null;Check(Inspect().Contains("providers=unavailable"));b._researchSystem=topics;
            topics.Models[1].BattleSlotId=BattleSlotId.Bot;Check(Inspect().Contains("#12:?"));topics.Models[1].BattleSlotId=BattleSlotId.Player;
            foreach(int hz in new[]{16,30,60}){
                SimulationConversionUtil.Hz=hz;
                foreach(int count in new[]{0,1,2}){
                    units.PlayerHeroes=count;
                    lines.Clear();Opening.Begin(b);Opening.Begin(b);
                    b.CurrentTick=3*hz-1;Opening.Tick(b._upgradeSystem);Check(lines.Count==0);
                    Advance(3);Advance(3);
                    Check(lines.Count==1);
                    string expected=count==0?"not-on-field":count==1?"confirmed":"duplicate";
                    Check(lines[0].Contains($"tick={3*hz} check={expected} selected={NativeChapter.Captain} Helbrecht={count}"));
                    Check(lines[0].Contains("squadEntities=1 configuredMembers=5 livingMembers=5"));
                    Check(lines[0].Contains("bdg_spm_hq_s1x1")&&!lines[0].Contains("turretlarge"));
                    Check(lines[0].Contains("field=[unit_spm_infiltrat_boltcarbine_defaultx1"));
                    foreach(int t in new[]{30,90,180}){Advance(t);Advance(t);}
                    Check(lines.Count==13&&lines.Count(l=>l.StartsWith("[BT Opening]"))==4);
                    Check(lines.Count(l=>l.Contains("CP=5 broker=SpaceMarine"))==3);
                    Check(lines.Count(l=>l.Contains("sanctum=")&&l.Contains("tower=")&&!l.Contains("barracks="))==3);
                    Check(selection.SequenceEqual(new[]{NativeChapter.Captain})&&units.PlayerHeroes==count&&units.PlayerSquads==1);
                }
            }
            units.PlayerHeroes=1;
            SimulationConversionUtil.Hz=30;
            sites.Sites[12]="bdg_spm_production1_s2";sites.Sites[14]="bdg_spm_production2_s2";
            sites.Sites[15]="bdg_spm_production3_s1";sites.Building.Add(15);
            Check(Sample(30).Contains("cores=2"));sites.Building.Clear();Check(Sample(90).Contains("cores=3"));
            var vanilla=Sample();Check(vanilla.Contains("check=confirmed")&&vanilla.Contains("infiltrators=1 crusaders=0")&&vanilla.Contains(units.Line+"x1"));
            units.Line=Roster.Crusaders;Check(Sample().Contains("check=unexpected-crusaders"));
            units.Line="unit_spm_infiltrat_boltcarbine_default";
            units.PlayerSquads=0;Check(Sample().Contains("check=no-infiltrators"));
            units.PlayerSquads=2;Check(Sample().Contains("check=duplicate"));
            units.PlayerSquads=1;units.Configured=8;Check(Sample().Contains("check=wrong-size"));
            units.Configured=5;units.Alive=4;Check(Sample().Contains("check=not-full-strength"));
            units.Alive=5;units.HeroData=false;Check(Sample().Contains("check=inconsistent"));
            units.HeroData=true;units.Hero=Triad.Chaplain;Check(Sample().Contains("check=inconsistent"));
            units.Hero=NativeChapter.Captain;
            units.FieldAdjustment=-1;Check(Sample().Contains("check=inconsistent"));units.FieldAdjustment=0;
            selection.Clear();units.PlayerHeroes=0;Check(Sample().Contains("check=no-selection")&&selection.Count==0&&units.PlayerHeroes==0);
            selection.Add(NativeChapter.Captain);units.PlayerHeroes=1;
            b._heroSystem.Down=true;Check(Sample().Contains("check=downed"));
            b._heroSystem=null;Check(Sample().Contains("check=unknown-hero-state"));b._heroSystem=new Tables();
            b._productionSystem.CommanderOrdered=true;Check(Sample().Contains("check=primary-order"));
            b._productionSystem.CommanderOrdered=false;units.Secondary=true;
            Check(Sample().Contains("check=paid-officers"));units.Secondary=false;
            Check(Sample(5).Contains("check=late"));
            void Silent(){Check(Inspect()=="");Opening.Begin(b);Advance(3);Check(lines.Count==0);}
            b._isMultiplayerGame=true;Silent();b._isMultiplayerGame=false;
            b.Verified=false;Silent();b.Verified=true;
            b.BattleSetup.Local=2;Silent();b.BattleSetup.Local=1;
            b._battleParticipantSystem.Faction=Faction.Ork;Silent();b._battleParticipantSystem.Faction=Faction.SpaceMarine;
            b._battleParticipantSystem.LocalBattleSlotId=BattleSlotId.Other;Silent();
            b._battleParticipantSystem.LocalBattleSlotId=BattleSlotId.Player;
            lines.Clear();Opening.Begin(b);Opening.Dispose(b);Advance(30);Check(lines.Count==0);
            Opening.Begin(b);Opening.Stop();Advance(90);Check(lines.Count==0);
            Opening.Begin(b);b.Verified=false;Advance(30);Check(lines.Count==0);
            Check(wallet.Actual==5&&wallet.Mine.FactionBroker is SpaceMarineResourceBroker);
            return n;
        }
    }
}
