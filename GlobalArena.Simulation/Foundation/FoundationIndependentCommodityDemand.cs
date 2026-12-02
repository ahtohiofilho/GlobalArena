using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Independent basal worker demand. Every registered commodity
/// receives one unit per standard full worker-turn, in every activity.
/// Adding a commodity cannot rescale existing demand. Temporal presence,
/// individual multipliers and future additive inventory sources remain
/// separate from this configuration.</summary>
public static class FoundationIndependentCommodityDemand
{
    public const ulong UnitDemandMicro = 1_000_000UL;

    // Fixed catalog calibration: 6 x 30, 2 x 24, 12 x 1 = 240 weights.
    // 33,333 micro-units per weight keeps exact 75/20/5 shares and
    // total 7.999920 units (nearest lower exact equal-within-group scale to 8).
    public const ulong PrimitiveWeightMicro = 33_333UL;

    public static ulong PrimitiveIntensityMicro(CommodityId commodity)
    {
        if (!commodity.IsValid) throw new ArgumentException("Invalid commodity.", nameof(commodity));
        return commodity.Value switch
        {
            1U or 2U => 24UL * PrimitiveWeightMicro,
            >= 3U and <= 8U => 30UL * PrimitiveWeightMicro,
            >= 9U and <= 20U => PrimitiveWeightMicro,
            _ => throw new ArgumentOutOfRangeException(nameof(commodity))
        };
    }

    public static FoundationActivityCommodityDemandPolicy CreatePrimitive(IEnumerable<CommodityId> commodities) =>
        CreateWithIntensity(commodities, PrimitiveIntensityMicro);

    // R238E.6E candidate D, expressed in the existing SUEF coordinates.
    // No normalization, nutrition conversion or implicit default migration.
    public const ulong BalancedBasicReferenceOutputMicro = 2_000_000UL;

    public static FoundationActivityCommodityDemandPolicy CreateBalancedCandidate(IEnumerable<CommodityId> commodities)
    {
        ArgumentNullException.ThrowIfNull(commodities);
        var items = commodities.ToArray();
        if (!items.Select(c => c.Value).OrderBy(v => v)
            .SequenceEqual(Enumerable.Range(1, 20).Select(v => (uint)v)))
            throw new ArgumentException("Balanced candidate requires the complete twenty-item catalog.", nameof(commodities));
        return CreateWithIntensity(items, item => checked(PrimitiveIntensityMicro(item) *
            (item.Value <= 2U ? 2UL : 1UL)));
    }

    public static FoundationActivityCommodityDemandPolicy Create(IEnumerable<CommodityId> commodities) =>
        CreateWithIntensity(commodities, _ => UnitDemandMicro);

    private static FoundationActivityCommodityDemandPolicy CreateWithIntensity(
        IEnumerable<CommodityId> commodities, Func<CommodityId, ulong> intensity)
    {
        ArgumentNullException.ThrowIfNull(commodities);
        var items = commodities.ToArray();
        return new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>()
                .SelectMany(profile => items.Select(item =>
                    new FoundationActivityCommodityDemandCoefficient(profile, item, intensity(item)))));
    }
}
