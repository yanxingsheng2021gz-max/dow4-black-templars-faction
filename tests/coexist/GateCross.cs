using System;
using System.Linq;
using System.Reflection;
using KingArt.GameLib;
using KingArt.BattleLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Config.OperatorConfigs;
using KingArt.BattleLib.Factions;
using Ultramar;
using BlackTemplars;
using Assets.Code;
using Assets.Code.GameSetup;
using DoW4.ModKit.Gate;

public static class MatchCross
{
    private const BindingFlags F=BindingFlags.Static|BindingFlags.NonPublic;
    private const string Marshal="unit_bt_helbrecht",Captain="unit_spm_termcptuniq_default",Paint="blacktemplars";
    private static bool Confirm(BattleSlotId slot,Faction faction,out string why){
        why="Simulated ModKit confirmation";return (int)faction==9 && (int)slot>0;
    }
    private static void Call(string name,params object[] a)=>typeof(Session).GetMethod(name,F)!.Invoke(null,a);
    private static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
    private static void Clean(Battle b,BattleSlotId slot){
        Check(!Session.Active&&!Session.Pending&&Session.Orders==null&&Combat.Last==-1&&Session.Hero=="","BT state after exit");
        Check(Commissions.Observed==null&&RosterAbilityAudit.Observed==null&&Wrath.Observed==null&&NativeReadback.Observed==null,"observer persisted");
        Check(!NativeChapter.Owns(b,slot)&&NativeChapter.Local(b.BattleSetup)==0&&Session.OfficerFor(b.BattleSetup)=="","BT ownership after exit");
    }
    private static void Rollback(){
        var scene=new ScenarioConfig();
        foreach(string mode in new[]{"human write","AI write","wrong live team","wrong operator","multiplayer","loaded","missing roster","wrong faction","foreign list","stale chaplain","stale castellan","ambiguous choices","missing human"}){
            var g=new Game();
            var b=g._battle;
            var local=BattleSlotId.Local;
            g.LocalPlayerBattleSlotId=g.BattleView.LocalPlayerBattleSlotId=b._battleParticipantSystem.LocalBattleSlotId=local;
            var setup=b.BattleSetup;
            var row=new BattleSetup.Slot{ChosenFaction=(Faction)9,BattleSlotId=local,AIType=AIType.Skirmish,
                SetSchemeIdentifier="user_paint",SubFactionOverride="original"};
            row.ChosenHeroIdentifiers.Add(mode switch{"stale chaplain"=>Triad.Chaplain,"stale castellan"=>Triad.Castellan,_=>Marshal});
            if(mode=="ambiguous choices")row.ChosenHeroIdentifiers.Add(Triad.Chaplain);
            var bot=new BattleSetup.Slot{ChosenFaction=(Faction)9,BattleSlotId=BattleSlotId.Ai,AIType=AIType.Skirmish};
            bot.ChosenHeroIdentifiers.Add(Triad.Castellan);
            var original=row.ChosenHeroIdentifiers;
            var oldAi=bot.ChosenHeroIdentifiers;
            row.RejectConversion=mode=="human write";bot.RejectConversion=mode=="AI write";
            setup.Slots.AddRange(new[]{row,bot});
            setup.OperatorsConfig.LocalPlayerId=54;
            setup.OperatorsConfig.Operators.Add(new AIOperatorConfig{Id=31,BattleSlotId=BattleSlotId.Ai});
            if(mode!="missing human")setup.OperatorsConfig.Operators.Add(new HumanOperatorConfig{Id=54,BattleSlotId=local});
            bool multi=mode=="multiplayer",save=mode=="loaded";
            Plugin.Warnings=0;
            Call("BeforeSetup",scene,setup,multi,save,0);
            bool staged=mode is "wrong live team" or "wrong operator" or "wrong faction" or "missing roster" or "foreign list";
            Check((NativeChapter.Local(setup)>0)==staged,"stage: "+mode);
            if(staged)Check(row.SetSchemeIdentifier=="user_paint"&&row.ChosenHeroIdentifiers.Single()==Captain,"user paint lost");
            if(mode is "wrong live team" or "wrong operator"){
                var copy=b.BattleSetup=new BattleSetup();
                copy.OperatorsConfig.LocalPlayerId=mode=="wrong operator"?99:54;
                copy.OperatorsConfig.Operators.AddRange(setup.OperatorsConfig.Operators);
                copy.Slots.Add(bot);
                copy.Slots.Add(new BattleSetup.Slot{
                    ChosenTeam=mode=="wrong live team"?7:row.ChosenTeam,ChosenFaction=row.ChosenFaction,AIType=row.AIType,
                    ChosenHeroIdentifiers=row.ChosenHeroIdentifiers,BattleSlotId=local,
                    SetSchemeIdentifier=row.SetSchemeIdentifier,SubFactionOverride=row.SubFactionOverride});
                Check(!NativeChapter.Owns(b,local),"accepted mismatched world before setup");
            }
            Call("Setup",g,scene,setup,multi,save,0);
            if(mode=="wrong faction")b._battleParticipantSystem.Faction=(Faction)8;
            if(mode=="foreign list")row.ChosenHeroIdentifiers=new(){Captain};
            Roster.Ready=mode!="missing roster";
            b.CurrentTick=480;
            Call("Tick",b._upgradeSystem);
            Roster.Ready=true;
            if(mode=="foreign list")Call("Unload");
            Clean(b,local);
            if(mode=="foreign list")
                Check(row.ChosenHeroIdentifiers!=original&&row.ChosenHeroIdentifiers.Single()==Captain,"peer replacement list overwritten");
            else Check(row.ChosenHeroIdentifiers==original&&(int)row.ChosenFaction==9&&row.SetSchemeIdentifier=="user_paint"&&
                row.SubFactionOverride=="original","failed to restore original setup: "+mode);
            Check(bot.ChosenHeroIdentifiers==oldAi&&(int)bot.ChosenFaction==9&&oldAi.Single()==Triad.Castellan,"AI rollback: "+mode);
            Check(Plugin.Warnings==(mode is "human write" or "AI write" or "missing roster"?1:0),"warning count: "+mode);
            Call("Unload");
        }
    }
    public static string Run(){
        V2Status.Sources.Add("unit_um_calgar",Captain);
        V2Status.Sources.Add("unit_um_tigurius","unit_spm_chflibruniq_default");
        typeof(Session).GetField("kitSlot",F)!.SetValue(null,typeof(MatchCross).GetMethod("Confirm",F));
        V2AiSlots.Install(typeof(MatchCross).Assembly,new HarmonyLib.Harmony(),x=>{},x=>throw new Exception(x));
        var choices=new(string id,int f,bool blackPaint)[]{
            (Captain,1,true),(Captain,1,false),("unit_spm_chflibruniq_default",1,false),
            ("unit_spm_phoboscptuniq_default",1,false),("unit_spm_chaplainuniq_default",1,false),("",1,false),
            ("unit_um_calgar",7,false),("unit_um_tigurius",7,false),("",7,false),
            (Marshal,9,true),("",9,true),(Captain,8,true),("",2,false)};
        int count=0,baseline=0,um=0,black=0,plain=0,stale=0,mirrors=0,resumes=0,da=0,paintOnly=0,legacy=0;
        foreach(int seat in new[]{1,2,4})
        foreach(bool reverse in new[]{true,false})
        foreach(int opponent in new[]{1,7,9,8})
        foreach(var first in choices)
        foreach(var last in choices){
            void Verify((string id,int f,bool blackPaint) pick){
                V2Status.Mode=0;SkirmishChapter.Forget();
                var loc=(BattleSlotId)seat;
                var ai=(BattleSlotId)(seat+1);
                var own=new BattleSetup.Slot{AIType=AIType.Skirmish,BattleSlotId=loc,ChosenFaction=(Faction)pick.f,
                    SetSchemeIdentifier=pick.f==9?"modkit_blacktemplars_default":pick.blackPaint?Paint:"ultramarines",
                    SubFactionOverride=pick.blackPaint?Paint:"ultramarines"};
                if(pick.id.Length>0)own.ChosenHeroIdentifiers.Add(pick.id);
                var bot=new BattleSetup.Slot{AIType=AIType.Skirmish,BattleSlotId=ai,ChosenFaction=(Faction)opponent,ChosenTeam=2};
                if(opponent!=9)bot.ChosenHeroIdentifiers.Add(opponent==7?"unit_um_tigurius":opponent==8?Captain:"unit_spm_chaplainuniq_default");
                var g=new Game();
                var b=g._battle;
                g.LocalPlayerBattleSlotId=g.BattleView.LocalPlayerBattleSlotId=b._battleParticipantSystem.LocalBattleSlotId=loc;
                var setup=b.BattleSetup;
                setup.Slots.AddRange(reverse?new[]{bot,own}:new[]{own,bot});
                setup.OperatorsConfig.LocalPlayerId=54;
                setup.OperatorsConfig.Operators.Add(new AIOperatorConfig{Id=31,BattleSlotId=ai});
                setup.OperatorsConfig.Operators.Add(new HumanOperatorConfig{Id=54,BattleSlotId=loc});
                var lobby=new GameSetupConfig();
                var origin=new GameSetupSlot{IsOccupiedByLocalPlayer=true,DefaultConfig=new BattleSlotConfig{BattleSlotId=loc}};
                lobby.SetupSlots.Add(origin);
                lobby.SetupSlots.Add(new GameSetupSlot{IsOccupiedByAI=true,DefaultConfig=new BattleSlotConfig{BattleSlotId=ai}});
                SkirmishSetupGate._service=new GameSetupService{LocalSetupSlot=origin,CurrentSetup=lobby};
                typeof(V2AiSlots).GetMethod("BeforeSetup",F)!.Invoke(null,new object[]{lobby,setup});
                SkirmishChapter.AtLocalStart(setup,x=>{});
                V2AiSlots.ProtectSetup(setup);
                bool claimed=SkirmishChapter.Claim(setup,out int slot,out string id);
                Check(claimed==(pick.f==7),"UM claim: "+pick);
                if(opponent==9){
                    Check((int)bot.ChosenFaction==9&&bot.ChosenHeroIdentifiers.Count==0,"UM changed BT AI");
                    if(pick.f==9)mirrors++;
                }else if(opponent==8){
                    Check((int)bot.ChosenFaction==8&&bot.ChosenHeroIdentifiers.Single()==Captain,"UM changed DA AI");
                }else{
                    Check(bot.ChosenFaction==Faction.SpaceMarine&&bot.ChosenHeroIdentifiers.Single()==
                        (opponent==7?"unit_spm_chflibruniq_default":"unit_spm_chaplainuniq_default"),"AI isolation");
                    if(opponent==7)stale++;
                }
                if(claimed){
                    Check(own.ChosenFaction==Faction.SpaceMarine&&slot==seat&&SkirmishChapter.Owns(setup,slot,id),"UM mapping");
                    Check(id==(pick.id==""?"":V2Status.Sources[pick.id]),"UM private hero mapped incorrectly");
                }else Check((int)own.ChosenFaction==pick.f&&(own.ChosenHeroIdentifiers.SingleOrDefault()??"")==pick.id,"foreign roster mutation");
                Check(Session.OfficerFor(setup)=="","prior claim leaked before setup");
                var saved=(own.ChosenFaction,own.SetSchemeIdentifier,own.SubFactionOverride,own.ChosenHeroIdentifiers);
                var savedBot=(bot.ChosenFaction,bot.SetSchemeIdentifier,bot.SubFactionOverride,bot.ChosenHeroIdentifiers);
                void CheckLobby(){
                    Check(saved==(own.ChosenFaction,own.SetSchemeIdentifier,own.SubFactionOverride,own.ChosenHeroIdentifiers),"restore player list and scheme");
                    Check(savedBot==(bot.ChosenFaction,bot.SetSchemeIdentifier,bot.SubFactionOverride,bot.ChosenHeroIdentifiers),"restore bot list and scheme");
                }
                void Start(int start){
                    var scenario=new ScenarioConfig();
                    bool expected=pick.f==9 && start==0;
                    Call("BeforeSetup",scenario,setup,false,false,start);
                    Check(!Session.Pending&&NativeChapter.Local(setup)==(expected?seat:0),"staged wrong slot");
                    Check(Session.OfficerFor(setup)==(expected?Marshal:""),"producer used a different commander's receipt");
                    if(expected){
                        Check(own.ChosenFaction==Faction.SpaceMarine&&own.SubFactionOverride==Paint&&own.SetSchemeIdentifier==Paint,"BT native setup");
                        Check((own.ChosenHeroIdentifiers.SingleOrDefault()??"")== (pick.id==""?"":Captain),"BT commander mapping");
                        Check(!SkirmishChapter.Owns(setup,seat,Captain),"BT captain misidentified as UM");
                    }else Check(saved==(own.ChosenFaction,own.SetSchemeIdentifier,own.SubFactionOverride,own.ChosenHeroIdentifiers),"foreign row changed");
                    if(opponent==9&&start==0){
                        Check(bot.ChosenFaction==Faction.SpaceMarine&&bot.ChosenHeroIdentifiers.Count==0&&bot.SetSchemeIdentifier==Paint,"legacy AI setup");legacy++;
                    }else Check(savedBot==(bot.ChosenFaction,bot.SetSchemeIdentifier,bot.SubFactionOverride,bot.ChosenHeroIdentifiers),"non-BT AI changed");
                    b._battleParticipantSystem.Faction=own.ChosenFaction;
                    Call("Setup",g,scenario,setup,false,false,start);
                    Check(Session.Pending==expected&&NativeChapter.Owns(b,loc)==expected&& !NativeChapter.Owns(b,ai),"session/world ownership");
                    if(expected)Check(!NativeChapter.Owns(new Battle{BattleSetup=setup},loc),"accepted different world");
                    b.CurrentTick=start+2;Call("Tick",b._upgradeSystem);
                }
                if(pick.f==9){Start(90);Clean(b,loc);CheckLobby();resumes++;}
                Start(0);
                Check(Session.Active==(pick.f==9)&&!(Session.Active&&claimed),"double or missing claim: "+pick);
                if(Session.Active){
                    Check(Session.Slot==seat&&Session.Hero==Marshal&&Session.View==g.BattleView,"local match data");
                    Check(Commissions.Observed==b&&RosterAbilityAudit.Observed==b&&Wrath.Observed==b,"observer mismatch");
                    Check(Session.Orders!.Active==0&&Session.Orders.Request(2),"BT vow initial state");
                    b.CurrentTick=3;Call("Tick",b._upgradeSystem);
                    Check(Combat.Last==2,"vow missing");black++;
                    b.CurrentTick=60;Call("Tick",b._upgradeSystem);
                    Check(NativeReadback.Observed==b,"missing native readback");
                }else{
                    Clean(b,loc);CheckLobby();
                    if(claimed)um++;else plain++;
                    if(pick.f==8)da++;
                    if(pick.f==1&&pick.blackPaint)paintOnly++;
                }
                if(reverse)Call("Dispose",b);else Call("Unload");
                Clean(b,loc);CheckLobby();
                Check(Plugin.Warnings==0,"unexpected warning");
            }
            Verify(first);Verify(last);count++;
            if(opponent!=8)baseline++;
        }
        Check(count==4056&&baseline==3042&&black==1248&&um==1872&&plain==4992&&mirrors==312&&stale==2028&&
            resumes==black&&da==624&&paintOnly==624&&legacy==2028,"incomplete transition matrix");
        Rollback();
        return $"PASS: {count} paired transitions ({baseline} base plus DA AI). Sessions: UM {um}; BT {black}; other {plain}, including {da} DA and {paintOnly} same-paint Marine captains. BT mirrors: {mirrors}; stale UM/BT AI: {stale}/{legacy}; resumed BT denied: {resumes}. 13 negative, rollback and cleanup cases. Real chapter logic, simulated host.";
    }
}

namespace HarmonyLib
{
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
        public BattleSlotId LocalPlayerBattleSlotId;
        public BattleView BattleView=new();
    }
}
namespace KingArt.BattleLib
{
    internal class Battle:Native{
        public BattleSetup BattleSetup=new();
        public bool _isMultiplayerGame=>false;
        public int CurrentTick;
        public Upgrades.UpgradeSystem _upgradeSystem=new();
        public BattleView _battleParticipantSystem=new();
    }
    internal class BattleView{
        public bool GameFinished=>false;
        public bool SystemActorsReady=>true;
        public BattleSlotId LocalPlayerBattleSlotId,LocalBattleSlotId;
        public Faction Faction=Faction.SpaceMarine;
        public Faction GetFaction(BattleSlotId side)=>side==LocalBattleSlotId?Faction:Faction.Other;
    }
    internal static class SimulationConversionUtil{public static int SecondsToTicks(float f)=>(int)(f*30);}
}
namespace KingArt.BattleLib.Upgrades{internal class UpgradeSystem:Native{}}
namespace KingArt.BattleLib.Data{internal class UnitSimulationData{
    public Faction Faction=>Faction.SpaceMarine;
    public static bool TryGetEntry(string s,out UnitSimulationData u){u=new();return s==Roster.Crusaders;}
}}
namespace KingArt.BattleLib.Config
{
    internal enum MissionType{TheLastStand=9}
    internal class ScenarioConfig{public int ScenarioType=>11;public MissionType MissionType=>0;}
}
namespace BlackTemplars
{
    internal static class Plugin{
        public static Assembly Kit=>null!;
        public static void Info(string s){}
        public static int Warnings;
        public static void Warn(string s){Warnings++;}
    }
    internal static class Admission{public static bool Registered=true;}
    internal static class Commissions{
        internal static Battle? Observed;
        internal static void Reset()=>Observed=null;
        internal static void Forget(Battle b){if(Observed==b)Reset();}
        internal static void Observe(Battle b){
            if(Session.Battle!=b||!Session.Active)throw new InvalidOperationException("seat owner mismatch");
            Observed=b;
        }
    }
    internal static class RosterAbilityAudit{
        internal static Battle? Observed;
        internal static void Reset()=>Observed=null;
        internal static void Observe(Battle b,int slot,int hz,int tick){
            if(Session.Battle!=b||Session.Slot!=slot||hz!=30||tick!=b.CurrentTick)throw new InvalidOperationException("ability owner mismatch");
            Observed=b;
        }
    }
    internal static class Preferences{public static bool Tints=true;}
internal static class NativeProduction{internal static void Reset(){}}
    internal static class MarshalCry{
        internal static bool Active=>false;
        internal static void Reset(){}
        internal static void Observe(Battle b,BattleSlotId side,int hz,int tick){
            if(!NativeChapter.Owns(b,side)||Session.Battle!=b)throw new Exception("native war cry scope");
        }
    }
    internal static class ChapterTech{
        internal static void Reset(){}
        internal static void Observe(Battle b,BattleSlotId side,int hz,int tick){
            if(!NativeChapter.Owns(b,side)||Session.Battle!=b)throw new Exception("native tech scope");
        }
    }
    internal static class NativeReadback{
        internal static Battle? Observed;
        internal static void Inspect(Battle b,BattleSlotId side){
            if(Session.Battle!=b || !NativeChapter.Owns(b,side))throw new Exception("unowned readback");
            Observed=b;
        }
    }
    internal static class Wrath{
        internal static Battle? Observed;
        internal static bool Active=>false;
        internal static void Reset()=>Observed=null;
        internal static void Tick(Battle b,BattleSlotId side,int hz,int tick){
            if(!Session.Active||Session.Battle!=b||(int)side!=Session.Slot||tick!=b.CurrentTick||!NativeChapter.Owns(b,side))
                throw new Exception("native command scope");
            Observed=b;
        }
    }
    internal static class Roster{
        public const string Helbrecht=Triad.Marshal,Crusaders="unit_bt_crusaders";
        public static bool Ready=true;
    }
    internal static class Opening{
        public static void Begin(Battle b){}
        public static void Stop()=>NativeReadback.Observed=null;
        public static void Dispose(Battle b){}
        public static void Tick(KingArt.BattleLib.Upgrades.UpgradeSystem s){}
    }
    internal static class Combat{
        public static int Last=-1;
        public static void Tick(int vow)=>Last=vow;
        public static void Reset()=>Last=-1;
    }
    internal static class VowHud{public static void Install(HarmonyLib.Harmony h){}}
}
