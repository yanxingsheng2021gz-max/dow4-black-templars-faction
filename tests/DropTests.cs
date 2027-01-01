using System;
using System.Collections;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Numerics;
using System.Buffers.Binary;
using System.Diagnostics;

// Exercises the original compiled DLL and parser, not a rewritten import method.
// All inputs below are private test files. No Unity process and no native calls.
public sealed class PartContext:AssemblyLoadContext
{
    private readonly string env;
    private readonly string root;
    private readonly Type poller,reader,files,slotType;
    private readonly object[] slots;
    private const BindingFlags Static=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static;
    private const BindingFlags Inst=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
    private int assertions;
    private double now;
    public PartContext(string bepin,string plugin):base("Black Templars offline slot check",true)
    {
        env=bepin;root=plugin;
        var dll=LoadFromAssemblyPath(Path.Combine(plugin,"BlackTemplars.dll"));
        poller=dll.GetType("BlackTemplars.Parts",true);
        reader=dll.GetType("BlackTemplars.GlbReader",true);
        files=dll.GetType("BlackTemplars.PartFiles",true);
        slotType=dll.GetType("BlackTemplars.SocketSpec",true);
        slots=((IEnumerable)slotType.GetField("All",Static).GetValue(null)).Cast<object>().ToArray();
        Check(dll.GetType("BlackTemplars.RegaliaArt",false)==null,"legacy meshes must not ship");
        Check(slots.Length==4,"slot count");
    }
    protected override IntPtr LoadUnmanagedDll(string name)=>throw new NotSupportedException("Unexpected Unity dependency: "+name);
    protected override Assembly Load(AssemblyName id)
    {
        if(id.Name.StartsWith("System.")||id.Name=="System"||id.Name=="mscorlib"||id.Name=="netstandard")return null;
        foreach(var d in new[]{"interop","core"}){
            var file=Path.Combine(env,d,id.Name+".dll");
            if(File.Exists(file))return LoadFromAssemblyPath(file);
        }
        return null;
    }
    private static object Get(object instance,string key)=>instance.GetType().GetProperty(key,Inst).GetValue(instance);
    private static object Invoke(Type type,string key,params object[] args)=>type.GetMethod(key,Static).Invoke(null,args);
    private object Data(int i)=>Invoke(poller,"Get",slots[i]);
    private bool Working=>poller.GetField("job",Static).GetValue(null)!=null;
    private void Poll()=>Invoke(poller,"Poll",now+=1.0);
    private void Step(){
        var sw=Stopwatch.StartNew();
        for(int i=0;i<4;i++){
            Poll();
            while(Working){
                if(sw.Elapsed.TotalSeconds>12)throw new TimeoutException("Asset task did not drain");
                Thread.Sleep(5);
                Poll();
            }
        }
    }
    private string Dir(int i)=>Path.Combine(root,"Assets","Regalia",(string)Get(slots[i],"Id"));
    private string Glb(int i)=>Path.Combine(Dir(i),"part.glb");
    private string Meta(int i)=>Path.Combine(Dir(i),"part.json");
    private void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("Fixture failure: "+why);assertions++;}
    private static byte[] Mutate(byte[] original,Action<JsonObject> change)
    {
        int length=BinaryPrimitives.ReadInt32LittleEndian(original.AsSpan(12,4));
        var json=JsonNode.Parse(original.AsSpan(20,length)).AsObject();
        change(json);
        string text=json.ToJsonString();
        while(Encoding.UTF8.GetByteCount(text)%4!=0)text+=" ";
        var bytes=Encoding.UTF8.GetBytes(text);
        var newGlb=new byte[original.Length+bytes.Length-length];
        original.AsSpan(0,20).CopyTo(newGlb);
        BinaryPrimitives.WriteInt32LittleEndian(newGlb.AsSpan(8),newGlb.Length);
        BinaryPrimitives.WriteInt32LittleEndian(newGlb.AsSpan(12),bytes.Length);
        bytes.CopyTo(newGlb,20);
        original.AsSpan(20+length).CopyTo(newGlb.AsSpan(20+bytes.Length));
        return newGlb;
    }
    private void Fail(byte[] b,string meta,string why,int index=0)
    {
        object input=files.GetConstructors(Inst).Single(c=>c.GetParameters().Length==7).Invoke(
            new object[]{b,meta==null?null:Encoding.UTF8.GetBytes(meta),null,null,null,null,null});
        try{Invoke(reader,"Decode",slots[index],input);}
        catch(TargetInvocationException ex) when (ex.GetBaseException() is InvalidDataException or System.Text.Json.JsonException or InvalidOperationException){
            assertions++;return;
        }
        throw new Exception("Not rejected: "+why);
    }
    private void Export(object data,bool mirrored,int batches)
    {
        Check(data!=null,"decoded part unavailable");
        Check((int)Get(data,"Triangles")==4*batches,"triangle count");
        var groups=(Array)Get(data,"Batches");
        Check(groups.Length==batches,"node count");
        var part=groups.GetValue(0);
        var p=(Vector3[])Get(part,"Points");
        var n=(Vector3[])Get(part,"Normals");
        var t=(Vector4[])Get(part,"Tangents");
        var idx=(int[])Get(part,"Indices");
        var uv=(Vector2[])Get(part,"Texcoord");
        Check(t.Length==p.Length&&n.Length==p.Length&&uv.Length==p.Length,"normals and tangent basis");
        Check(p.Any(x=>Vector3.Distance(x,new Vector3(-.02f,.01f,0))<.0001f),"node translation & X reflection");
        Check(p.Any(x=>Math.Abs(x.X-(mirrored?.12f:-.16f))<.0001f),"nested mirror transforms");
        Check(uv.Any(x=>x.Y==1)&&uv.Any(x=>x.Y==0),"UV range");
        for(int k=0;k<idx.Length;k+=3){
            var a=idx[k];var b=idx[k+1];var c=idx[k+2];
            Check(Vector3.Dot(Vector3.Cross(p[b]-p[a],p[c]-p[a]),n[a])>0,"reversed winding");
        }
        var surface=Get(part,"Material");
        Check(Get(surface,"Color") is byte[] a1&&a1.Length>20&&Get(surface,"Normal") is byte[] n1&&n1.Length>20,"embedded PBR images");
        Check(Math.Abs((float)Get(surface,"Metal")-.67f)<.001f&&Math.Abs((float)Get(surface,"Rough")-.36f)<.001f,"material factors");
    }
    public void Run(string fixtures){
        var original=File.ReadAllBytes(Path.Combine(fixtures,"static.glb"));
        var mirror=File.ReadAllBytes(Path.Combine(fixtures,"mirrored.glb"));
        var multi=File.ReadAllBytes(Path.Combine(fixtures,"two.glb"));
        for(int i=0;i<4;i++){
            Directory.CreateDirectory(Dir(i));
            Check(!File.Exists(Glb(i)),"no shipped 3D art");
        }
        Step();
        Check(!Assemblies.Any(a=>a.GetName().Name=="SharpGLTF.Core"),"empty folders must not load parser");
        Check(Enumerable.Range(0,4).All(i=>Data(i)==null),"no fallback parts");
        for(int i=0;i<4;i++)File.WriteAllBytes(Glb(i),original);
        Poll();
        Check(!Working&&Data(0)==null,"stable write debounce");
        Step();
        if(Data(0)==null){
            var stamp=Invoke(files,"Stamp",root,slots[0]);
            var read=Invoke(poller,"Read",root,slots[0],stamp);
            throw new Exception("Decode: "+Get(read,"Error"));
        }
        for(int i=0;i<4;i++)Export(Data(i),false,1);
        Check(Assemblies.Single(a=>a.GetName().Name=="SharpGLTF.Core").Location==Path.Combine(root,"SharpGLTF.Core.dll"),"bundled reader");
        var independent=Data(3);
        File.WriteAllBytes(Glb(1),mirror);
        File.WriteAllBytes(Glb(2),multi);
        Step();
        Export(Data(1),true,1);Export(Data(2),true,2);
        Check(ReferenceEquals(independent,Data(3)),"untouched slot not rebuilt");
        File.WriteAllBytes(Glb(2),mirror);
        Poll();Poll();
        Check(Working,"replacement queued");
        File.Move(Glb(2),Path.Combine(root,"changed-before-publish.glb"));
        Step();
        Check(Data(2)==null&&ReferenceEquals(independent,Data(3)),"removal while reading must withdraw the last valid version");
        File.WriteAllBytes(Glb(2),multi);Step();
        Check(Data(2)!=null,"restore asset after interrupted write");
        var first=((Array)Get(Data(0),"Batches")).GetValue(0);
        var png=(byte[])Get(Get(first,"Material"),"Color");
        foreach(string s in new[]{"albedo","normal","ao","tint","metallicRoughness"})
            File.WriteAllBytes(Path.Combine(Dir(0),s+".png"),png);
        File.WriteAllText(Meta(0),"{\"version\":1,\"bone\":\"Bip001 Head\",\"offsetM\":[0,0.01,0],\"rotationDeg\":[0,90,0],\"scale\":1.1,\"cutOriginal\":true}");
        Step();
        var pose=Get(Data(0),"Pose");
        Check((bool)Get(pose,"Cut")&&(string)Get(pose,"Bone")=="Bip001 Head"&&
            ((Vector3)Get(pose,"Rotation")).Y==90f&&Math.Abs((float)Get(pose,"Scale")-1.1f)<.0001f,"placement metadata");
        var material=Get(((Array)Get(Data(0),"Batches")).GetValue(0),"Material");
        foreach(string channel in new[]{"Color","Normal","Occlusion","Dye","Packed"})
            Check(png.SequenceEqual((byte[])Get(material,channel)),"sidecar "+channel);
        File.WriteAllBytes(Glb(0),new byte[25]);
        Step();Check(Data(0)==null&&ReferenceEquals(Data(3),independent),"on bad replacement clear only affected part");
        File.WriteAllBytes(Glb(0),original);Step();Check(Data(0)!=null,"restore valid replacement");
        File.Move(Glb(0),Path.Combine(root,"retired.glb"));Step();
        Check(Data(0)==null&&Data(1)!=null,"on removal retain only other parts");
        Invoke(poller,"Clear");
        Check(Enumerable.Range(0,4).All(i=>Data(i)==null)&&!Working,"match reset");
        Step();Check(Data(0)==null&&Data(1)!=null&&Data(2)!=null&&Data(3)!=null,"second match");
        Fail(new byte[44],null,"invalid GLB header");
        Fail(Mutate(original,o=>o["buffers"][0]["uri"]="../other.bin"),null,"out of folder");
        Fail(Mutate(original,o=>o["images"][0]["uri"]="https://example.invalid/f.png"),null,"external references");
        Fail(Mutate(original,o=>o["nodes"][0]["children"]=new JsonArray(0)),null,"cyclic node");
        Fail(Mutate(original,o=>o["skins"]=new JsonArray(new JsonObject())),null,"skin");
        Fail(Mutate(original,o=>o["accessors"][0]["count"]=5000000),null,"large accessor");
        Fail(Mutate(original,o=>o["extensionsRequired"]=new JsonArray("KHR_draco_mesh_compression")),null,"required compression");
        Fail(original,"{\"bone\":\"a\",\"bone\":\"b\"}","duplicate metadata");
        Fail(original,"{\"file\":\"external\"}","path setting");
        Fail(original,"{\"scale\":0}","zero scale");
        Fail(original,"{\"scale\":51}","oversized helmet");
        Fail(original,"{\"offsetM\":[1,2,3]}","offset");
        Fail(original,"{\"cutOriginal\":true}","torso removal",3);
        Invoke(poller,"Clear");
        Console.WriteLine($"PASS compiled GLB drop-ins: {assertions} checks; 4 empty, 4 loaded, mirrored and two-node Blender GLBs, 5 sidecars, bad replacement, remove, restart and 13 rejection cases. No Unity or GPU calls.");
    }
}
