using System;
using KingArt.BattleLib;
using KingArt.BattleLib.Abilities;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Entities;
using KingArt.BattleLib.Factions;

namespace BlackTemplars;

public static class CryCases
{
    public static int Run(){
        int count=0;
        const string cry="abi_spm_termcptuniq_battlecry";
        foreach(int hz in new[]{16,30,60}){
            var b=Session.Battle=new Battle();
            Session.Slot=1;Session.Active=true;Session.Hero=Roster.Helbrecht;
            var unit=b._unitSystem.Map[11]=new Unit{Identifier=NativeChapter.Captain,
                Data=new UnitSimulationData{Identifier=NativeChapter.Captain,IsHeroUnit=true}};
            var power=b._abilitySystem.Records[cry]=new Ability{Identifier=cry};
            AbstractAbilitySimulationData.Table[cry]=new AbstractAbilitySimulationData{Identifier=cry};
            void Step(int tick,bool want){
                MarshalCry.Observe(b,BattleSlotId.Local,hz,tick);
                if(MarshalCry.Active!=want)throw new Exception("war cry state "+hz+"/"+tick+" "+power.State);
                count++;
            }
            MarshalCry.Reset();
            Step(0,false);
            power.State="Pending";Step(hz,false);
            power.State="ReadyToExecute";Step(2*hz,false);
            power.State="Executing";
            for(int i=3*hz;i<11*hz;i++)Step(i,true);
            Step(11*hz,false);
            Step(12*hz,false);
            power.State="Cooldown";Step(15*hz,false);
            power.State="ReadyToExecute";Step(34*hz,false);
            power.State="Executing";Step(35*hz,true);
            b._heroSystem.Down=true;Step(36*hz,false);
            b._heroSystem.Down=false;Step(37*hz,false);
            foreach(Action reject in new Action[]{
                ()=>Session.Active=false,()=>Session.Hero=Roster.Grimaldus,()=>NativeChapter.Confirmed=false,
                ()=>b._isMultiplayerGame=true,()=>unit.SyncIsInReserve=true,()=>unit.IsMarkedForDelayedDeath=true,
                ()=>unit.Data.IsHeroUnit=false,()=>unit.BattleSlotId=BattleSlotId.Other,()=>power.OwnerEntityId=19,
                ()=>b._battleParticipantSystem.Faction=(Faction)9,()=>b._unitSystem.Fail=true,
                ()=>b._battleParticipantSystem.LocalBattleSlotId=BattleSlotId.Other}){
                MarshalCry.Reset();reject();Step(0,false);
                Session.Active=NativeChapter.Confirmed=unit.Data.IsHeroUnit=true;Session.Hero=Roster.Helbrecht;
                b._isMultiplayerGame=unit.SyncIsInReserve=unit.IsMarkedForDelayedDeath=b._unitSystem.Fail=false;
                b._battleParticipantSystem.Faction=Faction.SpaceMarine;power.OwnerEntityId=11;
                unit.BattleSlotId=b._battleParticipantSystem.LocalBattleSlotId=BattleSlotId.Local;
            }
            MarshalCry.Reset();
        }
        return count;
    }
}
