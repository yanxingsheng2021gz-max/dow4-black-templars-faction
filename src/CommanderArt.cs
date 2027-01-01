using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Assets.Code;
using Assets.Code.UI.com.kingart.dow.ui.Party;
using HarmonyLib;
using Il2CppInterop.Runtime;
using KingArt.BattleLib.Config;
using KingArt.Ui.Public.MVVM;
using KingArt.UI.DataBindingItems.InGameHud.InfoCard;
using UnityEngine;
using UnityEngine.UI;
using Picker=Assets.Code.UI.com.kingart.dow.ui.Party.PlayerSlotDropDownViewModel<KingArt.Ui.Public.MVVM.DropDownImageEntry>;

namespace BlackTemplars;

// The lobby owns live Image components. The battle owns ModKit's private portrait
// cache. Never replace a donor sprite or add a native hero to the clone registry.
internal static class CommanderArt
{
    private sealed record Lease(Image Image,Sprite Applied,Sprite? Prior,Sprite? OriginalBase);
    private static readonly Dictionary<IntPtr,Lease> leases=new();
    private static readonly Dictionary<IntPtr,(Image image,Sprite sprite)> desired=new();
    private static readonly List<IntPtr> stale=new();
    private const string NativeMarshal="unit_spm_termcptuniq_default";
    private static int main,errors,searches;
    private static bool ready,reported;
    private static PlayerSlotViewModel? owner;
    private static DropdownImageBinding? binding;
    private static IntPtr pickerKey;
    private static long nextSearch;
    private static MethodInfo lookup=null!;
    private static Func<string,string,bool>? allowed;
    private static FieldInfo rules=null!,pack=null!,path=null!;

    internal static void Install(Harmony h)
    {
        main=Environment.CurrentManagedThreadId;
        ready=false;
        allowed=null;
        try{
            var settings=Plugin.Kit.GetType("DoW4.ModKit.Packs.ModSettings",true)!;
            var check=AccessTools.Method(settings,"VisualAllowed",new[]{typeof(string),typeof(string)});
            var owners=Plugin.Kit.GetType("DoW4.ModKit.Visuals.UnitAppearances",true)!;
            var rule=Plugin.Kit.GetType("DoW4.ModKit.Visuals.AppearanceRule",true)!;
            rules=AccessTools.Field(owners,"Rules");
            pack=AccessTools.Field(rule,"Pack");
            path=AccessTools.Field(rule,"Portrait");
            if(rules==null||pack==null||path==null||!rules.IsStatic)throw new MissingFieldException("Portrait registry");
            allowed=check.CreateDelegate<Func<string,string,bool>>();
            var callback=new HarmonyMethod(typeof(CommanderArt),nameof(Refresh)){priority=Priority.Last};
            h.Patch(AccessTools.Method(typeof(PlayerSlotViewModel),"RefreshFactionHeroes",new[]{typeof(bool)}),postfix:callback);
        }catch(Exception e){Issue(e);}
        try{
            Type Visual(string name)=>Plugin.Kit.GetType("DoW4.ModKit.Visuals."+name,true)!;
            var portraits=Visual("AppearancePortraits");
            lookup=AccessTools.Method(Visual("UnitAppearances"),"Active",new[]{typeof(string)});
            if(lookup==null||!lookup.IsStatic||lookup.ReturnType!=Visual("AppearanceRule"))
                throw new MissingMethodException("Unsupported portrait lookup.");
            foreach(string method in new[]{"ResolveCurrentCard","Card","SelectedPortrait"}){
                var fn=AccessTools.Method(portraits,method);
                if(fn==null||!fn.IsStatic)throw new MissingMethodException(method);
                h.Patch(fn,transpiler:new HarmonyMethod(typeof(CommanderArt),nameof(Route)));
            }
            ready=true;
            Plugin.Info("[BT Art] lobby, squad and recruit portraits enabled; selected detail uses native artwork.");
        }catch(Exception e){Issue(e);}
    }

    // Redirect only the string consumed by the portrait lookup. The existing
    // Kit checks for local skirmish, visual settings, registration and ownership
    // still apply to the same officer's independently declared tier-II artwork.
    private static IEnumerable<CodeInstruction> Route(IEnumerable<CodeInstruction> instructions,MethodBase __originalMethod)
    {
        var il=instructions.ToList();
        var sites=il.Where(i=>i.opcode==OpCodes.Call&&lookup.Equals(i.operand)).ToArray();
        if(sites.Length!=1||sites[0].labels.Count!=0||sites[0].blocks.Count!=0)
            throw new InvalidOperationException("Unexpected portrait lookup site.");
        int key=il.IndexOf(sites[0]);
        if(key<=0 || il[key-1].operand is not MethodInfo source)
            throw new InvalidOperationException("No unit identifier for portrait lookup.");
        bool selected=source.DeclaringType==typeof(InfoCardViewModel)&&source.Name=="get__entityIdentifier";
        if(!selected&&source.Name!="get__identifier")throw new InvalidOperationException("Unknown unit card source.");
        if(selected){
            var panes=il.Where(i=>i.opcode==OpCodes.Call&&i.operand is MethodInfo m&&m.IsStatic&&
                m.Name=="GetPane"&&m.DeclaringType?.FullName=="DoW4.ModKit.Visuals.AppearancePortraits"&&
                m.ReturnType==typeof(Image)&&m.GetParameters().Length==1&&m.GetParameters()[0].ParameterType==typeof(InfoCardViewModel)).ToList();
            if(panes.Count!=1||il.IndexOf(panes[0])<=key)throw new InvalidOperationException("Unexpected selected portrait layout.");
        }
        string route=selected?nameof(SelectedKey):nameof(CardKey);
        if(__originalMethod.Name=="ResolveCurrentCard"){
            var parameters=__originalMethod.GetParameters();
            if(selected||!__originalMethod.IsStatic||parameters.Length!=4||parameters[2].ParameterType!=typeof(int)||
               parameters[2].Name!="entityId")
                throw new InvalidOperationException("Unknown entity portrait owner.");
            il.Insert(key++,new CodeInstruction(OpCodes.Ldarg_2));
            route=nameof(EntityCardKey);
        }
        il.Insert(key,CodeInstruction.Call(typeof(CommanderArt),route));
        return il;
    }

    // Null takes ModKit's own ReleasePane + native animated-portrait path.
    // Only this lookup opts out; production, squad cards and peers are untouched.
    private static string? SelectedKey(string? id)
    {
        if(id==null || !Admission.Registered || !Roster.Ready)return id;
        return id is Roster.Crusaders or Roster.Brethren or Roster.Champion ||
            Triad.Primary(id) || Triad.Find(id)!=null ? null : id;
    }
    // The lobby is outside BattleActive. Read the same private appearance
    // declaration as the battle and obey both IDs' visual settings there too.
    private static string? ArtworkFor(string id)
    {
        if(allowed==null||!Triad.Primary(id))return null;
        try{
            foreach(var row in Triad.All){
                if(row.Tier!=2||row.Officer!=id)continue;
                if(rules.GetValue(null) is not System.Collections.IDictionary table||table[row.Id] is not {} rule||
                   pack.GetValue(rule) is not string ownerPath||
                   !string.Equals(ownerPath,Plugin.Pack,StringComparison.OrdinalIgnoreCase)||
                   path.GetValue(rule) is not string image||string.IsNullOrWhiteSpace(image))return null;
                return allowed(ownerPath,id)&&allowed(ownerPath,row.Id)?row.Id:null;
            }
        }catch(Exception e){Issue(e);}
        return null;
    }
    private static Sprite? Icon(string id)=>ArtworkFor(id)!=null?UiArt.Get(id,true):null;
    private static bool MarshalActive()=>ready&&Admission.Registered&&Roster.Ready&&Session.Active&&
        main==Environment.CurrentManagedThreadId&&Session.Slot>0&&Session.Hero==Roster.Helbrecht;

    // Stock Marine identifiers are shared with enemies and other chapters.
    // Only a verified local producer can supply an ownerless recruitment image.
    private static string? CardKey(string? id)
    {
        if(!MarshalActive())return id;
        try{
            if(id==Roster.Helbrecht||id==NativeMarshal&&NativeProductionPanel.WritingKeep)
                return ArtworkFor(Roster.Helbrecht)??id;
        }catch(Exception e){Issue(e);}
        return id;
    }
    private static string? EntityCardKey(string? id,int entity)
    {
        if(id!=NativeMarshal||entity<0)return CardKey(id);
        if(!MarshalActive())return id;
        try{
            var view=Session.View;
            if(view!=null&&(int)view.LocalPlayerBattleSlotId==Session.Slot&&
               view.EntitySystemActor.TryGetActor(entity,out var actor)&&actor!=null&&
               actor.EntityId==entity&&actor.Identifier==id&&actor.BattleSlotId==view.LocalPlayerBattleSlotId)
                return ArtworkFor(Roster.Helbrecht)??id;
        }catch(Exception e){Issue(e);}
        return id;
    }

    private static void Issue(Exception e)
    {
        if(errors++<4)Plugin.Warn("[BT Art] commander portrait fallback: "+e.GetBaseException().Message);
    }
    private static bool Local(PlayerSlotViewModel vm)
    {
        if(Session.Pending||!Admission.Registered||!vm.IsLocalPlayerSlot)return false;
        var slot=vm.AssignedSetupSlot;
        var game=vm.ActiveSetup;
        return slot!=null&&slot.IsOccupiedByLocalPlayer&&!slot.IsOccupiedByAI&&
            vm.GameSetupService?.LocalSetupSlot?.Pointer==slot.Pointer&&slot.BattleSetup!=null&&
            (int)slot.BattleSetup.ChosenFaction==Roster.Slot&&game!=null&&
            vm.GameSetupService.CurrentSetup?.Pointer==game.Pointer&&
            game.SetupType==GameSetupType.Skirmish&&!game.IsMultiplayer&&!game.IsRankedGame;
    }
    private static void Refresh(PlayerSlotViewModel __instance)
    {
        if(main!=Environment.CurrentManagedThreadId||__instance==null)return;
        try{
            if(!Local(__instance)){
                if(owner?.Pointer==__instance.Pointer)Clear();
                return;
            }
            var key=__instance.FactionHeroSetting?.Pointer??IntPtr.Zero;
            if(owner?.Pointer!=__instance.Pointer||key!=pickerKey)Clear();
            owner=__instance;
            pickerKey=key;
        }catch(Exception e){Issue(e);Clear();}
    }

    private static bool Matches(DropdownImageBinding? b,Picker vm)
    {
        if(b==null||!b.isActiveAndEnabled||b.ItemsSourceProperty!="AvailableEntries"||
           b.ValueProperty!="SelectedEntry")return false;
        var target=b.Target;
        var source=b._itemsSourceList;
        if(target!=null&&target.Pointer!=vm.Pointer)return false;
        return source!=null?source.Pointer==vm.AvailableEntries.Pointer:target!=null;
    }

    private static DropdownImageBinding? Find(Picker picker)
    {
        if(Matches(binding,picker))return binding;
        if(binding!=null){searches=0;nextSearch=0;}
        binding=null;
        long now=Environment.TickCount64;
        if(nextSearch>now)return null;
        nextSearch=now+(searches<2?500:2000);
        var root=picker.RectTransform;
        if(root!=null){
            var direct=root.GetComponent<DropdownImageBinding>();
            if(Matches(direct,picker))return binding=direct;
        }
        // Some lobby templates bind their dropdown outside the row transform.
        // The typed binding must point back to this exact local picker.
        if(searches>=6)return null;
        searches++;
        var views=UnityEngine.Object.FindObjectsByType(Il2CppType.Of<DropdownImageBinding>(),FindObjectsSortMode.None);
        if(views==null||views.Length>256)return null;
        foreach(var obj in views){
            var view=obj?.TryCast<DropdownImageBinding>();
            if(!Matches(view,picker))continue;
            if(binding!=null)return binding=null;
            binding=view;
        }
        return binding;
    }

    private static int Officer(string? name,string? tooltip)
    {
        int a=Roster.Index(name),b=Roster.Index(tooltip);
        return a>=0&&b>=0&&a!=b?-1:a>=0?a:b;
    }
    private static void Want(Image? image,Sprite? sprite)
    {
        if(image==null||sprite==null)return;
        desired[image.Pointer]=(image,sprite);
    }
    // A minimized slot has a separate ImageBinding, not another dropdown.
    // Match its *existing* base portrait as well as its owning view. Do not
    // paint an avatar, team badge or a replacement supplied by another mod.
    private static bool Native(Sprite? sprite,string id)
    {
        if(sprite==null)return false;
        string suffix=id switch{
            Triad.Marshal=>"DA_termcptuniq",Triad.Chaplain=>"DA_chaplainuniq",
            Triad.Castellan=>"Cyrus",_=>""
        };
        string? name=sprite.name;
        if(suffix==""||string.IsNullOrEmpty(name))return false;
        if(name.EndsWith("(Clone)",StringComparison.Ordinal))name=name[..^7].TrimEnd();
        return name=="Square_UnitCard_SPM_"+suffix||name=="Icon_UnitCard_SPM_"+suffix;
    }
    private static void Minimized(PlayerSlotViewModel local,string id)
    {
        var root=local.RectTransform;
        if(root==null)return;
        var node=root.Find("MinimizedHero/PreviewItemTemplate/Item Icon");
        if(node==null)return;
        var item=node.GetComponent<ImageBinding>();
        if(item==null||!item.isActiveAndEnabled||item.PropertyName!="Icon"||
            item.Target?.Pointer!=local.Pointer)return;
        var image=item.Image;
        if(image!=null&&Native(image.sprite,id))Want(image,Icon(id));
    }
    private static void Identify(PlayerSlotViewModel local)
    {
        if(!Roster.Ready)return;
        var picker=local.FactionHeroSetting;
        var rows=picker?.AvailableEntries;
        if(picker==null||rows==null||rows.Count!=1)return;
        var fav=local.ActiveSetup.Scenario?.FactionsAvailableHeroes;
        const string id=Roster.Helbrecht;
        if(fav==null||!fav.TryGetValue((Faction)Roster.Slot,out var ids)||ids==null||ids.Count!=1||ids[0]!=id)return;
        var selected=local.AssignedSetupSlot.BattleSetup.ChosenHeroIdentifiers;
        if(selected==null||selected.Count>1||selected.Count==1&&selected[0]!=id)return;
        int role=Roster.Index(id);
        var row=rows[0];
        if(role<0||row==null||Officer(row.Text,row.TooltipTitle)!=role)return;
        var entry=picker.SelectedEntry;
        if(entry==null||Officer(entry.Text,entry.TooltipTitle)!=role)return;
        if(local.Minimized){
            Minimized(local,id);
            return;
        }
        var view=Find(picker);
        if(view==null)return;
        var menu=view.Dropdown;
        var options=menu?.options;
        if(menu==null||!menu.isActiveAndEnabled||menu.m_MultiSelect||options?.Count!=1||menu.value!=0)return;
        var opt=options[0];
        if(opt==null)return;
        if(string.IsNullOrEmpty(opt.text)&&string.IsNullOrEmpty(opt.TooltipTitle)){
            if(!Native(opt.image,id))return;
        }else if(Officer(opt.text,opt.TooltipTitle)!=role)return;
        var icon=Icon(id);
        Want(menu.captionImage,icon);
        Want(menu.OpenStateCaptionImage,icon);
        Want(menu.DisabledStateCaptionImage,icon);
        var items=menu.m_Items;
        if(items==null||items.Count!=1||items[0]==null)return;
        var item=items[0];
        var text=item.text?.text;
        if(string.IsNullOrEmpty(text)&&string.IsNullOrEmpty(item.TooltipTitle)){
            if(opt.image==null||item.image==null||opt.image!=item.image.sprite)return;
        }else if(Officer(text,item.TooltipTitle)!=role)return;
        Want(item.image,icon);
    }

    private static void Reconcile()
    {
        stale.Clear();
        foreach(var row in leases){
            try{
                var saved=row.Value;
                var target=saved.Image;
                bool active=target!=null&&target.m_OverrideSprite==saved.Applied;
                if(active&&desired.TryGetValue(row.Key,out var next)&&next.sprite==saved.Applied)continue;
                if(active)target!.overrideSprite=target.sprite==saved.OriginalBase?saved.Prior!:null!;
            }catch(Exception e){Issue(e);}
            stale.Add(row.Key);
        }
        foreach(var key in stale)leases.Remove(key);
        foreach(var item in desired.Values){
            var target=item.image;
            if(target==null||item.sprite==null||leases.ContainsKey(target.Pointer))continue;
            var prior=target.m_OverrideSprite;
            var original=target.sprite;
            if(prior!=null&&prior!=original)continue;
            leases[target.Pointer]=new Lease(target,item.sprite,prior,original);
            target.overrideSprite=item.sprite;
            if(!reported&&target.m_OverrideSprite==item.sprite){
                reported=true;
                Plugin.Info("[BT Art] local commander dropdown sprite confirmed.");
            }
        }
    }

    internal static void Tick()
    {
        if(main!=Environment.CurrentManagedThreadId)return;
        if(owner==null)return;
        desired.Clear();
        try{
            if(!Local(owner)){Clear();return;}
            Identify(owner);
            Reconcile();
        }catch(Exception e){Issue(e);Clear();}
    }
    internal static void Clear()
    {
        owner=null;binding=null;pickerKey=IntPtr.Zero;nextSearch=0;searches=0;reported=false;
        desired.Clear();
        Reconcile();
    }
}
