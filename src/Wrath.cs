using System;
using System.Threading;
using HarmonyLib;
using KingArt.Audio;
using Executed=KingArt.BattleLib.Messages.Public.RelayMessage<KingArt.BattleLib.Messages.Public.StratagemExecutedMessage>;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using KingArt.BattleLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Control.Actions;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Data.Actions;
using KingArt.BattleLib.Entities;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Messages.Public;
using KingArt.BattleLib.Resources;
using KingArt.BattleLib.Stratagem;
using Skill=KingArt.BattleLib.Stratagem.Stratagem;
using Lock=KingArt.BattleLib.Actors.Stratagem.StratagemActor.StratagemLockStatus;
using Prices=Il2CppSystem.Collections.Generic.List<KingArt.BattleLib.Resources.ResourceCost>;
using Steps=Il2CppSystem.Collections.Generic.List<KingArt.BattleLib.Data.StratagemStepSimulationData>;
using Sequences=Il2CppSystem.Collections.Generic.List<KingArt.BattleLib.Data.StratagemSequenceSimulationData>;

namespace BlackTemplars;

// Stock F2 is still responsible for the input, resource transaction and timer.
// The local instance has a detached sequence with no teleport or spawn actions.
internal static class Wrath
{
    private const string Key="strat_spm_reinforce_terminator",Captain="unit_spm_termcptuniq_default";
    private const int Cost=2,Duration=18,Cooldown=75;
    private static volatile bool installed,failed,active;
    private static Binding? current,deferred;
    internal static bool Bound=>Volatile.Read(ref current)!=null;
    internal static bool Active=>active && Bound;
    internal static int Caster=>active ? Volatile.Read(ref current)?.Caster??0 : 0;
    internal static float Remaining{
        get{
            var x=Volatile.Read(ref current);
            if(!active||x==null)return 0;
            return Math.Clamp((Interlocked.Read(ref x.Until)-Volatile.Read(ref x.ObservedTick))/(float)x.Hz,0,Duration);
        }
    }
    internal static bool Owns(StratagemId id)=>id!=StratagemId.Invalid && Volatile.Read(ref current)?.Id==id;

    internal static void Install(Harmony h)
    {
        try{
            var method=AccessTools.DeclaredMethod(typeof(TriggerStratagemAction),"Execute",Type.EmptyTypes);
            if(method==null || method.ReturnType!=typeof(void))throw new MissingMethodException("Native strategy execution");
            h.Patch(method,prefix:new HarmonyMethod(typeof(Wrath),nameof(Before)){priority=Priority.Last},
                postfix:new HarmonyMethod(typeof(Wrath),nameof(After)){priority=Priority.Last});
            installed=true;
        }catch(Exception e){installed=false;Plugin.Warn("[BT Wrath] Native F2 retained: "+e.GetBaseException().Message);return;}
        try{
            var voice=AccessTools.DeclaredMethod(typeof(ShoutTriggerListener),nameof(ShoutTriggerListener.StratagemExecuted),new[]{typeof(Executed)});
            if(voice==null||voice.ReturnType!=typeof(void))throw new MissingMethodException("Stratagem voice event");
            h.Patch(voice,prefix:new HarmonyMethod(typeof(Wrath),nameof(Voice)){priority=Priority.Last});
        }catch(Exception e){Plugin.Warn("[BT Voice] Native voice retained: "+e.GetBaseException().Message);}
    }

    // Audio may receive the execution message inside the original Execute or
    // shortly after its receipt. Request VO only; never order the ability.
    private static bool Voice(ShoutTriggerListener __instance,Executed __0)
    {
        try{
            var msg=__0?.RelayedMessage;
            if(msg==null||msg.Identifier is not (Key or "termcptuniq")||__instance==null)return true;
            var x=Volatile.Read(ref current);
            if(x==null||x.Side!=msg.BattleSlotId||!Session.Active||Session.Slot!=(int)x.Side||
               Session.Hero!=Roster.Helbrecht||Session.Battle?.Pointer!=x.Battle.Pointer)return true;
            var pending=Volatile.Read(ref x.Pending);
            int caster=pending?.Caster??(active?x.Caster:0);
            long start=pending?.Tick??(Interlocked.Read(ref x.Until)-Duration*x.Hz);
            long age=Volatile.Read(ref x.ObservedTick)-start;
            if(caster<=0||age< -1||age>3*x.Hz)return true;
            var db=__instance._shoutDatabase;
            var director=__instance._shoutDirector;
            if(db==null||director==null)return true;
            // Strategy execution does not start an ability. Resolve the actual
            // captain's assigned voice item rather than querying active orders.
            const string shout="action_use_battlecry_call";
            if(!db.TryGetUnitShoutAssignment(caster,out var bank)||bank==null||
               !db.TryGetShoutItem(shout,caster,bank,out var voice,true)||voice==null){
                Plugin.Warn("[BT Voice] No captain battle cry assignment; suppress teleport line.");
                return false;
            }
            var request=new ShoutDatabase.Result(shout,voice,caster,ShoutDatabase.Result.Flags.InterruptShouts,
                ShoutCallInfo.ShoutCallType.NoCall,"abi_spm_termcptuniq_battlecry");
            bool accepted=director.RequestPlayEntityShout(request);
            Plugin.Info($"[BT Voice] slot={(int)x.Side} caster={caster} {shout} directorAccepted={accepted}");
            return false;
        }catch(Exception e){Plugin.Warn("[BT Voice] Original voice retained: "+e.GetBaseException().Message);return true;}
    }

    internal static void Reset()
    {
        active=false;
        var old=Interlocked.Exchange(ref current,null);
        var pending=Interlocked.Exchange(ref deferred,null);
        failed=false;
        if(old!=null)Restore(old);
        if(pending!=null)Restore(pending);
    }

    private sealed class Binding
    {
        internal readonly Battle Battle;
        internal readonly BattleSlotId Side;
        internal readonly Skill Skill;
        internal readonly StratagemId Id;
        internal readonly int Hz,Thread=Environment.CurrentManagedThreadId;
        internal readonly StratagemSimulationData Stock,Copy;
        internal readonly Prices Original,Bill;
        internal readonly Il2CppSystem.Collections.Generic.List<int> Units=new();
        internal long Until,Ready;
        internal int Caster,ObservedTick;
        internal Receipt? Pending;
        internal Binding(Battle b,BattleSlotId side,int hz,Skill skill,StratagemSimulationData stock,
                         StratagemSimulationData copy,Prices original,Prices bill)
        {
            Battle=b;Side=side;Hz=hz;Skill=skill;Id=skill.StratagemId;
            Stock=stock;Copy=copy;Original=original;Bill=bill;
        }

        internal bool SameSkill()=>Thread==Environment.CurrentManagedThreadId &&
            Battle.Instance?.Pointer==Battle.Pointer &&
            Battle._stratagemSystem?.TryGetStratagemForIdentifier(Side,Key,out var s)==true &&
            s?.Pointer==Skill.Pointer && s.StratagemId==Id && s.BattleSlotId==Side && s.Identifier==Key;

        internal bool Intact()=>SameSkill() && Skill.Data?.Pointer==Copy.Pointer &&
            Skill.ResourceCosts?.Pointer==Bill.Pointer && Price(Bill,Cost) &&
            Skill.Cooldown==Cooldown && Copy.Cooldown==Cooldown && Skill.BaseCommandPointsCost==Cost &&
            Skill.GetCommandPointsCost()==Cost && Skill.TargetType==StratagemTargetType.None &&
            Copy.ConnectedHeroIdentifier==Captain && Copy.Sequences?.Count==1 &&
            Copy.Sequences[0]?.Steps is {Count:1} steps && steps[0]?.Actions?.Length==0 &&
            Skill.GetSteps(0) is {Count:1} running && running[0]?.Pointer==steps[0].Pointer;

        internal int Marshal()
        {
            var units=Battle._unitSystem;
            var heroes=Battle._heroSystem;
            var combat=Battle._combatSystem;
            if(units==null || heroes==null || combat==null)return 0;
            Units.Clear();
            units.GetAllUnitEntityIds(Units);
            if(Units.Count is <1 or >8192)return 0;
            int found=0;
            for(int i=0;i<Units.Count;i++){
                int id=Units[i];
                if(id<=0 || !units.TryGetUnit(id,out Unit u) || u==null || u.EntityId!=id ||
                   u.BattleSlotId!=Side || u.Identifier!=Captain || !u.IsActive || u.SyncIsInReserve ||
                   u.IsMarkedForDelayedDeath || u.Data==null || u.Data.Identifier!=Captain ||
                   u.Data.Faction!=Faction.SpaceMarine || !u.Data.IsHeroUnit ||
                   heroes.IsDownedHero(id,out _,out _) || !combat.TryGetDamageModel(u.DamageModelId,out var dm) ||
                   dm==null || dm.EntityId!=id || dm.BattleSlotId!=Side || !(dm.CurrentHealth>0))continue;
                if(found!=0)return 0;
                found=id;
            }
            return found;
        }
    }

    private sealed record Receipt(Binding Owner,int Tick,int Caster,float Before)
    {
        internal bool Paid;
    }

    private static bool Local(Battle b,BattleSlotId side)=>Session.Active && Session.Hero==Roster.Helbrecht &&
        Session.Battle?.Pointer==b.Pointer && Battle.Instance?.Pointer==b.Pointer && !b._isMultiplayerGame &&
        (int)side>0 && Session.Slot==(int)side && NativeChapter.Owns(b,side) &&
        b._battleParticipantSystem?.LocalBattleSlotId==side &&
        b._battleParticipantSystem.GetFaction(side)==Faction.SpaceMarine &&
        b._battleParticipantSystem.GetBattleSlotById(side) is {StratagemsEnabled:true} slot &&
        slot.ChosenHeroIdentifiers is {Count:1} picked && picked[0]==Captain &&
        b._resourceSystem?.StratagemsEnabledForBattleSlot(side)==true;

    internal static void Tick(Battle b,BattleSlotId side,int hz,int tick)
    {
        if(!installed || hz is <1 or >240 || tick<0)return;
        try{
            if(failed){
                if(deferred is {} old && old.Battle.Pointer==b.Pointer && old.SameSkill() &&
                   old.Skill.State!=StratagemState.Executing){deferred=null;Restore(old);}
                return;
            }
            var x=Volatile.Read(ref current);
            if(!Local(b,side)){
                if(x!=null)Stop("local receipt lost");
                return;
            }
            if(x==null){
                if(tick<5L*hz)Bind(b,side,hz);
                return;
            }
            if(b.Pointer!=x.Battle.Pointer || side!=x.Side || hz!=x.Hz || !x.Intact()){
                Stop("local strategy changed");return;
            }
            Volatile.Write(ref x.ObservedTick,tick);
            if(x.Pending!=null)Confirm(x.Pending,tick);
            if(active && (tick>=x.Until || x.Skill.Status!=Lock.Visible || x.Marshal()!=x.Caster)){
                active=false;
                Plugin.Info("[BT Wrath] end tick="+tick);
            }
        }catch(Exception e){Stop(e.GetBaseException().Message);}
    }

    private static bool Price(Prices p,int cp)=>p!=null && p.Count==1 &&
        p[0].TypeOfResource==ResourceType.CommandPoints && p[0].Amount==cp;

    private static T Fork<T>(T source) where T:Il2CppSystem.Object
    {
        var result=source.MemberwiseClone()?.TryCast<T>();
        if(result==null || result.Pointer==IntPtr.Zero || result.Pointer==source.Pointer)
            throw new InvalidOperationException("Private strategy clone refused");
        return result;
    }

    private static void Bind(Battle b,BattleSlotId side,int hz)
    {
        var system=b._stratagemSystem;
        if(system==null || !system.TryGetStratagemForIdentifier(side,Key,out var s) || s==null ||
           s.StratagemId==StratagemId.Invalid || s.BattleSlotId!=side || s.Identifier!=Key ||
           s.Status!=Lock.Visible || s.State!=StratagemState.ReadyToExecute || s.CurrentCooldown!=0)return;
        if(!StratagemSimulationData.TryGetEntry(Key,out var stock) || stock==null || stock.Pointer==IntPtr.Zero ||
           stock.Pointer!=s.Data?.Pointer || stock.Identifier!=Key || stock.ConnectedHeroIdentifier!=Captain ||
           stock.Type!=StratagemType.Hero || stock.TargetType!=StratagemTargetType.Free ||
           stock.InputType!=StratagemInputType.Regular || stock.MultiSequenceExecution ||
           stock.RunSequencesInParallel || stock.CampaignHeroOverride || stock.Delay!=0 ||
           stock.CommandPointsCost!=8 || stock.Cooldown!=240 || s.Cooldown!=240 ||
           s.GetCommandPointsCost()!=8 || !Price(s.ResourceCosts,8) ||
           stock.Sequences?.Count!=1 || stock.Sequences[0]?.Steps is not {Count:2} steps ||
           steps[0]?.StepDelay!=0 || steps[0].Actions?.Length!=1 ||
           steps[0].Actions[0]?.TryCast<PlayVfxEffectActionConfigSimulationData>()==null ||
           steps[1]?.Actions?.Length!=1 || Math.Abs(steps[1].StepDelay-.2f)>.001f ||
           steps[1].Actions[0]?.TryCast<SpawnUnitActionConfigSimulationData>() is not {} spawn ||
           spawn.UnitIdentifier!="unit_spm_terminator_stormbolter_default" ||
           spawn.SpawnedSource!=EntitySpawnedSource.Stratagem ||
           b._resourceSystem.IsResourceIgnored(side,ResourceType.CommandPoints)){
            Stop("not the standard 8 CP / 240s captain F2");return;
        }
        var copy=Fork(stock);
        var sequence=Fork(stock.Sequences[0]);
        var step=Fork(steps[0]);
        step.Actions=new Il2CppReferenceArray<AbstractActionConfigData>(0);
        sequence.Steps=new Steps();
        sequence.Steps.Add(step);
        copy.Sequences=new Sequences();
        copy.Sequences.Add(sequence);
        copy.TargetType=StratagemTargetType.None;
        copy._commandPointsCost=Cost;
        copy._cooldown=Cooldown;
        var bill=new Prices();
        bill.Add(new ResourceCost(ResourceType.CommandPoints,Cost));
        var x=new Binding(b,side,hz,s,stock,copy,s.ResourceCosts,bill);
        if(!x.SameSkill() || !Local(b,side) || s.Data?.Pointer!=stock.Pointer ||
           x.Original.Pointer==bill.Pointer || !Price(bill,Cost) || !Price(x.Original,8) ||
           steps.Count!=2 || steps[0].Actions?.Length!=1 || steps[1].Actions[0].Pointer!=spawn.Pointer ||
           copy.CommandPointsCost!=Cost || copy.Cooldown!=Cooldown || copy.Sequences.Count!=1 ||
           copy.Sequences[0].Steps.Count!=1 || copy.Sequences[0].Steps[0].Actions.Length!=0){
            Stop("copy verification failed");return;
        }
        bool ok=false;
        try{
            s._data=copy;
            s.ResourceCosts=bill;
            s.Cooldown=Cooldown;
            ok=x.Intact() && stock.CommandPointsCost==8 && stock.Cooldown==240 && Price(x.Original,8);
        }finally{if(!ok)Restore(x);}
        if(!ok){Stop("local readback failed");return;}
        Volatile.Write(ref current,x);
        Plugin.Info($"[BT Wrath] slot={(int)side} F2 verified; 2 CP, 75s cooldown, 18s, native payment.");
    }

    private static bool Before(TriggerStratagemAction __instance,out Receipt? __state)
    {
        __state=null;
        var x=Volatile.Read(ref current);
        if(x==null || __instance==null || __instance._battleSlotId!=x.Side || __instance._identifier!=Key)return true;
        try{
            var b=x.Battle;
            if(!Local(b,x.Side) || !x.Intact()){Stop("identity changed before order");return false;}
            if(__instance._forceTrigger || __instance._withoutDelay || x.Pending!=null || active ||
               b.CurrentTick<x.Ready || x.Skill.State!=StratagemState.ReadyToExecute ||
               x.Skill.Status!=Lock.Visible || x.Skill.CurrentCooldown!=0 ||
               b._resourceSystem.IsResourceIgnored(x.Side,ResourceType.CommandPoints) ||
               !b._stratagemSystem.CanExecuteStratagem(x.Id))return false;
            int caster=x.Marshal();
            float cp=b._resourceSystem.GetResource(x.Side,ResourceType.CommandPoints);
            if(caster<=0 || !float.IsFinite(cp) || cp<Cost)return false;
            x.Pending=__state=new Receipt(x,b.CurrentTick,caster,cp);
            return true;
        }catch(Exception e){Stop(e.GetBaseException().Message);return false;}
    }

    private static void After(Receipt? __state)
    {
        if(__state==null || Volatile.Read(ref current)!=__state.Owner)return;
        try{Confirm(__state,__state.Owner.Battle.CurrentTick);}
        catch(Exception e){Stop(e.GetBaseException().Message);}
    }

    private static void Confirm(Receipt p,int tick)
    {
        var x=p.Owner;
        if(!ReferenceEquals(x.Pending,p))return;
        if(tick<p.Tick || tick-p.Tick>3 || !Local(x.Battle,x.Side) || !x.Intact()){
            Stop("unconfirmed transaction");return;
        }
        if(!p.Paid){
            float spent=p.Before-x.Battle._resourceSystem.GetResource(x.Side,ResourceType.CommandPoints);
            if(Math.Abs(spent-Cost)<.001f)p.Paid=true;
            else if(spent!=0){Stop("unexpected native debit");return;}
        }
        if(!p.Paid || x.Skill.State!=StratagemState.Cooldown ||
           x.Skill.CurrentCooldown is not (>0 and <=Cooldown))return;
        x.Pending=null;
        x.Ready=p.Tick+(long)Cooldown*x.Hz;
        x.Until=p.Tick+(long)Duration*x.Hz;
        x.Caster=p.Caster;
        active=x.Skill.Status==Lock.Visible && x.Marshal()==p.Caster;
        Plugin.Info($"[BT Wrath] paid=2 tick={p.Tick} until={x.Until} ready={x.Ready} caster={x.Caster} active={active}");
    }

    private static void Stop(string reason)
    {
        failed=true;active=false;
        var x=Interlocked.Exchange(ref current,null);
        if(x!=null){
            // Never give an in-flight private sequence its stock spawn step.
            deferred=x;
            if(Restore(x))deferred=null;
        }
        Plugin.Warn("[BT Wrath] disabled; "+reason);
    }

    private static bool Restore(Binding x)
    {
        try{
            if(!x.SameSkill())return true;
            if(x.Skill.State==StratagemState.Executing)return false;
            if(x.Skill.ResourceCosts?.Pointer==x.Bill.Pointer)x.Skill.ResourceCosts=x.Original;
            if(x.Skill.Data?.Pointer==x.Copy.Pointer){
                if(x.Skill.Cooldown==Cooldown)x.Skill.Cooldown=x.Stock.Cooldown;
                x.Skill._data=x.Stock;
            }
            return true;
        }catch(Exception e){Plugin.Warn("[BT Wrath] restore not verified: "+e.GetBaseException().Message);}
        return false;
    }
}
