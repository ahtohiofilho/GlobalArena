using System.Collections.ObjectModel;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Internal input to the read-side adapter. Seller/buyer must come from
// the actual independently verified allocation at the eventual close.
// Goods are converted by the same cargo policy, not by the viewer.
internal sealed record FoundationMixedTradeDelivery(
    ulong Ordinal, CivilizationId Seller, CivilizationId Buyer,
    PhysicalTacticalTileId Source, PhysicalTacticalTileId Destination,
    CommodityId Commodity, ulong GoodsMicro, FoundationSpillMixedRoute Route)
{
    internal FoundationCoastalRouteResult? AutonomyRoute { get; init; }
}

/// <summary>Server-only mixed presentation derivation. The verified sale
/// phase is responsible for production, demand, prices and settlement;
/// this adapter re-audits actual route evidence and filters by real
/// buyer/seller BEFORE aggregation. It cannot publish a closed cycle.
/// No market clearing, new route search, treasury or authority mutation.</summary>
internal static class FoundationMixedTradeParticipantProjection
{
    internal static IReadOnlyDictionary<CivilizationId,
        IReadOnlyList<FoundationMixedTradeGeometrySegment>> FromDeliveries(
        WorldState freightSource, WorldGenerationResult world,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography fine,
        FoundationGameplayEconomicConfiguration policy,
        IEnumerable<FoundationMixedTradeDelivery> deliveries, uint crossingMultiplier = 4U,
        IReadOnlyDictionary<CivilizationId, FoundationSpillMixedFreightPreview>? auditedOpeningGraphs = null,
        IReadOnlyDictionary<CivilizationId, FoundationMaritimeLegIndex>? auditedAutonomyIndices = null)
    {
        ArgumentNullException.ThrowIfNull(freightSource);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(deliveries);
        var participants = freightSource.Civilizations.Civilizations.OrderBy(c => c.Value).ToArray();
        var roster = participants.ToHashSet();
        var rows = deliveries.ToArray();
        var cargo = policy.Settlement.Cargo;
        if (rows.Any(r => r is null || r.Ordinal == 0UL || r.GoodsMicro == 0UL ||
                !roster.Contains(r.Seller) || !roster.Contains(r.Buyer) ||
                !cargo.Commodities.Contains(r.Commodity) || !r.Source.IsValid || !r.Destination.IsValid ||
                r.Source.FineGoldbergParameters != incidence.Refinement.FineParameters ||
                r.Destination.FineGoldbergParameters != incidence.Refinement.FineParameters) ||
            rows.Select(r => r.Ordinal).Distinct().Count() != rows.Length ||
            rows.Any(r => (r.AutonomyRoute is not null) != (auditedAutonomyIndices is not null)))
            throw new InvalidOperationException("Mixed participant projection requires real unique delivery identities.");

        var byOrdinal = rows.ToDictionary(r => r.Ordinal);
        var perParticipant = participants.ToDictionary(c => c,
            _ => new List<FoundationMixedTradeGeometrySegment>());
        foreach (var seller in rows.GroupBy(r => r.Seller).OrderBy(g => g.Key.Value))
        {
            // Derive the seller's graph from the actual signed freight
            // snapshot; do not trust a caller-provided graph or its tolls.
            var graph = auditedOpeningGraphs is null
                ? FoundationSpillMixedFreightPreview.FromSnapshot(freightSource,
                    world, incidence, fine, policy.OperatingTransport, policy.MonetaryConstruction,
                    seller.Key, crossingMultiplier)
                : auditedOpeningGraphs[seller.Key];
            if (graph.QuotedSeller != seller.Key ||
                graph.Topology.FineParameters != incidence.Refinement.FineParameters)
                throw new InvalidOperationException("Participant projection requires the audited seller graph.");
            FoundationMixedRouteAuditResult audit;
            if (auditedAutonomyIndices is not null)
            {
                var index = auditedAutonomyIndices[seller.Key];
                if (!ReferenceEquals(index.Graph, graph))
                    throw new InvalidOperationException("Participant projection must use the same frozen nonlinear graph.");
                audit = FoundationMixedRouteAuditor.AuditAutonomy(index, cargo.CargoUnitCode,
                    seller.Select(r => new FoundationAutonomyDeliveryEvidence(r.Ordinal, r.Commodity,
                        cargo.CargoMicro(r.Commodity, r.GoodsMicro), cargo.CargoUnitCode,
                        FoundationMixedLocation.Ground(r.Source.FineStrategicCellId),
                        FoundationMixedLocation.Ground(r.Destination.FineStrategicCellId), r.AutonomyRoute!)));
            }
            else
                audit = FoundationMixedRouteAuditor.Audit(graph, cargo.CargoUnitCode,
                    seller.Select(r => new FoundationMixedDeliveryEvidence(r.Ordinal, r.Commodity,
                        cargo.CargoMicro(r.Commodity, r.GoodsMicro), cargo.CargoUnitCode,
                        FoundationMixedLocation.Ground(r.Source.FineStrategicCellId),
                        FoundationMixedLocation.Ground(r.Destination.FineStrategicCellId), r.Route)));
            foreach (var participant in participants)
            {
                // Self-trade is included exactly once. A toll owner who
                // is neither buyer nor seller does not acquire visibility.
                var visibleLoads = audit.Deliveries.Where(d =>
                    byOrdinal[d.DeliveryOrdinal].Seller == participant ||
                    byOrdinal[d.DeliveryOrdinal].Buyer == participant)
                    .SelectMany(d => d.Steps.Select(step => new FoundationMixedDirectedCargoLoad(
                        step.From, step.To, step.Kind, d.Commodity, d.CargoMicro))).ToArray();
                if (visibleLoads.Length == 0) continue;
                perParticipant[participant].AddRange(
                    FoundationMixedTradeGeometry.Project(graph, incidence, visibleLoads));
            }
        }

        var result = new Dictionary<CivilizationId, IReadOnlyList<FoundationMixedTradeGeometrySegment>>();
        foreach (var participant in participants)
        {
            // Seller-specific tolls do not change the physical geometry.
            // Merge coincident half-reaches across sellers, after privacy.
            var segments = perParticipant[participant].GroupBy(s => (s.A, s.B))
                .OrderBy(g => g.Key.A.Kind).ThenBy(g => g.Key.A.Ordinal)
                .ThenBy(g => g.Key.B.Kind).ThenBy(g => g.Key.B.Ordinal)
                .Select(g =>
                {
                    var items = g.SelectMany(s => s.ByCommodity).GroupBy(c => c.Commodity)
                        .OrderBy(i => i.Key.Value)
                        .Select(i => new FoundationMixedTradeCommodityCargo(i.Key,
                            i.Aggregate(0UL, (sum, c) => checked(sum + c.CargoMicro)))).ToArray();
                    return new FoundationMixedTradeGeometrySegment(g.Key.A, g.Key.B,
                        items.Aggregate(0UL, (sum, c) => checked(sum + c.CargoMicro)),
                        Array.AsReadOnly(items));
                }).ToArray();
            result.Add(participant, Array.AsReadOnly(segments));
        }
        return new ReadOnlyDictionary<CivilizationId, IReadOnlyList<FoundationMixedTradeGeometrySegment>>(result);
    }

    // Record equality does not compare nested IReadOnlyList contents.
    // Replay must compare actual ordered anchors, quantities and items.
    internal static bool Identical(
        IReadOnlyDictionary<CivilizationId, IReadOnlyList<FoundationMixedTradeGeometrySegment>>? received,
        IReadOnlyDictionary<CivilizationId, IReadOnlyList<FoundationMixedTradeGeometrySegment>>? derived)
    {
        if (received is null || derived is null || received.Count != derived.Count) return false;
        foreach (var (participant, expected) in derived)
        {
            if (!received.TryGetValue(participant, out var actual) || actual.Count != expected.Count) return false;
            for (int i = 0; i < expected.Count; i++)
            {
                var a = actual[i]; var b = expected[i];
                if (a.A != b.A || a.B != b.B || a.TotalCargoMicro != b.TotalCargoMicro ||
                    !a.ByCommodity.SequenceEqual(b.ByCommodity)) return false;
            }
        }
        return true;
    }
}
