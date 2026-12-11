using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached LAB-06C observation of one ordered terrestrial route.
/// Bottlenecks are reference-scale minima, not settled throughput, especially
/// for repeated traversals. No tariffs, congestion, consolidation or market.</summary>
public sealed record SuefPhysicalRouteFreightObservation(
    IReadOnlyList<PhysicalTacticalEdgeId> Crossings, ulong FreeCostMicro,
    ulong LegacyBottleneckCargoMicro, ulong UniversalBottleneckCargoMicro);

/// <summary>Read existing immutable transport records; do not add activated
/// project money to committed investment a second time. Caller must bind
/// inventory and scout to the same physical world; this experimental API
/// does not establish authoritative world provenance.</summary>
public static class SuefPhysicalRouteFreightProbe
{
    public static SuefPhysicalRouteFreightObservation Observe(
        SuefPhysicalInfrastructureCandidate footprintProvider,
        SuefMovementExplorationCandidate scout,
        IReadOnlyList<PhysicalTacticalTileId> route,
        PhysicalTransportInfrastructureRuntimeState inventory)
    {
        ArgumentNullException.ThrowIfNull(footprintProvider);
        ArgumentNullException.ThrowIfNull(scout);
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(inventory);
        if (!inventory.IsInitialized || route.Count < 2)
            throw new ArgumentException("An initialized inventory and a nonempty crossing route are required.");
        var rows = inventory.Edges.ToDictionary(e => e.Edge);
        var crossings = new List<PhysicalTacticalEdgeId>(route.Count - 1);
        ulong cost = 0UL, legacyMin = ulong.MaxValue, universalMin = ulong.MaxValue;
        for (int i = 1; i < route.Count; i++)
        {
            var edge = footprintProvider.KnownFootprint(scout, new[] { route[i - 1], route[i] }).Single();
            if (!rows.TryGetValue(edge, out var row) || row.CargoMicroAtReferenceLoad == ulong.MaxValue)
                throw new ArgumentException("Route requires a finite physical land crossing in the inventory.", nameof(inventory));
            ulong committed = row.CommittedInvestmentMoneyMicro.GetValueOrDefault();
            ulong legacy = FoundationPhysicalAuthoritativeTransportProjector.EffectiveReferenceCargo(row);
            ulong universal = committed == 0UL ? row.CargoMicroAtReferenceLoad :
                FoundationLogisticsCapitalComparisonPreview.ProjectUniversalFiniteReferenceCargo(
                    row.CargoMicroAtReferenceLoad, committed, row.NaturalConstructionCostMoneyMicro!.Value);
            cost = checked(cost + FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(row));
            legacyMin = Math.Min(legacyMin, legacy);
            universalMin = Math.Min(universalMin, universal);
            crossings.Add(edge);
        }
        return new(Array.AsReadOnly(crossings.ToArray()), cost, legacyMin, universalMin);
    }
}
