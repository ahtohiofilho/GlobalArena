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

    public static FoundationActivityCommodityDemandPolicy Create(IEnumerable<CommodityId> commodities)
    {
        ArgumentNullException.ThrowIfNull(commodities);
        var items = commodities.ToArray();
        return new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>()
                .SelectMany(profile => items.Select(item =>
                    new FoundationActivityCommodityDemandCoefficient(profile, item, UnitDemandMicro))));
    }
}
