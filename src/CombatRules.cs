using System;

namespace BlackTemplars;

[Flags]
internal enum OfficerAura { None=0, Marshal=1, Chaplain=2, Castellan=4 }

// All percentages are expressed as factors here. Penetration and resistance
// points are additive. Nothing in this file knows about shared game data.
internal readonly record struct CombatRules(
    float Melee, float Ranged, float Rate, float Speed, float Incoming,
    int Resist, int Pierce, float Heavy, float Hero, bool Healing)
{
    internal const float AreaTaken = .85f;
    internal const float Radius = 22f;
    internal const float WrathRadius=24f, WrathSpeed=1.15f;
    internal const float AdvanceSpeed=1.05f,DisciplineTaken=.94f,WarCryRate=1.08f;
    internal const int WrathPierce=2;
    internal static float WrathMelee(int vow)=>vow==1?1.35f:1.25f;
    internal static bool InWrathRange(float dx,float dy)=>dx*dx+dy*dy<=WrathRadius*WrathRadius;
    internal const float Focus = 1.12f;
    internal const float AttackLimit=1.45f, DuelLimit=1.75f, PursuitLimit=1.20f;
    internal const float IncomingFloor=.78f;
    internal const int ResistLimit=70;
    internal static float Offence(float support,bool focus,bool duel)=>
        Math.Min(duel?DuelLimit:AttackLimit,support*(focus?Focus:1f));

    internal static CombatRules For(int vow, OfficerAura aura, bool champion, bool burst)
    {
        bool attack = vow == 1, hold = vow == 2, breach = vow == 3;
        bool litany = (aura & OfficerAura.Chaplain)!=0;
        bool marshal = (aura & OfficerAura.Marshal)!=0;
        bool mobility = (aura & OfficerAura.Castellan)!=0;
        bool strike = burst && marshal;
        return new(
            Offence((attack ? 1.20f : 1f) * (marshal ? 1.12f : 1f) * (strike ? 1.35f : 1f),false,strike),
            attack ? .92f : 1f,
            attack ? 1.15f : 1f,
            Math.Min(PursuitLimit,(attack ? 1.12f : 1f) * (mobility ? 1.10f : 1f)),
            Math.Max(IncomingFloor,(hold ? .85f : 1f) * (litany ? .92f : 1f)),
            champion ? 100 : Math.Min(ResistLimit,(hold ? 50 : 0) + (litany ? 25 : 0)),
            (breach ? 2 : 0) + (strike ? 2 : 0),
            breach ? 1.20f : 1f,
            champion ? 1.25f : 1.15f,
            litany);
    }

    internal static bool InRange(float dx, float dy) => dx * dx + dy * dy <= Radius * Radius;

    // Repeated engine queries for a given impact must agree without consuming
    // the game's random stream. Only stumble and knockdown reach this check.
    internal static bool BlockReaction(int chance, int tick, int member, int source, bool wrath=false)
    {
        uint n = unchecked((uint)tick * 2654435761u ^ (uint)member * 2246822519u ^ (uint)source * 3266489917u);
        n ^= n >> 16;
        return chance > 0 && n % 100 < Math.Min(wrath?100:ResistLimit, chance);
    }

    internal static float Heal(float current, float livingMaximum)
    {
        if (!(current > 0 && current < livingMaximum && livingMaximum < 100000f)) return 0;
        return Math.Min(livingMaximum - current, Math.Min(12f, livingMaximum * .005f));
    }

    internal static int ChampionLimit(int stock, int liveBase, int members, bool merged) =>
        !merged && members == 1 && stock is >= 100 and <= 1200 && stock == liveBase
            ? Math.Min(3600, (int)MathF.Round(stock * 3.5f)) : 0;

    internal static int CastellanLimit(int stock,int liveBase,int members,bool merged)=>
        !merged && members==1 && stock==700 && liveBase==stock ? 2800 : 0;
}

internal readonly record struct Combatant(int Entity, int StatsId, ushort Generation);

internal struct MarshalStrike
{
    private Combatant owner, target;
    private long until, ready;

    // A downed marshal cannot pass the rest of his window to a replacement.
    // Keep the cooldown even if he is revived under the same entity id.
    internal void Interrupt() => until = 0;

    internal bool Engaged(int tick, int frequency, Combatant attacker, Combatant enemy)
    {
        if (attacker.Entity <= 0 || enemy.Entity <= 0 || frequency <= 0 || tick < 0) return false;
        if (tick >= ready)
        {
            owner = attacker;
            target = enemy;
            until = tick + 4L * frequency;
            ready = tick + 18L * frequency;
        }
        return tick < until && attacker == owner && enemy == target;
    }
}

internal readonly record struct CombatValue(float Basis, float Effective, float Flat, bool Dirty = false)
{
    // The game owns all modifiers. A flat research bonus cannot safely be
    // scaled by a guessed formula; dirty the base and let the ECS finalize it.
    internal float Cache(float target, bool points)
    {
        if (Flat != 0) return Effective;
        if (Effective == Basis) return target;
        if (points || Basis <= 0) return Effective;
        float scaled = Effective * (target / Basis);
        return float.IsFinite(scaled) && scaled >= 0 ? scaled : Effective;
    }
}

internal readonly record struct CombatLease(float Original, float Written, float CacheBefore, float CacheWritten)
{
    internal bool Owns(float current) => current == Written;
    internal bool External(float current) => current != Written && current != Original;

    // A partial stat refresh may restore only BaseValue. Reusing our old
    // cached Value as a fresh multiplier would compound the vow every tick.
    internal CombatValue Recover(CombatValue current, bool points)
    {
        if (External(current.Basis) || (current.Basis == Original && !current.Dirty)) return current;
        float cached = current.Flat == 0 && current.Effective == CacheWritten
            ? CacheBefore : current.Cache(Original, points);
        return current with { Basis = Original, Effective = cached };
    }

    // Always calculate from the original unmodified stat, including when a
    // commander moves in or out of range during an active vow.
    internal static float Target(float original, float amount, bool points)
    {
        if (!float.IsFinite(original) || original > 1000000 || original < 0 ||
            !float.IsFinite(amount)) return original;
        if (points)
            return amount is > 0 and <= 8 && original < 10
                ? Math.Min(10, original + amount) : original;
        return amount is > 0 and <= 5 ? original * amount : original;
    }
}
