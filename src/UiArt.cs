using System;
using System.Collections.Generic;
using System.IO;
using System.Buffers.Binary;
using BepInEx;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Obj=UnityEngine.Object;

namespace BlackTemplars;

// Only the three local lobby thumbnails need private Unity resources. The
// battle cards and their top-aligned square crops belong to ModKit.
internal static class UiArt
{
    private sealed record Entry(Texture2D Texture,Sprite Icon);
    private static readonly Dictionary<string,Entry?> icons=new(StringComparer.Ordinal);
    private static (int Width,int Height) Size(string id)=>id==Roster.Helbrecht?(384,333):(512,512);

    private static byte[] Read(string root,string id)
    {
        if(!Triad.Primary(id))throw new ArgumentException("Not a primary portrait.");
        var file=new FileInfo(Path.Combine(root,"BlackTemplars","Assets","Icons",id+".png"));
        if(!file.Exists||file.Length is <64 or >2097152||(file.Attributes&FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException("Missing or oversized lobby portrait.");
        var bytes=File.ReadAllBytes(file.FullName);
        var size=Size(id);
        if(bytes.Length!=file.Length||BinaryPrimitives.ReadUInt64BigEndian(bytes)!=0x89504e470d0a1a0aUL||
           BinaryPrimitives.ReadUInt64BigEndian(bytes.AsSpan(8))!=0x0000000d49484452UL||
           BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16))!=size.Width||
           BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20))!=size.Height||
           bytes[24]!=8||bytes[25]!=6)
            throw new InvalidDataException($"Expected a {size.Width}x{size.Height} RGBA PNG.");
        return bytes;
    }
    internal static Sprite? Get(string key,bool square)
    {
        if(!square||!Triad.Primary(key))return null;
        if(icons.TryGetValue(key,out var found)){
            if(found==null)return null;
            if(found.Icon!=null&&found.Texture!=null)return found.Icon;
            Release(found);
        }
        icons[key]=null;
        Texture2D? texture=null;
        Sprite? sprite=null;
        try{
            var bytes=Read(Paths.PluginPath,key);
            var size=Size(key);
            texture=new Texture2D(2,2,TextureFormat.RGBA32,true,false){hideFlags=HideFlags.HideAndDontSave};
            if(!ImageConversion.LoadImage(texture,new Il2CppStructArray<byte>(bytes),true)||
               texture.width!=size.Width||texture.height!=size.Height)throw new InvalidDataException("Image decoder refused portrait.");
            texture.wrapMode=TextureWrapMode.Clamp;
            texture.filterMode=FilterMode.Trilinear;
            // The lobby template is square. Sample the user's original headshot
            // at its native aspect, without resampling or changing battle cards.
            int edge=size.Height;
            sprite=Sprite.Create(texture,new Rect((size.Width-edge)/2,0,edge,edge),new Vector2(.5f,.5f),100f*edge/124f);
            if(sprite==null)throw new InvalidDataException("Could not create sprite.");
            sprite.hideFlags=HideFlags.HideAndDontSave;
            icons[key]=new Entry(texture,sprite);
            return sprite;
        }catch(Exception e){
            Destroy(sprite);
            Destroy(texture);
            Plugin.Warn("[BT Art] "+key+": original lobby sprite retained. "+e.GetBaseException().Message);
            return null;
        }
    }
    private static void Destroy(Obj? obj)
    {
        try{if(obj!=null)Obj.Destroy(obj);}catch(Exception e){Plugin.Warn("[BT Art] release: "+e.Message);}
    }
    private static void Release(Entry entry){Destroy(entry.Icon);Destroy(entry.Texture);}
    internal static void Clear()
    {
        foreach(var entry in icons.Values)if(entry!=null)Release(entry);
        icons.Clear();
    }
}
