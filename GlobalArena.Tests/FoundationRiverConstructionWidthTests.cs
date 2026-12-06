using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationRiverConstructionWidthTests
{
    private static FoundationMonetaryConstructionPolicy Money(bool enabled) =>
        new(2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL, enabled);

    [Fact]
    public void WidthSurchargeIsUnboundedContinuousInModelAndExactInMoney()
    {
        var policy = Money(true);
        Assert.Equal(0UL, policy.RiverConstructionSurchargeMoneyMicro(0));
        Assert.Equal(20_000UL, policy.RiverConstructionSurchargeMoneyMicro(100));
        Assert.Equal(200_000UL, policy.RiverConstructionSurchargeMoneyMicro(10_000));
        Assert.Equal(2_000_000UL, policy.RiverConstructionSurchargeMoneyMicro(1_000_000));
        Assert.Equal(4_000_000UL, policy.RiverConstructionSurchargeMoneyMicro(4_000_000));
        Assert.Equal(20_000_000UL, policy.RiverConstructionSurchargeMoneyMicro(100_000_000));
        Assert.Throws<ArgumentOutOfRangeException>(() => policy.RiverConstructionSurchargeMoneyMicro(-1));
        Assert.Equal(0UL, Money(false).RiverConstructionSurchargeMoneyMicro(1_000_000));
        Assert.Throws<ArgumentException>(() => new FoundationMonetaryConstructionPolicy(2, 2, 6, 1, true));
        ulong previous = 0;
        foreach (long flow in new long[] { 1, 100, 499_999, 500_000, 500_001, 999_999, 1_000_000, 1_000_001, long.MaxValue })
        {
            ulong actual = policy.RiverConstructionSurchargeMoneyMicro(flow);
            Assert.True(actual >= previous);
            BigInteger square = (BigInteger)2_000_000 * 2_000_000 * flow / 1_000_000;
            Assert.True((BigInteger)actual * actual <= square);
            Assert.True(((BigInteger)actual + 1) * ((BigInteger)actual + 1) > square);
            previous = actual;
        }
    }

    [Fact]
    public void SignedDrainageChangesOnlyConstructionReferenceAndLeavesNaturalMixedFreightIntact()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var operating = new FoundationNaturalTransportSeedingPolicy(
            new(250_000UL, 1_000_000UL), new(500_000UL, 500_000UL), new(25_000UL, 100_000UL), 10_000UL);
        var baseline = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world, incidence, fine, operating, Money(false));
        var width = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world, incidence, fine, operating, Money(true));
        var repeated = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world, incidence, fine, operating, Money(true));
        Assert.Equal(width.Transport.Edges.ToArray(), repeated.Transport.Edges.ToArray());
        var graph = FoundationSpillMixedFreightPreview.Generate(world, incidence, fine, operating, Money(false));
        var candidate = FoundationSpillMixedFreightPreview.Generate(world, incidence, fine, operating, Money(true));
        Assert.Equal(graph.Links.ToArray(), candidate.Links.ToArray());
        var readings = graph.Thermal.Readings.ToDictionary(r => r.Hydraulic.Edge.Flow.Edge);
        int invisible = 0, visible = 0, zero = 0, slowerCapital = 0;
        foreach (var pair in baseline.Transport.Edges.Zip(width.Transport.Edges))
        {
            var old = pair.First;
            var now = pair.Second;
            long flow = readings.TryGetValue(old.Edge.FineStrategicEdgeId, out var reading) ? reading.Hydraulic.Edge.Flow.FlowRaw : 0;
            ulong surcharge = Money(true).RiverConstructionSurchargeMoneyMicro(flow);
            Assert.Equal(old with { NaturalConstructionCostMoneyMicro = checked(old.NaturalConstructionCostMoneyMicro!.Value + surcharge) }, now);
            if (surcharge == 0UL) { zero++; continue; }
            if (reading.Kind == FoundationFineRiverKind.NotCanonized) invisible++; else visible++;
            ulong i = 4_000_000UL;
            ulong oldCost = FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(old, i);
            ulong newCost = FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(now, i);
            Assert.True(newCost >= oldCost);
            if (newCost > oldCost) slowerCapital++;
        }
        Assert.True(invisible > 0 && visible > 0 && zero > 0 && slowerCapital > 0);
        // Seed the actual signed transport ledger and ensure the mixed
        // snapshot graph accepts and rederives its monetary references.
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, fine);
        var opening = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(width.Transport, world, incidence, fine, signature)
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                demo.Session.Snapshot.Civilizations.Civilizations.Select(c => (c, 0UL))));
        var seller = opening.Civilizations.Civilizations.First();
        var actual = FoundationSpillMixedFreightPreview.FromSnapshot(opening, world, incidence, fine, operating, Money(true), seller);
        var replay = FoundationSpillMixedFreightPreview.FromSnapshot(opening, world, incidence, fine, operating, Money(true), seller);
        Assert.Equal(actual.Links.ToArray(), replay.Links.ToArray());
        Assert.Throws<InvalidOperationException>(() =>
            FoundationSpillMixedFreightPreview.FromSnapshot(opening, world, incidence, fine, operating, Money(false), seller));
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R245A_WIDTH_PASS invisible={invisible} visible={visible} zero={zero} capital_response={slowerCapital} natural_freight_unchanged=true");
    }
}
