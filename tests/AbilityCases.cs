#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using KingArt.BattleLib;
using KingArt.BattleLib.Abilities;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Data.Actions;
using KingArt.BattleLib.Data.EntityOrders;
using KingArt.BattleLib.Entities;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Upgrades;
using KingArt.Data;

namespace BlackTemplars;

public static class AbilityCases
{
    private static int count;
    private static void Check(bool valid,string why)
    {
        if(!valid)throw new InvalidOperationException(why);
        count++;
    }
    private static string[] Keys(JsonElement row,string field)=>row.GetProperty(field).EnumerateArray().Select(x=>x.GetString()).ToArray();
    private static void Case(Commission c,JsonElement row)
    {
        Plugin.Logs.Clear();Plugin.Warnings.Clear();
        RosterAbilityAudit.Reset();
        Session.Hero=Roster.Helbrecht;
        string donor=Roster.Donor(c.Officer);
        Check(donor==row.GetProperty("donor").GetString(),"template");
        if(c.Officer==Triad.Castellan){Castellan(c,row,donor);return;}
        var active=Keys(row,"activeCandidates");
        var upgrades=new Dictionary<string,UpgradeData>();
        var actor=new Unit{Identifier=c.Id};
        var b=Session.Battle=new Battle();
        b._unitSystem.Map.Add(actor.EntityId,actor);
        foreach(var pair in row.GetProperty("abilities").EnumerateObject()){
            var skill=new AbstractAbilitySimulationData{Identifier=pair.Name,
                Execution=pair.Value.GetProperty("mode").GetString()=="active"?AbilityExecution.Active:AbilityExecution.Passive,
                ExecutionConditions=new Native[pair.Value.GetProperty("conditions").GetArrayLength()]};
            AbstractAbilitySimulationData.Table[pair.Name]=skill;
            b._abilitySystem.Records[pair.Name]=new Ability{Identifier=pair.Name};
        }
        foreach(var pair in row.GetProperty("grants").EnumerateObject()){
            var a=upgrades[pair.Name]=new UpgradeData{Identifier=pair.Name};
            var sim=UpgradeSimulationData.Table[pair.Name]=a.SimulationData;
            sim.Identifier=pair.Name;
            var effects=new List<Native>();
            foreach(var grant in pair.Value.EnumerateArray()){
                string name=grant.GetString();
                var author=new AbilityData{Identifier=name,Linked=AbstractAbilitySimulationData.Table[name]};
                author.ExecutionConditions.AddRange(AbstractAbilitySimulationData.Table[name].ExecutionConditions);
                if(name.EndsWith("_aoc_onhit_new"))author.RegisterOnMessageActions.Add(new OnHeroMeleeDamageTriggeredActionData());
                a.UpgradeEffects.Add(new AssignAbilityActionConfigData{Ability=author});
                effects.Add(new AssignAbilityActionConfigSimulationData{AbilityIdentifier=name});
            }
            sim.UpgradeEffects=effects.ToArray();
        }
        UnitData Card(bool hero){
            var card=new UnitData{Identifier=hero?donor:c.Id};
            card.SimulationData.Identifier=card.Identifier;
            card.SimulationData.IsHeroUnit=hero;
            card.SimulationData.Faction=Faction.SpaceMarine;
            foreach(string tag in Keys(row,"tags"))card.SpawnlordTags.Add(new Tag{
                ClassRef="KingArt.BattleLib.Public."+(tag=="Hero_Any"?"SpawnlordTag+":"CrusadeTag+")+tag+", KingArt.BattleLib.Public"});
            var gear=new UpgradeSlotsData();
            var ui=new UIEntityData();
            card.UnitySystemData.AddRange(new Native[]{gear,ui});
            card.SimulationData.SystemData.AddRange(new Native[]{gear.SimulationData,ui.SimulationData});
            foreach(var s in row.GetProperty("slots").EnumerateArray()){
                string preset=s.GetProperty("default").GetString();
                var slot=new Slot{SlotTag=s.GetProperty("tag").GetString(),SlotType=s.GetProperty("type").GetInt32(),
                    PreInstalledUpgradeData=preset==null?null:upgrades[preset]};
                var sim=new SlotData{SlotTag=slot.SlotTag,SlotType=slot.SlotType,PreInstalledUpgradeIdentifier=preset};
                gear.SimulationData.UpgradeSlots[gear.UpgradeSlots.Count]=sim;
                gear.UpgradeSlots.Add(slot);
                foreach(var key in Keys(s,"options")){
                    slot.AvailableUpgradeOptions.Add(new Choice{Upgrade=upgrades[key]});
                    sim.AvailableUpgradeOptions.Add(new Option{UpgradeDataIdentifier=key});
                }
            }
            ui.SimulationData.AttachAbilityIdentifier=row.GetProperty("attachment").GetString();
            foreach(var command in Keys(row,"orders")){
                var grid=new Grid();
                grid.Orders.Add(null);
                grid.Orders.Add(new ExecuteAbilityOrderSimulationData{SimulationAbilityData=AbstractAbilitySimulationData.Table[command]});
                ui.SimulationData.CommandGridElements.Add(grid);
            }
            ui.SimulationData.CommandGridElements.Add(null);
            return card;
        }
        var source=UnitData.Table[donor]=Card(true);
        var good=Card(false);
        actor.Data=good.SimulationData;
        void Inspect(UnitData card)=>RosterAbilityAudit.Inspect(c,card.SimulationData,card);
        Inspect(good);
        Check(Plugin.Warnings.Count==0&&Plugin.Logs[0].Contains("unique=11")&&Plugin.Logs[0].Contains("grants=9"),"paired data");
        Check(active.All(s=>Plugin.Logs[0].Contains(s))&&Plugin.Logs[0].Contains("not a live ability check"),"active vs passive");
        Check(Plugin.Logs[0].Contains("aoc_onhit_new")==(c.Officer==Triad.Marshal),"hero listener");
        Check(Plugin.Logs.Count==1,"single diagnostic");
        var wrong=Card(false);wrong.UnitySystemData=source.UnitySystemData;
        Inspect(wrong);
        Inspect(source);
        wrong=Card(false);wrong.SimulationData.IsHeroUnit=true;Inspect(wrong);
        wrong=Card(false);wrong.UnitySystemData[0]=source.UnitySystemData[0];Inspect(wrong);
        wrong=Card(false);((UpgradeSlotsData)wrong.UnitySystemData[0]).SimulationData.UpgradeSlots[1].PreInstalledUpgradeIdentifier="missing";
        Inspect(wrong);
        wrong=Card(false);((UIEntityData)wrong.UnitySystemData[1]).SimulationData.CommandGridElements.Clear();Inspect(wrong);
        Check(Plugin.Warnings.Count==6 && source.SimulationData.IsHeroUnit && good.SpawnlordTags.Count==source.SpawnlordTags.Count,
            "reject aliases and mismatches without corrupting data");
        wrong=Card(false);wrong.SimulationData.SystemData.RemoveAt(1);Inspect(wrong);
        wrong=Card(false);wrong.UnitySystemData.Add(new UIEntityData());Inspect(wrong);
        wrong=Card(false);wrong.UnitySystemData.Add(new UpgradeSlotsData());Inspect(wrong);
        Check(Plugin.Warnings.Count==9,"unpaired or duplicate native components");
        Plugin.Warnings.Clear();wrong=Card(false);
        ((UpgradeSlotsData)wrong.UnitySystemData[0]).SimulationData.UpgradeSlots.First(s=>s.AvailableUpgradeOptions.Count>0).AvailableUpgradeOptions[0]=null;
        Inspect(wrong);
        Check(Plugin.Warnings.Single().Contains("missing upgrade option slot="),"locate missing slot data");
        Plugin.Warnings.Clear();wrong=Card(false);
        ((UIEntityData)wrong.UnitySystemData[1]).SimulationData.CommandGridElements[0]=null;
        Inspect(wrong);
        Check(Plugin.Warnings.Single().Contains("orders=1"),"missing required order still reported");
        // Corrupt every distinct preset/option and each grant in the isolated fixture.
        foreach(string key in upgrades.Keys){
            wrong=Card(false);
            foreach(var native in ((UpgradeSlotsData)wrong.UnitySystemData[0]).SimulationData.UpgradeSlots){
                if(native.PreInstalledUpgradeIdentifier==key)native.PreInstalledUpgradeIdentifier="bad";
                foreach(var opt in native.AvailableUpgradeOptions)
                    if(opt.UpgradeDataIdentifier==key)opt.UpgradeDataIdentifier="bad";
            }
            Plugin.Warnings.Clear();Inspect(wrong);
            Check(Plugin.Warnings.Count==1 && Plugin.Warnings[0].Contains("upgrade mismatch"),"bad upgrade ignored "+key);
        }
        foreach(var upgrade in upgrades.Values)
            foreach(var grant in upgrade.SimulationData.UpgradeEffects.OfType<AssignAbilityActionConfigSimulationData>()){
                string key=grant.AbilityIdentifier;
                var skill=AbstractAbilitySimulationData.Table[key];
                var author=upgrade.UpgradeEffects.OfType<AssignAbilityActionConfigData>().Single(e=>e.Ability.Identifier==key).Ability;
                AbstractAbilitySimulationData.Table.Remove(key);
                Plugin.Warnings.Clear();Inspect(good);
                Check(Plugin.Warnings.Count==0&&Plugin.Logs.Any(log=>log.Contains(key+":not indexed")),"unpublished index "+key);
                author.Linked=null;
                Inspect(good);
                Check(Plugin.Warnings.Count==1 && Plugin.Warnings[0].Contains(key+":no linked or indexed record"),"missing ability ignored "+key);
                author.Linked=skill;
                author.ThrowOnRead=true;Plugin.Warnings.Clear();Inspect(good);
                Check(Plugin.Warnings.Single().Contains(key+":linked read NullReferenceException")&&Plugin.Warnings.Single().Contains("grants=9"),"deferred native read "+key);
                AbstractAbilitySimulationData.Table[key]=skill;
                Plugin.Warnings.Clear();Inspect(good);
                Check(Plugin.Warnings.Count==0,"index avoids uninitialized author "+key);
                author.ThrowOnRead=false;
                AbstractAbilitySimulationData.Table[key]=new AbstractAbilitySimulationData{Identifier="wrong"};
                Plugin.Warnings.Clear();Inspect(good);
                Check(Plugin.Warnings.Count==1&&Plugin.Warnings[0].Contains("index=wrong"),"index mismatch "+key);
                AbstractAbilitySimulationData.Table[key]=skill;
                grant.AbilityType++;
                Plugin.Warnings.Clear();Inspect(good);
                Check(Plugin.Warnings.Count==1&&Plugin.Warnings[0].Contains("simulation="+key),"grant mismatch "+key);
                grant.AbilityType--;
            }

        Plugin.Logs.Clear();Plugin.Warnings.Clear();
        string presetName=Keys(row,"preset")[1];
        var firstPower=active.First();
        var firstGrant=upgrades.Values.First(a=>a.UpgradeEffects.Any(e=>((AssignAbilityActionConfigData)e).Ability.Identifier==firstPower));
        b._upgradeSystem.Slots.Add(new Installed{_installedUpgradeIdentifier=presetName});
        if(firstGrant.Identifier!=presetName)b._upgradeSystem.Slots.Add(new Installed{_installedUpgradeIdentifier=firstGrant.Identifier});
        b._upgradeSystem.All.Add(new UpgradeOptionModel{Identifier="locked",Status=UpgradeOptionModel.UpgradeOptionStatus.Locked});
        b._upgradeSystem.All.Add(new UpgradeOptionModel{Identifier=firstGrant.Identifier});
        var power=b._abilitySystem.Records[firstPower];
        int tick=0;
        void Sample(){RosterAbilityAudit.Observe(b,1,30,tick);tick+=90;}
        if(c.Officer==Triad.Marshal){
            Sample();
            Check(Plugin.Logs.Count==0,"the lobby commander cannot be his own deputy");
            actor.Identifier=source.Identifier;actor.Data=source.SimulationData;
        }
        Session.Active=false;Sample();Session.Active=true;
        b._isMultiplayerGame=true;Sample();b._isMultiplayerGame=false;
        foreach(int faction in new[]{7,8,9}){
            b._battleParticipantSystem.Faction=(Faction)faction;Sample();
            b._battleParticipantSystem.Faction=Faction.SpaceMarine;
            actor.Data.Faction=(Faction)faction;Sample();actor.Data.Faction=Faction.SpaceMarine;
        }
        Session.Battle=new Battle();Sample();Session.Battle=b;
        actor.IsMarkedForDelayedDeath=true;Sample();actor.IsMarkedForDelayedDeath=false;
        actor.BattleSlotId=BattleSlotId.Other;Sample();actor.BattleSlotId=BattleSlotId.Local;
        Session.Slot=2;Sample();Session.Slot=1;
        Session.Hero=Roster.Grimaldus;Sample();Session.Hero=Roster.Helbrecht;
        Check(Plugin.Logs.Count==0,"foreign, invalid and network sessions");
        Sample();Sample();
        Check(Plugin.Logs.Single().Contains("live "+(c.Officer==Triad.Marshal?donor:c.Id)+" "),"correct battlefield identifier");
        Check(Plugin.Logs.Count==1&&Plugin.Logs[0].Contains(firstPower+":ReadyToExecute")&&Plugin.Logs[0].Contains("available=1")&&
              Plugin.Logs[0].Contains("locked:Locked")&&Plugin.Logs[0].Contains("UI and target not tested"),"registered and de-duplicated");
        Check(Plugin.Logs[0].Contains("abi_com_general_hero_reinforcement:ReadyToExecute")&&
              Plugin.Logs[0].Contains(row.GetProperty("attachment").GetString()+":ReadyToExecute"),"native support actions");
        if(c.Officer==Triad.Marshal){
            b._upgradeSystem.Slots.Add(new Installed{_installedUpgradeIdentifier="upg_spm_termcptuniq_aoc"});
            Sample();
            Check(Plugin.Logs.Last().Contains("passive; event delivery not tested"),"on-hit registration is not event execution");
        }
        int receipts=Plugin.Logs.Count;
        power.State="Cooldown";RosterAbilityAudit.Observe(b,1,30,tick-1);
        Check(Plugin.Logs.Count==receipts,"sampling interval");
        Sample();Check(Plugin.Logs.Last().Contains("Cooldown"),"cooldown");
        power.Enabled=false;power.ExecutionConditionsValid=false;Sample();
        Check(Plugin.Logs.Last().Contains("enabled=False, conditions=False, reason=Restricted"),"disabled");
        power.OwnerEntityId=404;Sample();Check(Plugin.Logs.Last().Contains(firstPower+":not observed on owner"),"no foreign grant");
        b._upgradeSystem.Record=false;Sample();Check(Plugin.Logs.Last().Contains("no local entity upgrade record"),"missing record");
        b._upgradeSystem.Record=true;b._unitSystem.Fail=true;Sample();Sample();
        Check(Plugin.Warnings.Count==1,"fault containment");
        RosterAbilityAudit.Reset();
        b._unitSystem.Fail=false;Plugin.Logs.Clear();
        for(int i=0;i<80;i++){
            power.OwnerEntityId=11;power.Enabled=true;power.State=i%2==0?"Cooldown":"ReadyToExecute";
            Sample();
        }
        Check(Plugin.Logs.Count==48&&Plugin.Warnings.Count==1,"battle reset and log ceiling");
        RosterAbilityAudit.Reset();
        Plugin.Logs.Clear();Plugin.Warnings.Clear();
        var saved=AbstractAbilitySimulationData.Table[firstPower];
        AbstractAbilitySimulationData.Table.Remove(firstPower);
        Sample();
        Check(Plugin.Logs.Single().Contains(firstPower+":ReadyToExecute")&&Plugin.Logs.Single().Contains("(not indexed)"),"check installed grants without index");
        AbstractAbilitySimulationData.Table[firstPower]=saved;
        RosterAbilityAudit.Reset();
        Plugin.Logs.Clear();
        const string nativeHero="unit_spm_termcptuniq_default";
        actor.Data=new UnitSimulationData{Identifier=nativeHero,IsHeroUnit=true};
        actor.Identifier=nativeHero;
        void AddSquad(int id,int faction=1){
            b._unitSystem.Map[id]=new Unit{Identifier=Roster.Crusaders,EntityId=id,
                Data=new UnitSimulationData{Identifier=Roster.Crusaders,Faction=(Faction)faction}};
        }
        AddSquad(14);AddSquad(12,7);
        AddSquad(13);b._unitSystem.Map[13].BattleSlotId=BattleSlotId.Other;
        b._upgradeSystem.Slots.Clear();b._upgradeSystem.All.Clear();
        b._upgradeSystem.Slots.Add(new Installed{Equipped=false});
        b._upgradeSystem.Slots.Add(new Installed{Equipped=false,SlotTag="sergeant"});
        b._upgradeSystem.All.Add(new UpgradeOptionModel{Identifier="jump"});
        b._upgradeSystem.All.Add(new UpgradeOptionModel{Identifier="flamer",SlotTag="sergeant"});
        b._upgradeSystem.All.Add(new UpgradeOptionModel{Identifier="hammer",SlotTag="sergeant",Status=UpgradeOptionModel.UpgradeOptionStatus.Locked});
        b._abilitySystem=null;b._upgradeSystem.FailOn=11;
        Sample();Sample();
        Check(Plugin.Logs.Count==2&&Plugin.Logs.Any(s=>s.Contains("live "+nativeHero)&&s.Contains("slot read failed")),"isolate primary read fault");
        string squad=Plugin.Logs.Single(s=>s.Contains("live "+Roster.Crusaders));
        Check(squad.Contains("entity=14")&&squad.Contains("equipment:empty,sergeant:empty"),"one sample for local Crusaders");
        Check(squad.Contains("equipment:jump,sergeant:flamer,sergeant:hammer")&&squad.Contains("choices=[jump,flamer]")&&
            squad.Contains("hammer:Locked/UnavailableThisMission")&&squad.Contains("ability system unavailable"),"slot catalog independent of ability system");
        b._upgradeSystem.FailOn=-1;Sample();
        Check(Plugin.Logs.Count==3&&Plugin.Logs.Last().Contains("live "+nativeHero)&&Plugin.Logs.Last().Contains("slots=2"),"primary read recovery");
        AddSquad(15);
        b._upgradeSystem.Menus[15]=new(){
            new UpgradeOptionModel{Identifier="native"},
            new UpgradeOptionModel{Identifier="native"},
            new UpgradeOptionModel{Identifier="mismatch",Faction=(Faction)9}
        };
        Sample();Sample();
        string latest=Plugin.Logs.Last();
        Check(Plugin.Logs.Count==4&&latest.Contains("entity=15")&&latest.Contains("choices=[native]")&&
              latest.Contains("available=1")&&latest.Contains("nonMarine=[mismatch:9]"),"second squad while opener remains");
        Check((int)b._upgradeSystem.Menus[15][2].Faction==9&&b._upgradeSystem.All[2].Status==UpgradeOptionModel.UpgradeOptionStatus.Locked,
            "native metadata and blockers remain unchanged");
        b._upgradeSystem.Owners[15]=new(){EntityId=15,BattleSlotId=BattleSlotId.Other};
        Sample();Check(Plugin.Logs.Last().Contains("entity=15 no local entity upgrade record"),"foreign record rejected");
        b._upgradeSystem.Owners[15]=new(){EntityId=11};Sample();
        Check(Plugin.Logs.Count==5,"mismatched record rejected without a second warning");
        RosterAbilityAudit.Reset();
    }
    private static void Castellan(Commission c,JsonElement row,string donor)
    {
        var orders=Keys(row,"orders");
        var choices=Keys(row,"choices");
        Check(Roster.Donor(c.Id)==donor&&donor==Roster.Donor(Roster.Terminators),"Terminator donor");
        var b=Session.Battle=new Battle();
        foreach(string id in orders){
            AbstractAbilitySimulationData.Table[id]=new(){Identifier=id};
            b._abilitySystem.Records[id]=new Ability{Identifier=id};
        }
        UnitData Card(string key){
            var card=new UnitData{Identifier=key};
            card.SimulationData.Identifier=key;
            var gear=new UpgradeSlotsData();
            var ui=new UIEntityData();
            card.UnitySystemData.AddRange(new Native[]{gear,ui});
            card.SimulationData.SystemData.AddRange(new Native[]{gear.SimulationData,ui.SimulationData});
            var slot=new Slot{SlotType=2};var sim=new SlotData{SlotType=2};
            gear.UpgradeSlots.Add(slot);gear.SimulationData.UpgradeSlots=new[]{sim};
            foreach(string id in choices){
                var data=new UpgradeData{Identifier=id};
                data.UpgradeEffects.Add(new Native());
                data.SimulationData.UpgradeEffects=new Native[]{new Native()};
                UpgradeSimulationData.Table[id]=data.SimulationData;
                slot.AvailableUpgradeOptions.Add(new Choice{Upgrade=data});
                sim.AvailableUpgradeOptions.Add(new Option{UpgradeDataIdentifier=id});
            }
            ui.SimulationData.AttachAbilityIdentifier="";
            foreach(string id in orders){
                var grid=new Grid();
                grid.Orders.Add(new ExecuteAbilityOrderSimulationData{SimulationAbilityData=AbstractAbilitySimulationData.Table[id]});
                ui.SimulationData.CommandGridElements.Add(grid);
            }
            return card;
        }
        var source=UnitData.Table[donor]=Card(donor);
        var local=Card(c.Id);
        var fixedGear=(UpgradeSlotsData)local.UnitySystemData[0];
        fixedGear.UpgradeSlots[0].AvailableUpgradeOptions.Clear();
        fixedGear.SimulationData.UpgradeSlots[0].AvailableUpgradeOptions.Clear();
        RosterAbilityAudit.Inspect(c,local.SimulationData,local);
        Check(Plugin.Warnings.Count==0&&Plugin.Logs.Single().Contains("Terminator sergeant: slots=1, preset=0, options=0, grants=0"),
            "nonhero cannot depend on hero structure");
        source.SimulationData.IsHeroUnit=true;
        RosterAbilityAudit.Inspect(c,local.SimulationData,local);
        Check(Plugin.Warnings.Single().Contains("unverified officer pair"),"hero-shaped donor rejected");
        source.SimulationData.IsHeroUnit=false;
        var wrong=Card(c.Id);
        ((UpgradeSlotsData)wrong.UnitySystemData[0]).SimulationData.UpgradeSlots[0].SlotType=0;
        RosterAbilityAudit.Inspect(c,wrong.SimulationData,wrong);
        Check(Plugin.Warnings.Count==2,"mismatched weapon slots");
        Plugin.Warnings.Clear();Plugin.Logs.Clear();
        b._unitSystem.Map[11]=new Unit{Identifier=c.Id,Data=local.SimulationData};
        var equipment=new Installed{Equipped=false};
        b._upgradeSystem.Slots.Add(equipment);
        RosterAbilityAudit.Observe(b,1,30,0);
        string line=Plugin.Logs.Single();
        Check(line.Contains("equipment:empty")&&line.Contains("available=0")&&orders.All(o=>line.Contains(o+":ReadyToExecute")),"fixed equipment only");
        Check(!line.Contains("hero_reinforcement")&&!line.Contains("phoboscpt")&&!line.Contains("snipershot"),"not a revivable hero");
        Check(((UpgradeSlotsData)source.UnitySystemData[0]).UpgradeSlots[0].AvailableUpgradeOptions.Count==2,"stock menu preserved");
        RosterAbilityAudit.Reset();
    }
    private static void MixedTeam()
    {
        RosterAbilityAudit.Reset();
        Plugin.Logs.Clear();Plugin.Warnings.Clear();
        var b=Session.Battle=new Battle();
        Session.Hero=Roster.Helbrecht;Session.Slot=1;
        b._upgradeSystem.Slots.Add(new Installed{Equipped=false});
        void Put(int id,string key,bool hero=false){
            b._unitSystem.Map[id]=new Unit{Identifier=key,EntityId=id,
                Data=new UnitSimulationData{Identifier=key,IsHeroUnit=hero}};
        }
        Put(2,"unit_spm_termcptuniq_default",true);
        Put(3,Roster.Crusaders);
        Put(4,"unit_bt_t2_grimaldus");
        Put(5,"unit_bt_t3_castellan");
        Put(6,Roster.Helbrecht,true);
        Put(7,"unit_bt_t2_helbrecht");
        Put(8,"unit_spm_termcptuniq_default",true);
        b._unitSystem.Map[8].BattleSlotId=BattleSlotId.Other;
        Session.Active=false;RosterAbilityAudit.Observe(b,1,30,0);
        Check(b._unitSystem.Reads==0,"stock Marine side without a BT session");
        Session.Active=true;RosterAbilityAudit.Observe(b,1,30,0);
        Check(Plugin.Logs.Count==4&&Enumerable.Range(2,4).All(id=>Plugin.Logs.Any(line=>line.Contains($"entity={id} "))),
            "native primary, both deputies and opening squad, no alias or enemy");
        Put(9,Roster.Crusaders);
        RosterAbilityAudit.Observe(b,1,30,90);
        Check(Plugin.Logs.Count==5&&Plugin.Logs.Last().Contains("entity=9 ")&&Plugin.Warnings.Count==0,"new squad in mixed army");
        Check(b._unitSystem.Map.Count==8&&b._upgradeSystem.Slots.Count==1&&!b._upgradeSystem.Slots[0].Equipped,
            "mixed army remains untouched");
        RosterAbilityAudit.Reset();
    }
    public static int Run(string graph)
    {
        count=0;
        using var doc=JsonDocument.Parse(graph);
        foreach(var c in Triad.All)Case(c,doc.RootElement.EnumerateArray().Single(row=>Keys(row,"clones").Contains(c.Id)));
        MixedTeam();
        return count;
    }
}
