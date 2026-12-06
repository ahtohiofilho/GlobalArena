using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationLogisticsSnapshotCongestionTests
{
    [Fact]
    public void RealCapitalBindsGroundAndCoastWithoutInventingRiverBankAssets()
    {
        var host = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var world = host.Session.GeneratedWorld;
        var incidence = host.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var identity = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, fine);
        var originalHash = host.StateHash;
        var red = new CivilizationId(1UL);
        var blue = new CivilizationId(2UL);
        var operating = new FoundationNaturalTransportSeedingPolicy(
            new(250_000UL, 1_000_000UL), new(500_000UL, 500_000UL),
            new(25_000UL, ulong.MaxValue), 10_000UL);
        var money = new FoundationMonetaryConstructionPolicy(
            2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL);
        var natural = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(
            world, incidence, fine, operating, money);
        var opening = host.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, identity)
            .DeployInitialFineFirstPhysicalTransport(natural.Transport, world, incidence, fine, identity)
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(new[]
            {
                (red, 1_000_000_000_000UL), (blue, 1_000_000_000_000UL)
            }));
        var potential = FoundationCanonicalRiverCapacityPreview.Generate(
            world, incidence, fine, operating, money, 1_000_000L, 500_000UL);
        var sensitivity = new FoundationLogisticsSensitivityReferences(50_000, 1_000_000, 500_000);
        var first = FoundationLogisticsResourceCongestionPreview.FromSnapshot(
            potential, opening, world, incidence, fine, operating, money, red, sensitivity);
        var ground = first.Graph.Links.First(l => l.Kind == FoundationMixedFreightLinkKind.Ground);
        var coast = first.Graph.Links.First(l => l.PortAccess is { } p &&
            p.Water.Kind == FoundationAquaticLocationKind.SeaTile);
        var groundId = ground.InventoryEdge!.Value;
        var coastId = coast.InventoryEdge!.Value;
        ulong gSpend = 3UL * opening.Transport.Edges.Single(e => e.Edge == groundId).NaturalConstructionCostMoneyMicro!.Value;
        ulong cSpend = 3UL * opening.Transport.Edges.Single(e => e.Edge == coastId).NaturalConstructionCostMoneyMicro!.Value;
        var invested = opening.RecordMonetaryInfrastructureInvestment(blue, groundId, gSpend)
            .RecordMonetaryInfrastructureInvestment(blue, coastId, cSpend);
        var investedHash = new CanonicalWorldStateHasher().Compute(invested);
        var current = FoundationLogisticsResourceCongestionPreview.FromSnapshot(
            potential, invested, world, incidence, fine, operating, money, red, sensitivity);
        var keys = new[]
        {
            new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing, ground.GroundEdge!.Value.Value),
            new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.MaritimeAccess,
                coast.PortAccess!.Value.Land.Value, coast.PortAccess.Value.Water.Ordinal)
        };
        foreach (var key in keys)
        {
            var p = current.Profiles.Single(x => x.Resource == key);
            var old = first.Profiles.Single(x => x.Resource == key);
            Assert.Equal(key == keys[0] ? gSpend : cSpend, p.ActivatedCapitalMoneyMicro);
            Assert.True(p.ForwardFreeHalfMicro < old.ForwardFreeHalfMicro);
            Assert.Equal(old.NaturalReferenceCargoMicro, p.NaturalReferenceCargoMicro);
        }
        Assert.All(current.Profiles.Where(p => p.Resource.Kind is FoundationLogisticsResourceKind.RiverBankAccess or FoundationLogisticsResourceKind.RiverHalfReach),
            p => Assert.Equal(0UL, p.ActivatedCapitalMoneyMicro));
        var loads = keys.Select(k => new FoundationLogisticsResourceLoad(k, 1_000_000UL)).ToArray();
        var quotes = FoundationLogisticsResourceCongestionPreview.Next(current.Profiles, loads, 4);
        foreach (var key in keys)
        {
            var q = quotes.Single(x => x.Profile.Resource == key);
            Assert.Equal(2UL * q.Profile.NaturalReferenceCargoMicro, q.EffectiveReferenceCargoMicro);
            Assert.True(q.ForwardNextSurchargeHalfMicro > 0);
        }
        var repriced = current.Graph.WithResourceCongestion(potential, quotes);
        var sparse = quotes.Where(q => q.ForwardNextSurchargeHalfMicro != 0 || q.ReverseNextSurchargeHalfMicro != 0)
            .ToDictionary(q => q.Profile.Resource, q => (q.ForwardNextSurchargeHalfMicro, q.ReverseNextSurchargeHalfMicro));
        Assert.NotEmpty(sparse);
        var active = current.Graph.WithOpeningCongestion(current.Profiles, sparse, 1_000_000L, 500_000UL);
        Assert.Equal(repriced.Links.ToArray(), active.Links.ToArray());
        Assert.Same(current.Graph, current.Graph.WithOpeningCongestion(current.Profiles,
            new Dictionary<FoundationLogisticsResourceKey, (ulong Forward, ulong Reverse)>(), 1_000_000L, 500_000UL));
        var activeGround = active.Links.Single(l => l.InventoryEdge == groundId);
        var freeGround = current.Graph.Links.Single(l => l.InventoryEdge == groundId);
        Assert.True(activeGround.AtoBHalfMicro > freeGround.AtoBHalfMicro);
        Assert.Equal(freeGround.SellerTariffHalfMicro, activeGround.SellerTariffHalfMicro);
        Assert.Equal(current.Graph.QuotedSeller, repriced.QuotedSeller);
        Assert.Equal(current.Graph.Locations.ToArray(), repriced.Locations.ToArray());
        for (int i = 0; i < repriced.Links.Count; i++)
        {
            var old = current.Graph.Links[i]; var next = repriced.Links[i];
            Assert.Equal(old, next with { AtoBHalfMicro = old.AtoBHalfMicro, BtoAHalfMicro = old.BtoAHalfMicro });
            Assert.True(next.AtoBHalfMicro >= old.AtoBHalfMicro);
            Assert.True(next.BtoAHalfMicro >= old.BtoAHalfMicro);
        }
        Assert.Equal(investedHash, new CanonicalWorldStateHasher().Compute(invested));
        Assert.Equal(originalHash, host.StateHash);
    }

    [Fact]
    public void RiverJunctionChargesEachDirectionalHalfAndOceanNeverChanges()
    {
        var host = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = host.Session.GeneratedWorld; var incidence = host.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var operating = new FoundationNaturalTransportSeedingPolicy(
            new(250_000UL, 1_000_000UL), new(500_000UL, 500_000UL),
            new(25_000UL, ulong.MaxValue), 10_000UL);
        var money = new FoundationMonetaryConstructionPolicy(2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL);
        var potential = FoundationCanonicalRiverCapacityPreview.Generate(world, incidence, fine, operating, money, 1_000_000L, 500_000UL);
        var graph = FoundationSpillMixedFreightPreview.Generate(world, incidence, fine, operating, money);
        var profiles = FoundationLogisticsResourceCongestionPreview.NaturalProfiles(potential, graph, new(50_000, 1_000_000, 500_000));
        var junction = graph.Links.First(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic &&
            l.A.Kind == FoundationMixedLocationKind.RiverEdge && l.B.Kind == FoundationMixedLocationKind.RiverEdge);
        var loads = FoundationLogisticsResourceLoadPreview.Project(potential, graph,
            new[] { new FoundationMixedDirectedCargoLoad(junction.A, junction.B, junction.Kind, new CommodityId(1U), 1_000_000UL) });
        var quotes = FoundationLogisticsResourceCongestionPreview.Next(profiles, loads, 4);
        var repriced = graph.WithResourceCongestion(potential, quotes);
        var mapped = repriced.Links.Single(l => l.A == junction.A && l.B == junction.B);
        var qa = quotes.Single(q => q.ObservedCargoMicro > 0 && q.Profile.Resource.Primary == junction.A.Ordinal &&
            q.Profile.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach);
        var qb = quotes.Single(q => q.ObservedCargoMicro > 0 && q.Profile.Resource.Primary == junction.B.Ordinal &&
            q.Profile.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach);
        var a = potential.Reaches.Single(r => r.FromHalf.Edge.Value == junction.A.Ordinal);
        var b = potential.Reaches.Single(r => r.FromHalf.Edge.Value == junction.B.Ordinal);
        bool ad = qa.Profile.Resource.Secondary == a.ToHalf.Endpoint.Value;
        bool bd = qb.Profile.Resource.Secondary == b.FromHalf.Endpoint.Value;
        Assert.Equal(checked(junction.AtoBHalfMicro +
            (ad ? qa.ForwardNextSurchargeHalfMicro : qa.ReverseNextSurchargeHalfMicro) +
            (bd ? qb.ForwardNextSurchargeHalfMicro : qb.ReverseNextSurchargeHalfMicro)), mapped.AtoBHalfMicro);
        Assert.Equal(checked(junction.BtoAHalfMicro +
            (ad ? qa.ReverseNextSurchargeHalfMicro : qa.ForwardNextSurchargeHalfMicro) +
            (bd ? qb.ReverseNextSurchargeHalfMicro : qb.ForwardNextSurchargeHalfMicro)), mapped.BtoAHalfMicro);
        Assert.Equal(graph.Links.Where(l => l.A.Kind == FoundationMixedLocationKind.SeaTile && l.B.Kind == FoundationMixedLocationKind.SeaTile).ToArray(),
            repriced.Links.Where(l => l.A.Kind == FoundationMixedLocationKind.SeaTile && l.B.Kind == FoundationMixedLocationKind.SeaTile).ToArray());
        Assert.Throws<ArgumentException>(() => graph.WithResourceCongestion(potential, quotes.Skip(1)));
    }
}
