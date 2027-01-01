global using BattleSlotId=System.Int32;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Text.Json;
using KingArt.GameLib;
using KingArt.BattleLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Config.OperatorConfigs;

namespace BlackTemplars
{
    public static class HostChecks
    {
        public static string Run(string game,string path,string work)
        {
            int session=0,frames=0,orders=0,content=0;
            void Check(bool ok,string why,ref int type){
                if(!ok)throw new InvalidOperationException("Failed: "+why);
                type++;
            }
            var flags=BindingFlags.NonPublic|BindingFlags.Static;
            typeof(Session).GetField("kitSlot",flags)!.SetValue(null,typeof(HostChecks).GetMethod(nameof(Approve),flags));
            void Call(string name,params object[] a)=>typeof(Session).GetMethod(name,flags)!.Invoke(null,a);
            var g=new Game();
            var b=g._battle;
            var setup=b.BattleSetup;
            var scenario=new ScenarioConfig();
            var side=new BattleSetup.Slot{BattleSlotId=2,ChosenFaction=(Faction)9};
            var other=new BattleSetup.Slot{BattleSlotId=5,ChosenFaction=Faction.SpaceMarine};
            setup.Slots.Add(side);setup.Slots.Add(other);
            var human=new HumanOperatorConfig{Id=44,BattleSlotId=2};
            setup.OperatorsConfig.Operators.Add(human);
            setup.OperatorsConfig.Operators.Add(new Operator{Id=77,BattleSlotId=5});
            void Begin(bool net=false,bool load=false,int start=0){
                Call("BeforeSetup",scenario,setup,net,load,start);
                Check(!Session.Pending && Session.Hero=="","old session detached",ref session);
                Call("Setup",g,scenario,setup,net,load,start);
                b.CurrentTick=2;
                Call("Tick",b._upgradeSystem);
            }
            void Denied(string why,bool net=false,bool load=false,bool waitingForKit=false){
                int before=Wrath.Calls;
                Begin(net,load);
                Check(!Session.Active && Session.Orders==null && Session.View==null,why,ref session);
                Check(Session.Pending==waitingForKit && Session.Hero=="" && Wrath.Calls==before,"no active commander or commands for "+why,ref session);
            }
            var armies=new[]{"unit_bt_helbrecht","unit_bt_grimaldus","unit_bt_castellan",""};
            foreach(string scheme in new[]{"modkit_blacktemplars_default","blacktemplars","custom","darkangels",""})
            foreach(string chapter in new[]{"","darkangels","blacktemplars","modkit_blacktemplars_default","personal"})
            foreach(bool enabled in new[]{true,false}){
                Preferences.Tints=enabled;
                side.SetSchemeIdentifier=scheme;
                side.SubFactionOverride=chapter;
                string expected=scheme is "modkit_blacktemplars_default" or ""?"blacktemplars":scheme;
                var lobbyList=side.ChosenHeroIdentifiers;
                Call("BeforeSetup",scenario,setup,false,false,0);
                Check(side.SubFactionOverride=="blacktemplars"&&side.SetSchemeIdentifier==expected&&
                    side.ChosenFaction==Faction.SpaceMarine&&other.SubFactionOverride==""&&
                    side.ChosenHeroIdentifiers!=lobbyList,"native chapter only on this slot",ref session);
                Check(NativeChapter.Owns(b,2)&&!NativeChapter.Owns(b,5),"native registration proof before postfix",ref session);
                Call("Setup",g,scenario,setup,false,false,0);
                Check(side.SubFactionOverride=="blacktemplars"&&side.SetSchemeIdentifier==expected,"postfix must not undo native setup",ref session);
                Call("Unload");
                Check(side.SubFactionOverride==chapter&&side.SetSchemeIdentifier==scheme&&side.ChosenHeroIdentifiers==lobbyList&&
                    (int)side.ChosenFaction==9&&!NativeChapter.Owns(b,2),"previous chapter restored",ref session);
            }
            Preferences.Tints=true;side.SetSchemeIdentifier="modkit_blacktemplars_default";side.SubFactionOverride="darkangels";
            Call("BeforeSetup",scenario,setup,false,false,0);
            side.SubFactionOverride="another owner";
            Call("Unload");
            Check(side.SubFactionOverride=="another owner","do not undo a foreign edit",ref session);
            side.SubFactionOverride="darkangels";
            foreach(var id in new[]{armies[0],""}){
                side.ChosenHeroIdentifiers.Clear();
                if(id!="")side.ChosenHeroIdentifiers.Add(id);
                int before=Wrath.Calls;
                Begin();
                Check(Session.Active && Session.Battle==b && Session.View==g.BattleView && Session.Slot==2 && Session.Hero==armies[0],"valid human "+id,ref session);
                Check((side.ChosenHeroIdentifiers.SingleOrDefault()??"")==(id==""?"":NativeChapter.Captain),"native commander choice",ref session);
                Check(Session.Orders!.Active==0 && Combat.Last==0,"passive on join",ref session);
                var vows=Session.Orders;
                Check(vows.Request(1),"issue",ref session);
                Call("Tick",b._upgradeSystem);
                Check(Combat.Last==0,"paused or repeated tick",ref session);
                b.CurrentTick=3;Call("Tick",b._upgradeSystem);
                Check(Wrath.Calls==before+2,"single callback per unique tick",ref session);
                Check(Combat.Last==1 && vows.Seconds==35,"simulation consumption",ref session);
                g.BattleView.LocalPlayerBattleSlotId=5;
                Check(Session.View==null,"no foreign HUD",ref session);
                g.BattleView.LocalPlayerBattleSlotId=2;
                b.CurrentTick=1;Call("Tick",b._upgradeSystem);
                Check(!Session.Active && Combat.Last==-1,"tick rewind",ref session);
            }
            Denied("multiplayer",true);
            Denied("loaded",false,true);
            side.ChosenHeroIdentifiers.Add(armies[0]);
            foreach(var resume in new[]{1,300,int.MaxValue}){
                Begin(start:resume);
                Check(!Session.Active&&!Session.Pending&&Session.Hero=="","resume without save bit",ref session);
            }
            side.ChosenHeroIdentifiers.Clear();
            Call("Replay");Denied("replay");Call("Unload");
            scenario.MissionType=MissionType.TheLastStand;Denied("last stand");scenario.MissionType=0;
            foreach(var modes in new[]{0,1,2,4,6,11,13,16,25,32,40,64,128,-1}){
                setup.ScenarioModes=modes;Denied("unsupported mode "+modes);
            }
            setup.ScenarioModes=9;
            foreach(var id in new[]{"unit_spm_chflibruniq_default","unit_um_calgar","unit_spm_termcptuniq_default","unit_bt_champion",armies[1],armies[2]}){
                side.ChosenHeroIdentifiers.Clear();side.ChosenHeroIdentifiers.Add(id);Denied("foreign hero "+id);
            }
            side.ChosenHeroIdentifiers.Add(armies[0]);Denied("two commanders");
            side.ChosenHeroIdentifiers.Clear();
            foreach(var slot in new[]{0,1,2,3,4,5,6,7,8,10}){
                side.ChosenFaction=(Faction)slot;Denied("foreign slot "+slot);
            }
            side.ChosenFaction=(Faction)9;
            other.ChosenFaction=(Faction)9;Denied("AI sharing private faction");other.ChosenFaction=Faction.SpaceMarine;
            setup.OperatorsConfig.Operators[1]=new AIOperatorConfig{Id=77,BattleSlotId=5};
            other.ChosenFaction=(Faction)9;other.ChosenHeroIdentifiers.Add(armies[1]);
            side.ChosenHeroIdentifiers.Add(armies[0]);
            Begin();
            Check(Session.Active&&Session.Slot==2&&Session.OfficerFor(setup)==armies[0]&&
                  other.ChosenFaction==Faction.SpaceMarine&&!NativeChapter.Owns(b,5),"typed mirror opponent must not steal commander",ref session);
            Call("Unload");
            side.ChosenFaction=Faction.SpaceMarine;
            Denied("AI only");
            Check(Session.OfficerFor(setup)=="","AI does not select the local officer",ref session);
            side.ChosenFaction=(Faction)9;other.ChosenFaction=Faction.SpaceMarine;
            other.ChosenHeroIdentifiers.Clear();side.ChosenHeroIdentifiers.Clear();
            setup.OperatorsConfig.Operators.Add(new HumanOperatorConfig{Id=22,BattleSlotId=5});
            Denied("two humans");setup.OperatorsConfig.Operators.RemoveAt(2);
            human.Id=999;Denied("wrong player");human.Id=44;
            setup.OperatorsConfig.Operators.Add(new Operator{Id=44,BattleSlotId=7});Denied("duplicate operator");
            setup.OperatorsConfig.Operators.RemoveAt(2);
            setup.OperatorsConfig.Operators.Add(new Operator{Id=129,BattleSlotId=2});Denied("two operators on local slot");
            setup.OperatorsConfig.Operators.RemoveAt(2);
            Admission.Registered=false;Denied("rejected registry");Admission.Registered=true;
            var control=typeof(Session).GetField("kitSlot",flags)!;
            control.SetValue(null,typeof(HostChecks).GetMethod(nameof(Reject),flags));
            Denied("kit did not arm the slot",waitingForKit:true);
            control.SetValue(null,typeof(HostChecks).GetMethod(nameof(Approve),flags));
            int calls=Wrath.Calls;
            b.CurrentTick=100;Call("Tick",b._upgradeSystem);
            Check(Session.Active&&Wrath.Calls==calls+1,"late verification observes one heartbeat",ref session);
            Begin();Call("Dispose",b);Check(!Session.Active,"disposal",ref session);

            foreach(int hz in new[]{10,15,20,30,60})foreach(int a in new[]{1,2,3})foreach(int d in new[]{1,2,3}){
                var logic=new Vows();
                Check(!logic.Request(0)&&!logic.Request(4)&&logic.Request(a)&&!logic.Request(d),"single pending intent",ref orders);
                Check(logic.Step(1,hz)&&logic.Active==a&&logic.Seconds==35,"first vow",ref orders);
                logic.Step(35*hz,hz);
                Check(logic.Seconds==1&&!logic.Request(d),"cooldown boundary",ref orders);
                logic.Step(35*hz+1,hz);
                Check(logic.Request(d)==(d!=a),"no redundant reactivation",ref orders);
                Check(logic.Step(35*hz+2,hz)==(a!=d)&&logic.Active==d,"switch",ref orders);
            }
            var simultaneous=new Vows();
            Check(Captions.StatsZh[0].Contains("+25%")&&Captions.StatsEn[0].Contains("+25%")&&
                !Captions.StatsZh[0].Contains("+35%")&&!Captions.StatsEn[0].Contains("+35%"),"champion bonus bilingual",ref orders);
            Check(Captions.DetailZh[0].Contains("先锋骑手")&&Captions.DetailEn[0].Contains("Outriders"),"aura-only exception visible",ref orders);
            int wins=0;
            Parallel.For(0,100,i=>{if(simultaneous.Request(i%3+1))System.Threading.Interlocked.Increment(ref wins);});
            Check(wins==1,"concurrent order arbitration",ref orders);

            foreach(var (w,h) in new[]{(800,480),(1024,768),(1280,720),(1366,768),(1600,900),(1920,1080),(1920,1200),(2560,1440),(2560,1600),(3440,1440),(3840,2160),(5120,1440),(7680,4320)}){
                var rail=Rail.Locate(w,h);
                float s=rail.Scale,top=rail.Bottom+Rail.Height*s,right=rail.Left+Rail.Width*s;
                Check(s>0&&right<=w&&right-Rail.TipWidth*s>=0&&top+(Rail.TipHeight+6)*s<=h,"screen bounds",ref frames);
                for(int a=0;a<4;a++)for(int j=0;j<4;j++){
                    float x=rail.Left+(Rail.Cell*a+41)*s,y=rail.Bottom+35*s;
                    float next=rail.Left+(Rail.Cell*j+41)*s;
                    Check(rail.Hit(x,y)==a&&rail.Hit(next,y)==j,"target transition",ref frames);
                    Check(rail.Hit(x-41*s,y)==-1,"inert separator",ref frames);
                    Check(rail.Intersects(x-s,y-s,x+s,y+s,false)&&!rail.Intersects(x-s,y-s,x+s,y+s,true),"native tip priority",ref frames);
                    Check(!rail.Intersects(x-s,top+7*s,x+s,top+9*s,false)&&rail.Intersects(x-s,top+7*s,x+s,top+9*s,true),"popup collision",ref frames);
                }
            }
            Check(Rail.Locate(600,360).Hit(0,0)==-1,"small viewport",ref frames);
            Integrity.Game(game);
            var liveRoot=Path.Combine(game,"BepInEx","plugins");
            var deployed=Path.Combine(liveRoot,Integrity.Relative);
            Integrity.Peers(liveRoot,File.Exists(deployed)?deployed:path);
            Directory.CreateDirectory(work);
            var file=Path.Combine(work,"peer.modkit.json");
            foreach(string peer in new[]{"{\"id\":\"BlackTemplars\"}","{\"ops\":[{\"op\":\"AddFaction\",\"Value\":\"09\"}]}",
                "{\"ops\":[{\"unit\":\"unit_bt_champion\"}]}","{\"ops\":[{\"structure\":\"bdg_bt_hq_s1\"}]}","{\"ops\":[{\"faction\":\"blacktemplars\"}]}"}){
                File.WriteAllText(file,peer);
                bool rejected=false;
                try{Integrity.Peers(work,path);}catch(InvalidDataException){rejected=true;}
                Check(rejected,"peer conflict",ref content);
            }
            using var json=JsonDocument.Parse(File.ReadAllBytes(path));
            var ops=json.RootElement.GetProperty("ops").EnumerateArray().ToArray();
            var faction=ops.Single(o=>o.GetProperty("op").GetString()=="addFaction");
            Check(faction.GetProperty("heroes").EnumerateArray().Select(x=>x.GetString()).SequenceEqual(armies.Take(1)),"fixed high marshal",ref content);
            var clones=ops.Where(o=>o.GetProperty("op").GetString()=="cloneUnit").ToArray();
            Check(clones.Where(o=>o.TryGetProperty("squadSize",out _)).Select(o=>o.GetProperty("squadSize").GetInt32()).SequenceEqual(new[]{8,4,1,1,1}),"three signatures and two solo Castellan offers",ref content);
            Check(clones.Length==13,"three signature units, six secondary variants and four private sidegrades",ref content);
            foreach(var c in Triad.All){
                var variant=clones.Single(o=>o.GetProperty("unit").GetString()==c.Id);
                var quote=variant.GetProperty("cost");
                Check(variant.GetProperty("population").GetInt32()==6 && variant.GetProperty("buildTime").GetInt32()==c.Seconds &&
                    quote.GetProperty("Requisition").GetInt32()==c.Req && quote.GetProperty("Power").GetInt32()==c.Power,
                    "production quote "+c.Id,ref content);
            }
            var structures=ops.Where(o=>o.GetProperty("op").GetString()=="cloneStructure").Select(o=>o.GetProperty("structure").GetString()).ToArray();
            Check(Array.IndexOf(structures,"bdg_bt_armoury_s1")>=0 && Array.IndexOf(structures,"bdg_bt_armoury_s1")<Array.IndexOf(structures,"bdg_bt_barracks_s1"),"tier ordering",ref content);
            foreach(var a in new[]{Captions.Zh,Captions.En,Captions.Chinese,Captions.English,Captions.DetailZh,Captions.DetailEn,Captions.StatsZh,Captions.StatsEn})
                Check(a.Distinct().Count()==4&&!a.Any(string.IsNullOrWhiteSpace),"vow strings",ref content);
            return $"Session: {session} callback checks; vows: {orders}; HUD rail: {frames} geometry checks across 13 viewports; content: {content}; combat rules: {CombatTests.Run()}.";
        }
        private static bool Approve(int slot,Faction faction,out string why){why="";return slot==2&&(int)faction==9;}
        private static bool Reject(int slot,Faction faction,out string why){why="";return false;}
    }
    internal static class Plugin{
        public static Assembly Kit=>null!;
        public static void Info(string s){}
        public static void Warn(string s)=>throw new Exception(s);
    }
    internal static class Admission{public static bool Registered=true;}
    internal static class Preferences{public static bool Tints=true;}
    internal static class MarshalCry{
        internal static bool Active=>false;
        internal static void Reset(){}
        internal static void Observe(Battle b,int slot,int hz,int tick){
            if(!NativeChapter.Owns(b,slot)||Session.Battle!=b)throw new Exception("native war cry scope");
        }
    }
    internal static class ChapterTech{
        internal static void Reset(){}
        internal static void Observe(Battle b,int slot,int hz,int tick){
            if(!NativeChapter.Owns(b,slot)||Session.Battle!=b)throw new Exception("native tech scope");
        }
    }
    internal static class NativeProduction{internal static void Reset(){}}
    internal static class NativeReadback{internal static void Inspect(Battle b,int side){}}
    internal static class Wrath{
        internal static int Calls;
        internal static bool Active=>false;
        internal static void Reset(){}
        internal static void Tick(Battle b,int side,int hz,int tick){
            if(!Session.Active||Session.Battle!=b||Session.Slot!=side||!NativeChapter.Owns(b,side))throw new Exception("strategy scope");
            Calls++;
        }
    }
    internal static class Commissions{
        public static void Reset(){}
        public static void Forget(Battle b){}
        public static void Observe(Battle b){}
    }
    internal static class RosterAbilityAudit{
        public static void Reset(){}
        public static void Observe(Battle b,int slot,int hz,int tick){}
    }
    internal static class Roster{public const string Crusaders="unit_bt_crusaders",Helbrecht="unit_bt_helbrecht";public static bool Ready=>true;}
    internal static class Opening{
        public static void Begin(Battle b){}
        public static void Dispose(Battle b){}
        public static void Stop(){}
        public static void Tick(KingArt.BattleLib.Upgrades.UpgradeSystem u){}
    }
    internal static class Combat{
        public static int Last=-1;
        public static void Tick(int vow)=>Last=vow;
        public static void Reset()=>Last=-1;
    }
    internal static class VowHud{public static void Install(HarmonyLib.Harmony h){}}
}
namespace HarmonyLib
{
    internal class Harmony{public void Patch(object m,HarmonyMethod? prefix=null,HarmonyMethod? postfix=null){}}
    internal class HarmonyMethod{public HarmonyMethod(Type t,string n){}}
    internal static class AccessTools{
        public static MethodInfo Method(Type t,string s,Type[]? args=null)=>null!;
        public static FieldInfo Field(Type t,string s)=>null!;
        public static PropertyInfo Property(Type t,string s)=>null!;
    }
}
namespace KingArt.GameLib
{
    internal enum GameState{LocalPlaying}
    internal class Game{
        public GameState State=>GameState.LocalPlaying;
        public bool IsMultiplayerGame=>false;
        public Battle _battle=new();
        public bool _isMultiplayerGame=>false;
        public bool _isLoadedGame=>false;
        public int LocalPlayerBattleSlotId=>2;
        public BattleView BattleView=new();
    }
}
namespace KingArt.BattleLib
{
    internal class Battle{
        public IntPtr Pointer=>(IntPtr)333;
        public BattleSetup BattleSetup=new();
        public bool _isMultiplayerGame=>false;
        public int CurrentTick;
        public Upgrades.UpgradeSystem _upgradeSystem=new();
        public BattleView _battleParticipantSystem=new();
    }
    internal class BattleView{
        public Faction GetFaction(int side)=>Faction.SpaceMarine;
        public bool GameFinished=>false;
        public bool SystemActorsReady=>true;
        public int LocalPlayerBattleSlotId=2;
        public int LocalBattleSlotId=>LocalPlayerBattleSlotId;
    }
    internal static class SimulationConversionUtil{public static int SecondsToTicks(float f)=>(int)(f*30);}
}
namespace KingArt.BattleLib.Upgrades{internal class UpgradeSystem{public int Pointer=>123;}}
namespace KingArt.BattleLib.Data{internal class UnitSimulationData{
    public Faction Faction=>Faction.SpaceMarine;
    public static bool TryGetEntry(string s,out UnitSimulationData u){u=new();return true;}
}}
namespace KingArt.BattleLib.Config.OperatorConfigs{
    internal class HumanOperatorConfig:Operator{}
    internal class AIOperatorConfig:Operator{public AIType AIType=>AIType.Skirmish;}
    internal class Operator{
        public int Id,BattleSlotId;
        public T? TryCast<T>() where T:class=>this as T;
    }
}
namespace KingArt.BattleLib.Config
{
    internal enum AIType{None,Skirmish}
    internal enum Faction{SpaceMarine=1}
    internal enum MissionType{TheLastStand=9}
    internal class ScenarioConfig{public int ScenarioType=>11;public MissionType MissionType;}
    internal class Config{public int LocalPlayerId=>44;public System.Collections.Generic.List<Operator> Operators=new();}
    internal class BattleSetup{
        public IntPtr Pointer=>(IntPtr)777;
        public bool TryGetBattleSlotByID(int id,out Slot? result){result=Slots.FirstOrDefault(x=>x.BattleSlotId==id);return result!=null;}
        public class Slot{
            public int ChosenTeam=1;
            public int BattleSlotId;
            public string SetSchemeIdentifier="",SubFactionOverride="";
            public AIType AIType=>AIType.Skirmish;
            public Faction ChosenFaction;
            public Il2CppSystem.Collections.Generic.List<string> ChosenHeroIdentifiers=new();
        }
        public Config OperatorsConfig=new();
        public int ScenarioModes=9;
        public System.Collections.Generic.List<Slot> Slots=new();
    }
}
namespace KingArt.BattleLib.Factions {}
namespace Il2CppSystem.Collections.Generic {
    internal class List<T>:System.Collections.Generic.List<T>{
        private static int next;
        public IntPtr Pointer=(IntPtr)(++next);
    }
}
