using System;
using System.Collections.Generic;
using HarmonyLib;
using KingArt.BattleLib;
using KingArt.BattleLib.Entities;
using KingArt.GameCore.Services;
using KingArt.UI.DataBindingItems.InGameHud;
using KingArt.UI.DataBindingItems.InGameHud.Research;
using ValueRow=KingArt.Ui.Public.Services.TooltipValueLineViewModel;

namespace BlackTemplars;

// The button and the shared hover popup are different view models.
internal static class ChapterTechText
{
    private const string Advance="res_spm_stealth_strength_1",Discipline="res_spm_vanguard_armor_1",
        Vehicles="res_spm_veterancy_production2_1",Infantry="res_spm_veterancy_common_1",
        Cry="abi_spm_termcptuniq_battlecry";
    private sealed record Words(string Title,string Body,string TipTitle,string TipBody);
    private sealed record Item(ResearchItemViewModel View,int Entity,string Id,bool Chinese,Words Before,Words Applied,long Next);
    private sealed record Skill(UpgradeSlotItemViewModel View,int Entity,string Text,string Suffix);
    private static readonly Dictionary<string,Item> items=new(StringComparer.Ordinal);
    private static readonly HashSet<string> reported=new(StringComparer.Ordinal);
    private static Skill? skill;
    private static ResearchItemViewModel? hovered;
    private sealed record Popup(ContextMenuTooltipViewModel Tip,string Title,string Body,string AppliedTitle,string AppliedBody);
    private sealed record Row(ValueRow View,string Label,string Value,bool Icon,string AppliedLabel,string AppliedValue);
    private static Popup? popup;
    private static Row? row;
    private static int main;
    private static bool warned,writing;

    internal static void Install(Harmony h)
    {
        main=Environment.CurrentManagedThreadId;
        static HarmonyMethod Hook(string name)=>new(typeof(ChapterTechText),name);
        h.Patch(AccessTools.Method(typeof(ResearchItemViewModel),nameof(ResearchItemViewModel.Update),new[]{typeof(UpdateInfo)}),
            postfix:Hook(nameof(Updated)));
        h.Patch(AccessTools.Method(typeof(ResearchItemViewModel),nameof(ResearchItemViewModel.OnHovered),new[]{typeof(bool)}),
            postfix:Hook(nameof(Hover)));
        h.Patch(AccessTools.Method(typeof(ResearchItemViewModel),nameof(ResearchItemViewModel.UpdateToolTip),Type.EmptyTypes),
            postfix:Hook(nameof(Redrawn)));
        foreach(var type in new[]{typeof(SingleUpgradeSlotItemViewModel),typeof(AbilityUpgradeSlotItemViewModel)})
            h.Patch(AccessTools.Method(type,nameof(UpgradeSlotItemViewModel.OnHovered),new[]{typeof(bool)}),
                prefix:Hook(nameof(SkillHover)));
    }

    private static bool Selected(int entity,EntityType type,out BattleView view)
    {
        view=Session.View!;
        var b=Session.Battle;
        if(entity<0||!Session.Active||b==null||view==null||b._isMultiplayerGame||Battle.Instance?.Pointer!=b.Pointer)return false;
        var side=view.LocalPlayerBattleSlotId;
        if((int)side<=0||Session.Slot!=(int)side||!NativeChapter.Owns(b,side))return false;
        var picks=view.GetSelectionActor(view.LocalPlayerId)?.SelectedEntities;
        return picks!=null&&picks.Count==1&&picks[0]==entity&&
            view.EntitySystemActor.TryGetActor(entity,out var actor)&&actor!=null&&actor.EntityId==entity&&
            actor.Type==type&&actor.BattleSlotId==side&&
            (type==EntityType.Structure||actor.Identifier=="unit_spm_termcptuniq_default");
    }

    private static bool Local(ResearchItemViewModel item,string id)
    {
        if(!ChapterTech.Ready(id)||!Selected(item._entityId,EntityType.Structure,out var view))return false;
        var option=item.ResearchOptionActor;
        if(option==null||option.Identifier!=id||option.ModelId!=item.ResearchOptionId||option._entityId!=item._entityId||
           option.BattleSlotId!=view.LocalPlayerBattleSlotId||item._researchData?.Identifier!=id||
           !view.ResearchSystemActor.TryGetResearchOptionsActor(item._entityId,out var owner)||
           owner==null||owner.EntityId!=item._entityId||owner._battleSlotId!=option.BattleSlotId)return false;
        var list=owner.ResearchOptions;
        if(list==null||list.Count>64)return false;
        for(int i=0;i<list.Count;i++)if(list[i]?.Pointer==option.Pointer)return true;
        return false;
    }

    private static Words Read(ResearchItemViewModel item)=>new(item.Title,item.Content,item._tooltipTitle,item._tooltipDescription);

    // Replace only the localized name and description substrings. The original
    // strings may contain markup, a hotkey, requirements or a resource warning.
    private static Words? Project(ResearchItemViewModel item,string id,bool zh,Words before)
    {
        var loc=item.Localization;
        var data=item._researchData;
        if(loc==null||data==null)return null;
        string title=StockText.Read(loc,data.LocaKeyName),body=StockText.Read(loc,data.LocaKeyDescription);
        if(string.IsNullOrWhiteSpace(title)||string.IsNullOrWhiteSpace(body))return null;
        var (name,description)=id switch{
            Advance=>(zh?"狂热进军":"Zealous Advance",zh?"十字军小队和剑卫小队的基础移动速度提高 5%。":
                "Crusader Squads and Sword Brethren gain 5% base movement speed."),
            Discipline=>(zh?"圣堂铁律":"Templar Discipline",zh?"十字军小队和剑卫小队受到的伤害降低 6%。":
                "Crusader Squads and Sword Brethren take 6% less damage."),
            Vehicles=>(title,body+"\n"+(zh?"另适用于新招募的远征救赎者无畏、圣堂角斗士和圣堂反重力行刑者。":
                "Also applies to newly recruited Crusade Redemptors, Templar Gladiators and Templar Repulsor Executioners.")),
            Infantry=>(title,body+"\n"+(zh?"另适用于新招募的十字军小队、剑卫小队和剑卫终结者。":
                "Also applies to newly recruited Crusader Squads, Sword Brethren and Sword Brethren Terminators.")),
            _=>(title,body)
        };
        static string Replace(string text,string original,string replacement)=>
            string.IsNullOrEmpty(text)||text.Contains(replacement,StringComparison.Ordinal)?text:
            text.Replace(original,replacement,StringComparison.Ordinal);
        var after=new Words(Replace(before.Title,title,name),Replace(before.Body,body,description),
            Replace(before.TipTitle,title,name),Replace(before.TipBody,body,description));
        if(after==before||after.Body==before.Body&&after.TipBody==before.TipBody)return null;
        if(name!=title&&after.Title==before.Title&&after.TipTitle==before.TipTitle)return null;
        return after;
    }

    private static void Write(ResearchItemViewModel view,Words from,Words to)
    {
        if(from.Title!=to.Title&&view.Title==from.Title)view.Title=to.Title;
        if(from.Body!=to.Body&&view.Content==from.Body)view.Content=to.Body;
        if(from.TipTitle!=to.TipTitle&&view._tooltipTitle==from.TipTitle)view._tooltipTitle=to.TipTitle;
        if(from.TipBody!=to.TipBody&&view._tooltipDescription==from.TipBody)view._tooltipDescription=to.TipBody;
    }

    private static void Release(Item old)
    {
        items.Remove(old.Id);
        if(old.View._entityId==old.Entity&&old.View.ResearchIdentifier==old.Id)
            Write(old.View,old.Applied,old.Before);
    }

    private static void Updated(ResearchItemViewModel __instance)=>Refresh(__instance,false);
    private static void Hover(ResearchItemViewModel __instance,bool __0)
    {
        if(writing||main!=Environment.CurrentManagedThreadId)return;
        try{
            if(!__0&&hovered?.Pointer!=__instance.Pointer)return;
            hovered=null;
            RestorePopup();
            if(!__0||!Session.Active||__instance.ResearchIdentifier is not (Advance or Discipline or Vehicles or Infantry))return;
            hovered=__instance;
            Refresh(__instance,true);
            DrawPopup();
        }catch(Exception e){Warn(e);}
    }
    private static void Redrawn(ResearchItemViewModel __instance)
    {
        if(main==Environment.CurrentManagedThreadId&&hovered?.Pointer==__instance.Pointer)DrawPopup();
    }
    private static void RestorePopup()
    {
        var p=popup;
        popup=null;
        if(row is {} r){
            row=null;
            if(r.View.Label==r.AppliedLabel){
                r.View.Label=r.Label;
                if(r.View.Value==r.AppliedValue)r.View.Value=r.Value;
                r.View.HasIcon=r.Icon;
            }
        }
        if(p!=null){
            if(p.Tip.Title==p.AppliedTitle)p.Tip.Title=p.Title;
            if(p.Tip.Description==p.AppliedBody)p.Tip.Description=p.Body;
        }
    }
    internal static void DrawPopup()
    {
        if(writing||main!=Environment.CurrentManagedThreadId||hovered is not {} item)return;
        writing=true;
        try{
            var id=item.ResearchIdentifier;
            var tip=item._tooltip;
            if(!Session.Active||!item.IsHovered||tip==null||!tip.Show||tip._hideRequested||
               id is not (Advance or Discipline or Vehicles or Infantry)||!Local(item,id)){
                RestorePopup();return;
            }
            var data=item._researchData;
            var title=StockText.Read(item.Localization,data.LocaKeyName);
            var body=StockText.Read(item.Localization,data.LocaKeyDescription);
            bool zh=Plugin.Chinese;
            if(string.IsNullOrEmpty(title)||string.IsNullOrEmpty(body)||
               Project(item,id,zh,new Words(title,body,title,body)) is not {} expected)return;
            // Only claim a popup still showing this exact stock or projected topic.
            if(tip.Title!=title&&tip.Title!=expected.Title)return;
            var lines=tip.ValueLineViewModels;
            var line=id is Advance or Discipline&&lines is {Count:1}?lines[0]:null;
            if(popup is {} old&&old.Tip.Pointer==tip.Pointer&&old.AppliedTitle==expected.Title&&
               tip.Title==old.AppliedTitle&&tip.Description==old.AppliedBody&&
               (line==null&&row==null||line!=null&&row is {} prior&&prior.View.Pointer==line.Pointer&&
                line.Label==prior.AppliedLabel&&line.Value==prior.AppliedValue&&!line.HasIcon))return;
            RestorePopup();
            string description=tip.Description??"";
            string rendered=description.Contains(expected.Body,StringComparison.Ordinal)?description:
                description.Contains(body,StringComparison.Ordinal)?description.Replace(body,expected.Body,StringComparison.Ordinal):
                expected.Body;
            popup=new(tip,tip.Title,description,expected.Title,rendered);
            tip.Title=expected.Title;tip.Description=rendered;
            if(line!=null){
                string label=id==Advance?(zh?"基础移动速度":"Base movement speed"):(zh?"受到的伤害":"Damage taken");
                string value=id==Advance?"+5%":"-6%";
                row=new(line,line.Label,line.Value,line.HasIcon,label,value);
                line.Label=label;line.Value=value;line.HasIcon=false;
            }
            if(reported.Add("popup:"+id+zh+(line!=null)))
                Plugin.Info($"[BT Tech UI] popup {id} title={tip.Title} body={tip.Description==rendered} lines={lines?.Count} stat={line?.Label} value={line?.Value}");
        }catch(Exception e){Warn(e);}
        finally{writing=false;}
    }
    private static void Refresh(ResearchItemViewModel item,bool force)
    {
        if(writing||main!=Environment.CurrentManagedThreadId||!Session.Active||item==null)return;
        writing=true;
        try{
            var id=item.ResearchIdentifier;
            if(id is not (Advance or Discipline or Vehicles or Infantry))return;
            bool zh=Plugin.Chinese;
            long now=Environment.TickCount64;
            items.TryGetValue(id,out var prior);
            bool same=prior!=null&&prior.View.Pointer==item.Pointer&&prior.Entity==item._entityId;
            if(!force&&same&&zh==prior!.Chinese&&now<prior.Next)return;
            if(!Local(item,id)){if(same)Release(prior!);return;}
            if(prior!=null){
                if(same&&zh==prior.Chinese&&Read(item)==prior.Applied){
                    items[id]=prior with{Next=now+150};return;
                }
                Release(prior);
            }
            var before=Read(item);
            if(Project(item,id,zh,before) is not {} after){
                if(reported.Add("missing:"+id))Plugin.Warn($"[BT Tech UI] {id} no stock text match; left unchanged.");
                return;
            }
            items[id]=new Item(item,item._entityId,id,zh,before,after,now+150);
            Write(item,before,after);
            if(reported.Add(id+zh))Plugin.Info($"[BT Tech UI] {id} entity={item._entityId} title={item.Title} verified={Read(item)==after}");
        }catch(Exception e){Warn(e);}
        finally{writing=false;}
    }

    private static void ReleaseSkill()
    {
        var old=skill;skill=null;
        if(old==null||old.View.EntityId!=old.Entity)return;
        if(old.View._tooltipDescription==old.Text+old.Suffix)old.View._tooltipDescription=old.Text;
    }
    private static void SkillHover(UpgradeSlotItemViewModel __instance,bool __0)
    {
        if(writing||main!=Environment.CurrentManagedThreadId||__instance==null)return;
        try{
            if(skill?.View.Pointer==__instance.Pointer)ReleaseSkill();
            if(!__0||!Session.Active||Session.Hero!=Roster.Helbrecht||
               !Selected(__instance.EntityId,EntityType.Unit,out var view))return;
            var owner=__instance.EntityUpgradesActor;
            if(owner==null||owner.EntityId!=__instance.EntityId||owner._battleSlotId!=view.LocalPlayerBattleSlotId||
               !string.Equals(__instance.SlotTag,"DefaultAbility",StringComparison.OrdinalIgnoreCase)||
               __instance.UpgradeSlotActor?.SlottedUpgrade!="upg_spm_termcptuniq_battlecry_buff")return;
            var ability=__instance.TryCast<SingleUpgradeSlotItemViewModel>()?.AbilityIdentifier??
                __instance.TryCast<AbilityUpgradeSlotItemViewModel>()?.AbilityIdentifier;
            if(ability!=Cry)return;
            var text=__instance._tooltipDescription;
            string suffix=Plugin.Chinese?"\n发动后 8 秒内，大元帅及 22 范围内的圣堂近战步兵近战攻速额外提高 8%。":
                "\nFor 8 seconds, the High Marshal and Templar melee infantry within 22 range gain 8% additional melee attack speed.";
            if(string.IsNullOrWhiteSpace(text)||text.Contains(suffix,StringComparison.Ordinal))return;
            ReleaseSkill();
            skill=new Skill(__instance,__instance.EntityId,text,suffix);
            __instance._tooltipDescription=text+suffix;
        }catch(Exception e){Warn(e);}
    }

    private static void Warn(Exception e)
    {
        if(!warned){warned=true;Plugin.Warn("[BT Tech UI] "+e.GetBaseException().Message);}
    }
    internal static void Clear()
    {
        if(writing||main!=Environment.CurrentManagedThreadId||items.Count==0&&skill==null&&hovered==null&&popup==null)return;
        writing=true;
        try{
            hovered=null;RestorePopup();ReleaseSkill();
            foreach(var entry in new List<Item>(items.Values))Release(entry);
        }catch(Exception e){Warn(e);}
        finally{items.Clear();reported.Clear();writing=false;}
    }
}
