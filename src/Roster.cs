using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Assets.Code;
using Assets.Code.UI.com.kingart.dow.ui.Party;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using KingArt.BattleLib;
using KingArt.BattleLib.Combat;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Data.Conditions;
using KingArt.Data;
using KingArt.ListWrapper;
using KingArt.Ui.Public.MVVM;
using HeroIds=Il2CppSystem.Collections.Generic.List<string>;
using EntryList=Il2CppSystem.Collections.Generic.List<KingArt.Ui.Public.MVVM.DropDownImageEntry>;
using Cards=KingArt.Data.AbstractScriptableData<KingArt.Data.UnitData>;

namespace BlackTemplars;

internal static partial class Roster
{
    private static bool declared,refreshing,verifiedPicker;
    private static int uiThread;
    private static long nextPoll;
    private static readonly HashSet<string> notes=new();
    private static void Notice(string id,string message)
    {
        lock(notes){if(!notes.Add(id))return;}
        Plugin.Warn("Roster: "+message);
    }
    internal static bool Ready=>declared && Admission.Registered && published;
    private static MethodInfo Method(string type,string name)=>AccessTools.Method(
        Plugin.Kit.GetType("DoW4.ModKit."+type,true)!,name)??throw new MissingMethodException(type,name);
    internal static void Install(Harmony h)
    {
        BindRegistry();
        static HarmonyMethod Patch(string name)=>new(typeof(Roster),name);
        h.Patch(Method("Data.Factions","MakeSelectable"),prefix:Patch(nameof(SupplyHeroes)));
        h.Patch(Method("Data.StartingStructures","Preflight"),prefix:Patch(nameof(Preflight)));
        h.Patch(Method("Data.Factions","EnsureHeroes"),postfix:Patch(nameof(VerifyPicker)));
        h.Patch(Method("Data.UnitCloneStats","Apply"),postfix:Patch(nameof(Specialize)));
        h.Patch(Method("Visuals.Texts","TryGetText"),postfix:Patch(nameof(Translate)));
        h.Patch(AccessTools.Method(typeof(PlayerSlotViewModel),"RefreshFactionHeroes",new[]{typeof(bool)}),
            postfix:Patch(nameof(Refresh)));
    }

    // The 0.5.0 independent-faction installer passes Array.Empty even when heroes
    // are present in the JSON. Fill only the verified pack's own declaration.
    private static void SupplyHeroes(Faction __0,ref IEnumerable<string> __1,string __2)
    {
        if(!Plugin.OurPack || (int)__0!=Slot || __2!="blacktemplars")return;
        if(__1!=null && __1.Any() && !__1.SequenceEqual(Leaders))
            throw new InvalidOperationException("Commander picker already claimed.");
        __1=Leaders.ToArray();
        declared=true;
    }
    private static bool Preflight(Faction __0,ref string __1,ref bool __result)
    {
        if((int)__0!=Slot || !declared)return true;
        if(uiThread==0)uiThread=Environment.CurrentManagedThreadId;
        if(Admission.Registered && EnsureHeroes())return true;
        __1="Black Templars commander data not available";
        __result=false;
        return false;
    }
    private static bool Correct(HeroIds? ids)=>ids is {Count:1} && ids[0]==Helbrecht;
    private static void VerifyPicker(ScenarioConfig __0,object __1)
    {
        if(!Ready || __0==null || __1==null)return;
        try{
            if(AccessTools.Field(__1.GetType(),"Faction").GetValue(__1) is Faction side && (int)side==Slot){
                var table=__0.FactionsAvailableHeroes;
                if(table==null)return;
                if(!table.TryGetValue(side,out var row)||!Correct(row)){
                    var filtered=new HeroIds();
                    filtered.Add(Helbrecht);
                    table[side]=filtered;
                }
                if(!verifiedPicker && Correct(table[side])){
                    verifiedPicker=true;
                    Plugin.Info("Roster: High Marshal verified as sole lobby commander. Two officers reserved for the Keep.");
                }
            }
        }catch(Exception e){Notice("verify",e.GetBaseException().Message);}
    }

    // Never patch a generic dropdown shared by native factions. Repair a stale
    // local view only when the High Marshal can be identified unambiguously.
    private static void Refresh(PlayerSlotViewModel __instance)
    {
        if(refreshing || !Ready || __instance==null)return;
        try{
            var slot=__instance.AssignedSetupSlot;
            if(slot==null || !__instance.IsLocalPlayerSlot || !slot.IsOccupiedByLocalPlayer ||
               slot.IsOccupiedByAI || slot.BattleSetup==null || (int)slot.BattleSetup.ChosenFaction!=Slot)return;
            var game=__instance.ActiveSetup;
            if(game==null || game.SetupType!=GameSetupType.Skirmish || game.IsMultiplayer || game.IsRankedGame ||
               __instance.GameSetupService?.LocalSetupSlot?.Pointer!=slot.Pointer)return;
            var table=game.Scenario?.FactionsAvailableHeroes;
            if(table==null || !table.TryGetValue((Faction)Slot,out var ids) || !Correct(ids))return;
            var chosen=slot.BattleSetup.ChosenHeroIdentifiers;
            if(chosen is {Count:1} && chosen[0]!=Helbrecht){
                var corrected=new HeroIds();corrected.Add(Helbrecht);
                slot.BattleSetup.ChosenHeroIdentifiers=corrected;
                chosen=corrected;
                Notice("stale","Invalid local commander from previous faction reset to High Marshal.");
            }
            var picker=__instance.FactionHeroSetting;
            var rows=picker?.AvailableEntries;
            if(picker==null || rows==null || rows.Count is <1 or >16)return;
            DropDownImageEntry? leader=null;
            for(int i=0;i<rows.Count;i++){
                var entry=rows[i];
                if(entry==null)continue;
                int index=Index(entry.Text);
                if(index<0)index=Index(entry.TooltipTitle);
                if(index==0)leader??=entry;
            }
            if(leader==null||rows.Count==1||chosen is not {Count:1}||chosen[0]!=Helbrecht)return;
            var entries=new EntryList();
            entries.Add(leader);
            refreshing=true;
            picker.UpdateValues(entries,leader,!slot.MayChangeProperties);
        }catch(Exception e){Notice("refresh",e.GetBaseException().Message);}
        finally{refreshing=false;}
    }
    private static void Translate(string __0,ref string __1,bool __result)
    {
        if(__result && declared && Admission.Registered && __0!=null &&
           ChineseText.TryGetValue(__0,out var value) && Plugin.Chinese)__1=value;
    }
    // Retain only the native starter's hero row. The other two leaders
    // receive mutually exclusive, independently priced II / III offers.
    internal static void FilterKeep(List<UnitBuildOptionData> options)
    {
        string selected="";
        try{
            var battle=Battle.Instance;
            if(Ready && battle!=null && !battle._isMultiplayerGame)
                selected=Session.OfficerFor(battle.BattleSetup);
        }catch(Exception e){selected="";Notice("keep",e.GetBaseException().Message);}
        if(selected!=Helbrecht)selected="";
        for(int i=options.Count-1;i>=0;i--){
            var row=options[i];
            string? key=row?.SimulationData?.UnitIdentifier;
            // The only ordinary stock HQ order shell is used as a template,
            // never as a target. Only paired private Crusader rows may survive.
            if(key==Crusaders && row!.Id==Keep+"_"+Crusaders &&
                row.Unit?.Identifier==Crusaders && row.Unit.Faction==Faction.SpaceMarine)continue;
            if(Triad.Find(key) is {} seat){
                try{
                    if(Commissions.Bind(row!,selected,seat))continue;
                }catch(Exception e){Notice("seat-"+seat.Id,"Order skipped: "+e.GetBaseException().Message);}
                options.RemoveAt(i);continue;
            }
            // The real Marine captain keeps its original respawn and scenario gates.
            if(selected==Helbrecht && key==Donor(Helbrecht) && row!.Id==Keep+"_"+key &&
               row.Unit?.Identifier==key && row.Unit.Faction==Faction.SpaceMarine &&
               row.Unit.SimulationData?.IsHeroUnit==true)continue;
            options.RemoveAt(i);
        }
        Plugin.Info("Keep commander: "+(selected==""?"none":selected)+
            " | Crusader recruitment="+options.Any(r=>r.SimulationData.UnitIdentifier==Crusaders)+
            " | secondary offers="+options.Count(r=>Triad.Find(r.SimulationData.UnitIdentifier)!=null));
    }
    private static void Specialize(string __0,UnitSimulationData __1,UnitData __2,bool __3)
    {
        if(!declared || !Admission.Registered)return;
        var seat=Triad.Find(__0);
        bool castellan=seat?.Officer==Castellan;
        if(seat!=null&&!castellan){
            Commissions.Specialize(seat,__1,__2,__3);
            if(__3)RosterAbilityAudit.Inspect(seat,__1,__2);
            return;
        }
        if(!castellan&&__0 is not (Champion or Crusaders or Brethren))return;
        var id=__0;var sim=__1;var card=__2;
        if(sim.Faction!=Faction.SpaceMarine || !Cards.TryGetData(Donor(id),out var source) || source==null ||
           source.SimulationData==null || source.SimulationData.Pointer==sim.Pointer ||
           (__3 && (card.Pointer==source.Pointer || card.Identifier!=id || card.SimulationData?.Pointer!=sim.Pointer)))
            throw new InvalidOperationException("Unverified private template: "+id);
        var native=source.SimulationData.Models;
        var views=source.Models;
        if(native==null || views==null || native.Length!=views.Count || native.Length is <1 or >16 ||
           sim.GetVehicleMemberCount()!=0)throw new InvalidOperationException("Unpaired infantry: "+id);
        string[] models=new string[native.Length];
        int[] counts=new int[native.Length];
        for(int i=0;i<native.Length;i++){
            models[i]=native[i].ModelDataIdentifier;
            counts[i]=native[i].BaseAmount;
            if(views[i]?.Model?.Identifier!=models[i] || views[i].Amount!=counts[i])
                throw new InvalidOperationException("Model registry mismatch: "+id);
        }
        if(castellan&&(sim.IsHeroUnit||source.SimulationData.IsHeroUnit))
            throw new InvalidOperationException("Castellan requires a regular Terminator template.");
        int[] target=Formation(castellan?Castellan:id,models,counts);
        var data=new Il2CppReferenceArray<ModelDataAmount>(target.Count(n=>n>0));
        var cards=new Il2CppSystem.Collections.Generic.List<ModelAmount>();
        int j=0;
        for(int i=0;i<target.Length;i++){
            if(target[i]==0)continue;
            data[j++]=new ModelDataAmount(models[i],target[i]);
            if(__3)cards.Add(new ModelAmount{Model=views[i].Model,Amount=target[i]});
        }
        sim.Models=data;
        if(!castellan){
            sim.DefaultStyle=CombatStyle.Melee;
            sim.CombatStyleChange=CombatStyleChange.Forbidden;
            sim.IsMeleeSpecialist=true;
        }
        // ModKit passes the stock card during preflight, only a private card on publish.
        if(__3){card.Models=cards;card.DisplayName=Title(id,Plugin.Chinese);}
        if(!castellan&&(sim.DefaultStyle!=CombatStyle.Melee || sim.CombatStyleChange!=CombatStyleChange.Forbidden ||
           !sim.IsMeleeSpecialist) || sim.GetStaticMemberCount()!=target.Sum() || sim.Models.Length!=j ||
           (__3 && card.Models.Count!=j))throw new InvalidOperationException("Formation not applied: "+id);
        for(int i=0;__3 && i<j;i++)
            if(card.Models[i].Amount!=sim.Models[i].Amount || card.Models[i].Model.Identifier!=sim.Models[i].ModelDataIdentifier)
                throw new InvalidOperationException("Formation readback failed: "+id);
        if(__3&&castellan){
            LockCastellanWeapons(card,source);
            RosterAbilityAudit.Inspect(seat!,sim,card);
        }
        if(__3)Plugin.Info("Roster: "+id+" = "+string.Join(", ",data.Select(x=>x.Amount+"x "+x.ModelDataIdentifier)));
    }
    // The two squad upgrades replace the 700 HP sergeant with a 600 HP
    // trooper. Build fresh lists: the original squad and the other seat can
    // still share nested option objects with the shallow-cloned component.
    private static void LockCastellanWeapons(UnitData card,UnitData stock)
    {
        static UpgradeSlotsData Gear(UnitData u){
            var parts=u.UnitySystemData;
            UpgradeSlotsData? found=null;
            for(int i=0;i<parts.Count;i++){
                var slot=parts[i]?.TryCast<UpgradeSlotsData>();
                if(slot==null)continue;
                if(found!=null)throw new InvalidOperationException("Duplicate Terminator equipment");
                found=slot;
            }
            return found??throw new InvalidOperationException("Missing Terminator equipment");
        }
        var gear=Gear(card);
        var donor=Gear(stock);
        if(gear.Pointer==donor.Pointer||gear.SimulationData==null||gear.SimulationData.Pointer==donor.SimulationData.Pointer||
           gear.UpgradeSlots?.Count!=1||gear.SimulationData.UpgradeSlots?.Length!=1||
           gear.UpgradeSlots[0].SlotTag!="equipment"||gear.SimulationData.UpgradeSlots[0].SlotTag!="equipment"||
           gear.UpgradeSlots[0].PreInstalledUpgradeData!=null||!string.IsNullOrEmpty(gear.SimulationData.UpgradeSlots[0].PreInstalledUpgradeIdentifier))
            throw new InvalidOperationException("Unverified private Castellan loadout");
        var author=gear.UpgradeSlots[0];
        var sim=gear.SimulationData.UpgradeSlots[0];
        var allowed=new HashSet<string>{"upg_spm_terminator_assaultcannon","upg_spm_terminator_hvyflamer"};
        if(author.AvailableUpgradeOptions?.Count!=2||sim.AvailableUpgradeOptions?.Count!=2)
            throw new InvalidOperationException("Unexpected Terminator equipment options");
        for(int i=0;i<2;i++){
            string id=sim.AvailableUpgradeOptions[i].UpgradeDataIdentifier;
            if(!allowed.Remove(id)||author.AvailableUpgradeOptions[i].Upgrade?.Identifier!=id)
                throw new InvalidOperationException("Mismatched Terminator equipment: "+id);
        }
        var view=new UpgradeSlotList{_list=new()};
        view.Add(new UpgradeSlotData{SlotType=author.SlotType,SlotTag=author.SlotTag,
            IgnoreUpgradeActions=author.IgnoreUpgradeActions,AvailableUpgradeOptions=new UpgradeOptionList{_list=new()}});
        var rules=new Il2CppReferenceArray<UpgradeSlotSimulationData>(1);
        rules[0]=new UpgradeSlotSimulationData{SlotType=sim.SlotType,SlotTag=sim.SlotTag,
            IgnoreUpgradeActions=sim.IgnoreUpgradeActions,AvailableUpgradeOptions=new()};
        gear.UpgradeSlots=view;
        gear.SimulationData.UpgradeSlots=rules;
        if(gear.UpgradeSlots[0].AvailableUpgradeOptions.Count!=0||gear.SimulationData.UpgradeSlots[0].AvailableUpgradeOptions.Count!=0||
           donor.UpgradeSlots[0].AvailableUpgradeOptions.Count!=2||donor.SimulationData.UpgradeSlots[0].AvailableUpgradeOptions.Count!=2)
            throw new InvalidOperationException("Castellan equipment isolation failed");
        Plugin.Info($"[BT Castellan] {card.Identifier}: fixed storm bolter and power fist, options=0; stock=2.");
    }
    internal static void Tick()
    {
        if(!declared || !Admission.Registered)return;
        uiThread=Environment.CurrentManagedThreadId;
        if(nextPoll>Environment.TickCount64)return;
        nextPoll=Environment.TickCount64+1000;
        EnsureHeroes();
    }
    internal static void Stop()
    {
        declared=published=false;
        if(uiThread==Environment.CurrentManagedThreadId)Withdraw();
        nextPoll=0;
    }
}
