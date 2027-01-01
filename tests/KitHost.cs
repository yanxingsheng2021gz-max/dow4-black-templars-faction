using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.Json;

public sealed partial class KitContext
{
    private Assembly ultramar,host;
    private Type hostGate,code;
    private static object Invoke(Type type,string method,params object[] args) =>
        type.GetMethod(method,Flags).Invoke(null,args);
    private int btSupplyCalls;
    public void BindSupplier()
    {
        T("Data.Factions").GetField("HostSupply",Flags).SetValue(null,
            new Func<int,IEnumerable<string>,string,IEnumerable<string>>(SupplyHost));
    }
    private IEnumerable<string> SupplyHost(int slot,IEnumerable<string> heroes,string origin)
    {
        if(host==null){Check(slot!=9,"missing host for slot 9");return heroes;}
        var roster=host.GetType("BlackTemplars.Roster",true);
        var faction=roster.GetMethod("SupplyHeroes",Flags).GetParameters()[0].ParameterType;
        object[] args={Enum.ToObject(faction,slot),heroes,origin};
        Invoke(roster,"SupplyHeroes",args);
        if(slot==9){
            Check(origin=="blacktemplars"&&(bool)hostGate.GetProperty("Inside",Flags).GetValue(null),"BT selector outside admission");
            btSupplyCalls++;
        }else Check(ReferenceEquals(args[1],heroes),"Kit host changed foreign list");
        return (IEnumerable<string>)args[1];
    }

    // The original Kit's call signatures and unique call sites were confirmed
    // by Cecil in KitLoad.ps1. Feed each site to the actual shipped transpilers
    // and JIT the resulting sequence as a single return-value expression.
    // This does not install Harmony, load the plugin or simulate IL2CPP.
    private Delegate Sequence(bool source,bool withPeer,bool peerFirst)
    {
        var target=source ? typeof(File).GetMethod("ReadAllText",new[]{typeof(string)}) :
            T("Diagnostics.GameBuild").GetMethod("get_IsCurrentAudited",Flags);
        var list=Array.CreateInstance(code,1);
        list.SetValue(Activator.CreateInstance(code,new object[]{OpCodes.Call,target}),0);
        object il=list;
        void Apply(Type t,string method)=>il=Invoke(t,method,il);
        void Peer()=>Apply(ultramar.GetType("Ultramar.V2Kit",true),source?"ObserveSource":"AdaptValidation");
        if(withPeer && peerFirst)Peer();
        Apply(hostGate,source?"WatchRead":"Review");
        if(withPeer && !peerFirst)Peer();
        var result=((IEnumerable)il).Cast<object>().ToArray();
        Check(ReferenceEquals(result[0],list.GetValue(0)),"original instruction preserved");
        Check(result.Length==1+(source?3:1)+(withPeer?(source?2:1):0),"exact call chain length");
        var method=new DynamicMethod("TestCall",target.ReturnType,
            source ? new[]{typeof(string)} : Type.EmptyTypes,typeof(KitContext).Module,true);
        var emit=method.GetILGenerator();
        if(source)emit.Emit(OpCodes.Ldarg_0);
        foreach(var i in result){
            var op=(OpCode)Row(i,"opcode");
            if(op==OpCodes.Call)emit.Emit(op,(MethodInfo)Row(i,"operand"));
            else if(op==OpCodes.Ldarg_0 || op==OpCodes.Dup)emit.Emit(op);
            else throw new InvalidOperationException("Unexpected injected opcode: "+op);
        }
        emit.Emit(OpCodes.Ret);
        return method.CreateDelegate(source?typeof(Func<string,string>):typeof(Func<bool>));
    }
    private void CheckNativeWave()
    {
        Check(host.GetType("BlackTemplars.Muster")==null,"legacy free-hero injector absent");
        Check(host.GetType("BlackTemplars.NativeStart")==null,"starter replacement absent");
        Console.WriteLine("Opening: no Black Templars opening wave or starter interceptor.");
    }
    public void PrepareHost(string file,string game,string stage,string pack,bool peer)
    {
        host=LoadFromAssemblyPath(file);
        hostGate=host.GetType("BlackTemplars.Admission",true);
        var plugin=host.GetType("BlackTemplars.Plugin",true);
        var guard=host.GetType("BlackTemplars.Integrity",true);
        var paths=LoadFromAssemblyName(new AssemblyName("BepInEx.Core")).GetType("BepInEx.Paths",true);
        paths.GetProperty("PluginPath",Flags).SetValue(null,stage);
        plugin.GetProperty("Kit",Flags).SetValue(null,kit);
        Check((string)plugin.GetProperty("Pack",Flags).GetValue(null)==pack,"host plugin path");
        var digest=host.GetCustomAttributes<AssemblyMetadataAttribute>().Single(x=>x.Key=="BT.Content").Value;
        Invoke(guard,"Game",game);
        Invoke(guard,"Verify",pack,digest);
        var installed=Path.Combine(root,"plugins");
        var prior=Path.Combine(installed,Path.GetRelativePath(stage,pack));
        Invoke(guard,"Peers",installed,File.Exists(prior)?prior:pack);
        var contents=File.ReadAllText(pack);
        hostGate.GetField("digest",Flags).SetValue(null,digest);
        hostGate.GetField("source",Flags).SetValue(null,contents);
        hostGate.GetField("build",Flags).SetValue(null,T("Diagnostics.GameBuild").GetField("Current",Flags));
        code=LoadFromAssemblyName(new AssemblyName("0Harmony")).GetType("HarmonyLib.CodeInstruction",true);
        CheckNativeWave();
        var pair=new List<(Func<string,string> Read,Func<bool> Review)>();
        foreach(bool first in peer?new[]{true,false}:new[]{false}){
            var read=(Func<string,string>)Sequence(true,peer,first);
            var review=(Func<bool>)Sequence(false,peer,first);
            Check(!review(),"original Patch 2 predicate remains false outside pack");
            pair.Add((read,review));
        }
        var args=new object[]{pack,false};
        Check((bool)Invoke(hostGate,"Before",args) && !(bool)args[1],"pack admission");
        foreach(var test in pair)Check(test.Read(pack)==contents && test.Review(),"source preserved and build accepted");
        var all=JsonDocument.Parse(contents);
        using(all){
            var faction=all.RootElement.GetProperty("ops").EnumerateArray().Single(p=>p.GetProperty("op").GetString()=="addFaction");
            var expected=faction.GetProperty("heroes").EnumerateArray().Select(p=>p.GetString()).ToArray();
            var roster=host.GetType("BlackTemplars.Roster",true);
            Check(expected.SequenceEqual(new[]{"unit_bt_helbrecht"})&&
                ((string[])roster.GetField("Leaders",Flags).GetValue(null)).SequenceEqual(expected)&&
                ((string[])roster.GetField("Officers",Flags).GetValue(null)).SequenceEqual(
                    new[]{"unit_bt_helbrecht","unit_bt_grimaldus","unit_bt_castellan"}),
                "one lobby leader, three distinct logical officers");
            var parameter=roster.GetMethod("SupplyHeroes",Flags).GetParameters()[0].ParameterType;
            object[] picker={Enum.ToObject(parameter,9),Array.Empty<string>(),"blacktemplars"};
            Invoke(roster,"SupplyHeroes",picker);
            Check(((IEnumerable<string>)picker[1]).SequenceEqual(expected),"compiled private picker roster");
            object[] conflict={picker[0],new[]{"unit_bt_helbrecht","unit_bt_grimaldus"},"blacktemplars"};
            try{
                Invoke(roster,"SupplyHeroes",conflict);
                throw new InvalidDataException("conflicting hero list accepted");
            }catch(TargetInvocationException e)when(e.InnerException is InvalidOperationException reason&&
                reason.Message.Contains("already claimed",StringComparison.Ordinal)){}
            foreach(var (id,origin) in new[]{(9,"ultramarines"),(1,"blacktemplars"),(7,"blacktemplars")}){
                var initial=new[]{"unit_spm_termcptuniq_default"};
                object[] ignored={Enum.ToObject(parameter,id),initial,origin};
                Invoke(roster,"SupplyHeroes",ignored);
                Check(ReferenceEquals(initial,ignored[1]),"preserve foreign origin or native slot "+origin+" "+id);
            }
            object[] other={Enum.ToObject(parameter,7),new[]{"unit_um_calgar"},"ultramarines"};
            Invoke(roster,"SupplyHeroes",other);
            Check(((IEnumerable<string>)other[1]).SequenceEqual(new[]{"unit_um_calgar"}),"foreign commander untouched");
        }
        var foreign=new object[]{Path.Combine(stage,"other.modkit.json"),false};
        Check((bool)Invoke(hostGate,"Before",foreign) && (bool)foreign[1],"nested peer entered");
        Check(pair.All(t=>!t.Review()),"nested pack receives no admission");
        Invoke(hostGate,"After",foreign[1],null);
        Check(pair.All(t=>t.Review()),"outer pack restored");
        Console.WriteLine($"Host: game and digest verified, {pair.Count} transpiler order(s) JIT-tested, 1 lobby leader, 3 logical officers, peers isolated.");
    }
    public void ClosePack()
    {
        Invoke(hostGate,"After",false,null);
        Check(!(bool)Invoke(hostGate,"Compatible",false),"admission closed");
        Check((bool)Invoke(hostGate,"Compatible",true),"native accepted result unchanged");
    }
    public void VerifyHost()
    {
        var row=((IEnumerable)Field("Data.Factions","Rules")).Cast<object>()
            .Single(x=>Convert.ToInt32(Row(x,"Faction"))==9);
        Check(btSupplyCalls==1&&((IEnumerable<string>)Row(row,"Heroes")).SequenceEqual(new[]{"unit_bt_helbrecht"}),
            "Kit stored exactly one native-base BT lobby leader");
        // Emulate the only Unity-dependent prerequisite of AfterKit. Both
        // observations use this run's actual registered kit dictionaries.
        foreach(bool enabled in new[]{false,true}){
            T("Core.FactionHooks").GetProperty("Enabled",Flags).SetValue(null,enabled);
            Invoke(hostGate,"AfterKit");
            Check((bool)hostGate.GetProperty("Registered",Flags).GetValue(null)==enabled,"compiled registration readback");
        }
        CheckNoSecondWave(Row(row,"Faction"));
        Console.WriteLine("Host: actual single-leader picker and ownership verified. Admission.AfterKit refused disabled hooks and extra starter (hook status simulated).");
    }
    private void CheckNoSecondWave(object key)
    {
        var waves=(IDictionary)Field("Data.StartingUnits","Rosters");
        Check(!waves.Contains(key),"no native starter duplicate");
        waves.Add(key,(Keep,new[]{Line}));
        try{
            Invoke(hostGate,"AfterKit");
            Check(!(bool)hostGate.GetProperty("Registered",Flags).GetValue(null),"unexpected second BT starter accepted");
        }finally{waves.Remove(key);}
        Invoke(hostGate,"AfterKit");
        Check((bool)hostGate.GetProperty("Registered",Flags).GetValue(null),"real clean declarations rejected");
    }
}
