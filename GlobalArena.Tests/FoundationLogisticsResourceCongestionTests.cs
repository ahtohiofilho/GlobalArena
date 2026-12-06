using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationLogisticsResourceCongestionTests
{
    [Fact]
    public void SharedCargoDrivesDirectionalQuotesAndUnusedResourcesDecay()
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
        var profiles = FoundationLogisticsResourceCongestionPreview.NaturalProfiles(
            potential, graph, new(50_000U, 1_000_000U, 500_000U));
        var river = graph.Links.First(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic &&
            l.A.Kind == FoundationMixedLocationKind.RiverEdge && l.B.Kind == FoundationMixedLocationKind.RiverEdge);
        var coast = graph.Links.First(l => l.PortAccess is { } p && p.Water.Kind == FoundationAquaticLocationKind.SeaTile);
        var loads = FoundationLogisticsResourceLoadPreview.Project(potential, graph, new FoundationMixedDirectedCargoLoad[]
        {
            new(river.A, river.B, river.Kind, new CommodityId(1U), 1_000_000UL),
            new(river.B, river.A, river.Kind, new CommodityId(2U), 1_000_000UL),
            new(coast.A, coast.B, coast.Kind, new CommodityId(1U), 500_000UL)
        });
        var first = FoundationLogisticsResourceCongestionPreview.Next(profiles, loads, 4);
        Assert.Equal(profiles.Count, first.Count);
        Assert.Equal(3, first.Count(q => q.ObservedCargoMicro != 0));
        foreach (var row in first.Where(q => q.ObservedCargoMicro != 0))
        {
            Assert.Equal(loads.Single(l => l.Resource == row.Profile.Resource).CargoMicro, row.ObservedCargoMicro);
            Assert.Equal(FoundationCapitalSensitiveCongestionPreview.NextSurcharge(
                row.Profile.ForwardFreeHalfMicro, 0, row.ObservedCargoMicro,
                row.EffectiveReferenceCargoMicro, row.Profile.PrimitiveSensitivityMicro, 4),
                row.ForwardNextSurchargeHalfMicro);
            Assert.Equal(FoundationCapitalSensitiveCongestionPreview.NextSurcharge(
                row.Profile.ReverseFreeHalfMicro, 0, row.ObservedCargoMicro,
                row.EffectiveReferenceCargoMicro, row.Profile.PrimitiveSensitivityMicro, 4),
                row.ReverseNextSurchargeHalfMicro);
        }
        var port = first.Single(q => q.ObservedCargoMicro != 0 &&
            q.Profile.Resource.Kind == FoundationLogisticsResourceKind.MaritimeAccess);
        Assert.Equal(250_000UL, port.ForwardNextSurchargeHalfMicro);
        Assert.Equal(port.ForwardNextSurchargeHalfMicro, port.ReverseNextSurchargeHalfMicro);
        Assert.All(first.Where(q => q.ObservedCargoMicro == 0), q => Assert.Equal(0UL, q.ForwardNextSurchargeHalfMicro));
        var second = FoundationLogisticsResourceCongestionPreview.Next(profiles,
            Array.Empty<FoundationLogisticsResourceLoad>(), 4, first);
        Assert.Equal(187_500UL, second.Single(q => q.Profile.Resource == port.Profile.Resource).ForwardNextSurchargeHalfMicro);
        Assert.Equal(first.ToArray(), FoundationLogisticsResourceCongestionPreview.Next(
            profiles.Reverse(), loads.Reverse(), 4).ToArray());
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
    }

    [Fact]
    public void ExplicitCapitalProfileUsesUniversalCapacityAndRejectsUnmappedCargo()
    {
        var key = new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing, 1);
        var natural = new FoundationLogisticsResourceProfile(key, 100_000, 100_000, 100, 50_000);
        var loads = new[] { new FoundationLogisticsResourceLoad(key, 100) };
        var first = FoundationLogisticsResourceCongestionPreview.Next(new[] { natural }, loads, 4);
        var improved = natural with { ForwardFreeHalfMicro = 50_000, ReverseFreeHalfMicro = 50_000,
            ActivatedCapitalMoneyMicro = 300, ReferenceConstructionMoneyMicro = 100 };
        var next = Assert.Single(FoundationLogisticsResourceCongestionPreview.Next(
            new[] { improved }, loads, 4, first));
        Assert.Equal(200UL, next.EffectiveReferenceCargoMicro);
        var fresh = Assert.Single(FoundationLogisticsResourceCongestionPreview.Next(
            new[] { improved }, loads, 4));
        Assert.True(next.ForwardNextSurchargeHalfMicro > fresh.ForwardNextSurchargeHalfMicro);
        Assert.Equal(FoundationCapitalSensitiveCongestionPreview.NextSurcharge(
            50_000, first[0].ForwardNextSurchargeHalfMicro, 100, 200, 50_000, 4, 300, 100),
            next.ForwardNextSurchargeHalfMicro);
        Assert.True(next.ForwardNextRateHalfMicro < first[0].ForwardNextRateHalfMicro);
        Assert.Throws<ArgumentException>(() => FoundationLogisticsResourceCongestionPreview.Next(
            new[] { natural }, new[] { new FoundationLogisticsResourceLoad(key with { Primary = 2 }, 100) }, 4));
        Assert.Throws<ArgumentException>(() => FoundationLogisticsResourceCongestionPreview.Next(
            new[] { natural with { NaturalReferenceCargoMicro = ulong.MaxValue } }, loads, 4));
    }
}
