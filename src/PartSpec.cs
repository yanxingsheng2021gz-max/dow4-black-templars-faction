using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;

namespace BlackTemplars;

internal enum Livery { Initiate, Veteran, Marshal, Chaplain, Duelist, Chapter, Castellan }
internal enum Joint { None, Head, Sword, RightHand, Spine, Backpack }
internal sealed record SocketSpec(string Id,Livery Owner,Joint Target,int Triangles,float MaxExtent)
{
    internal static readonly SocketSpec[] All={
        new("emperors_champion_helm",Livery.Duelist,Joint.Head,24000,.70f),
        new("emperors_champion_black_sword",Livery.Duelist,Joint.Sword,20000,2.7f),
        new("helbrecht_sword",Livery.Marshal,Joint.Sword,24000,2.7f),
        new("grimaldus_relic_backpack",Livery.Chaplain,Joint.Spine,32000,1.9f)
    };

    internal static Joint BoneKind(string? name)
    {
        if(string.IsNullOrWhiteSpace(name))return Joint.None;
        var key=new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        if(key.Contains("helper")||key.Contains("finger")||key.Contains("effect")||key.Contains("twist")||
            key.Contains("vfx")||key.Contains("warhead")||key.Contains("shield"))return Joint.None;
        if(key.EndsWith("head",StringComparison.Ordinal)||key is "head01" or "headjoint" or "headjnt" or "headbone")return Joint.Head;
        if(key.Contains("chainsword"))return Joint.None;
        if(key.Contains("sword")||key.Contains("powerswd")||key.Contains("powerblade"))return Joint.Sword;
        if(key.EndsWith("righthand",StringComparison.Ordinal)||key.EndsWith("rhand",StringComparison.Ordinal)||
           key.EndsWith("handr",StringComparison.Ordinal))return Joint.RightHand;
        if(key.Contains("backpack")||key.Contains("powerpack"))return Joint.Backpack;
        if(key.Contains("chest")||key.Contains("spine")||key.EndsWith("thorax",StringComparison.Ordinal))return Joint.Spine;
        return Joint.None;
    }
    internal bool Allows(Joint j)=>j==Target || Target==Joint.Sword&&j==Joint.RightHand || Target==Joint.Spine&&j==Joint.Backpack;
    internal bool CutAllowed(Joint j)=>j==Target && j is Joint.Head or Joint.Sword;
    internal static bool CanTrim(bool allowed,bool request,bool readable,int total,int drop,Joint j)=>
        allowed && request && readable && total>=120 && drop>=12 &&
        (j==Joint.Head&&drop<=total*.21f||j==Joint.Sword&&drop<=total*.18f);
}
internal sealed record Placement(string Bone,Vector3 Offset,Vector3 Rotation,float Scale,bool Cut)
{
    internal static readonly Placement Default=new("auto",Vector3.Zero,Vector3.Zero,1f,false);
    internal static Placement Read(byte[]? data)
    {
        if(data==null)return Default;
        using var doc=JsonDocument.Parse(data,new JsonDocumentOptions{MaxDepth=5});
        var o=doc.RootElement;
        var names=new HashSet<string>(StringComparer.Ordinal);
        foreach(var prop in o.EnumerateObject()){
            if(!names.Add(prop.Name)||prop.Name is not ("version" or "bone" or "offsetM" or "rotationDeg" or "scale" or "cutOriginal"))
                throw new InvalidDataException("Unknown or duplicate part.json setting: "+prop.Name);
        }
        if(o.TryGetProperty("version",out var version)&&version.GetInt32()!=1)throw new InvalidDataException("Unsupported part.json version.");
        string bone=o.TryGetProperty("bone",out var joint)?joint.GetString()?.Trim()??"":"auto";
        if(bone.Length is <1 or >96 || bone.Any(char.IsControl))throw new InvalidDataException("Invalid bone name.");
        Vector3 Tuple(string key,float limit){
            if(!o.TryGetProperty(key,out var entry))return Vector3.Zero;
            if(entry.GetArrayLength()!=3)throw new InvalidDataException("Expected 3 numbers for "+key);
            var v=new Vector3(entry[0].GetSingle(),entry[1].GetSingle(),entry[2].GetSingle());
            if(!float.IsFinite(v.LengthSquared())||Math.Abs(v.X)>limit||Math.Abs(v.Y)>limit||Math.Abs(v.Z)>limit)
                throw new InvalidDataException("Invalid "+key);
            return v;
        }
        float scale=o.TryGetProperty("scale",out var s)?s.GetSingle():1f;
        if(!float.IsFinite(scale)||scale is <.001f or >100f)throw new InvalidDataException("scale outside [0.001,100]");
        return new(bone,Tuple("offsetM",1.5f),Tuple("rotationDeg",360f),scale,
            o.TryGetProperty("cutOriginal",out var cut)&&cut.GetBoolean());
    }
}

internal sealed record PartFiles(byte[] Glb,byte[]? Metadata,byte[]? Albedo,byte[]? Normal,byte[]? Ao,byte[]? Dye,byte[]? Surface)
{
    // Filenames are fixed. Neither the GLB nor its JSON can name a local or network resource.
    private static readonly string[] Names={"part.glb","part.json","albedo.png","normal.png","ao.png","tint.png","metallicRoughness.png"};
    private static readonly int[] Limits={32*1024*1024,8192,12*1024*1024,12*1024*1024,8*1024*1024,8*1024*1024,12*1024*1024};
    private static void Real(FileSystemInfo entry)
    {
        if((entry.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked paths are not supported.");
    }
    private static string Folder(string root,SocketSpec slot)=>Path.Combine(root,"Assets","Regalia",slot.Id);
    internal static string Stamp(string root,SocketSpec slot)
    {
        string p=Folder(root,slot);
        if(!File.Exists(Path.Combine(p,Names[0])))return "";
        var current=new DirectoryInfo(p);
        for(int i=0;i<4;i++){Real(current);current=current.Parent!;}
        var pieces=new string[Names.Length];
        for(int i=0;i<Names.Length;i++){
            var item=new FileInfo(Path.Combine(p,Names[i]));
            if(!item.Exists)continue;
            Real(item);
            pieces[i]=item.Length+":"+item.LastWriteTimeUtc.Ticks;
        }
        return string.Join("/",pieces);
    }
    internal static PartFiles Fetch(string root,SocketSpec slot,string stamp)
    {
        if(stamp.Length==0||Stamp(root,slot)!=stamp)throw new IOException("Slot changed before read.");
        int remaining=56*1024*1024;
        byte[]? Read(int i){
            var f=new FileInfo(Path.Combine(Folder(root,slot),Names[i]));
            if(!f.Exists&&i>0)return null;
            Real(f);
            using var stream=f.Open(FileMode.Open,FileAccess.Read,FileShare.Read);
            if(stream.Length<1 || stream.Length>Limits[i] || stream.Length>remaining)throw new InvalidDataException("File size rejected: "+Names[i]);
            var bytes=new byte[(int)stream.Length];
            remaining-=bytes.Length;
            for(int offset=0;offset<bytes.Length;){
                int n=stream.Read(bytes,offset,bytes.Length-offset);
                if(n==0)throw new EndOfStreamException(Names[i]);
                offset+=n;
            }
            return bytes;
        }
        var data=new PartFiles(Read(0)!,Read(1),Read(2),Read(3),Read(4),Read(5),Read(6));
        if(Stamp(root,slot)!=stamp)throw new IOException("Slot changed during read.");
        return data;
    }
}

// Require two matching samples before replacing live parts as Blender may still be writing.
internal sealed class SlotState
{
    private string seen="",committed="";
    internal string Committed=>committed;
    internal bool Advance(string stamp)
    {
        if(seen!=stamp){seen=stamp;return false;}
        if(committed==stamp)return false;
        committed=stamp;
        return true;
    }
    internal void Reset(){seen=committed="";}
}
