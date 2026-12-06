using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationLogisticsResourceLoadTests
{
    [Fact]
    public void DirectedCargoSharesResourcesWithoutCountingPhantomRiverOrSeaLoad()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var policy = new FoundationNaturalTransportSeedingPolicy(
            new(250_000UL, 1_000_000UL), new(500_000UL, 500_000UL),
            new(25_000UL, ulong.MaxValue), 10_000UL);
        var money = new FoundationMonetaryConstructionPolicy(
            2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL);
        var potential = FoundationCanonicalRiverCapacityPreview.Generate(
            world, incidence, fine, policy, money, 1_000_000L, 500_000UL);
        var graph = FoundationSpillMixedFreightPreview.Generate(world, incidence, fine, policy, money);
        var river = graph.Links.First(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic &&
            l.A.Kind == FoundationMixedLocationKind.RiverEdge && l.B.Kind == FoundationMixedLocationKind.RiverEdge);
        var mouth = graph.Links.First(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic &&
            l.A.Kind != l.B.Kind);
        var sea = graph.Links.First(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic &&
            l.A.Kind == FoundationMixedLocationKind.SeaTile && l.B.Kind == FoundationMixedLocationKind.SeaTile);
        var ground = graph.Links.First(l => l.Kind == FoundationMixedFreightLinkKind.Ground);
        var banks = graph.Links.Where(l => l.PortAccess is { } p &&
            p.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
            .GroupBy(l => l.PortAccess!.Value.Water).First().ToArray();
        Assert.Equal(2, banks.Length);
        var coast = graph.Links.First(l => l.PortAccess is { } p &&
            p.Water.Kind == FoundationAquaticLocationKind.SeaTile);

        FoundationMixedDirectedCargoLoad Load(FoundationSpillMixedLink l, ulong cargo, bool reverse = false) =>
            new(reverse ? l.B : l.A, reverse ? l.A : l.B, l.Kind,
                new CommodityId(reverse ? 2U : 1U), cargo);
        IReadOnlyList<FoundationLogisticsResourceLoad> Project(params FoundationMixedDirectedCargoLoad[] rows) =>
            FoundationLogisticsResourceLoadPreview.Project(potential, graph, rows);

        var rr = Project(Load(river, 10), Load(river, 7, true));
        Assert.Equal(2, rr.Count);
        Assert.All(rr, x =>
        {
            Assert.Equal(FoundationLogisticsResourceKind.RiverHalfReach, x.Resource.Kind);
            Assert.Equal(17UL, x.CargoMicro);
        });
        Assert.Equal(rr[0].Resource.Secondary, rr[1].Resource.Secondary);
        Assert.Equal(new[] { river.A.Ordinal, river.B.Ordinal }.OrderBy(x => x).ToArray(),
            rr.Select(x => x.Resource.Primary).ToArray());

        var mr = Assert.Single(Project(Load(mouth, 9)));
        var riverNode = mouth.A.Kind == FoundationMixedLocationKind.RiverEdge ? mouth.A : mouth.B;
        var reach = potential.Reaches.Single(r => r.FromHalf.Edge.Value == riverNode.Ordinal);
        Assert.Equal(new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.RiverHalfReach,
            riverNode.Ordinal, reach.ToHalf.Endpoint.Value), mr.Resource);
        Assert.Equal(9UL, mr.CargoMicro);
        Assert.Empty(Project(Load(sea, 100)));

        var ferry = Project(Load(banks[0], 12), Load(banks[1], 12, true));
        Assert.Equal(2, ferry.Count);
        Assert.All(ferry, x =>
        {
            Assert.Equal(FoundationLogisticsResourceKind.RiverBankAccess, x.Resource.Kind);
            Assert.Equal(12UL, x.CargoMicro);
        });
        Assert.NotEqual(ferry[0].Resource, ferry[1].Resource);
        var gr = Assert.Single(Project(Load(ground, 5), Load(ground, 6, true)));
        Assert.Equal(new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,
            ground.GroundEdge!.Value.Value), gr.Resource);
        Assert.Equal(11UL, gr.CargoMicro);
        Assert.Equal(FoundationLogisticsResourceKind.MaritimeAccess,
            Assert.Single(Project(Load(coast, 4))).Resource.Kind);

        var all = new[] { Load(river, 10), Load(river, 7, true), Load(mouth, 9),
            Load(sea, 100), Load(banks[0], 12), Load(banks[1], 12, true), Load(ground, 5), Load(coast, 4) };
        Assert.Equal(Project(all).ToArray(), Project(all.Reverse().ToArray()).ToArray());
        Assert.Equal(checked(34UL + 9UL + 24UL + 5UL + 4UL),
            Project(all).Aggregate(0UL, (sum, row) => checked(sum + row.CargoMicro)));
        Assert.Throws<ArgumentException>(() => Project(Load(river, 0)));
        Assert.Throws<ArgumentException>(() => Project(Load(river, 1) with { Kind = FoundationMixedFreightLinkKind.Ground }));
        Assert.Throws<OverflowException>(() => Project(Load(ground, ulong.MaxValue), Load(ground, 1)));
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
    }
}
