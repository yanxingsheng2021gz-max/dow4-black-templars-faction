using System;

namespace BlackTemplars;

internal static class CombatTests
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool value, string name)
        {
            if (!value) throw new InvalidOperationException("Combat rule failed: " + name);
            checks++;
        }
        void Eq(float got, float expected, string name) =>
            Check(Math.Abs(got - expected) < .0001f, $"{name}: {got} != {expected}");

        Eq(CombatRules.AreaTaken, .85f, "area resistance");
        Eq(CombatRules.Focus, 1.12f, "marked target");
        Check(CombatRules.InRange(0, -22) && !CombatRules.InRange(1, 22), "radius boundary");
        Check(!CombatRules.InRange(float.NaN, 0), "invalid position");
        foreach (int vow in new[] { 0, 1, 2, 3, -1, 4 })
        foreach (var aura in new[] { OfficerAura.None, OfficerAura.Marshal, OfficerAura.Chaplain, OfficerAura.Castellan })
        foreach (bool champion in new[] { false, true })
        {
            var r = CombatRules.For(vow, aura, champion, false);
            Eq(r.Hero, champion ? 1.25f : 1.15f, "passive");
            Eq(r.Melee, (vow == 1 ? 1.2f : 1) * (aura == OfficerAura.Marshal ? 1.12f : 1), "melee");
            Eq(r.Ranged, vow == 1 ? .92f : 1, "ranged");
            Eq(r.Rate, vow == 1 ? 1.15f : 1, "frequency");
            Eq(r.Speed, Math.Min(1.20f,(vow == 1 ? 1.12f : 1) * (aura == OfficerAura.Castellan ? 1.10f : 1)), "speed");
            Eq(r.Incoming, (vow == 2 ? .85f : 1) * (aura == OfficerAura.Chaplain ? .92f : 1), "hold");
            Eq(r.Resist, champion ? 100 : Math.Min(70,(vow == 2 ? 50 : 0) + (aura == OfficerAura.Chaplain ? 25 : 0)), "resistance");
            Eq(r.Pierce, vow == 3 ? 2 : 0, "penetration");
            Eq(r.Heavy, vow == 3 ? 1.20f : 1, "heavy");
            Check(r.Healing == (aura == OfficerAura.Chaplain), "litany");
        }
        for(int mask=0;mask<8;mask++)
        for(int vow=0;vow<=3;vow++)
        foreach(bool duel in new[]{false,true})
        foreach(bool mark in new[]{false,true}){
            var r=CombatRules.For(vow,(OfficerAura)mask,false,duel);
            bool striking=duel&&(mask&1)!=0;
            float dmg=CombatRules.Offence(r.Melee,mark,striking);
            float raw=(vow==1?1.2f:1f)*((mask&1)!=0?1.12f:1f)*(striking?1.35f:1f)*(mark?1.12f:1);
            Eq(dmg,Math.Min(raw,striking?1.75f:1.45f),"offensive cap");
            Check(r.Speed<=1.2f&&r.Incoming>=.78f&&r.Resist<=70&&r.Rate<=1.15f,"combined defence and pursuit");
            Check(r.Healing==((mask&2)!=0),"combined healing source");
        }
        var strike = new MarshalStrike();
        var owner = new Combatant(1, 21, 1);
        var victim = new Combatant(75, 99, 1);
        var other = new Combatant(76, 100, 1);
        Check(!strike.Engaged(0, 10, owner, default), "no target");
        Check(strike.Engaged(20, 10, owner, victim), "first target");
        Check(!strike.Engaged(25, 10, owner, other), "do not transfer strike");
        Check(!strike.Engaged(27, 10, owner with {Generation=2}, victim), "replacement cannot inherit strike");
        Check(!strike.Engaged(28, 10, owner, victim with {Generation=2}), "recycled enemy cannot inherit strike");
        Check(strike.Engaged(59, 10, owner, victim), "last active tick");
        Check(!strike.Engaged(60, 10, owner, victim) && !strike.Engaged(199, 10, owner, victim), "expiry");
        Check(strike.Engaged(200, 10, owner, other), "second strike");
        strike.Interrupt();
        Check(!strike.Engaged(201, 10, owner, other), "interrupt without cooldown reset");
        Check(strike.Engaged(int.MaxValue-5, 10, owner, other), "late tick cannot overflow timers");
        var marshal = CombatRules.For(3, OfficerAura.Marshal, false, true);
        Eq(marshal.Melee, 1.512f, "marshal strike");
        Eq(marshal.Pierce, 4, "marshal penetration");
        Eq(CombatRules.For(0, OfficerAura.None, false, true).Melee, 1, "no borrowed strike");
        Eq(CombatRules.Heal(0, 800), 0, "no resurrection");
        Eq(CombatRules.Heal(200, 800), 4, "wounded");
        Eq(CombatRules.Heal(799, 800), 1, "no overheal");
        Eq(CombatRules.Heal(500, 4000), 12, "cap");
        Eq(CombatRules.Heal(float.NaN, 4000), 0, "invalid health");
        Eq(CombatRules.ChampionLimit(800, 800, 1, false), 2800, "lone champion");
        Eq(CombatRules.ChampionLimit(1200, 1200, 1, false), 3600, "champion cap");
        Eq(CombatRules.ChampionLimit(800, 2800, 1, false), 0, "do not stack health");
        Eq(CombatRules.ChampionLimit(800, 800, 2, false), 0, "wrong formation");
        Eq(CombatRules.ChampionLimit(800, 800, 1, true), 0, "attached host");
        Eq(CombatRules.CastellanLimit(700,700,1,false),2800,"single Castellan");
        Eq(CombatRules.CastellanLimit(700,2800,1,false),0,"Castellan duplicate");
        Eq(CombatRules.CastellanLimit(800,800,1,false),0,"wrong model");
        Eq(CombatRules.CastellanLimit(700,700,5,false),0,"five-member formation");
        Eq(CombatRules.CastellanLimit(700,700,1,true),0,"merged Castellan");

        var cached = new CombatValue(100, 120, 0);
        Eq(cached.Cache(125, false), 150, "preexisting multiplier");
        Eq(new CombatValue(100, 120, 20).Cache(125, false), 120, "do not multiply research bonus");
        Eq(new CombatValue(4, 4, 0).Cache(6, true), 6, "add AP");
        Eq(CombatLease.Target(8, 5, true), 10, "AP cap");
        Eq(CombatLease.Target(100, float.NaN, false), 100, "invalid factor");
        Eq(CombatLease.Target(100, 0, false), 100, "zero factor");
        var lease = new CombatLease(100, 120, 125, 150);
        Eq(lease.Recover(new CombatValue(100,150,0,true),false).Effective,125,"base-only refresh");
        Eq(lease.Recover(new CombatValue(100,150,0,false),false).Effective,150,"finalized external modifier");
        Eq(lease.Recover(new CombatValue(120,180,0),false).Effective,150,"new relative modifier");
        Eq(lease.Recover(new CombatValue(150,210,0),false).Effective,210,"external base untouched");
        Eq(new CombatValue(0,0,0).Cache(2,true),2,"zero AP gains points");
        Check(lease.Owns(120) && !lease.Owns(100) && !lease.External(100), "lease identity");
        Check(lease.External(110) && !lease.Owns(110), "external edit");
        foreach (int oldVow in new[] { 0, 1, 2, 3 })
        foreach (int newVow in new[] { 0, 1, 2, 3 })
        {
            var first = CombatRules.For(oldVow, OfficerAura.Marshal, false, false);
            var second = CombatRules.For(newVow, OfficerAura.None, false, false);
            float written = CombatLease.Target(100, first.Melee, false);
            var tracked = new CombatLease(100, written, 100, written);
            Eq(CombatLease.Target(tracked.Original, second.Melee, false), newVow == 1 ? 120 : 100, "transition");
        }
        int resisted = 0;
        for (int i=0; i<10000; ++i)
        {
            bool block = CombatRules.BlockReaction(50, i, 11, 22);
            if (block) resisted++;
            if (block != CombatRules.BlockReaction(50, i, 11, 22) ||
                (block && !CombatRules.BlockReaction(70, i, 11, 22)) ||
                CombatRules.BlockReaction(70, i, 11, 22) != CombatRules.BlockReaction(100, i, 11, 22) ||
                CombatRules.BlockReaction(0, i, 11, 22)) throw new Exception("Unstable stagger resistance.");
        }
        Check(resisted is > 4600 and < 5400, "stagger sample");
        return checks;
    }
}
