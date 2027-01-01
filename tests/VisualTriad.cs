using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Assets.Code.ArmyPainter.Serialization;
using Assets.Code.Gameplay.Puppet;
using KingArt.BattleLib;
using KingArt.BattleLib.Factions;
using KingArt.Dow.Pool;
using UnityEngine;

namespace BlackTemplars;

internal static partial class Regalia
{
    internal static string ExerciseTriad(string fixtures,string pack)
    {
        int n=0;
        void Check(bool ok,string detail){
            if(!ok)throw new InvalidOperationException(detail+" / "+string.Join(" ",Plugin.Messages.TakeLast(5)));
            n++;
        }
        using var doc=JsonDocument.Parse(File.ReadAllBytes(pack));
        var ops=doc.RootElement.GetProperty("ops").EnumerateArray().ToArray();
        var primaries=ops.Single(op=>op.GetProperty("op").GetString()=="addFaction")
            .GetProperty("heroes").EnumerateArray().Select(id=>id.GetString()!).ToArray();
        var clones=ops.Where(op=>op.GetProperty("op").GetString()=="cloneUnit")
            .Select(op=>op.GetProperty("unit").GetString()!).ToArray();
        Check(primaries.SequenceEqual(new[]{Roster.Helbrecht}),"the Marshal is the only lobby primary");
        Check(ops.Where(op=>op.GetProperty("op").GetString()=="cloneUnit")
            .All(op=>op.GetProperty("faction").GetString()=="SpaceMarine"),"private units use the native battle faction");
        Check(clones.ToHashSet().SetEquals(Triad.All.Select(o=>o.Id).Concat(new[]{Roster.Brethren,Roster.Crusaders,Roster.Champion,Roster.Redemptor,Roster.Gladiator,Roster.Repulsor,Roster.Terminators})),
            "clone IDs match selected pack");
        var assets=RunAndGunVisualPuppet.PuppetFactory.ArmyPainterSchemeService;
        var list=assets._dynamicSchemeList;
        var retained=list.ToArray();
        string root=Path.Combine(BepInEx.Paths.PluginPath,"BlackTemplars","Assets","Regalia");
        foreach(var slot in SocketSpec.All){
            string folder=Path.Combine(root,slot.Id);
            Directory.CreateDirectory(folder);
            string fixture=slot.Owner==Livery.Marshal?"two":slot.Target==Joint.Head?"mirrored":"static";
            File.Copy(Path.Combine(fixtures,fixture+".glb"),Path.Combine(folder,"part.glb"));
        }
        void Step(){Time.unscaledTime+=2;Update();}
        void Load(){
            var started=Stopwatch.StartNew();
            while(SocketSpec.All.Any(s=>Parts.Get(s)==null)&&started.ElapsedMilliseconds<6000){
                Step();
                Thread.Sleep(5);
            }
            foreach(var slot in SocketSpec.All)
                Check(Parts.Get(slot)?.Triangles==(slot.Owner==Livery.Marshal?8:4),"GLB load "+slot.Id);
            Step();
        }
        var rigs=new Dictionary<ModelInstance,SkinnedMeshRenderer>();
        var normalMaterial=new Material(new Shader{name="stock"});
        var stock=new Mesh();
        var owned=UnityEngine.Object.Resources;
        int initial=owned.Count;
        void Assign(ModelInstance m,int id,string unit,bool member=false,int side=1,int paint=0){
            m.EntityInfo.EntityId=id;
            m.RefreshID(new FactionSchemeID(paint,false));
            var actors=Session.View.EntitySystemActor;
            actors.Items[id]=new Actor{Identifier=member?"member":unit,EntityId=id,BattleSlotId=side};
            if(member){
                int squad=id+1000;
                actors.Items[squad]=new Actor{Identifier=unit,EntityId=squad,BattleSlotId=side};
                actors.SquadOf[id]=squad;
            }else actors.SquadOf.Remove(id);
            Assigned(m,id);
        }
        ModelInstance Spawn(int id,string unit,bool member=false,int side=1,int paint=0){
            var m=new ModelInstance();
            var bones=new[]{"Head","PowerSword","RightHand","Spine01","Spine02","Arm","Chest","Backpack"}
                .Select((name,i)=>new Transform{name=name,position=new Vector3(0,i==6?1.7f:1f,0)}).ToArray();
            rigs[m]=new SkinnedMeshRenderer{bones=bones,sharedMesh=stock,sharedMaterials=new[]{normalMaterial}};
            m.transform.renderers=new object[]{rigs[m]};
            Assign(m,id,unit,member,side,paint);
            return m;
        }
        void Inspect(ModelInstance m,Livery style,params (string id,int joint)[] expected){
            CheckRole(m,style);
            var b=puppets[m.Pointer];
            var data=list[b.Repaint.Index];
            Check(b.Pieces.Count==expected.Length&&b.Equipped==(expected.Length!=0),"piece count "+style);
            Check(rigs[m].sharedMesh==stock&&!stock.Released&&b.Copy==null,"stock mesh unchanged");
            var p=Palette.Of(style);
            Check(data.BaseValues._baseMaterialMapping["Helmet"].Color==RGB(p.Helmet)&&
                data.BaseValues._baseMaterialMapping["Trim"].Color==RGB(p.Edge)&&
                data.BaseValues._baseMaterialMapping["Secondary"].Color==RGB(p.Shoulder)&&
                data.DecalValues._definedDecals["chapter"].DefaultColors.ColorR==RGB(p.Crest),"role palette "+style);
            Check(new[]{"Eyes","EyesSergeant","Visor"}.All(key=>data.BaseValues._baseMaterialMapping[key].Color==RGB(0xC21814)),
                "red lenses on all supported paint slots for "+style);
            foreach(var (id,index) in expected){
                var go=b.Pieces.Single(obj=>obj.name=="BT."+id);
                Check(!go.Released&&go.activeInHierarchy&&go.transform.parent==rigs[m].bones[index],"anchor "+id);
                var children=go.transform.Children;
                Check(children.Count==(style==Livery.Marshal?2:1),"decoded nodes "+id);
                foreach(var node in children){
                    var mesh=node.gameObject.Filter.sharedMesh;
                    Check(mesh.name=="BT.GLTF."+id&&mesh.Tris.Length==12&&!mesh.Released&&
                        !node.gameObject.Renderer.sharedMaterial.Released,"private geometry "+id);
                }
            }
        }
        void Officer(ModelInstance m,string id){
            if(id==Roster.Helbrecht)Inspect(m,Livery.Marshal,("helbrecht_sword",1));
            else if(id==Roster.Grimaldus)Inspect(m,Livery.Chaplain,("grimaldus_relic_backpack",6));
            else Inspect(m,Livery.Castellan);
        }
        int paths=0;
        var coverage=new HashSet<string>();
        Preferences.CutMesh=false;
        Preferences.External=Preferences.Tints=true;
        foreach(var first in primaries)
        foreach(var second in Roster.Officers.Where(x=>x!=first)){
            string last=Roster.Officers.Single(x=>x!=first&&x!=second);
            string t2=second.Replace("unit_bt_","unit_bt_t2_");
            string t3=last.Replace("unit_bt_","unit_bt_t3_");
            Session.Active=Session.Pending=true;
            Session.Orders=new();
            Session.View=new();
            Session.Hero=first;
            var a=Spawn(101,"unit_spm_termcptuniq_default");
            var b=Spawn(102,t2,true);
            var c=Spawn(103,t3);
            var d=Spawn(104,Roster.Champion,true);
            var line=Spawn(105,Roster.Crusaders,true);
            var brethren=Spawn(106,Roster.Brethren,true);
            var enemy=Spawn(107,t3,true,2);
            var blue=Spawn(108,"unit_um_calgar",false,1,1);
            var invalid=Spawn(109,first.Replace("unit_bt_","unit_bt_t2_"));
            Load();
            Officer(a,first);Officer(b,second);Officer(c,last);
            Inspect(d,Livery.Duelist,("emperors_champion_helm",0),("emperors_champion_black_sword",1));
            Inspect(line,Livery.Initiate);Inspect(brethren,Livery.Veteran);
            Check(list.Count==retained.Length+6,"six distinct role palettes");
            foreach(var other in new[]{enemy,blue,invalid})
                Check(!other.SchemeID.FactionScheme.Dynamic&&(!puppets.TryGetValue(other.Pointer,out var outsider)||
                    !outsider.Bound&&outsider.Pieces.Count==0),"excluded actor");
            coverage.UnionWith(new[]{first,t2,t3});
            var original=puppets.Values.SelectMany(body=>body.Pieces).ToArray();
            Check(original.Length==4,"all four pieces simultaneously");
            if(paths==0){
                var sword=original.Single(obj=>obj.name=="BT.helbrecht_sword");
                var file=Path.Combine(root,"helbrecht_sword","part.glb");
                File.Move(file,file+".withdrawn");
                Step();Step();
                Check(sword.Released&&!sword.activeInHierarchy&&puppets[a.Pointer].Pieces.Count==0&&
                    original.Where(obj=>obj!=sword).All(obj=>!obj.Released),"single hot removal without collateral changes");
                File.Move(file+".withdrawn",file);
                Load();Officer(a,first);
                var restored=puppets[a.Pointer].Pieces.Single();
                Preferences.External=false;
                Step();
                Check(restored.Released&&original.All(o=>o.Released)&&puppets.Values.All(body=>body.Pieces.Count==0)&&
                    owned.Skip(initial).All(o=>o.Released)&&list.Count==retained.Length+6,"external toggle releases only parts");
                Preferences.External=true;Preferences.Tints=false;
                Load();
                Check(list.SequenceEqual(retained)&&puppets.Values.Sum(body=>body.Pieces.Count)==4&&
                    puppets.Values.All(body=>!body.Tinted),"external attachment independent of role paint");
                Preferences.Tints=true;Step();
                Officer(a,first);Officer(b,second);Officer(c,last);
                Inspect(d,Livery.Duelist,("emperors_champion_helm",0),("emperors_champion_black_sword",1));
            }
            var previous=puppets[b.Pointer].Pieces.ToArray();
            Assign(b,202,"unit_um_tigurius",false,1,1);Step();
            Check(previous.All(obj=>obj.Released&&!obj.activeInHierarchy)&&!puppets[b.Pointer].Bound&&
                b.SchemeID.FactionScheme==new FactionSchemeID(1,false),"model reused by another faction");
            Assign(b,203,t2,true);Step();Officer(b,second);
            var current=puppets.Values.SelectMany(body=>body.Pieces).ToArray();
            Release(c);
            Check(!puppets.ContainsKey(c.Pointer)&&!c.SchemeID.FactionScheme.Dynamic,"pooled model restored");
            Session.Pending=Session.Active=false;
            Step();
            Check(!puppets.Any()&&list.SequenceEqual(retained)&&!leases.Any(),"session paint cleanup");
            Check(original.Concat(current).All(obj=>obj.Released&&!obj.activeInHierarchy),"no attached parts after exit");
            Check(owned.Skip(initial).All(item=>item.Released)&&!stock.Released,"GPU resources retired");
            Check(SocketSpec.All.All(s=>Parts.Get(s)==null),"loader reset");
            paths++;
        }
        Check(paths==2&&coverage.Count==5,"fixed Marshal and both legal paid seat orders");
        Session.Pending=Session.Active=true;Session.Orders=new();Session.View=new();
        Session.Hero=Roster.Helbrecht;
        var prior=Spawn(201,"unit_spm_termcptuniq_assaultcannon");
        Load();
        Officer(prior,Roster.Helbrecht);
        var old=puppets[prior.Pointer].Pieces.Single();
        // Fast change of match with no empty Update between old and new setup.
        Session.View=new();Session.Hero=Roster.Helbrecht;
        Session.Active=false;Session.Orders=null!;
        var incoming=Spawn(301,"unit_spm_termcptuniq_hammer");
        Session.Orders=new();Session.Active=true;
        Step();
        Check(!puppets.ContainsKey(prior.Pointer)&&old.Released,"old match retired before new binding");
        Check(puppets.ContainsKey(incoming.Pointer),"first new assignment survived skipped teardown frame");
        Load();Officer(incoming,Roster.Helbrecht);
        var slotIndex=incoming.SchemeID.FactionScheme.Index;
        var replacement=new ArmyPainterSchemeData("um_other");
        list[slotIndex]=replacement;
        Release(incoming);
        Check(incoming.SchemeID.FactionScheme==new FactionSchemeID(slotIndex,true)&&list[slotIndex]==replacement,
            "recycled foreign palette slot is not restored as ours");
        Session.Active=Session.Pending=false;Step();
        Check(!leases.Any()&&list.Count==retained.Length+1&&list[slotIndex]==replacement,"foreign palette survives exit");
        list.RemoveAt(slotIndex);
        Check(list.SequenceEqual(retained)&&owned.Skip(initial).All(item=>item.Released),"test cleanup");
        Check(Palette.Of(Livery.Chaplain).Eye==0xC21814,"red chaplain lenses, not plasma");
        return $"Visual triad: {n} assertions; {paths} lineup permutations, {coverage.Count} commander IDs, 4 real nonempty GLB slots, hot reload, MCM flags, pooling and rapid match change (simulated Unity, no GPU).";
    }
}
