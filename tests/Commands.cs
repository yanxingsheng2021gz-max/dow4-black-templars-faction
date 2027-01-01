using System;
using System.Linq;
using System.Collections.Generic;
using KingArt.BattleLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Stratagem;
using Lock=KingArt.BattleLib.Actors.Stratagem.StratagemActor.StratagemLockStatus;

namespace BlackTemplars
{
    static class Roster {
        public const int Slot=9;
        public static bool Ready=true;
        public static string Donor(string hero)=>hero switch{
            Triad.Marshal=>"unit_spm_termcptuniq_default",
            Triad.Chaplain=>"unit_spm_chaplainuniq_default",
            Triad.Castellan=>"unit_spm_phoboscptuniq_default",
            _=>""
        };
    }
    static class Session {
        public static bool Active=true;
        public static Battle? Battle;
        public static int Slot=1;
        public static string Hero="";
    }
    static class Plugin {
        public static string Last="";
        public static void Info(string msg)=>Last=msg;
        public static void Warn(string msg)=>Last="warning: "+msg;
    }
    public static class CommandChecks
    {
        const string First="strat_spm_buff_veterancy",Last="strat_spm_attack_orbitalbeam";
        const BattleSlotId Local=BattleSlotId.Local;
        public static string Run(){
            int tests=0;
            void Check(bool ok,string note){
                tests++;
                if(!ok)throw new Exception(note+": "+Plugin.Last);
            }
            var rows=StratagemSimulationData.Rows;
            var catalogue=StratagemCollectionSimulationData.Stock;
            var heroes=new[]{
                (Triad.Chaplain,"debuff_globalcombat","chaplain"),(Triad.Marshal,"reinforce_terminator","termcpt"),
                (Triad.Castellan,"attack_bombingrun","phoboscpt")
            };
            rows.Add(First,new(First,""));
            foreach(var (_,id,hero) in heroes)rows.Add("strat_spm_"+id,new("strat_spm_"+id,"unit_spm_"+hero+"uniq_default"));
            rows.Add(Last,new(Last,""));
            rows.Add("strat_spm_util_globalreveal",new("strat_spm_util_globalreveal","unit_spm_chflibruniq_default"));
            catalogue.StratagemIdentifiers.AddRange(rows.Keys);
            foreach(var (hero,id,donor) in heroes){
                var middle="strat_spm_"+id;
                string real=Roster.Donor(hero);
                var units=UnitSimulationData.Units;
                units.Add(hero,new(){Identifier=hero,Faction=(Faction)9});
                units.Add(real,new(){Identifier=real,Faction=Faction.SpaceMarine});
                string[] keys={First,middle,Last};
                Battle Start(){
                    Plugin.Last="";
                    Session.Active=true;Session.Slot=1;Session.Hero=hero;
                    var b=Session.Battle=new Battle();
                    b._battleParticipantSystem.Person.ChosenHeroIdentifiers.Add(hero);
                    return b;
                }
                void Invoke(Battle b)=>ChapterCommands.Bind(b,Local,hero);
                for(int initial=0;initial<8;initial++){
                    for(int allowed=0;allowed<8;allowed++){
                        var b=Start();
                        var slot=b._battleParticipantSystem.Person;
                        var stock=b._stratagemSystem;
                        for(int i=0;i<3;i++){
                            bool on=(allowed&(1<<i))!=0;
                            slot.StratagemWhitelist.Add(new(keys[i],on?Lock.Visible:Lock.Hidden));
                            if((initial&(1<<i))!=0)stock.Entries.Add(new(keys[i],Lock.Hidden));
                        }
                        var prior=stock.Entries.ToArray();
                        var expected=keys.Where((_,i)=>(allowed&~initial&(1<<i))!=0).ToArray();
                        Invoke(b);Invoke(b);
                        Check(stock.Calls.SequenceEqual(expected),"missing-only in stock order");
                        Check(stock.Entries.Count==prior.Length+expected.Length&&prior.All(x=>stock.Entries.Contains(x)&&x.Status==Lock.Hidden),"native status preserved");
                        Check(!Plugin.Last.Contains("warning")&&slot.Faction==(Faction)9&&slot.ChosenHeroIdentifiers.Single()==hero,"no identity change");
                    }
                }
                var full=Start();Invoke(full);Invoke(full);
                Check(full._stratagemSystem.Calls.SequenceEqual(keys),"standard new match");
                Battle Native(){
                    var b=Start();
                    b._stratagemSystem.CheckHero=true;
                    foreach(string key in keys)b._battleParticipantSystem.Person.StratagemWhitelist.Add(new(key,Lock.Visible));
                    return b;
                }
                // The game ignores the personal row on the first pass because it
                // checks the original hero ID rather than the mod's private ID.
                for(int mask=0;mask<8;mask++){
                    var b=Native();
                    var person=b._battleParticipantSystem.Person;
                    var stock=b._stratagemSystem;
                    var originalPicks=person.ChosenHeroIdentifiers;
                    var originalRules=person.StratagemWhitelist;
                    var rules=originalRules.ToArray();
                    for(int i=2;i>=0;i--){
                        if((mask&(1<<i))!=0)stock.Entries.Add(new(keys[i],Lock.Visible){Spent=2,Cost=4,Remaining=31});
                    }
                    var prior=stock.Entries.ToArray();
                    Invoke(b);
                    bool missing=(mask&2)==0;
                    Check(stock.Entries.Count==3&&stock.Entries.Select(x=>x.Identifier).Order().SequenceEqual(keys.Order()),"only the selected native strategy");
                    Check(stock.Entries.Take(prior.Length).SequenceEqual(prior)&&
                          prior.All(s=>s.Spent==2&&s.Cost==4&&s.Remaining==31),"original order, uses, costs and cooldowns preserved");
                    var copies=stock.Inputs.Where(slot=>slot!=person).ToArray();
                    Check(copies.Length==(missing?1:0),"exactly one officer registration if missing");
                    if(missing){
                        var view=copies.Single();
                        Check(view.Pointer!=person.Pointer&&view.Id==person.Id&&view.Faction==person.Faction&&
                              view.ChosenHeroIdentifiers!=originalPicks&&view.ChosenHeroIdentifiers.Single()==real,"isolated stock officer view");
                        Check(view.StratagemWhitelist!=originalRules&&view.StratagemWhitelist.SequenceEqual(rules),"private list with original scenario restrictions");
                        Check(Plugin.Last.Contains(middle+":Visible (stock officer)"),"verified officer readback");
                    }
                    Check(person.ChosenHeroIdentifiers==originalPicks&&originalPicks.Single()==hero&&
                          person.StratagemWhitelist==originalRules&&originalRules.SequenceEqual(rules)&&
                          rows[middle].ConnectedHeroIdentifier==real,"live selection and shared data unchanged");
                    var calls=stock.Calls.ToArray();
                    Invoke(b);
                    Check(stock.Calls.SequenceEqual(calls),"never register an already-owned strategy");
                }
                void NoCopy(Action<Battle> mutate,string reason){
                    var b=Native();
                    mutate(b);
                    Invoke(b);
                    Check(b._stratagemSystem.Inputs.All(x=>x==b._battleParticipantSystem.Person)&&
                          b._battleParticipantSystem.Person.ChosenHeroIdentifiers.Single()==hero&&
                          !b._stratagemSystem.Entries.Any(x=>x.Identifier==middle),reason);
                }
                NoCopy(b=>b._battleParticipantSystem.Person.StratagemWhitelist.Clear(),"no inferred permission");
                NoCopy(b=>b._battleParticipantSystem.Person.StratagemWhitelist.RemoveAt(1),"unlisted");
                for(int i=0;i<3;i++){
                    NoCopy(b=>b._battleParticipantSystem.Person.StratagemWhitelist[i]=new(keys[i],Lock.Hidden),"scenario restriction");
                }
                NoCopy(b=>b._battleParticipantSystem.Person.Alias=true,"ambiguous native copy");
                NoCopy(b=>b._battleParticipantSystem.Person.IgnoreSelection=true,"chosen list still aliased");
                NoCopy(b=>b._battleParticipantSystem.Person.IgnoreRules=true,"whitelist still aliased");
                NoCopy(b=>b._stratagemSystem.Phantom=middle,"reserved officer ID");
                NoCopy(b=>b._stratagemSystem.Unindexed=First,"missing faction ID");
                NoCopy(b=>b._stratagemSystem.Mask=Last,"inconsistent faction readback");
                NoCopy(b=>b._stratagemSystem.Entries.Add(new(First,Lock.Hidden)),"owned hidden faction row");
                NoCopy(b=>b._stratagemSystem.OnLast=()=>b._resourceSystem.Enabled=false,"late scenario disable");
                NoCopy(b=>b._stratagemSystem.OnLast=()=>b._stratagemSystem.Entries.Add(new("foreign",Lock.Visible)),"changed loadout");
                NoCopy(b=>b._stratagemSystem.OnLast=()=>b._battleParticipantSystem.Person.StratagemWhitelist[1]=new(middle,Lock.Hidden),"late visibility change");
                NoCopy(b=>b._stratagemSystem.OnLast=()=>Session.Hero="","changed session");
                NoCopy(b=>Roster.Ready=false,"unpublished roster");Roster.Ready=true;
                NoCopy(b=>units[real].IsHeroUnit=false,"donor no longer a hero");units[real].IsHeroUnit=true;
                NoCopy(b=>units[hero].Faction=Faction.SpaceMarine,"foreign commander");units[hero].Faction=(Faction)9;
                var rejected=Native();rejected._stratagemSystem.RefuseCopy=true;Invoke(rejected);
                Check(rejected._stratagemSystem.Entries.Count==2&&rejected._stratagemSystem.Inputs.Count==4&&
                      Plugin.Last.Contains("unconfirmed (stock officer)"),"native refusal stays final");
                var noHero=Start();Session.Hero="";noHero._battleParticipantSystem.Person.ChosenHeroIdentifiers.Clear();
                ChapterCommands.Bind(noHero,Local,"");
                Check(noHero._stratagemSystem.Calls.SequenceEqual(new[]{First,Last}),"no unselected hero strategy");
                void Skip(Action<Battle> mutate){
                    var b=Start();mutate(b);Invoke(b);
                    Check(b._stratagemSystem.Calls.Count==0,"should preserve foreign or restricted slot");
                }
                Skip(b=>Session.Active=false);
                Skip(b=>Session.Slot=2);
                Skip(b=>Session.Hero=Triad.All[0].Id);
                Skip(b=>Session.Battle=new Battle());
                Skip(b=>b._isMultiplayerGame=true);
                Skip(b=>b._battleParticipantSystem.LocalBattleSlotId=BattleSlotId.Other);
                Skip(b=>b._battleParticipantSystem.Person.Faction=(Faction)7);
                Skip(b=>b._battleParticipantSystem.Person.Faction=Faction.SpaceMarine);
                Skip(b=>b._battleParticipantSystem.Person.ChosenHeroIdentifiers.Add(hero));
                Skip(b=>b._battleParticipantSystem.Person.ChosenHeroIdentifiers.Clear());
                Skip(b=>b._battleParticipantSystem.Person.StratagemsEnabled=false);
                Skip(b=>b._resourceSystem.Enabled=false);
                Skip(b=>b._stratagemSystem.Entries.Add(new("foreign",Lock.Visible)));
                Skip(b=>b._stratagemSystem.Entries.AddRange(new[]{new Skill(First,Lock.Visible),new Skill(First,Lock.Visible)}));
                Skip(b=>b._battleParticipantSystem.Person.StratagemWhitelist.Add(new("scenario_only",Lock.Visible)));
                Skip(b=>b._battleParticipantSystem.Person.StratagemWhitelist.AddRange(new[]{new StratagemWhitelistEntry(First,Lock.Visible),new StratagemWhitelistEntry(First,Lock.Hidden)}));
                Check(rows[middle].ConnectedHeroIdentifier=="unit_spm_"+donor+"uniq_default","untouched donor");
                Skip(b=>rows[middle].ConnectedHeroIdentifier="other");rows[middle].ConnectedHeroIdentifier="unit_spm_"+donor+"uniq_default";
                Skip(b=>catalogue.Faction=(Faction)9);catalogue.Faction=Faction.SpaceMarine;
                Skip(b=>catalogue.StratagemIdentifiers.Add(Last));catalogue.StratagemIdentifiers.RemoveAt(6);
                var refusal=Start();refusal._stratagemSystem.Refuse=true;Invoke(refusal);
                Check(refusal._stratagemSystem.Entries.Count==0&&Plugin.Last.Contains("unconfirmed"),"no forced visibility or trigger");
                var read=Start();ChapterCommands.Inspect(read,Local);
                Check(Plugin.Last.Contains("registered=8/8 research=17")&&Plugin.Last.Contains("armoury:Visible(4/5)"),"read correct live definitions");
                read._constructionSystem.Missing="armoury";ChapterCommands.Inspect(read,Local);
                Check(Plugin.Last.Contains("registered=7/8 research=12")&&Plugin.Last.Contains("armoury:absent"),"detect dropped option");
                read._isMultiplayerGame=true;Plugin.Last="";ChapterCommands.Inspect(read,Local);
                Check(Plugin.Last=="","no foreign read");
            }
            return $"Commands: {tests} simulated assertions: three officers, no hero, 192 initial/whitelist combinations, 24 native hero-filter loadouts, private slot isolation, native refusal and construction readback.";
        }
    }
}
namespace Il2CppSystem.Collections.Generic {
    class List<T>:System.Collections.Generic.List<T>{ public object Pointer=>this; }
}
namespace KingArt.BattleLib.Config {
    enum Faction { SpaceMarine=1 }
    record StratagemWhitelistEntry(string Identifier,Lock Status);
}
namespace KingArt.BattleLib.Actors.Stratagem {
    static class StratagemActor { public enum StratagemLockStatus { Visible,Hidden } }
}
namespace KingArt.BattleLib.Factions {
    enum BattleSlotId { Local=1,Other=2 }
    class BattleSlot {
        public Il2CppSystem.Collections.Generic.List<string> ChosenHeroIdentifiers=new();
        public Il2CppSystem.Collections.Generic.List<StratagemWhitelistEntry> StratagemWhitelist=new();
        public Il2CppSystem.Collections.Generic.List<string> _ChosenHeroIdentifiers_k__BackingField {
            set { if(!IgnoreSelection)ChosenHeroIdentifiers=value; }
        }
        public Il2CppSystem.Collections.Generic.List<StratagemWhitelistEntry> _StratagemWhitelist_k__BackingField {
            set { if(!IgnoreRules)StratagemWhitelist=value; }
        }
        public IntPtr Pointer=new(1);
        public bool Alias,IgnoreSelection,IgnoreRules;
        public new BattleSlot MemberwiseClone(){
            if(Alias)return this;
            var copy=(BattleSlot)base.MemberwiseClone();
            copy.Pointer=new(2);
            return copy;
        }
        public T? TryCast<T>() where T:class=>this as T;
        public bool StratagemsEnabled=true;
        public BattleSlotId Id=>BattleSlotId.Local;
        public Faction Faction=(Faction)9;
    }
}
namespace KingArt.BattleLib.Data {
    class UnitSimulationData {
        public static Dictionary<string,UnitSimulationData> Units=new();
        public object Pointer=>this;
        public bool IsHeroUnit=true;
        public string Identifier="";
        public Faction Faction;
        public static bool TryGetEntry(string key,out UnitSimulationData? item)=>Units.TryGetValue(key,out item);
    }
    class StratagemSimulationData {
        public static Dictionary<string,StratagemSimulationData> Rows=new();
        public object Pointer=>this;
        public string Identifier,ConnectedHeroIdentifier;
        public StratagemType Type;
        public StratagemSimulationData(string key,string hero){
            Identifier=key;ConnectedHeroIdentifier=hero;Type=hero==""?StratagemType.Faction:StratagemType.Hero;
        }
        public static bool TryGetEntry(string id,out StratagemSimulationData? r)=>Rows.TryGetValue(id,out r);
    }
    class StratagemCollectionSimulationData {
        public static StratagemCollectionSimulationData Stock=new();
        public Faction Faction=Faction.SpaceMarine;
        public List<string> StratagemIdentifiers=new();
        public static bool TryGetEntry(string id,out StratagemCollectionSimulationData r){r=Stock;return id=="strat_col_spm";}
    }
    class Part { public T? TryCast<T>() where T:class=>this as T; }
    class UnitBuildOptionSimulationData:Part{}
    class ResearchOptionSimulationData:Part{}
    class StructureSimulationData {
        public string Identifier="";
        public Faction Faction=>(Faction)9;
        public List<Part> SystemData=new();
        public static bool TryGetEntry(string key,out StructureSimulationData data){
            data=new StructureSimulationData{Identifier=key};
            (int units,int topics)=key.Split('_')[2] switch{
                "barracks"=>(4,3),"armoury"=>(4,5),"sanctum"=>(2,4),"chapterhouse"=>(0,5),"hq"=>(6,0),_=>(0,0)
            };
            for(int i=0;i<units;i++)data.SystemData.Add(new UnitBuildOptionSimulationData());
            for(int i=0;i<topics;i++)data.SystemData.Add(new ResearchOptionSimulationData());
            return true;
        }
    }
}
namespace KingArt.BattleLib.Stratagem {
    enum StratagemId { Invalid=-1 }
    enum StratagemType { Faction,Hero }
    record Skill(string Identifier,Lock Status){
        public object Pointer=>this;
        public int Spent,Cost,Remaining;
        public BattleSlotId BattleSlotId=>BattleSlotId.Local;
        public StratagemSimulationData Data=>StratagemSimulationData.Rows[Identifier];
    }
    class Commands {
        public object Pointer=>this;
        public List<Skill> Entries=new();
        public List<string> Calls=new();
        public List<BattleSlot> Inputs=new();
        public bool Refuse,CheckHero,RefuseCopy;
        public string Mask="",Phantom="",Unindexed="";
        public Action? OnLast;
        public void FillBattleSlotStratagemsInto(BattleSlotId slot,List<StratagemId> ids){
            for(int i=0;i<Entries.Count;i++)ids.Add((StratagemId)i);
        }
        public Skill GetStratagem(StratagemId id)=>Entries[(int)id];
        public bool TryGetStratagemIdByIdentifier(BattleSlotId side,string id,out StratagemId key){
            if(id==Phantom){key=(StratagemId)50;return true;}
            if(id==Unindexed){key=StratagemId.Invalid;return false;}
            key=(StratagemId)Entries.FindIndex(x=>x.Identifier==id);return key!=StratagemId.Invalid;
        }
        public void RegisterStratagemToBattleSlot(string id,BattleSlot slot){
            Calls.Add(id);
            Inputs.Add(slot);
            if(Refuse || (RefuseCopy && slot.Pointer!=new IntPtr(1)))return;
            var rule=StratagemSimulationData.Rows[id];
            if(CheckHero && rule.Type==StratagemType.Hero && !slot.ChosenHeroIdentifiers.Contains(rule.ConnectedHeroIdentifier))return;
            var status=slot.StratagemWhitelist.FirstOrDefault(x=>x.Identifier==id)?.Status??Lock.Hidden;
            Entries.Add(new(id,status));
            if(id=="strat_spm_attack_orbitalbeam")OnLast?.Invoke();
        }
        public bool TryGetStratagemForIdentifier(BattleSlotId side,string id,out Skill? item){
            if(id==Mask){item=null;return false;}
            item=Entries.Find(x=>x.Identifier==id);return item!=null;
        }
    }
}
namespace KingArt.BattleLib {
    class People {
        public BattleSlotId LocalBattleSlotId=BattleSlotId.Local;
        public BattleSlot Person=new();
        public BattleSlot GetBattleSlotById(BattleSlotId slot)=>Person;
    }
    class Resources {
        public bool Enabled=true;
        public bool StratagemsEnabledForBattleSlot(BattleSlotId side)=>Enabled&&side==BattleSlotId.Local;
    }
    record Build(string Identifier){
        public string StructureIdentifier=>Identifier.Replace("con_modkit_9_","");
        public bool Hidden=>false;
        public string Status=>"Visible";
    }
    class Buildings {
        public string Missing="none";
        public bool TryGetConstructionOptionByIdentifier(BattleSlotId side,string id,out Build row){
            row=new(id);return !id.Contains(Missing);
        }
    }
    class Battle {
        public Battle Pointer=>this;
        public bool _isMultiplayerGame;
        public People _battleParticipantSystem=new();
        public Resources _resourceSystem=new();
        public Commands _stratagemSystem=new();
        public Buildings _constructionSystem=new();
    }
}
