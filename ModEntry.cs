using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;

namespace BrilliantScarfRevert;

/// <summary>
/// Mod entry point. The game's ModManager discovers this class through
/// <see cref="ModInitializerAttribute"/> and calls <see cref="Initialize"/> once,
/// before content models (ModelDb) and localization tables are loaded.
///
/// Stability design ("defence in depth"): the revert is enforced by three independent
/// layers, each installed and verified separately. If one layer cannot be installed
/// (for example after a game update renamed a member), the remaining layers still keep
/// the relic at the 5th-card threshold instead of silently losing the effect.
///   1. CanonicalVars    - the relic's "Cards" var is created with 5 instead of 6.
///   2. DynamicVarsGuard - every read of a BrilliantScarf's DynamicVars re-asserts Cards = 5,
///                         so another mod or a later mutation cannot leave it at 6.
///   3. LocalizationGuard - after all loc tables (base + mods + PCK) are merged, the
///                         description text is re-asserted to the 5th-card wording.
/// </summary>
[ModInitializer(nameof(Initialize))]
public static class ModEntry
{
    public const string ModId = "BrilliantScarfRevert";

    /// <summary>
    /// The threshold Brilliant Scarf used before the v0.113.0 beta nerf
    /// (the 5th card played from hand each turn is free).
    /// </summary>
    public const int RevertedCardCount = 5;

    private const int LayerCount = 3;

    /// <summary>Resolved at startup; null when the game renamed/moved the relic class.</summary>
    public static Type? BrilliantScarfType { get; private set; }

    public static void Initialize()
    {
        var harmony = new Harmony(ModId);
        var active = new List<string>();
        var failed = new List<string>();

        // Layer 1: canonical "Cards" var starts at 5 instead of 6.
        Apply("CanonicalVars", () =>
        {
            BrilliantScarfType = FindBrilliantScarfType();
            if (BrilliantScarfType == null)
            {
                throw new TypeLoadException("BrilliantScarf (RelicModel) was not found in sts2.dll");
            }

            var getter = BrilliantScarfType
                .GetProperty("CanonicalVars", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?
                .GetGetMethod(nonPublic: true)
                ?? throw new MissingMethodException("BrilliantScarf.CanonicalVars getter was not found");

            harmony.Patch(getter, postfix: new HarmonyMethod(typeof(RelicValuePatches), nameof(RelicValuePatches.CanonicalVarsPostfix)));
        }, active, failed);

        // Layer 2: every DynamicVars read of a BrilliantScarf re-asserts Cards = 5.
        Apply("DynamicVarsGuard", () =>
        {
            var getter = typeof(RelicModel)
                .GetProperty("DynamicVars", BindingFlags.Instance | BindingFlags.Public)?
                .GetGetMethod()
                ?? throw new MissingMethodException("RelicModel.DynamicVars getter was not found");

            harmony.Patch(getter, postfix: new HarmonyMethod(typeof(RelicValuePatches), nameof(RelicValuePatches.DynamicVarsPostfix)));
        }, active, failed);

        // Layer 3: after base + mod loc tables are merged, re-assert the description text.
        Apply("LocalizationGuard", () =>
        {
            var setLanguage = typeof(LocManager)
                .GetMethod("SetLanguageInternal", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingMethodException("LocManager.SetLanguageInternal was not found");

            harmony.Patch(setLanguage, postfix: new HarmonyMethod(typeof(LocalizationPatch), nameof(LocalizationPatch.SetLanguageInternalPostfix)));
        }, active, failed);

        if (failed.Count == 0)
        {
            Log.Info($"[{ModId}] Active: {active.Count}/{LayerCount} protection layers installed ({string.Join(", ", active)}). " +
                     $"Brilliant Scarf threshold = {RevertedCardCount}.");
        }
        else
        {
            Log.Error($"[{ModId}] Partially active: {active.Count}/{LayerCount} layers installed ({string.Join(", ", active)}); " +
                      $"failed: {string.Join(", ", failed)}. The revert still works as long as at least one value layer (CanonicalVars or DynamicVarsGuard) is active.");
        }
    }

    private static void Apply(string name, Action install, List<string> active, List<string> failed)
    {
        try
        {
            install();
            active.Add(name);
        }
        catch (Exception ex)
        {
            failed.Add(name);
            Log.Error($"[{ModId}] Could not install protection layer '{name}': {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static Type? FindBrilliantScarfType()
    {
        var assembly = typeof(RelicModel).Assembly;
        var type = assembly.GetType("MegaCrit.Sts2.Core.Models.Relics.BrilliantScarf", throwOnError: false);
        if (type != null)
        {
            return type;
        }

        // Fallback if a future update moved the class to another namespace: search by simple name.
        try
        {
            foreach (var candidate in assembly.GetTypes())
            {
                if (candidate.Name == "BrilliantScarf" && typeof(RelicModel).IsAssignableFrom(candidate))
                {
                    return candidate;
                }
            }
        }
        catch (ReflectionTypeLoadException ex)
        {
            foreach (var candidate in ex.Types)
            {
                if (candidate != null && candidate.Name == "BrilliantScarf" && typeof(RelicModel).IsAssignableFrom(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }
}
