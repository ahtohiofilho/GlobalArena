using System.Diagnostics;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class FoundationRiverLaggedCongestionShadowTests
{
    private readonly ITestOutputHelper _output;
    public FoundationRiverLaggedCongestionShadowTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void FrozenCensusUsesOneSharedAuditedHistoryAndConservesEveryCycle()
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
        var hash = new CanonicalWorldStateHasher().Compute(snapshot);
        var potential = FoundationCanonicalRiverCapacityPreview.Generate(
            world, incidence, fine, operating, money, 1_000_000L, 500_000UL);
        var sensitivity = new FoundationLogisticsSensitivityReferences(50_000, 1_000_000, 500_000);
        var cycles = FoundationRiverShadowMarket.EvaluateLaggedCongestion(
            snapshot, world, incidence, fine, config, potential, sensitivity, 4, 4);
        Assert.Equal(4, cycles.Count);
        Assert.True(cycles[0].Market.SoldGoodsMicro > 0);
        Assert.All(cycles[0].OpeningQuotes, q =>
        {
            Assert.Equal(0UL, q.ForwardNextSurchargeHalfMicro);
            Assert.Equal(0UL, q.ReverseNextSurchargeHalfMicro);
        });
        var graph = FoundationSpillMixedFreightPreview.FromSnapshot(
            snapshot, world, incidence, fine, operating, money, cycles[0].Market.RouteAudits[0].Seller);
        for (int i = 0; i < cycles.Count; i++)
        {
            var c = cycles[i];
            Assert.Equal(i + 1, c.Cycle);
            Assert.Equal(cycles[0].Market.SoldGoodsMicro, c.Market.SoldGoodsMicro);
            Assert.Equal(c.Market.GrossScaled, c.Market.FreightScaled + c.Market.TreasuryCreditScaled);
            Assert.All(c.Market.Sales, s => Assert.True(s.NetScaled.Sign >= 0));
            Assert.Equal(c.Loads.ToArray(), FoundationLogisticsResourceLoadPreview.Project(
                potential, graph, c.Market.RouteAudits.SelectMany(a => a.Loads)).ToArray());
            if (i > 0) Assert.Equal(cycles[i - 1].NextQuotes.ToArray(), c.OpeningQuotes.ToArray());
            Assert.Equal(c.NextQuotes.ToArray(), FoundationLogisticsResourceCongestionPreview.Next(
                c.OpeningQuotes.Select(q => q.Profile), c.Loads, 4, c.OpeningQuotes).ToArray());
            _output.WriteLine($"R246B4 cycle={c.Cycle} sold={c.Market.SoldGoodsMicro} remote={c.Market.RemoteGoodsMicro} river={c.Market.RiverGoodsMicro} resources={c.Loads.Count} changed={c.ChangedResourceLoads} freight={c.Market.FreightScaled} max_surcharge={c.NextQuotes.Max(q => q.ForwardNextSurchargeHalfMicro)}");
        }
        Assert.Equal(hash, new CanonicalWorldStateHasher().Compute(snapshot));

        // Reuse the signed census; compare complete detached nonlinear
        // allocations, not only costs. No additional world or CI workflow.
        var inputs = FoundationPhysicalCommodityDemandProjector.Project(snapshot.Workers, demand);
        FoundationRiverShadowArm Run(FoundationAutonomyMarketSearchMode mode, int round = 0)
        {
            using var profile = FoundationTurnProfiler.Begin(true)!;
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            var watch = Stopwatch.StartNew();
            var arm = FoundationRiverShadowMarket.EvaluateAutonomyCandidate(snapshot, world,
                incidence, fine, config, inputs, 20,
                FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy, searchMode: mode);
            watch.Stop();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
            var route = profile.Read().Single(p => p.Phase == "market_route_search");
            _output.WriteLine($"R246D6 round={round} mode={mode} ms={watch.Elapsed.TotalMilliseconds:F3} bytes={allocated} searches={route.Calls} route_us={route.ElapsedMicroseconds} route_bytes={route.AllocatedBytes} sold={arm.SoldGoodsMicro}");
            return arm;
        }
        var independent = Run(FoundationAutonomyMarketSearchMode.Independent);
        var shared = Run(FoundationAutonomyMarketSearchMode.Shared);
        var pruned = Run(FoundationAutonomyMarketSearchMode.SharedPruned);
        void SameMarket(FoundationRiverShadowArm actual)
        {
            Assert.Equal(independent.MarketTotals.ToArray(), actual.MarketTotals.ToArray());
            Assert.Equal((independent.SoldGoodsMicro, independent.RemoteGoodsMicro, independent.RiverGoodsMicro,
                independent.GrossScaled, independent.FreightScaled, independent.TollScaled, independent.TaxScaled,
                independent.NetScaled, independent.TreasuryCreditScaled),
                (actual.SoldGoodsMicro, actual.RemoteGoodsMicro, actual.RiverGoodsMicro,
                actual.GrossScaled, actual.FreightScaled, actual.TollScaled, actual.TaxScaled,
                actual.NetScaled, actual.TreasuryCreditScaled));
            Assert.Equal(independent.Sales.Count, actual.Sales.Count);
            for (int i = 0; i < independent.Sales.Count; i++)
            {
                var a = independent.Sales[i]; var b = actual.Sales[i];
                Assert.Equal(a with { Route = b.Route, AutonomyRoute = b.AutonomyRoute }, b);
                Assert.Equal(a.Route.CostHalfMicro, b.Route.CostHalfMicro);
                Assert.Equal(a.Route.Links.ToArray(), b.Route.Links.ToArray());
                var ar = a.AutonomyRoute!; var br = b.AutonomyRoute!;
                Assert.Equal(ar.CostHalfMicro, br.CostHalfMicro);
                Assert.Equal(ar.Steps.Count, br.Steps.Count);
                for (int k = 0; k < ar.Steps.Count; k++)
                {
                    var x = ar.Steps[k]; var y = br.Steps[k];
                    Assert.Equal(x with { MaritimeLeg = y.MaritimeLeg }, y);
                    if (x.MaritimeLeg is { } leg)
                    {
                        Assert.NotNull(y.MaritimeLeg);
                        Assert.Equal(leg with { SeaWitness = y.MaritimeLeg!.SeaWitness }, y.MaritimeLeg);
                        Assert.Equal(leg.SeaWitness.ToArray(), y.MaritimeLeg.SeaWitness.ToArray());
                    }
                    else Assert.Null(y.MaritimeLeg);
                }
            }
        }
        SameMarket(shared);
        SameMarket(pruned);
        // First A/B/C above is warm-up; rotate order across three measured
        // rounds on exactly the same immutable census and signed policy.
        var modes = new[] { FoundationAutonomyMarketSearchMode.Independent,
            FoundationAutonomyMarketSearchMode.Shared, FoundationAutonomyMarketSearchMode.SharedPruned };
        for (int round = 1; round <= 3; round++)
            for (int offset = 0; offset < modes.Length; offset++)
                SameMarket(Run(modes[(round - 1 + offset) % modes.Length], round));
        Assert.Equal(hash, new CanonicalWorldStateHasher().Compute(snapshot));
    }
}
