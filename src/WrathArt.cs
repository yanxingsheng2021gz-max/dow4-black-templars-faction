using System;
using System.IO;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using KingArt.GameCore.Services;
using KingArt.Ui.Public.MVVM;
using UnityEngine;
using UnityEngine.UI;
using Ability=KingArt.UI.DataBindingItems.InGameHud.Strategem.StratagemSkillViewModel;
using Tooltip=KingArt.UI.DataBindingItems.InGameHud.ContextMenuTooltipViewModel;
using UObject=UnityEngine.Object;

namespace BlackTemplars;

internal static class WrathArt
{
    private const string Id="strat_spm_reinforce_terminator",Stock="Icon_"+Id;
    private const string Zh="2 命令点，持续 18 秒，冷却 75 秒。\n海尔布雷希特周围 24 米内的己方近战步兵：近战伤害 +25%，穿甲 +2，移速 +15%，抗踉跄和击倒 +50 个百分点。挑战誓言额外增加 10% 近战伤害。";
    private const string En="2 CP. Duration: 18s. Cooldown: 75s.\nYour melee infantry within 24 m of Helbrecht gain +25% melee damage, +2 AP, +15% speed and +50 percentage points of stagger and knockdown resistance. Challenge adds +10% melee damage.";
    private static int main;
    private static Button? current;
    private static Texture2D? texture;
    private static Sprite? sprite;
    private static bool failed,reported;

    internal static void Install(Harmony h)
    {
        main=Environment.CurrentManagedThreadId;
        void Hook(string method,string callback,Type[] args,bool before=false){
            var patch=new HarmonyMethod(typeof(WrathArt),callback){priority=Priority.Last};
            h.Patch(AccessTools.Method(typeof(Ability),method,args),prefix:before?patch:null,postfix:before?null:patch);
        }
        try{
            Hook(nameof(Ability.Update),nameof(Observe),new[]{typeof(UpdateInfo)});
            Hook(nameof(Ability.UpdateTooltip),nameof(Changed),Type.EmptyTypes);
            Hook(nameof(Ability.OnHovered),nameof(Hover),new[]{typeof(bool)});
            Hook(nameof(Ability.Cleanup),nameof(Gone),Type.EmptyTypes,true);
        }catch(Exception e){Fault(e);}
    }
    private static bool Main=>Environment.CurrentManagedThreadId==main;
    private static bool Owns(Ability vm)
    {
        if(!Session.Active||Session.Hero!=Roster.Helbrecht||!Wrath.Bound||vm==null||vm.Identifier!=Id||
           Session.Battle is not {} b||Session.View is not {} view||vm.Game?._battle?.Pointer!=b.Pointer||
           vm.Game.IsMultiplayerGame||b._isMultiplayerGame||Session.Slot!=(int)view.LocalPlayerBattleSlotId||
           !NativeChapter.Owns(b,view.LocalPlayerBattleSlotId))return false;
        var actor=vm._stratagemActor;
        return actor!=null&&actor.Identifier==Id&&Wrath.Owns(actor.StratagemId)&&
            view.StratagemSystemActors?.GetActor(actor.ActorId)?.Pointer==actor.Pointer;
    }
    private static bool Native(string? name)
    {
        if(string.IsNullOrEmpty(name))return false;
        if(name.EndsWith("(Clone)",StringComparison.Ordinal))name=name[..^7].TrimEnd();
        return name is Stock or Stock+"_atlas" or "UpgradeIconsAtlas$$"+Stock;
    }
    private static Sprite? Icon(Sprite original)
    {
        if(sprite!=null||failed)return sprite;
        try{
            byte[] bytes=WrathIcon.Read();
            if(bytes==null||bytes.Length<33||bytes.Length>512*1024||
               !bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||
               !bytes.AsSpan(16,10).SequenceEqual(new byte[]{0,0,0,126,0,0,0,109,8,6}))throw new InvalidDataException("Expected 126x109 RGBA PNG.");
            texture=new Texture2D(2,2){hideFlags=HideFlags.HideAndDontSave};
            if(!ImageConversion.LoadImage(texture,new Il2CppStructArray<byte>(bytes),true)||
               texture.width!=126||texture.height!=109)throw new InvalidDataException("Icon decode failed.");
            texture.filterMode=FilterMode.Bilinear;
            texture.wrapMode=TextureWrapMode.Clamp;
            float ppu=original.rect.width>0&&original.pixelsPerUnit>0?original.pixelsPerUnit*126f/original.rect.width:100f;
            sprite=Sprite.Create(texture,new Rect(0,0,126,109),new Vector2(.5f,.5f),ppu);
            if(sprite==null)throw new InvalidDataException("No sprite.");
            sprite.name="BT.CrusadersWrath";
            sprite.hideFlags=HideFlags.HideAndDontSave;
            return sprite;
        }catch(Exception e){
            failed=true;
            Plugin.Warn("[BT Wrath] stock icon retained: "+e.GetBaseException().Message);
            return null;
        }
    }

    // Both the skill and shared hover may be recycled. Only inspect their
    // own Icon bindings, never the entire HUD or an atlas sprite.
    private sealed class Picture
    {
        private ImageBinding? binding;
        private Image? target;
        private long next;
        private static bool Eligible(ImageBinding b,IntPtr owner)=>b!=null&&b.m_CachedPtr!=IntPtr.Zero&&
            b.Target?.Pointer==owner&&b.PropertyName=="Icon"&&b.UseSpriteAtlas&&
            (string.IsNullOrEmpty(b._value)||Native(b._value))&&b.Image!=null&&b.Image.isActiveAndEnabled&&
            b.Image.sprite!=null&&Native(b.Image.sprite.name);
        internal void Restore()
        {
            if(target!=null&&target.m_CachedPtr!=IntPtr.Zero&&sprite!=null&&target.m_OverrideSprite?.Pointer==sprite.Pointer)
                target.overrideSprite=null!;
            binding=null;target=null;
        }
        internal void Apply(IntPtr owner,RectTransform? root)
        {
            if(binding!=null&&(!Eligible(binding,owner)||binding.Image?.Pointer!=target?.Pointer))Restore();
            if(binding==null){
                long now=Environment.TickCount64;
                if(failed||owner==IntPtr.Zero||root==null||now<next)return;
                next=now+400;
                var rows=root.GetComponentsInChildren(Il2CppType.Of<ImageBinding>(),true);
                for(int i=0;i<rows.Length&&i<96;i++){
                    var row=rows[i]?.TryCast<ImageBinding>();
                    if(row==null||!Eligible(row,owner))continue;
                    binding=row;target=row.Image;break;
                }
            }
            if(target==null||target.m_OverrideSprite!=null||Icon(target.sprite) is not {} replacement)return;
            target.overrideSprite=replacement;
            if(!reported&&target.m_OverrideSprite?.Pointer==replacement.Pointer){
                reported=true;
                Plugin.Info("[BT Wrath] verified original slot with 126x109 custom icon.");
            }
        }
    }

    private sealed class Button
    {
        internal readonly Ability Vm;
        private readonly Picture art=new(),tipArt=new();
        private readonly string? originalTitle;
        private string? hint,summary,applied,body,beforeTitle,beforeBody;
        private Tooltip? shared;
        internal bool Hovered;
        internal Button(Ability vm){Vm=vm;originalTitle=vm.Title;hint=vm.ToolTipTitle;summary=vm.ToolTipContent;}
        internal void Apply(bool nativeRefresh)
        {
            if(!Native(Vm.Icon))return;
            if(nativeRefresh&&Vm.ToolTipTitle!=applied)hint=Vm.ToolTipTitle;
            if(nativeRefresh&&Vm.ToolTipContent!=body)summary=Vm.ToolTipContent;
            string name=Plugin.Chinese?"圣战之怒":"Crusader's Wrath";
            string text=Plugin.Chinese?Zh:En;
            // Keep the live game's colored prerequisite notices below the new description.
            int at=summary?.IndexOf("\n<color=",StringComparison.Ordinal)??-1;
            if(summary!=null&&at>=0&&(summary.AsSpan(at+1).StartsWith("<color=red>")||
                      summary.AsSpan(at+1).StartsWith("<color=green>")))text+=summary[at..];
            if(applied!=name||body!=text)ReleaseTip();
            if(Vm.Title!=name&&(Vm.Title==originalTitle||Vm.Title==applied))Vm.Title=name;
            if(Vm.ToolTipTitle!=name&&(Vm.ToolTipTitle==hint||Vm.ToolTipTitle==applied))Vm.ToolTipTitle=name;
            if(Vm.ToolTipContent!=text&&(Vm.ToolTipContent==summary||Vm.ToolTipContent==body))Vm.ToolTipContent=text;
            applied=name;body=text;
            art.Apply(Vm.Pointer,Vm.RectTransform);
            var tip=Vm._tooltip;
            if(!Hovered||tip==null||!tip.Show||tip.Game?._battle?.Pointer!=Session.Battle?.Pointer||
               (!string.IsNullOrEmpty(tip.Icon)&&!Native(tip.Icon))||(tip.Title!=name&&tip.Title!=hint)||
               (tip.Description!=text&&tip.Description!=summary)){
                ReleaseTip();return;
            }
            if(shared?.Pointer!=tip.Pointer){
                ReleaseTip();
                shared=tip;beforeTitle=tip.Title==name?hint:tip.Title;beforeBody=tip.Description==text?summary:tip.Description;
            }
            if(tip.Title!=name)tip.Title=name;
            if(tip.Description!=text&&(tip.Description==beforeBody||tip.Description==summary))tip.Description=text;
            tipArt.Apply(tip.Pointer,tip.RectTransform);
        }
        internal void ReleaseTip()
        {
            tipArt.Restore();
            var tip=shared;shared=null;
            if(tip==null)return;
            if(tip.Title==applied)tip.Title=beforeTitle!;
            if(tip.Description==body)tip.Description=beforeBody!;
        }
        internal void Release()
        {
            art.Restore();
            ReleaseTip();
            if(applied==null)return;
            if(Vm.Title==applied)Vm.Title=originalTitle!;
            if(Vm.ToolTipTitle==applied)Vm.ToolTipTitle=hint!;
            if(Vm.ToolTipContent==body)Vm.ToolTipContent=summary!;
        }
    }
    private static void Drop()
    {
        var old=current;current=null;
        old?.Release();
    }
    private static void Fault(Exception e)
    {
        if(!failed)Plugin.Warn("[BT Wrath] UI fallback: "+e.GetBaseException().Message);
        failed=true;
        Clear();
    }
    private static void Observe(Ability __instance)
    {
        if(!Main||!Wrath.Bound||!Session.Active)return;
        try{
            if(__instance==null||__instance.Identifier!=Id||current?.Vm.Pointer==__instance.Pointer)return;
            if(!Owns(__instance)||!Native(__instance.Icon))return;
            Drop();current=new Button(__instance);current.Apply(false);
        }catch(Exception e){Fault(e);}
    }
    private static void Changed(Ability __instance)
    {
        if(!Main||current==null||current.Vm.Pointer!=__instance.Pointer)return;
        try{if(Owns(__instance))current.Apply(true);else Drop();}catch(Exception e){Fault(e);}
    }
    private static void Hover(Ability __instance,bool __0)
    {
        if(!Main)return;
        try{
            if(__0)Observe(__instance);
            if(current==null||current.Vm.Pointer!=__instance.Pointer)return;
            current.Hovered=__0;
            if(!__0)current.ReleaseTip();
            else if(Owns(__instance))current.Apply(false);
        }catch(Exception e){Fault(e);}
    }
    private static void Gone(Ability __instance)
    {
        if(!Main||current?.Vm.Pointer!=__instance.Pointer)return;
        try{Drop();}catch(Exception e){Fault(e);}
    }
    internal static void Tick()
    {
        if(!Main)return;
        try{
            if(!Session.Active||!Wrath.Bound){if(current!=null||texture!=null)Clear();return;}
            if(current==null)return;
            if(!Owns(current.Vm)||!Native(current.Vm.Icon)){Drop();return;}
            current.Apply(false);
        }catch(Exception e){Fault(e);}
    }
    internal static void Clear()
    {
        if(!Main)return;
        try{Drop();}
        catch(Exception e){if(!failed)Plugin.Warn("[BT Wrath] release: "+e.GetBaseException().Message);}
        finally{
            if(sprite!=null)UObject.Destroy(sprite);
            if(texture!=null)UObject.Destroy(texture);
            sprite=null;texture=null;reported=false;
            if(!Session.Active)failed=false;
        }
    }
}
