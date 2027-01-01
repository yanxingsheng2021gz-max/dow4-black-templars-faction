using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using KingArt.BattleLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Config.OperatorConfigs;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Upgrades;
using KingArt.GameLib;

namespace BlackTemplars;

internal static class Session
{
    private sealed class Match
    {
        internal readonly Game Game;
        internal readonly Battle Battle;
        internal readonly int Slot,Hz;
        internal readonly string Hero;
        internal readonly Vows Vows=new();
        internal int Next,Last=-1;
        internal volatile bool Verified;
        internal bool MenuRead,LastWrath,LastCry;
        internal long Heartbeat;
        internal Match(Game game,Battle b,int slot,string hero){
            Game=game;Battle=b;Slot=slot;Hero=hero;Hz=SimulationConversionUtil.SecondsToTicks(1f);
            if(Hz is <1 or >1000)throw new InvalidOperationException("Invalid simulation frequency");
        }
    }
    private static Match? current;
    private static bool replay;
    private static MethodInfo kitSlot=null!;
    private static Match? Live=>Volatile.Read(ref current) is {Verified:true} m?m:null;
    internal static bool Active=>Live!=null;
    internal static bool Pending=>Volatile.Read(ref current)!=null;
    internal static Battle? Battle=>Live?.Battle;
    internal static int Slot=>Live?.Slot??0;
    internal static string Hero=>Live?.Hero??"";
    internal static Vows? Orders=>Live?.Vows;
    internal static bool WrathActive=>Active&&Wrath.Active;
    internal static bool WarCryActive=>Active&&MarshalCry.Active;
    internal static bool Moving=>Live is {} m && Environment.TickCount64-Interlocked.Read(ref m.Heartbeat)<750;
    internal static BattleView? View
    {
        get{
            if(Live is not {} m||m.Game.State!=GameState.LocalPlaying||m.Game.IsMultiplayerGame||
               m.Game._battle?.Pointer!=m.Battle.Pointer||(int)m.Game.LocalPlayerBattleSlotId!=m.Slot)return null;
            var view=m.Game.BattleView;
            return view!=null && !view.GameFinished && view.SystemActorsReady && (int)view.LocalPlayerBattleSlotId==m.Slot?view:null;
        }
    }
    internal static void Install(Harmony h)
    {
        kitSlot=AccessTools.Method(Plugin.Kit.GetType("DoW4.ModKit.Gate.SkirmishSetupGate",true)!,"IsPackFactionSlot");
        static HarmonyMethod Callback(string name)=>new(typeof(Session),name);
        h.Patch(AccessTools.Method(typeof(Game),"StartReplay"),prefix:Callback(nameof(Replay)));
        h.Patch(AccessTools.Method(typeof(Game),"UnloadBattle"),prefix:Callback(nameof(Unload)));
        h.Patch(AccessTools.Method(typeof(Game),"SetupBattle"),prefix:Callback(nameof(BeforeSetup)),postfix:Callback(nameof(Setup)));
        h.Patch(AccessTools.Method(typeof(Battle),"Dispose",Type.EmptyTypes),prefix:Callback(nameof(Dispose)));
        h.Patch(AccessTools.Method(typeof(UpgradeSystem),"Prepare",Type.EmptyTypes),postfix:Callback(nameof(Tick)));
        VowHud.Install(h);
    }
    private static void Replay(){End();replay=true;}
    private static void Unload(){End();replay=false;}
    private static void Dispose(Battle __instance){
        Opening.Dispose(__instance);
        Commissions.Forget(__instance);
        if(current?.Battle.Pointer==__instance.Pointer)End();
    }
    internal static void End()=>Close(false);
    private static void Close(bool duringSetup)
    {
        NativeChapter.Reset();
        NativeProduction.Reset();
        Wrath.Reset();
        MarshalCry.Reset();
        ChapterTech.Reset();
        if(!duringSetup)Commissions.Reset();
        RosterAbilityAudit.Reset();
        Opening.Stop();
        if(Interlocked.Exchange(ref current,null)==null)return;
        try{Combat.Reset();}catch(Exception e){Plugin.Warn("Reset: "+e.Message);}
        Plugin.Info("Local crusade closed.");
    }
    private static bool Ordinary()
    {
        var pc=AppDomain.CurrentDomain.GetAssemblies().SingleOrDefault(a=>a.GetName().Name=="DoW4.Conquest");
        if(pc==null)return true;
        if(pc.GetName().Version?.ToString()!="0.22.5.0")return false;
        Type T(string type)=>pc.GetType("DoW4.Conquest."+type,true)!;
        object? Store(string name)=>AccessTools.Property(T("Store"),name).GetValue(null);
        if(Store("Mirror")!=null || AccessTools.Field(T("CoopLobby"),"Fighting").GetValue(null) is not false ||
           AccessTools.Field(T("Skirmish"),"JoinCoop").GetValue(null) is not false)return false;
        return Store("Current") is not {} c || AccessTools.Field(T("Campaign"),"Battle").GetValue(c)==null;
    }
    private static bool Find(BattleSetup setup,out int slot,out string hero)
    {
        slot=0;hero="";
        var cfg=setup.OperatorsConfig;
        var ops=cfg?.Operators;
        var rows=setup.Slots;
        if(cfg==null || ops==null || rows==null || ops.Count is <1 or >32 || rows.Count is <1 or >32)return false;
        var seen=new HashSet<int>();
        var occupied=new HashSet<int>();
        var bots=new HashSet<int>();
        for(int i=0;i<ops.Count;i++){
            var op=ops[i];
            if(op==null||!seen.Add(op.Id)||((int)op.BattleSlotId>0&&!occupied.Add((int)op.BattleSlotId)))return false;
            if(op.TryCast<HumanOperatorConfig>()==null){
                if(op.Id==cfg.LocalPlayerId)return false;
                if((int)op.BattleSlotId>0&&op.TryCast<AIOperatorConfig>() is {AIType:AIType.Skirmish})
                    bots.Add((int)op.BattleSlotId);
                continue;
            }
            if(op.Id!=cfg.LocalPlayerId||slot!=0||(int)op.BattleSlotId<=0)return false;
            slot=(int)op.BattleSlotId;
        }
        if(slot<=0)return false;
        bool found=false;
        for(int i=0;i<rows.Count;i++){
            var row=rows[i];
            if(row==null)return false;
            if((int)row.BattleSlotId!=slot){
                if((int)row.ChosenFaction==9&&(!bots.Remove((int)row.BattleSlotId)||row.AIType!=AIType.Skirmish))return false;
                continue;
            }
            if(found||(int)row.ChosenFaction!=9||row.AIType is not (AIType.None or AIType.Skirmish))return false;
            var picked=row.ChosenHeroIdentifiers;
            if(picked?.Count>1)return false;
            hero=picked?.Count==1?picked[0]:"";
            if(!Eligibility.Commander(hero))return false;
            found=true;
        }
        return found;
    }
    internal static string OfficerFor(BattleSetup? setup)=>NativeChapter.Local(setup)>0?Roster.Helbrecht:"";

    // Keep the private lobby selection in the Kit's declaration record. Only
    // translate the match copy, before the native systems choose their rules.
    private static void BeforeSetup(ScenarioConfig __1,BattleSetup __4,bool __5,bool __6,int __8)
    {
        Close(true);
        try{
            if(__8>0||__5||__6||replay||!Admission.Registered||__1==null||__4==null||
               !Eligibility.Offline((int)__4.ScenarioModes,(int)__1.ScenarioType,__5,__6,replay,__1.MissionType==MissionType.TheLastStand)||
               !Ordinary())return;
            bool local=Find(__4,out int slot,out _);
            NativeChapter.NormalizeAi(__4);
            if(local)NativeChapter.Begin(__4,slot);
        }catch(Exception e){
            NativeChapter.Reset();
            Plugin.Warn("[BT Native] setup stopped: "+e.GetBaseException().Message);
        }
    }

    private static void Setup(Game __instance,ScenarioConfig __1,BattleSetup __4,bool __5,bool __6,int __8)
    {
        try{
            var b=__instance._battle;
            if(__8>0||!Admission.Registered||b==null||__1==null||__4==null||b.BattleSetup==null||
               !Eligibility.Offline((int)__4.ScenarioModes,(int)__1.ScenarioType,__5||b._isMultiplayerGame||__instance._isMultiplayerGame,
                  __6||__instance._isLoadedGame,replay,__1.MissionType==MissionType.TheLastStand)||!Ordinary())return;
            int slot=NativeChapter.Local(__4);
            if(slot<=0||NativeChapter.Local(b.BattleSetup)!=slot||
               !NativeChapter.Owns(b,(BattleSlotId)slot))return;
            Volatile.Write(ref current,new Match(__instance,b,slot,Roster.Helbrecht));
            Opening.Begin(b);
            Plugin.Info($"Local setup slot={slot}, commander={Roster.Helbrecht}; native Space Marine base and unmodified starting squad.");
        }catch(Exception e){Plugin.Warn("Local setup not confirmed: "+e.GetBaseException().Message);}
        finally{
            if(!Pending){NativeChapter.Reset();NativeProduction.Reset();Commissions.Reset();}
        }
    }
    private static void Tick(UpgradeSystem __instance)
    {
        Opening.Tick(__instance);
        var m=Volatile.Read(ref current);
        if(m==null)return;
        try{
            var b=m.Battle;
            if(b._upgradeSystem?.Pointer!=__instance.Pointer)return;
            int tick=b.CurrentTick;
            if(tick<m.Last||b._isMultiplayerGame){End();return;}
            var participants=b._battleParticipantSystem;
            if(participants==null||(int)participants.LocalBattleSlotId<=0){
                if(m.Verified||tick>m.Hz*15)End();
                return;
            }
            if((int)participants.LocalBattleSlotId!=m.Slot||!NativeChapter.Owns(b,participants.LocalBattleSlotId)||
               participants.GetFaction(participants.LocalBattleSlotId)!=Faction.SpaceMarine){End();return;}
            if(m.Last==tick)return;
            m.Last=tick;
            if(!m.Verified){
                if(!Roster.Ready||!UnitSimulationData.TryGetEntry(Roster.Crusaders,out var u)||u==null||
                   u.Faction!=Faction.SpaceMarine||
                  kitSlot.Invoke(null,new object?[]{participants.LocalBattleSlotId,(Faction)9,null}) is not true){
                    if(tick>m.Hz*15){Plugin.Warn("Private units or ModKit slot did not publish.");End();}
                    return;
                }
                m.Verified=true;
                Plugin.Info($"[BT Native] active lobby=9 battle=SpaceMarine player={m.Slot} hz={m.Hz}; chapter and stock systems bound.");
            }
            Interlocked.Exchange(ref m.Heartbeat,Environment.TickCount64);
            if(!m.MenuRead && tick>=m.Hz*2){
                m.MenuRead=true;
                NativeReadback.Inspect(b,participants.LocalBattleSlotId);
            }
            Wrath.Tick(b,participants.LocalBattleSlotId,m.Hz,tick);
            MarshalCry.Observe(b,participants.LocalBattleSlotId,m.Hz,tick);
            ChapterTech.Observe(b,participants.LocalBattleSlotId,m.Hz,tick);
            Commissions.Observe(b);
            RosterAbilityAudit.Observe(b,m.Slot,m.Hz,tick);
            bool changed=m.Vows.Step(tick,m.Hz);
            if(changed)Plugin.Info("Vow "+m.Vows.Active+" at tick "+tick);
            if(!changed && m.LastWrath==Wrath.Active && m.LastCry==MarshalCry.Active && tick<m.Next)return;
            m.LastWrath=Wrath.Active;
            m.LastCry=MarshalCry.Active;
            m.Next=tick+Math.Max(1,m.Hz/3);
            Combat.Tick(m.Vows.Active);
        }catch(Exception e){Plugin.Warn("Simulation suspended: "+e.GetBaseException());End();}
    }
}
