using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using System.Reflection;

public sealed partial class KitContext
{
    public void CheckCompiledTriad(string plugin)
    {
        // Parse the original kit and JIT the private managed methods, without
        // installing a single detour or executing native game entry points.
        kit=LoadFromAssemblyPath(Path.Combine(root,"plugins","DoW4.ModKit","DoW4.ModKit.dll"));
        host=LoadFromAssemblyPath(Path.Combine(plugin,"BlackTemplars.dll"));
        code=LoadFromAssemblyName(new AssemblyName("0Harmony")).GetType("HarmonyLib.CodeInstruction",true);
        CheckNativeWave();
        var vows=host.GetType("BlackTemplars.Vows",true);
        var logic=Activator.CreateInstance(vows,true);
        var api=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        bool Send(int vow)=>(bool)vows.GetMethod("Request",api).Invoke(logic,new object[]{vow});
        bool Step(int tick)=>(bool)vows.GetMethod("Step",api).Invoke(logic,new object[]{tick,30});
        Check(Send(1)&&Step(0)&&!Step(1049)&&!Send(2)&&!Step(1050)&&Send(2)&&Step(1051),"actual 35s vow gate");
        var roster=host.GetType("BlackTemplars.Roster",true);
        foreach(var (id,melee,pierce) in new[]{("crusaders",.95f,0),("brethren",1.25f,2),("champion",2.15f,3)}){
            object[] values={"unit_bt_"+id,null,null,null};
            Invoke(roster,"WeaponProfile",values);
            Check((float)values[1]==melee&&(int)values[2]==pierce,"compiled melee baseline "+id);
        }
        var rules=host.GetType("BlackTemplars.CombatRules",true);
        var aura=Enum.ToObject(host.GetType("BlackTemplars.OfficerAura",true),7);
        var champion=Invoke(rules,"For",1,aura,true,false);
        Check((float)rules.GetProperty("Hero",api).GetValue(champion)==1.25f,"champion hero multiplier");
        Console.WriteLine("PASS: compiled 35s cooldown at 30Hz, three melee profiles and Champion vs hero +25%.");
        int n=0;
        foreach(string target in new[]{"Opening.Begin","Opening.Tick","Opening.Dispose","Opening.Stop",
            "Commissions.Bind","Commissions.CanOrder","Commissions.Specialize","Triad.CanBuy","Roster.FilterKeep",
            "Session.BeforeSetup","Session.Setup","Session.Tick","NativeChapter.Begin","NativeChapter.Owns","NativeChapter.Reset",
            "NativeReadback.Inspect","RecruitText.Enter","RecruitText.Leave","NativeProduction.Register","NativeProductionPanel.Enter","NativeProductionPanel.Leave",
            "WrathFx.Tick","MarshalCry.Observe","ChapterTech.Observe","ChapterTech.Reset","ChapterTechText.Updated","NativeNames.Hovered",
            "ChampionCap.BeforeOrder","Combat.Tick","CombatRules.For","Wrath.Tick","Wrath.Before","Wrath.After","Wrath.Voice","Wrath.Reset",
            "WrathArt.Tick","NativeNames.Tick","Regalia.Discover","Regalia.Identify","Regalia.Paint","Regalia.RestorePaint","Regalia.LocalScheme",
            "Commissions.Observe","Commissions.Forget","RosterAbilityAudit.Inspect","RosterAbilityAudit.Observe",
            "CommanderArt.CardKey","CommanderArt.SelectedKey","CommanderArt.Route","CommanderArt.Tick","CommanderArt.Clear","UiArt.Get","UiArt.Read","UiArt.Clear"}){
            var parts=target.Split('.');
            var fn=host.GetType("BlackTemplars."+parts[0],true).GetMethod(parts[1],Flags);
            RuntimeHelpers.PrepareMethod(fn.MethodHandle);
            n++;
        }
        Console.WriteLine($"PASS: {n} managed V1.0 methods JIT prepared under the game runtime without invoking native code.");
        byte[] thumbnail=(byte[])Invoke(host.GetType("BlackTemplars.WrathIcon",true),"Read",Array.Empty<object>());
        Check(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(thumbnail))==
            "22026DA070E10EB19F8603030C123390A9494353FE26D104968EA0D40F9A2EFE","strategy image bytes");
        Console.WriteLine("PASS: embedded 126x109 Wrath image matches user PNG byte for byte.");
        if(Directory.Exists(Path.Combine(plugin,"Assets","Icons"))){
            var type=host.GetType("BlackTemplars.UiArt",true);
            var plugins=Path.GetDirectoryName(plugin);
            foreach(string id in new[]{"unit_bt_helbrecht","unit_bt_grimaldus","unit_bt_castellan"}){
                var bytes=(byte[])Invoke(type,"Read",plugins,id);
                Check(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(plugin,"Assets","Icons",id+".png"))),"lobby bytes "+id);
            }
            foreach(string id in new[]{"unit_bt_t2_castellan","unit_bt_champion","unit_um_calgar","../BlackTemplars",""}){
                bool rejected=false;
                try{Invoke(type,"Read",plugins,id);}catch(TargetInvocationException e)when(e.InnerException is ArgumentException){rejected=true;}
                Check(rejected,"unexpected lobby ID "+id);
            }
            Console.WriteLine("PASS: compiled UI reader loaded 3 real lobby PNGs and rejected 5 non-primary keys.");
        }
    }
}

internal static class Program
{
    static int Main(string[] args){
        if(Environment.Version.Major!=6||Environment.Version.Minor!=0||
           !Path.GetFullPath(typeof(object).Assembly.Location).StartsWith(Path.GetFullPath(AppContext.BaseDirectory),StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Did not use the reviewed runtime.");
        Console.WriteLine($"Runtime: {RuntimeInformation.FrameworkDescription} / {RuntimeInformation.ProcessArchitecture}, standalone harness (no game executable).");
        var installed=new KitContext(args[0]);
        try{installed.CheckCompiledTriad(args[1]);}finally{installed.Unload();}
        var context=new PartContext(args[0],args[1]);
        try{context.Run(args[2]);}finally{context.Unload();}
        return 0;
    }
}
