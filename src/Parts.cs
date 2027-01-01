using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Threading.Tasks;

namespace BlackTemplars;

// No dependency probing, texture allocation, error or synthetic fallback for an empty slot.
internal static class Parts
{
    private const string ReaderHash="C3B5E48F57D237D013FB4601671D90D9D4948EAEDDA23AAC3AB9ADEA4A16F3BC";
    private static readonly Dictionary<string,SlotState> states=SocketSpec.All.ToDictionary(s=>s.Id,_=>new SlotState());
    private static readonly Dictionary<string,PartData> active=new();
    private static readonly HashSet<string> errors=new();
    private static string? root;
    private static double next;
    private static Task<ReadResult>? job;
    private sealed record ReadResult(SocketSpec Slot,string Stamp,PartData? Data,string? Error);
    private static bool bound;
    private static readonly object bindLock=new();

    internal static PartData? Get(SocketSpec slot)=>active.GetValueOrDefault(slot.Id);
    private static void Library(string folder)
    {
        lock(bindLock){
            if(bound)return;
            var path=Path.Combine(folder,"SharpGLTF.Core.dll");
            Integrity.Verify(path,ReaderHash);
            var context=AssemblyLoadContext.GetLoadContext(typeof(Parts).Assembly)??AssemblyLoadContext.Default;
            var dependency=context.Assemblies.SingleOrDefault(a=>a.GetName().Name=="SharpGLTF.Core")??context.LoadFromAssemblyPath(path);
            Integrity.Verify(dependency.Location,ReaderHash);
            bound=true;
        }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static PartData Parse(SocketSpec slot,PartFiles files)=>GlbReader.Decode(slot,files);
    private static ReadResult Read(string directory,SocketSpec slot,string stamp)
    {
        try{
            var files=PartFiles.Fetch(directory,slot,stamp);
            Library(directory);
            return new(slot,stamp,Parse(slot,files),null);
        }catch(Exception ex){return new(slot,stamp,null,ex.GetBaseException().Message);}
    }
    private static void Retire(SocketSpec slot)
    {
        if(!active.Remove(slot.Id))return;
        Regalia.Invalidate(slot.Owner);
        Equipment.Release(slot.Id);
    }
    private static string Stamp(string folder,SocketSpec slot)
    {
        try{return PartFiles.Stamp(folder,slot);}
        catch(Exception e){
            if(errors.Add(slot.Id))Plugin.Warn("Skipping "+slot.Id+": "+e.GetBaseException().Message);
            return "";
        }
    }
    internal static void Poll(double now)
    {
        if(root==null){
            string? location=Path.GetDirectoryName(typeof(Parts).Assembly.Location);
            root=string.IsNullOrEmpty(location)?Path.Combine(BepInEx.Paths.PluginPath,"BlackTemplars"):location;
        }
        if(job!=null){
            if(!job.IsCompleted)return;
            var result=job.GetAwaiter().GetResult();
            job=null;
            var slot=result.Slot;
            string current=Stamp(root,slot);
            if(current==result.Stamp){
                Retire(slot);
                if(result.Data is {} part){
                    active[slot.Id]=part;
                    Regalia.Invalidate(slot.Owner);
                    Plugin.Info($"[GLB] {slot.Id}: ready, {part.Triangles} triangles.");
                }else Plugin.Warn($"[GLB] {slot.Id}: {result.Error}; native gear kept.");
            }else{
                // The author can remove a GLB between asynchronous decoding and the next Unity frame.
                if(current.Length==0)Retire(slot);
                states[slot.Id].Reset();
            }
        }
        if(now<next)return;
        next=now+.85;
        foreach(var slot in SocketSpec.All){
            var stamp=Stamp(root,slot);
            if(!states[slot.Id].Advance(stamp))continue;
            if(stamp.Length==0){
                Retire(slot);
                errors.Remove(slot.Id);
                continue;
            }
            string dir=root;
            job=Task.Run(()=>Read(dir,slot,stamp));
            break;
        }
    }
    internal static void Clear()
    {
        job=null;
        foreach(var state in states.Values)state.Reset();
        foreach(var slot in SocketSpec.All)Retire(slot);
        errors.Clear();next=0;
    }
}
