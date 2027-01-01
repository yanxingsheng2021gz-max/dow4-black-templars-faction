using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using System.Buffers.Binary;
using System.Text.Json;

// Differential fixture. The real pack loader runs in the isolated, native-denying
// context; the shim substitutes only the two plugin dispatch paths and Unity boundary.
public sealed partial class KitContext
{
    const BindingFlags Inst=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    private Type uGate, uRoster, bRoster;
    private string uFile,bFile;
    private object sess;
    private int supplyCount,loadCount,unrelated;
    private Func<bool> builds,points;
    private Func<string,string> readCombined;
    private bool umFirst;
    private static readonly string[] Um={"unit_um_calgar","unit_um_tigurius"};
    private static readonly string[] Bt={"unit_bt_helbrecht","unit_bt_grimaldus","unit_bt_castellan"};
    private static readonly string[] Lobby={Bt[0]};
    private static readonly string[] Seats=(from n in new[]{2,3} from hero in Bt
        select hero.Replace("unit_bt_","unit_bt_t"+n+"_")).ToArray();
    private static readonly string[] Sig={"unit_bt_crusaders","unit_bt_brethren","unit_bt_champion"};
    private static readonly string[] Buildings={"bdg_bt_hq_s1","bdg_bt_barracks_s1","bdg_bt_armoury_s1","bdg_bt_sanctum_s1"};
    private static void Set(Type t,string name,object val)=>t.GetField(name,Flags).SetValue(null,val);
    private bool B()=> (bool)hostGate.GetProperty("Inside",Flags).GetValue(null);
    private bool U()=> (bool)uGate.GetProperty("Loading",Flags).GetValue(null);
    public void Roots(string game,string stagedPlugins){
        var paths=LoadFromAssemblyName(new AssemblyName("BepInEx.Core")).GetType("BepInEx.Paths",true);
        paths.GetProperty("GameRootPath",Flags).SetValue(null,game);
        paths.GetProperty("PluginPath",Flags).SetValue(null,stagedPlugins);
    }
    public void LoadBoth(string game,string stagedPlugins,string installed,string btDll,bool umPackFirst,bool umHooksFirst,bool withArt){
        umFirst=umHooksFirst;
        uFile=Path.Combine(installed,"DoW4.ModKit.Packs","Ultramarines","ultramarines.modkit.json");
        bFile=Path.Combine(stagedPlugins,"DoW4.ModKit.Packs","BlackTemplars","blacktemplars.modkit.json");
        CheckUltramar(Path.Combine(installed,"Ultramar.Overhaul","Ultramar.Overhaul.dll"),uFile,bFile);
        host=LoadFromAssemblyPath(btDll);
        hostGate=host.GetType("BlackTemplars.Admission",true);
        bRoster=host.GetType("BlackTemplars.Roster",true);
        var plug=host.GetType("BlackTemplars.Plugin",true);
        plug.GetProperty("Kit",Flags).SetValue(null,kit);
        var integrity=host.GetType("BlackTemplars.Integrity",true);
        var digest=host.GetCustomAttributes<AssemblyMetadataAttribute>().Single(x=>x.Key=="BT.Content").Value;
        Invoke(integrity,"Game",game);
        Invoke(integrity,"Verify",bFile,digest);
        Check(host.GetType("BlackTemplars.Triad")!=null,"three-officer controller");
        Invoke(integrity,"Peers",stagedPlugins,bFile);
        var peerPath=Path.Combine(installed,Path.GetRelativePath(stagedPlugins,bFile));
        if(!String.Equals(stagedPlugins,installed,StringComparison.OrdinalIgnoreCase))
            Invoke(integrity,"Peers",installed,File.Exists(peerPath)?peerPath:bFile);
        Set(hostGate,"digest",digest);
        Set(hostGate,"source",File.ReadAllText(bFile));
        var build=T("Diagnostics.GameBuild").GetField("Current",Flags);
        Check((string)build.GetValue(null)=="7153.120364","game build read via real version file");
        Set(hostGate,"build",build);
        Invoke(bRoster,"BindRegistry");

        uGate=ultramar.GetType("Ultramar.V2Kit",true);
        uRoster=ultramar.GetType("Ultramar.V2Heroes",true);
        var uPack=ultramar.GetType("Ultramar.V2Pack",true);
        var uDigest=ultramar.GetCustomAttributes<AssemblyMetadataAttribute>().Single(x=>x.Key=="Ultramar.PackSHA256").Value;
        var uData=Invoke(uPack,"Verify",game,installed,uDigest);
        var session=uGate.GetNestedType("Session",BindingFlags.NonPublic);
        Action<string> info=msg=>{};
        Action<string> warn=msg=>Console.WriteLine("UM: "+msg);
        sess=session.GetConstructors(Inst).Single().Invoke(new object[]{null,uData,info,warn,null});
        void Assign(string field,object val)=>session.GetField(field,Inst).SetValue(sess,val);
        Assign("Current",build);
        Assign("enabled",T("Core.FactionHooks").GetProperty("Enabled",Flags));
        Assign("tryGet",T("Core.IndependentFaction").GetMethod("TryGet",Flags));
        Assign("tryHq",T("Data.StartingStructures").GetMethod("TryGetHq",Flags));
        Assign("ownedBuilding",T("Data.StructureClones").GetMethod("IsOwnedDeclaration",Flags));
        Set(uGate,"active",sess);
        var adapter=uRoster.GetNestedType("Kit",BindingFlags.NonPublic).GetConstructors(Inst).Single().Invoke(new object[]{kit});
        Set(uRoster,"installed",adapter);
        Set(uRoster,"info",info);
        Set(uRoster,"warn",warn);

        code=LoadFromAssemblyName(new AssemblyName("0Harmony")).GetType("HarmonyLib.CodeInstruction",true);
        readCombined=(Func<string,string>)Sequence(true,true,umFirst);
        builds=(Func<bool>)Sequence(false,true,umFirst);
        points=(Func<bool>)Sequence(false,false,umFirst);
        Check(!builds()&&!points(),"unmodified Patch 2 audit flag outside scope");
        var loader=T("Packs.PackLoader");
        Set(loader,"PairRead",new Func<string,string>(ReadPair));
        Set(loader,"PairValidate",builds);
        Set(loader,"PairPoint",points);
        Set(loader,"PairSupply",new Func<int,IEnumerable<string>,string,IEnumerable<string>>(Supply));

        foreach(var p in (umPackFirst?new[]{uFile,bFile}:new[]{bFile,uFile})){
            Around(p,()=>Pack(p));
            Check(!B()&&!U()&&!builds()&&!points(),"no leaked build context after "+Path.GetFileName(p));
        }
        Check(supplyCount==2&&loadCount==2&&unrelated==2,"both loads pass through every adapter");
        CheckNativeWave();
        Check(!B()&&!U(),"no registration scope outside loader");
        var blocked=new[]{"unit_spm_termcptuniq_default"};
        object[] offsite={Enum.ToObject(bRoster.GetMethod("SupplyHeroes",Flags).GetParameters()[0].ParameterType,9),blocked,"blacktemplars"};
        Invoke(bRoster,"SupplyHeroes",offsite);
        Check(ReferenceEquals(offsite[1],blocked),"no BT hero outside admission");
        // No IL2CPP hook can run in this host. Exercise both sides of this
        // prerequisite without substituting any declaration or ownership.
        T("Core.FactionHooks").GetProperty("Enabled",Flags).SetValue(null,false);
        Invoke(hostGate,"AfterKit");
        Check(!(bool)hostGate.GetProperty("Registered",Flags).GetValue(null),"disabled hooks refused");
        T("Core.FactionHooks").GetProperty("Enabled",Flags).SetValue(null,true);
        if(umFirst){Invoke(uGate,"AfterKitLoad");Invoke(hostGate,"AfterKit");}
        else{Invoke(hostGate,"AfterKit");Invoke(uGate,"AfterKitLoad");}
        Check((bool)hostGate.GetProperty("Registered",Flags).GetValue(null),"BT after load");
        Check((bool)uGate.GetProperty("Ready",Flags).GetValue(null),"UM after load");
        CheckNoSecondWave(Enum.ToObject(bRoster.GetMethod("SupplyHeroes",Flags).GetParameters()[0].ParameterType,9));
        Check((bool)uGate.GetProperty("Ready",Flags).GetValue(null),"BT starter refusal affected UM");
        Check(!B()&&!U()&&!builds()&&!points(),"no leaked scope after both final callbacks");
        VerifyOwnership();
        PairVerifyUnitPortraits(withArt);
        var rules=((IEnumerable)Field("Data.Factions","Rules")).Cast<object>().ToArray();
        Check(rules.Length==2,"exactly two faction rules");
        foreach(var k in new[]{7,9}){
            var entry=rules.Single(x=>Convert.ToInt32(Row(x,"Faction"))==k);
            string[] heroes=((IEnumerable<string>)Row(entry,"Heroes")).ToArray();
            Check(heroes.SequenceEqual(k==7?Um:Lobby),"real kit roster "+k);
            Console.WriteLine($"Slot {k}: {string.Join(", ",heroes)}");
        }
        var table=(IDictionary<string,string>)Field("Visuals.Texts","Table");
        Check(table["faction_7_name"]=="Ultramarines"&&table["faction_9_name"]=="Black Templars","different faction texts");
        // Re-read both packs AFTER both registrations, so the second cannot
        // silently replace a caption of the first, even with the same value.
        var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"faction_7_name","faction_9_name"};
        foreach(var path in new[]{uFile,bFile}){
            using var doc=JsonDocument.Parse(File.ReadAllText(path));
            var op=doc.RootElement.GetProperty("ops").EnumerateArray().Single(x=>x.GetProperty("op").GetString()=="setText");
            foreach(var text in op.GetProperty("texts").EnumerateObject()){
                Check(keys.Add(text.Name)&&table.TryGetValue(text.Name,out var current)&&
                    current==text.Value.GetString()&&!String.IsNullOrWhiteSpace(current),"unique, preserved text "+text.Name);
            }
        }
        Check(keys.SetEquals(table.Keys)&&table.Count==83,"exactly 83 nonoverlapping faction, building and unit texts");
        foreach(string key in Seats){
            Check(!Um.Contains(key)&&!Bt.Contains(key)&&
                new[]{"_name","_role","_description"}.All(s=>table.TryGetValue(key+s,out var value)&&!string.IsNullOrWhiteSpace(value)),
                "distinct seat text "+key);
        }
        foreach(string key in Um.Concat(Bt))Check(table.ContainsKey(key+"_name"),"missing hero text "+key);
        Console.WriteLine($"PASS managed pair. JSON first={(umPackFirst?"UM":"BT")}, callback first={(umFirst?"UM":"BT")}. No leaked scope, UM 2 / BT 1 lobby leaders, two separate HQ declarations, {Seats.Length} seat variants, {table.Count} texts.");
    }
    private void VerifyOwnership(){
        var factions=(IDictionary)Field("Core.IndependentFaction","Definitions");
        var starts=((IEnumerable)Field("Data.StartingStructures","Rules")).Cast<object>().ToArray();
        var bots=(IDictionary)Field("Core.AiProfiles","Profiles");
        var waves=(IDictionary)Field("Data.StartingUnits","Rosters");
        Check(factions.Count==2&&starts.Length==2&&bots.Count==0&&waves.Count==0,"factions, HQ, AI and opening counts");
        Check(!((IEnumerable)Field("Data.ConstructionOptions","Queue")).Cast<object>().Any(),"no construction overrides");
        foreach(int side in new[]{7,9}){
            bool bt=side==9;
            var slot=factions.Keys.Cast<object>().Single(k=>Convert.ToInt32(k)==side);
            var def=factions[slot];
            string name=bt?"blacktemplars":"ultramarines",file=bt?bFile:uFile,other=bt?uFile:bFile;
            Check((string)Row(def,"Id")==name&&Convert.ToInt32(Row(def,"Value"))==side&&
                Convert.ToInt32(Row(def,"Flag"))==(1<<(side+1))&&(string)Row(def,"NameKey")==$"faction_{side}_name"&&
                (string)Row(def,"SpriteKey")=="Icon_Campaign_"+side&&(string)Row(def,"PresetId")=="modkit_"+name+"_default",
                "private definition, bit, captions, icon and preset "+side);
            string hq=bt?Buildings[0]:"bdg_um_hq_s1";
            var home=starts.Single(s=>Row(s,"Faction").Equals(slot));
            Check((string)Row(home,"Pack")==file&&(string)Row(home,"Structure")==hq&&
                (string)Row(home,"Template")=="bdg_spm_hq_s1","correct HQ declaration "+side);
            Check((bool)Call("Data.StructureClones","IsOwnedDeclaration",hq,file)&&
                !(bool)Call("Data.StructureClones","IsOwnedDeclaration",hq,other),"no shared HQ ownership "+side);
            Check(!bots.Contains(slot)&&!waves.Contains(slot)&&!(bool)Call("Data.PointInfrastructure","IsDeclared",slot),
                "native AI, opening and points "+side);
        }
        var clones=(IDictionary)Field("Data.UnitClones","Clones");
        var ids=Sig.Concat(Seats).ToHashSet(StringComparer.Ordinal);
        foreach(var sg in new[]{"unit_bt_redemptor","unit_bt_gladiator","unit_bt_repulsor","unit_bt_terminator"})ids.Add(sg);
        Check(clones.Count==13&&ids.SetEquals(clones.Keys.Cast<string>()),"thirteen private BT unit clones");
        foreach(var id in ids){
            Check(Row(clones[id],"Faction").ToString()=="SpaceMarine"&&
                (bool)Call("Data.UnitClones","IsOwnedDeclaration",id,bFile)&&
                !(bool)Call("Data.UnitClones","IsOwnedDeclaration",id,uFile),"unit clone ownership "+id);
        }
        var menus=(IDictionary)Field("Data.RecruitLists","Specs");
        Check(menus.Count==4&&Buildings.All(menus.Contains),"no stock or Ultramar recruit overrides");
        foreach(var id in Buildings){
            var menu=menus[id];
            var targets=((IEnumerable)Row(menu,"Item3")).Cast<object>().Select(x=>(string)Row(x,"Item1")).ToArray();
            Check((string)Row(menu,"Item1")==bFile&&targets.All(x=>!x.StartsWith("unit_um_",StringComparison.Ordinal)),
                "private menu "+id);
            Check(targets.SequenceEqual(ExpectedOrders[id])&&!(bool)Row(menu,"Item4"),"exact private catalogue "+id);
        }
        var tech=(IDictionary)Field("Data.ResearchLists","Specs");
        Check(tech.Count==3&&Buildings.Skip(1).All(id=>tech.Contains(id)&&(string)Row(tech[id],"Item1")==bFile&&
            ((string[])Row(tech[id],"Item3")).Length==0),"three empty catalogue-only research declarations");
    }
    private static void PairCheckCardHeader(string path){
        using var png=new BinaryReader(File.OpenRead(path));
        var header=png.ReadBytes(26);
        Check(header.Length==26&&BinaryPrimitives.ReadUInt64BigEndian(header)==0x89504E470D0A1A0AUL&&
            BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(8))==13&&
            BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(12))==0x49484452&&
            BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(16))==496&&
            BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(20))==824&&
            header[24]==8&&header[25]==6,"PNG RGBA8 dimensions "+path);
    }
    private void PairVerifyUnitPortraits(bool withArt){
        var rules=(IDictionary)Field("Visuals.UnitAppearances","Rules");
        using var doc=JsonDocument.Parse(File.ReadAllText(bFile));
        var declared=doc.RootElement.GetProperty("ops").EnumerateArray()
            .Where(x=>x.GetProperty("op").GetString()=="setUnitAppearance")
            .Select(x=>x.GetProperty("unit").GetString()).ToArray();
        if(!withArt){
            Check(rules.Count==0&&declared.Length==0,"unexpected portrait registration without -WithArt");
            return;
        }
        var art=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var units=Sig.Concat(Seats).ToHashSet(StringComparer.Ordinal);
        Check(rules.Count==9&&declared.Length==9&&units.SetEquals(declared)&&units.SetEquals(rules.Keys.Cast<string>()),
            "nine private unit portraits only; no building or foreign overrides");
        foreach(var id in units){
            string stem=id.Replace("unit_bt_t2_","unit_bt_").Replace("unit_bt_t3_","unit_bt_");
            string expected=Path.Combine(Path.GetDirectoryName(bFile),"portraits",stem+".png");
            var rule=rules[id];
            Check(rule!=null&&(string)Row(rule,"Unit")==id&&(string)Row(rule,"Pack")==bFile&&
                !(bool)Row(rule,"IsStructure")&&(string)Row(rule,"Portrait")==expected&&
                ((Array)Row(rule,"Materials")).Length==0&&Convert.ToSingle(Row(rule,"Scale"))==1f,
                "owned portrait-only rule "+id);
            if(art.Add(expected))PairCheckCardHeader(expected);
        }
        Check(art.Count==6,"three squad cards and three commander cards reused at both tiers");
        Console.WriteLine("Art: 9 unit bindings / 6 RGBA 496x824 cards; no structures, native heroes or Ultramar overrides in the Kit registry.");
    }
    private void Around(string path,Action body){
        var uArgs=new object[]{path,null};
        var bArgs=new object[]{path,false};
        void UStart()=>Check((bool)Invoke(uGate,"EnterPack",uArgs),"UM prefix");
        void BStart()=>Check((bool)Invoke(hostGate,"Before",bArgs),"BT prefix");
        if(umFirst){UStart();BStart();}else{BStart();UStart();}
        Exception error=null;
        try{body();}catch(Exception e){error=e;throw;}
        finally{
            void UEnd()=>Invoke(uGate,"LeavePack",uArgs[1],error);
            void BEnd()=>Invoke(hostGate,"After",bArgs[1],error);
            if(umFirst){UEnd();BEnd();}else{BEnd();UEnd();}
        }
    }
    private string ReadPair(string path){
        string data=readCombined(path);
        Check((path==bFile||path==uFile)&&data==File.ReadAllText(path),"source unchanged for "+path);
        loadCount++;
        bool bt=path==bFile;
        Check(B()==bt && U()==!bt && builds() && points()==bt,"only owner enabled for "+path);
        Around(Path.Combine(Path.GetDirectoryName(path),"unrelated.modkit.json"),()=>{
            Check(!builds()&&!points()&&!U()&&!B(),"foreign pack inside another pack");
            unrelated++;
        });
        var fault=new InvalidDataException("mock nested pack rejection");
        try{Around(Path.Combine(Path.GetDirectoryName(path),"rejected.modkit.json"),()=>throw fault);}
        catch(InvalidDataException ex)when(ReferenceEquals(ex,fault)){}
        Check(B()==bt && U()==!bt && builds() && points()==bt,"restore owning scope");
        return data;
    }
    private IEnumerable<string> Supply(int side,IEnumerable<string> heroes,string origin){
        Check((side==7&&U()&&!B()&&origin=="ultramarines")||(side==9&&B()&&!U()&&origin=="blacktemplars"),
            "roster callback restricted to owner "+side);
        var f=Enum.ToObject(bRoster.GetMethod("SupplyHeroes",Flags).GetParameters()[0].ParameterType,side);
        object[] a={f,heroes,origin};
        void Apply(Type t)=>Invoke(t,"SupplyHeroes",a);
        if(umFirst){Apply(uRoster);Apply(bRoster);}else{Apply(bRoster);Apply(uRoster);}
        supplyCount++;
        var result=(IEnumerable<string>)a[1];
        Check(result.SequenceEqual(side==7?Um:Lobby),"commander supply collision");
        if(side==9){
            object[] already={f,new[]{"unit_bt_helbrecht","unit_bt_castellan"},origin};
            try{
                Invoke(bRoster,"SupplyHeroes",already);
                throw new InvalidDataException("BT accepted conflicting two-hero lobby.");
            }catch(TargetInvocationException e)when(e.InnerException is InvalidOperationException ex&&ex.Message.Contains("already claimed")){}
        }
        foreach(var mixed in new[]{(7,"blacktemplars"),(9,"ultramarines"),(1,"blacktemplars")}){
            var start=new[]{"preserve-this"};
            object[] other={Enum.ToObject(f.GetType(),mixed.Item1),start,mixed.Item2};
            Invoke(bRoster,"SupplyHeroes",other);
            Check(ReferenceEquals(other[1],start),"wrong origin or faction "+mixed);
        }
        var untouched=new[]{"unit_spm_termcptuniq_default"};
        a=new object[]{Enum.ToObject(f.GetType(),1),untouched,"SpaceMarine"};
        Apply(uRoster);Apply(bRoster);
        Check(ReferenceEquals(a[1],untouched)&&untouched[0]=="unit_spm_termcptuniq_default","stock roster not intercepted");
        return result;
    }
}
