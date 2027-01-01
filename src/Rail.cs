using System;
namespace BlackTemplars;
internal readonly record struct Rail(float Left,float Bottom,float Scale)
{
    internal const int Cell=82,Height=70,Width=Cell*4,TipWidth=478,TipHeight=155;
    internal static Rail Locate(int w,int h)
    {
        if(w<800||h<480)return default;
        float scale=Math.Clamp(Math.Min(w/2350f,h/1320f),.68f,3.5f);
        return new(MathF.Round(w-(Width+449)*scale),MathF.Round(242*scale),scale);
    }
    internal int Hit(float x,float y)
    {
        if(Scale<=0 || !float.IsFinite(x+y))return -1;
        float dx=(x-Left)/Scale,dy=(y-Bottom)/Scale;
        if(dx<0||dx>=Width||dy<3||dy>Height-3||dx%Cell<2||dx%Cell>Cell-2)return -1;
        return (int)(dx/Cell);
    }
    internal bool Intersects(float x,float y,float right,float top,bool tip)
    {
        float end=Left+Width*Scale;
        return tip?end-TipWidth*Scale<right && x<end && Bottom+Height*Scale<top && y<Bottom+(Height+TipHeight+6)*Scale:
            Left<right && x<end && Bottom<top && y<Bottom+Height*Scale;
    }
}
internal static class Captions
{
    internal static readonly string[] English={"Abhor the Witch, Destroy the Witch","Accept Any Challenge, No Matter the Odds",
        "Uphold the Honour of the Emperor","Suffer Not the Unclean to Live"};
    internal static readonly string[] Chinese={"憎恶巫师，毁灭巫师","不惜一切代价接受任何挑战","维护帝皇之荣","绝不容忍异端存活"};
    internal static readonly string[] En={"Abhor","Challenge","Honour","Purge"};
    internal static readonly string[] Zh={"憎巫","挑战","荣誉","净化"};
    internal static readonly string[] DetailEn={
        "Vows: Keep, Barracks, Redemptor and Terminators. Outriders receive auras only. No Librarians.",
        "Major melee damage, attack speed, and charge speed boost; slightly reduced ranged damage.",
        "Increased damage reduction and suppression resistance for advancing under heavy fire.",
        "Higher melee armour penetration and bonus damage against heavy infantry and vehicles."};
    internal static readonly string[] DetailZh={
        "禁智库。誓言强化总部、兵营、救赎者无畏和剑卫终结者。先锋骑手只受光环影响。",
        "大幅提升近战伤害、攻速与冲锋移速；代价是远程火力略微下降。",
        "降低承伤、抵抗踉跄与击倒，适合顶着重火力稳步推进。",
        "显著提高近战穿甲及对重甲、载具伤害，专攻后期硬目标。"};
    internal static readonly string[] StatsEn={
        "Psyker shock immunity. Area damage taken -15%. Melee vs. heroes +15% (+25% for the Champion).",
        "Melee +20%, melee rate +15%, charge speed +12%, ranged -8%.",
        "Damage taken -15%. Ignore 50% of stumbles and knockdowns.",
        "Melee penetration +2. Melee vs. heavy infantry and vehicles +20%."};
    internal static readonly string[] StatsZh={
        "免疫灵能电击，范围承伤 -15%。对英雄近战伤害 +15%，帝皇冠军为 +25%。",
        "近伤 +20%，近战攻速 +15%，冲锋移速 +12%，远伤 -8%。",
        "承伤 -15%，50% 概率抵抗踉跄和击倒。",
        "近战穿甲 +2，对重步兵与载具近伤 +20%。"};
}
