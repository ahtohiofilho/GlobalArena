using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Stable commodity identities for the twenty-item local economy.
/// Existing wood/stone/crop IDs 1–8 are retained. Geological IDs are
/// deliberately distinct from economic IDs and worker occupations.</summary>
public static class FoundationMineralCommodityCatalog
{
    public const uint FirstMineralCommodity = 9U;
    public const uint LastMineralCommodity = 20U;

    public static IReadOnlyList<FoundationMineralId> Minerals { get; } =
        Array.AsReadOnly(Enum.GetValues<FoundationMineralId>());

    public static IReadOnlyList<CommodityId> Commodities { get; } =
        Array.AsReadOnly(Minerals.Select(CommodityFor).ToArray());

    public static CommodityId CommodityFor(FoundationMineralId mineral)
    {
        if (!Enum.IsDefined(mineral))
            throw new ArgumentOutOfRangeException(nameof(mineral));
        return new CommodityId(checked(FirstMineralCommodity + (uint)mineral - 1U));
    }

    public static bool TryGetMineral(CommodityId commodity, out FoundationMineralId mineral)
    {
        mineral = default;
        if (!commodity.IsValid || commodity.Value < FirstMineralCommodity ||
            commodity.Value > LastMineralCommodity) return false;
        mineral = (FoundationMineralId)(commodity.Value - FirstMineralCommodity + 1U);
        return Enum.IsDefined(mineral);
    }
}
