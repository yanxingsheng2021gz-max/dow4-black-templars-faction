using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using SharpGLTF.Schema2;

namespace BlackTemplars;

// This file alone references the parser. Unity types and objects never enter the file-reading worker.
internal static class GlbReader
{
    private static void Require(bool valid,string why){if(!valid)throw new InvalidDataException(why);}
    private static void Preflight(byte[] data)
    {
        Require(data.Length>=36&&data.Length<=33554432,"GLB size.");
        int Read(int i)=>BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(i,4));
        Require(Read(0)==0x46546c67&&Read(4)==2&&Read(8)==data.Length&&Read(16)==0x4E4F534A,"Expected a single glTF 2 GLB.");
        int size=Read(12);
        Require(size>0&&size<=1048576&&size%4==0&&size+28<data.Length&&Read(24+size)==0x004E4942&&
            Read(20+size)==data.Length-size-28,"Expected JSON and one embedded BIN chunk.");
        using var document=JsonDocument.Parse(data.AsMemory(20,size),new JsonDocumentOptions{MaxDepth=32});
        var root=document.RootElement;
        int Count(string key)=>root.TryGetProperty(key,out var list)?list.GetArrayLength():0;
        Require(Count("buffers")==1&&Count("scenes")==1&&Count("nodes") is >0 and <=128&&
            Count("meshes") is >0 and <=32&&Count("materials")<=16&&Count("accessors")<=256&&
            Count("bufferViews")<=320&&Count("images")<=48&&Count("textures")<=48,"Unexpected scene or table size.");
        Require(Count("animations")==0&&Count("skins")==0&&Count("extensionsRequired")==0,"Use a rigid, uncompressed, core glTF part.");
        foreach(string key in new[]{"buffers","images"})
            if(root.TryGetProperty(key,out var list))
                foreach(var row in list.EnumerateArray())Require(!row.TryGetProperty("uri",out _),"External and data URIs are not accepted.");
        foreach(var ac in root.GetProperty("accessors").EnumerateArray()){
            Require(ac.GetProperty("count").GetInt32() is >=1 and <=100000 && !ac.TryGetProperty("sparse",out _),"Unsupported accessor.");
        }
        if(root.TryGetProperty("extensionsUsed",out var used))
            foreach(var s in used.EnumerateArray())Require(s.GetString() is not ("KHR_draco_mesh_compression" or "EXT_meshopt_compression" or
                "KHR_texture_basisu" or "EXT_texture_webp" or "KHR_texture_transform" or "KHR_mesh_quantization" or "EXT_mesh_gpu_instancing"),
                "Export uncompressed GLB with transforms baked into UV0.");
        var nodes=root.GetProperty("nodes");
        var parents=Enumerable.Repeat(-1,nodes.GetArrayLength()).ToArray();
        for(int n=0;n<parents.Length;n++){
            if(!nodes[n].TryGetProperty("children",out var kids))continue;
            foreach(var idx in kids.EnumerateArray()){
                int child=idx.GetInt32();
                Require(child>=0&&child<parents.Length&&parents[child]==-1,"Invalid node parent.");
                parents[child]=n;
            }
        }
        for(int i=0;i<parents.Length;i++){
            int depth=0;
            for(int k=i;k!=-1;k=parents[k])Require(++depth<=32,"Cyclic or excessively deep scene.");
        }
    }

    internal static PartData Decode(SocketSpec slot,PartFiles files)
    {
        var pose=Placement.Read(files.Metadata);
        Require(!(pose.Cut&&slot.Target==Joint.Spine),"Never cut torso or backpack bones.");
        Preflight(files.Glb);
        var noFiles=ReadContext.CreateFromDictionary(new Dictionary<string,ArraySegment<byte>>(),true);
        noFiles.Validation=SharpGLTF.Validation.ValidationMode.Strict;
        using var input=new MemoryStream(files.Glb,false);
        var doc=noFiles.ReadBinarySchema2(input);
        var groups=new List<Geometry>();
        var materials=new Dictionary<int,Surface>();
        int total=0,verts=0;
        long texels=0;
        var low=new Vector3(float.PositiveInfinity);
        var high=new Vector3(float.NegativeInfinity);
        static bool Finite(Vector3 p)=>float.IsFinite(p.LengthSquared());

        Surface Describe(Material? m)
        {
            int id=m?.LogicalIndex??-1;
            if(materials.TryGetValue(id,out var cached))return cached;
            Require(materials.Count<8,"Max 8 opaque materials per part.");
            if(m!=null)Require(m.Alpha==AlphaMode.OPAQUE,"Opaque materials only.");
            MaterialChannel? baseChannel=m?.FindChannel("BaseColor");
            MaterialChannel? mr=m?.FindChannel("MetallicRoughness");
            float Factor(string name,float fallback){
                if(mr is {} channel)
                    foreach(var p in channel.Parameters)if(p.Name==name&&p.Value is float f)return Math.Clamp(f,0f,1f);
                return fallback;
            }
            byte[]? Embedded(MaterialChannel? channel){
                if(channel?.Texture?.PrimaryImage is not {} image)return null;
                Require(channel.Value.TextureCoordinate==0,"Only UV0 supported.");
                return image.Content.Content.ToArray();
            }
            var albedo=files.Albedo??Embedded(baseChannel);
            var normal=files.Normal??Embedded(m?.FindChannel("Normal"));
            var ao=files.Ao??Embedded(m?.FindChannel("Occlusion"));
            var packed=files.Surface??Embedded(mr);
            var dye=files.Dye;
            foreach(var map in new[]{albedo,normal,ao,packed,dye}){
                if(map==null)continue;
                var (w,h)=ImageLimits.Dimensions(map);
                texels+=(long)w*h;
                Require(texels<=24L*1024*1024,"Texture budget exceeded.");
            }
            var color=files.Albedo!=null?Vector4.One:baseChannel?.Color??Vector4.One;
            Require(float.IsFinite(color.LengthSquared()),"Invalid colour.");
            var mat=new Surface(color,files.Surface==null?Factor("MetallicFactor",m==null?.15f:1f):1f,
                files.Surface==null?Factor("RoughnessFactor",m==null?.6f:1f):1f,m?.DoubleSided==true,albedo,normal,ao,dye,packed);
            materials.Add(id,mat);
            return mat;
        }
        void Visit(Node node)
        {
            if(node.Mesh is {} mesh){
                var world=node.WorldMatrix;
                Require(Matrix4x4.Invert(world,out var inv),"Singular node transform.");
                var inverseTranspose=Matrix4x4.Transpose(inv);
                bool flip=world.GetDeterminant()>0; // Reflect X to Unity, preserving mirrored GLB nodes.
                foreach(var p in mesh.Primitives){
                    Require(groups.Count<16&&p.DrawPrimitiveType==PrimitiveType.TRIANGLES&&p.MorphTargetsCount==0,"Only static triangle meshes, up to 16 batches.");
                    var position=p.GetVertexAccessor("POSITION")??throw new InvalidDataException("Missing POSITION.");
                    int n=position.Count;
                    verts+=n;
                    Require(n>=3&&n<=65000&&verts<=120000,"Vertex limit.");
                    var positions=position.AsVector3Array();
                    var normals=p.GetVertexAccessor("NORMAL")?.AsVector3Array();
                    var tangents=p.GetVertexAccessor("TANGENT")?.AsVector4Array();
                    var uv=p.GetVertexAccessor("TEXCOORD_0")?.AsVector2Array();
                    var surface=Describe(p.Material);
                    Require(uv!=null||!surface.Textured,"Textured part needs TEXCOORD_0.");
                    var points=new Vector3[n];
                    Vector3[]? norms=normals==null?null:new Vector3[n];
                    Vector4[]? basis=tangents==null?null:new Vector4[n];
                    Vector2[]? coords=uv==null?null:new Vector2[n];
                    for(int j=0;j<n;j++){
                        var v=Vector3.Transform(positions[j],world)*pose.Scale;
                        Require(Finite(v)&&v.Length()<=slot.MaxExtent*1.25f,"Move origin to mounting point, check scale.");
                        v.X=-v.X;
                        points[j]=v;
                        low=Vector3.Min(low,v);high=Vector3.Max(high,v);
                        if(normals!=null){
                            var normal=Vector3.Normalize(Vector3.TransformNormal(normals[j],inverseTranspose));
                            Require(Finite(normal),"Invalid normal.");
                            norms![j]=new(-normal.X,normal.Y,normal.Z);
                        }
                        if(tangents!=null){
                            var t=tangents[j];
                            var axis=Vector3.Normalize(Vector3.TransformNormal(new Vector3(t.X,t.Y,t.Z),world));
                            Require(Finite(axis)&&Math.Abs(t.W)==1,"Invalid tangent.");
                            basis![j]=new(-axis.X,axis.Y,axis.Z,flip?t.W:-t.W);
                        }
                        if(uv!=null){
                            var t=uv[j];Require(float.IsFinite(t.LengthSquared()),"Invalid UV.");
                            coords![j]=new(t.X,1f-t.Y);
                        }
                    }
                    var faces=new List<int>();
                    foreach(var (a,b,c) in p.GetTriangleIndices()){
                        Require(a>=0&&b>=0&&c>=0&&a<n&&b<n&&c<n,"Bad vertex index.");
                        if(a==b||b==c||a==c||Vector3.Cross(points[b]-points[a],points[c]-points[a]).LengthSquared()<1e-22f)continue;
                        Require(++total<=slot.Triangles,"Triangle budget exceeded for "+slot.Id);
                        faces.Add(a);faces.Add(flip?c:b);faces.Add(flip?b:c);
                    }
                    Require(faces.Count>=3,"Empty or degenerate geometry.");
                    groups.Add(new(points,norms,basis,coords,faces.ToArray(),surface));
                }
            }
            foreach(var child in node.VisualChildren)Visit(child);
        }
        foreach(var node in (doc.DefaultScene??doc.LogicalScenes[0]).VisualChildren)Visit(node);
        float extent=(high-low).Length();
        Require(total>0&&extent>=.025f&&extent<=slot.MaxExtent,"Invalid part size in metres.");
        return new PartData(pose,groups.ToArray(),total);
    }
}
