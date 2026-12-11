using GlobalArena.World;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

/// <summary>LAB-08B test-only monetary routing proof. An explicit subset of
/// the physical inventory is quoted; absent, unknown and non-land links
/// cannot be traversed. Reuse the existing monetary route tree, not the
/// tactical movement effort or another shortest-path implementation.
/// No persistent cache, world signature, tariffs or runtime provider.</summary>
internal static class SuefMonetaryRoutingAudit
{
    private static Dictionary<ulong, List<FoundationPhysicalTradeRouteCandidatePlanner.GraphEdge>> Prepare(
        StrategicTopology topology, SuefPhysicalInfrastructureCandidate footprint,
        SuefMovementExplorationCandidate scout, PhysicalTransportInfrastructureRuntimeState inventory)
    {
        var graph = new Dictionary<ulong, List<FoundationPhysicalTradeRouteCandidatePlanner.GraphEdge>>();
        foreach (var row in inventory.Edges.OrderBy(e => e.Edge.FineStrategicEdgeId.Value))
        {
            ulong ordinal = row.Edge.FineStrategicEdgeId.Value;
            if (row.Edge.FineGoldbergParameters != topology.Parameters || ordinal == 0 ||
                ordinal > (ulong)topology.Edges.Count ||
                row.CargoMicroAtReferenceLoad == ulong.MaxValue ||
                row.ExternalTariffMicroPerWholeCargoUnit != 0)
                throw new ArgumentException("Only explicit finite, zero-toll physical rows are supported.");
            var edge = topology.Edges[checked((int)ordinal - 1)];
            var a = new PhysicalTacticalTileId(topology.Parameters, edge.IncidentCellIds[0]);
            var b = new PhysicalTacticalTileId(topology.Parameters, edge.IncidentCellIds[1]);
            if (!scout.KnownStepEffort(a, b).HasValue) continue;
            if (footprint.KnownFootprint(scout, new[] { a, b }).Single() != row.Edge)
                throw new InvalidOperationException("Physical quote identity mismatch.");
            ulong rate = FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(row);
            if (rate == 0) throw new InvalidOperationException("Nonpositive crossing quote.");
            void Add(ulong from, ulong to)
            {
                if (!graph.TryGetValue(from, out var list)) graph.Add(from, list = new());
                list.Add(new(to, row.Edge, rate, 0UL, null));
            }
            Add(a.FineStrategicCellId.Value, b.FineStrategicCellId.Value);
            Add(b.FineStrategicCellId.Value, a.FineStrategicCellId.Value);
        }
        return graph;
    }

    internal static void Run(SuefRetentionIntegratedCandidate surface,
        SuefPhysicalInfrastructureCandidate footprint, SuefMovementExplorationCandidate scout)
    {
        var topology = surface.Source.World.PhysicalTopology;
        PhysicalTacticalTileId Id(StrategicCellId t) => new(topology.Parameters, t);
        var known = scout.KnownTiles.ToArray();
        var position = scout.Position;
        int steps = scout.StepCount;
        var knownIds = known.Select(t => t.FineStrategicCellId).ToHashSet();
        // Find an actual completely known terrestrial triangle in the
        // already explored fixture. No geometry generation or synthetic edge.
        PhysicalTacticalTileId[] triangle = Array.Empty<PhysicalTacticalTileId>();
        foreach (var a in known)
        {
            var neighbors = topology.Cells[checked((int)a.FineStrategicCellId.Value - 1)].AdjacentCellIds
                .Where(knownIds.Contains).Where(b => scout.KnownStepEffort(a, Id(b)).HasValue)
                .OrderBy(b => b.Value).ToArray();
            foreach (var b in neighbors)
            {
                var c = neighbors.FirstOrDefault(c => c.Value > b.Value &&
                    scout.KnownStepEffort(Id(b), Id(c)).HasValue);
                if (!c.IsValid) continue;
                triangle = new[] { a, Id(b), Id(c) };
                break;
            }
            if (triangle.Length != 0) break;
        }
        Assert.Equal(3, triangle.Length);
        var source = triangle[0]; var middle = triangle[1]; var target = triangle[2];
        var ab = Assert.Single(footprint.KnownFootprint(scout, new[] { source, middle }));
        var bc = Assert.Single(footprint.KnownFootprint(scout, new[] { middle, target }));
        var ac = Assert.Single(footprint.KnownFootprint(scout, new[] { source, target }));
        PhysicalTransportEdgeRuntimeRecord Row(PhysicalTacticalEdgeId edge, ulong rate) =>
            new(edge, PhysicalTransportOwnershipKind.NoInfrastructure, null, rate, 1_000_000UL, 0UL, 100UL);
        var natural = PhysicalTransportInfrastructureRuntimeState.CreateInitial(new[]
        {
            Row(ab, 1_000_000UL), Row(bc, 1_000_000UL), Row(ac, 1_500_000UL)
        });
        var seller = new CivilizationId(1UL);
        var upgraded = natural.RecordMoneyInvestment(seller, ab, 300UL)
            .RecordMoneyInvestment(seller, bc, 300UL);
        ulong Node(PhysicalTacticalTileId t) => t.FineStrategicCellId.Value;
        int Index(PhysicalTacticalTileId t) => checked((int)Node(t));
        var first = FoundationPhysicalTradeRouteCandidatePlanner.RouteFrom(Node(source), seller,
            Prepare(topology, footprint, scout, natural), topology.Cells.Count);
        var second = FoundationPhysicalTradeRouteCandidatePlanner.RouteFrom(Node(source), seller,
            Prepare(topology, footprint, scout, upgraded), topology.Cells.Count);
        var direct = FoundationPhysicalTradeRouteCandidatePlanner.Reconstruct(source, target, first);
        var detour = FoundationPhysicalTradeRouteCandidatePlanner.Reconstruct(source, target, second);
        Assert.Equal(new[] { source, target }, direct);
        Assert.Equal(triangle, detour);
        Assert.Equal(1_500_000UL, first.TotalRate[Index(target)]);
        Assert.Equal(1_000_000UL, second.TotalRate[Index(target)]);
        Assert.Equal(500_000UL, second.TotalRate[Index(middle)]);
        Assert.Equal(new[] { source, middle },
            FoundationPhysicalTradeRouteCandidatePlanner.Reconstruct(source, middle, second));
        Assert.Equal(0UL, second.TotalRate[Index(source)]);
        Assert.Equal(new[] { source },
            FoundationPhysicalTradeRouteCandidatePlanner.Reconstruct(source, source, second));
        Assert.Equal(second.TotalRate[Index(target)],
            SuefPhysicalRouteFreightProbe.Observe(footprint, scout, detour, upgraded).FreeCostMicro);
        // Same geometry, changed committed stock: build a new frozen quote
        // and tree. The old tree remains the old quote, never a current answer.
        Assert.Equal(1_500_000UL, first.TotalRate[Index(target)]);
        var partial = PhysicalTransportInfrastructureRuntimeState.CreateInitial(new[] { Row(ab, 1_000_000UL) });
        var disconnected = FoundationPhysicalTradeRouteCandidatePlanner.RouteFrom(Node(source), seller,
            Prepare(topology, footprint, scout, partial), topology.Cells.Count);
        Assert.Equal(ulong.MaxValue, disconnected.TotalRate[Index(target)]);
        // Unknown terrain cannot become traversable merely because it has
        // an inventory row. A fresh scout outside the triangle's neighborhood
        // uses the identical quoted stock but lacks knowledge of the links.
        var far = topology.Cells.First(c => surface.SurfaceAt(c.Id) == FoundationFineSurfaceKind.Land &&
            !triangle.Any(t => t.FineStrategicCellId == c.Id ||
                c.AdjacentCellIds.Contains(t.FineStrategicCellId)));
        var fresh = new SuefMovementExplorationCandidate(surface, Id(far.Id), scout.RiverCutoffRaw);
        Assert.Empty(Prepare(topology, footprint, fresh, upgraded));
        Assert.Equal(known, scout.KnownTiles.ToArray());
        Assert.Equal(position, scout.Position);
        Assert.Equal(steps, scout.StepCount);
        Assert.Equal(0L, footprint.TotalCompletedCapital);
        Console.WriteLine($"LAB08B natural_rate={first.TotalRate[Index(target)]} upgraded_rate={second.TotalRate[Index(target)]} natural_edges={direct.Length-1} upgraded_edges={detour.Length-1} targets_shared=2 unknown_excluded=true");
    }
}
