using System;
using System.Collections.Generic;

namespace BlackTemplars;

internal static partial class Roster
{
    internal const int Slot=9;
    internal const string Helbrecht=Triad.Marshal, Grimaldus=Triad.Chaplain,
        Castellan=Triad.Castellan, Crusaders="unit_bt_crusaders",
        Brethren="unit_bt_brethren", Champion="unit_bt_champion",
        Redemptor="unit_bt_redemptor",
        Gladiator="unit_bt_gladiator", Repulsor="unit_bt_repulsor",
        Terminators="unit_bt_terminator",
        Keep="bdg_bt_hq_s1", Barracks="bdg_bt_barracks_s1";
    internal static readonly string[] Officers={Helbrecht,Grimaldus,Castellan};
    internal static readonly string[] Leaders={Helbrecht};
    // Keep the native bike's spawn-triggered charge effect. Only the private
    // Armoury order and the verified local Templar combatant are modified.
    internal const string Intercessors="unit_spm_intercessor_boltrifle_default",
        Outriders="unit_spm_outrider_standard_default";
    internal static readonly string[] Forbidden={"unit_spm_infiltrat_boltcarbine_default","unit_spm_eliminator_boltsniper_default",
        "unit_spm_invictor_incendium_default","unit_spm_chflibruniq_default","unit_spm_asintercessor_chainswd_default","unit_spm_bladeguard_default"};
    internal static string Donor(string id)=>Triad.Canonical(id) switch{
        Helbrecht=>"unit_spm_termcptuniq_default",
        Grimaldus=>"unit_spm_chaplainuniq_default",
        Castellan=>"unit_spm_terminator_stormbolter_default",
        Crusaders=>"unit_spm_asintercessor_chainswd_default",
        Brethren or Champion=>"unit_spm_bladeguard_default",
        Redemptor=>"unit_spm_dreadnoughtrdm_onsgatling_default",
        Gladiator=>"unit_spm_gladiator_reaper_default",
        Repulsor=>"unit_spm_repulsorexec_plasmainci_default",
        Terminators=>"unit_spm_terminator_stormbolter_default",
        _=>""
    };
    internal static void WeaponProfile(string id,out float melee,out int ap,out float ranged)
    {
        (melee,ap,ranged)=Triad.Canonical(id) switch{
            Helbrecht=>(1.25f,1,1f),
            Castellan=>(1.45f,1,1f),
            Crusaders=>(0.95f,0,0.15f),
            Brethren=>(1.25f,2,0.10f),
            Champion=>(2.15f,3,0.05f),
            Outriders=>(1.15f,0,0.90f),
            Redemptor=>(1.20f,0,0.85f),
            Terminators=>(1.18f,1,0.88f),
            Gladiator or Repulsor=>(1f,0,0.88f),
            _=>(1f,0,1f)
        };
    }
    internal static bool IsArmorRefit(string? id)=>id is Gladiator or Repulsor;
    internal static bool IsVowEligible(string? id)=>id is Crusaders or Brethren or Champion or Intercessors or Redemptor or Terminators || Triad.Primary(id) || Triad.Find(id)!=null;
    internal static float SidegradeSpeed(string? id)=>id switch{ Outriders=>1.05f, Redemptor=>1.08f, _=>1f };

    // Use donor base counts, not the proportional clone's already rounded amounts.
    internal static int[] Formation(string id,string[] models,int[] source)
    {
        int size=id switch{Crusaders=>8,Brethren=>4,Champion or Castellan=>1,_=>0};
        if(size==0||models.Length!=source.Length||models.Length is <1 or >16)
            throw new ArgumentException("Unknown formation.");
        int leader=-1,regular=-1,single=-1,singles=0;
        for(int i=0;i<models.Length;i++){
            if(string.IsNullOrWhiteSpace(models[i]) || source[i] is <0 or >32)
                throw new ArgumentException("Invalid infantry row.");
            var key=models[i].ToLowerInvariant();
            if(key.Contains("serg")||key.Contains("sgt")||key.Contains("srgt")||key.Contains("champion")){
                if(leader>=0)throw new ArgumentException("Ambiguous sergeant rows.");
                leader=i;
            }
            if(source[i]==1){single=i;singles++;}
        }
        if(leader<0 && singles==1)leader=single;
        if(id==Castellan && (leader<0||models[leader]!="spm_terminatorsgt_stormbolter"||source[leader]!=1))
            throw new ArgumentException("Terminator sergeant missing.");
        for(int i=0;i<models.Length;i++)
            if(i!=leader && source[i]>0 && (regular<0||source[i]>source[regular]))regular=i;
        if(leader<0 && regular<0)throw new ArgumentException("Empty donor.");
        if(leader<0 && models.Length>1 && id==Champion)throw new ArgumentException("Unidentified champion model.");
        var result=new int[models.Length];
        if(leader>=0)result[leader]=regular<0?size:1;
        if(regular>=0)result[regular]=leader<0?size:size-1;
        return result;
    }
    internal static readonly Dictionary<string,string> ChineseText=new(StringComparer.Ordinal){
        ["faction_9_name"]="黑色圣堂",
        [Keep+"_name"]="远征堡垒",
        [Keep+"_role"]="总部",
        [Keep+"_description"]="大元帅领军。兵营和军械库完工后可招第二位。第二位出过场且建成英杰圣所，即可招第三位。",
        [Barracks+"_name"]="远征兵营",
        [Barracks+"_role"]="步兵生产",
        [Barracks+"_description"]="招募十字军小队和仲裁者。军械库建成后，可在此招募剑卫小队和帝皇冠军。",
        ["bdg_bt_armoury_s1_name"]="远征军械库",
        ["bdg_bt_armoury_s1_role"]="载具生产",
        ["bdg_bt_armoury_s1_description"]="训练先锋骑手，生产救赎者无畏、角斗士和反重力行刑者。解锁兵营精锐与第二位指挥官。",
        ["bdg_bt_sanctum_s1_name"]="英杰圣所",
        ["bdg_bt_sanctum_s1_role"]="重装步兵",
        ["bdg_bt_sanctum_s1_description"]="招募根除者与剑卫终结者。第二位指挥官曾出场后，解锁总部的第三位指挥官。",
        ["bdg_bt_chapterhouse_s1_name"]="战团礼拜堂",
        ["bdg_bt_chapterhouse_s1_role"]="战团研究",
        ["bdg_bt_chapterhouse_s1_description"]="研究全军强化、预备队和再部署技术。",
        ["bdg_bt_redeployment_s1_name"]="雷鹰中继站",
        ["bdg_bt_redeployment_s1_role"]="再部署",
        ["bdg_bt_redeployment_s1_description"]="为前线部队提供返回预备队和再部署的中继点。",
        ["bdg_bt_turret_s1_name"]="防御炮塔",
        ["bdg_bt_turret_s1_role"]="据点防御",
        ["bdg_bt_turret_s1_description"]="自动射击进入射程的敌军，守卫要道和资源点。",
        ["bdg_bt_tower_s1_name"]="重型防御炮塔",
        ["bdg_bt_tower_s1_role"]="重型防御",
        ["bdg_bt_tower_s1_description"]="需建成远征军械库。为阵地提供重火力支援。",
        [Redemptor+"_name"]="远征救赎者无畏",
        [Redemptor+"_role"]="近战突击机甲",
        [Redemptor+"_description"]="近战 +20%，远程 -15%，基础移速 +8%。受誓言影响，不享受光环或集火。",
        [Gladiator+"_name"]="圣堂角斗士（热熔改装）",
        [Gladiator+"_role"]="近距反甲",
        [Gladiator+"_description"]="锁定 18 格以内的敌方载具或重步兵时，远程伤害 +18%、穿甲 +1；其他情况远伤 -12%。无誓言与光环。",
        [Repulsor+"_name"]="圣堂反重力行刑者（热熔改装）",
        [Repulsor+"_role"]="重型坦克",
        [Repulsor+"_description"]="锁定 18 格以内的敌方载具或重步兵时，远程伤害 +18%、穿甲 +1；其他情况远伤 -12%。无誓言与光环。",
        [Terminators+"_name"]="剑卫终结者",
        [Terminators+"_role"]="重装破阵步兵",
        [Terminators+"_description"]="近战 +18%、穿甲 +1，远程 -12%，抗踉跄和击倒 +10 个百分点。受誓言与光环影响。",
        [Helbrecht+"_name"]="大元帅海尔布雷希特",
        [Helbrecht+"_role"]="战团大元帅",
        [Helbrecht+"_description"]="近伤 +25%，穿甲 +1。发动战吼后，附近近战步兵额外获得 8% 近战攻速，持续 8 秒。",
        [Grimaldus+"_name"]="牧师格里马尔杜斯",
        [Grimaldus+"_role"]="隐修堂长",
        [Grimaldus+"_description"]="赫尔斯瑞奇英雄，以狂热祷文强化周边部队的续战、减伤与抗压制能力。",
        [Castellan+"_name"]="堡主",
        [Castellan+"_role"]="终结者副官",
        [Castellan+"_description"]="单人终结者，配备动力拳和风暴爆弹枪。提升追击速度，标记目标协助集火。",
        [Crusaders+"_name"]="十字军小队",
        [Crusaders+"_role"]="近战锋线",
        [Crusaders+"_description"]="狂热的近战主力小队，挥舞链锯剑冲阵缠斗并压制敌方阵地。",
        [Brethren+"_name"]="剑卫小队",
        [Brethren+"_role"]="精锐破甲近战",
        [Brethren+"_description"]="元帅直属的精锐老兵兄弟会，以高穿甲动力武器撕裂敌方重甲防线。",
        [Champion+"_name"]="帝皇冠军",
        [Champion+"_role"]="决斗者·限一",
        [Champion+"_description"]="受神启选中的孤狼战士，持黑剑定点斩首敌方指挥官与高危单体。"
    };
    static Roster(){
        foreach(var seat in Triad.All){
            ChineseText[seat.Id+"_name"]=ChineseText[seat.Officer+"_name"]+"（"+seat.Rank+"）";
            ChineseText[seat.Id+"_role"]=seat.Tier==2?"第二指挥官":"第三指挥官";
            string gate=seat.Tier==2?"兵营、军械库。首次出场锁定人选。":"兵营、军械库、圣所齐备，第二位曾出场。";
            if(seat.Officer==Castellan)gate=seat.Tier==2?"单人终结者。需兵营、军械库。":"单人终结者。三类军建齐备，第二位曾出场。";
            ChineseText[seat.Id+"_description"]=gate+$"{seat.Req} 征用、{seat.Power} 电力、{seat.Seconds} 秒、6 人口。";
        }
    }
    internal static string Title(string id,bool chinese)=>chinese?ChineseText[id+"_name"]:
        Triad.Find(id) is {} seat?Title(seat.Officer,false)+" ("+seat.Rank+")":id switch{
        Helbrecht=>"High Marshal Helbrecht",Grimaldus=>"Chaplain Grimaldus",Castellan=>"Castellan",
        Crusaders=>"Crusader Squad",Brethren=>"Sword Brethren",Champion=>"The Emperor's Champion",
        Redemptor=>"Crusade Redemptor",
        Gladiator=>"Templar Gladiator",Repulsor=>"Templar Repulsor Executioner",
        Terminators=>"Sword Brethren Terminators",
        _=>throw new ArgumentException("Unexpected unit.")
    };
    internal static int Index(string? title)
    {
        if(string.IsNullOrEmpty(title))return -1;
        for(int i=0;i<Officers.Length;i++){
            var id=Officers[i];
            if(title==id||title==id+"_name"||title==Title(id,false)||title==Title(id,true))return i;
        }
        return -1;
    }
}
