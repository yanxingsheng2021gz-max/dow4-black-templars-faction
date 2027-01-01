using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Code.ArmyPainter.Serialization;
using Assets.Code.Gameplay.Puppet;
using KingArt.BattleLib;
using KingArt.BattleLib.Factions;
using KingArt.Dow.Pool;
using UnityEngine;
using Simple=Assets.Code.ArmyPainter.ArmyPainterSimpleColors;
using V=System.Numerics.Vector3;

namespace BlackTemplars;

public static class VisualCases
{
    public static int Run(string root){
        BepInEx.Paths.PluginPath=root;
        return Regalia.Exercise();
    }
    public static string Triad(string fixtures,string pack)=>Regalia.ExerciseTriad(fixtures,pack);
}
internal static partial class Regalia
{
    private static PartData TestPart(bool cut=false,string bone="auto",bool helmet=false){
        var material=new Surface(System.Numerics.Vector4.One,.4f,.6f,false,null,null,null,null,null);
        var coords=helmet?new[]{new V(-.12f,-.1f,-.12f),new V(.12f,-.1f,.15f),new V(0,.2f,0)}:new[]{V.Zero,V.UnitX,V.UnitY};
        return new(new Placement(bone,V.Zero,V.Zero,1,cut),
            new[]{new Geometry(coords,null,null,null,new[]{0,1,2},material)},1);
    }
    private static void CheckRole(ModelInstance model,Livery style){
        if(!puppets.TryGetValue(model.Pointer,out var body)||!body.Bound||body.Style!=style||!body.Tinted)
            throw new Exception("Role not painted: "+style+" "+string.Join(" ",Plugin.Messages));
    }
    internal static int Exercise()
    {
        int n=0;
        void Check(bool ok,string id){if(!ok)throw new InvalidOperationException(id);n++;}
        void Step(){Time.unscaledTime+=2;Update();}
        Install(new HarmonyLib.Harmony());
        var svc=RunAndGunVisualPuppet.PuppetFactory.ArmyPainterSchemeService;
        var list=svc._dynamicSchemeList;
        var stock=new ArmyPainterSchemeData("blacktemplars");
        var blue=new ArmyPainterSchemeData("ultramarines");
        var other=new ArmyPainterSchemeData("umcompanyvet");
        svc._builtInSchemes.Add(stock);svc._builtInSchemes.Add(blue);
        var original=stock.BaseValues._baseMaterialMapping["Primary"].Color;
        var originalDecal=stock.DecalValues._definedDecals["chapter"].DefaultColors.ColorR;
        ModelInstance Spawn(int id,string unit,int side=1,int paint=0){
            var m=new ModelInstance();
            m.EntityInfo.EntityId=id;m.RefreshID(new FactionSchemeID(paint,false));
            Session.View.EntitySystemActor.Items[id]=new Actor{Identifier=unit,BattleSlotId=side,EntityId=id};
            Assigned(m,id);
            return m;
        }
        var bt=Spawn(10,Roster.Champion);
        var line=Spawn(11,Roster.Crusaders);
        var elite=Spawn(12,Roster.Brethren);
        var hel=Spawn(13,"unit_spm_termcptuniq_default");
        var enemy=Spawn(14,Roster.Champion,2);
        var um=Spawn(15,"unit_um_calgar",1,1);
        var custom=Spawn(16,Roster.Crusaders,1,1);
        int created=GameObject.Created,meshes=Mesh.Created;
        Step();Step();
        CheckRole(bt,Livery.Duelist);CheckRole(line,Livery.Initiate);CheckRole(elite,Livery.Veteran);CheckRole(hel,Livery.Marshal);
        Check(GameObject.Created==created&&Mesh.Created==meshes&&Plugin.Messages.All(x=>x.StartsWith("[BT Paint]")),"no mesh creation or warnings for empty slots");
        Check(!puppets[enemy.Pointer].Bound&&!puppets[um.Pointer].Bound&&!puppets[custom.Pointer].Tinted,"foreign ownership");
        Check(list.Count==4,"no extraneous colours");
        Check(stock.BaseValues._baseMaterialMapping["Primary"].Color==original&&
            stock.DecalValues._definedDecals["chapter"].DefaultColors.ColorR==originalDecal,"native colours must remain untouched");
        foreach(var b in puppets.Values.Where(x=>x.Tinted)){
            var applied=list[b.Repaint.Index];
            var p=Palette.Of(b.Style);
            Check(applied.BaseValues._baseMaterialMapping["Primary"].Color==RGB(p.Plate),"armour");
            Check(applied.BaseValues._baseMaterialMapping["Secondary"].Color==RGB(p.Shoulder),"shoulder");
            Check(applied.DecalValues._definedDecals["chapter"].DefaultColors.ColorR==RGB(p.Crest),"cross");
        }
        var champion=list[bt.SchemeID.FactionScheme.Index];
        var colours=champion.BaseValues._baseMaterialMapping;
        Check(champion.Identifier=="bt2_local_champion_ivory"&&colours["Primary"].Color==RGB(0x101216)&&
            colours["Secondary"].Color==RGB(0xF2E9D4)&&colours["Trim"].Color==RGB(0xE2B456)&&
            colours["Cloth"].Color==RGB(0xE9D5A8)&&colours["SecondaryCloth"].Color==RGB(0x80131A)&&
            colours["Helmet"].Color==RGB(0x101216)&&colours["Eyes"].Color==RGB(0xC21814),"ivory shoulders, bone tabard, crimson cloth, black helm");
        Check(champion.DecalValues._definedDecals["chapter"].DefaultColors.ColorR==RGB(0x101216)&&
            list[elite.SchemeID.FactionScheme.Index].BaseValues._baseMaterialMapping["Secondary"].Color==RGB(0x141518),
            "Champion black cross and ivory shoulders vs black veteran shoulders");
        list.Add(other);
        Preferences.Tints=false;Step();
        Check(leases.Count==4&&list.Count==5&&list[4]==other,"retain blocked leases and preserve foreign indices");
        Preferences.Tints=true;Step();
        Check(leases.Count==4&&list.Count==5&&list.Select(x=>x.Identifier).Distinct().Count()==5,"no doubled palette when re-enabled");
        Preferences.Tints=false;Step();
        list.RemoveAt(4);ClosePaint();
        Check(list.Count==0&&leases.Count==0,"release own tail when foreign entry removed");
        list.Add(other);
        for(int i=0;i<50;i++){
            Preferences.Tints=true;Step();
            Check(list.Count==5&&list[0]==other,"foreign palette stable");
            Preferences.Tints=false;Step();
            Check(list.Count==1&&list[0]==other&&!bt.SchemeID.FactionScheme.Dynamic,"normal cleanup");
        }
        Preferences.Tints=true;Step();
        var bones=new[]{"Head","PowerSword","RightHand","Spine01","Spine02","Arm","Chest","Foot"}.Select(x=>new Transform{name=x}).ToArray();
        var skin=new SkinnedMeshRenderer{bones=bones,sharedMaterials=new[]{new Material(new Shader{name="stock"})}};
        var src=skin.sharedMesh=new Mesh{vertexCount=600,Tris=Enumerable.Range(0,600).ToArray(),boneWeights=
            Enumerable.Range(0,600).Select(i=>new BoneWeight{boneIndex0=i<60?0:i<120?1:7,weight0=1f}).ToArray()};
        bt.transform.renderers=new object[]{skin};
        var body=puppets[bt.Pointer];
        // Synthetic meshes exercise private-cut limits; the following suite
        // reads unmodified Blender exports through the real asynchronous loader.
        var inputs=(Dictionary<string,PartData>)typeof(Parts).GetField("active",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        inputs[SocketSpec.All[0].Id]=TestPart();
        inputs[SocketSpec.All[1].Id]=TestPart();
        Step();Check(body.Equipped&&body.Pieces.Count==2&&skin.sharedMesh==src,"paired external parts, no cut");
        Check(body.Pieces[0].transform.parent==bones[0]&&body.Pieces[1].transform.parent==bones[1],"socket match");
        Check(puppets[line.Pointer].Pieces.Count==0&&puppets[elite.Pointer].Pieces.Count==0,"no line attachments");
        Check(!TestPart(true).SizedForReplacement(Joint.Head)&&!TestPart(true,helmet:true).SizedForReplacement(Joint.Sword),"wrong replacement size");
        inputs[SocketSpec.All[0].Id]=TestPart(true,helmet:true);
        inputs[SocketSpec.All[1].Id]=TestPart(true);
        Invalidate(Livery.Duelist);Step();
        Check(!body.Equipped&&skin.sharedMesh==src,"cut preference off");
        Preferences.CutMesh=true;Step();
        Check(body.Equipped&&skin.sharedMesh!=src&&skin.sharedMesh.Tris.Length==480&&src.Tris.Length==600,"private double cut");
        var edited=skin.sharedMesh;
        var old=body.Pieces.ToArray();
        Invalidate(Livery.Duelist);
        Check(skin.sharedMesh==src&&edited.Released&&old.All(x=>x.Released)&&!src.Released,"restore on hot replacement");
        src.isReadable=false;Step();
        Check(body.Pieces.Count==0&&skin.sharedMesh==src,"unreadable stock mesh");
        inputs[SocketSpec.All[1].Id]=TestPart();
        Invalidate(Livery.Duelist);Step();
        Check(body.Pieces.Count==1&&skin.sharedMesh==src,"unsafe helmet must not hide independent sword");
        Invalidate(Livery.Duelist);
        src.isReadable=true;
        Parts.Clear();
        Invalidate(Livery.Duelist);
        inputs[SocketSpec.All[1].Id]=TestPart(false,"absent");
        Step();
        Check(body.Pieces.Count==0,"unknown joint");
        inputs[SocketSpec.All[1].Id]=TestPart(false,"RightHand");
        Invalidate(Livery.Duelist);Step();
        Check(body.Pieces.Count==1&&body.Pieces[0].transform.parent==bones[2],"exact hand override");
        var hand=body.Pieces[0];Release(bt);
        Check(hand.Released&&skin.sharedMesh==src&&!bt.SchemeID.FactionScheme.Dynamic,"model returned to pool");
        var priest=Spawn(22,"unit_bt_t2_grimaldus");
        priest.transform.renderers=new object[]{skin};
        inputs[SocketSpec.All[3].Id]=TestPart();
        Step();CheckRole(priest,Livery.Chaplain);
        Check(puppets[priest.Pointer].Pieces.Count==1&&puppets[hel.Pointer].Bound,"officer eligibility");
        Parts.Clear();
        var red=new ArmyPainterSchemeData("bloodravens");
        var wine=new Color(.72f,.04f,.05f,1);
        red.BaseValues._baseMaterialMapping["nonstandard_plate"]=new SurfaceStyle{Color=wine};
        red.DecalValues._definedDecals["chapter"].Identifier="raven";
        svc._builtInSchemes.Add(red);
        int index=50;
        foreach(var seat in Triad.All){
            var hire=Spawn(index++,seat.Id);
            var root=hire.transform;
            var skeleton=new GameObject("rig").transform;
            skeleton.SetParent(root,false);
            var coatMaterial=new Material(new Shader{name="standard"});
            var coat=new SkinnedMeshRenderer{rootBone=skeleton,sharedMaterial=coatMaterial,sharedMaterials=new[]{coatMaterial},sharedMesh=new Mesh{vertexCount=1500}};
            root.renderers=seat.Tier==3?new object[]{new Collider(),coat}:new object[]{coat};
            var target=seat.Tier==3?skeleton:root;
            var originalSize=target.localScale=new Vector3(.9f,1,1.1f);
            Step();Step();
            if(seat.Officer==Roster.Helbrecht)Check(!puppets[hire.Pointer].Bound,"impossible duplicate of primary not painted");
            else{
                CheckRole(hire,seat.Officer==Roster.Grimaldus?Livery.Chaplain:Livery.Castellan);
                bool castellan=seat.Officer==Roster.Castellan;
                Check(target.localScale==(castellan?originalSize*1.22f:originalSize),"officer size scoped and non-compounding");
                if(seat.Tier==3)Check(root.localScale==new Vector3(1,1,1),"physics root not scaled");
                if(castellan){
                    target.localScale=originalSize;LateVisuals();LateVisuals();
                    Check(target.localScale==originalSize*1.22f,"late visual scale after animation");
                    Check(coat.Block.GetColor("_BaseColor").r==1,"rendered coat tint installed");
                    coat.Block.Values.Clear();Step();
                    Check(coat.Block.GetColor("_BaseColor").r==1,"restore tint after LOD change");
                    var own=list[hire.SchemeID.FactionScheme.Index];
                    Check(own.BaseValues._baseMaterialMapping["nonstandard_plate"].Color==wine&&
                        own.DecalValues._definedDecals["chapter"].Identifier=="chapter","native red material and chapter emblem");
                    Check(red.BaseValues._baseMaterialMapping["Primary"].Color==original&&
                        !stock.BaseValues._baseMaterialMapping.ContainsKey("nonstandard_plate"),"no stock material changes");
                    Check(own.Identifier=="bt2_local_castellan"&&own.BaseValues._baseMaterialMapping["Primary"].Color==RGB(0xA4161D),"independent red armour");
                    int paletteCount=list.Count;
                    for(int pass=0;pass<5;pass++){
                        foreach(var level in new[]{VisibilityLOD.Low,VisibilityLOD.Medium,VisibilityLOD.High}){
                            hire.LODLevel=level;Step();
                            Check(!hire.SchemeID.FactionScheme.Dynamic&&puppets[hire.Pointer].SimplePaint&&
                                puppets[hire.Pointer].PaintLease==null&&coat.Block.isEmpty,"distant model stays on native material");
                            Check(Simple.Plate==RGB(0xA4161D)&&target.localScale==originalSize*1.22f,"native red and scale retained");
                            int writesBefore=Simple.Writes,changesBefore=hire.Repaints;
                            Step();Step();
                            Check(writesBefore==Simple.Writes&&changesBefore==hire.Repaints,"stationary LOD: no refresh loop");
                        }
                        hire.LODLevel=VisibilityLOD.None;Step();
                        Check(!puppets[hire.Pointer].Tinted&&target.localScale==originalSize,"invisible model restored");
                        hire.LODLevel=VisibilityLOD.Highest;Step();
                        Check(puppets[hire.Pointer].PaintLease!=null&&hire.SchemeID.FactionScheme.Dynamic&&
                            list[hire.SchemeID.FactionScheme.Index]==own&&list.Count==paletteCount,"reuse one red close-up palette");
                    }
                }
                Check(puppets[hire.Pointer].Pieces.Count==0,"empty external slots for "+seat.Id);
            }
            Release(hire);
            Check(target.localScale==originalSize,"restore officer on pool return");
            Check(coat.Block.isEmpty,"restore renderer on pool return");
        }
        var fallback=Spawn(index++,Roster.Champion);
        var good=new Material(new Shader{name="native armour"});
        var error=new Material(new Shader{name="Hidden/InternalErrorShader"});
        var lod=new SkinnedMeshRenderer{sharedMesh=new Mesh(),sharedMaterials=new[]{good,error}};
        fallback.transform.renderers=new object[]{lod};
        Step();CheckRole(fallback,Livery.Duelist);
        lod.sharedMaterials=new[]{good};Step();CheckRole(fallback,Livery.Duelist);
        lod.sharedMaterials=new[]{good,error};Step();Step();Step();
        Check(puppets[fallback.Pointer].NativeOnly&&!fallback.SchemeID.FactionScheme.Dynamic,"bad submaterial restores native coat");
        int writes=fallback.Repaints;
        Step();Step();Check(writes==fallback.Repaints,"bad LOD does not loop");
        Release(fallback);
        var far=Spawn(index++,"unit_bt_t3_castellan");
        far.LODLevel=VisibilityLOD.Low;
        var nativeWrites=far.Repaints;
        var badLod=new SkinnedMeshRenderer{sharedMesh=new Mesh(),sharedMaterials=new[]{good}};
        far.transform.renderers=new object[]{badLod};
        Step();Step();
        Check(far.Repaints==nativeWrites&&!far.SchemeID.FactionScheme.Dynamic&&puppets[far.Pointer].SimplePaint,"spawn directly in low detail");
        int dyeWrites=Simple.Writes;
        far.RefreshID(far.SchemeID.FactionScheme);Refreshed(far);Step();Step();
        Check(Simple.Writes==dyeWrites+1&&far.Repaints==nativeWrites+1,"one repaint after same-level native refresh");
        badLod.sharedMaterials=new[]{error};Step();Step();
        Check(puppets[far.Pointer].NativeOnly&&!puppets[far.Pointer].Tinted,"persistent fault disables custom tint");
        far.LODLevel=VisibilityLOD.Highest;Step();Step();
        Check(!far.SchemeID.FactionScheme.Dynamic,"no detail retry for broken model");
        Release(far);
        var foreignSize=Spawn(index++,"unit_bt_t2_castellan");
        Step();foreignSize.transform.localScale=new Vector3(2,2,2);Release(foreignSize);
        Check(foreignSize.transform.localScale==new Vector3(2,2,2),"retain later scale change");
        var trooper=Spawn(index++,"unit_spm_terminator_stormbolter_default");
        Step();Check(trooper.transform.localScale==new Vector3(1,1,1)&&puppets[trooper.Pointer].Style==Livery.Chapter,"ordinary terminator unchanged");
        Release(trooper);
        Session.Pending=false;Session.Active=false;Step();
        Check(puppets.Count==0&&list.Count==1&&list[0]==other&&leases.Count==0,"leave battle");
        Check(!SocketSpec.CanTrim(true,true,true,200,30,Joint.Spine)&&!SocketSpec.CanTrim(true,true,true,200,30,Joint.RightHand),"never cut spine/hand");
        Check(!SocketSpec.CanTrim(true,true,true,200,63,Joint.Head)&&!SocketSpec.CanTrim(true,true,true,200,1,Joint.Sword),"cut bounds");
        Check(SocketSpec.BoneKind("bip001 R Hand")==Joint.RightHand&&SocketSpec.BoneKind("Bip001 Head")==Joint.Head,"auto bones");
        var role=Palette.Of(Livery.Marshal);
        Color32 white=new(255,255,255,255);
        Check(Equipment.Dye(white,new(255,0,0,0),role)==new Color32(0xB4,0x89,0x3E,255),"tint plate");
        Check(Equipment.Dye(white,new(0,255,0,0),role)==new Color32(0xC9,0x9A,0x3E,255),"tint trim");
        Check(Equipment.Dye(white,new(0,0,255,0),role)==new Color32(0x14,0x15,0x18,255),"tint cross");
        Check(Equipment.Dye(white,new(0,0,0,0),role)==white,"no tint");
        Check(Equipment.Mask(25,200,140,.5f,.5f)==new Color32(100,25,255,185),"HDRP mask");
        return n;
    }
}
