using System;
using System.Collections.Generic;
using System.Threading;
using HarmonyLib;
using KingArt.BattleLib;
using KingArt.BattleLib.Combat;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Entities;
using KingArt.BattleLib.Entities.Control;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Public.Entities.Entities.Systems;
using KingArt.BattleLib.Public.Stats;
using KingArt.BattleLib.Systems;
using KingArt.GameConfig.Public.Types;
using Health = KingArt.BattleLib.Entities.Entities.Components.Health;
using Kind = KingArt.BattleLib.Combat.DamageModel.DamageModelTag;
using Effects = Il2CppSystem.Collections.Generic.List<KingArt.GameConfig.Public.Types.StatusEffectType>;

namespace BlackTemplars;

internal static partial class Combat
{
    private const string NativeMarshal="unit_spm_termcptuniq_default";
    private static Match? match;
    private static int marked;
    internal static int MarkedTarget => Volatile.Read(ref marked);

    internal static void Install(Harmony h)
    {
        try
        {
            var test = AccessTools.Method(typeof(UnitSystem), nameof(UnitSystem.CanModelEnterReaction),
                new[] { typeof(int), typeof(ReactionType), typeof(int), typeof(bool) });
            h.Patch(test, postfix: new HarmonyMethod(typeof(Combat), nameof(Resist)));
        }
        catch (Exception ex) { Plugin.Warn("Stagger resistance unavailable: " + ex.GetBaseException().Message); }
    }

    // The simulation owns all native access. UI readers see only the mark ID.
    internal static void Tick(int activeVow)
    {
        var b = Session.Battle;
        if (!Session.Active || b == null || b._isMultiplayerGame ||
            b.Pointer != Battle.Instance?.Pointer || b._battleParticipantSystem == null ||
            b._unitSystem == null || b._combatSystem == null || b._statsSystem == null)
        {
            Volatile.Write(ref marked, 0);
            return;
        }
        var side = b._battleParticipantSystem.LocalBattleSlotId;
        var m = Volatile.Read(ref match);
        if (!Roster.Ready || Session.Hero!=Roster.Helbrecht || (int)side <= 0 || Session.Slot != (int)side ||
            b._battleParticipantSystem.GetFaction(side)!=Faction.SpaceMarine)
        {
            // Release only our receipts, in the same still-live simulation.
            Volatile.Write(ref marked, 0);
            if (m != null && m.BattlePointer == b.Pointer && m.Thread == Environment.CurrentManagedThreadId)
                m.Scan(b.CurrentTick, 0, false);
            return;
        }
        if (m == null || m.BattlePointer != b.Pointer || m.Side != side)
        {
            m = new Match(b, side);
            Volatile.Write(ref match, m);
        }
        if (m.Thread == Environment.CurrentManagedThreadId) m.Scan(b.CurrentTick, activeVow);
    }

    internal static void Reset()
    {
        // Called during scene disposal as well as error shutdown. Never touch
        // components, saved handles or the old world's IL2CPP wrappers here.
        Interlocked.Exchange(ref match, null);
        Volatile.Write(ref marked, 0);
    }

    private static void Resist(UnitSystem __instance, int __0, ReactionType __1, int __2, ref bool __result)
    {
        if (!__result || __1 is not (ReactionType.Stumble or ReactionType.Knockdown)) return;
        var m = Volatile.Read(ref match);
        if (m == null || m.Thread != Environment.CurrentManagedThreadId || !Session.Active) return;
        try { if (m.Resisted(__instance, __0, __2)) __result = false; }
        catch (Exception ex) { m.ReactionFault(ex); }
    }

    private sealed partial class Match
    {
        internal readonly IntPtr BattlePointer;
        internal readonly int Thread = Environment.CurrentManagedThreadId;
        internal readonly BattleSlotId Side;
        private readonly Battle battle;
        private readonly StatsSystem stats;
        private readonly CombatSystem combat;
        private readonly UnitSystem units;
        private readonly int frequency;
        private readonly Il2CppSystem.Collections.Generic.List<int> ids = new();
        private readonly Il2CppSystem.Collections.Generic.List<WeaponModelId> weapons = new();
        private readonly Dictionary<int, (Unit Unit, DamageModel Model)> roster = new();
        private readonly Dictionary<OfficerAura,Unit> leaders=new();
        private OfficerAura lastAuras;
        private readonly Dictionary<int, int> resistance = new();
        private readonly HashSet<Identity> visited = new();
        private int frame, lastVow = -1;
        private long nextHeal;
        private MarshalStrike strike;
        private bool disableReaction;

        internal Match(Battle b, BattleSlotId side)
        {
            battle = b;
            BattlePointer = b.Pointer;
            Side = side;
            stats = b._statsSystem;
            combat = b._combatSystem;
            units = b._unitSystem;
            frequency = Math.Max(1, SimulationConversionUtil.SecondsToTicks(1f));
        }

        internal bool Resisted(UnitSystem system, int memberId, int source)
        {
            if (disableReaction || resistance.Count == 0 || !Roster.Ready || system.Pointer != units.Pointer ||
                Session.Battle?.Pointer != BattlePointer || Battle.Instance?.Pointer != BattlePointer || Session.Slot != (int)Side ||
                battle._isMultiplayerGame || battle._battleParticipantSystem.LocalBattleSlotId != Side ||
                Session.Hero!=Roster.Helbrecht || battle._battleParticipantSystem.GetFaction(Side)!=Faction.SpaceMarine ||
                !units.TryGetMember(memberId, out var member) || member == null ||
                member.EntityId != memberId || member.IsDead || member.IsDying ||
                !resistance.TryGetValue(member.UnitEntityId, out int chance) ||
                !units.TryGetUnit(member.UnitEntityId, out Unit u) || u == null ||
                u.BattleSlotId != Side || u.EntityId != member.UnitEntityId || u.IsMarkedForDelayedDeath ||
                !roster.TryGetValue(u.EntityId, out var seen) || seen.Unit.Pointer != u.Pointer || u.Data == null ||
                !Eligible(u) || !combat.TryGetDamageModel(u.DamageModelId, out var live) ||
                live == null || live.EntityId != u.EntityId || live.BattleSlotId != Side || !(live.CurrentHealth > 0)) return false;
            bool wrath=Session.WrathActive && leaders.TryGetValue(OfficerAura.Marshal,out var caster) &&
                units.TryGetUnit(caster.EntityId,out Unit current) && current!=null && current.Pointer==caster.Pointer &&
                current.BattleSlotId==Side && current.Identifier==NativeMarshal && current.Data?.IsHeroUnit==true &&
                !current.IsMarkedForDelayedDeath && Eligible(current) && battle._heroSystem!=null &&
                !battle._heroSystem.IsDownedHero(current.EntityId,out _,out _) &&
                combat.TryGetDamageModel(current.DamageModelId,out var sourceModel) && sourceModel!=null &&
                sourceModel.EntityId==current.EntityId && sourceModel.BattleSlotId==Side && sourceModel.CurrentHealth>0 &&
                InWrath(u,current);
            if(wrath)chance=Math.Min(100,chance+50);
            return chance >= 100 || CombatRules.BlockReaction(chance, battle.CurrentTick, memberId, source,wrath);
        }

        internal void ReactionFault(Exception ex)
        {
            disableReaction = true;
            Note("stagger", "Stagger check stopped: " + ex.GetBaseException().Message);
        }

        private OfficerAura Collect()
        {
            ids.Clear();
            units.GetAllUnitEntityIds(ids);
            if (ids.Count is < 0 or > 8192) throw new InvalidOperationException("Invalid battle roster.");
            OfficerAura present=OfficerAura.None,ambiguous=OfficerAura.None;
            for (int i=0; i<ids.Count; ++i)
            {
                int id = ids[i];
                if (id <= 0 || !units.TryGetUnit(id, out Unit u) || u == null ||
                    u.EntityId != id || u.BattleSlotId != Side || u.UnitId == UnitId.Invalid ||
                    u.IsMarkedForDelayedDeath || u.DamageModelId == DamageModelId.Invalid ||
                    u.Data == null || u.Data.Identifier != u.Identifier ||
                    !Eligible(u) || !combat.TryGetDamageModel(u.DamageModelId, out var dm) ||
                    dm == null || dm.EntityId != id || dm.BattleSlotId != Side ||
                    dm.DamageModelId != u.DamageModelId || !(dm.CurrentHealth > 0) || !float.IsFinite(dm.CurrentHealth) ||
                    !Alive(dm.StatsHandle) || Identity.Of(dm.StatsHandle) != Identity.Of(combat.GetStatsHandle(dm.DamageModelId)))
                    continue;
                if (u.Data.IsHeroUnit || Triad.Find(u.Identifier)!=null)
                {
                    string role=Role(u.Identifier);
                    if(!Triad.IsOfficer(role,Session.Hero,u.Data.IsHeroUnit))continue;
                    if(u.Data.IsHeroUnit && (battle._heroSystem==null||battle._heroSystem.IsDownedHero(id,out _,out _)))continue;
                    OfficerAura flag=Triad.Canonical(role) switch {
                        Roster.Helbrecht=>OfficerAura.Marshal,Roster.Grimaldus=>OfficerAura.Chaplain,
                        Roster.Castellan=>OfficerAura.Castellan,_=>OfficerAura.None};
                    if(leaders.TryGetValue(flag,out var other)&&other.EntityId!=id){
                        ambiguous|=flag;
                        if(flag==OfficerAura.Marshal){roster.Remove(other.EntityId);continue;}
                    }
                    leaders[flag]=u;present|=flag;
                }
                roster[id] = (u, dm);
            }
            if((ambiguous&OfficerAura.Marshal)!=0)leaders.Remove(OfficerAura.Marshal);
            if((ambiguous&OfficerAura.Chaplain)!=0)leaders.Remove(OfficerAura.Chaplain);
            if((ambiguous&OfficerAura.Castellan)!=0)leaders.Remove(OfficerAura.Castellan);
            return present&~ambiguous;
        }

        // Resolve the native captain only inside the verified local session.
        // Never change the game's unit identity or its shared simulation data.
        private static string Role(string id)=>id==NativeMarshal?Roster.Helbrecht:id;
        private static bool Castellan(string id)=>Triad.Find(id)?.Officer==Roster.Castellan;
        private static bool AssaultInfantry(string id)=>
            id is NativeMarshal or Roster.Crusaders or Roster.Brethren or Roster.Champion or Roster.Terminators || Castellan(id);
        private static bool InWrath(Unit unit,Unit caster)=>AssaultInfantry(unit.Identifier) &&
            CombatRules.InWrathRange(unit.Position.X-caster.Position.X,unit.Position.Y-caster.Position.Y);
        private static bool Eligible(Unit u)
        {
            if(!u.IsActive || u.SyncIsInReserve || u.Data.Faction!=Faction.SpaceMarine)return false;
            if(u.Data.IsHeroUnit)return u.Identifier==NativeMarshal;
            if(Castellan(u.Identifier))return u.Data.GetStaticMemberCount()==1 && u.Members?.Count==1;
            return u.Identifier is Roster.Crusaders or Roster.Brethren or Roster.Champion or
                Roster.Redemptor or Roster.Terminators or Roster.Gladiator or Roster.Repulsor or
                Roster.Intercessors or Roster.Outriders || Triad.Find(u.Identifier)!=null;
        }

        private static Combatant Actor(DamageModel model)
        {
            var key = Identity.Of(model.StatsHandle);
            return new Combatant(model.EntityId, key.Id, key.Generation);
        }

        private Combatant Enemy(Unit u, CombatInteractionType type)
        {
            int id = combat.GetCurrentTargetEntityId(u.EntityId, WeaponIterationMode.IncludeMembers, type, false);
            var teams = battle._battleParticipantSystem;
            if (id <= 0 || !combat.TryGetDamageModelId(id, out var key) || key == DamageModelId.Invalid ||
                !combat.TryGetDamageModel(key, out var enemy) || enemy == null || enemy.EntityId != id ||
                enemy.DamageModelId != key || (int)enemy.BattleSlotId <= 0 || enemy.BattleSlotId == Side ||
                !(enemy.CurrentHealth > 0) || !float.IsFinite(enemy.CurrentHealth) || enemy.Invulnerable ||
                !teams.IsEnemy(Side, enemy.BattleSlotId) || teams.IsNeutral(Side, enemy.BattleSlotId) ||
                !Alive(enemy.StatsHandle)) return default;
            // A unit may already be dying while its pooled damage model
            // still reports positive health. Buildings have no Unit entry.
            if (units.TryGetUnit(id, out Unit target) && (target == null || target.EntityId != id ||
                target.BattleSlotId != enemy.BattleSlotId || target.IsMarkedForDelayedDeath ||
                (target.Data?.IsHeroUnit == true &&
                    (battle._heroSystem == null || battle._heroSystem.IsDownedHero(id, out _, out _)))))
                return default;
            return Actor(enemy);
        }

        internal void Scan(int tick, int vow, bool active = true)
        {
            frame++;
            roster.Clear();
            leaders.Clear();
            resistance.Clear();
            visited.Clear();
            Volatile.Write(ref marked, 0);
            try
            {
                if (!active) { strike.Interrupt(); return; }
                var aura=Collect();
                leaders.TryGetValue(OfficerAura.Marshal,out var marshal);
                leaders.TryGetValue(OfficerAura.Castellan,out var castellan);
                bool wrathActive=Session.WrathActive && marshal!=null;
                bool cryActive=Session.WarCryActive && marshal!=null;
                bool advance=ChapterTech.Advance,discipline=ChapterTech.Discipline;
                int duel = 0, marker = 0;
                if (marshal == null) strike.Interrupt();
                else
                {
                    try
                    {
                        var target = Enemy(marshal, CombatInteractionType.Melee);
                        if (strike.Engaged(tick, frequency, Actor(roster[marshal.EntityId].Model), target))
                            duel = target.Entity;
                    }
                    catch (Exception ex) { Note("duel", "Duel target: " + ex.GetBaseException().Message); }
                }
                if (castellan != null)
                {
                    try { marker = Enemy(castellan, CombatInteractionType.Combat).Entity; }
                    catch (Exception ex) { Note("target", "Commander target: " + ex.GetBaseException().Message); }
                }
                Volatile.Write(ref marked, marker);
                bool pulse = tick >= nextHeal;
                if (pulse) nextHeal = (long)tick + frequency;
                foreach (var pair in roster.Values)
                {
                    var (u, dm) = pair;
                    try
                    {
                        if (Roster.IsArmorRefit(u.Identifier))
                        {
                            Equip(u, dm, CombatRules.For(0, OfficerAura.None, false, false), 0, 0, 0);
                            continue;
                        }
                        bool auraEligible = u.Identifier != Roster.Redemptor;
                        var local=OfficerAura.None;
                        if(auraEligible)foreach(var pairLeader in leaders){
                            var officer=pairLeader.Value;
                            if(CombatRules.InRange(u.Position.X-officer.Position.X,u.Position.Y-officer.Position.Y))
                                local|=pairLeader.Key;
                        }
                        bool champion = u.Identifier == Roster.Champion;
                        bool wrath=wrathActive && InWrath(u,marshal!);
                        bool vowEligible = Roster.IsVowEligible(Role(u.Identifier));
                        int unitVow = vowEligible ? vow : 0;
                        var rule = CombatRules.For(unitVow, local, champion, false);
                        // The native war cry owns its damage buff. The extra
                        // rate uses the existing 22m Marshal radius, not Wrath's.
                        if(cryActive && (local&OfficerAura.Marshal)!=0 && AssaultInfantry(u.Identifier))
                            rule=rule with {Rate=rule.Rate*CombatRules.WarCryRate};
                        bool trained=(advance || discipline) && (u.Identifier==Roster.Crusaders ||
                            u.Identifier==Roster.Brethren && u.Data.GetStaticMemberCount()==4);
                        int resist = u.Identifier == Roster.Terminators
                            ? Math.Min(rule.Resist + 10, CombatRules.ResistLimit) : rule.Resist;
                        if (resist > 0 || wrathActive) resistance[u.EntityId] = resist;
                        if (vowEligible) area.Use(this, dm.StatsHandle, u.EntityId, CombatRules.AreaTaken);
                        taken.Use(this, dm.StatsHandle, u.EntityId,
                            trained && discipline ? rule.Incoming*CombatRules.DisciplineTaken : rule.Incoming);
                        float sideSpeed = Roster.SidegradeSpeed(u.Identifier);
                        float pursuit = rule.Speed > 1 && Advancing(u.EntityId) ? rule.Speed : 1f;
                        float moveSpeed = Math.Min(CombatRules.PursuitLimit, pursuit * sideSpeed);
                        if(trained && advance)moveSpeed*=CombatRules.AdvanceSpeed;
                        if(wrath)moveSpeed*=CombatRules.WrathSpeed;
                        if (moveSpeed > 1)
                            speed.Use(this, u.StatsHandle, u.EntityId, moveSpeed);
                        if (vowEligible) Protect(dm);
                        if (champion || Castellan(u.Identifier)) SoloHealth(u,dm,champion);
                        if (pulse && rule.Healing) Litany(u, dm);
                        Equip(u, dm, rule, auraEligible ? marker : 0, marshal?.EntityId == u.EntityId ? duel : 0, unitVow,wrath);
                    }
                    catch (Exception ex) { Note("unit", "Unit scan: " + ex.GetBaseException().Message); }
                }
                if (lastVow != vow || aura!=lastAuras)
                {
                    lastVow = vow;lastAuras=aura;
                    Plugin.Info($"[Combat] player={(int)Side} vow={vow} units={roster.Count} weapons={visited.Count} aura={aura}");
                }
            }
            finally { RetireStats(); RetireProtection(); RetireSidearms(); RetireVitality(); }
        }

        private bool Advancing(int id)
        {
            try
            {
                var ai = battle._behaviourSystem;
                return ai != null &&
                    ((ai.TryGetCurrentCombatState(id, out var state) && state == UnitStateType.MoveAndMelee) ||
                      (ai.IsTryingToAttackInMelee(id, out int enemy) && enemy > 0));
            }
            catch (Exception ex) { Note("advance", "Melee pursuit unavailable: " + ex.GetBaseException().Message); return false; }
        }

        private sealed record Ward(DamageModelId Id, int Entity, Effects? Original, Effects Private, int Frame);
        private readonly Dictionary<Identity, Ward> guards = new();
        private readonly List<Identity> removed = new();

        private void Protect(DamageModel dm)
        {
            try
            {
                // Even if the original list belongs to a shared template, no
                // other faction can inherit this private status immunity.
                var prior = dm.StatusEffectTypeImmunity;
                var key = Identity.Of(dm.StatsHandle);
                if (guards.TryGetValue(key, out var active) && active.Private.Pointer == prior?.Pointer &&
                    active.Id == dm.DamageModelId && active.Entity == dm.EntityId)
                {
                    guards[key] = active with { Frame = frame };
                    return;
                }
                if (prior != null && (prior.Count > 128 || prior.Contains(StatusEffectType.Electrocuted_Psyker))) return;
                var local = new Effects();
                if (prior != null) for (int i=0; i<prior.Count; ++i) local.Add(prior[i]);
                local.Add(StatusEffectType.Electrocuted_Psyker);
                dm.StatusEffectTypeImmunity = local;
                if (dm.StatusEffectTypeImmunity?.Pointer == local.Pointer)
                {
                    guards[key] = new(dm.DamageModelId, dm.EntityId, prior, local, frame);
                    Note("psyker", "Private Electrocuted_Psyker immunity verified.", false);
                }
            }
            catch (Exception ex) { Note("psyker-fault", "Psyker resistance: " + ex.GetBaseException().Message); }
        }

        private void RetireProtection()
        {
            removed.Clear();
            foreach (var (key, ward) in guards)
            {
                if (ward.Frame == frame) continue;
                removed.Add(key);
                try
                {
                    if (!combat.TryGetDamageModel(ward.Id, out var dm) || dm == null ||
                        dm.EntityId != ward.Entity || Identity.Of(dm.StatsHandle) != key ||
                        dm.StatusEffectTypeImmunity?.Pointer != ward.Private.Pointer) continue;
                    // If other statuses have changed since acquisition, only
                    // remove our own entry from the private list.
                    var list = ward.Private;
                    int n = ward.Original?.Count ?? 0;
                    bool same = n < 128 && list.Count == n + 1 && list[n] == StatusEffectType.Electrocuted_Psyker;
                    for (int i = 0; same && i < n; i++) same = list[i] == ward.Original![i];
                    if (same) dm.StatusEffectTypeImmunity = ward.Original!;
                    else list.Remove(StatusEffectType.Electrocuted_Psyker);
                }
                catch (Exception ex) { Note("psyker-undo", "Psyker list retirement: " + ex.GetBaseException().Message); }
            }
            foreach (var key in removed) guards.Remove(key);
        }

        private readonly record struct Vitality(DamageModelId Id,int Entity,string Unit,int Original,int Applied);
        private readonly Dictionary<Identity, Vitality> vitality = new();

        private bool ResizeHealth(DamageModel dm, Health hp, int target)
        {
            if (!(hp.Current > 0 && hp.Current <= hp.Max) || !float.IsFinite(hp.Max) ||
                !(Math.Abs(hp.Current - dm.CurrentHealth) <= .5f && Math.Abs(hp.Max - dm.MaxHealth) <= .5f)) return false;
            var next = hp;
            next.BaseMax = target;
            next.IsDirty = true;
            new FinalizeHealthSystem.UpdateValueProcess(1f).Execute(ref next);
            if (next._baseMax != target || !(next.Max > 0 && float.IsFinite(next.Max))) return false;
            if (target > hp._baseMax)
            {
                float ceiling=hp._baseMax==700&&target==2800?4f:3.5f;
                if (next.Max <= hp.Max || next.Max > hp.Max * ceiling + 1) return false;
            }
            else if (next.Max >= hp.Max) return false;
            next.Current = next.Max * (hp.Current / hp.Max);
            next.IsDirty = true;
            return Write(dm.StatsHandle, hp, next);
        }

        private void SoloHealth(Unit u,DamageModel dm,bool champion)
        {
            string label=champion?"champion":"castellan";
            try
            {
                if (u.Members == null || u.Members.Count != 1 || u.Members[0].IsAttached ||
                    u.Members[0].IsDead || u.Members[0].IsDying ||
                    units.IsUnitAttachedToAnotherUnit(u.EntityId, out _, out _) ||
                    units.IsAnotherUnitAttached(u.EntityId, out _, out _) ||
                    !Read(dm.StatsHandle, out Health hp)) return;
                int stock=u.Data.GetMaxHealth();
                int target=champion ? CombatRules.ChampionLimit(stock,hp._baseMax,1,false)
                    : CombatRules.CastellanLimit(stock,hp._baseMax,1,false);
                if (target == 0) return;
                if (ResizeHealth(dm, hp, target))
                {
                    vitality[Identity.Of(dm.StatsHandle)] = new(dm.DamageModelId,u.EntityId,u.Identifier,hp._baseMax,target);
                    Note(label,$"Single {label} health {hp._baseMax}->{target} (wound ratio retained) entity={u.EntityId}.",false);
                }
                else Note(label+"-write",label+" health not verified.");
            }
            catch (Exception ex) { Note(label+"-hp",label+" health: "+ex.GetBaseException().Message); }
        }

        private void RetireVitality()
        {
            removed.Clear();
            foreach (var (key, boost) in vitality)
            {
                try
                {
                    if (roster.TryGetValue(boost.Entity, out var pair) && pair.Unit.Identifier == boost.Unit &&
                        pair.Model.DamageModelId == boost.Id && Identity.Of(pair.Model.StatsHandle) == key) continue;
                    // Transfer of a living unit: remove only our own base, never
                    // restore a stale health snapshot or resurrect a dead unit.
                    if (combat.TryGetDamageModel(boost.Id, out var dm) && dm != null && dm.EntityId == boost.Entity &&
                        Identity.Of(dm.StatsHandle) == key && Read(dm.StatsHandle, out Health hp) &&
                        hp._baseMax == boost.Applied && hp.Current > 0 && dm.CurrentHealth > 0 &&
                        !ResizeHealth(dm, hp, boost.Original))
                    {
                        Note("hp-undo", "Single-member health retirement deferred.");
                        continue;
                    }
                    removed.Add(key);
                }
                catch (Exception ex) { Note("hp-retire", "Single-member health retirement: " + ex.GetBaseException().Message); }
            }
            foreach (var id in removed) vitality.Remove(id);
        }

        private void Litany(Unit u, DamageModel dm)
        {
            try
            {
                if (!u.Data.IsHeroUnit && Triad.Find(u.Identifier)==null && dm.Tag is not (Kind.LightInfantry or Kind.Infantry or Kind.HeavyInfantry)) return;
                float healing = CombatRules.Heal(dm.CurrentHealth, dm.GetMaxHealthWithCurrentMembers());
                if (healing > 0) combat.ApplyHealing(dm.DamageModelId, healing, UnitAttachmentTargeting.MainOnly);
            }
            catch (Exception ex) { Note("healing", "Litany healing: " + ex.GetBaseException().Message); }
        }

        // Resolve each gun's own target, never the vehicle's main target or a ground aim point.
        private bool CloseArmoured(Unit shooter,int id)
        {
            if(id<=0)return false;
            if(!units.TryGetUnit(id,out Unit target)){
                if(!units.TryGetMember(id,out var member)||member==null||member.EntityId!=id||
                   member.IsDead||member.IsDying||member.IsAttached)return false;
                id=member.UnitEntityId;
                if(!units.TryGetUnit(id,out target))return false;
            }
            if(target==null||target.EntityId!=id||target.IsMarkedForDelayedDeath||
               target.BattleSlotId==Side||(int)target.BattleSlotId<=0||
               !battle._battleParticipantSystem.IsEnemy(Side,target.BattleSlotId)||
               battle._battleParticipantSystem.IsNeutral(Side,target.BattleSlotId)||
               !combat.TryGetDamageModel(target.DamageModelId,out var enemy)||enemy==null||
               enemy.DamageModelId!=target.DamageModelId||enemy.EntityId!=id||enemy.BattleSlotId!=target.BattleSlotId||
               !(enemy.CurrentHealth>0)||!float.IsFinite(enemy.CurrentHealth)||enemy.Invulnerable||
               enemy.Tag is not (Kind.HeavyInfantry or Kind.LightVehicle or Kind.Vehicle or Kind.HeavyVehicle))return false;
            var from=shooter.Position;
            var to=target.Position;
            float dx=from.X-to.X,dy=from.Y-to.Y;
            return dx*dx+dy*dy<=18f*18f;
        }

        private readonly Dictionary<Identity,(int Owner,int Vow,float Scale,long Due)> championSamples=new();
        private int sampleCount;

        // Observe the verified weapon before its first write, then one second
        // after a stable profile. The game's cached value can still be dirty.
        private void ObserveChampion(DamageModel dm,WeaponModel w,int vow,float scale)
        {
            if(sampleCount>=12)return;
            try
            {
                var h=w.StatsHandle;
                var key=Identity.Of(h);
                int owner=dm.EntityId,tick=battle.CurrentTick;
                bool first=!championSamples.TryGetValue(key,out var old) || old.Owner!=owner;
                if(first || old.Vow!=vow || old.Scale!=scale)
                {
                    championSamples[key]=(owner,vow,scale,(long)tick+frequency);
                    if(!first)return;
                }
                else
                {
                    if(old.Due>tick)return;
                    championSamples[key]=(owner,vow,scale,long.MaxValue);
                }
                sampleCount++;
                string health=Read(dm.StatsHandle,out Health hp,observe:true)
                    ?FormattableString.Invariant($"{hp.Current:G7}/{hp.Max:G7}")+(hp.IsDirty?"[dirty]":""):"unavailable";
                Plugin.Info($"[BT Champion] entity={owner} tick={tick} hz={frequency} vow={vow} "+
                    $"phase={(first?"first-weapon-read":"follow-up")} weapon={w.Identifier} type={w.WeaponType} "+
                    $"stats={key.Id}:{key.Generation} enabled={w.Enabled} blockedStyle={w.DisabledInCombatStyle} "+
                    $"hp={health} base/cache: damage={damage.Snapshot(this,h)} hero={hero.Snapshot(this,h)} "+
                    $"ap={penetration.Snapshot(this,h)} rate={rate.Snapshot(this,h)}");
            }
            catch(Exception ex){Note("champion-snapshot","Champion readback unavailable: "+ex.GetBaseException().Message);}
        }

        private void Equip(Unit u, DamageModel dm, CombatRules rule, int marker, int duel, int vow,bool wrath=false)
        {
            weapons.Clear();
            combat.FillAllWeaponIdsInto(u.EntityId, WeaponIterationMode.IncludeMembers, weapons, true);
            if (weapons.Count is < 0 or > 256) return;
            string role=Role(u.Identifier);
            Roster.WeaponProfile(role, out float blade, out int ap, out float gun);
            bool closeCombat = u.Identifier is Roster.Crusaders or Roster.Brethren or Roster.Champion;
            bool refit=Roster.IsArmorRefit(u.Identifier);
            bool assault=u.Identifier is Roster.Outriders or Roster.Redemptor or Roster.Terminators;
            sidearms.Clear();
            bool bladeReady = false;
            for (int i=0; i<weapons.Count; ++i)
            {
                var id = weapons[i];
                if (id == WeaponModelId.Invalid || !combat._weaponModels.TryGetActive(id, out var w) ||
                    w == null || w.ModelId != id || w.ParentId != WeaponModelId.Invalid ||
                    w.DamageModelId != dm.DamageModelId || w.SourceUnitEntityId != u.EntityId ||
                    !Physical(w.Identifier) || w.OwnerIdentifier?.Contains("_one_shot") == true) continue;
                if (w.OwningEntityId != u.EntityId &&
                    (!u.TryGetMember(w.OwningEntityId, out var member) || member == null ||
                     member.EntityId != w.OwningEntityId || member.UnitEntityId != u.EntityId ||
                     member.IsDead || member.IsDying || member.IsAttached)) continue;
                bool melee = w.WeaponType is CombatInteractionType.Melee or CombatInteractionType.Charge;
                if (!melee && w.WeaponType is not (CombatInteractionType.Ranged or CombatInteractionType.SecondaryRanged)) continue;
                var h = w.StatsHandle;
                if (!Alive(h)) continue;
                var key = Identity.Of(h);
                if (key == Identity.Of(dm.StatsHandle) || key == Identity.Of(u.StatsHandle) ||
                    key != Identity.Of(combat.GetWeaponStatsHandle(id)) || !visited.Add(key)) continue;
                int target = 0;
                if ((marker > 0 || duel > 0 || refit) && w.CurrentTargets?.Count > 0)
                {
                    try { combat.GetCurrentWeaponTargetInfo(id, out target, out _); }
                    catch (Exception ex) { Note("aim", "Weapon target: " + ex.GetBaseException().Message); }
                }
                bool striking=melee && duel>0 && target==duel;
                var profile = striking
                    ? CombatRules.For(vow, OfficerAura.Marshal, false, true) : rule;
                float support=CombatRules.Offence(melee?profile.Melee:profile.Ranged,marker>0&&marker==target,striking);
                float multiplier=(melee?blade:gun)*support;
                int owner = u.EntityId;
                if(refit){
                    if(melee)continue;
                    bool boosted=false;
                    try{boosted=w.Enabled && CloseArmoured(u,target);}
                    catch(Exception ex){Note("refit","Refit range unavailable: "+ex.GetBaseException().Message);}
                    // Mutually exclusive absolute factors; do not stack the long-range penalty.
                    damage.Use(this,h,owner,boosted ? 1.18f : gun);
                    if(boosted)penetration.Use(this,h,owner,1);
                    continue;
                }
                if(assault)multiplier=Math.Min(CombatRules.AttackLimit,multiplier);
                // The timed strategy stacks after the support and duel caps.
                if(wrath && melee)multiplier*=CombatRules.WrathMelee(vow);
                // Eight models share the ordinary buffs. Limit their combined
                // weapon factor after Wrath, not the engine's research or rate.
                if(melee&&u.Identifier==Roster.Crusaders)multiplier=Math.Min(multiplier,wrath?1.45f:1.20f);
                if(u.Identifier==Roster.Champion)ObserveChampion(dm,w,vow,multiplier);
                damage.Use(this, h, owner, multiplier);
                if (!melee)
                {
                    if (closeCombat) sidearms.Add(w);
                    continue;
                }
                if (closeCombat && w.WeaponType == CombatInteractionType.Melee && w.Enabled &&
                    w.DisabledInCombatStyle != CombatStyle.Melee) bladeReady = true;
                rate.Use(this, h, owner, rule.Rate);
                penetration.Use(this, h, owner, ap + profile.Pierce + (wrath?CombatRules.WrathPierce:0));
                if(Roster.IsVowEligible(role))hero.Use(this, h, owner, rule.Hero);
                heavy.Use(this, h, owner, rule.Heavy);
                lightTank.Use(this, h, owner, rule.Heavy);
                tank.Use(this, h, owner, rule.Heavy);
                heavyTank.Use(this, h, owner, rule.Heavy);
            }
            var behaviour = battle._behaviourSystem;
            if (!bladeReady || sidearms.Count == 0 || behaviour == null ||
                u.Data.DefaultStyle != CombatStyle.Melee || u.Data.CombatStyleChange != CombatStyleChange.Forbidden ||
                !behaviour.TryGetCurrentCombatStyle(u.EntityId, out var style) || style != CombatStyle.Melee ||
                units.IsUnitAttachedToAnotherUnit(u.EntityId, out _, out _) ||
                units.IsAnotherUnitAttached(u.EntityId, out _, out _)) return;
            foreach (var sidearm in sidearms) Holster(sidearm);
        }

        // Honour the engine's melee stance rather than repeatedly incrementing
        // its disable counter. Never suppress the only usable class of weapon.
        private readonly List<WeaponModel> sidearms = new();
        private readonly record struct Sidearm(WeaponModelId Id, int Owner, CombatStyle Prior, int Frame);
        private readonly Dictionary<Identity, Sidearm> holstered = new();

        private void Holster(WeaponModel w)
        {
            var key = Identity.Of(w.StatsHandle);
            if (holstered.TryGetValue(key, out var prior))
            {
                if (prior.Id == w.ModelId && prior.Owner == w.SourceUnitEntityId &&
                    w.DisabledInCombatStyle == CombatStyle.Melee)
                    holstered[key] = prior with { Frame = frame };
                return;
            }
            if (w.DisabledInCombatStyle != CombatStyle.None) return;
            holstered[key] = new(w.ModelId, w.SourceUnitEntityId, w.DisabledInCombatStyle, frame);
            w.DisabledInCombatStyle = CombatStyle.Melee;
            if (w.DisabledInCombatStyle == CombatStyle.Melee)
                Note("holstered", "Private sidearm disabled in verified melee stance.", false);
        }

        private void RetireSidearms()
        {
            removed.Clear();
            foreach (var (key, slot) in holstered)
            {
                if (slot.Frame == frame) continue;
                removed.Add(key);
                try
                {
                    if (combat._weaponModels.TryGetActive(slot.Id, out var w) && w != null &&
                        w.ModelId == slot.Id && w.SourceUnitEntityId == slot.Owner && Identity.Of(w.StatsHandle) == key &&
                        w.DisabledInCombatStyle == CombatStyle.Melee) w.DisabledInCombatStyle = slot.Prior;
                }
                catch (Exception ex) { Note("sidearm-undo", "Sidearm retirement: " + ex.GetBaseException().Message); }
            }
            foreach (var id in removed) holstered.Remove(id);
        }

        private static bool Physical(string? id) => id != null &&
            (id.StartsWith("wpn_spm_", StringComparison.Ordinal) || id.StartsWith("wpn_bt_", StringComparison.Ordinal)) &&
            !id.Contains("_abi") && !id.Contains("grenade") && !id.Contains("_one_shot") && !id.Contains("_overcharge");
    }
}
