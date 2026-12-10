namespace GlobalArena.World;

// Diagnostic artwork only. All paths are normalized around a tile center;
// their shapes depend solely on the discrete terrain enum, not raw fields.
internal static class SuefRetentionReviewGlyphs
{
    internal readonly record struct Glyph(string Path, string Fill, string Stroke);
    private static readonly Glyph[] None = Array.Empty<Glyph>();
    private static readonly Glyph[] Forest =
    {
        new("M-7 4 L-4 -3 L-1 4 Z M-4 4 V7 M-1 3 L3 -6 L7 3 Z M3 3 V7", "#183f30", "#e0edcf")
    };
    private static readonly Glyph[] Hill =
    {
        new("M-9 4 Q-5 -5 0 3 Q5 -8 9 4 Z", "#4e5941", "#f2e6c8")
    };
    private static readonly Glyph[] ForestHill =
    {
        new("M-9 6 Q-5 0 0 5 Q5 -3 9 6", "none", "#f2e6c8"),
        new("M-6 1 L-3 -5 L0 1 Z M-3 1 V3 M1 0 L4 -7 L7 0 Z M4 0 V3", "#183f30", "#e0edcf")
    };
    private static readonly Glyph[] Highland =
    {
        new("M-9 5 L-5 -3 L4 -3 L9 5 Z", "#6b5847", "#f2e6c8"),
        new("M-5 -3 H4", "none", "#f2e6c8")
    };
    private static readonly Glyph[] Mountain =
    {
        new("M-10 6 L-3 -8 L2 0 L5 -5 L10 6 Z", "#3f4950", "#f4f0e9"),
        new("M-6 -2 L-3 -8 L0 -3 L-3 -4 Z M3 -1 L5 -5 L7 -1 L5 -2 Z", "#f4f0e9", "#f4f0e9")
    };
    private static readonly Glyph[] Wetland =
    {
        new("M-8 6 Q-4 4 0 6 T8 6 M-8 9 Q-4 7 0 9 T8 9", "none", "#c9e8dc"),
        new("M-5 3 V-5 M-5 -1 L-8 -4 M-5 -2 L-2 -6 M3 3 V-7 M3 -2 L0 -5 M3 -3 L6 -6", "none", "#183f30")
    };

    internal static IReadOnlyList<Glyph> For(SuefTerrainKind terrain) => terrain switch
    {
        SuefTerrainKind.ForestPlain => Forest,
        SuefTerrainKind.ForestHill => ForestHill,
        SuefTerrainKind.AridHill or SuefTerrainKind.GrasslandHill or SuefTerrainKind.FrozenHill => Hill,
        SuefTerrainKind.AridHighland or SuefTerrainKind.VegetatedHighland or SuefTerrainKind.FrozenHighland => Highland,
        SuefTerrainKind.RockyMountain or SuefTerrainKind.FrozenMountain => Mountain,
        SuefTerrainKind.Wetland => Wetland,
        _ => None
    };
}
