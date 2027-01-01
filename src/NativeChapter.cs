using System;
using System.Collections.Generic;
using System.Threading;
using KingArt.BattleLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Config.OperatorConfigs;
using KingArt.BattleLib.Factions;
using HeroIds=Il2CppSystem.Collections.Generic.List<string>;

namespace BlackTemplars;

// The Kit records lobby slot 9 and publishes its private order templates.
// The mission, HUD, resources and structure system must see real Marines.
// Neither a black paint scheme nor the same captain proves chapter ownership.
internal static class NativeChapter
{
    internal const string Captain="unit_spm_termcptuniq_default",DefaultPaint="blacktemplars";
    private sealed class Choice
    {
        internal readonly BattleSetup.Slot Row;
        internal readonly int Slot,Team;
        internal readonly HeroIds? Original;
        internal readonly HeroIds Native=new();
        internal readonly string? Scheme,Chapter;
        internal readonly string Paint;
        internal readonly bool Selected;
        internal Choice(BattleSetup.Slot row,bool ai)
        {
            Row=row;Slot=(int)row.BattleSlotId;Team=(int)row.ChosenTeam;
            Original=row.ChosenHeroIdentifiers;
            Selected=Original?.Count==1;
            if(Selected)Native.Add(Captain);
            Scheme=row.SetSchemeIdentifier;Chapter=row.SubFactionOverride;
            Paint=ai||Scheme is null or "" or "modkit_blacktemplars_default"?DefaultPaint:Scheme;
        }
        internal bool Matches(BattleSetup.Slot? row)=>row!=null&&(int)row.BattleSlotId==Slot&&
            (int)row.ChosenTeam==Team&&row.ChosenFaction==Faction.SpaceMarine&&
            row.SetSchemeIdentifier==Paint&&row.SubFactionOverride==DefaultPaint&&
            (Selected?row.ChosenHeroIdentifiers is {Count:1} list&&list[0]==Captain:
                (row.ChosenHeroIdentifiers?.Count??0)==0);
        internal void Enter()
        {
            try{
                Row.ChosenHeroIdentifiers=Native;
                Row.SetSchemeIdentifier=Paint;
                Row.SubFactionOverride=DefaultPaint;
                Row.ChosenFaction=Faction.SpaceMarine;
                if(!Matches(Row)||Row.ChosenHeroIdentifiers?.Pointer!=Native.Pointer)
                    throw new InvalidOperationException("Native chapter readback failed.");
            }catch{
                Restore();
                throw;
            }
        }
        internal void Restore()
        {
            if(Row.ChosenHeroIdentifiers?.Pointer!=Native.Pointer)return;
            if(Row.ChosenFaction==Faction.SpaceMarine)Row.ChosenFaction=(Faction)9;
            if(Row.SubFactionOverride==DefaultPaint)Row.SubFactionOverride=Chapter!;
            if(Row.SetSchemeIdentifier==Paint)Row.SetSchemeIdentifier=Scheme!;
            Row.ChosenHeroIdentifiers=Original!;
        }
    }
    private sealed class Ticket
    {
        internal readonly BattleSetup Setup;
        internal readonly Choice Human;
        internal IntPtr World;
        internal Ticket(BattleSetup setup,Choice human){Setup=setup;Human=human;}
    }
    private static Ticket? current;
    private static readonly List<Choice> aiRows=new();
    internal static void Begin(BattleSetup setup,int side)
    {
        if(current!=null||side<=0||!setup.TryGetBattleSlotByID((BattleSlotId)side,out var row)||
           row==null||(int)row.ChosenFaction!=9||row.ChosenHeroIdentifiers?.Count>1||
           row.ChosenHeroIdentifiers is {Count:1} picks&&picks[0]!=Roster.Helbrecht)return;
        var choice=new Choice(row,false);
        choice.Enter();
        Volatile.Write(ref current,new Ticket(setup,choice));
        Plugin.Info($"[BT Native] lobby=9 player={side} battle=SpaceMarine chapter=blacktemplars "+
            $"defaultPaint={choice.Paint==DefaultPaint} commander={(choice.Selected?Captain:"none")}.");
    }
    // An old skirmish setup can contain an AI choice left over from the
    // independent simulation. Never run a human order overlay on that slot.
    internal static void NormalizeAi(BattleSetup setup)
    {
        var config=setup.OperatorsConfig;
        var ops=config?.Operators;
        var rows=setup.Slots;
        if(config==null||ops==null||rows==null||ops.Count is <1 or >32||rows.Count is <1 or >32)return;
        for(int i=0;i<rows.Count;i++){
            var row=rows[i];
            if(row==null||(int)row.ChosenFaction!=9||row.AIType!=AIType.Skirmish||
               (int)row.BattleSlotId<=0||row.ChosenHeroIdentifiers?.Count>1)continue;
            bool bot=false;int count=0;
            for(int j=0;j<ops.Count;j++){
                var op=ops[j];
                if(op==null||op.BattleSlotId!=row.BattleSlotId)continue;
                count++;
                bot=op.Id!=config.LocalPlayerId&&op.TryCast<AIOperatorConfig>() is {AIType:AIType.Skirmish};
            }
            if(!bot||count!=1)continue;
            var choice=new Choice(row,true);
            choice.Enter();
            aiRows.Add(choice);
            Plugin.Info($"[BT Native] legacy AI slot={choice.Slot} uses stock Space Marine rules.");
        }
    }
    internal static int Local(BattleSetup? setup)
    {
        var t=Volatile.Read(ref current);
        if(t==null||setup==null||!t.Human.Matches(t.Human.Row)||
           !setup.TryGetBattleSlotByID((BattleSlotId)t.Human.Slot,out var slot)||!t.Human.Matches(slot))return 0;
        if(setup.Pointer!=t.Setup.Pointer&&!SameSetup(t.Setup,setup))return 0;
        return t.Human.Slot;
    }
    private static bool SameSetup(BattleSetup source,BattleSetup live)
    {
        if(source.ScenarioModes!=live.ScenarioModes||source.Slots==null||live.Slots==null||
           source.Slots.Count!=live.Slots.Count||source.Slots.Count is <1 or >32||
           source.OperatorsConfig?.LocalPlayerId!=live.OperatorsConfig?.LocalPlayerId)return false;
        var a=source.OperatorsConfig?.Operators;var b=live.OperatorsConfig?.Operators;
        if(a==null||b==null||a.Count!=b.Count||a.Count is <1 or >32)return false;
        for(int i=0;i<a.Count;i++){
            if(a[i]==null||b[i]==null||a[i].Id!=b[i].Id||a[i].BattleSlotId!=b[i].BattleSlotId||
               (a[i].TryCast<HumanOperatorConfig>()==null)!=(b[i].TryCast<HumanOperatorConfig>()==null))return false;
        }
        for(int i=0;i<source.Slots.Count;i++){
            var x=source.Slots[i];
            if(x==null||!live.TryGetBattleSlotByID(x.BattleSlotId,out var y)||y==null||
               x.ChosenFaction!=y.ChosenFaction||(int)x.ChosenTeam!=(int)y.ChosenTeam||x.AIType!=y.AIType)return false;
        }
        return true;
    }
    internal static bool Owns(Battle b,BattleSlotId side)
    {
        var t=Volatile.Read(ref current);
        if(t==null||b==null||b.Pointer==IntPtr.Zero||b._isMultiplayerGame||(int)side!=t.Human.Slot)return false;
        var world=Interlocked.CompareExchange(ref t.World,IntPtr.Zero,IntPtr.Zero);
        if(world!=IntPtr.Zero)return world==b.Pointer;
        if(Local(b.BattleSetup)!=t.Human.Slot||Volatile.Read(ref current)!=t)return false;
        world=Interlocked.CompareExchange(ref t.World,b.Pointer,IntPtr.Zero);
        return world==IntPtr.Zero||world==b.Pointer;
    }
    internal static void Reset()
    {
        var t=Interlocked.Exchange(ref current,null);
        try{t?.Human.Restore();}catch(Exception e){Plugin.Warn("[BT Native] slot cleanup: "+e.GetBaseException().Message);}
        foreach(var item in aiRows)
            try{item.Restore();}catch(Exception e){Plugin.Warn("[BT Native] AI cleanup: "+e.GetBaseException().Message);}
        aiRows.Clear();
    }
}
