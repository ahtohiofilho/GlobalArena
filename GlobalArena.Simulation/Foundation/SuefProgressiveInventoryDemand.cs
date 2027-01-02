using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// ECON-DEMAND-02: detached basic-material candidate. Thresholds are supplied
// from the actual L1 capital references at integration, not hardcoded money.
// Keep the existing integral and per-asset aggregation. No runtime selection.
internal static class SuefProgressiveInventoryDemand
{
    internal static FoundationInventoryDemandPolicy Basic(ulong primaryL1, ulong roadL1)
    {
        if (primaryL1 == 0UL || roadL1 == 0UL)
            throw new ArgumentException("Positive primitive capital references required.");
        FoundationInventoryDemandTransition Link(FoundationInventoryDemandSource source,
            uint item, ulong threshold, ulong rate) =>
            new(source, new CommodityId(item), threshold, threshold, rate);
        return new FoundationInventoryDemandPolicy(
            Array.Empty<FoundationInventoryDemandCoefficient>(),
            new[]
            {
                Link(FoundationInventoryDemandSource.Agriculture, 1U, primaryL1, 100_000UL),
                Link(FoundationInventoryDemandSource.Agriculture, 2U, primaryL1, 100_000UL),
                Link(FoundationInventoryDemandSource.Forestry, 2U, primaryL1, 50_000UL),
                Link(FoundationInventoryDemandSource.Stone, 1U, primaryL1, 50_000UL),
                Link(FoundationInventoryDemandSource.GroundLogistics, 1U, roadL1, 50_000UL),
                Link(FoundationInventoryDemandSource.GroundLogistics, 2U, roadL1, 100_000UL)
            }, allowProgressiveThresholds: true);
    }
}
