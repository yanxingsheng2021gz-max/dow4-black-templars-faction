using System;
using System.Collections.Generic;
using HarmonyLib;
using KingArt.BattleLib;
using Card=KingArt.UI.DataBindingItems.InGameHud.ProductionUnitsViewModel;

namespace BlackTemplars;

// Give the original production control the right three strings before it
// builds its native popup. Keep the unit, shared data and price rows intact.
internal static class RecruitText
{
    private sealed record Words(string Title,string Role,string Body);
    private sealed record Frame(string Id,int Site,Words Original,Words Text,bool Entered);
    private static readonly HashSet<string> logged=new();
    private static int main;
    private static bool warned;
    internal static void Install(Harmony h)
    {
        main=Environment.CurrentManagedThreadId;
        try{
            h.Patch(AccessTools.DeclaredMethod(typeof(Card),nameof(Card.OnHovered),new[]{typeof(bool)}),
                prefix:new HarmonyMethod(typeof(RecruitText),nameof(Hover)),
                finalizer:new HarmonyMethod(typeof(RecruitText),nameof(Leave)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Card),nameof(Card.UpdateToolTip),Type.EmptyTypes),
                prefix:new HarmonyMethod(typeof(RecruitText),nameof(Refresh)),
                finalizer:new HarmonyMethod(typeof(RecruitText),nameof(Leave)));
        }catch(Exception e){Warn(e);}
    }
    private static void Warn(Exception e){
        if(!warned){warned=true;Plugin.Warn("[BT Recruit] "+e.GetBaseException().Message);}
    }
    private static void Hover(Card __instance,bool __0,out Frame? __state){
        __state=null;
        if(__0)Enter(__instance,true,out __state);
    }
    private static void Refresh(Card __instance,out Frame? __state)=>Enter(__instance,false,out __state);
    private static void Enter(Card card,bool entered,out Frame? frame)
    {
        frame=null;
        if(Environment.CurrentManagedThreadId!=main||!Session.Active||card==null)return;
        try{
            var b=Session.Battle;
            var view=Session.View;
            var module=card._module;
            var option=card.ProductionOptionActor;
            if(b==null||view==null||b._isMultiplayerGame||b.Pointer!=Battle.Instance?.Pointer||
               module==null||option==null||card._tooltip==null)return;
            int site=module._currentlySelectedStructureEntityId;
            var side=view.LocalPlayerBattleSlotId;
            if(site<=0||module._producerActor?.EntityId!=site||(int)side!=Session.Slot||
               !NativeChapter.Owns(b,side)||!b._structureSystem.IsStructure(site,out var structure))return;
            var native=b._structureSystem.GetIdentifier(structure);
            if(!NativeProduction.TryPanel(b._productionSystem,site,side,native,out string owner))return;
            string id=option.Identifier;
            bool marshal=id==NativeChapter.Captain||id==Roster.Helbrecht;
            if(string.IsNullOrEmpty(id)||!marshal&&!id.StartsWith("unit_bt_",StringComparison.Ordinal))return;
            if(marshal&&(owner!="bdg_bt_hq_s1"||Session.Hero!=Roster.Helbrecht))return;
            string key=marshal?Roster.Helbrecht:id;
            bool zh=Plugin.Chinese;
            var title=NativeNames.Read(key+"_name",zh);
            var role=NativeNames.Read(key+"_role",zh);
            var body=NativeNames.Read(key+"_description",zh);
            if(string.IsNullOrWhiteSpace(title)||string.IsNullOrWhiteSpace(role)||string.IsNullOrWhiteSpace(body))return;
            var old=new Words(card._tooltipTitle,card._tooltipSubtitle,card._tooltipDescription);
            var text=new Words(title,role,body);
            frame=new Frame(id,site,old,text,entered);
            card._tooltipTitle=title;
            card._tooltipSubtitle=role;
            card._tooltipDescription=body;
        }catch(Exception e){Warn(e);}
    }
    private static void Leave(Card __instance,Frame? __state)
    {
        if(__state is not {} f||__instance==null)return;
        try{
            if(__instance.ProductionOptionActor?.Identifier!=f.Id)return;
            var text=f.Text;
            var old=f.Original;
            if(__instance._tooltipTitle==text.Title)__instance._tooltipTitle=old.Title;
            if(__instance._tooltipSubtitle==text.Role)__instance._tooltipSubtitle=old.Role;
            if(__instance._tooltipDescription==text.Body)__instance._tooltipDescription=old.Body;
            var tip=__instance._tooltip;
            if(!Session.Active||__instance._module?._currentlySelectedStructureEntityId!=f.Site||
               (!f.Entered&&!__instance.IsHovered)||tip==null||!tip.Show||tip._hideRequested||
               tip.Title!=text.Title&&tip.Title!=old.Title)return;
            // Some paths re-read the donor inside UpdateToolTip. Preserve any
            // appended condition text and let native layout handle the rest.
            if(tip.Title==old.Title)tip.Title=text.Title;
            if(tip.Subtitle==old.Role)tip.Subtitle=text.Role;
            if(!string.IsNullOrEmpty(old.Body)&&tip.Description?.Contains(old.Body,StringComparison.Ordinal)==true)
                tip.Description=tip.Description.Replace(old.Body,text.Body,StringComparison.Ordinal);
            if(logged.Add(f.Id+Plugin.Chinese))Plugin.Info($"[BT Recruit] {f.Id} title={tip.Title} role={tip.Subtitle} body={tip.Description?.Contains(text.Body)==true}");
        }catch(Exception e){Warn(e);}
    }
}
