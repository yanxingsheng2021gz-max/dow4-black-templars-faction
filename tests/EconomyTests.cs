using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace BlackTemplars;

// Verify the two economic layers separately. The Kit reads the clone first,
// then applies a production order's own price/time, if supplied.
public static class EconomyTests
{
    private readonly record struct Price(int Req,int Power,int Seconds);
    private readonly record struct Unit(Price Cost,int Population,int Armour,int Upkeep,int Members);
    private static readonly Dictionary<string,Unit> Infantry=new(){
        [Roster.Crusaders]=new(new(440,0,19),8,4,36,8),
        [Roster.Brethren]=new(new(520,30,24),8,5,45,4),
        [Roster.Champion]=new(new(500,40,28),5,6,40,1)
    };
    private static readonly Dictionary<string,Unit> Sidegrades=new(){
        [Roster.Redemptor]=new(new(565,65,30),12,8,50,0),
        [Roster.Gladiator]=new(new(630,70,30),12,9,50,0),
        [Roster.Repulsor]=new(new(735,90,45),15,10,82,0),
        [Roster.Terminators]=new(new(585,40,30),8,8,46,0)
    };
    // The Castellan overrides Terminator upkeep; other officers inherit it.
    private static int Upkeep(string id)=>id==Triad.Castellan?28:40;
    private static void Require(bool ok,string why){
        if(!ok)throw new InvalidDataException(why);
    }
    private static string Id(JsonObject row)=>row["unit"]!.GetValue<string>();
    private static Price ReadPrice(JsonObject row){
        var cost=row["cost"]?.AsObject();
        Require(cost?.Count==2&&cost.ContainsKey("Requisition")&&cost.ContainsKey("Power")&&
            row["buildTime"]!=null,"Both resources and a duration must be explicit: "+Id(row));
        return new(cost!["Requisition"]!.GetValue<int>(),cost["Power"]!.GetValue<int>(),row["buildTime"]!.GetValue<int>());
    }
    private static Price Seat(Commission c)=>c.Tier==2?new(500,45,28):new(850,100,40);
    private static Price Expected(string id)=>Triad.Find(id) is {} c?Seat(c):Sidegrades.TryGetValue(id,out var sg)?sg.Cost:Infantry[id].Cost;
    private static void CheckRow(JsonObject row,bool clone)
    {
        string id=Id(row);
        if(clone)Require(row["faction"]?.GetValue<string>()=="SpaceMarine" &&
            row["template"]?.GetValue<string>()==Roster.Donor(id),"Wrong combat faction or donor: "+id);
        if(id==Roster.Outriders){
            Require(!clone&&row.Count==4&&row["template"]?.GetValue<string>()==id&&
                ReadPrice(row)==new Price(415,15,18),"Only a private Outrider order may override the stock price/time");
            return;
        }
        if(id.StartsWith("unit_spm_",StringComparison.Ordinal)){
            Require(!clone&&row.Count==2&&row["template"]!.GetValue<string>()==id,"Stock order override: "+id);
            Roster.WeaponProfile(id,out var damage,out int penetration,out var ranged);
            Require(damage==1&&penetration==0&&ranged==1,"Stock profile changed: "+id);
            return;
        }
        Require(!Triad.Primary(id),"Lobby hero must not be a recruit: "+id);
        Require(ReadPrice(row)==Expected(id),"Wrong order or clone price: "+id);
        if(!clone){
            Require(row.Count==4&&row["template"]!=null,"Unexpected order fields: "+id);
            return;
        }
        if(Triad.Find(id) is {} seat){
            string template=row["template"]!.GetValue<string>();
            Require(row["population"]!.GetValue<int>()==6&&template==Roster.Donor(seat.Officer),
                "Unexpected private commander stats: "+id);
            if(seat.Officer==Triad.Castellan){
                Require(row.Count==10&&template=="unit_spm_terminator_stormbolter_default"&&
                    row["squadSize"]?.GetValue<int>()==1&&row["armor"]?.GetValue<int>()==8&&
                    row["requisitionUpkeep"]?.GetValue<int>()==28,"Castellan must be an independent Terminator sergeant: "+id);
            }else Require(row.Count==7&&row["squadSize"]==null&&row["armor"]==null&&row["requisitionUpkeep"]==null,
                "Other officers must keep native stats: "+id);
        }else if(Sidegrades.TryGetValue(id,out var sg)){
            Require(row.Count==9&&row["squadSize"]==null&&row["template"]!.GetValue<string>()==Roster.Donor(id)&&
                row["population"]!.GetValue<int>()==sg.Population&&row["armor"]!.GetValue<int>()==sg.Armour&&
                row["requisitionUpkeep"]!.GetValue<int>()==sg.Upkeep,"Wrong sidegrade economy: "+id);
        }else{
            var expected=Infantry[id];
            Require(row.Count==10&&row["squadSize"]!.GetValue<int>()==expected.Members&&
                row["population"]!.GetValue<int>()==expected.Population&&row["armor"]!.GetValue<int>()==expected.Armour&&
                row["requisitionUpkeep"]!.GetValue<int>()==expected.Upkeep,"Wrong infantry economy: "+id);
        }
    }
    private static int Rejections(JsonObject original,bool clone)
    {
        int cases=0;
        void Reject(Action<JsonObject> change){
            var altered=original.DeepClone().AsObject();
            change(altered);
            try{CheckRow(altered,clone);}catch(InvalidDataException){cases++;return;}
            throw new InvalidDataException("Unexpectedly accepted altered "+Id(original));
        }
        if(original["cost"]!=null){
            Reject(r=>r["cost"]!["Requisition"]=0);
            Reject(r=>r["cost"]!["Power"]=-1);
            Reject(r=>r["cost"]!.AsObject().Remove("Power"));
            Reject(r=>r["buildTime"]=0);
            Reject(r=>r.Remove("buildTime"));
            if(Id(original)==Roster.Outriders){
                Reject(r=>r["template"]="unit_spm_other");
                Reject(r=>r["requisitionUpkeep"]=34);
                Reject(r=>r["population"]=1);
                Reject(r=>r["armor"]=9);
            }
            if(clone){
                Reject(r=>r["faction"]="blacktemplars");
                Reject(r=>r["template"]="unit_spm_other");
                Reject(r=>r["population"]=0);
                Reject(r=>r["requisitionUpkeep"]=0);
                Reject(r=>r["armor"]=99);
                if(Triad.Find(Id(original))?.Officer==Triad.Castellan){
                    Reject(r=>r["template"]="unit_spm_phoboscptuniq_default");
                    Reject(r=>r["squadSize"]=5);
                    Reject(r=>r.Remove("squadSize"));
                    Reject(r=>r["healthMultiplier"]=3);
                    Reject(r=>r["requisitionUpkeep"]=46);
                }
            }
        }else{
            Reject(r=>r["cost"]=new JsonObject{{"Requisition",1},{"Power",0}});
            Reject(r=>r["buildTime"]=1);
            if(!Triad.Primary(Id(original)))Reject(r=>r["template"]="unit_spm_other");
        }
        return cases;
    }
    private static void PathFor(string primary,Commission second,Commission third,Dictionary<string,JsonObject> roster)
    {
        int Empty(string id)=>0;
        int military=Triad.Core("bdg_spm_production1_s1")|Triad.Core("bdg_spm_production2_s2");
        int late=military|Triad.Core("bdg_spm_production3_s1");
        int early=Triad.Core("bdg_spm_production1_s1")|Triad.Core("bdg_spm_researchcenter_s1");
        bool Can(Commission? history,Commission order,int tech)=>Triad.CanBuy(primary,history,order,tech,Empty,Empty);
        Require(!Can(null,second,early)&&Can(null,second,military),"Research building bypass");
        Require(!Can(null,second,early|Triad.Core("bdg_spm_production1_s2")) &&
            Triad.Core(Roster.Barracks)==0,"Duplicate barracks or private roster bypass");
        Require(!Can(null,third,late)&&!Can(second,third,military)&&Can(second,third,late),"III progression");
        Require(Can(second,second,military)&&!Can(second,second,early),"Rehire and rebuild");
        Require(!Can(second,Triad.All.Single(c=>c.Officer==third.Officer&&c.Tier==2),late),"Seat price downgrade");
        var core=new[]{second.Id,Roster.Brethren,Roster.Champion}.Select(id=>roster[id]).ToArray();
        var quotes=core.Select(ReadPrice).ToArray();
        int req=quotes.Sum(p=>p.Req),power=quotes.Sum(p=>p.Power),seconds=quotes.Sum(p=>p.Seconds);
        int pop=core.Sum(r=>r["population"]!.GetValue<int>());
        int upkeep=Upkeep(second.Officer)+core.Skip(1).Sum(r=>r["requisitionUpkeep"]!.GetValue<int>());
        Require((req,power,seconds,pop)==(1520,115,80,19)&&upkeep==(second.Officer==Triad.Castellan?113:125),"T2 bill");
        int barracks=quotes[1].Seconds+quotes[2].Seconds;
        Require(Math.Max(quotes[0].Seconds,barracks)==52&&quotes.Max(p=>p.Seconds)==28,"Parallel queues");
        var last=ReadPrice(roster[third.Id]);
        Require((req+last.Req,power+last.Power,seconds+last.Seconds,pop+6)==(2370,215,120,25),"Full bill");
        Require(Math.Max(barracks,quotes[0].Seconds+last.Seconds)==68,"Two officers share the Keep");
        Require(upkeep+Upkeep(primary)+Upkeep(third.Officer)+roster[Roster.Crusaders]["requisitionUpkeep"]!.GetValue<int>()==229,
            "Full upkeep including the opening pair");
    }
    public static string Run(string pack)
    {
        const string sergeant="spm_terminatorsgt_stormbolter",trooper="spm_terminator_stormbolter";
        Require(Roster.Formation(Roster.Castellan,new[]{trooper,sergeant},new[]{4,1}).SequenceEqual(new[]{0,1}) &&
            Roster.Formation(Roster.Castellan,new[]{sergeant,trooper},new[]{1,4}).SequenceEqual(new[]{1,0}),
            "Castellan must select the actual sergeant regardless of donor row order");
        foreach(var wrong in new[]{trooper,"spm_phoboscptuniq_default","other_sgt",sergeant}){
            bool rejectedMember=false;
            try{Roster.Formation(Roster.Castellan,new[]{trooper,wrong},new[]{4,wrong==sergeant?2:1});}
            catch(ArgumentException){rejectedMember=true;}
            Require(rejectedMember,"Missing/duplicate Terminator sergeant accepted: "+wrong);
        }
        Require(CombatRules.CastellanLimit(700,700,1,false)==2800&&
            CombatRules.CastellanLimit(600,600,1,false)==0&&CombatRules.CastellanLimit(700,699,1,false)==0&&
            CombatRules.CastellanLimit(700,700,5,false)==0&&CombatRules.CastellanLimit(700,700,1,true)==0,
            "Castellan 700 x4 runtime limit must reject troopers, squads, modified and attached units");
        var ops=JsonNode.Parse(File.ReadAllBytes(pack))!["ops"]!.AsArray().Select(o=>o!.AsObject()).ToArray();
        JsonObject[] Of(string kind)=>ops.Where(o=>o["op"]!.GetValue<string>()==kind).ToArray();
        var clones=Of("cloneUnit").ToDictionary(Id);
        var orders=Of("setRecruits").SelectMany(o=>o["recruits"]!.AsArray()).Select(n=>n!.AsObject()).ToArray();
        var faction=Of("addFaction").Single();
        Require(faction["heroes"]!.AsArray().Single()!.GetValue<string>()==Triad.Marshal &&
            faction["baseFaction"]!.GetValue<string>()=="SpaceMarine" && faction["value"]!.GetValue<int>()==9,"Wrong fixed starter");
        Require(clones.Count==13&&orders.Length==18&&orders.Count(o=>Id(o).StartsWith("unit_spm_",StringComparison.Ordinal))==4,
            "Unexpected order counts");
        var hq=Of("setRecruits").Single(x=>x["structure"]!.GetValue<string>()==Roster.Keep);
        var native=Roster.Donor(Triad.Marshal);
        Require(hq["donor"]!.GetValue<string>()==Triad.NativeKeep &&
            hq["recruits"]!.AsArray().Select(x=>Id(x!.AsObject())).SequenceEqual(
                new[]{Roster.Crusaders,native}.Concat(Triad.All.Select(x=>x.Id))) &&
            orders.Count(o=>Id(o)==native)==1 && !orders.Any(o=>Triad.Primary(Id(o))),"HQ order identities");
        var arm=Of("setRecruits").Single(x=>x["structure"]!.GetValue<string>()=="bdg_bt_armoury_s1");
        Require(orders.Count(o=>Id(o)==Roster.Outriders)==1&&
            arm["recruits"]!.AsArray().Any(o=>Id(o!.AsObject())==Roster.Outriders),"Missing private Outrider order");
        Require(Of("aiProfile").Length==0 && Of("startingUnits").Length==0 && Of("addConstructionOption").Length==0 &&
            !ops.Any(o=>o["unit"]?.GetValue<string>() is Roster.Outriders or "unit_bt_outrider"),
            "Outrider must keep its stock identity and spawn trigger");
        int rejected=0;
        foreach(var item in clones.Values){CheckRow(item,true);rejected+=Rejections(item,true);}
        foreach(var row in orders){CheckRow(row,false);rejected+=Rejections(row,false);}
        foreach(string key in clones.Keys)
            Require(orders.Count(o=>Id(o)==key)==(key==Roster.Crusaders?2:1),"Missing or duplicated quote "+key);
        var labels=Of("setText").SelectMany(op=>op["texts"]!.AsObject())
            .ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal);
        Require(!labels.Keys.Concat(Roster.ChineseText.Keys).Any(k=>
            k.StartsWith(Roster.Outriders,StringComparison.OrdinalIgnoreCase)||k.StartsWith("unit_bt_outrider",StringComparison.OrdinalIgnoreCase)),
            "Do not replace stock Outrider text or keep orphan aliases");
        foreach(string id in Sidegrades.Keys){
            Require(Roster.Title(id,false)==labels[id+"_name"]!.GetValue<string>()&&
                Roster.Title(id,true).Length>0,"sidegrade title "+id);
            if(!Roster.IsArmorRefit(id))continue;
            string zh=Roster.ChineseText[id+"_description"],en=labels[id+"_description"]!.GetValue<string>();
            Require(zh.Contains("18 格")&&en.Contains("within 18")&&
                zh.Contains("+18%")&&en.Contains("+18%")&&!en.Contains("28%"),"tank text "+id);
        }
        foreach(var c in Triad.All){
            Require(new Price(c.Req,c.Power,c.Seconds)==Seat(c),"Code and quote differ "+c.Id);
            string key=c.Id+"_description";
            Require(Roster.ChineseText[key].Contains($"{c.Req} 征用、{c.Power} 电力、{c.Seconds} 秒、6 人口")&&
                labels[key]!.GetValue<string>().Contains($"{c.Req} requisition, {c.Power} power, {c.Seconds}s, 6 population"),
                "Stale bilingual price "+c.Id);
        }
        int paths=0,fixedPaths=0;
        foreach(string lead in Roster.Officers)
            foreach(var next in Triad.All.Where(x=>x.Tier==2&&x.Officer!=lead)){
                var last=Triad.All.Single(x=>x.Tier==3&&x.Officer!=lead&&x.Officer!=next.Officer);
                PathFor(lead,next,last,clones);
                if(lead==Triad.Marshal)fixedPaths++;
                paths++;
            }
        Require(paths==6&&fixedPaths==2 && !Triad.All.Any(x=>x.Officer==Triad.Marshal&&Triad.AllowedRole(Triad.Marshal,x)),
            "Fixed primary must not be a paid second or third");
        return $"PASS economy: 13 clones, 18 orders including the native Outrider at 415/15/18s, 6 bilingual quotes, {fixedPaths} playable routes ({paths} rule permutations), {rejected} rejected mutations. "+
            "Castellan: one Terminator sergeant, 700 x 4 runtime limit, armour 8, population 6, upkeep 28. "+
            "T2 1520/115, 19 pop, 113 or 125 upkeep, 80s queue work / 52s in parallel. With III 2370/215, 25 pop, 120s work / 68s in parallel; full force upkeep 229 with opening pair.";
    }
}
