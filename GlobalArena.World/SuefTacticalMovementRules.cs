namespace GlobalArena.World;

public enum SuefTacticalCrossingKind : byte
{
    Ordinary, River
}

/// <summary>Provisional ordinal effort for the LAB-04 land scout.
/// No physical fields, discharge, regional ownership, or time conversion.
/// An effort is not a turn, economic transport cost or military rule.</summary>
public static class SuefTacticalMovementRules
{
    public static int? EntryEffort(SuefTerrainKind terrain) => terrain switch
    {
        SuefTerrainKind.AridPlain or SuefTerrainKind.GrasslandPlain => 1,
        SuefTerrainKind.ForestPlain or SuefTerrainKind.FrozenPlain or
            SuefTerrainKind.AridHill or SuefTerrainKind.GrasslandHill or
            SuefTerrainKind.AridHighland or SuefTerrainKind.VegetatedHighland => 2,
        SuefTerrainKind.ForestHill or SuefTerrainKind.FrozenHill or
            SuefTerrainKind.FrozenHighland or SuefTerrainKind.Wetland => 3,
        SuefTerrainKind.RockyMountain or SuefTerrainKind.FrozenMountain => 4,
        SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater => null,
        _ => throw new ArgumentOutOfRangeException(nameof(terrain))
    };

    // Symmetric terrain transition avoids a direction-specific natural edge
    // cost. A visible river has one fixed additive crossing effort, not
    // a continuous width or runoff penalty.
    public static int? StepEffort(SuefTerrainKind from, SuefTerrainKind to,
        SuefTacticalCrossingKind crossing)
    {
        int extra = crossing switch
        {
            SuefTacticalCrossingKind.Ordinary => 0,
            SuefTacticalCrossingKind.River => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(crossing))
        };
        int? a = EntryEffort(from), b = EntryEffort(to);
        return a.HasValue && b.HasValue ? Math.Max(a.Value, b.Value) + extra : null;
    }
}
