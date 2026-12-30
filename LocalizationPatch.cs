using System.Collections.Generic;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;

namespace BrilliantScarfRevert;

/// <summary>
/// Layer 3 of the revert: the relic's description has the card number hard-coded
/// ("the 6th card ..."), so the text is shipped twice:
///   - primary path: the mod PCK merges localization/&lt;lang&gt;/relics.json into the "relics" table
///     (ModManager.GetModdedLocTables), which works without any patch;
///   - guard path (this class): after the game has merged base + all mod tables for a language,
///     the entry is compared against the embedded expected text and re-asserted when it differs
///     (e.g. another mod overriding the same key later, or the PCK failing to mount).
/// </summary>
internal static class LocalizationPatch
{
    private static readonly HashSet<string> VerifiedLanguages = new HashSet<string>();
    private static readonly HashSet<string> HealedLanguages = new HashSet<string>();

    /// <summary>
    /// Postfix for <c>LocManager.SetLanguageInternal(string language, Dictionary&lt;string, LocTable&gt; tables, ...)</c>.
    /// Uses <c>__args</c> instead of named parameters so a parameter rename in a game update does not break it.
    /// </summary>
    public static void SetLanguageInternalPostfix(object[]? __args)
    {
        if (__args == null)
        {
            return;
        }

        string? language = null;
        Dictionary<string, LocTable>? tables = null;
        foreach (var arg in __args)
        {
            if (arg is string s)
            {
                language = s;
            }
            else if (arg is Dictionary<string, LocTable> d)
            {
                tables = d;
            }
        }

        if (language == null || tables == null)
        {
            return;
        }

        bool changed = EnforceDescription(tables, language, out string? before);
        if (changed)
        {
            if (HealedLanguages.Add(language))
            {
                Log.Warn($"[{ModEntry.ModId}] Localization self-heal for '{language}': description was '{before ?? "<missing>"}', restored to the 5th-card text.");
            }
        }
        else if (VerifiedLanguages.Add(language) && tables.TryGetValue(Descriptions.LocTableName, out var table) && table != null && table.HasEntry(Descriptions.Key))
        {
            Log.Info($"[{ModEntry.ModId}] Localization verified for '{language}': Brilliant Scarf description already shows the 5th-card text.");
        }
    }

    /// <summary>
    /// Ensures <c>tables["relics"]["BRILLIANT_SCARF.description"]</c> equals the expected text for
    /// <paramref name="language"/>. Returns true when the entry had to be written.
    /// </summary>
    internal static bool EnforceDescription(Dictionary<string, LocTable> tables, string language, out string? before)
    {
        before = null;
        if (!tables.TryGetValue(Descriptions.LocTableName, out var relicTable) || relicTable == null)
        {
            return false;
        }

        if (!Descriptions.ByLanguage.TryGetValue(language, out var expected))
        {
            return false; // unknown/new language: leave whatever the table has
        }

        try
        {
            before = relicTable.HasEntry(Descriptions.Key) ? relicTable.GetRawText(Descriptions.Key) : null;
            if (before == expected)
            {
                return false;
            }

            relicTable.MergeWith(new Dictionary<string, string> { [Descriptions.Key] = expected });
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] Localization check skipped for '{language}': {ex.Message}");
            return false;
        }
    }
}
