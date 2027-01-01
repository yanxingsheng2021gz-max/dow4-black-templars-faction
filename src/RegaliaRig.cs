using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Obj=UnityEngine.Object;

namespace BlackTemplars;

internal static partial class Regalia
{
    private const float ReferenceHeight=2.30f;
    private static bool HasAsset(Livery style)=>
        Array.Exists(SocketSpec.All,s=>s.Owner==style&&Parts.Get(s)!=null);
    private static int FindBone(Transform[] bones,Joint[] types,SocketSpec slot,string name,Transform root)
    {
        if(!name.Equals("auto",StringComparison.OrdinalIgnoreCase)){
            int matched=-1;
            for(int i=0;i<bones.Length;i++){
                if(bones[i]==null||!name.Equals(bones[i].name,StringComparison.OrdinalIgnoreCase))continue;
                if(matched!=-1)return -1;
                matched=i;
            }
            return matched;
        }
        int select=-1;
        float highest=float.NegativeInfinity;
        for(int i=0;i<bones.Length;i++){
            if(bones[i]==null||types[i]!=slot.Target)continue;
            if(slot.Target==Joint.Spine){
                float h=Vector3.Dot(bones[i].position-root.position,root.up);
                if(h<=highest)continue;
                highest=h;
            }else if(select!=-1)return -1;
            select=i;
        }
        if(select>=0)return select;
        int alternative=-1;
        for(int i=0;i<bones.Length;i++){
            if(bones[i]==null||!slot.Allows(types[i]))continue;
            if(alternative>=0)return -1;
            alternative=i;
        }
        return alternative;
    }
    private static void Equip(Body b)
    {
        var root=b.Model.transform;
        if(root==null||!root.gameObject.activeInHierarchy)return;
        var skins=root.GetComponentsInChildren<SkinnedMeshRenderer>(false);
        if(skins==null||skins.Length is <1 or >32)return;
        SkinnedMeshRenderer? skin=null;
        Transform[]? bones=null;
        for(int i=0;i<skins.Length;i++){
            var r=skins[i];
            if(r==null||!r.enabled||r.sharedMesh==null||!r.gameObject.activeInHierarchy)continue;
            var candidate=r.bones;
            if(candidate==null||candidate.Length is <8 or >512||candidate.Length<=(bones?.Length??0))continue;
            skin=r;bones=candidate.ToArray();
        }
        if(skin==null||bones==null)return;
        var types=Array.ConvertAll(bones,bone=>SocketSpec.BoneKind(bone==null?null:bone.name));
        float height=b.Model.ColliderHeight;
        if(!float.IsFinite(height)||height is <.35f or >25f){
            int i=Array.IndexOf(types,Joint.Head);
            if(i<0)return;
            height=Vector3.Dot(bones[i].position-root.position,root.up)*1.12f;
            if(!float.IsFinite(height)||height is <.35f or >25f)return;
        }
        b.Skin=skin;b.Original=skin.sharedMesh;
        var cuts=new List<int>();
        var pending=new List<(GameObject Part,int Cut)>();
        try{
            foreach(var slot in SocketSpec.All){
                if(slot.Owner!=b.Style||Parts.Get(slot) is not {} data)continue;
                var pose=data.Pose;
                int index=FindBone(bones,types,slot,pose.Bone,root);
                if(index<0){
                    Notice("bone"+slot.Id,"[GLB] "+slot.Id+" missing or ambiguous joint. Candidates: "+
                        string.Join(", ",bones.Where(x=>x!=null).Select(x=>x.name).Where(n=>slot.Allows(SocketSpec.BoneKind(n))).Take(16)));
                    continue;
                }
                if(pose.Cut&&(!allowCuts||!slot.CutAllowed(types[index])||types.Count(j=>j==types[index])!=1)){
                    Notice("nocut"+slot.Id,"[GLB] "+slot.Id+" requires enabled private cuts and an unambiguous head or sword joint.");
                    continue;
                }
                if(pose.Cut&&(!skin.sharedMesh.isReadable||!data.SizedForReplacement(slot.Target))){
                    Notice("bounds"+slot.Id,"[GLB] "+slot.Id+" needs a readable stock mesh and a full-size replacement.");
                    continue;
                }
                var bone=bones[index];
                var scale=bone.lossyScale;
                if(!float.IsFinite(scale.x+scale.y+scale.z)||Math.Min(scale.x,Math.Min(scale.y,scale.z))<.0001f)continue;
                var asset=Equipment.Prepare(slot,data);
                if(asset==null)continue;
                float unit=height/ReferenceHeight;
                var go=new GameObject("BT."+slot.Id);
                b.Pieces.Add(go);go.SetActive(false);go.layer=skin.gameObject.layer;
                var tr=go.transform;
                tr.SetParent(bone,false);
                var v=pose.Offset;var r=pose.Rotation;
                tr.position=bone.position+bone.rotation*(new Vector3(v.X,v.Y,v.Z)*unit);
                tr.rotation=bone.rotation*Quaternion.Euler(r.X,r.Y,r.Z);
                tr.localScale=new Vector3(unit/scale.x,unit/scale.y,unit/scale.z);
                asset.DrawOn(go,go.layer);
                if(pose.Cut)cuts.Add(index);
                pending.Add((go,pose.Cut?index:-1));
            }
            if(pending.Count==0)return;
            if(skin.sharedMesh!=b.Original||b.Model.EntityInfo?.EntityId!=b.Entity)throw new InvalidOperationException("Model was reassigned.");
            if(cuts.Count>0&&!Replace(b,types,cuts)){
                // A separate, non-destructive attachment can still be shown.
                if(b.Copy!=null)throw new InvalidOperationException("Private mesh not confirmed.");
                cuts.Clear();
            }
            foreach(var item in pending){
                if(item.Cut>=0&&!cuts.Contains(item.Cut)){
                    b.Pieces.Remove(item.Part);Obj.Destroy(item.Part);
                    Notice("skip"+b.Style+item.Cut,"[GLB] No safe triangle group for the requested joint; original retained.");
                }else item.Part.SetActive(true);
            }
            if(b.Pieces.Count==0){b.Retry=Time.unscaledTime+5;return;}
            b.Equipped=true;
            if(reports.Add("bound"+b.Style+b.Pieces.Count))
                Plugin.Info($"[GLB] {b.Style}: {b.Pieces.Count} external part(s), private cuts={cuts.Count}.");
        }catch(Exception e){
            b.Detach();b.Retry=Time.unscaledTime+4;
            Notice("attach"+b.Style,"[GLB] "+b.Style+": "+e.GetBaseException().Message);
        }
    }

    // A replacement must already exist and the owner and rig must match. No
    // body, hand, backpack or shield is ever removed on the strength of a filename.
    private static bool Replace(Body b,Joint[] types,List<int> cuts)
    {
        var src=b.Original!;
        if(!allowCuts||!src.isReadable||src.vertexCount is <128 or >120000||src.subMeshCount is <1 or >16)return false;
        var weights=src.boneWeights;
        if(weights==null||weights.Length!=src.vertexCount)return false;
        var label=new int[weights.Length];
        Array.Fill(label,-1);
        for(int i=0;i<label.Length;i++){
            var w=weights[i];
            if(w.weight0>=.96f&&cuts.Contains(w.boneIndex0))label[i]=w.boneIndex0;
        }
        int count=0,totalRemoved=0;
        var data=new int[src.subMeshCount][];
        for(int i=0;i<data.Length;i++){
            if(src.GetTopology(i)!=MeshTopology.Triangles)return false;
            var buffer=src.GetTriangles(i);
            data[i]=buffer.AsSpan().ToArray();
            GC.KeepAlive(buffer);
            count+=data[i].Length/3;
        }
        foreach(int bone in cuts.ToArray()){
            var candidate=new int[data.Length][];
            int removed=0;
            for(int sub=0;sub<data.Length;sub++){
                var old=data[sub];var keep=new List<int>(old.Length);
                for(int j=0;j<old.Length;j+=3){
                    if(label[old[j]]==bone&&label[old[j+1]]==bone&&label[old[j+2]]==bone){removed++;continue;}
                    keep.Add(old[j]);keep.Add(old[j+1]);keep.Add(old[j+2]);
                }
                candidate[sub]=keep.ToArray();
            }
            if(!SocketSpec.CanTrim(allowCuts,true,true,count,removed,types[bone])||totalRemoved+removed>count*.31f){
                cuts.Remove(bone);
                continue;
            }
            data=candidate;
            totalRemoved+=removed;
        }
        if(totalRemoved>count*.31f||totalRemoved==0)return false;
        var copy=Obj.Instantiate(src);
        if(copy==null||copy.Pointer==src.Pointer)return false;
        b.Copy=copy;
        for(int i=0;i<data.Length;i++)copy.SetTriangles(new Il2CppStructArray<int>(data[i]),i,false);
        if(b.Skin==null||b.Skin.sharedMesh!=src||b.Model.EntityInfo?.EntityId!=b.Entity)return false;
        b.Skin.sharedMesh=copy;
        return b.Skin.sharedMesh==copy;
    }
}
