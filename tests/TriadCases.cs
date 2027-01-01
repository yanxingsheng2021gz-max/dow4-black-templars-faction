using System;
using System.Collections.Generic;
using System.Linq;
using KingArt.BattleLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Control.Actions;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Data.Conditions;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Systems;
using KingArt.Data;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Amount=KingArt.BattleLib.Data.Conditions.HasUnitAmountConditionSimulationData;
using Status=KingArt.BattleLib.Production.ProductionOptionModel.ProductionOptionStatus;
using Reason=KingArt.BattleLib.Production.ProductionOptionModel.ProductionOptionLockedReason;

namespace BlackTemplars;

internal static partial class Roster
{
    internal static void Reopen(){
        IEnumerable<string> rows=Array.Empty<string>();
        SupplyHeroes((Faction)9,ref rows,"blacktemplars");
        if(!EnsureHeroes()||!Ready)throw new InvalidOperationException("roster");
    }
    internal static void OfficerCopy(Commission seat,UnitSimulationData data,UnitData card,bool publish)=>
        Specialize(seat.Id,data,card,publish);
}

public static class TriadCases
{
    private const BattleSlotId Here=BattleSlotId.Local;
    private static int checks;
    private static void Check(bool value,string why){
        if(!value)throw new InvalidOperationException(why);
        checks++;
    }
    private static void Refused(Action action,string why){
        try{action();}catch(InvalidOperationException){checks++;return;}
        throw new InvalidOperationException("admitted: "+why);
    }
    private static void Prepare(){
        Roster.Reopen();
        Session.Active=true;
        foreach(var id in Triad.Cores.Concat(Triad.Advanced))StructureData.DataByName[id]=new StructureData{Identifier=id};
        foreach(var c in Triad.All){
            var stock=UnitData.DataByName[Roster.Donor(c.Officer)];
            if(c.Officer==Roster.Castellan){
                const string sergeant="spm_terminatorsgt_stormbolter";
                const string marine="spm_terminator_stormbolter";
                Check(stock.Identifier=="unit_spm_terminator_stormbolter_default","Terminator, not Phobos");
                stock.SimulationData.IsHeroUnit=false;
                var originalGear=new UpgradeSlotsData();
                foreach(string id in new[]{"upg_spm_terminator_hvyflamer","upg_spm_terminator_assaultcannon"}){
                    var weapon=new Weapon{Identifier=id};
                    originalGear.UpgradeSlots[0].AvailableUpgradeOptions.Add(weapon);
                    originalGear.SimulationData.UpgradeSlots[0].AvailableUpgradeOptions.Add(weapon);
                }
                if(c.Tier==2)stock.UnitySystemData.Add(originalGear);
                else originalGear=Enumerable.Range(0,stock.UnitySystemData.Count).Select(i=>stock.UnitySystemData[i].TryCast<UpgradeSlotsData>()).Single(g=>g!=null);
                stock.SimulationData.Vehicles=0;
                stock.Models.Clear();
                stock.SimulationData.Models=new Il2CppReferenceArray<ModelDataAmount>(2);
                foreach(var (name,n) in new[]{(marine,4),(sergeant,1)}){
                    stock.SimulationData.Models[stock.Models.Count]=new ModelDataAmount(name,n);
                    stock.Models.Add(new ModelAmount{Model=new ModelData{Identifier=name},Amount=n});
                }
                foreach(bool publish in new[]{false,true}){
                    var solo=new UnitData{Identifier=c.Id,SimulationData={Faction=Faction.SpaceMarine,IsHeroUnit=false}};
                    var gear=new UpgradeSlotsData{UpgradeSlots=originalGear.UpgradeSlots};
                    gear.SimulationData.UpgradeSlots=originalGear.SimulationData.UpgradeSlots;
                    solo.UnitySystemData.Add(gear);
                    Roster.OfficerCopy(c,solo.SimulationData,publish?solo:stock,publish);
                    Check(solo.SimulationData.GetStaticMemberCount()==1&&solo.SimulationData.Models[0].ModelDataIdentifier==sergeant,"solo Castellan");
                    Check(stock.SimulationData.GetStaticMemberCount()==5&&stock.Models.Count==2,"Terminator squad preserved");
                    if(publish){
                        Check(gear.UpgradeSlots[0].AvailableUpgradeOptions.Count==0&&gear.SimulationData.UpgradeSlots[0].AvailableUpgradeOptions.Count==0,"Castellan cannot replace model");
                        Check(originalGear.UpgradeSlots[0].AvailableUpgradeOptions.Count==2&&originalGear.SimulationData.UpgradeSlots[0].AvailableUpgradeOptions.Count==2,"original Terminator weapons stay available");
                        Check(solo.Models.Count==1&&solo.Models[0].Model.Identifier==sergeant&&solo.DisplayName==Roster.Title(c.Id,Plugin.Chinese),"Castellan UI pair");
                        UnitData.DataByName[c.Id]=solo;
                    }
                }
                Refused(()=>Roster.OfficerCopy(c,new UnitSimulationData{IsHeroUnit=true},stock,false),"no vehicle hero as Castellan");
                Refused(()=>Roster.OfficerCopy(c,stock.SimulationData,stock,false),"no shared Terminator mutation");
                var reversed=Roster.Formation(Roster.Castellan,new[]{sergeant,marine},new[]{1,4});
                Check(reversed.SequenceEqual(new[]{1,0}),"reversed sergeant row");
                continue;
            }
            UnitData Card()=>new(){Identifier=c.Id,SimulationData={Faction=Faction.SpaceMarine,Vehicles=1}};
            var clean=Card();
            Roster.OfficerCopy(c,clean.SimulationData,stock,false);
            Check(!clean.SimulationData.IsHeroUnit&&stock.SimulationData.IsHeroUnit,"preflight on private data");
            Refused(()=>Roster.OfficerCopy(c,stock.SimulationData,stock,false),"shared donor");
            var bad=Card();
            bad.SimulationData.Faction=(Faction)9;
            Refused(()=>Roster.OfficerCopy(c,bad.SimulationData,bad,false),"unconverted private officer");
            bad=Card();
            bad.SimulationData.SystemData=stock.SimulationData.SystemData;
            Refused(()=>Roster.OfficerCopy(c,bad.SimulationData,bad,false),"shared components");
            bad=Card();
            bad.UnitySystemData.Add(new HeroData());
            Refused(()=>Roster.OfficerCopy(c,bad.SimulationData,bad,true),"native hero slot");
            bad=Card();
            bad.UnitySystemData.Add(new UpgradeSlotsData());
            Refused(()=>Roster.OfficerCopy(c,bad.SimulationData,bad,true),"missing pop");
            var privateCard=Card();
            privateCard.UnitySystemData.Add(new PopulationCostOptionData());
            privateCard.UnitySystemData.Add(new UpgradeSlotsData());
            Roster.OfficerCopy(c,privateCard.SimulationData,privateCard,true);
            Check(!privateCard.SimulationData.IsHeroUnit&&stock.SimulationData.IsHeroUnit&&
                privateCard.DisplayName==Roster.Title(c.Id,Plugin.Chinese)&&Roster.Index(privateCard.DisplayName)<0,"private officer");
            UnitData.DataByName[c.Id]=privateCard;
        }
    }
    private static Battle Begin(string primary){
        var b=Battle.Instance=new Battle();
        Session.Hero=primary;
        var entry=new Choice();
        if(primary!="")entry.ChosenHeroIdentifiers.Add(primary);
        b.BattleSetup.Slots.Add(entry);
        Commissions.Reset();
        return b;
    }
    private static void Opening(string primary){
        var b=Begin(primary);
        var world=b._unitSystem;
        var action=new StartProductionAction();
        foreach(var rejected in Roster.Officers){
            world.Offer.Identifier=rejected;
            Check(!ChampionCap.BeforeOrder(action),"never buy a private lobby identity");
        }
        foreach(string offered in new[]{Roster.Donor(Triad.Marshal),Roster.Donor(Triad.Chaplain),"unit_spm_phoboscptuniq_default"}){
            world.Offer.Identifier=offered;
            foreach(int alive in new[]{0,1,2})
            foreach(int queued in new[]{0,1,2}){
                world.Live[offered]=alive;
                world.Queued[offered]=queued;
                Check(ChampionCap.BeforeOrder(action)==(offered==Roster.Donor(primary)&&alive==0&&queued==0),
                    "only the selected unoccupied primary may pass the native order gate");
                Check(world.Live[offered]==alive&&world.Queued[offered]==queued,"no spawn or order side effects");
            }
            world.Queued[offered]=world.Live[offered]=0;
        }
        // Once the native hero is gone, rebuilding an order is the game's job.
        primary=Roster.Donor(primary);
        world.Offer.Identifier=primary;
        world.Live[primary]=1;
        Check(!ChampionCap.BeforeOrder(action),"one native hero on field");
        world.Live[primary]=0;
        Check(ChampionCap.BeforeOrder(action),"native respawn path remains available");
        world.Queued[primary]=1;
        Check(!ChampionCap.BeforeOrder(action),"no duplicate while respawn queued");
        world.Queued[primary]=0;
        Check(ChampionCap.BeforeOrder(action),"cancelled respawn no longer blocks original order");
    }
    private static UnitBuildOptionData Offer(string key)=>new(){
        Unit=UnitData.DataByName[key],Id=Roster.Keep+"_"+key,SimulationData={UnitIdentifier=key}
    };
    private static bool CheckPair(AbstractConditionConfigData view,AbstractConditionData rule,HashSet<string> unique){
        if(view.AbstractSimulationData?.Pointer!=rule.Pointer||view.Id!=rule.UniqueId||!unique.Add(view.Id))return false;
        if(view is HasUnitAmountConditionData unit&&rule is Amount count)
            return unit.UnitData.Identifier==count.UnitIdentifier&&count.Amount==1&&
                count.Source==Amount.UnitSource.All&&count.Comparison==Amount.CompareType.LessThan;
        if(view is OrConditionData group&&rule is OrConditionSimulationData any)
            return group.OrConditions.Count==2 && any.Conditions.Length==2 &&
                any.Conditions.Select((leaf,index)=>CheckPair(group.OrConditions[index],leaf,unique)).All(ok=>ok);
        if(view is HasStructureConditionData building&&rule is HasStructureConditionSimulationData test)
            return building.Structure.Identifier==test.StructureIdentifier&&!test.IncludesAllStructuresPhases&&!test.Inverse&&test.Amount==1;
        return false;
    }
    private static bool Evaluate(AbstractConditionData a,World world,int bits){
        if(a is OrConditionSimulationData any)return any.Conditions.Any(c=>Evaluate(c,world,bits));
        if(a is HasStructureConditionSimulationData structure)return (structure.StructureIdentifier switch {
            "bdg_spm_production1_s1"=>1,"bdg_spm_production2_s1"=>2,"bdg_spm_production3_s1"=>4,
            "bdg_spm_production1_s2"=>16,"bdg_spm_production2_s2"=>32,"bdg_spm_production3_s2"=>64,
            _=>throw new InvalidOperationException("foreign requirement")
        }&bits)!=0;
        var count=(Amount)a;
        int n=world.Live.GetValueOrDefault(count.UnitIdentifier);
        if(count.Source==Amount.UnitSource.All)n+=world.Queued.GetValueOrDefault(count.UnitIdentifier);
        return count.Comparison==Amount.CompareType.LessThan?n<count.Amount:n>=count.Amount;
    }
    private static void Layout(Battle b,int bits){
        var rows=b._structureSystem.Rows;
        rows.Clear();
        var done=StructurePhase.FinishedStructure;
        rows[401]=rows[402]=("bdg_spm_hq_s1",Here,true,done);
        rows[410]=(Roster.Keep,Here,true,done);
        rows[411]=(Roster.Barracks,Here,true,done);
        rows[412]=("bdg_bt_armoury_s1",Here,true,done);
        rows[403]=("bdg_spm_hq_s1",BattleSlotId.Foreign,true,done);
        var keys=new[]{"bdg_spm_production1_s1","bdg_spm_production2_s1","bdg_spm_production3_s1","bdg_spm_researchcenter_s1",
            "bdg_spm_production1_s2","bdg_spm_production2_s2","bdg_spm_production3_s2"};
        for(int i=0;i<keys.Length;i++){
            var name=keys[i];
            if((bits&(1<<i))!=0)rows[420+i]=rows[430+i]=(name,Here,true,done);
            rows[440+i]=(name,BattleSlotId.Foreign,true,done);
            rows[450+i]=(name,Here,false,StructurePhase.Site);
            rows[460+i]=(name,Here,true,StructurePhase.Destroyed);
        }
    }
    private static void RunPath(string first,Commission second,Commission third){
        var b=Begin(first);
        var world=b._unitSystem;
        var rows=Roster.Leaders.Select(Roster.Donor).Concat(Triad.All.Select(x=>x.Id)).Select(Offer).ToList();
        rows.Insert(0,new UnitBuildOptionData{Id=Roster.Keep+"_"+Roster.Crusaders,SimulationData={UnitIdentifier=Roster.Crusaders},
            Unit=new UnitData{Identifier=Roster.Crusaders,SimulationData={Faction=Faction.SpaceMarine}}});
        Check(rows.Count==8,"one native HQ primary, six paid variants, one line");
        Roster.FilterKeep(rows);
        Check(rows.Count==6&&rows[0].Unit.Identifier==Roster.Crusaders&&rows[1].Unit.Identifier==Roster.Donor(first),
            "one line + selected primary + four private candidate prices");
        var menu=rows.Skip(2).ToDictionary(x=>x.Unit.Identifier);
        var unique=new HashSet<string>();
        foreach(var c in Triad.All){
            Check(menu.ContainsKey(c.Id)==(first!=c.Officer),"starter never offered");
            if(!menu.TryGetValue(c.Id,out var row))continue;
            Check(row.HideIfConditionsFail&&row.Conditions.Count==row.SimulationData.Conditions.Length&&
                row.SimulationData.Conditions.Select((gate,j)=>CheckPair(row.Conditions[j],gate,unique)).All(x=>x),"paired UI and sim");
            var requirements=row.SimulationData.Conditions.OfType<OrConditionSimulationData>().ToArray();
            Check(requirements.Length==c.Tier && requirements.Select((gate,i)=>
                gate.Conditions.OfType<HasStructureConditionSimulationData>().Select(x=>x.StructureIdentifier)
                    .SequenceEqual(new[]{Triad.Cores[i],Triad.Advanced[i]})).All(ok=>ok),
                "exact finished production family pairs");
        }
        var names=rows.Select(row=>row.Unit.Identifier).ToArray();
        world.AddKeep(401,Here,names);
        world.AddKeep(402,Here,names);
        world.AddKeep(403,BattleSlotId.Foreign,names);
        var action=new StartProductionAction();
        World.Production Entry(Commission c,int hq=401)=>world.Models[world.Keys[(hq,c.Id)]];
        bool Buy(Commission c,int hq=401){
            action._entityId=hq;
            if(!world.Keys.TryGetValue((hq,c.Id),out action._productionOptionId)){
                action._productionOptionId=31;world.Offer.Identifier=c.Id;world.Offer.EntityId=hq;
            }
            return ChampionCap.BeforeOrder(action);
        }
        void Refresh(){
            b.CurrentTick+=10;
            Commissions.Observe(b);
        }
        void Sync(int bits=7){
            Layout(b,bits);
            Refresh();
        }
        void Deploy(Commission c){
            world.Live[c.Id]=1;
            world.Troops[101]=new(){Identifier=c.Id,EntityId=101};
        }
        var alt2=Triad.All.Single(c=>c.Tier==2&&c.Officer==third.Officer);
        var alt3=Triad.All.Single(c=>c.Tier==3&&c.Officer==second.Officer);
        bool Visible(Commission c,int bits)=>menu.TryGetValue(c.Id,out var option)&&Entry(c).Status==Status.Visible&&
            option.SimulationData.Conditions.All(g=>Evaluate(g,world,bits));
        void Matrix(bool assigned){
            int[] state3=assigned?new[]{0,1,2}:new[]{0};
            foreach(int alive2 in assigned?new[]{0,1,2}:new[]{0,2})
            foreach(int alive3 in state3){
                world.Live.Clear();world.Queued.Clear();world.Troops.Clear();
                if(alive2!=0)(alive2==1?world.Live:world.Queued)[second.Id]=1;
                if(alive3!=0)(alive3==1?world.Live:world.Queued)[third.Id]=1;
                if(alive2==1)Deploy(second);
                for(int bits=0;bits<128;bits++){
                    Sync(bits);
                    int mask=bits|(bits>>4);
                    int visible=0;
                    foreach(var c in Triad.All){
                        bool want=c.Officer!=first&&(c.Tier==2?
                            (mask&3)==3&&alive2==0&&(!assigned||c==second):
                            (mask&7)==7&&alive3==0&&assigned&&c==third);
                        bool ui=Visible(c,bits);
                        if(ui)visible++;
                        Check(ui==want,$"visibility {c.Id}: tech={bits} assigned={assigned} states={alive2}/{alive3}");
                        b.CurrentTick++;
                        Check(Buy(c)==want,$"order {c.Id}: tech={bits} assigned={assigned} states={alive2}/{alive3}");
                        if(want)Check(!Buy(c,402)&&!Buy(c.Tier==2?alt2:alt3,402),"second HQ cannot claim same seat in the same tick");
                    }
                    Check(visible<=2,"HQ at most four buttons, including Crusaders and primary");
                }
            }
            world.Live.Clear();world.Queued.Clear();world.Troops.Clear();
        }

        // No valid local game/producer: no status writes even to private IDs.
        b._isMultiplayerGame=true;Sync();
        b._isMultiplayerGame=false;Session.Active=false;Sync();
        Session.Active=true;world.PlayerFaction=(Faction)7;Sync();
        world.PlayerFaction=(Faction)9;Sync();
        world.PlayerFaction=Faction.SpaceMarine;world.LocalBattleSlotId=BattleSlotId.Foreign;Sync();
        world.LocalBattleSlotId=Here;world.Providers[402].BattleSlotId=BattleSlotId.Foreign;Sync();
        world.Providers[402].BattleSlotId=Here;
        Check(world.Writes.Count==0,"offline local private providers only");
        Check(!Buy(third),"no III via stale native order before first status sync");
        Sync(0);
        Check(world.Writes.Count==2&&Entry(third).Status==Status.Hidden&&Entry(alt3).Status==Status.Hidden,
            "no III prior to proof of deployment");
        world.VisibleOnly=true;
        Matrix(false);
        Check(world.Writes.Count==2,"idle polling does not write every tick");
        Sync(9);Check(!Buy(second),"barracks plus research never unlock II");
        Sync(17);Check(!Buy(second),"S1 and S2 barracks do not count as armoury");
        Sync(48);Check(!Buy(second,410),"private table is never a valid provider");
        string native=Roster.Donor(second.Officer);
        world.Live[native]=1;Check(Buy(second)==(second.Officer==Roster.Castellan),"Terminators must not reserve a Castellan seat");
        world.Live.Clear();world.Queued[native]=1;Refresh();Check(Buy(second)==(second.Officer==Roster.Castellan),"regular squad in the queue is not an officer");
        world.Queued.Clear();
        Sync(6);Check(!Buy(second),"armoury and sanctum without barracks never unlock II");
        Sync(3);Check(!Buy(second,420),"only a completed Keep");
        Check(Buy(alt2),"either role can be II before deployment");
        world.Queued[alt2.Id]=1;Sync();
        Check(!Buy(second,402)&&!Buy(third)&&!Buy(alt3),"queue does not establish II");
        world.Queued.Clear();Sync();
        Check(Buy(second,402),"cancellation permits changing choice");
        world.Live[second.Id]=1;Sync();
        Check(!Buy(third)&&!Visible(third,7),"count without entity insufficient");
        Deploy(second);world.Troops[101].BattleSlotId=BattleSlotId.Foreign;Sync();
        Check(!Buy(third)&&!Visible(third,7),"foreign entity insufficient");
        world.Troops[101].BattleSlotId=Here;world.Troops[101].IsMarkedForDelayedDeath=true;Sync();
        Check(!Buy(third)&&!Visible(third,7),"dying entity insufficient");
        world.Troops[101].IsMarkedForDelayedDeath=false;world.Live[alt2.Id]=1;Sync();
        Check(!Buy(third)&&!Visible(third,7),"ambiguous second does not choose a price");
        world.Live[alt2.Id]=0;Sync(3);
        Check(Entry(alt2).Status==Status.Hidden&&!Buy(alt2)&&!Buy(alt3),"seat identity fixed at first deployment");
        world.Live.Clear();world.Troops.Clear();Sync(5);
        Check(!Buy(second)&&!Buy(third)&&!Visible(third,5),"destroyed armoury blocks both, even after II death");
        world.Blocked.Add(Entry(third,402).ConditionsModelId);Sync();
        Check(!Buy(third)&&!Visible(third,7),"second provider native block cannot be bypassed");
        world.Blocked.Clear();
        int prior=Entry(third,402).ProductionProviderId;
        Entry(third,402).ProductionProviderId=403;Sync();
        Check(!Buy(third)&&!Visible(third,7),"stale second provider must not release III");
        Entry(third,402).ProductionProviderId=prior;
        Entry(third,402).LockedReason=Reason.UnavailableThisMission;Sync();
        Check(!Buy(third)&&!Visible(third,7),"native scenario hide preserved");
        Entry(third,402).Status=Status.Locked;Sync();
        Check(!Buy(third)&&!Visible(third,7),"native scenario lock preserved");
        Entry(third,402).Status=Status.Hidden;Entry(third,402).LockedReason=Reason.TemporarilyLocked;Sync();
        Check(Visible(third,7)&&Buy(third),"III first rescue after death of II and rebuild");
        Check(Buy(second,402),"independent seat II repurchase on a separate HQ");
        Check(!Buy(second)&&!Buy(third,402),"one concurrent order per seat");
        Check(world.Writes.Count==4,"two initial hides and one price switch only");
        Entry(third).Status=Status.Locked;Sync();
        Check(!Buy(third)&&world.Writes.Count==4,"external lock not reversed");
        Entry(third).Status=Status.Visible;world.Blocked.Add(Entry(third).ConditionsModelId);Sync();
        Check(!Buy(third),"stale visible button cannot bypass native conditions");
        world.Blocked.Clear();
        prior=Entry(third).ConditionsModelId;
        Entry(third).ConditionsModelId=-1;Sync();
        Check(!Buy(third),"invalid condition model cannot authorize a private order");
        Entry(third).ConditionsModelId=prior;
        Entry(third).SpawnsBuildingInsteadOfUnit=true;Sync();
        Check(!Buy(third),"no building substitution");
        Entry(third).SpawnsBuildingInsteadOfUnit=false;
        Matrix(true);
        Check(world.Writes.Count==4,"building losses, queue and rehire use native gates, no status churn");
        world.Live[second.Id]=world.Live[third.Id]=1;Sync();
        Check(!Buy(second)&&!Buy(third),"full party");
        action._productionOptionId=31;action._entityId=world.Offer.EntityId=401;
        world.Offer.Identifier=Roster.Champion;
        Check(ChampionCap.BeforeOrder(action),"champion independent");
        world.Live.Clear();
        world.Queued[second.Id]=-1;Sync();
        Check(!Buy(second)&&!Buy(third),"invalid production count fails closed");
        world.Queued.Clear();
        world.Live[Roster.Donor(third.Officer)]=1;Sync();
        Check(Buy(third)==(third.Officer==Roster.Castellan),"native hero collision excludes ordinary Terminators");
        world.Live.Clear();
        world.Queued[alt2.Id]=1;Sync();
        Check(!Buy(second)&&!Buy(third),"stale wrong-price occupant fails closed");
        world.Queued.Clear();
        Check(world.Writes.All(w=>w.side==Here&&menu.ContainsKey(w.key))&&
            menu.Keys.All(key=>world.Models[world.Keys[(403,key)]].Status==Status.Visible),"opponent, line and primary untouched");
        // Both Keeps destroyed, then rebuilt. The pricing decision is player
        // history; it must not be linked to either destroyed producer.
        world.RemoveKeep(401,names);world.RemoveKeep(402,names);
        b._structureSystem.Rows.Remove(401);b._structureSystem.Rows.Remove(402);Refresh();
        Check(!Buy(third)&&!Buy(second),"no orders through removed Keep");
        b._structureSystem.Rows[405]=(Triad.NativeKeep,Here,false,StructurePhase.Site);
        world.AddKeep(405,Here,names);
        Refresh();Check(!Buy(second,405)&&!Buy(third,405),"under-construction replacement Keep");
        b._structureSystem.Rows[405]=(Triad.NativeKeep,Here,true,StructurePhase.FinishedStructure);
        Refresh();
        Check(Entry(alt2,405).Status==Status.Hidden&&Entry(alt3,405).Status==Status.Hidden,"replacement Keep honors both prices");
        Check(Buy(third,405)&&!Buy(alt2,405),"replacement Keep still allows III before rehire of II");
        Refresh();Check(Buy(second,405),"replacement Keep allows paid II at its original price");
        int stable=world.Writes.Count;
        for(int i=0;i<64;i++){b.CurrentTick++;Commissions.Observe(b);}
        Check(world.Writes.Count==stable,"no redundant status writes on rebuilt Keep");
        b=Begin(first);world=b._unitSystem;
        world.AddKeep(401,Here,names);world.AddKeep(402,Here,names);
        Entry(third).Status=Entry(third,402).Status=Status.Hidden;
        Sync();Check(!Buy(third)&&Buy(alt2),"new battle clears prior seats");
        Deploy(second);Sync();
        Check(!Buy(third)&&!world.Writes.Any(w=>w.key==third.Id),"never release an initially hidden order");
        // Simulate a new Battle without an intervening normal Dispose.
        var previous=b;
        b=Battle.Instance=new Battle();world=b._unitSystem;
        world.AddKeep(401,Here,names);world.AddKeep(402,Here,names);
        world.DelayStatus=true;Sync(3);world.FlushStatus();
        world.DelayStatus=false;
        Check(Buy(alt2)&&!Buy(third),"world pointer change starts fresh");
        Commissions.Observe(previous);
        Deploy(second);Sync(7);
        Check(Buy(third),"deferred status update recognized as our own");
        Check(world.Writes.Count==4,"deferred update does not trigger extra writes");
        world.Live.Clear();world.Troops.Clear();
        Commissions.Forget(previous);Sync();
        Check(Buy(third)&&!Buy(alt2),"late Dispose of previous battle must not clear current history");
        IntPtr reused=b.Pointer;
        Commissions.Forget(b);
        b=Battle.Instance=new Battle{Pointer=reused};world=b._unitSystem;
        world.AddKeep(401,Here,names);world.AddKeep(402,Here,names);
        Sync();
        Check(!Buy(third)&&Buy(alt2),"disposed native address may be reused by the next battle");
    }
    public static int Run(){
        checks=0;
        Prepare();
        Check(Triad.NativeKeep=="bdg_spm_hq_s1"&&Triad.Cores.Length==3&&Triad.Core("bdg_spm_researchcenter_s1")==0&&Triad.Count(15)==3,
            "research centre never counts toward military tiers");
        Check(Roster.Leaders.SequenceEqual(new[]{Triad.Marshal}),"fixed legal primary");
        foreach(var primary in Roster.Leaders){
            Opening(primary);
            foreach(var c in Triad.All.Where(x=>x.Tier==2&&x.Officer!=primary)){
                var last=Triad.All.Single(x=>x.Tier==3&&x.Officer!=primary&&x.Officer!=c.Officer);
                RunPath(primary,c,last);
            }
        }
        foreach(string invalid in new[]{"",Triad.Chaplain,Triad.Castellan,"unit_spm_chflibruniq_default"}){
            var b=Begin(invalid);
            var empty=Roster.Officers.Select(Roster.Donor).Concat(Triad.All.Select(c=>c.Id)).Select(Offer).ToList();
            Roster.FilterKeep(empty);
            Check(empty.Count==0,"invalid or non-Marshal selection must not expose any hero or seat");
            foreach(string id in new[]{Roster.Donor(Triad.Marshal),Roster.Donor(Triad.Chaplain),"unit_spm_phoboscptuniq_default"}){
                b._unitSystem.Offer.Identifier=id;
                Check(!ChampionCap.BeforeOrder(new StartProductionAction()),"invalid selection cannot authorize a native primary");
            }
        }
        Session.Active=false;
        Roster.Stop();
        return checks;
    }
}
