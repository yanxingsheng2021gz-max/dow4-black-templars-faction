using HarmonyLib;
namespace BlackTemplars;
#if !HOST
internal static class Admission { public static bool Registered=>true; }
internal static class Plugin
{
    public static void Info(string s){}
    public static void Warn(string s){}
    public static bool Chinese=>false;
    public static bool OurPack=>false;
    public static System.Reflection.Assembly Kit=>null!;
}
internal static class Session
{
    public static bool Active=>false;
    public static bool WrathActive=>false;
    public static bool WarCryActive=>false;
    public static int Slot=>0;
    public static string Hero=>"";
    public static string OfficerFor(KingArt.BattleLib.Config.BattleSetup? setup)=>"";
    public static KingArt.BattleLib.Battle? Battle=>null;
}
#endif
#if !ROSTER
internal static class Roster
{
    internal const string Helbrecht="unit_bt_helbrecht",Grimaldus="unit_bt_grimaldus",Castellan="unit_bt_castellan",Crusaders="unit_bt_crusaders",Brethren="unit_bt_brethren",Champion="unit_bt_champion",Outriders="unit_spm_outrider_standard_default",Redemptor="unit_bt_redemptor",Gladiator="unit_bt_gladiator",Repulsor="unit_bt_repulsor",Terminators="unit_bt_terminator",Keep="bdg_bt_hq_s1",Barracks="bdg_bt_barracks_s1",Barracks2="bdg_bt_barracks_s2";
    public const int Slot=9;
    public static int Index(string? title)=>-1;
    public static string Donor(string id)=>id switch{
        Helbrecht=>"unit_spm_termcptuniq_default",Grimaldus=>"unit_spm_chaplainuniq_default",
        Castellan=>"unit_spm_terminator_stormbolter_default",_=>""
    };
    public const string Intercessors="unit_spm_intercessor_boltrifle_default";
    public static readonly string[] Forbidden=System.Array.Empty<string>();
    public static readonly string[] Officers={Helbrecht,Grimaldus,Castellan};
    public static readonly string[] Leaders={Helbrecht};
    public static readonly System.Collections.Generic.Dictionary<string,string> ChineseText=new();
    public static bool Ready=>true;
    public static void FilterKeep(System.Collections.Generic.List<KingArt.Data.UnitBuildOptionData> options){}
    public static void WeaponProfile(string id,out float melee,out int ap,out float ranged){melee=ranged=1;ap=0;}
    public static bool IsArmorRefit(string? id)=>id is Gladiator or Repulsor;
    public static bool IsVowEligible(string? id)=>id is Crusaders or Brethren or Champion or Intercessors or Redemptor or Terminators || Triad.Primary(id) || Triad.Find(id)!=null;
    public static float SidegradeSpeed(string? id)=>id switch{ Outriders=>1.05f, Redemptor=>1.08f, _=>1f };
    public static void Install(Harmony h){}
    public static void Tick(){}
    public static void Stop(){}
}
#endif
#if HOST
internal static class CombatRules{public const float WrathRadius=24f;}
internal static class Commissions
{
    public static void Reset(){}
    public static void Forget(KingArt.BattleLib.Battle b){}
    public static void Observe(KingArt.BattleLib.Battle b){}
    public static bool CanOrder(KingArt.BattleLib.Battle b,KingArt.BattleLib.Factions.BattleSlotId slot,int hq,Commission c)=>false;
}
internal static class RosterAbilityAudit
{
    public static void Reset(){}
    public static void Observe(KingArt.BattleLib.Battle b,int slot,int hz,int tick){}
}
internal static class Combat
{
    public static int MarkedTarget=>0;
    public static void Install(Harmony h){}
    public static void Tick(int v){}
    public static void Reset(){}
}
#endif
#if COMBAT
internal static class ChapterTech
{
    public static bool Advance=>false;
    public static bool Discipline=>false;
}
#endif
