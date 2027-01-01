using System;
using System.Collections.Generic;
using Assets.Code.ArmyPainter;
using Assets.Code.ArmyPainter.Serialization;
using Assets.Code.Gameplay.Puppet;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Factions;
using KingArt.Dow.Pool;
using UnityEngine;
using Schemes=Il2CppSystem.Collections.Generic.List<Assets.Code.ArmyPainter.Serialization.ArmyPainterSchemeData>;

namespace BlackTemplars;

internal static partial class Regalia
{
    private sealed record Lease(Schemes List,int Index,ArmyPainterSchemeData Data,IntPtr Source,Livery Style);
    private static readonly List<Lease> leases=new();
    private static IntPtr repainting;
    private static void SetPaint(ArmyPainterSchemeService service,Body b,FactionSchemeID scheme,bool restoring=false)
    {
        var m=b.Model;
        var previous=repainting;
        repainting=m.Pointer;
        try{
            // Tinting an existing native LOD must not unload/rebuild the same LOD.
            if(!b.SimplePaint||!Equal(b.Native,scheme)||!Equal(b.Repaint,scheme))m.RefreshID(scheme);
            var key=m.SchemeID;
            if(key==null||!Equal(key.FactionScheme,scheme))return;
            bool personal=b.Style is Livery.Castellan or Livery.Duelist;
            if(personal&&!restoring&&(b.PaintLease!=null||b.SimplePaint)&&Equal(scheme,b.Repaint)){
                var p=Palette.Of(b.Style);
                new ArmyPainterSimpleColors(RGB(p.Plate),RGB(p.Shoulder),RGB(p.Edge)).Apply(m.transform);
            }else if((b.Structure&&m.UseStructureSimpleColors||personal)&&
                     service.TryGetSchemeColors(key,b.Structure,out var colors))colors.Apply(m.transform);
        }
        finally{repainting=previous;}
    }
    private static readonly string[] PaintSlots={
        "Primary","PrimaryCamo","Secondary","Armor","Armour","ArmourPrimary","ArmorPrimary","ShoulderLeft","ShoulderRight",
        "LeftShoulder","RightShoulder","Shoulder","Trim","BladeGuardTrim","ShoulderTrim","Cloth","SecondaryCloth",
        "Cape","Cloak","Tabard","Helmet","HelmetSergeant","VeteranHelmet","VeteranHelmetSergeant",
        "Emblem","Gold","Brass","Eyes","EyesSergeant","Visor"
    };
    private static Color RGB(int hex)=>new((hex>>16)/255f,((hex>>8)&255)/255f,(hex&255)/255f,1);
    private static bool Equal(FactionSchemeID a,FactionSchemeID b)=>a.Dynamic==b.Dynamic && a.Index==b.Index;

    private static void Heraldry(ArmyPainterSchemeData original,ArmyPainterSchemeData own,Palette paint)
    {
        var src=original.DecalValues?._definedDecals;
        var copy=own.DecalValues?._definedDecals;
        if(src==null||copy==null||src.Pointer==copy.Pointer||copy.Count>128)return;
        // Leave other insignia (squad number, company, honours) alone.
        var it=copy.GetEnumerator();
        while(it.MoveNext()){
            var pair=it.Current;
            var decal=pair.Value;
            if(decal==null||!src.TryGetValue(pair.Key,out var old)||old==null||old.Pointer==decal.Pointer)continue;
            string marker=(decal.Identifier+" "+decal.PickableDecalId+" "+decal.CustomDecalPattern).ToLowerInvariant();
            if(!marker.Contains("blacktemplar")&&!marker.Contains("black_templar")&&!marker.Contains("chapter")&&!marker.Contains("maltese"))continue;
            var c=decal.DefaultColors; c.ColorR=RGB(paint.Crest); decal.DefaultColors=c;
            var invert=decal.InvertedColors;invert.ColorR=RGB(paint.Crest);decal.InvertedColors=invert;
            if((decal.ColorOverrideMask&1)!=0){
                var over=decal.OverrideColors;over.ColorR=RGB(paint.Crest);decal.OverrideColors=over;
            }
        }
    }

    private static bool Valid(Lease l)=>!l.List.WasCollected && l.Index>=0 && l.List.Count>l.Index &&
        l.List[l.Index]?.Pointer==l.Data.Pointer;

    // Native Terminator LODs can use material targets that have no "Armor"
    // alias. Take a complete, private red material base, not another chapter's
    // decal set, archetype assignments or player-preset entry.
    private static ArmyPainterSchemeData RedBase(Schemes? stock,ArmyPainterSchemeData chapter)
    {
        if(stock!=null&&stock.Count<=4096)
            foreach(string id in new[]{"bloodravens","bloodangels"})
                for(int i=0;i<stock.Count;i++){
                    var source=stock[i];
                    if(source!=null&&source.Identifier==id&&source.Faction==Faction.SpaceMarine&&
                       source.Pointer!=chapter.Pointer&&source.BaseValues?._baseMaterialMapping is {Count:>0})return source;
                }
        return chapter;
    }

    private static Lease? Reserve(Schemes list,ArmyPainterSchemeData src,Livery style,Schemes? stock=null)
    {
        string name=style==Livery.Duelist?"bt2_local_champion_ivory":"bt2_local_"+style.ToString().ToLowerInvariant();
        for(int i=leases.Count-1;i>=0;i--){
            var l=leases[i];
            if(!Valid(l)){leases.RemoveAt(i);continue;}
            if(l.Style==style&&l.List.Pointer==list.Pointer)
                return l.Source==src.Pointer?l:null;
        }
        // Another owner's entry is never reused or replaced, even when the name matches.
        if(leases.Count>=16)return null;
        for(int i=0;i<list.Count;i++)if(list[i]?.Identifier==name)return null;
        var data=new ArmyPainterSchemeData(src);
        if(data.Pointer==src.Pointer||data.BaseValues==null||data.BaseValues.Pointer==src.BaseValues.Pointer)return null;
        var pigment=style==Livery.Castellan?RedBase(stock,src):src;
        if(pigment.Pointer!=src.Pointer){
            var donor=new ArmyPainterSchemeData(pigment);
            if(donor.BaseValues==null||donor.BaseValues.Pointer==pigment.BaseValues.Pointer||
               donor.BaseValues._baseMaterialMapping?.Pointer==pigment.BaseValues._baseMaterialMapping?.Pointer)return null;
            data.BaseValues=donor.BaseValues;
        }
        var source=pigment.BaseValues._baseMaterialMapping;
        var copy=data.BaseValues._baseMaterialMapping;
        if(copy==null||source==null||copy.Pointer==source.Pointer)return null;
        var palette=Palette.Of(style);
        int changed=0;
        var championSlots=style==Livery.Duelist?new List<string>():null;
        foreach(string slot in PaintSlots){
            if(!source.TryGetValue(slot,out var a)||a==null||!copy.TryGetValue(slot,out var z)||
                z==null||z.Pointer==a.Pointer||palette.ColorFor(slot) is not int hex)continue;
            z.Color=RGB(hex);
            if(style is Livery.Castellan or Livery.Duelist)z.SetColor(RGB(hex),MaterialColorType.MainColor);
            if(hex is 0xC99A3E or 0xB4893E or 0xC4973D){z.MetallicValue=.83f;z.SmoothnessValue=.60f;}
            else if(style==Livery.Castellan&&hex==palette.Plate){z.MetallicValue=.48f;z.SmoothnessValue=.54f;}
            changed++;
            championSlots?.Add(slot);
        }
        if(style==Livery.Castellan)Plugin.Info($"[BT Paint] Castellan materials={pigment.Identifier} entries={copy.Count} accents={changed} heraldry={src.Identifier}");
        if(championSlots!=null)Plugin.Info($"[BT Paint] Champion ivory/gold, base={src.Identifier} entries={copy.Count} slots=[{string.Join(",",championSlots)}].");
        if(changed==0&&pigment.Pointer==src.Pointer){Notice("colors","No compatible palette slots; native Black Templars colours retained.");return null;}
        try{Heraldry(src,data,palette);}catch(Exception e){Notice("decal","Keeping native insignia: "+e.GetBaseException().Message);}
        data.Identifier=name;
        var lease=new Lease(list,list.Count,data,src.Pointer,style);
        list.Add(data);leases.Add(lease);
        return lease;
    }

    private static void Forget(Body b)
    {
        if(b.Style==Livery.Castellan)b.RestoreSize();
        b.Tinted=false;b.PaintLease=null;b.SimplePaint=b.SimpleDirty=false;b.BadSkinSamples=0;
        b.OriginalScheme=b.TargetScheme=b.Service=IntPtr.Zero;
    }

    // Read the unmodified native pointer for the undo receipt even if the
    // service internally asks our local-slot postfix during this lookup.
    private static bool ReadNative(ArmyPainterSchemeService svc,ModelSchemeID key,out ArmyPainterSchemeData row)
    {
        bool previous=resolving;
        resolving=true;
        try{return svc.TryGetScheme(key,out row)&&row!=null;}
        finally{resolving=previous;}
    }
    private static bool Resolves(ArmyPainterSchemeService svc,FactionSchemeID id,string archetype,IntPtr pointer)=>
        pointer!=IntPtr.Zero&&ReadNative(svc,new ModelSchemeID(id,archetype),out var row)&&row.Pointer==pointer;

    // Both model modifiers and simple structure colours can use a player's
    // battle-slot scheme, not a static row index. Substitute only the return
    // value for this verified local lookup. No profile or preset is edited.
    private static bool resolving;
    private static void LocalScheme(ArmyPainterSchemeService __instance,BattleSetup __0,BattleSlotId __1,
        string __2,ref ArmyPainterSchemeData __result)
    {
        if(Environment.CurrentManagedThreadId!=main||resolving||repainting!=IntPtr.Zero||!Session.Active||!Preferences.Tints||
           (int)__1!=Session.Slot||__instance==null||__0==null||__result==null)return;
        resolving=true;
        try{
            if(Session.Battle?.BattleSetup?.Pointer!=__0.Pointer||Session.View is not {} view||
               view.LocalPlayerBattleSlotId!=__1||!ChapterSelected(view))return;
            var native=__result;
            if(native.Identifier!="darkangels"||!StockRow(__instance,native))return;
            if(!Chapter(__instance,__2,out _,out var target))return;
            __result=target;
            if(reports.Add("slot-correction"))
                Plugin.Info($"[BT Paint] native slot={(int)__1} darkangels -> blacktemplars, archetype={__2}.");
        }catch(Exception e){Notice("slot-lookup","Local scheme unavailable: "+e.GetBaseException().Message);}
        finally{resolving=false;}
    }

    private static bool StockRow(ArmyPainterSchemeService svc,ArmyPainterSchemeData data)
    {
        var list=svc._builtInSchemes;
        if(list==null||list.Count is <1 or >4096||data.Faction!=Faction.SpaceMarine)return false;
        for(int i=0;i<list.Count;i++)if(list[i]?.Pointer==data.Pointer)return true;
        return false;
    }

    private static bool Chapter(ArmyPainterSchemeService svc,string archetype,out FactionSchemeID id,
        out ArmyPainterSchemeData data)
    {
        id=default;data=null!;
        var stock=svc._builtInSchemes;
        if(stock==null||stock.Count is <1 or >4096)return false;
        for(int i=0;i<stock.Count;i++){
            var row=stock[i];
            if(row==null||row.Identifier!="blacktemplars"||row.Faction!=Faction.SpaceMarine||row.BaseValues==null)continue;
            var candidate=new FactionSchemeID(i,false);
            if(!Resolves(svc,candidate,archetype,row.Pointer))continue;
            id=candidate;data=row;
            return true;
        }
        return false;
    }

    // The distant Terminator does not necessarily have the close-up material
    // set. Leave its stock binding in place and use the native three colours.
    private static void UpdateCastellanLevel(Body b)
    {
        var level=b.Model.LODLevel;
        if(level==b.PaintLevel&&!b.SimpleDirty)return;
        b.SimpleDirty=false;
        if(b.Tinted)RestorePaint(b);
        b.PaintLevel=level;b.PaintAfter=0;
        if(level!=VisibilityLOD.None&&reports.Add("lod:"+level))
            Plugin.Info($"[BT Paint] Castellan entity={b.Entity} lod={level} route={(b.NativeOnly?"stock":level==VisibilityLOD.Highest?"detailed":"native-simple")}");
    }

    // A default slot can render as the donor's Dark Angels palette.
    // Verify both ends of the lookup and keep the actual original, not the
    // black template used to derive role colours, for pool return.
    private static void Paint(Body b)
    {
        var m=b.Model;
        var service=RunAndGunVisualPuppet.PuppetFactory?.ArmyPainterSchemeService?.TryCast<ArmyPainterSchemeService>();
        var key=m.SchemeID;
        if(service==null||key==null||!ReadNative(service,key,out var original)){
            Notice("not-ready","Painter not yet ready; retrying local models.");
            return;
        }
        var native=key.FactionScheme;
        string kind=key.Archetype;
        bool fallback=original.Identifier=="darkangels";
        if(!fallback&&original.Identifier!="blacktemplars"){
            b.PaintAfter=Time.unscaledTime+5;
            if(reports.Add("non-default"))Plugin.Info("[BT Paint] unrelated model scheme preserved.");
            return;
        }
        var stock=service._builtInSchemes;
        bool direct=!native.Dynamic&&stock!=null&&native.Index>=0&&native.Index<stock.Count&&
            stock[native.Index]?.Pointer==original.Pointer;
        if(!direct&&(Session.View is not {} view||
           !Equal(native,new ModelSchemeID(view.LocalPlayerBattleSlotId,kind).FactionScheme))){
            if(reports.Add("foreign-index"))Plugin.Info("[BT Paint] non-local model scheme preserved.");
            return;
        }
        if(!StockRow(service,original)||!Resolves(service,native,kind,original.Pointer)){
            if(reports.Add("unpaired"))Plugin.Info("[BT Paint] unpaired scheme preserved.");
            return;
        }
        bool found=Chapter(service,kind,out var standard,out var basis);
        if(!found){
            if(fallback){Notice("missing-bt","Native Black Templars scheme unavailable; will retry.");return;}
            basis=original;standard=native;
        }

        var target=standard;
        var paint=basis;
        Lease? lease=null;
        bool simple=b.Style==Livery.Castellan&&b.PaintLevel!=VisibilityLOD.Highest&&!b.NativeOnly;
        if(simple&&!fallback){target=native;paint=original;}
        if(!simple&&b.Style!=Livery.Chapter&&!b.NativeOnly){
            var list=service._dynamicSchemeList;
            if(list!=null&&list.Pointer!=service._builtInSchemes?.Pointer&&list.Pointer!=service._customSchemes?.Pointer&&
               list.Count is >=0 and <4096){
                try{
                    var own=Reserve(list,basis,b.Style,stock);
                    if(own!=null&&Valid(own)){
                        var id=new FactionSchemeID(own.Index,true);
                        if(Resolves(service,id,kind,own.Data.Pointer)){
                            target=id;paint=own.Data;lease=own;
                        }
                    }
                }catch(Exception e){Notice("role-copy","Role colour unavailable; using chapter base: "+e.GetBaseException().Message);}
            }
        }
        if(!simple&&Equal(target,native)){
            if(reports.Add("native/"+b.Style))
                Plugin.Info($"[BT Paint] {b.Style} entity={b.Entity} native blacktemplars already resolved.");
            if(b.Style is Livery.Chapter or Livery.Duelist)b.PaintAfter=Time.unscaledTime+6;
            return;
        }
        if(m.SchemeID is not {} shown||!Equal(shown.FactionScheme,native)||shown.Archetype!=kind||
           !Resolves(service,native,kind,original.Pointer))return;
        b.Native=native;b.Repaint=target;b.PaintLease=lease;b.SimplePaint=simple;
        b.OriginalScheme=original.Pointer;b.TargetScheme=paint.Pointer;b.Service=service.Pointer;b.Tinted=true;
        try{
            SetPaint(service,b,target);
            if(m.SchemeID is not {} active||!Equal(active.FactionScheme,target)||
               !Resolves(service,target,active.Archetype,b.TargetScheme)){
                RestorePaint(b);
                Notice("paint-readback","Model colour did not bind; will retry.");
                return;
            }
            if(b.Structure)buildingPaints++;
            else if(lease==null)basePaints++;
            else paints++;
            string description=b.Structure?"structure":b.Style.ToString();
            if(reports.Add("colour/"+description+"/"+original.Identifier+"/"+paint.Identifier))
                Plugin.Info($"[BT Paint] {description} entity={b.Entity} {original.Identifier} -> {paint.Identifier} verified, simple={b.SimplePaint||b.Structure&&m.UseStructureSimpleColors}.");
        }catch{
            RestorePaint(b);
            throw;
        }
    }

    // A valid scheme ID does not guarantee a working shader. Allow a transient
    // LOD swap, but never cycle a broken palette onto the same pooled body.
    private static void CheckRolePaint(Body b)
    {
        string? fault=null;
        try{
            var skins=b.Model.transform.GetComponentsInChildren<SkinnedMeshRenderer>(false);
            if(skins==null||skins.Length is 0 or >48)return;
            foreach(var skin in skins){
                if(skin==null||!skin.enabled||skin.sharedMesh==null)continue;
                var materials=skin.sharedMaterials;
                if(materials==null||materials.Length==0){fault="no materials";break;}
                foreach(var material in materials){
                    var shader=material==null?null:material.shader;
                    if(shader==null||!shader.isSupported||shader.name=="Hidden/InternalErrorShader"){
                        fault=shader==null?"missing shader":shader.name;
                        break;
                    }
                }
                if(fault!=null)break;
            }
        }catch(Exception e){fault=e.GetBaseException().Message;}
        if(fault==null){b.BadSkinSamples=0;return;}
        if(++b.BadSkinSamples<2)return;
        b.NativeOnly=true;
        RestorePaint(b);
        b.PaintAfter=0;
        Notice("native:"+b.Style,$"{b.Style} entity={b.Entity} palette disabled for this model: {fault}");
    }

    private static void RestorePaint(Body b)
    {
        if(!b.Tinted)return;
        try{
            var m=b.Model;
            if(m.WasCollected||m.SchemeID is not {} key||!Equal(key.FactionScheme,b.Repaint)||
               (!b.Structure&&!IsMemberModel(m,b.Entity))||
               (b.Structure&&m.EntityInfo is {} info&&info.EntityId>0&&info.EntityId!=b.Entity))return;
            var service=RunAndGunVisualPuppet.PuppetFactory?.ArmyPainterSchemeService?.TryCast<ArmyPainterSchemeService>();
            if(service==null||service.Pointer!=b.Service||
               b.PaintLease is {} lease&&(!Valid(lease)||service._dynamicSchemeList?.Pointer!=lease.List.Pointer)||
               !Resolves(service,b.Repaint,key.Archetype,b.TargetScheme)||
               !Resolves(service,b.Native,key.Archetype,b.OriginalScheme))return;
            SetPaint(service,b,b.Native,true);
        }finally{Forget(b);}
    }
    // If UM or another painter appends after us, retain the receipt until our
    // entry becomes the tail again. Never move a live index or add a duplicate.
    private static void ClosePaint()
    {
        for(int i=leases.Count-1;i>=0;i--){
            var l=leases[i];
            try{
                if(!Valid(l)){leases.RemoveAt(i);continue;}
                if(l.List.Count!=l.Index+1)continue;
                l.List.RemoveAt(l.Index);
                leases.RemoveAt(i);
            }catch(Exception e){Fault(e);}
        }
    }
}
