using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationMixedFreightPreviewTests
{
    [Fact]
    public void R243USpillThermalMixedGraphPreservesBarriersAndDirectionalHalfCosts()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var policy = new FoundationNaturalTransportSeedingPolicy(
            new(10_000_000UL, 1_000_000UL), new(1_000_000UL, 500_000UL),
            new(25_000UL, 100_000UL), 10_000UL);
        var money = new FoundationMonetaryConstructionPolicy(
            2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL);
        var graph = FoundationSpillMixedFreightPreview.Generate(world, incidence, fine, policy, money);
        var repeat = FoundationSpillMixedFreightPreview.Generate(world, incidence, fine, policy, money);
        Assert.Equal(graph.Links.ToArray(), repeat.Links.ToArray());
        Assert.True(graph.Topology.UsesSpillThermal);
        Assert.Equal(graph.Thermal.SourceIdentity, graph.Topology.SourceIdentity);
        var candidates = graph.Directional.Readings.ToDictionary(r => r.River.Hydraulic.Edge.Flow.Edge.Value);
        Assert.Equal(176, candidates.Count);
        Assert.Equal(candidates.Keys.OrderBy(x => x).ToArray(), graph.Topology.Locations
            .Where(n => n.Kind == FoundationAquaticLocationKind.RiverEdge).Select(n => n.Ordinal).ToArray());
        var ground = graph.Links.Where(l => l.GroundEdge.HasValue).ToDictionary(l => l.GroundEdge!.Value);
        var natural = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world, incidence, fine, policy, money)
            .Transport.Edges.ToDictionary(r => r.Edge.FineStrategicEdgeId);
        var barriers = graph.Thermal.Readings.Where(r => r.Kind != FoundationFineRiverKind.NotCanonized)
            .Select(r => r.Hydraulic.Edge.Flow.Edge).ToHashSet();
        Assert.Equal(526, barriers.Count);
        Assert.All(ground, x => {
            ulong expected = 2UL * FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(natural[x.Key])
                * (barriers.Contains(x.Key) ? 4UL : 1UL);
            Assert.Equal(expected, x.Value.AtoBHalfMicro);
            Assert.Equal(expected, x.Value.BtoAHalfMicro);
        });
        Assert.All(barriers, e => Assert.Contains(e, ground.Keys));
        var portLinks = graph.Links.Where(l => l.PortAccess.HasValue).ToDictionary(l => l.PortAccess!.Value);
        Assert.Equal(graph.Topology.BankAccesses.Count, portLinks.Count);
        foreach (var group in graph.Topology.BankAccesses.Where(a => a.Water.Kind == FoundationAquaticLocationKind.RiverEdge).GroupBy(a => a.Water))
        {
            var banks = group.ToArray();
            Assert.Equal(2, banks.Length);
            Assert.Equal(2_000_000UL, portLinks[banks[0]].AtoBHalfMicro);
            var a = FoundationMixedLocation.Ground(banks[0].Land);
            var b = FoundationMixedLocation.Ground(banks[1].Land);
            var route = graph.FindRoute(a, b);
            Assert.NotNull(route);
            Assert.Equal(4_000_000UL, route!.CostHalfMicro);
            Assert.Equal(2, route.Links.Count);
            Assert.All(route.Links, l => Assert.Equal(FoundationMixedFreightLinkKind.PortAccess, l.Kind));
            break;
        }
        var aquatic = graph.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic).ToArray();
        Assert.Equal(graph.Topology.Links.Count, aquatic.Length);
        int mouths = 0, asymmetric = 0;
        foreach (var l in aquatic)
        {
            Assert.Equal(ulong.MaxValue, l.ReferenceCargoMicro);
            Assert.Null(l.PortAccess);
            bool ar = l.A.Kind == FoundationMixedLocationKind.RiverEdge, br = l.B.Kind == FoundationMixedLocationKind.RiverEdge;
            if (!ar && !br) { Assert.Equal(50_000UL, l.AtoBHalfMicro); Assert.Equal(l.AtoBHalfMicro, l.BtoAHalfMicro); continue; }
            var a = ar ? candidates[l.A.Ordinal].River.Hydraulic.Edge.Flow : default;
            var b = br ? candidates[l.B.Ordinal].River.Hydraulic.Edge.Flow : default;
            var junction = ar && br ? new[] { a.From, a.To }.Intersect(new[] { b.From, b.To }).Single() : ar ? a.To : b.To;
            ulong Half(FoundationMixedLocation n, bool leaves)
            {
                if (n.Kind == FoundationMixedLocationKind.SeaTile) return 25_000UL;
                var r = candidates[n.Ordinal]; var f = r.River.Hydraulic.Edge.Flow;
                return (leaves ? junction == f.To : junction == f.From) ? r.Rate.DownstreamUnitCostMicro : r.Rate.UpstreamUnitCostMicro;
            }
            Assert.Equal(Half(l.A, true) + Half(l.B, false), l.AtoBHalfMicro);
            Assert.Equal(Half(l.B, true) + Half(l.A, false), l.BtoAHalfMicro);
            if (ar != br)
            {
                mouths++;
                var sea = ar ? l.B : l.A;
                Assert.Contains(new StrategicCellId(sea.Ordinal), incidence.FineTopology.Vertices[checked((int)junction.Value - 1)].IncidentCellIds);
                Assert.Equal(FoundationFineSurfaceKind.OpenWater, fine.SurfaceAtIndex(checked((int)sea.Ordinal - 1)));
            }
            if (l.AtoBHalfMicro != l.BtoAHalfMicro) asymmetric++;
        }
        Assert.True(mouths > 0 && asymmetric > 0);
        var directional = aquatic.First(l => l.AtoBHalfMicro != l.BtoAHalfMicro);
        var forward = graph.FindRoute(directional.A, directional.B);
        var reverse = graph.FindRoute(directional.B, directional.A);
        Assert.NotNull(forward); Assert.NotNull(reverse);
        Assert.True(forward!.CostHalfMicro <= directional.AtoBHalfMicro);
        Assert.True(reverse!.CostHalfMicro <= directional.BtoAHalfMicro);
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243U_PASS rivers={barriers.Count} navigable={candidates.Count} nodes={graph.Locations.Count} links={graph.Links.Count} mouths={mouths} asymmetric={asymmetric} state_preserved=true");
    }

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
