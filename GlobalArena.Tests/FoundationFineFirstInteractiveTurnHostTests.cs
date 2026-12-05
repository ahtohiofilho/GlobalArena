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
}
