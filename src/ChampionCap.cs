using System;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using KingArt.BattleLib.Control.Actions;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Data.Conditions;
using KingArt.Data;
using KingArt.ListWrapper;
using Status=KingArt.BattleLib.Production.ProductionOptionModel.ProductionOptionStatus;
using CountCondition = KingArt.BattleLib.Data.Conditions.HasUnitAmountConditionSimulationData;

namespace BlackTemplars;

internal static class ChampionCap
{
    private const string LimitId = "bt_champion_field_and_queue";
    private static int errors;
    private static WeakReference? championBattle;
    private static int championTick=-1;

    internal static void Install(Harmony h)
    {
        var research = Plugin.Kit.GetType("DoW4.ModKit.Data.FactionResearch", true)!;
        var gate = AccessTools.Method(research, "GateRecruit", new[] {
            typeof(string), typeof(string), typeof(UnitBuildOptionData), typeof(UnitBuildOptionSimulationData)
        }) ?? throw new MissingMethodException("ModKit.GateRecruit");
        h.Patch(gate, postfix: new HarmonyMethod(typeof(ChampionCap), nameof(PairConditions)));
        h.Patch(AccessTools.Method(typeof(StartProductionAction), "Execute", Type.EmptyTypes),
            prefix: new HarmonyMethod(typeof(ChampionCap), nameof(BeforeOrder)));
    }

    // GateRecruit receives a private clone pair, after the stock requirements
    // and any research gates are present. Never add to a donor's shared list.
    internal static void PairConditions(string __0, string __1, UnitBuildOptionData __2,
        UnitBuildOptionSimulationData __3, ref bool __result)
    {
        if (!__result || __1 != Roster.Champion) return;
        try
        {
            if (!Integrity.Same(__0, Plugin.Pack)) return;
            if (__2.Id != Roster.Barracks + "_" + Roster.Champion ||
                __2.Unit?.Identifier != Roster.Champion || __3.UnitIdentifier != Roster.Champion ||
                __2.SimulationData?.Pointer != __3.Pointer || __3.SpawnsBuildingInsteadOfUnit)
                throw new InvalidOperationException("Mismatched private recruit");
            var sourceUi = __2.Conditions;
            var sourceSim = __3.Conditions;
            int n = sourceUi?.Count ?? 0;
            if (n != (sourceSim?.Length ?? 0))
                throw new InvalidOperationException("Unpaired recruit conditions");

            var ui = new ConditionDataList {
                _list = new Il2CppSystem.Collections.Generic.List<AbstractConditionConfigData>()
            };
            var sim = new Il2CppReferenceArray<AbstractConditionData>(n + 1);
            for (int i = 0; i < n; i++)
            {
                if (sourceSim![i].UniqueId == LimitId && sourceUi![i].Id == LimitId) return;
                ui.Add(sourceUi![i]);
                sim[i] = sourceSim[i];
            }
            var limit = new CountCondition {
                UniqueId = LimitId, UnitIdentifier = Roster.Champion, Source = CountCondition.UnitSource.All,
                Amount = 1, Comparison = CountCondition.CompareType.LessThan
            };
            sim[n] = limit;
            ui.Add(new HasUnitAmountConditionData {
                Id = LimitId, SimulationData = limit, UnitData = __2.Unit, DisplayInToolTip = true,
                OnlyDisplayTooltipWhenConditionFail = true, DisplayInTooltipIfOtherConditionsAreMet = true
            });
            __2.Conditions = ui;
            __3.Conditions = sim;
            __2.HideIfConditionsFail = false;
            if (__2.Conditions.Count != n + 1 || __3.Conditions.Length != n + 1 ||
                __3.Conditions[n].UniqueId != LimitId || __2.Conditions[n].Id != LimitId || __2.HideIfConditionsFail)
                throw new InvalidOperationException("Condition readback failed");
            Plugin.Info("Champion: paired field + queue limit (per player, < 1).");
        }
        catch (Exception e)
        {
            __result = false; // Kit drops only this recruit, not the entire barracks.
            Plugin.Warn("Champion not published: " + e.GetBaseException().Message);
        }
    }

    // Re-read the simulation at command execution, before resource expenditure.
    // Native counts are player-wide and include orders at other barracks. No
    // local reservation survives a cancellation, a death, or a new skirmish.
    internal static bool BeforeOrder(StartProductionAction __instance)
    {
        if (!Session.Active) return true;
        bool controlled = false;
        try
        {
            var side = __instance._battleSlotId;
            var battle = Session.Battle;
            if (battle == null || (int)side <= 0 || (int)side != Session.Slot || battle._isMultiplayerGame)
                return true;
            var production = battle._productionSystem;
            if (!production.TryGetActiveProductionOption(__instance._productionOptionId, out var option) ||
                option?.Identifier == null) return true;
            string id=option.Identifier;
            var offer=Triad.Find(id);
            if(Triad.Primary(id))return false;
            if(id==Roster.Donor(Roster.Helbrecht)||id==Roster.Donor(Roster.Grimaldus)||id=="unit_spm_phoboscptuniq_default"){
                controlled=true;
                return Session.Hero==Roster.Helbrecht && id==Roster.Donor(Session.Hero) &&
                    battle._unitSystem.GetUnitCountForBattleSlotWithIdentifier(side,id)==0 &&
                    production.GetUnitInProductionCountForBattleSlotWithIdentifier(side,id)==0;
            }
            if (id!=Roster.Champion && offer==null)return true;
            controlled = true;
            var producer = production.GetProductionProvider(option.ProductionProviderId);
            if(producer==null||producer.EntityId!=__instance._entityId||producer.BattleSlotId!=side)return false;
            if(offer!=null)return !option.SpawnsBuildingInsteadOfUnit&&option.Status==Status.Visible&&
                (int)option.ConditionsModelId>=0&&battle._conditionSystem.IsConditionValid(option.ConditionsModelId)&&
                Commissions.CanOrder(battle,side,__instance._entityId,offer);
            // Both barracks can see an empty queue before the native count is updated.
            if(championTick==battle.CurrentTick&&ReferenceEquals(championBattle?.Target,battle))return false;
            if(battle._unitSystem.GetUnitCountForBattleSlotWithIdentifier(side,Roster.Champion)!=0||
               production.GetUnitInProductionCountForBattleSlotWithIdentifier(side,Roster.Champion)!=0)return false;
            championBattle=new WeakReference(battle);
            championTick=battle.CurrentTick;
            return true;
        }
        catch (Exception e)
        {
            if (errors++ < 3) Plugin.Warn("Unique order check: " + e.GetBaseException().Message);
            return !controlled;
        }
    }
}
