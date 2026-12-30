using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace GlobalArena.Godot;

/// <summary>
/// Presentation-only civilization identity. Owner IDs come exclusively from
/// the authoritative census; these tokens do not establish sovereignty,
/// occupation, diplomacy, or any simulation rule.
/// </summary>
public static class GaCivilizationVisualIdentity
{
    // Stable ID order, append rather than reorder. The first three map tokens
    // preserve the existing contract. IDs 4–7 cover the current new-game menu.
    // Flag ink is a stronger, controlled rendition of the same identity hue,
    // not an independent civilization assignment.
    private static readonly (string Name, Color Map, Color Flag)[] Tokens =
    {
        ("RED",    new Color("#ed5252"), new Color("#c32d3e")),
        ("BLUE",   new Color("#398bf2"), new Color("#245c98")),
        ("GREEN",  new Color("#43ca63"), new Color("#23734c")),
        ("VIOLET", new Color("#a66de5"), new Color("#78439c")),
        ("GOLD",   new Color("#e5b938"), new Color("#e5b52b")),
        ("CYAN",   new Color("#39b9c5"), new Color("#238e9f")),
        ("ORANGE", new Color("#e7893d"), new Color("#db7928"))
    };

    private static bool HasToken(ulong civilizationId) =>
        civilizationId >= 1UL && civilizationId <= (ulong)Tokens.Length;

    public static Color ColorFor(ulong civilizationId) =>
        HasToken(civilizationId) ? Tokens[(int)civilizationId - 1].Map : GaVisualFoundation.Muted;

    public static string EnglishNameFor(ulong civilizationId) =>
        HasToken(civilizationId) ? Tokens[(int)civilizationId - 1].Name : "UNASSIGNED";

    internal static readonly Color FlagWhite = new("#f3f0e7");
    internal static readonly Color FlagBlack = new("#242933");

    // Entire supported civilization color repertoire plus two neutrals.
    // The generator must still enforce contrast and visible identity.
    internal static IReadOnlyList<Color> FlagPalette { get; } =
        Array.AsReadOnly(Tokens.Select(t => t.Flag)
            .Concat(new[] { FlagWhite, FlagBlack }).ToArray());

    internal static Color FlagColorFor(ulong civilizationId) =>
        HasToken(civilizationId) ? Tokens[(int)civilizationId - 1].Flag :
            throw new ArgumentOutOfRangeException(nameof(civilizationId),
                "A flag requires a registered civilization identity.");

    // Presence only, never sovereignty. A mixed node has no single owner.
    internal static readonly Color MixedSiteColor = new("#a3a3a3");

    internal static Color SiteColor(IEnumerable<ulong> civilizationIds)
    {
        var owners = civilizationIds.Distinct().Take(2).ToArray();
        if (owners.Length == 0) throw new ArgumentException("An occupied site needs a civilization.");
        return owners.Length == 1 ? ColorFor(owners[0]) : MixedSiteColor;
    }

    internal static void ExerciseSiteColorContract()
    {
        if (SiteColor(new ulong[] { 1, 1, 1 }) != new Color("#ed5252") ||
            SiteColor(new ulong[] { 2 }) != new Color("#398bf2") ||
            SiteColor(new ulong[] { 3, 3 }) != new Color("#43ca63") ||
            SiteColor(new ulong[] { 1, 2 }) != MixedSiteColor ||
            SiteColor(new ulong[] { 2, 1, 1 }) != MixedSiteColor ||
            SiteColor(new ulong[] { 2, 3 }) != MixedSiteColor ||
            SiteColor(new ulong[] { 4, 7 }) != MixedSiteColor)
            throw new InvalidOperationException("Civilization site color contract failed.");

        var owners = Enumerable.Range(1, 7).Select(i => (ulong)i).ToArray();
        if (owners.Select(ColorFor).Distinct().Count() != owners.Length ||
            owners.Select(EnglishNameFor).Distinct().Count() != owners.Length ||
            owners.Any(id => EnglishNameFor(id) == "UNASSIGNED" ||
                ColorFor(id) == GaVisualFoundation.Muted ||
                SiteColor(new[] { id, id }) != ColorFor(id)) ||
            FlagPalette.Count != owners.Length + 2 ||
            FlagPalette.Distinct().Count() != FlagPalette.Count ||
            owners.Any(id => !FlagPalette.Contains(FlagColorFor(id)) ||
                FlagColorFor(id) == FlagWhite || FlagColorFor(id) == FlagBlack) ||
            ColorFor(0) != GaVisualFoundation.Muted ||
            ColorFor(8) != GaVisualFoundation.Muted ||
            EnglishNameFor(8) != "UNASSIGNED")
            throw new InvalidOperationException("Civilization flag palette contract failed.");

        foreach (ulong unknown in new[] { 0UL, 8UL, ulong.MaxValue })
        {
            try
            {
                _ = FlagColorFor(unknown);
                throw new InvalidOperationException("Unregistered civilization received a flag color.");
            }
            catch (ArgumentOutOfRangeException) { }
        }
    }
}
