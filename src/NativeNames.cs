using System;
using System.Collections.Generic;
using HarmonyLib;
using KingArt.BattleLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Entities;
using KingArt.BattleLib.Factions;
using KingArt.Data;
using UnityEngine;
using UnityEngine.InputSystem;
using Card=KingArt.UI.DataBindingItems.InGameHud.InfoCard.InfoCardViewModel;
using Item=KingArt.UI.DataBindingItems.InGameHud.Construction.ConstructionItemViewModel;
using Tip=KingArt.UI.DataBindingItems.InGameHud.ContextMenuTooltipViewModel;

namespace BlackTemplars;

// The Patch 2 InfoCard binds the visible synopsis to EntityBulletPoints.
// Never edit a shared UIEntityData, localized entry, portrait or button.
internal static class NativeNames
{
    private const string Hero="unit_spm_termcptuniq_default";
    private delegate bool Lookup(string key,out string value);
    private sealed record Words(string Title,string Role,string Body);
    private sealed record Lease(Card View,int Entity,string Id,bool Chinese,Words Before,Words Applied);
    private sealed record Hover(Item Item,Tip Tip,string Id,string Native,string Applied,string Body,string Icon,bool Chinese);
    private static readonly HashSet<string> reported=new(StringComparer.Ordinal);
    private static readonly HashSet<IntPtr> entered=new();
    private static Hover? hover;
    private static IntPtr focus;
    private static int main,retries;
    private static Lookup? english;
    private static Card? observed;
    private static Lease? lease;
    private static bool writing,warned;
    private static long next;

    internal static void Install(Harmony h)
    {
        main=Environment.CurrentManagedThreadId;
        try{
            var table=Plugin.Kit.GetType("DoW4.ModKit.Visuals.Texts");
            if(table!=null)english=AccessTools.Method(table,"TryGetText",new[]{typeof(string),typeof(string).MakeByRefType()})
                ?.CreateDelegate<Lookup>();
            foreach(string method in new[]{nameof(Card.Cleanup),nameof(Card.Reset)})
                h.Patch(AccessTools.Method(typeof(Card),method,Type.EmptyTypes),
                    prefix:new HarmonyMethod(typeof(NativeNames),nameof(Release)));
            h.Patch(AccessTools.Method(typeof(Card),nameof(Card.RefreshSelection),Type.EmptyTypes),
                postfix:new HarmonyMethod(typeof(NativeNames),nameof(Selected)){priority=Priority.Last});
            h.Patch(AccessTools.Method(typeof(Item),nameof(Item.OnHovered),new[]{typeof(bool)}),
                postfix:new HarmonyMethod(typeof(NativeNames),nameof(Hovered)){priority=Priority.Last});
            h.Patch(AccessTools.Method(typeof(Item),nameof(Item.UpdateToolTip),new[]{typeof(bool)}),
                prefix:new HarmonyMethod(typeof(NativeNames),nameof(AllowRefresh)),
                postfix:new HarmonyMethod(typeof(NativeNames),nameof(Refreshed)){priority=Priority.Last});
            Plugin.Info("[BT Names] selected text and construction tooltip hooks installed.");
        }catch(Exception e){Warn(e);}
    }

    private static string? Key(string id)=>id switch{
        Hero=>"unit_bt_helbrecht",
        "bdg_spm_hq_s1"=>"bdg_bt_hq_s1",
        "bdg_spm_production1_s1" or "bdg_spm_production1_s2"=>"bdg_bt_barracks_s1",
        "bdg_spm_production2_s1" or "bdg_spm_production2_s2"=>"bdg_bt_armoury_s1",
        "bdg_spm_production3_s1" or "bdg_spm_production3_s2"=>"bdg_bt_sanctum_s1",
        "bdg_spm_researchcenter_s1"=>"bdg_bt_chapterhouse_s1",
        "bdg_spm_redeployment_s1"=>"bdg_bt_redeployment_s1",
        "bdg_spm_turretsmall_base_s1" or "bdg_spm_turretsmall_twinlastalon_s1"=>"bdg_bt_turret_s1",
        "bdg_spm_turretlarge_base_s1" or "bdg_spm_turretlarge_heavyflamer_s1"=>"bdg_bt_tower_s1",
        _=>null
    };

    private static bool Local(Card card,int entity,string id)
    {
        var b=Session.Battle;
        var view=Session.View;
        if(!Session.Active||b==null||view==null||b._isMultiplayerGame||Battle.Instance?.Pointer!=b.Pointer||
           card.Game?._battle?.Pointer!=b.Pointer||card.Game.IsMultiplayerGame)return false;
        var side=view.LocalPlayerBattleSlotId;
        if((int)side<=0||Session.Slot!=(int)side||card.Game.LocalPlayerBattleSlotId!=side||
           ((int)card._battleSlotId>0&&card._battleSlotId!=side)||!NativeChapter.Owns(b,side))return false;
        var picks=view.GetSelectionActor(view.LocalPlayerId)?.SelectedEntities;
        if(picks==null||picks.Count!=1||picks[0]!=entity||!view.EntitySystemActor.TryGetActor(entity,out var actor)||
           actor==null||actor.Type!=card._entityType||actor.EntityId!=entity||actor.BattleSlotId!=side||actor.Identifier!=id)return false;
        if(id==Hero)return actor.Type==EntityType.Unit&&b._unitSystem.TryGetUnit(entity,out Unit unit)&&unit!=null&&
            !unit.IsMarkedForDelayedDeath&&unit.EntityId==entity&&unit.Identifier==id&&unit.BattleSlotId==side&&
            unit.Data?.IsHeroUnit==true&&unit.Data.Faction==Faction.SpaceMarine&&unit.Data.Identifier==id;
        var structures=b._structureSystem;
        return actor.Type==EntityType.Structure&&structures.IsStructure(entity,out var s)&&
            structures.GetBattleSlotId(s)==side&&structures.GetIdentifier(s)==id;
    }

    private static void Note(string id,string message)
    {
        if(reported.Count<96&&reported.Add(id))Plugin.Info("[BT Names] "+message);
    }

    // Read the concrete owner's component list. Patch 2's generic lookup
    // has an incompatible IL2CPP type constraint for UIEntityData.
    private static UIEntityData? Source(string id)
    {
        var rows=id==Hero?
            UnitData.TryGetData(id,out var unit)&&unit!=null&&unit.Identifier==id&&unit.Faction==Faction.SpaceMarine?
                unit.UnitySystemData:null:
            StructureData.TryGetData(id,out var building)&&building!=null&&building.Identifier==id&&building.Faction==Faction.SpaceMarine?
                building.UnitySystemData:null;
        if(rows==null||rows.Count is <1 or >256)return null;
        UIEntityData? match=null;
        for(int i=0;i<rows.Count;i++){
            var candidate=rows[i]?.TryCast<UIEntityData>();
            if(candidate==null)continue;
            if(match!=null)return null;
            match=candidate;
        }
        return match;
    }
    internal static string? Read(string key,bool chinese)=>chinese?Roster.ChineseText.GetValueOrDefault(key):
        english!=null&&english(key,out string value)?value:null;

    private static Words? Translate(Card card,string id,string key,bool chinese,Words before)
    {
        var ui=Source(id);
        if(ui==null||card.Localization==null){
            Note("missing:"+id,"no paired UI component: "+id);
            return null;
        }
        string Pick(string current,Func<string> original,string suffix){
            try{
                var text=Read(key+suffix,chinese);
                var native=original();
                if(!string.IsNullOrWhiteSpace(text)&&!string.IsNullOrWhiteSpace(current)&&!string.IsNullOrWhiteSpace(native)&&
                   StockText.Read(card.Localization,native)==current)return text;
            }catch(Exception e){Warn(e);}
            return current;
        }
        return new Words(Pick(before.Title,()=>ui.LocaKeyName,"_name"),
            Pick(before.Role,()=>ui.LocaKeyRole,"_role"),Pick(before.Body,()=>ui.LocaKeyDescription,"_description"));
    }

    // The HUD tooltip is shared. Only an actual pointer enter may claim a title.
    private static bool? Inside(Item item)
    {
        if(!Application.isFocused||Mouse.current is not {} mouse)return null;
        var rect=item.RectTransform;
        if(rect==null||!rect.gameObject.activeInHierarchy)return false;
        var canvas=rect.GetComponentInParent<Canvas>();
        if(canvas==null||!canvas.isActiveAndEnabled)return null;
        var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
        if(camera==null&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay)return null;
        return RectTransformUtility.RectangleContainsScreenPoint(rect,mouse.position.ReadValue(),camera);
    }
    private static bool Menu(Item item,out Tip tip,out string id)
    {
        tip=null!;id="";
        if(!Session.Active||Session.View is not {} view||Session.Battle is not {} battle||
           battle._isMultiplayerGame||Battle.Instance?.Pointer!=battle.Pointer||item==null||
           !item._hasOptionSet||item._tooltip is not {} shared||shared.Game?._battle?.Pointer!=battle.Pointer||
           shared.Game.IsMultiplayerGame||item._setOptionActor is not {} actor||item._setOptionData is not {} data||
           data.SimulationData is not {} sim||sim.Faction!=Faction.SpaceMarine||data.PreviewStructure is not {} preview||
           preview.Faction!=Faction.SpaceMarine||sim.StructureIdentifier!=preview.Identifier)return false;
        var side=view.LocalPlayerBattleSlotId;
        if((int)side<=0||Session.Slot!=(int)side||actor.BattleSlotId!=side||shared.Game.LocalPlayerBattleSlotId!=side||
           !NativeChapter.Owns(battle,side))return false;
        id=preview.Identifier;
        if(id==Hero||Key(id)==null||!id.EndsWith("_s1",StringComparison.Ordinal)||
           actor.Identifier!="con_"+id[4..]||data.Identifier!=actor.Identifier)return false;
        tip=shared;
        return true;
    }
    private static void RestoreHover()
    {
        var old=hover;hover=null;
        if(old!=null&&old.Tip.Title==old.Applied&&old.Tip.Description==old.Body&&old.Tip.Icon==old.Icon&&
           old.Native!=old.Applied)old.Tip.Title=old.Native;
    }
    private static bool AllowRefresh(Item __instance)
    {
        if(Environment.CurrentManagedThreadId!=main||!Session.Active||__instance==null||!entered.Contains(__instance.Pointer))return true;
        try{
            if(!__instance.IsHovered||__instance.IsFocused||!Menu(__instance,out _,out _)||Inside(__instance)!=false)return true;
            Note("off-pointer","skipped stale off-pointer build tooltip refresh");
            return false;
        }catch(Exception e){Warn(e);return true;}
    }
    private static void Hovered(Item __instance,bool __0)
    {
        if(Environment.CurrentManagedThreadId!=main||__instance==null)return;
        try{
            if(!__0){
                entered.Remove(__instance.Pointer);
                if(focus==__instance.Pointer){focus=IntPtr.Zero;RestoreHover();}
                return;
            }
            if(!Menu(__instance,out _,out _))return;
            if(entered.Count<32)entered.Add(__instance.Pointer);
            if(Inside(__instance)!=true)return;
            RestoreHover();
            focus=__instance.Pointer;
            Paint(__instance);
        }catch(Exception e){Warn(e);}
    }
    private static void Refreshed(Item __instance)
    {
        if(Environment.CurrentManagedThreadId!=main||focus==IntPtr.Zero||__instance?.Pointer!=focus)return;
        try{Paint(__instance);}catch(Exception e){Warn(e);}
    }
    private static void Paint(Item item)
    {
        if(!Menu(item,out var tip,out var id)||!item.IsHovered||Inside(item)!=true||!tip.Show||tip._hideRequested)return;
        if(hover is {} old&&old.Tip.Pointer==tip.Pointer&&old.Id==id&&tip.Title==old.Applied&&old.Chinese==Plugin.Chinese)return;
        if(string.IsNullOrWhiteSpace(item.Title)||tip.Title!=item.Title||Key(id) is not {} key||
           Source(id) is not {} ui||StockText.Read(item.Localization,ui.LocaKeyName)!=tip.Title)return;
        var name=Read(key+"_name",Plugin.Chinese);
        if(string.IsNullOrWhiteSpace(name))return;
        hover=new Hover(item,tip,id,tip.Title,name,tip.Description,tip.Icon,Plugin.Chinese);
        if(tip.Title!=name)tip.Title=name;
        Note("build:"+id+Plugin.Chinese,$"construction {id} title={tip.Title} confirmed={tip.Title==name}");
    }
    private static void CheckHover()
    {
        if(hover is not {} old)return;
        if(old.Item.Pointer!=focus||!old.Item.IsHovered||!old.Tip.Show||old.Tip._hideRequested||
           Inside(old.Item)!=true||!Menu(old.Item,out var tip,out var id)||id!=old.Id||tip.Pointer!=old.Tip.Pointer||
           tip.Title!=old.Applied||tip.Icon!=old.Icon||tip.Description!=old.Body){
            focus=IntPtr.Zero;RestoreHover();return;
        }
        if(old.Chinese!=Plugin.Chinese){RestoreHover();Paint(old.Item);}
    }

    private static void Selected(Card __instance)
    {
        if(writing||Environment.CurrentManagedThreadId!=main)return;
        ClearCard();
        if(__instance==null||!Session.Pending)return;
        observed=__instance;
        retries=3;
        Tick();
    }
    private static void Release(Card __instance)
    {
        if(!writing&&Environment.CurrentManagedThreadId==main&&__instance!=null&&observed?.Pointer==__instance.Pointer)ClearCard();
    }
    private static void Warn(Exception e)
    {
        if(!warned){warned=true;Plugin.Warn("[BT Names] "+e.GetBaseException().Message);}
    }
    private static void Restore()
    {
        var old=lease;
        lease=null;
        if(old==null)return;
        var v=old.View;
        if(v._mainSelectionEntityId!=old.Entity||v._entityIdentifier!=old.Id)return;
        writing=true;
        try{
            if(old.Before.Title!=old.Applied.Title&&v.EntityName==old.Applied.Title)v.EntityName=old.Before.Title;
            if(old.Before.Role!=old.Applied.Role&&v.EntityRole==old.Applied.Role)v.EntityRole=old.Before.Role;
            if(old.Before.Body!=old.Applied.Body&&v.EntityBulletPoints==old.Applied.Body)v.EntityBulletPoints=old.Before.Body;
        }finally{writing=false;}
    }
    private static void ClearCard()
    {
        if(writing||Environment.CurrentManagedThreadId!=main)return;
        observed=null;next=0;
        try{Restore();}catch(Exception e){Warn(e);}
    }

    internal static void Clear()
    {
        if(writing||Environment.CurrentManagedThreadId!=main)return;
        ClearCard();
        focus=IntPtr.Zero;entered.Clear();reported.Clear();
        try{RestoreHover();}catch(Exception e){Warn(e);}
    }

    internal static void Tick()
    {
        if(writing||Environment.CurrentManagedThreadId!=main)return;
        if(!Session.Pending){Clear();return;}
        if(!Session.Active){if(lease!=null||hover!=null)Clear();return;}
        try{CheckHover();}catch(Exception e){Warn(e);}
        if(observed is not {} card)return;
        try{
            long now=Environment.TickCount64;
            if(now<next&&(lease==null||lease.Chinese==Plugin.Chinese))return;
            next=now+150;
            int entity=card._mainSelectionEntityId;
            var id=card._entityIdentifier;
            if(entity<0||!card.ShowInfoCard||Key(id) is not {} key){ClearCard();return;}
            if(!Local(card,entity,id)){
                if(lease!=null||--retries==0)ClearCard();
                return;
            }
            bool chinese=Plugin.Chinese;
            if(lease is {} previous){
                if(previous.Entity!=entity||previous.Id!=id){ClearCard();return;}
                if(previous.Chinese==chinese)return;
                Restore();
            }
            var before=new Words(card.EntityName,card.EntityRole,card.EntityBulletPoints);
            if(Translate(card,id,key,chinese,before) is not {} applied){ClearCard();return;}
            lease=new Lease(card,entity,id,chinese,before,applied);
            writing=true;
            try{
                if(before.Title!=applied.Title)card.EntityName=applied.Title;
                if(before.Role!=applied.Role)card.EntityRole=applied.Role;
                if(before.Body!=applied.Body)card.EntityBulletPoints=applied.Body;
                Note("card:"+id+chinese,$"entity={entity} selected {id} title={card.EntityName} role={card.EntityRole} synopsisReplaced={before.Body!=applied.Body&&card.EntityBulletPoints==applied.Body}");
            }finally{writing=false;}
        }catch(Exception e){ClearCard();Warn(e);}
    }
}
