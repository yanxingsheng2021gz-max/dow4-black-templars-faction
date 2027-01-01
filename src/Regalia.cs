using System;
using System.Collections.Generic;
using Assets.Code.ArmyPainter;
using HarmonyLib;
using KingArt.BattleLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Factions;
using KingArt.Dow.Pool;
using UnityEngine;
using Obj=UnityEngine.Object;

namespace BlackTemplars;

internal static partial class Regalia
{
    private sealed class Body
    {
        internal readonly ModelInstance Model;
        internal readonly int Entity;
        internal readonly List<GameObject> Pieces=new();
        internal Livery Style;
        internal FactionSchemeID Native,Repaint;
        internal Lease? PaintLease;
        internal IntPtr OriginalScheme,TargetScheme,Service;
        internal SkinnedMeshRenderer? Skin;
        internal Mesh? Original,Copy;
        internal bool Tinted,Bound,Equipped,Structure;
        internal bool NativeOnly;
        internal int BadSkinSamples;
        internal bool SimplePaint,SimpleDirty;
        internal VisibilityLOD PaintLevel;
        internal int Misses;
        internal float Check,Retry,PaintAfter;
        internal Transform? Scaled;
        internal Vector3 OriginalSize,AppliedSize;
        internal bool SizeChecked;
        internal SkinnedMeshRenderer? PaintedSkin;
        internal MaterialPropertyBlock? SavedBlock,CurrentBlock;
        internal Color AppliedTint;
        internal bool Reapplied;
        internal Body(ModelInstance model,int id){Model=model;Entity=id;}
        internal void Detach()
        {
            foreach(var go in Pieces)
                try{if(go!=null){go.SetActive(false);Obj.Destroy(go);}}catch(Exception e){Fault(e);}
            Pieces.Clear();
            try{
                if(Copy!=null&&Skin!=null&&Skin.sharedMesh==Copy)Skin.sharedMesh=Original!;
                if(Copy!=null)Obj.Destroy(Copy);
            }catch(Exception e){Fault(e);}
            Copy=Original=null;Skin=null;Equipped=false;Retry=0;
        }
        internal void Undo()
        {
            Detach();Bound=false;PaintAfter=0;
            try{RestoreSize();}catch(Exception e){Fault(e);}
            try{RestorePaint(this);}catch(Exception e){Fault(e);}
        }
        internal void RestoreSize()
        {
            if(officer==this)officer=null;
            var node=Scaled;
            Scaled=null;SizeChecked=false;
            if(node!=null&&node.localScale==AppliedSize)node.localScale=OriginalSize;
            RestoreTint();
        }
        private void RestoreTint()
        {
            var r=PaintedSkin;
            PaintedSkin=null;
            if(r==null||CurrentBlock==null||SavedBlock==null)return;
            r.GetPropertyBlock(CurrentBlock);
            if(CurrentBlock.GetColor("_BaseColor")==AppliedTint)
                r.SetPropertyBlock(SavedBlock.isEmpty?null:SavedBlock);
        }
        // The baked LOD can still display the stock texture even when the
        // dynamic scheme ID resolves. Tint only this model's largest body skin.
        internal void PaintSkin()
        {
            SkinnedMeshRenderer? body=null;
            int vertices=0;
            var skins=Model.transform.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if(skins==null||skins.Length>48)return;
            foreach(var r in skins){
                if(r==null||!r.enabled||r.sharedMesh==null||r.sharedMesh.vertexCount<=vertices||
                   r.sharedMaterial==null||!r.sharedMaterial.HasProperty("_BaseColor"))continue;
                vertices=r.sharedMesh.vertexCount;body=r;
            }
            if(PaintedSkin!=body)RestoreTint();
            if(body==null){
                if(reports.Add("baked:"+Entity))Plugin.Info($"[BT Paint] Castellan entity={Entity} baked material path; skins={skins.Length}, no direct base tint.");
                return;
            }
            CurrentBlock??=new MaterialPropertyBlock();
            body.GetPropertyBlock(CurrentBlock);
            if(PaintedSkin==body&&CurrentBlock.GetColor("_BaseColor")==AppliedTint)return;
            SavedBlock??=new MaterialPropertyBlock();
            body.GetPropertyBlock(SavedBlock);
            PaintedSkin=body;
            AppliedTint=new Color(1f,.16f,.19f,1f);
            CurrentBlock.SetColor("_BaseColor",AppliedTint);
            if(body.sharedMaterial.HasProperty("_EmissiveColor"))
                CurrentBlock.SetColor("_EmissiveColor",new Color(.22f,.004f,.006f,1));
            body.SetPropertyBlock(CurrentBlock);
            body.GetPropertyBlock(CurrentBlock);
            if(reports.Add("skin:"+Entity))
                Plugin.Info($"[BT Paint] Castellan entity={Entity} mesh={body.name} vertices={vertices} tintReadback={CurrentBlock.GetColor("_BaseColor")==AppliedTint}");
        }
        internal void SizeCastellan()
        {
            if(SizeChecked)return;
            var root=Model.transform;
            if(root==null||!root.gameObject.activeInHierarchy)return;
            var node=root;
            // ModelInstance can own physics. Prefer the highest isolated visual
            // branch containing the skeleton; never scale a collider subtree.
            if(root.GetComponentsInChildren<Collider>(true).Length!=0){
                var skins=root.GetComponentsInChildren<SkinnedMeshRenderer>(false);
                if(skins==null||skins.Length==0)return;
                foreach(var skin in skins){
                    if(skin==null||!skin.enabled||skin.rootBone is not {} bone)continue;
                    for(int i=0;i<32&&bone!=root;i++){
                        var parent=bone.parent;
                        if(parent==null)break;
                        if(bone.GetComponentsInChildren<Collider>(true).Length==0)node=bone;
                        else break;
                        bone=parent;
                    }
                    if(bone!=root&&!bone.IsChildOf(root))node=root;
                    if(node!=root)break;
                }
                if(node==root){
                    SizeChecked=true;
                    Notice("castellan-size","No isolated Castellan skeleton; retained native size.");
                    return;
                }
            }
            var size=node.localScale;
            if(!float.IsFinite(size.x+size.y+size.z)||size.x<=0||size.y<=0||size.z<=0)return;
            OriginalSize=size;AppliedSize=size*1.22f;
            SizeChecked=true;Scaled=node;officer=this;Reapplied=false;
            node.localScale=AppliedSize;
            if(reports.Add("castellan-size-ok"))Plugin.Info($"[BT Paint] Castellan entity={Entity} visual scale=1.22 node={node.name} verified={node.localScale==AppliedSize}");
        }
    }
    private static Body? officer;
    internal static void LateVisuals()
    {
        if(officer is not {} b||!Session.Active||!Preferences.Tints||!b.Bound||!b.Tinted||
           b.Scaled==null||b.Model.WasCollected||!IsMemberModel(b.Model,b.Entity))return;
        // Unity's animator rewrites root_JNT after Update. Use the original
        // absolute scale, not a multiplier on the previous frame.
        if(b.Scaled.localScale==b.OriginalSize){
            b.Scaled.localScale=b.AppliedSize;
            if(!b.Reapplied){b.Reapplied=true;Plugin.Info("[BT Paint] Castellan: restored rig size after animation.");}
        }
    }
    private static readonly Dictionary<IntPtr,Body> puppets=new();
    private static readonly HashSet<string> reports=new();
    private static readonly List<IntPtr> keys=new();
    private static int main,faults;
    private static bool installed,external,allowCuts,tint,wasLive;
    private static float poll,scan,reportAt;
    private static int paints,basePaints,buildingPaints,refreshed;
    private static long cleanAfter;
    private static Vows? match;
    internal static void Install(Harmony h)
    {
        main=Environment.CurrentManagedThreadId;
        try{
            var release=AccessTools.Method(typeof(ModelInstance),"OnReturnInstance",Type.EmptyTypes);
            var assign=AccessTools.Method(typeof(ModelInstance),"RefreshID",new[]{typeof(int),typeof(FactionSchemeID),typeof(string)});
            h.Patch(release,prefix:new HarmonyMethod(typeof(Regalia),nameof(Release)));
            h.Patch(assign,postfix:new HarmonyMethod(typeof(Regalia),nameof(Assigned)));
            installed=true;
        }catch(Exception e){Plugin.Warn("Role paint and optional parts unavailable: "+e.Message);}
        try{
            var slot=AccessTools.Method(typeof(ArmyPainterSchemeService),"GetSchemeFromBattleSlotConfig",
                new[]{typeof(BattleSetup),typeof(BattleSlotId),typeof(string),typeof(bool)});
            h.Patch(slot,postfix:new HarmonyMethod(typeof(Regalia),nameof(LocalScheme)));
        }catch(Exception e){Plugin.Warn("[BT Paint] slot lookup unavailable: "+e.Message);}
        try{
            var refresh=AccessTools.Method(typeof(ModelInstance),"RefreshID",new[]{typeof(FactionSchemeID)});
            h.Patch(refresh,postfix:new HarmonyMethod(typeof(Regalia),nameof(Refreshed)));
        }catch(Exception e){Plugin.Warn("[BT Paint] refresh callback unavailable: "+e.Message);}
    }
    private static void Notice(string key,string msg){if(reports.Add(key))Plugin.Warn("[BT] "+msg);}
    private static void Fault(Exception e){if(faults++<4)Plugin.Warn("[BT] "+e.GetBaseException().Message);}
    private static void Release(ModelInstance __instance)
    {
        if(Environment.CurrentManagedThreadId!=main||puppets.Count==0)return;
        try{if(puppets.Remove(__instance.Pointer,out var body))body.Undo();}
        catch(Exception e){Fault(e);}
    }
    private static void Assigned(ModelInstance __instance,int __0)
    {
        if(!installed||Environment.CurrentManagedThreadId!=main||__instance==null)return;
        if(repainting!=IntPtr.Zero&&__instance.Pointer==repainting)return;
        // A new battle can assign models before the first Update after unloading.
        // Retire the old match before recording the first new puppet.
        if(match!=null&&match!=Session.Orders)Clear();
        if(puppets.TryGetValue(__instance.Pointer,out var seen)&&seen.Entity==__0){
            seen.SimpleDirty=seen.SimplePaint;
            seen.Check=seen.PaintAfter=0;
            return;
        }
        Release(__instance);
        if(!Session.Pending||__0<=0||puppets.Count>=384)return;
        try{
            if(!__instance.WasCollected)puppets[__instance.Pointer]=new Body(__instance,__0);
        }catch(Exception e){Fault(e);}
    }
    // Building stages, vehicle ownership and weapon changes can refresh the
    // scheme without assigning the pooled instance again. Never recurse here.
    private static void Refreshed(ModelInstance __instance)
    {
        if(!installed||Environment.CurrentManagedThreadId!=main||!Session.Pending||__instance==null)return;
        try{
            if(__instance.Pointer!=repainting&&puppets.TryGetValue(__instance.Pointer,out var b)){
                b.SimpleDirty=b.SimplePaint;
                b.Check=b.PaintAfter=0;
            }
        }catch(Exception e){Fault(e);}
    }
    private static bool Identify(BattleView view,Body b,out Livery style)
    {
        style=default;
        var m=b.Model;
        var entities=view.EntitySystemActor;
        var units=view.UnitSystemActor;
        int side=Session.Slot;
        if(m.WasCollected||m.transform==null||side<=0||entities==null)return false;
        // A visual member need not have its own entity actor. A conflicting
        // actor is never trusted; the owning squad or building is mandatory.
        if(entities.TryGetActor(b.Entity,out var member)&&
           (member==null||member.EntityId!=b.Entity||(int)member.BattleSlotId!=side))return false;
        var structure=view.StructureSystemActor;
        if(structure!=null&&structure.IsStructure(b.Entity,out var site)){
            var building=structure.GetStructureActor(site);
            if(building==null||(int)building.BattleSlotId!=side||!ChapterSite(building.Identifier)||
               !IsBuildingModel(view,m,b.Entity))return false;
            style=Livery.Chapter;
            b.Structure=true;
            return true;
        }
        if(units==null||!IsMemberModel(m,b.Entity))return false;
        b.Structure=false;
        int id=b.Entity;
        if(!units.IsUnit(id,out _)&&!units.TryGetUnitEntityId(b.Entity,out id)){
            if(!units.IsVehicle(b.Entity))return false;
            id=units.GetUnitEntityIdByVehicleEntityId(b.Entity);
        }
        if(!entities.TryGetActor(id,out var squad)||squad==null||squad.EntityId!=id||
           (int)squad.BattleSlotId!=side||!units.IsUnit(id,out var key))return false;
        var unit=units.GetUnitActor(key);
        if(unit==null||unit.EntityId!=id)return false;
        if(unit.IsAttachedToAnotherUnit){
            int parent=unit.AttachedToUnitEntityId;
            if(parent<=0||parent==id||!entities.TryGetActor(parent,out var host)||host==null||
               host.EntityId!=parent||(int)host.BattleSlotId!=side)return false;
        }
        if(unit.IsAnotherUnitAttached){
            var members=unit.AttachedMemberIds;
            if(members==null||members.Count is <1 or >32)return false;
            for(int i=0;i<members.Count;i++){
                if(members[i]!=b.Entity)continue;
                int original=unit.AttachedUnitEntityId;
                if(original<=0||original==id||!entities.TryGetActor(original,out var attached)||
                   attached==null||attached.EntityId!=original||(int)attached.BattleSlotId!=side||
                   !units.IsUnit(original,out var originalUnit))return false;
                var source=units.GetUnitActor(originalUnit);
                if(source==null||source.EntityId!=original||!source.IsAttachedToAnotherUnit||
                   source.AttachedToUnitEntityId!=id)return false;
                squad=attached;
                break;
            }
        }
        var idKey=squad.Identifier;
        if(string.IsNullOrEmpty(idKey))return false;
        if(idKey is "unit_spm_termcptuniq_default" or "unit_spm_termcptuniq_assaultcannon" or "unit_spm_termcptuniq_hammer")
            idKey=Roster.Helbrecht;
        if(Triad.Find(idKey) is {} seat&&!Triad.AllowedRole(Session.Hero,seat))return false;
        if(Triad.Primary(idKey)&&idKey!=Session.Hero)return false;
        switch(Triad.Canonical(idKey)){
            case Roster.Crusaders:style=Livery.Initiate;break;
            case Roster.Brethren:style=Livery.Veteran;break;
            case Roster.Champion:style=Livery.Duelist;break;
            case Roster.Helbrecht:style=Livery.Marshal;break;
            case Roster.Grimaldus:style=Livery.Chaplain;break;
            case Roster.Castellan:style=Livery.Castellan;break;
            case Roster.Intercessors:case Roster.Outriders:case Roster.Redemptor:
            case Roster.Gladiator:case Roster.Repulsor:case Roster.Terminators:
            case "unit_spm_intercessor_stalker_boltrifle":case "unit_spm_intercessor_auxgrenade":
            case "unit_spm_intercessor_auto_boltrifle":case "unit_spm_intercessor_auto_boltrifle_auxgrenade":
            case "unit_spm_terminator_assaultcannon":case "unit_spm_terminator_hvyflamer":
            case "unit_spm_asintercessor_chainswd_default":case "unit_spm_asintercessor_sgt-hammer":
            case "unit_spm_asintercessor_sgt-powerswd":case "unit_spm_bladeguard_default":
            case "unit_spm_droppod_stormbolter_reserve":
            case "unit_spm_eradic_meltarifle_default":case "unit_spm_eradic_heavymeltarifle":
            case "unit_spm_terminator_stormbolter_default":case "unit_spm_asintjumppack_jump":
            case "unit_spm_gladiator_reaper_default":case "unit_spm_gladiator_valiant":
            case "unit_spm_repulsorexec_plasmainci_default":case "unit_spm_repulsorexec_lasdestroyer":
            case "unit_spm_dreadnoughtrdm_onsgatling_default":case "unit_spm_dreadnoughtrdm_plasmainci":
                style=Livery.Chapter;break;
            default:return false;
        }
        string name=m.transform.name.ToLowerInvariant();
        return !name.Contains("vfx")&&!name.Contains("corpse")&&!name.Contains("destruction");
    }
    internal static void Invalidate(Livery style)
    {
        foreach(var b in puppets.Values)if(b.Bound&&b.Style==style)b.Detach();
    }
    private static void Prune()
    {
        if(leases.Count==0||Environment.TickCount64<cleanAfter)return;
        cleanAfter=Environment.TickCount64+1000;
        ClosePaint();
    }
    internal static void Update()
    {
        if(!installed||Environment.CurrentManagedThreadId!=main)return;
        if(!Session.Pending){
            if(wasLive||puppets.Count>0)Clear();
            else Prune();
            return;
        }
        if(match!=null&&match!=Session.Orders)Clear();
        if(!Session.Active||Time.unscaledTime<poll)return;
        match=Session.Orders;wasLive=true;
        float now=Time.unscaledTime;poll=now+.10f;
        if(external!=Preferences.External||allowCuts!=Preferences.CutMesh||tint!=Preferences.Tints){
            keys.Clear();keys.AddRange(puppets.Keys);
            foreach(var k in keys)if(puppets.TryGetValue(k,out var b)){
                if(tint!=Preferences.Tints)b.Undo();else b.Detach();
                b.Check=0;
            }
            if(!Preferences.External)Parts.Clear();
            if(!Preferences.Tints)ClosePaint();
            external=Preferences.External;allowCuts=Preferences.CutMesh;tint=Preferences.Tints;
        }
        if(!tint)Prune();
        if(!external&&!tint||Session.View is not {} view)return;
        if(external)Parts.Poll(now);
        if(now>=scan){
            scan=now+1.5f;
            Discover(view);
        }
        bool paint=tint&&ChapterSelected(view);
        if(paint&&reportAt==0)reportAt=now+4;
        int budget=12;
        keys.Clear();keys.AddRange(puppets.Keys);
        foreach(var key in keys){
            if(!puppets.TryGetValue(key,out var b)||now<b.Check)continue;
            try{
                if(!Identify(view,b,out var style)){
                    if(b.Bound)b.Undo();
                    if(++b.Misses>=18)puppets.Remove(key);
                    continue;
                }
                if(b.Bound&&b.Style!=style)b.Undo();
                if(!b.Bound){
                    b.Style=style;b.Bound=true;b.Misses=0;
                }
                if(!paint&&b.SizeChecked)b.RestoreSize();
                if(!paint&&b.Tinted)RestorePaint(b);
                if(paint&&b.Tinted&&(b.Model.SchemeID is not {} modelScheme||!Equal(modelScheme.FactionScheme,b.Repaint)||
                   b.PaintLease!=null&&!Valid(b.PaintLease))){
                    Forget(b);b.PaintAfter=0;refreshed++;
                }
                if(paint&&style==Livery.Castellan)UpdateCastellanLevel(b);
                if(paint&&!b.Tinted&&now>=b.PaintAfter&&budget>0&&
                   (style!=Livery.Castellan||b.PaintLevel!=VisibilityLOD.None)){
                    budget--;
                    b.PaintAfter=now+1.5f;
                    try{Paint(b);}catch(Exception e){Fault(e);}
                }
                b.Check=style==Livery.Castellan?now+.10f:now+.28f;
                if(b.Tinted&&(b.SimplePaint||b.PaintLease!=null)&&style is Livery.Duelist or Livery.Castellan)
                    CheckRolePaint(b);
                if(style==Livery.Castellan&&paint&&b.Tinted&&(b.PaintLease!=null||b.SimplePaint)){
                    b.SizeCastellan();
                    if(!b.SimplePaint)b.PaintSkin();
                }
                if(!external||style==Livery.Chapter)continue;
                if(b.Equipped&&(b.Skin==null||!b.Skin.enabled||!b.Skin.gameObject.activeInHierarchy||
                   b.Skin.sharedMesh!=(b.Copy??b.Original)||b.Pieces.Exists(x=>x==null)))b.Detach();
                if(!b.Equipped&&now>=b.Retry){
                    b.Retry=now+1.5f;
                    if(HasAsset(b.Style))Equip(b);
                }
            }catch(Exception e){b.Undo();puppets.Remove(key);Fault(e);}
        }
        if(paint&&now>=reportAt){
            reportAt=float.PositiveInfinity;
            int bound=0,sites=0;
            foreach(var b in puppets.Values)if(b.Bound){bound++;if(b.Structure)sites++;}
            Plugin.Info($"[BT Paint] local models tracked={puppets.Count}, verified={bound}, sites={sites}, "+
                $"role={paints}, chapter={basePaints}, structures={buildingPaints}, refresh={refreshed}, faults={faults}.");
        }
    }
    internal static void Clear()
    {
        if(Environment.CurrentManagedThreadId!=main)return;
        if(wasLive)Plugin.Info($"[BT Paint] finished: tracked={puppets.Count}, role={paints}, chapter={basePaints}, structures={buildingPaints}, refresh={refreshed}, faults={faults}.");
        keys.Clear();keys.AddRange(puppets.Keys);
        foreach(var key in keys)if(puppets.Remove(key,out var body))body.Undo();
        Parts.Clear();ClosePaint();
        reports.Clear();scan=poll=reportAt=0;paints=basePaints=buildingPaints=refreshed=0;
        faults=0;wasLive=false;match=null;
    }
}
