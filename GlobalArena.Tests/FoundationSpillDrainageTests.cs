using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationSpillDrainageTests
{
    [Theory]
    [InlineData(20261012UL)]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void R243MCompareRawAndSpillDrainageWithoutChangingWorld(ulong seed)
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(seed), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var geography = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var hydro = FoundationFineHydrology.Generate(world, incidence, geography);
        var raw = FoundationFineBoundaryHydrology.Generate(hydro);
        var spill = FoundationFineSpillDrainage.Generate(hydro);
        var repeat = FoundationFineSpillDrainage.Generate(hydro);
        Assert.Equal(raw.SourceIdentity, spill.SourceIdentity);
        Assert.Equal(spill.Vertices.ToArray(), repeat.Vertices.ToArray());
        Assert.Equal(spill.Edges.ToArray(), repeat.Edges.ToArray());
        var topology = incidence.FineTopology;
        var rawBy = raw.Vertices.ToDictionary(v => v.Vertex);
        var by = spill.Vertices.ToDictionary(v => v.Vertex);
        var outgoing = spill.Edges.ToDictionary(e => e.Flow.From);
        var incoming = spill.Edges.GroupBy(e => e.Flow.To)
            .ToDictionary(g => g.Key, g => g.Sum(e => e.Flow.FlowRaw));
        Assert.Equal(raw.Vertices.Count(v => v.Kind != FoundationBoundaryHydrologyVertexKind.Marine), by.Count);
        Assert.Equal(by.Count, spill.Vertices.Select(v => v.EscapeRank).Distinct().Count());
        Assert.Equal(spill.Edges.Count, spill.Edges.Select(e => e.Flow.Edge).Distinct().Count());
        foreach (var v in spill.Vertices)
        {
            var original = rawBy[v.Vertex];
            Assert.Equal(original.LocalRunoffRaw, v.LocalRunoffRaw);
            Assert.True(v.RetentionPotentialSumRaw >= 0L);
            Assert.Equal(v.LocalRunoffRaw + incoming.GetValueOrDefault(v.Vertex), v.AccumulatedRunoffRaw);
            if (original.Kind == FoundationBoundaryHydrologyVertexKind.CoastalOutlet)
            {
                Assert.Null(v.Downstream);
                Assert.Equal(2L * geography.SeaLevelRaw, v.SpillLevelSumRaw);
                Assert.False(outgoing.ContainsKey(v.Vertex));
                continue;
            }
            Assert.NotNull(v.Downstream);
            var e = outgoing[v.Vertex];
            var downstream = by[e.Flow.To];
            Assert.Equal(v.Downstream!.Value, e.Flow.To);
            Assert.True(downstream.EscapeRank < v.EscapeRank);
            Assert.Equal(v.AccumulatedRunoffRaw, e.Flow.FlowRaw);
            var physical = topology.Edges[checked((int)e.Flow.Edge.Value - 1)];
            Assert.Contains(v.Vertex, physical.IncidentVertexIds);
            Assert.Contains(e.Flow.To, physical.IncidentVertexIds);
            Assert.All(physical.IncidentCellIds, cell =>
                Assert.True(geography.FineElevationRaw[checked((int)cell.Value - 1)] > geography.SeaLevelRaw));
            Assert.Equal(physical.IncidentCellIds.Sum(cell =>
                geography.FineElevationRaw[checked((int)cell.Value - 1)]), e.BankSillSumRaw);
            Assert.Equal(Math.Max(downstream.SpillLevelSumRaw, e.BankSillSumRaw), v.SpillLevelSumRaw);
            // Bellman minimax inequality over all physically eligible exits.
            foreach (var edgeId in topology.Vertices[checked((int)v.Vertex.Value - 1)].IncidentEdgeIds)
            {
                var edge = topology.Edges[checked((int)edgeId.Value - 1)];
                if (!edge.IncidentCellIds.All(c => geography.FineElevationRaw[checked((int)c.Value - 1)] > geography.SeaLevelRaw))
                    continue;
                var neighbor = by[edge.IncidentVertexIds.Single(id => id != v.Vertex)];
                long sill = edge.IncidentCellIds.Sum(c => geography.FineElevationRaw[checked((int)c.Value - 1)]);
                Assert.True(v.SpillLevelSumRaw <= Math.Max(neighbor.SpillLevelSumRaw, sill));
            }
        }
        long total = raw.Vertices.Sum(v => v.LocalRunoffRaw);
        long rawCoast = raw.Vertices.Where(v => v.Kind == FoundationBoundaryHydrologyVertexKind.CoastalOutlet)
            .Sum(v => v.AccumulatedRunoffRaw);
        long rawSink = raw.Vertices.Where(v => v.Kind == FoundationBoundaryHydrologyVertexKind.InlandSink)
            .Sum(v => v.AccumulatedRunoffRaw);
        long spillCoast = spill.Vertices.Where(v => v.Downstream is null).Sum(v => v.AccumulatedRunoffRaw);
        Assert.Equal(total, checked(rawCoast + rawSink));
        Assert.Equal(total, spillCoast);
        const long minimum = 500_000L;
        int rawCanon = raw.Edges.Count(e => e.FlowRaw >= minimum);
        int spillCanon = spill.Edges.Count(e => e.Flow.FlowRaw >= minimum);
        int rawMouths = raw.Edges.Count(e => e.FlowRaw >= minimum &&
            rawBy[e.To].Kind == FoundationBoundaryHydrologyVertexKind.CoastalOutlet);
        int spillMouths = spill.Edges.Count(e => e.Flow.FlowRaw >= minimum &&
            rawBy[e.Flow.To].Kind == FoundationBoundaryHydrologyVertexKind.CoastalOutlet);
        int adverse = spill.Edges.Count(e => rawBy[e.Flow.From].ElevationSumRaw <= rawBy[e.Flow.To].ElevationSumRaw);
        int changed = spill.Edges.Count(e => !raw.Edges.Any(r => r.Edge == e.Flow.Edge && r.From == e.Flow.From));
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243M_COMPARE seed={seed} total={total} raw_coast={rawCoast} raw_sink={rawSink} spill_coast={spillCoast} raw_canonical={rawCanon} spill_canonical={spillCanon} raw_mouths={rawMouths} spill_mouths={spillMouths} spill_edges={spill.Edges.Count} changed_directions={changed} retention_vertices={spill.Vertices.Count(v => v.RetentionPotentialSumRaw > 0L)} adverse_raw_height={adverse} state_preserved=true");
    }
}
