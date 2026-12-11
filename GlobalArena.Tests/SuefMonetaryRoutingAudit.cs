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
        // The market must consume the selected monetary witnesses, not
        // the manually supplied LAB08A route. Use a second scout on the
        // same physical world, with a reached producer and known triangle.
        var producerScout = new SuefMovementExplorationCandidate(surface, source, scout.RiverCutoffRaw);
        Assert.Equal(SuefExplorationStepResult.Moved, producerScout.TryStep(middle));
        Assert.Equal(SuefExplorationStepResult.Moved, producerScout.TryStep(target));
        var item = new CommodityId(1U);
        var buyer = new CivilizationId(2UL);
        var lot = new FoundationPhysicalSupplyLot(source, seller,
            PhysicalWorkerOccupation.Agriculture, item, 1, 1_000_000UL);
        var demand = new[]
        {
            new FoundationPhysicalCommodityDemandLine(source, seller, item, 1, 1_000_000UL),
            new FoundationPhysicalCommodityDemandLine(middle, buyer, item, 1, 4_000_000UL),
            new FoundationPhysicalCommodityDemandLine(target, seller, item, 1, 8_000_000UL),
            new FoundationPhysicalCommodityDemandLine(target, buyer, item, 1, 8_000_000UL)
        };
        var cargo = new FoundationCommodityCargoConversionPolicy("suef-lab08c-vector", new[]
        {
            new FoundationCommodityCargoConversion(item, 1_000_000UL)
        });
        var loadProbe = new SuefPhysicalLoadProbe(surface, scout.RiverCutoffRaw);
        var prepared = new SuefPreparedLandTopology(surface);
        (ulong Remote, ulong Middle, ulong Target, ulong Traversed) Evaluate(
            PhysicalTransportInfrastructureRuntimeState stock, bool improved)
        {
            var tree = FoundationPhysicalTradeRouteCandidatePlanner.RouteFrom(Node(source), seller,
                Prepare(topology, footprint, producerScout, stock), topology.Cells.Count);
            var routes = new[] { middle, target }.ToDictionary(t => t,
                t => (IReadOnlyList<PhysicalTacticalTileId>)
                    FoundationPhysicalTradeRouteCandidatePlanner.Reconstruct(source, t, tree));
            Assert.Equal(improved ? detour : direct, routes[target].ToArray());
            var deliveries = SuefTerrestrialMarketBoundaryProbe.AllocateWitnessedLot(
                footprint, producerScout, stock, lot, demand, routes, cargo, 0U);
            Assert.Equal(1_000_000UL, deliveries.Aggregate(0UL, (sum,d) => checked(sum + d.GoodsMicro)));
            Assert.Equal(1_000_000UL, deliveries.Aggregate(0UL, (sum,d) => checked(sum + d.CargoMicro)));
            Assert.All(deliveries, d => Assert.Equal(tree.TotalRate[Index(d.Destination)], d.FreeFreightRateMicro));
            ulong CargoAt(PhysicalTacticalTileId tile) => deliveries.Where(d => d.Destination == tile)
                .Aggregate(0UL, (sum,d) => checked(sum + d.CargoMicro));
            ulong middleCargo = CargoAt(middle), targetCargo = CargoAt(target);
            Assert.True(middleCargo > 0UL && targetCargo > 0UL && CargoAt(source) > 0UL);
            var legs = deliveries.Where(d => d.PhysicalRoute.Count > 1)
                .Select(d => new SuefGroundCargoLeg(d.PhysicalRoute, d.CargoMicro)).ToArray();
            var projected = loadProbe.ProjectWithConsolidation(producerScout, legs, Array.Empty<SuefAquaticCargoLeg>());
            FoundationLogisticsResourceKey Key(PhysicalTacticalEdgeId edge) =>
                new(FoundationLogisticsResourceKind.GroundCrossing, edge.FineStrategicEdgeId.Value);
            var loads = projected.Finite.ToDictionary(d => d.Resource, d => d.CargoMicro);
            Assert.Equal(2, loads.Count);
            Assert.Equal(improved ? checked(middleCargo + targetCargo) : middleCargo, loads[Key(ab)]);
            Assert.Equal(improved ? targetCargo : 0UL, loads.GetValueOrDefault(Key(bc)));
            Assert.Equal(improved ? 0UL : targetCargo, loads.GetValueOrDefault(Key(ac)));
            ulong traversed = loads.Values.Aggregate(0UL, (sum,x) => checked(sum + x));
            Assert.Equal(checked(middleCargo + (improved ? 2UL : 1UL) * targetCargo), traversed);
            // Frozen free rates are whole-edge micro-money, whereas the
            // existing mixed-resource profile stores doubled half-rate units.
            // Congestion/consolidation update only after allocation.
            var profiles = stock.Edges.Select(row =>
            {
                ulong rate = checked(2UL * FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(row));
                return new FoundationLogisticsResourceProfile(Key(row.Edge), rate, rate,
                    row.CargoMicroAtReferenceLoad, 50_000U,
                    row.CommittedInvestmentMoneyMicro.GetValueOrDefault(), row.NaturalConstructionCostMoneyMicro);
            }).ToArray();
            var next = FoundationLogisticsResourceCongestionPreview.Next(profiles, projected.Finite, 4U);
            var references = profiles.ToDictionary(p => FoundationUniversalUseConsolidationPreview.Finite(p.Resource),
                p => p.NaturalReferenceCargoMicro);
            var learning = FoundationUniversalUseConsolidationPreview.Next(references, projected.Observed,
                new Dictionary<FoundationUseConsolidationKey,uint>(), 2U);
            Assert.Equal(3, next.Count);
            foreach (var q in next)
            {
                ulong load = loads.GetValueOrDefault(q.Profile.Resource);
                Assert.Equal(load, q.ObservedCargoMicro);
                var k = FoundationUniversalUseConsolidationPreview.Finite(q.Profile.Resource);
                uint residual = learning.GetValueOrDefault(k, FoundationGroundUseConsolidationPreview.ShareScale);
                if (load == 0)
                {
                    Assert.Equal(0UL, q.ForwardNextSurchargeHalfMicro);
                    Assert.Equal(FoundationGroundUseConsolidationPreview.ShareScale, residual);
                }
                else
                {
                    Assert.True(residual < FoundationGroundUseConsolidationPreview.ShareScale);
                    Assert.Equal(projected.Observed[k], load);
                }
                Assert.Equal(q.ForwardNextSurchargeHalfMicro, q.ReverseNextSurchargeHalfMicro);
            }
            // LAB08F: apply the actual previous allocation's resource history
            // to the real provider in the next detached opening quote.
            var congestion = next.ToDictionary(q => q.Profile.Resource,
                q => (Forward: q.ForwardNextSurchargeHalfMicro, Reverse: q.ReverseNextSurchargeHalfMicro));
            var provider = new SuefPreparedLandFreight(prepared, stock);
            var opening = provider.FreezeOpening(producerScout, seller, prepared.Identity,
                congestion, learning, 250_000U);
            var freshOpening = provider.FreezeOpening(producerScout, seller, prepared.Identity,
                new Dictionary<FoundationLogisticsResourceKey, (ulong Forward, ulong Reverse)>(),
                new Dictionary<FoundationUseConsolidationKey, uint>(), 250_000U);
            var costs = next.ToDictionary(q => q.Profile.Resource, q =>
            {
                var k = FoundationUniversalUseConsolidationPreview.Finite(q.Profile.Resource);
                return checked(FoundationGroundUseConsolidationPreview.Quote(q.Profile.ForwardFreeHalfMicro,
                    250_000U, learning.GetValueOrDefault(k, FoundationGroundUseConsolidationPreview.ShareScale)) +
                    q.ForwardNextSurchargeHalfMicro);
            });
            var openingRoutes = opening.FindRoutes(source, new[] { source, middle, target });
            Assert.Equal(0UL, openingRoutes[source]!.CostHalfMicro);
            Assert.Equal(Math.Min(costs[Key(ac)], checked(costs[Key(ab)] + costs[Key(bc)])),
                openingRoutes[target]!.CostHalfMicro);
            Assert.Equal(Math.Min(costs[Key(ab)], checked(costs[Key(ac)] + costs[Key(bc)])),
                openingRoutes[middle]!.CostHalfMicro);
            Assert.Equal(openingRoutes[target]!.CostHalfMicro,
                openingRoutes[target]!.Tiles.Zip(openingRoutes[target]!.Tiles.Skip(1),
                    (a,b) => costs[Key(footprint.KnownFootprint(producerScout, new[] { a,b }).Single())])
                .Aggregate(0UL,(sum,value) => checked(sum + value)));
            var freshRoutes = freshOpening.FindRoutes(source, new[] { target });
            ulong priorRate = openingRoutes[target]!.CostHalfMicro;
            congestion.Clear();
            Assert.Equal(priorRate, opening.FindRoutes(source, new[] { target })[target]!.CostHalfMicro);
            Assert.Equal(checked(2UL * tree.TotalRate[Index(target)]),
                provider.Freeze(producerScout, seller).FindRoutes(source, new[] { target })[target]!.CostHalfMicro);
            Console.WriteLine($"LAB08F improved={improved} opening_half={priorRate} unfamiliar_half={freshRoutes[target]!.CostHalfMicro} free_half={2UL * tree.TotalRate[Index(target)]} frozen=true");
            return (checked(middleCargo + targetCargo), middleCargo, targetCargo, traversed);
        }
        var beforeMarket = Evaluate(natural, false);
        var afterMarket = Evaluate(upgraded, true);
        Assert.True(afterMarket.Remote > beforeMarket.Remote);
        Console.WriteLine($"LAB08C natural_remote={beforeMarket.Remote} upgraded_remote={afterMarket.Remote} natural_traversed={beforeMarket.Traversed} upgraded_traversed={afterMarket.Traversed} allocated_goods=1000000 finite_and_learning_from_deliveries=true");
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
        // LAB08E: one physical preparation shared by different immutable
        // stock instances and knowledge captures. Compare the new actual
        // provider against the already validated independent LAB08B oracle.
        var frozenNatural = new SuefPreparedLandFreight(prepared, natural).Freeze(scout, seller);
        var upgradedProvider = new SuefPreparedLandFreight(prepared, upgraded);
        var frozenUpgraded = upgradedProvider.Freeze(scout, seller);
        Assert.Equal(prepared.Identity, frozenNatural.Identity);
        Assert.Equal(prepared.Identity, frozenUpgraded.Identity);
        Assert.Equal(3, frozenUpgraded.QuotedCrossingCount);
        var targets = new[] { source, middle, target };
        var n = frozenNatural.FindRoutes(source, targets);
        var u = frozenUpgraded.FindRoutes(source, targets.Reverse());
        foreach (var t in targets)
        {
            Assert.Equal(first.TotalRate[Index(t)], n[t]!.CostMicro);
            Assert.Equal(second.TotalRate[Index(t)], u[t]!.CostMicro);
            Assert.Equal(FoundationPhysicalTradeRouteCandidatePlanner.Reconstruct(source,t,second), u[t]!.Tiles.ToArray());
        }
        // Explicit odd monetary quantum: no rounding before the market.
        var oddKey = new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing, ac.FineStrategicEdgeId.Value);
        var oddHistory = new Dictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)> { [oddKey] = (1UL,1UL) };
        var emptyMemory = new Dictionary<FoundationUseConsolidationKey,uint>();
        var naturalProvider = new SuefPreparedLandFreight(prepared, natural);
        var odd = naturalProvider.FreezeOpening(scout, seller, prepared.Identity, oddHistory, emptyMemory, 0U)
            .FindRoutes(source, new[] { target })[target]!;
        Assert.Equal(3_000_001UL, odd.CostHalfMicro);
        Assert.Throws<InvalidOperationException>(() => { _ = odd.CostMicro; });
        Assert.Throws<ArgumentException>(() => naturalProvider.FreezeOpening(scout, seller,
            prepared.Identity with { Sha256Hex = new string('0',64) }, oddHistory, emptyMemory, 0U));
        oddHistory[oddKey] = (1UL,2UL);
        Assert.Throws<ArgumentException>(() => naturalProvider.FreezeOpening(scout, seller,
            prepared.Identity, oddHistory, emptyMemory, 0U));
        var frozenPartial = new SuefPreparedLandFreight(prepared, partial).Freeze(scout, seller);
        Assert.Null(frozenPartial.FindRoutes(source, new[] { target })[target]);
        var hidden = upgradedProvider.Freeze(fresh, seller);
        Assert.Equal(0, hidden.QuotedCrossingCount);
        Assert.Null(hidden.FindRoutes(fresh.Position, new[] { source })[source]);
        Assert.Throws<ArgumentException>(() => hidden.FindRoutes(source, targets));
        // Capture before a real exploration step, then prove the former
        // snapshot cannot acquire newly revealed nodes through mutation.
        var movable = new SuefMovementExplorationCandidate(surface, source, scout.RiverCutoffRaw);
        var oldKnowledge = upgradedProvider.Freeze(movable, seller);
        Assert.Equal(SuefExplorationStepResult.Moved, movable.TryStep(middle));
        var newKnowledge = upgradedProvider.Freeze(movable, seller);
        Assert.True(newKnowledge.KnownLandCount >= oldKnowledge.KnownLandCount);
        Assert.Equal(oldKnowledge.KnownLandCount, prepared.Capture(
            new SuefMovementExplorationCandidate(surface, source, scout.RiverCutoffRaw)).Land.Count);
        Assert.Equal(1_500_000UL, frozenNatural.FindRoutes(source,new[] { target })[target]!.CostMicro);
        Console.WriteLine($"LAB08E physical_tiles={prepared.TileCount} known_land={frozenUpgraded.KnownLandCount} quoted_crossings={frozenUpgraded.QuotedCrossingCount} hidden_crossings={hidden.QuotedCrossingCount} natural_rate={n[target]!.CostMicro} upgraded_rate={u[target]!.CostMicro}");

        Assert.Equal(known, scout.KnownTiles.ToArray());
        Assert.Equal(position, scout.Position);
        Assert.Equal(steps, scout.StepCount);
        Assert.Equal(0L, footprint.TotalCompletedCapital);
        Console.WriteLine($"LAB08B natural_rate={first.TotalRate[Index(target)]} upgraded_rate={second.TotalRate[Index(target)]} natural_edges={direct.Length-1} upgraded_edges={detour.Length-1} targets_shared=2 unknown_excluded=true");
    }
}
