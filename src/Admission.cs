using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using HarmonyLib;

namespace BlackTemplars;

// Restrict Patch 2 support to seven validators in the exact bundled file.
// The kit's build field, balance features and all other packs retain stock behaviour.
internal static class Admission
{
    [ThreadStatic] private static bool inside;
    internal static bool Inside=>inside;
    internal static bool Registered {get;private set;}
    private static string digest="", source="";
    private static bool attempted,accepted;
    private static FieldInfo build=null!;
    private static Type TypeOf(string name)=>Plugin.Kit.GetType("DoW4.ModKit."+name,true)!;
    private static HarmonyMethod Hook(string name)=>new(typeof(Admission),name);
    internal static void Install(Harmony h)
    {
        var loader=TypeOf("Packs.PackLoader");
        var load=AccessTools.Method(loader,"Load",new[]{typeof(string)});
        h.Patch(load,prefix:Hook(nameof(Before)),transpiler:Hook(nameof(WatchRead)),finalizer:Hook(nameof(After)));
        digest=typeof(Plugin).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(x=>x.Key=="BT.Content").Value!;
        Integrity.Verify(Plugin.Pack,digest);
        Integrity.Peers(Paths.PluginPath,Plugin.Pack);
        source=File.ReadAllText(Plugin.Pack);
        build=AccessTools.Field(TypeOf("Diagnostics.GameBuild"),"Current");
        var tech=loader.GetNestedTypes(BindingFlags.NonPublic).SelectMany(t=>t.GetMethods(AccessTools.all))
            .Single(m=>m.Name.StartsWith("<ValidateTech>g__Require|",StringComparison.Ordinal));
        foreach(var m in new[]{AccessTools.Method(loader,"ResolveAddedFaction"),AccessTools.Method(loader,"ValidateDeclarations"),
             AccessTools.Method(loader,"ReadPointInfrastructure"),AccessTools.Method(loader,"ReadStartingUnits"),
             AccessTools.Method(loader,"ReadAiProfiles"),AccessTools.Method(loader,"ValidateAppearances"),tech})
            h.Patch(m,transpiler:Hook(nameof(Review)));
        h.Patch(AccessTools.Method(TypeOf("Plugin"),"Load"),postfix:Hook(nameof(AfterKit)));
    }
    private static bool Before(string __0,out bool __state)
    {
        __state=inside;
        inside=false;
        try{
            if(!Integrity.Same(__0,Plugin.Pack))return true;
            if(attempted || (string?)build.GetValue(null)!=Integrity.Build)throw new InvalidOperationException("Duplicate request or wrong game version.");
            attempted=true;
            Integrity.Verify(__0,digest);
            Integrity.Peers(Paths.PluginPath,__0);
            return true;
        }catch(Exception e){Plugin.Warn("Pack not loaded: "+e.Message);return false;}
    }
    private static void Observe(string actual,string file)
    {
        if(!Integrity.Same(file,Plugin.Pack))return;
        if(!attempted || actual!=source)throw new InvalidDataException("Pack changed during startup.");
        inside=true;
    }
    private static void After(bool __state,Exception? __exception)
    {
        if(inside)accepted=__exception==null;
        inside=__state;
    }
    private static bool Compatible(bool known)=>known||inside;
    private static IEnumerable<CodeInstruction> WatchRead(IEnumerable<CodeInstruction> instructions)
    {
        int n=0;
        foreach(var i in instructions){
            yield return i;
            if(!i.Calls(AccessTools.Method(typeof(File),nameof(File.ReadAllText),new[]{typeof(string)})))continue;
            n++;
            yield return new CodeInstruction(OpCodes.Dup);
            yield return new CodeInstruction(OpCodes.Ldarg_0);
            yield return CodeInstruction.Call(typeof(Admission),nameof(Observe));
        }
        if(n!=1)throw new InvalidOperationException("Unexpected file reader.");
    }
    private static IEnumerable<CodeInstruction> Review(IEnumerable<CodeInstruction> instructions)
    {
        int n=0;
        foreach(var i in instructions){
            yield return i;
            if(i.opcode==OpCodes.Call && i.operand is MethodInfo m && m.Name=="get_IsCurrentAudited" &&
               m.DeclaringType?.FullName=="DoW4.ModKit.Diagnostics.GameBuild"){
                n++;
                yield return CodeInstruction.Call(typeof(Admission),nameof(Compatible));
            }
        }
        if(n!=1)throw new InvalidOperationException("Unexpected ModKit declaration validator.");
    }
    private static void AfterKit()
    {
        try{
            var key=(KingArt.BattleLib.Config.Faction)9;
            object?[] args={key,null};
            bool Own(string kind,string id)=>AccessTools.Method(TypeOf("Data."+kind),"IsOwnedDeclaration").Invoke(null,new object[]{id,Plugin.Pack}) is true;
            Registered=accepted && AccessTools.Property(TypeOf("Core.FactionHooks"),"Enabled").GetValue(null) is true &&
                AccessTools.Method(TypeOf("Core.IndependentFaction"),"TryGet").Invoke(null,args) is true && args[1] is {} def &&
                (string?)AccessTools.Field(def.GetType(),"Id").GetValue(def)=="blacktemplars" &&
                Own("StructureClones",Roster.Keep) && Own("StructureClones",Roster.Barracks) &&
                Own("UnitClones",Roster.Champion) && Own("UnitClones",Roster.Crusaders) && Own("UnitClones",Roster.Brethren) &&
                Triad.All.All(offer=>Own("UnitClones",offer.Id));
            if(Registered){
                var starters=(System.Collections.IDictionary)AccessTools.Field(TypeOf("Data.StartingUnits"),"Rosters").GetValue(null)!;
                if(starters.Contains(key) || !Own("StructureClones","bdg_bt_armoury_s1") ||
                   !Own("StructureClones","bdg_bt_sanctum_s1")){
                    Registered=false;
                    Plugin.Warn("Native slot requires exactly one starter path and all four roster templates.");
                    return;
                }
                Plugin.Info("Verified blacktemplars=9: native battle, one commander, four private roster templates.");
            }else Plugin.Warn("Private faction not confirmed. Check pack enabled and loader errors.");
        }catch(Exception e){Plugin.Warn("Ownership check failed: "+e.GetBaseException().Message);}
    }
}
