using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Assets.Code.UI.com.kingart.dow.ui.Party;
using DoW4.ModKit.Data;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using KingArt.BattleLib;
using KingArt.BattleLib.Combat;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Data.Conditions;
using KingArt.Data;
using KingArt.Ui.Public.MVVM;
using HeroIds=Il2CppSystem.Collections.Generic.List<string>;

namespace BlackTemplars;
public static class RosterCases
{
    public static int Run(string pack)=>Roster.Exercise(pack);
}
internal static partial class Roster
{
    private sealed class Rule{public Faction Faction=(Faction)9;}
    private static void Stock(string owner)
    {
        var card=new UnitData{Identifier=owner};
        UnitData.DataByName.Add(owner,card);
        var unit=card.SimulationData;
        var parts=new IAbstractSystemData[]{new HeroData(),new UIEntityData(),new ReviverData()};
        foreach(var part in parts){part.SimulationData=new AbstractSystemData();unit.SystemData.Add(part.SimulationData);}
        foreach(var part in parts.Reverse())card.UnitySystemData.Add(part);
        unit.Register(owner);
    }
    internal static int Exercise(string pack)
    {
        int n=0;
        void Check(bool condition,string key){
            if(!condition)throw new InvalidOperationException(key);
            n++;
        }
        Install(new Harmony());
        IEnumerable<string> selected=Array.Empty<string>();
        SupplyHeroes((Faction)7,ref selected,"ultramarines");
        Check(!selected.Any(),"foreign declaration");
        SupplyHeroes(Faction.SpaceMarine,ref selected,"blacktemplars");
        Check(!selected.Any(),"do not claim native lobby");
        foreach(var proposed in new[]{new[]{Grimaldus},new[]{Castellan},Officers,new[]{Donor(Helbrecht)}}){
            IEnumerable<string> existing=proposed;
            bool refused=false;
            try{SupplyHeroes((Faction)9,ref existing,"blacktemplars");}
            catch(InvalidOperationException){refused=true;}
            Check(refused&&existing.SequenceEqual(proposed),"reject a conflicting lobby declaration");
        }
        SupplyHeroes((Faction)9,ref selected,"blacktemplars");
        Check(selected.SequenceEqual(new[]{Helbrecht})&&Leaders.SequenceEqual(selected)&&Officers.Length==3,"fixed primary declaration");
        string message="";
        bool allowed=true;
        Check(!Preflight((Faction)9,ref message,ref allowed) && !allowed,"wait for donor tables");
        Check(Preflight((Faction)7,ref message,ref allowed),"never block peers");
        foreach(string id in Officers)Stock(Donor(id));
        Plugin.Fault=Helbrecht;
        Check(!EnsureHeroes() && !Ready,"injected partial leader registration failure");
        Check(UnitSimulationData.DataByName.Count==3 && UnitData.DataByName.Count==3 &&
            UnitSimulationData.SortedData.Writable.Count==3 && ComponentEntry.Balance==0,"all partial records removed");
        Plugin.Fault="";
        Check(EnsureHeroes() && Ready && ComponentEntry.Balance==3,"one registered leader set");
        Check(EnsureHeroes() && UnitSimulationData.DataByName.Count==4 && UnitData.DataByName.Count==4,"idempotence");
        foreach(string id in Officers.Where(id=>id!=Helbrecht))
            Check(!UnitData.DataByName.ContainsKey(id)&&!UnitSimulationData.DataByName.ContainsKey(id),"no second free leader");
        foreach(string id in Leaders){
            var donor=UnitData.DataByName[Donor(id)];
            var card=UnitData.DataByName[id];
            Check((int)card.Faction==9 && donor.Faction==Faction.SpaceMarine && card.Pointer!=donor.Pointer,"identity");
            for(int i=0;i<3;i++){
                var view=card.UnitySystemData[i].TryCast<IAbstractSystemData>();
                Check(view?.SimulationData.Pointer==card.SimulationData.SystemData[2-i].Pointer,"permuted simulation order");
                Check(view?.SimulationData.Pointer!=donor.UnitySystemData[i].SimulationData.Pointer,"donor isolation");
            }
        }
        var game=new ScenarioConfig();
        const string librarian="unit_spm_chflibruniq_default";
        var stockIds=new HeroIds{librarian};
        game.FactionsAvailableHeroes[Faction.SpaceMarine]=stockIds;
        game.FactionsAvailableHeroes[(Faction)9]=stockIds;
        VerifyPicker(game,new Rule());
        Check(Correct(game.FactionsAvailableHeroes[(Faction)9])&&game.FactionsAvailableHeroes[(Faction)9].Single()==Helbrecht &&
            stockIds.Single()==librarian && game.FactionsAvailableHeroes[Faction.SpaceMarine]==stockIds,"scenario row isolation");
        foreach(bool chinese in new[]{false,true}){
            Plugin.Chinese=chinese;
            Check(EnsureHeroes(),"language recheck");
            using var spec=JsonDocument.Parse(System.IO.File.ReadAllBytes(pack));
            var text=spec.RootElement.GetProperty("ops").EnumerateArray().Single(o=>o.GetProperty("op").GetString()=="setText").GetProperty("texts");
            foreach(var pair in ChineseText){
                string english=pair.Key=="faction_9_name"?"Black Templars":text.GetProperty(pair.Key).GetString()!;
                string ui=english;
                Translate(pair.Key,ref ui,true);
                Check(!string.IsNullOrWhiteSpace(ui) && ui==(chinese?pair.Value:english),pair.Key);
            }
            foreach(string officer in Leaders){
                Check(UnitData.DataByName[officer].DisplayName==Title(officer,chinese),"card language");
                foreach(string chosen in new[]{officer,librarian,Castellan,Grimaldus,Donor(Helbrecht)}){
                    var vm=new PlayerSlotViewModel();
                    vm.ActiveSetup.Scenario=game;
                    vm.GameSetupService.LocalSetupSlot=vm.AssignedSetupSlot;
                    vm.AssignedSetupSlot.BattleSetup.ChosenHeroIdentifiers.Add(chosen);
                    var picker=vm.FactionHeroSetting;
                    foreach(var id in Officers.Reverse())picker.AvailableEntries.Add(new DropDownImageEntry{Text=Title(id,chinese)});
                    picker.AvailableEntries.Add(new DropDownImageEntry{Text=librarian});
                    vm.ActiveSetup.IsMultiplayer=true;
                    Refresh(vm);
                    Check(picker.AvailableEntries.Count==4 && vm.AssignedSetupSlot.BattleSetup.ChosenHeroIdentifiers[0]==chosen,"network guard");
                    vm.ActiveSetup.IsMultiplayer=false;
                    Refresh(vm);
                    Check(picker.AvailableEntries.Select(e=>Index(e.Text)).SequenceEqual(new[]{0}),"fixed dropdown");
                    Check(picker.Selected.Text==Title(Helbrecht,chinese) &&
                        vm.AssignedSetupSlot.BattleSetup.ChosenHeroIdentifiers.Single()==Helbrecht,"fixed selection or stale correction");
                }
            }
        }
        foreach(var choice in Officers.Concat(new[]{librarian,""})){
            var slot=new Choice();
            if(choice!="")slot.ChosenHeroIdentifiers.Add(choice);
            Battle.Instance.BattleSetup.Slots=new List<Choice>{slot};
            var gate=new IsHeroUnspawnedSimulationData{UnitIdentifier=Donor(Helbrecht)};
            var label=new IsHeroUnspawnedConditionData{SimulationData=gate,HeroUnit=UnitData.DataByName[Donor(Helbrecht)]};
            var rows=new List<UnitBuildOptionData>{
                new(){SimulationData={UnitIdentifier="unit_spm_infiltrat_boltcarbine_default"}},
                new(){Id=Keep+"_"+Crusaders,SimulationData={UnitIdentifier=Crusaders},Unit=new UnitData{Identifier=Crusaders,SimulationData={Faction=Faction.SpaceMarine}}},
                new(){Id=Keep+"_"+Crusaders,SimulationData={UnitIdentifier=Crusaders},Unit=new UnitData{Identifier=Crusaders,SimulationData={Faction=(Faction)9}}},
                new(){Id=Keep+"_"+Helbrecht,SimulationData={UnitIdentifier=Helbrecht},Unit=UnitData.DataByName[Helbrecht]},
                new(){Id=Keep+"_"+Donor(Helbrecht),SimulationData={UnitIdentifier=Donor(Helbrecht)},Unit=UnitData.DataByName[Donor(Castellan)]},
                new(){Id="foreign_hq_"+Donor(Helbrecht),SimulationData={UnitIdentifier=Donor(Helbrecht)},Unit=UnitData.DataByName[Donor(Helbrecht)]},
                new(){Id=Keep+"_"+Donor(Helbrecht),SimulationData={UnitIdentifier=Donor(Helbrecht)},Unit=new UnitData{Identifier=Donor(Helbrecht),SimulationData={IsHeroUnit=false}}},
                new(){Id=Keep+"_"+Donor(Helbrecht),SimulationData={UnitIdentifier=Donor(Helbrecht)},Unit=new UnitData{Identifier=Donor(Helbrecht),SimulationData={Faction=(Faction)9}}},
                new(){Id=Keep+"_"+Crusaders,SimulationData={UnitIdentifier=Crusaders},Unit=new UnitData{Identifier="unit_spm_infiltrat_boltcarbine_default"}}
            };
            foreach(var id in Officers.Select(Donor)){
                var row=new UnitBuildOptionData{Id=Keep+"_"+id,Unit=UnitData.DataByName[id]};
                row.SimulationData.UnitIdentifier=id;
                row.SimulationData.Conditions=new Il2CppReferenceArray<AbstractConditionData>(1){[0]=gate};
                row.Conditions.Add(label);
                rows.Add(row);
            }
            FilterKeep(rows);
            Check(rows[0].SimulationData.UnitIdentifier==Crusaders && rows[0].Unit.Identifier==Crusaders,"HQ publishes only the verified line option");
            Check(rows.Count==(choice==Helbrecht?2:1),"one or zero commander options");
            Check(rows[0].Unit.Faction==Faction.SpaceMarine,"battle identity only");
            if(rows.Count>1){
                var current=rows[1].Conditions[0].TryCast<IsHeroUnspawnedConditionData>();
                Check(rows[1].Unit.Identifier==Donor(Helbrecht) && current.HeroUnit.Identifier==Donor(Helbrecht) &&
                    current.SimulationData.UnitIdentifier==Donor(Helbrecht),"native hero gate binding");
                Check(current.SimulationData.Pointer==rows[1].SimulationData.Conditions[0].Pointer,"paired gate pointers");
                Check(gate.UnitIdentifier==Donor(Helbrecht) && current.Pointer==label.Pointer && current.SimulationData.Pointer==gate.Pointer,"retain native condition unchanged");
            }
        }
        foreach(var id in new[]{Champion,Brethren,Crusaders}){
            int expected=id==Champion?1:id==Brethren?4:8;
            foreach(bool reversed in new[]{true,false})
            foreach(bool named in new[]{true,false})
            foreach(bool publish in new[]{true,false}){
                var source=new UnitData{Identifier=Donor(id)};
                var unit=source.SimulationData;
                unit.Models=new Il2CppReferenceArray<ModelDataAmount>(2);
                int lead=reversed?0:1;
                string token=named?"shoulder_sgt":"duelist";
                for(int i=0;i<2;i++){
                    var name=i==lead?token:"regular";
                    int count=i==lead?1:4;
                    unit.Models[i]=new ModelDataAmount(name,count);
                    source.Models.Add(new ModelAmount{Model=new ModelData{Identifier=name},Amount=count});
                }
                UnitData.DataByName[source.Identifier]=source;
                var wrong=new UnitSimulationData{Faction=(Faction)9};
                bool refused=false;
                try{Specialize(id,wrong,publish?new UnitData{Identifier=id,SimulationData=wrong}:source,publish);}
                catch(InvalidOperationException){refused=true;}
                Check(refused&&!wrong.IsMeleeSpecialist,"lobby faction must not enter combat unit adaptation");
                var sim=new UnitSimulationData{Faction=Faction.SpaceMarine};
                var card=publish?new UnitData{Identifier=id,SimulationData=sim}:source;
                Specialize(id,sim,card,publish);
                Check(sim.GetStaticMemberCount()==expected && sim.Models.Single(m=>m.ModelDataIdentifier==token).Amount==1,"one sergeant");
                Check(sim.DefaultStyle==CombatStyle.Melee && sim.CombatStyleChange==CombatStyleChange.Forbidden && sim.IsMeleeSpecialist,"melee lock");
                Check(unit.GetStaticMemberCount()==5 && source.Models.Sum(x=>x.Amount)==5 && !unit.IsMeleeSpecialist,"stock read-only");
                if(publish)Check(card.Models.Sum(x=>x.Amount)==expected && card.Models.Count==sim.Models.Length,"simulation and author agree");
            }
        }
        foreach(string bad in new[]{Champion,"unrelated"}){
            bool rejected=false;
            try{Formation(bad,new[]{"regular","unknown"},new[]{2,2});}catch(ArgumentException){rejected=true;}
            Check(rejected,"reject unidentifiable source");
        }
        WeaponProfile(Champion,out float sword,out int ap,out float ranged);
        Check(sword==2.15f && ap==3 && ranged==.05f,"black sword");
        WeaponProfile(Crusaders,out sword,out ap,out ranged);
        Check(sword==.95f&&ap==0&&ranged==.15f,"eight-model chainsword pressure");
        WeaponProfile("other",out sword,out ap,out ranged);
        Check(sword==1 && ap==0 && ranged==1,"neutral weapon");
        Stop();
        Check(!Ready && ComponentEntry.Balance==0 && UnitSimulationData.DataByName.Count==3 &&
            Officers.All(id=>!UnitData.DataByName.ContainsKey(id)),"unload restores private exports");
        return n;
    }
}
