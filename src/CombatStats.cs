using System;
using System.Collections.Generic;
using KingArt.BattleLib.Public.Stats;
using KingArt.BattleLib.Public.Combat.Components;
using KingArt.BattleLib.Public.Entities.Entities.Components;

namespace BlackTemplars;

internal static partial class Combat
{
    private readonly record struct Identity(int Id, ushort Generation)
    {
        internal static Identity Of(StatsHandle h)
        {
            var key = h.Entity._Identity_k__BackingField;
            return new(key.Id, key.Generation);
        }
    }

    private sealed partial class Match
    {
        private readonly HashSet<string> notices = new();
        private void Note(string key, string message, bool warning = true)
        {
            if (notices.Count >= 64 || !notices.Add(key)) return;
            if (warning) Plugin.Warn("[Combat] " + message);
            else Plugin.Info("[Combat] " + message);
        }

        private bool Alive(StatsHandle h) => !h.Entity.IsNone && !h.Entity.IsAny && stats.IsAlive(ref h);

        // IL2CPP may not expose every closed generic through both wrappers.
        // The second path is allowed only for an existing, live component.
        private readonly HashSet<Type> noRead = new(), noWrite = new();
        private bool Read<T>(StatsHandle h, out T value, bool observe=false) where T : unmanaged
        {
            value = default;
            if (!Alive(h)) return false;
            if (!noRead.Contains(typeof(T)))
            {
                try { if (stats.TryGet(ref h, out value)) return true; }
                catch (Exception ex)
                {
                    if(!observe){
                        noRead.Add(typeof(T));
                        Note("read" + typeof(T).Name, typeof(T).Name + " read fallback: " + ex.GetBaseException().Message);
                    }
                }
            }
            var world = stats.World;
            return world != null && world.IsAlive(h.Entity) && world.TryGetComponent(h.Entity, out value);
        }

        private bool Write<T>(StatsHandle h, T before, T next) where T : unmanaged
        {
            if (!Read(h, out T fresh) || !fresh.Equals(before)) return false;
            if (!noWrite.Contains(typeof(T)))
            {
                try { stats.Set(ref h, next); }
                catch (Exception ex)
                {
                    noWrite.Add(typeof(T));
                    Note("write" + typeof(T).Name, typeof(T).Name + " write fallback: " + ex.GetBaseException().Message);
                }
                // A wrapper can throw after succeeding on the native side.
                if (!Read(h, out T actual)) return false;
                if (actual.Equals(next)) return true;
                if (!actual.Equals(before)) return false;
            }
            var world = stats.World;
            if (world == null || !world.IsAlive(h.Entity) ||
                !world.TryGetComponent(h.Entity, out T prior) || !prior.Equals(before)) return false;
            world.SetComponent(h.Entity, next);
            return Read(h, out T result) && result.Equals(next);
        }

        private sealed class Channel<T> where T : unmanaged
        {
            private readonly record struct Receipt(StatsHandle Handle, int Owner, CombatLease Lease, int Seen,
                CombatLease? UnconfirmedPrior);
            private readonly Dictionary<Identity, Receipt> leases = new();
            private readonly HashSet<Identity> foreign = new();
            private readonly List<Identity> expired = new();
            private readonly Func<T, CombatValue> read;
            private readonly Func<T, float, float, T> change;
            private readonly bool points;
            private static readonly string Name = typeof(T).Name;

            internal Channel(Func<T, CombatValue> read, Func<T, float, float, T> change, bool points=false)
                => (this.read, this.change, this.points) = (read, change, points);

            internal string Snapshot(Match m,StatsHandle h)
            {
                try
                {
                    if(!m.Read(h,out T value,observe:true))return "unavailable";
                    var stat=read(value);
                    return FormattableString.Invariant($"{stat.Basis:G7}/{stat.Effective:G7}")+(stat.Dirty?"[dirty]":"");
                }
                catch(Exception){return "unavailable";}
            }

            internal void Use(Match m, StatsHandle h, int owner, float amount)
            {
                if (amount == (points ? 0 : 1)) return;
                var key = Identity.Of(h);
                if (foreign.Contains(key)) return;
                try
                {
                    if (!m.Read(h, out T value))
                    {
                        m.Note("absent" + Name, $"{Name} unavailable entity={owner} stats={key.Id}:{key.Generation}; no component added.");
                        return;
                    }
                    var current = read(value);
                    var source = current;
                    if (leases.TryGetValue(key, out var prior))
                    {
                        if (prior.Owner != owner) return; // restored by Retire before rebinding
                        if (prior.Lease.External(current.Basis))
                        {
                            foreign.Add(key);
                            leases.Remove(key);
                            m.Note("foreign" + Name, Name + " external base change preserved.");
                            return;
                        }
                        source = prior.Lease.Recover(current, points);
                    }
                    float basis = source.Basis;
                    float target = CombatLease.Target(basis, amount, points);
                    if (target == basis || !float.IsFinite(current.Effective))
                    {
                        if (basis == 0 && !points)
                            m.Note("zero" + Name, Name + " has a zero base on at least one handle; left unchanged.");
                        return;
                    }
                    if (target == current.Basis)
                    {
                        leases[key] = prior with { Seen = m.frame };
                        return;
                    }
                    float cached = source.Cache(target, points);
                    var next = change(value, target, cached);
                    bool confirmed = false;
                    try { confirmed = read(next).Basis == target && m.Write(h, value, next); }
                    finally
                    {
                        // A wrapper can fail after an uncertain write, while
                        // both read paths are unavailable. Keep both possible
                        // receipts until the next successful readback.
                        leases[key] = new(h, owner, new(basis, target, source.Effective, cached), m.frame,
                            !confirmed && prior.Seen != 0 ? prior.Lease : null);
                    }
                    if (!confirmed)
                    {
                        foreign.Add(key);
                        m.Note("bad" + Name, Name + " write not confirmed; rolling this handle back.");
                        return;
                    }
                    m.Note("applied" + Name, $"{Name} entity={owner} base={basis:G5}->{target:G5} verified", false);
                }
                catch (Exception ex)
                {
                    foreign.Add(key);
                    m.Note("error" + Name, Name + " skipped: " + ex.GetBaseException().Message);
                }
            }

            internal void Retire(Match m)
            {
                expired.Clear();
                foreach (var pair in leases)
                {
                    var receipt = pair.Value;
                    if (receipt.Seen == m.frame && !foreign.Contains(pair.Key)) continue;
                    try
                    {
                        var h = receipt.Handle;
                        if (m.Alive(h))
                        {
                            if (!m.Read(h, out T value)) continue;
                            var cur = read(value);
                            var lease = receipt.Lease;
                            if (receipt.UnconfirmedPrior is { } prior && (prior.Owns(cur.Basis) ||
                                (cur.Basis == prior.Original && cur.Effective == prior.CacheWritten))) lease = prior;
                            if (lease.External(cur.Basis)) foreign.Add(pair.Key);
                            else
                            {
                                var original = lease.Recover(cur, points);
                                if (cur != original && !m.Write(h, value, change(value, original.Basis, original.Effective)))
                                {
                                    m.Note("restore" + Name, Name + " restore not yet verified.");
                                    continue;
                                }
                            }
                        }
                        expired.Add(pair.Key);
                    }
                    catch (Exception ex) { m.Note("undo" + Name, Name + " restore: " + ex.GetBaseException().Message); }
                }
                foreach (var key in expired) leases.Remove(key);
            }
        }

        private readonly Channel<Damage> damage = new(
            s => new(s.BaseValue, s.Value, s.AbsoluteModifier + s.VolatileAbsoluteModifier, s.IsDirty),
            (s, b, v) => { s.BaseValue=b; s.Value=v; s.IsDirty=true; return s; });
        private readonly Channel<FiringRate> rate = new(
            s => new(s.BaseValue, s.Value, s.AbsoluteModifier + s.VolatileAbsoluteModifier, s.IsDirty),
            (s, b, v) => { s.BaseValue=b; s.Value=v; s.IsDirty=true; return s; });
        private readonly Channel<ArmorPenetration> penetration = new(
            s => new(s.BaseValue, s.Value, s.AbsoluteModifier, s.IsDirty),
            (s, b, v) => { s.BaseValue=b; s.Value=v; s.IsDirty=true; return s; }, true);
        private readonly Channel<AgainstHeroDamageMultiplier> hero = new(
            s => new(s.BaseValue, s.Value, s.AbsoluteModifier + s.VolatileAbsoluteModifier, s.IsDirty),
            (s, b, v) => { s.BaseValue=b; s.Value=v; s.IsDirty=true; return s; });
        private readonly Channel<AgainstHeavyInfantryDamageMultiplier> heavy = new(
            s => new(s.BaseValue, s.Value, s.AbsoluteModifier + s.VolatileAbsoluteModifier, s.IsDirty),
            (s, b, v) => { s.BaseValue=b; s.Value=v; s.IsDirty=true; return s; });
        private readonly Channel<AgainstLightVehicleDamageMultiplier> lightTank = new(
            s => new(s.BaseValue, s.Value, s.AbsoluteModifier + s.VolatileAbsoluteModifier, s.IsDirty),
            (s, b, v) => { s.BaseValue=b; s.Value=v; s.IsDirty=true; return s; });
        private readonly Channel<AgainstVehicleDamageMultiplier> tank = new(
            s => new(s.BaseValue, s.Value, s.AbsoluteModifier + s.VolatileAbsoluteModifier, s.IsDirty),
            (s, b, v) => { s.BaseValue=b; s.Value=v; s.IsDirty=true; return s; });
        private readonly Channel<AgainstHeavyVehicleDamageMultiplier> heavyTank = new(
            s => new(s.BaseValue, s.Value, s.AbsoluteModifier + s.VolatileAbsoluteModifier, s.IsDirty),
            (s, b, v) => { s.BaseValue=b; s.Value=v; s.IsDirty=true; return s; });
        private readonly Channel<AoEDamageTakenMultiplier> area = new(
            s => new(s.BaseValue, s.Value, s.AbsoluteModifier, s.IsDirty),
            (s, b, v) => { s.BaseValue=b; s.Value=v; s.IsDirty=true; return s; });
        private readonly Channel<IncomingDamageMultiplier> taken = new(
            s => new(s.BaseValue, s.Value, s.AbsoluteModifier + s.VolatileAbsoluteModifier, s.IsDirty),
            (s, b, v) => { s.BaseValue=b; s.Value=v; s.IsDirty=true; return s; });
        private readonly Channel<MotionSpeed> speed = new(
            s => new(s.BaseValue, s.Value, s.AbsoluteModifier + s.VolatileAbsoluteModifier, s.IsDirty),
            (s, b, v) => { s.SetBaseValue(b); s.Value=v; s.IsDirty=true; return s; });

        private void RetireStats()
        {
            damage.Retire(this); rate.Retire(this); penetration.Retire(this);
            hero.Retire(this); heavy.Retire(this);
            lightTank.Retire(this); tank.Retire(this); heavyTank.Retire(this);
            area.Retire(this); taken.Retire(this); speed.Retire(this);
        }
    }
}
