using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

// The faction declaration keeps four private catalogues. The playable side
// uses native Space Marine buildings and never publishes a second starting army.
public sealed partial class KitContext
{
    private const string Line="unit_bt_crusaders",Elite="unit_bt_brethren";
    private const string Keep="bdg_bt_hq_s1",Barracks="bdg_bt_barracks_s1";
    private void VerifyCommissionDeclarations(string source)
    {
        var units=(IDictionary)Field("Data.UnitClones","Clones");
        var structures=((IEnumerable)Field("Data.StructureClones","Clones")).Cast<object>()
            .Where(c=>(string)Row(c,"Pack")==source).Select(c=>(string)Row(c,"Id")).ToList();
        foreach(string id in new[]{Barracks,"bdg_bt_armoury_s1","bdg_bt_sanctum_s1"}){
            Check(structures.IndexOf(id)>=0&&structures.IndexOf(id)<structures.IndexOf(Keep),"published before Keep "+id);
        }
        var spec=((IDictionary)Field("Data.RecruitLists","Specs"))[Keep];
        var offers=((IEnumerable)Row(spec,"Item3")).Cast<object>().ToList();
        Check(offers.Count==8,"1 squad, 1 native primary entry, 6 seat quotes");
        const string captain="unit_spm_termcptuniq_default";
        var primary=offers.Single(x=>(string)Row(x,"Item1")==captain);
        Check((string)Row(primary,"Item2")==captain&&!units.Contains(captain),"stock captain order and no duplicate clone");
        Check(offers.All(q=>!new[]{"unit_bt_helbrecht","unit_bt_grimaldus","unit_bt_castellan"}.Contains((string)Row(q,"Item1"))),
            "no private hero order in addition to native primary");
        var barracks=((IDictionary)Field("Data.RecruitLists","Specs"))[Barracks];
        var troopOffers=((IEnumerable)Row(barracks,"Item3")).Cast<object>().ToList();
        foreach(var (key,req,energy,seconds,upkeep,population,armour) in new[]{
            (Line,440,0,19,36,8,4),(Elite,520,30,24,45,8,5),("unit_bt_champion",500,40,28,40,5,6)}){
            var variant=Row(units[key],"Stats");
            Check(Convert.ToInt32(Row(variant,"<Population>k__BackingField"))==population&&
                Convert.ToInt32(Row(variant,"armor"))==armour&&
                Convert.ToInt32(Row(variant,"requisitionUpkeep"))==upkeep,"armour/pop/upkeep "+key);
            var quotes=offers.Concat(troopOffers).Where(x=>(string)Row(x,"Item1")==key)
                .Select(q=>Row(q,"Item3")).ToList();
            Check(quotes.Count==(key==Line?2:1),"production buildings "+key);
            foreach(var quote in quotes.Append(variant)){
                var prices=(IDictionary)Row(quote,"prices");
                var map=prices.Keys.Cast<object>().ToDictionary(k=>k.ToString(),k=>Convert.ToSingle(prices[k]));
                Check(map["Requisition"]==req&&map.GetValueOrDefault("Power")==energy&&
                    Convert.ToSingle(Row(quote,"buildTime"))==seconds,"published quote "+key);
            }
        }
        Console.WriteLine("Economy: Kit records confirm three troop stats and all four private production offers; Keep and Barracks 440/0/19s.");
        var officer=new[]{"helbrecht","grimaldus","castellan"};
        var template=new[]{"termcptuniq","chaplainuniq","terminator_stormbolter"};
        foreach(int tier in new[]{2,3}){
            for(int i=0;i<3;i++){
                string id="unit_bt_t"+tier+"_"+officer[i];
                var copy=units[id];
                Check((string)Row(copy,"Template")=="unit_spm_"+template[i]+"_default"&&
                    (string)Row(copy,"Pack")==source&&Row(copy,"Faction").ToString()=="SpaceMarine","private clone "+id);
                var quote=offers.Single(row=>(string)Row(row,"Item1")==id);
                Check((string)Row(quote,"Item2")=="unit_spm_infiltrat_boltcarbine_default","ordinary order "+id);
                var stats=Row(copy,"Stats");
                bool castellan=i==2;
                Check(Convert.ToInt32(Row(stats,"<Population>k__BackingField"))==6&&
                    (castellan?Convert.ToInt32(Row(stats,"squadSize"))==1&&Convert.ToInt32(Row(stats,"armor"))==8&&
                      Convert.ToInt32(Row(stats,"requisitionUpkeep"))==28:Row(stats,"squadSize")==null),"private seat population and squad size");
                foreach(var item in new[]{stats,Row(quote,"Item3")}){
                    var prices=(IDictionary)Row(item,"prices");
                    var actual=prices.Keys.Cast<object>().ToDictionary(k=>k.ToString(),k=>Convert.ToSingle(prices[k]));
                    Check(actual.Count==2&&actual["Requisition"]==(tier==2?500:850)&&actual["Power"]==(tier==2?45:100)&&
                        Convert.ToSingle(Row(item,"buildTime"))==(tier==2?28:40),"paired Kit prices "+id);
                }
            }
        }
        Console.WriteLine("Triad: Kit published core order before Keep, 6/6 clone and order price pairs, 6 population each (declarations only).");
    }
    private static readonly Dictionary<string,string[]> ExpectedOrders=new(StringComparer.Ordinal){
        [Keep]=new[]{Line,"unit_spm_termcptuniq_default","unit_bt_t2_helbrecht","unit_bt_t2_grimaldus","unit_bt_t2_castellan",
            "unit_bt_t3_helbrecht","unit_bt_t3_grimaldus","unit_bt_t3_castellan"},
        [Barracks]=new[]{Line,Elite,"unit_bt_champion","unit_spm_intercessor_boltrifle_default"},
        ["bdg_bt_armoury_s1"]=new[]{"unit_spm_outrider_standard_default","unit_bt_redemptor","unit_bt_gladiator","unit_bt_repulsor"},
        ["bdg_bt_sanctum_s1"]=new[]{"unit_spm_eradic_meltarifle_default","unit_bt_terminator"}
    };
    private void OpeningCheck(object key,string file)
    {
        VerifyCommissionDeclarations(file);
        var waves=(IDictionary)Field("Data.StartingUnits","Rosters");
        var bots=(IDictionary)Field("Core.AiProfiles","Profiles");
        var construction=((IEnumerable)Field("Data.ConstructionOptions","Queue")).Cast<object>();
        var stock=Enum.ToObject(key.GetType(),1);
        foreach(var faction in new[]{key,stock}){
            Check(!waves.Contains(faction)&&!bots.Contains(faction)&&
                !(bool)Call("Data.PointInfrastructure","IsDeclared",faction),"stock starting army, AI and points: "+faction);
            Check(!construction.Any(op=>Row(op,"Faction").Equals(faction)||(string)Row(op,"Pack")==file),
                "no BT construction options: "+faction);
        }
        var buildings=((IEnumerable)Field("Data.StructureClones","Clones")).Cast<object>()
            .Where(x=>(string)Row(x,"Pack")==file).ToArray();
        Check(buildings.Length==4&&buildings.All(x=>ExpectedOrders.ContainsKey((string)Row(x,"Id"))&&
            Convert.ToInt32(Row(x,"Faction"))==9),"four private structure catalogues retained on lobby slot 9");
        var units=(IDictionary)Field("Data.UnitClones","Clones");
        var expected=ExpectedOrders.Values.SelectMany(list=>list).Where(x=>x.StartsWith("unit_bt_",StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        var actual=units.Keys.Cast<string>().Where(id=>(string)Row(units[id],"Pack")==file).ToArray();
        Check(actual.Length==13&&expected.SetEquals(actual)&&actual.All(id=>Row(units[id],"Faction").ToString()=="SpaceMarine"),
            "13 local clones registered as SpaceMarine");
        var menus=(IDictionary)Field("Data.RecruitLists","Specs");
        var tech=(IDictionary)Field("Data.ResearchLists","Specs");
        foreach(var pair in ExpectedOrders){
            var spec=menus[pair.Key];
            var options=((IEnumerable)Row(spec,"Item3")).Cast<object>().Select(x=>(string)Row(x,"Item1")).ToArray();
            Check((string)Row(spec,"Item1")==file&&!(bool)Row(spec,"Item4")&&options.SequenceEqual(pair.Value),
                "full private roster, original visibility: "+pair.Key);
            if(pair.Key==Keep)continue;
            var research=tech[pair.Key];
            Check((string)Row(research,"Item1")==file&&(string)Row(research,"Item2")=="bdg_spm_hq_s1"&&
                ((string[])Row(research,"Item3")).Length==0,"empty private research: "+pair.Key);
        }
        Check(menus.Keys.Cast<string>().Count(k=>(string)Row(menus[k],"Item1")==file)==4&&
            tech.Keys.Cast<string>().Count(k=>(string)Row(tech[k],"Item1")==file)==3,"no stock recruit or research override");
        Console.WriteLine("Native declaration: 4 catalogues, 13 SpaceMarine clones, 18 offers; no Kit construction, starting wave, AI, point or research content.");
    }
}
