using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Nodes;

// Isolate static fields and restrict dependency resolution to this installation.
public sealed partial class KitContext : AssemblyLoadContext
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
    private readonly string root;
    private Assembly kit;
    private readonly List<string> warnings = new();
    private int receipts;

    public KitContext(string root) : base("DoW4 managed pack test", true) { this.root = root; }
    protected override IntPtr LoadUnmanagedDll(string name) => throw new DllNotFoundException("Native call not part of this test: " + name);
    protected override Assembly Load(AssemblyName id)
    {
        if (id.Name.StartsWith("System.",StringComparison.Ordinal) || id.Name=="System" || id.Name=="netstandard" || id.Name=="mscorlib") return null;
        foreach (var folder in new[]{"core","interop"}) {
            var path=Path.Combine(root,folder,id.Name+".dll");
            if (File.Exists(path)) return LoadFromAssemblyPath(path);
        }
        return null;
    }
    private Type T(string name) => kit.GetType("DoW4.ModKit."+name,true);
    private object Call(string type,string method,params object[] args)
        => T(type).GetMethod(method,Flags).Invoke(null,args);
    private object Field(string type,string name) => T(type).GetField(name,Flags).GetValue(null);
    private static object Row(object row,string name)
        => row.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).GetValue(row);
    public void Open(Stream input)
    {
        kit=LoadFromStream(input);
        var logger=T("Plugin").GetField("Logger",Flags);
        var source=Activator.CreateInstance(logger.FieldType,new object[]{"Offline QA"});
        var evt=logger.FieldType.GetEvent("LogEvent");
        var listener=GetType().GetMethod(nameof(Observe),BindingFlags.NonPublic|BindingFlags.Instance);
        evt.AddEventHandler(source,Delegate.CreateDelegate(evt.EventHandlerType,this,listener));
        logger.SetValue(null,source);
    }
    private void Observe(object sender,object args)
    {
        var level=Convert.ToInt32(args.GetType().GetProperty("Level").GetValue(args));
        if((level&7)!=0) warnings.Add(args.GetType().GetProperty("Data").GetValue(args)?.ToString());
        receipts++;
    }
    public void CheckUltramar(string assembly,string peer,string testFile)
    {
        // Invoke the installed RC1's own pure JSON compatibility check, not the plugin entry point.
        var asm=ultramar=LoadFromAssemblyPath(assembly);
        var digest=asm.GetCustomAttributes<AssemblyMetadataAttribute>().Single(x=>x.Key=="Ultramar.PackSHA256").Value;
        var type=asm.GetType("Ultramar.V2Pack",true);
        var parsed=type.GetMethod("Read",Flags).Invoke(null,new object[]{peer,digest});
        type.GetMethod("CheckPeers",BindingFlags.NonPublic|BindingFlags.Instance)
            .Invoke(parsed,new object[]{Path.GetDirectoryName(testFile)});
        Console.WriteLine("Ultramar 2.0.7 RC1 V2Pack.Read and CheckPeers accepted the candidate directory.");
    }
    private static void Check(bool value,string detail)
    {
        if(!value)throw new InvalidDataException("Not registered: "+detail);
    }
    public void Rejections(string file,bool withPeer)
    {
        // Mutate only deserialized copies. These declaration checks run before
        // the kit inserts any row into its global registration dictionaries.
        var source=File.ReadAllText(file);
        var options=(JsonSerializerOptions)Field("Packs.PackLoader","Json");
        var wire=T("Packs.PackLoader+PackFile");
        int count=0;
        void Reject(string reason,Action<JsonArray> change)
        {
            var json=JsonNode.Parse(source);
            var rows=json["ops"].AsArray();
            change(rows);
            var model=JsonSerializer.Deserialize(json.ToJsonString(),wire,options);
            var ops=wire.GetProperty("Ops",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).GetValue(model);
            try{
                Call("Packs.PackLoader","ResolveAddedFaction",model,ops,file);
                // The real loader consumes its appearance capability before
                // passing the remaining requirements to normal validation.
                Call("Packs.PackLoader","ValidateAppearances",model,ops,file);
                Call("Packs.PackLoader","ValidateDeclarations",model,ops);
                Call("Packs.PackLoader","ReadStartingUnits",model,ops);
                Call("Packs.PackLoader","ReadAiProfiles",model,ops,file);
            }
            catch(TargetInvocationException e) when (e.InnerException is InvalidDataException ex && ex.Message.Contains(reason,StringComparison.OrdinalIgnoreCase)) {
                count++;
                return;
            }
            throw new InvalidOperationException("Invalid pack did not trigger expected rejection: "+reason);
        }
        static JsonNode Entry(JsonArray rows,string name)=>rows.First(o=>o["op"].GetValue<string>()==name);
        Reject("outside supported range",rows=>Entry(rows,"addFaction")["value"]=10);
        Reject("starting HQ",rows=>rows.Remove(Entry(rows,"startingStructureOverride")));
        Reject("missing or invalid pack asset",rows=>Entry(rows,"addFaction")["icon"]="absent-test-icon.png");
        if(withPeer)Reject("duplicate addFaction value",rows=>Entry(rows,"addFaction")["value"]=7);
        if(JsonNode.Parse(source)["ops"].AsArray().Any(o=>o["op"].GetValue<string>()=="cloneUnit")){
            Reject("unique unit id",rows=>{
                var unit=Entry(rows,"cloneUnit");
                var id=unit["unit"].GetValue<string>();
                rows.Remove(rows.Single(o=>o["op"].GetValue<string>()=="setUnitAppearance"&&o["unit"].GetValue<string>()==id));
                unit["unit"]=" ";
            });
            Reject("requires one same-file clone",rows=>Entry(rows,"setUnitAppearance")["unit"]="unit_um_calgar");
            Reject("requires one same-file clone",rows=>rows.Add(JsonNode.Parse(Entry(rows,"setUnitAppearance").ToJsonString())));
            Reject("expected an existing pack-relative PNG",rows=>Entry(rows,"setUnitAppearance")["portrait"]="portraits/missing.png");
            Reject("expected an existing pack-relative PNG",rows=>Entry(rows,"setUnitAppearance")["portrait"]="blacktemplars.modkit.json");
            Reject("distinct stock",rows=>Entry(rows,"setRecruits")["recruits"].AsArray().Add(JsonNode.Parse(Entry(rows,"setRecruits")["recruits"][0].ToJsonString())));
        }
        Reject("invalid faction",rows=>Entry(rows,"cloneUnit")["faction"]="nonexistent_army");
        Reject("valid cloneStructure",rows=>Entry(rows,"setRecruits")["structure"]="bdg_spm_hq_s1");
        Reject("duplicate roster",rows=>rows.Add(JsonNode.Parse(Entry(rows,"setRecruits").ToJsonString())));
        Reject("setResearch",rows=>Entry(rows,"setResearch")["donor"]="bdg_bt_hq_s1");
        Reject("setResearch",rows=>Entry(rows,"setResearch")["structure"]="bdg_spm_production1_s1");
        Reject("setResearch",rows=>rows.Add(JsonNode.Parse(Entry(rows,"setResearch").ToJsonString())));
        Reject("setResearch",rows=>{
            var ids=Entry(rows,"setResearch")["research"].AsArray();
            ids.Add("res_spm_startingunits_armor_1");
            ids.Add("res_spm_startingunits_armor_1");
        });
        Console.WriteLine($"ModKit negative controls: {count} rejected as expected (in-memory declaration checks).");
    }
    public void Pack(string file)
    {
        using var doc=JsonDocument.Parse(File.ReadAllBytes(file));
        var ops=doc.RootElement.GetProperty("ops");
        var id=doc.RootElement.GetProperty("id").GetString();
        int structs=0,units=0,builds=0,recruits=0,captions=0,topics=0,research=0,art=0;
        var arg=T("Core.IndependentFaction").GetMethod("TryGet",Flags).GetParameters()[0];
        var faction=ops.EnumerateArray().Single(o=>o.GetProperty("op").GetString()=="addFaction");
        var slot=faction.GetProperty("value").GetInt32();
        if(id=="blacktemplars"||slot==9){
            Check(id=="blacktemplars"&&slot==9&&faction.GetProperty("baseFaction").GetString()=="SpaceMarine"&&
                faction.GetProperty("heroes").EnumerateArray().Select(x=>x.GetString()).SequenceEqual(new[]{"unit_bt_helbrecht"}),
                "only the High Marshal is a BT lobby choice");
            Check(ops.GetArrayLength()==36&&ops.EnumerateArray().All(x=>x.GetProperty("op").GetString() is
                "addFaction" or "cloneStructure" or "startingStructureOverride" or "cloneUnit" or "setRecruits" or
                "setResearch" or "setUnitAppearance" or "setText"),"catalogue-only pack operations");
        }
        var key=Enum.ToObject(arg.ParameterType,slot);
        warnings.Clear();
        receipts=0;
        try { Call("Packs.PackLoader","Load",file); }
        catch (TargetInvocationException ex) { throw new InvalidOperationException("PackLoader.Load: "+id,ex.InnerException); }
        if(warnings.Count>0)throw new InvalidDataException(id+" loader warnings: "+string.Join(" | ",warnings));
        if(receipts==0)throw new InvalidDataException("No operation receipts: "+id);
        if(slot==9)OpeningCheck(key,file);
        foreach(var op in ops.EnumerateArray()) {
            string Text(string key)=>op.GetProperty(key).GetString();
            switch(Text("op")) {
                case "addFaction":
                    object[] read={key,null};
                    Check((bool)Call("Core.IndependentFaction","TryGet",read),"faction "+key);
                    Check((string)Row(read[1],"Id")==Text("id"),"faction identity");
                    Check(Convert.ToInt32(Row(read[1],"Flag"))==(1<<(slot+1)),"faction flag");
                    Check(Row(read[1],"Base").ToString()==Text("baseFaction"),"donor faction");
                    Check((string)Row(read[1],"ArmyPainter")==Text("armyPainter"),"paint preset");
                    Check(((IEnumerable)Field("Data.Factions","Rules")).Cast<object>().Count(r=>Row(r,"Faction").Equals(key))==1,"single picker row");
                    break;
                case "cloneStructure":
                    Check((bool)Call("Data.StructureClones","IsOwnedDeclaration",Text("structure"),file),Text("structure"));
                    structs++;
                    break;
                case "cloneUnit":
                    Check((bool)Call("Data.UnitClones","IsOwnedDeclaration",Text("unit"),file),Text("unit"));
                    units++;
                    break;
                case "setPointInfrastructure":
                    Check((bool)Call("Data.PointInfrastructure","IsDeclared",key),"resource points");
                    break;
                case "startingStructureOverride":
                    object[] hq={key,null,null};
                    Check((bool)Call("Data.StartingStructures","TryGetHq",hq) &&
                          (string)hq[1]==Text("template") && (string)hq[2]==Text("structure"),"HQ override");
                    break;
                case "addConstructionOption":
                    var queue=((IEnumerable)Field("Data.ConstructionOptions","Queue")).Cast<object>();
                    Check(queue.Count(q=>Row(q,"Faction").Equals(key) && (string)Row(q,"Pack")==file &&
                          (string)Row(q,"Structure")==Text("structure"))==1,"construction "+Text("structure"));
                    builds++;
                    break;
                case "setResearch":
                    research++;
                    var tech=((IDictionary)Field("Data.ResearchLists","Specs"))[Text("structure")];
                    string[] expected=op.GetProperty("research").EnumerateArray().Select(x=>x.GetString()).ToArray();
                    Check((string)Row(tech,"Item1")==file&&(string)Row(tech,"Item2")==Text("donor")&&
                        ((string[])Row(tech,"Item3")).SequenceEqual(expected),"research owner, donor and topics "+Text("structure"));
                    topics+=expected.Length;
                    break;
                case "setRecruits":
                    var roster=((IDictionary)Field("Data.RecruitLists","Specs"))[Text("structure")];
                    Check((string)Row(roster,"Item1")==file&&(string)Row(roster,"Item2")==Text("donor"),"recruit owner and donor "+Text("structure"));
                    foreach(var recruit in op.GetProperty("recruits").EnumerateArray()){
                        string unit=recruit.GetProperty("unit").GetString();
                        Check((bool)Call("Data.RecruitLists","DeclaresUnit",Text("structure"),unit),"recruit "+unit);
                        recruits++;
                    }
                    break;
                case "setUnitAppearance":
                    art++;
                    var rules=(IDictionary)Field("Visuals.UnitAppearances","Rules");
                    string owner=Text("unit");
                    string target=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file),Text("portrait")));
                    Check(rules[owner] is {} binding&&!(bool)Row(binding,"IsStructure")&&
                        (string)Row(binding,"Unit")==owner&&(string)Row(binding,"Pack")==file&&
                        String.Equals((string)Row(binding,"Portrait"),target,StringComparison.OrdinalIgnoreCase)&&
                        File.Exists(target),"unit portrait "+owner);
                    break;
                case "setText":
                    var table=(IDictionary<string,string>)Field("Visuals.Texts","Table");
                    foreach(var p in op.GetProperty("texts").EnumerateObject()){
                        Check(table.TryGetValue(p.Name,out string value) && value==p.Value.GetString(),"caption "+p.Name);
                        if(slot==9)Check(p.Name.StartsWith("unit_bt_",StringComparison.Ordinal)||p.Name.StartsWith("bdg_bt_",StringComparison.Ordinal),
                            "no global or native captions: "+p.Name);
                        captions++;
                    }
                    break;
            }
        }
        if(slot==9)Check(structs==4&&units==13&&builds==0&&recruits==18&&research==3&&topics==0&&captions==72&&art==9,
            "BT declaration totals");
        Console.WriteLine($"{id}: PackLoader.Load accepted; slot={slot}, mask={1<<(slot+1)}, ops={ops.GetArrayLength()}, structures={structs}, units={units}, build options={builds}, recruits={recruits}, research={topics}, captions={captions}, operation warnings=0.");
    }
    public void Summary()
    {
        foreach(var target in new[]{"Data.Factions","Data.StartingStructures","Data.ConstructionOptions","Data.StructureClones","Data.UnitClones","Visuals.Texts"})
            Console.WriteLine($"{target}: {Call(target,"get_Count")}");
    }
}
