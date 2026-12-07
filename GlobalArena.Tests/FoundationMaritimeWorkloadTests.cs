using System.Diagnostics;
using System.Globalization;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class FoundationMaritimeWorkloadTests
{
    private readonly ITestOutputHelper _output;
    public FoundationMaritimeWorkloadTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void CensusRouteWorkloadComparesLegacyAndContinuousAquaticSearch()
    {
        var red = new CivilizationId(1UL);
        var blue = new CivilizationId(2UL);
        var grain = new CommodityId(1U);
        var wood = new CommodityId(2U);
        var host = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var world = host.Session.GeneratedWorld;
        var incidence = host.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var identity = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, fine);
        var operating = new FoundationNaturalTransportSeedingPolicy(
            new(1_000UL, 1_000_000UL), new(5_000UL, 500_000UL),
            new(25_000UL, ulong.MaxValue), 10_000UL);
        var money = new FoundationMonetaryConstructionPolicy(
            2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL);
        var demand = new FoundationActivityCommodityDemandPolicy(
            new[] { grain, wood },
            Enum.GetValues<FoundationPhysicalDemandProfile>()
                .SelectMany(p => new[] { grain, wood }.Select(c =>
                    new FoundationActivityCommodityDemandCoefficient(p, c, 1_000_000UL))));
        var cargo = new FoundationCommodityCargoConversionPolicy("r246b4-test-cargo",
            new[] { new FoundationCommodityCargoConversion(grain, 1_000_000UL),
                    new FoundationCommodityCargoConversion(wood, 1_000_000UL) });
        var config = new FoundationGameplayEconomicConfiguration(operating, money,
            new FoundationAuthoritativeEconomicSettlementPolicy(demand, cargo,
                new[] { new FoundationPhysicalEconomicTaxRate(red, 1_000U),
                        new FoundationPhysicalEconomicTaxRate(blue, 500U) }, maxProducerPasses: 64),
            new[] { (red, 0UL), (blue, 0UL) });
        var snapshot = FoundationFineFirstEconomicCycleGate.OpenNewEconomy(
            host.Snapshot, world, incidence, fine, identity, config);
        var before = new CanonicalWorldStateHasher().Compute(snapshot);
        var market = FoundationPhysicalCommodityDemandProjector.Project(snapshot.Workers, demand);
        // Same first-occurrence route cache keys as the actual allocator.
        var keys = market.SupplyLots.SelectMany(lot => market.MarketDemand
            .Where(d => d.Commodity == lot.Commodity)
            .Select(d => (Seller: lot.Owner, From: lot.Tile, To: d.Tile))).Distinct().ToArray();
        Assert.NotEmpty(keys);
        Assert.Contains(keys, k => k.From != k.To);
        var sellers = keys.Select(k => k.Seller).Distinct().OrderBy(c => c.Value).ToArray();
        var clock = Stopwatch.StartNew();
        var graphs = sellers.ToDictionary(s => s, s => FoundationSpillMixedFreightPreview.FromSnapshot(
            snapshot, world, incidence, fine, operating, money, s));
        clock.Stop();
        long oldBuild = clock.ElapsedTicks;
        clock.Restart();
        var indices = sellers.ToDictionary(s => s, s => FoundationMaritimeLegIndex.FromSnapshot(
            snapshot, world, incidence, fine, operating, money, s, 20,
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy, includeRiverNavigation: true));
        var solvers = indices.ToDictionary(p => p.Key, p => new FoundationCoastalMultimodalRoutePreview(p.Value));
        clock.Stop();
        long newBuild = clock.ElapsedTicks;
        foreach (var seller in sellers)
        {
            Assert.Equal(graphs[seller].Links.ToArray(), indices[seller].Graph.Links.ToArray());
            Assert.Equal(graphs[seller].Locations.ToArray(), indices[seller].Graph.Locations.ToArray());
        }
        var legacy = new FoundationSpillMixedRoute?[keys.Length];
        var modern = new FoundationCoastalRouteResult?[keys.Length];
        long oldAlloc = GC.GetAllocatedBytesForCurrentThread();
        clock.Restart();
        for (int i = 0; i < keys.Length; i++)
        {
            var k = keys[i];
            legacy[i] = graphs[k.Seller].FindRoute(FoundationMixedLocation.Ground(k.From.FineStrategicCellId),
                FoundationMixedLocation.Ground(k.To.FineStrategicCellId));
        }
        clock.Stop();
        long oldTicks = clock.ElapsedTicks;
        oldAlloc = GC.GetAllocatedBytesForCurrentThread() - oldAlloc;
        long newAlloc = GC.GetAllocatedBytesForCurrentThread();
        clock.Restart();
        int maxRetained = 0;
        for (int i = 0; i < keys.Length; i++)
        {
            var k = keys[i];
            modern[i] = solvers[k.Seller].FindRoute(k.From.FineStrategicCellId, k.To.FineStrategicCellId);
            maxRetained = Math.Max(maxRetained, indices[k.Seller].LastAquaticLabelCount);
        }
        clock.Stop();
        long newTicks = clock.ElapsedTicks;
        newAlloc = GC.GetAllocatedBytesForCurrentThread() - newAlloc;
        // Measure the direct search independently, using the same frozen
        // index inputs but no prior pair-cache or path-tree queries.
        clock.Restart();
        var directSolvers = indices.ToDictionary(p => p.Key,
            p => new FoundationDirectAutonomyRoutePreview(p.Value));
        clock.Stop();
        long directBuild = clock.ElapsedTicks;
        var direct = new FoundationDirectAutonomySearchResult?[keys.Length];
        long directAlloc = GC.GetAllocatedBytesForCurrentThread();
        clock.Restart();
        for (int i = 0; i < keys.Length; i++)
        {
            var k = keys[i];
            direct[i] = directSolvers[k.Seller].FindRoute(k.From.FineStrategicCellId, k.To.FineStrategicCellId);
        }
        clock.Stop();
        long directTicks = clock.ElapsedTicks;
        directAlloc = GC.GetAllocatedBytesForCurrentThread() - directAlloc;
        int reachable = 0, oldAquatic = 0, newAquatic = 0;
        long pairs = 0, searches = 0, settled = 0;
        // Verify financial evidence outside timed sections.
        for (int i = 0; i < keys.Length; i++)
        {
            var k = keys[i];
            Assert.Equal(legacy[i] is not null, modern[i] is not null);
            Assert.Equal(modern[i]?.CostHalfMicro, direct[i]?.Route.CostHalfMicro);
            if (modern[i] is not { } route) continue;
            reachable++;
            if (legacy[i]!.Links.Any(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic ||
                l.Kind == FoundationMixedFreightLinkKind.PortAccess)) oldAquatic++;
            if (route.Steps.Any(s => s.MaritimeLeg is not null)) newAquatic++;
            pairs = checked(pairs + route.MaritimePairsExamined);
            searches = checked(searches + route.SeaSearches);
            settled = checked(settled + route.SettledGroundNodes);
            var evidence = new FoundationAutonomyDeliveryEvidence((ulong)i + 1UL, grain, 1_000_000UL,
                cargo.CargoUnitCode, FoundationMixedLocation.Ground(k.From.FineStrategicCellId),
                FoundationMixedLocation.Ground(k.To.FineStrategicCellId), route);
            var audit = FoundationMixedRouteAuditor.AuditAutonomy(indices[k.Seller], cargo.CargoUnitCode,
                new[] { evidence });
            Assert.Equal((System.Numerics.BigInteger)5000 * evidence.CargoMicro * route.CostHalfMicro,
                audit.PhysicalFreightScaled + audit.ExternalTollsScaled);
            var optimizedAudit = FoundationMixedRouteAuditor.AuditAutonomy(indices[k.Seller],
                cargo.CargoUnitCode, new[] { evidence with { Route = direct[i]!.Route } });
            Assert.Equal((System.Numerics.BigInteger)5000 * evidence.CargoMicro * route.CostHalfMicro,
                optimizedAudit.PhysicalFreightScaled + optimizedAudit.ExternalTollsScaled);
            if (k.From == k.To) Assert.Equal(0UL, route.CostHalfMicro);
        }
        // One full detached market arm, including graph preparation, actual
        // allocation, independent nonlinear audit and resource projection.
        // Reference route prices are already available for every cache key.
        long legacyMarketAlloc = GC.GetAllocatedBytesForCurrentThread();
        clock.Restart();
        var legacyMarket = FoundationRiverShadowMarket.EvaluateMixedInputs(
            snapshot, world, incidence, fine, config, market);
        clock.Stop();
        long legacyMarketTicks = clock.ElapsedTicks;
        legacyMarketAlloc = GC.GetAllocatedBytesForCurrentThread() - legacyMarketAlloc;
        long autonomyMarketAlloc = GC.GetAllocatedBytesForCurrentThread();
        clock.Restart();
        var autonomyMarket = FoundationRiverShadowMarket.EvaluateAutonomyCandidate(
            snapshot, world, incidence, fine, config, market, 20,
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy);
        clock.Stop();
        long autonomyMarketTicks = clock.ElapsedTicks;
        autonomyMarketAlloc = GC.GetAllocatedBytesForCurrentThread() - autonomyMarketAlloc;
        Assert.Equal(market.TotalActiveCapacityMicroPerTurn, autonomyMarket.SoldGoodsMicro);
        Assert.Equal(legacyMarket.SoldGoodsMicro, autonomyMarket.SoldGoodsMicro);
        Assert.Equal(autonomyMarket.GrossScaled, autonomyMarket.FreightScaled + autonomyMarket.TreasuryCreditScaled);
        Assert.NotEmpty(autonomyMarket.Sales);
        foreach (var sale in autonomyMarket.Sales)
        {
            int key = Array.IndexOf(keys, (sale.Seller, sale.Source, sale.Destination));
            Assert.True(key >= 0);
            var witness = Assert.IsType<FoundationCoastalRouteResult>(sale.AutonomyRoute);
            Assert.Equal(modern[key]!.CostHalfMicro, witness.CostHalfMicro);
            Assert.Equal(witness.CostHalfMicro, sale.Route.CostHalfMicro);
            Assert.Equal((System.Numerics.BigInteger)5000 * cargo.CargoMicro(sale.Commodity, sale.GoodsMicro) *
                witness.CostHalfMicro, sale.FreightScaled + sale.TollScaled);
            Assert.True(sale.NetScaled.Sign >= 0);
        }
        Assert.All(legacyMarket.Sales, sale => Assert.Null(sale.AutonomyRoute));
        var replay = FoundationRiverShadowMarket.EvaluateAutonomyCandidate(
            snapshot, world, incidence, fine, config, market, 20,
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy);
        Assert.Equal(autonomyMarket.MarketTotals.ToArray(), replay.MarketTotals.ToArray());
        Assert.Equal(autonomyMarket.Sales.Select(s => (s.Ordinal,s.Seller,s.Buyer,s.Source,s.Destination,
            s.Commodity,s.GoodsMicro,s.PriceMicro,s.FreightScaled,s.TollScaled,s.TaxScaled,s.NetScaled)).ToArray(),
            replay.Sales.Select(s => (s.Ordinal,s.Seller,s.Buyer,s.Source,s.Destination,
            s.Commodity,s.GoodsMicro,s.PriceMicro,s.FreightScaled,s.TollScaled,s.TaxScaled,s.NetScaled)).ToArray());
        Assert.Equal(autonomyMarket.Sales.SelectMany(s => s.Route.Links).ToArray(),
            replay.Sales.SelectMany(s => s.Route.Links).ToArray());
        Assert.Equal(autonomyMarket.AuditedResourceLoads!.ToArray(), replay.AuditedResourceLoads!.ToArray());
        // The first real opening has no previous congestion memory, but
        // the unconsolidated ground surcharge is active immediately.
        var logistics = new FoundationLogisticsCongestionResearchPolicy(
            new(50_000U, 1_000_000U, 500_000U), 1_000_000L, 500_000UL, 4U,
            ApplyToMarket: true, GroundConsolidation: new(250_000U, 2U));
        clock.Restart();
        var combinedMarket = FoundationRiverShadowMarket.EvaluateAutonomyCandidate(
            snapshot, world, incidence, fine, config, market, 20,
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy, logistics);
        clock.Stop();
        Assert.Equal(market.TotalActiveCapacityMicroPerTurn, combinedMarket.SoldGoodsMicro);
        Assert.Equal(combinedMarket.GrossScaled, combinedMarket.FreightScaled + combinedMarket.TreasuryCreditScaled);
        Assert.NotEmpty(combinedMarket.AuditedGroundCapacities!);
        Assert.NotNull(combinedMarket.AuditedOpeningGraphs);
        foreach (var (seller, graph) in combinedMarket.AuditedOpeningGraphs!)
        {
            var prior = graphs[seller];
            var expected = combinedMarket.AuditedResourceProfiles!.Where(p =>
                p.Resource.Kind == FoundationLogisticsResourceKind.GroundCrossing &&
                combinedMarket.AuditedGroundCapacities!.ContainsKey(p.Resource.Primary))
                .ToDictionary(p => p.Resource.Primary, p => FoundationGroundUseConsolidationPreview.Quote(
                    p.ForwardFreeHalfMicro, 250_000U, FoundationGroundUseConsolidationPreview.ShareScale) - p.ForwardFreeHalfMicro);
            Assert.NotEmpty(expected);
            Assert.Equal(prior.Links.Select(l => l with {
                AtoBHalfMicro = checked(l.AtoBHalfMicro + (l.GroundEdge is { } a ? expected.GetValueOrDefault(a.Value) : 0UL)),
                BtoAHalfMicro = checked(l.BtoAHalfMicro + (l.GroundEdge is { } b ? expected.GetValueOrDefault(b.Value) : 0UL))
            }).ToArray(), graph.Links.ToArray());
        }
        Assert.All(combinedMarket.Sales, sale =>
        {
            Assert.NotNull(sale.AutonomyRoute);
            Assert.True(sale.NetScaled.Sign >= 0);
            Assert.Equal((System.Numerics.BigInteger)5000 * cargo.CargoMicro(sale.Commodity, sale.GoodsMicro) *
                sale.AutonomyRoute!.CostHalfMicro, sale.FreightScaled + sale.TollScaled);
        });
        _output.WriteLine($"R246C8 workload=first_opening workers={snapshot.Workers.Workers.Count} sold={combinedMarket.SoldGoodsMicro} remote={combinedMarket.RemoteGoodsMicro} resources={combinedMarket.AuditedResourceLoads!.Count} eligible_ground={combinedMarket.AuditedGroundCapacities!.Count} ms={clock.Elapsed.TotalMilliseconds:F3} conserved=true opening_ground=true");
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(snapshot));
        Assert.True(reachable > 0);
        Assert.Contains(direct, x => x is { ExpandedWaterLabels: > 0 });
        string Ms(long ticks) => (ticks * 1000.0 / Stopwatch.Frequency).ToString("F3", CultureInfo.InvariantCulture);
        _output.WriteLine($"R246C5 workload=census seed=20261012 fine_cells={incidence.FineTopology.Cells.Count} sellers={sellers.Length} workers={snapshot.Workers.Workers.Count} queries={keys.Length} remote_queries={keys.Count(k => k.From != k.To)} reachable={reachable} terminals={indices[sellers[0]].Ports.Count} old_aquatic={oldAquatic} new_aquatic={newAquatic} legacy_build_ms={Ms(oldBuild)} new_build_ms={Ms(newBuild)} legacy_route_ms={Ms(oldTicks)} new_route_ms={Ms(newTicks)} legacy_alloc_bytes={oldAlloc} new_alloc_bytes={newAlloc} pairs={pairs} searches_reachable={searches} ground_settled_reachable={settled} max_retained_labels_at_query_end={maxRetained} total_origin_searches={indices.Values.Sum(x => (long)x.SearchCount)} audit=true");
        _output.WriteLine($"R246C7 workload=frozen_market workers={snapshot.Workers.Workers.Count} queries={keys.Length} sold={autonomyMarket.SoldGoodsMicro} legacy_remote={legacyMarket.RemoteGoodsMicro} autonomy_remote={autonomyMarket.RemoteGoodsMicro} legacy_ms={Ms(legacyMarketTicks)} autonomy_ms={Ms(autonomyMarketTicks)} legacy_alloc_bytes={legacyMarketAlloc} autonomy_alloc_bytes={autonomyMarketAlloc} conserved=true replay=true");
        _output.WriteLine($"R246C6 workload=census queries={keys.Length} remote_queries={keys.Count(k => k.From != k.To)} reference_route_ms={Ms(newTicks)} direct_additional_build_ms={Ms(directBuild)} direct_route_ms={Ms(directTicks)} reference_alloc_bytes={newAlloc} direct_alloc_bytes={directAlloc} water_labels_expanded={direct.Sum(x => x?.ExpandedWaterLabels ?? 0)} physical_arcs_examined={direct.Sum(x => x?.ExaminedPhysicalArcs ?? 0)} accepted_labels={direct.Sum(x => x?.AcceptedLabels ?? 0)} sea_quotes_cached={direct.Sum(x => (long)(x?.CachedSeaQuotes ?? 0))} exact_cost=true audit=true");
    }
}
