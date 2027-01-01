using System;
using System.Collections.Generic;
using System.IO;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Obj=UnityEngine.Object;

namespace BlackTemplars;

// GPU assets live only as long as their approved local file; nothing is baked into a game object or archive.
internal sealed class Equipment
{
    private sealed record Draw(Mesh Mesh,Material Surface);
    private static readonly Dictionary<string,Equipment> resident=new();
    private static readonly HashSet<string> failed=new();
    private readonly List<Draw> draws=new();
    private readonly List<Obj> allocations=new();
    private readonly Dictionary<Surface,Material> materials=new();
    private T Own<T>(T obj) where T:Obj {allocations.Add(obj);return obj;}
    private void Destroy(){
        foreach(var item in allocations)if(item!=null)Obj.Destroy(item);
        allocations.Clear();draws.Clear();materials.Clear();
    }
    internal static void Release(string id){
        failed.Remove(id);
        if(resident.Remove(id,out var asset))asset.Destroy();
    }
    internal static Equipment? Prepare(SocketSpec slot,PartData data)
    {
        if(failed.Contains(slot.Id))return null;
        if(resident.TryGetValue(slot.Id,out var equipment))return equipment;
        equipment=new Equipment();
        try{
            var shader=Shader.Find("HDRP/Lit");
            if(shader==null||!shader.isSupported)throw new NotSupportedException("HDRP/Lit is not available.");
            foreach(var batch in data.Batches){
                var mesh=equipment.CreateMesh(batch,slot.Id);
                if(!equipment.materials.TryGetValue(batch.Material,out var mat)){
                    mat=equipment.CreateMaterial(shader,batch.Material,Palette.Of(slot.Owner));
                    equipment.materials.Add(batch.Material,mat);
                }
                equipment.draws.Add(new(mesh,mat));
            }
            resident.Add(slot.Id,equipment);
            return equipment;
        }catch(Exception e){
            failed.Add(slot.Id);equipment.Destroy();
            Plugin.Warn($"[GLB] {slot.Id}: {e.GetBaseException().Message} Using native model.");
            return null;
        }
    }
    private Mesh CreateMesh(Geometry g,string name)
    {
        var mesh=Own(new Mesh{name="BT.GLTF."+name});
        mesh.vertices=new Il2CppStructArray<Vector3>(Array.ConvertAll(g.Points,p=>new Vector3(p.X,p.Y,p.Z)));
        if(g.Texcoord!=null)mesh.uv=new Il2CppStructArray<Vector2>(Array.ConvertAll(g.Texcoord,t=>new Vector2(t.X,t.Y)));
        mesh.subMeshCount=1;
        mesh.SetTriangles(new Il2CppStructArray<int>(g.Indices),0,false);
        if(g.Normals!=null)mesh.normals=new Il2CppStructArray<Vector3>(Array.ConvertAll(g.Normals,n=>new Vector3(n.X,n.Y,n.Z)));
        else mesh.RecalculateNormals();
        if(g.Tangents!=null)mesh.tangents=new Il2CppStructArray<Vector4>(Array.ConvertAll(g.Tangents,t=>new Vector4(t.X,t.Y,t.Z,t.W)));
        else if(g.Texcoord!=null&&g.Material.Normal!=null)mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        if(mesh.vertexCount!=g.Points.Length||mesh.subMeshCount!=1)throw new InvalidDataException("Mesh readback mismatch.");
        return mesh;
    }
    internal void DrawOn(GameObject root,int layer)
    {
        foreach(var d in draws){
            var obj=new GameObject("BT.GLB.Primitive"){layer=layer};
            obj.transform.SetParent(root.transform,false);
            obj.AddComponent<MeshFilter>().sharedMesh=d.Mesh;
            obj.AddComponent<MeshRenderer>().sharedMaterial=d.Surface;
        }
    }
    private sealed record Pixels(int W,int H,Color32[] Data)
    {
        internal Color32 Sample(int x,int y,int w,int h)=>Data[(y*H/h)*W+(x*W/w)];
    }
    private static Pixels? Read(byte[]? bytes,bool linear)
    {
        if(bytes==null)return null;
        var (w,h)=ImageLimits.Dimensions(bytes);
        var tex=new Texture2D(2,2,TextureFormat.RGBA32,false,linear);
        try{
            if(!ImageConversion.LoadImage(tex,new Il2CppStructArray<byte>(bytes),false)||tex.width!=w||tex.height!=h)
                throw new InvalidDataException("Image decoding failed.");
            var buffer=tex.GetPixels32(0);
            if(buffer==null||buffer.Length!=w*h)throw new InvalidDataException("Image readback failed.");
            var pixels=buffer.AsSpan().ToArray();
            GC.KeepAlive(buffer);
            return new Pixels(w,h,pixels);
        }finally{Obj.Destroy(tex);}
    }
    private Texture2D Upload(Pixels pixels,bool linear)
    {
        var tex=Own(new Texture2D(pixels.W,pixels.H,TextureFormat.RGBA32,true,linear));
        tex.SetPixels32(new Il2CppStructArray<Color32>(pixels.Data),0);
        tex.Apply(true,true);
        return tex;
    }
    private static byte Sat(float x)=>(byte)Math.Clamp((int)(x+.5f),0,255);
    private static byte TintByte(int source,int r,int g,int b,int shift,Palette palette)
    {
        int sum=r+g+b;
        int dye=r*((palette.Plate>>shift)&255)+g*((palette.Edge>>shift)&255)+b*((palette.Crest>>shift)&255);
        return (byte)((Math.Max(0,255-sum)*source+dye)/Math.Max(255,sum));
    }
    internal static Color32 Dye(Color32 color,Color32 mask,Palette palette)
    {
        color.r=TintByte(color.r,mask.r,mask.g,mask.b,16,palette);
        color.g=TintByte(color.g,mask.r,mask.g,mask.b,8,palette);
        color.b=TintByte(color.b,mask.r,mask.g,mask.b,0,palette);
        return color;
    }
    internal static Color32 Mask(byte ao,byte metal,byte rough,float metalFactor,float roughFactor)
    {
        // glTF metallic/roughness (B/G) and occlusion (R) to HDRP mask (M/AO/detail/smoothness).
        Color32 packed=default;
        packed.r=Sat(metal*metalFactor);packed.g=ao;packed.b=255;packed.a=Sat(255f-rough*roughFactor);
        return packed;
    }
    private Material CreateMaterial(Shader shader,Surface p,Palette palette)
    {
        var mat=Own(new Material(shader){name="BT.GLB.PBR"});
        if(!mat.HasProperty("_BaseColor"))throw new NotSupportedException("No HDRP base colour.");
        void Number(string key,float value){if(mat.HasProperty(key))mat.SetFloat(key,value);}
        void Map(string key,Pixels pixels,bool linear){
            if(!mat.HasProperty(key))throw new NotSupportedException("Missing "+key);
            mat.SetTexture(key,Upload(pixels,linear));
        }
        mat.SetColor("_BaseColor",new Color(p.Base.X,p.Base.Y,p.Base.Z,1));
        Number("_Metallic",p.Metal);Number("_Smoothness",1-p.Rough);
        if(p.TwoSided){Number("_DoubleSidedEnable",1);Number("_CullMode",0);Number("_CullModeForward",0);mat.EnableKeyword("_DOUBLESIDED_ON");}
        var baseMap=Read(p.Color,false);var dye=Read(p.Dye,true);
        if(dye!=null){
            if(baseMap==null){
                baseMap=new Pixels(dye.W,dye.H,new Color32[dye.W*dye.H]);
                Array.Fill(baseMap.Data,new Color32(255,255,255,255));
            }
            for(int y=0;y<baseMap.H;y++)for(int x=0;x<baseMap.W;x++){
                int k=y*baseMap.W+x;
                baseMap.Data[k]=Dye(baseMap.Data[k],dye.Sample(x,y,baseMap.W,baseMap.H),palette);
            }
        }
        if(baseMap!=null)Map("_BaseColorMap",baseMap,false);
        var normal=Read(p.Normal,true);
        if(normal!=null){
            // Unity samples the flipped V axis; tangent-space Y follows that axis.
            for(int i=0;i<normal.Data.Length;i++){
                normal.Data[i].g=(byte)(255-normal.Data[i].g);
                normal.Data[i].a=255;
            }
            Map("_NormalMap",normal,true);Number("_NormalScale",1);
            mat.EnableKeyword("_NORMALMAP");mat.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
        }
        var ao=Read(p.Occlusion,true);var mr=Read(p.Packed,true);
        if(ao!=null||mr!=null){
            int w=Math.Max(ao?.W??1,mr?.W??1),h=Math.Max(ao?.H??1,mr?.H??1);
            var packed=new Pixels(w,h,new Color32[w*h]);
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                var sample=mr?.Sample(x,y,w,h);
                packed.Data[y*w+x]=Mask(ao?.Sample(x,y,w,h).r??255,sample?.b??255,sample?.g??255,p.Metal,p.Rough);
            }
            Map("_MaskMap",packed,true);mat.EnableKeyword("_MASKMAP");
            foreach(var v in new[]{"_Metallic","_AO","_Smoothness"}){Number(v+"RemapMin",0);Number(v+"RemapMax",1);}
        }
        return mat;
    }
}
