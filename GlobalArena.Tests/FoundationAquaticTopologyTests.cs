using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationAquaticTopologyTests
{
    [Fact]
    public void R243IUnifiesSeaAndRiverWithoutDuplicatingLocationsOrBankAccess()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var thresholds = FoundationFineRiverThresholds.R243GProvisionalG18;
        var graph = FoundationFineAquaticTopology.Generate(world, incidence, fine, thresholds);
        var replay = FoundationFineAquaticTopology.Generate(world, incidence, fine, thresholds);
        var boundary = FoundationFineBoundaryHydrology.Generate(
            FoundationFineHydrology.Generate(world, incidence, fine));
        var classified = FoundationFineRiverClassification.Generate(boundary, thresholds);
        var topo = incidence.FineTopology;
        var nodes = graph.Locations.ToHashSet();
        var links = graph.Links.ToHashSet();
        var accesses = graph.BankAccesses.ToHashSet();
        Assert.Equal(classified.SourceIdentity, graph.SourceIdentity);
        Assert.Equal(topo.Parameters, graph.FineParameters);
        Assert.Equal(thresholds, graph.Thresholds);
        Assert.Equal(graph.Locations.ToArray(), replay.Locations.ToArray());
        Assert.Equal(graph.Links.ToArray(), replay.Links.ToArray());
        Assert.Equal(graph.BankAccesses.ToArray(), replay.BankAccesses.ToArray());
        Assert.Equal(graph.Locations.Count, nodes.Count);
        Assert.Equal(graph.Links.Count, links.Count);
        Assert.Equal(graph.BankAccesses.Count, accesses.Count);

        FoundationFineSurfaceKind Surface(StrategicCellId id) =>
            fine.SurfaceAtIndex(checked((int)id.Value - 1));
        bool Connected(FoundationAquaticLocation a, FoundationAquaticLocation b) =>
            links.Contains(new(a, b)) || links.Contains(new(b, a));
        var sea = topo.Cells.Where(c => Surface(c.Id) == FoundationFineSurfaceKind.OpenWater).ToArray();
        var nav = classified.Readings.Where(r => r.Kind == FoundationFineRiverKind.NavigableCandidate).ToArray();
        var riverEdges = nav.Select(r => topo.Edges[checked((int)r.Flow.Edge.Value - 1)]).ToArray();
        var expectedNodes = sea.Select(c => FoundationAquaticLocation.Sea(c.Id))
            .Concat(riverEdges.Select(e => FoundationAquaticLocation.River(e.Id))).ToHashSet();
        Assert.True(expectedNodes.SetEquals(nodes));
        int seaLinks = 0, riverLinks = 0, mouths = 0, coastalAccesses = 0;
        foreach (var edge in topo.Edges)
        {
            var a = edge.IncidentCellIds[0];
            var b = edge.IncidentCellIds[1];
            if (Surface(a) == FoundationFineSurfaceKind.OpenWater && Surface(b) == FoundationFineSurfaceKind.OpenWater)
            {
                Assert.True(Connected(FoundationAquaticLocation.Sea(a), FoundationAquaticLocation.Sea(b)));
                seaLinks++;
            }
            if (Surface(a) == FoundationFineSurfaceKind.Land && Surface(b) == FoundationFineSurfaceKind.OpenWater)
            {
                Assert.Contains(new FoundationAquaticBankAccess(a, FoundationAquaticLocation.Sea(b)), accesses);
                coastalAccesses++;
            }
            if (Surface(b) == FoundationFineSurfaceKind.Land && Surface(a) == FoundationFineSurfaceKind.OpenWater)
            {
                Assert.Contains(new FoundationAquaticBankAccess(b, FoundationAquaticLocation.Sea(a)), accesses);
                coastalAccesses++;
            }
        }
        var vertexKind = boundary.Vertices.ToDictionary(v => v.Vertex, v => v.Kind);
        for (int i = 0; i < riverEdges.Length; i++)
        {
            var edge = riverEdges[i];
            var loc = FoundationAquaticLocation.River(edge.Id);
            Assert.Equal(2, accesses.Count(a => a.Water == loc));
            foreach (var bank in edge.IncidentCellIds)
            {
                Assert.Equal(FoundationFineSurfaceKind.Land, Surface(bank));
                Assert.Contains(new FoundationAquaticBankAccess(bank, loc), accesses);
            }
            for (int j = i + 1; j < riverEdges.Length; j++)
            {
                bool adjacent = edge.IncidentVertexIds.Intersect(riverEdges[j].IncidentVertexIds).Any();
                Assert.Equal(adjacent, Connected(loc, FoundationAquaticLocation.River(riverEdges[j].Id)));
                if (adjacent) riverLinks++;
            }
            var terminal = nav[i].Flow.To;
            if (vertexKind[terminal] == FoundationBoundaryHydrologyVertexKind.CoastalOutlet)
                foreach (var water in topo.Vertices[checked((int)terminal.Value - 1)].IncidentCellIds
                    .Where(id => Surface(id) == FoundationFineSurfaceKind.OpenWater))
                {
                    Assert.True(Connected(loc, FoundationAquaticLocation.Sea(water)));
                    mouths++;
                }
        }
        Assert.Equal(seaLinks + riverLinks + mouths, links.Count);
        Assert.Equal(coastalAccesses + 2 * nav.Length, accesses.Count);
        Assert.All(links, l => { Assert.NotEqual(l.A, l.B); Assert.Contains(l.A, nodes); Assert.Contains(l.B, nodes); });
        Assert.True(seaLinks > 0 && riverLinks > 0 && mouths > 0);
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243I_PASS sea={sea.Length} rivers={nav.Length} sea_links={seaLinks} river_links={riverLinks} mouth_links={mouths} bank_accesses={2*nav.Length} coast_accesses={coastalAccesses} state_preserved=true");
    }

    [Fact]
    public void R243JPortAccessUsesOneCapitalLawAndIndependentBankTitles()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var graph = FoundationFineAquaticTopology.Generate(world, incidence, fine,
            FoundationFineRiverThresholds.R243GProvisionalG18);
        var policy = new FoundationNaturalTransportSeedingPolicy(
            new(250_000UL, 1_000_000UL), new(1_000_000UL, 500_000UL),
            new(25_000UL, 100_000UL), 10_000UL);
        var money = new FoundationMonetaryConstructionPolicy(
            2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL);
        var preview = FoundationAquaticPortPreview.Generate(graph, policy, money);
        var repeat = FoundationAquaticPortPreview.Generate(graph, policy, money);
        Assert.Equal(graph.SourceIdentity, preview.SourceIdentity);
        Assert.Equal(graph.Thresholds, preview.Thresholds);
        Assert.Equal(graph.BankAccesses.ToArray(), preview.Ports.Select(p => p.Access).ToArray());
        Assert.Equal(preview.Ports.ToArray(), repeat.Ports.ToArray());
        var existing = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world, incidence, fine, policy, money);
        var physical = existing.Transport.Edges.ToDictionary(r => r.Edge.FineStrategicEdgeId);
        var edgesByCells = incidence.FineTopology.Edges.ToDictionary(
            e => (Math.Min(e.IncidentCellIds[0].Value, e.IncidentCellIds[1].Value),
                  Math.Max(e.IncidentCellIds[0].Value, e.IncidentCellIds[1].Value)));
        foreach (var port in preview.Ports)
        {
            Assert.Null(port.HypotheticalOwner);
            Assert.Equal(0UL, port.HypotheticalActivatedCapitalMicro);
            Assert.Equal(policy.Coast.FreePhysicalCostMicroPerWholeCargoUnit, port.EffectiveUnitCostMicro);
            Assert.Equal(policy.Coast.CargoMicroAtReferenceLoad, port.ReferenceCargoMicro);
            Assert.Equal(money.CoastBaseCostMoneyMicro, port.ReferenceConstructionMoneyMicro);
            if (port.Access.Water.Kind == FoundationAquaticLocationKind.SeaTile)
            {
                var a = port.Access.Land.Value;
                var b = port.Access.Water.Ordinal;
                var row = physical[edgesByCells[(Math.Min(a,b), Math.Max(a,b))].Id];
                Assert.Equal(row.FreePhysicalCostMicroPerWholeCargoUnit, port.NaturalUnitCostMicro);
                Assert.Equal(row.NaturalConstructionCostMoneyMicro!.Value, port.ReferenceConstructionMoneyMicro);
                Assert.Equal(row.CargoMicroAtReferenceLoad, port.ReferenceCargoMicro);
            }
        }
        var banks = preview.Ports.Where(p => p.Access.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
            .GroupBy(p => p.Access.Water).First().ToArray();
        Assert.Equal(2, banks.Length);
        var aOwner = new CivilizationId(1UL);
        var bOwner = new CivilizationId(2UL);
        var funded = preview.WithHypotheticalActivatedInvestment(banks[0].Access, aOwner, money.CoastBaseCostMoneyMicro);
        var both = funded.WithHypotheticalActivatedInvestment(banks[1].Access, bOwner, money.CoastBaseCostMoneyMicro);
        var map = funded.Ports.ToDictionary(p => p.Access);
        Assert.Equal(banks[1], map[banks[1].Access]);
        Assert.Equal(aOwner, map[banks[0].Access].HypotheticalOwner!.Value);
        var coast = preview.Ports.First(p => p.Access.Water.Kind == FoundationAquaticLocationKind.SeaTile);
        var coastFunded = preview.WithHypotheticalActivatedInvestment(coast.Access, aOwner, money.CoastBaseCostMoneyMicro);
        Assert.Equal(coastFunded.Ports.Single(p => p.Access == coast.Access).EffectiveUnitCostMicro,
            map[banks[0].Access].EffectiveUnitCostMicro);
        Assert.True(map[banks[0].Access].EffectiveUnitCostMicro < banks[0].EffectiveUnitCostMicro);
        Assert.Equal(1, preview.Ports.Zip(funded.Ports).Count(p => p.First != p.Second));
        Assert.Equal(2, preview.Ports.Zip(both.Ports).Count(p => p.First != p.Second));
        Assert.Equal(bOwner, both.Ports.Single(p => p.Access == banks[1].Access).HypotheticalOwner!.Value);
        Assert.Throws<InvalidOperationException>(() =>
            funded.WithHypotheticalActivatedInvestment(banks[0].Access, bOwner, 1UL));
        Assert.Throws<InvalidOperationException>(() =>
            preview.WithHypotheticalActivatedInvestment(default, aOwner, 1UL));
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243J_PASS accesses={preview.Ports.Count} independent_banks=true coastal_parity=true state_preserved=true");
    }
}
