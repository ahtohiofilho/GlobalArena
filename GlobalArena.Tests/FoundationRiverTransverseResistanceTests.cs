using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationRiverTransverseResistanceTests
{
    [Fact]
    public void ReferenceAndThresholdNeighborhoodsUseOneContinuousLaw()
    {
        const ulong rate = 250_000UL;
        Assert.Equal(rate, FoundationRiverTransverseResistance.Apply(rate, 0L));
        Assert.Equal(325_000UL, FoundationRiverTransverseResistance.Apply(rate, 10_000L));
        Assert.Equal(1_000_000UL, FoundationRiverTransverseResistance.Apply(rate, 1_000_000L));
        Assert.Equal(1_750_000UL, FoundationRiverTransverseResistance.Apply(rate, 4_000_000L));
        Assert.Equal(2_500_000UL, FoundationRiverTransverseResistance.Apply(rate, 9_000_000L));
        ulong previous = 0;
        foreach (long q in new long[] { 0, 1, 499_999, 500_000, 500_001, 999_999, 1_000_000, 1_000_001, long.MaxValue })
        {
            ulong actual = FoundationRiverTransverseResistance.Apply(rate, q);
            BigInteger square = (BigInteger)750_000 * 750_000 * q / 1_000_000;
            BigInteger increment = actual - rate;
            Assert.True(actual >= previous && increment * increment <= square && (increment + 1) * (increment + 1) > square);
            previous = actual;
        }
        foreach (long q in new[] { 500_000L, 1_000_000L })
            Assert.True(FoundationRiverTransverseResistance.Apply(rate,q+1) - FoundationRiverTransverseResistance.Apply(rate,q-1) <= 2UL);
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationRiverTransverseResistance.Apply(rate,-1));
    }

    [Fact]
    public void AllSignedPositiveFlowsAffectGroundOnlyWithoutChangingCartographyOrWater()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var legacy = new FoundationNaturalTransportSeedingPolicy(
            new(250_000UL,1_000_000UL),new(500_000UL,500_000UL),new(25_000UL,100_000UL),10_000UL);
        var continuous = new FoundationNaturalTransportSeedingPolicy(legacy.Land, legacy.Coast, legacy.Sea,
            legacy.LandSlopeCostMicroPerNormalizedElevation, true);
        var money = new FoundationMonetaryConstructionPolicy(2_000_000UL,4_000_000UL,6_000_000UL,1_000_000UL,true);
        var seed = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world,incidence,fine,legacy,money);
        var newerSeed = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world,incidence,fine,continuous,money);
        Assert.Equal(seed.Transport.Edges.ToArray(),newerSeed.Transport.Edges.ToArray());
        var old = FoundationSpillMixedFreightPreview.Generate(world,incidence,fine,legacy,money);
        var graph = FoundationSpillMixedFreightPreview.Generate(world,incidence,fine,continuous,money);
        Assert.Equal(old.Locations.ToArray(),graph.Locations.ToArray());
        Assert.Equal(old.Thermal.Readings.ToArray(),graph.Thermal.Readings.ToArray());
        var readings = graph.Thermal.Readings.ToDictionary(r => r.Hydraulic.Edge.Flow.Edge);
        var rows = seed.Transport.Edges.ToDictionary(r => r.Edge.FineStrategicEdgeId);
        int invisible = 0, visible = 0, zero = 0;
        foreach (var pair in old.Links.Zip(graph.Links))
        {
            var a = pair.First;
            var b = pair.Second;
            if (b.GroundEdge is not { } id) { Assert.Equal(a,b); continue; }
            long q = readings.TryGetValue(id,out var reading) ? reading.Hydraulic.Edge.Flow.FlowRaw : 0L;
            ulong rate = rows[id].FreePhysicalCostMicroPerWholeCargoUnit;
            ulong expected = checked(2UL * FoundationRiverTransverseResistance.Apply(rate,q));
            Assert.Equal(a with { AtoBHalfMicro=expected,BtoAHalfMicro=expected },b);
            if(q==0L) { zero++; Assert.Equal(a,b); }
            else if(reading.Kind==FoundationFineRiverKind.NotCanonized) { invisible++; Assert.True(b.AtoBHalfMicro>a.AtoBHalfMicro); }
            else visible++;
        }
        Assert.True(invisible>0 && visible>0 && zero>0);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(world,incidence,fine);
        var opening = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(world,incidence,fine,signature)
            .DeployInitialFineFirstPhysicalTransport(seed.Transport,world,incidence,fine,signature)
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                demo.Session.Snapshot.Civilizations.Civilizations.Select(c=>(c,0UL))));
        var seller=opening.Civilizations.Civilizations.First();
        var actual=FoundationSpillMixedFreightPreview.FromSnapshot(opening,world,incidence,fine,continuous,money,seller);
        var repeat=FoundationSpillMixedFreightPreview.FromSnapshot(opening,world,incidence,fine,continuous,money,seller);
        Assert.Equal(actual.Links.ToArray(),repeat.Links.ToArray());
        Assert.Equal(graph.Links.Select(x=>(x.A,x.B,x.AtoBHalfMicro,x.BtoAHalfMicro)),actual.Links.Select(x=>(x.A,x.B,x.AtoBHalfMicro,x.BtoAHalfMicro)));
        var without=FoundationSpillMixedFreightPreview.FromSnapshot(opening,world,incidence,fine,continuous,money,seller,includeHydrology:false);
        Assert.All(without.Links.Where(x=>x.GroundEdge.HasValue),x=>
            Assert.Equal(2UL*rows[x.GroundEdge!.Value].FreePhysicalCostMicroPerWholeCargoUnit,x.AtoBHalfMicro));
        Console.WriteLine($"GA_NEXT_R245C_CONTINUOUS_PASS invisible={invisible} visible={visible} zero={zero} water_unchanged=true replay=true");
    }
}
