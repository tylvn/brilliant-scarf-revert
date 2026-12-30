using System.Collections.Generic;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;

namespace BrilliantScarfRevert;

/// <summary>
/// Value layers of the revert. v0.113.0 (Beta) nerfed Brilliant Scarf by changing its canonical
/// "Cards" dynamic var from 5 to 6. Every part of the relic's logic reads <c>DynamicVars.Cards</c>:
///   - ShouldModifyCost: free card when CardsPlayedThisTurn == Cards.BaseValue - 1
///   - ShowCounter / UpdateDisplay: counter runs until CardsPlayedThisTurn &lt; Cards.IntValue
///
/// Layer 1 (<see cref="CanonicalVarsPostfix"/>) lowers the freshly created CardsVar(6) to 5 in place.
/// Layer 2 (<see cref="DynamicVarsPostfix"/>) re-asserts 5 on every DynamicVars read of a BrilliantScarf,
/// so a later overwrite by another mod (or any code path that bypasses CanonicalVars) self-heals.
/// Both layers allocate nothing on the hot path and keep no per-combat state.
/// </summary>
internal static class RelicValuePatches
{
    private static bool _canonicalVarMissingLogged;
    private static bool _runtimeVerifiedLogged;
    private static bool _selfHealLogged;

    /// <summary>
    /// Layer 1 postfix for <c>BrilliantScarf.CanonicalVars</c> getter.
    /// The getter returns a compiler-generated single-element list (an IReadOnlyList), so it is
    /// walked by index: no enumerator, no replacement list, no extra DynamicVar.
    /// </summary>
    public static void CanonicalVarsPostfix(IEnumerable<DynamicVar>? __result)
    {
        if (__result == null)
        {
            return;
        }

        if (__result is IReadOnlyList<DynamicVar> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (TrySetThreshold(list[i]))
                {
                    return;
                }
            }
        }
        else
        {
            foreach (var variable in __result)
            {
                if (TrySetThreshold(variable))
                {
                    return;
                }
            }
        }

        if (!_canonicalVarMissingLogged)
        {
            _canonicalVarMissingLogged = true;
            Log.Warn($"[{ModEntry.ModId}] CanonicalVars has no '{CardsVar.defaultName}' var (game changed?); relying on the DynamicVars guard instead.");
        }
    }

    /// <summary>
    /// Layer 2 postfix for <c>RelicModel.DynamicVars</c> getter. Cheap for every other relic
    /// (a single type check); for BrilliantScarf it guarantees the Cards var is 5 whenever read.
    /// </summary>
    public static void DynamicVarsPostfix(RelicModel? __instance, DynamicVarSet? __result)
    {
        if (__instance == null || __result == null || !IsBrilliantScarf(__instance))
        {
            return;
        }

        bool healed = EnforceCardsVar(__result, out decimal previous);
        if (healed && !_selfHealLogged)
        {
            _selfHealLogged = true;
            Log.Warn($"[{ModEntry.ModId}] Self-heal: BrilliantScarf's Cards var was {previous}, restored to {ModEntry.RevertedCardCount} (another mod or a later mutation had changed it).");
        }

        if (!_runtimeVerifiedLogged && __result.TryGetValue(CardsVar.defaultName, out var cards) && cards != null && cards.BaseValue == ModEntry.RevertedCardCount)
        {
            _runtimeVerifiedLogged = true;
            Log.Info($"[{ModEntry.ModId}] Runtime check passed: BrilliantScarf.DynamicVars.Cards = {cards.IntValue} (5th-card threshold is active).");
        }
    }

    /// <summary>
    /// Sets the "Cards" var of <paramref name="vars"/> to the reverted threshold if needed.
    /// Returns true when the value had to be changed; <paramref name="previous"/> receives the old value.
    /// </summary>
    internal static bool EnforceCardsVar(DynamicVarSet vars, out decimal previous)
    {
        previous = 0m;
        if (!vars.TryGetValue(CardsVar.defaultName, out var variable) || variable == null)
        {
            return false;
        }

        if (variable.BaseValue == ModEntry.RevertedCardCount)
        {
            return false;
        }

        previous = variable.BaseValue;
        variable.BaseValue = ModEntry.RevertedCardCount;
        return true;
    }

    private static bool TrySetThreshold(DynamicVar? variable)
    {
        if (variable == null || variable.Name != CardsVar.defaultName)
        {
            return false;
        }

        // Fresh, owner-less CardsVar from CanonicalVars: lower the value and reuse the instance.
        if (variable.BaseValue != ModEntry.RevertedCardCount)
        {
            variable.BaseValue = ModEntry.RevertedCardCount;
        }

        return true;
    }

    private static bool IsBrilliantScarf(RelicModel relic)
    {
        var type = ModEntry.BrilliantScarfType;
        return type != null ? relic.GetType() == type : relic.GetType().Name == "BrilliantScarf";
    }
}
