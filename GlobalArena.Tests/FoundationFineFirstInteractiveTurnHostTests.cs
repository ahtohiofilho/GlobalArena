using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationFineFirstInteractiveTurnHostTests
{
    private static readonly CivilizationId Red = new(1UL);
    private static readonly CivilizationId Blue = new(2UL);
    private static readonly CommodityId Grain = new(1U);
    private static readonly CommodityId Wood = new(2U);

    private static FoundationGameplayEconomicConfiguration Configuration() =>
        new(
            new FoundationNaturalTransportSeedingPolicy(
                new FoundationNaturalTransportCostBand(1_000UL, 1_000_000UL),
                new FoundationNaturalTransportCostBand(5_000UL, 500_000UL),
                new FoundationNaturalTransportCostBand(25_000UL, 100_000UL),
                10_000UL),
            new FoundationMonetaryConstructionPolicy(
                2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL),
            new FoundationAuthoritativeEconomicSettlementPolicy(
                new FoundationActivityCommodityDemandPolicy(
                    new[] { Grain, Wood },
                    Enum.GetValues<FoundationPhysicalDemandProfile>()
                        .SelectMany(profile =>
                            new[] { Grain, Wood }.Select(item =>
                                new FoundationActivityCommodityDemandCoefficient(
                                    profile, item, 1_000_000UL)))),
                new FoundationCommodityCargoConversionPolicy(
                    "r86-signed-fine-cargo", new[]
                    {
                        new FoundationCommodityCargoConversion(Grain, 1_000_000UL),
                        new FoundationCommodityCargoConversion(Wood, 1_000_000UL)
                    }),
                new[]
                {
                    new FoundationPhysicalEconomicTaxRate(Red, 1_000U),
                    new FoundationPhysicalEconomicTaxRate(Blue, 500U)
                }, maxProducerPasses: 64),
            new[] { (Red, 100_000_000UL), (Blue, 0UL) });

    [Fact]
    public void SignedG18HostClosesTwoAllReadyTurnsAndRejectsLegacyConstructor()
    {
        var legacy = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: 3);
        var generated = legacy.Session.GeneratedWorld;
        var fine = FoundationFineFirstPhysicalGeography.Generate(
            generated, legacy.Incidence);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(
            generated, legacy.Incidence, fine);
        var policy = Configuration();
        var opened = FoundationFineFirstEconomicCycleGate.OpenNewEconomy(
            legacy.Snapshot, generated, legacy.Incidence, fine,
            signature, policy);
        Assert.Throws<InvalidOperationException>(() =>
            legacy.Session.AcceptSnapshot(opened));
        legacy.Session.AcceptFineFirstOpening(
            opened, legacy.Incidence, fine, signature);
        Assert.Throws<InvalidOperationException>(() =>
            new FoundationTacticalHumanAiTurnHost(
                legacy.Session, legacy.Incidence, new[] { Red },
                new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy>
                {
                    [Blue] = new FoundationTacticalAiHoldPolicy()
                }, enableMonetaryInfrastructure: true,
                settlementPolicy: policy.Settlement));
        var host = new FoundationTacticalHumanAiTurnHost(
            legacy.Session, legacy.Incidence, new[] { Red },
            new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy>
            {
                [Blue] = new FoundationTacticalAiHoldPolicy()
            }, enableMonetaryInfrastructure: true,
            settlementPolicy: policy.Settlement,
            fineGeography: fine, fineSignature: signature);
        var initialHash = host.StateHash;
        host.SetHumanReady(Red);
        var first = host.TryCloseTurn();
        Assert.NotNull(first);
        Assert.True(first!.ReplayMatched);
        Assert.NotNull(first.EconomicSettlement);
        Assert.Equal(1UL, first.EconomicSettlement!.EconomicCycleOrdinal);
        Assert.Equal(first.EconomicSettlement.ProducedGoodsMicro,
            first.EconomicSettlement.SoldAndConsumedGoodsMicro);
        Assert.True(first.EconomicSettlement.GrossSalesScaled > 0);
        Assert.NotEqual(initialHash, first.Hash);
        Assert.Equal(signature.Sha256Hex,
            host.Snapshot.WorldBinding!.WorldSignatureSha256Hex);

        host.SetHumanReady(Red);
        var second = host.TryCloseTurn();
        Assert.NotNull(second);
        Assert.True(second!.ReplayMatched);
        Assert.Equal(2UL, second.EconomicSettlement!.EconomicCycleOrdinal);
        Assert.Equal(2UL,
            host.Snapshot.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.Equal(second.Hash, host.StateHash);
        Assert.True(host.Snapshot.Transport.IsInitialized);
    }

    [Fact]
    public void R243YSnapshotMixedCandidatePreservesRealTitlesAndSellerExemption()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var identity = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, fine);
        var policy = Configuration();
        var initial = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world, incidence, fine,
            policy.OperatingTransport, policy.MonetaryConstruction).Transport;
        var coast = incidence.FineTopology.Edges.First(e =>
            fine.CrossingAtIndices(checked((int)e.IncidentCellIds[0].Value - 1),
                checked((int)e.IncidentCellIds[1].Value - 1)) == FoundationFineTransportCrossingKind.Port);
        var ground = incidence.FineTopology.Edges.First(e =>
            fine.CrossingAtIndices(checked((int)e.IncidentCellIds[0].Value - 1),
                checked((int)e.IncidentCellIds[1].Value - 1)) == FoundationFineTransportCrossingKind.Ground);
        var rows = initial.Edges.Select(r => r.Edge.FineStrategicEdgeId == coast.Id ||
            r.Edge.FineStrategicEdgeId == ground.Id ? r with {
                OwnershipKind = PhysicalTransportOwnershipKind.Owned, InfrastructureOwner = Blue,
                ExternalTariffMicroPerWholeCargoUnit = 123UL } : r);
        var opened = demo.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, identity)
            .DeployInitialFineFirstPhysicalTransport(PhysicalTransportInfrastructureRuntimeState.CreateInitial(rows),
                world, incidence, fine, identity)
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(policy.OpeningBalances));
        var before = new CanonicalWorldStateHasher().Compute(opened);
        var foreign = FoundationSpillMixedFreightPreview.FromSnapshot(opened, world, incidence, fine,
            policy.OperatingTransport, policy.MonetaryConstruction, Red);
        var owner = FoundationSpillMixedFreightPreview.FromSnapshot(opened, world, incidence, fine,
            policy.OperatingTransport, policy.MonetaryConstruction, Blue);
        Assert.Equal(Red, foreign.QuotedSeller);
        Assert.Equal(Blue, owner.QuotedSeller);
        Assert.Equal(2, foreign.Links.Count(l => l.SellerTariffHalfMicro != 0));
        foreach (var pair in foreign.Links.Zip(owner.Links))
        {
            Assert.Equal(pair.First with { SellerTariffHalfMicro = 0UL }, pair.Second);
            if (pair.First.InfrastructureOwner == Blue)
            {
                Assert.NotNull(pair.First.InventoryEdge);
                Assert.Equal(246UL, pair.First.SellerTariffHalfMicro);
            }
            if (pair.First.PortAccess is { } p && p.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
            {
                Assert.Null(pair.First.InventoryEdge);
                Assert.Null(pair.First.InfrastructureOwner);
                Assert.Equal(0UL, pair.First.SellerTariffHalfMicro);
            }
        }
        var port = foreign.Links.Single(l => l.InventoryEdge.HasValue &&
            l.InventoryEdge.Value.FineStrategicEdgeId == coast.Id);
        Assert.Equal(FoundationMixedFreightLinkKind.PortAccess, port.Kind);
        var route = foreign.FindRoute(port.A, port.B);
        Assert.NotNull(route);
        Assert.Equal(route!.CostHalfMicro, checked(route.PhysicalHalfMicro + route.ExternalTariffHalfMicro));
        // Audit a real bank-to-bank route and an explicitly selected owned
        // ground crossing in both directions, plus a local delivery.
        var river = foreign.Topology.BankAccesses.Where(x => x.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
            .GroupBy(x => x.Water).First().ToArray();
        var left = FoundationMixedLocation.Ground(river[0].Land);
        var right = FoundationMixedLocation.Ground(river[1].Land);
        var mixed = foreign.FindRoute(left, right)!;
        var ownedGround = foreign.Links.Single(l => l.GroundEdge == ground.Id);
        var direct = new FoundationSpillMixedRoute(checked(ownedGround.AtoBHalfMicro + ownedGround.SellerTariffHalfMicro),
            new[] { ownedGround });
        var reverse = new FoundationSpillMixedRoute(checked(ownedGround.BtoAHalfMicro + ownedGround.SellerTariffHalfMicro),
            new[] { ownedGround });
        const string unit = "r243z-cargo";
        var deliveries = new[] {
            new FoundationMixedDeliveryEvidence(1UL, Grain, 1UL, unit, ownedGround.A, ownedGround.B, direct),
            new FoundationMixedDeliveryEvidence(2UL, Grain, 3UL, unit, ownedGround.B, ownedGround.A, reverse),
            new FoundationMixedDeliveryEvidence(3UL, Wood, 7UL, unit, left, right, mixed),
            new FoundationMixedDeliveryEvidence(4UL, Wood, 5UL, unit, left, left,
                new FoundationSpillMixedRoute(0UL, Array.Empty<FoundationSpillMixedLink>()))
        };
        var audit = FoundationMixedRouteAuditor.Audit(foreign, unit, deliveries);
        Assert.Equal(16UL, audit.DeliveredCargoMicro);
        Assert.Equal(4UL + 7UL * (ulong)mixed.Links.Count, audit.TraversalCargoMicro);
        Assert.Equal(ownedGround.A, audit.Deliveries[0].Steps[0].From);
        Assert.Equal(ownedGround.B, audit.Deliveries[1].Steps[0].From);
        Assert.Empty(audit.Deliveries[3].Steps);
        Assert.Equal(new System.Numerics.BigInteger(5000) * direct.PhysicalHalfMicro,
            audit.Deliveries[0].PhysicalFreightScaled);
        Assert.Equal(new System.Numerics.BigInteger(5000) * 246UL * 4UL +
            new System.Numerics.BigInteger(5000) * mixed.ExternalTariffHalfMicro * 7UL, audit.ExternalTollsScaled);
        Assert.Equal(audit.ExternalTollsScaled, Assert.Single(audit.OwnerTolls).IncomeScaled);
        Assert.Equal(Blue, Assert.Single(audit.OwnerTolls).Owner);
        Assert.Equal(audit.Loads.ToArray(), FoundationMixedRouteAuditor.Audit(foreign, unit, deliveries.Reverse()).Loads.ToArray());
        Assert.Throws<InvalidOperationException>(() => FoundationMixedRouteAuditor.Audit(foreign, unit,
            new[] { deliveries[0] with { Route = direct with { CostHalfMicro = direct.CostHalfMicro + 1UL } } }));
        Assert.Throws<InvalidOperationException>(() => FoundationMixedRouteAuditor.Audit(foreign, unit,
            new[] { deliveries[0] with { Route = direct with { Links = new[] { ownedGround with { SellerTariffHalfMicro = 0UL } } } } }));
        Assert.Throws<ArgumentException>(() => FoundationMixedRouteAuditor.Audit(foreign, unit,
            new[] { deliveries[0], deliveries[0] }));
        Console.WriteLine($"GA_NEXT_R243Z_PASS delivered={audit.DeliveredCargoMicro} traversal={audit.TraversalCargoMicro} toll_reconciled=true exact_money=true");
        var comparison = FoundationRiverShadowMarket.Compare(opened, world, incidence, fine, policy);
        Assert.False(comparison.Baseline.IncludesHydrology);
        Assert.True(comparison.Hydrology.IncludesHydrology);
        Assert.Equal(comparison.Baseline.SoldGoodsMicro, comparison.Hydrology.SoldGoodsMicro);
        Assert.True(comparison.Baseline.SoldGoodsMicro > 0UL);
        Assert.Equal(0UL, comparison.Baseline.RiverGoodsMicro);
        foreach (var arm in new[] { comparison.Baseline, comparison.Hydrology })
        {
            Assert.Equal(arm.GrossScaled, arm.FreightScaled + arm.TreasuryCreditScaled);
            Assert.Equal(arm.TollScaled + arm.TaxScaled + arm.NetScaled, arm.TreasuryCreditScaled);
            Assert.All(arm.Sales, sale => Assert.True(sale.NetScaled.Sign >= 0));
        }
        // Baseline graph must recover the existing physical inventory's
        // effective rate, not inherit the transverse river multiplier.
        var plain = FoundationSpillMixedFreightPreview.FromSnapshot(opened, world, incidence, fine,
            policy.OperatingTransport, policy.MonetaryConstruction, Red, includeHydrology: false);
        Assert.DoesNotContain(plain.Locations, n => n.Kind == FoundationMixedLocationKind.RiverEdge);
        var rowsByEdge = opened.Transport.Edges.ToDictionary(r => r.Edge.FineStrategicEdgeId);
        Assert.All(plain.Links.Where(l => l.GroundEdge.HasValue), l =>
            Assert.Equal(2UL * FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(
                rowsByEdge[l.GroundEdge!.Value]), l.AtoBHalfMicro));
        Console.WriteLine($"GA_NEXT_R244A_PASS sold={comparison.Baseline.SoldGoodsMicro} a_remote={comparison.Baseline.RemoteGoodsMicro} b_remote={comparison.Hydrology.RemoteGoodsMicro} b_river={comparison.Hydrology.RiverGoodsMicro} a_freight={comparison.Baseline.FreightScaled} b_freight={comparison.Hydrology.FreightScaled} a_credit={comparison.Baseline.TreasuryCreditScaled} b_credit={comparison.Hydrology.TreasuryCreditScaled} state_preserved=true");
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(opened));
        Console.WriteLine($"GA_NEXT_R243Y_PASS nodes={foreign.Locations.Count} links={foreign.Links.Count} seller_tolls=2 owner_exempt=true state_preserved=true");
    }

    [Theory]
    [InlineData(20261012UL)]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void R244BPairedRiverExposureMatrix(ulong seed)
    {
        // Deliberately small, detached G18 census. Reuse the existing R234A
        // QA freight hierarchy, not the very cheap R86/R244A ground fixture.
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(seed), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var identity = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, fine);
        var original = Configuration();
        var policy = new FoundationGameplayEconomicConfiguration(
            new FoundationNaturalTransportSeedingPolicy(
                new FoundationNaturalTransportCostBand(250_000UL, 1_000_000UL),
                new FoundationNaturalTransportCostBand(1_000_000UL, 500_000UL),
                new FoundationNaturalTransportCostBand(25_000UL, 100_000UL), 10_000UL),
            original.MonetaryConstruction, original.Settlement, original.OpeningBalances);
        var opened = FoundationFineFirstEconomicCycleGate.OpenNewEconomy(
            demo.Snapshot, world, incidence, fine, identity, policy);
        var originalHash = new CanonicalWorldStateHasher().Compute(opened);
        var hydro = FoundationSpillMixedFreightPreview.FromSnapshot(opened, world, incidence, fine,
            policy.OperatingTransport, policy.MonetaryConstruction, Red);
        var plain = FoundationSpillMixedFreightPreview.FromSnapshot(opened, world, incidence, fine,
            policy.OperatingTransport, policy.MonetaryConstruction, Red, includeHydrology: false);
        var topology = hydro.Topology;
        var barriers = hydro.Thermal.Readings.Where(r => r.Kind != FoundationFineRiverKind.NotCanonized)
            .Select(r => r.Hydraulic.Edge.Flow.Edge).ToHashSet();
        var navigable = topology.BankAccesses.Where(x => x.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
            .GroupBy(x => x.Water).ToDictionary(g => g.Key, g => g.Select(x => x.Land).OrderBy(x => x.Value).ToArray());
        var coastal = topology.BankAccesses.Where(x => x.Water.Kind == FoundationAquaticLocationKind.SeaTile)
            .GroupBy(x => x.Water).ToDictionary(g => g.Key, g => g.Select(x => x.Land).OrderBy(x => x.Value).ToArray());
        var sites = new List<(string Name, StrategicCellId Source, StrategicCellId Destination)>();
        void AddGround(string name, Func<StrategicEdgeId, bool> predicate)
        {
            var edge = incidence.FineTopology.Edges.FirstOrDefault(e =>
                predicate(e.Id) && e.IncidentCellIds.All(c =>
                    fine.SurfaceAtIndex(checked((int)c.Value - 1)) == FoundationFineSurfaceKind.Land));
            if (edge is not null)
                sites.Add((name, edge.IncidentCellIds[0], edge.IncidentCellIds[1]));
            else Console.WriteLine($"GA_NEXT_R244B_UNAVAILABLE seed={seed} scenario={name}");
        }
        AddGround("ordinary_land", e => !barriers.Contains(e));
        var navIds = navigable.Keys.Select(n => n.Ordinal).ToHashSet();
        AddGround("transverse_nonnavigable", e => barriers.Contains(e) && !navIds.Contains(e.Value));

        // Pick a long connected river corridor by topology only, never by
        // market output or a preferred shortest freight route.
        var riverLinks = topology.Links.Where(l => l.A.Kind == FoundationAquaticLocationKind.RiverEdge &&
            l.B.Kind == FoundationAquaticLocationKind.RiverEdge).ToArray();
        Dictionary<FoundationAquaticLocation, int> Distances(FoundationAquaticLocation start,
            IReadOnlyList<FoundationAquaticLink> links)
        {
            var result = new Dictionary<FoundationAquaticLocation, int> { [start] = 0 };
            var queue = new Queue<FoundationAquaticLocation>();
            queue.Enqueue(start);
            while (queue.TryDequeue(out var current))
                foreach (var l in links.Where(l => l.A == current || l.B == current))
                {
                    var next = l.A == current ? l.B : l.A;
                    if (result.TryAdd(next, result[current] + 1)) queue.Enqueue(next);
                }
            return result;
        }
        var seen = new HashSet<FoundationAquaticLocation>();
        var corridor = (Start: default(FoundationAquaticLocation), End: default(FoundationAquaticLocation), Hops: -1);
        foreach (var root in navigable.Keys.OrderBy(x => x.Ordinal))
        {
            if (seen.Contains(root)) continue;
            var component = Distances(root, riverLinks);
            seen.UnionWith(component.Keys);
            var start = component.OrderByDescending(x => x.Value).ThenBy(x => x.Key.Ordinal).First().Key;
            var end = Distances(start, riverLinks).OrderByDescending(x => x.Value).ThenBy(x => x.Key.Ordinal).First();
            if (end.Value > corridor.Hops) corridor = (start, end.Key, end.Value);
        }
        if (corridor.Hops >= 0)
        {
            var source = navigable[corridor.Start][0];
            var destination = navigable[corridor.End].FirstOrDefault(x => x != source);
            if (!destination.IsValid)
            {
                source = navigable[corridor.Start][1];
                destination = navigable[corridor.End].First(x => x != source);
            }
            sites.Add(("river_corridor", source, destination));
            Console.WriteLine($"GA_NEXT_R244B_CORRIDOR seed={seed} river_hops={corridor.Hops}");
        }
        else Console.WriteLine($"GA_NEXT_R244B_UNAVAILABLE seed={seed} scenario=river_corridor");

        // Mouth exposure: from an upstream bank to a different coastal land
        // site on the same connected open sea. No fabricated mouth or port.
        var seaLinks = topology.Links.Where(l => l.A.Kind == FoundationAquaticLocationKind.SeaTile &&
            l.B.Kind == FoundationAquaticLocationKind.SeaTile).ToArray();
        bool mouthFound = false;
        foreach (var mouth in topology.Links.Where(l => l.A.Kind == FoundationAquaticLocationKind.SeaTile &&
            l.B.Kind == FoundationAquaticLocationKind.RiverEdge))
        {
            var inland = Distances(mouth.B, riverLinks).OrderByDescending(x => x.Value).ThenBy(x => x.Key.Ordinal).First();
            var source = navigable[inland.Key][0];
            var candidates = Distances(mouth.A, seaLinks)
                .Where(x => x.Value > 0 && coastal.ContainsKey(x.Key))
                .OrderBy(x => x.Value).ThenBy(x => x.Key.Ordinal)
                .SelectMany(x => coastal[x.Key]).Where(x => x != source).ToArray();
            if (candidates.Length == 0) continue;
            sites.Add(("river_sea", source, candidates[0]));
            mouthFound = true;
            break;
        }
        if (!mouthFound) Console.WriteLine($"GA_NEXT_R244B_UNAVAILABLE seed={seed} scenario=river_sea");
        Assert.NotEmpty(sites);

        var tiles = incidence.TileIncidences.ToDictionary(x => x.PhysicalTacticalTileId.FineStrategicCellId);
        foreach (var site in sites)
        {
            Assert.NotEqual(site.Source, site.Destination);
            var people = opened.Workers.Workers.Select(w =>
            {
                var tile = tiles[w.Owner == Red ? site.Source : site.Destination];
                return w.WithTacticalLocationAndActivity(tile.PhysicalTacticalTileId,
                    tile.IncidentCoarseCellIds.OrderBy(x => x.Value).First(), w.Activity);
            });
            var natural = opened.WithWorkers(new PhysicalWorkerRuntimeState(people, true, true));
            var a = FoundationMixedLocation.Ground(site.Source);
            var b = FoundationMixedLocation.Ground(site.Destination);
            var baselineRoute = plain.FindRoute(a, b);
            var candidateRoute = hydro.FindRoute(a, b);
            Console.WriteLine($"GA_NEXT_R244B_ROUTE seed={seed} scenario={site.Name} source={site.Source.Value} destination={site.Destination.Value} a_cost={baselineRoute?.CostHalfMicro} b_cost={candidateRoute?.CostHalfMicro}");
            void Compare(string capital, WorldState state)
            {
                var before = new CanonicalWorldStateHasher().Compute(state);
                var result = FoundationRiverShadowMarket.Compare(state, world, incidence, fine, policy);
                Assert.Equal(result.Baseline.SoldGoodsMicro, result.Hydrology.SoldGoodsMicro);
                Assert.True(result.Baseline.SoldGoodsMicro > 0);
                Assert.Equal(0UL, result.Baseline.RiverGoodsMicro);
                foreach (var arm in new[] { result.Baseline, result.Hydrology })
                {
                    Assert.Equal(arm.GrossScaled, arm.FreightScaled + arm.TreasuryCreditScaled);
                    Assert.Equal(arm.NetScaled + arm.TaxScaled + arm.TollScaled, arm.TreasuryCreditScaled);
                    Assert.All(arm.Sales, s => Assert.True(s.NetScaled.Sign >= 0));
                }
                var x = result.Baseline;
                var y = result.Hydrology;
                ulong seaGoods = y.Sales.Where(s => s.Route.Links.Any(l =>
                    l.A.Kind == FoundationMixedLocationKind.SeaTile || l.B.Kind == FoundationMixedLocationKind.SeaTile))
                    .Aggregate(0UL, (sum, s) => checked(sum + s.GoodsMicro));
                ulong mixedGoods = y.Sales.Where(s => s.Route.Links.Any(l =>
                    l.A.Kind == FoundationMixedLocationKind.SeaTile || l.B.Kind == FoundationMixedLocationKind.SeaTile) &&
                    s.Route.Links.Any(l => l.A.Kind == FoundationMixedLocationKind.RiverEdge || l.B.Kind == FoundationMixedLocationKind.RiverEdge))
                    .Aggregate(0UL, (sum, s) => checked(sum + s.GoodsMicro));
                Assert.Equal(before, new CanonicalWorldStateHasher().Compute(state));
                Console.WriteLine($"GA_NEXT_R244B_PROFILE seed={seed} scenario={site.Name} capital={capital} sold={x.SoldGoodsMicro} a_remote={x.RemoteGoodsMicro} b_remote={y.RemoteGoodsMicro} b_river={y.RiverGoodsMicro} b_sea={seaGoods} b_river_sea={mixedGoods} a_gross={x.GrossScaled} b_gross={y.GrossScaled} a_freight={x.FreightScaled} b_freight={y.FreightScaled} a_net={x.NetScaled} b_net={y.NetScaled} a_credit={x.TreasuryCreditScaled} b_credit={y.TreasuryCreditScaled} state_preserved=true");
            }
            Compare("natural", natural);

            // A separate hypothetical census fork: fund up to two finite
            // edges of the ordinary route at their actual reference quote.
            // Same workers and capital inventory in both arms, no river
            // title or bank construction invented, no capital injected.
            var developed = natural;
            var edgeIds = baselineRoute?.Links.Where(l => l.InventoryEdge.HasValue)
                .Select(l => l.InventoryEdge!.Value).Distinct().ToArray() ?? Array.Empty<PhysicalTacticalEdgeId>();
            var investable = natural.Transport.Edges.Where(r => edgeIds.Contains(r.Edge) &&
                r.OwnershipKind == PhysicalTransportOwnershipKind.NoInfrastructure &&
                r.CargoMicroAtReferenceLoad != ulong.MaxValue && r.NaturalConstructionCostMoneyMicro is > 0UL)
                .OrderBy(r => Array.IndexOf(edgeIds, r.Edge)).Take(2).ToArray();
            foreach (var edge in investable)
                developed = developed.RecordMonetaryInfrastructureInvestment(Red, edge.Edge,
                    edge.NaturalConstructionCostMoneyMicro!.Value);
            if (investable.Length > 0)
            {
                foreach (var edge in investable)
                    Assert.True(FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(
                        developed.Transport.Edges.Single(r => r.Edge == edge.Edge)) <
                        FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(edge));
                Compare("funded", developed);
            }
            else Console.WriteLine($"GA_NEXT_R244B_UNAVAILABLE seed={seed} scenario={site.Name} capital=funded");
        }
        Assert.Equal(originalHash, new CanonicalWorldStateHasher().Compute(opened));
        Console.WriteLine($"GA_NEXT_R244B_PASS seed={seed} scenarios={sites.Count} state_preserved=true");
    }

    [Fact]
    public void R244CTemporalRiverShadowUsesActualFractionalTravelAndPreservesOpening()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var identity = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, fine);
        var original = Configuration();
        var policy = new FoundationGameplayEconomicConfiguration(
            new FoundationNaturalTransportSeedingPolicy(
                new FoundationNaturalTransportCostBand(250_000UL, 1_000_000UL),
                new FoundationNaturalTransportCostBand(1_000_000UL, 500_000UL),
                new FoundationNaturalTransportCostBand(25_000UL, 100_000UL), 10_000UL),
            original.MonetaryConstruction, original.Settlement, original.OpeningBalances);
        var opened = FoundationFineFirstEconomicCycleGate.OpenNewEconomy(
            demo.Snapshot, world, incidence, fine, identity, policy);
        var topology = FoundationFineAquaticTopology.GenerateSpillThermal(world, incidence, fine);
        var banks = topology.BankAccesses.Where(a => a.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
            .GroupBy(a => a.Water).First().OrderBy(a => a.Land.Value).ToArray();
        Assert.Equal(2, banks.Length);
        var tiles = incidence.TileIncidences.ToDictionary(x => x.PhysicalTacticalTileId.FineStrategicCellId);
        var source = tiles[banks[0].Land];
        var destination = tiles[banks[1].Land];
        var relocated = opened.WithWorkers(new PhysicalWorkerRuntimeState(opened.Workers.Workers.Select(w =>
        {
            var site = w.Owner == Red ? source : destination;
            return w.WithTacticalLocationAndActivity(site.PhysicalTacticalTileId,
                site.IncidentCoarseCellIds.OrderBy(x => x.Value).First(), w.Activity);
        }), true, true));
        var worker = relocated.Workers.Workers.First(w => w.Owner == Red && w.Activity == PhysicalWorkerActivity.Producing);
        var validator = new PhysicalTacticalWorkerMoveEventExecutor(world, incidence, fine, identity);
        Assert.True(validator.CheckEdge(source.PhysicalTacticalTileId, destination.PhysicalTacticalTileId).HasValue);
        var before = FoundationPersistedEdgeTravelTransitions.DeployEmpty(relocated);
        var firstHash = new CanonicalWorldStateHasher().Compute(before);
        var phase = new FoundationEdgeTravelTurnPhase(validator, new FoundationGroundEdgeTravelTimePolicy(1_400_000UL));
        var turn = new TurnNumber(1UL);
        var resolved = phase.Resolve(new TurnResolutionInput(before, new ISimulationCommand[]
        {
            new FoundationEdgeTravelTurnCommand(new CommandId(turn, 1UL), worker.Owner, worker.Id,
                destination.PhysicalTacticalTileId, isStart: true)
        }, new SimulationContext(turn, new SimulationSeed(712UL))), before);
        var firstEvent = Assert.IsType<FoundationEdgeTravelTurnEvent>(Assert.Single(resolved.Events));
        var end1 = resolved.ResultingWorldState;
        var end1Hash = new CanonicalWorldStateHasher().Compute(end1);
        var first = FoundationTemporalEconomicTurnProjector.Project(before, end1, new[] { firstEvent }, policy.Settlement.Demand);
        Assert.DoesNotContain(first.Production, p => p.Worker == worker.Id);
        var (end2, receipt) = FoundationPersistedEdgeTravelTransitions.Advance(end1, worker.Id, validator);
        var secondEvent = new FoundationEdgeTravelTurnEvent(
            new EventId(new CommandId(new TurnNumber(2UL), 1UL), 1UL), worker.Owner, worker.Id,
            destination.PhysicalTacticalTileId, receipt);
        var second = FoundationTemporalEconomicTurnProjector.Project(end1, end2, new[] { secondEvent }, policy.Settlement.Demand);
        var output = Assert.Single(second.Production, p => p.Worker == worker.Id);
        Assert.Equal(600_000U, output.EffortMicro);
        Assert.Equal(destination.PhysicalTacticalTileId, output.Node);
        Assert.Equal(600_000UL, output.ProducedMicro);
        Assert.Equal(400_000U, second.Slices.Single(s => s.Worker == worker.Id && s.Node == source.PhysicalTacticalTileId).PresenceMicro);
        Assert.Equal(600_000U, second.Slices.Single(s => s.Worker == worker.Id && s.Node == destination.PhysicalTacticalTileId).PresenceMicro);
        Assert.Throws<InvalidOperationException>(() => FoundationRiverShadowMarket.CompareTemporal(end1, world, incidence, fine, policy, first));

        void Evaluate(int ordinal, WorldState opening, FoundationTemporalEconomicTurnInputs inputs)
        {
            var hash = new CanonicalWorldStateHasher().Compute(opening);
            var native = FoundationTemporalNativeMarketInputs.FromTemporal(opening, inputs, policy.Settlement.Demand);
            var comparison = FoundationRiverShadowMarket.CompareTemporal(opening, world, incidence, fine, policy, inputs);
            Assert.Equal(6_000_000UL, inputs.TotalPresenceMicro);
            Assert.Equal(ordinal == 1 ? 4_000_000UL : 4_600_000UL, inputs.TotalProductionMicro);
            foreach (var arm in new[] { comparison.Baseline, comparison.Hydrology })
            {
                Assert.Equal(inputs.TotalProductionMicro, arm.SoldGoodsMicro);
                Assert.Equal(native.TotalCommodityDemandMicro, arm.MarketTotals.Aggregate(0UL, (sum, row) => checked(sum + row.DemandMicro)));
                Assert.Equal(arm.GrossScaled, arm.FreightScaled + arm.TreasuryCreditScaled);
                Assert.Equal(arm.NetScaled + arm.TaxScaled + arm.TollScaled, arm.TreasuryCreditScaled);
                Assert.All(arm.Sales, sale => Assert.True(sale.NetScaled.Sign >= 0));
                Assert.Equal(native.SupplyLots.Select(l => (l.Owner, l.Tile, l.Occupation, l.Commodity)).ToHashSet().Count,
                    arm.Sales.Select(s => (s.Seller, s.Source, s.Occupation, s.Commodity)).Distinct().Count());
            }
            Assert.Equal(0UL, comparison.Baseline.RiverGoodsMicro);
            Assert.Equal(hash, new CanonicalWorldStateHasher().Compute(opening));
            Console.WriteLine($"GA_NEXT_R244C_TURN turn={ordinal} presence={inputs.TotalPresenceMicro} demand={native.TotalCommodityDemandMicro} sold={inputs.TotalProductionMicro} a_remote={comparison.Baseline.RemoteGoodsMicro} b_remote={comparison.Hydrology.RemoteGoodsMicro} b_river={comparison.Hydrology.RiverGoodsMicro} a_freight={comparison.Baseline.FreightScaled} b_freight={comparison.Hydrology.FreightScaled} a_credit={comparison.Baseline.TreasuryCreditScaled} b_credit={comparison.Hydrology.TreasuryCreditScaled} state_preserved=true");
        }
        Evaluate(1, before, first);
        Evaluate(2, end1, second);
        Assert.Equal(firstHash, new CanonicalWorldStateHasher().Compute(before));
        Assert.Equal(end1Hash, new CanonicalWorldStateHasher().Compute(end1));

        // Isolate the existing natural access quote without changing it:
        // two river bank accesses alone are a lower bound on a direct
        // bank-to-bank aquatic path (before any reach movement).
        var graph = FoundationSpillMixedFreightPreview.FromSnapshot(before, world, incidence, fine,
            policy.OperatingTransport, policy.MonetaryConstruction, Red);
        var ports = graph.Links.Where(l => l.PortAccess is { } p && p.Water == banks[0].Water).ToArray();
        Assert.Equal(2, ports.Length);
        var accessFloor = ports.Aggregate(0UL, (sum, l) => checked(sum + l.AtoBHalfMicro));
        var a = FoundationMixedLocation.Ground(banks[0].Land);
        var b = FoundationMixedLocation.Ground(banks[1].Land);
        var direct = graph.FindRoute(a, b, groundOnly: true);
        Console.WriteLine($"GA_NEXT_R244C_ACCESS seed=20261012 river={banks[0].Water.Ordinal} two_bank_half_micro={accessFloor} ground_only_half_micro={direct?.CostHalfMicro}");
        Console.WriteLine("GA_NEXT_R244C_PASS temporal_turns=2 same_opening=true no_authoritative_close=true");
    }

    [Fact]
    public void R244DMixedTradeGeometryFollowsCanonicalRiverJunctionsAndMouths()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var identity = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, fine);
        var policy = Configuration();
        var opened = FoundationFineFirstEconomicCycleGate.OpenNewEconomy(
            demo.Snapshot, world, incidence, fine, identity, policy);
        var hash = new CanonicalWorldStateHasher().Compute(opened);
        var graph = FoundationSpillMixedFreightPreview.FromSnapshot(opened, world, incidence, fine,
            policy.OperatingTransport, policy.MonetaryConstruction, Red);
        FoundationMixedTradeAnchor Center(ulong id) => new(FoundationMixedTradeAnchorKind.TileCenter, id);
        FoundationMixedTradeAnchor Mid(ulong id) => new(FoundationMixedTradeAnchorKind.RiverMidpoint, id);
        FoundationMixedTradeAnchor Vertex(ulong id) => new(FoundationMixedTradeAnchorKind.BoundaryVertex, id);
        bool Joins(FoundationMixedTradeGeometrySegment row, FoundationMixedTradeAnchor a, FoundationMixedTradeAnchor b) =>
            (row.A == a && row.B == b) || (row.A == b && row.B == a);
        var edges = incidence.FineTopology.Edges.ToDictionary(e => e.Id.Value);
        var rivers = graph.Thermal.Readings.Where(r => r.Kind == FoundationFineRiverKind.NavigableCandidate)
            .ToDictionary(r => r.Hydraulic.Edge.Flow.Edge.Value, r => r.Hydraulic.Edge.Flow);
        int ground = 0, sea = 0, bank = 0, river = 0, mouth = 0, coast = 0;
        // Exercise existing structural links only. Positive sample cargo
        // is geometry QA evidence, explicitly not an economic sale.
        foreach (var link in graph.Links.GroupBy(l => (l.Kind,
            RiverCount: (l.A.Kind == FoundationMixedLocationKind.RiverEdge ? 1 : 0) +
                (l.B.Kind == FoundationMixedLocationKind.RiverEdge ? 1 : 0))).Select(g => g.First()))
        {
            var loads = new[] {
                new FoundationMixedDirectedCargoLoad(link.A, link.B, link.Kind, Grain, 2UL),
                new FoundationMixedDirectedCargoLoad(link.B, link.A, link.Kind, Grain, 3UL),
                new FoundationMixedDirectedCargoLoad(link.A, link.B, link.Kind, Wood, 7UL)
            };
            var rows = FoundationMixedTradeGeometry.Project(graph, incidence, loads);
            Assert.All(rows, row =>
            {
                Assert.Equal(12UL, row.TotalCargoMicro);
                Assert.Equal(5UL, row.ByCommodity.Single(c => c.Commodity == Grain).CargoMicro);
                Assert.Equal(7UL, row.ByCommodity.Single(c => c.Commodity == Wood).CargoMicro);
            });
            bool ar = link.A.Kind == FoundationMixedLocationKind.RiverEdge;
            bool br = link.B.Kind == FoundationMixedLocationKind.RiverEdge;
            var a = ar ? Mid(link.A.Ordinal) : Center(link.A.Ordinal);
            var b = br ? Mid(link.B.Ordinal) : Center(link.B.Ordinal);
            if (link.Kind == FoundationMixedFreightLinkKind.Aquatic && (ar || br))
            {
                Assert.Equal(2, rows.Count);
                var junction = ar && br
                    ? edges[link.A.Ordinal].IncidentVertexIds.Intersect(edges[link.B.Ordinal].IncidentVertexIds).Single()
                    : rivers[(ar ? link.A : link.B).Ordinal].To;
                Assert.Contains(rows, r => Joins(r, a, Vertex(junction.Value)));
                Assert.Contains(rows, r => Joins(r, Vertex(junction.Value), b));
                Assert.DoesNotContain(rows, r => Joins(r, a, b));
                if (ar && br) river++; else mouth++;
            }
            else
            {
                Assert.True(Joins(Assert.Single(rows), a, b));
                if (link.Kind == FoundationMixedFreightLinkKind.Ground) ground++;
                else if (link.Kind == FoundationMixedFreightLinkKind.Aquatic) sea++;
                else if (ar || br) bank++;
                else coast++;
            }
        }
        Assert.True(ground > 0 && sea > 0 && bank > 0 && river > 0 && mouth > 0 && coast > 0);
        Assert.Empty(FoundationMixedTradeGeometry.Project(graph, incidence, Array.Empty<FoundationMixedDirectedCargoLoad>()));
        var first = graph.Links[0];
        Assert.Throws<InvalidOperationException>(() => FoundationMixedTradeGeometry.Project(graph, incidence,
            new[] { new FoundationMixedDirectedCargoLoad(first.A, first.A, first.Kind, Grain, 1UL) }));

        // An actual structural audit of an explicitly selected existing
        // river-bank route, not a claim that this route clears the market.
        var banks = graph.Topology.BankAccesses.Where(x => x.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
            .GroupBy(x => x.Water).First().ToArray();
        var left = FoundationMixedLocation.Ground(banks[0].Land);
        var right = FoundationMixedLocation.Ground(banks[1].Land);
        var leftLink = graph.Links.Single(l => l.PortAccess == banks[0]);
        var rightLink = graph.Links.Single(l => l.PortAccess == banks[1]);
        var route = new FoundationSpillMixedRoute(checked(leftLink.AtoBHalfMicro + rightLink.BtoAHalfMicro),
            new[] { leftLink, rightLink });
        var audit = FoundationMixedRouteAuditor.Audit(graph, "r244d-geometry-qa",
            new[] { new FoundationMixedDeliveryEvidence(1UL, Grain, 13UL, "r244d-geometry-qa", left, right, route) });
        var projected = FoundationMixedTradeGeometry.Project(graph, incidence, audit.Loads);
        Assert.Equal(2, projected.Count);
        Assert.All(projected, r => Assert.Equal(13UL, r.TotalCargoMicro));
        Assert.Equal(hash, new CanonicalWorldStateHasher().Compute(opened));
        Console.WriteLine($"GA_NEXT_R244D_PASS ground={ground} coast={coast} sea={sea} bank={bank} river={river} mouth={mouth} geometry_only=true state_preserved=true");
    }

    [Fact]
    public void R244FParticipantMixedGeometryFiltersBeforeAggregating()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var identity = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, fine);
        var policy = Configuration();
        var opened = FoundationFineFirstEconomicCycleGate.OpenNewEconomy(
            demo.Snapshot, world, incidence, fine, identity, policy);
        var hash = new CanonicalWorldStateHasher().Compute(opened);
        var graph = FoundationSpillMixedFreightPreview.FromSnapshot(opened, world, incidence, fine,
            policy.OperatingTransport, policy.MonetaryConstruction, Red);
        var banks = graph.Topology.BankAccesses.Where(x => x.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
            .GroupBy(x => x.Water).First().ToArray();
        var a = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, banks[0].Land);
        var b = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, banks[1].Land);
        var left = graph.Links.Single(l => l.PortAccess == banks[0]);
        var right = graph.Links.Single(l => l.PortAccess == banks[1]);
        var forward = new FoundationSpillMixedRoute(checked(left.AtoBHalfMicro + right.BtoAHalfMicro),
            new[] { left, right });
        var reverse = new FoundationSpillMixedRoute(checked(right.AtoBHalfMicro + left.BtoAHalfMicro),
            new[] { right, left });
        var local = new FoundationSpillMixedRoute(0UL, Array.Empty<FoundationSpillMixedLink>());
        // Structural QA only, not forced market sales. All three remote
        // deliveries share the same two bank segments, but not all are
        // observable by both civilizations.
        var deliveries = new[]
        {
            new FoundationMixedTradeDelivery(1UL, Red, Red, a, b, Grain, 2UL, forward),
            new FoundationMixedTradeDelivery(2UL, Red, Blue, a, b, Grain, 3UL, forward),
            new FoundationMixedTradeDelivery(3UL, Blue, Blue, b, a, Wood, 7UL, reverse),
            new FoundationMixedTradeDelivery(4UL, Blue, Blue, b, b, Grain, 11UL, local)
        };
        var visible = FoundationMixedTradeParticipantProjection.FromDeliveries(
            opened, world, incidence, fine, policy, deliveries);
        Assert.Equal(2, visible.Count);
        Assert.Equal(2, visible[Red].Count);
        Assert.Equal(2, visible[Blue].Count);
        Assert.All(visible[Red], s =>
        {
            Assert.Equal(5UL, s.TotalCargoMicro);
            Assert.Equal(5UL, Assert.Single(s.ByCommodity).CargoMicro);
            Assert.Equal(Grain, Assert.Single(s.ByCommodity).Commodity);
        });
        Assert.All(visible[Blue], s =>
        {
            Assert.Equal(10UL, s.TotalCargoMicro);
            Assert.Equal(3UL, s.ByCommodity.Single(c => c.Commodity == Grain).CargoMicro);
            Assert.Equal(7UL, s.ByCommodity.Single(c => c.Commodity == Wood).CargoMicro);
        });
        Assert.True(FoundationMixedTradeParticipantProjection.Identical(visible,
            FoundationMixedTradeParticipantProjection.FromDeliveries(opened, world, incidence, fine,
                policy, deliveries.Reverse())));
        var forged = visible.ToDictionary(x => x.Key, x => x.Value);
        forged[Red] = visible[Blue];
        Assert.False(FoundationMixedTradeParticipantProjection.Identical(visible, forged));
        Assert.Throws<InvalidOperationException>(() => FoundationMixedTradeParticipantProjection.FromDeliveries(
            opened, world, incidence, fine, policy, deliveries.Concat(new[] { deliveries[0] })));
        Assert.Throws<InvalidOperationException>(() => FoundationMixedTradeParticipantProjection.FromDeliveries(
            opened, world, incidence, fine, policy, new[] { deliveries[0] with { Buyer = new CivilizationId(99UL) } }));
        var empty = FoundationMixedTradeParticipantProjection.FromDeliveries(
            opened, world, incidence, fine, policy, Array.Empty<FoundationMixedTradeDelivery>());
        Assert.All(empty.Values, segments => Assert.Empty(segments));
        Assert.Equal(hash, new CanonicalWorldStateHasher().Compute(opened));
        Console.WriteLine("GA_NEXT_R244F_PASS participants=2 domestic_once=true unrelated_hidden=true replay_geometry=true no_publication=true state_preserved=true");
    }

    [Fact]
    public void R244GRestrictedMixedTemporalJournalCreditsRealTreasuryAndReplays()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var identity = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, fine);
        var policy = Configuration();
        var opened = FoundationFineFirstEconomicCycleGate.OpenNewEconomy(
            demo.Snapshot, world, incidence, fine, identity, policy);
        var current = FoundationPersistedEdgeTravelTransitions.DeployEmpty(opened);
        var openingHash = new CanonicalWorldStateHasher().Compute(current);
        var original = current;
        var validator = new PhysicalTacticalWorkerMoveEventExecutor(world, incidence, fine, identity);
        var movement = new FoundationGroundEdgeTravelTimePolicy(1_400_000UL);
        var mixed = new FoundationMixedTemporalSettlementConfiguration(world, policy);
        for (ulong turn = 1; turn <= 2; turn++)
        {
            var context = new SimulationContext(new TurnNumber(turn), new SimulationSeed(712UL));
            var receipt = FoundationTemporalEconomicJournalGate.CloseAndReplayWithInvestments(
                current, Array.Empty<ISimulationEvent>(), validator, movement, incidence,
                policy.Settlement, context, investmentExecutor: null, signedFine: fine, mixedSettlement: mixed);
            var ev = receipt.EconomicEvent;
            Assert.True(receipt.ReplayMatched);
            Assert.True(ev.UsesMixedFreight);
            Assert.NotNull(ev.AuditedParticipantEdges);
            Assert.NotNull(ev.AuditedMixedParticipantGeometry);
            Assert.Equal(2, ev.AuditedMixedParticipantGeometry!.Count);
            Assert.Equal(turn, receipt.Next.Treasury.LastSettledEconomicCycleOrdinal);
            Assert.Equal(5_000_000UL, ev.ProducedGoodsMicro);
            Assert.True(ev.GrossSalesScaled.Sign > 0);
            Assert.Equal(ev.GrossSalesScaled, ev.PhysicalFreightScaled + ev.TotalCivilizationCreditsScaled);
            foreach (var credit in ev.Credits)
                Assert.Equal(credit.CashCreditScaled, receipt.Next.Treasury.Get(credit.Civilization).CashScaled -
                    current.Treasury.Get(credit.Civilization).CashScaled);
            Assert.Throws<InvalidOperationException>(() => FoundationTemporalEconomicJournalGate.ReplayJournal(
                current, receipt.Journal, validator, movement, incidence, policy.Settlement, context, fine));
            current = receipt.Next;
            Console.WriteLine($"GA_NEXT_R244G_TURN cycle={turn} sold={ev.ProducedGoodsMicro} gross={ev.GrossSalesScaled} freight={ev.PhysicalFreightScaled} credits={ev.TotalCivilizationCreditsScaled} replay=true");
        }
        Assert.Equal(openingHash, new CanonicalWorldStateHasher().Compute(original));
        Console.WriteLine("GA_NEXT_R244G_PASS real_treasury=true independent_replay=true restricted_opt_in=true normal_host_unchanged=true");
    }
}
