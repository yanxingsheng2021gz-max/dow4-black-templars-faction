using System;

namespace BlackTemplars;

// One native hero plus two paid seats. Each offer has its own immutable production
// price. Conditions select the seat; the engine owns charging and cancellation.
internal sealed record Commission(string Id,string Officer,int Tier)
{
    public int Req=>Tier==2?500:850;
    public int Power=>Tier==2?45:100;
    public int Seconds=>Tier==2?28:40;
    public string Rank=>Tier==2?"II":"III";
}

internal static class Triad
{
    internal const string Marshal="unit_bt_helbrecht", Chaplain="unit_bt_grimaldus", Castellan="unit_bt_castellan";
    // The private tables supply orders, but combat uses the stock buildings.
    // Replacing a production building on upgrade must not change its tier bit.
    internal const string NativeKeep="bdg_spm_hq_s1";
    internal static readonly string[] Cores={"bdg_spm_production1_s1","bdg_spm_production2_s1","bdg_spm_production3_s1"};
    internal static readonly string[] Advanced={"bdg_spm_production1_s2","bdg_spm_production2_s2","bdg_spm_production3_s2"};
    internal static readonly Commission[] All={
        new("unit_bt_t2_helbrecht",Marshal,2),new("unit_bt_t2_grimaldus",Chaplain,2),new("unit_bt_t2_castellan",Castellan,2),
        new("unit_bt_t3_helbrecht",Marshal,3),new("unit_bt_t3_grimaldus",Chaplain,3),new("unit_bt_t3_castellan",Castellan,3)
    };
    internal static bool Primary(string? key)=>key is Marshal or Chaplain or Castellan;
    internal static Commission? Find(string? id)
    {
        if(id==null||!id.StartsWith("unit_bt_t",StringComparison.Ordinal))return null;
        foreach(var option in All)if(option.Id==id)return option;
        return null;
    }
    internal static string Canonical(string key)=>Find(key)?.Officer??key;
    internal static bool AllowedRole(string starter,Commission row)=>Primary(starter)&&starter!=row.Officer;
    internal static bool IsOfficer(string id,string starter,bool hero)
    {
        if(!Primary(starter))return false;
        if(hero)return id==starter;
        return Find(id) is {} row && row.Officer!=starter;
    }
    internal static int Count(int bits)=>System.Numerics.BitOperations.PopCount((uint)bits&7);
    internal static int Core(string? id){
        for(int i=0;i<Cores.Length;i++)if(id==Cores[i]||id==Advanced[i])return 1<<i;
        return 0;
    }
    internal static bool Tech(int tier,int buildings)=>tier switch {
        2=>(buildings&3)==3,3=>(buildings&7)==7,_=>false
    };
    // The first actual II deployment assigns both seats for this skirmish.
    // Death releases occupancy, not the owner's price or unlock history.
    internal static bool Assigned(string primary,Commission? second,Commission row){
        if(!AllowedRole(primary,row))return false;
        if(second==null)return row.Tier==2;
        return second.Tier==2 && AllowedRole(primary,second) &&
            (row.Tier==2?row==second:row.Tier==3&&row.Officer!=second.Officer);
    }
    internal static bool Conflicts(Commission candidate,Commission existing)=>
        candidate.Officer==existing.Officer||candidate.Tier==existing.Tier;
    internal static bool CanBuy(string primary,Commission? second,Commission row,int buildings,
        Func<string,int> alive,Func<string,int> queued)
    {
        if(!Assigned(primary,second,row)||!Tech(row.Tier,buildings))return false;
        foreach(var e in All){
            int f=alive(e.Id),q=queued(e.Id);
            if(f is <0 or >1 || q is <0 or >1 || f+q>1)return false;
            if(f+q>0 && (!Assigned(primary,second,e)||Conflicts(row,e)))return false;
        }
        return alive(row.Officer)==0&&queued(row.Officer)==0;
    }
}
