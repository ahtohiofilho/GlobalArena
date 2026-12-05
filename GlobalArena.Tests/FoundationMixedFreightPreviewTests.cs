using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationMixedFreightPreviewTests
{
    [Fact]
    public void R243KMixedRoutesPreservePortCostsAndExcludeWaterCongestion()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var thresholds = FoundationFineRiverThresholds.R243GProvisionalG18;
        // Diagnostic high land/cheap port rates intentionally make aquatic
        // alternatives attractive. These are not gameplay defaults.
        var policy = new FoundationNaturalTransportSeedingPolicy(
            new(10_000_000UL, 1_000_000UL), new(1_000_000UL, 500_000UL),
            new(25_000UL, 100_000UL), 10_000UL);
        var money = new FoundationMonetaryConstructionPolicy(
            2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL);
        var riverPolicy = new FoundationExperimentalRiverFreightPolicy(thresholds, 4U);
        var topology = FoundationFineAquaticTopology.Generate(world, incidence, fine, thresholds);
        var ports = FoundationAquaticPortPreview.Generate(topology, policy, money);
        var graph = FoundationMixedFreightPreview.Generate(world, incidence, fine, policy, money, riverPolicy, ports);
        Assert.Equal(topology.SourceIdentity, graph.SourceIdentity);
        Assert.Equal(topology.Links.Count, graph.Links.Count(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic));
        Assert.Equal(ports.Ports.Count, graph.Links.Count(l => l.Kind == FoundationMixedFreightLinkKind.PortAccess));
        Assert.All(graph.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic), l =>
        {
            Assert.Equal(ulong.MaxValue, l.ReferenceCargoMicro);
            Assert.Equal(policy.Sea.FreePhysicalCostMicroPerWholeCargoUnit, l.UnitCostMicro);
            Assert.Null(l.PortAccess);
        });
        var coastal = ports.Ports.First(p => p.Access.Water.Kind == FoundationAquaticLocationKind.SeaTile);
        var banks = ports.Ports.Where(p => p.Access.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
            .GroupBy(p => p.Access.Water).First().ToArray();
        var bank = banks[0];
        ulong congestion = FoundationMixedFreightPreview.NextPortSurcharge(bank, 0UL, bank.ReferenceCargoMicro, 4U);
        Assert.Equal(250_000UL, congestion);
        Assert.Equal(congestion, FoundationMixedFreightPreview.NextPortSurcharge(coastal, 0UL, coastal.ReferenceCargoMicro, 4U));
        Assert.True(FoundationMixedFreightPreview.NextPortSurcharge(bank, congestion, 0UL, 4U) < congestion);
        var funded = ports.WithHypotheticalActivatedInvestment(bank.Access, new CivilizationId(1UL),
            bank.ReferenceConstructionMoneyMicro);
        var frozen = new Dictionary<FoundationAquaticBankAccess, ulong>
            { [bank.Access] = congestion, [coastal.Access] = congestion };
        var adjusted = FoundationMixedFreightPreview.Generate(world, incidence, fine, policy, money, riverPolicy, funded, frozen);
        var adjustedReplay = FoundationMixedFreightPreview.Generate(world, incidence, fine, policy, money, riverPolicy, funded, frozen);
        Assert.Equal(adjusted.Links.ToArray(), adjustedReplay.Links.ToArray());
        Assert.Equal(2, graph.Links.Zip(adjusted.Links).Count(pair => pair.First != pair.Second));
        var portLinks = adjusted.Links.Where(l => l.PortAccess.HasValue).ToDictionary(l => l.PortAccess!.Value);
        Assert.Equal(bank.NaturalUnitCostMicro, portLinks[banks[1].Access].UnitCostMicro);
        Assert.Equal(coastal.EffectiveUnitCostMicro + congestion, portLinks[coastal.Access].UnitCostMicro);
        Assert.Equal(funded.Ports.Single(p => p.Access == bank.Access).EffectiveUnitCostMicro + congestion,
            portLinks[bank.Access].UnitCostMicro);

        var a = FoundationMixedLocation.Ground(banks[0].Access.Land);
        var b = FoundationMixedLocation.Ground(banks[1].Access.Land);
        var direct = graph.FindRoute(a, b);
        var land = graph.FindRoute(a, b, groundOnly: true);
        Assert.NotNull(direct);
        Assert.NotNull(land);
        Assert.Equal(2_000_000UL, direct!.UnitCostMicro);
        Assert.Equal(2, direct.Links.Count);
        Assert.All(direct.Links, l => Assert.Equal(FoundationMixedFreightLinkKind.PortAccess, l.Kind));
        Assert.True(land!.UnitCostMicro > direct.UnitCostMicro);

        // A real river mouth connects the two aquatic namespaces. Route
        // between its water positions must pay the positive aquatic rate.
        var mouth = topology.Links.First(l => l.A.Kind != l.B.Kind);
        var mouthRoute = graph.FindRoute(FoundationMixedLocation.Water(mouth.A), FoundationMixedLocation.Water(mouth.B));
        Assert.NotNull(mouthRoute);
        Assert.Single(mouthRoute!.Links);
        Assert.Equal(FoundationMixedFreightLinkKind.Aquatic, mouthRoute.Links[0].Kind);
        Assert.Equal(policy.Sea.FreePhysicalCostMicroPerWholeCargoUnit, mouthRoute.UnitCostMicro);
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243K_PASS nodes={graph.Locations.Count} links={graph.Links.Count} river_crossing={direct.UnitCostMicro} land_crossing={land.UnitCostMicro} port_surcharge={congestion} state_preserved=true");
    }
}
