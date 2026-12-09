using System.Numerics;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Runtime.PersistentOrders;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationTemporalEconomicJournalGateTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _output;
    public FoundationTemporalEconomicJournalGateTests(Xunit.Abstractions.ITestOutputHelper output) => _output = output;

    private static FoundationBasicResourceProductionPolicy BasicResourceFixtureAt(
        FoundationFineFirstPhysicalGeography fine, PhysicalTacticalIncidenceMap incidence,
        IReadOnlyDictionary<GlobalArena.Foundation.Agriculture.CropId, CommodityId> crops,
        PhysicalTacticalTileId node, CommodityId wood, CommodityId stone)
    {
        var natural = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 1_000_000UL);
        ulong woodFactor = natural.LimitForestryByClimate(node, 1_000_000UL);
        ulong stoneFactor = natural.LimitStoneByRelief(node, 1_000_000UL);
        Assert.True(woodFactor > 0UL && stoneFactor > 0UL);
        static ulong BaseFor(ulong target, ulong factor) =>
            checked((ulong)(((UInt128)target * 1_000_000UL + factor - 1UL) / factor));
        return new FoundationBasicResourceProductionPolicy(wood, stone,
            BaseFor(6_000_000UL, woodFactor), BaseFor(5_000_000UL, stoneFactor));
    }

    private static FoundationProductiveReference[] ProductiveReferences() => new[]
    {
        new FoundationProductiveReference(FoundationProductiveActivity.Agriculture, 2_000_000UL),
        new FoundationProductiveReference(FoundationProductiveActivity.Forestry, 3_000_000UL),
        new FoundationProductiveReference(FoundationProductiveActivity.Mining, 4_000_000UL)
    };

    [Fact]
    public void R243EFineDepressionEscapeLevelsAreMinimalAndPreserveRawHydrology()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var hydrology = FoundationFineHydrology.Generate(world, incidence, fine);
        var boundary = FoundationFineBoundaryHydrology.Generate(hydrology);
        var rawVertices = boundary.Vertices.ToArray();
        var rawEdges = boundary.Edges.ToArray();
        var potential = FoundationFineDepressionPotential.Generate(hydrology, boundary);
        var repeat = FoundationFineDepressionPotential.Generate(hydrology, boundary);
        Assert.Equal(boundary.SourceIdentity, potential.SourceIdentity);
        Assert.Equal(potential.Readings.ToArray(), repeat.Readings.ToArray());
        var byId = potential.Readings.ToDictionary(r => r.Vertex);
        var raw = rawVertices.ToDictionary(v => v.Vertex);
        var topology = incidence.FineTopology;
        IEnumerable<StrategicVertexId> Neighbors(StrategicVertexId id) =>
            topology.Vertices[checked((int)id.Value - 1)].IncidentEdgeIds
                .Select(e => topology.Edges[checked((int)e.Value - 1)].IncidentVertexIds.Single(v => v != id));
        Assert.Equal(rawVertices.Count(v => v.Kind != FoundationBoundaryHydrologyVertexKind.Marine), byId.Count);
        foreach (var v in rawVertices)
        {
            if (v.Kind == FoundationBoundaryHydrologyVertexKind.Marine)
            {
                Assert.False(byId.ContainsKey(v.Vertex));
                continue;
            }
            var reading = byId[v.Vertex];
            Assert.Equal(v.ElevationSumRaw, reading.ElevationSumRaw);
            Assert.True(reading.RetentionDepthSumRaw >= 0L);
            if (v.Kind == FoundationBoundaryHydrologyVertexKind.CoastalOutlet)
            {
                Assert.Null(reading.EscapeNext);
                Assert.Equal(0L, reading.RetentionDepthSumRaw);
                continue;
            }
            // Bellman lower-bound inequalities and a finite witness path to
            // the coast jointly certify the minimax optimum.
            foreach (var neighbor in Neighbors(v.Vertex).Where(byId.ContainsKey))
                Assert.True(reading.EscapeLevelSumRaw <= Math.Max(v.ElevationSumRaw, byId[neighbor].EscapeLevelSumRaw));
            var current = reading;
            var visited = new HashSet<StrategicVertexId> { current.Vertex };
            long maximum = current.ElevationSumRaw;
            while (current.EscapeNext is StrategicVertexId next)
            {
                Assert.Contains(next, Neighbors(current.Vertex));
                Assert.True(visited.Add(next));
                current = byId[next];
                maximum = Math.Max(maximum, current.ElevationSumRaw);
            }
            Assert.Equal(FoundationBoundaryHydrologyVertexKind.CoastalOutlet, raw[current.Vertex].Kind);
            Assert.Equal(reading.EscapeLevelSumRaw, maximum);
        }
        var positive = potential.Readings.Where(r => r.RetentionDepthSumRaw > 0L).ToArray();
        int retainedSinks = positive.Count(r => raw[r.Vertex].Kind == FoundationBoundaryHydrologyVertexKind.InlandSink);
        Assert.Equal(rawVertices, boundary.Vertices.ToArray());
        Assert.Equal(rawEdges, boundary.Edges.ToArray());
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243E_PASS vertices={byId.Count} positive_depth={positive.Length} retained_sinks={retainedSinks} max_depth_sum={positive.Select(r=>r.RetentionDepthSumRaw).DefaultIfEmpty(0L).Max()}");
    }

    [Fact]
    public void R243DExplicitRiverThresholdsPreserveRawFlowAndDownstreamContinuity()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var boundary = FoundationFineBoundaryHydrology.Generate(FoundationFineHydrology.Generate(world, incidence, fine));
        var raw = boundary.Edges.ToArray();
        var heights = boundary.Vertices.ToDictionary(v => v.Vertex, v => v.ElevationSumRaw);
        // Diagnostic thresholds, not gameplay defaults or desired river counts.
        var profiles = new[]
        {
            new FoundationFineRiverThresholds(500_000L, 1_000_000L, 100_000L),
            new FoundationFineRiverThresholds(1_000_000L, 2_000_000L, 100_000L),
            new FoundationFineRiverThresholds(2_000_000L, 4_000_000L, 100_000L)
        };
        int previousRivers = int.MaxValue, previousNavigable = int.MaxValue;
        foreach (var profile in profiles)
        {
            var classified = FoundationFineRiverClassification.Generate(boundary, profile);
            var repeat = FoundationFineRiverClassification.Generate(boundary, profile);
            Assert.Equal(boundary.SourceIdentity, classified.SourceIdentity);
            Assert.Equal(profile, classified.Thresholds);
            Assert.Equal(raw, classified.Readings.Select(r => r.Flow).ToArray());
            Assert.Equal(classified.Readings.ToArray(), repeat.Readings.ToArray());
            var outgoing = classified.Readings.ToDictionary(r => r.Flow.From);
            foreach (var reading in classified.Readings)
            {
                long drop = heights[reading.Flow.From] - heights[reading.Flow.To];
                Assert.Equal(drop, reading.DropSumRaw);
                var expected = reading.Flow.FlowRaw < profile.RiverMinimumFlowRaw
                    ? FoundationFineRiverKind.NotCanonized
                    : reading.Flow.FlowRaw >= profile.NavigableMinimumFlowRaw &&
                      drop <= profile.NavigableMaximumDropSumRaw
                        ? FoundationFineRiverKind.NavigableCandidate : FoundationFineRiverKind.River;
                Assert.Equal(expected, reading.Kind);
                if (reading.Kind != FoundationFineRiverKind.NotCanonized &&
                    outgoing.TryGetValue(reading.Flow.To, out var downstream))
                    Assert.NotEqual(FoundationFineRiverKind.NotCanonized, downstream.Kind);
            }
            int rivers = classified.Readings.Count(r => r.Kind != FoundationFineRiverKind.NotCanonized);
            int navigable = classified.Readings.Count(r => r.Kind == FoundationFineRiverKind.NavigableCandidate);
            int largeFlow = classified.Readings.Count(r => r.Flow.FlowRaw >= profile.NavigableMinimumFlowRaw);
            Assert.True(rivers <= previousRivers && navigable <= previousNavigable);
            Assert.InRange(navigable, 0, largeFlow);
            previousRivers = rivers;
            previousNavigable = navigable;
            Console.WriteLine($"GA_NEXT_R243D_PROFILE river_min={profile.RiverMinimumFlowRaw} nav_min={profile.NavigableMinimumFlowRaw} drop_max={profile.NavigableMaximumDropSumRaw} rivers={rivers} large_flow={largeFlow} nav_candidates={navigable}");
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationFineRiverClassification.Generate(boundary, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationFineRiverClassification.Generate(boundary, new(2L, 1L, 1L)));
        var excluded = FoundationFineRiverClassification.Generate(boundary, new(long.MaxValue, long.MaxValue, 1L));
        Assert.All(excluded.Readings, r => Assert.Equal(FoundationFineRiverKind.NotCanonized, r.Kind));
        var allPositive = FoundationFineRiverClassification.Generate(boundary, new(1L, 1L, long.MaxValue));
        Assert.Equal(raw.Count(e => e.FlowRaw > 0L),
            allPositive.Readings.Count(r => r.Kind == FoundationFineRiverKind.NavigableCandidate));
        Assert.Equal(raw, boundary.Edges.ToArray());
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243D_PASS edges={raw.Length} profiles={profiles.Length}");
    }

    [Fact]
    public void R243CFineBoundaryFlowUsesRealEdgesAndConservesRunoff()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var hydrology = FoundationFineHydrology.Generate(world, incidence, fine);
        var boundary = FoundationFineBoundaryHydrology.Generate(hydrology);
        var repeat = FoundationFineBoundaryHydrology.Generate(hydrology);
        Assert.Equal(hydrology.SourceIdentity, boundary.SourceIdentity);
        Assert.Equal(boundary.Vertices.ToArray(), repeat.Vertices.ToArray());
        Assert.Equal(boundary.Edges.ToArray(), repeat.Edges.ToArray());
        var topology = incidence.FineTopology;
        var vertices = boundary.Vertices.ToDictionary(v => v.Vertex);
        var outgoing = boundary.Edges.ToDictionary(e => e.From);
        var incoming = boundary.Edges.ToLookup(e => e.To);
        Assert.Equal(topology.Vertices.Count, vertices.Count);
        Assert.Equal(boundary.Edges.Count, boundary.Edges.Select(e => e.Edge).Distinct().Count());
        Assert.Equal(boundary.Edges.Select(e => e.Edge.Value).OrderBy(x => x).ToArray(),
            boundary.Edges.Select(e => e.Edge.Value).ToArray());
        foreach (var e in boundary.Edges)
        {
            var edge = topology.Edges[checked((int)e.Edge.Value - 1)];
            Assert.Contains(e.From, edge.IncidentVertexIds);
            Assert.Contains(e.To, edge.IncidentVertexIds);
            Assert.NotEqual(e.From, e.To);
            Assert.All(edge.IncidentCellIds, id =>
                Assert.Equal(StrategicLandWaterKind.Land, hydrology.Fields.LandWater.GetKind(id)));
            Assert.True(vertices[e.From].ElevationSumRaw > vertices[e.To].ElevationSumRaw);
            Assert.Equal(vertices[e.From].AccumulatedRunoffRaw, e.FlowRaw);
            Assert.True(e.FlowRaw >= 0L);
        }
        foreach (var v in boundary.Vertices)
        {
            var vertex = topology.Vertices[checked((int)v.Vertex.Value - 1)];
            int land = vertex.IncidentCellIds.Count(id =>
                hydrology.Fields.LandWater.GetKind(id) == StrategicLandWaterKind.Land);
            Assert.Equal(vertex.IncidentCellIds.Sum(id => hydrology.Fields.Elevation.GetRawValue(id)), v.ElevationSumRaw);
            Assert.True(v.LocalRunoffRaw >= 0L);
            Assert.Equal(v.LocalRunoffRaw + incoming[v.Vertex].Sum(e => e.FlowRaw), v.AccumulatedRunoffRaw);
            if (land == 0)
            {
                Assert.Equal(FoundationBoundaryHydrologyVertexKind.Marine, v.Kind);
                Assert.Equal(0L, v.AccumulatedRunoffRaw);
            }
            else if (land < 3)
                Assert.Equal(FoundationBoundaryHydrologyVertexKind.CoastalOutlet, v.Kind);
            else
            {
                var expected = vertex.IncidentEdgeIds
                    .Select(id => topology.Edges[checked((int)id.Value - 1)])
                    .Select(e => e.IncidentVertexIds.Single(id => id != v.Vertex))
                    .Where(id => vertices[id].Kind != FoundationBoundaryHydrologyVertexKind.Marine &&
                        vertices[id].ElevationSumRaw < v.ElevationSumRaw)
                    .OrderBy(id => vertices[id].ElevationSumRaw).ThenBy(id => id.Value)
                    .Select(id => (StrategicVertexId?)id).FirstOrDefault();
                Assert.Equal(expected, v.Downstream);
                Assert.Equal(expected.HasValue ? FoundationBoundaryHydrologyVertexKind.Downstream :
                    FoundationBoundaryHydrologyVertexKind.InlandSink, v.Kind);
            }
            if (v.Kind == FoundationBoundaryHydrologyVertexKind.Downstream)
                Assert.Equal(v.Downstream!.Value, outgoing[v.Vertex].To);
            else
            {
                Assert.Null(v.Downstream);
                Assert.False(outgoing.ContainsKey(v.Vertex));
            }
        }
        long runoff = topology.Cells.Where(c => hydrology.Fields.LandWater.GetKind(c.Id) == StrategicLandWaterKind.Land)
            .Sum(c => hydrology.Fields.WaterAvailability.GetRawValue(c.Id));
        Assert.Equal(runoff, boundary.Vertices.Sum(v => v.LocalRunoffRaw));
        long coast = boundary.Vertices.Where(v => v.Kind == FoundationBoundaryHydrologyVertexKind.CoastalOutlet)
            .Sum(v => v.AccumulatedRunoffRaw);
        long inland = boundary.Vertices.Where(v => v.Kind == FoundationBoundaryHydrologyVertexKind.InlandSink)
            .Sum(v => v.AccumulatedRunoffRaw);
        Assert.Equal(runoff, coast + inland);
        Assert.True(boundary.Edges.Any(e => e.FlowRaw > 0L) && coast > 0L);
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243C_PASS vertices={vertices.Count} directed_edges={boundary.Edges.Count} positive_edges={boundary.Edges.Count(e=>e.FlowRaw>0L)} runoff={runoff} coast={coast} inland={inland} max_flow={boundary.Edges.Max(e=>e.FlowRaw)}");
    }

    [Fact]
    public void R243BFineBasinsPartitionLandAndConserveRunoff()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var hydrology = FoundationFineHydrology.Generate(world, incidence, fine);
        var basins = FoundationFineHydrologicalBasins.Generate(hydrology);
        var repeat = FoundationFineHydrologicalBasins.Generate(hydrology);
        Assert.Equal(hydrology.SourceIdentity, basins.SourceIdentity);
        Assert.Equal(basins.Basins.ToArray(), repeat.Basins.ToArray());
        var fields = hydrology.Fields;
        var membership = new Dictionary<PhysicalTacticalTileId, (int Count, long Runoff)>();
        int land = 0;
        long runoff = 0;
        for (int i = 0; i < fields.Count; i++)
        {
            var node = new PhysicalTacticalTileId(fine.FineParameters, fields.SurfaceGraph.GetCellId(i));
            var reading = basins.Read(node);
            Assert.Equal(reading, repeat.Read(node));
            if (fields.LandWater.GetKind(i) != StrategicLandWaterKind.Land)
            {
                Assert.Null(reading);
                continue;
            }
            land++;
            long local = fields.WaterAvailability.GetRawValue(i);
            runoff = checked(runoff + local);
            Assert.True(reading.HasValue);
            var basin = reading!.Value;
            int destination = i;
            while (fields.GetDownstreamNodeIndex(destination) is int next)
                destination = next;
            var terminal = new PhysicalTacticalTileId(fine.FineParameters, fields.SurfaceGraph.GetCellId(destination));
            Assert.Equal(terminal, basin.Terminal);
            Assert.Equal(fields.GetNodeKind(destination), basin.TerminalKind);
            Assert.Equal(fields.FlowAccumulation.GetRawValue(destination), basin.TotalRunoffRaw);
            var prior = membership.GetValueOrDefault(terminal);
            membership[terminal] = (prior.Count + 1, checked(prior.Runoff + local));
        }
        Assert.Equal(land, basins.Basins.Sum(b => b.LandTileCount));
        Assert.Equal(runoff, basins.Basins.Sum(b => b.TotalRunoffRaw));
        Assert.Equal(membership.Count, basins.Basins.Count);
        Assert.Equal(basins.Basins.Select(b => b.Terminal.FineStrategicCellId.Value).OrderBy(x => x).ToArray(),
            basins.Basins.Select(b => b.Terminal.FineStrategicCellId.Value).ToArray());
        foreach (var basin in basins.Basins)
            Assert.Equal(membership[basin.Terminal], (basin.LandTileCount, basin.TotalRunoffRaw));
        int inland = basins.Basins.Count(b => b.TerminalKind == StrategicHydrologyNodeKind.InlandSink);
        int coastal = basins.Basins.Count(b => b.TerminalKind == StrategicHydrologyNodeKind.WaterOutlet);
        Assert.True(inland > 0 && coastal > 0);
        Assert.Equal(basins.Basins.Count, inland + coastal);
        Assert.Throws<ArgumentOutOfRangeException>(() => basins.Read(default));
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243B_PASS basins={basins.Basins.Count} coastal={coastal} inland={inland} land={land} runoff={runoff} largest_tiles={basins.Basins.Max(b=>b.LandTileCount)} largest_runoff={basins.Basins.Max(b=>b.TotalRunoffRaw)}");
    }

    [Fact]
    public void R243AFineDrainageConservesNaturalRunoff()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var first = FoundationFineHydrology.Generate(world, incidence, fine);
        var repeat = FoundationFineHydrology.Generate(world, incidence, fine);
        Assert.Equal(FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine),
            first.SourceIdentity);
        Assert.Equal(first.SourceIdentity, repeat.SourceIdentity);
        var fields = first.Fields;
        Assert.Equal(fine.FineElevationRaw.Count, fields.Count);
        Assert.Equal(fine.FineElevationRaw.ToArray(), fields.Elevation.RawValues.ToArray());
        Assert.Equal(fine.FineMoistureRaw.ToArray(), fields.WaterAvailability.RawValues.ToArray());
        Assert.Equal(fields.FlowAccumulation.RawValues.ToArray(), repeat.Fields.FlowAccumulation.RawValues.ToArray());
        long runoff = 0, terminalFlow = 0;
        int water = 0, sinks = 0, transfers = 0;
        for (int i = 0; i < fields.Count; i++)
        {
            bool land = fine.SurfaceAtIndex(i) == FoundationFineSurfaceKind.Land;
            long local = land ? fine.FineMoistureRaw[i] : 0L;
            runoff = checked(runoff + local);
            var target = fields.GetDownstreamNodeIndex(i);
            Assert.Equal(target, repeat.Fields.GetDownstreamNodeIndex(i));
            var neighbors = fields.SurfaceGraph.GetNeighborIndexes(i);
            var expected = neighbors.Where(n => fine.FineElevationRaw[n] < fine.FineElevationRaw[i])
                .OrderBy(n => fine.FineElevationRaw[n]).ThenBy(n => n).Select(n => (int?)n).FirstOrDefault();
            Assert.Equal(land ? expected : null, target);
            long upstream = neighbors.Where(n => fields.GetDownstreamNodeIndex(n) == i)
                .Sum(n => fields.FlowAccumulation.GetRawValue(n));
            Assert.Equal(checked(local + upstream), fields.FlowAccumulation.GetRawValue(i));
            if (target.HasValue)
            {
                transfers++;
                Assert.Equal(StrategicHydrologyNodeKind.Downstream, fields.GetNodeKind(i));
            }
            else
            {
                terminalFlow = checked(terminalFlow + fields.FlowAccumulation.GetRawValue(i));
                if (land)
                {
                    sinks++;
                    Assert.Equal(StrategicHydrologyNodeKind.InlandSink, fields.GetNodeKind(i));
                }
                else
                {
                    water++;
                    Assert.Equal(StrategicHydrologyNodeKind.WaterOutlet, fields.GetNodeKind(i));
                }
            }
        }
        Assert.True(water > 0 && transfers > 0 && runoff > 0);
        Assert.Equal(runoff, terminalFlow);
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243A_PASS nodes={fields.Count} transfers={transfers} water={water} sinks={sinks} runoff={runoff} terminal={terminalFlow}");
    }

    [Fact]
    public void R242ASignedScopedWheatLayerMatchesNaturalProduction()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine);
        var binding = RuntimeWorldBinding.FromFineFirst(world, incidence, fine, signature);
        var owner = demo.Session.Snapshot.Civilizations.Civilizations.First();
        var nodes = incidence.FineTopology.Cells.Select(c =>
            new PhysicalTacticalTileId(incidence.Refinement.FineParameters, c.Id)).ToArray();
        var known = nodes.Where(n => n.FineStrategicCellId.Value % 2UL == 0UL).ToList();
        var allowed = known.ToHashSet();
        var layer = new FoundationThematicCropLayer(world, incidence, fine, binding, owner, known);
        var repeat = new FoundationThematicCropLayer(world, incidence, fine, binding, owner, known.AsEnumerable().Reverse());
        known.Clear();
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c + 2U));
        var natural = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 1_000_000UL);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        Assert.Equal(binding, layer.WorldBinding);
        Assert.Equal(owner, layer.Viewer);
        int positive = 0, unknown = 0, inapplicable = 0;
        foreach (var node in nodes)
        {
            var reading = layer.ReadWheat(node);
            Assert.Equal(reading, repeat.ReadWheat(node));
            Assert.Equal(node, reading.Node);
            var expected = natural.Resolve(node, GlobalArena.Foundation.Agriculture.CropId.Wheat);
            Assert.Equal(expected.Commodity, reading.Commodity);
            Assert.Equal(FoundationThematicMetric.NaturalCropPotential, reading.Metric);
            Assert.Equal(FoundationThematicUnit.OutputMicroPerReferenceWholeTurn, reading.Unit);
            if (!allowed.Contains(node))
            {
                Assert.Equal(FoundationThematicObservation.Unknown, reading.Observation);
                Assert.Null(reading.Value);
                unknown++;
            }
            else if (fine.SurfaceAtIndex((int)node.FineStrategicCellId.Value - 1) != FoundationFineSurfaceKind.Land)
            {
                Assert.Equal(FoundationThematicObservation.NotApplicable, reading.Observation);
                Assert.Null(reading.Value);
                inapplicable++;
            }
            else
            {
                Assert.Equal(FoundationThematicObservation.Observed, reading.Observation);
                Assert.Equal(expected.WholeTurnOutput, reading.Value!.Value);
                if (reading.Value.Value > 0UL) positive++;
            }
        }
        Assert.True(positive > 0 && unknown > 0 && inapplicable > 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => layer.ReadWheat(default));
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R242A_PASS nodes={nodes.Length} positive={positive} unknown={unknown} inapplicable={inapplicable}");
    }

    [Fact]
    public void R235CDetachedProductiveLedgerReservesExclusiveTitleAndActivatesOnlyCompletedCapital()
    {
        var (world, worker, destination, _, _, _) = Fixture();
        var owner = worker.Owner;
        var foreign = world.Civilizations.Civilizations.Single(c => c != owner);
        var target = new FoundationProductiveTarget(worker.TacticalTileId!.Value, FoundationProductiveActivity.Agriculture);
        var wood = target with { Activity = FoundationProductiveActivity.Forestry };
        var remote = target with { Node = destination };
        var references = ProductiveReferences();
        var empty = FoundationProductiveInfrastructureRuntimeState.CreateEmpty(references.Reverse());
        Assert.Equal(references, empty.References.ToArray());
        Assert.Equal(0UL, empty.Read(target).ActivatedCapitalMoneyMicro);
        Assert.Null(empty.Read(target).ReservedOwner);
        Assert.Throws<ArgumentException>(() =>
            FoundationProductiveInfrastructureRuntimeState.CreateEmpty(references.Take(2)));
        Assert.Throws<ArgumentException>(() =>
            FoundationProductiveInfrastructureRuntimeState.CreateEmpty(references.Select(r =>
                r with { ConstructionMoneyMicro = 0UL })));
        var reserved = empty.Reserve(target, owner, 6_000_000UL, 1_000_000UL);
        var first = Assert.Single(reserved.Projects);
        Assert.Equal(owner, reserved.Read(target).ReservedOwner);
        Assert.Equal(6_000_000UL, reserved.Read(target).PendingCapitalMoneyMicro);
        Assert.Equal(0UL, reserved.Read(target).ActivatedCapitalMoneyMicro);
        Assert.Empty(empty.Projects);
        Assert.Equal(0UL, reserved.Read(wood).PendingCapitalMoneyMicro);
        Assert.Equal(0UL, reserved.Read(remote).PendingCapitalMoneyMicro);
        Assert.Throws<InvalidOperationException>(() => reserved.Reserve(target, owner, 1UL, 1UL));
        Assert.Throws<InvalidOperationException>(() => reserved.Reserve(target, foreign, 1UL, 1UL));
        Assert.Throws<InvalidOperationException>(() => reserved.Activate(first.Id));
        var partial = reserved.RecordWork(first.Id, 500_000UL);
        Assert.Equal(0UL, partial.Read(target).ActivatedCapitalMoneyMicro);
        Assert.Throws<InvalidOperationException>(() => partial.RecordWork(first.Id, 500_001UL));
        Assert.Throws<InvalidOperationException>(() => partial.Activate(first.Id));
        var completed = partial.RecordWork(first.Id, 500_000UL);
        Assert.Equal(0UL, completed.Read(target).ActivatedCapitalMoneyMicro);
        var active = completed.Activate(first.Id);
        Assert.Equal(6_000_000UL, active.Read(target).ActivatedCapitalMoneyMicro);
        Assert.Equal(0UL, active.Read(target).PendingCapitalMoneyMicro);
        Assert.Throws<InvalidOperationException>(() => active.Activate(first.Id));
        Assert.Throws<InvalidOperationException>(() => active.Reserve(target, foreign, 1UL, 1UL));
        var next = active.Reserve(target, owner, 2_000_000UL, 1UL)
            .Reserve(wood, owner, 3_000_000UL, 1UL).Reserve(remote, owner, 1UL, 1UL);
        Assert.Equal(6_000_000UL, next.Read(target).ActivatedCapitalMoneyMicro);
        Assert.Equal(2_000_000UL, next.Read(target).PendingCapitalMoneyMicro);
        Assert.Equal(3_000_000UL, next.Read(wood).PendingCapitalMoneyMicro);
        Assert.Equal(1UL, next.Read(remote).PendingCapitalMoneyMicro);
        var max = empty.Reserve(target, owner, ulong.MaxValue, 1UL).RecordWork(1UL, 1UL).Activate(1UL);
        Assert.Throws<OverflowException>(() => max.Reserve(target, owner, 1UL, 1UL));
    }

    [Fact]
    public void R236FSingletonAiBootstrapsFromEarnedCashUnderSameAuthorityAsHuman()
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 0UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(ProductiveReferences());
        demo.Session.AcceptFineFirstOpening(opening, incidence, fine, signature);
        opening = opening.DeployInitialPurchasedDemography(10UL, 4UL);
        var node = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
            incidence.FineTopology.Cells.First(c =>
                fine.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CanTraverseOnFoot((int)c.Id.Value - 1)).Id);
        // The legacy concentrated fixture deliberately starts the AI founder
        // as Traveling. This economic bootstrap fixture starts both founders
        // in the same stationary productive state, with identical commodity,
        // output and demand; no starting cash or artificial sale credit.
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
            w.WithTacticalAssignment(node, w.CellId, PhysicalWorkerActivity.Producing,
                PhysicalWorkerOccupation.Agriculture)), true, true));
        Assert.All(opening.Workers.Workers, w => Assert.Equal(PhysicalWorkerActivity.Producing, w.Activity));
        Assert.All(opening.Treasury.Accounts, account => Assert.Equal(BigInteger.Zero, account.CashScaled));
        demo.Session.AcceptSnapshot(opening);
        var civs = opening.Civilizations.Civilizations.OrderBy(c => c.Value).ToArray();
        var human = civs[0]; var ai = civs[1];
        var host = new FoundationTacticalHumanAiTurnHost(demo.Session, incidence, new[] { human },
            new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy>
                { [ai] = new FoundationPersistentAutonomousEconomicAiPolicy() },
            enableMonetaryInfrastructure: true, settlementPolicy: Policy(civs),
            fineGeography: fine, fineSignature: signature,
            physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
            constructionMoneyMicroPerWholeWork: 1_000_000UL);
        host.SetHumanReady(human);
        Assert.True(Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn()).ReplayMatched);
        Assert.Equal(2, host.Snapshot.Workers.Workers.Count);
        Assert.All(host.Snapshot.Workers.Workers, w => Assert.Equal(1UL, w.BirthWaitTurns!.Value));
        Assert.Equal(host.Snapshot.Treasury.Get(human).CashScaled, host.Snapshot.Treasury.Get(ai).CashScaled);
        Assert.True(host.Snapshot.Treasury.Get(ai).CashScaled >= GlobalArenaMoneyScale.FromMoneyMicro(13UL),
            "Both stationary founders must earn enough from the actual first close.");
        var before = host.StateHash;
        host.QueueHumanDemographicPurchase(human, 1UL);
        host.PrepareAiCivilizations();
        Assert.Equal(before, host.StateHash);
        Assert.Throws<InvalidOperationException>(() => host.GetHumanDemographicQuote(ai, 1UL));
        Assert.Equal(1UL, host.GetHumanDemographicQuote(human, 1UL).PendingQuantity);
        host.SetHumanReady(human);
        Assert.True(Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn()).ReplayMatched);
        Assert.Equal(33U, host.StateHash.FormatVersion);
        foreach (var civ in civs)
        {
            Assert.Equal(2, host.Snapshot.Workers.Workers.Count(w => w.Owner == civ));
            Assert.Equal(1UL, host.Snapshot.PurchasedDemography.Get(civ).PurchasedWorkers);
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(13UL),
                host.Snapshot.Treasury.Get(civ).TotalDemographicPurchaseDebitsScaled);
        }
        Assert.All(host.Snapshot.Workers.Workers, w => Assert.Equal(0UL, w.BirthWaitTurns!.Value));
        Assert.Equal(human, Assert.Single(host.GetHumanLastPurchasedNewborns(human)).Owner);
        Assert.Equal(0, host.PendingOrderCount);
        host.SetHumanReady(human);
        Assert.True(Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn()).ReplayMatched);
        Assert.Equal(4, host.Snapshot.Workers.Workers.Count);
        Assert.All(host.Snapshot.Workers.Workers, w => Assert.Equal(1UL, w.BirthWaitTurns!.Value));
    }

    [Fact]
    public void R236FDemographicPriorityIsBoundedAndDoesNotChangeLegacyPolicy()
    {
        var (world, worker, _, _, _, _) = Fixture();
        var node = worker.TacticalTileId!.Value;
        var people = world.Workers.Workers.Where(w => w.Owner == worker.Owner).Select(w =>
            new FoundationPersistentAiWorker(w.Id, node, w.Activity, false,
                FoundationWorkerOrderQueue.Empty(w.Id, w.Owner))).ToArray();
        var policy = new FoundationPersistentAutonomousEconomicAiPolicy();
        var view = new FoundationPersistentAiView(worker.Owner, new TurnNumber(2UL), people.Take(1).ToArray())
        {
            OwnCashScaled = GlobalArenaMoneyScale.FromMoneyMicro(100UL),
            DemographicOpportunity = new FoundationAiDemographicOpportunity(100UL, 1)
        };
        Assert.Equal(1UL, policy.PlanDemographicPurchase(view, true));
        Assert.Equal(0UL, policy.PlanDemographicPurchase(view with { DemographicOpportunity = null }, false));
        Assert.Equal(0UL, policy.PlanDemographicPurchase(view with { OwnCashScaled = BigInteger.Zero }, false));
        Assert.Equal(0UL, policy.PlanDemographicPurchase(view with { DemographicOpportunity = new(100UL, 0) }, false));
        var grown = view with { Workers = people.Concat(people).Take(2).ToArray(),
            OwnCashScaled = GlobalArenaMoneyScale.FromMoneyMicro(200UL) };
        Assert.Equal(0UL, policy.PlanDemographicPurchase(grown, true));
        Assert.Equal(1UL, policy.PlanDemographicPurchase(grown, false));
        Assert.Equal(1UL, policy.PlanDemographicPurchase(grown with { Turn = new TurnNumber(3UL) }, true));
        Assert.Equal(0UL, policy.PlanDemographicPurchase(grown with { OwnCashScaled = GlobalArenaMoneyScale.FromMoneyMicro(199UL) }, false));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void R236E1HumanHostPrivatePurchaseUsesSharedCashAndPublishesOwnNewborns(int initialWorkers)
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: initialWorkers);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 0UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(ProductiveReferences());
        demo.Session.AcceptFineFirstOpening(opening, incidence, fine, signature);
        opening = opening.DeployInitialPurchasedDemography(10UL, 4UL);
        var node = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
            incidence.FineTopology.Cells.First(c =>
                fine.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CanTraverseOnFoot((int)c.Id.Value - 1)).Id);
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
            w.WithTacticalAssignment(node, w.CellId, w.Activity, w.Occupation!.Value)), true, true));
        demo.Session.AcceptSnapshot(opening);
        var civs = opening.Civilizations.Civilizations.OrderBy(c => c.Value).ToArray();
        var owner = civs[0]; var other = civs[1];
        var host = new FoundationTacticalHumanAiTurnHost(demo.Session, incidence, civs,
            new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy>(), enableMonetaryInfrastructure: true,
            settlementPolicy: Policy(civs), fineGeography: fine, fineSignature: signature,
            physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
            constructionMoneyMicroPerWholeWork: 1_000_000UL);
        Assert.True(host.PurchasedDemographyEnabled);
        var initialQuote = host.GetHumanDemographicQuote(owner, 1UL);
        Assert.False(initialQuote.CanQueue);
        Assert.Equal(0, initialQuote.EligibleParents);
        Assert.Equal(BigInteger.Zero, initialQuote.AvailableCashScaled);
        Assert.Throws<InvalidOperationException>(() => host.QueueHumanDemographicPurchase(owner, 1UL));
        Assert.Throws<InvalidOperationException>(() => host.GetHumanDemographicQuote(new CivilizationId(uint.MaxValue), 1UL));
        foreach (var civ in civs) host.SetHumanReady(civ);
        Assert.True(Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn()).ReplayMatched);
        Assert.Empty(host.GetHumanLastPurchasedNewborns(owner));
        var hash = host.StateHash;
        var quote = host.GetHumanDemographicQuote(owner, 1UL);
        Assert.True(quote.CanQueue);
        Assert.Equal(initialWorkers, quote.EligibleParents);
        Assert.Equal(initialWorkers == 1 ? 13UL : 18UL, quote.MoneyMicro);
        Assert.False(host.GetHumanDemographicQuote(owner, (ulong)initialWorkers + 1UL).CanQueue);
        var target = new FoundationProductiveTarget(node, FoundationProductiveActivity.Mining);
        ulong available = (ulong)(quote.AvailableCashScaled / GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
        host.QueueHumanProductiveFunding(owner, target, available, Array.Empty<FoundationFundedWorkerInsertion>());
        Assert.False(host.GetHumanDemographicQuote(owner, 1UL).CanQueue);
        Assert.Throws<InvalidOperationException>(() => host.QueueHumanDemographicPurchase(owner, 1UL));
        Assert.True(host.CancelHumanProductiveFunding(owner, target));
        host.QueueHumanDemographicPurchase(owner, 1UL);
        Assert.Equal(1UL, host.GetHumanDemographicQuote(owner, 1UL).PendingQuantity);
        Assert.Equal(0UL, host.GetHumanDemographicQuote(other, 1UL).PendingQuantity);
        Assert.Throws<InvalidOperationException>(() => host.QueueHumanProductiveFunding(owner, target, available,
            Array.Empty<FoundationFundedWorkerInsertion>()));
        Assert.Empty(host.GetHumanPendingProductiveFunding(owner));
        Assert.True(host.CancelHumanDemographicPurchase(owner));
        Assert.False(host.CancelHumanDemographicPurchase(owner));
        host.QueueHumanDemographicPurchase(owner, 1UL);
        host.ClearHumanPersistentPlan(owner);
        Assert.Equal(0, host.PendingOrderCount);
        host.QueueHumanDemographicPurchase(owner, 1UL);
        if (initialWorkers == 3)
        {
            host.QueueHumanDemographicPurchase(owner, 2UL);
            Assert.Equal(2UL, host.GetHumanDemographicQuote(owner, 1UL).PendingQuantity);
        }
        Assert.Equal(1, host.PendingOrderCount);
        Assert.Equal(hash, host.StateHash);
        host.SetHumanReady(owner);
        Assert.Throws<InvalidOperationException>(() => host.CancelHumanDemographicPurchase(owner));
        Assert.Null(host.TryCloseTurn());
        Assert.Equal(hash, host.StateHash);
        host.SetHumanReady(other);
        var receipt = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
        Assert.True(receipt.ReplayMatched);
        var children = host.GetHumanLastPurchasedNewborns(owner);
        Assert.Equal(initialWorkers == 1 ? 1 : 2, children.Count);
        Assert.All(children, w => { Assert.Equal(owner, w.Owner); Assert.Equal(node, w.NatalNode!.Value); });
        Assert.Empty(host.GetHumanLastPurchasedNewborns(other));
        Assert.Equal((ulong)children.Count, host.Snapshot.PurchasedDemography.Get(owner).PurchasedWorkers);
        Assert.Equal(0UL, host.Snapshot.PurchasedDemography.Get(other).PurchasedWorkers);
        Assert.Equal(33U, host.StateHash.FormatVersion);
        Assert.Equal(0, host.PendingOrderCount);
        Assert.Equal(0UL, host.GetHumanDemographicQuote(owner, 1UL).PendingQuantity);
        Assert.Equal(2UL, host.GetLastClosedEconomicTradeView(owner).EconomicCycleOrdinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void R236D1AdmissionUsesOnlyEarnedPreSaleCashAndFinalEligibleParents(int initialWorkers)
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: initialWorkers);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 0UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(ProductiveReferences())
            .DeployInitialPurchasedDemography(10UL, 4UL);
        var node = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
            incidence.FineTopology.Cells.First(c =>
                fine.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CanTraverseOnFoot((int)c.Id.Value - 1)).Id);
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
            w.WithTacticalAssignment(node, w.CellId, w.Activity, w.Occupation!.Value)), true, true));
        var owner = opening.Civilizations.Civilizations.First();
        var firstContext = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var firstRequest = new FoundationPurchasedDemographicCommand(new CommandId(firstContext.Turn, 1UL), owner, 1UL);
        Assert.Throws<InvalidOperationException>(() => FoundationPurchasedDemographicAdmission.Plan(
            opening, opening, fine, new[] { firstRequest }, firstContext));
        var weightedZeroCash = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
            w.WithBirthWaitTurns(1UL)), true, true));
        Assert.Throws<InvalidOperationException>(() => FoundationPurchasedDemographicAdmission.Plan(
            weightedZeroCash, weightedZeroCash, fine, new[] { firstRequest }, firstContext));

        var phase = new FoundationTemporalCollectiveTurnPhase(demo.Session.GeneratedWorld, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), Policy(opening.Civilizations.Civilizations),
            fine, signature, persistentMoneyMicroPerWholeWork: 1_000_000UL);
        var close = phase.Resolve(new TurnResolutionInput(opening, Array.Empty<ISimulationCommand>(), firstContext), opening);
        var settled = close.ResultingWorldState;
        var hasher = new CanonicalWorldStateHasher();
        Assert.Equal(hasher.Compute(settled), hasher.Compute(phase.ReplayPersistentJournal(opening, close.EventLog, firstContext)));
        Assert.True(settled.Treasury.Get(owner).CashScaled > GlobalArenaMoneyScale.FromMoneyMicro(100UL));
        Assert.All(settled.Workers.Workers, w => Assert.Equal(1UL, w.BirthWaitTurns!.Value));
        Assert.Empty(Assert.Single(close.Events.OfType<FoundationPurchasedDemographicBirthEvent>()).Newborns);
        var aged = settled;
        var secondContext = new SimulationContext(new TurnNumber(2UL), firstContext.Seed);
        var request = firstRequest with { Id = new CommandId(secondContext.Turn, 1UL) };
        var before = hasher.Compute(aged);
        var result = Assert.Single(FoundationPurchasedDemographicAdmission.Plan(aged, aged, fine, new[] { request }, secondContext));
        Assert.Equal(owner, result.Owner);
        Assert.Equal((ulong)initialWorkers + 1UL, result.NextHistoricalIndex);
        Assert.Equal(initialWorkers == 1 ? 13UL : 18UL, result.MoneyMicro);
        Assert.Equal(node, Assert.Single(result.Parents).Node);
        Assert.Equal(before, hasher.Compute(aged));
        Assert.Empty(FoundationPurchasedDemographicAdmission.Plan(aged, aged, fine,
            Array.Empty<FoundationPurchasedDemographicCommand>(), secondContext));
        Assert.Throws<InvalidOperationException>(() => FoundationPurchasedDemographicAdmission.Plan(
            aged, aged, fine, new[] { request, request }, secondContext));
        Assert.Throws<InvalidOperationException>(() => FoundationPurchasedDemographicAdmission.Plan(
            aged, aged, fine, new[] { request with { Quantity = (ulong)initialWorkers + 1UL } }, secondContext));
        var traveling = aged.WithWorkers(new PhysicalWorkerRuntimeState(aged.Workers.Workers.Select(w =>
            w.Owner == owner ? w.WithTacticalAssignment(node, w.CellId, PhysicalWorkerActivity.Traveling,
                PhysicalWorkerOccupation.Unassigned) : w), true, true));
        Assert.Throws<InvalidOperationException>(() => FoundationPurchasedDemographicAdmission.Plan(
            aged, traveling, fine, new[] { request }, secondContext));
        ulong availableMicro = (ulong)(aged.Treasury.Get(owner).CashScaled / GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
        var funded = aged.FundProductiveConstruction(owner,
            new FoundationProductiveTarget(node, FoundationProductiveActivity.Mining), availableMicro, 1UL);
        Assert.Throws<InvalidOperationException>(() => FoundationPurchasedDemographicAdmission.Plan(
            aged, funded, fine, new[] { request }, secondContext));
        if (initialWorkers == 3)
        {
            var extra = request with { Id = new CommandId(secondContext.Turn, 2UL) };
            var split = Assert.Single(FoundationPurchasedDemographicAdmission.Plan(
                aged, aged, fine, new[] { extra, request }, secondContext));
            var combined = Assert.Single(FoundationPurchasedDemographicAdmission.Plan(
                aged, aged, fine, new[] { request with { Quantity = 2UL } }, secondContext));
            Assert.Equal(combined.MoneyMicro, split.MoneyMicro);
            Assert.Equal(combined.Parents.ToArray(), split.Parents.ToArray());
            Assert.Equal(38UL, combined.MoneyMicro);
        }
        Assert.Equal(before, hasher.Compute(aged));
        Assert.Throws<InvalidOperationException>(() => phase.Resolve(new TurnResolutionInput(opening,
            new ISimulationCommand[] { firstRequest }, firstContext), opening));
        Assert.Throws<InvalidOperationException>(() => phase.Resolve(new TurnResolutionInput(aged,
            new ISimulationCommand[] { request with { Quantity = (ulong)initialWorkers + 1UL } }, secondContext), aged));
        var purchase = phase.Resolve(new TurnResolutionInput(aged,
            new ISimulationCommand[] { request }, secondContext), aged);
        var next = purchase.ResultingWorldState;
        var funding = Assert.Single(purchase.Events.OfType<FoundationPurchasedDemographicFundingEvent>());
        var birth = Assert.Single(purchase.Events.OfType<FoundationPurchasedDemographicBirthEvent>());
        var child = Assert.Single(birth.Newborns);
        var parent = Assert.Single(birth.SelectedParents);
        var sale = Assert.Single(purchase.Events.OfType<FoundationTemporalSalesSettledEvent>());
        Assert.Equal(funding.After, sale.PreSettlementHash);
        Assert.Equal(owner, child.Owner);
        Assert.Equal(node, child.NatalNode!.Value);
        Assert.Equal(0UL, child.BirthWaitTurns!.Value);
        Assert.Equal(0UL, next.Workers.Workers.Single(w => w.Id == parent).BirthWaitTurns!.Value);
        Assert.Empty(next.WorkerOrders.Queues.Single(q => q.Worker == child.Id).Orders);
        Assert.Equal(aged.Workers.Workers.Count + 1, next.Workers.Workers.Count);
        Assert.Equal(1UL, next.PurchasedDemography.Get(owner).PurchasedWorkers);
        Assert.Equal(33U, hasher.Compute(next).FormatVersion);
        Assert.Equal(32U, hasher.Compute(aged).FormatVersion);
        Assert.All(next.Workers.Workers.Where(w => w.Id != parent && w.Id != child.Id),
            w => Assert.Equal(2UL, w.BirthWaitTurns!.Value));
        Assert.Equal((ulong)initialWorkers + 2UL, next.PurchasedDemography.Get(owner).NextHistoricalIndex);
        var oldCash = aged.Treasury.Get(owner);
        var newCash = next.Treasury.Get(owner);
        var debit = GlobalArenaMoneyScale.FromMoneyMicro(result.MoneyMicro);
        Assert.Equal(debit, newCash.TotalDemographicPurchaseDebitsScaled);
        Assert.Equal(oldCash.TotalInfrastructureInvestmentScaled, newCash.TotalInfrastructureInvestmentScaled);
        Assert.Equal(oldCash.CashScaled - debit + sale.Credits.Single(x => x.Civilization == owner).CashCreditScaled, newCash.CashScaled);
        var noPurchase = phase.Resolve(new TurnResolutionInput(aged, Array.Empty<ISimulationCommand>(), secondContext), aged);
        var noPurchaseSale = Assert.Single(noPurchase.Events.OfType<FoundationTemporalSalesSettledEvent>());
        Assert.Equal(noPurchaseSale.ProducedGoodsMicro, sale.ProducedGoodsMicro);
        Assert.Equal(noPurchaseSale.ScheduleDigest, sale.ScheduleDigest);
        Assert.Equal(noPurchaseSale.Credits.ToArray(), sale.Credits.ToArray());
        Assert.Equal(32U, hasher.Compute(noPurchase.ResultingWorldState).FormatVersion);
        Assert.All(noPurchase.ResultingWorldState.Workers.Workers, w => Assert.Equal(2UL, w.BirthWaitTurns!.Value));
        if (initialWorkers == 3)
        {
            var batch = phase.Resolve(new TurnResolutionInput(aged,
                new ISimulationCommand[] { request, request with { Id = new CommandId(secondContext.Turn, 2UL) } },
                secondContext), aged);
            var batchBirth = Assert.Single(batch.Events.OfType<FoundationPurchasedDemographicBirthEvent>());
            Assert.Equal(2, batchBirth.Newborns.Count);
            Assert.Equal(2, batchBirth.SelectedParents.Distinct().Count());
            Assert.Equal(2UL, batch.ResultingWorldState.PurchasedDemography.Get(owner).PurchasedWorkers);
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(38UL),
                batch.ResultingWorldState.Treasury.Get(owner).TotalDemographicPurchaseDebitsScaled);
            Assert.Equal(hasher.Compute(batch.ResultingWorldState),
                hasher.Compute(phase.ReplayPersistentJournal(aged, batch.EventLog, secondContext)));
        }
        Assert.Equal(hasher.Compute(next), hasher.Compute(phase.ReplayPersistentJournal(aged, purchase.EventLog, secondContext)));
        SimulationEventLog Log(IEnumerable<ISimulationEvent> events) => new(events.Select((e, i) =>
            new SimulationEventLogEntry((ulong)i + 1UL, e, true, true)).ToArray());
        Assert.Throws<InvalidOperationException>(() => phase.ReplayPersistentJournal(aged,
            Log(purchase.Events.Where(e => e is not FoundationPurchasedDemographicBirthEvent)), secondContext));
        Assert.Throws<InvalidOperationException>(() => phase.ReplayPersistentJournal(aged,
            Log(purchase.Events.Where(e => e is not FoundationPurchasedDemographicFundingEvent)), secondContext));
        var forged = funding with { Reservations = funding.Reservations.Select(x => x with { MoneyMicro = x.MoneyMicro + 1UL }).ToArray() };
        Assert.Throws<InvalidOperationException>(() => phase.ReplayPersistentJournal(aged,
            Log(purchase.Events.Select(e => e is FoundationPurchasedDemographicFundingEvent ? forged : e)), secondContext));
        var forgedBirth = birth with { Newborns = Array.Empty<PhysicalWorkerRuntimeRecord>() };
        Assert.Throws<InvalidOperationException>(() => phase.ReplayPersistentJournal(aged,
            Log(purchase.Events.Select(e => e is FoundationPurchasedDemographicBirthEvent ? forgedBirth : e)), secondContext));
        Assert.Equal(before, hasher.Compute(aged));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void R236COpeningPopulationCanAccumulateWeightWithoutFreeBirths(int initialWorkers)
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: initialWorkers);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 0UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialPurchasedDemography(10UL, 4UL);
        // Controlled traversable land placement for the eligibility test.
        var node = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
            incidence.FineTopology.Cells.First(c =>
                fine.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CanTraverseOnFoot((int)c.Id.Value - 1)).Id);
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
            w.WithTacticalAssignment(node, w.CellId, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned)), true, true));
        var owner = opening.Civilizations.Civilizations.First();
        var context = new SimulationContext(new TurnNumber(2UL), new SimulationSeed(712UL));
        Assert.Equal((ulong)initialWorkers + 1UL, opening.PurchasedDemography.Get(owner).NextHistoricalIndex);
        Assert.Empty(FoundationPurchasedBirthLottery.ReadCandidates(opening, fine, owner));
        Assert.Throws<InvalidOperationException>(() => FoundationPurchasedBirthLottery.Select(
            FoundationPurchasedBirthLottery.ReadCandidates(opening, fine, owner), owner, context, 1UL));
        var aged = opening.WithWorkers(new PhysicalWorkerRuntimeState(
            FoundationPurchasedBirthLottery.AdvanceWaitingCounters(opening.Workers.Workers, Array.Empty<PhysicalWorkerId>()), true, true));
        var candidates = FoundationPurchasedBirthLottery.ReadCandidates(aged, fine, owner);
        Assert.Equal(initialWorkers, candidates.Count);
        Assert.All(candidates, c => Assert.Equal(1UL, c.WaitTurns));
        var selected = Assert.Single(FoundationPurchasedBirthLottery.Select(candidates, owner, context, 1UL));
        Assert.Equal(node, selected.Node);
        var reset = FoundationPurchasedBirthLottery.AdvanceWaitingCounters(aged.Workers.Workers, new[] { selected.Worker });
        Assert.Equal(0UL, reset.Single(w => w.Id == selected.Worker).BirthWaitTurns!.Value);
        Assert.All(reset.Where(w => w.Id != selected.Worker), w => Assert.Equal(2UL, w.BirthWaitTurns!.Value));
        Assert.Equal(initialWorkers * opening.Civilizations.Civilizations.Count, opening.Workers.Workers.Count);
        Assert.All(opening.Workers.Workers, w => Assert.Equal(0UL, w.BirthWaitTurns!.Value));
        Assert.Equal(opening.Treasury.Get(owner).CashScaled, aged.Treasury.Get(owner).CashScaled);
        var water = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
            incidence.FineTopology.Cells.First(c => fine.SurfaceAtIndex((int)c.Id.Value - 1) != FoundationFineSurfaceKind.Land).Id);
        var atSea = aged.WithWorkers(new PhysicalWorkerRuntimeState(aged.Workers.Workers.Select(w =>
            w.Owner == owner ? w.WithTacticalAssignment(water, w.CellId, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned) : w), true, true));
        Assert.Empty(FoundationPurchasedBirthLottery.ReadCandidates(atSea, fine, owner));
        var traveling = aged.WithWorkers(new PhysicalWorkerRuntimeState(aged.Workers.Workers.Select(w =>
            w.Owner == owner ? w.WithTacticalAssignment(node, w.CellId, PhysicalWorkerActivity.Traveling, PhysicalWorkerOccupation.Unassigned) : w), true, true));
        Assert.Empty(FoundationPurchasedBirthLottery.ReadCandidates(traveling, fine, owner));
    }

    [Fact]
    public void R236CWeightedBatchIsDeterministicDistinctAndHandlesLargeTotals()
    {
        var (_, worker, destination, _, _, _) = Fixture();
        var node = worker.TacticalTileId!.Value;
        var rows = new[] {
            new FoundationPurchasedBirthCandidate(new PhysicalWorkerId(1UL), node, 0UL),
            new FoundationPurchasedBirthCandidate(new PhysicalWorkerId(2UL), node, ulong.MaxValue - 1UL),
            new FoundationPurchasedBirthCandidate(new PhysicalWorkerId(3UL), destination, ulong.MaxValue - 1UL),
            new FoundationPurchasedBirthCandidate(new PhysicalWorkerId(4UL), node, 1UL)
        };
        var context = new SimulationContext(new TurnNumber(2UL), new SimulationSeed(712UL));
        var picked = FoundationPurchasedBirthLottery.Select(rows, worker.Owner, context, 3UL);
        Assert.Equal(picked.ToArray(), FoundationPurchasedBirthLottery.Select(rows.Reverse(), worker.Owner, context, 3UL).ToArray());
        Assert.Equal(new[] { 2UL, 3UL, 4UL }, picked.Select(c => c.Worker.Value).OrderBy(v => v).ToArray());
        Assert.Throws<InvalidOperationException>(() => FoundationPurchasedBirthLottery.Select(rows, worker.Owner, context, 4UL));
        Assert.Empty(FoundationPurchasedBirthLottery.Select(rows, worker.Owner, context, 0UL));
        var large = Enumerable.Range(1, 10_000).Select(i =>
            new FoundationPurchasedBirthCandidate(new PhysicalWorkerId((ulong)i), node, (ulong)(i % 97 + 1))).ToArray();
        foreach (bool equal in new[] { false, true })
        {
            var batch = FoundationPurchasedBirthLottery.Select(large, worker.Owner, context, 2_000UL, equal);
            Assert.Equal(2_000, batch.Select(c => c.Worker).Distinct().Count());
            Assert.Equal(batch.ToArray(), FoundationPurchasedBirthLottery.Select(large.Reverse(), worker.Owner, context, 2_000UL, equal).ToArray());
        }
    }

    [Fact]
    public void R236BHistoricalAccountsAreImmutableAndIndependentOfCurrentCensus()
    {
        var (world, worker, _, _, _, _) = Fixture();
        var owner = worker.Owner;
        var foreign = world.Civilizations.Civilizations.Single(c => c != owner);
        var ledger = FoundationPurchasedDemographyRuntimeState.CreateOpening(
            new[] { (foreign, 1UL), (owner, 3UL) }, 10UL, 4UL);
        Assert.Equal(4UL, ledger.Get(owner).NextHistoricalIndex);
        var updated = ledger.RecordAcquisitions(owner, 2UL);
        Assert.Equal(0UL, ledger.Get(owner).PurchasedWorkers);
        Assert.Equal(3UL, updated.Get(owner).InitialWorkers);
        Assert.Equal(5UL, updated.Get(owner).HistoricalAcquisitions);
        Assert.Equal(6UL, updated.Get(owner).NextHistoricalIndex);
        Assert.Equal(ledger.Get(foreign), updated.Get(foreign));
        var price = new FoundationPurchasedDemographicPricePolicy(updated.InitialMoneyMicro, updated.ReferenceAcquisitions);
        Assert.Equal(23UL, price.QuoteMarginalMoneyMicro(updated.Get(owner).NextHistoricalIndex));
        Assert.Throws<ArgumentOutOfRangeException>(() => updated.RecordAcquisitions(owner, 0UL));
        Assert.Throws<OverflowException>(() => updated.RecordAcquisitions(owner, ulong.MaxValue));
        Assert.Throws<ArgumentException>(() => FoundationPurchasedDemographyRuntimeState.CreateOpening(
            new[] { (owner, 1UL), (owner, 2UL) }, 10UL, 4UL));
        Assert.Throws<ArgumentException>(() => FoundationPurchasedDemographyRuntimeState.CreateOpening(
            new[] { (owner, 1UL) }, 0UL, 4UL));
    }

    [Fact]
    public void R236BOpeningDeploymentPreservesLedgerThroughFundingCalendarAndReplay()
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        Assert.Throws<InvalidOperationException>(() => legacy.DeployInitialPurchasedDemography(10UL, 4UL));
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(ProductiveReferences());
        var hasher = new CanonicalWorldStateHasher();
        var oldHash = hasher.Compute(opening);
        var deployed = opening.DeployInitialPurchasedDemography(10UL, 4UL);
        Assert.Equal(31U, oldHash.FormatVersion);
        Assert.Equal(32U, hasher.Compute(deployed).FormatVersion);
        Assert.Equal(oldHash, hasher.Compute(opening));
        Assert.NotEqual(hasher.Compute(deployed), hasher.Compute(opening.DeployInitialPurchasedDemography(11UL, 4UL)));
        Assert.NotEqual(hasher.Compute(deployed), hasher.Compute(opening.DeployInitialPurchasedDemography(10UL, 5UL)));
        Assert.All(deployed.PurchasedDemography.Accounts, a =>
        {
            Assert.Equal(3UL, a.InitialWorkers);
            Assert.Equal(0UL, a.PurchasedWorkers);
            Assert.Equal(4UL, a.NextHistoricalIndex);
        });
        Assert.All(deployed.Workers.Workers, w => Assert.Equal(0UL, w.BirthWaitTurns!.Value));
        Assert.Same(opening.Treasury, deployed.Treasury);
        Assert.Throws<InvalidOperationException>(() => deployed.DeployInitialPurchasedDemography(10UL, 4UL));
        Assert.Throws<InvalidOperationException>(() => deployed.AppendPhysicalBirths(Array.Empty<PhysicalWorkerRuntimeRecord>()));
        var worker = deployed.Workers.Workers.First();
        var copied = deployed.AdvanceRevision().WithWorkers(deployed.Workers)
            .SetWorkerBaseActivity(worker.Owner, worker.Id,
                new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining))
            .WithPhysicalEdgeTravel(deployed.Workers, deployed.EdgeTravels)
            .WithConstructions(deployed.Constructions);
        Assert.Same(deployed.PurchasedDemography, copied.PurchasedDemography);
        var weighted = deployed.WithWorkers(new PhysicalWorkerRuntimeState(deployed.Workers.Workers.Select(w =>
            w.Id == worker.Id ? w.WithBirthWaitTurns(1UL) : w), true, true));
        Assert.NotEqual(hasher.Compute(deployed), hasher.Compute(weighted));
        var node = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
            incidence.FineTopology.Cells.First(c =>
                fine.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CanTraverseOnFoot((int)c.Id.Value - 1)).Id);
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var command = new FoundationProductiveFundingCommand(new CommandId(context.Turn, 1UL),
            worker.Owner, new FoundationProductiveTarget(node, FoundationProductiveActivity.Agriculture), 100_000UL);
        var phase = new FoundationTemporalCollectiveTurnPhase(demo.Session.GeneratedWorld, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), Policy(opening.Civilizations.Civilizations),
            fine, signature, persistentMoneyMicroPerWholeWork: 1_000_000UL);
        var result = phase.Resolve(new TurnResolutionInput(deployed, new ISimulationCommand[] { command }, context), deployed);
        var next = result.ResultingWorldState;
        Assert.Same(deployed.PurchasedDemography, next.PurchasedDemography);
        Assert.Equal(32U, hasher.Compute(next).FormatVersion);
        Assert.Equal(deployed.Workers.Workers.Count, next.Workers.Workers.Count);
        Assert.Empty(result.Events.OfType<FoundationPhysicalBirthBatchEvent>());
        Assert.Equal(hasher.Compute(next), hasher.Compute(phase.ReplayPersistentJournal(deployed, result.EventLog, context)));
        Assert.Throws<InvalidOperationException>(() => next.DeployInitialPurchasedDemography(10UL, 4UL));
        var free = new FoundationTemporalCollectiveTurnPhase(demo.Session.GeneratedWorld, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), Policy(opening.Civilizations.Civilizations),
            fine, signature, persistentMoneyMicroPerWholeWork: 1_000_000UL, enableDemographicGrowth: true);
        Assert.Throws<InvalidOperationException>(() => free.Resolve(new TurnResolutionInput(deployed,
            new ISimulationCommand[] { command }, context), deployed));
        Assert.Equal(oldHash, hasher.Compute(opening));
    }

    [Fact]
    public void R238E2AMineralPreferenceIsSignedCanonicalAndFailsClosedUntilExecution()
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var world = demo.Session.GeneratedWorld;
        var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, world, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 0UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(ProductiveReferences());
        var worker = opening.Workers.Workers.First();
        var foreign = opening.Workers.Workers.First(w => w.Owner != worker.Owner);
        var hash = new CanonicalWorldStateHasher();
        var before = hash.Compute(opening);
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var id = new EventId(new CommandId(context.Turn, 1UL), 1UL);
        var executor = new FoundationPersistentOrderEditJournal();
        FoundationWorkerBaseActivity Preference(FoundationMineralId mineral) =>
            new(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining, mineral: mineral);
        var stone = new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining);
        Assert.Equal(31U, before.FormatVersion);
        Assert.Equal(31U, hash.Compute(opening.SetWorkerBaseActivity(worker.Owner, worker.Id, stone)).FormatVersion);
        var digests = new HashSet<WorldStateHash>();
        foreach (var mineral in Enum.GetValues<FoundationMineralId>())
        {
            var edit = new FoundationPersistentOrderEdit(worker.Owner, worker.Id,
                FoundationPersistentOrderEditKind.SetBaseActivity, BaseActivity: Preference(mineral));
            var (next, ev) = FoundationPersistentOrderEditJournal.Record(opening, id, edit, context);
            var expected = hash.Compute(next);
            Assert.Equal(34U, expected.FormatVersion);
            Assert.True(digests.Add(expected));
            Assert.Equal(expected, hash.Compute(executor.Execute(opening, ev, context)));
            Assert.Same(opening.Workers, next.Workers);
            var copied = next.InsertWorkerOrder(worker.Owner, worker.Id, 0, FoundationWorkerOrderKind.Move, worker.TacticalTileId)
                .StartWorkerOrder(worker.Owner, worker.Id).CompleteWorkerOrder(worker.Owner, worker.Id, 1UL)
                .AdvanceRevision().WithWorkers(next.Workers);
            Assert.Equal(Preference(mineral), copied.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).BaseActivity);
            Assert.Throws<InvalidOperationException>(() => executor.Execute(opening,
                ev with { Edit = edit with { BaseActivity = stone } }, context));
            Assert.Throws<InvalidOperationException>(() => executor.Execute(opening,
                ev with { Edit = edit with { BaseActivity = Preference(mineral == FoundationMineralId.Gold ? FoundationMineralId.Uranium : FoundationMineralId.Gold) } }, context));
            Assert.Throws<InvalidOperationException>(() => opening.SetWorkerBaseActivity(foreign.Owner, worker.Id, Preference(mineral)));
            Assert.Equal(31U, hash.Compute(next.SetWorkerBaseActivity(worker.Owner, worker.Id, stone)).FormatVersion);
        }
        Assert.Equal(12, digests.Count);
        Assert.Equal(before, hash.Compute(opening));
        var legacyQueue = demo.Session.Snapshot.DeployInitialWorkerOrders();
        var oldWorker = legacyQueue.Workers.Workers.First();
        Assert.Throws<InvalidOperationException>(() => legacyQueue.SetWorkerBaseActivity(oldWorker.Owner, oldWorker.Id, Preference(FoundationMineralId.Gold)));
        var router = new FoundationConstructionApproachRouter(world, incidence, fine, signature,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL));
        var scheduler = new FoundationPersistentWorkerTurnScheduler(router);
        var uranium = opening.SetWorkerBaseActivity(worker.Owner, worker.Id, Preference(FoundationMineralId.Uranium));
        var rejected = Assert.Throws<InvalidOperationException>(() => scheduler.Record(uranium, context));
        Assert.Contains("mineral calendar execution", rejected.Message);
        Assert.Equal(before, hash.Compute(opening));
    }

    [Fact]
    public void R238E2BManualMineralCalendarProducesAllTwelveAndReplaysResidualTravel()
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var world = demo.Session.GeneratedWorld;
        var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, world, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 0UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(ProductiveReferences());
        var minerals = new FoundationMineralProductionPolicy(world, incidence, fine, opening.WorldBinding!, 1_000_000UL);
        var router = new FoundationConstructionApproachRouter(world, incidence, fine, signature,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL));
        var scheduler = new FoundationPersistentWorkerTurnScheduler(router, minerals: minerals);
        var demand = FoundationIndependentCommodityDemand.CreatePrimitive(
            Enumerable.Range(1, 20).Select(i => new CommodityId((uint)i)));
        var worker = opening.Workers.Workers.First();
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var secondContext = new SimulationContext(new TurnNumber(2UL), new SimulationSeed(712UL));
        var hasher = new CanonicalWorldStateHasher();
        var before = hasher.Compute(opening);
        PhysicalTacticalTileId Node(StrategicCellId id) => new(incidence.Refinement.FineParameters, id);
        WorldState At(PhysicalTacticalTileId node, FoundationMineralId mineral)
        {
            var region = incidence.TileIncidences[(int)node.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
            return opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
                w.Id == worker.Id ? w.WithTacticalAssignment(node, region, PhysicalWorkerActivity.Other,
                    PhysicalWorkerOccupation.Unassigned) : w), true, true))
                .SetWorkerBaseActivity(worker.Owner, worker.Id, new FoundationWorkerBaseActivity(
                    FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining, mineral: mineral));
        }
        foreach (var mineral in Enum.GetValues<FoundationMineralId>())
        {
            var node = Node(incidence.FineTopology.Cells.First(c =>
                minerals.Resolve(Node(c.Id), mineral).WholeTurnOutputMicro > 0UL).Id);
            var start = At(node, mineral);
            var quote = minerals.Resolve(node, mineral);
            var expected = FoundationTechnicalProductionCatalog.For(quote.Commodity).Output(quote.WholeTurnOutputMicro, 0UL);
            Assert.True(expected > 0UL);
            var (next, ev) = scheduler.Record(start, context);
            var slices = ev.Slices.Where(s => s.Worker == worker.Id).ToArray();
            Assert.All(slices, s => { Assert.Equal(mineral, s.Mineral); Assert.Null(s.Crop); Assert.Equal(PhysicalWorkerActivity.Producing, s.Activity); });
            var input = FoundationTemporalEconomicTurnProjector.ProjectPersistent(start, ev.Slices, demand, minerals: minerals);
            var output = Assert.Single(input.Production, p => p.Worker == worker.Id);
            Assert.Equal(quote.Commodity, output.Commodity);
            Assert.Equal(1_000_000U, output.EffortMicro);
            Assert.Equal(expected, output.ProducedMicro);
            Assert.Equal(hasher.Compute(next), hasher.Compute(scheduler.Execute(start, ev, context)));
            var forged = ev.Slices.Select(s => s.Worker == worker.Id ? s with { Mineral = null } : s).ToArray();
            Assert.Throws<InvalidOperationException>(() => scheduler.Execute(start, ev with { Slices = forged }, context));
            Assert.Throws<InvalidOperationException>(() => FoundationTemporalEconomicTurnProjector.ProjectPersistent(start, forged, demand, minerals: minerals));
            Assert.Throws<InvalidOperationException>(() => FoundationTemporalEconomicTurnProjector.ProjectPersistent(start, ev.Slices, demand));
            var basicDemand = FoundationIndependentCommodityDemand.CreatePrimitive(Enumerable.Range(1, 8).Select(i => new CommodityId((uint)i)));
            Assert.Throws<InvalidOperationException>(() => FoundationTemporalEconomicTurnProjector.ProjectPersistent(start, ev.Slices, basicDemand, minerals: minerals));
            var absent = Node(incidence.FineTopology.Cells.First(c =>
                fine.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.Land &&
                minerals.Resolve(Node(c.Id), mineral).WholeTurnOutputMicro == 0UL).Id);
            var empty = At(absent, mineral);
            var (_, idle) = scheduler.Record(empty, context);
            Assert.All(idle.Slices.Where(s => s.Worker == worker.Id), s =>
            { Assert.Equal(PhysicalWorkerActivity.Other, s.Activity); Assert.Null(s.Mineral); });
            Assert.DoesNotContain(FoundationTemporalEconomicTurnProjector.ProjectPersistent(empty, idle.Slices, demand, minerals: minerals).Production, p => p.Worker == worker.Id);
        }

        var candidate = (from edge in incidence.FineTopology.Edges
            where fine.CrossingAtIndices((int)edge.IncidentCellIds[0].Value - 1,
                (int)edge.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground
            from id in edge.IncidentCellIds
            let destination = Node(id)
            let source = Node(edge.IncidentCellIds.Single(n => n != id))
            from mineral in Enum.GetValues<FoundationMineralId>()
            where minerals.Resolve(destination, mineral).WholeTurnOutputMicro > 0UL
            orderby mineral != FoundationMineralId.Uranium, id.Value
            select (Source: source, Destination: destination, Mineral: mineral)).First();
        var moving = At(candidate.Source, candidate.Mineral).InsertWorkerOrder(
            worker.Owner, worker.Id, 0, FoundationWorkerOrderKind.Move, candidate.Destination);
        var (first, travel) = scheduler.Record(moving, context);
        Assert.All(travel.Slices.Where(s => s.Worker == worker.Id), s =>
        { Assert.Equal(PhysicalWorkerActivity.Traveling, s.Activity); Assert.Null(s.Mineral); });
        Assert.Equal(400_000UL, first.EdgeTravels.Pending.Single(p => p.Worker == worker.Id).RemainingMicro);
        var (second, arrival) = scheduler.Record(first, secondContext);
        var arrived = arrival.Slices.Where(s => s.Worker == worker.Id).ToArray();
        Assert.Equal(400_000U, arrived[0].DurationMicro);
        Assert.Null(arrived[0].Mineral);
        Assert.Equal(600_000U, arrived[1].DurationMicro);
        Assert.Equal(candidate.Mineral, arrived[1].Mineral);
        Assert.Equal(candidate.Destination, arrived[1].Node);
        var projected = FoundationTemporalEconomicTurnProjector.ProjectPersistent(first, arrival.Slices, demand, minerals: minerals);
        var residual = Assert.Single(projected.Production, p => p.Worker == worker.Id);
        var arrivalQuote = minerals.ResolvePrimitive(candidate.Destination, candidate.Mineral);
        Assert.Equal(600_000U, residual.EffortMicro);
        Assert.Equal(arrivalQuote.WholeTurnOutput * 600_000UL / 1_000_000UL, residual.ProducedMicro);
        Assert.Equal(hasher.Compute(second), hasher.Compute(scheduler.Execute(first, arrival, secondContext)));
        Assert.Equal(before, hasher.Compute(opening));
    }

    [Fact]
    public void R238E3AMineralAutomaticCalendarRespectsLocalDemandAndExclusiveLabor()
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var world = demo.Session.GeneratedWorld;
        var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, world, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 0UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(ProductiveReferences());
        var minerals = new FoundationMineralProductionPolicy(world, incidence, fine, opening.WorldBinding!, 1_000_000UL);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c + 2U));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(new CommodityId(1U), new CommodityId(2U), 1_000_000UL, 1_000_000UL));
        var selectedMineral = FoundationMineralId.Uranium;
        var selectedCommodity = FoundationMineralCommodityCatalog.CommodityFor(selectedMineral);
        var cell = incidence.FineTopology.Cells.First(c => minerals.ResolvePrimitive(
            new PhysicalTacticalTileId(incidence.Refinement.FineParameters, c.Id), selectedMineral).WholeTurnOutput > 0UL);
        var node = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, cell.Id);
        var region = incidence.TileIncidences[(int)cell.Id.Value - 1].IncidentCoarseCellIds[0];
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
            w.WithTacticalAssignment(node, region, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned)),
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        var items = Enumerable.Range(1, 20).Select(i => new CommodityId((uint)i)).ToArray();
        var primitive = FoundationIndependentCommodityDemand.CreatePrimitive(items);
        // Synthetic demand shock tests mineral selection, not the production
        // balance, future inventory coefficients or a real market observation.
        var shock = new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(p => items.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(p, c, c == selectedCommodity ? 1_000_000_000_000_000UL : 1UL))));
        var router = new FoundationConstructionApproachRouter(world, incidence, fine, signature,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL));
        FoundationPersistentWorkerTurnScheduler Scheduler(FoundationActivityCommodityDemandPolicy demand)
        {
            var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
                new FoundationCommodityCargoConversionPolicy("r238e3a", demand.Commodities.Select(c =>
                    new FoundationCommodityCargoConversion(c, 1_000_000UL))),
                opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)));
            return new FoundationPersistentWorkerTurnScheduler(router, agriculture, policy,
                enableLocalPriceAllocation: true, enableDefaultAutomaticBase: true,
                enableExclusiveNodeLabor: true, minerals: minerals);
        }
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var hash = new CanonicalWorldStateHasher();
        var before = hash.Compute(opening);
        var owner = opening.Civilizations.Civilizations.OrderBy(c => c.Value).First();
        var winners = opening.Workers.Workers.Where(w => w.Owner == owner).Select(w => w.Id).ToHashSet();
        var normalScheduler = Scheduler(primitive);
        var (normal, normalEvent) = normalScheduler.Record(opening, context);
        var normalInput = FoundationTemporalEconomicTurnProjector.ProjectPersistent(opening, normalEvent.Slices,
            primitive, agriculture, minerals, allowAutomaticMinerals: true);
        Assert.Equal(winners.Count, normalInput.Production.Count);
        Assert.All(normalInput.Production, p => Assert.Equal(owner, p.Owner));
        Assert.Equal(hash.Compute(normal), hash.Compute(normalScheduler.Execute(opening, normalEvent, context)));
        var scheduler = Scheduler(shock);
        var (next, ev) = scheduler.Record(opening, context);
        Assert.All(ev.Slices.Where(s => winners.Contains(s.Worker)), s =>
        {
            Assert.Equal(selectedMineral, s.Mineral);
            Assert.Equal(PhysicalWorkerActivity.Producing, s.Activity);
            Assert.Equal(node, s.Node);
        });
        Assert.All(ev.Slices.Where(s => !winners.Contains(s.Worker)), s =>
        {
            Assert.Null(s.Mineral);
            Assert.Equal(PhysicalWorkerActivity.Other, s.Activity);
        });
        var inputs = FoundationTemporalEconomicTurnProjector.ProjectPersistent(opening, ev.Slices,
            shock, agriculture, minerals, allowAutomaticMinerals: true);
        Assert.Equal(winners.Count, inputs.Production.Count);
        Assert.All(inputs.Production, p =>
        {
            Assert.Equal(selectedCommodity, p.Commodity);
            Assert.Equal(minerals.ResolvePrimitive(node, selectedMineral).WholeTurnOutput, p.ProducedMicro);
            Assert.Equal(1_000_000U, p.EffortMicro);
        });
        Assert.Equal(hash.Compute(next), hash.Compute(scheduler.Execute(opening, ev, context)));
        var altered = ev.Slices.Select(s => s.Mineral.HasValue ? s with { Mineral = null } : s).ToArray();
        Assert.Throws<InvalidOperationException>(() => scheduler.Execute(opening, ev with { Slices = altered }, context));
        Assert.Throws<InvalidOperationException>(() => FoundationTemporalEconomicTurnProjector.ProjectPersistent(
            opening, ev.Slices, shock, agriculture, minerals));
        Assert.Equal(before, hash.Compute(opening));
    }

    [Fact]
    public void R238E4AMineralFundingUsesExistingJournalAndOpeningCapitalOnly()
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var world = demo.Session.GeneratedWorld;
        var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, world, incidence, fine, signature);
        var refs = FoundationTechnicalProductionCatalog.ProductiveReferences();
        Assert.Equal(15, refs.Count);
        Assert.Equal(12, refs.Count(r => r.Mineral.HasValue));
        Assert.Throws<ArgumentException>(() => FoundationProductiveInfrastructureRuntimeState.CreateEmpty(refs.Take(14)));
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(refs);
        var minerals = new FoundationMineralProductionPolicy(world, incidence, fine, opening.WorldBinding!, 1_000_000UL);
        var mineral = FoundationMineralId.Uranium;
        var commodity = FoundationMineralCommodityCatalog.CommodityFor(mineral);
        PhysicalTacticalTileId Node(StrategicCellId id) => new(incidence.Refinement.FineParameters, id);
        var node = Node(incidence.FineTopology.Cells.First(c =>
            fine.CanTraverseOnFoot((int)c.Id.Value - 1) && minerals.ResolvePrimitive(Node(c.Id), mineral).WholeTurnOutput > 0UL).Id);
        var worker = opening.Workers.Workers.First();
        var region = incidence.TileIncidences[(int)node.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
            w.Id == worker.Id ? w.WithTacticalAssignment(node, region, PhysicalWorkerActivity.Other,
                PhysicalWorkerOccupation.Unassigned) : w), true, true))
            .SetWorkerBaseActivity(worker.Owner, worker.Id, new FoundationWorkerBaseActivity(
                FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining, mineral: mineral));
        var target = new FoundationProductiveTarget(node, FoundationProductiveActivity.Mining, mineral);
        var stone = target with { Mineral = null };
        var iron = target with { Mineral = FoundationMineralId.Iron };
        var foreign = opening.Civilizations.Civilizations.Single(c => c != worker.Owner);
        var hash = new CanonicalWorldStateHasher();
        var before = hash.Compute(opening);
        Assert.Equal(35U, before.FormatVersion);
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var journal = new FoundationFundedWorkerIntentJournal(new FoundationConstructionFundingExecutor(
            new FoundationMonetaryInfrastructureEventExecutor(world, incidence, fine, signature), 1_000_000UL));
        var id = new EventId(new CommandId(context.Turn, 1UL), 1UL);
        const ulong money = 500_000UL;
        var (funded, funding) = journal.RecordProductive(opening, id, worker.Owner, target, money, context,
            new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) });
        Assert.Equal(hash.Compute(funded), hash.Compute(journal.Execute(opening, funding, context)));
        Assert.Equal(opening.Treasury.Get(worker.Owner).CashScaled - GlobalArenaMoneyScale.FromMoneyMicro(money),
            funded.Treasury.Get(worker.Owner).CashScaled);
        Assert.Equal(money, funded.ProductiveInfrastructure.Read(target).PendingCapitalMoneyMicro);
        Assert.Equal(0UL, funded.ProductiveInfrastructure.Read(stone).PendingCapitalMoneyMicro);
        Assert.Equal(0UL, funded.ProductiveInfrastructure.Read(iron).PendingCapitalMoneyMicro);
        Assert.Equal(0UL, funded.ProductiveInfrastructure.Read(target).ActivatedCapitalMoneyMicro);
        var primitive = minerals.ResolvePrimitive(node, mineral);
        Assert.Equal(primitive, minerals.ResolveWithCapital(funded, worker.Owner, node, mineral));
        Assert.Throws<InvalidOperationException>(() => journal.Execute(opening, funding with { Target = stone }, context));
        Assert.Throws<InvalidOperationException>(() => journal.RecordProductive(funded, id, foreign, target, 1UL, context));
        var absent = Node(incidence.FineTopology.Cells.First(c =>
            fine.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.Land &&
            fine.CanTraverseOnFoot((int)c.Id.Value - 1) &&
            minerals.Resolve(Node(c.Id), mineral).WholeTurnOutputMicro == 0UL).Id);
        Assert.Throws<InvalidOperationException>(() => journal.RecordProductive(opening, id, worker.Owner,
            target with { Node = absent }, 1UL, context));
        var scheduler = new FoundationPersistentWorkerTurnScheduler(new FoundationConstructionApproachRouter(
            world, incidence, fine, signature, new FoundationGroundEdgeTravelTimePolicy(1_400_000UL)), minerals: minerals);
        var demand = FoundationIndependentCommodityDemand.CreatePrimitive(Enumerable.Range(1, 20).Select(i => new CommodityId((uint)i)));
        var (completed, ev) = scheduler.Record(funded, context);
        Assert.Equal(hash.Compute(completed), hash.Compute(scheduler.Execute(funded, ev, context)));
        Assert.True(Assert.Single(completed.ProductiveInfrastructure.Projects).IsActivated);
        Assert.Equal(money, completed.ProductiveInfrastructure.Read(target).ActivatedCapitalMoneyMicro);
        var production = Assert.Single(FoundationTemporalEconomicTurnProjector.ProjectPersistent(funded, ev.Slices, demand,
            minerals: minerals).Production, p => p.Worker == worker.Id);
        Assert.Equal(500_000U, production.EffortMicro);
        Assert.Equal(primitive.WholeTurnOutput / 2UL, production.ProducedMicro);
        var improved = minerals.ResolveWithCapital(completed, worker.Owner, node, mineral);
        Assert.Equal(FoundationTechnicalProductionCatalog.For(commodity).Output(
            minerals.Resolve(node, mineral).WholeTurnOutputMicro, money), improved.WholeTurnOutput);
        Assert.True(improved.WholeTurnOutput > primitive.WholeTurnOutput);
        Assert.Equal(primitive, minerals.ResolveWithCapital(completed, foreign, node, mineral));
        var nextContext = new SimulationContext(new TurnNumber(2UL), new SimulationSeed(712UL));
        var (_, nextEvent) = scheduler.Record(completed, nextContext);
        var nextProduction = Assert.Single(FoundationTemporalEconomicTurnProjector.ProjectPersistent(completed,
            nextEvent.Slices, demand, minerals: minerals).Production, p => p.Worker == worker.Id);
        Assert.Equal(commodity, nextProduction.Commodity);
        Assert.Equal(improved.WholeTurnOutput, nextProduction.ProducedMicro);
        Assert.Equal(before, hash.Compute(opening));
    }

    [Theory]
    [InlineData(FoundationMineralId.Iron)]
    [InlineData(FoundationMineralId.Uranium)]
    public void R238E5ACollectiveMineralMarketClosesWithSameTurnOrdersAndOpeningCapital(FoundationMineralId mineral)
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var world = demo.Session.GeneratedWorld;
        var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, world, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(FoundationTechnicalProductionCatalog.ProductiveReferences());
        var minerals = new FoundationMineralProductionPolicy(world, incidence, fine, opening.WorldBinding!, 1_000_000UL);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c + 2U));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(new CommodityId(1U), new CommodityId(2U), 1_000_000UL, 1_000_000UL));
        var items = Enumerable.Range(1, 20).Select(i => new CommodityId((uint)i)).ToArray();
        var demand = FoundationIndependentCommodityDemand.CreatePrimitive(items);
        var market = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r238e5a", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true);
        var commodity = FoundationMineralCommodityCatalog.CommodityFor(mineral);
        PhysicalTacticalTileId Node(StrategicCellId id) => new(incidence.Refinement.FineParameters, id);
        var locations = (from edge in incidence.FineTopology.Edges
            from id in edge.IncidentCellIds
            let other = edge.IncidentCellIds.Single(x => x != id)
            where fine.SurfaceAtIndex((int)other.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CrossingAtIndices((int)id.Value - 1, (int)other.Value - 1) == FoundationFineTransportCrossingKind.Ground &&
                minerals.ResolvePrimitive(Node(id), mineral).WholeTurnOutput > 0UL
            orderby id.Value, other.Value
            select (Producer: Node(id), Buyer: Node(other))).First();
        var worker = opening.Workers.Workers.First();
        var owner = worker.Owner;
        var foreign = opening.Civilizations.Civilizations.Single(c => c != owner);
        StrategicCellId Region(PhysicalTacticalTileId node) =>
            incidence.TileIncidences[(int)node.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
        {
            var node = w.Owner == owner ? locations.Producer : locations.Buyer;
            return w.WithTacticalAssignment(node, Region(node), PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned);
        }), true, true));
        foreach (var other in opening.Workers.Workers.Where(w => w.Id != worker.Id))
            opening = opening.SetWorkerBaseActivity(other.Owner, other.Id,
                new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining));
        var phase = new FoundationTemporalCollectiveTurnPhase(world, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), market, fine, signature,
            persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
            enableExperimentalAutomaticBase: true, enableLocalPriceAllocation: true,
            enableDefaultAutomaticBase: true, enableExclusiveNodeLabor: true, minerals: minerals);
        var hasher = new CanonicalWorldStateHasher();
        var before = hasher.Compute(opening);
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var target = new FoundationProductiveTarget(locations.Producer, FoundationProductiveActivity.Mining, mineral);
        var preference = new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual,
            PhysicalWorkerOccupation.Mining, mineral: mineral);
        var edit = new FoundationPersistentOrderEditCommand(new CommandId(context.Turn, 1UL),
            new FoundationPersistentOrderEdit(owner, worker.Id, FoundationPersistentOrderEditKind.SetBaseActivity,
                BaseActivity: preference));
        const ulong money = 500_000UL;
        var fund = new FoundationProductiveFundingCommand(new CommandId(context.Turn, 2UL), owner, target, money)
            { Assignments = new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) } };
        var result = phase.Resolve(new TurnResolutionInput(opening, new ISimulationCommand[] { edit, fund }, context), opening);
        var closed = result.ResultingWorldState;
        var first = Assert.Single(result.Events.OfType<FoundationTemporalSalesSettledEvent>());
        var timeline = Assert.Single(result.Events.OfType<FoundationPersistentWorkerTurnEvent>());
        var work = Assert.Single(timeline.Slices, s => s.Worker == worker.Id && s.Mineral == mineral);
        Assert.Equal(500_000U, work.DurationMicro);
        Assert.Equal(money, closed.ProductiveInfrastructure.Read(target).ActivatedCapitalMoneyMicro);
        var primitive = minerals.ResolvePrimitive(locations.Producer, mineral);
        var localEvidence = first.AuditedLocalEconomics ?? throw new InvalidOperationException("Missing local economic evidence.");
        var row = Assert.Single(localEvidence.Read(owner, locations.Producer)!, r => r.Commodity == commodity);
        Assert.Equal(primitive.WholeTurnOutput / 2UL, row.ProducedMicro);
        Assert.True(row.ProducedMicro > 0UL);
        Assert.Equal(row.ProducedMicro, row.SoldMicro);
        Assert.True(row.GrossSalesScaled > BigInteger.Zero);
        Assert.Equal(20, localEvidence.Read(owner, locations.Producer)!.Count);
        Assert.Equal(20, localEvidence.Read(foreign, locations.Buyer)!.Count);
        foreach (var account in closed.Treasury.Accounts)
            Assert.Equal(opening.Treasury.Get(account.Civilization).CashScaled +
                first.Credits.Single(c => c.Civilization == account.Civilization).CashCreditScaled -
                (account.Civilization == owner ? GlobalArenaMoneyScale.FromMoneyMicro(money) : BigInteger.Zero), account.CashScaled);
        Assert.Equal(first.GrossSalesScaled, first.TotalCivilizationCreditsScaled + first.PhysicalFreightScaled);
        Assert.Equal(first.ProducedGoodsMicro, localEvidence.Rows.Aggregate(0UL, (sum, r) => checked(sum + r.Commodity.ReceivedMicro)));
        Assert.Contains(FoundationLocalBaseCalendarPlanner.ReadHistory(closed)!, p => p.Commodity == commodity && p.PriceMicro > 0UL);
        Assert.Equal(hasher.Compute(closed), hasher.Compute(phase.ReplayPersistentJournal(opening, result.EventLog, context)));

        var secondContext = new SimulationContext(new TurnNumber(2UL), new SimulationSeed(712UL));
        var second = phase.Resolve(new TurnResolutionInput(closed, Array.Empty<ISimulationCommand>(), secondContext), closed);
        var sale = Assert.Single(second.Events.OfType<FoundationTemporalSalesSettledEvent>());
        var improved = minerals.ResolveWithCapital(closed, owner, locations.Producer, mineral);
        var secondRow = Assert.Single(sale.AuditedLocalEconomics!.Read(owner, locations.Producer)!, r => r.Commodity == commodity);
        Assert.Equal(improved.WholeTurnOutput, secondRow.ProducedMicro);
        Assert.True(improved.WholeTurnOutput > primitive.WholeTurnOutput);
        Assert.Equal(secondRow.ProducedMicro, secondRow.SoldMicro);
        Assert.Equal(2UL, sale.EconomicCycleOrdinal);
        Assert.Equal(hasher.Compute(second.ResultingWorldState),
            hasher.Compute(phase.ReplayPersistentJournal(closed, second.EventLog, secondContext)));
        Assert.Equal(before, hasher.Compute(opening));
        var forged = timeline with { Slices = timeline.Slices.Select(s => s.Mineral.HasValue ? s with { Mineral = null } : s).ToArray() };
        var tampered = new SimulationEventLog(result.EventLog.Entries.Select((e, index) =>
            new SimulationEventLogEntry(checked((ulong)index + 1UL),
                e.Event is FoundationPersistentWorkerTurnEvent ? forged : e.Event, wasEligible: true, wasExecuted: true)).ToArray());
        Assert.Throws<InvalidOperationException>(() => phase.ReplayPersistentJournal(opening, tampered, context));
        var legacyPhase = new FoundationTemporalCollectiveTurnPhase(world, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), market, fine, signature,
            persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
            enableExperimentalAutomaticBase: true, enableLocalPriceAllocation: true,
            enableDefaultAutomaticBase: true, enableExclusiveNodeLabor: true);
        Assert.Throws<InvalidOperationException>(() => legacyPhase.ReplayPersistentJournal(opening, result.EventLog, context));
    }

    [Fact]
    public void R238E6B2InstalledDemandClosesAndReplaysFromOpeningOnly()
    {
        const FoundationMineralId mineral = FoundationMineralId.Iron;
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var world = demo.Session.GeneratedWorld;
        var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, world, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 100_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(FoundationTechnicalProductionCatalog.ProductiveReferences());
        var minerals = new FoundationMineralProductionPolicy(world, incidence, fine, opening.WorldBinding!, 1_000_000UL);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c + 2U));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(new CommodityId(1U), new CommodityId(2U), 1_000_000UL, 1_000_000UL));
        var items = Enumerable.Range(1, 20).Select(i => new CommodityId((uint)i)).ToArray();
        var demand = FoundationIndependentCommodityDemand.CreatePrimitive(items);
        var market = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r238e5a", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true);
        var commodity = FoundationMineralCommodityCatalog.CommodityFor(mineral);
        PhysicalTacticalTileId Node(StrategicCellId id) => new(incidence.Refinement.FineParameters, id);
        var locations = (from edge in incidence.FineTopology.Edges
            from id in edge.IncidentCellIds
            let other = edge.IncidentCellIds.Single(x => x != id)
            where fine.SurfaceAtIndex((int)other.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CrossingAtIndices((int)id.Value - 1, (int)other.Value - 1) == FoundationFineTransportCrossingKind.Ground &&
                minerals.ResolvePrimitive(Node(id), mineral).WholeTurnOutput > 0UL
            orderby id.Value, other.Value
            select (Producer: Node(id), Buyer: Node(other))).First();
        var worker = opening.Workers.Workers.First();
        var owner = worker.Owner;
        var foreign = opening.Civilizations.Civilizations.Single(c => c != owner);
        StrategicCellId Region(PhysicalTacticalTileId node) =>
            incidence.TileIncidences[(int)node.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
        {
            var node = w.Owner == owner ? locations.Producer : locations.Buyer;
            return w.WithTacticalAssignment(node, Region(node), PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned);
        }), true, true));
        foreach (var other in opening.Workers.Workers.Where(w => w.Id != worker.Id))
            opening = opening.SetWorkerBaseActivity(other.Owner, other.Id,
                new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining));
        opening = opening.SetWorkerBaseActivity(owner, worker.Id,
            new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual,
                PhysicalWorkerOccupation.Mining, mineral: mineral));
        var candidate = FoundationInventoryDemandPolicy.CreateCandidate();
        FoundationTemporalCollectiveTurnPhase Phase(FoundationInventoryDemandPolicy? inventory) =>
            new(world, incidence, new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), market, fine, signature,
                persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
                enableExperimentalAutomaticBase: true, enableLocalPriceAllocation: true,
                enableDefaultAutomaticBase: true, enableExclusiveNodeLabor: true, minerals: minerals,
                inventoryDemandPolicy: inventory);
        var off = Phase(null);
        var on = Phase(candidate);
        var hash = new CanonicalWorldStateHasher();
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var projector = new FoundationInventoryDemandProjector(world, incidence, fine, signature, candidate);
        TurnResolutionResult Close(FoundationTemporalCollectiveTurnPhase phase, WorldState state) =>
            phase.Resolve(new TurnResolutionInput(state, Array.Empty<ISimulationCommand>(), context), state);
        FoundationTemporalSalesSettledEvent Sale(TurnResolutionResult result) =>
            Assert.Single(result.Events.OfType<FoundationTemporalSalesSettledEvent>());
        Assert.Empty(projector.Project(opening));
        var basal = Close(off, opening);
        var noInventory = Close(on, opening);
        Assert.Equal(hash.Compute(basal.ResultingWorldState), hash.Compute(noInventory.ResultingWorldState));
        Assert.True(Sale(basal).AuditedLocalEconomics!.Identical(Sale(noInventory).AuditedLocalEconomics!));

        var empty = Node(incidence.FineTopology.Cells.First(c =>
            c.Id != locations.Producer.FineStrategicCellId && c.Id != locations.Buyer.FineStrategicCellId &&
            fine.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.Land).Id);
        const ulong capital = 10_000_000UL;
        var occupiedTarget = new FoundationProductiveTarget(locations.Producer, FoundationProductiveActivity.Forestry);
        var emptyTarget = new FoundationProductiveTarget(empty, FoundationProductiveActivity.Forestry);
        var pending = opening.FundProductiveConstruction(owner, occupiedTarget, capital, 1UL);
        Assert.Empty(projector.Project(pending));
        var pendingOff = Close(off, pending);
        var pendingOn = Close(on, pending);
        Assert.Equal(hash.Compute(pendingOff.ResultingWorldState), hash.Compute(pendingOn.ResultingWorldState));
        var active = pending.RecordProductiveConstructionWork(1UL, 1UL).ActivateCompletedProductiveConstruction(1UL)
            .FundProductiveConstruction(owner, emptyTarget, capital, 1UL)
            .RecordProductiveConstructionWork(2UL, 1UL).ActivateCompletedProductiveConstruction(2UL);
        var priorHash = hash.Compute(active);
        var projected = projector.Project(active);
        Assert.NotEmpty(projected);
        var control = Close(off, active);
        var integrated = Close(on, active);
        var oldSale = Sale(control);
        var newSale = Sale(integrated);
        var oldRows = oldSale.AuditedLocalEconomics!;
        var newRows = newSale.AuditedLocalEconomics!;
        Assert.Null(oldRows.Read(owner, empty));
        Assert.NotNull(newRows.Read(owner, empty));
        foreach (var row in projected)
        {
            var original = oldRows.Read(row.Owner, row.Node)?.Single(r => r.Commodity == row.Commodity).DemandMicro ?? 0UL;
            var combined = newRows.Read(row.Owner, row.Node)!.Single(r => r.Commodity == row.Commodity);
            Assert.Equal(checked(original + row.DemandMicro), combined.DemandMicro);
        }
        Assert.Equal(oldSale.ProducedGoodsMicro, newSale.ProducedGoodsMicro);
        Assert.Equal(oldSale.FoodIntake!.ToArray(), newSale.FoodIntake!.ToArray());
        Assert.NotEqual(oldSale.GrossSalesScaled, newSale.GrossSalesScaled);
        Assert.Equal(newSale.GrossSalesScaled, newSale.TotalCivilizationCreditsScaled + newSale.PhysicalFreightScaled);
        Assert.Equal(newSale.ProducedGoodsMicro, newRows.Rows.Aggregate(0UL, (sum, row) => checked(sum + row.Commodity.ReceivedMicro)));
        Assert.Equal(hash.Compute(integrated.ResultingWorldState),
            hash.Compute(on.ReplayPersistentJournal(active, integrated.EventLog, context)));
        Assert.Throws<InvalidOperationException>(() => off.ReplayPersistentJournal(active, integrated.EventLog, context));
        Assert.Equal(priorHash, hash.Compute(active));
    }


    // Synthetic high-capital openings, not a chronological game or a
    // proposal to grant infrastructure or cash in production.
    [Theory]
    [InlineData(0UL, 3)]
    [InlineData(100_000_000UL, 3)]
    [InlineData(10_000_000_000UL, 3)]
    [InlineData(1_000_000_000_000UL, 3)]
    [InlineData(0UL, 12)]
    [InlineData(100_000_000UL, 12)]
    [InlineData(10_000_000_000UL, 12)]
    [InlineData(1_000_000_000_000UL, 12)]
    public void R238E6C3JCapitalLaborExposure(ulong capital, int workersPerCivilization) =>
        AuditCapitalLaborExposure(capital, workersPerCivilization, false);

    [Theory]
    [InlineData(0UL)]
    [InlineData(100_000_000UL)]
    [InlineData(10_000_000_000UL)]
    [InlineData(1_000_000_000_000UL)]
    public void R238E6D2MaturingCapitalLaborExposure(ulong capital) =>
        AuditCapitalLaborExposure(capital, 12, true);

    [Theory]
    [InlineData(10_000_000_000UL, false)]
    [InlineData(10_000_000_000UL, true)]
    [InlineData(1_000_000_000_000UL, false)]
    [InlineData(1_000_000_000_000UL, true)]
    public void R238E6D3DistributedCapitalAndFoodTrade(ulong capital, bool maturity) =>
        AuditCapitalLaborExposure(capital, 12, maturity, distributed: true);

    private void AuditCapitalLaborExposure(ulong capital, int workersPerCivilization, bool maturity, bool distributed = false)
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: workersPerCivilization);
        var world = demo.Session.GeneratedWorld;
        var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, world, incidence, fine, signature);
        var owners = bound.Civilizations.Civilizations.OrderBy(c => c.Value).ToArray();
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound.DeployInitialTreasury(
            CivilizationTreasuryRuntimeState.CreateOpening(owners.Select(c => (c, checked(5UL * capital))))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(FoundationTechnicalProductionCatalog.ProductiveReferences());
        var minerals = new FoundationMineralProductionPolicy(world, incidence, fine, opening.WorldBinding!, 1_000_000UL);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c + 2U));
        var items = Enumerable.Range(1, 20).Select(i => new CommodityId((uint)i)).ToArray();
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(items[0], items[1], 1_000_000UL, 1_000_000UL));
        PhysicalTacticalTileId Node(StrategicCellId id) => new(incidence.Refinement.FineParameters, id);
        var sites = new Dictionary<CivilizationId, (PhysicalTacticalTileId Node, FoundationMineralId Mineral, PhysicalTacticalEdgeId Road)>();
        var farms = new Dictionary<CivilizationId, PhysicalTacticalTileId>();
        var usedNodes = new HashSet<PhysicalTacticalTileId>();
        var usedRoads = new HashSet<PhysicalTacticalEdgeId>();
        for (int i = 0; i < owners.Length; i++)
        {
            var mineral = i == 0 ? FoundationMineralId.Iron : FoundationMineralId.Copper;
            // Deliberately admit mixed-resource sites with actual signed
            // deposits, not representative settlement samples. Prefer a
            // central crop-suitability rank, never rank by revenue.
            var candidates = (from edge in incidence.FineTopology.Edges
                from id in edge.IncidentCellIds
                let other = edge.IncidentCellIds.Single(n => n != id)
                let node = Node(id)
                let road = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, edge.Id)
                where !usedNodes.Contains(node) && !usedRoads.Contains(road) &&
                    (!distributed || (!usedNodes.Contains(Node(other)) &&
                        crops.Keys.Any(c => agriculture.Resolve(Node(other), c).WholeTurnOutput > 0UL))) &&
                    fine.CrossingAtIndices((int)id.Value - 1, (int)other.Value - 1) == FoundationFineTransportCrossingKind.Ground &&
                    agriculture.LimitForestryByClimate(node, 1_000_000UL) > 0UL &&
                    minerals.ResolvePrimitive(node, mineral).WholeTurnOutput > 0UL
                let crop = crops.Keys.Max(c => agriculture.Resolve(node, c).WholeTurnOutput)
                where crop > 0UL
                orderby crop, id.Value, edge.Id.Value
                select (Node: node, Mineral: mineral, Road: road, Farm: Node(other))).ToArray();
            Assert.NotEmpty(candidates);
            var site = candidates[candidates.Length / 2];
            sites.Add(owners[i], (site.Node, site.Mineral, site.Road));
            farms.Add(owners[i], site.Farm);
            usedNodes.Add(site.Node);
            if (distributed) usedNodes.Add(site.Farm);
            usedRoads.Add(site.Road);
        }
        var farmWorkers = distributed ? opening.Workers.Workers.GroupBy(w => w.Owner)
            .SelectMany(g => g.OrderBy(w => w.Id.Value).Take(workersPerCivilization / 2).Select(w => w.Id)).ToHashSet()
            : new HashSet<PhysicalWorkerId>();
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
        {
            var node = farmWorkers.Contains(w.Id) ? farms[w.Owner] : sites[w.Owner].Node;
            var region = incidence.TileIncidences[(int)node.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
            return w.WithTacticalAssignment(node, region, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned);
        }), true, true));
        if (capital > 0UL)
        {
            foreach (var owner in owners)
            {
                var site = sites[owner];
                foreach (var target in new[]
                {
                    new FoundationProductiveTarget(distributed ? farms[owner] : site.Node, FoundationProductiveActivity.Agriculture),
                    new FoundationProductiveTarget(site.Node, FoundationProductiveActivity.Forestry),
                    new FoundationProductiveTarget(site.Node, FoundationProductiveActivity.Mining),
                    new FoundationProductiveTarget(site.Node, FoundationProductiveActivity.Mining, site.Mineral)
                })
                {
                    opening = opening.FundProductiveConstruction(owner, target, capital, 1UL);
                    var id = Assert.Single(opening.ProductiveInfrastructure.Projects, p => !p.IsActivated).Id;
                    opening = opening.RecordProductiveConstructionWork(id, 1UL).ActivateCompletedProductiveConstruction(id);
                }
                opening = opening.FundConstruction(owner, site.Road, capital, 1UL);
                var project = Assert.Single(opening.Constructions.Projects, p => !p.IsActivated);
                opening = opening.WithConstructions(new FoundationConstructionRuntimeState(
                    opening.Constructions.Projects.Select(p => p.Id == project.Id ? p with { CompletedWorkMicro = p.RequiredWorkMicro } : p)))
                    .ActivateCompletedConstruction(project.Id);
            }
        }
        Assert.All(opening.Treasury.Accounts, a => Assert.Equal(BigInteger.Zero, a.CashScaled));
        var candidatePolicy = maturity ? FoundationInventoryDemandPolicy.CreateMaturingCandidate() : FoundationInventoryDemandPolicy.CreateCandidate();
        var projected = new FoundationInventoryDemandProjector(world, incidence, fine, signature, candidatePolicy).Project(opening);
        if (capital == 0UL) Assert.Empty(projected);
        else
        {
            Assert.Contains(projected, r => r.Commodity == items[0]);
            Assert.Contains(projected, r => r.Commodity == items[1]);
            Assert.Contains(projected, r => r.Commodity.Value >= 9U);
        }
        var hash = new CanonicalWorldStateHasher();
        var openingHash = hash.Compute(opening);
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        foreach (bool marginal in new[] { false, true })
        {
            string mode = marginal ? "marginal" : "control";
            var demand = FoundationIndependentCommodityDemand.CreatePrimitive(items);
            var market = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
                new FoundationCommodityCargoConversionPolicy("r238e6c3j", items.Select(c =>
                    new FoundationCommodityCargoConversion(c, 1_000_000UL))),
                owners.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
                useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true,
                useExperimentalLocalMarginalAllocation: marginal);
            var phase = new FoundationTemporalCollectiveTurnPhase(world, incidence,
                new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), market, fine, signature,
                persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
                enableExperimentalAutomaticBase: true, enableLocalPriceAllocation: true,
                enableDefaultAutomaticBase: true, enableExclusiveNodeLabor: true, minerals: minerals,
                inventoryDemandPolicy: candidatePolicy);
            var result = phase.Resolve(new TurnResolutionInput(opening, Array.Empty<ISimulationCommand>(), context), opening);
            var sale = Assert.Single(result.Events.OfType<FoundationTemporalSalesSettledEvent>());
            var timeline = Assert.Single(result.Events.OfType<FoundationPersistentWorkerTurnEvent>());
            var schedule = timeline.Slices.Select(s => new FoundationWorkerTemporalNodeSlice(s.Worker, s.Node, s.DurationMicro,
                s.Activity == PhysicalWorkerActivity.Producing ? s.DurationMicro : 0U, s.Activity, s.Occupation)).ToArray();
            var basal = FoundationPhysicalPresenceDemographicProjector.Project(opening, schedule, demand);
            var rows = sale.AuditedLocalEconomics!.Rows.Select(r => r.Commodity).ToArray();
            Assert.Equal(sale.ProducedGoodsMicro, rows.Aggregate(0UL, (sum, r) => checked(sum + r.ReceivedMicro)));
            Assert.Equal(sale.GrossSalesScaled, rows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.GrossSalesScaled));
            Assert.Equal(sale.GrossSalesScaled, sale.TotalCivilizationCreditsScaled + sale.PhysicalFreightScaled);
            Assert.Equal(hash.Compute(result.ResultingWorldState),
                hash.Compute(phase.ReplayPersistentJournal(opening, result.EventLog, context)));
            Assert.Equal(openingHash, hash.Compute(opening));
            int breadth = 0, mineralBreadth = 0;
            foreach (var item in items)
            {
                var selected = rows.Where(r => r.Commodity == item).ToArray();
                BigInteger b = basal.Demand.Where(r => r.Commodity == item).Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro);
                BigInteger installed = projected.Where(r => r.Commodity == item).Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro);
                BigInteger goods = selected.Aggregate(BigInteger.Zero, (sum, r) => sum + r.ProducedMicro);
                BigInteger gross = selected.Aggregate(BigInteger.Zero, (sum, r) => sum + r.GrossSalesScaled);
                Assert.Equal(b + installed, selected.Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro));
                if (goods > 0)
                {
                    breadth++;
                    if (item.Value >= 9U) mineralBreadth++;
                }
                string itemTag = distributed ? (maturity ? "R238E6D3_EVOLVING_ITEM" : "R238E6D3_FIXED_ITEM") :
                    maturity ? "R238E6D2_ITEM" : "R238E6C3J_ITEM";
                Console.WriteLine(FormattableString.Invariant($"{itemTag} capital={capital} labor={workersPerCivilization} mode={mode} item={item.Value} basal={b} installed={installed} goods={goods} gross={gross}"));
            }
            if (distributed)
            {
                var food = sale.FoodIntake!;
                Assert.NotNull(food);
                var foodItems = items.Where(item => item.Value is >= 3U and <= 8U).ToHashSet();
                var foodRows = sale.AuditedLocalEconomics!.Rows.Where(r => foodItems.Contains(r.Commodity.Commodity)).ToArray();
                BigInteger foodOutput = foodRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ProducedMicro);
                Assert.Equal(foodOutput, food.Aggregate(BigInteger.Zero, (sum, r) => sum + r.ConsumedMicro));
                Assert.Equal(foodRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ExportedMicro),
                    foodRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ImportedMicro));
                var perWorker = food.GroupBy(r => r.Worker).ToDictionary(g => g.Key,
                    g => g.Aggregate(BigInteger.Zero, (sum, r) => sum + r.ConsumedMicro));
                Assert.Equal(opening.Workers.Workers.Count, perWorker.Count);
                foreach (var owner in owners)
                foreach (bool farm in new[] { false, true })
                {
                    var node = farm ? farms[owner] : sites[owner].Node;
                    var people = opening.Workers.Workers.Where(w => w.Owner == owner && w.TacticalTileId == node).ToArray();
                    Assert.Equal(workersPerCivilization / 2, people.Length);
                    var local = foodRows.Where(r => r.Owner == owner && r.Node == node).ToArray();
                    BigInteger Sum(Func<FoundationLocalEconomicCommodityRow, ulong> value) =>
                        local.Aggregate(BigInteger.Zero, (sum, r) => sum + value(r.Commodity));
                    var consumption = people.Aggregate(BigInteger.Zero, (sum, w) => sum + perWorker[w.Id]);
                    Assert.Equal(Sum(r => r.ReceivedMicro), consumption);
                    string policyName = maturity ? "evolving" : "fixed";
                    string role = farm ? "farm" : "industrial";
                    Console.WriteLine(FormattableString.Invariant($"R238E6D3_NODE capital={capital} policy={policyName} mode={mode} owner={owner.Value} role={role} workers={people.Length} food_output={Sum(r => r.ProducedMicro)} food_import={Sum(r => r.ImportedMicro)} food_export={Sum(r => r.ExportedMicro)} food_received={consumption} zero_food={people.Count(w => perWorker[w.Id].IsZero)}"));
                }
            }
            string closeTag = distributed ? (maturity ? "R238E6D3_EVOLVING_CLOSE" : "R238E6D3_FIXED_CLOSE") :
                maturity ? "R238E6D2_CLOSE" : "R238E6C3J_CLOSE";
            Console.WriteLine(FormattableString.Invariant($"{closeTag} capital={capital} labor={workersPerCivilization} mode={mode} breadth={breadth} mineral_breadth={mineralBreadth} goods={sale.ProducedGoodsMicro} gross={sale.GrossSalesScaled} replay=true"));
        }
    }

    [Theory]
    [InlineData(10_000_000UL)]
    [InlineData(1_000_000_000_000_000UL)]
    [InlineData(1_000_000_000_000_000_000UL)]
    public void R238E6C1ActualInventoryMarketAcrossCapitalScales(ulong capital) =>
        AuditInventoryScale(capital, false);

    [Theory]
    [InlineData(2_000_000UL)]
    [InlineData(10_000_000UL)]
    [InlineData(20_000_000UL)]
    public void R238E6D1MaturityProjectionAndReplay(ulong capital) =>
        AuditInventoryScale(capital, true);


    [Fact]
    public void R238E6D2MaturityMatrixAudit()
    {
        var primitive = FoundationInventoryDemandPolicy.CreateCandidate();
        var candidate = FoundationInventoryDemandPolicy.CreateMaturingCandidate();
        Assert.Equal(primitive.Coefficients.ToArray(), candidate.Coefficients.ToArray());
        Assert.Equal(17, candidate.Transitions.Select(r => r.Source).Distinct().Count());
        Assert.Equal(92, candidate.Transitions.Count);
        Assert.All(candidate.Transitions, r => Assert.True(r.StartCapitalMoneyMicro >= 50_000_000UL));
        var reverse = new FoundationInventoryDemandPolicy(candidate.Coefficients.Reverse(), candidate.Transitions.Reverse());
        var denominator = candidate.IntegrationDenominator;
        foreach (var source in Enum.GetValues<FoundationInventoryDemandSource>())
        {
            var changes = candidate.Transitions.Where(r => r.Source == source).ToArray();
            ulong start = changes.Min(r => r.StartCapitalMoneyMicro);
            ulong end = changes.Max(r => r.EndCapitalMoneyMicro);
            var baseRates = primitive.Coefficients.Where(r => r.Source == source)
                .ToDictionary(r => r.Commodity, r => r.MicroGoodsPerWholeCapital);
            var advancedRates = baseRates.ToDictionary(r => r.Key, r => r.Value);
            foreach (var row in changes)
                advancedRates[row.Commodity] = row.AdvancedMicroGoodsPerWholeCapital;
            var initial = candidate.Integrate(source, start).ToDictionary(r => r.Commodity, r => r.Numerator);
            Assert.Equal(baseRates.Count, initial.Count);
            foreach (var pair in baseRates)
                Assert.Equal((BigInteger)pair.Value * start * denominator, initial[pair.Key]);
            var final = candidate.Integrate(source, end).ToDictionary(r => r.Commodity, r => r.Numerator);
            var next = candidate.Integrate(source, end + 1_000_000UL).ToDictionary(r => r.Commodity, r => r.Numerator);
            foreach (var pair in advancedRates)
                Assert.Equal((BigInteger)pair.Value * 1_000_000UL * denominator,
                    next.GetValueOrDefault(pair.Key) - final.GetValueOrDefault(pair.Key));
            var previous = new Dictionary<CommodityId, BigInteger>();
            foreach (ulong capital in new[] {0UL, 10_000_000UL, 100_000_000UL, 1_000_000_000UL,
                10_000_000_000UL, 100_000_000_000UL, 1_000_000_000_000UL,
                10_000_000_000_000UL, 100_000_000_000_000UL})
            {
                var rows = candidate.Integrate(source, capital).ToArray();
                Assert.Equal(rows, reverse.Integrate(source, capital).ToArray());
                var current = rows.ToDictionary(r => r.Commodity, r => r.Numerator);
                foreach (var pair in previous)
                    Assert.True(current.GetValueOrDefault(pair.Key) >= pair.Value);
                previous = current;
                BigInteger Demand(uint item) => current.GetValueOrDefault(new CommodityId(item)) / (denominator * 1_000_000UL);
                BigInteger all = current.Values.Aggregate(BigInteger.Zero, (sum, n) => sum + n) / (denominator * 1_000_000UL);
                BigInteger mineral = current.Where(r => r.Key.Value >= 9U).Aggregate(BigInteger.Zero, (sum, r) => sum + r.Value) / (denominator * 1_000_000UL);
                Console.WriteLine(FormattableString.Invariant($"R238E6D2_PROFILE source={(uint)source} capital={capital} links={rows.Length} wood={Demand(1U)} stone={Demand(2U)} iron={Demand(13U)} copper={Demand(11U)} lithium={Demand(18U)} uranium={Demand(20U)} mineral={mineral} total={all}"));
            }
            Console.WriteLine(FormattableString.Invariant($"R238E6D2_MATRIX source={(uint)source} start={start} end={end} transitions={changes.Length} primitive_links={baseRates.Count} advanced_links={advancedRates.Count} primitive_rate={baseRates.Values.Aggregate(0UL, (sum, v) => checked(sum + v))} advanced_rate={advancedRates.Values.Aggregate(0UL, (sum, v) => checked(sum + v))}"));
        }
        var ground = FoundationInventoryDemandSource.GroundLogistics;
        var road = candidate.Transitions.Where(r => r.Source == ground).ToArray();
        Assert.Equal(30_000UL, road.Single(r => r.Commodity.Value == 2U).AdvancedMicroGoodsPerWholeCapital);
        Assert.Equal(80_000UL, road.Single(r => r.Commodity.Value == 13U).AdvancedMicroGoodsPerWholeCapital);
        Assert.Equal(100_000_000_000UL, road.Single(r => r.Commodity.Value == 18U).StartCapitalMoneyMicro);
    }

    [Fact]
    public void R238E6D1IntegratedMarginalRatesAreMonotoneAndExact()
    {
        var basis = FoundationInventoryDemandPolicy.CreateCandidate();
        var stone = new CommodityId(2U);
        var copper = new CommodityId(11U);
        var source = FoundationInventoryDemandSource.GroundLogistics;
        var changes = new[]
        {
            new FoundationInventoryDemandTransition(source, stone, 5UL, 12UL, 0UL),
            new FoundationInventoryDemandTransition(source, copper, 3UL, 14UL, 30_000UL)
        };
        var policy = new FoundationInventoryDemandPolicy(basis.Coefficients, changes);
        var reverse = new FoundationInventoryDemandPolicy(basis.Coefficients.Reverse(), changes.Reverse());
        Assert.Equal(new BigInteger(154), policy.IntegrationDenominator);
        BigInteger N(FoundationInventoryDemandPolicy p, CommodityId item, ulong capital) =>
            p.Integrate(source, capital).SingleOrDefault(r => r.Commodity == item).Numerator;
        Assert.Equal(BigInteger.Zero, N(policy, stone, 0UL));
        Assert.Equal(500_000 * policy.IntegrationDenominator, N(policy, stone, 5UL));
        Assert.Equal(850_000 * policy.IntegrationDenominator, N(policy, stone, 12UL));
        Assert.Equal(N(policy, stone, 12UL), N(policy, stone, ulong.MaxValue));
        Assert.Equal(BigInteger.Zero, N(policy, copper, 3UL));
        Assert.Equal(165_000 * policy.IntegrationDenominator, N(policy, copper, 14UL));
        Assert.Equal((165_000 + 30_000) * policy.IntegrationDenominator, N(policy, copper, 15UL));
        // Nonintegral ramp values must survive until final market aggregation.
        Assert.Equal(100_000 * 6 * policy.IntegrationDenominator - 100_000 * 11,
            N(policy, stone, 6UL));
        foreach (var item in new[] { stone, copper })
        for (ulong c = 0; c < 30UL; c++)
        {
            Assert.True(N(policy, item, c + 1) >= N(policy, item, c));
            Assert.Equal(N(policy, item, c), N(reverse, item, c));
        }
        Assert.Throws<ArgumentException>(() => new FoundationInventoryDemandPolicy(basis.Coefficients,
            changes.Append(changes[0])));
        Assert.Throws<ArgumentException>(() => new FoundationInventoryDemandPolicy(basis.Coefficients,
            new[] { changes[0] with { EndCapitalMoneyMicro = 5UL } }));
        Assert.Throws<ArgumentException>(() => new FoundationInventoryDemandPolicy(basis.Coefficients,
            new[] { changes[0] with { Commodity = new CommodityId(3U) } }));
        Assert.Throws<ArgumentException>(() => new FoundationInventoryDemandPolicy(basis.Coefficients,
            new[] { changes[0] with { Source = FoundationInventoryDemandSource.Stone } }));
        foreach (var group in basis.Coefficients.GroupBy(r => r.Source))
        {
            Assert.Equal(BigInteger.One, basis.IntegrationDenominator);
            Assert.Equal(group.Select(r => (r.Commodity, Numerator: (BigInteger)r.MicroGoodsPerWholeCapital * 123UL)).ToArray(),
                basis.Integrate(group.Key, 123UL).ToArray());
        }
    }

    private void AuditInventoryScale(ulong capital, bool maturity)
    {
        const FoundationMineralId mineral = FoundationMineralId.Iron;
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var world = demo.Session.GeneratedWorld;
        var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, world, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, checked(5UL * capital))))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(FoundationTechnicalProductionCatalog.ProductiveReferences());
        var minerals = new FoundationMineralProductionPolicy(world, incidence, fine, opening.WorldBinding!, 1_000_000UL);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c + 2U));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(new CommodityId(1U), new CommodityId(2U), 1_000_000UL, 1_000_000UL));
        var items = Enumerable.Range(1, 20).Select(i => new CommodityId((uint)i)).ToArray();
        var demand = FoundationIndependentCommodityDemand.CreatePrimitive(items);
        var market = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r238e5a", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true);
        var commodity = FoundationMineralCommodityCatalog.CommodityFor(mineral);
        PhysicalTacticalTileId Node(StrategicCellId id) => new(incidence.Refinement.FineParameters, id);
        var locations = (from edge in incidence.FineTopology.Edges
            from id in edge.IncidentCellIds
            let other = edge.IncidentCellIds.Single(x => x != id)
            where fine.SurfaceAtIndex((int)other.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CrossingAtIndices((int)id.Value - 1, (int)other.Value - 1) == FoundationFineTransportCrossingKind.Ground &&
                minerals.ResolvePrimitive(Node(id), mineral).WholeTurnOutput > 0UL
            orderby id.Value, other.Value
            select (Producer: Node(id), Buyer: Node(other))).First();
        var worker = opening.Workers.Workers.First();
        var owner = worker.Owner;
        var foreign = opening.Civilizations.Civilizations.Single(c => c != owner);
        StrategicCellId Region(PhysicalTacticalTileId node) =>
            incidence.TileIncidences[(int)node.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
        {
            var node = w.Owner == owner ? locations.Producer : locations.Buyer;
            return w.WithTacticalAssignment(node, Region(node), PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned);
        }), true, true));
        foreach (var other in opening.Workers.Workers.Where(w => w.Id != worker.Id))
            opening = opening.SetWorkerBaseActivity(other.Owner, other.Id,
                new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining));
        opening = opening.SetWorkerBaseActivity(owner, worker.Id,
            new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual,
                PhysicalWorkerOccupation.Mining, mineral: mineral));
        var baseline = FoundationInventoryDemandPolicy.CreateCandidate();
        // Test-only curves, not the approved advanced matrix. Distinct
        // widths exercise exact aggregation across source denominators.
        var candidate = maturity ? new FoundationInventoryDemandPolicy(baseline.Coefficients,
            new[]
            {
                new FoundationInventoryDemandTransition(FoundationInventoryDemandSource.Forestry, new CommodityId(2U), 5_000_000UL, 15_000_000UL, 20_000UL),
                new FoundationInventoryDemandTransition(FoundationInventoryDemandSource.GroundLogistics, new CommodityId(2U), 5_000_000UL, 15_000_000UL, 20_000UL),
                new FoundationInventoryDemandTransition(FoundationInventoryDemandSource.GroundLogistics, new CommodityId(13U), 5_000_000UL, 15_000_000UL, 100_000UL),
                new FoundationInventoryDemandTransition(FoundationInventoryDemandSource.GroundLogistics, new CommodityId(11U), 3_000_000UL, 17_000_000UL, 30_000UL),
                new FoundationInventoryDemandTransition(FoundationInventoryDemandSource.PortLogistics, new CommodityId(1U), 5_000_000UL, 15_000_000UL, 10_000UL)
            }) : baseline;
        FoundationTemporalCollectiveTurnPhase Phase(FoundationInventoryDemandPolicy? inventory) =>
            new(world, incidence, new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), market, fine, signature,
                persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
                enableExperimentalAutomaticBase: true, enableLocalPriceAllocation: true,
                enableDefaultAutomaticBase: true, enableExclusiveNodeLabor: true, minerals: minerals,
                inventoryDemandPolicy: inventory);
        var off = Phase(null);
        var on = Phase(candidate);
        var hash = new CanonicalWorldStateHasher();
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var projector = new FoundationInventoryDemandProjector(world, incidence, fine, signature, candidate);
        TurnResolutionResult Close(FoundationTemporalCollectiveTurnPhase phase, WorldState state) =>
            phase.Resolve(new TurnResolutionInput(state, Array.Empty<ISimulationCommand>(), context), state);
        FoundationTemporalSalesSettledEvent Sale(TurnResolutionResult result) =>
            Assert.Single(result.Events.OfType<FoundationTemporalSalesSettledEvent>());
        var occupied = opening.Workers.Workers.Select(w => w.TacticalTileId!.Value.FineStrategicCellId).ToHashSet();
        var ground = incidence.FineTopology.Edges.First(edge =>
            edge.IncidentCellIds.All(id => !occupied.Contains(id)) &&
            fine.CrossingAtIndices((int)edge.IncidentCellIds[0].Value - 1,
                (int)edge.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground);
        var port = incidence.FineTopology.Edges.First(edge =>
            edge.IncidentCellIds.All(id => !occupied.Contains(id) && !ground.IncidentCellIds.Contains(id)) &&
            fine.CrossingAtIndices((int)edge.IncidentCellIds[0].Value - 1,
                (int)edge.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Port);
        var a = Node(ground.IncidentCellIds[0]);
        var b = Node(ground.IncidentCellIds[1]);
        var land = port.IncidentCellIds.Select(Node).Single(n => fine.SurfaceAt(n) == FoundationFineSurfaceKind.Land);
        var water = port.IncidentCellIds.Select(Node).Single(n => n != land);
        var target = new FoundationProductiveTarget(locations.Producer, FoundationProductiveActivity.Forestry);
        Assert.Empty(projector.Project(opening));
        var active = opening.FundProductiveConstruction(owner, target, capital, 1UL)
            .RecordProductiveConstructionWork(1UL, 1UL).ActivateCompletedProductiveConstruction(1UL);
        WorldState Commission(WorldState state, PhysicalTacticalEdgeId edge)
        {
            var pending = state.FundConstruction(owner, edge, capital, 1UL);
            Assert.Equal(projector.Project(state).ToArray(), projector.Project(pending).ToArray());
            var project = Assert.Single(pending.Constructions.Projects, p => !p.IsActivated);
            var complete = pending.WithConstructions(new FoundationConstructionRuntimeState(
                pending.Constructions.Projects.Select(p => p.Id == project.Id ? p with { CompletedWorkMicro = p.RequiredWorkMicro } : p)));
            Assert.Equal(projector.Project(state).ToArray(), projector.Project(complete).ToArray());
            return complete.ActivateCompletedConstruction(project.Id);
        }
        var road = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, ground.Id);
        var pier = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, port.Id);
        var installed = Commission(Commission(active, road), pier);
        var openingHash = hash.Compute(installed);
        var expected = projector.Project(installed);
        Assert.Contains(expected, r => r.Node == a && r.Owner == owner);
        Assert.Contains(expected, r => r.Node == b && r.Owner == owner);
        Assert.Contains(expected, r => r.Node == land && r.Owner == owner);
        Assert.DoesNotContain(expected, r => r.Node == water);
        if (maturity)
        {
            // Primitive, midpoint and advanced closed-form witnesses.
            ulong NodeDemand(PhysicalTacticalTileId node, uint item) =>
                expected.SingleOrDefault(r => r.Owner == owner && r.Node == node && r.Commodity.Value == item)?.DemandMicro ?? 0UL;
            ulong roadStone = capital switch
            {
                2_000_000UL => 100_000UL,
                10_000_000UL => 450_000UL,
                20_000_000UL => 600_000UL,
                _ => throw new InvalidOperationException("Unexpected test capital.")
            };
            ulong forestryStone = capital switch
            {
                2_000_000UL => 100_000UL,
                10_000_000UL => 462_500UL,
                20_000_000UL => 700_000UL,
                _ => throw new InvalidOperationException("Unexpected test capital.")
            };
            ulong portWood = capital switch
            {
                2_000_000UL => 100_000UL,
                10_000_000UL => 450_000UL,
                20_000_000UL => 600_000UL,
                _ => throw new InvalidOperationException("Unexpected test capital.")
            };
            Assert.Equal(roadStone, NodeDemand(a, 2U));
            Assert.Equal(roadStone, NodeDemand(b, 2U));
            Assert.Equal(forestryStone, NodeDemand(locations.Producer, 2U));
            Assert.Equal(portWood, NodeDemand(land, 1U));
            // Directly commission a second project at the same target:
            // splitting capital into projects cannot restart its curve.
            if (capital == 10_000_000UL)
            {
                var split = opening.FundProductiveConstruction(owner, target, capital / 2UL, 1UL)
                    .RecordProductiveConstructionWork(1UL, 1UL).ActivateCompletedProductiveConstruction(1UL)
                    .FundProductiveConstruction(owner, target, capital / 2UL, 1UL)
                    .RecordProductiveConstructionWork(2UL, 1UL).ActivateCompletedProductiveConstruction(2UL);
                Assert.Equal(projector.Project(active).ToArray(), projector.Project(split).ToArray());
            }
            Console.WriteLine(FormattableString.Invariant($"R238E6D1_MATURITY capital={capital} road_stone={roadStone} forestry_stone={forestryStone} port_wood={portWood} road_copper={NodeDemand(a, 11U)}"));
        }
        var control = Close(off, installed);
        var result = Close(on, installed);
        var basal = Sale(control);
        var integrated = Sale(result);
        var oldRows = basal.AuditedLocalEconomics!;
        var rows = integrated.AuditedLocalEconomics!;
        foreach (var row in expected)
        {
            ulong original = oldRows.Read(row.Owner, row.Node)?.Single(r => r.Commodity == row.Commodity).DemandMicro ?? 0UL;
            Assert.Equal(checked(original + row.DemandMicro),
                rows.Read(row.Owner, row.Node)!.Single(r => r.Commodity == row.Commodity).DemandMicro);
        }
        foreach (var node in new[] { a, b, land })
        {
            Assert.Null(oldRows.Read(owner, node));
            Assert.NotNull(rows.Read(owner, node));
        }
        Assert.Null(rows.Read(owner, water));
        Assert.Equal(basal.ProducedGoodsMicro, integrated.ProducedGoodsMicro);
        Assert.Equal(basal.FoodIntake!.ToArray(), integrated.FoodIntake!.ToArray());
        Assert.Equal(integrated.GrossSalesScaled, integrated.TotalCivilizationCreditsScaled + integrated.PhysicalFreightScaled);
        Assert.Equal(integrated.ProducedGoodsMicro, rows.Rows.Aggregate(0UL, (sum, r) => checked(sum + r.Commodity.ReceivedMicro)));
        Assert.Equal(hash.Compute(result.ResultingWorldState),
            hash.Compute(on.ReplayPersistentJournal(installed, result.EventLog, context)));
        Assert.Equal(openingHash, hash.Compute(installed));
        foreach (var item in items)
        {
            var oldItem = oldRows.Rows.Where(r => r.Commodity.Commodity == item).Select(r => r.Commodity).ToArray();
            var newItem = rows.Rows.Where(r => r.Commodity.Commodity == item).Select(r => r.Commodity).ToArray();
            ulong Sum(IEnumerable<FoundationLocalEconomicCommodityRow> data, Func<FoundationLocalEconomicCommodityRow, ulong> value) =>
                data.Aggregate(0UL, (total, r) => checked(total + value(r)));
            ulong basalDemand = Sum(oldItem, r => r.DemandMicro);
            ulong extraDemand = expected.Where(r => r.Commodity == item).Aggregate(0UL, (total, r) => checked(total + r.DemandMicro));
            ulong produced = Sum(newItem, r => r.ProducedMicro);
            Assert.Equal(checked(basalDemand + extraDemand), Sum(newItem, r => r.DemandMicro));
            Assert.Equal(Sum(oldItem, r => r.ProducedMicro), produced);
            Assert.Equal(produced, Sum(newItem, r => r.ReceivedMicro));
            var oldGross = oldItem.Aggregate(BigInteger.Zero, (sum, r) => sum + r.GrossSalesScaled);
            var newGross = newItem.Aggregate(BigInteger.Zero, (sum, r) => sum + r.GrossSalesScaled);
            ulong oldPrice = oldItem.Select(r => r.LocalPriceMicro ?? 0UL).DefaultIfEmpty(0UL).Max();
            ulong newPrice = newItem.Select(r => r.LocalPriceMicro ?? 0UL).DefaultIfEmpty(0UL).Max();
            string tag = maturity ? "R238E6D1_ITEM" : "R238E6C1_ITEM";
            Console.WriteLine(FormattableString.Invariant($"{tag} capital={capital} item={item.Value} basal={basalDemand} installed={extraDemand} output={produced} old_max_price={oldPrice} new_max_price={newPrice} old_gross={oldGross} new_gross={newGross}"));
        }
        string closeTag = maturity ? "R238E6D1_CLOSE" : "R238E6C1_CLOSE";
        Console.WriteLine(FormattableString.Invariant($"{closeTag} capital={capital} rows={expected.Count} goods={integrated.ProducedGoodsMicro} old_gross={basal.GrossSalesScaled} new_gross={integrated.GrossSalesScaled} replay=true"));
    }

    [Theory]
    [InlineData(10_000_000UL)]
    [InlineData(1_000_000_000UL)]
    [InlineData(1_000_000_000_000UL)]
    public void R238E6C2ReciprocalProductiveCapitalRevenueAttribution(ulong capital) =>
        AuditReciprocalProductiveCapital(capital, false);

    [Theory]
    [InlineData(10_000_000UL)]
    [InlineData(1_000_000_000UL)]
    [InlineData(1_000_000_000_000UL)]
    public void R238E6C3AMineralReciprocalRevenueAttribution(ulong capital) =>
        AuditReciprocalProductiveCapital(capital, true);

    [Fact]
    public void R238E6C3AInventoryMatrixAudit()
    {
        var policy = FoundationInventoryDemandPolicy.CreateCandidate();
        var profiles = Enum.GetValues<FoundationInventoryDemandSource>();
        uint Output(FoundationInventoryDemandSource source) => source switch
        {
            FoundationInventoryDemandSource.Agriculture => 3U, // shared crop pool
            FoundationInventoryDemandSource.Forestry => 1U,
            FoundationInventoryDemandSource.Stone => 2U,
            FoundationInventoryDemandSource.GroundLogistics or FoundationInventoryDemandSource.PortLogistics => 0U,
            _ => (uint)source + 5U
        };
        var productive = profiles.Where(s => Output(s) != 0U).ToArray();
        var arcs = policy.Coefficients.Where(r => Output(r.Source) != 0U)
            .Select(r => (From: Output(r.Source), To: r.Commodity.Value)).ToHashSet();
        Assert.Equal(17, profiles.Length);
        Assert.Equal(15, productive.Length);
        Assert.All(policy.Coefficients, r => Assert.True(r.Commodity.Value <= 2U || r.Commodity.Value >= 9U));
        Assert.DoesNotContain(arcs, a => a.From == a.To);
        int pairs = arcs.Count(a => a.From < a.To && arcs.Contains((a.To, a.From)));
        int triangles = (from a in arcs
                         from b in arcs
                         where a.To == b.From && a.From < a.To && a.From < b.To && a.To != b.To &&
                             arcs.Contains((b.To, a.From))
                         select (a.From, a.To, b.To)).Distinct().Count();
        Assert.True(pairs > 0 && triangles > 0);
        foreach (var source in profiles)
        {
            var entries = policy.Coefficients.Where(r => r.Source == source).ToArray();
            ulong total = entries.Aggregate(0UL, (sum, r) => checked(sum + r.MicroGoodsPerWholeCapital));
            // Pure diagnostics. K is the technical reference, not a demand parameter.
            ulong reference = Output(source) == 0U ? 0UL :
                FoundationTechnicalProductionCatalog.For(new CommodityId(Output(source))).ReferenceCapitalMoneyMicro;
            BigInteger atReference = (BigInteger)reference * total / 1_000_000UL;
            Console.WriteLine(FormattableString.Invariant($"R238E6C3A_SOURCE source={(uint)source} links={entries.Length} rate={total} max_rate={entries.Max(r => r.MicroGoodsPerWholeCapital)} technical_k={reference} demand_at_k={atReference}"));
        }
        Console.WriteLine(FormattableString.Invariant($"R238E6C3A_GRAPH sources={profiles.Length} links={policy.Coefficients.Count} reciprocal_pairs={pairs} directed_triangles={triangles}"));
    }

    [Theory]
    [InlineData(10_000_000UL, false)]
    [InlineData(1_000_000_000UL, false)]
    [InlineData(1_000_000_000_000UL, false)]
    [InlineData(10_000_000UL, true)]
    [InlineData(1_000_000_000UL, true)]
    [InlineData(1_000_000_000_000UL, true)]
    public void R238E6C3BInventoryIntensitySensitivity(ulong capital, bool mineralPair) =>
        AuditReciprocalProductiveCapital(capital, mineralPair, calibrationSweep: true);

    private void AuditReciprocalProductiveCapital(ulong capital, bool mineralPair, bool calibrationSweep = false)
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var world = demo.Session.GeneratedWorld;
        var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, world, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, checked(5UL * capital))))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(FoundationTechnicalProductionCatalog.ProductiveReferences());
        var minerals = new FoundationMineralProductionPolicy(world, incidence, fine, opening.WorldBinding!, 1_000_000UL);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c + 2U));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(new CommodityId(1U), new CommodityId(2U), 1_000_000UL, 1_000_000UL));
        var items = Enumerable.Range(1, 20).Select(i => new CommodityId((uint)i)).ToArray();
        var demand = FoundationIndependentCommodityDemand.CreatePrimitive(items);
        var market = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r238e5a", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true);
        PhysicalTacticalTileId Node(StrategicCellId id) => new(incidence.Refinement.FineParameters, id);
        bool FirstPotential(PhysicalTacticalTileId node) => mineralPair
            ? minerals.ResolvePrimitive(node, FoundationMineralId.Iron).WholeTurnOutput > 0UL
            : agriculture.LimitForestryByClimate(node, 1_000_000UL) > 0UL;
        bool SecondPotential(PhysicalTacticalTileId node) => mineralPair
            ? minerals.ResolvePrimitive(node, FoundationMineralId.Copper).WholeTurnOutput > 0UL
            : agriculture.LimitStoneByRelief(node, 1_000_000UL) > 0UL;
        var locations = (from edge in incidence.FineTopology.Edges
            from id in edge.IncidentCellIds
            let other = edge.IncidentCellIds.Single(x => x != id)
            where fine.SurfaceAtIndex((int)other.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CrossingAtIndices((int)id.Value - 1, (int)other.Value - 1) == FoundationFineTransportCrossingKind.Ground &&
                FirstPotential(Node(id)) && SecondPotential(Node(other))
            orderby id.Value, other.Value
            select (Producer: Node(id), Buyer: Node(other))).FirstOrDefault();
        if (locations == default)
        {
            // Mineral deposits need not be adjacent. Retain exact geography;
            // the real market decides whether cross-node shipping pays.
            var land = incidence.FineTopology.Cells.Select(c => Node(c.Id))
                .Where(n => fine.SurfaceAt(n) == FoundationFineSurfaceKind.Land).ToArray();
            locations = (from a in land.Where(FirstPotential)
                         from b in land.Where(SecondPotential)
                         where a != b
                         select (Producer: a, Buyer: b)).First();
        }
        var worker = opening.Workers.Workers.First();
        var owner = worker.Owner;
        var foreign = opening.Civilizations.Civilizations.Single(c => c != owner);
        StrategicCellId Region(PhysicalTacticalTileId node) =>
            incidence.TileIncidences[(int)node.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
        {
            var node = w.Owner == owner ? locations.Producer : locations.Buyer;
            return w.WithTacticalAssignment(node, Region(node), PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned);
        }), true, true));
        foreach (var person in opening.Workers.Workers)
            opening = opening.SetWorkerBaseActivity(person.Owner, person.Id,
                new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual,
                    mineralPair || person.Owner != owner ? PhysicalWorkerOccupation.Mining : PhysicalWorkerOccupation.Forestry,
                    mineral: mineralPair ? (person.Owner == owner ? FoundationMineralId.Iron : FoundationMineralId.Copper) : null));
        var candidate = FoundationInventoryDemandPolicy.CreateCandidate();
        FoundationTemporalCollectiveTurnPhase Phase(FoundationInventoryDemandPolicy? inventory) =>
            new(world, incidence, new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), market, fine, signature,
                persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
                enableExperimentalAutomaticBase: true, enableLocalPriceAllocation: true,
                enableDefaultAutomaticBase: true, enableExclusiveNodeLabor: true, minerals: minerals,
                inventoryDemandPolicy: inventory);
        var off = Phase(null);
        var on = Phase(candidate);
        var hash = new CanonicalWorldStateHasher();
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var projector = new FoundationInventoryDemandProjector(world, incidence, fine, signature, candidate);
        TurnResolutionResult Close(FoundationTemporalCollectiveTurnPhase phase, WorldState state) =>
            phase.Resolve(new TurnResolutionInput(state, Array.Empty<ISimulationCommand>(), context), state);
        FoundationTemporalSalesSettledEvent Sale(TurnResolutionResult result) =>
            Assert.Single(result.Events.OfType<FoundationTemporalSalesSettledEvent>());
        var wood = new CommodityId(mineralPair ? 13U : 1U);
        var stone = new CommodityId(mineralPair ? 11U : 2U);
        var woodTarget = mineralPair
            ? new FoundationProductiveTarget(locations.Producer, FoundationProductiveActivity.Mining, FoundationMineralId.Iron)
            : new FoundationProductiveTarget(locations.Producer, FoundationProductiveActivity.Forestry);
        var stoneTarget = mineralPair
            ? new FoundationProductiveTarget(locations.Buyer, FoundationProductiveActivity.Mining, FoundationMineralId.Copper)
            : new FoundationProductiveTarget(locations.Buyer, FoundationProductiveActivity.Mining);
        var firstSource = FoundationInventoryDemandProjector.Source(woodTarget);
        var secondSource = FoundationInventoryDemandProjector.Source(stoneTarget);
        Assert.Contains(candidate.Coefficients, r => r.Source == firstSource && r.Commodity == stone);
        Assert.Contains(candidate.Coefficients, r => r.Source == secondSource && r.Commodity == wood);
        Assert.DoesNotContain(candidate.Coefficients, r =>
            (r.Source == firstSource && r.Commodity == wood) ||
            (r.Source == secondSource && r.Commodity == stone));

        WorldState Install(WorldState state, CivilizationId investor, FoundationProductiveTarget target)
        {
            var funded = state.FundProductiveConstruction(investor, target, capital, 1UL);
            var id = Assert.Single(funded.ProductiveInfrastructure.Projects, p => !p.IsActivated).Id;
            return funded.RecordProductiveConstructionWork(id, 1UL).ActivateCompletedProductiveConstruction(id);
        }
        var openings = new[] {
            (Mode: "none", State: opening),
            (Mode: "wood", State: Install(opening, owner, woodTarget)),
            (Mode: "stone", State: Install(opening, foreign, stoneTarget)),
            (Mode: "both", State: Install(Install(opening, owner, woodTarget), foreign, stoneTarget))
        };
        if (calibrationSweep)
        {
            // Controlled alternatives, not gameplay progression or a new
            // production K. The signed opening and worker calendar are held fixed.
            var state = openings.Single(s => s.Mode == "both").State;
            var originalHash = hash.Compute(state);
            var control = Close(off, state);
            var controlSale = Sale(control);
            var baseRows = controlSale.AuditedLocalEconomics!;
            var referenceProjection = projector.Project(state);
            BigInteger denominator = GlobalArenaMoneyScale.FromMoneyMicro(capital);
            BigInteger Credit(FoundationTemporalSalesSettledEvent sale, CivilizationId civ) =>
                sale.Credits.Single(c => c.Civilization == civ).CashCreditScaled;
            var firstControl = Credit(controlSale, owner);
            var secondControl = Credit(controlSale, foreign);
            foreach (int percent in new[] { 50, 100, 200 })
            {
                var alternative = new FoundationInventoryDemandPolicy(candidate.Coefficients.Select(r =>
                    r with { MicroGoodsPerWholeCapital = checked(r.MicroGoodsPerWholeCapital * (ulong)percent / 100UL) }));
                var projection = new FoundationInventoryDemandProjector(world, incidence, fine, signature, alternative).Project(state);
                Assert.Equal(referenceProjection.Count, projection.Count);
                foreach (var row in referenceProjection)
                {
                    var current = Assert.Single(projection, r => r.Owner == row.Owner && r.Node == row.Node && r.Commodity == row.Commodity);
                    Assert.Equal(checked(row.DemandMicro * (ulong)percent / 100UL), current.DemandMicro);
                }
                var phase = Phase(alternative);
                var result = Close(phase, state);
                var sale = Sale(result);
                var rows = sale.AuditedLocalEconomics!;
                foreach (var row in projection)
                {
                    var basal = baseRows.Read(row.Owner, row.Node)!.Single(r => r.Commodity == row.Commodity);
                    var actual = rows.Read(row.Owner, row.Node)!.Single(r => r.Commodity == row.Commodity);
                    Assert.Equal(checked(basal.DemandMicro + row.DemandMicro), actual.DemandMicro);
                }
                Assert.Equal(controlSale.ProducedGoodsMicro, sale.ProducedGoodsMicro);
                Assert.Equal(controlSale.FoodIntake!.ToArray(), sale.FoodIntake!.ToArray());
                Assert.Equal(sale.ProducedGoodsMicro, rows.Rows.Aggregate(0UL, (sum, r) => checked(sum + r.Commodity.ReceivedMicro)));
                Assert.Equal(sale.GrossSalesScaled, sale.TotalCivilizationCreditsScaled + sale.PhysicalFreightScaled);
                Assert.Equal(hash.Compute(result.ResultingWorldState), hash.Compute(phase.ReplayPersistentJournal(state, result.EventLog, context)));
                Assert.Equal(originalHash, hash.Compute(state));
                ulong total = projection.Aggregate(0UL, (sum, r) => checked(sum + r.DemandMicro));
                var first = Credit(sale, owner);
                var second = Credit(sale, foreign);
                string pair = mineralPair ? "iron-copper" : "wood-stone";
                Console.WriteLine(FormattableString.Invariant($"R238E6C3B_SWEEP pair={pair} capital={capital} percent={percent} demand={total} goods={sale.ProducedGoodsMicro} first_off={firstControl} first_on={first} second_off={secondControl} second_on={second} first_bps={(first - firstControl) * 10_000 / denominator} second_bps={(second - secondControl) * 10_000 / denominator} replay=true"));
            }
            return;
        }
        var creditByMode = new Dictionary<string, (BigInteger Wood, BigInteger Stone)>();
        var technicalByMode = new Dictionary<string, (BigInteger Wood, BigInteger Stone)>();
        foreach (var scenario in openings)
        {
            var priorHash = hash.Compute(scenario.State);
            var extra = projector.Project(scenario.State);
            var control = Close(off, scenario.State);
            var treatment = Close(on, scenario.State);
            var oldSale = Sale(control);
            var newSale = Sale(treatment);
            var oldRows = oldSale.AuditedLocalEconomics!;
            var newRows = newSale.AuditedLocalEconomics!;
            var oldWood = oldRows.Read(owner, locations.Producer)!.Single(r => r.Commodity == wood);
            var oldStone = oldRows.Read(foreign, locations.Buyer)!.Single(r => r.Commodity == stone);
            var newWood = newRows.Read(owner, locations.Producer)!.Single(r => r.Commodity == wood);
            var newStone = newRows.Read(foreign, locations.Buyer)!.Single(r => r.Commodity == stone);
            Assert.True(oldWood.ProducedMicro > 0UL);
            Assert.True(oldStone.ProducedMicro > 0UL);
            Assert.Equal(oldWood.ProducedMicro, newWood.ProducedMicro);
            Assert.Equal(oldStone.ProducedMicro, newStone.ProducedMicro);
            Assert.Equal(oldSale.ProducedGoodsMicro, newSale.ProducedGoodsMicro);
            Assert.Equal(oldSale.FoodIntake!.ToArray(), newSale.FoodIntake!.ToArray());
            foreach (var demandRow in extra)
            {
                var previous = oldRows.Read(demandRow.Owner, demandRow.Node)!.Single(r => r.Commodity == demandRow.Commodity);
                var current = newRows.Read(demandRow.Owner, demandRow.Node)!.Single(r => r.Commodity == demandRow.Commodity);
                Assert.Equal(checked(previous.DemandMicro + demandRow.DemandMicro), current.DemandMicro);
            }
            Assert.Equal(newSale.GrossSalesScaled, newSale.TotalCivilizationCreditsScaled + newSale.PhysicalFreightScaled);
            Assert.Equal(newSale.ProducedGoodsMicro, newRows.Rows.Aggregate(0UL, (sum, r) => checked(sum + r.Commodity.ReceivedMicro)));
            Assert.Equal(hash.Compute(treatment.ResultingWorldState),
                hash.Compute(on.ReplayPersistentJournal(scenario.State, treatment.EventLog, context)));
            Assert.Equal(priorHash, hash.Compute(scenario.State));
            if (scenario.Mode == "none")
                Assert.Equal(hash.Compute(control.ResultingWorldState), hash.Compute(treatment.ResultingWorldState));
            BigInteger Credit(FoundationTemporalSalesSettledEvent sale, CivilizationId civ) =>
                sale.Credits.Single(c => c.Civilization == civ).CashCreditScaled;
            var oldW = Credit(oldSale, owner);
            var oldS = Credit(oldSale, foreign);
            var newW = Credit(newSale, owner);
            var newS = Credit(newSale, foreign);
            creditByMode.Add(scenario.Mode, (newW - oldW, newS - oldS));
            technicalByMode.Add(scenario.Mode, (oldW, oldS));
            var investment = GlobalArenaMoneyScale.FromMoneyMicro(capital);
            var woodBps = (newW - oldW) * 10_000 / investment;
            var stoneBps = (newS - oldS) * 10_000 / investment;
            if (mineralPair)
                Console.WriteLine(FormattableString.Invariant($"R238E6C3A_MINERAL capital={capital} mode={scenario.Mode} iron_output={newWood.ProducedMicro} copper_output={newStone.ProducedMicro} iron_off={oldW} iron_on={newW} copper_off={oldS} copper_on={newS} iron_bps={woodBps} copper_bps={stoneBps}"));
            else
                Console.WriteLine(FormattableString.Invariant($"R238E6C2_CASE capital={capital} mode={scenario.Mode} wood_output={newWood.ProducedMicro} stone_output={newStone.ProducedMicro} wood_off={oldW} wood_on={newW} stone_off={oldS} stone_on={newS} wood_induced_bps={woodBps} stone_induced_bps={stoneBps}"));
        }
        var both = creditByMode["both"];
        var onlyWood = creditByMode["wood"];
        var onlyStone = creditByMode["stone"];
        var noCapital = technicalByMode["none"];
        var technicalBoth = technicalByMode["both"];
        Assert.Equal((BigInteger.Zero, BigInteger.Zero), creditByMode["none"]);
        if (mineralPair)
            Console.WriteLine(FormattableString.Invariant($"R238E6C3A_INTERACTION capital={capital} iron={both.Wood - onlyWood.Wood - onlyStone.Wood} copper={both.Stone - onlyWood.Stone - onlyStone.Stone} replay=true"));
        else
            Console.WriteLine(FormattableString.Invariant($"R238E6C2_INTERACTION capital={capital} wood_induced_interaction={both.Wood - onlyWood.Wood - onlyStone.Wood} stone_induced_interaction={both.Stone - onlyWood.Stone - onlyStone.Stone} wood_technical_delta={technicalBoth.Wood - noCapital.Wood} stone_technical_delta={technicalBoth.Stone - noCapital.Stone} replay=true"));
    }

    [Theory]
    [InlineData(10_000_000UL)]
    [InlineData(1_000_000_000_000_000UL)]
    [InlineData(1_000_000_000_000_000_000UL)]
    public void R238E6AInstalledInventoryProjectsAtItsOwnNodesWithoutWorkers(ulong capital)
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var world = demo.Session.GeneratedWorld;
        var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, world, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, checked(4UL * capital))))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(FoundationTechnicalProductionCatalog.ProductiveReferences());
        var policy = FoundationInventoryDemandPolicy.CreateCandidate();
        var projector = new FoundationInventoryDemandProjector(world, incidence, fine, signature, policy);
        var owner = opening.Civilizations.Civilizations.First();
        var occupied = opening.Workers.Workers.Select(w => w.TacticalTileId!.Value.FineStrategicCellId).ToHashSet();
        PhysicalTacticalTileId Node(StrategicCellId id) => new(incidence.Refinement.FineParameters, id);
        var ground = incidence.FineTopology.Edges.First(e =>
            e.IncidentCellIds.All(id => !occupied.Contains(id) && fine.SurfaceAt(Node(id)) == FoundationFineSurfaceKind.Land));
        var port = incidence.FineTopology.Edges.First(e =>
            e.IncidentCellIds.All(id => !occupied.Contains(id) && !ground.IncidentCellIds.Contains(id)) &&
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1, (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Port);
        var a = Node(ground.IncidentCellIds[0]);
        var b = Node(ground.IncidentCellIds[1]);
        var coast = port.IncidentCellIds.Select(Node).Single(n => fine.SurfaceAt(n) == FoundationFineSurfaceKind.Land);
        var water = port.IncidentCellIds.Select(Node).Single(n => n != coast);
        var target = new FoundationProductiveTarget(a, FoundationProductiveActivity.Agriculture);
        var hash = new CanonicalWorldStateHasher();
        var before = hash.Compute(opening);
        Assert.Empty(projector.Project(opening));
        var funded = opening.FundProductiveConstruction(owner, target, capital, 2UL);
        var incomplete = funded.RecordProductiveConstructionWork(1UL, 1UL);
        var complete = incomplete.RecordProductiveConstructionWork(1UL, 1UL);
        Assert.Empty(projector.Project(funded));
        Assert.Empty(projector.Project(incomplete));
        Assert.Empty(projector.Project(complete));
        var active = complete.ActivateCompletedProductiveConstruction(1UL);
        var rows = projector.Project(active);
        ulong Amount(ulong rate, uint halves = 2U) => checked((ulong)((BigInteger)capital * rate * halves / 2_000_000UL));
        Assert.Equal(5, rows.Count);
        Assert.All(rows, r => { Assert.Equal(a, r.Node); Assert.Equal(owner, r.Owner); });
        Assert.Equal(Amount(100_000UL), Assert.Single(rows, r => r.Commodity.Value == 1U).DemandMicro);
        Assert.Equal(Amount(100_000UL), Assert.Single(rows, r => r.Commodity.Value == 2U).DemandMicro);
        Assert.Equal(Amount(5_000UL), Assert.Single(rows, r => r.Commodity.Value == 17U).DemandMicro);
        Assert.Equal(rows.ToArray(), projector.Project(active.AdvanceRevision()).ToArray());
        var split = opening.FundProductiveConstruction(owner, target, capital / 2UL, 1UL)
            .RecordProductiveConstructionWork(1UL, 1UL).ActivateCompletedProductiveConstruction(1UL)
            .FundProductiveConstruction(owner, target, capital / 2UL, 1UL)
            .RecordProductiveConstructionWork(2UL, 1UL).ActivateCompletedProductiveConstruction(2UL);
        Assert.Equal(rows.ToArray(), projector.Project(split).ToArray());

        var road = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, ground.Id);
        var pier = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, port.Id);
        WorldState Commission(WorldState state, PhysicalTacticalEdgeId edge)
        {
            var pending = state.FundConstruction(owner, edge, capital, 1UL);
            Assert.Equal(projector.Project(state).ToArray(), projector.Project(pending).ToArray());
            var project = Assert.Single(pending.Constructions.Projects, p => !p.IsActivated);
            var finished = pending.WithConstructions(new FoundationConstructionRuntimeState(
                pending.Constructions.Projects.Select(p => p.Id == project.Id ? p with { CompletedWorkMicro = p.RequiredWorkMicro } : p)));
            Assert.Equal(projector.Project(state).ToArray(), projector.Project(finished).ToArray());
            return finished.ActivateCompletedConstruction(project.Id);
        }
        var withRoad = Commission(active, road);
        var withPort = Commission(withRoad, pier);
        var all = projector.Project(withPort);
        Assert.All(all, r => Assert.Equal(owner, r.Owner));
        Assert.DoesNotContain(all, r => r.Node == water);
        Assert.Equal(Amount(100_000UL) + Amount(50_000UL, 1U),
            Assert.Single(all, r => r.Node == a && r.Commodity.Value == 1U).DemandMicro);
        Assert.Equal(Amount(50_000UL, 1U),
            Assert.Single(all, r => r.Node == b && r.Commodity.Value == 1U).DemandMicro);
        Assert.Equal(Amount(5_000UL),
            Assert.Single(all, r => r.Node == coast && r.Commodity.Value == 15U).DemandMicro);
        Assert.Equal(Amount(150_000UL) + Amount(50_000UL),
            all.Where(r => r.Commodity.Value == 1U).Aggregate(0UL, (sum, r) => checked(sum + r.DemandMicro)));
        var mineNode = Node(incidence.FineTopology.Cells.First(c => !occupied.Contains(c.Id) &&
            Node(c.Id) != a && Node(c.Id) != b && Node(c.Id) != coast &&
            fine.SurfaceAt(Node(c.Id)) == FoundationFineSurfaceKind.Land &&
            fine.Minerals.GetTerrestrial((int)c.Id.Value - 1, FoundationMineralId.Uranium).AreaPico > 0L).Id);
        var otherOwner = opening.Civilizations.Civilizations.Single(c => c != owner);
        var withMine = withPort.FundProductiveConstruction(otherOwner,
            new FoundationProductiveTarget(mineNode, FoundationProductiveActivity.Mining, FoundationMineralId.Uranium),
            capital, 1UL).RecordProductiveConstructionWork(2UL, 1UL).ActivateCompletedProductiveConstruction(2UL);
        var mineRows = projector.Project(withMine);
        Assert.Equal(all.ToArray(), mineRows.Where(r => r.Owner == owner).ToArray());
        var mineDemand = mineRows.Where(r => r.Owner == otherOwner).ToArray();
        Assert.Equal(5, mineDemand.Length);
        Assert.All(mineDemand, r => Assert.Equal(mineNode, r.Node));
        Assert.Equal(Amount(25_000UL), Assert.Single(mineDemand, r => r.Commodity.Value == 13U).DemandMicro);
        Assert.DoesNotContain(mineDemand, r => r.Commodity.Value == 20U);
        Assert.Equal(before, hash.Compute(opening));
        Assert.Equal(17, policy.Coefficients.Select(r => r.Source).Distinct().Count());
        Assert.Equal(12, Enum.GetValues<FoundationMineralId>().Select(m =>
            FoundationInventoryDemandProjector.Source(new FoundationProductiveTarget(a, FoundationProductiveActivity.Mining, m))).Distinct().Count());
        Assert.Throws<ArgumentException>(() => new FoundationInventoryDemandPolicy(policy.Coefficients.Append(policy.Coefficients[0])));
        Assert.Throws<InvalidOperationException>(() => projector.Project(legacy));
    }

    [Fact]
    public void R238E2AMineralPayloadCannotAliasCropStoneOrAutomatic()
    {
        Assert.Throws<ArgumentException>(() => new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Automatic,
            mineral: FoundationMineralId.Gold));
        Assert.Throws<ArgumentException>(() => new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual,
            PhysicalWorkerOccupation.Agriculture, 1, FoundationMineralId.Gold));
        Assert.Throws<ArgumentException>(() => new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual,
            PhysicalWorkerOccupation.Forestry, mineral: FoundationMineralId.Gold));
        Assert.Throws<ArgumentException>(() => new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual,
            PhysicalWorkerOccupation.Mining, mineral: (FoundationMineralId)0));
        Assert.Throws<ArgumentException>(() => new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual,
            PhysicalWorkerOccupation.Mining, mineral: (FoundationMineralId)13));
        var stone = new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining);
        Assert.Null(stone.Mineral);
        Assert.NotEqual(stone, new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual,
            PhysicalWorkerOccupation.Mining, mineral: FoundationMineralId.Iron));
    }

    [Fact]
    public void R235CEmptyProductiveDeploymentHasCanonicalHashAndSurvivesWorldCopies()
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var references = ProductiveReferences();
        Assert.Throws<InvalidOperationException>(() => legacy.DeployInitialProductiveInfrastructure(references));
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        var hasher = new CanonicalWorldStateHasher();
        var oldHash = hasher.Compute(opening);
        var deployed = opening.DeployInitialProductiveInfrastructure(references);
        Assert.Equal(31U, hasher.Compute(deployed).FormatVersion);
        Assert.Equal(oldHash, hasher.Compute(opening));
        Assert.NotEqual(oldHash, hasher.Compute(deployed));
        Assert.Equal(hasher.Compute(deployed), hasher.Compute(opening.DeployInitialProductiveInfrastructure(references.Reverse())));
        Assert.NotEqual(hasher.Compute(deployed), hasher.Compute(opening.DeployInitialProductiveInfrastructure(
            references.Select(r => r with { ConstructionMoneyMicro = r.ConstructionMoneyMicro + 1UL }))));
        Assert.Throws<InvalidOperationException>(() => deployed.DeployInitialProductiveInfrastructure(references));
        var worker = deployed.Workers.Workers.First();
        var copied = deployed.AdvanceRevision().WithWorkers(deployed.Workers)
            .SetWorkerBaseActivity(worker.Owner, worker.Id,
                new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining))
            .WithPhysicalEdgeTravel(deployed.Workers, deployed.EdgeTravels)
            .WithConstructions(deployed.Constructions);
        Assert.Same(deployed.ProductiveInfrastructure, copied.ProductiveInfrastructure);
        Assert.Equal(31U, hasher.Compute(copied).FormatVersion);
        Assert.Empty(copied.ProductiveInfrastructure.Projects);
        Assert.Equal(deployed.Treasury.Get(worker.Owner).CashScaled, copied.Treasury.Get(worker.Owner).CashScaled);
    }

    [Fact]
    public void R235D1ProductiveFundingDebitsOpeningCashAndReplaysWithoutActivation()
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(ProductiveReferences());
        var worker = opening.Workers.Workers.First();
        var owner = worker.Owner;
        var foreign = opening.Civilizations.Civilizations.Single(c => c != owner);
        var node = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
            incidence.FineTopology.Cells.First(c =>
                fine.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CanTraverseOnFoot((int)c.Id.Value - 1)).Id);
        var target = new FoundationProductiveTarget(node, FoundationProductiveActivity.Agriculture);
        var phase = new FoundationTemporalCollectiveTurnPhase(demo.Session.GeneratedWorld, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), Policy(opening.Civilizations.Civilizations),
            fine, signature, persistentMoneyMicroPerWholeWork: 1_000_000UL);
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var hasher = new CanonicalWorldStateHasher();
        var before = hasher.Compute(opening);
        const ulong money = 1_600_000UL;
        var command = new FoundationProductiveFundingCommand(new CommandId(context.Turn, 1UL), owner, target, money);
        var result = phase.Resolve(new TurnResolutionInput(opening, new ISimulationCommand[] { command }, context), opening);
        var control = phase.Resolve(new TurnResolutionInput(opening, Array.Empty<ISimulationCommand>(), context), opening);
        var funded = Assert.Single(result.Events.OfType<FoundationProductiveFundingEvent>());
        var sale = Assert.Single(result.Events.OfType<FoundationTemporalSalesSettledEvent>());
        var controlSale = Assert.Single(control.Events.OfType<FoundationTemporalSalesSettledEvent>());
        var next = result.ResultingWorldState;
        var project = Assert.Single(next.ProductiveInfrastructure.Projects);
        Assert.Equal(funded.ProjectId, project.Id);
        Assert.Equal(money, project.RequiredWorkMicro);
        Assert.Equal(0UL, project.CompletedWorkMicro);
        Assert.False(project.IsActivated);
        Assert.Equal(money, next.ProductiveInfrastructure.Read(target).PendingCapitalMoneyMicro);
        Assert.Equal(0UL, next.ProductiveInfrastructure.Read(target).ActivatedCapitalMoneyMicro);
        Assert.Empty(next.Constructions.Projects);
        Assert.Equal(controlSale.ProducedGoodsMicro, sale.ProducedGoodsMicro);
        Assert.Equal(controlSale.GrossSalesScaled, sale.GrossSalesScaled);
        Assert.Equal(controlSale.Credits.ToArray(), sale.Credits.ToArray());
        foreach (var account in next.Treasury.Accounts)
            Assert.Equal(opening.Treasury.Get(account.Civilization).CashScaled +
                sale.Credits.Single(c => c.Civilization == account.Civilization).CashCreditScaled -
                (account.Civilization == owner ? GlobalArenaMoneyScale.FromMoneyMicro(money) : BigInteger.Zero),
                account.CashScaled);
        Assert.Equal(before, hasher.Compute(opening));
        Assert.Equal(31U, hasher.Compute(next).FormatVersion);
        Assert.Equal(hasher.Compute(next), hasher.Compute(phase.ReplayPersistentJournal(opening, result.EventLog, context)));
        var forged = funded with { RequiredWorkMicro = funded.RequiredWorkMicro + 1UL };
        var tampered = new SimulationEventLog(result.EventLog.Entries.Select((e, index) =>
            new SimulationEventLogEntry(checked((ulong)index + 1UL), e.Event is FoundationProductiveFundingEvent ? forged : e.Event,
                wasEligible: true, wasExecuted: true)).ToArray());
        Assert.Throws<InvalidOperationException>(() => phase.ReplayPersistentJournal(opening, tampered, context));
        var competing = new FoundationProductiveFundingCommand(new CommandId(context.Turn, 2UL), foreign, target, 1UL);
        Assert.Throws<InvalidOperationException>(() => phase.Resolve(new TurnResolutionInput(opening,
            new ISimulationCommand[] { command, competing }, context), opening));
        Assert.Throws<InvalidOperationException>(() => phase.Resolve(new TurnResolutionInput(opening,
            new ISimulationCommand[] { command with { MoneyMicro = 5_000_001UL } }, context), opening));
        var water = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
            incidence.FineTopology.Cells.First(c => fine.SurfaceAtIndex((int)c.Id.Value - 1) != FoundationFineSurfaceKind.Land).Id);
        Assert.Throws<InvalidOperationException>(() => phase.Resolve(new TurnResolutionInput(opening,
            new ISimulationCommand[] { command with { Target = target with { Node = water } } }, context), opening));
        Assert.Equal(before, hasher.Compute(opening));
    }

    [Theory]
    [InlineData(1_200_000UL, true)]
    [InlineData(1_600_000UL, true)]
    [InlineData(1_600_000UL, false)]
    public void R235D3RemoteProductiveBuildUsesTypedQueueAndSharedCalendar(ulong investment, bool progressive)
    {
        var (legacy, traveler, destination, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var source = traveler.TacticalTileId!.Value;
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .WithWorkers(new PhysicalWorkerRuntimeState(bound.Workers.Workers.Select(w =>
                w.Id == traveler.Id ? w.WithTacticalAssignment(source, traveler.CellId,
                    PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned) : w),
                tacticalLocationsAuthoritative: true, occupationsAuthoritative: true))
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(ProductiveReferences());
        var worker = opening.Workers.Workers.Single(w => w.Id == traveler.Id);
        var target = new FoundationProductiveTarget(destination, FoundationProductiveActivity.Agriculture);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters,
            incidence.FineTopology.Edges.Single(e => e.IncidentCellIds.Contains(source.FineStrategicCellId) &&
                e.IncidentCellIds.Contains(destination.FineStrategicCellId)).Id);
        var travel = new FoundationGroundEdgeTravelTimePolicy(1_400_000UL);
        // Choose the distribution contract before any turn. The legacy
        // fractional-production nonconvergence is tracked separately (#729).
        // Never retry a rejected market with a different settlement policy.
        var legacyPolicy = Policy(opening.Civilizations.Civilizations);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var wood = new CommodityId(100U);
        var stone = new CommodityId(101U);
        var agriculture = progressive ? new FoundationAgriculturalProductionPolicy(fine, incidence,
            crops, 2_000_000UL, new FoundationBasicResourceProductionPolicy(wood, stone, 6_000_000UL, 5_000_000UL)) : null;
        var items = crops.Values.Append(wood).Append(stone)
            .Concat(legacyPolicy.Demand.Commodities).Distinct().ToArray();
        var demand = new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => items.Select(item =>
                new FoundationActivityCommodityDemandCoefficient(profile, item, 1_000_000UL))));
        var settlement = progressive ? new FoundationAuthoritativeEconomicSettlementPolicy(
            demand, new FoundationCommodityCargoConversionPolicy("temporal-cargo", items.Select(item =>
                new FoundationCommodityCargoConversion(item, 1_000_000UL))), legacyPolicy.TaxRates,
            maxProducerPasses: legacyPolicy.MaxProducerPasses,
            useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true) : legacyPolicy;
        var phase = new FoundationTemporalCollectiveTurnPhase(demo.Session.GeneratedWorld, incidence,
            travel, settlement, fine, signature,
            persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
            enableExperimentalAutomaticBase: progressive, enableLocalPriceAllocation: progressive);
        var router = new FoundationConstructionApproachRouter(demo.Session.GeneratedWorld, incidence, fine, signature, travel);
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var hasher = new CanonicalWorldStateHasher();
        var before = hasher.Compute(opening);
        var command = new FoundationProductiveFundingCommand(new CommandId(context.Turn, 2UL),
            worker.Owner, target, investment)
            { Assignments = new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) } };
        var road = new FoundationFundedWorkerIntentCommand(new CommandId(context.Turn, 1UL),
            worker.Owner, edge, 100_000UL, Array.Empty<FoundationFundedWorkerInsertion>());
        var foreign = opening.Workers.Workers.First(w => w.Owner != worker.Owner);
        Assert.Throws<InvalidOperationException>(() => phase.Resolve(new TurnResolutionInput(opening,
            new ISimulationCommand[] { command with { Assignments = new[] { new FoundationFundedWorkerInsertion(foreign.Id, 0) } } },
            context), opening));
        Assert.Throws<InvalidOperationException>(() => phase.Resolve(new TurnResolutionInput(opening,
            new ISimulationCommand[] { command with { Assignments = new[] {
                new FoundationFundedWorkerInsertion(worker.Id, 0), new FoundationFundedWorkerInsertion(worker.Id, 0) } } },
            context), opening));
        Assert.Throws<InvalidOperationException>(() => opening.InsertWorkerOrder(worker.Owner, worker.Id, 0,
            FoundationWorkerOrderKind.BuildProductive, projectId: 1UL));
        var result = phase.Resolve(new TurnResolutionInput(opening, new ISimulationCommand[] { road, command }, context), opening);
        var next = result.ResultingWorldState;
        var order = Assert.Single(next.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).Orders);
        Assert.Equal(FoundationWorkerOrderKind.BuildProductive, order.Kind);
        Assert.Equal(Assert.Single(next.Constructions.Projects).Id, order.ProjectId);
        Assert.Equal(Assert.Single(next.ProductiveInfrastructure.Projects).Id, order.ProjectId);
        Assert.Equal(400_000UL, Assert.Single(next.EdgeTravels.Pending, p => p.Worker == worker.Id).RemainingMicro);
        Assert.Equal(0UL, Assert.Single(next.ProductiveInfrastructure.Projects).CompletedWorkMicro);
        var funding = Assert.Single(result.Events.OfType<FoundationProductiveFundingEvent>());
        Assert.Equal(worker.Id, Assert.Single(funding.Assignments).Worker);
        Assert.Equal(hasher.Compute(next), hasher.Compute(phase.ReplayPersistentJournal(opening, result.EventLog, context)));
        var forged = funding with { Assignments = Array.Empty<FoundationFundedWorkerInsertion>() };
        var tampered = new SimulationEventLog(result.EventLog.Entries.Select((e, index) =>
            new SimulationEventLogEntry(checked((ulong)index + 1UL), e.Event is FoundationProductiveFundingEvent ? forged : e.Event,
                wasEligible: true, wasExecuted: true)).ToArray());
        Assert.Throws<InvalidOperationException>(() => phase.ReplayPersistentJournal(opening, tampered, context));
        var secondContext = new SimulationContext(new TurnNumber(2UL), new SimulationSeed(712UL));
        var second = phase.Resolve(new TurnResolutionInput(next, Array.Empty<ISimulationCommand>(), secondContext), next);
        var arrived = second.ResultingWorldState;
        Assert.DoesNotContain(arrived.EdgeTravels.Pending, p => p.Worker == worker.Id);
        Assert.Equal(destination, arrived.Workers.Workers.Single(w => w.Id == worker.Id).TacticalTileId);
        Assert.Equal(FoundationConstructionApproachStatus.AtSite, router.Plan(arrived, worker.Id).Status);
        Assert.Equal(order, Assert.Single(arrived.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).Orders));
        Assert.Equal(600_000UL, Assert.Single(arrived.ProductiveInfrastructure.Projects).CompletedWorkMicro);
        Assert.Equal(0UL, arrived.ProductiveInfrastructure.Read(target).ActivatedCapitalMoneyMicro);
        Assert.Equal(investment, arrived.ProductiveInfrastructure.Read(target).PendingCapitalMoneyMicro);
        Assert.Equal(0UL, Assert.Single(arrived.Constructions.Projects).CompletedWorkMicro);
        var slices = Assert.Single(second.Events.OfType<FoundationPersistentWorkerTurnEvent>()).Slices
            .Where(s => s.Worker == worker.Id).ToArray();
        Assert.Equal(400_000L, slices.Where(s => s.Activity == PhysicalWorkerActivity.Traveling).Sum(s => (long)s.DurationMicro));
        Assert.Equal(600_000L, slices.Where(s => s.Activity == PhysicalWorkerActivity.Other).Sum(s => (long)s.DurationMicro));
        Assert.All(slices, s => Assert.Null(s.ProjectId));
        Assert.Equal(600_000L, slices.Where(s => s.ProductiveProjectId == order.ProjectId).Sum(s => (long)s.DurationMicro));
        Assert.Equal(before, hasher.Compute(opening));
        Assert.Equal(hasher.Compute(arrived), hasher.Compute(phase.ReplayPersistentJournal(next, second.EventLog, secondContext)));
        var thirdContext = new SimulationContext(new TurnNumber(3UL), new SimulationSeed(712UL));
        var ready = arrived.InsertWorkerOrder(worker.Owner, worker.Id, 1,
            FoundationWorkerOrderKind.Occupation, occupation: PhysicalWorkerOccupation.Agriculture);
        var third = phase.Resolve(new TurnResolutionInput(ready, Array.Empty<ISimulationCommand>(), thirdContext), ready);
        var completed = third.ResultingWorldState;
        var project = Assert.Single(completed.ProductiveInfrastructure.Projects);
        Assert.True(project.IsActivated);
        Assert.Equal(project.RequiredWorkMicro, project.CompletedWorkMicro);
        Assert.Equal(investment, completed.ProductiveInfrastructure.Read(target).ActivatedCapitalMoneyMicro);
        Assert.Equal(0UL, completed.ProductiveInfrastructure.Read(target).PendingCapitalMoneyMicro);
        Assert.Equal(0UL, Assert.Single(completed.Constructions.Projects).CompletedWorkMicro);
        var remainingOrder = Assert.Single(completed.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).Orders);
        Assert.Equal(FoundationWorkerOrderKind.Occupation, remainingOrder.Kind);
        var timeline = Assert.Single(third.Events.OfType<FoundationPersistentWorkerTurnEvent>());
        var work = checked((long)(investment - 600_000UL));
        var workerSlices = timeline.Slices.Where(s => s.Worker == worker.Id).ToArray();
        Assert.Equal(work, workerSlices.Where(s => s.ProductiveProjectId == project.Id).Sum(s => (long)s.DurationMicro));
        Assert.Equal(1_000_000L - work, workerSlices.Where(s => s.Activity == PhysicalWorkerActivity.Producing).Sum(s => (long)s.DurationMicro));
        Assert.Equal(hasher.Compute(completed), hasher.Compute(phase.ReplayPersistentJournal(ready, third.EventLog, thirdContext)));
        var forgedTimeline = timeline with { Slices = timeline.Slices.Select(s => s.ProductiveProjectId.HasValue
            ? s with { ProductiveProjectId = null } : s).ToArray() };
        var forgedLog = new SimulationEventLog(third.EventLog.Entries.Select((e, index) =>
            new SimulationEventLogEntry(checked((ulong)index + 1UL), e.Event is FoundationPersistentWorkerTurnEvent ? forgedTimeline : e.Event,
                wasEligible: true, wasExecuted: true)).ToArray());
        Assert.Throws<InvalidOperationException>(() => phase.ReplayPersistentJournal(ready, forgedLog, thirdContext));
        // An independent scheduler replay does not debit construction again.
        var scheduler = new FoundationPersistentWorkerTurnScheduler(router, agriculture,
            progressive ? settlement : null, enableLocalPriceAllocation: progressive);
        var scheduled = scheduler.Record(ready, thirdContext);
        Assert.Same(ready.Treasury, scheduled.Next.Treasury);

        // Concurrent road and productive teams share a calendar, not an ID namespace.
        var crew = opening.Workers.Workers.Where(w => w.Owner == worker.Owner)
            .OrderBy(w => w.Id.Value).ToArray();
        Assert.Equal(3, crew.Length);
        var destinationRegion = arrived.Workers.Workers.Single(w => w.Id == worker.Id).CellId;
        var teamOpening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
            w.Id == crew[0].Id || w.Id == crew[1].Id
                ? w.WithTacticalAssignment(destination, destinationRegion, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned)
                : w.Id == crew[2].Id
                    ? w.WithTacticalAssignment(source, traveler.CellId, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned)
                    : w), tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        var teamCommand = command with { MoneyMicro = investment - 1UL, Assignments = new[] {
            new FoundationFundedWorkerInsertion(crew[0].Id, 0), new FoundationFundedWorkerInsertion(crew[1].Id, 0) } };
        var roadCommand = new FoundationFundedWorkerIntentCommand(new CommandId(context.Turn, 1UL),
            worker.Owner, edge, 100_000UL, new[] { new FoundationFundedWorkerInsertion(crew[2].Id, 0) });
        var teamResult = phase.Resolve(new TurnResolutionInput(teamOpening,
            new ISimulationCommand[] { roadCommand, teamCommand }, context), teamOpening);
        var teamState = teamResult.ResultingWorldState;
        var productiveTeam = Assert.Single(teamState.ProductiveInfrastructure.Projects);
        var roadTeam = Assert.Single(teamState.Constructions.Projects);
        Assert.Equal(roadTeam.Id, productiveTeam.Id);
        Assert.True(productiveTeam.IsActivated);
        Assert.True(roadTeam.IsActivated);
        var teamSlices = Assert.Single(teamResult.Events.OfType<FoundationPersistentWorkerTurnEvent>()).Slices;
        Assert.Equal(checked((long)(investment - 1UL)), teamSlices.Where(s => s.ProductiveProjectId == productiveTeam.Id)
            .Sum(s => (long)s.DurationMicro));
        Assert.Equal(100_000L, teamSlices.Where(s => s.ProjectId == roadTeam.Id).Sum(s => (long)s.DurationMicro));
        Assert.Equal(checked((long)(investment / 2UL)), teamSlices.Where(s => s.Worker == crew[0].Id &&
            s.ProductiveProjectId == productiveTeam.Id).Sum(s => (long)s.DurationMicro));
        Assert.Equal(checked((long)(investment / 2UL - 1UL)), teamSlices.Where(s => s.Worker == crew[1].Id &&
            s.ProductiveProjectId == productiveTeam.Id).Sum(s => (long)s.DurationMicro));
        Assert.Equal(hasher.Compute(teamState), hasher.Compute(phase.ReplayPersistentJournal(teamOpening, teamResult.EventLog, context)));
    }

    [Fact]
    public void R235EOpeningCapitalChangesActualOutputAndLocalRankingOnlyForOwnerAndActivity()
    {
        var (legacy, traveler, remote, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var node = traveler.TacticalTileId!.Value;
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .WithWorkers(new PhysicalWorkerRuntimeState(bound.Workers.Workers.Select(w =>
                w.WithTacticalAssignment(node, traveler.CellId, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned)),
                tacticalLocationsAuthoritative: true, occupationsAuthoritative: true))
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 30_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(ProductiveReferences());
        var worker = opening.Workers.Workers.Single(w => w.Id == traveler.Id);
        var peer = opening.Workers.Workers.First(w => w.Owner == worker.Owner && w.Id != worker.Id);
        var foreign = opening.Workers.Workers.First(w => w.Owner != worker.Owner);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var wood = new CommodityId(100U);
        var stone = new CommodityId(101U);
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 1_000_000UL,
            BasicResourceFixtureAt(fine, incidence, crops, node, wood, stone));
        var items = crops.Values.Append(wood).Append(stone)
            .Concat(opening.Workers.Workers.Select(w => w.Commodity)).Distinct().ToArray();
        var demand = new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => items.Select(item =>
                new FoundationActivityCommodityDemandCoefficient(profile, item, 1_000_000UL))));
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r235e", items.Select(item =>
                new FoundationCommodityCargoConversion(item, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            maxProducerPasses: 64, useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true);
        var target = new FoundationProductiveTarget(node, FoundationProductiveActivity.Mining);
        var funded = opening.FundProductiveConstruction(worker.Owner, target, 12_000_000UL, 600_000UL);
        var project = Assert.Single(funded.ProductiveInfrastructure.Projects);
        var complete = funded.RecordProductiveConstructionWork(project.Id, 600_000UL);
        var active = complete.ActivateCompletedProductiveConstruction(project.Id);
        ulong Output(WorldState state, PhysicalWorkerRuntimeRecord person, PhysicalTacticalTileId tile,
            PhysicalWorkerOccupation role, byte? crop = null) =>
            FoundationTemporalEconomicTurnProjector.ResolveOpeningOutput(state, person, tile, role, crop, agriculture).WholeTurnOutput;
        Assert.Equal(5_000_000UL, Output(opening, worker, node, PhysicalWorkerOccupation.Mining));
        Assert.Equal(5_000_000UL, Output(funded, worker, node, PhysicalWorkerOccupation.Mining));
        Assert.Equal(5_000_000UL, Output(complete, worker, node, PhysicalWorkerOccupation.Mining));
        Assert.Equal(10_000_000UL, Output(active, worker, node, PhysicalWorkerOccupation.Mining));
        Assert.Equal(5_000_000UL, Output(active, foreign, node, PhysicalWorkerOccupation.Mining));
        Assert.Equal(6_000_000UL, Output(active, worker, node, PhysicalWorkerOccupation.Forestry));
        Assert.Equal(Output(opening, worker, remote, PhysicalWorkerOccupation.Mining),
            Output(active, worker, remote, PhysicalWorkerOccupation.Mining));
        var farm = active.FundProductiveConstruction(worker.Owner,
            target with { Activity = FoundationProductiveActivity.Agriculture }, 6_000_000UL, 1UL);
        var farmId = farm.ProductiveInfrastructure.Projects.Single(p => p.Target.Activity == FoundationProductiveActivity.Agriculture).Id;
        farm = farm.RecordProductiveConstructionWork(farmId, 1UL).ActivateCompletedProductiveConstruction(farmId);
        foreach (var crop in crops.Keys)
        {
            ulong natural = agriculture.Resolve(node, crop).WholeTurnOutput;
            Assert.Equal(checked(natural * 2UL), Output(farm, worker, node, PhysicalWorkerOccupation.Agriculture, (byte)crop));
            Assert.Equal(natural, Output(farm, foreign, node, PhysicalWorkerOccupation.Agriculture, (byte)crop));
        }
        var calendar = opening.Workers.Workers.Select(w => new FoundationPersistentWorkerSlice(w.Id,
            node, 0U, 1_000_000U, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned, null)).ToArray();
        var requests = new[] { new FoundationBaseMarginalInterval(worker.Id, 0U) };
        var baseline = FoundationLocalBaseCalendarPlanner.Plan(opening, incidence, fine, policy, calendar, requests, agriculture);
        var improved = FoundationLocalBaseCalendarPlanner.Plan(active, incidence, fine, policy, calendar, requests, agriculture);
        Assert.Equal(PhysicalWorkerOccupation.Forestry, baseline.Single(s => s.Worker == worker.Id).Occupation);
        Assert.Equal(PhysicalWorkerOccupation.Mining, improved.Single(s => s.Worker == worker.Id).Occupation);
        var production = FoundationTemporalEconomicTurnProjector.ProjectPersistent(active, improved, demand, agriculture);
        Assert.Equal(10_000_000UL, Assert.Single(production.Production).ProducedMicro);

        // Actual commissioning at the end of a collective turn cannot boost
        // that turn's residual production, even though the staged ledger is active.
        var ready = funded.InsertWorkerOrder(worker.Owner, worker.Id, 0, FoundationWorkerOrderKind.BuildProductive, projectId: project.Id)
            .InsertWorkerOrder(worker.Owner, worker.Id, 1, FoundationWorkerOrderKind.Occupation, occupation: PhysicalWorkerOccupation.Mining)
            .InsertWorkerOrder(peer.Owner, peer.Id, 0, FoundationWorkerOrderKind.Occupation, occupation: PhysicalWorkerOccupation.Mining);
        var phase = new FoundationTemporalCollectiveTurnPhase(demo.Session.GeneratedWorld, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), policy, fine, signature,
            persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
            enableExperimentalAutomaticBase: true, enableLocalPriceAllocation: true);
        var hasher = new CanonicalWorldStateHasher();
        var hash = hasher.Compute(ready);
        var firstContext = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var first = phase.Resolve(new TurnResolutionInput(ready, Array.Empty<ISimulationCommand>(), firstContext), ready);
        var next = first.ResultingWorldState;
        Assert.True(Assert.Single(next.ProductiveInfrastructure.Projects).IsActivated);
        Assert.Equal(7_000_000UL, Assert.Single(first.Events.OfType<FoundationTemporalSalesSettledEvent>()).ProducedGoodsMicro);
        Assert.Equal(hasher.Compute(next), hasher.Compute(phase.ReplayPersistentJournal(ready, first.EventLog, firstContext)));
        var secondContext = new SimulationContext(new TurnNumber(2UL), new SimulationSeed(712UL));
        var second = phase.Resolve(new TurnResolutionInput(next, Array.Empty<ISimulationCommand>(), secondContext), next);
        Assert.Equal(20_000_000UL, Assert.Single(second.Events.OfType<FoundationTemporalSalesSettledEvent>()).ProducedGoodsMicro);
        Assert.Equal(hasher.Compute(second.ResultingWorldState),
            hasher.Compute(phase.ReplayPersistentJournal(next, second.EventLog, secondContext)));
        Assert.Equal(hash, hasher.Compute(ready));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void R235F1HostAdmitsPrivateProductivePlansAndArbitratesWithoutForeignDebit(bool reverse)
    {
        var (legacy, traveler, remote, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(ProductiveReferences());
        demo.Session.AcceptFineFirstOpening(opening, incidence, fine, signature);
        var node = traveler.TacticalTileId!.Value;
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
            w.WithTacticalAssignment(node, traveler.CellId, w.Activity, w.Occupation!.Value)),
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        demo.Session.AcceptSnapshot(opening);
        var civs = opening.Civilizations.Civilizations.OrderBy(c => c.Value).ToArray();
        var scopes = civs.ToDictionary(c => c, _ => new FoundationCivilizationKnowledgeScope(
            new[] { node }, Array.Empty<(PhysicalTacticalTileId, PhysicalTacticalTileId)>()));
        var host = new FoundationTacticalHumanAiTurnHost(demo.Session, incidence, civs,
            new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy>(), enableMonetaryInfrastructure: true,
            settlementPolicy: Policy(civs), fineGeography: fine, fineSignature: signature,
            physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
            constructionMoneyMicroPerWholeWork: 1_000_000UL, knowledgeScopes: scopes);
        Assert.True(host.ProductiveInfrastructureEnabled);
        var target = new FoundationProductiveTarget(node, FoundationProductiveActivity.Mining);
        var winner = civs[0]; var loser = civs[1];
        var builder = opening.Workers.Workers.First(w => w.Owner == winner);
        var foreign = opening.Workers.Workers.First(w => w.Owner == loser);
        var hash = host.StateHash;
        Assert.Throws<InvalidOperationException>(() => host.QueueHumanProductiveFunding(winner,
            target with { Node = remote }, 1UL, Array.Empty<FoundationFundedWorkerInsertion>()));
        Assert.Throws<InvalidOperationException>(() => host.QueueHumanProductiveFunding(winner, target,
            600_000UL, new[] { new FoundationFundedWorkerInsertion(foreign.Id, 0) }));
        host.QueueHumanProductiveFunding(winner, target, 1UL, Array.Empty<FoundationFundedWorkerInsertion>());
        Assert.True(host.CancelHumanProductiveFunding(winner, target));
        var sequence = reverse ? civs.Reverse().ToArray() : civs;
        foreach (var civ in sequence)
        {
            var person = civ == winner ? builder : foreign;
            host.QueueHumanProductiveFunding(civ, target, civ == winner ? 600_000UL : 900_000UL,
                new[] { new FoundationFundedWorkerInsertion(person.Id, 0) });
            Assert.Single(host.GetHumanPendingProductiveFunding(civ));
        }
        Assert.Empty(host.GetHumanProductiveProjects(winner, node));
        Assert.Empty(host.GetHumanProductiveProjects(loser, node));
        Assert.Equal(hash, host.StateHash);
        host.SetHumanReady(sequence[0]);
        Assert.Null(host.TryCloseTurn());
        host.SetHumanReady(sequence[1]);
        var receipt = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
        Assert.True(receipt.ReplayMatched);
        Assert.Equal(winner, Assert.Single(receipt.ProductiveFunding).Investor);
        Assert.Equal(600_000UL, Assert.Single(host.GetHumanProductiveProjects(winner, node)).FundedMoneyMicro);
        Assert.Empty(host.GetHumanProductiveProjects(loser, node));
        Assert.Null(host.GetHumanProductiveCapital(loser, node).Single(r => r.Target == target).ReservedOwner);
        Assert.Equal(600_000UL, host.GetHumanProductiveCapital(winner, node).Single(r => r.Target == target).ActivatedCapitalMoneyMicro);
        Assert.Empty(host.GetHumanPendingProductiveFunding(winner));
        Assert.Empty(host.GetHumanPendingProductiveFunding(loser));
        var sale = receipt.TemporalEconomicSettlement!;
        Assert.Equal(opening.Treasury.Get(loser).CashScaled +
            sale.Credits.Single(c => c.Civilization == loser).CashCreditScaled,
            host.Snapshot.Treasury.Get(loser).CashScaled);
    }

    [Fact]
    public void R235BGenericCapitalResponseIsExactMonotoneAndScaleIndependent()
    {
        const ulong natural = 1_000_000UL, reference = 10_000_000UL;
        Assert.Equal(natural, FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(natural, 0, reference));
        Assert.Equal(1_414_213UL, FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(natural, reference, reference));
        Assert.Equal(2_000_000UL, FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(natural, 3 * reference, reference));
        Assert.Equal(500_000UL, FoundationInfrastructureCapitalResponse.ProjectUnitCost(natural, 3 * reference, reference));
        Assert.Equal(0UL, FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(0, ulong.MaxValue, reference));
        Assert.Equal(1UL, FoundationInfrastructureCapitalResponse.ProjectUnitCost(1, ulong.MaxValue, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(natural, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationInfrastructureCapitalResponse.ProjectUnitCost(0, 1, reference));
        Assert.Throws<OverflowException>(() =>
            FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(ulong.MaxValue, ulong.MaxValue, 1));
        Assert.Equal(ulong.MaxValue, FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(ulong.MaxValue, 0, ulong.MaxValue));
        ulong lastOutput = natural, lastCost = natural;
        for (ulong i = 0; i <= 100; i++)
        {
            ulong capital = i * reference / 10;
            ulong output = FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(natural, capital, reference);
            ulong cost = FoundationInfrastructureCapitalResponse.ProjectUnitCost(natural, capital, reference);
            Assert.True(output >= lastOutput);
            Assert.True(cost <= lastCost);
            Assert.Equal(output, FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(natural, capital * 100, reference * 100));
            Assert.Equal(cost, FoundationInfrastructureCapitalResponse.ProjectUnitCost(natural, capital * 100, reference * 100));
            // Compare against the original exact R112 expression, independently
            // of the refactored root implementation.
            var radicand = (BigInteger)natural * natural * reference / ((BigInteger)reference + capital);
            Assert.True((BigInteger)cost * cost <= radicand);
            Assert.True(((BigInteger)cost + 1) * (cost + 1) > radicand);
            lastOutput = output;
            lastCost = cost;
        }
        var firstGain = FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(natural, reference, reference) - natural;
        var laterGain = FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(natural, 2 * reference, reference)
            - FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(natural, reference, reference);
        Assert.True(firstGain > laterGain);
    }

    [Fact]
    public void R235BSharedAgriculturalCapitalPreservesAllSixNaturalCropYields()
    {
        var (_, worker, _, _, incidence, fine) = Fixture();
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var policy = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL);
        var node = worker.TacticalTileId!.Value;
        const ulong reference = 10_000_000UL;
        Assert.Equal(6, crops.Count);
        foreach (var crop in crops.Keys)
        {
            var (commodity, naturalOutput) = policy.Resolve(node, crop);
            Assert.Equal(crops[crop], commodity);
            // Same node-level agricultural capital, no crop-specific bonus.
            Assert.Equal(checked(naturalOutput * 2),
                FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(naturalOutput, 3 * reference, reference));
        }
        Assert.Equal(12_000_000UL, FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(6_000_000UL, 3 * reference, reference));
        Assert.Equal(10_000_000UL, FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(5_000_000UL, 3 * reference, reference));
    }

    private static (WorldState World, PhysicalWorkerRuntimeRecord Worker,
        PhysicalTacticalTileId Destination,
        PhysicalTacticalWorkerMoveEventExecutor Validator,
        PhysicalTacticalIncidenceMap Incidence,
        FoundationFineFirstPhysicalGeography Fine) Fixture()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: 3);
        var worker = demo.Session.Snapshot.Workers.Workers.First(w =>
            w.Activity == PhysicalWorkerActivity.Producing);
        var fine = FoundationFineFirstPhysicalGeography.Generate(
            demo.Session.GeneratedWorld, demo.Incidence);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(
            demo.Session.GeneratedWorld, demo.Incidence, fine);
        var validator = new PhysicalTacticalWorkerMoveEventExecutor(
            demo.Session.GeneratedWorld, demo.Incidence, fine, signature);
        var location = worker.TacticalTileId!.Value;
        var adjacent = demo.Incidence.FineTopology.Edges
            .Where(edge => edge.IncidentCellIds.Contains(
                location.FineStrategicCellId))
            .Select(edge => edge.IncidentCellIds.Single(
                id => id != location.FineStrategicCellId))
            .Where(id => fine.CanTraverseOnFoot(checked((int)id.Value - 1)))
            .Select(id => new PhysicalTacticalTileId(
                demo.Incidence.Refinement.FineParameters, id))
            .First(tile =>
            {
                try { return validator.CheckEdge(location, tile).HasValue; }
                catch (InvalidOperationException) { return false; }
            });
        var seeded = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(
            demo.Session.GeneratedWorld, demo.Incidence, fine,
            new FoundationNaturalTransportSeedingPolicy(
                new FoundationNaturalTransportCostBand(1_000UL, 1_000_000UL),
                new FoundationNaturalTransportCostBand(5_000UL, 500_000UL),
                new FoundationNaturalTransportCostBand(25_000UL, 100_000UL),
                10_000UL),
            new FoundationMonetaryConstructionPolicy(
                2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL));
        var bound = demo.Session.Snapshot.DeployInitialPhysicalTransport(
            seeded.Transport, demo.Session.GeneratedWorld, demo.Incidence);
        return (bound, worker, adjacent, validator, demo.Incidence, fine);
    }



    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void R2271TemporalHostPublishesActualLocalOrRemoteTrade(bool remote)
    {
        var (world, worker, destination, _, incidence, _) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: 3);
        // Explicit opening fixture: supply at one node, consumers either
        // at that node or across a real adjacent crossing. No fabricated routes.
        var node = worker.TacticalTileId!.Value;
        var foreign = world.Civilizations.Civilizations.Single(c => c != worker.Owner);
        var remoteRegion = incidence.TileIncidences[
            (int)destination.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
        var census = world.Workers.Workers.Select(w =>
            w.WithTacticalLocationAndActivity(
                remote && w.Owner == foreign ? destination : node,
                remote && w.Owner == foreign ? remoteRegion : worker.CellId,
                w.Owner == foreign ? PhysicalWorkerActivity.Other : PhysicalWorkerActivity.Producing));
        var prepared = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            world.WithWorkers(new PhysicalWorkerRuntimeState(census,
                tacticalLocationsAuthoritative: true, occupationsAuthoritative: true))
                .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                    world.Civilizations.Civilizations.Select(c => (c, 0UL)))));
        demo.Session.AcceptSnapshot(prepared);
        var host = new FoundationTacticalHumanAiTurnHost(demo.Session, incidence,
            world.Civilizations.Civilizations,
            new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy>(),
            enableMonetaryInfrastructure: true, settlementPolicy: Policy(world.Civilizations.Civilizations),
            physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(1_400_000UL));
        Assert.Equal(FoundationEconomicTradeOverlayAvailability.NoClosedCycle,
            host.GetLastClosedEconomicTradeView(worker.Owner).Availability);
        Assert.Null(host.GetLastClosedLocalEconomics(worker.Owner, node));
        Assert.Null(host.GetLastClosedLocalEconomics(foreign, remote ? destination : node));
        if (remote) Assert.Throws<InvalidOperationException>(() => host.GetLastClosedLocalEconomics(worker.Owner, destination));
        host.SetHumanReady(worker.Owner);
        Assert.Null(host.TryCloseTurn());
        Assert.Equal(FoundationEconomicTradeOverlayAvailability.NoClosedCycle,
            host.GetLastClosedEconomicTradeView(worker.Owner).Availability);
        Assert.Null(host.GetLastClosedLocalEconomics(worker.Owner, node));
        host.SetHumanReady(foreign);
        var receipt = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
        Assert.True(receipt.ReplayMatched);
        var sale = Assert.IsType<FoundationTemporalSalesSettledEvent>(receipt.TemporalEconomicSettlement);
        Assert.True(sale.GrossSalesScaled > BigInteger.Zero);
        var prices = Assert.IsType<FoundationSettledLocalPriceSnapshot>(sale.AuditedLocalPrices);
        Assert.Equal(1UL, prices.CycleOrdinal);
        Assert.NotEmpty(prices.Prices);
        Assert.All(prices.Prices, p =>
        {
            Assert.Equal((ulong?)p.PriceMicro, prices.ObservedPrice(p.Node, p.Commodity));
            Assert.True(p.PriceMicro > 0UL);
        });
        if (remote) Assert.Contains(prices.Prices, p => p.Node == destination);
        else Assert.All(prices.Prices, p => Assert.Equal(node, p.Node));
        Assert.Null(prices.ObservedPrice(node, new CommodityId(uint.MaxValue)));
        foreach (var civ in world.Civilizations.Civilizations)
        {
            var view = host.GetLastClosedEconomicTradeView(civ);
            Assert.Equal(FoundationEconomicTradeOverlayAvailability.AuthorizedSubset, view.Availability);
            Assert.Equal((ulong?)1UL, view.EconomicCycleOrdinal);
            Assert.Equal((WorldStateHash?)receipt.Hash, view.PublishedHash);
            Assert.Equal(sale.AuditedParticipantEdges![civ].ToArray(), view.UsedEdges.ToArray());
            if (remote) Assert.NotEmpty(view.UsedEdges);
            else Assert.Empty(view.UsedEdges);
        }
        Assert.Throws<InvalidOperationException>(() =>
            host.GetLastClosedEconomicTradeView(new CivilizationId(uint.MaxValue)));
        var mine = Assert.IsType<FoundationViewerLocalEconomicClose>(host.GetLastClosedLocalEconomics(worker.Owner, node));
        var theirs = Assert.IsType<FoundationViewerLocalEconomicClose>(host.GetLastClosedLocalEconomics(foreign, remote ? destination : node));
        Assert.Equal(receipt.Hash, mine.CommittedWorldHash);
        Assert.Equal(1UL, mine.EconomicCycleOrdinal);
        Assert.Equal(worker.Owner, mine.Viewer);
        Assert.Equal(foreign, theirs.Viewer);
        Assert.Equal(sale.ProducedGoodsMicro, mine.Commodities.Aggregate(0UL, (sum, row) => sum + row.ProducedMicro));
        Assert.All(theirs.Commodities, row => Assert.Equal(0UL, row.ProducedMicro));
        Assert.All(mine.Commodities, row => Assert.Equal(row.ProducedMicro, row.SoldMicro));
        Assert.Equal(sale.SellerNetScaled, mine.Commodities.Aggregate(BigInteger.Zero, (sum, row) => sum + row.SellerNetScaled));
        Assert.Equal(sale.ProducedGoodsMicro, mine.Commodities.Concat(theirs.Commodities).Aggregate(0UL, (sum, row) => sum + row.ReceivedMicro));
        Assert.Equal(mine.Commodities.Aggregate(0UL, (sum, row) => sum + row.ExportedMicro),
            theirs.Commodities.Aggregate(0UL, (sum, row) => sum + row.ImportedMicro));
        if (remote) Assert.Contains(mine.Commodities, row => row.ExportedMicro > 0UL);
        else Assert.All(mine.Commodities.Concat(theirs.Commodities), row => { Assert.Equal(0UL, row.ExportedMicro); Assert.Equal(0UL, row.ImportedMicro); });
        Assert.All(mine.Commodities, row => Assert.Equal(prices.ObservedPrice(node, row.Commodity), row.LocalPriceMicro));
        Assert.Throws<InvalidOperationException>(() => host.GetLastClosedLocalEconomics(new CivilizationId(uint.MaxValue), node));
        Assert.Equal(receipt.Hash, host.StateHash);
    }

    [Fact]
    public void R2289SettledLocalPricesDeduplicateSharedMarketsAndPreserveMissingVersusZero()
    {
        var (_, worker, destination, _, _, _) = Fixture();
        var node = worker.TacticalTileId!.Value;
        var commodity = worker.Commodity;
        FoundationPhysicalEconomicAccountingLine Line(ulong ordinal, PhysicalTacticalTileId buyer, ulong price) =>
            new(ordinal, worker.Owner, worker.Owner, node, buyer, commodity, 1UL, price,
                BigInteger.Zero, BigInteger.Zero, BigInteger.Zero, BigInteger.Zero, BigInteger.Zero);
        var lines = new[] { Line(1, node, 2_000_000UL), Line(2, node, 2_000_000UL), Line(3, destination, 0UL) };
        var snapshot = FoundationSettledLocalPriceSnapshot.FromAccounting(7UL, lines);
        Assert.Equal(2, snapshot.Prices.Count);
        Assert.Equal((ulong?)2_000_000UL, snapshot.ObservedPrice(node, commodity));
        Assert.Equal((ulong?)0UL, snapshot.ObservedPrice(destination, commodity));
        Assert.Null(snapshot.ObservedPrice(node, new CommodityId(uint.MaxValue)));
        Assert.Equal(1_000_000UL, FoundationSettledLocalPriceSnapshot.InitialReferencePriceMicro);
        Assert.True(snapshot.Identical(FoundationSettledLocalPriceSnapshot.FromAccounting(7UL, lines.Reverse())));
        Assert.False(snapshot.Identical(FoundationSettledLocalPriceSnapshot.FromAccounting(8UL, lines)));
        Assert.Throws<InvalidOperationException>(() =>
            FoundationSettledLocalPriceSnapshot.FromAccounting(7UL, lines.Append(Line(4, node, 3_000_000UL))));
        Assert.Empty(FoundationSettledLocalPriceSnapshot.FromAccounting(7UL,
            Array.Empty<FoundationPhysicalEconomicAccountingLine>()).Prices);
    }

    [Fact]
    public void R2281MarginalRevenueUsesCanonicalMarketAndPreservesOpening()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL);
        var items = crops.Values.Concat(opening.Workers.Workers.Select(w => w.Commodity)).Distinct().ToArray();
        var demand = new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => items.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r2281", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)), maxProducerPasses: 64);
        var calendar = opening.Workers.Workers.Select(w => new FoundationPersistentWorkerSlice(
            w.Id, w.TacticalTileId!.Value, 0U, 1_000_000U,
            PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned, null)).ToArray();
        var hasher = new CanonicalWorldStateHasher();
        var before = hasher.Compute(opening);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var measured = FoundationBaseMarginalRevenueEvaluator.EvaluateWithDiagnostics(
            opening, incidence, fine, policy, calendar, worker.Id, 0U, agriculture);
        timer.Stop();
        var rows = measured.Candidates;
        Assert.NotEmpty(rows);
        Assert.Equal(rows.Count + 1, measured.FinancialEvaluations);
        Console.WriteLine($"R2282_REFERENCE crops/native workers={calendar.Length} candidates={rows.Count} financial_evaluations={measured.FinancialEvaluations} elapsed_ms={timer.ElapsedMilliseconds}");
        Assert.Equal(rows.OrderByDescending(x => x.MarginalCreditScaled).ThenBy(x => x.Occupation).ThenBy(x => x.Crop).ToArray(), rows.ToArray());
        var repeated = FoundationBaseMarginalRevenueEvaluator.Evaluate(opening, incidence, fine, policy,
            calendar.Reverse().ToArray(), worker.Id, 0U, agriculture);
        Assert.Equal(rows.ToArray(), repeated.ToArray());
        var eligible = crops.Keys.Where(c => agriculture.Resolve(worker.TacticalTileId!.Value, c).WholeTurnOutput > 0)
            .Select(c => (byte)c).OrderBy(c => c).ToArray();
        Assert.Equal(eligible, rows.Where(x => x.Crop.HasValue).Select(x => x.Crop!.Value).OrderBy(c => c).ToArray());
        foreach (var row in rows)
        {
            Assert.Equal(1_000_000U, row.EffortMicro);
            Assert.Equal(BigInteger.Zero, row.BaselineCreditScaled);
            Assert.True(row.MarginalCreditScaled > 0);
        }
        Assert.Equal(before, hasher.Compute(opening));
        Assert.Equal(0UL, opening.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.All(calendar, x => Assert.Equal(PhysicalWorkerOccupation.Unassigned, x.Occupation));
        var busy = calendar.Select(x => x.Worker == worker.Id ? x with
            { Activity = PhysicalWorkerActivity.Producing, Occupation = PhysicalWorkerOccupation.Agriculture, Crop = eligible[0] } : x).ToArray();
        Assert.Throws<InvalidOperationException>(() => FoundationBaseMarginalRevenueEvaluator.Evaluate(
            opening, incidence, fine, policy, busy, worker.Id, 0U, agriculture));

        // A real producer and the remaining idle workers define one complete
        // reference calendar. Split the target's interval to verify that
        // operational effort is fractional rather than a whole worker.
        var producer = opening.Workers.Workers.First(w => w.Id != worker.Id && w.Owner == worker.Owner);
        var partial = calendar.Where(s => s.Worker != worker.Id)
            .Select(s => s.Worker == producer.Id ? s with
            { Activity = PhysicalWorkerActivity.Producing, Occupation = producer.Occupation!.Value } : s)
            .Concat(new[]
            {
                new FoundationPersistentWorkerSlice(worker.Id, worker.TacticalTileId!.Value, 0U, 600_000U,
                    PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned, 1UL),
                new FoundationPersistentWorkerSlice(worker.Id, worker.TacticalTileId!.Value, 600_000U, 400_000U,
                    PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned, null)
            }).ToArray();
        var operations = new FoundationOperationalFreightShadowPolicy(1_000_000UL, 1_000_000UL);
        timer.Restart();
        var reference = FoundationBaseMarginalRevenueEvaluator.EvaluateWithDiagnostics(
            opening, incidence, fine, policy, partial, worker.Id, 600_000U, agriculture, operations);
        timer.Stop();
        Assert.Equal(reference.Candidates.Count + 1, reference.FinancialEvaluations);
        Console.WriteLine($"R2282_REFERENCE operational workers={calendar.Length} candidates={reference.Candidates.Count} financial_evaluations={reference.FinancialEvaluations} elapsed_ms={timer.ElapsedMilliseconds}");
        var land = Assert.Single(reference.Candidates, x => x.Occupation == PhysicalWorkerOccupation.LandTransport);
        Assert.Equal(400_000U, land.EffortMicro);
        Assert.Null(land.Crop);
        int nodeIndex = (int)worker.TacticalTileId!.Value.FineStrategicCellId.Value - 1;
        bool portEligible = fine.FineElevationRaw[nodeIndex] > fine.SeaLevelRaw &&
            incidence.FineTopology.Edges.Any(e =>
                e.IncidentCellIds.Contains(worker.TacticalTileId.Value.FineStrategicCellId) &&
                fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                    (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Port);
        Assert.Equal(portEligible, reference.Candidates.Any(x => x.Occupation == PhysicalWorkerOccupation.PortOperations));

        // Independent direct use of the canonical reconciler, not an invented
        // per-edge tariff or a benefit estimated from global freight savings.
        FoundationTemporalFinancialReconciliation Reconcile(IReadOnlyList<FoundationPersistentWorkerSlice> input) =>
            FoundationTemporalFinancialReconciler.Evaluate(opening, incidence,
                FoundationTemporalEconomicTurnProjector.ProjectPersistent(opening, input, policy.Demand, agriculture),
                policy, fine, opening, operations);
        BigInteger OwnerCredit(FoundationTemporalFinancialReconciliation f)
        {
            var account = f.Accounting.Accounts.Single(a => a.Civilization == worker.Owner);
            return account.SellerNetScaled + account.RevenueTaxScaled + account.TollIncomeScaled;
        }
        var baseline = Reconcile(partial);
        Assert.Equal(OwnerCredit(baseline), land.BaselineCreditScaled);
        var frozen = FoundationFrozenMarginalRevenueEstimator.Evaluate(opening, incidence, fine, policy,
            partial, new[] { new FoundationBaseMarginalInterval(worker.Id, 600_000U) }, agriculture, operations);
        Assert.Equal(1, frozen.FinancialEvaluations);
        Assert.Equal(reference.Candidates.Select(x => (x.Occupation, x.Crop)).OrderBy(x => x.Occupation).ThenBy(x => x.Crop).ToArray(),
            frozen.Intervals.Single().Candidates.Select(x => (x.Occupation, x.Crop)).OrderBy(x => x.Occupation).ThenBy(x => x.Crop).ToArray());
        Assert.All(frozen.Intervals.Single().Candidates, x => Assert.Equal(400_000U, x.EffortMicro));
        foreach (var candidate in reference.Candidates.Where(x =>
            x.Occupation is PhysicalWorkerOccupation.LandTransport or PhysicalWorkerOccupation.PortOperations))
        {
            var modified = partial.Select(s => s.Worker == worker.Id && s.StartMicro == 600_000U
                ? s with { Occupation = candidate.Occupation } : s).ToArray();
            var direct = Reconcile(modified);
            Assert.Equal(OwnerCredit(direct), candidate.CandidateCreditScaled);
            var quotes = Assert.IsAssignableFrom<IReadOnlyList<FoundationOperationalFreightShadowEdge>>(direct.OperationalQuotes);
            Assert.NotEmpty(quotes);
            Assert.Equal(400_000UL, quotes.Aggregate(0UL, (sum, q) => checked(sum + q.OperationalServiceMicro)));
            Assert.All(quotes, q => Assert.True(q.ShadowPhysicalCostMicroPerWholeCargoUnit <= q.OriginalPhysicalCostMicroPerWholeCargoUnit));
        }
        Assert.Equal(before, hasher.Compute(opening));
        Assert.All(partial.Where(s => s.Worker == worker.Id), s => Assert.Equal(PhysicalWorkerOccupation.Unassigned, s.Occupation));
        Assert.Equal(0UL, opening.Treasury.LastSettledEconomicCycleOrdinal);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(12)]
    public void R2283FrozenBatchMatchesReferenceAndReusesOnlyEquivalentFullIdleWorkers(int workersPerCivilization)
    {
        var (world, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: workersPerCivilization);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        // Explicit homogeneous opening within each owner, not between owners.
        // Keep individual IDs and complete queue census. This exposes the
        // concentrated-opening reuse opportunity without changing live rules.
        var people = opening.Workers.Workers;
        var representatives = people.GroupBy(w => w.Owner).ToDictionary(g => g.Key, g => g.First());
        var homogeneous = people.Select(w =>
        {
            var template = representatives[w.Owner];
            return new PhysicalWorkerRuntimeRecord(w.Id, w.Owner, template.CellId,
                template.Commodity, template.OutputMicroPerTurn, template.Activity,
                template.DemandMultiplierMicro, template.TacticalTileId, template.Occupation);
        }).ToArray();
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(homogeneous,
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL);
        var items = crops.Values.Concat(homogeneous.Select(w => w.Commodity)).Distinct().ToArray();
        var demand = new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => items.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c,
                    profile == FoundationPhysicalDemandProfile.AgricultureProduction ? 1_300_000UL : 1_000_000UL))));
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r2283", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)), maxProducerPasses: 64);
        var operations = new FoundationOperationalFreightShadowPolicy(1_000_000UL, 1_000_000UL);
        var calendar = homogeneous.Select(w => new FoundationPersistentWorkerSlice(
            w.Id, w.TacticalTileId!.Value, 0U, 1_000_000U,
            PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned, null)).ToArray();
        var requests = calendar.Select(s => new FoundationBaseMarginalInterval(s.Worker, s.StartMicro)).ToArray();
        var before = new CanonicalWorldStateHasher().Compute(opening);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var batch = FoundationBaseMarginalRevenueEvaluator.EvaluateBatch(opening, incidence, fine, policy,
            calendar.Reverse().ToArray(), requests.Reverse().ToArray(), agriculture, operations);
        timer.Stop();
        Assert.Equal(requests, batch.Intervals.Select(x => x.Interval).ToArray());
        Assert.True(batch.EquivalentIntervalsReused > 0);
        var directEvaluations = 0;
        var separateTimer = System.Diagnostics.Stopwatch.StartNew();
        foreach (var entry in batch.Intervals)
        {
            var direct = FoundationBaseMarginalRevenueEvaluator.EvaluateWithDiagnostics(opening, incidence, fine, policy,
                calendar, entry.Interval.Worker, entry.Interval.StartMicro, agriculture, operations);
            Assert.Equal(direct.Candidates.ToArray(), entry.Candidates.ToArray());
            directEvaluations += direct.FinancialEvaluations;
        }
        separateTimer.Stop();
        Assert.True(batch.FinancialEvaluations < directEvaluations);
        Console.WriteLine($"R2283_BATCH workers={homogeneous.Length} reused={batch.EquivalentIntervalsReused} batch_evaluations={batch.FinancialEvaluations} separate_evaluations={directEvaluations} batch_ms={timer.ElapsedMilliseconds} separate_ms={separateTimer.ElapsedMilliseconds}");
        // Split two equivalent workers into partial intervals; they must
        // remain independently evaluated even if the economic rows match.
        var twins = homogeneous.Where(w => w.Owner == homogeneous[0].Owner).Take(2).Select(w => w.Id).ToHashSet();
        var partial = calendar.SelectMany(s => twins.Contains(s.Worker)
            ? new[] { s with { DurationMicro = 600_000U }, s with { StartMicro = 600_000U, DurationMicro = 400_000U } }
            : new[] { s }).ToArray();
        var partialRequests = twins.OrderBy(id => id.Value)
            .Select(id => new FoundationBaseMarginalInterval(id, 600_000U)).ToArray();
        var partialBatch = FoundationBaseMarginalRevenueEvaluator.EvaluateBatch(opening, incidence, fine, policy,
            partial, partialRequests, agriculture, operations);
        Assert.Equal(0, partialBatch.EquivalentIntervalsReused);
        foreach (var entry in partialBatch.Intervals)
        {
            var direct = FoundationBaseMarginalRevenueEvaluator.Evaluate(opening, incidence, fine, policy,
                partial, entry.Interval.Worker, entry.Interval.StartMicro, agriculture, operations);
            Assert.Equal(direct.ToArray(), entry.Candidates.ToArray());
        }
        Assert.Throws<ArgumentException>(() => FoundationBaseMarginalRevenueEvaluator.EvaluateBatch(
            opening, incidence, fine, policy, calendar, new[] { requests[0], requests[0] }, agriculture, operations));
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(opening));
        Assert.Equal(0UL, opening.Treasury.LastSettledEconomicCycleOrdinal);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(12)]
    public void R2284BoundedReferenceMeasuresHeterogeneousWorkersWithoutPartialRankings(int workersPerCivilization)
    {
        var (world, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: workersPerCivilization);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        // Deliberately unique economic facts even at the same node.
        // Native roles/commodities remain authentic to the test scenario.
        var workers = opening.Workers.Workers.Select(w => new PhysicalWorkerRuntimeRecord(
            w.Id, w.Owner, w.CellId, w.Commodity, checked(1_000_000UL + 10_000UL * w.Id.Value),
            w.Activity, w.DemandMultiplierMicro, w.TacticalTileId, w.Occupation)).ToArray();
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(workers,
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL);
        var items = crops.Values.Concat(workers.Select(w => w.Commodity)).Distinct().ToArray();
        var demand = new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => items.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r2284", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)), maxProducerPasses: 64);
        var operations = new FoundationOperationalFreightShadowPolicy(1_000_000UL, 1_000_000UL);
        var calendar = workers.Select(w => new FoundationPersistentWorkerSlice(
            w.Id, w.TacticalTileId!.Value, 0U, 1_000_000U,
            PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned, null)).ToArray();
        var requests = calendar.Select(s => new FoundationBaseMarginalInterval(s.Worker, s.StartMicro)).ToArray();
        var before = new CanonicalWorldStateHasher().Compute(opening);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var exact = FoundationBaseMarginalRevenueEvaluator.EvaluateBatch(opening, incidence, fine, policy,
            calendar, requests, agriculture, operations);
        watch.Stop();
        long exactMs = watch.ElapsedMilliseconds;
        watch.Restart();
        var estimate = FoundationFrozenMarginalRevenueEstimator.Evaluate(opening, incidence, fine, policy,
            calendar.Reverse().ToArray(), requests.Reverse().ToArray(), agriculture, operations);
        watch.Stop();
        long estimateMs = watch.ElapsedMilliseconds;
        Assert.False(estimate.IsCommitted);
        Assert.Equal(1, estimate.FinancialEvaluations);
        Assert.Equal(requests, estimate.Intervals.Select(x => x.Interval).ToArray());
        int comparable = 0, agreement = 0;
        BigInteger regret = BigInteger.Zero, opportunity = BigInteger.Zero;
        foreach (var interval in estimate.Intervals)
        {
            var reference = exact.Intervals.Single(x => x.Interval == interval.Interval).Candidates;
            Assert.Equal(reference.Select(x => (x.Occupation, x.Crop)).OrderBy(x => x.Occupation).ThenBy(x => x.Crop).ToArray(),
                interval.Candidates.Select(x => (x.Occupation, x.Crop)).OrderBy(x => x.Occupation).ThenBy(x => x.Crop).ToArray());
            if (reference.Count == 0) continue;
            comparable++;
            var first = interval.Candidates[0];
            var selected = reference.Single(x => x.Occupation == first.Occupation && x.Crop == first.Crop);
            var best = BigInteger.Max(BigInteger.Zero, reference[0].MarginalCreditScaled);
            var achieved = first.EstimatedCreditDeltaScaled > 0 ? selected.MarginalCreditScaled : BigInteger.Zero;
            if (achieved == best) agreement++;
            regret += best - achieved;
            opportunity += best;
        }
        Console.WriteLine($"R2285_FROZEN workers={workers.Length} solves={estimate.FinancialEvaluations} trees={estimate.RouteTreesBuilt} elapsed_ms={estimateMs} comparable={comparable} exact_best_matches={agreement} regret_scaled={regret} opportunity_scaled={opportunity}");
        var repeated = FoundationFrozenMarginalRevenueEstimator.Evaluate(opening, incidence, fine, policy,
            calendar, requests, agriculture, operations);
        foreach (var row in estimate.Intervals)
            Assert.Equal(row.Candidates.ToArray(), repeated.Intervals.Single(x => x.Interval == row.Interval).Candidates.ToArray());
        Assert.Equal(0, exact.EquivalentIntervalsReused);
        Assert.Equal(0, exact.DeferredIntervals);
        Assert.Equal(1 + exact.Intervals.Sum(x => x.Candidates.Count), exact.FinancialEvaluations);
        const int budget = 18;
        watch.Restart();
        var limited = FoundationBaseMarginalRevenueEvaluator.EvaluateBatch(opening, incidence, fine, policy,
            calendar.Reverse().ToArray(), requests.Reverse().ToArray(), agriculture, operations, budget);
        watch.Stop();
        Assert.InRange(limited.FinancialEvaluations, 1, budget);
        Assert.InRange(limited.DeferredIntervals, 1, requests.Length - 1);
        Assert.Equal(requests, limited.Intervals.Select(x => x.Interval).ToArray());
        foreach (var row in limited.Intervals)
        {
            if (row.DeferredByBudget) Assert.Empty(row.Candidates);
            else Assert.Equal(exact.Intervals.Single(x => x.Interval == row.Interval).Candidates.ToArray(),
                row.Candidates.ToArray());
        }
        Console.WriteLine($"R2284_HETEROGENEOUS workers={workers.Length} exact_solves={exact.FinancialEvaluations} exact_ms={exactMs} budget={budget} bounded_solves={limited.FinancialEvaluations} bounded_ms={watch.ElapsedMilliseconds} deferred={limited.DeferredIntervals}");
        var zero = FoundationBaseMarginalRevenueEvaluator.EvaluateBatch(opening, incidence, fine, policy,
            calendar, requests, agriculture, operations, 0);
        Assert.Equal(0, zero.FinancialEvaluations);
        Assert.Equal(exact.Intervals.Count(x => x.Candidates.Count > 0), zero.DeferredIntervals);
        Assert.All(zero.Intervals, x => Assert.Empty(x.Candidates));
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(opening));
        Assert.Equal(0UL, opening.Treasury.LastSettledEconomicCycleOrdinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void R2286ExperimentalAutomaticBaseUsesOnlyAvailableSuffixAndReplaysCollectively(bool localPriceAllocation)
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var crossing = incidence.FineTopology.Edges.First(e =>
            e.IncidentCellIds.Contains(worker.TacticalTileId!.Value.FineStrategicCellId) &&
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        var own = opening.Workers.Workers.Where(w => w.Owner == worker.Owner).ToArray();
        var second = own.First(w => w.Id != worker.Id);
        var manual = own.Single(w => w.Id != worker.Id && w.Id != second.Id);
        // Other workers provide real demand but no independent native output.
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
            w.WithTacticalLocationAndActivity(w.TacticalTileId!.Value, w.CellId, PhysicalWorkerActivity.Other)),
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL);
        var demand = new FoundationActivityCommodityDemandPolicy(crops.Values.ToArray(),
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => crops.Values.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r2286", crops.Values.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)), maxProducerPasses: 64);
        var movement = new FoundationGroundEdgeTravelTimePolicy(1_400_000UL);
        var phase = new FoundationTemporalCollectiveTurnPhase(demo.Session.GeneratedWorld, incidence,
            movement, policy, fine, signature, persistentMoneyMicroPerWholeWork: 1_000_000UL,
            agriculture: agriculture, enableExperimentalAutomaticBase: true,
            enableLocalPriceAllocation: localPriceAllocation);
        var disabled = new FoundationTemporalCollectiveTurnPhase(demo.Session.GeneratedWorld, incidence,
            movement, policy, fine, signature, persistentMoneyMicroPerWholeWork: 1_000_000UL,
            agriculture: agriculture);
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var automatic = new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Automatic);
        var manualCrop = (byte)4;
        var manualBase = new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Agriculture, manualCrop);
        var commands = new ISimulationCommand[]
        {
            new FoundationPersistentOrderEditCommand(new CommandId(context.Turn, 1UL),
                new FoundationPersistentOrderEdit(worker.Owner, worker.Id, FoundationPersistentOrderEditKind.SetBaseActivity, BaseActivity: automatic)),
            new FoundationPersistentOrderEditCommand(new CommandId(context.Turn, 2UL),
                new FoundationPersistentOrderEdit(second.Owner, second.Id, FoundationPersistentOrderEditKind.SetBaseActivity, BaseActivity: automatic)),
            new FoundationPersistentOrderEditCommand(new CommandId(context.Turn, 3UL),
                new FoundationPersistentOrderEdit(manual.Owner, manual.Id, FoundationPersistentOrderEditKind.SetBaseActivity, BaseActivity: manualBase)),
            new FoundationFundedWorkerIntentCommand(new CommandId(context.Turn, 4UL), worker.Owner, edge,
                600_000UL, new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) })
        };
        var before = new CanonicalWorldStateHasher().Compute(opening);
        var input = new TurnResolutionInput(opening, commands, context);
        Assert.Throws<InvalidOperationException>(() => disabled.Resolve(input, opening));
        var resolved = phase.Resolve(input, opening);
        var timeline = Assert.Single(resolved.Events.OfType<FoundationPersistentWorkerTurnEvent>());
        var first = timeline.Slices.Where(x => x.Worker == worker.Id).ToArray();
        Assert.Equal(2, first.Length);
        Assert.Equal(600_000U, first[0].DurationMicro);
        Assert.NotNull(first[0].ProjectId);
        Assert.Equal(600_000U, first[1].StartMicro);
        Assert.Equal(400_000U, first[1].DurationMicro);
        Assert.Equal(PhysicalWorkerActivity.Producing, first[1].Activity);
        Assert.Null(first[1].ProjectId);
        var full = Assert.Single(timeline.Slices, x => x.Worker == second.Id);
        Assert.Equal(1_000_000U, full.DurationMicro);
        Assert.Equal(PhysicalWorkerActivity.Producing, full.Activity);
        Assert.All(timeline.Slices.Where(x => x.Worker == manual.Id), x =>
        {
            Assert.Equal(PhysicalWorkerActivity.Producing, x.Activity);
            Assert.Equal(manualCrop, x.Crop);
        });
        Assert.All(timeline.Slices.GroupBy(x => x.Worker), g => Assert.Equal(1_000_000UL,
            g.Aggregate(0UL, (sum, x) => sum + x.DurationMicro)));
        Assert.Equal(automatic, resolved.ResultingWorldState.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).BaseActivity);
        Assert.Equal(1UL, resolved.ResultingWorldState.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.True(resolved.ResultingWorldState.Constructions.Projects.Single().IsActivated);
        var replay = phase.ReplayPersistentJournal(opening, resolved.EventLog, context);
        var hasher = new CanonicalWorldStateHasher();
        Assert.Equal(hasher.Compute(resolved.ResultingWorldState), hasher.Compute(replay));
        Assert.Equal(before, hasher.Compute(opening));
        Assert.Null(FoundationLocalBaseCalendarPlanner.ReadHistory(opening));
        var firstState = resolved.ResultingWorldState;
        var history = FoundationLocalBaseCalendarPlanner.ReadHistory(firstState);
        if (!localPriceAllocation)
        {
            Assert.Null(history);
            Assert.Equal(CanonicalWorldStateHasher.BaseActivityFormatVersion, hasher.Compute(firstState).FormatVersion);
            return;
        }
        Assert.Equal(CanonicalWorldStateHasher.LocalPriceHistoryFormatVersion, hasher.Compute(firstState).FormatVersion);
        Assert.NotNull(history);
        var firstPrices = Assert.Single(resolved.Events.OfType<FoundationTemporalSalesSettledEvent>()).AuditedLocalPrices!;
        Assert.NotEmpty(firstPrices.Prices);
        Assert.Equal(firstPrices.Prices.Select(p => new CivilizationObservedMarketPrice(p.Node, p.Commodity, p.PriceMicro, 1UL)).ToArray(),
            history!.ToArray());
        Assert.Equal(history.ToArray(), FoundationLocalBaseCalendarPlanner.ReadHistory(replay)!.ToArray());

        // The next close uses the previous immutable state as the input.
        // Verify retained and overwritten observations, not just the ordinal.
        var nextContext = new SimulationContext(new TurnNumber(2UL), new SimulationSeed(712UL));
        var nextInput = new TurnResolutionInput(firstState, Array.Empty<ISimulationCommand>(), nextContext);
        var next = phase.Resolve(nextInput, firstState);
        var nextPrices = Assert.Single(next.Events.OfType<FoundationTemporalSalesSettledEvent>()).AuditedLocalPrices!;
        var expectedHistory = history.ToDictionary(p => (p.Node, p.Commodity));
        foreach (var p in nextPrices.Prices)
            expectedHistory[(p.Node, p.Commodity)] = new CivilizationObservedMarketPrice(p.Node, p.Commodity, p.PriceMicro, 2UL);
        var nextHistory = FoundationLocalBaseCalendarPlanner.ReadHistory(next.ResultingWorldState)!;
        Assert.Equal(expectedHistory.Count, nextHistory.Count);
        Assert.All(nextHistory, p => Assert.Equal(expectedHistory[(p.Node, p.Commodity)], p));
        Assert.All(history, p => Assert.Equal(1UL, p.ObservedCycleOrdinal));
        Assert.Equal(hasher.Compute(next.ResultingWorldState),
            hasher.Compute(phase.ReplayPersistentJournal(firstState, next.EventLog, nextContext)));

    }

    [Theory]
    [InlineData("legacy", 3)]
    [InlineData("local-fixed-point", 2)]
    [InlineData("manual-fixed-point", 2)]
    [InlineData("local-progressive", 6)]
    [InlineData("manual-progressive", 6)]
    public void R22811ACompareDistributionContractsAfterTravel(string mode, int turns)
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        // Other workers provide real demand but no independent native output.
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
            w.WithTacticalLocationAndActivity(w.TacticalTileId!.Value, w.CellId, PhysicalWorkerActivity.Other)),
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL);
        var demand = new FoundationActivityCommodityDemandPolicy(crops.Values.ToArray(),
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => crops.Values.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        bool progressive = mode.EndsWith("-progressive", StringComparison.Ordinal);
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r2287", crops.Values.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)), maxProducerPasses: 64, useTemporalProgressiveDistribution: progressive);
        Assert.Equal(64, policy.MaxProducerPasses);
        var movement = new FoundationGroundEdgeTravelTimePolicy(1_400_000UL);
        // Same physical prices, demand, freight and accounting; the
        // distribution contract is selected before the turn, never on failure.
        FoundationTemporalCollectiveTurnPhase NewPhase(bool? alternate = null) => new(demo.Session.GeneratedWorld, incidence,
            movement, alternate.HasValue ? new FoundationAuthoritativeEconomicSettlementPolicy(demand, policy.Cargo,
                policy.TaxRates, maxProducerPasses: 64, useTemporalProgressiveDistribution: alternate.Value) : policy,
            fine, signature, persistentMoneyMicroPerWholeWork: 1_000_000UL,
            agriculture: agriculture, enableExperimentalAutomaticBase: true,
            enableLocalPriceAllocation: mode != "legacy");
        // Select a real traversable land arrival with positive agricultural
        // yield, not an arbitrary tile or a preselected market outcome.
        var candidate = (from w in opening.Workers.Workers
            let source = w.TacticalTileId!.Value
            from crossing in incidence.FineTopology.Edges
            where crossing.IncidentCellIds.Contains(source.FineStrategicCellId) &&
                fine.CrossingAtIndices((int)crossing.IncidentCellIds[0].Value - 1,
                    (int)crossing.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground
            let destination = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
                crossing.IncidentCellIds.Single(n => n != source.FineStrategicCellId))
            from crop in crops.Keys
            where agriculture.Resolve(source, crop).WholeTurnOutput > 0 &&
                agriculture.Resolve(destination, crop).WholeTurnOutput > 0
            orderby w.Id != worker.Id, w.Id.Value, destination.FineStrategicCellId.Value, (byte)crop
            select (Worker: w, Source: source, Destination: destination, Crop: crop)).First();
        worker = candidate.Worker;
        var own = opening.Workers.Workers.Where(w => w.Owner == worker.Owner).ToArray();
        var automatic = new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Automatic);
        var fixedManual = new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual,
            PhysicalWorkerOccupation.Agriculture, (byte)candidate.Crop);
        var hash = new CanonicalWorldStateHasher();
        var openingHash = hash.Compute(opening);

        BigInteger Run()
        {
            var state = opening;
            BigInteger cumulative = BigInteger.Zero;
            bool auto = !mode.StartsWith("manual", StringComparison.Ordinal);
            for (ulong turn = 1; turn <= (ulong)turns; turn++)
            {
                var context = new SimulationContext(new TurnNumber(turn), new SimulationSeed(712UL));
                var commands = new List<ISimulationCommand>();
                if (turn == 1UL)
                {
                    foreach (var person in own)
                        commands.Add(new FoundationPersistentOrderEditCommand(
                            new CommandId(context.Turn, (ulong)commands.Count + 1UL),
                            new FoundationPersistentOrderEdit(person.Owner, person.Id,
                                FoundationPersistentOrderEditKind.SetBaseActivity,
                                BaseActivity: auto ? automatic : fixedManual)));
                    commands.Add(new FoundationPersistentOrderEditCommand(
                        new CommandId(context.Turn, (ulong)commands.Count + 1UL),
                        new FoundationPersistentOrderEdit(worker.Owner, worker.Id,
                            FoundationPersistentOrderEditKind.Insert, Index: 0,
                            OrderKind: FoundationWorkerOrderKind.Move, Destination: candidate.Destination)));
                }
                var before = hash.Compute(state);
                var input = new TurnResolutionInput(state, commands.ToArray(), context);
                var activePhase = NewPhase();
                // Manual fixed-point now converges with climate-limited crop output;
                // the legacy and local fixed-point rejection witnesses remain.
                if (!progressive && mode != "manual-fixed-point" && turn == (ulong)turns)
                {
                    var error = Assert.Throws<InvalidOperationException>(() => activePhase.Resolve(input, state));
                    Assert.Contains("stable full-pass fixed point", error.Message);
                    Assert.Equal(before, hash.Compute(state));
                    Assert.Equal(turn - 1UL, state.Treasury.LastSettledEconomicCycleOrdinal);
                    Console.WriteLine($"R22811A_FIXED_POINT_REJECTED mode={mode} turn={turn} {error.Message}");
                    return cumulative;
                }
                var timer = System.Diagnostics.Stopwatch.StartNew();
                TurnResolutionResult resolved;
                try { resolved = activePhase.Resolve(input, state); }
                catch (InvalidOperationException ex)
                {
                    Assert.Equal(before, hash.Compute(state));
                    Assert.Equal(turn - 1UL, state.Treasury.LastSettledEconomicCycleOrdinal);
                    Console.WriteLine($"R22811A_CLOSE_REJECTED mode={mode} turn={turn} {ex.Message}");
                    throw;
                }
                timer.Stop();
                var next = resolved.ResultingWorldState;
                var timeline = Assert.Single(resolved.Events.OfType<FoundationPersistentWorkerTurnEvent>());
                var sale = Assert.Single(resolved.Events.OfType<FoundationTemporalSalesSettledEvent>());
                Assert.Equal(progressive, sale.UsedProgressiveDistribution);
                Assert.Equal(turn, sale.EconomicCycleOrdinal);
                Assert.Equal(turn, next.Treasury.LastSettledEconomicCycleOrdinal);
                Assert.True(sale.ProducedGoodsMicro > 0UL);
                Assert.Equal(sale.GrossSalesScaled, sale.TotalCivilizationCreditsScaled + sale.PhysicalFreightScaled);
                Assert.Equal(state.Workers.Workers.Count, timeline.Slices.Select(x => x.Worker).Distinct().Count());
                foreach (var group in timeline.Slices.GroupBy(x => x.Worker))
                {
                    uint cursor = 0;
                    foreach (var slice in group.OrderBy(x => x.StartMicro))
                    {
                        Assert.Equal(cursor, slice.StartMicro);
                        cursor += slice.DurationMicro;
                    }
                    Assert.Equal(1_000_000U, cursor);
                }
                foreach (var credit in sale.Credits)
                    Assert.Equal(state.Treasury.Get(credit.Civilization).CashScaled + credit.CashCreditScaled,
                        next.Treasury.Get(credit.Civilization).CashScaled);
                var slices = timeline.Slices.Where(x => x.Worker == worker.Id).OrderBy(x => x.StartMicro).ToArray();
                if (turn == 1UL)
                {
                    Assert.All(slices, x =>
                    {
                        Assert.Equal(candidate.Source, x.Node);
                        Assert.Equal(PhysicalWorkerActivity.Traveling, x.Activity);
                    });
                    Assert.Equal(400_000UL, Assert.Single(next.EdgeTravels.Pending, x => x.Worker == worker.Id).RemainingMicro);
                }
                else
                {
                    Assert.DoesNotContain(next.EdgeTravels.Pending, x => x.Worker == worker.Id);
                    Assert.Empty(next.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).Orders);
                    Assert.Equal(candidate.Destination, next.Workers.Workers.Single(w => w.Id == worker.Id).TacticalTileId);
                    if (turn == 2UL)
                    {
                        Assert.Equal(400_000L, slices.Where(x => x.Activity == PhysicalWorkerActivity.Traveling).Sum(x => (long)x.DurationMicro));
                        Assert.Equal(600_000L, slices.Where(x => x.Node == candidate.Destination).Sum(x => (long)x.DurationMicro));
                    }
                    else Assert.All(slices, x => Assert.Equal(candidate.Destination, x.Node));
                    Assert.Contains(slices, x => x.Node == candidate.Destination && x.Activity == PhysicalWorkerActivity.Producing);
                }
                Assert.All(next.WorkerOrders.Queues.Where(q => q.Owner == worker.Owner),
                    q => Assert.Equal(auto ? automatic : fixedManual, q.BaseActivity));
                if (!auto)
                    Assert.All(timeline.Slices.Where(x => own.Any(w => w.Id == x.Worker) && x.Activity == PhysicalWorkerActivity.Producing),
                        x => Assert.Equal((byte)candidate.Crop, x.Crop));
                Assert.Equal(hash.Compute(next), hash.Compute(NewPhase().ReplayPersistentJournal(state, resolved.EventLog, context)));
                Assert.Equal(before, hash.Compute(state));
                if (progressive && turn == 1UL)
                {
                    // A different policy cannot replay this sale, even if its
                    // accounting happens to match on this opening.
                    Assert.Throws<InvalidOperationException>(() => NewPhase(false).ReplayPersistentJournal(state, resolved.EventLog, context));
                    // Direct test-only check of the certificate. The production
                    // path and per-turn measurements never perform this solve.
                    var projected = FoundationTemporalEconomicTurnProjector.ProjectPersistent(state, timeline.Slices, demand, agriculture);
                    var diagnostic = FoundationTemporalFinancialReconciler.Evaluate(state, incidence, projected, policy, fine, state);
                    Assert.False(diagnostic.Distribution.StableUnderOneFullCanonicalPass);
                    Assert.Equal(0, diagnostic.Distribution.Passes);
                    Assert.Equal(sale.ProducedGoodsMicro, diagnostic.Distribution.AllocationAudit.TotalAllocatedGoodsMicro);
                    Assert.Equal(sale.GrossSalesScaled, diagnostic.Accounting.GrossSalesScaled);
                }
                if (auto && turn == 2UL)
                {
                    // Forged available effort must fail independent replay,
                    // even with unchanged event IDs and stated final hash.
                    var forged = timeline.Slices.ToArray();
                    int index = Array.FindIndex(forged, x => x.Worker == worker.Id && x.Node == candidate.Destination);
                    forged[index] = forged[index] with { DurationMicro = forged[index].DurationMicro - 1U };
                    var events = resolved.Events.Select(e => e is FoundationPersistentWorkerTurnEvent ? timeline with { Slices = forged } : e).ToArray();
                    var log = new SimulationEventLog(events.Select((e, i) =>
                        new SimulationEventLogEntry((ulong)i + 1UL, e, true, true)).ToArray());
                    Assert.ThrowsAny<Exception>(() => activePhase.ReplayPersistentJournal(state, log, context));
                }
                if (mode != "legacy")
                {
                    var evidence = sale.AuditedLocalPrices!;
                    var oldHistory = FoundationLocalBaseCalendarPlanner.ReadHistory(state)
                        ?? Array.Empty<CivilizationObservedMarketPrice>();
                    var expected = oldHistory.ToDictionary(p => (p.Node, p.Commodity));
                    foreach (var p in evidence.Prices)
                        expected[(p.Node, p.Commodity)] = new CivilizationObservedMarketPrice(
                            p.Node, p.Commodity, p.PriceMicro, turn);
                    var history = FoundationLocalBaseCalendarPlanner.ReadHistory(next)!;
                    Assert.Equal(expected.Count, history.Count);
                    Assert.All(history, p => Assert.Equal(expected[(p.Node, p.Commodity)], p));
                    Assert.Equal(CanonicalWorldStateHasher.LocalPriceHistoryFormatVersion,
                        hash.Compute(next).FormatVersion);
                    Assert.All(oldHistory, p => Assert.True(p.ObservedCycleOrdinal < turn));
                    Console.WriteLine($"R22811A_PRICES mode={mode} turn={turn} observed={evidence.Prices.Count} retained={history.Count - evidence.Prices.Count}");
                }
                // No new financial reconciliation for diagnostics. Record
                // actual committed results and wall time of the real close.
                var ownerCredit = sale.Credits.Single(x => x.Civilization == worker.Owner).CashCreditScaled;
                cumulative += ownerCredit;
                var roles = timeline.Slices.Where(x => own.Any(w => w.Id == x.Worker))
                    .GroupBy(x => (x.Occupation, x.Crop))
                    .Select(g => $"{g.Key.Occupation}/{g.Key.Crop}:{g.Sum(x => (long)x.DurationMicro)}");
                Console.WriteLine($"R22811A_COLLECTIVE mode={mode} turn={turn} owner_credit_scaled={ownerCredit} goods_micro={sale.ProducedGoodsMicro} roles={string.Join(",", roles)} elapsed_ms={timer.ElapsedMilliseconds} cumulative_credit_scaled={cumulative}");
                state = next;
            }
            return cumulative;
        }
        var total = Run();
        Console.WriteLine($"R22811A_TOTAL mode={mode} requested_turns={turns} owner_credit_scaled={total}");
        Assert.Equal(openingHash, hash.Compute(opening));
    }

    [Fact]
    public void R22813C1SafeRouteBoundIncludesFinalSupplyAndTaxWithoutChangingPrice()
    {
        // Final worst case P=1/2 when four units are delivered against one.
        // A 0.45 route is just affordable after 10% tax, a more expensive one is not.
        Assert.True(FoundationPhysicalMarginalMarketDistributor.IsSafeAtFinalSupplyBound(
            1_000_000UL, 4_000_000UL, new BigInteger(450_000UL) * 1_000_000UL, 1_000U));
        Assert.False(FoundationPhysicalMarginalMarketDistributor.IsSafeAtFinalSupplyBound(
            1_000_000UL, 4_000_000UL, new BigInteger(450_001UL) * 1_000_000UL, 1_000U));
        Assert.True(FoundationPhysicalMarginalMarketDistributor.IsSafeAtFinalSupplyBound(
            1_000_000UL, 1_000_000UL, new BigInteger(450_001UL) * 1_000_000UL, 1_000U));
        Assert.True(FoundationPhysicalMarginalMarketDistributor.IsSafeAtFinalSupplyBound(
            1_000_000UL, 4_000_000UL, BigInteger.Zero, 10_000U));
    }

    [Fact]
    public void R2317BoundedCapacityIsExactAndReservesLocalSupply()
    {
        var freight = new BigInteger(2_351_599UL) * 1_000_000UL;
        ulong cap = FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(500_001UL, freight, 1_000U);
        Assert.True(cap > 50_000UL && cap < 1_618_192UL);
        Assert.True(FoundationPhysicalMarginalMarketDistributor.IsSafeAtFinalSupplyBound(500_001UL, cap, freight, 1_000U));
        Assert.False(FoundationPhysicalMarginalMarketDistributor.IsSafeAtFinalSupplyBound(500_001UL, cap + 1UL, freight, 1_000U));
        Assert.Equal(0UL, FoundationPhysicalMarginalMarketDistributor.RemainingSafeCapacity(cap, 0UL, cap));
        Assert.Equal(cap - 30_000UL, FoundationPhysicalMarginalMarketDistributor.RemainingSafeCapacity(cap, 10_000UL, 20_000UL));
        Assert.Equal(0UL, FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(500_001UL, freight, 10_000U));
        Assert.Equal(ulong.MaxValue, FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(500_001UL, BigInteger.Zero, 10_000U));
    }

    [Fact]
    public void R22813LocalBasicResourcesUseDistinctCommoditiesAndActualEffort()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var wood = new CommodityId(100U);
        var stone = new CommodityId(101U);
        var basic = BasicResourceFixtureAt(fine, incidence, crops, worker.TacticalTileId!.Value, wood, stone);
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 1_000_000UL, basic);
        var items = crops.Values.Append(wood).Append(stone).ToArray();
        var demand = new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => items.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r22813", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            world.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)));
        var node = worker.TacticalTileId!.Value;
        Assert.Equal(FoundationFineSurfaceKind.Land, fine.SurfaceAtIndex((int)node.FineStrategicCellId.Value - 1));
        var pair = world.Workers.Workers.Where(w => w.Owner == worker.Owner).OrderBy(w => w.Id.Value).Take(2).ToArray();
        Assert.Equal(2, pair.Length);
        var roster = world.Workers.Workers.Select(w => pair.Any(p => p.Id == w.Id)
            ? new PhysicalWorkerRuntimeRecord(w.Id, w.Owner, worker.CellId, w.Commodity, w.OutputMicroPerTurn,
                PhysicalWorkerActivity.Other, w.DemandMultiplierMicro, node, PhysicalWorkerOccupation.Unassigned) : w).ToArray();
        var opening = world.WithWorkers(new PhysicalWorkerRuntimeState(roster,
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        var calendar = roster.Select(w => new FoundationPersistentWorkerSlice(w.Id, w.TacticalTileId!.Value, 0U,
            1_000_000U, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned, null)).ToArray();
        var requests = pair.Select(w => new FoundationBaseMarginalInterval(w.Id, 0U)).ToArray();
        var planned = FoundationLocalBaseCalendarPlanner.Plan(opening, incidence, fine, policy, calendar, requests, agriculture);
        Assert.Equal(PhysicalWorkerOccupation.Forestry, planned.Single(s => s.Worker == pair[0].Id).Occupation);
        Assert.Equal(PhysicalWorkerOccupation.Mining, planned.Single(s => s.Worker == pair[1].Id).Occupation);
        Assert.Equal(planned, FoundationLocalBaseCalendarPlanner.Plan(opening, incidence, fine, policy,
            calendar.Reverse().ToArray(), requests.Reverse().ToArray(), agriculture));
        var actual = FoundationTemporalEconomicTurnProjector.ProjectPersistent(opening, planned, demand, agriculture);
        Assert.Equal(2, actual.Production.Count);
        Assert.Equal(6_000_000UL, Assert.Single(actual.Production, p => p.Commodity == wood).ProducedMicro);
        Assert.Equal(5_000_000UL, Assert.Single(actual.Production, p => p.Commodity == stone).ProducedMicro);
        Assert.DoesNotContain(wood, agriculture.Commodities);
        Assert.DoesNotContain(stone, agriculture.Commodities);
        var selected = planned.Single(s => s.Worker == pair[0].Id);
        var residual = planned.Where(s => s.Worker != selected.Worker).Append(selected with { StartMicro = 400_000U, DurationMicro = 600_000U })
            .Append(selected with { DurationMicro = 400_000U, Activity = PhysicalWorkerActivity.Other, Occupation = PhysicalWorkerOccupation.Unassigned }).ToArray();
        var partial = FoundationTemporalEconomicTurnProjector.ProjectPersistent(opening, residual, demand, agriculture);
        Assert.Equal(3_600_000UL, Assert.Single(partial.Production, p => p.Commodity == wood).ProducedMicro);
        Assert.Equal(600_000U, Assert.Single(partial.Production, p => p.Commodity == wood).EffortMicro);
    }

    [Fact]
    public void R22812ExperimentalHostPublishesSixCollectiveTurnsAndPreservesPrivateOrders()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        // Adopt the signed fine world while the original worker census
        // still has the same identity as the session's opening census.
        demo.Session.AcceptFineFirstOpening(opening, incidence, fine, signature);
        // Other workers provide real demand but no independent native output.
        // This fixture-only activity change is a same-world snapshot update,
        // not part of the signed world adoption.
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
            w.WithTacticalLocationAndActivity(w.TacticalTileId!.Value, w.CellId, PhysicalWorkerActivity.Other)),
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        demo.Session.AcceptSnapshot(opening);
        Assert.Same(opening, demo.Session.Snapshot);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL);
        var demand = new FoundationActivityCommodityDemandPolicy(crops.Values.ToArray(),
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => crops.Values.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        const bool progressive = true;
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r2287", crops.Values.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)), maxProducerPasses: 64, useTemporalProgressiveDistribution: progressive);
        Assert.Equal(64, policy.MaxProducerPasses);
        var movement = new FoundationGroundEdgeTravelTimePolicy(1_400_000UL);
        // Select a real traversable land arrival with positive agricultural
        // yield, not an arbitrary tile or a preselected market outcome.
        var candidate = (from w in opening.Workers.Workers
            let source = w.TacticalTileId!.Value
            from crossing in incidence.FineTopology.Edges
            where crossing.IncidentCellIds.Contains(source.FineStrategicCellId) &&
                fine.CrossingAtIndices((int)crossing.IncidentCellIds[0].Value - 1,
                    (int)crossing.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground
            let destination = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
                crossing.IncidentCellIds.Single(n => n != source.FineStrategicCellId))
            from crop in crops.Keys
            where agriculture.Resolve(source, crop).WholeTurnOutput > 0 &&
                agriculture.Resolve(destination, crop).WholeTurnOutput > 0
            orderby w.Id != worker.Id, w.Id.Value, destination.FineStrategicCellId.Value, (byte)crop
            select (Worker: w, Source: source, Destination: destination, Crop: crop)).First();
        worker = candidate.Worker;
        var own = opening.Workers.Workers.Where(w => w.Owner == worker.Owner).ToArray();
        var automatic = new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Automatic);
        var foreign = opening.Civilizations.Civilizations.Single(c => c != worker.Owner);
        var fixedPolicy = new FoundationAuthoritativeEconomicSettlementPolicy(demand, policy.Cargo,
            policy.TaxRates, maxProducerPasses: 64);
        FoundationTacticalHumanAiTurnHost CreateHost(FoundationAuthoritativeEconomicSettlementPolicy selected, bool enabled = false) =>
            new(demo.Session, incidence, opening.Civilizations.Civilizations,
                new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy>(),
                enableMonetaryInfrastructure: true, settlementPolicy: selected,
                fineGeography: fine, fineSignature: signature, physicalTravelPolicy: movement,
                constructionMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
                enableExperimentalLocalEconomy: enabled);
        Assert.Throws<InvalidOperationException>(() => CreateHost(policy));
        Assert.Throws<InvalidOperationException>(() => CreateHost(fixedPolicy, true));
        var disabled = CreateHost(fixedPolicy);
        Assert.False(disabled.ExperimentalLocalEconomyEnabled);
        Assert.Throws<InvalidOperationException>(() => disabled.QueueHumanBaseActivity(worker.Owner, worker.Id, automatic));

        var host = CreateHost(policy, true);
        Assert.True(host.ExperimentalLocalEconomyEnabled);
        Assert.True(host.PersistentOrdersEnabled);
        var initialHash = host.StateHash;
        foreach (var person in own)
            host.QueueHumanBaseActivity(person.Owner, person.Id, automatic);
        Assert.Throws<InvalidOperationException>(() => host.QueueHumanBaseActivity(foreign, worker.Id, automatic));
        host.QueueHumanPersistentEdit(worker.Owner, new FoundationPersistentOrderEdit(
            worker.Owner, worker.Id, FoundationPersistentOrderEditKind.Insert, Index: 0,
            OrderKind: FoundationWorkerOrderKind.Move, Destination: candidate.Destination));
        Assert.All(host.GetHumanPersistentQueues(worker.Owner), q => Assert.Equal(automatic, q.BaseActivity));
        Assert.All(host.GetHumanPersistentQueues(foreign), q => Assert.Null(q.BaseActivity));
        Assert.All(host.Snapshot.WorkerOrders.Queues, q => Assert.Null(q.BaseActivity));
        Assert.Equal(initialHash, host.StateHash);
        Assert.Equal(FoundationEconomicTradeOverlayAvailability.NoClosedCycle,
            host.GetLastClosedEconomicTradeView(worker.Owner).Availability);

        for (ulong turn = 1; turn <= 6; turn++)
        {
            var before = host.Snapshot;
            var beforeHash = host.StateHash;
            var previousView = host.GetLastClosedEconomicTradeView(worker.Owner);
            host.SetHumanReady(worker.Owner);
            Assert.Null(host.TryCloseTurn());
            Assert.Same(before, host.Snapshot);
            Assert.Equal(beforeHash, host.StateHash);
            Assert.Equal(previousView.EconomicCycleOrdinal, host.GetLastClosedEconomicTradeView(worker.Owner).EconomicCycleOrdinal);
            host.SetHumanReady(foreign);
            var receipt = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
            var sale = Assert.IsType<FoundationTemporalSalesSettledEvent>(receipt.TemporalEconomicSettlement);
            Assert.True(receipt.ReplayMatched);
            Assert.True(sale.UsedProgressiveDistribution);
            Assert.Equal(turn, sale.EconomicCycleOrdinal);
            Assert.Equal(turn, host.Snapshot.Treasury.LastSettledEconomicCycleOrdinal);
            Assert.Equal(receipt.Hash, host.StateHash);
            Assert.Equal(0, host.PendingOrderCount);
            Assert.Equal(CanonicalWorldStateHasher.LocalPriceHistoryFormatVersion, host.StateHash.FormatVersion);
            Assert.NotEmpty(FoundationLocalBaseCalendarPlanner.ReadHistory(host.Snapshot)!);
            var timeline = Assert.IsType<FoundationPersistentWorkerTurnEvent>(receipt.PersistentTimeline);
            Assert.All(timeline.Slices.GroupBy(x => x.Worker), g =>
                Assert.Equal(1_000_000L, g.Sum(x => (long)x.DurationMicro)));
            var traveler = timeline.Slices.Where(x => x.Worker == worker.Id).ToArray();
            if (turn == 1UL)
            {
                Assert.All(traveler, x => Assert.Equal(PhysicalWorkerActivity.Traveling, x.Activity));
                Assert.Equal(400_000UL, Assert.Single(host.Snapshot.EdgeTravels.Pending, p => p.Worker == worker.Id).RemainingMicro);
            }
            else
            {
                Assert.DoesNotContain(host.Snapshot.EdgeTravels.Pending, p => p.Worker == worker.Id);
                Assert.Contains(traveler, x => x.Node == candidate.Destination && x.Activity == PhysicalWorkerActivity.Producing);
                if (turn == 2UL)
                    Assert.Equal(600_000L, traveler.Where(x => x.Activity == PhysicalWorkerActivity.Producing).Sum(x => (long)x.DurationMicro));
            }
            foreach (var civ in opening.Civilizations.Civilizations)
            {
                var view = host.GetLastClosedEconomicTradeView(civ);
                Assert.Equal(FoundationEconomicTradeOverlayAvailability.AuthorizedSubset, view.Availability);
                Assert.Equal((ulong?)turn, view.EconomicCycleOrdinal);
                Assert.Equal((WorldStateHash?)receipt.Hash, view.PublishedHash);
                Assert.Equal(sale.AuditedParticipantEdges![civ].ToArray(), view.UsedEdges.ToArray());
                var credit = sale.Credits.Single(x => x.Civilization == civ);
                Assert.Equal(before.Treasury.Get(civ).CashScaled + credit.CashCreditScaled,
                    host.Snapshot.Treasury.Get(civ).CashScaled);
            }
            Console.WriteLine($"R22812_HOST turn={turn} goods_micro={sale.ProducedGoodsMicro} hash={receipt.Hash.HexDigest}");
        }
        Assert.Throws<InvalidOperationException>(() => host.GetLastClosedEconomicTradeView(new CivilizationId(uint.MaxValue)));
    }

    [Fact]
    public void R22813BDefaultAutomaticHostPreservesExplicitOrdersAndEightCommoditySettlement()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        // Adopt the signed fine world while the original worker census
        // still has the same identity as the session's opening census.
        demo.Session.AcceptFineFirstOpening(opening, incidence, fine, signature);
        // Other workers provide real demand but no independent native output.
        // This fixture-only activity change is a same-world snapshot update,
        // not part of the signed world adoption.
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
            w.WithTacticalLocationAndActivity(w.TacticalTileId!.Value, w.CellId, PhysicalWorkerActivity.Other)),
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        demo.Session.AcceptSnapshot(opening);
        Assert.Same(opening, demo.Session.Snapshot);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var wood = new CommodityId(100U);
        var stone = new CommodityId(101U);
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            BasicResourceFixtureAt(fine, incidence, crops, worker.TacticalTileId!.Value, wood, stone));
        var items = crops.Values.Append(wood).Append(stone).ToArray();
        var demand = new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => items.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        const bool progressive = true;
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r22813b", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)), maxProducerPasses: 64, useTemporalProgressiveDistribution: progressive, requireSafeProgressiveRoutes: true);
        Assert.Equal(64, policy.MaxProducerPasses);
        var movement = new FoundationGroundEdgeTravelTimePolicy(1_400_000UL);
        // Select a real traversable land arrival with positive agricultural
        // yield, not an arbitrary tile or a preselected market outcome.
        var candidate = (from w in opening.Workers.Workers
            let source = w.TacticalTileId!.Value
            from crossing in incidence.FineTopology.Edges
            where crossing.IncidentCellIds.Contains(source.FineStrategicCellId) &&
                fine.CrossingAtIndices((int)crossing.IncidentCellIds[0].Value - 1,
                    (int)crossing.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground
            let destination = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
                crossing.IncidentCellIds.Single(n => n != source.FineStrategicCellId))
            from crop in crops.Keys
            where agriculture.Resolve(source, crop).WholeTurnOutput > 0 &&
                agriculture.Resolve(destination, crop).WholeTurnOutput > 0
            orderby w.Id != worker.Id, w.Id.Value, destination.FineStrategicCellId.Value, (byte)crop
            select (Worker: w, Source: source, Destination: destination, Crop: crop)).First();
        worker = candidate.Worker;
        var own = opening.Workers.Workers.Where(w => w.Owner == worker.Owner).ToArray();
        var automatic = new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Automatic);
        var foreign = opening.Civilizations.Civilizations.Single(c => c != worker.Owner);
        var fixedPolicy = new FoundationAuthoritativeEconomicSettlementPolicy(demand, policy.Cargo,
            policy.TaxRates, maxProducerPasses: 64);
        FoundationTacticalHumanAiTurnHost CreateHost(FoundationAuthoritativeEconomicSettlementPolicy selected, bool enabled = false, bool defaultBase = false) =>
            new(demo.Session, incidence, opening.Civilizations.Civilizations,
                new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy>(),
                enableMonetaryInfrastructure: true, settlementPolicy: selected,
                fineGeography: fine, fineSignature: signature, physicalTravelPolicy: movement,
                constructionMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
                enableExperimentalLocalEconomy: enabled, enableDefaultAutomaticBase: defaultBase);
        Assert.Throws<InvalidOperationException>(() => CreateHost(policy));
        Assert.Throws<InvalidOperationException>(() => CreateHost(fixedPolicy, true));
        Assert.Throws<InvalidOperationException>(() => CreateHost(fixedPolicy, false, true));
        var explicitOnly = CreateHost(policy, true);
        Assert.False(explicitOnly.DefaultAutomaticBaseEnabled);

        var host = CreateHost(policy, true, true);
        Assert.True(host.DefaultAutomaticBaseEnabled);
        Assert.True(host.ExperimentalLocalEconomyEnabled);
        Assert.True(host.PersistentOrdersEnabled);
        var initialHash = host.StateHash;
        var manualWorker = own.First(w => w.Id != worker.Id);
        var manual = new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining);
        host.QueueHumanBaseActivity(manualWorker.Owner, manualWorker.Id, manual);
        Assert.Throws<InvalidOperationException>(() => host.QueueHumanBaseActivity(foreign, worker.Id, automatic));
        host.QueueHumanPersistentEdit(worker.Owner, new FoundationPersistentOrderEdit(
            worker.Owner, worker.Id, FoundationPersistentOrderEditKind.Insert, Index: 0,
            OrderKind: FoundationWorkerOrderKind.Move, Destination: candidate.Destination));
        Assert.All(host.GetHumanPersistentQueues(worker.Owner), q =>
        {
            if (q.Worker == manualWorker.Id) Assert.Equal(manual, q.BaseActivity);
            else Assert.Null(q.BaseActivity);
        });
        Assert.All(host.GetHumanPersistentQueues(foreign), q => Assert.Null(q.BaseActivity));
        Assert.All(host.Snapshot.WorkerOrders.Queues, q => Assert.Null(q.BaseActivity));
        Assert.Equal(initialHash, host.StateHash);
        Assert.Equal(FoundationEconomicTradeOverlayAvailability.NoClosedCycle,
            host.GetLastClosedEconomicTradeView(worker.Owner).Availability);

        for (ulong turn = 1; turn <= 3; turn++)
        {
            var before = host.Snapshot;
            var beforeHash = host.StateHash;
            var previousView = host.GetLastClosedEconomicTradeView(worker.Owner);
            host.SetHumanReady(worker.Owner);
            Assert.Null(host.TryCloseTurn());
            Assert.Same(before, host.Snapshot);
            Assert.Equal(beforeHash, host.StateHash);
            Assert.Equal(previousView.EconomicCycleOrdinal, host.GetLastClosedEconomicTradeView(worker.Owner).EconomicCycleOrdinal);
            host.SetHumanReady(foreign);
            var receipt = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
            var sale = Assert.IsType<FoundationTemporalSalesSettledEvent>(receipt.TemporalEconomicSettlement);
            Assert.True(receipt.ReplayMatched);
            Assert.True(sale.UsedProgressiveDistribution);
            Assert.True(sale.UsedSafeProgressiveRoutes);
            Assert.Equal(turn, sale.EconomicCycleOrdinal);
            Assert.Equal(turn, host.Snapshot.Treasury.LastSettledEconomicCycleOrdinal);
            Assert.Equal(receipt.Hash, host.StateHash);
            Assert.Equal(0, host.PendingOrderCount);
            Assert.Equal(CanonicalWorldStateHasher.LocalPriceHistoryFormatVersion, host.StateHash.FormatVersion);
            Assert.NotEmpty(FoundationLocalBaseCalendarPlanner.ReadHistory(host.Snapshot)!);
            var timeline = Assert.IsType<FoundationPersistentWorkerTurnEvent>(receipt.PersistentTimeline);
            Assert.All(timeline.Slices.GroupBy(x => x.Worker), g =>
                Assert.Equal(1_000_000L, g.Sum(x => (long)x.DurationMicro)));
            Assert.All(host.Snapshot.WorkerOrders.Queues, q =>
            {
                if (q.Worker == manualWorker.Id) Assert.Equal(manual, q.BaseActivity);
                else Assert.Null(q.BaseActivity);
            });
            Assert.All(timeline.Slices.Where(s => s.Worker == manualWorker.Id), s =>
            {
                Assert.Equal(PhysicalWorkerActivity.Producing, s.Activity);
                Assert.Equal(PhysicalWorkerOccupation.Mining, s.Occupation);
            });
            if (turn == 1UL)
            {
                var projected = FoundationTemporalEconomicTurnProjector.ProjectPersistent(before, timeline.Slices, demand, agriculture);
                Assert.Contains(projected.Production, p => p.Commodity == wood && p.Worker != manualWorker.Id && p.ProducedMicro > 0);
                Assert.Contains(projected.Production, p => p.Commodity == stone && p.Worker == manualWorker.Id && p.ProducedMicro == agriculture.LimitStoneByRelief(manualWorker.TacticalTileId!.Value, agriculture.BasicResources!.StoneWholeTurnOutput));
                Assert.All(timeline.Slices.Where(s => s.Worker != worker.Id &&
                    fine.SurfaceAtIndex((int)s.Node.FineStrategicCellId.Value - 1) == FoundationFineSurfaceKind.Land), s =>
                    Assert.Equal(PhysicalWorkerActivity.Producing, s.Activity));
            }
            var traveler = timeline.Slices.Where(x => x.Worker == worker.Id).ToArray();
            if (turn == 1UL)
            {
                Assert.All(traveler, x => Assert.Equal(PhysicalWorkerActivity.Traveling, x.Activity));
                Assert.Equal(400_000UL, Assert.Single(host.Snapshot.EdgeTravels.Pending, p => p.Worker == worker.Id).RemainingMicro);
            }
            else
            {
                Assert.DoesNotContain(host.Snapshot.EdgeTravels.Pending, p => p.Worker == worker.Id);
                Assert.Contains(traveler, x => x.Node == candidate.Destination && x.Activity == PhysicalWorkerActivity.Producing);
                if (turn == 2UL)
                    Assert.Equal(600_000L, traveler.Where(x => x.Activity == PhysicalWorkerActivity.Producing).Sum(x => (long)x.DurationMicro));
            }
            foreach (var civ in opening.Civilizations.Civilizations)
            {
                var view = host.GetLastClosedEconomicTradeView(civ);
                Assert.Equal(FoundationEconomicTradeOverlayAvailability.AuthorizedSubset, view.Availability);
                Assert.Equal((ulong?)turn, view.EconomicCycleOrdinal);
                Assert.Equal((WorldStateHash?)receipt.Hash, view.PublishedHash);
                Assert.Equal(sale.AuditedParticipantEdges![civ].ToArray(), view.UsedEdges.ToArray());
                var credit = sale.Credits.Single(x => x.Civilization == civ);
                Assert.Equal(before.Treasury.Get(civ).CashScaled + credit.CashCreditScaled,
                    host.Snapshot.Treasury.Get(civ).CashScaled);
            }
            Console.WriteLine($"R22813B_HOST turn={turn} goods_micro={sale.ProducedGoodsMicro} hash={receipt.Hash.HexDigest}");
        }
        Assert.Throws<InvalidOperationException>(() => host.GetLastClosedEconomicTradeView(new CivilizationId(uint.MaxValue)));
    }

    private static FoundationActivityCommodityDemandPolicy Demand()
    {
        var items = new[] { new CommodityId(1U), new CommodityId(2U) };
        return new FoundationActivityCommodityDemandPolicy(
            items, Enum.GetValues<FoundationPhysicalDemandProfile>()
                .SelectMany(profile => items.Select(item =>
                    new FoundationActivityCommodityDemandCoefficient(
                        profile, item, 1_000_000UL))));
    }

    private static (
        WorldState Before, WorldState After,
        FoundationEdgeTravelTurnEvent Event,
        PhysicalWorkerRuntimeRecord Worker,
        PhysicalTacticalTileId Destination)
        FirstTurn()
    {
        var (world, worker, destination, movement, _, _) = Fixture();
        var before = FoundationPersistedEdgeTravelTransitions.DeployEmpty(world);
        var phase = new FoundationEdgeTravelTurnPhase(movement,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL));
        var turn = new TurnNumber(1UL);
        var context = new SimulationContext(turn, new SimulationSeed(712UL));
        var command = new FoundationEdgeTravelTurnCommand(
            new CommandId(turn, 1UL), worker.Owner, worker.Id,
            destination, isStart: true);
        var resolved = phase.Resolve(
            new TurnResolutionInput(before, new ISimulationCommand[] { command },
                context), before);
        return (before, resolved.ResultingWorldState,
            Assert.IsType<FoundationEdgeTravelTurnEvent>(
                Assert.Single(resolved.Events)), worker, destination);
    }




    private sealed class R233AProbePolicy : FoundationPersistentEconomicAiPolicy
    {
        public int Calls { get; private set; }
        public FoundationPersistentAiView? View { get; private set; }
        public Func<FoundationPersistentAiView, IReadOnlyList<FoundationPersistentOrderEdit>> Decide { get; set; } =
            _ => Array.Empty<FoundationPersistentOrderEdit>();

        public Func<FoundationPersistentAiView, FoundationAiFundingIntent?> Fund { get; set; } = _ => null;

        public override FoundationAiFundingIntent? PlanFunding(FoundationPersistentAiView view) => Fund(view);

        public override IReadOnlyList<FoundationPersistentOrderEdit> PlanPersistent(FoundationPersistentAiView view)
        {
            Calls++;
            View = view;
            return Decide(view);
        }
    }

    [Fact]
    public void R233APersistentAiUsesPrivateOrdinaryOrdersAndExactHumanEquivalentReplay()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var aiOwner = worker.Owner;
        var human = world.Civilizations.Civilizations.Single(c => c != aiOwner);
        FoundationTacticalHumanAiTurnHost CreateHost(R233AProbePolicy? policy)
        {
            var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
                new WorldGenerationRequest(new WorldSeed(20261012UL),
                    WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
            var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
            var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
                demo.Session.GeneratedWorld, incidence, fine, signature)
                .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
            var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
                bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                    bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
                .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
                .DeployInitialWorkerOrders();
            demo.Session.AcceptFineFirstOpening(beginning, incidence, fine, signature);
            var policies = new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy>();
            if (policy is not null) policies.Add(aiOwner, policy);
            return new FoundationTacticalHumanAiTurnHost(demo.Session, incidence,
                policy is null ? beginning.Civilizations.Civilizations.ToArray() : new[] { human },
                policies, enableMonetaryInfrastructure: true,
                settlementPolicy: Policy(beginning.Civilizations.Civilizations),
                fineGeography: fine, fineSignature: signature,
                physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
                constructionMoneyMicroPerWholeWork: 1_000_000UL);
        }

        var edit = new FoundationPersistentOrderEdit(aiOwner, worker.Id,
            FoundationPersistentOrderEditKind.Insert, OrderKind: FoundationWorkerOrderKind.Occupation,
            Occupation: PhysicalWorkerOccupation.Agriculture);
        var probe = new R233AProbePolicy();
        var host = CreateHost(probe);
        var before = host.Snapshot;
        var hash = host.StateHash;
        var foreignWorker = before.Workers.Workers.First(w => w.Owner == human);
        // A valid first edit followed by a forged foreign worker must stage nothing.
        probe.Decide = _ => new[] { edit, edit with { Worker = foreignWorker.Id } };
        Assert.Throws<InvalidOperationException>(() => host.PrepareAiCivilizations());
        Assert.Equal(0, host.PendingOrderCount);
        Assert.Empty(host.ReadyCivilizations);
        Assert.Same(before, host.Snapshot);
        Assert.Equal(hash, host.StateHash);

        // A separately forged issuer must also fail before admission.
        probe.Decide = _ => new[] { edit with { Issuer = human, Worker = foreignWorker.Id } };
        Assert.Throws<InvalidOperationException>(() => host.PrepareAiCivilizations());
        Assert.Equal(0, host.PendingOrderCount);
        Assert.Empty(host.ReadyCivilizations);
        Assert.Same(before, host.Snapshot);

        probe.Decide = view =>
        {
            Assert.Equal(aiOwner, view.Owner);
            Assert.Equal(host.NextTurn, view.Turn);
            Assert.Empty(view.LocalEconomics);
            Assert.Equal(before.Workers.Workers.Where(w => w.Owner == aiOwner)
                .Select(w => w.Id.Value).OrderBy(id => id), view.Workers.Select(w => w.Id.Value));
            Assert.All(view.Workers, w =>
            {
                Assert.Equal(aiOwner, w.Queue.Owner);
                Assert.Equal(w.Id, w.Queue.Worker);
                Assert.Empty(w.Queue.Orders);
                Assert.False(w.Crossing);
            });
            return new[] { edit };
        };
        host.PrepareAiCivilizations();
        int calls = probe.Calls;
        host.PrepareAiCivilizations();
        Assert.Equal(calls, probe.Calls);
        Assert.Equal(1, host.PendingOrderCount);
        Assert.Single(host.ReadyCivilizations);
        Assert.Same(before, host.Snapshot);
        Assert.Equal(hash, host.StateHash);
        Assert.Throws<InvalidOperationException>(() => host.GetHumanPersistentQueues(aiOwner));
        Assert.All(host.GetHumanPersistentQueues(human), q => Assert.Empty(q.Orders));
        Assert.Null(host.TryCloseTurn());
        Assert.Equal(calls, probe.Calls);
        host.SetHumanReady(human);
        var actual = host.TryCloseTurn();
        Assert.NotNull(actual);
        Assert.True(actual!.ReplayMatched);
        Assert.Equal(edit, Assert.Single(actual.PersistentEdits).Edit);
        Assert.Equal(host.StateHash, actual.Hash);
        Assert.Equal(0, host.PendingOrderCount);

        // Same starting world and ordinary human-issued command must close
        // to exactly the same authoritative state, including the journal.
        var manual = CreateHost(null);
        Assert.Equal(hash, manual.StateHash);
        manual.QueueHumanPersistentEdit(aiOwner, edit);
        manual.SetHumanReady(aiOwner);
        manual.SetHumanReady(human);
        var expected = manual.TryCloseTurn();
        Assert.NotNull(expected);
        Assert.Equal(expected!.Hash, actual.Hash);
        Assert.Equal(expected.Revision, actual.Revision);
        Assert.Equal(Assert.Single(expected.PersistentEdits), Assert.Single(actual.PersistentEdits));

        // The next AI plan receives exactly the same own-node read available
        // to an equivalent human, not the foreign or global evidence object.
        var closedHash = host.StateHash;
        probe.Decide = view =>
        {
            Assert.False(view.AutomaticBaseAvailable);
            Assert.False(view.DefaultAutomaticBase);
            var reads = view.Workers.Select(w => w.Node).Distinct()
                .OrderBy(node => node.FineStrategicCellId.Value)
                .Select(node => manual.GetLastClosedLocalEconomics(aiOwner, node))
                .OfType<FoundationViewerLocalEconomicClose>().ToArray();
            Assert.NotEmpty(reads);
            Assert.Equal(reads.Length, view.LocalEconomics.Count);
            for (int i = 0; i < reads.Length; i++)
            {
                var observed = view.LocalEconomics[i];
                Assert.Equal(aiOwner, observed.Viewer);
                Assert.Equal(reads[i].Node, observed.Node);
                Assert.Equal(1UL, observed.EconomicCycleOrdinal);
                Assert.Equal(closedHash, observed.CommittedWorldHash);
                Assert.Equal(reads[i].Commodities.ToArray(), observed.Commodities.ToArray());
            }
            return Array.Empty<FoundationPersistentOrderEdit>();
        };
        host.PrepareAiCivilizations();
        Assert.Equal(closedHash, host.StateHash);
        Assert.Throws<InvalidOperationException>(() =>
            host.GetLastClosedLocalEconomics(aiOwner, worker.TacticalTileId!.Value));
    }

    [Theory]
    [InlineData(0)] // exact human-equivalent funding
    [InlineData(1)] // human reserves first
    [InlineData(2)] // AI reserves first
    [InlineData(3)] // foreign assignment
    [InlineData(4)] // insufficient cash
    [InlineData(5)] // mixed dependent plan rejected
    [InlineData(6)] // unknown link
    public void R233D1PrivateFundingUsesOrdinaryJournalAndCollectiveConflictGate(int mode)
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var owner = worker.Owner;
        var human = world.Civilizations.Civilizations.Single(c => c != owner);
        var source = worker.TacticalTileId!.Value;
        var crossing = incidence.FineTopology.Edges.First(e =>
            e.IncidentCellIds.Contains(source.FineStrategicCellId) &&
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        var target = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
            crossing.IncidentCellIds.Single(n => n != source.FineStrategicCellId));
        FoundationTacticalHumanAiTurnHost CreateHost(R233AProbePolicy? ai)
        {
            var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
                new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                    new GoldbergParameters(3, 0)), workersPerCivilization: 3);
            var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
            var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
                .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
            var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
                bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                    bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
                .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
                .DeployInitialWorkerOrders();
            demo.Session.AcceptFineFirstOpening(beginning, incidence, fine, signature);
            var scopes = new Dictionary<CivilizationId, FoundationCivilizationKnowledgeScope>
            {
                [owner] = new(new[] { source, target }, mode == 6
                    ? Array.Empty<(PhysicalTacticalTileId, PhysicalTacticalTileId)>() : new[] { (source, target) }),
                [human] = new(new[] { source, target }, new[] { (source, target) })
            };
            return new FoundationTacticalHumanAiTurnHost(demo.Session, incidence,
                ai is null ? beginning.Civilizations.Civilizations.ToArray() : new[] { human },
                ai is null ? new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy>() :
                    new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy> { [owner] = ai },
                enableMonetaryInfrastructure: true, settlementPolicy: Policy(beginning.Civilizations.Civilizations),
                fineGeography: fine, fineSignature: signature,
                physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
                constructionMoneyMicroPerWholeWork: 1_000_000UL, knowledgeScopes: scopes);
        }
        var probe = new R233AProbePolicy();
        var host = CreateHost(probe);
        var before = host.Snapshot;
        var hash = host.StateHash;
        var foreign = before.Workers.Workers.First(w => w.Owner == human);
        var assignments = new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) };
        if (mode == 0)
        {
            // Exclusive construction slot before activation; exclusive
            // infrastructure title afterwards. No foreign debit or takeover.
            var fundedWorld = before.FundConstruction(owner, edge, 600_000UL, 600_000UL);
            Assert.Throws<InvalidOperationException>(() =>
                fundedWorld.FundConstruction(human, edge, 300_000UL, 300_000UL));
            Assert.Throws<InvalidOperationException>(() =>
                fundedWorld.FundConstruction(owner, edge, 300_000UL, 300_000UL));
            var project = Assert.Single(fundedWorld.Constructions.Projects);
            Assert.Equal(owner, project.Investor);
            var complete = fundedWorld.WithConstructions(new FoundationConstructionRuntimeState(
                new[] { project with { CompletedWorkMicro = project.RequiredWorkMicro } }));
            var activated = complete.ActivateCompletedConstruction(project.Id);
            Assert.Equal(owner, activated.Transport.Edges.Single(e => e.Edge == edge).InfrastructureOwner);
            Assert.Throws<InvalidOperationException>(() =>
                activated.FundConstruction(human, edge, 300_000UL, 300_000UL));
            Assert.Equal(BigInteger.Zero, activated.Treasury.Get(human).TotalInfrastructureInvestmentScaled);
            var reinvested = activated.FundConstruction(owner, edge, 300_000UL, 300_000UL);
            Assert.Equal(owner, Assert.Single(reinvested.Constructions.Projects, p => !p.IsActivated).Investor);
            Assert.Equal(hash, host.StateHash);
        }
        probe.Fund = view =>
        {
            Assert.Equal(owner, view.Owner);
            Assert.True(view.FundingAvailable);
            Assert.Equal((BigInteger?)GlobalArenaMoneyScale.FromMoneyMicro(5_000_000UL), view.OwnCashScaled);
            return new FoundationAiFundingIntent(edge, mode == 4 ? 5_000_001UL : 600_000UL,
                mode == 3 ? new[] { new FoundationFundedWorkerInsertion(foreign.Id, 0) } : assignments);
        };
        if (mode == 5)
            probe.Decide = _ => new[] { new FoundationPersistentOrderEdit(owner, worker.Id,
                FoundationPersistentOrderEditKind.Insert, OrderKind: FoundationWorkerOrderKind.Occupation,
                Occupation: PhysicalWorkerOccupation.Agriculture) };
        if (mode is 3 or 4 or 5 or 6)
        {
            Assert.Throws<InvalidOperationException>(() => host.PrepareAiCivilizations());
            Assert.Same(before, host.Snapshot);
            Assert.Equal(hash, host.StateHash);
            Assert.Equal(0, host.PendingOrderCount);
            Assert.Empty(host.ReadyCivilizations);
            return;
        }
        if (mode == 1)
            host.QueueHumanFundedConstruction(human, edge, 300_000UL, Array.Empty<FoundationFundedWorkerInsertion>());
        host.PrepareAiCivilizations();
        if (mode == 2)
            host.QueueHumanFundedConstruction(human, edge, 300_000UL, Array.Empty<FoundationFundedWorkerInsertion>());
        Assert.Same(before, host.Snapshot);
        Assert.Equal(hash, host.StateHash);
        Assert.Equal(mode == 0 ? 1 : 2, host.PendingOrderCount);
        Assert.Throws<InvalidOperationException>(() => host.GetHumanPersistentFunding(owner));
        Assert.Equal(mode == 0 ? 0 : 1, host.GetHumanPersistentFunding(human).Count);
        Assert.Null(host.TryCloseTurn());
        host.SetHumanReady(human);
        var receipt = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
        Assert.True(receipt.ReplayMatched);
        var funded = Assert.Single(receipt.PersistentFunding);
        Assert.Equal(edge, funded.Edge);
        // First turn starts with the lowest canonical civilization ID,
        // irrespective of controller, submission order or funding amount.
        var winner = mode == 0 || owner.Value < human.Value ? owner : human;
        Assert.Equal(winner, funded.Investor);
        Assert.Equal(winner == owner ? 600_000UL : 300_000UL, funded.MoneyMicro);
        Assert.Equal(winner == owner ? GlobalArenaMoneyScale.FromMoneyMicro(600_000UL) : BigInteger.Zero,
            host.Snapshot.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        Assert.Equal(winner == human ? GlobalArenaMoneyScale.FromMoneyMicro(300_000UL) : BigInteger.Zero,
            host.Snapshot.Treasury.Get(human).TotalInfrastructureInvestmentScaled);
        Assert.Equal(receipt.Hash, host.StateHash);
        Assert.Equal(0, host.PendingOrderCount);

        var manual = CreateHost(null);
        Assert.Equal(hash, manual.StateHash);
        if (winner == owner)
            manual.QueueHumanFundedConstruction(owner, edge, 600_000UL, assignments);
        else
            manual.QueueHumanFundedConstruction(human, edge, 300_000UL, Array.Empty<FoundationFundedWorkerInsertion>());
        manual.SetHumanReady(owner);
        manual.SetHumanReady(human);
        var expected = Assert.IsType<FoundationTacticalCollectiveReceipt>(manual.TryCloseTurn());
        Assert.Equal(expected.Hash, receipt.Hash);
        Assert.Equal(expected.Revision, receipt.Revision);

        if (mode is 1 or 2)
        {
            // Both humans may privately reserve the same edge. Reverse the
            // admission/readiness order and attach a dependent edit to the loser.
            var contested = CreateHost(null);
            var loser = winner == owner ? human : owner;
            var losingWorker = loser == owner ? worker.Id : foreign.Id;
            var order = mode == 1 ? new[] { human, owner } : new[] { owner, human };
            foreach (var civ in order)
                contested.QueueHumanFundedConstruction(civ, edge, civ == owner ? 600_000UL : 300_000UL,
                    civ == loser ? new[] { new FoundationFundedWorkerInsertion(losingWorker, 0) } :
                    civ == owner ? assignments : Array.Empty<FoundationFundedWorkerInsertion>());
            Assert.Single(contested.GetHumanPersistentFunding(owner));
            Assert.Single(contested.GetHumanPersistentFunding(human));
            Assert.Throws<InvalidOperationException>(() => contested.QueueHumanFundedConstruction(
                loser, edge, 1UL, Array.Empty<FoundationFundedWorkerInsertion>()));
            contested.QueueHumanPersistentEdit(loser, new FoundationPersistentOrderEdit(loser, losingWorker,
                FoundationPersistentOrderEditKind.Remove, OrderId: 1UL));
            Assert.Equal(hash, contested.StateHash);
            foreach (var civ in order.Reverse()) contested.SetHumanReady(civ);
            var resolved = Assert.IsType<FoundationTacticalCollectiveReceipt>(contested.TryCloseTurn());
            Assert.True(resolved.ReplayMatched);
            Assert.Equal(winner, Assert.Single(resolved.PersistentFunding).Investor);
            Assert.Empty(resolved.PersistentEdits);
            Assert.Equal(expected.Hash, resolved.Hash);
            Assert.Equal(expected.Revision, resolved.Revision);
            Assert.Equal(0, contested.PendingOrderCount);
        }
        if (mode == 1)
        {
            // No project in turn one; the same contest in turn two rotates
            // priority to the other civilization without changing controller.
            var rotated = CreateHost(null);
            rotated.SetHumanReady(owner);
            rotated.SetHumanReady(human);
            var openingClose = Assert.IsType<FoundationTacticalCollectiveReceipt>(rotated.TryCloseTurn());
            Assert.True(openingClose.ReplayMatched);
            Assert.Equal(2UL, rotated.NextTurn.Value);
            rotated.QueueHumanFundedConstruction(owner, edge, 600_000UL, assignments);
            rotated.QueueHumanFundedConstruction(human, edge, 300_000UL, Array.Empty<FoundationFundedWorkerInsertion>());
            rotated.SetHumanReady(owner);
            rotated.SetHumanReady(human);
            var second = Assert.IsType<FoundationTacticalCollectiveReceipt>(rotated.TryCloseTurn());
            Assert.True(second.ReplayMatched);
            Assert.Equal(winner == owner ? human : owner, Assert.Single(second.PersistentFunding).Investor);
        }
    }

    [Fact]
    public void R233D2InvestmentPolicyRequiresPositivePaybackBudgetAndAvailableBuilder()
    {
        var (world, worker, _, _, incidence, _) = Fixture();
        var node = worker.TacticalTileId!.Value;
        var ids = incidence.FineTopology.Edges.Where(e => e.IncidentCellIds.Contains(node.FineStrategicCellId))
            .OrderBy(e => e.Id.Value).Take(2)
            .Select(e => new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, e.Id)).ToArray();
        var workers = world.Workers.Workers.Where(w => w.Owner == worker.Owner)
            .OrderBy(w => w.Id.Value).Select(w => new FoundationPersistentAiWorker(w.Id, node,
                PhysicalWorkerActivity.Producing, false, FoundationWorkerOrderQueue.Empty(w.Id, w.Owner))).ToArray();
        Assert.Equal(3, workers.Length);
        var good = new FoundationAiInvestmentOpportunity(ids[0], node, 1_000_000UL,
            100_000UL, 100_000UL, 80_000UL);
        var bad = good with { Edge = ids[1], CargoMicro = 100_000UL };
        var view = new FoundationPersistentAiView(worker.Owner, new TurnNumber(1UL), workers)
        {
            FundingAvailable = true, AutomaticBaseAvailable = true, DefaultAutomaticBase = true,
            OwnCashScaled = GlobalArenaMoneyScale.FromMoneyMicro(1_000_000UL),
            InvestmentOpportunities = new[] { bad, good }
        };
        var policy = new FoundationPersistentInvestmentAiPolicy();
        Assert.Empty(policy.PlanPersistent(view));
        var chosen = Assert.IsType<FoundationAiFundingIntent>(policy.PlanFunding(view));
        Assert.Equal(good.Edge, chosen.Edge);
        Assert.Equal(good.MoneyMicro, chosen.MoneyMicro);
        Assert.Equal(new FoundationFundedWorkerInsertion(workers[^1].Id, 0), Assert.Single(chosen.Assignments));
        var tie = good with { Edge = ids[1] };
        Assert.Equal(ids[0], policy.PlanFunding(view with { InvestmentOpportunities = new[] { tie, good } })!.Edge);
        Assert.Null(policy.PlanFunding(view with { OwnCashScaled = view.OwnCashScaled - 1 }));
        Assert.Null(policy.PlanFunding(view with { InvestmentOpportunities = new[] { bad } }));
        Assert.NotNull(policy.PlanFunding(view with { InvestmentOpportunities = new[] { bad with
            { UnitCostBeforeMicro = 1_000_000UL, UnitCostAfterMicro = 800_000UL } } }));
        Assert.Null(policy.PlanFunding(view with { InvestmentOpportunities = new[] { good with
            { CargoMicro = 0UL, UnitCostBeforeMicro = 100_000_000UL, UnitCostAfterMicro = 1UL } } }));
        Assert.Null(policy.PlanFunding(view with { InvestmentOpportunities = new[] { good with { UnitCostAfterMicro = good.UnitCostBeforeMicro } } }));
        Assert.Null(policy.PlanFunding(view with { Workers = workers.Take(2).ToArray() }));
        Assert.Null(policy.PlanFunding(view with { Workers = new[] { workers[0], workers[1], workers[2] with { Crossing = true } } }));
        Assert.Null(policy.PlanFunding(view with { FundingAvailable = false }));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void R234D2CCollectiveCloseReplaysFreeVoyageWithSeaDemandAndLandBirths(bool priced, bool settle, bool paidTrip)
    {
        var (world, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var worker = bound.Workers.Workers.First();
        var router = new FoundationConstructionApproachRouter(demo.Session.GeneratedWorld,
            incidence, fine, signature, new FoundationGroundEdgeTravelTimePolicy(1_400_000UL));
        var naval = router.NavalTransitions;
        var parameters = incidence.Refinement.FineParameters;
        var land = incidence.FineTopology.Cells.Where(c =>
            fine.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.Land &&
            fine.CanTraverseOnFoot((int)c.Id.Value - 1)).ToArray();
        var candidate = (from a in land
            let origin = new PhysicalTacticalTileId(parameters, a.Id)
            from b in a.AdjacentCellIds
            where fine.CrossingAtIndices((int)a.Id.Value - 1, (int)b.Value - 1) == FoundationFineTransportCrossingKind.Port
            let water = new PhysicalTacticalTileId(parameters, b)
            from c in land
            where c.Id != a.Id
            let target = new PhysicalTacticalTileId(parameters, c.Id)
            where naval.FindNextLandingStep(water, target).HasValue
            select (Origin: origin, Water: water, Target: target)).First();
        var foreignNode = new PhysicalTacticalTileId(parameters, land.First(c => c.Id != candidate.Origin.FineStrategicCellId &&
            c.Id != candidate.Target.FineStrategicCellId).Id);
        var census = bound.Workers.Workers.Select(w =>
        {
            var node = w.Owner == worker.Owner ? candidate.Origin : foreignNode;
            var region = incidence.TileIncidences[(int)node.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
            return w.WithTacticalLocationAndActivity(node, region, PhysicalWorkerActivity.Other).WithUniformCityDemography();
        });
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound.WithWorkers(
            new PhysicalWorkerRuntimeState(census, tacticalLocationsAuthoritative: true, occupationsAuthoritative: true))
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))));
        if (paidTrip)
        {
            var edge = incidence.FineTopology.Edges.Single(e =>
                e.IncidentCellIds.Contains(candidate.Origin.FineStrategicCellId) &&
                e.IncidentCellIds.Contains(candidate.Water.FineStrategicCellId));
            var foreign = opening.Civilizations.Civilizations.Single(c => c != worker.Owner);
            opening = opening.RecordMonetaryInfrastructureInvestment(foreign,
                new PhysicalTacticalEdgeId(parameters, edge.Id), 1UL);
        }
        opening = opening.WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        foreach (var w in opening.Workers.Workers)
            opening = opening.SetWorkerBaseActivity(w.Owner, w.Id,
                new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining));
        opening = naval.Deploy(opening, priced ? (paidTrip ? 1_000_000_000_000_000UL : 2_000_000UL) : null);
        var nodes = new List<PhysicalTacticalTileId> { candidate.Origin, candidate.Water };
        var links = new List<(PhysicalTacticalTileId, PhysicalTacticalTileId)> { (candidate.Origin, candidate.Water) };
        var at = candidate.Water;
        while (at != candidate.Target)
        {
            var next = naval.FindNextLandingStep(at, candidate.Target)!.Value;
            Assert.DoesNotContain(next, nodes);
            nodes.Add(next);
            links.Add((at, next));
            at = next;
        }
        var scope = new FoundationCivilizationKnowledgeScope(nodes, links);
        var scopes = opening.Civilizations.Civilizations.ToDictionary(c => c, _ => scope);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>().ToDictionary(c => c, c => new CommodityId((uint)c));
        var wood = new CommodityId(100U);
        var stone = new CommodityId(101U);
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(wood, stone, 6_000_000UL, 5_000_000UL));
        var items = crops.Values.Append(wood).Append(stone).ToArray();
        var demand = new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => items.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var economy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r234d2c", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            maxProducerPasses: 64, useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true);
        var phase = new FoundationTemporalCollectiveTurnPhase(demo.Session.GeneratedWorld, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), economy, fine, signature,
            persistentMoneyMicroPerWholeWork: 1_000_000UL, enableDemographicGrowth: true,
            agriculture: agriculture, enableExperimentalAutomaticBase: true, enableLocalPriceAllocation: true,
            enableDefaultAutomaticBase: true, enableExclusiveNodeLabor: true,
            navalDepartureTimeMicro: 1_400_000UL, navalScopes: scopes, enableNavalSettlement: settle);
        var hasher = new CanonicalWorldStateHasher();
        var state = opening;
        bool sawSeaDemand = false, sawLanding = false;
        ulong lastTurn = checked(1UL + ((ulong)links.Count * 1_400_000UL + 999_999UL) / 1_000_000UL);
        for (ulong turn = 1; turn <= lastTurn; turn++)
        {
            var context = new SimulationContext(new TurnNumber(turn), new SimulationSeed(712UL));
            ISimulationCommand[] commands = turn == 2 ? new ISimulationCommand[]
            {
                new FoundationPersistentOrderEditCommand(new CommandId(context.Turn, 1UL),
                    new FoundationPersistentOrderEdit(worker.Owner, worker.Id,
                        FoundationPersistentOrderEditKind.Insert, Index: 0,
                        OrderKind: FoundationWorkerOrderKind.Move, Destination: candidate.Target))
            } : Array.Empty<ISimulationCommand>();
            if (turn == 2 && !settle)
            {
                // A payable vessel cannot enter the collective close before
                // the financial settlement contract exists.
                var paid = naval.Embark(state, worker.Id, candidate.Water, turn, 1_400_000UL,
                    _ => new FoundationClosedNodeWorkEvidence(1_000_000U, 0UL, 1_000_000UL));
                var paidHash = hasher.Compute(paid);
                Assert.Throws<InvalidOperationException>(() => phase.Resolve(
                    new TurnResolutionInput(paid, commands, context), paid));
                Assert.Equal(paidHash, hasher.Compute(paid));
            }
            var resolved = phase.Resolve(new TurnResolutionInput(state, commands, context), state);
            var next = resolved.ResultingWorldState;
            var timeline = Assert.Single(resolved.Events.OfType<FoundationPersistentWorkerTurnEvent>());
            var sale = Assert.Single(resolved.Events.OfType<FoundationTemporalSalesSettledEvent>());
            var births = Assert.Single(resolved.Events.OfType<FoundationPhysicalBirthBatchEvent>());
            Assert.Equal(turn, next.Treasury.LastSettledEconomicCycleOrdinal);
            Assert.Equal(turn, next.EdgeTravels.PriorWorkTurn);
            Assert.Equal(settle ? 30U : priced ? 29U : 28U, hasher.Compute(next).FormatVersion);
            Assert.Equal(hasher.Compute(next), hasher.Compute(phase.ReplayPersistentJournal(state, resolved.EventLog, context)));
            Assert.Equal(sale.GrossSalesScaled, sale.TotalCivilizationCreditsScaled + sale.PhysicalFreightScaled);
            if (settle)
            {
                var debit = Assert.IsType<FoundationNavalSettlementEvent>(resolved.Events.Last());
                Assert.Equal(turn, next.Treasury.LastNavalSettlementCycleOrdinal);
                Assert.Equal(timeline.NavalLandings.Count, debit.Debits.Count);
                foreach (var account in next.Treasury.Accounts)
                {
                    var amount = debit.Debits.Where(d => d.Landing.Voyage.Owner == account.Civilization)
                        .Aggregate(BigInteger.Zero, (sum, d) => sum + d.AmountScaled);
                    var credit = sale.Credits.Single(c => c.Civilization == account.Civilization).CashCreditScaled;
                    var previous = state.Treasury.Get(account.Civilization);
                    Assert.Equal(previous.CashScaled + credit - amount, account.CashScaled);
                    Assert.Equal(previous.TotalNavalFareDebitsScaled + amount, account.TotalNavalFareDebitsScaled);
                }
                var omitted = new SimulationEventLog(resolved.EventLog.Entries.Take(resolved.EventLog.Entries.Count - 1).ToArray());
                Assert.Throws<InvalidOperationException>(() => phase.ReplayPersistentJournal(state, omitted, context));
                if (debit.Debits.Count > 0)
                {
                    var line = Assert.Single(debit.Debits);
                    var forged = debit with { Debits = new[] { line with { AmountScaled = line.AmountScaled + 1 } } };
                    var entries = resolved.EventLog.Entries.Take(resolved.EventLog.Entries.Count - 1).Append(
                        new SimulationEventLogEntry((ulong)resolved.EventLog.Entries.Count, forged, wasEligible: true, wasExecuted: true)).ToArray();
                    Assert.Throws<InvalidOperationException>(() => phase.ReplayPersistentJournal(state, new SimulationEventLog(entries), context));
                }
            }
            Assert.All(births.Newborns, b => Assert.Equal(FoundationFineSurfaceKind.Land,
                fine.SurfaceAtIndex((int)b.TacticalTileId!.Value.FineStrategicCellId.Value - 1)));
            var waterSlices = timeline.Slices.Where(s => s.Worker == worker.Id &&
                fine.SurfaceAtIndex((int)s.Node.FineStrategicCellId.Value - 1) != FoundationFineSurfaceKind.Land).ToArray();
            foreach (var slice in waterSlices)
            {
                Assert.Equal(PhysicalWorkerActivity.Traveling, slice.Activity);
                var rows = sale.AuditedLocalEconomics!.Read(worker.Owner, slice.Node)!;
                Assert.Contains(rows, r => r.DemandMicro > 0UL);
                Assert.All(rows, r => Assert.Equal(0UL, r.ProducedMicro));
                sawSeaDemand = true;
            }
            if (timeline.NavalLandings.Count > 0)
            {
                var landing = Assert.Single(timeline.NavalLandings);
                Assert.Equal(candidate.Target, landing.Destination);
                if (paidTrip)
                {
                    Assert.Equal(landing.Voyage.PaidDenominator, landing.Voyage.PaidNumerator);
                    Assert.True(next.Treasury.Get(worker.Owner).CashScaled.Sign < 0);
                    Assert.Throws<InvalidOperationException>(() => next.Treasury.DebitConstruction(worker.Owner, 1UL));
                    Assert.Throws<InvalidOperationException>(() =>
                        FoundationNavalSettlement.Record(state, next, timeline, context));
                }
                else
                {
                    Assert.Equal(0UL, landing.Voyage.PaidNumerator);
                    if (priced) Assert.Equal(BigInteger.Zero, FoundationNavalFareQuote.CalculateScaled(landing.Voyage,
                        next.EdgeTravels.NavalCargoMicroPerWorker!.Value));
                }
                sawLanding = true;
                Assert.Empty(next.EdgeTravels.NavalVoyages!);
            }
            state = next;
        }
        Assert.True(sawSeaDemand);
        Assert.True(sawLanding);
        Assert.Equal(candidate.Target, state.Workers.Workers.Single(w => w.Id == worker.Id).TacticalTileId);
        if (paidTrip)
        {
            var debtor = state.Treasury.Get(worker.Owner);
            Assert.True(debtor.CashScaled.Sign < 0);
            var context = new SimulationContext(new TurnNumber(lastTurn + 1UL), new SimulationSeed(712UL));
            var following = phase.Resolve(new TurnResolutionInput(state, Array.Empty<ISimulationCommand>(), context), state);
            var followingDebit = Assert.IsType<FoundationNavalSettlementEvent>(following.Events.Last());
            Assert.Empty(followingDebit.Debits);
            var followingSale = Assert.Single(following.Events.OfType<FoundationTemporalSalesSettledEvent>());
            var cash = following.ResultingWorldState.Treasury.Get(worker.Owner);
            Assert.Equal(debtor.CashScaled + followingSale.Credits.Single(c => c.Civilization == worker.Owner).CashCreditScaled, cash.CashScaled);
            Assert.Equal(debtor.TotalNavalFareDebitsScaled, cash.TotalNavalFareDebitsScaled);
            Assert.Equal(hasher.Compute(following.ResultingWorldState),
                hasher.Compute(phase.ReplayPersistentJournal(state, following.EventLog, context)));
            // Use only actual verified market receipts, not the runtime's
            // private credit capability. Investment eligibility follows
            // the resulting balance, including partial debt amortization.
            if (cash.CashScaled < GlobalArenaMoneyScale.FromMoneyMicro(1UL))
                Assert.Throws<InvalidOperationException>(() =>
                    following.ResultingWorldState.Treasury.DebitConstruction(worker.Owner, 1UL));
            else
                Assert.Equal(cash.CashScaled - GlobalArenaMoneyScale.FromMoneyMicro(1UL),
                    following.ResultingWorldState.Treasury.DebitConstruction(worker.Owner, 1UL).Get(worker.Owner).CashScaled);
        }
    }

    [Fact]
    public void R234D2BPreviousWorkIsCanonicalAndNavalDepartureRespectsKnowledge()
    {
        var (world, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var worker = bound.Workers.Workers.First();
        var router = new FoundationConstructionApproachRouter(demo.Session.GeneratedWorld,
            incidence, fine, signature, new FoundationGroundEdgeTravelTimePolicy(1_400_000UL));
        var naval = router.NavalTransitions;
        var parameters = incidence.Refinement.FineParameters;
        var land = incidence.FineTopology.Cells.Where(c =>
            fine.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.Land &&
            fine.CanTraverseOnFoot((int)c.Id.Value - 1)).ToArray();
        var candidate = (from a in land
            let origin = new PhysicalTacticalTileId(parameters, a.Id)
            from b in a.AdjacentCellIds
            where fine.CrossingAtIndices((int)a.Id.Value - 1, (int)b.Value - 1) == FoundationFineTransportCrossingKind.Port
            let water = new PhysicalTacticalTileId(parameters, b)
            from c in land
            where c.Id != a.Id
            let target = new PhysicalTacticalTileId(parameters, c.Id)
            where naval.FindNextLandingStep(water, target).HasValue
            select (Origin: origin, Water: water, Target: target)).First();
        var region = incidence.TileIncidences[(int)candidate.Origin.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound.WithWorkers(
            new PhysicalWorkerRuntimeState(bound.Workers.Workers.Select(w => w.Id == worker.Id ?
                w.WithTacticalLocationAndActivity(candidate.Origin, region, PhysicalWorkerActivity.Other) : w),
                tacticalLocationsAuthoritative: true, occupationsAuthoritative: true))
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders()
            .SetWorkerBaseActivity(worker.Owner, worker.Id,
                new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining));
        opening = naval.Deploy(opening);
        var scheduler = new FoundationPersistentWorkerTurnScheduler(router,
            enableNavalContinuation: true, navalDepartureTimeMicro: 1_400_000UL);
        var hasher = new CanonicalWorldStateHasher();
        Assert.Null(naval.TryDepart(opening, opening, worker.Id, candidate.Target, 1, 1_400_000UL, null));
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var (closed, ev) = scheduler.Record(opening, context);
        Assert.Equal(28U, hasher.Compute(closed).FormatVersion);
        Assert.Equal(1UL, closed.EdgeTravels.PriorWorkTurn);
        Assert.Equal(hasher.Compute(closed), hasher.Compute(scheduler.Execute(opening, ev, context)));
        Assert.Contains(closed.EdgeTravels.PriorWork!, w => w.Node == candidate.Origin && w.Owner == worker.Owner);
        var noLinks = new FoundationCivilizationKnowledgeScope(
            new[] { candidate.Origin, candidate.Water, candidate.Target },
            Array.Empty<(PhysicalTacticalTileId, PhysicalTacticalTileId)>());
        Assert.Null(naval.TryDepart(closed, closed, worker.Id, candidate.Target, 2, 1_400_000UL, noLinks));
        Assert.Null(naval.TryDepart(closed, closed, worker.Id, candidate.Target, 3, 1_400_000UL, null));
        var departure = Assert.IsType<WorldState>(naval.TryDepart(closed, closed,
            worker.Id, candidate.Target, 2, 1_400_000UL, null));
        Assert.Equal(2UL, Assert.Single(departure.EdgeTravels.NavalVoyages!).EmbarkationTurn);
        Assert.Equal(1UL, departure.EdgeTravels.PriorWorkTurn);
        Assert.Equal(28U, hasher.Compute(departure).FormatVersion);
        Assert.Equal(hasher.Compute(departure), hasher.Compute(naval.TryDepart(closed, closed,
            worker.Id, candidate.Target, 2, 1_400_000UL, null)!));
        // Only the actual sea route is known. Even if the destination is
        // on the same continent, no unknown ground shortcut is authorized.
        var nodes = new List<PhysicalTacticalTileId> { candidate.Origin, candidate.Water };
        var links = new List<(PhysicalTacticalTileId, PhysicalTacticalTileId)> { (candidate.Origin, candidate.Water) };
        var at = candidate.Water;
        while (at != candidate.Target)
        {
            var next = naval.FindNextLandingStep(at, candidate.Target)!.Value;
            Assert.DoesNotContain(next, nodes);
            nodes.Add(next);
            links.Add((at, next));
            at = next;
        }
        var scope = new FoundationCivilizationKnowledgeScope(nodes, links);
        var scopes = closed.Civilizations.Civilizations.ToDictionary(c => c, _ => scope);
        var scoped = new FoundationPersistentWorkerTurnScheduler(router,
            enableNavalContinuation: true, navalDepartureTimeMicro: 1_400_000UL, navalScopes: scopes);
        var queued = closed.InsertWorkerOrder(worker.Owner, worker.Id, 0,
            FoundationWorkerOrderKind.Move, candidate.Target);
        var second = new SimulationContext(new TurnNumber(2UL), new SimulationSeed(712UL));
        var (sailed, timeline) = scoped.Record(queued, second);
        Assert.Equal(400_000UL, Assert.Single(sailed.EdgeTravels.Pending, p => p.Worker == worker.Id).RemainingMicro);
        Assert.Equal(2UL, Assert.Single(sailed.EdgeTravels.NavalVoyages!).EmbarkationTurn);
        Assert.All(timeline.Slices.Where(s => s.Worker == worker.Id),
            s => Assert.Equal(PhysicalWorkerActivity.Traveling, s.Activity));
        Assert.Equal(hasher.Compute(sailed), hasher.Compute(scoped.Execute(queued, timeline, second)));
        Assert.Equal(2UL, sailed.EdgeTravels.PriorWorkTurn);

    }

    [Fact]
    public void R234D2ANavalCalendarContinuesAndReplaysLandingWithResidualWork()
    {
        var (world, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var worker = bound.Workers.Workers.First();
        var coast = incidence.FineTopology.Edges.First(e =>
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Port &&
            e.IncidentCellIds.Any(n => fine.SurfaceAtIndex((int)n.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CanTraverseOnFoot((int)n.Value - 1)));
        var landId = coast.IncidentCellIds.Single(n =>
            fine.SurfaceAtIndex((int)n.Value - 1) == FoundationFineSurfaceKind.Land);
        var origin = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, landId);
        var water = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
            coast.IncidentCellIds.Single(n => n != landId));
        var region = incidence.TileIncidences[(int)landId.Value - 1].IncidentCoarseCellIds[0];
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound.WithWorkers(
            new PhysicalWorkerRuntimeState(bound.Workers.Workers.Select(w => w.Id == worker.Id ?
                w.WithTacticalLocationAndActivity(origin, region, PhysicalWorkerActivity.Other) : w),
                tacticalLocationsAuthoritative: true, occupationsAuthoritative: true))
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders()
            .SetWorkerBaseActivity(worker.Owner, worker.Id,
                new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining))
            .InsertWorkerOrder(worker.Owner, worker.Id, 0, FoundationWorkerOrderKind.Move, origin);
        var router = new FoundationConstructionApproachRouter(demo.Session.GeneratedWorld,
            incidence, fine, signature, new FoundationGroundEdgeTravelTimePolicy(1_400_000UL));
        var naval = router.NavalTransitions;
        var started = naval.Embark(naval.Deploy(opening), worker.Id, water, 1, 1_400_000UL,
            _ => new FoundationClosedNodeWorkEvidence(1_000_000U, 1_000_000UL, 1_000_000UL));
        var scheduler = new FoundationPersistentWorkerTurnScheduler(router, enableNavalContinuation: true);
        var legacy = new FoundationPersistentWorkerTurnScheduler(router);
        var hasher = new CanonicalWorldStateHasher();
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        Assert.Throws<InvalidOperationException>(() => legacy.Record(started, context));
        var afloat = naval.Advance(naval.Advance(started, worker.Id, 1_000_000UL).State, worker.Id, 400_000UL).State;
        var order = Assert.Single(afloat.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).Orders);
        var waiting = afloat.RemoveWorkerOrder(worker.Owner, worker.Id, order.Id);
        var (waited, waitEvent) = scheduler.Record(waiting, new SimulationContext(new TurnNumber(2UL), new SimulationSeed(712UL)));
        Assert.Empty(waited.EdgeTravels.Pending);
        Assert.Single(waited.EdgeTravels.NavalVoyages!);
        Assert.All(waitEvent.Slices.Where(s => s.Worker == worker.Id), s =>
            Assert.Equal(PhysicalWorkerActivity.Traveling, s.Activity));
        Assert.Empty(waitEvent.NavalLandings);
        var state = started;
        for (ulong turn = 1; turn <= 3; turn++)
        {
            context = new SimulationContext(new TurnNumber(turn), new SimulationSeed(712UL));
            var (next, ev) = scheduler.Record(state, context);
            Assert.Equal(hasher.Compute(next), hasher.Compute(scheduler.Execute(state, ev, context)));
            Assert.All(ev.Slices.GroupBy(s => s.Worker), g => Assert.Equal(1_000_000L, g.Sum(s => (long)s.DurationMicro)));
            var slices = ev.Slices.Where(s => s.Worker == worker.Id).ToArray();
            if (turn < 3)
            {
                Assert.All(slices, s => Assert.Equal(PhysicalWorkerActivity.Traveling, s.Activity));
                Assert.Empty(ev.NavalLandings);
                Assert.Single(next.EdgeTravels.NavalVoyages!);
                Assert.Equal(turn == 1 ? 400_000UL : 800_000UL,
                    Assert.Single(next.EdgeTravels.Pending).RemainingMicro);
            }
            else
            {
                var landing = Assert.Single(ev.NavalLandings);
                Assert.Equal(origin, landing.Destination);
                Assert.Equal(800_000U, landing.ArrivalMicro);
                Assert.Equal(800_000U, slices[0].DurationMicro);
                Assert.Equal(PhysicalWorkerActivity.Traveling, slices[0].Activity);
                Assert.Equal(200_000U, slices[1].DurationMicro);
                Assert.Equal(PhysicalWorkerActivity.Producing, slices[1].Activity);
                Assert.Equal(PhysicalWorkerOccupation.Mining, slices[1].Occupation);
                Assert.Empty(next.EdgeTravels.NavalVoyages!);
                Assert.Empty(next.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).Orders);
                Assert.Throws<InvalidOperationException>(() => scheduler.Execute(state,
                    ev with { NavalLandings = Array.Empty<FoundationNavalLanding>() }, context));
            }
            state = next;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void R234D1NavalVesselPersistsAcrossEdgesAndDisappearsOnLanding(bool priced)
    {
        var (world, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var worker = bound.Workers.Workers.First();
        var coast = incidence.FineTopology.Edges.First(e =>
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Port &&
            e.IncidentCellIds.Any(n => fine.SurfaceAtIndex((int)n.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CanTraverseOnFoot((int)n.Value - 1)));
        var landId = coast.IncidentCellIds.Single(n =>
            fine.SurfaceAtIndex((int)n.Value - 1) == FoundationFineSurfaceKind.Land);
        var origin = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, landId);
        var water = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
            coast.IncidentCellIds.Single(n => n != landId));
        var region = incidence.TileIncidences[(int)landId.Value - 1].IncidentCoarseCellIds[0];
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound.WithWorkers(
            new PhysicalWorkerRuntimeState(bound.Workers.Workers.Select(w => w.Id == worker.Id ?
                w.WithTacticalLocationAndActivity(origin, region, PhysicalWorkerActivity.Other) : w),
                tacticalLocationsAuthoritative: true, occupationsAuthoritative: true)));
        var hasher = new CanonicalWorldStateHasher();
        var legacyHash = hasher.Compute(opening);
        var naval = new FoundationNavalVoyageTransitions(demo.Session.GeneratedWorld, incidence, fine, signature);
        const ulong cargo = 2_000_000UL; // explicit QA equivalence, not balance
        Assert.Throws<InvalidOperationException>(() => naval.Deploy(opening, 0UL));
        var deployed = naval.Deploy(opening, priced ? cargo : null);
        Assert.Equal(priced ? 29U : 27U, hasher.Compute(deployed).FormatVersion);
        Assert.NotEqual(legacyHash, hasher.Compute(deployed));
        Assert.Throws<InvalidOperationException>(() => naval.Embark(deployed, worker.Id, water, 1, 1_400_000UL, _ => null));
        FoundationClosedNodeWorkEvidence Evidence(IReadOnlySet<CivilizationId> _) =>
            new(1_000_000U, 250_000UL, 1_000_000UL);
        var started = naval.Embark(deployed, worker.Id, water, 1, 1_400_000UL, Evidence);
        var voyage = Assert.Single(started.EdgeTravels.NavalVoyages!);
        Assert.Equal(750_000UL, voyage.PaidNumerator);
        if (priced)
        {
            var port = opening.Transport.Edges.Single(e => e.Edge == voyage.EmbarkationEdge);
            var rate = FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(port);
            Assert.Equal(rate, voyage.EmbarkationFreightMicroPerWholeCargo);
            var other = opening.Civilizations.Civilizations.Single(c => c != worker.Owner);
            var funding = opening.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                opening.Civilizations.Civilizations.Select(c => (c, 100_000_000UL))));
            var invested = funding.RecordMonetaryInfrastructureInvestment(other, port.Edge,
                port.NaturalConstructionCostMoneyMicro!.Value);
            var improved = invested.Transport.Edges.Single(e => e.Edge == port.Edge);
            var improvedRate = FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(improved);
            Assert.True(improvedRate < rate);
            var foreignTrip = naval.Embark(naval.Deploy(invested, cargo), worker.Id, water, 1, 1_400_000UL,
                _ => throw new InvalidOperationException("Activated port must bypass work."));
            var foreignVoyage = Assert.Single(foreignTrip.EdgeTravels.NavalVoyages!);
            Assert.Equal(improvedRate, foreignVoyage.EmbarkationFreightMicroPerWholeCargo);
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(improvedRate) * 2,
                FoundationNavalFareQuote.CalculateScaled(foreignVoyage, cargo));
            var expected = GlobalArenaMoneyScale.FromMoneyMicro(rate) * 3 / 2;
            Assert.Equal(expected, FoundationNavalFareQuote.CalculateScaled(voyage, cargo));
            Assert.Equal(BigInteger.Zero, FoundationNavalFareQuote.CalculateScaled(voyage with { PaidNumerator = 0UL }, cargo));
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(rate) * 2,
                FoundationNavalFareQuote.CalculateScaled(voyage with { PaidNumerator = voyage.PaidDenominator }, cargo));
            var altered = started.WithPhysicalEdgeTravel(started.Workers,
                started.EdgeTravels.ReplaceNavalVoyage(worker.Id, voyage with { EmbarkationFreightMicroPerWholeCargo = checked(rate + 1UL) }));
            Assert.NotEqual(hasher.Compute(started), hasher.Compute(altered));
            Assert.NotEqual(hasher.Compute(deployed), hasher.Compute(naval.Deploy(opening, cargo + 1UL)));
            Assert.Throws<InvalidOperationException>(() => started.EdgeTravels.ReplaceNavalVoyage(worker.Id,
                voyage with { EmbarkationFreightMicroPerWholeCargo = null }));
            Assert.Equal(BigInteger.Zero, FoundationNavalFareQuote.CalculateScaled(voyage with
                { PaidNumerator = 0UL, EmbarkationFreightMicroPerWholeCargo = ulong.MaxValue }, ulong.MaxValue));
            var large = voyage with { PaidNumerator = 1UL, PaidDenominator = 3UL, EmbarkationFreightMicroPerWholeCargo = ulong.MaxValue };
            Assert.Equal((BigInteger)ulong.MaxValue * ulong.MaxValue * GlobalArenaMoneyScale.ExactScaledPerMoneyMicro / 3_000_000UL,
                FoundationNavalFareQuote.CalculateScaled(large, ulong.MaxValue));
        }
        else
        {
            Assert.Null(voyage.EmbarkationFreightMicroPerWholeCargo);
            Assert.Throws<InvalidOperationException>(() => FoundationNavalFareQuote.CalculateScaled(voyage, cargo));
        }
        Assert.Equal(1_400_000UL, voyage.CrossingTimeMicro);
        Assert.Equal(hasher.Compute(started), hasher.Compute(naval.Embark(deployed, worker.Id, water, 1, 1_400_000UL, Evidence)));
        Assert.Throws<InvalidOperationException>(() => started.EdgeTravels.ReplaceNavalVoyage(worker.Id,
            voyage with { PaidDenominator = 0UL }));
        var changed = started.WithPhysicalEdgeTravel(started.Workers,
            started.EdgeTravels.ReplaceNavalVoyage(worker.Id, voyage with { PaidNumerator = 0UL }));
        Assert.NotEqual(hasher.Compute(started), hasher.Compute(changed));
        var first = naval.Advance(started, worker.Id, 1_000_000UL);
        Assert.Equal(400_000UL, Assert.Single(first.State.EdgeTravels.Pending).RemainingMicro);
        Assert.Equal(0UL, first.ResidualMicro);
        var sea = naval.Advance(first.State, worker.Id, 1_000_000UL);
        Assert.Equal(600_000UL, sea.ResidualMicro);
        Assert.Null(sea.Landed);
        Assert.Empty(sea.State.EdgeTravels.Pending);
        Assert.Equal(voyage, Assert.Single(sea.State.EdgeTravels.NavalVoyages!));
        Assert.Equal(water, sea.State.Workers.Workers.Single(w => w.Id == worker.Id).TacticalTileId);
        var returnCrossing = naval.StartNext(sea.State, worker.Id, origin);
        Assert.Equal(voyage.CrossingTimeMicro, Assert.Single(returnCrossing.EdgeTravels.Pending).OriginalDurationMicro);
        var returning = naval.Advance(returnCrossing, worker.Id, 600_000UL);
        var landed = naval.Advance(returning.State, worker.Id, 1_000_000UL);
        Assert.Equal(200_000UL, landed.ResidualMicro);
        Assert.Equal(voyage, landed.Landed);
        Assert.Empty(landed.State.EdgeTravels.NavalVoyages!);
        Assert.Empty(landed.State.EdgeTravels.Pending);
        Assert.Equal(origin, landed.State.Workers.Workers.Single(w => w.Id == worker.Id).TacticalTileId);
        Assert.Equal(priced ? 29U : 27U, hasher.Compute(landed.State).FormatVersion);
        if (priced)
            Assert.Equal(FoundationNavalFareQuote.CalculateScaled(voyage, cargo),
                FoundationNavalFareQuote.CalculateScaled(landed.Landed!, landed.State.EdgeTravels.NavalCargoMicroPerWorker!.Value));
        Assert.Equal(legacyHash, hasher.Compute(opening));
    }

    [Fact]
    public void R234CBoardingUsesCoastalTitleBeforeCalendarAndExactWorkShare()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var own = worker.Owner;
        var foreign = world.Civilizations.Civilizations.Single(c => c != own);
        var coast = incidence.FineTopology.Edges.First(e =>
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Port);
        var landId = coast.IncidentCellIds.Single(n =>
            fine.SurfaceAtIndex((int)n.Value - 1) == FoundationFineSurfaceKind.Land);
        var origin = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, landId);
        var water = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
            coast.IncidentCellIds.Single(n => n != landId));
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, coast.Id);
        world = world.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
            world.Civilizations.Civilizations.Select(c => (c, 5_000_000UL))));
        FoundationNavalBoardingDecision Read(WorldState w,
            Func<IReadOnlySet<CivilizationId>, FoundationClosedNodeWorkEvidence?> evidence) =>
            FoundationNavalBoardingPolicy.Evaluate(w, incidence, fine, own, origin, water, evidence);
        Assert.Equal(FoundationNavalBoardingStatus.NoPriorCalendar, Read(world, _ => null).Status);
        Assert.Equal(FoundationNavalBoardingStatus.InsufficientCoverage,
            Read(world, _ => new(999_999U, 1_000_000UL, 1_000_000UL)).Status);
        var shared = Read(world, eligible =>
        {
            Assert.Contains(foreign, eligible);
            return new(1_000_000U, 1_000_000UL, 100_000_000UL);
        });
        Assert.True(shared.IsAllowed);
        Assert.Equal(99_000_000UL, shared.PaidNumerator);
        Assert.Equal(100_000_000UL, shared.PaidDenominator);
        Assert.Equal(0UL, Read(world, _ => new(1_000_000U, 1_000_000UL, 1_000_000UL)).PaidNumerator);
        var enemy = world.WithDiplomacy(world.Diplomacy.WithRelation(own, foreign, BaselineDiplomacyRelationKind.Enemy));
        Assert.Equal(FoundationNavalBoardingStatus.InsufficientCoverage, Read(enemy, eligible =>
        {
            Assert.DoesNotContain(foreign, eligible);
            return new(0U, 0UL, 0UL);
        }).Status);
        var funded = world.RecordMonetaryInfrastructureInvestment(own, edge, 1UL);
        FoundationClosedNodeWorkEvidence? NeverRead(IReadOnlySet<CivilizationId> _) =>
            throw new InvalidOperationException("Infrastructure must bypass calendar.");
        Assert.Equal(new FoundationNavalBoardingDecision(FoundationNavalBoardingStatus.Allowed),
            Read(funded, NeverRead));
        var otherTitle = world.RecordMonetaryInfrastructureInvestment(foreign, edge, 1UL);
        var fullCharge = new FoundationNavalBoardingDecision(FoundationNavalBoardingStatus.Allowed, 1, 1);
        Assert.Equal(fullCharge, Read(otherTitle, NeverRead));
        Assert.Equal(fullCharge, Read(otherTitle.WithDiplomacy(otherTitle.Diplomacy.WithRelation(
            own, foreign, BaselineDiplomacyRelationKind.Ally)), NeverRead));
        Assert.Equal(FoundationNavalBoardingStatus.HostileInfrastructure,
            Read(otherTitle.WithDiplomacy(enemy.Diplomacy), NeverRead).Status);
        Assert.Equal(FoundationNavalBoardingStatus.InvalidCoastalCrossing,
            FoundationNavalBoardingPolicy.Evaluate(world, incidence, fine, own, water, origin, NeverRead).Status);
    }

    [Fact]
    public void R234CActualHostNaturalBoardingRequiresPreviousCommittedWork()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var owner = worker.Owner;
        var foreign = world.Civilizations.Civilizations.Single(c => c != owner);
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound.DeployInitialTreasury(
            CivilizationTreasuryRuntimeState.CreateOpening(bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        demo.Session.AcceptFineFirstOpening(opening, incidence, fine, signature);
        var crossing = incidence.FineTopology.Edges.First(e =>
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Port &&
            e.IncidentCellIds.Any(n => fine.SurfaceAtIndex((int)n.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CanTraverseOnFoot((int)n.Value - 1)));
        var landId = crossing.IncidentCellIds.Single(n =>
            fine.SurfaceAtIndex((int)n.Value - 1) == FoundationFineSurfaceKind.Land);
        var origin = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, landId);
        var water = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
            crossing.IncidentCellIds.Single(n => n != landId));
        var otherLand = incidence.FineTopology.Cells.First(c => c.Id != landId &&
            fine.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.Land &&
            fine.CanTraverseOnFoot((int)c.Id.Value - 1)).Id;
        var elsewhere = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, otherLand);
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
        {
            var node = w.Owner == owner ? origin : elsewhere;
            var coarse = incidence.TileIncidences[(int)node.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
            return w.WithTacticalLocationAndActivity(node, coarse, PhysicalWorkerActivity.Other);
        }), tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        demo.Session.AcceptSnapshot(opening);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>().ToDictionary(c => c, c => new CommodityId((uint)c));
        var wood = new CommodityId(100U);
        var stone = new CommodityId(101U);
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(wood, stone, 6_000_000UL, 5_000_000UL));
        var items = crops.Values.Append(wood).Append(stone).ToArray();
        var demand = new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => items.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var settlement = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r234c", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            maxProducerPasses: 64, useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true);
        var host = new FoundationTacticalHumanAiTurnHost(demo.Session, incidence,
            opening.Civilizations.Civilizations, new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy>(),
            enableMonetaryInfrastructure: true, settlementPolicy: settlement, fineGeography: fine, fineSignature: signature,
            physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
            constructionMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
            enableExperimentalLocalEconomy: true, enableDefaultAutomaticBase: true, enableExclusiveNodeLabor: true);
        Assert.Equal(FoundationNavalBoardingStatus.NoPriorCalendar, host.ReadNavalBoarding(owner, origin, water).Status);
        foreach (var w in opening.Workers.Workers)
            host.QueueHumanBaseActivity(w.Owner, w.Id,
                new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining));
        Assert.Equal(FoundationNavalBoardingStatus.NoPriorCalendar, host.ReadNavalBoarding(owner, origin, water).Status);
        host.SetHumanReady(owner);
        Assert.Null(host.TryCloseTurn());
        host.SetHumanReady(foreign);
        var close = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
        Assert.True(close.ReplayMatched);
        var ownDecision = host.ReadNavalBoarding(owner, origin, water);
        Assert.True(ownDecision.IsAllowed);
        Assert.Equal(0UL, ownDecision.PaidNumerator);
        var foreignDecision = host.ReadNavalBoarding(foreign, origin, water);
        Assert.True(foreignDecision.IsAllowed);
        Assert.Equal(foreignDecision.PaidDenominator, foreignDecision.PaidNumerator);
        Assert.Equal(close.Hash, host.StateHash);
    }

    [Fact]
    public void R234BWorkCoverageAndWorkShareAreIndependent()
    {
        var (world, worker, destination, _, _, _) = Fixture();
        var own = worker.Owner;
        var foreign = world.Workers.Workers.First(w => w.Owner != own);
        var node = worker.TacticalTileId!.Value;
        var owners = world.Workers.Workers.ToDictionary(w => w.Id, w => w.Owner);
        var eligible = new HashSet<CivilizationId> { own, foreign.Owner };
        FoundationPersistentWorkerSlice Work(PhysicalWorkerId id, uint start, uint duration) =>
            new(id, node, start, duration, PhysicalWorkerActivity.Producing,
                PhysicalWorkerOccupation.Mining, null);
        var both = new[] { Work(worker.Id, 0, 1_000_000), Work(foreign.Id, 0, 1_000_000) };
        var equal = FoundationClosedNodeWorkProjector.Read(both, owners, node, own, eligible);
        Assert.True(equal.HasFullCoverage);
        Assert.Equal(1_000_000UL, equal.OwnWorkMicro);
        Assert.Equal(2_000_000UL, equal.EligibleWorkMicro);
        Assert.Equal(1_000_000UL, equal.ForeignWorkMicro);
        var sequential = FoundationClosedNodeWorkProjector.Read(
            new[] { Work(worker.Id, 0, 400_000), Work(foreign.Id, 400_000, 600_000) },
            owners, node, own, eligible);
        Assert.True(sequential.HasFullCoverage);
        Assert.Equal(400_000UL, sequential.OwnWorkMicro);
        Assert.Equal(1_000_000UL, sequential.EligibleWorkMicro);
        var overlap = FoundationClosedNodeWorkProjector.Read(
            new[] { Work(worker.Id, 0, 600_000), Work(foreign.Id, 0, 600_000) },
            owners, node, own, eligible);
        Assert.False(overlap.HasFullCoverage);
        Assert.Equal(600_000U, overlap.CoverageMicro);
        Assert.Equal(1_200_000UL, overlap.EligibleWorkMicro);
        var excluded = FoundationClosedNodeWorkProjector.Read(
            new[] { Work(worker.Id, 0, 400_000), Work(foreign.Id, 400_000, 600_000) },
            owners, node, own, new HashSet<CivilizationId> { own });
        Assert.Equal(400_000U, excluded.CoverageMicro);
        Assert.Equal(400_000UL, excluded.EligibleWorkMicro);
        var nonWork = FoundationClosedNodeWorkProjector.Read(new[]
        {
            Work(worker.Id, 0, 1_000_000) with { Activity = PhysicalWorkerActivity.Traveling },
            Work(foreign.Id, 0, 1_000_000) with { Activity = PhysicalWorkerActivity.Military },
            Work(worker.Id, 0, 1_000_000) with { Activity = PhysicalWorkerActivity.Other, Occupation = PhysicalWorkerOccupation.Unassigned },
            Work(worker.Id, 0, 1_000_000) with { Node = destination }
        }, owners, node, own, eligible);
        Assert.Equal(0U, nonWork.CoverageMicro);
        Assert.Equal(0UL, nonWork.EligibleWorkMicro);
        var constructionAndOperation = FoundationClosedNodeWorkProjector.Read(new[]
        {
            Work(worker.Id, 0, 500_000) with { Activity = PhysicalWorkerActivity.Other, Occupation = PhysicalWorkerOccupation.Unassigned, ProjectId = 1UL },
            Work(foreign.Id, 500_000, 500_000) with { Activity = PhysicalWorkerActivity.Other, Occupation = PhysicalWorkerOccupation.PortOperations }
        }, owners, node, own, eligible);
        Assert.True(constructionAndOperation.HasFullCoverage);
        Assert.Equal(500_000UL, constructionAndOperation.OwnWorkMicro);
    }

    [Fact]
    public void R233ECoordinatorAlternatesAndFallsBackWithoutMixedPlans()
    {
        var (world, worker, destination, _, incidence, _) = Fixture();
        var source = worker.TacticalTileId!.Value;
        var workers = world.Workers.Workers.Where(w => w.Owner == worker.Owner).OrderBy(w => w.Id.Value)
            .Select(w => new FoundationPersistentAiWorker(w.Id, source, PhysicalWorkerActivity.Producing,
                false, FoundationWorkerOrderQueue.Empty(w.Id, w.Owner))).ToArray();
        var id = incidence.FineTopology.Edges.First(e => e.IncidentCellIds.Contains(source.FineStrategicCellId)).Id;
        var investment = new FoundationAiInvestmentOpportunity(new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, id),
            source, 1_000_000UL, 100_000UL, 100_000UL, 80_000UL);
        var view = new FoundationPersistentAiView(worker.Owner, new TurnNumber(1UL), workers)
        {
            FundingAvailable = true, AutomaticBaseAvailable = true, DefaultAutomaticBase = true,
            OwnCashScaled = GlobalArenaMoneyScale.FromMoneyMicro(1_000_000UL),
            InvestmentOpportunities = new[] { investment },
            AdjacentOpportunities = new[] { new FoundationAiAdjacentOpportunity(source, destination, 100, 100) }
        };
        var coordinator = new FoundationPersistentAutonomousEconomicAiPolicy();
        var odd = coordinator.PlanTurn(view);
        Assert.Equal(FoundationWorkerOrderKind.Move, Assert.Single(odd.Edits).OrderKind);
        Assert.Null(odd.Funding);
        var evenView = view with { Turn = new TurnNumber(2UL) };
        var even = coordinator.PlanTurn(evenView);
        Assert.Empty(even.Edits);
        Assert.Equal(investment.Edge, Assert.IsType<FoundationAiFundingIntent>(even.Funding).Edge);
        var noExpansion = coordinator.PlanTurn(view with { AdjacentOpportunities = Array.Empty<FoundationAiAdjacentOpportunity>() });
        Assert.Empty(noExpansion.Edits);
        Assert.Equal(investment.Edge, Assert.IsType<FoundationAiFundingIntent>(noExpansion.Funding).Edge);
        var noFunding = coordinator.PlanTurn(evenView with { FundingAvailable = false });
        Assert.Equal(Assert.Single(odd.Edits), Assert.Single(noFunding.Edits));
        Assert.Null(noFunding.Funding);
        var tooFew = coordinator.PlanTurn(evenView with { Workers = workers.Take(2).ToArray() });
        Assert.Empty(tooFew.Edits);
        Assert.Null(tooFew.Funding);
        var localOnly = coordinator.PlanTurn(view with { DefaultAutomaticBase = false });
        Assert.Equal(3, localOnly.Edits.Count);
        Assert.All(localOnly.Edits, e => Assert.Equal(FoundationPersistentOrderEditKind.SetBaseActivity, e.Kind));
        Assert.Null(localOnly.Funding);
    }

    [Fact]
    public void R235GProductivePolicyGuardsCashWorkAndCoordinatorExclusivity()
    {
        var (world, worker, destination, _, incidence, _) = Fixture();
        var source = worker.TacticalTileId!.Value;
        var workers = world.Workers.Workers.Where(w => w.Owner == worker.Owner).OrderBy(w => w.Id.Value)
            .Select(w => new FoundationPersistentAiWorker(w.Id, source, PhysicalWorkerActivity.Producing,
                false, FoundationWorkerOrderQueue.Empty(w.Id, w.Owner))).ToArray();
        var quote = new FoundationAiProductiveOpportunity(new FoundationProductiveTarget(source,
            FoundationProductiveActivity.Mining), 100_000UL, 100_000UL, 400_000_000_000L, 600_000_000_000L);
        var view = new FoundationPersistentAiView(worker.Owner, new TurnNumber(2UL), workers)
        {
            FundingAvailable = true, AutomaticBaseAvailable = true, DefaultAutomaticBase = true,
            OwnCashScaled = GlobalArenaMoneyScale.FromMoneyMicro(1_000_000UL),
            ProductiveOpportunities = new[] { quote },
            AdjacentOpportunities = new[] { new FoundationAiAdjacentOpportunity(source, destination, 100, 100) }
        };
        var policy = new FoundationPersistentProductiveInvestmentAiPolicy();
        var selected = Assert.IsType<FoundationAiProductiveFundingIntent>(policy.PlanProductiveFunding(view));
        Assert.Equal(quote.Target, selected.Target);
        Assert.Equal(workers[^1].Id, Assert.Single(selected.Assignments).Worker);
        Assert.Null(policy.PlanProductiveFunding(view with { OwnCashScaled = GlobalArenaMoneyScale.FromMoneyMicro(999_999UL) }));
        Assert.Null(policy.PlanProductiveFunding(view with { Workers = workers.Take(2).ToArray() }));
        Assert.Null(policy.PlanProductiveFunding(view with { ProductiveOpportunities = new[] { quote with { RequiredWorkMicro = 9_000_000UL } } }));
        Assert.Null(policy.PlanProductiveFunding(view with { ProductiveOpportunities = new[] { quote with { IncrementalRevenueNumerator = BigInteger.Zero } } }));
        var coordinator = new FoundationPersistentAutonomousEconomicAiPolicy();
        var even = coordinator.PlanStrategicTurn(view);
        Assert.Empty(even.Edits);
        Assert.Null(even.Funding);
        Assert.Equal(quote.Target, Assert.IsType<FoundationAiProductiveFundingIntent>(even.Productive).Target);
        var odd = coordinator.PlanStrategicTurn(view with { Turn = new TurnNumber(1UL) });
        Assert.Single(odd.Edits);
        Assert.Null(odd.Productive);
        Assert.Null(odd.Funding);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void R235GActualProductiveAiUsesKnownOwnNodeEvidenceAndCanonicalFunding(bool known)
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var owner = worker.Owner;
        var human = world.Civilizations.Civilizations.Single(c => c != owner);
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound.DeployInitialTreasury(
            CivilizationTreasuryRuntimeState.CreateOpening(bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(Enum.GetValues<FoundationProductiveActivity>()
                .Select(a => new FoundationProductiveReference(a, 100_000UL)));
        demo.Session.AcceptFineFirstOpening(opening, incidence, fine, signature);
        var crossing = incidence.FineTopology.Edges.First(e =>
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground &&
            e.IncidentCellIds.All(n => fine.SurfaceAtIndex((int)n.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CanTraverseOnFoot((int)n.Value - 1)));
        var source = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, crossing.IncidentCellIds[0]);
        var target = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, crossing.IncidentCellIds[1]);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        var census = opening.Workers.Workers.Select(w =>
        {
            var node = w.Owner == owner ? source : target;
            var coarse = incidence.TileIncidences[(int)node.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
            return w.WithTacticalLocationAndActivity(node, coarse, PhysicalWorkerActivity.Other);
        });
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(census,
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        demo.Session.AcceptSnapshot(opening);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>().ToDictionary(c => c, c => new CommodityId((uint)c));
        var wood = new CommodityId(100U);
        var stone = new CommodityId(101U);
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(wood, stone, 6_000_000UL, 5_000_000UL));
        var items = crops.Values.Append(wood).Append(stone).ToArray();
        var demand = new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => items.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var settlement = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r233d2", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            maxProducerPasses: 64, useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true);
        var scopes = new Dictionary<CivilizationId, FoundationCivilizationKnowledgeScope>
        {
            [owner] = new(known ? new[] { source } : new[] { target },
                Array.Empty<(PhysicalTacticalTileId, PhysicalTacticalTileId)>()),
            [human] = new(new[] { source, target }, new[] { (source, target) })
        };
        var policy = new FoundationPersistentProductiveInvestmentAiPolicy();
        var host = new FoundationTacticalHumanAiTurnHost(demo.Session, incidence, new[] { human },
            new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy> { [owner] = policy },
            enableMonetaryInfrastructure: true, settlementPolicy: settlement, fineGeography: fine, fineSignature: signature,
            physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
            constructionMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
            enableExperimentalLocalEconomy: true, enableDefaultAutomaticBase: true, knowledgeScopes: scopes);
        foreach (var w in opening.Workers.Workers.Where(w => w.Owner == human))
            host.QueueHumanBaseActivity(human, w.Id,
                new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining));
        var hash = host.StateHash;
        host.PrepareAiCivilizations();
        Assert.Equal(hash, host.StateHash);
        host.SetHumanReady(human);
        var first = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
        Assert.Empty(first.ProductiveFunding);
        Assert.True(first.ReplayMatched);
        hash = host.StateHash;
        host.PrepareAiCivilizations();
        Assert.Equal(hash, host.StateHash);
        host.SetHumanReady(human);
        var second = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
        Assert.True(second.ReplayMatched);
        if (!known)
        {
            Assert.Empty(second.ProductiveFunding);
            Assert.Empty(host.Snapshot.ProductiveInfrastructure.Projects);
            return;
        }
        var funding = Assert.Single(second.ProductiveFunding);
        Assert.Equal(owner, funding.Investor);
        Assert.Equal(source, funding.Target.Node);
        Assert.Equal(100_000UL, funding.MoneyMicro);
        Assert.Equal(100_000UL, funding.RequiredWorkMicro);
        Assert.Single(funding.Assignments);
        var project = Assert.Single(host.Snapshot.ProductiveInfrastructure.Projects);
        Assert.Equal(funding.ProjectId, project.Id);
        Assert.True(project.IsActivated);
        Assert.Equal(funding.MoneyMicro, host.Snapshot.ProductiveInfrastructure.Read(funding.Target).ActivatedCapitalMoneyMicro);
    }

    private sealed class R233D2EvidenceProbe : FoundationPersistentEconomicAiPolicy
    {
        internal override bool RequiresInvestmentCandidates => true;
        public FoundationPersistentAiView? View { get; private set; }
        public override IReadOnlyList<FoundationPersistentOrderEdit> PlanPersistent(FoundationPersistentAiView view)
        {
            View = view;
            return Array.Empty<FoundationPersistentOrderEdit>();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void R233D2ActualParticipantTradeProjectsOnlyKnownIncidentInvestment(bool known)
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var owner = worker.Owner;
        var human = world.Civilizations.Civilizations.Single(c => c != owner);
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound.DeployInitialTreasury(
            CivilizationTreasuryRuntimeState.CreateOpening(bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        demo.Session.AcceptFineFirstOpening(opening, incidence, fine, signature);
        var crossing = incidence.FineTopology.Edges.First(e =>
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground &&
            e.IncidentCellIds.All(n => fine.SurfaceAtIndex((int)n.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CanTraverseOnFoot((int)n.Value - 1)));
        var source = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, crossing.IncidentCellIds[0]);
        var target = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, crossing.IncidentCellIds[1]);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        var census = opening.Workers.Workers.Select(w =>
        {
            var node = w.Owner == owner ? source : target;
            var coarse = incidence.TileIncidences[(int)node.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
            return w.WithTacticalLocationAndActivity(node, coarse, PhysicalWorkerActivity.Other);
        });
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(census,
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        demo.Session.AcceptSnapshot(opening);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>().ToDictionary(c => c, c => new CommodityId((uint)c));
        var wood = new CommodityId(100U);
        var stone = new CommodityId(101U);
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(wood, stone, 6_000_000UL, 5_000_000UL));
        var items = crops.Values.Append(wood).Append(stone).ToArray();
        var demand = new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => items.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var settlement = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r233d2", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            maxProducerPasses: 64, useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true);
        var scopes = new Dictionary<CivilizationId, FoundationCivilizationKnowledgeScope>
        {
            [owner] = new(new[] { source, target }, known ? new[] { (source, target) } :
                Array.Empty<(PhysicalTacticalTileId, PhysicalTacticalTileId)>()),
            [human] = new(new[] { source, target }, new[] { (source, target) })
        };
        var probe = new R233D2EvidenceProbe();
        var host = new FoundationTacticalHumanAiTurnHost(demo.Session, incidence, new[] { human },
            new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy> { [owner] = probe },
            enableMonetaryInfrastructure: true, settlementPolicy: settlement, fineGeography: fine, fineSignature: signature,
            physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
            constructionMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
            enableExperimentalLocalEconomy: true, enableDefaultAutomaticBase: true, knowledgeScopes: scopes);
        foreach (var w in opening.Workers.Workers.Where(w => w.Owner == human))
            host.QueueHumanBaseActivity(human, w.Id,
                new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining));
        var eligibleWorkOwners = new HashSet<CivilizationId> { owner, human };
        Assert.Null(host.ReadLastClosedNodeWork(target, human, eligibleWorkOwners));
        host.PrepareAiCivilizations();
        Assert.Empty(probe.View!.InvestmentOpportunities);
        host.SetHumanReady(human);
        var closed = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
        Assert.True(closed.ReplayMatched);
        var work = Assert.IsType<FoundationClosedNodeWorkEvidence>(
            host.ReadLastClosedNodeWork(target, human, eligibleWorkOwners));
        Assert.True(work.HasFullCoverage);
        Assert.Equal(3_000_000UL, work.OwnWorkMicro);
        Assert.Equal(work.OwnWorkMicro, work.EligibleWorkMicro);
        Assert.Equal(closed.Hash, host.StateHash);
        var load = Assert.Single(closed.TemporalEconomicSettlement!.AuditedParticipantEdges![owner], e => e.Edge == edge);
        Assert.True(load.TotalCargoMicro > 0);
        var hash = host.StateHash;
        host.PrepareAiCivilizations();
        Assert.Equal(hash, host.StateHash);
        if (!known) Assert.Empty(probe.View!.InvestmentOpportunities);
        else
        {
            var candidate = Assert.Single(probe.View!.InvestmentOpportunities);
            Assert.Equal(edge, candidate.Edge);
            Assert.Equal(source, candidate.Source);
            Assert.Equal(load.TotalCargoMicro, candidate.CargoMicro);
            var actual = host.Snapshot.Transport.Edges.Single(e => e.Edge == edge);
            Assert.Equal(FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(actual), candidate.UnitCostBeforeMicro);
            Assert.Equal(FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(actual, candidate.MoneyMicro), candidate.UnitCostAfterMicro);
            Assert.True(GlobalArenaMoneyScale.FromMoneyMicro(candidate.MoneyMicro) * 10 <= probe.View.OwnCashScaled);
            Assert.True(candidate.SavingNumerator > 0);
        }
        host.SetHumanReady(human);
        var next = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
        Assert.True(next.ReplayMatched);
        Assert.Empty(next.PersistentFunding);
    }

    [Fact]
    public void R233BLocalProductionAiDelegatesOnlyUncommandedWorkers()
    {
        var (world, worker, _, _, _, _) = Fixture();
        var queue = FoundationWorkerOrderQueue.Empty(worker.Id, worker.Owner);
        var row = new FoundationPersistentAiWorker(worker.Id, worker.TacticalTileId!.Value,
            worker.Activity, false, queue);
        var view = new FoundationPersistentAiView(worker.Owner, new TurnNumber(1UL), new[] { row });
        var policy = new FoundationPersistentLocalProductionAiPolicy();
        Assert.Empty(policy.PlanPersistent(view));
        var enabled = view with { AutomaticBaseAvailable = true };
        var decision = Assert.Single(policy.PlanPersistent(enabled));
        Assert.Equal(worker.Owner, decision.Issuer);
        Assert.Equal(worker.Id, decision.Worker);
        Assert.Equal(FoundationPersistentOrderEditKind.SetBaseActivity, decision.Kind);
        Assert.Equal(FoundationWorkerBaseMode.Automatic, decision.BaseActivity!.Mode);
        Assert.Empty(policy.PlanPersistent(enabled with { DefaultAutomaticBase = true }));
        Assert.Empty(policy.PlanPersistent(enabled with { Workers = new[] { row with { Crossing = true } } }));
        var manual = queue.SetBaseActivity(worker.Owner,
            new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining));
        Assert.Empty(policy.PlanPersistent(enabled with { Workers = new[] { row with { Queue = manual } } }));
        var busy = queue.Insert(worker.Owner, 0, FoundationWorkerOrderKind.Occupation,
            occupation: PhysicalWorkerOccupation.Agriculture);
        Assert.Empty(policy.PlanPersistent(enabled with { Workers = new[] { row with { Queue = busy } } }));
        var automatic = queue.SetBaseActivity(worker.Owner,
            new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Automatic));
        Assert.Empty(policy.PlanPersistent(enabled with { Workers = new[] { row with { Queue = automatic } } }));
    }

    [Fact]
    public void R233CExpansionPolicyPreservesAnchorsAndReservations()
    {
        var (world, worker, destination, _, _, _) = Fixture();
        var own = world.Workers.Workers.Where(w => w.Owner == worker.Owner).OrderBy(w => w.Id.Value)
            .Select(w => new FoundationPersistentAiWorker(w.Id, worker.TacticalTileId!.Value,
                PhysicalWorkerActivity.Producing, false, FoundationWorkerOrderQueue.Empty(w.Id, w.Owner))).ToArray();
        Assert.Equal(3, own.Length);
        var edge = new FoundationAiAdjacentOpportunity(own[0].Node, destination, 100, 100);
        var view = new FoundationPersistentAiView(worker.Owner, new TurnNumber(1UL), own)
        {
            DefaultAutomaticBase = true, AutomaticBaseAvailable = true,
            AdjacentOpportunities = new[] { edge }
        };
        var ai = new FoundationPersistentExpansionAiPolicy();
        var decision = Assert.Single(ai.PlanPersistent(view));
        Assert.Equal(own[^1].Id, decision.Worker);
        Assert.Equal((PhysicalTacticalTileId?)destination, decision.Destination);
        Assert.Equal(FoundationWorkerOrderKind.Move, decision.OrderKind);
        Assert.Equal(decision, Assert.Single(ai.PlanPersistent(view with { Workers = own.Reverse().ToArray() })));
        Assert.Empty(ai.PlanPersistent(view with { Workers = own.Take(2).ToArray() }));
        // Equal productivity: the same opportunity becomes unattractive
        // as physical travel takes a greater share of the planning horizon.
        Assert.Empty(ai.PlanPersistent(view with { AdjacentOpportunities = new[] { edge with { CrossingTimeMicro = 5_000_000UL } } }));
        Assert.Empty(ai.PlanPersistent(view with { AdjacentOpportunities = new[] { edge with { CrossingTimeMicro = 100_000_000UL } } }));
        Assert.Equal(decision, Assert.Single(ai.PlanPersistent(view with
        {
            AdjacentOpportunities = new[] { edge with { CrossingTimeMicro = 2_000_000UL } }
        })));
        Assert.Empty(ai.PlanPersistent(view with { AdjacentOpportunities = new[] { edge with { CrossingTimeMicro = 0UL } } }));
        Assert.Equal(decision, Assert.Single(ai.PlanPersistent(view with
        {
            AdjacentOpportunities = new[] { edge with { SourcePotential = 1_000_000, DestinationPotential = 1_000_000 } }
        })));
        Assert.Empty(ai.PlanPersistent(view with { AdjacentOpportunities = new[] { edge with { DestinationPotential = 60 } } }));
        Assert.Empty(ai.PlanPersistent(view with { Workers = new[] { own[0], own[1], own[2] with { Crossing = true } } }));
        var reserved = own[2].Queue.Insert(worker.Owner, 0, FoundationWorkerOrderKind.Move, destination: destination);
        Assert.Empty(ai.PlanPersistent(view with { Workers = new[] { own[0], own[1], own[2] with { Queue = reserved } } }));
        Assert.Empty(ai.PlanPersistent(view with { Workers = new[] { own[0], own[1], own[2] with { Node = destination } } }));
    }

    [Fact]
    public void R234GExpansionRejectsUnaffordableOrUnprofitableNavalFare()
    {
        var (world, worker, destination, _, _, _) = Fixture();
        var own = world.Workers.Workers.Where(w => w.Owner == worker.Owner).OrderBy(w => w.Id.Value)
            .Select(w => new FoundationPersistentAiWorker(w.Id, worker.TacticalTileId!.Value,
                PhysicalWorkerActivity.Producing, false, FoundationWorkerOrderQueue.Empty(w.Id, w.Owner))).ToArray();
        var opportunity = new FoundationAiAdjacentOpportunity(own[0].Node, destination,
            1_000_000_000_000L, 1_000_000_000_000L, 2_000_000UL) { IsNaval = true };
        var view = new FoundationPersistentAiView(worker.Owner, new TurnNumber(1UL), own)
        {
            DefaultAutomaticBase = true, AutomaticBaseAvailable = true,
            OwnCashScaled = GlobalArenaMoneyScale.FromMoneyMicro(10_000_000UL),
            AdjacentOpportunities = new[] { opportunity }
        };
        var ai = new FoundationPersistentExpansionAiPolicy();
        Assert.Single(ai.PlanPersistent(view));
        var small = opportunity with { FareScaled = GlobalArenaMoneyScale.FromMoneyMicro(100_000UL) };
        Assert.Single(ai.PlanPersistent(view with { AdjacentOpportunities = new[] { small } }));
        Assert.Empty(ai.PlanPersistent(view with { OwnCashScaled = BigInteger.Zero,
            AdjacentOpportunities = new[] { small } }));
        var large = opportunity with { FareScaled = GlobalArenaMoneyScale.FromMoneyMicro(5_000_000UL) };
        Assert.Empty(ai.PlanPersistent(view with { AdjacentOpportunities = new[] { large } }));
        Assert.Empty(ai.PlanPersistent(view with { AdjacentOpportunities = new[] {
            opportunity with { CrossingTimeMicro = 100_000_000UL } } }));
    }

    [Theory]
    [InlineData(0)] // authorized natural trip after real work
    [InlineData(1)] // endpoints known, links unknown
    [InlineData(2)] // prohibitive travel time
    [InlineData(3)] // prohibitive foreign fare
    public void R234GActualAiHostUsesKnownAffordableNavalRoute(int mode)
    {
        var (world, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var worker = bound.Workers.Workers.First();
        var router = new FoundationConstructionApproachRouter(demo.Session.GeneratedWorld,
            incidence, fine, signature, new FoundationGroundEdgeTravelTimePolicy(1_400_000UL));
        var naval = router.NavalTransitions;
        var parameters = incidence.Refinement.FineParameters;
        var land = incidence.FineTopology.Cells.Where(c =>
            fine.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.Land &&
            fine.CanTraverseOnFoot((int)c.Id.Value - 1)).ToArray();
        var candidate = (from a in land
            let origin = new PhysicalTacticalTileId(parameters, a.Id)
            from b in a.AdjacentCellIds
            where fine.CrossingAtIndices((int)a.Id.Value - 1, (int)b.Value - 1) == FoundationFineTransportCrossingKind.Port
            let water = new PhysicalTacticalTileId(parameters, b)
            from c in land
            where c.Id != a.Id
            let target = new PhysicalTacticalTileId(parameters, c.Id)
            where naval.FindNextLandingStep(water, target).HasValue
            select (Origin: origin, Water: water, Target: target)).First();
        var foreignNode = new PhysicalTacticalTileId(parameters, land.First(c => c.Id != candidate.Origin.FineStrategicCellId &&
            c.Id != candidate.Target.FineStrategicCellId).Id);
        var census = bound.Workers.Workers.Select(w =>
        {
            var node = w.Owner == worker.Owner ? candidate.Origin : foreignNode;
            var region = incidence.TileIncidences[(int)node.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
            return w.WithTacticalLocationAndActivity(node, region, PhysicalWorkerActivity.Other).WithUniformCityDemography();
        });
        // Adopt signed geography with the original census reference.
        // Relocate the QA workers only after this one-time boundary.
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))));
        demo.Session.AcceptFineFirstOpening(opening, incidence, fine, signature);
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(census,
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        if (mode == 3)
        {
            var edge = incidence.FineTopology.Edges.Single(e =>
                e.IncidentCellIds.Contains(candidate.Origin.FineStrategicCellId) &&
                e.IncidentCellIds.Contains(candidate.Water.FineStrategicCellId));
            var foreign = opening.Civilizations.Civilizations.Single(c => c != worker.Owner);
            opening = opening.RecordMonetaryInfrastructureInvestment(foreign,
                new PhysicalTacticalEdgeId(parameters, edge.Id), 1UL);
        }
        opening = opening.WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        opening = naval.Deploy(opening, mode == 3 ? 1_000_000_000_000_000UL : 2_000_000UL);
        var nodes = new List<PhysicalTacticalTileId> { candidate.Origin, candidate.Water };
        var links = new List<(PhysicalTacticalTileId, PhysicalTacticalTileId)> { (candidate.Origin, candidate.Water) };
        var at = candidate.Water;
        while (at != candidate.Target)
        {
            var next = naval.FindNextLandingStep(at, candidate.Target)!.Value;
            Assert.DoesNotContain(next, nodes);
            nodes.Add(next);
            links.Add((at, next));
            at = next;
        }
        var scope = new FoundationCivilizationKnowledgeScope(nodes, mode == 1 ?
            Array.Empty<(PhysicalTacticalTileId, PhysicalTacticalTileId)>() : links);
        var scopes = opening.Civilizations.Civilizations.ToDictionary(c => c, _ => scope);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>().ToDictionary(c => c, c => new CommodityId((uint)c));
        var wood = new CommodityId(100U);
        var stone = new CommodityId(101U);
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(wood, stone, 6_000_000UL, 5_000_000UL));
        var items = crops.Values.Append(wood).Append(stone).ToArray();
        var demand = new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => items.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var economy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r234d2c", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            maxProducerPasses: 64, useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true);
        demo.Session.AcceptSnapshot(opening);
        var human = opening.Civilizations.Civilizations.Single(c => c != worker.Owner);
        ulong naturalTime = mode == 2 ? 100_000_000UL : 2_000_000UL / (ulong)links.Count;
        if (mode == 3)
        {
            var quote = Assert.Single(naval.ReadExpansionQuotes(opening, worker.Id, 1UL, naturalTime,
                scope, FoundationPersistentExpansionAiPolicy.ExpansionHorizonMicro));
            var departed = Assert.IsType<WorldState>(naval.TryDepart(opening, opening, worker.Id,
                candidate.Target, 1UL, naturalTime, scope));
            var voyage = Assert.Single(departed.EdgeTravels.NavalVoyages!);
            Assert.Equal(candidate.Target, quote.Target);
            Assert.Equal(voyage.CrossingTimeMicro * (ulong)links.Count, quote.TimeMicro);
            Assert.Equal(FoundationNavalFareQuote.CalculateScaled(voyage, opening.EdgeTravels.NavalCargoMicroPerWorker!.Value),
                quote.FareScaled);
            Assert.True(quote.FareScaled > opening.Treasury.Get(worker.Owner).CashScaled);
        }
        var host = new FoundationTacticalHumanAiTurnHost(demo.Session, incidence, new[] { human },
            new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy>
            { [worker.Owner] = new FoundationPersistentAutonomousEconomicAiPolicy() },
            enableMonetaryInfrastructure: true, settlementPolicy: economy, fineGeography: fine,
            fineSignature: signature, physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
            constructionMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
            enableExperimentalLocalEconomy: true, enableDefaultAutomaticBase: true,
            knowledgeScopes: scopes, enableExclusiveNodeLabor: true, navalDepartureTimeMicro: naturalTime);
        foreach (var w in opening.Workers.Workers.Where(w => w.Owner == human))
            host.QueueHumanBaseActivity(human, w.Id,
                new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining));
        for (int turn = 1; turn <= 2; turn++)
        {
            var hash = host.StateHash;
            host.PrepareAiCivilizations();
            Assert.Equal(hash, host.StateHash);
            host.SetHumanReady(human);
            var close = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
            Assert.True(close.ReplayMatched);
            Assert.Equal(close.Hash, host.StateHash);
            var moves = close.PersistentEdits.Where(e => e.Edit.Issuer == worker.Owner &&
                e.Edit.OrderKind == FoundationWorkerOrderKind.Move).ToArray();
            if (mode == 0 && turn == 2)
            {
                var move = Assert.Single(moves).Edit;
                Assert.Equal(candidate.Target, move.Destination);
                Assert.Equal(move.Worker, Assert.Single(host.Snapshot.EdgeTravels.NavalVoyages!).Worker);
                Assert.Contains(close.PersistentTimeline!.Slices, s => s.Worker == move.Worker &&
                    s.Activity == PhysicalWorkerActivity.Traveling);
            }
            else Assert.Empty(moves);
        }
        if (mode == 0)
        {
            host.PrepareAiCivilizations();
            host.SetHumanReady(human);
            var close = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
            Assert.True(close.ReplayMatched);
            var landing = Assert.Single(close.PersistentTimeline!.NavalLandings);
            Assert.Equal(candidate.Target, landing.Destination);
            Assert.Equal(0UL, landing.Voyage.PaidNumerator);
            Assert.Equal(close.Hash, host.StateHash);
        }
        else Assert.Empty(host.Snapshot.EdgeTravels.NavalVoyages!);
    }

    [Fact]
    public void R233C1KnownSubgraphRequiresKnownEndpointsAndUndirectedEdges()
    {
        var (_, worker, destination, _, _, _) = Fixture();
        var source = worker.TacticalTileId!.Value;
        Assert.Throws<ArgumentException>(() => new FoundationCivilizationKnowledgeScope(
            new[] { source }, new[] { (source, destination) }));
        var nodes = new List<PhysicalTacticalTileId> { source, destination };
        var links = new List<(PhysicalTacticalTileId, PhysicalTacticalTileId)> { (source, destination) };
        var scope = new FoundationCivilizationKnowledgeScope(nodes, links);
        nodes.Clear();
        links.Clear();
        Assert.True(scope.KnowsNode(source));
        Assert.True(scope.KnowsNode(destination));
        Assert.True(scope.KnowsLink(source, destination));
        Assert.True(scope.KnowsLink(destination, source));
        var other = new FoundationCivilizationKnowledgeScope(new[] { source, destination },
            Array.Empty<(PhysicalTacticalTileId, PhysicalTacticalTileId)>());
        Assert.False(other.KnowsLink(source, destination));
    }

    [Theory]
    [InlineData(0)] // legacy full-map QA
    [InlineData(1)] // endpoints known to AI, edge known only to human
    [InlineData(2)] // one edge known to AI
    [InlineData(3)] // destination unknown to AI
    [InlineData(4)] // policy attempts to bypass the known-edge boundary
    [InlineData(5)] // autonomous coordinator with one known link
    [InlineData(6)] // autonomous coordinator with no known link
    [InlineData(7)] // exclusive labor, initially mixed node
    [InlineData(8)] // exclusive labor, arrival at foreign working node
    [InlineData(9)] // known ground link but prohibitive natural crossing time
    public void R233CActualAiExpansionCrossesGroundAndResumesProduction(int knowledgeMode)
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound.DeployInitialTreasury(
            CivilizationTreasuryRuntimeState.CreateOpening(bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        demo.Session.AcceptFineFirstOpening(opening, incidence, fine, signature);
        var owner = worker.Owner;
        var human = opening.Civilizations.Civilizations.Single(c => c != owner);
        // Select a signed ground site with a ground neighbor; relocate only
        // in this fixture before the host is created, not during gameplay.
        var cell = incidence.FineTopology.Cells.First(c =>
            fine.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.Land &&
            fine.CanTraverseOnFoot((int)c.Id.Value - 1) &&
            c.AdjacentCellIds.Any(n => fine.SurfaceAtIndex((int)n.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CanTraverseOnFoot((int)n.Value - 1) &&
                fine.CrossingAtIndices((int)c.Id.Value - 1, (int)n.Value - 1) == FoundationFineTransportCrossingKind.Ground));
        var source = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, cell.Id);
        var coarse = incidence.TileIncidences[(int)cell.Id.Value - 1].IncidentCoarseCellIds[0];
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
            w.Owner == owner ? w.WithTacticalLocationAndActivity(source, coarse, PhysicalWorkerActivity.Other)
                : w.WithTacticalLocationAndActivity(w.TacticalTileId!.Value, w.CellId, PhysicalWorkerActivity.Other)),
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        demo.Session.AcceptSnapshot(opening);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>().ToDictionary(c => c, c => new CommodityId((uint)c));
        var wood = new CommodityId(100U);
        var stone = new CommodityId(101U);
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(wood, stone, 6_000_000UL, 5_000_000UL));
        var items = crops.Values.Append(wood).Append(stone).ToArray();
        var demand = new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => items.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var settlement = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r233c", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            maxProducerPasses: 64, useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true);
        var allowedTarget = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
            cell.AdjacentCellIds.First(n =>
                fine.SurfaceAtIndex((int)n.Value - 1) == FoundationFineSurfaceKind.Land &&
                fine.CanTraverseOnFoot((int)n.Value - 1) &&
                fine.CrossingAtIndices((int)cell.Id.Value - 1, (int)n.Value - 1) == FoundationFineTransportCrossingKind.Ground));
        if (knowledgeMode is 7 or 8)
        {
            var foreignNode = knowledgeMode == 7 ? source : allowedTarget;
            var region = incidence.TileIncidences[(int)foreignNode.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
            opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
                w.Owner == human ? w.WithTacticalLocationAndActivity(foreignNode, region, PhysicalWorkerActivity.Other) : w),
                tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
            demo.Session.AcceptSnapshot(opening);
        }
        var knownNodes = knowledgeMode == 3 ? new[] { source } : new[] { source, allowedTarget };
        var knownLinks = knowledgeMode is 2 or 5 or 8 or 9 ? new[] { (source, allowedTarget) } :
            Array.Empty<(PhysicalTacticalTileId, PhysicalTacticalTileId)>();
        var scopes = knowledgeMode == 0 ? null :
            new Dictionary<CivilizationId, FoundationCivilizationKnowledgeScope>
            {
                [owner] = new(knownNodes, knownLinks),
                [human] = new(new[] { source, allowedTarget }, new[] { (source, allowedTarget) })
            };
        var probe = new R233AProbePolicy();
        probe.Decide = view => new[] { new FoundationPersistentOrderEdit(owner, view.Workers[0].Id,
            FoundationPersistentOrderEditKind.Insert, Index: 0,
            OrderKind: FoundationWorkerOrderKind.Move, Destination: allowedTarget) };
        IFoundationTacticalAiTurnPolicy ai = knowledgeMode == 4 ? probe :
            knowledgeMode == 7 ? new FoundationTacticalAiHoldPolicy() :
            knowledgeMode is 5 or 6 or 9 ? new FoundationPersistentAutonomousEconomicAiPolicy() : new FoundationPersistentExpansionAiPolicy();
        var host = new FoundationTacticalHumanAiTurnHost(demo.Session, incidence, new[] { human },
            new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy> { [owner] = ai },
            enableMonetaryInfrastructure: true, settlementPolicy: settlement, fineGeography: fine, fineSignature: signature,
            physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(knowledgeMode == 9 ? 100_000_000UL : 1_400_000UL),
            constructionMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
            enableExperimentalLocalEconomy: true, enableDefaultAutomaticBase: true, knowledgeScopes: scopes,
            enableExclusiveNodeLabor: knowledgeMode is 7 or 8);
        if (knowledgeMode is 7 or 8)
            foreach (var w in opening.Workers.Workers.Where(w => w.Owner == human))
                host.QueueHumanBaseActivity(human, w.Id,
                    new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining));
        var hash = host.StateHash;
        if (knowledgeMode == 7)
        {
            var owners = opening.Workers.Workers.ToDictionary(w => w.Id, w => w.Owner);
            var expected = opening.Civilizations.Civilizations.OrderBy(c => c.Value).ToArray();
            foreach (var winner in expected)
            {
                host.SetHumanReady(human);
                var close = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
                Assert.True(close.ReplayMatched);
                var work = close.PersistentTimeline!.Slices.Where(s => s.Node == source &&
                    s.Activity == PhysicalWorkerActivity.Producing).ToArray();
                Assert.NotEmpty(work);
                Assert.All(work, s => Assert.Equal(winner, owners[s.Worker]));
                Assert.Equal(close.Hash, host.StateHash);
            }
            return;
        }
        if (knowledgeMode == 4)
        {
            Assert.Throws<InvalidOperationException>(() => host.PrepareAiCivilizations());
            Assert.Empty(host.ReadyCivilizations);
            Assert.Equal(0, host.PendingOrderCount);
            Assert.Equal(hash, host.StateHash);
            probe.Decide = _ => Array.Empty<FoundationPersistentOrderEdit>();
        }
        host.PrepareAiCivilizations();
        Assert.Equal(hash, host.StateHash);
        if (knowledgeMode is 1 or 3 or 4 or 6 or 9)
        {
            Assert.Equal(0, host.PendingOrderCount);
            Assert.Null(host.TryCloseTurn());
            host.SetHumanReady(human);
            var restricted = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
            Assert.True(restricted.ReplayMatched);
            Assert.Empty(restricted.PersistentEdits);
            Assert.Equal(restricted.Hash, host.StateHash);
            return;
        }
        Assert.Equal(knowledgeMode == 8 ? 4 : 1, host.PendingOrderCount);
        Assert.Null(host.TryCloseTurn());
        host.SetHumanReady(human);
        var first = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
        Assert.True(first.ReplayMatched);
        var edit = Assert.Single(first.PersistentEdits, e => e.Edit.Issuer == owner).Edit;
        Assert.Equal(owner, edit.Issuer);
        Assert.Equal(FoundationWorkerOrderKind.Move, edit.OrderKind);
        var target = edit.Destination!.Value;
        if (knowledgeMode is 2 or 5 or 8) Assert.Equal(allowedTarget, target);
        Assert.Contains(target.FineStrategicCellId, cell.AdjacentCellIds);
        Assert.Equal(FoundationFineTransportCrossingKind.Ground,
            fine.CrossingAtIndices((int)cell.Id.Value - 1, (int)target.FineStrategicCellId.Value - 1));
        Assert.Contains(first.PersistentTimeline!.Slices, s => s.Worker == edit.Worker && s.Activity == PhysicalWorkerActivity.Traveling);
        Assert.Equal(2, first.PersistentTimeline.Slices.Where(s => s.Node == source &&
            s.Worker != edit.Worker && opening.Workers.Workers.Any(w => w.Id == s.Worker && w.Owner == owner))
            .Select(s => s.Worker).Distinct().Count());
        host.SetHumanReady(human);
        var second = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
        Assert.True(second.ReplayMatched);
        Assert.Empty(second.PersistentEdits);
        Assert.Equal(target, host.Snapshot.Workers.Workers.Single(w => w.Id == edit.Worker).TacticalTileId!.Value);
        if (knowledgeMode == 8)
        {
            Assert.DoesNotContain(second.PersistentTimeline!.Slices, s => s.Worker == edit.Worker &&
                s.Node == target && s.Activity == PhysicalWorkerActivity.Producing);
            Assert.Contains(second.PersistentTimeline.Slices, s => s.Worker == edit.Worker &&
                s.Node == target && s.Activity == PhysicalWorkerActivity.Other &&
                s.Occupation == PhysicalWorkerOccupation.Unassigned);
        }
        else
            Assert.Contains(second.PersistentTimeline!.Slices, s => s.Worker == edit.Worker &&
                s.Node == target && s.Activity == PhysicalWorkerActivity.Producing);
        Assert.Equal(second.Hash, host.StateHash);
    }

    [Fact]
    public void R212HostPublishesOnlyAllReadyAndInterruptsActiveOccupation()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld, incidence, fine, signature);
        var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        demo.Session.AcceptFineFirstOpening(beginning, incidence, fine, signature);
        var host = new FoundationTacticalHumanAiTurnHost(demo.Session, incidence,
            beginning.Civilizations.Civilizations,
            new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy>(),
            enableMonetaryInfrastructure: true, settlementPolicy: Policy(beginning.Civilizations.Civilizations),
            fineGeography: fine, fineSignature: signature,
            physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
            constructionMoneyMicroPerWholeWork: 1_000_000UL);
        Assert.True(host.PersistentOrdersEnabled);
        var owner = worker.Owner;
        var foreign = beginning.Civilizations.Civilizations.First(c => c != owner);
        host.QueueHumanPersistentEdit(owner, new FoundationPersistentOrderEdit(owner, worker.Id,
            FoundationPersistentOrderEditKind.Insert, OrderKind: FoundationWorkerOrderKind.Occupation,
            Occupation: PhysicalWorkerOccupation.Agriculture));
        Assert.Single(host.GetHumanPersistentQueues(owner).Single(q => q.Worker == worker.Id).Orders);
        Assert.Empty(host.Snapshot.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).Orders);
        Assert.Throws<InvalidOperationException>(() => host.QueueHumanPersistentEdit(foreign,
            new FoundationPersistentOrderEdit(foreign, worker.Id, FoundationPersistentOrderEditKind.Insert,
                OrderKind: FoundationWorkerOrderKind.Occupation, Occupation: PhysicalWorkerOccupation.Mining)));
        host.SetHumanReady(owner);
        Assert.Null(host.TryCloseTurn());
        Assert.Same(beginning, host.Snapshot);
        host.SetHumanReady(foreign);
        var first = host.TryCloseTurn();
        Assert.NotNull(first);
        Assert.NotNull(first!.PersistentTimeline);
        Assert.Single(first.PersistentEdits);
        Assert.Equal(1UL, host.Snapshot.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).ActiveOrderId);
        Assert.Equal(0, host.PendingOrderCount);
        // Interruption is staged privately; it removes the active head, not
        // the worker, and leaves no implicit productive activity.
        var interrupted = host.Snapshot.InterruptWorkerOrder(owner, worker.Id, 1UL);
        Assert.Empty(interrupted.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).Orders);
        Assert.Equal(PhysicalWorkerActivity.Other, interrupted.Workers.Workers.Single(w => w.Id == worker.Id).Activity);
        host.QueueHumanPersistentEdit(owner, new FoundationPersistentOrderEdit(owner, worker.Id,
            FoundationPersistentOrderEditKind.Interrupt, OrderId: 1UL));
        Assert.Empty(host.GetHumanPersistentQueues(owner).Single(q => q.Worker == worker.Id).Orders);
        Assert.Equal(1UL, host.Snapshot.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).ActiveOrderId);
        Assert.Throws<InvalidOperationException>(() => host.QueueHumanPersistentEdit(owner,
            new FoundationPersistentOrderEdit(owner, worker.Id, FoundationPersistentOrderEditKind.Interrupt, OrderId: 1UL)));
    }

    [Fact]
    public void R217BirthsAfterEconomicCloseAreAtomicAndReplayable()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var tile = worker.TacticalTileId!.Value;
        var crossing = incidence.FineTopology.Edges.First(e =>
            e.IncidentCellIds.Contains(tile.FineStrategicCellId) &&
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        // Use a real signed fine-first monetary world for collective admission.
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld,
                incidence, fine, signature);
        var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        var phase = new FoundationTemporalCollectiveTurnPhase(demo.Session.GeneratedWorld, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), Policy(beginning.Civilizations.Civilizations),
            fine, signature, persistentMoneyMicroPerWholeWork: 1_000_000UL, enableDemographicGrowth: true);
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var commands = new ISimulationCommand[]
        {
            new FoundationFundedWorkerIntentCommand(new CommandId(context.Turn, 1UL), worker.Owner,
                edge, 600_000UL, new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) }),
            new FoundationPersistentOrderEditCommand(new CommandId(context.Turn, 2UL),
                new FoundationPersistentOrderEdit(worker.Owner, worker.Id,
                    FoundationPersistentOrderEditKind.Insert, Index: 1,
                    OrderKind: FoundationWorkerOrderKind.Occupation, Occupation: PhysicalWorkerOccupation.Agriculture))
        };
        var resolved = phase.Resolve(new TurnResolutionInput(beginning, commands, context), beginning);
        var next = resolved.ResultingWorldState;
        var sale = Assert.Single(resolved.Events.OfType<FoundationTemporalSalesSettledEvent>());
        var timeline = Assert.Single(resolved.Events.OfType<FoundationPersistentWorkerTurnEvent>());
        Assert.Single(resolved.Events.OfType<FoundationFundedWorkerIntentEvent>());
        Assert.Equal(1UL, next.Treasury.LastSettledEconomicCycleOrdinal);
        var batch = Assert.IsType<FoundationPhysicalBirthBatchEvent>(resolved.Events.Last());
        Assert.IsType<FoundationTemporalSalesSettledEvent>(resolved.Events.Reverse().Skip(1).First());
        Assert.Equal(beginning.Civilizations.Civilizations.Count, batch.Newborns.Count);
        Assert.Equal(beginning.Workers.Workers.Count + batch.Newborns.Count, next.Workers.Workers.Count);
        Assert.Equal(next.Workers.Workers.Count, next.WorkerOrders.Queues.Count);
        Assert.Equal(21U, new CanonicalWorldStateHasher().Compute(next).FormatVersion);
        var presence = FoundationPhysicalPresenceDemographicProjector.Project(beginning, timeline.Slices.Select(s => new FoundationWorkerTemporalNodeSlice(s.Worker, s.Node, s.DurationMicro, s.Activity == PhysicalWorkerActivity.Producing ? s.DurationMicro : 0U, s.Activity, s.Occupation)).ToArray(), Demand());
        var expected = FoundationPhysicalPresenceDemographicProjector.PlanBirths(beginning, presence,
            beginning.Civilizations.Civilizations, context.Turn.Value);
        Assert.Equal(expected.Births.Select(b => b.NatalNode), batch.Newborns.Select(w => w.NatalNode!.Value));
        foreach (var child in batch.Newborns)
        {
            Assert.Equal(child.NatalNode, child.TacticalTileId);
            Assert.Equal(PhysicalWorkerOccupation.Unassigned, child.Occupation);
            Assert.Empty(next.WorkerOrders.Queues.Single(q => q.Worker == child.Id).Orders);
            Assert.DoesNotContain(timeline.Slices, s => s.Worker == child.Id);
            Assert.Equal(child.NatalNode, child.WithTacticalAssignment(child.TacticalTileId!.Value,
                child.CellId, PhysicalWorkerActivity.Producing, PhysicalWorkerOccupation.Agriculture).NatalNode);
        }
        var hash = new CanonicalWorldStateHasher();
        Assert.Equal(hash.Compute(next), hash.Compute(phase.ReplayPersistentJournal(beginning, resolved.EventLog, context)));
        foreach (var events in new[] { resolved.Events.Take(resolved.Events.Count() - 1).ToArray(),
            resolved.Events.Append(batch).ToArray(),
            resolved.Events.Take(resolved.Events.Count - 1).Append(batch with { ScheduleDigest = "forged" }).ToArray() })
        {
            var log = new SimulationEventLog(events.Select((e, i) => new SimulationEventLogEntry((ulong)i + 1, e, true, true)).ToArray());
            Assert.ThrowsAny<Exception>(() => phase.ReplayPersistentJournal(beginning, log, context));
        }
        Assert.Equal(0UL, beginning.Treasury.LastSettledEconomicCycleOrdinal);
        var secondContext = new SimulationContext(new TurnNumber(2UL), new SimulationSeed(712UL));
        var second = phase.Resolve(new TurnResolutionInput(next, Array.Empty<ISimulationCommand>(), secondContext), next);
        var secondTimeline = Assert.Single(second.Events.OfType<FoundationPersistentWorkerTurnEvent>());
        foreach (var child in batch.Newborns)
            Assert.Equal(1_000_000L, secondTimeline.Slices.Where(s => s.Worker == child.Id).Sum(s => (long)s.DurationMicro));
        Assert.Equal(hash.Compute(second.ResultingWorldState), hash.Compute(phase.ReplayPersistentJournal(next, second.EventLog, secondContext)));
    }

    [Theory]
    [InlineData(false, false, false, false, false, false, false, false, false, false, false)]
    [InlineData(true, false, false, false, false, false, false, false, false, false, false)]
    [InlineData(true, true, false, false, false, false, false, false, false, false, false)]
    [InlineData(true, true, true, false, false, false, false, false, false, false, false)]
    [InlineData(true, true, true, true, false, false, false, false, false, false, false)]
    [InlineData(true, true, true, true, true, false, false, false, false, false, false)]
    [InlineData(true, true, true, true, true, true, false, false, false, false, false)]
    [InlineData(true, true, true, true, true, true, true, false, false, false, false)]
    [InlineData(true, true, true, true, false, true, false, true, false, false, false)]
    [InlineData(true, true, true, true, false, true, false, true, true, false, false)]
    [InlineData(true, true, true, true, false, true, false, true, true, true, false)]
    [InlineData(true, true, true, true, false, true, false, true, true, true, true)]
    public void R219AExplicitCropUsesArrivalRemainderAndCanonicalMarketReplay(bool mixedFreight, bool retainResourceHistory, bool retainCongestion, bool applyCongestion, bool applyConsolidation, bool applyAutonomy, bool excludeLongitudinal, bool applyUniversal, bool proceduralRiver, bool progressiveCosts, bool reducedTransfer)
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var tile = worker.TacticalTileId!.Value;
        var crossing = incidence.FineTopology.Edges.First(e =>
            e.IncidentCellIds.Contains(tile.FineStrategicCellId) &&
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        // Use a real signed fine-first monetary world for collective admission.
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld,
                incidence, fine, signature);
        var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL);
        var demand = new FoundationActivityCommodityDemandPolicy(crops.Values.ToArray(),
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => crops.Values.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("crop-test", crops.Values.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            beginning.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            maxProducerPasses: 64);
        var gameplay = new FoundationGameplayEconomicConfiguration(
            new FoundationNaturalTransportSeedingPolicy(new(1_000UL,1_000_000UL),
                new(5_000UL,500_000UL),new(25_000UL,100_000UL),10_000UL),
            new FoundationMonetaryConstructionPolicy(2_000_000UL,4_000_000UL,6_000_000UL,1_000_000UL),
            policy, beginning.Civilizations.Civilizations.Select(c => (c,5_000_000UL)).ToArray());
        var autonomyPolicy = new FoundationMaritimeAutonomyResearchPolicy(20,
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy);
        var universalPolicy = new FoundationUniversalConsolidationResearchPolicy(250_000U,2U,500_000UL);
        FoundationTemporalCollectiveTurnPhase CreatePhase(bool apply, bool? autonomyOverride = null, bool? exclusionOverride = null,
            bool? universalOverride = null, bool? proceduralOverride = null, bool? progressiveOverride = null, bool? transferOverride = null) => new(demo.Session.GeneratedWorld, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), policy,
            fine, signature, persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
            mixedSettlement: mixedFreight ? new(demo.Session.GeneratedWorld, gameplay)
                { RetainLogisticsCargoHistory = retainResourceHistory,
                  CongestionResearch = retainCongestion ? new(new(50_000U, 1_000_000U, 500_000U),
                      1_000_000L, 500_000UL, 4U, ApplyToMarket: apply,
                      GroundConsolidation: applyConsolidation ? new(250_000U, 2U) : null,
                      MaritimeAutonomy: (autonomyOverride ?? applyAutonomy) ? autonomyPolicy : null,
                       ExcludeLongitudinalRiverCongestion: exclusionOverride ?? excludeLongitudinal,
                       UniversalConsolidation: (universalOverride ?? applyUniversal) ? universalPolicy : null,
                       ProceduralRiverNavigation: proceduralOverride ?? proceduralRiver,
                       ProgressiveNaturalCosts: progressiveOverride ?? progressiveCosts,
                       ReducedTransferCosts: transferOverride ?? reducedTransfer) : null } : null);
        var phase = CreatePhase(applyCongestion);
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var commands = new ISimulationCommand[]
        {
            new FoundationFundedWorkerIntentCommand(new CommandId(context.Turn, 1UL), worker.Owner,
                edge, 600_000UL, new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) }),
            new FoundationPersistentOrderEditCommand(new CommandId(context.Turn, 2UL),
                new FoundationPersistentOrderEdit(worker.Owner, worker.Id,
                    FoundationPersistentOrderEditKind.Insert, Index: 1,
                    OrderKind: FoundationWorkerOrderKind.Occupation, Occupation: PhysicalWorkerOccupation.Agriculture, Crop: 4))
        };
        long firstAllocationStart = GC.GetAllocatedBytesForCurrentThread();
        var firstResolutionClock = System.Diagnostics.Stopwatch.StartNew();
        var resolved = phase.Resolve(new TurnResolutionInput(beginning, commands, context), beginning);
        firstResolutionClock.Stop();
        long firstResolutionBytes = GC.GetAllocatedBytesForCurrentThread() - firstAllocationStart;
        var next = resolved.ResultingWorldState;
        var sale = Assert.Single(resolved.Events.OfType<FoundationTemporalSalesSettledEvent>());
        var timeline = Assert.Single(resolved.Events.OfType<FoundationPersistentWorkerTurnEvent>());
        Assert.Single(resolved.Events.OfType<FoundationFundedWorkerIntentEvent>());
        Assert.Equal(1UL, next.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.True(next.Constructions.Projects.Single().IsActivated);
        var slices = timeline.Slices.Where(s => s.Worker == worker.Id).ToArray();
        Assert.Equal(600_000U, slices[0].DurationMicro);
        Assert.Equal(1UL, slices[0].ProjectId);
        Assert.Equal(400_000U, slices[1].DurationMicro);
        Assert.Equal(PhysicalWorkerActivity.Producing, slices[1].Activity);
        Assert.Equal((byte)4, slices[1].Crop);
        Assert.Equal((byte)4, next.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).Orders.Single().Crop);
        var expected = agriculture.Resolve(slices[1].Node, GlobalArena.Foundation.Agriculture.CropId.Rice);
        Assert.Equal(crops[GlobalArena.Foundation.Agriculture.CropId.Rice], expected.Commodity);
        ulong UnnamedOutput(PhysicalWorkerId id, PhysicalTacticalTileId node, PhysicalWorkerOccupation role)
        {
            ulong output = beginning.Workers.Workers.Single(w => w.Id == id).OutputMicroPerTurn;
            if (role != PhysicalWorkerOccupation.Agriculture) return output;
            int index = checked((int)node.FineStrategicCellId.Value - 1);
            return fine.SurfaceAtIndex(index) == FoundationFineSurfaceKind.Land
                ? FoundationLandClimateResponse.LimitAgriculturalOutput(output, fine.FineTemperatureRaw[index]) : 0UL;
        }
        ulong total = timeline.Slices.Where(s => s.Activity == PhysicalWorkerActivity.Producing)
            .GroupBy(s => (s.Worker, s.Node, s.Occupation, s.Crop))
            .Aggregate(0UL, (sum, group) => checked(sum + (ulong)((UInt128)
                (group.Key.Crop.HasValue ? expected.WholeTurnOutput : UnnamedOutput(group.Key.Worker, group.Key.Node, group.Key.Occupation))
                * (ulong)group.Sum(s => (long)s.DurationMicro) / 1_000_000UL)));
        Assert.Equal(total, sale.ProducedGoodsMicro);
        var intake = Assert.IsAssignableFrom<IReadOnlyList<FoundationWorkerFoodIntake>>(sale.FoodIntake);
        Assert.Equal(beginning.Workers.Workers.Count * 6, intake.Count);
        Assert.Equal(total, intake.Aggregate(0UL, (sum, row) => checked(sum + row.ConsumedMicro)));
        foreach (var cropItem in crops.Values)
        {
            ulong cropProduction = timeline.Slices.Where(s => s.Activity == PhysicalWorkerActivity.Producing)
                .GroupBy(s => (s.Worker, s.Node, s.Occupation, s.Crop))
                .Where(g => (g.Key.Crop.HasValue ? agriculture.Resolve(g.Key.Node, (GlobalArena.Foundation.Agriculture.CropId)g.Key.Crop.Value).Commodity
                    : beginning.Workers.Workers.Single(w => w.Id == g.Key.Worker).Commodity) == cropItem)
                .Aggregate(0UL, (sum, g) => checked(sum + (ulong)((UInt128)
                    (g.Key.Crop.HasValue ? agriculture.Resolve(g.Key.Node, (GlobalArena.Foundation.Agriculture.CropId)g.Key.Crop.Value).WholeTurnOutput
                    : UnnamedOutput(g.Key.Worker, g.Key.Node, g.Key.Occupation))
                    * (ulong)g.Sum(s => (long)s.DurationMicro) / 1_000_000UL)));
            Assert.Equal(cropProduction, intake.Where(x => x.Commodity == cropItem)
                .Aggregate(0UL, (sum, x) => checked(sum + x.ConsumedMicro)));
        }
        var conversions = crops.Values.ToDictionary(c => c, _ => 0.000001);
        var nutrition = FoundationSettledFoodIntake.Evaluate(worker.Id, intake, conversions,
            new CanonicalNutritionCandidateParameters(0.5, 2.8));
        Assert.Null(nutrition.CandidateQuality);
        Assert.False(nutrition.AuthorizesProductivityChange);

        var hash = new CanonicalWorldStateHasher();
        Assert.Equal(mixedFreight, sale.UsesMixedFreight);
        Assert.Equal(applyAutonomy ? autonomyPolicy : null, sale.MaritimeAutonomy);
        Assert.Equal(applyUniversal ? universalPolicy : null,sale.UniversalConsolidation);
        Assert.Equal(proceduralRiver,sale.ProceduralRiverNavigation);
        Assert.Equal(progressiveCosts,sale.ProgressiveNaturalCosts);
        Assert.Equal(reducedTransfer,sale.ReducedTransferCosts);
        if (applyAutonomy)
        {
            Assert.Equal(hash.Compute(next), hash.Compute(phase.ReplayPersistentJournal(beginning, resolved.EventLog, context)));
            Assert.ThrowsAny<Exception>(() => CreatePhase(true, false)
                .ReplayPersistentJournal(beginning, resolved.EventLog, context));
        }
        Assert.NotNull(sale.AuditedSellerCargo);
        Assert.Equal(mixedFreight, sale.AuditedLogisticsCargo is not null);
        if (mixedFreight)
        {
            Assert.NotNull(sale.AuditedMixedParticipantGeometry);
            Assert.NotNull(sale.AuditedParticipantEdges);
            var resourceEvidence = sale.AuditedLogisticsCargo!;
            Assert.Equal(1UL, resourceEvidence.Cycle);
            Assert.Equal(beginning.WorldBinding, resourceEvidence.Binding);
            Assert.Equal(policy.Cargo.CargoUnitCode, resourceEvidence.CargoUnitCode);
            Assert.Equal(resourceEvidence.Rows.Count,
                resourceEvidence.Rows.Select(r => r.Resource).Distinct().Count());
            Assert.All(resourceEvidence.Rows, r => Assert.True(r.CargoMicro > 0));
            // Independently compare real inventory-crossing loads with the
            // seller audit, not the participant projection (which overlaps).
            var expectedResources = new Dictionary<FoundationLogisticsResourceKey, ulong>();
            foreach (var r in sale.AuditedSellerCargo!.Rows)
            {
                var e = incidence.FineTopology.Edges[checked((int)r.Edge.FineStrategicEdgeId.Value - 1)];
                var a = e.IncidentCellIds[0];
                var b = e.IncidentCellIds[1];
                var sa = fine.SurfaceAtIndex(checked((int)a.Value - 1));
                var sb = fine.SurfaceAtIndex(checked((int)b.Value - 1));
                FoundationLogisticsResourceKey key;
                if (sa == FoundationFineSurfaceKind.Land && sb == FoundationFineSurfaceKind.OpenWater)
                    key = new(FoundationLogisticsResourceKind.MaritimeAccess, a.Value, b.Value);
                else if (sb == FoundationFineSurfaceKind.Land && sa == FoundationFineSurfaceKind.OpenWater)
                    key = new(FoundationLogisticsResourceKind.MaritimeAccess, b.Value, a.Value);
                else if (sa == FoundationFineSurfaceKind.OpenWater && sb == FoundationFineSurfaceKind.OpenWater)
                    continue;
                else
                    key = new(FoundationLogisticsResourceKind.GroundCrossing, e.Id.Value);
                expectedResources[key] = checked(expectedResources.GetValueOrDefault(key) + r.CargoMicro);
            }
            Assert.Equal(expectedResources.Count, resourceEvidence.Rows.Count(r =>
                r.Resource.Kind is FoundationLogisticsResourceKind.GroundCrossing or FoundationLogisticsResourceKind.MaritimeAccess));
            foreach (var r in expectedResources)
                Assert.Equal(r.Value, resourceEvidence.Rows.Single(x => x.Resource == r.Key).CargoMicro);
            Assert.True(sale.UsedSafeProgressiveRoutes);
            var boundary = new FoundationEconomicTradeCycleReadBoundary(beginning.WorldBinding!,
                incidence.Refinement.FineParameters, beginning.Civilizations.Civilizations);
            boundary.PublishVerifiedTemporalSettlement(sale,next,new TurnNumber(2UL));
            foreach (var civ in beginning.Civilizations.Civilizations)
            {
                var view = boundary.Read(civ,next);
                Assert.Equal(1UL,view.EconomicCycleOrdinal);
                Assert.Equal(hash.Compute(next),view.PublishedHash);
                Assert.NotNull(view.MixedSegments);
                Assert.Equal(sale.AuditedMixedParticipantGeometry![civ].Select(s => (s.A,s.B,s.TotalCargoMicro)),
                    view.MixedSegments!.Select(s => (s.A,s.B,s.TotalCargoMicro)));
                Assert.Equal(sale.AuditedParticipantEdges![civ].Select(e => e.Edge), view.UsedEdges.Select(e => e.Edge));
            }
            Console.WriteLine($"GA_NEXT_R244H_PERSISTENT_PASS goods={sale.ProducedGoodsMicro} food={intake.Count} construction=true replay=true");
        }
        Assert.Equal(reducedTransfer ? CanonicalWorldStateHasher.ReducedTransferCostsFormatVersion :
                 progressiveCosts ? CanonicalWorldStateHasher.ProgressiveNaturalCostsFormatVersion :
                proceduralRiver ? CanonicalWorldStateHasher.ProceduralRiverNavigationFormatVersion :
                applyUniversal ? CanonicalWorldStateHasher.UniversalConsolidationFormatVersion :
                excludeLongitudinal ? CanonicalWorldStateHasher.LongitudinalCongestionExclusionFormatVersion :
                applyAutonomy ? CanonicalWorldStateHasher.MaritimeAutonomyFormatVersion :
                applyConsolidation ? CanonicalWorldStateHasher.GroundConsolidationFormatVersion :
                applyCongestion ? CanonicalWorldStateHasher.ActiveLogisticsCongestionFormatVersion :
                retainCongestion ? CanonicalWorldStateHasher.LogisticsCongestionMemoryFormatVersion :
            retainResourceHistory ? CanonicalWorldStateHasher.SettledLogisticsCargoFormatVersion : 22U,
            hash.Compute(next).FormatVersion);
        if (retainResourceHistory)
        {
            var stored = FoundationSettledLogisticsCargo.ReadPersistedRows(next.Treasury);
            Assert.NotNull(stored);
            Assert.Equal(sale.AuditedLogisticsCargo!.Rows.ToArray(), stored!.ToArray());
            var debit = next.Treasury.DebitConstruction(worker.Owner, 1UL);
            Assert.Equal(stored.ToArray(),
                FoundationSettledLogisticsCargo.ReadPersistedRows(debit)!.ToArray());

            var memory = FoundationSettledLogisticsCongestion.Read(next.Treasury);
            Assert.Equal(retainCongestion, memory is not null);
            if (retainCongestion)
            {
                Assert.All(memory!, row => Assert.True(row.Value.Forward != 0 || row.Value.Reverse != 0));
                Assert.Equal(memory!.ToArray(), FoundationSettledLogisticsCongestion.Read(debit)!.ToArray());
            }

            // Exercise a real consecutive close rather than invoke the
            // runtime's privileged economic credit method from the tests.
            var secondContext = new SimulationContext(new TurnNumber(2UL), new SimulationSeed(713UL));
            long secondAllocationStart = GC.GetAllocatedBytesForCurrentThread();
            var secondResolutionClock = System.Diagnostics.Stopwatch.StartNew();
            var second = phase.Resolve(new TurnResolutionInput(next,
                Array.Empty<ISimulationCommand>(), secondContext), next);
            secondResolutionClock.Stop();
            long secondResolutionBytes = GC.GetAllocatedBytesForCurrentThread() - secondAllocationStart;
            var secondSale = Assert.Single(second.Events.OfType<FoundationTemporalSalesSettledEvent>());
            var secondState = second.ResultingWorldState;
            Assert.Equal(2UL, secondState.Treasury.LastSettledEconomicCycleOrdinal);
            Assert.Equal(secondSale.AuditedLogisticsCargo!.Rows.ToArray(),
                FoundationSettledLogisticsCargo.ReadPersistedRows(secondState.Treasury)!.ToArray());
            Assert.Equal(reducedTransfer ? CanonicalWorldStateHasher.ReducedTransferCostsFormatVersion :
                 progressiveCosts ? CanonicalWorldStateHasher.ProgressiveNaturalCostsFormatVersion :
                proceduralRiver ? CanonicalWorldStateHasher.ProceduralRiverNavigationFormatVersion :
                applyUniversal ? CanonicalWorldStateHasher.UniversalConsolidationFormatVersion :
                excludeLongitudinal ? CanonicalWorldStateHasher.LongitudinalCongestionExclusionFormatVersion :
                applyAutonomy ? CanonicalWorldStateHasher.MaritimeAutonomyFormatVersion :
                applyConsolidation ? CanonicalWorldStateHasher.GroundConsolidationFormatVersion :
                applyCongestion ? CanonicalWorldStateHasher.ActiveLogisticsCongestionFormatVersion :
                retainCongestion ? CanonicalWorldStateHasher.LogisticsCongestionMemoryFormatVersion :
                CanonicalWorldStateHasher.SettledLogisticsCargoFormatVersion, hash.Compute(secondState).FormatVersion);
            Assert.Equal(retainCongestion, FoundationSettledLogisticsCongestion.Read(secondState.Treasury) is not null);
            Assert.Equal(hash.Compute(secondState),
                hash.Compute(phase.ReplayPersistentJournal(next, second.EventLog, secondContext)));

            if (applyUniversal)
            {
                Assert.Null(FoundationSettledLogisticsCongestion.ReadUniversal(beginning.Treasury));
                var firstMemory = FoundationSettledLogisticsCongestion.ReadUniversal(next.Treasury)!;
                var secondMemory = FoundationSettledLogisticsCongestion.ReadUniversal(secondState.Treasury)!;
                Assert.NotNull(firstMemory);
                Assert.NotNull(secondMemory);
                Assert.Equal(firstMemory.ToArray(),FoundationSettledLogisticsCongestion.ReadUniversal(debit)!.ToArray());
                Assert.Null(FoundationSettledLogisticsCongestion.ReadGround(next.Treasury));
                Assert.Equal(universalPolicy,secondSale.UniversalConsolidation);
                Assert.ThrowsAny<Exception>(() => CreatePhase(true,universalOverride:false)
                    .ReplayPersistentJournal(beginning,resolved.EventLog,context));
                Assert.ThrowsAny<Exception>(() => CreatePhase(true,universalOverride:false)
                    .Resolve(new TurnResolutionInput(next,Array.Empty<ISimulationCommand>(),secondContext),next));
                // Independently check finite eligible loads against natural
                // references; ocean rows remain distinct from finite cargo.
                var signedGraph = FoundationSpillMixedFreightPreview.FromSnapshot(beginning,
                    demo.Session.GeneratedWorld,incidence,fine,gameplay.OperatingTransport,gameplay.MonetaryConstruction,
                    beginning.Civilizations.Civilizations.First(),proceduralRiverNavigation:proceduralRiver,progressiveNaturalCosts:progressiveCosts,reducedTransferCosts:reducedTransfer);
                if (proceduralRiver)
                {
                    Assert.True(secondSale.ProceduralRiverNavigation);
                    Assert.ThrowsAny<Exception>(() => CreatePhase(true,proceduralOverride:false)
                        .ReplayPersistentJournal(beginning,resolved.EventLog,context));
                    Assert.ThrowsAny<Exception>(() => CreatePhase(true,proceduralOverride:false)
                        .Resolve(new TurnResolutionInput(next,Array.Empty<ISimulationCommand>(),secondContext),next));
                    Assert.Contains(signedGraph.Directional.Readings,x => x.River.Kind == FoundationFineRiverKind.NotCanonized);
                }
                if (progressiveCosts)
                {
                    Assert.True(secondSale.ProgressiveNaturalCosts);
                    Assert.ThrowsAny<Exception>(() => CreatePhase(true,progressiveOverride:false)
                        .ReplayPersistentJournal(beginning,resolved.EventLog,context));
                    Assert.ThrowsAny<Exception>(() => CreatePhase(true,progressiveOverride:false)
                        .Resolve(new TurnResolutionInput(next,Array.Empty<ISimulationCommand>(),secondContext),next));
                }
                if (reducedTransfer)
                {
                    Assert.True(secondSale.ReducedTransferCosts);
                    Assert.ThrowsAny<Exception>(() => CreatePhase(true,transferOverride:false)
                        .ReplayPersistentJournal(beginning,resolved.EventLog,context));
                    Assert.ThrowsAny<Exception>(() => CreatePhase(true,transferOverride:false)
                        .Resolve(new TurnResolutionInput(next,Array.Empty<ISimulationCommand>(),secondContext),next));
                }
                var profiles = FoundationLogisticsResourceCongestionPreview.ProfilesFromAuditedGraph(signedGraph,beginning,
                    new(50_000U,1_000_000U,500_000U),1_000_000L,500_000UL);
                var refs = FoundationUniversalUseConsolidationPreview.References(signedGraph,profiles,500_000UL);
                void VerifyUniversal(IReadOnlyDictionary<FoundationUseConsolidationKey,uint> previous,
                    IReadOnlyDictionary<FoundationUseConsolidationKey,uint> current,FoundationTemporalSalesSettledEvent ev)
                {
                    Assert.All(current,kv => { Assert.Contains(kv.Key,refs.Keys); Assert.InRange(kv.Value,0U,999_999U); });
                    var used = ev.AuditedLogisticsCargo!.Rows.ToDictionary(row =>
                        FoundationUniversalUseConsolidationPreview.Finite(row.Resource),row => row.CargoMicro);
                    foreach (var key in previous.Keys.Union(used.Keys).Where(k => refs.ContainsKey(k) &&
                        k.Kind != FoundationUseConsolidationKind.OpenSeaEdge && k.Kind != FoundationUseConsolidationKind.MouthSeaHalf))
                        Assert.Equal(FoundationGroundUseConsolidationPreview.NextResidualShare(
                            previous.GetValueOrDefault(key,1_000_000U),used.GetValueOrDefault(key),refs[key],2U),
                            current.GetValueOrDefault(key,1_000_000U));
                    Assert.Equal(ev.GrossSalesScaled,ev.PhysicalFreightScaled+ev.TotalCivilizationCreditsScaled);
                    _output.WriteLine($"{(reducedTransfer ? "R247Y" : progressiveCosts ? "R247U" : proceduralRiver ? "R247T" : "R247S")} cycle={ev.EconomicCycleOrdinal} goods={ev.ProducedGoodsMicro} " +
                        $"memory={current.Count} sea={current.Keys.Count(k => k.Kind == FoundationUseConsolidationKind.OpenSeaEdge)} " +
                        $"mouth={current.Keys.Count(k => k.Kind == FoundationUseConsolidationKind.MouthSeaHalf)} replay=true");
                }
                VerifyUniversal(new Dictionary<FoundationUseConsolidationKey,uint>(),firstMemory,sale);
                VerifyUniversal(firstMemory,secondMemory,secondSale);
                return;
            }

            if (excludeLongitudinal)
            {
                foreach (var state in new[] { next, secondState })
                {
                    Assert.DoesNotContain(FoundationSettledLogisticsCargo.ReadPersistedRows(state.Treasury)!,
                        x => x.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach);
                    Assert.DoesNotContain(FoundationSettledLogisticsCongestion.Read(state.Treasury)!,
                        x => x.Key.Kind == FoundationLogisticsResourceKind.RiverHalfReach);
                }
                Assert.ThrowsAny<Exception>(() => CreatePhase(true, true, false).Resolve(
                    new TurnResolutionInput(next, Array.Empty<ISimulationCommand>(), secondContext), next));
                Assert.Equal(secondSale.GrossSalesScaled, secondSale.PhysicalFreightScaled + secondSale.TotalCivilizationCreditsScaled);
                return; // historical matched telemetry remains unchanged
            }

            if (applyConsolidation)
            {
                // Rebuild eligibility from signed land surfaces and the
                // actual opening transport inventory, not participant UI.
                void VerifyGround(WorldState before, WorldState after,
                    FoundationTemporalSalesSettledEvent ev)
                {
                    var prior = FoundationSettledLogisticsCongestion.ReadGround(before.Treasury) ??
                        new Dictionary<ulong, uint>();
                    var capacity = before.Transport.Edges.ToDictionary(
                        e => e.Edge.FineStrategicEdgeId.Value, e => e.CargoMicroAtReferenceLoad);
                    bool Eligible(ulong id)
                    {
                        var e = incidence.FineTopology.Edges[checked((int)id - 1)];
                        return e.IncidentCellIds.All(n =>
                            fine.SurfaceAtIndex(checked((int)n.Value - 1)) == FoundationFineSurfaceKind.Land);
                    }
                    var used = ev.AuditedLogisticsCargo!.Rows.Where(r =>
                        r.Resource.Kind == FoundationLogisticsResourceKind.GroundCrossing &&
                        Eligible(r.Resource.Primary)).ToDictionary(r => r.Resource.Primary, r => r.CargoMicro);
                    var expectedRows = prior.Keys.Union(used.Keys).OrderBy(k => k)
                        .Select(k => new KeyValuePair<ulong, uint>(k,
                            FoundationGroundUseConsolidationPreview.NextResidualShare(
                                prior.GetValueOrDefault(k, FoundationGroundUseConsolidationPreview.ShareScale),
                                used.GetValueOrDefault(k), capacity[k], 2U)))
                        .Where(r => r.Value != FoundationGroundUseConsolidationPreview.ShareScale).ToArray();
                    var actual = FoundationSettledLogisticsCongestion.ReadGround(after.Treasury);
                    Assert.NotNull(actual);
                    Assert.Equal(expectedRows, actual!.OrderBy(r => r.Key).ToArray());
                    Assert.Equal(ev.GrossSalesScaled, ev.PhysicalFreightScaled + ev.TotalCivilizationCreditsScaled);
                }
                VerifyGround(beginning, next, sale);
                VerifyGround(next, secondState, secondSale);
                if (applyAutonomy)
                {
                    Assert.Equal(autonomyPolicy, secondSale.MaritimeAutonomy);
                    Assert.Null(FoundationSettledLogisticsCongestion.ReadAutonomy(beginning.Treasury));
                    Assert.Equal(autonomyPolicy, FoundationSettledLogisticsCongestion.ReadAutonomy(next.Treasury));
                    Assert.Equal(autonomyPolicy, FoundationSettledLogisticsCongestion.ReadAutonomy(secondState.Treasury));
                    Assert.Equal(autonomyPolicy, FoundationSettledLogisticsCongestion.ReadAutonomy(debit));
                    Assert.ThrowsAny<Exception>(() => CreatePhase(true, false).Resolve(
                        new TurnResolutionInput(next, Array.Empty<ISimulationCommand>(), secondContext), next));
                    foreach (var ev in new[] { sale, secondSale })
                    {
                        Assert.Equal(ev.GrossSalesScaled, ev.PhysicalFreightScaled + ev.TotalCivilizationCreditsScaled);
                        Assert.True(ev.SellerNetScaled.Sign >= 0);
                        _output.WriteLine($"R246C9 workload=temporal_close cycle={ev.EconomicCycleOrdinal} goods={ev.ProducedGoodsMicro} freight={ev.PhysicalFreightScaled} resources={ev.AuditedLogisticsCargo!.Rows.Count} conserved=true replay=true");
                    }
                }
                else
                {
                // Use a real signed closed opening, not fabricated treasury
                // history. The candidate projects a frozen census, not the
                // preceding temporal production or a new authoritative close.
                var openingHash = hash.Compute(secondState);
                var frozenMarket = FoundationPhysicalCommodityDemandProjector.Project(secondState.Workers, policy.Demand);
                var logistics = new FoundationLogisticsCongestionResearchPolicy(
                    new(50_000U, 1_000_000U, 500_000U), 1_000_000L, 500_000UL, 4U,
                    ApplyToMarket: true, GroundConsolidation: new(250_000U, 2U));
                var candidate = FoundationRiverShadowMarket.EvaluateAutonomyCandidate(
                    secondState, demo.Session.GeneratedWorld, incidence, fine, gameplay, frozenMarket, 20,
                    FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy, logistics);
                Assert.Equal(frozenMarket.TotalActiveCapacityMicroPerTurn, candidate.SoldGoodsMicro);
                Assert.Equal(candidate.GrossScaled, candidate.FreightScaled + candidate.TreasuryCreditScaled);
                Assert.All(candidate.Sales, s => { Assert.NotNull(s.AutonomyRoute); Assert.True(s.NetScaled.Sign >= 0); });
                var openingSparse = FoundationSettledLogisticsCongestion.Read(secondState.Treasury)!;
                var openingResidual = FoundationSettledLogisticsCongestion.ReadGround(secondState.Treasury)!;
                Assert.Equal(openingHash, hash.Compute(secondState));
                Assert.Equal(2UL, secondState.Treasury.LastSettledEconomicCycleOrdinal);
                _output.WriteLine($"R246C8 workload=closed_opening cycle=2 sold={candidate.SoldGoodsMicro} remote={candidate.RemoteGoodsMicro} opening_nonzero={openingSparse.Count} residual_rows={openingResidual.Count} resources={candidate.AuditedResourceLoads!.Count} conserved=true frozen=true");
                }
                Assert.Equal(FoundationSettledLogisticsCongestion.ReadGround(next.Treasury)!.OrderBy(r => r.Key).ToArray(),
                    FoundationSettledLogisticsCongestion.ReadGround(debit)!.OrderBy(r => r.Key).ToArray());

                // Matched longitudinal screen: both arms share the signed
                // opening, construction/crop commands and per-cycle seeds.
                // After the first close each retains its own real history.
                // Do not impose equal economic outcomes or traffic.
                void ReportLongitudinal(WorldState openingState, WorldState closedState,
                    FoundationTemporalSalesSettledEvent closeEvent, FoundationPersistentWorkerTurnEvent workerTimeline,
                    double resolveMs, long resolveBytes)
                {
                    Assert.Equal(checked(openingState.Treasury.LastSettledEconomicCycleOrdinal + 1UL),
                        closeEvent.EconomicCycleOrdinal);
                    Assert.Equal(closeEvent.EconomicCycleOrdinal, closedState.Treasury.LastSettledEconomicCycleOrdinal);
                    Assert.Equal(applyAutonomy ? autonomyPolicy : null, closeEvent.MaritimeAutonomy);
                    Assert.Equal(applyAutonomy ? autonomyPolicy : null,
                        FoundationSettledLogisticsCongestion.ReadAutonomy(closedState.Treasury));
                    Assert.Equal(reducedTransfer ? CanonicalWorldStateHasher.ReducedTransferCostsFormatVersion :
                 progressiveCosts ? CanonicalWorldStateHasher.ProgressiveNaturalCostsFormatVersion :
                proceduralRiver ? CanonicalWorldStateHasher.ProceduralRiverNavigationFormatVersion :
                applyUniversal ? CanonicalWorldStateHasher.UniversalConsolidationFormatVersion :
                excludeLongitudinal ? CanonicalWorldStateHasher.LongitudinalCongestionExclusionFormatVersion :
                applyAutonomy ? CanonicalWorldStateHasher.MaritimeAutonomyFormatVersion :
                        CanonicalWorldStateHasher.GroundConsolidationFormatVersion, hash.Compute(closedState).FormatVersion);
                    Assert.Equal(closeEvent.GrossSalesScaled,
                        closeEvent.PhysicalFreightScaled + closeEvent.TotalCivilizationCreditsScaled);
                    Assert.True(closeEvent.SellerNetScaled.Sign >= 0);
                    Assert.Equal(closeEvent.ProducedGoodsMicro, closeEvent.FoodIntake!
                        .Aggregate(0UL, (sum, row) => checked(sum + row.ConsumedMicro)));
                    var resourceRows = closeEvent.AuditedLogisticsCargo!.Rows;
                    Assert.Equal(resourceRows.ToArray(),
                        FoundationSettledLogisticsCargo.ReadPersistedRows(closedState.Treasury)!.ToArray());
                    Assert.All(resourceRows, row => Assert.True(row.CargoMicro > 0UL));
                    var openingLoads = FoundationSettledLogisticsCargo.ReadPersistedRows(openingState.Treasury) ??
                        Array.Empty<FoundationLogisticsResourceLoad>();
                    var oldLoads = openingLoads.ToDictionary(row => row.Resource, row => row.CargoMicro);
                    var newLoads = resourceRows.ToDictionary(row => row.Resource, row => row.CargoMicro);
                    int changed = oldLoads.Keys.Union(newLoads.Keys).Count(key =>
                        oldLoads.GetValueOrDefault(key) != newLoads.GetValueOrDefault(key));
                    var nextQuotes = FoundationSettledLogisticsCongestion.Read(closedState.Treasury)!;
                    var nextResiduals = FoundationSettledLogisticsCongestion.ReadGround(closedState.Treasury)!;
                    Assert.NotNull(nextQuotes);
                    Assert.NotNull(nextResiduals);
                    Assert.All(nextResiduals, row => Assert.True(row.Value < FoundationGroundUseConsolidationPreview.ShareScale));
                    BigInteger ResourceCargo(FoundationLogisticsResourceKind kind) =>
                        resourceRows.Where(row => row.Resource.Kind == kind)
                            .Aggregate(BigInteger.Zero, (sum, row) => sum + row.CargoMicro);
                    ulong maxSurcharge = nextQuotes.Count == 0 ? 0UL :
                        nextQuotes.Values.Max(v => Math.Max(v.Forward, v.Reverse));
                    int occupiedSites = workerTimeline.Slices.Select(s => s.Node).Distinct().Count();
                    string armName = applyAutonomy ? "autonomy" : "linear";
                    _output.WriteLine(FormattableString.Invariant(
                        $"R246C10 workload=longitudinal arm={armName} cycle={closeEvent.EconomicCycleOrdinal} workers={openingState.Workers.Workers.Count} occupied_sites={occupiedSites} goods={closeEvent.ProducedGoodsMicro} gross={closeEvent.GrossSalesScaled} freight={closeEvent.PhysicalFreightScaled} credit={closeEvent.TotalCivilizationCreditsScaled} resources={resourceRows.Count} changed={changed} ground={ResourceCargo(FoundationLogisticsResourceKind.GroundCrossing)} coast={ResourceCargo(FoundationLogisticsResourceKind.MaritimeAccess)} bank={ResourceCargo(FoundationLogisticsResourceKind.RiverBankAccess)} river_half={ResourceCargo(FoundationLogisticsResourceKind.RiverHalfReach)} next_nonzero={nextQuotes.Count} next_max={maxSurcharge} residual_rows={nextResiduals.Count} resolve_ms={resolveMs:F3} resolve_alloc_bytes={resolveBytes} conserved=true replay=true"));
                }

                // The first close in the linear arm has not otherwise
                // replayed in this fixture; verify it before reporting.
                if (!applyAutonomy)
                    Assert.Equal(hash.Compute(next),
                        hash.Compute(phase.ReplayPersistentJournal(beginning, resolved.EventLog, context)));
                ReportLongitudinal(beginning, next, sale, timeline,
                    firstResolutionClock.Elapsed.TotalMilliseconds, firstResolutionBytes);
                ReportLongitudinal(next, secondState, secondSale,
                    Assert.Single(second.Events.OfType<FoundationPersistentWorkerTurnEvent>()),
                    secondResolutionClock.Elapsed.TotalMilliseconds, secondResolutionBytes);

                var longitudinalState = secondState;
                for (ulong cycle = 3UL; cycle <= 6UL; cycle++)
                {
                    var cycleContext = new SimulationContext(new TurnNumber(cycle), new SimulationSeed(711UL + cycle));
                    var openingHashForCycle = hash.Compute(longitudinalState);
                    long cycleAllocationStart = GC.GetAllocatedBytesForCurrentThread();
                    var cycleClock = System.Diagnostics.Stopwatch.StartNew();
                    var cycleResult = phase.Resolve(new TurnResolutionInput(longitudinalState,
                        Array.Empty<ISimulationCommand>(), cycleContext), longitudinalState);
                    cycleClock.Stop();
                    long cycleBytes = GC.GetAllocatedBytesForCurrentThread() - cycleAllocationStart;
                    var cycleState = cycleResult.ResultingWorldState;
                    var cycleSale = Assert.Single(cycleResult.Events.OfType<FoundationTemporalSalesSettledEvent>());
                    var cycleTimeline = Assert.Single(cycleResult.Events.OfType<FoundationPersistentWorkerTurnEvent>());
                    Assert.Equal(cycle, cycleSale.EconomicCycleOrdinal);
                    Assert.Equal(hash.Compute(cycleState),
                        hash.Compute(phase.ReplayPersistentJournal(longitudinalState, cycleResult.EventLog, cycleContext)));
                    Assert.Equal(openingHashForCycle, hash.Compute(longitudinalState));
                    VerifyGround(longitudinalState, cycleState, cycleSale);
                    ReportLongitudinal(longitudinalState, cycleState, cycleSale, cycleTimeline,
                        cycleClock.Elapsed.TotalMilliseconds, cycleBytes);
                    longitudinalState = cycleState;
                }
            }
            else
            {
                Assert.Null(FoundationSettledLogisticsCongestion.ReadGround(next.Treasury));
                Assert.Null(FoundationSettledLogisticsCongestion.ReadGround(secondState.Treasury));
            }

            // Matched real-close A/B only in the existing active arm. Reuse
            // its first two closes and replay; no new workflow or fabricated
            // route/cargo. Compare the same signed opening and commands.
            if (applyCongestion && !applyConsolidation)
            {
                var controlPhase = CreatePhase(false);
                var control = controlPhase.Resolve(new TurnResolutionInput(beginning, commands, context), beginning);
                var controlSale = Assert.Single(control.Events.OfType<FoundationTemporalSalesSettledEvent>());
                var controlState = control.ResultingWorldState;
                Assert.Equal(hash.Compute(controlState),
                    hash.Compute(controlPhase.ReplayPersistentJournal(beginning, control.EventLog, context)));
                Assert.Equal(sale.ProducedGoodsMicro, controlSale.ProducedGoodsMicro);
                Assert.Equal(sale.PhysicalFreightScaled, controlSale.PhysicalFreightScaled);
                Assert.Equal(sale.TotalCivilizationCreditsScaled, controlSale.TotalCivilizationCreditsScaled);
                Assert.Equal(sale.AuditedLogisticsCargo!.Rows.ToArray(), controlSale.AuditedLogisticsCargo!.Rows.ToArray());

                void Report(string arm, WorldState before, WorldState after,
                    FoundationTemporalSalesSettledEvent ev)
                {
                    var previous = FoundationSettledLogisticsCongestion.Read(before.Treasury);
                    var quotes = FoundationSettledLogisticsCongestion.Read(after.Treasury)!;
                    var rows = ev.AuditedLogisticsCargo!.Rows;
                    var oldLoads = FoundationSettledLogisticsCargo.ReadPersistedRows(before.Treasury) ??
                        Array.Empty<FoundationLogisticsResourceLoad>();
                    var oldByKey = oldLoads.ToDictionary(r => r.Resource, r => r.CargoMicro);
                    var newByKey = rows.ToDictionary(r => r.Resource, r => r.CargoMicro);
                    int changed = oldByKey.Keys.Union(newByKey.Keys).Count(k =>
                        oldByKey.GetValueOrDefault(k) != newByKey.GetValueOrDefault(k));
                    ulong MaxSurcharge(IReadOnlyDictionary<FoundationLogisticsResourceKey, (ulong Forward, ulong Reverse)>? q) =>
                        q is null || q.Count == 0 ? 0UL : q.Values.Max(v => Math.Max(v.Forward, v.Reverse));
                    BigInteger SumCargo(FoundationLogisticsResourceKind kind) => rows.Where(r => r.Resource.Kind == kind)
                        .Aggregate(BigInteger.Zero, (sum, r) => sum + r.CargoMicro);
                    Assert.Equal(ev.GrossSalesScaled, ev.PhysicalFreightScaled + ev.TotalCivilizationCreditsScaled);
                    Assert.True(ev.SellerNetScaled.Sign >= 0);
                    _output.WriteLine($"R246B9 arm={arm} cycle={ev.EconomicCycleOrdinal} goods={ev.ProducedGoodsMicro} " +
                        $"gross={ev.GrossSalesScaled} freight={ev.PhysicalFreightScaled} credit={ev.TotalCivilizationCreditsScaled} " +
                        $"resources={rows.Count} changed={changed} ground={SumCargo(FoundationLogisticsResourceKind.GroundCrossing)} " +
                        $"coast={SumCargo(FoundationLogisticsResourceKind.MaritimeAccess)} bank={SumCargo(FoundationLogisticsResourceKind.RiverBankAccess)} " +
                        $"river_half={SumCargo(FoundationLogisticsResourceKind.RiverHalfReach)} " +
                        $"opening_nonzero={previous?.Count ?? 0} opening_max={MaxSurcharge(previous)} " +
                        $"next_nonzero={quotes.Count} next_max={MaxSurcharge(quotes)} replay=true");
                }
                Report("control", beginning, controlState, controlSale);
                Report("active", beginning, next, sale);
                var controlSecond = controlPhase.Resolve(new TurnResolutionInput(controlState,
                    Array.Empty<ISimulationCommand>(), secondContext), controlState);
                var controlSecondState = controlSecond.ResultingWorldState;
                Assert.Equal(hash.Compute(controlSecondState),
                    hash.Compute(controlPhase.ReplayPersistentJournal(controlState, controlSecond.EventLog, secondContext)));
                Report("control", controlState, controlSecondState,
                    Assert.Single(controlSecond.Events.OfType<FoundationTemporalSalesSettledEvent>()));
                Report("active", next, secondState, secondSale);
                var activeState = secondState;
                controlState = controlSecondState;
                for (ulong cycle = 3UL; cycle <= 4UL; cycle++)
                {
                    var ctx = new SimulationContext(new TurnNumber(cycle), new SimulationSeed(711UL + cycle));
                    var a = phase.Resolve(new TurnResolutionInput(activeState,
                        Array.Empty<ISimulationCommand>(), ctx), activeState);
                    var b = controlPhase.Resolve(new TurnResolutionInput(controlState,
                        Array.Empty<ISimulationCommand>(), ctx), controlState);
                    Assert.Equal(hash.Compute(a.ResultingWorldState),
                        hash.Compute(phase.ReplayPersistentJournal(activeState, a.EventLog, ctx)));
                    Assert.Equal(hash.Compute(b.ResultingWorldState),
                        hash.Compute(controlPhase.ReplayPersistentJournal(controlState, b.EventLog, ctx)));
                    Report("active", activeState, a.ResultingWorldState,
                        Assert.Single(a.Events.OfType<FoundationTemporalSalesSettledEvent>()));
                    Report("control", controlState, b.ResultingWorldState,
                        Assert.Single(b.Events.OfType<FoundationTemporalSalesSettledEvent>()));
                    activeState = a.ResultingWorldState;
                    controlState = b.ResultingWorldState;
                }
            }
        }
        else Assert.Null(FoundationSettledLogisticsCargo.ReadPersistedRows(next.Treasury));
        Assert.Equal(hash.Compute(next), hash.Compute(phase.ReplayPersistentJournal(beginning, resolved.EventLog, context)));
        var water = Enumerable.Range(0, fine.FineElevationRaw.Count).First(i => fine.SurfaceAtIndex(i) != FoundationFineSurfaceKind.Land);
        var waterTile = new PhysicalTacticalTileId(fine.FineParameters, new StrategicCellId((ulong)water + 1UL));
        foreach (var crop in crops.Keys) Assert.Equal(0UL, agriculture.Resolve(waterTile, crop).WholeTurnOutput);
        Assert.Throws<ArgumentException>(() => beginning.InsertWorkerOrder(worker.Owner, worker.Id, 0,
            FoundationWorkerOrderKind.Occupation, occupation: PhysicalWorkerOccupation.Mining, crop: 4));
    }

    [Fact]
    public void R219BConstructionRemainderOperatesOpeningInfrastructureAndReplays()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var tile = worker.TacticalTileId!.Value;
        var crossing = incidence.FineTopology.Edges.First(e =>
            e.IncidentCellIds.Contains(tile.FineStrategicCellId) &&
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        // Use a real signed fine-first monetary world for collective admission.
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld,
                incidence, fine, signature);
        var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL);
        var demand = new FoundationActivityCommodityDemandPolicy(crops.Values.ToArray(),
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => crops.Values.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("crop-test", crops.Values.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            beginning.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            maxProducerPasses: 64);
        var phase = new FoundationTemporalCollectiveTurnPhase(demo.Session.GeneratedWorld, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), policy,
            fine, signature, persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture, operationalPolicy: new FoundationOperationalFreightShadowPolicy(1_000_000UL, 1_000_000UL));
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var commands = new ISimulationCommand[]
        {
            new FoundationFundedWorkerIntentCommand(new CommandId(context.Turn, 1UL), worker.Owner,
                edge, 600_000UL, new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) }),
            new FoundationPersistentOrderEditCommand(new CommandId(context.Turn, 2UL),
                new FoundationPersistentOrderEdit(worker.Owner, worker.Id,
                    FoundationPersistentOrderEditKind.Insert, Index: 1,
                    OrderKind: FoundationWorkerOrderKind.Occupation, Occupation: PhysicalWorkerOccupation.LandTransport))
        };
        var resolved = phase.Resolve(new TurnResolutionInput(beginning, commands, context), beginning);
        var next = resolved.ResultingWorldState;
        var sale = Assert.Single(resolved.Events.OfType<FoundationTemporalSalesSettledEvent>());
        var timeline = Assert.Single(resolved.Events.OfType<FoundationPersistentWorkerTurnEvent>());
        Assert.Single(resolved.Events.OfType<FoundationFundedWorkerIntentEvent>());
        Assert.Equal(1UL, next.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.True(next.Constructions.Projects.Single().IsActivated);
        var slices = timeline.Slices.Where(s => s.Worker == worker.Id).ToArray();
        Assert.Equal(600_000U, slices[0].DurationMicro);
        Assert.Equal(1UL, slices[0].ProjectId);
        Assert.Equal(400_000U, slices[1].DurationMicro);
        Assert.Equal(PhysicalWorkerActivity.Other, slices[1].Activity);
        Assert.Equal(PhysicalWorkerOccupation.LandTransport, slices[1].Occupation);
        var quotes = Assert.IsAssignableFrom<IReadOnlyList<FoundationOperationalFreightShadowEdge>>(sale.OperationalQuotes);
        Assert.NotEmpty(quotes);
        Assert.Equal(400_000UL, quotes.Aggregate(0UL, (sum, q) => checked(sum + q.OperationalServiceMicro)));
        foreach (var quote in quotes)
        {
            var openingEdge = beginning.Transport.Edges.Single(e => e.Edge == quote.Edge);
            Assert.Equal(FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(openingEdge), quote.OriginalPhysicalCostMicroPerWholeCargoUnit);
            Assert.True(quote.ShadowPhysicalCostMicroPerWholeCargoUnit < quote.OriginalPhysicalCostMicroPerWholeCargoUnit);
            Assert.Equal(FoundationOperationalWorkKind.Land, quote.WorkKind);
        }
        var hash = new CanonicalWorldStateHasher();
        Assert.Equal(hash.Compute(next), hash.Compute(phase.ReplayPersistentJournal(beginning, resolved.EventLog, context)));
    }

    [Fact]
    public void R2232ManualBaseResumesAfterConstructionAndReplays()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var tile = worker.TacticalTileId!.Value;
        var crossing = incidence.FineTopology.Edges.First(e =>
            e.IncidentCellIds.Contains(tile.FineStrategicCellId) &&
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        // Use a real signed fine-first monetary world for collective admission.
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld,
                incidence, fine, signature);
        var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL);
        var demand = new FoundationActivityCommodityDemandPolicy(crops.Values.ToArray(),
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => crops.Values.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("crop-test", crops.Values.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            beginning.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            maxProducerPasses: 64);
        var phase = new FoundationTemporalCollectiveTurnPhase(demo.Session.GeneratedWorld, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), policy,
            fine, signature, persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture, operationalPolicy: new FoundationOperationalFreightShadowPolicy(1_000_000UL, 1_000_000UL));
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var commands = new ISimulationCommand[]
        {
            new FoundationFundedWorkerIntentCommand(new CommandId(context.Turn, 1UL), worker.Owner,
                edge, 600_000UL, new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) }),
            new FoundationPersistentOrderEditCommand(new CommandId(context.Turn, 2UL),
                new FoundationPersistentOrderEdit(worker.Owner, worker.Id,
                    FoundationPersistentOrderEditKind.SetBaseActivity, BaseActivity:
                    new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Agriculture, 4)))
        };
        var resolved = phase.Resolve(new TurnResolutionInput(beginning, commands, context), beginning);
        var next = resolved.ResultingWorldState;
        var sale = Assert.Single(resolved.Events.OfType<FoundationTemporalSalesSettledEvent>());
        var timeline = Assert.Single(resolved.Events.OfType<FoundationPersistentWorkerTurnEvent>());
        Assert.Single(resolved.Events.OfType<FoundationFundedWorkerIntentEvent>());
        Assert.Equal(1UL, next.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.True(next.Constructions.Projects.Single().IsActivated);
        var slices = timeline.Slices.Where(s => s.Worker == worker.Id).ToArray();
        Assert.Equal(600_000U, slices[0].DurationMicro);
        Assert.Equal(1UL, slices[0].ProjectId);
        Assert.Equal(400_000U, slices[1].DurationMicro);
        Assert.Equal(PhysicalWorkerActivity.Producing, slices[1].Activity);
        Assert.Equal(PhysicalWorkerOccupation.Agriculture, slices[1].Occupation);
        Assert.Equal((byte)4, slices[1].Crop);
        var queue = next.WorkerOrders.Queues.Single(q => q.Worker == worker.Id);
        Assert.Empty(queue.Orders);
        Assert.Equal((byte)4, queue.BaseActivity!.Crop);
        var input = FoundationTemporalEconomicTurnProjector.ProjectPersistent(beginning, timeline.Slices, demand, agriculture);
        var output = Assert.Single(input.Production, p => p.Worker == worker.Id);
        var expected = agriculture.Resolve(tile, GlobalArena.Foundation.Agriculture.CropId.Rice);
        Assert.True(expected.WholeTurnOutput > 0UL);
        Assert.True(output.ProducedMicro > 0UL);
        Assert.Equal(expected.Commodity, output.Commodity);
        Assert.Equal(400_000U, output.EffortMicro);
        Assert.Equal(expected.WholeTurnOutput * 400_000UL / 1_000_000UL, output.ProducedMicro);
        Assert.Equal(1_000_000L, slices.Sum(s => (long)s.DurationMicro));
        Assert.NotNull(sale.FoodIntake);
        var hash = new CanonicalWorldStateHasher();
        Assert.Equal(hash.Compute(next), hash.Compute(phase.ReplayPersistentJournal(beginning, resolved.EventLog, context)));
        var secondContext = new SimulationContext(new TurnNumber(2UL), new SimulationSeed(712UL));
        var second = phase.Resolve(new TurnResolutionInput(next, Array.Empty<ISimulationCommand>(), secondContext), next);
        var secondTimeline = Assert.Single(second.Events.OfType<FoundationPersistentWorkerTurnEvent>());
        var baseSlices = secondTimeline.Slices.Where(s => s.Worker == worker.Id).ToArray();
        Assert.All(baseSlices, s => { Assert.Equal((byte)4, s.Crop); Assert.Equal(PhysicalWorkerActivity.Producing, s.Activity); });
        Assert.Equal(1_000_000L, baseSlices.Sum(s => (long)s.DurationMicro));
        var secondInput = FoundationTemporalEconomicTurnProjector.ProjectPersistent(next, secondTimeline.Slices, demand, agriculture);
        var secondOutput = Assert.Single(secondInput.Production, p => p.Worker == worker.Id);
        Assert.Equal(expected.WholeTurnOutput, secondOutput.ProducedMicro);
        Assert.Equal(hash.Compute(second.ResultingWorldState), hash.Compute(phase.ReplayPersistentJournal(next, second.EventLog, secondContext)));
    }

    [Fact]
    public void R2233BaseResumesAtArrivalAndExactBoundary()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        // Use a real signed fine-first monetary world for collective admission.
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld,
                incidence, fine, signature);
        var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL);
        // Select a real ground crossing whose destination supports the chosen crop.
        // A ground crossing alone does not guarantee agricultural suitability.
        var candidate = (from w in beginning.Workers.Workers
            where w.Activity != PhysicalWorkerActivity.Traveling && w.TacticalTileId.HasValue
            let source = w.TacticalTileId!.Value
            from edge in incidence.FineTopology.Edges
            where edge.IncidentCellIds.Contains(source.FineStrategicCellId)
                && fine.CrossingAtIndices((int)edge.IncidentCellIds[0].Value - 1,
                    (int)edge.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground
            let target = new PhysicalTacticalTileId(incidence.Refinement.FineParameters,
                edge.IncidentCellIds.Single(n => n != source.FineStrategicCellId))
            from crop in crops.Keys
            where agriculture.Resolve(target, crop).WholeTurnOutput > 0
            orderby w.Id != worker.Id, crop != GlobalArena.Foundation.Agriculture.CropId.Rice,
                w.Id.Value, target.FineStrategicCellId.Value, (byte)crop
            select (Worker: w, Source: source, Destination: target, Crop: crop)).First();
        worker = candidate.Worker;
        Assert.NotEqual(PhysicalWorkerActivity.Traveling, worker.Activity);
        Assert.DoesNotContain(beginning.EdgeTravels.Pending, p => p.Worker == worker.Id);
        var tile = candidate.Source;
        var destination = candidate.Destination;
        var selectedCrop = (byte)candidate.Crop;
        Assert.True(agriculture.Resolve(destination, candidate.Crop).WholeTurnOutput > 0);
        var baseActivity = new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual,
            PhysicalWorkerOccupation.Agriculture, selectedCrop);
        var moving = beginning.SetWorkerBaseActivity(worker.Owner, worker.Id, baseActivity)
            .InsertWorkerOrder(worker.Owner, worker.Id, 0, FoundationWorkerOrderKind.Move, destination);
        var scheduler = new FoundationPersistentWorkerTurnScheduler(new FoundationConstructionApproachRouter(
            demo.Session.GeneratedWorld, incidence, fine, signature, new FoundationGroundEdgeTravelTimePolicy(1_400_000UL)), agriculture);
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var (first, travel) = scheduler.Record(moving, context);
        var firstSlices = travel.Slices.Where(x => x.Worker == worker.Id).ToArray();
        Assert.All(firstSlices, x => Assert.Equal(PhysicalWorkerActivity.Traveling, x.Activity));
        Assert.Equal(1_000_000L, firstSlices.Sum(x => (long)x.DurationMicro));
        var pending = first.EdgeTravels.Pending.Single(x => x.Worker == worker.Id);
        Assert.Equal(400_000UL, pending.RemainingMicro);
        var secondContext = new SimulationContext(new TurnNumber(2UL), new SimulationSeed(712UL));
        var (second, arrival) = scheduler.Record(first, secondContext);
        var slices = arrival.Slices.Where(x => x.Worker == worker.Id).ToArray();
        Assert.Equal(400_000U, slices[0].DurationMicro);
        Assert.Equal(tile, slices[0].Node);
        Assert.Equal(600_000U, slices[1].DurationMicro);
        Assert.Equal(destination, slices[1].Node);
        Assert.Equal(PhysicalWorkerActivity.Producing, slices[1].Activity);
        Assert.Equal(selectedCrop, slices[1].Crop);
        Assert.Empty(second.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).Orders);
        Assert.Equal(baseActivity, second.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).BaseActivity);
        var hash = new CanonicalWorldStateHasher();
        Assert.Equal(hash.Compute(second), hash.Compute(scheduler.Execute(first, arrival, secondContext)));
        var exact = new FoundationPersistentWorkerTurnScheduler(new FoundationConstructionApproachRouter(
            demo.Session.GeneratedWorld, incidence, fine, signature, new FoundationGroundEdgeTravelTimePolicy(1_000_000UL)), agriculture);
        var (boundary, boundaryEvent) = exact.Record(moving, context);
        Assert.All(boundaryEvent.Slices.Where(x => x.Worker == worker.Id), x => Assert.Null(x.Crop));
        Assert.Equal(destination, boundary.Workers.Workers.Single(x => x.Id == worker.Id).TacticalTileId);
        var (following, followingEvent) = exact.Record(boundary, secondContext);
        Assert.Empty(following.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).Orders);
        var followingSlices = followingEvent.Slices.Where(x => x.Worker == worker.Id).ToArray();
        Assert.Equal(1_000_000L, followingSlices.Sum(x => (long)x.DurationMicro));
        Assert.All(followingSlices, x => { Assert.Equal(PhysicalWorkerActivity.Producing, x.Activity); Assert.Equal(selectedCrop, x.Crop); });
    }

    [Fact]
    public void R2233PrivateManualBasePublishesOnlyAllReady()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var tile = worker.TacticalTileId!.Value;
        var crossing = incidence.FineTopology.Edges.First(e =>
            e.IncidentCellIds.Contains(tile.FineStrategicCellId) &&
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        // Use a real signed fine-first monetary world for collective admission.
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld,
                incidence, fine, signature);
        var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL);
        var demand = new FoundationActivityCommodityDemandPolicy(crops.Values.ToArray(),
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => crops.Values.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("crop-test", crops.Values.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            beginning.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            maxProducerPasses: 64);
        demo.Session.AcceptFineFirstOpening(beginning, incidence, fine, signature);
        var host = new FoundationTacticalHumanAiTurnHost(demo.Session, incidence,
            beginning.Civilizations.Civilizations, new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy>(),
            enableMonetaryInfrastructure: true, settlementPolicy: policy, fineGeography: fine, fineSignature: signature,
            physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
            constructionMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture);
        var owner = worker.Owner;
        var foreign = beginning.Civilizations.Civilizations.First(c => c != owner);
        var rice = new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Agriculture, 4);
        var hash = host.StateHash;
        Assert.Throws<InvalidOperationException>(() => host.QueueHumanBaseActivity(foreign, worker.Id, rice));
        Assert.Throws<InvalidOperationException>(() => host.QueueHumanBaseActivity(owner, worker.Id,
            new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Automatic)));
        Assert.Equal(0, host.PendingOrderCount);
        host.QueueHumanBaseActivity(owner, worker.Id, rice);
        host.QueueHumanFundedConstruction(owner, edge, 600_000UL,
            new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) });
        var planned = host.GetHumanPersistentQueues(owner).Single(q => q.Worker == worker.Id);
        Assert.Equal(rice, planned.BaseActivity);
        Assert.Single(planned.Orders);
        Assert.DoesNotContain(host.GetHumanPersistentQueues(foreign), q => q.Worker == worker.Id);
        Assert.Null(host.Snapshot.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).BaseActivity);
        Assert.Equal(hash, host.StateHash);
        host.SetHumanReady(owner);
        Assert.Null(host.TryCloseTurn());
        Assert.Same(beginning, host.Snapshot);
        host.SetHumanReady(foreign);
        var receipt = host.TryCloseTurn();
        Assert.NotNull(receipt);
        Assert.True(receipt!.ReplayMatched);
        Assert.Single(receipt.PersistentEdits);
        Assert.Single(receipt.PersistentFunding);
        Assert.Equal(1UL, host.Snapshot.Treasury.LastSettledEconomicCycleOrdinal);
        var committed = host.Snapshot.WorkerOrders.Queues.Single(q => q.Worker == worker.Id);
        Assert.Equal(rice, committed.BaseActivity);
        Assert.Empty(committed.Orders);
        var slices = receipt.PersistentTimeline!.Slices.Where(x => x.Worker == worker.Id).ToArray();
        Assert.Equal(600_000U, slices[0].DurationMicro);
        Assert.Equal(400_000U, slices[1].DurationMicro);
        Assert.Equal((byte)4, slices[1].Crop);
        Assert.Equal(0, host.PendingOrderCount);
        var trade = host.GetLastClosedEconomicTradeView(owner);
        Assert.Equal(FoundationEconomicTradeOverlayAvailability.AuthorizedSubset, trade.Availability);
        Assert.Equal((ulong?)1UL, trade.EconomicCycleOrdinal);
        Assert.Equal((WorldStateHash?)receipt.Hash, trade.PublishedHash);
        Assert.Equal(receipt.TemporalEconomicSettlement!.AuditedParticipantEdges![owner].ToArray(),
            trade.UsedEdges.ToArray());
    }

    [Fact]
    public void R2233TwoFiniteBuildsThenBase()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var tile = worker.TacticalTileId!.Value;
        var crossing = incidence.FineTopology.Edges.First(e =>
            e.IncidentCellIds.Contains(tile.FineStrategicCellId) &&
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        // Use a real signed fine-first monetary world for collective admission.
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld,
                incidence, fine, signature);
        var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL);
        var demand = new FoundationActivityCommodityDemandPolicy(crops.Values.ToArray(),
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => crops.Values.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("crop-test", crops.Values.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            beginning.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            maxProducerPasses: 64);
        var otherEdge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters,
            incidence.FineTopology.Edges.First(e => e.Id != crossing.Id &&
                e.IncidentCellIds.Contains(tile.FineStrategicCellId) &&
                fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                    (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground).Id);
        var phase = new FoundationTemporalCollectiveTurnPhase(demo.Session.GeneratedWorld, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), policy,
            fine, signature, persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture);
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var commands = new ISimulationCommand[]
        {
            new FoundationPersistentOrderEditCommand(new CommandId(context.Turn, 1UL),
                new FoundationPersistentOrderEdit(worker.Owner, worker.Id,
                    FoundationPersistentOrderEditKind.SetBaseActivity, BaseActivity:
                    new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Agriculture, 4))),
            new FoundationFundedWorkerIntentCommand(new CommandId(context.Turn, 2UL), worker.Owner,
                edge, 300_000UL, new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) }),
            new FoundationFundedWorkerIntentCommand(new CommandId(context.Turn, 3UL), worker.Owner,
                otherEdge, 500_000UL, new[] { new FoundationFundedWorkerInsertion(worker.Id, 1) })
        };
        var result = phase.Resolve(new TurnResolutionInput(beginning, commands, context), beginning);
        var timeline = Assert.Single(result.Events.OfType<FoundationPersistentWorkerTurnEvent>());
        var slices = timeline.Slices.Where(x => x.Worker == worker.Id).ToArray();
        Assert.Equal(3, slices.Length);
        Assert.Equal(300_000U, slices[0].DurationMicro);
        Assert.Equal(1UL, slices[0].ProjectId);
        Assert.Equal(500_000U, slices[1].DurationMicro);
        Assert.Equal(2UL, slices[1].ProjectId);
        Assert.Equal(200_000U, slices[2].DurationMicro);
        Assert.Equal((byte)4, slices[2].Crop);
        Assert.All(result.ResultingWorldState.Constructions.Projects, p => Assert.True(p.IsActivated));
        Assert.Empty(result.ResultingWorldState.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).Orders);
        var hash = new CanonicalWorldStateHasher();
        Assert.Equal(hash.Compute(result.ResultingWorldState),
            hash.Compute(phase.ReplayPersistentJournal(beginning, result.EventLog, context)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void R248BMixedCapitalProjectsShareOneWorkerCalendar(bool productiveFirst)
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var tile = worker.TacticalTileId!.Value;
        var crossing = incidence.FineTopology.Edges.First(e =>
            e.IncidentCellIds.Contains(tile.FineStrategicCellId) &&
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        // Use a real signed fine-first monetary world for collective admission.
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld,
                incidence, fine, signature);
        var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(ProductiveReferences());
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL);
        var demand = new FoundationActivityCommodityDemandPolicy(crops.Values.ToArray(),
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => crops.Values.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("crop-test", crops.Values.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            beginning.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            maxProducerPasses: 64);
        var target = new FoundationProductiveTarget(tile, FoundationProductiveActivity.Agriculture);
        var phase = new FoundationTemporalCollectiveTurnPhase(demo.Session.GeneratedWorld, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), policy,
            fine, signature, persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture);
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var commands = new ISimulationCommand[]
        {
            new FoundationPersistentOrderEditCommand(new CommandId(context.Turn, 1UL),
                new FoundationPersistentOrderEdit(worker.Owner, worker.Id,
                    FoundationPersistentOrderEditKind.SetBaseActivity, BaseActivity:
                    new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Agriculture, 4))),
            new FoundationFundedWorkerIntentCommand(new CommandId(context.Turn, 2UL), worker.Owner,
                edge, 300_000UL, new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) }),
            new FoundationProductiveFundingCommand(new CommandId(context.Turn, 3UL), worker.Owner,
                target, 500_000UL) { Assignments = new[] { new FoundationFundedWorkerInsertion(worker.Id, productiveFirst ? 0 : 1) } }
        };
        var result = phase.Resolve(new TurnResolutionInput(beginning, commands, context), beginning);
        var timeline = Assert.Single(result.Events.OfType<FoundationPersistentWorkerTurnEvent>());
        var slices = timeline.Slices.Where(x => x.Worker == worker.Id).ToArray();
        Assert.Equal(3, slices.Length);
        var roadSlice = slices[productiveFirst ? 1 : 0];
        var farmSlice = slices[productiveFirst ? 0 : 1];
        Assert.Equal(300_000U, roadSlice.DurationMicro);
        Assert.Equal(1UL, roadSlice.ProjectId);
        Assert.Null(roadSlice.ProductiveProjectId);
        Assert.Equal(500_000U, farmSlice.DurationMicro);
        Assert.Equal(1UL, farmSlice.ProductiveProjectId);
        Assert.Null(farmSlice.ProjectId);
        Assert.Equal(200_000U, slices[2].DurationMicro);
        Assert.Equal((byte)4, slices[2].Crop);
        Assert.Equal(1_000_000L, slices.Sum(s => (long)s.DurationMicro));
        var next = result.ResultingWorldState;
        var road = Assert.Single(next.Constructions.Projects);
        var farm = Assert.Single(next.ProductiveInfrastructure.Projects);
        Assert.Equal(road.Id, farm.Id);
        Assert.True(road.IsActivated);
        Assert.True(farm.IsActivated);
        Assert.Equal(300_000UL, road.CompletedWorkMicro);
        Assert.Equal(500_000UL, farm.CompletedWorkMicro);
        Assert.Equal(500_000UL, next.ProductiveInfrastructure.Read(target).ActivatedCapitalMoneyMicro);
        Assert.Equal(0UL, next.ProductiveInfrastructure.Read(target).PendingCapitalMoneyMicro);
        Assert.Equal(300_000UL, next.Transport.Edges.Single(e => e.Edge == edge).CommittedInvestmentMoneyMicro.GetValueOrDefault());
        Assert.Equal(beginning.Treasury.Get(worker.Owner).TotalInfrastructureInvestmentScaled +
            GlobalArenaMoneyScale.FromMoneyMicro(800_000UL),
            next.Treasury.Get(worker.Owner).TotalInfrastructureInvestmentScaled);
        Assert.Empty(next.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).Orders);
        var hash = new CanonicalWorldStateHasher();
        Assert.Equal(hash.Compute(result.ResultingWorldState),
            hash.Compute(phase.ReplayPersistentJournal(beginning, result.EventLog, context)));
    }

    [Fact]
    public void R2232ManualBaseLogisticsUsesOnlyResidualTimeAndReplays()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var tile = worker.TacticalTileId!.Value;
        var crossing = incidence.FineTopology.Edges.First(e =>
            e.IncidentCellIds.Contains(tile.FineStrategicCellId) &&
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        // Use a real signed fine-first monetary world for collective admission.
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld,
                incidence, fine, signature);
        var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL);
        var demand = new FoundationActivityCommodityDemandPolicy(crops.Values.ToArray(),
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => crops.Values.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(profile, c, 1_000_000UL))));
        var policy = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("crop-test", crops.Values.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            beginning.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            maxProducerPasses: 64);
        var phase = new FoundationTemporalCollectiveTurnPhase(demo.Session.GeneratedWorld, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), policy,
            fine, signature, persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture, operationalPolicy: new FoundationOperationalFreightShadowPolicy(1_000_000UL, 1_000_000UL));
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var commands = new ISimulationCommand[]
        {
            new FoundationFundedWorkerIntentCommand(new CommandId(context.Turn, 1UL), worker.Owner,
                edge, 600_000UL, new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) }),
            new FoundationPersistentOrderEditCommand(new CommandId(context.Turn, 2UL),
                new FoundationPersistentOrderEdit(worker.Owner, worker.Id,
                    FoundationPersistentOrderEditKind.SetBaseActivity, BaseActivity:
                    new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.LandTransport)))
        };
        var resolved = phase.Resolve(new TurnResolutionInput(beginning, commands, context), beginning);
        var next = resolved.ResultingWorldState;
        var sale = Assert.Single(resolved.Events.OfType<FoundationTemporalSalesSettledEvent>());
        var timeline = Assert.Single(resolved.Events.OfType<FoundationPersistentWorkerTurnEvent>());
        Assert.Single(resolved.Events.OfType<FoundationFundedWorkerIntentEvent>());
        Assert.Equal(1UL, next.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.True(next.Constructions.Projects.Single().IsActivated);
        var slices = timeline.Slices.Where(s => s.Worker == worker.Id).ToArray();
        Assert.Equal(600_000U, slices[0].DurationMicro);
        Assert.Equal(1UL, slices[0].ProjectId);
        Assert.Equal(400_000U, slices[1].DurationMicro);
        Assert.Equal(PhysicalWorkerActivity.Other, slices[1].Activity);
        Assert.Equal(PhysicalWorkerOccupation.LandTransport, slices[1].Occupation);
        Assert.Empty(next.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).Orders);
        var quotes = Assert.IsAssignableFrom<IReadOnlyList<FoundationOperationalFreightShadowEdge>>(sale.OperationalQuotes);
        Assert.NotEmpty(quotes);
        Assert.Equal(400_000UL, quotes.Aggregate(0UL, (sum, q) => checked(sum + q.OperationalServiceMicro)));
        foreach (var quote in quotes)
        {
            var openingEdge = beginning.Transport.Edges.Single(e => e.Edge == quote.Edge);
            Assert.Equal(FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(openingEdge), quote.OriginalPhysicalCostMicroPerWholeCargoUnit);
            Assert.True(quote.ShadowPhysicalCostMicroPerWholeCargoUnit < quote.OriginalPhysicalCostMicroPerWholeCargoUnit);
        }
        var hash = new CanonicalWorldStateHasher();
        Assert.Equal(hash.Compute(next), hash.Compute(phase.ReplayPersistentJournal(beginning, resolved.EventLog, context)));
    }

    [Fact]
    public void R211CollectiveFundingAndTimelineSettleOneMarketAndReplay()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var tile = worker.TacticalTileId!.Value;
        var crossing = incidence.FineTopology.Edges.First(e =>
            e.IncidentCellIds.Contains(tile.FineStrategicCellId) &&
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        // Use a real signed fine-first monetary world for collective admission.
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(
            demo.Session.GeneratedWorld, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(world.Transport, demo.Session.GeneratedWorld,
                incidence, fine, signature);
        var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            bound.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        var phase = new FoundationTemporalCollectiveTurnPhase(demo.Session.GeneratedWorld, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), Policy(beginning.Civilizations.Civilizations),
            fine, signature, persistentMoneyMicroPerWholeWork: 1_000_000UL);
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var commands = new ISimulationCommand[]
        {
            new FoundationFundedWorkerIntentCommand(new CommandId(context.Turn, 1UL), worker.Owner,
                edge, 600_000UL, new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) }),
            new FoundationPersistentOrderEditCommand(new CommandId(context.Turn, 2UL),
                new FoundationPersistentOrderEdit(worker.Owner, worker.Id,
                    FoundationPersistentOrderEditKind.Insert, Index: 1,
                    OrderKind: FoundationWorkerOrderKind.Occupation, Occupation: PhysicalWorkerOccupation.Agriculture))
        };
        var resolved = phase.Resolve(new TurnResolutionInput(beginning, commands, context), beginning);
        var next = resolved.ResultingWorldState;
        var sale = Assert.Single(resolved.Events.OfType<FoundationTemporalSalesSettledEvent>());
        var timeline = Assert.Single(resolved.Events.OfType<FoundationPersistentWorkerTurnEvent>());
        Assert.Single(resolved.Events.OfType<FoundationFundedWorkerIntentEvent>());
        Assert.Equal(1UL, next.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.True(next.Constructions.Projects.Single().IsActivated);
        var slices = timeline.Slices.Where(s => s.Worker == worker.Id).ToArray();
        Assert.Equal(600_000U, slices[0].DurationMicro);
        Assert.Equal(1UL, slices[0].ProjectId);
        Assert.Equal(400_000U, slices[1].DurationMicro);
        Assert.Equal(PhysicalWorkerActivity.Producing, slices[1].Activity);
        ulong expectedGoods = timeline.Slices.Where(s => s.Activity == PhysicalWorkerActivity.Producing)
            .GroupBy(s => (s.Worker, s.Node, s.Occupation))
            .Aggregate(0UL, (sum, g) => checked(sum + (ulong)((UInt128)beginning.Workers.Workers
                .Single(w => w.Id == g.Key.Worker).OutputMicroPerTurn *
                (ulong)g.Sum(s => (long)s.DurationMicro) / 1_000_000UL)));
        Assert.Equal(expectedGoods, sale.ProducedGoodsMicro);
        Assert.Equal(sale.GrossSalesScaled, sale.TotalCivilizationCreditsScaled + sale.PhysicalFreightScaled);
        foreach (var credit in sale.Credits)
            Assert.Equal(beginning.Treasury.Get(credit.Civilization).CashScaled + credit.CashCreditScaled -
                (credit.Civilization == worker.Owner ? GlobalArenaMoneyScale.FromMoneyMicro(600_000UL) : BigInteger.Zero),
                next.Treasury.Get(credit.Civilization).CashScaled);
        var hash = new CanonicalWorldStateHasher();
        Assert.Equal(hash.Compute(next), hash.Compute(phase.ReplayPersistentJournal(beginning, resolved.EventLog, context)));
        var duplicate = new SimulationEventLog(resolved.Events.Take(3).Append(timeline).Append(sale)
            .Select((e, i) => new SimulationEventLogEntry((ulong)i + 1, e, true, true)).ToArray());
        Assert.ThrowsAny<Exception>(() => phase.ReplayPersistentJournal(beginning, duplicate, context));
        Assert.Empty(beginning.Constructions.Projects);
        Assert.Equal(0UL, beginning.Treasury.LastSettledEconomicCycleOrdinal);
    }

    [Fact]
    public void R210PersistentBuildUsesArrivalRemainderAndContinuesWithoutNewOrder()
    {
        var (world, worker, adjacent, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)), workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(demo.Session.GeneratedWorld, incidence, fine);
        var crossing = incidence.FineTopology.Edges.First(e =>
            e.IncidentCellIds.Contains(adjacent.FineStrategicCellId) &&
            !e.IncidentCellIds.Contains(worker.TacticalTileId!.Value.FineStrategicCellId) &&
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        var initial = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            world.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                world.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        var funding = new FoundationFundedWorkerIntentJournal(new FoundationConstructionFundingExecutor(
            new FoundationMonetaryInfrastructureEventExecutor(demo.Session.GeneratedWorld, incidence), 1_000_000UL));
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var (funded, _) = funding.Record(initial, new EventId(new CommandId(context.Turn, 1UL), 1UL),
            worker.Owner, edge, 1_200_000UL, new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) }, context);
        funded = funded.InsertWorkerOrder(worker.Owner, worker.Id, 1, FoundationWorkerOrderKind.Occupation,
            occupation: PhysicalWorkerOccupation.Agriculture);
        var scheduler = new FoundationPersistentWorkerTurnScheduler(new FoundationConstructionApproachRouter(
            demo.Session.GeneratedWorld, incidence, fine, signature, new FoundationGroundEdgeTravelTimePolicy(1_400_000UL)));
        var hash = new CanonicalWorldStateHasher();
        var state = funded;
        for (ulong turn = 1; turn <= 3; turn++)
        {
            context = new SimulationContext(new TurnNumber(turn), new SimulationSeed(712UL));
            var (next, ev) = scheduler.Record(state, context);
            Assert.Equal(hash.Compute(next), hash.Compute(scheduler.Execute(state, ev, context)));
            Assert.Throws<InvalidOperationException>(() => scheduler.Execute(next, ev, context));
            Assert.All(ev.Slices.GroupBy(x => x.Worker), g => Assert.Equal(1_000_000L, g.Sum(x => (long)x.DurationMicro)));
            var slices = ev.Slices.Where(x => x.Worker == worker.Id).ToArray();
            Assert.Equal(turn == 1 ? 0UL : turn == 2 ? 600_000UL : 1_200_000UL,
                next.Constructions.Projects.Single().CompletedWorkMicro);
            Assert.Equal(turn == 3, next.Constructions.Projects.Single().IsActivated);
            if (turn == 2)
            {
                Assert.Equal(400_000U, slices[0].DurationMicro);
                Assert.Equal(600_000U, slices[1].DurationMicro);
                Assert.Equal(1UL, slices[1].ProjectId);
            }
            if (turn == 3)
            {
                Assert.Equal(600_000U, slices[0].DurationMicro);
                Assert.Equal(400_000U, slices[1].DurationMicro);
                Assert.Equal(PhysicalWorkerActivity.Producing, slices[1].Activity);
                Assert.Equal(2UL, next.WorkerOrders.Queues.Single(q => q.Worker == worker.Id).ActiveOrderId);
            }
            Assert.Equal(funded.Treasury.Get(worker.Owner).CashScaled, next.Treasury.Get(worker.Owner).CashScaled);
            state = next;
        }
    }

    [Fact]
    public void R209RemoteBuildHeadAutomaticallyApproachesSiteAcrossTurns()
    {
        var (world, worker, adjacent, movement, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: 3);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(
            demo.Session.GeneratedWorld, incidence, fine);
        var source = worker.TacticalTileId!.Value;
        var crossing = incidence.FineTopology.Edges.First(e =>
            e.IncidentCellIds.Contains(adjacent.FineStrategicCellId) &&
            !e.IncidentCellIds.Contains(source.FineStrategicCellId) &&
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        var initial = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            world.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                world.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        var funding = new FoundationFundedWorkerIntentJournal(new FoundationConstructionFundingExecutor(
            new FoundationMonetaryInfrastructureEventExecutor(demo.Session.GeneratedWorld, incidence), 1_000_000UL));
        var context = new SimulationContext(new TurnNumber(1UL), new SimulationSeed(712UL));
        var (funded, _) = funding.Record(initial, new EventId(new CommandId(context.Turn, 1UL), 1UL),
            worker.Owner, edge, 1_600_000UL, new[] { new FoundationFundedWorkerInsertion(worker.Id, 0) }, context);
        var policy = new FoundationGroundEdgeTravelTimePolicy(1_400_000UL);
        var router = new FoundationConstructionApproachRouter(demo.Session.GeneratedWorld, incidence, fine, signature, policy);
        var plan = router.Plan(funded, worker.Id);
        Assert.Equal(FoundationConstructionApproachStatus.RouteAvailable, plan.Status);
        Assert.Equal(source, plan.Path[0]);
        Assert.Contains(plan.Path.Last().FineStrategicCellId, crossing.IncidentCellIds);
        Assert.Equal(new BigInteger(1_400_000UL), plan.RemainingTravelMicro);
        var hasher = new CanonicalWorldStateHasher();
        var (first, receipt) = router.Advance(funded, worker.Id);
        Assert.NotNull(receipt);
        Assert.Equal(400_000UL, first.EdgeTravels.Pending.Single().RemainingMicro);
        Assert.Equal(FoundationConstructionApproachStatus.CrossingInProgress, router.Plan(first, worker.Id).Status);
        Assert.Equal(hasher.Compute(first), hasher.Compute(router.Advance(funded, worker.Id).State));
        var (arrived, second) = router.Advance(first, worker.Id);
        Assert.NotNull(second);
        Assert.Empty(arrived.EdgeTravels.Pending);
        Assert.Equal(FoundationConstructionApproachStatus.AtSite, router.Plan(arrived, worker.Id).Status);
        Assert.Same(arrived, router.Advance(arrived, worker.Id).State);
        Assert.Equal(0UL, arrived.Constructions.Projects.Single().CompletedWorkMicro);
        Assert.Same(funded.Treasury, arrived.Treasury);
        Assert.Same(funded.WorkerOrders, arrived.WorkerOrders);
        Assert.Equal(FoundationConstructionApproachStatus.NoBuildHead,
            router.Plan(initial, worker.Id).Status);
    }

    [Fact]
    public void FundWorkAndCommissionAcrossCyclesUsingOnlyOpeningInfrastructure()
    {
        var (world, worker, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: 3);
        // Retain the proven legacy fixture binding and signed surface for
        // routing. One stationary worker is reserved exclusively for work.
        var movement = new PhysicalTacticalWorkerMoveEventExecutor(
            demo.Session.GeneratedWorld, incidence);
        var admission = new FoundationMonetaryInfrastructureEventExecutor(
            demo.Session.GeneratedWorld, incidence);
        var builder = world.Workers.Workers.First(w => w.Owner == worker.Owner &&
            w.Occupation == PhysicalWorkerOccupation.Forestry);
        var tile = builder.TacticalTileId!.Value;
        var crossing = incidence.FineTopology.Edges.First(e =>
            e.IncidentCellIds.Contains(tile.FineStrategicCellId) &&
            fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground);
        var edge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        world = world.WithWorkers(new PhysicalWorkerRuntimeState(
            world.Workers.Workers.Select(w => w.Id == builder.Id
                ? w.WithTacticalAssignment(tile, w.CellId, PhysicalWorkerActivity.Other,
                    PhysicalWorkerOccupation.Unassigned) : w),
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            world.DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                world.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()));
        var policy = Policy(beginning.Civilizations.Civilizations);
        var travelPolicy = new FoundationGroundEdgeTravelTimePolicy(1_400_000UL);
        var construction = new FoundationConstructionCollectiveTurnPhase(
            new FoundationConstructionFundingExecutor(admission, 1_000_000UL),
            incidence, fine, temporal: true);
        var hasher = new CanonicalWorldStateHasher();
        var natural = beginning.Transport.Edges.Single(e => e.Edge == edge);
        ulong originalFreight = FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(natural);
        var state = beginning;
        const ulong money = 1_600_000UL;
        FoundationTemporalSalesSettledEvent? completionSale = null;
        for (ulong turn = 1; turn <= 4; turn++)
        {
            var context = new SimulationContext(new TurnNumber(turn), new SimulationSeed(712UL));
            ISimulationCommand[] commands = turn == 1
                ? new ISimulationCommand[] { new FoundationMonetaryInfrastructureCommand(
                    new CommandId(context.Turn, 1UL), builder.Owner, edge, money) }
                : turn <= 3
                    ? new ISimulationCommand[] { new FoundationConstructionWorkCommand(
                        new CommandId(context.Turn, 1UL), builder.Owner, builder.Id, 1UL) }
                    : Array.Empty<ISimulationCommand>();
            var opening = state;
            var staged = construction.Resolve(new TurnResolutionInput(opening, commands, context), opening);
            var receipt = FoundationTemporalEconomicJournalGate.CloseAndReplayWithInvestments(
                opening, staged.Events, movement, travelPolicy, incidence, policy, context,
                admission, fine, construction);
            state = receipt.Next;
            Assert.True(receipt.ReplayMatched);
            Assert.Equal(turn, state.Treasury.LastSettledEconomicCycleOrdinal);
            Assert.Equal(receipt.Hash, hasher.Compute(FoundationTemporalEconomicJournalGate.ReplayJournal(
                opening, receipt.Journal, movement, travelPolicy, incidence, policy, context,
                fine, admission, construction)));
            Assert.Equal(receipt.EconomicEvent.GrossSalesScaled,
                receipt.EconomicEvent.TotalCivilizationCreditsScaled + receipt.EconomicEvent.PhysicalFreightScaled);
            foreach (var credit in receipt.EconomicEvent.Credits)
            {
                var debit = turn == 1 && credit.Civilization == builder.Owner
                    ? GlobalArenaMoneyScale.FromMoneyMicro(money) : BigInteger.Zero;
                Assert.Equal(opening.Treasury.Get(credit.Civilization).CashScaled - debit + credit.CashCreditScaled,
                    state.Treasury.Get(credit.Civilization).CashScaled);
            }
            var calendar = FoundationTemporalEconomicTurnProjector.Project(opening, staged.ResultingWorldState,
                Array.Empty<FoundationEdgeTravelTurnEvent>(), policy.Demand);
            var expected = FoundationTemporalFinancialReconciler.Evaluate(opening, incidence, calendar, policy, fine, opening);
            Assert.Equal(expected.Accounting.PhysicalFreightScaled, receipt.EconomicEvent.PhysicalFreightScaled);
            Assert.Equal(expected.Accounting.GrossSalesScaled, receipt.EconomicEvent.GrossSalesScaled);
            Assert.Equal(expected.Accounting.ExternalTollsScaled, receipt.EconomicEvent.ExternalTollsScaled);
            var project = Assert.Single(state.Constructions.Projects);
            Assert.Equal(turn == 1 ? 0UL : turn == 2 ? 1_000_000UL : money, project.CompletedWorkMicro);
            Assert.Equal(turn >= 3, project.IsActivated);
            var physical = state.Transport.Edges.Single(e => e.Edge == edge);
            Assert.Equal(turn < 3 ? originalFreight :
                FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(natural, money),
                FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(physical));
            Assert.Equal(FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(physical),
                state.Treasury.LastSettledFreightQuotes.Single(q => q.Edge == edge).FreePhysicalCostMicroPerWholeCargoUnit);
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(money),
                state.Treasury.Get(builder.Owner).TotalInfrastructureInvestmentScaled);
            Assert.DoesNotContain(calendar.Production, p => p.Worker == builder.Id);
            if (turn == 3)
            {
                var batch = Assert.IsType<FoundationConstructionWorkBatchEvent>(Assert.Single(staged.Events));
                Assert.Equal(400_000UL, Assert.Single(batch.Receipts).ResidualWorkMicro);
                completionSale = receipt.EconomicEvent;
            }
            if (turn == 4)
            {
                Assert.NotNull(completionSale);
                Assert.Equal(3UL, completionSale!.EconomicCycleOrdinal);
                Assert.Equal(money, physical.CommittedInvestmentMoneyMicro.GetValueOrDefault());
            }
        }
    }

    [Fact]
    public void OneFullPhysicalTravelTurnCreditsRealTreasuryOnceAndReplays()
    {
        var (world, worker, destination, movement, incidence, fine) = Fixture();
        var funding = CivilizationTreasuryRuntimeState.CreateOpening(
            world.Civilizations.Civilizations.Select(c => (c, 0UL)));
        var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            world.DeployInitialTreasury(funding));
        var turn = new TurnNumber(1UL);
        var context = new SimulationContext(turn, new SimulationSeed(712UL));
        var beforeHash = new CanonicalWorldStateHasher().Compute(beginning);
        var travel = new FoundationEdgeTravelTurnPhase(movement,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL)).Resolve(
            new TurnResolutionInput(beginning, new ISimulationCommand[]
            {
                new FoundationEdgeTravelTurnCommand(
                    new CommandId(turn, 1UL), worker.Owner, worker.Id,
                    destination, isStart: true)
            }, context), beginning);
        var movementEvent = Assert.IsType<FoundationEdgeTravelTurnEvent>(
            Assert.Single(travel.Events));
        var policy = Policy(beginning.Civilizations.Civilizations);
        var receipt = FoundationTemporalEconomicJournalGate.CloseAndReplay(
            beginning, new[] { movementEvent }, movement,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
            incidence, policy, context, fine);
        Assert.True(receipt.ReplayMatched);
        Assert.Equal(receipt.Hash, new CanonicalWorldStateHasher().Compute(receipt.Next));
        Assert.Equal(beforeHash, new CanonicalWorldStateHasher().Compute(beginning));
        Assert.Single(receipt.Next.EdgeTravels.Pending);
        Assert.Equal(400_000UL,
            receipt.Next.EdgeTravels.Pending[0].RemainingMicro);
        Assert.Equal(1UL,
            receipt.Next.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.True(receipt.EconomicEvent.ProducedGoodsMicro > 0UL);
        Assert.Equal(receipt.EconomicEvent.GrossSalesScaled,
            receipt.EconomicEvent.TotalCivilizationCreditsScaled +
            receipt.EconomicEvent.PhysicalFreightScaled);
        Assert.Equal(receipt.EconomicEvent.GrossSalesScaled,
            receipt.EconomicEvent.SellerNetScaled +
            receipt.EconomicEvent.TaxesScaled +
            receipt.EconomicEvent.ExternalTollsScaled +
            receipt.EconomicEvent.PhysicalFreightScaled);
        Assert.Equal(receipt.EconomicEvent.TotalCivilizationCreditsScaled,
            receipt.EconomicEvent.Credits.Aggregate(BigInteger.Zero,
                (sum, x) => sum + x.CashCreditScaled));
        foreach (var credited in receipt.EconomicEvent.Credits)
            Assert.Equal(credited.CashCreditScaled,
                receipt.Next.Treasury.Get(credited.Civilization).CashScaled);
        Assert.Equal(2, receipt.Journal.Entries.Count);
        // Turn 2 must consume the remaining 40% in transit, work 60%
        // at the destination and publish exactly one additional cycle.
        var nextContext = new SimulationContext(
            new TurnNumber(2UL), new SimulationSeed(712UL));
        var nextMove = new FoundationEdgeTravelTurnPhase(movement,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL)).Resolve(
            new TurnResolutionInput(receipt.Next, new ISimulationCommand[]
            {
                new FoundationEdgeTravelTurnCommand(
                    new CommandId(new TurnNumber(2UL), 1UL),
                    worker.Owner, worker.Id, destination, isStart: false)
            }, nextContext), receipt.Next);
        var secondEvent = Assert.IsType<FoundationEdgeTravelTurnEvent>(
            Assert.Single(nextMove.Events));
        // The second-cycle market in this deliberately small scenario
        // cannot certify a fixed point under its explicit 64-pass budget.
        // The gate MUST refuse treasury credit, while the physical 40/60
        // timeline remains fully deterministic and auditable.
        var timeline = FoundationTemporalEconomicTurnProjector.Project(
            receipt.Next, nextMove.ResultingWorldState,
            new[] { secondEvent }, policy.Demand);
        Assert.Equal(400_000U,
            secondEvent.Receipt.TurnResult!.TimeSlices[0].PresenceMicro);
        Assert.Equal(600_000U,
            secondEvent.Receipt.TurnResult.TimeSlices[1].ProductiveEffortMicro);
        Assert.Contains(timeline.Production,
            p => p.Worker == worker.Id && p.Node == destination &&
                p.EffortMicro == 600_000U);
        Assert.Empty(nextMove.ResultingWorldState.EdgeTravels.Pending);
        Assert.Equal(destination,
            nextMove.ResultingWorldState.Workers.Workers.Single(w => w.Id == worker.Id)
                .TacticalTileId);
        var hashBeforeRejectedClose = new CanonicalWorldStateHasher()
            .Compute(receipt.Next);
        Assert.Throws<InvalidOperationException>(() =>
            FoundationTemporalEconomicJournalGate.CloseAndReplay(
                receipt.Next, new[] { secondEvent }, movement,
                new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
                incidence, policy, nextContext, fine));
        Assert.Equal(1UL, receipt.Next.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.Equal(hashBeforeRejectedClose,
            new CanonicalWorldStateHasher().Compute(receipt.Next));
        var authenticatedReplay =
            FoundationTemporalEconomicJournalGate.ReplayJournal(
                beginning, receipt.Journal, movement,
                new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
                incidence, policy, context, fine);
        Assert.Equal(receipt.Hash,
            new CanonicalWorldStateHasher().Compute(authenticatedReplay));
        var settled = receipt.EconomicEvent;
        var forgedRead = new FoundationTemporalSalesSettledEvent(
            settled.Id, settled.BeginningHash, settled.PreSettlementHash,
            settled.PreSettlementRevision, settled.EconomicCycleOrdinal,
            settled.ScheduleDigest, settled.CargoUnitCode, settled.ProducedGoodsMicro,
            settled.GrossSalesScaled, settled.PhysicalFreightScaled, settled.SellerNetScaled,
            settled.TaxesScaled, settled.ExternalTollsScaled, settled.Credits,
            settled.FoodIntake, settled.OperationalQuotes, settled.UsedProgressiveDistribution, settled.UsedSafeProgressiveRoutes);
        forgedRead.AttachAuditedParticipantEdges(settled.AuditedParticipantEdges!);
        forgedRead.AttachAuditedLocalPrices(settled.AuditedLocalPrices!);
        var localRows = settled.AuditedLocalEconomics!.Rows.ToArray();
        localRows[0] = localRows[0] with { Commodity = localRows[0].Commodity with { DemandMicro = localRows[0].Commodity.DemandMicro + 1UL } };
        forgedRead.AttachAuditedLocalEconomics(new FoundationSettledLocalEconomics(settled.EconomicCycleOrdinal, localRows));
        var forgedReadJournal = new SimulationEventLog(new[]
        {
            new SimulationEventLogEntry(1UL, movementEvent, wasEligible: true, wasExecuted: true),
            new SimulationEventLogEntry(2UL, forgedRead, wasEligible: true, wasExecuted: true)
        });
        Assert.Throws<InvalidOperationException>(() => FoundationTemporalEconomicJournalGate.ReplayJournal(
            beginning, forgedReadJournal, movement, new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), incidence, policy, context, fine));
        var forgedMoney = new FoundationTemporalSalesSettledEvent(
            settled.Id, settled.BeginningHash, settled.PreSettlementHash,
            settled.PreSettlementRevision, settled.EconomicCycleOrdinal,
            settled.ScheduleDigest + "FAKE", settled.CargoUnitCode,
            settled.ProducedGoodsMicro, settled.GrossSalesScaled,
            settled.PhysicalFreightScaled, settled.SellerNetScaled,
            settled.TaxesScaled, settled.ExternalTollsScaled,
            settled.Credits);
        var tamperedJournal = new SimulationEventLog(new[]
        {
            new SimulationEventLogEntry(1UL, movementEvent,
                wasEligible: true, wasExecuted: true),
            new SimulationEventLogEntry(2UL, forgedMoney,
                wasEligible: true, wasExecuted: true)
        });
        Assert.Throws<InvalidOperationException>(() =>
            FoundationTemporalEconomicJournalGate.ReplayJournal(
                beginning, tamperedJournal, movement,
                new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
                incidence, policy, context, fine));
        Assert.Throws<InvalidOperationException>(() =>
            FoundationTemporalEconomicJournalGate.CloseAndReplay(
                receipt.Next, new[] { movementEvent }, movement,
                new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
                incidence, policy, context, fine));
    }

    [Fact]
    public void RejectsTamperedTravelReceiptBeforeAnyFinancialCommit()
    {
        var (world, worker, destination, movement, incidence, fine) = Fixture();
        var funding = CivilizationTreasuryRuntimeState.CreateOpening(
            world.Civilizations.Civilizations.Select(c => (c, 0UL)));
        var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            world.DeployInitialTreasury(funding));
        var turn = new TurnNumber(1UL);
        var context = new SimulationContext(turn, new SimulationSeed(712UL));
        var travel = new FoundationEdgeTravelTurnPhase(movement,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL)).Resolve(
            new TurnResolutionInput(beginning, new ISimulationCommand[]
            {
                new FoundationEdgeTravelTurnCommand(
                    new CommandId(turn, 1UL), worker.Owner, worker.Id,
                    destination, isStart: true)
            }, context), beginning);
        var actual = Assert.IsType<FoundationEdgeTravelTurnEvent>(
            Assert.Single(travel.Events));
        var forged = new FoundationEdgeTravelTurnEvent(
            actual.Id, actual.Issuer, actual.WorkerId, actual.Destination,
            actual.Receipt with { Revision = actual.Receipt.Revision + 1UL });
        Assert.Throws<InvalidOperationException>(() =>
            FoundationTemporalEconomicJournalGate.CloseAndReplay(
                beginning, new[] { forged }, movement,
                new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
                incidence, Policy(beginning.Civilizations.Civilizations), context,
                fine));
        Assert.Equal(0UL, beginning.Treasury.LastSettledEconomicCycleOrdinal);
    }

    private static FoundationAuthoritativeEconomicSettlementPolicy Policy(
        IEnumerable<CivilizationId> roster)
    {
        var demand = Demand();
        return new FoundationAuthoritativeEconomicSettlementPolicy(
            demand,
            new FoundationCommodityCargoConversionPolicy(
                "temporal-cargo",
                demand.Commodities.Select(c =>
                    new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            roster.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            maxProducerPasses: 64);
    }

    [Fact]
    public void PreFundedCapitalInvestmentPrecedesTemporalSalesAndReplaysAsOneJournal()
    {
        var (world, worker, destination, movement, incidence, fine) = Fixture();
        var funding = CivilizationTreasuryRuntimeState.CreateOpening(
            world.Civilizations.Civilizations.Select(c =>
                (c, c == worker.Owner ? 5_000_000UL : 0UL)));
        var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            world.DeployInitialTreasury(funding));
        var turn = new TurnNumber(1UL);
        var context = new SimulationContext(turn, new SimulationSeed(712UL));
        var travel = new FoundationEdgeTravelTurnPhase(movement,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL)).Resolve(
            new TurnResolutionInput(beginning, new ISimulationCommand[]
            {
                new FoundationEdgeTravelTurnCommand(
                    new CommandId(turn, 1UL), worker.Owner, worker.Id,
                    destination, isStart: true)
            }, context), beginning);
        var movementEvent = Assert.IsType<FoundationEdgeTravelTurnEvent>(
            Assert.Single(travel.Events));
        var edge = movement.CheckEdge(worker.TacticalTileId!.Value, destination)!.Value;
        var capital = new FoundationMonetaryInfrastructureInvestedEvent(
            new EventId(new CommandId(turn, 2UL), 1UL),
            worker.Owner, edge, 100_000UL,
            travel.ResultingWorldState.Revision);

        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: 3);
        // The fixture's WorldBinding is the original generated-world binding,
        // not the promoted fine-first binding. The investment executor must
        // match that exact identity; a forged binding must remain rejected.
        var investmentExecutor = new FoundationMonetaryInfrastructureEventExecutor(
            demo.Session.GeneratedWorld, incidence);
        var policy = Policy(beginning.Civilizations.Civilizations);
        var journal = FoundationTemporalEconomicJournalGate.CloseAndReplayWithInvestments(
            beginning, new ISimulationEvent[] { movementEvent, capital },
            movement, new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
            incidence, policy, context, investmentExecutor, fine);
        Assert.True(journal.ReplayMatched);
        Assert.Equal(3, journal.Journal.Entries.Count);
        Assert.Equal(1UL, journal.Next.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.Equal(journal.Hash, new CanonicalWorldStateHasher().Compute(
            FoundationTemporalEconomicJournalGate.ReplayJournal(
                beginning, journal.Journal, movement,
                new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
                incidence, policy, context, fine, investmentExecutor)));
        Assert.Equal(100_000UL,
            journal.Next.Transport.Edges.Single(e => e.Edge == edge)
                .CommittedInvestmentMoneyMicro);
        Assert.Equal(journal.EconomicEvent.GrossSalesScaled,
            journal.EconomicEvent.TotalCivilizationCreditsScaled +
            journal.EconomicEvent.PhysicalFreightScaled);
        Assert.Throws<InvalidOperationException>(() =>
            FoundationTemporalEconomicJournalGate.CloseAndReplayWithInvestments(
                beginning, new ISimulationEvent[] { capital, movementEvent },
                movement, new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
                incidence, policy, context, investmentExecutor, fine));
        Assert.Equal(0UL, beginning.Treasury.LastSettledEconomicCycleOrdinal);
    }
    [Fact]
    public void LocalOccupationChangeAffectsFullTurnDemandAndCanonicalSupplyLot()
    {
        var (world, worker, _, _, incidence, _) = Fixture();
        Assert.Equal(PhysicalWorkerActivity.Producing, worker.Activity);
        Assert.Equal(PhysicalWorkerOccupation.Agriculture, worker.Occupation);
        var begin = FoundationPersistedEdgeTravelTransitions.DeployEmpty(world);
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: 3);
        var localExecutor = new PhysicalTacticalWorkerMoveEventExecutor(
            demo.Session.GeneratedWorld, incidence);
        var turn = new TurnNumber(1UL);
        var context = new SimulationContext(turn, new SimulationSeed(712UL));
        var atNode = worker.TacticalTileId!.Value;
        var ev = new PhysicalTacticalWorkerMovedEvent(
            new EventId(new CommandId(turn, 1UL), 1UL),
            worker.Owner, worker.Id, atNode, atNode, null,
            localExecutor.PresentationRegion(atNode, worker.CellId),
            PhysicalWorkerActivity.Producing, PhysicalWorkerOccupation.Forestry);
        var after = localExecutor.Execute(begin, ev, context);
        Assert.Equal(PhysicalWorkerOccupation.Forestry,
            after.Workers.Workers.Single(w => w.Id == worker.Id).Occupation);
        var input = FoundationTemporalEconomicTurnProjector.Project(
            begin, after, Array.Empty<FoundationEdgeTravelTurnEvent>(),
            new[] { ev }, Demand());
        var row = Assert.Single(input.Slices, s => s.Worker == worker.Id);
        Assert.Equal(1_000_000U, row.PresenceMicro);
        Assert.Equal(1_000_000U, row.ProductiveEffortMicro);
        Assert.Equal(PhysicalWorkerOccupation.Forestry,
            input.EffectiveOccupations[worker.Id]);
        // Distinct activity coefficients prove the journaled occupation,
        // rather than the stale census occupation, drives consumer demand.
        var goods = new[] { new CommodityId(1U), new CommodityId(2U) };
        var profilePolicy = new FoundationActivityCommodityDemandPolicy(
            goods, Enum.GetValues<FoundationPhysicalDemandProfile>()
                .SelectMany(profile => goods.Select(item =>
                    new FoundationActivityCommodityDemandCoefficient(
                        profile, item,
                        profile == FoundationPhysicalDemandProfile.ForestryProduction
                            ? 2_000_000UL : 1_000_000UL))));
        var historical = FoundationTemporalEconomicTurnProjector.Project(
            begin, begin, Array.Empty<FoundationEdgeTravelTurnEvent>(),
            profilePolicy);
        var reassigned = FoundationTemporalEconomicTurnProjector.Project(
            begin, after, Array.Empty<FoundationEdgeTravelTurnEvent>(),
            new[] { ev }, profilePolicy);
        foreach (var item in goods)
        {
            var oldDemand = historical.Presence.Demand.Single(d =>
                d.Owner == worker.Owner && d.Node == atNode &&
                d.Commodity == item).DemandMicro;
            var newDemand = reassigned.Presence.Demand.Single(d =>
                d.Owner == worker.Owner && d.Node == atNode &&
                d.Commodity == item).DemandMicro;
            Assert.Equal(1_000_000UL, newDemand - oldDemand);
        }
        var market = FoundationTemporalNativeMarketInputs.FromTemporal(
            begin, input, Demand());
        Assert.Contains(market.SupplyLots, lot =>
            lot.Owner == worker.Owner &&
            lot.Occupation == PhysicalWorkerOccupation.Forestry &&
            lot.Tile == atNode);
        Assert.Throws<InvalidOperationException>(() =>
            FoundationTemporalEconomicTurnProjector.Project(
                begin, after, Array.Empty<FoundationEdgeTravelTurnEvent>(),
                Demand()));
        Assert.Throws<InvalidOperationException>(() =>
            FoundationTemporalEconomicTurnProjector.Project(
                begin, after, Array.Empty<FoundationEdgeTravelTurnEvent>(),
                new[] { ev, ev }, Demand()));
    }

    [Fact]
    public void CollectiveHostCommitsOneAtomicTemporalSaleAfterAnOrderedPhysicalTurn()
    {
        var (world, worker, destination, _, incidence, _) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: 3);
        var funding = CivilizationTreasuryRuntimeState.CreateOpening(
            world.Civilizations.Civilizations.Select(c => (c, 0UL)));
        var prepared = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            world.DeployInitialTreasury(funding));
        demo.Session.AcceptSnapshot(prepared);
        var host = new FoundationTacticalHumanAiTurnHost(
            demo.Session, incidence, new[] { worker.Owner },
            new Dictionary<CivilizationId, IFoundationTacticalAiTurnPolicy>
            {
                [world.Civilizations.Civilizations.Single(c => c != worker.Owner)] =
                    new FoundationTacticalAiHoldPolicy()
            }, enableMonetaryInfrastructure: true,
            settlementPolicy: Policy(world.Civilizations.Civilizations),
            physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(1_400_000UL));
        var initial = host.StateHash;
        var snapshotBefore = host.Snapshot;
        Assert.Null(host.GetLastClosedTemporalEconomics(worker.Owner));
        var aiCivilization = world.Civilizations.Civilizations.Single(c => c != worker.Owner);
        Assert.Throws<InvalidOperationException>(() =>
            host.GetLastClosedTemporalEconomics(aiCivilization));
        host.QueueHumanMove(worker.Owner, worker.Id, destination);
        Assert.Equal(initial, host.StateHash);
        host.SetHumanReady(worker.Owner);
        var receipt = Assert.IsType<FoundationTacticalCollectiveReceipt>(
            host.TryCloseTurn());
        Assert.True(receipt.ReplayMatched);
        Assert.NotNull(receipt.TemporalEconomicSettlement);
        Assert.Null(receipt.EconomicSettlement);
        Assert.Single(receipt.EdgeTravels);
        Assert.Equal(2, receipt.ExecutedEvents);
        Assert.Equal(1UL, host.Snapshot.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.Equal(400_000UL,
            host.Snapshot.EdgeTravels.Pending.Single().RemainingMicro);
        Assert.Equal(receipt.Hash, host.StateHash);
        Assert.NotEqual(initial, receipt.Hash);
        var publicForViewer =
            FoundationViewerTemporalEconomicCloseProjector.Read(
                receipt, host.Snapshot, worker.Owner);
        var expected = receipt.TemporalEconomicSettlement!.Credits.Single(
            credit => credit.Civilization == worker.Owner);
        Assert.Equal(expected.CashCreditScaled, publicForViewer.TotalCashCreditScaled);
        Assert.Equal(expected.SellerNetScaled, publicForViewer.SellerNetScaled);
        Assert.Equal(expected.SellerTaxScaled, publicForViewer.TaxReceiptsScaled);
        Assert.Equal(expected.OwnerTollIncomeScaled,
            publicForViewer.OwnerTollIncomeScaled);
        Assert.Equal(host.StateHash, publicForViewer.CommittedWorldHash);
        Assert.Equal(publicForViewer,
            host.GetLastClosedTemporalEconomics(worker.Owner));
        Assert.Throws<InvalidOperationException>(() =>
            FoundationViewerTemporalEconomicCloseProjector.Read(
                receipt, snapshotBefore, worker.Owner));
        Assert.Throws<InvalidOperationException>(() =>
            host.GetLastClosedTemporalEconomics(aiCivilization));
        var outsider = new CivilizationId(uint.MaxValue);
        Assert.Throws<InvalidOperationException>(() =>
            FoundationViewerTemporalEconomicCloseProjector.Read(
                receipt, host.Snapshot, outsider));

    }

    [Fact]
    public void AtomicJournalReplaysLocalOccupationAndTravelInTheSameTurn()
    {
        var (world, traveler, destination, _, incidence, fine) = Fixture();
        // This fixture uses the generated-world binding, not the promoted
        // fine-first world binding. Both the local and travel events must be
        // validated by the same matching canonical executor.
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: 3);
        var movement = new PhysicalTacticalWorkerMoveEventExecutor(
            demo.Session.GeneratedWorld, incidence);
        var localWorker = world.Workers.Workers.Single(w =>
            w.Owner == traveler.Owner &&
            w.Occupation == PhysicalWorkerOccupation.Forestry);
        Assert.NotEqual(traveler.Id, localWorker.Id);
        var funding = CivilizationTreasuryRuntimeState.CreateOpening(
            world.Civilizations.Civilizations.Select(c => (c, 0UL)));
        var beginning = FoundationPersistedEdgeTravelTransitions.DeployEmpty(
            world.DeployInitialTreasury(funding));
        var turn = new TurnNumber(1UL);
        var context = new SimulationContext(turn, new SimulationSeed(712UL));
        var location = localWorker.TacticalTileId!.Value;
        var local = new PhysicalTacticalWorkerMovedEvent(
            new EventId(new CommandId(turn, 1UL), 1UL),
            localWorker.Owner, localWorker.Id, location, location, null,
            movement.PresentationRegion(location, localWorker.CellId),
            PhysicalWorkerActivity.Producing,
            PhysicalWorkerOccupation.Agriculture);
        var afterLocal = movement.Execute(beginning, local, context);
        var travelResult = new FoundationEdgeTravelTurnPhase(movement,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL)).Resolve(
            new TurnResolutionInput(afterLocal, new ISimulationCommand[]
            {
                new FoundationEdgeTravelTurnCommand(
                    new CommandId(turn, 2UL), traveler.Owner, traveler.Id,
                    destination, isStart: true)
            }, context), afterLocal);
        var travel = Assert.IsType<FoundationEdgeTravelTurnEvent>(
            Assert.Single(travelResult.Events));
        var policy = Policy(beginning.Civilizations.Civilizations);
        var receipt = FoundationTemporalEconomicJournalGate.CloseAndReplayWithInvestments(
            beginning, new ISimulationEvent[] { local, travel }, movement,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), incidence,
            policy, context, investmentExecutor: null, signedFine: fine);
        Assert.True(receipt.ReplayMatched);
        Assert.Equal(3, receipt.Journal.Entries.Count);
        Assert.Equal(1UL, receipt.Next.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.Equal(PhysicalWorkerOccupation.Agriculture,
            receipt.Next.Workers.Workers.Single(w => w.Id == localWorker.Id).Occupation);
        Assert.Equal(400_000UL, receipt.Next.EdgeTravels.Pending.Single()
            .RemainingMicro);
        Assert.Equal(receipt.Hash,
            new CanonicalWorldStateHasher().Compute(
                FoundationTemporalEconomicJournalGate.ReplayJournal(
                    beginning, receipt.Journal, movement,
                    new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
                    incidence, policy, context, fine)));
        Assert.Throws<InvalidOperationException>(() =>
            FoundationTemporalEconomicJournalGate.CloseAndReplayWithInvestments(
                beginning, new ISimulationEvent[] { travel, local }, movement,
                new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), incidence,
                policy, context, investmentExecutor: null, signedFine: fine));
    }

    [Fact]
    public void R219A2PresenceSharesConserveAndResolveTiesByWorker()
    {
        var a = new PhysicalWorkerId(1UL);
        var b = new PhysicalWorkerId(2UL);
        var c = new PhysicalWorkerId(3UL);
        var shares = FoundationSettledFoodIntake.Split(101UL,
            new[] { (c, 400_000UL), (b, 600_000UL), (a, 1_000_000UL) });
        Assert.Equal(new[] { (a, 51UL), (b, 30UL), (c, 20UL) }, shares);
        Assert.Equal(FoundationSettledFoodIntake.Split(101UL,
            new[] { (a, 1_000_000UL), (b, 600_000UL), (c, 400_000UL) }), shares);
        Assert.Equal(new[] { (a, 1UL), (b, 0UL) },
            FoundationSettledFoodIntake.Split(1UL, new[] { (b, 1UL), (a, 1UL) }));
        Assert.Throws<ArgumentException>(() => FoundationSettledFoodIntake.Split(1UL,
            new[] { (a, 0UL) }));
    }

    [Fact]
    public void R219A2NutritionScalarRequiresExplicitSufficiencyAndSixFoods()
    {
        var worker = new PhysicalWorkerId(1UL);
        var items = Enumerable.Range(1, 6).Select(i => new CommodityId((uint)i)).ToArray();
        var conversions = items.ToDictionary(c => c, _ => 0.000001);
        var mono = items.Select((c, i) => new FoundationWorkerFoodIntake(worker, c, i == 0 ? 6_000_000UL : 0UL)).ToArray();
        var mixed = items.Select(c => new FoundationWorkerFoodIntake(worker, c, 1_000_000UL)).ToArray();
        var p = new CanonicalNutritionCandidateParameters(0.5, 2.8);
        var m = FoundationSettledFoodIntake.Evaluate(worker, mono, conversions, p);
        var v = FoundationSettledFoodIntake.Evaluate(worker, mixed, conversions, p, f => f / (1 + f));
        Assert.Equal(m.FoodPerPerson, v.FoodPerPerson);
        Assert.Equal(1.0, m.CandidateVarietyFactor);
        Assert.True(v.CandidateVarietyFactor > m.CandidateVarietyFactor);
        Assert.Null(m.CandidateQuality);
        Assert.True(v.CandidateQuality > 0);
        Assert.Throws<ArgumentException>(() => FoundationSettledFoodIntake.Evaluate(worker, mixed.Skip(1).ToArray(), conversions, p));
    }


    [Fact]
    public void R240N41ZeroNutritionCannotSelfRestartButRealImportedFoodRestoresWork()
    {
        var (world, donor, destination, _, incidence, fine) = Fixture();
        var recipient = world.Workers.Workers.First(w => w.Owner != donor.Owner);
        var foods = Enumerable.Range(3, 6).Select(i => new CommodityId((uint)i)).ToArray();
        var grain = foods[0];
        var source = donor.TacticalTileId!.Value;
        var coarse = incidence.TileIncidences[checked((int)destination.FineStrategicCellId.Value - 1)]
            .IncidentCoarseCellIds[0];
        var people = new[]
        {
            new PhysicalWorkerRuntimeRecord(donor.Id, donor.Owner, donor.CellId, grain,
                1_000_000UL, PhysicalWorkerActivity.Producing, 1_000_000U, source, PhysicalWorkerOccupation.Agriculture),
            new PhysicalWorkerRuntimeRecord(recipient.Id, recipient.Owner, coarse, grain,
                1_000_000UL, PhysicalWorkerActivity.Producing, 1_000_000U, destination, PhysicalWorkerOccupation.Agriculture)
        };
        var opening = world.WithWorkers(new PhysicalWorkerRuntimeState(people, true, true));
        var demand = new FoundationActivityCommodityDemandPolicy(foods,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(p => foods.Select(c =>
                new FoundationActivityCommodityDemandCoefficient(p, c, 1_000_000UL))));
        var cargo = new FoundationCommodityCargoConversionPolicy("nutrition-recovery-fixture",
            foods.Select(c => new FoundationCommodityCargoConversion(c, 1_000_000UL)));
        var edge = Assert.Single(incidence.FineTopology.Edges, e =>
            e.IncidentCellIds.Contains(source.FineStrategicCellId) &&
            e.IncidentCellIds.Contains(destination.FineStrategicCellId));
        var road = new FoundationPhysicalRoutingEdgeCost(
            new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, edge.Id),
            FoundationInfrastructureOwnershipKind.NoInfrastructure, null, 1UL, 0UL);
        var slices = people.Select(w => new FoundationWorkerTemporalNodeSlice(
            w.Id, w.TacticalTileId!.Value, 1_000_000U, 1_000_000U,
            PhysicalWorkerActivity.Producing, PhysicalWorkerOccupation.Agriculture)).ToArray();
        var presence = FoundationPhysicalPresenceDemographicProjector.Project(opening, slices, demand);
        FoundationRootNutritionFixedReading Read(PhysicalWorkerId id, FoundationWorkerFoodIntake[] rows)
            => FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,
                rows.Where(r => r.Worker == id).Select(r => new FoundationRootNutritionInput(
                    r.Commodity, r.ConsumedMicro, 1_000_000UL)), 11UL, 25UL);

        (FoundationWorkerFoodIntake[] Intake, FoundationPhysicalGlobalMarginalCoordinationPlan Market)
            Close(BigInteger donorH, BigInteger recipientH, bool connected)
        {
            var output = people.Select((w, i) => new FoundationTemporalPhysicalProduction(
                w.Id, w.Owner, w.TacticalTileId!.Value, grain, 1_000_000U,
                checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(
                    1_000_000UL, 1_000_000UL, i == 0 ? donorH : recipientH)),
                PhysicalWorkerOccupation.Agriculture)).ToArray();
            var calendar = new FoundationTemporalEconomicTurnInputs(presence, slices, output);
            var market = FoundationTemporalNativeMarginalMarketPlanner.CoordinateVerified(
                opening, incidence, calendar, demand, cargo, 64, fine, null,
                connected ? new[] { road } : Array.Empty<FoundationPhysicalRoutingEdgeCost>(),
                useProgressiveDistribution: true);
            Assert.Equal(calendar.TotalProductionMicro, market.AllocationAudit.TotalAllocatedGoodsMicro);
            return (FoundationSettledFoodIntake.Attribute(opening, calendar, market, foods), market);
        }

        // Explicit zero prior observation, not a missing/newborn reading.
        var isolated = Close(1_000_000, BigInteger.Zero, false);
        Assert.Equal(12, isolated.Intake.Length);
        Assert.All(isolated.Intake.Where(r => r.Worker == recipient.Id), r => Assert.Equal(0UL, r.ConsumedMicro));
        var zero = Read(recipient.Id, isolated.Intake);
        Assert.True(zero.EfficiencyMicro.IsZero);
        var stillIsolated = Close(Read(donor.Id, isolated.Intake).EfficiencyMicro, zero.EfficiencyMicro, false);
        Assert.True(Read(recipient.Id, stillIsolated.Intake).EfficiencyMicro.IsZero);

        // Same workers, same technical capacity, real available route. Food
        // comes from the donor's production, not from an invented grant.
        var connected = Close(Read(donor.Id, stillIsolated.Intake).EfficiencyMicro,
            Read(recipient.Id, stillIsolated.Intake).EfficiencyMicro, true);
        var imports = connected.Market.Candidates.Where(r =>
            r.Buyer == recipient.Owner && r.BuyerTile == destination && r.SourceTile == source).ToArray();
        Assert.NotEmpty(imports);
        Assert.Equal(imports.Aggregate(0UL, (sum, r) => checked(sum + r.GoodsMicro)),
            connected.Intake.Where(r => r.Worker == recipient.Id).Aggregate(0UL, (sum, r) => checked(sum + r.ConsumedMicro)));
        var recovered = Read(recipient.Id, connected.Intake);
        Assert.True(recovered.EfficiencyMicro > BigInteger.Zero);
        var restarted = Close(Read(donor.Id, connected.Intake).EfficiencyMicro, recovered.EfficiencyMicro, false);
        Assert.Contains(restarted.Market.Candidates, r => r.Seller == recipient.Owner && r.GoodsMicro > 0UL);
        Assert.True(Read(recipient.Id, restarted.Intake).EfficiencyMicro > BigInteger.Zero);

        // Positive demand alone cannot conjure food when global supply is zero.
        var empty = Close(BigInteger.Zero, BigInteger.Zero, true);
        Assert.Empty(empty.Market.Candidates);
        Assert.All(empty.Intake, r => Assert.Equal(0UL, r.ConsumedMicro));
        Assert.True(Read(recipient.Id, empty.Intake).EfficiencyMicro.IsZero);
    }

    [Fact]
    public void R240N51CanonicalScarcityShockAndRestartAttemptReplayWithoutArtificialFood()
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: 3);
        var world = demo.Session.GeneratedWorld;
        var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, world, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders()
            .DeployInitialProductiveInfrastructure(FoundationTechnicalProductionCatalog.ProductiveReferences());
        var minerals = new FoundationMineralProductionPolicy(world, incidence, fine, opening.WorldBinding!, 1_000_000UL);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c + 2U));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(new CommodityId(1U), new CommodityId(2U), 1_000_000UL, 1_000_000UL));
        var items = Enumerable.Range(1, 20).Select(i => new CommodityId((uint)i)).ToArray();
        var demand = FoundationIndependentCommodityDemand.CreatePrimitive(items);
        var market = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r240n51", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true);
        // Two distinct actual land sites with positive food and stone quotes.
        // One civilization per site; the fixed census is intentional.
        var sites = (from id in incidence.FineTopology.Edges.SelectMany(e => e.IncidentCellIds).Distinct()
            where fine.CanTraverseOnFoot((int)id.Value - 1) &&
                fine.SurfaceAtIndex((int)id.Value - 1) == FoundationFineSurfaceKind.Land
            let node = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, id)
            where agriculture.LimitStoneByRelief(node, 1_000_000UL) > 0UL
            let crop = crops.Keys.OrderBy(c => (byte)c).FirstOrDefault(c =>
                agriculture.Resolve(node, c).WholeTurnOutput > 0UL)
            where crops.ContainsKey(crop) && agriculture.Resolve(node, crop).WholeTurnOutput > 0UL
            orderby id.Value
            select (Node: node, Crop: crop)).Take(opening.Civilizations.Civilizations.Count).ToArray();
        Assert.Equal(opening.Civilizations.Civilizations.Count, sites.Length);
        var byOwner = opening.Civilizations.Civilizations.OrderBy(c => c.Value)
            .Select((c, i) => (c, Site: sites[i])).ToDictionary(x => x.c, x => x.Site);
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
        {
            var node = byOwner[w.Owner].Node;
            var region = incidence.TileIncidences[(int)node.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
            return w.WithTacticalAssignment(node, region, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned);
        }), true, true)).DeployInitialHumanEfficiency(1_000_000UL, 11UL, 25UL, appliesToProduction: true);
        var phase = new FoundationTemporalCollectiveTurnPhase(world, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), market, fine, signature,
            persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
            enableExperimentalAutomaticBase: true, enableLocalPriceAllocation: true,
            enableDefaultAutomaticBase: true, enableExclusiveNodeLabor: true, minerals: minerals);
        var hasher = new CanonicalWorldStateHasher();
        var openingHash = hasher.Compute(opening);

        (WorldState Next, FoundationTemporalSalesSettledEvent Sale) Close(
            WorldState state, ulong cycle, bool stone)
        {
            var context = new SimulationContext(new TurnNumber(cycle), new SimulationSeed(712UL));
            var commands = state.Workers.Workers.OrderBy(w => w.Id.Value).Select((w, i) =>
                (ISimulationCommand)new FoundationPersistentOrderEditCommand(new CommandId(context.Turn, (ulong)i + 1UL),
                    new FoundationPersistentOrderEdit(w.Owner, w.Id, FoundationPersistentOrderEditKind.SetBaseActivity,
                        BaseActivity: stone
                            ? new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining)
                            : new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Agriculture,
                                (byte)byOwner[w.Owner].Crop)))).ToArray();
            var before = hasher.Compute(state);
            var result = phase.Resolve(new TurnResolutionInput(state, commands, context), state);
            var next = result.ResultingWorldState;
            var sale = Assert.Single(result.Events.OfType<FoundationTemporalSalesSettledEvent>());
            var timeline = Assert.Single(result.Events.OfType<FoundationPersistentWorkerTurnEvent>());
            Assert.Equal(cycle, sale.EconomicCycleOrdinal);
            Assert.Equal(cycle, next.Treasury.LastSettledEconomicCycleOrdinal);
            Assert.Equal(cycle, next.HumanEfficiency!.SourceCycle);
            Assert.True(next.HumanEfficiency.AppliesToProduction);
            Assert.Equal(state.Workers.Workers.Count, next.Workers.Workers.Count);
            Assert.Equal(next.Workers.Workers.Count, next.HumanEfficiency.Records.Count);
            Assert.All(timeline.Slices.GroupBy(s => s.Worker), g =>
                Assert.Equal(1_000_000L, g.Sum(s => (long)s.DurationMicro)));
            Assert.Equal(sale.GrossSalesScaled, sale.TotalCivilizationCreditsScaled + sale.PhysicalFreightScaled);
            Assert.Equal(hasher.Compute(next),
                hasher.Compute(phase.ReplayPersistentJournal(state, result.EventLog, context)));
            Assert.Equal(before, hasher.Compute(state));
            var food = sale.FoodIntake ?? throw new InvalidOperationException("Missing food evidence.");
            Assert.Equal(next.Workers.Workers.Count * 6, food.Count);
            foreach (var row in next.HumanEfficiency.Records)
            {
                var expected = FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,
                    food.Where(f => f.Worker == row.Worker).Select(f =>
                        new FoundationRootNutritionInput(f.Commodity, f.ConsumedMicro, 1_000_000UL)), 11UL, 25UL);
                Assert.Equal(expected.EfficiencyMicro, row.EfficiencyMicro);
            }
            Console.WriteLine($"GA_NEXT_R240N51_CLOSE cycle={cycle} stone={stone} goods={sale.ProducedGoodsMicro} food={food.Aggregate(BigInteger.Zero, (sum, f) => sum + f.ConsumedMicro)} zero_h={next.HumanEfficiency.Records.Count(r => r.EfficiencyMicro.IsZero)} replay=true");
            return (next, sale);
        }

        var baseline = Close(opening, 1UL, false);
        Assert.True(baseline.Sale.ProducedGoodsMicro > 0UL);
        Assert.All(baseline.Next.HumanEfficiency!.Records, r => Assert.True(r.EfficiencyMicro.Sign > 0));

        // Same opening and seed: no exogenous loss of H or food, just a real
        // change of all labor to a nonfood activity for one turn.
        var control = Close(baseline.Next, 2UL, false);
        var shock = Close(baseline.Next, 2UL, true);
        Assert.True(control.Sale.ProducedGoodsMicro > 0UL);
        Assert.All(control.Next.HumanEfficiency!.Records, r => Assert.True(r.EfficiencyMicro.Sign > 0));
        Assert.True(shock.Sale.ProducedGoodsMicro > 0UL);
        Assert.All(shock.Sale.FoodIntake!, f => Assert.Equal(0UL, f.ConsumedMicro));
        Assert.All(shock.Next.HumanEfficiency!.Records, r => Assert.True(r.EfficiencyMicro.IsZero));

        for (ulong cycle = 3UL; cycle <= 5UL; cycle++)
        {
            control = Close(control.Next, cycle, false);
            shock = Close(shock.Next, cycle, false);
            Assert.True(control.Sale.ProducedGoodsMicro > 0UL);
            Assert.All(control.Next.HumanEfficiency!.Records, r => Assert.True(r.EfficiencyMicro.Sign > 0));
            Assert.Equal(0UL, shock.Sale.ProducedGoodsMicro);
            Assert.All(shock.Sale.FoodIntake!, f => Assert.Equal(0UL, f.ConsumedMicro));
            Assert.All(shock.Next.HumanEfficiency!.Records, r => Assert.True(r.EfficiencyMicro.IsZero));
        }
        Assert.Equal(openingHash, hasher.Compute(opening));
    }

    [Fact]
    public void R240N52SurvivingRegionalFoodDonorSupportsCanonicalRestart()
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: 3);
        var world = demo.Session.GeneratedWorld;
        var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine);
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(legacy.Transport, world, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders()
            .DeployInitialProductiveInfrastructure(FoundationTechnicalProductionCatalog.ProductiveReferences());
        var minerals = new FoundationMineralProductionPolicy(world, incidence, fine, opening.WorldBinding!, 1_000_000UL);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c + 2U));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(new CommodityId(1U), new CommodityId(2U), 1_000_000UL, 1_000_000UL));
        var items = Enumerable.Range(1, 20).Select(i => new CommodityId((uint)i)).ToArray();
        var demand = FoundationIndependentCommodityDemand.CreatePrimitive(items);
        var market = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r240n52", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true);
        // Choose actual neighboring viable land sites, not a fabricated route.
        // Use the existing low-cost natural transport fixture; no midgame
        // transport or nutrition state is edited.
        var eligible = (from id in incidence.FineTopology.Edges.SelectMany(e => e.IncidentCellIds).Distinct()
            where fine.CanTraverseOnFoot((int)id.Value - 1) &&
                fine.SurfaceAtIndex((int)id.Value - 1) == FoundationFineSurfaceKind.Land
            let node = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, id)
            where agriculture.LimitStoneByRelief(node, 1_000_000UL) > 0UL
            let crop = crops.Keys.OrderByDescending(c => agriculture.Resolve(node, c).WholeTurnOutput)
                .ThenBy(c => (byte)c).First()
            let quote = agriculture.Resolve(node, crop).WholeTurnOutput
            where quote > 0UL
            select (Id: id, Node: node, Crop: crop, Quote: quote)).ToDictionary(x => x.Id);
        var pair = (from edge in incidence.FineTopology.Edges
            from id in edge.IncidentCellIds
            let other = edge.IncidentCellIds.Single(x => x != id)
            where eligible.ContainsKey(id) && eligible.ContainsKey(other) &&
                fine.CrossingAtIndices((int)id.Value - 1, (int)other.Value - 1) ==
                    FoundationFineTransportCrossingKind.Ground
            orderby eligible[id].Quote descending, id.Value, other.Value
            select (Donor: eligible[id], Recipient: eligible[other])).First();
        var owners = opening.Civilizations.Civilizations.OrderBy(c => c.Value).ToArray();
        Assert.Equal(2, owners.Length);
        var donor = owners[0];
        var recipient = owners[1];
        var byOwner = new[] { (Owner: donor, Site: pair.Donor), (Owner: recipient, Site: pair.Recipient) }
            .ToDictionary(x => x.Owner, x => x.Site);
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
        {
            var node = byOwner[w.Owner].Node;
            var region = incidence.TileIncidences[(int)node.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
            return w.WithTacticalAssignment(node, region, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned);
        }), true, true)).DeployInitialHumanEfficiency(1_000_000UL, 11UL, 25UL, appliesToProduction: true);
        var phase = new FoundationTemporalCollectiveTurnPhase(world, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), market, fine, signature,
            persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
            enableExperimentalAutomaticBase: true, enableLocalPriceAllocation: true,
            enableDefaultAutomaticBase: true, enableExclusiveNodeLabor: true, minerals: minerals);
        var hasher = new CanonicalWorldStateHasher();
        var openingHash = hasher.Compute(opening);

        (WorldState Next, FoundationTemporalSalesSettledEvent Sale) Close(
            WorldState state, ulong cycle, bool stone, bool donorSurvives = false)
        {
            var context = new SimulationContext(new TurnNumber(cycle), new SimulationSeed(712UL));
            var commands = state.Workers.Workers.OrderBy(w => w.Id.Value).Select((w, i) =>
                (ISimulationCommand)new FoundationPersistentOrderEditCommand(new CommandId(context.Turn, (ulong)i + 1UL),
                    new FoundationPersistentOrderEdit(w.Owner, w.Id, FoundationPersistentOrderEditKind.SetBaseActivity,
                        BaseActivity: stone && (!donorSurvives || w.Owner == recipient)
                            ? new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining)
                            : new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Agriculture,
                                (byte)byOwner[w.Owner].Crop)))).ToArray();
            var before = hasher.Compute(state);
            var result = phase.Resolve(new TurnResolutionInput(state, commands, context), state);
            var next = result.ResultingWorldState;
            var sale = Assert.Single(result.Events.OfType<FoundationTemporalSalesSettledEvent>());
            var timeline = Assert.Single(result.Events.OfType<FoundationPersistentWorkerTurnEvent>());
            Assert.Equal(cycle, sale.EconomicCycleOrdinal);
            Assert.Equal(cycle, next.Treasury.LastSettledEconomicCycleOrdinal);
            Assert.Equal(cycle, next.HumanEfficiency!.SourceCycle);
            Assert.True(next.HumanEfficiency.AppliesToProduction);
            Assert.Equal(state.Workers.Workers.Count, next.Workers.Workers.Count);
            Assert.Equal(next.Workers.Workers.Count, next.HumanEfficiency.Records.Count);
            Assert.All(timeline.Slices.GroupBy(s => s.Worker), g =>
                Assert.Equal(1_000_000L, g.Sum(s => (long)s.DurationMicro)));
            Assert.Equal(sale.GrossSalesScaled, sale.TotalCivilizationCreditsScaled + sale.PhysicalFreightScaled);
            Assert.Equal(hasher.Compute(next),
                hasher.Compute(phase.ReplayPersistentJournal(state, result.EventLog, context)));
            Assert.Equal(before, hasher.Compute(state));
            var food = sale.FoodIntake ?? throw new InvalidOperationException("Missing food evidence.");
            Assert.Equal(next.Workers.Workers.Count * 6, food.Count);
            foreach (var row in next.HumanEfficiency.Records)
            {
                var expected = FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,
                    food.Where(f => f.Worker == row.Worker).Select(f =>
                        new FoundationRootNutritionInput(f.Commodity, f.ConsumedMicro, 1_000_000UL)), 11UL, 25UL);
                Assert.Equal(expected.EfficiencyMicro, row.EfficiencyMicro);
            }
            Console.WriteLine($"GA_NEXT_R240N52_CLOSE cycle={cycle} stone={stone} donor_survives={donorSurvives} goods={sale.ProducedGoodsMicro} food={food.Aggregate(BigInteger.Zero, (sum, f) => sum + f.ConsumedMicro)} zero_h={next.HumanEfficiency.Records.Count(r => r.EfficiencyMicro.IsZero)} replay=true");
            return (next, sale);
        }

        var baseline = Close(opening, 1UL, false);
        Assert.True(baseline.Sale.ProducedGoodsMicro > 0UL);
        Assert.All(baseline.Next.HumanEfficiency!.Records, r => Assert.True(r.EfficiencyMicro.Sign > 0));

        // Matched global shutdown and regional shutdown, plus unchanged control.
        // The recipient has no food production in close 2 in both shocks.
        var control = Close(baseline.Next, 2UL, false);
        var global = Close(baseline.Next, 2UL, true);
        var regional = Close(baseline.Next, 2UL, true, donorSurvives: true);
        Assert.All(global.Next.HumanEfficiency!.Records, r => Assert.True(r.EfficiencyMicro.IsZero));
        Assert.All(control.Next.HumanEfficiency!.Records, r => Assert.True(r.EfficiencyMicro.Sign > 0));
        var evidence = regional.Sale.AuditedLocalEconomics ??
            throw new InvalidOperationException("Missing regional market evidence.");
        var localFood = evidence.Read(recipient, pair.Recipient.Node)!
            .Where(r => r.Commodity.Value is >= 3U and <= 8U).ToArray();
        var donorFood = evidence.Read(donor, pair.Donor.Node)!
            .Where(r => r.Commodity.Value is >= 3U and <= 8U).ToArray();
        Assert.Equal(6, localFood.Length);
        Assert.Equal(6, donorFood.Length);
        Assert.All(localFood, r => Assert.Equal(0UL, r.ProducedMicro));
        Assert.Contains(donorFood, r => r.ProducedMicro > 0UL);
        BigInteger imports = localFood.Aggregate(BigInteger.Zero, (sum, r) => sum + r.ImportedMicro);
        Assert.True(imports > 0);
        Assert.Equal(imports, donorFood.Aggregate(BigInteger.Zero, (sum, r) => sum + r.ExportedMicro));
        var ids = baseline.Next.Workers.Workers.Where(w => w.Owner == recipient).Select(w => w.Id).ToHashSet();
        var recipientFood = regional.Sale.FoodIntake!.Where(r => ids.Contains(r.Worker))
            .Aggregate(BigInteger.Zero, (sum, r) => sum + r.ConsumedMicro);
        Assert.Equal(imports, recipientFood);
        Assert.NotEmpty(regional.Sale.AuditedParticipantEdges![recipient]);
        Assert.All(regional.Next.HumanEfficiency!.Records, r => Assert.True(r.EfficiencyMicro.Sign > 0));
        Console.WriteLine($"GA_NEXT_R240N52_IMPORT cycle=2 donor={donor.Value} recipient={recipient.Value} imports_micro={imports} recipient_food_micro={recipientFood} zero_h={regional.Next.HumanEfficiency.Records.Count(r => r.Owner == recipient && r.EfficiencyMicro.IsZero)} replay=true");

        // Explicit return to farming. No special rescue, grants or bootstrap.
        for (ulong cycle = 3UL; cycle <= 5UL; cycle++)
        {
            control = Close(control.Next, cycle, false);
            global = Close(global.Next, cycle, false);
            regional = Close(regional.Next, cycle, false);
            Assert.True(control.Sale.ProducedGoodsMicro > 0UL);
            Assert.Equal(0UL, global.Sale.ProducedGoodsMicro);
            Assert.All(global.Next.HumanEfficiency!.Records, r => Assert.True(r.EfficiencyMicro.IsZero));
            Assert.All(regional.Next.HumanEfficiency!.Records, r => Assert.True(r.EfficiencyMicro.Sign > 0));
            var rows = regional.Sale.AuditedLocalEconomics!.Read(recipient, pair.Recipient.Node)!;
            BigInteger output = rows.Where(r => r.Commodity.Value is >= 3U and <= 8U)
                .Aggregate(BigInteger.Zero, (sum, r) => sum + r.ProducedMicro);
            Assert.True(output > 0);
            Console.WriteLine($"GA_NEXT_R240N52_RESTART cycle={cycle} recipient_food_output_micro={output} replay=true");
        }
        Assert.Equal(openingHash, hasher.Compute(opening));
    }

    [Fact]
    public void R240N53ProgressiveAgriculturalLaborShockAndRestorationReplay() =>
        AuditProgressiveAgriculturalLaborShock(0UL);

    [Theory]
    [InlineData(1UL)]
    [InlineData(10UL)]
    [InlineData(100UL)]
    public void R240N54FreightSensitivityOfProgressiveScarcity(ulong freightFactor) =>
        AuditProgressiveAgriculturalLaborShock(freightFactor);

    [Fact]
    public void R240N55FundedLogisticsCanRescueZeroEfficiencyRegion() =>
        AuditProgressiveAgriculturalLaborShock(10UL, logisticRescue: true);

    [Fact]
    public void R240N56EarnedBudgetAndNormalConstructionRescueAudit() =>
        AuditProgressiveAgriculturalLaborShock(10UL, budgetedRescue: true);

    [Theory]
    [InlineData(1UL)]
    [InlineData(10UL)]
    public void R240N61MarginalAutomaticAllocationAfterScarcity(ulong freightFactor) =>
        AuditProgressiveAgriculturalLaborShock(freightFactor, automaticRecovery: true);

    [Fact]
    public void R240N62DemographicBootstrapAfterRegionalCollapse() =>
        AuditProgressiveAgriculturalLaborShock(10UL, demographicRecovery: true);

    [Fact]
    public void R240N63NewbornInheritsSettledOriginEfficiencyAfterScarcity() =>
        AuditProgressiveAgriculturalLaborShock(10UL, demographicRecovery: true, inheritedRecovery: true);

    [Fact]
    public void R240N64FractionalOriginInheritanceAndOwnDietReplacement() =>
        AuditProgressiveAgriculturalLaborShock(1UL, inheritedRecovery: true, fractionalInheritance: true);

    [Theory]
    [InlineData(1UL, 500_000UL)]
    [InlineData(1UL, 1_000_000UL)]
    [InlineData(10UL, 500_000UL)]
    [InlineData(10UL, 1_000_000UL)]
    public void R241AEqualEarnedBudgetRoadVersusAgriculture(ulong freightFactor, ulong workRate) =>
        AuditProgressiveAgriculturalLaborShock(freightFactor, inheritedRecovery: true,
            calibrationWorkRate: workRate);

    // One technical axis at a time around the R241A reference; same
    // actual earned funding and construction effort in every matched arm.
    [Theory]
    [InlineData(1UL, 2_000_000UL, 2_000_000UL)]
    [InlineData(1UL, 1_000_000UL, 2_000_000UL)]
    [InlineData(1UL, 8_000_000UL, 2_000_000UL)]
    [InlineData(1UL, 2_000_000UL, 1_000_000UL)]
    [InlineData(1UL, 2_000_000UL, 8_000_000UL)]
    [InlineData(4UL, 2_000_000UL, 2_000_000UL)]
    [InlineData(4UL, 1_000_000UL, 2_000_000UL)]
    [InlineData(4UL, 8_000_000UL, 2_000_000UL)]
    [InlineData(4UL, 2_000_000UL, 1_000_000UL)]
    [InlineData(4UL, 2_000_000UL, 8_000_000UL)]
    public void R241BCapitalReferenceSensitivity(ulong freightFactor, ulong roadReference, ulong farmReference) =>
        AuditProgressiveAgriculturalLaborShock(freightFactor, inheritedRecovery: true,
            calibrationWorkRate: 1_000_000UL, calibrationFarmReference: farmReference,
            calibrationRoadReference: roadReference);

    [Theory]
    [InlineData(1UL, 1_000_000UL)]
    [InlineData(1UL, 2_000_000UL)]
    [InlineData(1UL, 8_000_000UL)]
    [InlineData(4UL, 1_000_000UL)]
    [InlineData(4UL, 2_000_000UL)]
    [InlineData(4UL, 8_000_000UL)]
    public void R241CConcentrationVersusPhysicalExpansion(ulong freightFactor, ulong farmReference) =>
        AuditProgressiveAgriculturalLaborShock(freightFactor, inheritedRecovery: true,
            calibrationWorkRate: 1_000_000UL, calibrationFarmReference: farmReference,
            calibrationRoadReference: 2_000_000UL, expansionCalibration: true);

    [Theory]
    [InlineData(1UL, 1)]
    [InlineData(1UL, 2)]
    [InlineData(1UL, 3)]
    [InlineData(2UL, 1)]
    [InlineData(2UL, 2)]
    [InlineData(2UL, 3)]
    [InlineData(4UL, 1)]
    [InlineData(4UL, 2)]
    [InlineData(4UL, 3)]
    [InlineData(10UL, 1)]
    [InlineData(10UL, 2)]
    [InlineData(10UL, 3)]
    public void R241DTradeOnsetAcrossGroundDistances(ulong freightFactor, int groundHops) =>
        AuditProgressiveAgriculturalLaborShock(freightFactor, inheritedRecovery: true,
            calibrationWorkRate: 1_000_000UL, tradeGroundHops: groundHops);

    [Theory]
    [InlineData(1UL, 1_000_000UL)]
    [InlineData(1UL, 2_000_000UL)]
    [InlineData(1UL, 8_000_000UL)]
    [InlineData(2UL, 1_000_000UL)]
    [InlineData(2UL, 2_000_000UL)]
    [InlineData(2UL, 8_000_000UL)]
    [InlineData(4UL, 1_000_000UL)]
    [InlineData(4UL, 2_000_000UL)]
    [InlineData(4UL, 8_000_000UL)]
    public void R241EGeographicOpportunityVersusConcentration(ulong freightFactor, ulong farmReference) =>
        AuditProgressiveAgriculturalLaborShock(freightFactor, inheritedRecovery: true,
            calibrationWorkRate: 1_000_000UL, calibrationFarmReference: farmReference,
            calibrationRoadReference: 2_000_000UL, expansionCalibration: true, geographicOpportunity: true);

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    [InlineData(4UL)]
    public void R241FMineralAccessVersusAutomaticAllocation(ulong freightFactor) =>
        AuditProgressiveAgriculturalLaborShock(freightFactor, inheritedRecovery: true,
            calibrationWorkRate: 1_000_000UL, mineralAccessCalibration: true);

    [Theory]
    [InlineData(1UL, 1)]
    [InlineData(1UL, 3)]
    [InlineData(2UL, 1)]
    [InlineData(2UL, 3)]
    [InlineData(4UL, 1)]
    [InlineData(4UL, 3)]
    public void R241GSingletonAutomaticDemographicCalibration(ulong freightFactor, int groundHops) =>
        AuditProgressiveAgriculturalLaborShock(freightFactor, inheritedRecovery: true,
            calibrationWorkRate: 1_000_000UL, tradeGroundHops: groundHops, singletonGrowthCalibration: true);

    [Theory]
    [InlineData(1UL, false)]
    [InlineData(1UL, true)]
    [InlineData(2UL, false)]
    [InlineData(2UL, true)]
    [InlineData(4UL, false)]
    [InlineData(4UL, true)]
    public void R241HGrowingPopulationStrategicTradeoffs(ulong freightFactor, bool geographicOpportunity) =>
        AuditProgressiveAgriculturalLaborShock(freightFactor, inheritedRecovery: true,
            calibrationWorkRate: 1_000_000UL, tradeGroundHops: 1, geographicOpportunity: geographicOpportunity,
            singletonGrowthCalibration: true, growingStrategyCalibration: true);

    [Theory]
    [InlineData(1UL, false, 1)]
    [InlineData(1UL, false, 2)]
    [InlineData(1UL, true, 1)]
    [InlineData(1UL, true, 2)]
    [InlineData(2UL, false, 1)]
    [InlineData(2UL, false, 2)]
    [InlineData(2UL, true, 1)]
    [InlineData(2UL, true, 2)]
    [InlineData(4UL, false, 1)]
    [InlineData(4UL, false, 2)]
    [InlineData(4UL, true, 1)]
    [InlineData(4UL, true, 2)]
    public void R241IAutonomousEconomicStrategyOnGrowingSingletonStarts(ulong freightFactor, bool geographicOpportunity, int autonomousMode) =>
        AuditProgressiveAgriculturalLaborShock(freightFactor, inheritedRecovery: true,
            calibrationWorkRate: 1_000_000UL, tradeGroundHops: 1, geographicOpportunity: geographicOpportunity,
            singletonGrowthCalibration: true, autonomousCalibration: autonomousMode);

    [Theory]
    [InlineData(1UL, false, 3)]
    [InlineData(1UL, false, 4)]
    [InlineData(1UL, true, 3)]
    [InlineData(1UL, true, 4)]
    [InlineData(2UL, false, 3)]
    [InlineData(2UL, false, 4)]
    [InlineData(2UL, true, 3)]
    [InlineData(2UL, true, 4)]
    [InlineData(4UL, false, 3)]
    [InlineData(4UL, false, 4)]
    [InlineData(4UL, true, 3)]
    [InlineData(4UL, true, 4)]
    public void R241JAsymmetricEconomicStrategyOnGrowingSingletonStarts(ulong freightFactor, bool geographicOpportunity, int autonomousMode) =>
        AuditProgressiveAgriculturalLaborShock(freightFactor, inheritedRecovery: true,
            calibrationWorkRate: 1_000_000UL, tradeGroundHops: 1, geographicOpportunity: geographicOpportunity,
            singletonGrowthCalibration: true, autonomousCalibration: autonomousMode);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void R241QIntegratedEconomicStrategyExecutesAuthorizedChoice(bool geographicOpportunity) =>
        AuditProgressiveAgriculturalLaborShock(2UL, inheritedRecovery: true,
            calibrationWorkRate: 1_000_000UL, tradeGroundHops: 1, geographicOpportunity: geographicOpportunity,
            singletonGrowthCalibration: true, autonomousCalibration: 5);

    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    public void R241RProlongedReciprocalEconomicStrategy(int autonomousMode) =>
        AuditProgressiveAgriculturalLaborShock(2UL, inheritedRecovery: true,
            calibrationWorkRate: 1_000_000UL, tradeGroundHops: 1, geographicOpportunity: true,
            singletonGrowthCalibration: true, autonomousCalibration: autonomousMode);

    [Theory]
    [InlineData(8)]
    [InlineData(9)]
    public void R241SReciprocalPaybackPreference(int autonomousMode) =>
        AuditProgressiveAgriculturalLaborShock(2UL, inheritedRecovery: true,
            calibrationWorkRate: 1_000_000UL, tradeGroundHops: 1, geographicOpportunity: true,
            singletonGrowthCalibration: true, autonomousCalibration: autonomousMode);

    private static void AuditProgressiveAgriculturalLaborShock(ulong freightFactor, bool logisticRescue = false,
        bool budgetedRescue = false, bool automaticRecovery = false, bool demographicRecovery = false,
        bool inheritedRecovery = false, bool fractionalInheritance = false, ulong? calibrationWorkRate = null,
        ulong? calibrationFarmReference = null, ulong? calibrationRoadReference = null, bool expansionCalibration = false, int tradeGroundHops = 0, bool geographicOpportunity = false, bool mineralAccessCalibration = false, bool singletonGrowthCalibration = false, bool growingStrategyCalibration = false, int autonomousCalibration = 0)
    {
        var (legacy, _, _, _, incidence, fine) = Fixture();
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: singletonGrowthCalibration ? 1 : 3);
        var world = demo.Session.GeneratedWorld;
        var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine);
        // Factor zero retains the certified R240N.5.3 fixture exactly.
        // The other profiles vary only explicitly seeded natural freight.
        var transport = freightFactor == 0UL ? legacy.Transport :
            FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world, incidence, fine,
                new FoundationNaturalTransportSeedingPolicy(
                    new FoundationNaturalTransportCostBand(checked(250_000UL * freightFactor), 1_000_000UL),
                    new FoundationNaturalTransportCostBand(checked(500_000UL * freightFactor), 500_000UL),
                    new FoundationNaturalTransportCostBand(checked(25_000UL * freightFactor), 100_000UL),
                    10_000UL),
                new FoundationMonetaryConstructionPolicy(
                    calibrationRoadReference ?? 2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL)).Transport;
        var bound = demo.Session.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(transport, world, incidence, fine, signature);
        var beforeProductive = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(
                bound.Civilizations.Civilizations.Select(c => (c, logisticRescue ? 1_000_000_000UL : 5_000_000UL)))))
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders();
        ulong farmReference = calibrationFarmReference ?? FoundationTechnicalProductionCatalog.For(new CommodityId(3U)).ReferenceCapitalMoneyMicro;
        var opening = beforeProductive.DeployInitialProductiveInfrastructure(
            FoundationTechnicalProductionCatalog.ProductiveReferences(farmReference));
        if (calibrationFarmReference.HasValue && farmReference != 2_000_000UL)
        {
            var canonical = new CanonicalWorldStateHasher();
            Assert.NotEqual(canonical.Compute(beforeProductive.DeployInitialProductiveInfrastructure(
                FoundationTechnicalProductionCatalog.ProductiveReferences())), canonical.Compute(opening));
        }
        var minerals = new FoundationMineralProductionPolicy(world, incidence, fine, opening.WorldBinding!, 1_000_000UL);
        var crops = Enum.GetValues<GlobalArena.Foundation.Agriculture.CropId>()
            .ToDictionary(c => c, c => new CommodityId((uint)c + 2U));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, fractionalInheritance ? 200_000UL : 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(new CommodityId(1U), new CommodityId(2U), 1_000_000UL, 1_000_000UL));
        var items = Enumerable.Range(1, 20).Select(i => new CommodityId((uint)i)).ToArray();
        var demand = FoundationIndependentCommodityDemand.CreatePrimitive(items);
        var market = new FoundationAuthoritativeEconomicSettlementPolicy(demand,
            new FoundationCommodityCargoConversionPolicy("r240n53", items.Select(c =>
                new FoundationCommodityCargoConversion(c, 1_000_000UL))),
            opening.Civilizations.Civilizations.Select(c => new FoundationPhysicalEconomicTaxRate(c, 0U)),
            useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true,
            useExperimentalLocalMarginalAllocation: automaticRecovery || demographicRecovery || calibrationWorkRate.HasValue);
        // Choose actual neighboring viable land sites, not a fabricated route.
        // Sites and orders are identical across freight profiles; no midgame
        // transport or nutrition state is edited.
        var eligible = (from id in incidence.FineTopology.Edges.SelectMany(e => e.IncidentCellIds).Distinct()
            where fine.CanTraverseOnFoot((int)id.Value - 1) &&
                fine.SurfaceAtIndex((int)id.Value - 1) == FoundationFineSurfaceKind.Land
            let node = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, id)
            where agriculture.LimitStoneByRelief(node, 1_000_000UL) > 0UL
            let crop = crops.Keys.OrderByDescending(c => agriculture.Resolve(node, c).WholeTurnOutput)
                .ThenBy(c => (byte)c).First()
            let quote = agriculture.Resolve(node, crop).WholeTurnOutput
            where quote > 0UL
            select (Id: id, Node: node, Crop: crop, Quote: quote)).ToDictionary(x => x.Id);
        var pair = (from edge in incidence.FineTopology.Edges
            from id in edge.IncidentCellIds
            let other = edge.IncidentCellIds.Single(x => x != id)
            where eligible.ContainsKey(id) && eligible.ContainsKey(other) &&
                fine.CrossingAtIndices((int)id.Value - 1, (int)other.Value - 1) ==
                    FoundationFineTransportCrossingKind.Ground
            orderby eligible[id].Quote descending, id.Value, other.Value
            select (Donor: eligible[id], Recipient: eligible[other])).First();
        // R241E changes only the signed site selection at genesis. Pick a
        // viable origin with a clearly better vacant neighbor, and a separate
        // viable foreign neighbor, rather than starting at the global best.
        StrategicCellId? opportunityDestination = null;
        if (geographicOpportunity)
        {
            var opportunityLinks = (from edge in incidence.FineTopology.Edges
                from id in edge.IncidentCellIds
                let other = edge.IncidentCellIds.Single(x => x != id)
                where eligible.ContainsKey(id) && eligible.ContainsKey(other) &&
                    fine.CrossingAtIndices((int)id.Value - 1, (int)other.Value - 1) ==
                        FoundationFineTransportCrossingKind.Ground
                select (Origin: id, Neighbor: other)).ToLookup(x => x.Origin, x => x.Neighbor);
            var opportunity = (from originNeighbors in opportunityLinks
                let origin = eligible[originNeighbors.Key]
                where origin.Quote >= 1_000_000UL
                from destinationId in originNeighbors
                let destination = eligible[destinationId]
                where destination.Quote > origin.Quote
                from foreignId in originNeighbors
                where foreignId != destinationId
                let foreignSite = eligible[foreignId]
                orderby ((BigInteger)destination.Quote * 1_000_000UL / origin.Quote) descending,
                    destination.Quote descending, origin.Id.Value, destination.Id.Value,
                    foreignSite.Quote descending, foreignSite.Id.Value
                select (Origin: origin, Destination: destination, Foreign: foreignSite)).First();
            pair = (Donor: opportunity.Origin, Recipient: opportunity.Foreign);
            opportunityDestination = opportunity.Destination.Id;
            Assert.True(opportunity.Destination.Quote > pair.Donor.Quote);
        }
        FoundationMineralId? accessMineral = null;
        if (mineralAccessCalibration)
        {
            // Select signed geological absence at both occupied sites, and
            // a positive primitive quote at a separate viable ground neighbor.
            var accessLinks = (from edge in incidence.FineTopology.Edges
                from id in edge.IncidentCellIds
                let other = edge.IncidentCellIds.Single(x => x != id)
                where eligible.ContainsKey(id) && eligible.ContainsKey(other) &&
                    fine.CrossingAtIndices((int)id.Value - 1, (int)other.Value - 1) ==
                        FoundationFineTransportCrossingKind.Ground
                select (Origin: id, Neighbor: other)).ToLookup(x => x.Origin, x => x.Neighbor);
            var accessSite = (from sourceNeighbors in accessLinks
                let sourceSite = eligible[sourceNeighbors.Key]
                where sourceSite.Quote >= 1_000_000UL
                from depositId in sourceNeighbors
                let depositSite = eligible[depositId]
                where depositSite.Quote >= 1_000_000UL
                from depositQuote in minerals.AvailableAt(depositSite.Node)
                let resource = depositQuote.Mineral
                let primitiveQuote = minerals.ResolvePrimitive(depositSite.Node, resource).WholeTurnOutput
                where primitiveQuote > 0UL && minerals.Resolve(sourceSite.Node, resource).WholeTurnOutputMicro == 0UL
                from counterpartId in sourceNeighbors
                where counterpartId != depositId
                let counterpartSite = eligible[counterpartId]
                where counterpartSite.Quote >= 1_000_000UL &&
                    minerals.Resolve(counterpartSite.Node, resource).WholeTurnOutputMicro == 0UL
                orderby primitiveQuote descending,
                    BigInteger.Abs((BigInteger)depositSite.Quote - sourceSite.Quote),
                    sourceSite.Id.Value, depositSite.Id.Value, counterpartSite.Id.Value, (uint)resource
                select (Source: sourceSite, Deposit: depositSite, Counterpart: counterpartSite, Resource: resource)).First();
            pair = (Donor: accessSite.Source, Recipient: accessSite.Counterpart);
            opportunityDestination = accessSite.Deposit.Id;
            accessMineral = accessSite.Resource;
        }
        var owners = opening.Civilizations.Civilizations.OrderBy(c => c.Value).ToArray();
        Assert.Equal(2, owners.Length);
        var donor = owners[0];
        var recipient = owners[1];
        var crossing = incidence.FineTopology.Edges.Single(e =>
            e.IncidentCellIds.Contains(pair.Donor.Id) && e.IncidentCellIds.Contains(pair.Recipient.Id));
        var rescueEdge = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, crossing.Id);
        var naturalEdge = transport.Edges.Single(e => e.Edge == rescueEdge);
        ulong roadBaseReference = calibrationRoadReference ?? 2_000_000UL;
        if (calibrationRoadReference.HasValue)
        {
            // The band is a base quote, not the final terrain-conditioned K.
            // Independently reconstruct the quadratic surcharge from signed elevations.
            BigInteger delta = (BigInteger)fine.FineElevationRaw[(int)pair.Donor.Id.Value - 1] -
                fine.FineElevationRaw[(int)pair.Recipient.Id.Value - 1];
            BigInteger scale = StrategicScalarField.Denominator;
            ulong surcharge = checked((ulong)(1_000_000UL * delta * delta / (scale * scale)));
            Assert.Equal(checked(roadBaseReference + surcharge), naturalEdge.NaturalConstructionCostMoneyMicro!.Value);
        }
        ulong rescueMoney = logisticRescue
            ? checked(99UL * naturalEdge.NaturalConstructionCostMoneyMicro!.Value) : 0UL;
        ulong constructionRate = calibrationWorkRate ?? (logisticRescue ? 1_000_000_000UL : 1_000_000UL);
        if (logisticRescue)
        {
            Assert.InRange(rescueMoney, 1UL, constructionRate);
            Assert.True(FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(naturalEdge, rescueMoney)
                < FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(naturalEdge));
        }
        var tradeRecipient = pair.Recipient;
        if (tradeGroundHops > 0)
        {
            // Use real signed ground topology. Retain the same donor and
            // choose the closest primitive crop profile to the original
            // adjacent recipient within each exact shortest ground-hop ring.
            var adjacency = new Dictionary<StrategicCellId, List<(StrategicCellId Node, ulong Cost)>>();
            var edgeCosts = transport.Edges.ToDictionary(e => e.Edge);
            foreach (var edge in incidence.FineTopology.Edges)
            {
                var a = edge.IncidentCellIds[0]; var b = edge.IncidentCellIds[1];
                if (fine.CrossingAtIndices((int)a.Value - 1, (int)b.Value - 1) !=
                    FoundationFineTransportCrossingKind.Ground) continue;
                var id = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, edge.Id);
                ulong cost = FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(edgeCosts[id]);
                if (!adjacency.ContainsKey(a)) adjacency[a] = new();
                if (!adjacency.ContainsKey(b)) adjacency[b] = new();
                adjacency[a].Add((b, cost)); adjacency[b].Add((a, cost));
            }
            var hops = new Dictionary<StrategicCellId, int> { [pair.Donor.Id] = 0 };
            var queue = new Queue<StrategicCellId>(); queue.Enqueue(pair.Donor.Id);
            while (queue.TryDequeue(out var node))
                foreach (var neighbor in adjacency[node])
                    if (hops.TryAdd(neighbor.Node, hops[node] + 1)) queue.Enqueue(neighbor.Node);
            if (tradeGroundHops != 1)
            {
                var adjacentRecipientCropQuotes = crops.Keys.Select(c => agriculture.Resolve(pair.Recipient.Node, c).WholeTurnOutput).ToArray();
                tradeRecipient = eligible.Values.Where(site => hops.GetValueOrDefault(site.Id, -1) == tradeGroundHops)
                    .OrderBy(site => crops.Keys.Select((c, i) => BigInteger.Abs((BigInteger)agriculture.Resolve(site.Node, c).WholeTurnOutput - adjacentRecipientCropQuotes[i]))
                        .Aggregate(BigInteger.Zero, (sum, gap) => sum + gap))
                    .ThenBy(site => site.Id.Value).First();
            }
            Assert.Equal(tradeGroundHops, hops[tradeRecipient.Id]);
            // Independent minimum cost on the ground-only graph, not an
            // assertion about the actual market's potentially maritime route.
            var costs = new Dictionary<StrategicCellId, ulong> { [pair.Donor.Id] = 0UL };
            var frontier = new PriorityQueue<StrategicCellId, ulong>();
            frontier.Enqueue(pair.Donor.Id, 0UL);
            while (frontier.TryDequeue(out var routeNode, out var current))
            {
                if (costs[routeNode] != current) continue;
                if (routeNode == tradeRecipient.Id) break;
                foreach (var neighbor in adjacency[routeNode])
                {
                    ulong candidate = checked(current + neighbor.Cost);
                    if (costs.TryGetValue(neighbor.Node, out var old) && old <= candidate) continue;
                    costs[neighbor.Node] = candidate; frontier.Enqueue(neighbor.Node, candidate);
                }
            }
            var donorCrops = string.Join(",", crops.Keys.OrderBy(c => (byte)c).Select(c => agriculture.Resolve(pair.Donor.Node, c).WholeTurnOutput));
            var recipientCrops = string.Join(",", crops.Keys.OrderBy(c => (byte)c).Select(c => agriculture.Resolve(tradeRecipient.Node, c).WholeTurnOutput));
            string distanceTag = autonomousCalibration != 0 ? "GA_NEXT_R241I_DISTANCE" : growingStrategyCalibration ? "GA_NEXT_R241H_DISTANCE" : singletonGrowthCalibration ? "GA_NEXT_R241G" : "GA_NEXT_R241D";
            Console.WriteLine($"{distanceTag}_SITE freight_factor={freightFactor} ground_hops={tradeGroundHops} donor={pair.Donor.Id.Value} recipient={tradeRecipient.Id.Value} donor_crops={donorCrops} recipient_crops={recipientCrops} ground_min_cost_micro={costs[tradeRecipient.Id]}");
        }
        var byOwner = new[] { (Owner: donor, Site: pair.Donor), (Owner: recipient, Site: tradeRecipient) }
            .ToDictionary(x => x.Owner, x => x.Site);
        // Adopt signed geography while the original census reference is still intact.
        // Only the autonomous host fixture needs the session; earlier phase audits do not.
        if (autonomousCalibration != 0)
            demo.Session.AcceptFineFirstOpening(opening, incidence, fine, signature);
        opening = opening.WithWorkers(new PhysicalWorkerRuntimeState(opening.Workers.Workers.Select(w =>
        {
            var node = byOwner[w.Owner].Node;
            var region = incidence.TileIncidences[(int)node.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
            var assigned = w.WithTacticalAssignment(node, region, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned);
            return demographicRecovery || fractionalInheritance || singletonGrowthCalibration ? assigned.WithBirthWaitTurns(0UL) : assigned;
        }), true, true)).DeployInitialHumanEfficiency(1_000_000UL, 11UL, 25UL, appliesToProduction: true,
            inheritsNewbornEfficiency: inheritedRecovery);
        var phase = new FoundationTemporalCollectiveTurnPhase(world, incidence,
            new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), market, fine, signature,
            persistentMoneyMicroPerWholeWork: constructionRate, agriculture: agriculture,
            enableExperimentalAutomaticBase: true, enableLocalPriceAllocation: true,
            enableDefaultAutomaticBase: true, enableExclusiveNodeLabor: true, minerals: minerals,
            inventoryDemandPolicy: automaticRecovery || demographicRecovery || calibrationWorkRate.HasValue ? FoundationInventoryDemandPolicy.CreateCandidate() : null);
        var hasher = new CanonicalWorldStateHasher();
        var openingHash = hasher.Compute(opening);
        var farmTarget = new FoundationProductiveTarget(pair.Donor.Node, FoundationProductiveActivity.Agriculture);
        PhysicalTacticalTileId? expansionTarget = null;
        if (expansionCalibration)
        {
            // Best viable unoccupied ground neighbor, never the foreign site.
            var candidate = (from edge in incidence.FineTopology.Edges
                where edge.IncidentCellIds.Contains(pair.Donor.Id)
                let id = edge.IncidentCellIds.Single(x => x != pair.Donor.Id)
                where id != pair.Recipient.Id && eligible.ContainsKey(id) &&
                    (!geographicOpportunity || id == opportunityDestination!.Value) &&
                    fine.CrossingAtIndices((int)pair.Donor.Id.Value - 1, (int)id.Value - 1) ==
                        FoundationFineTransportCrossingKind.Ground
                orderby eligible[id].Quote descending, id.Value
                select eligible[id]).First();
            expansionTarget = candidate.Node;
            Assert.NotEqual(pair.Donor.Node, candidate.Node);
            Assert.DoesNotContain(opening.Workers.Workers, w => w.TacticalTileId == candidate.Node);
            string expansionTag = geographicOpportunity ? "GA_NEXT_R241E" : "GA_NEXT_R241C";
            Console.WriteLine($"{expansionTag}_SITE freight_factor={freightFactor} farm_reference_micro={farmReference} origin={pair.Donor.Id.Value} target={candidate.Id.Value} foreign={pair.Recipient.Id.Value} origin_quote_micro={pair.Donor.Quote} target_quote_micro={candidate.Quote}");
        }

        if (growingStrategyCalibration)
        {
            var strategyDestination = (from edge in incidence.FineTopology.Edges
                where edge.IncidentCellIds.Contains(pair.Donor.Id)
                let id = edge.IncidentCellIds.Single(x => x != pair.Donor.Id)
                where id != pair.Recipient.Id && eligible.ContainsKey(id) &&
                    (!geographicOpportunity || id == opportunityDestination!.Value) &&
                    fine.CrossingAtIndices((int)pair.Donor.Id.Value - 1, (int)id.Value - 1) ==
                        FoundationFineTransportCrossingKind.Ground
                orderby eligible[id].Quote descending, id.Value
                select eligible[id]).First();
            expansionTarget = strategyDestination.Node;
            Assert.DoesNotContain(opening.Workers.Workers, w => w.TacticalTileId == expansionTarget);
            Console.WriteLine($"GA_NEXT_R241H_SITE freight_factor={freightFactor} opportunity={(geographicOpportunity ? 1 : 0)} origin={pair.Donor.Id.Value} target={strategyDestination.Id.Value} foreign={pair.Recipient.Id.Value} origin_quote_micro={pair.Donor.Quote} target_quote_micro={strategyDestination.Quote}");
        }
        if (mineralAccessCalibration)
        {
            expansionTarget = eligible[opportunityDestination!.Value].Node;
            var item = accessMineral!.Value;
            var natural = minerals.Resolve(expansionTarget.Value, item);
            var primitive = minerals.ResolvePrimitive(expansionTarget.Value, item);
            Assert.Equal(0UL, minerals.Resolve(pair.Donor.Node, item).WholeTurnOutputMicro);
            Assert.Equal(0UL, minerals.Resolve(pair.Recipient.Node, item).WholeTurnOutputMicro);
            Assert.True(natural.WholeTurnOutputMicro > 0UL && primitive.WholeTurnOutput > 0UL);
            Assert.DoesNotContain(opening.Workers.Workers, w => w.TacticalTileId == expansionTarget);
            Console.WriteLine($"GA_NEXT_R241F_SITE freight_factor={freightFactor} origin={pair.Donor.Id.Value} target={opportunityDestination.Value.Value} foreign={pair.Recipient.Id.Value} mineral={(uint)item} commodity={natural.Commodity.Value} origin_natural_micro=0 foreign_natural_micro=0 target_natural_micro={natural.WholeTurnOutputMicro} target_primitive_micro={primitive.WholeTurnOutput} origin_crop_micro={pair.Donor.Quote} target_crop_micro={eligible[opportunityDestination.Value].Quote} foreign_crop_micro={pair.Recipient.Quote}");
        }

        (WorldState Next, FoundationTemporalSalesSettledEvent Sale) Close(
            WorldState state, ulong cycle, int farmers, string scenario, bool fundRescue = false,
            bool automatic = false, bool releaseToAutomatic = false, bool fundFarm = false, bool moveExpansion = false, bool designateAccessMineral = false)
        {
            var context = new SimulationContext(new TurnNumber(cycle), new SimulationSeed(712UL));
            // Interleave stable worker ranks across owners: 4 and 2 farmers
            // retain local agriculture in both regions; 1 leaves one donor.
            var farmIds = state.Workers.Workers.GroupBy(w => w.Owner)
                .SelectMany(g => g.OrderBy(w => w.Id.Value).Select((w, rank) => (Worker: w, Rank: rank)))
                .OrderBy(x => x.Rank).ThenBy(x => x.Worker.Owner.Value)
                .Take(farmers).Select(x => x.Worker.Id).ToHashSet();
            Assert.Equal(farmers, farmIds.Count);
            var commands = state.Workers.Workers.OrderBy(w => w.Id.Value).Select((w, i) =>
                (ISimulationCommand)new FoundationPersistentOrderEditCommand(new CommandId(context.Turn, (ulong)i + 1UL),
                    new FoundationPersistentOrderEdit(w.Owner, w.Id, FoundationPersistentOrderEditKind.SetBaseActivity,
                        BaseActivity: !farmIds.Contains(w.Id)
                            ? new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Mining)
                            : new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual, PhysicalWorkerOccupation.Agriculture,
                                (byte)byOwner[w.Owner].Crop)))).ToArray();
            if (automatic)
            {
                commands = releaseToAutomatic
                    ? state.Workers.Workers.OrderBy(w => w.Id.Value).Select((w, i) =>
                        (ISimulationCommand)new FoundationPersistentOrderEditCommand(
                            new CommandId(context.Turn, (ulong)i + 1UL),
                            new FoundationPersistentOrderEdit(w.Owner, w.Id,
                                FoundationPersistentOrderEditKind.SetBaseActivity,
                                BaseActivity: new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Automatic)))).ToArray()
                    : Array.Empty<ISimulationCommand>();
            }
            if (fundRescue)
            {
                var builder = state.Workers.Workers.Where(w => w.Owner == donor).OrderBy(w => w.Id.Value).First();
                Assert.True(state.HumanEfficiency!.Records.Single(r => r.Worker == builder.Id).EfficiencyMicro.Sign > 0);
                Assert.True(state.Treasury.Get(donor).CashScaled >= GlobalArenaMoneyScale.FromMoneyMicro(rescueMoney));
                commands = commands.Append((ISimulationCommand)new FoundationFundedWorkerIntentCommand(
                    new CommandId(context.Turn, (ulong)commands.Length + 1UL), donor, rescueEdge, rescueMoney,
                    new[] { new FoundationFundedWorkerInsertion(builder.Id, 0) })).ToArray();
            }
            if (fundFarm)
            {
                var builder = state.Workers.Workers.Where(w => w.Owner == donor).OrderBy(w => w.Id.Value).First();
                Assert.True(state.Treasury.Get(donor).CashScaled >= GlobalArenaMoneyScale.FromMoneyMicro(rescueMoney));
                commands = commands.Append((ISimulationCommand)new FoundationProductiveFundingCommand(
                    new CommandId(context.Turn, (ulong)commands.Length + 1UL), donor, farmTarget, rescueMoney)
                    { Assignments = new[] { new FoundationFundedWorkerInsertion(builder.Id, 0) } }).ToArray();
            }
            if (moveExpansion)
            {
                var mover = state.Workers.Workers.Where(w => w.Owner == donor).OrderBy(w => w.Id.Value).First();
                commands = commands.Append((ISimulationCommand)new FoundationPersistentOrderEditCommand(
                    new CommandId(context.Turn, (ulong)commands.Length + 1UL),
                    new FoundationPersistentOrderEdit(mover.Owner, mover.Id,
                        FoundationPersistentOrderEditKind.Insert, Index: 0,
                        OrderKind: FoundationWorkerOrderKind.Move, Destination: expansionTarget!.Value))).ToArray();
            }
            if (designateAccessMineral)
            {
                var miner = state.Workers.Workers.Where(w => w.Owner == donor).OrderBy(w => w.Id.Value).First();
                Assert.Equal(expansionTarget, miner.TacticalTileId);
                commands = commands.Append((ISimulationCommand)new FoundationPersistentOrderEditCommand(
                    new CommandId(context.Turn, (ulong)commands.Length + 1UL),
                    new FoundationPersistentOrderEdit(miner.Owner, miner.Id,
                        FoundationPersistentOrderEditKind.SetBaseActivity,
                        BaseActivity: new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual,
                            PhysicalWorkerOccupation.Mining, mineral: accessMineral!.Value)))).ToArray();
            }
            var before = hasher.Compute(state);
            var result = phase.Resolve(new TurnResolutionInput(state, commands, context), state);
            var next = result.ResultingWorldState;
            var sale = Assert.Single(result.Events.OfType<FoundationTemporalSalesSettledEvent>());
            var timeline = Assert.Single(result.Events.OfType<FoundationPersistentWorkerTurnEvent>());
            if (mineralAccessCalibration && cycle >= 4UL)
            {
                var actor = state.Workers.Workers.Where(w => w.Owner == donor).OrderBy(w => w.Id.Value).First();
                var actorAfter = next.Workers.Workers.Single(w => w.Id == actor.Id);
                Assert.All(next.Workers.Workers.Where(w => w.Id != actor.Id),
                    w => Assert.Equal(byOwner[w.Owner].Node, w.TacticalTileId));
                var actorSlices = timeline.Slices.Where(s => s.Worker == actor.Id).ToArray();
                var itemSlices = timeline.Slices.Where(s => s.Activity == PhysicalWorkerActivity.Producing &&
                    s.Mineral == accessMineral).ToArray();
                Assert.All(itemSlices, slice =>
                {
                    Assert.Equal(actor.Id, slice.Worker);
                    Assert.Equal(expansionTarget!.Value, slice.Node);
                });
                ulong itemEffort = itemSlices.Aggregate(0UL, (sum, slice) => checked(sum + slice.DurationMicro));
                var primitive = minerals.ResolvePrimitive(expansionTarget!.Value, accessMineral!.Value);
                var actorH = state.HumanEfficiency!.ReadProductionEfficiency(actor, state.Treasury.LastSettledEconomicCycleOrdinal);
                BigInteger mineralExpected = FoundationRootNutritionFixedPoint.ProjectGoods(primitive.WholeTurnOutput, itemEffort, actorH);
                var itemRows = sale.AuditedLocalEconomics!.Rows.Where(r => r.Commodity.Commodity == primitive.Commodity).ToArray();
                var mineralProduced = itemRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ProducedMicro);
                var mineralReceived = itemRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ReceivedMicro);
                var mineralImported = itemRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ImportedMicro);
                var mineralExported = itemRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ExportedMicro);
                Assert.Equal(mineralExpected, mineralProduced);
                Assert.Equal(mineralProduced, mineralReceived);
                Assert.Equal(mineralImported, mineralExported);
                var travel = actorSlices.Where(slice => slice.Activity == PhysicalWorkerActivity.Traveling).Sum(slice => (long)slice.DurationMicro);
                var targetWork = actorSlices.Where(slice => slice.Activity == PhysicalWorkerActivity.Producing &&
                    slice.Node == expansionTarget.Value).Sum(slice => (long)slice.DurationMicro);
                Console.WriteLine($"GA_NEXT_R241F_ACCESS freight_factor={freightFactor} arm={scenario} cycle={cycle} actor={actor.Id.Value} travel_micro={travel} target_work_micro={targetWork} actor_at_target={(actorAfter.TacticalTileId == expansionTarget ? 1 : 0)} donor_sites={next.Workers.Workers.Where(w => w.Owner == donor).Select(w => w.TacticalTileId).Distinct().Count()} move_order={(moveExpansion ? 1 : 0)} mine_order={(designateAccessMineral ? 1 : 0)} mineral_effort_micro={itemEffort} actor_h_micro={actorH} mineral_output_micro={mineralProduced} mineral_received_micro={mineralReceived} mineral_imports_micro={mineralImported} mineral_demand_micro={itemRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.DemandMicro)} mineral_gross_scaled={itemRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.GrossSalesScaled)}");
            }
            if (expansionCalibration && cycle >= 4UL)
            {
                var actor = state.Workers.Workers.Where(w => w.Owner == donor).OrderBy(w => w.Id.Value).First();
                var slices = timeline.Slices.Where(s => s.Worker == actor.Id).ToArray();
                var actorAfter = next.Workers.Workers.Single(w => w.Id == actor.Id);
                var others = next.Workers.Workers.Where(w => w.Id != actor.Id);
                Assert.All(others, w => Assert.Equal(byOwner[w.Owner].Node, w.TacticalTileId));
                var travel = slices.Where(s => s.Activity == PhysicalWorkerActivity.Traveling).Sum(s => (long)s.DurationMicro);
                var produce = slices.Where(s => s.Activity == PhysicalWorkerActivity.Producing).Sum(s => (long)s.DurationMicro);
                var atTarget = slices.Where(s => s.Activity == PhysicalWorkerActivity.Producing && s.Node == expansionTarget!.Value).Sum(s => (long)s.DurationMicro);
                string actorTag = geographicOpportunity ? "GA_NEXT_R241E" : "GA_NEXT_R241C";
                Console.WriteLine($"{actorTag}_ACTOR freight_factor={freightFactor} farm_reference_micro={farmReference} arm={scenario.Substring("calibration_".Length)} cycle={cycle} actor={actor.Id.Value} travel_micro={travel} productive_micro={produce} target_productive_micro={atTarget} actor_at_target={(actorAfter.TacticalTileId == expansionTarget ? 1 : 0)} donor_sites={next.Workers.Workers.Where(w => w.Owner == donor).Select(w => w.TacticalTileId).Distinct().Count()} move_order={(moveExpansion ? 1 : 0)}");
            }
            if (fundRescue)
            {
                Assert.Single(result.Events.OfType<FoundationFundedWorkerIntentEvent>());
                var project = Assert.Single(next.Constructions.Projects, p => p.Edge == rescueEdge);
                if (!budgetedRescue && !calibrationWorkRate.HasValue)
                {
                    Assert.True(project.IsActivated);
                    Assert.Equal(rescueMoney, next.Transport.Edges.Single(e => e.Edge == rescueEdge)
                        .CommittedInvestmentMoneyMicro.GetValueOrDefault());
                }
                Assert.Equal(state.Treasury.Get(donor).TotalInfrastructureInvestmentScaled +
                    GlobalArenaMoneyScale.FromMoneyMicro(rescueMoney), next.Treasury.Get(donor).TotalInfrastructureInvestmentScaled);
                Assert.Equal(state.Treasury.Get(donor).CashScaled - GlobalArenaMoneyScale.FromMoneyMicro(rescueMoney) +
                    sale.Credits.Single(c => c.Civilization == donor).CashCreditScaled, next.Treasury.Get(donor).CashScaled);
                var committed = next.Transport.Edges.Single(e => e.Edge == rescueEdge);
                ulong cost = FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(committed);
                if (!budgetedRescue && !calibrationWorkRate.HasValue)
                {
                    Assert.Equal(FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(naturalEdge, rescueMoney), cost);
                    Console.WriteLine($"GA_NEXT_R240N55_FUND cycle={cycle} investment_micro={rescueMoney} old_cost_micro={FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(naturalEdge)} new_cost_micro={cost} activated=true");
                }
            }
            if (fundFarm)
            {
                Assert.Single(result.Events.OfType<FoundationProductiveFundingEvent>());
                Assert.Single(next.ProductiveInfrastructure.Projects, p => p.Target == farmTarget);
                Assert.Equal(state.Treasury.Get(donor).CashScaled - GlobalArenaMoneyScale.FromMoneyMicro(rescueMoney) +
                    sale.Credits.Single(c => c.Civilization == donor).CashCreditScaled, next.Treasury.Get(donor).CashScaled);
            }
            Assert.Equal(cycle, sale.EconomicCycleOrdinal);
            Assert.Equal(cycle, next.Treasury.LastSettledEconomicCycleOrdinal);
            Assert.Equal(cycle, next.HumanEfficiency!.SourceCycle);
            Assert.True(next.HumanEfficiency.AppliesToProduction);
            Assert.Equal(state.Workers.Workers.Count, next.Workers.Workers.Count);
            Assert.Equal(next.Workers.Workers.Count, next.HumanEfficiency.Records.Count);
            Assert.All(timeline.Slices.GroupBy(s => s.Worker), g =>
                Assert.Equal(1_000_000L, g.Sum(s => (long)s.DurationMicro)));
            if (!automatic)
                Assert.All(timeline.Slices.Where(s => s.Activity == PhysicalWorkerActivity.Producing), s =>
                    Assert.Equal(farmIds.Contains(s.Worker) ? PhysicalWorkerOccupation.Agriculture :
                        PhysicalWorkerOccupation.Mining, s.Occupation));
            long farmTime = timeline.Slices.Where(s => s.Activity == PhysicalWorkerActivity.Producing &&
                s.Occupation == PhysicalWorkerOccupation.Agriculture).Sum(s => (long)s.DurationMicro);
            Assert.InRange(farmTime, 0L, (automatic ? state.Workers.Workers.Count : farmers) * 1_000_000L);
            Assert.Equal(sale.GrossSalesScaled, sale.TotalCivilizationCreditsScaled + sale.PhysicalFreightScaled);
            Assert.Equal(hasher.Compute(next),
                hasher.Compute(phase.ReplayPersistentJournal(state, result.EventLog, context)));
            Assert.Equal(before, hasher.Compute(state));
            var food = sale.FoodIntake ?? throw new InvalidOperationException("Missing food evidence.");
            Assert.Equal(next.Workers.Workers.Count * 6, food.Count);
            foreach (var row in next.HumanEfficiency.Records)
            {
                var expected = FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,
                    food.Where(f => f.Worker == row.Worker).Select(f =>
                        new FoundationRootNutritionInput(f.Commodity, f.ConsumedMicro, 1_000_000UL)), 11UL, 25UL);
                Assert.Equal(expected.EfficiencyMicro, row.EfficiencyMicro);
            }
            var quantum = FoundationProductionQuantumAudit.Evaluate(state, timeline.Slices, agriculture,
                minerals, food, sale.ProducedGoodsMicro);
            var rows = sale.AuditedLocalEconomics!.Rows.Where(r => r.Commodity.Commodity.Value is >= 3U and <= 8U).ToArray();
            BigInteger output = rows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ProducedMicro);
            BigInteger received = rows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ReceivedMicro);
            BigInteger imports = rows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ImportedMicro);
            BigInteger exports = rows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ExportedMicro);
            BigInteger foodDemand = rows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.DemandMicro);
            Assert.Equal(quantum.WorldFoodMicro, output);
            Assert.Equal(output, received);
            Assert.Equal(imports, exports);
            var records = next.HumanEfficiency.Records;
            BigInteger hSum = records.Aggregate(BigInteger.Zero, (sum, r) => sum + r.EfficiencyMicro);
            int zeroH = records.Count(r => r.EfficiencyMicro.IsZero);
            Console.WriteLine($"GA_NEXT_R240N53_CLOSE freight_factor={freightFactor} scenario={scenario} cycle={cycle} farmers={farmers} farm_time_micro={farmTime} goods_micro={sale.ProducedGoodsMicro} food_micro={output} demand_micro={foodDemand} imports_micro={imports} h_sum_micro={hSum} h_min_micro={records.Min(r => r.EfficiencyMicro)} zero_h={zeroH} quantized={quantum.ActualQuantizedGroups} gross_scaled={sale.GrossSalesScaled} freight_scaled={sale.PhysicalFreightScaled} replay=true");
            foreach (var owner in owners)
            {
                var local = rows.Where(r => r.Owner == owner).ToArray();
                var localH = records.Where(r => r.Owner == owner).ToArray();
                var ids = next.Workers.Workers.Where(w => w.Owner == owner).Select(w => w.Id).ToHashSet();
                BigInteger intake = food.Where(f => ids.Contains(f.Worker)).Aggregate(BigInteger.Zero, (sum, f) => sum + f.ConsumedMicro);
                Assert.Equal(intake, local.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ReceivedMicro));
                Console.WriteLine($"GA_NEXT_R240N53_REGION freight_factor={freightFactor} scenario={scenario} cycle={cycle} owner={owner.Value} farmers={farmIds.Count(ids.Contains)} food_output_micro={local.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ProducedMicro)} food_received_micro={intake} imports_micro={local.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ImportedMicro)} h_sum_micro={localH.Aggregate(BigInteger.Zero, (sum, r) => sum + r.EfficiencyMicro)} zero_h={localH.Count(r => r.EfficiencyMicro.IsZero)}");
            }
            if (automaticRecovery)
            {
                var productive = timeline.Slices.Where(s => s.Activity == PhysicalWorkerActivity.Producing).ToArray();
                var productiveTime = productive.Sum(s => (long)s.DurationMicro);
                var stationaryIdle = timeline.Slices.Where(s => s.Activity == PhysicalWorkerActivity.Other &&
                    s.Occupation == PhysicalWorkerOccupation.Unassigned).ToArray();
                long idleTime = stationaryIdle.Sum(s => (long)s.DurationMicro);
                long positiveHIdle = stationaryIdle.Where(s => state.HumanEfficiency!.ReadProductionEfficiency(
                    state.Workers.Workers.Single(w => w.Id == s.Worker), state.Treasury.LastSettledEconomicCycleOrdinal).Sign > 0)
                    .Sum(s => (long)s.DurationMicro);
                Assert.Equal(state.Workers.Workers.Count * 1_000_000L, productiveTime + idleTime);
                Console.WriteLine($"GA_NEXT_R240N61_CLOSE freight_factor={freightFactor} scenario={scenario} cycle={cycle} automatic={(automatic ? 1 : 0)} release={(releaseToAutomatic ? 1 : 0)} commands={commands.Length} farm_time_micro={farmTime} productive_time_micro={productiveTime} idle_time_micro={idleTime} positive_h_idle_micro={positiveHIdle} food_micro={output} imports_micro={imports} h_sum_micro={hSum} zero_h={zeroH} gross_scaled={sale.GrossSalesScaled} freight_scaled={sale.PhysicalFreightScaled} replay=true");
                foreach (var owner in owners)
                {
                    var local = sale.AuditedLocalEconomics!.Rows.Where(r => r.Owner == owner).ToArray();
                    var ids = state.Workers.Workers.Where(w => w.Owner == owner).Select(w => w.Id).ToHashSet();
                    var localH = records.Where(r => r.Owner == owner).ToArray();
                    var localFood = local.Where(r => r.Commodity.Commodity.Value is >= 3U and <= 8U).ToArray();
                    var localOutput = localFood.Aggregate(BigInteger.Zero, (sum, row) => sum + row.Commodity.ProducedMicro);
                    var localImports = localFood.Aggregate(BigInteger.Zero, (sum, row) => sum + row.Commodity.ImportedMicro);
                    if (state.HumanEfficiency!.SourceCycle > 0UL &&
                        state.HumanEfficiency.Records.Where(r => r.Owner == owner).All(r => r.EfficiencyMicro.IsZero))
                    {
                        Assert.Equal(BigInteger.Zero, localOutput);
                        if (localH.Any(r => r.EfficiencyMicro.Sign > 0))
                            Assert.True(localImports > 0);
                    }
                    Console.WriteLine($"GA_NEXT_R240N61_REGION freight_factor={freightFactor} scenario={scenario} cycle={cycle} owner={owner.Value} farm_time_micro={productive.Where(s => ids.Contains(s.Worker) && s.Occupation == PhysicalWorkerOccupation.Agriculture).Sum(s => (long)s.DurationMicro)} idle_time_micro={stationaryIdle.Where(s => ids.Contains(s.Worker)).Sum(s => (long)s.DurationMicro)} food_micro={localOutput} imports_micro={localImports} h_sum_micro={localH.Aggregate(BigInteger.Zero, (sum, r) => sum + r.EfficiencyMicro)} zero_h={localH.Count(r => r.EfficiencyMicro.IsZero)}");
                    foreach (var row in local.OrderBy(r => r.Commodity.Commodity.Value))
                        Console.WriteLine($"GA_NEXT_R240N61_ITEM freight_factor={freightFactor} scenario={scenario} cycle={cycle} owner={owner.Value} item={row.Commodity.Commodity.Value} produced_micro={row.Commodity.ProducedMicro} received_micro={row.Commodity.ReceivedMicro} gross_scaled={row.Commodity.GrossSalesScaled}");
                }
            }
            return (next, sale);
        }

        static BigInteger Food(FoundationTemporalSalesSettledEvent sale) =>
            sale.FoodIntake!.Aggregate(BigInteger.Zero, (sum, f) => sum + f.ConsumedMicro);
        if (autonomousCalibration != 0)
        {
            Assert.Equal(2, opening.Workers.Workers.Count);
            Assert.All(owners, owner => Assert.Single(opening.Workers.Workers, w => w.Owner == owner));
            string aiArm = autonomousCalibration switch
            {
                1 => "hold", 2 => "auto", 3 => "auto_origin", 4 => "auto_foreign", 5 => "integrated",
                6 => "integrated_origin", 7 => "integrated_foreign",
                8 => "short_origin", 9 => "short_foreign",
                _ => throw new ArgumentOutOfRangeException(nameof(autonomousCalibration))
            };
            bool IsAutonomous(CivilizationId owner) => autonomousCalibration is 2 or 6 or 7 or 8 or 9 ||
                (autonomousCalibration == 3 && owner == donor) ||
                (autonomousCalibration == 4 && owner == recipient) ||
                (autonomousCalibration == 5 && owner == donor);
            bool IsIntegrated(CivilizationId owner) =>
                (autonomousCalibration is 8 or 9) ||
                ((autonomousCalibration is 5 or 6) && owner == donor) ||
                (autonomousCalibration == 7 && owner == recipient);
            bool IsShort(CivilizationId owner) => (autonomousCalibration == 8 && owner == donor) ||
                (autonomousCalibration == 9 && owner == recipient);
            int opportunityFlag = geographicOpportunity ? 1 : 0;
            // Publish the relocated QA census and initial H on the already signed world.
            demo.Session.AcceptSnapshot(opening);
            // QA-only explicit preference; no production/default profile.
            var integratedPreference=new FoundationAiStrategicPreference(
                new FoundationAiPaybackPreference(30_000_000UL,30_000_000UL,30_000_000UL),30_000_000UL,true);
            var shortIntegratedPreference=new FoundationAiStrategicPreference(
                new FoundationAiPaybackPreference(3_000_000UL,3_000_000UL,3_000_000UL),30_000_000UL,true);
            var aiPolicies = owners.ToDictionary(owner => owner, owner => IsAutonomous(owner)
                ? (IsIntegrated(owner)
                    ? (IFoundationTacticalAiTurnPolicy)new FoundationPersistentIntegratedEconomicAiPolicy(IsShort(owner) ? shortIntegratedPreference : integratedPreference)
                    : new FoundationPersistentAutonomousEconomicAiPolicy())
                : new FoundationTacticalAiHoldPolicy());
            var aiHost = new FoundationTacticalHumanAiTurnHost(demo.Session, incidence, Array.Empty<CivilizationId>(),
                aiPolicies, enableMonetaryInfrastructure: true, settlementPolicy: market,
                fineGeography: fine, fineSignature: signature,
                physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
                constructionMoneyMicroPerWholeWork: constructionRate, enableDemographicGrowth: true,
                agriculture: agriculture, enableExperimentalLocalEconomy: true, enableDefaultAutomaticBase: true,
                enableExclusiveNodeLabor: true, minerals: minerals,
                inventoryDemandPolicy: FoundationInventoryDemandPolicy.CreateCandidate(), automaticBirths: true);
            Assert.Equal(openingHash, aiHost.StateHash);
            if (autonomousCalibration >= 3)
                Assert.All(owners, o => Assert.Empty(aiHost.ReadAiRealizedIncome(o)));
            Console.WriteLine($"GA_NEXT_R241I_SITE freight_factor={freightFactor} opportunity={opportunityFlag} arm={aiArm} origin={pair.Donor.Id.Value} foreign={pair.Recipient.Id.Value} origin_quote_micro={pair.Donor.Quote} foreign_quote_micro={pair.Recipient.Quote} hash={aiHost.StateHash.HexDigest}");
            ulong aiHorizon = autonomousCalibration is 6 or 7 or 8 or 9 ? 30UL : 15UL;
            for (ulong aiCycle = 1UL; aiCycle <= aiHorizon; aiCycle++)
            {
                var aiPrevious = aiHost.Snapshot;
                var aiBefore = aiHost.StateHash;
                var aiCensus = aiPrevious.Workers.Workers.ToDictionary(w => w.Id);
                var aiPrior = aiPrevious.HumanEfficiency!;
                Assert.Equal(aiCycle, aiHost.NextTurn.Value);
                FoundationAiStrategicReading? expectedChoice=null;
                if(autonomousCalibration==5)
                {
                    var candidates=FoundationAiStrategicCandidate.Combine(aiHost.ReadAiExpansionEstimates(donor),
                        aiHost.ReadAiLogisticsEstimates(donor),aiHost.ReadAiProductiveEstimates(donor));
                    expectedChoice=FoundationAiStrategicComparison.Decide(candidates,integratedPreference,
                        aiPrevious.Treasury.Get(donor).CashScaled).Selected;
                    Assert.Equal(aiBefore,aiHost.StateHash);
                }
                aiHost.PrepareAiCivilizations();
                Assert.Equal(aiBefore, aiHost.StateHash);
                int aiPending = aiHost.PendingOrderCount;
                aiHost.PrepareAiCivilizations();
                Assert.Equal(aiPending, aiHost.PendingOrderCount);
                Assert.Equal(aiBefore, aiHost.StateHash);
                var aiReceipt = Assert.IsType<FoundationTacticalCollectiveReceipt>(aiHost.TryCloseTurn());
                Assert.True(aiReceipt.ReplayMatched);
                Assert.Equal(aiReceipt.Hash, aiHost.StateHash);
                Assert.Equal(aiBefore, hasher.Compute(aiPrevious));
                Assert.Equal(0, aiHost.PendingOrderCount);
                if(autonomousCalibration==5)
                {
                    var selected=expectedChoice?.Candidate;
                    if(selected?.Expansion is { } expansionChoice)
                    {
                        var edit=Assert.Single(aiReceipt.PersistentEdits).Edit;
                        Assert.Equal(donor,edit.Issuer);
                        Assert.Equal(expansionChoice.Worker,edit.Worker);
                        Assert.Equal(FoundationPersistentOrderEditKind.Insert,edit.Kind);
                        Assert.Equal(FoundationWorkerOrderKind.Move,edit.OrderKind);
                        Assert.Equal(expansionChoice.Edge.Destination,edit.Destination!.Value);
                        Assert.Empty(aiReceipt.PersistentFunding);
                        Assert.Empty(aiReceipt.ProductiveFunding);
                    }
                    else if(selected?.Logistics is { } roadChoice)
                    {
                        var order=Assert.Single(aiReceipt.PersistentFunding);
                        Assert.Equal(donor,order.Investor);
                        Assert.Equal(roadChoice.Candidate.Edge,order.Edge);
                        Assert.Equal(roadChoice.Candidate.MoneyMicro,order.MoneyMicro);
                        var builder=Assert.Single(order.Assignments);
                        Assert.Equal(donor,aiCensus[builder.Worker].Owner);
                        Assert.Equal(roadChoice.Candidate.Source,aiCensus[builder.Worker].TacticalTileId!.Value);
                        Assert.Empty(aiReceipt.PersistentEdits);
                        Assert.Empty(aiReceipt.ProductiveFunding);
                    }
                    else if(selected?.Productive is { } productiveChoice)
                    {
                        var order=Assert.Single(aiReceipt.ProductiveFunding);
                        Assert.Equal(donor,order.Investor);
                        Assert.Equal(productiveChoice.Candidate.Target,order.Target);
                        Assert.Equal(productiveChoice.Candidate.MoneyMicro,order.MoneyMicro);
                        Assert.Equal(productiveChoice.Candidate.RequiredWorkMicro,order.RequiredWorkMicro);
                        var builder=Assert.Single(order.Assignments);
                        Assert.Equal(donor,aiCensus[builder.Worker].Owner);
                        Assert.Equal(order.Target.Node,aiCensus[builder.Worker].TacticalTileId!.Value);
                        Assert.Empty(aiReceipt.PersistentEdits);
                        Assert.Empty(aiReceipt.PersistentFunding);
                    }
                    else
                    {
                        Assert.Null(selected);
                        Assert.Empty(aiReceipt.PersistentEdits);
                        Assert.Empty(aiReceipt.PersistentFunding);
                        Assert.Empty(aiReceipt.ProductiveFunding);
                    }
                    Console.WriteLine($"GA_NEXT_R241Q_EXECUTION opportunity={opportunityFlag} cycle={aiCycle} choice={selected?.Kind.ToString()??"Production"} score={expectedChoice?.ScoreNumerator??BigInteger.Zero} replay=true");
                }
                var aiNext = aiHost.Snapshot;
                var aiSale = aiReceipt.TemporalEconomicSettlement!;
                var aiTimeline = aiReceipt.PersistentTimeline!;
                var aiBirth = aiReceipt.BirthBatch!;
                var aiLedger = aiNext.HumanEfficiency!;
                var aiFood = aiSale.FoodIntake!;
                Assert.Equal(aiCycle, aiLedger.SourceCycle);
                Assert.Equal(aiCycle, aiNext.Treasury.LastSettledEconomicCycleOrdinal);
                Assert.True(aiLedger.Records.Select(r => r.Worker).ToHashSet().SetEquals(aiCensus.Keys));
                Assert.True(aiTimeline.Slices.Select(r => r.Worker).ToHashSet().SetEquals(aiCensus.Keys));
                Assert.Equal(aiCensus.Count * 6, aiFood.Count);
                Assert.Equal(aiCensus.Count + aiBirth.Newborns.Count, aiNext.Workers.Workers.Count);
                Assert.Equal(aiBirth.Newborns.Count, aiLedger.Inherited.Count);
                Assert.All(aiTimeline.Slices.GroupBy(r => r.Worker), g => Assert.Equal(1_000_000L, g.Sum(r => (long)r.DurationMicro)));
                Assert.Equal(aiSale.GrossSalesScaled, aiSale.TotalCivilizationCreditsScaled + aiSale.PhysicalFreightScaled);
                foreach (var aiReading in aiLedger.Records)
                {
                    var aiMeasured = FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,
                        aiFood.Where(f => f.Worker == aiReading.Worker).Select(f =>
                            new FoundationRootNutritionInput(f.Commodity, f.ConsumedMicro, 1_000_000UL)), 11UL, 25UL);
                    Assert.Equal(aiMeasured.EfficiencyMicro, aiReading.EfficiencyMicro);
                }
                foreach (var aiOld in aiPrior.Inherited)
                {
                    Assert.Equal(aiOld.EfficiencyMicro, aiPrior.ReadProductionEfficiency(aiCensus[aiOld.Worker], aiCycle - 1UL));
                    Assert.Contains(aiLedger.Records, r => r.Worker == aiOld.Worker);
                    Assert.DoesNotContain(aiLedger.Inherited, r => r.Worker == aiOld.Worker);
                }
                for (int aiChildIndex = 0; aiChildIndex < aiBirth.Newborns.Count; aiChildIndex++)
                {
                    var aiChild = aiBirth.Newborns[aiChildIndex];
                    var aiParent = aiLedger.Records.Single(r => r.Worker == aiBirth.SelectedParents![aiChildIndex]);
                    var aiInherited = aiLedger.Inherited.Single(r => r.Worker == aiChild.Id);
                    Assert.Equal(aiParent.Worker, aiInherited.Origin);
                    Assert.Equal(aiParent.Owner, aiChild.Owner);
                    Assert.Equal(aiParent.EfficiencyMicro, aiInherited.EfficiencyMicro);
                    Assert.Equal(aiInherited.EfficiencyMicro, aiLedger.ReadProductionEfficiency(aiChild, aiCycle));
                    Assert.Equal(aiChild.TacticalTileId, aiChild.NatalNode);
                    Assert.DoesNotContain(aiTimeline.Slices, r => r.Worker == aiChild.Id);
                    Assert.DoesNotContain(aiFood, r => r.Worker == aiChild.Id);
                }
                var aiQuantum = FoundationProductionQuantumAudit.Evaluate(aiPrevious, aiTimeline.Slices, agriculture,
                    minerals, aiFood, aiSale.ProducedGoodsMicro);
                var aiRows = aiSale.AuditedLocalEconomics!.Rows;
                if (autonomousCalibration is 3 or 4)
                {
                    foreach (var owner in owners)
                    {
                        var currentNodes = aiNext.Workers.Workers.Where(w=>w.Owner==owner)
                            .Select(w=>w.TacticalTileId!.Value).ToHashSet();
                        var expectedNodes = aiRows.Where(r=>r.Owner==owner && currentNodes.Contains(r.Node))
                            .Select(r=>r.Node).Distinct().ToHashSet();
                        var evidence = aiHost.ReadAiRealizedIncome(owner);
                        Assert.True(expectedNodes.SetEquals(evidence.Select(e=>e.Node)));
                        foreach (var ev in evidence)
                        {
                            Assert.Equal(owner, ev.Owner);
                            Assert.Equal(aiCycle, ev.Cycle);
                            Assert.Equal(aiReceipt.Hash, ev.Hash);
                            var expected = aiRows.Where(r=>r.Owner==owner && r.Node==ev.Node).ToArray();
                            Assert.Equal(expected.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.SellerNetScaled),ev.NetSalesScaled);
                            ulong time = aiTimeline.Slices.Where(s=>s.Node==ev.Node &&
                                aiCensus[s.Worker].Owner==owner && s.Activity==PhysicalWorkerActivity.Producing)
                                .Aggregate(0UL,(sum,s)=>sum+s.DurationMicro);
                            Assert.Equal(time,ev.ProductiveTimeMicro);
                            if (time==0UL) Assert.Null(ev.ObservedNetPerProductiveTurnScaled);
                            else Assert.Equal(ev.NetSalesScaled*1_000_000UL/time,ev.ObservedNetPerProductiveTurnScaled!.Value);
                            foreach (var row in expected)
                            {
                                var c = row.Commodity;
                                var item = Assert.Single(ev.Items, i=>i.Commodity==c.Commodity);
                                Assert.Equal(c.SoldMicro,item.SoldMicro);
                                Assert.Equal(c.SellerNetScaled,item.NetSalesScaled);
                                if(c.SoldMicro==0UL) Assert.Null(item.EstimateAtObservedUnitNet(1_000_000UL));
                                else Assert.Equal(c.SellerNetScaled,item.EstimateAtObservedUnitNet(c.SoldMicro)!.Value);
                            }
                        }
                        var expansion = aiHost.ReadAiExpansionEstimates(owner);
                        Assert.Equal(expansion.Count, expansion.Select(e=>e.CandidateId).Distinct().Count());
                        foreach(var candidate in expansion)
                        {
                            var worker=Assert.Single(aiNext.Workers.Workers,w=>w.Id==candidate.Worker);
                            Assert.Equal(owner,worker.Owner);
                            Assert.Equal(worker.TacticalTileId!.Value,candidate.Edge.Source);
                            Assert.False(candidate.Edge.IsNaval);
                            Assert.True(candidate.Edge.CrossingTimeMicro>0UL);
                            Assert.True(candidate.SourceUnknownItems>=0 && candidate.DestinationUnknownItems>=0);
                            if(candidate.Quote is { } q)
                            {
                                Assert.Equal(candidate.SourceNet!.Value,q.ForgoneNetIncomePerTurnScaled);
                                Assert.Equal(candidate.DestinationNet!.Value-candidate.SourceNet.Value,q.IncrementalNetIncomePerTurnScaled);
                                Assert.Equal(candidate.Edge.CrossingTimeMicro,q.DelayMicro);
                                Assert.Equal(candidate.Edge.FareScaled,q.UpfrontMoneyScaled);
                                Assert.Equal(q,FoundationEconomicOpportunityComparison.Evaluate(q,10_000_000UL).Quote);
                            }
                        }
                        Assert.Equal(aiReceipt.Hash,aiHost.StateHash);
                        var capitalEstimates=aiHost.ReadAiProductiveEstimates(owner);
                        Assert.Equal(capitalEstimates.Count,capitalEstimates.Select(e=>e.CandidateId).Distinct().Count());
                        // QA preferences only. No profile values are assigned to a live civilization.
                        var shortPreference=new FoundationAiPaybackPreference(3_000_000UL,3_000_000UL,3_000_000UL);
                        var longPreference=new FoundationAiPaybackPreference(30_000_000UL,30_000_000UL,30_000_000UL);
                        int shortAccepted=0,longAccepted=0;
                        foreach(var estimate in capitalEstimates)
                        {
                            Assert.Contains(aiNext.Workers.Workers,w=>w.Owner==owner && w.TacticalTileId==estimate.Candidate.Target.Node);
                            Assert.True(estimate.Candidate.RequiredWorkMicro>0UL);
                            Assert.True(estimate.UnknownItems>=0);
                            if(estimate.Quote is not { } pq) continue;
                            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(estimate.Candidate.MoneyMicro),pq.UpfrontMoneyScaled);
                            Assert.True(pq.DelayMicro>=estimate.Candidate.RequiredWorkMicro);
                            Assert.Equal(0UL,pq.DelayMicro%1_000_000UL);
                            var breakEven=FoundationAiPaybackPreference.BreakEvenMicro(pq);
                            if(breakEven.HasValue)
                            {
                                Assert.True(breakEven.Value>=pq.DelayMicro);
                                if(breakEven.Value<=ulong.MaxValue)
                                {
                                    var h=(ulong)breakEven.Value;
                                    Assert.True(FoundationEconomicOpportunityComparison.Evaluate(pq,h).IncrementalMoneyNumerator>=0);
                                    if(h>1UL)
                                        Assert.True(FoundationEconomicOpportunityComparison.Evaluate(pq,h-1UL).IncrementalMoneyNumerator<0);
                                }
                            }
                            if(shortPreference.Accepts(pq)) shortAccepted++;
                            if(longPreference.Accepts(pq)) longAccepted++;
                        }
                        Assert.True(shortAccepted<=longAccepted);
                        Assert.Equal(aiReceipt.Hash,aiHost.StateHash);
                        var logistics=aiHost.ReadAiLogisticsEstimates(owner);
                        Assert.Equal(logistics.Count,logistics.Select(e=>e.CandidateId).Distinct().Count());
                        var sellerCargo=aiSale.AuditedSellerCargo!;
                        Assert.Equal(aiCycle,sellerCargo.Cycle);
                        var participantEdges=aiSale.AuditedParticipantEdges![owner].ToDictionary(e=>e.Edge);
                        foreach(var load in sellerCargo.Rows.Where(r=>r.Seller==owner))
                        {
                            Assert.True(participantEdges.TryGetValue(load.Edge,out var participant));
                            Assert.True(load.CargoMicro<=participant!.TotalCargoMicro);
                        }
                        int ownPositive=0,shortRoad=0,longRoad=0;
                        foreach(var estimate in logistics)
                        {
                            Assert.Equal(sellerCargo.Read(owner,estimate.Candidate.Edge),estimate.OwnSellerCargoMicro);
                            Assert.True(estimate.OwnSellerCargoMicro<=estimate.Candidate.CargoMicro);
                            if(estimate.OwnSellerCargoMicro>0UL) ownPositive++;
                            if(estimate.Quote is not { } lq) continue;
                            Assert.Equal((BigInteger)estimate.OwnSellerCargoMicro*
                                (estimate.Candidate.UnitCostBeforeMicro-estimate.Candidate.UnitCostAfterMicro)*
                                FoundationPhysicalEconomicAccountingProposal.BasisPoints,lq.IncrementalNetIncomePerTurnScaled);
                            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(estimate.Candidate.MoneyMicro),lq.UpfrontMoneyScaled);
                            Assert.True(lq.DelayMicro>=estimate.RequiredWorkMicro);
                            if(estimate.OwnSellerCargoMicro==0UL)
                                Assert.Null(FoundationAiPaybackPreference.BreakEvenMicro(lq));
                            if(shortPreference.Accepts(lq)) shortRoad++;
                            if(longPreference.Accepts(lq)) longRoad++;
                        }
                        Assert.True(shortRoad<=longRoad);
                        Assert.Equal(aiReceipt.Hash,aiHost.StateHash);
                        var inventory=FoundationAiStrategicCandidate.Combine(expansion,logistics,capitalEstimates);
                        Assert.Equal(expansion.Count+logistics.Count+capitalEstimates.Count,inventory.Count);
                        var cash=aiNext.Treasury.Get(owner).CashScaled;
                        var profiles=new[]
                        {
                            (Name:"short_partial",Profile:new FoundationAiStrategicPreference(shortPreference,30_000_000UL,true)),
                            (Name:"long_partial",Profile:new FoundationAiStrategicPreference(longPreference,30_000_000UL,true)),
                            (Name:"long_strict",Profile:new FoundationAiStrategicPreference(longPreference,30_000_000UL,false))
                        };
                        var reports=profiles.Select(p=>FoundationAiStrategicComparison.Decide(inventory,p.Profile,cash)).ToArray();
                        bool Accepted(FoundationAiStrategicReading r)=>r.Status is
                            FoundationAiStrategicStatus.Eligible or FoundationAiStrategicStatus.Selected;
                        Assert.True(reports[0].Rows.Where(Accepted).Select(r=>r.Candidate.Key).ToHashSet()
                            .IsSubsetOf(reports[1].Rows.Where(Accepted).Select(r=>r.Candidate.Key)));
                        Assert.True(reports[2].Rows.Where(Accepted).Select(r=>r.Candidate.Key).ToHashSet()
                            .IsSubsetOf(reports[1].Rows.Where(Accepted).Select(r=>r.Candidate.Key)));
                        for(int pi=0;pi<profiles.Length;pi++)
                        {
                            var (name,profile)=profiles[pi];
                            var report=reports[pi];
                            var reordered=FoundationAiStrategicComparison.Decide(inventory.Reverse().ToArray(),profile,cash);
                            Assert.Equal(report.Rows.ToArray(),reordered.Rows.ToArray());
                            Assert.Equal(report.Selected,reordered.Selected);
                            Assert.Equal(inventory.Count,report.Rows.Count);
                            Assert.Equal(report.Selected is null?0:1,report.Rows.Count(r=>r.Status==FoundationAiStrategicStatus.Selected));
                            var eligibleRows=report.Rows.Where(Accepted).ToArray();
                            foreach(var row in report.Rows)
                            {
                                var q=row.Candidate.Quote;
                                if(q is null)
                                {
                                    Assert.Equal(FoundationAiStrategicStatus.MissingQuote,row.Status);
                                    Assert.Null(row.ScoreNumerator);
                                    Assert.Null(row.BreakEvenMicro);
                                    continue;
                                }
                                Assert.Equal(FoundationEconomicOpportunityComparison.Evaluate(q,profile.ComparisonHorizonMicro).IncrementalMoneyNumerator,row.ScoreNumerator!.Value);
                                Assert.Equal(FoundationAiPaybackPreference.BreakEvenMicro(q),row.BreakEvenMicro);
                                if(Accepted(row))
                                {
                                    Assert.True(q.UpfrontMoneyScaled<=cash);
                                    Assert.True(profile.Payback.Accepts(q));
                                    Assert.True(row.ScoreNumerator.Value>0);
                                    Assert.True(profile.AllowPartialItemCoverage || !row.Candidate.PartialItemCoverage);
                                }
                                else
                                {
                                    Assert.True((!profile.AllowPartialItemCoverage && row.Candidate.PartialItemCoverage) ||
                                        q.UpfrontMoneyScaled>cash || !profile.Payback.Accepts(q) ||
                                        row.ScoreNumerator.Value<=0);
                                }
                            }
                            if(report.Selected is { } selected)
                            {
                                Assert.Equal(eligibleRows.Max(r=>r.ScoreNumerator!.Value),selected.ScoreNumerator!.Value);
                                Assert.Equal(selected,eligibleRows.OrderByDescending(r=>r.ScoreNumerator!.Value)
                                    .ThenBy(r=>r.Candidate.Kind).ThenBy(r=>r.Candidate.Id).First());
                            }
                            else Assert.Empty(eligibleRows);
                            var choice=report.Selected?.Candidate.Kind.ToString()??"Production";
                            ulong chosenId=report.Selected?.Candidate.Id??0UL;
                            var score=report.Selected?.ScoreNumerator??BigInteger.Zero;
                            Console.WriteLine($"GA_NEXT_R241P_EVIDENCE freight_factor={freightFactor} opportunity={opportunityFlag} arm={aiArm} cycle={aiCycle} owner={owner.Value} profile={name} candidates={inventory.Count} eligible={eligibleRows.Length} missing={report.Rows.Count(r=>r.Status==FoundationAiStrategicStatus.MissingQuote)} partial={report.Rows.Count(r=>r.Status==FoundationAiStrategicStatus.PartialEvidence)} unaffordable={report.Rows.Count(r=>r.Status==FoundationAiStrategicStatus.Unaffordable)} payback={report.Rows.Count(r=>r.Status==FoundationAiStrategicStatus.OutsidePayback)} nonpositive={report.Rows.Count(r=>r.Status==FoundationAiStrategicStatus.NonpositiveReturn)} choice={choice} id={chosenId} score={score} replay=true");
                        }
                        Assert.Equal(aiReceipt.Hash,aiHost.StateHash);
                        Console.WriteLine($"GA_NEXT_R241O_EVIDENCE freight_factor={freightFactor} opportunity={opportunityFlag} arm={aiArm} cycle={aiCycle} owner={owner.Value} candidates={logistics.Count} quoted={logistics.Count(e=>e.Quote!=null)} own_positive={ownPositive} short_accepted={shortRoad} long_accepted={longRoad} replay=true");
                        Console.WriteLine($"GA_NEXT_R241N_EVIDENCE freight_factor={freightFactor} opportunity={opportunityFlag} arm={aiArm} cycle={aiCycle} owner={owner.Value} candidates={capitalEstimates.Count} quoted={capitalEstimates.Count(e=>e.Quote!=null)} incomplete={capitalEstimates.Count(e=>e.UnknownItems>0)} short_accepted={shortAccepted} long_accepted={longAccepted} replay=true");
                        Console.WriteLine($"GA_NEXT_R241M_EVIDENCE freight_factor={freightFactor} opportunity={opportunityFlag} arm={aiArm} cycle={aiCycle} owner={owner.Value} candidates={expansion.Count} quoted={expansion.Count(e=>e.Quote!=null)} incomplete={expansion.Count(e=>e.SourceUnknownItems>0 || e.DestinationUnknownItems>0)} replay=true");
                        Console.WriteLine($"GA_NEXT_R241L_EVIDENCE freight_factor={freightFactor} opportunity={opportunityFlag} arm={aiArm} cycle={aiCycle} owner={owner.Value} nodes={evidence.Count} observed_items={evidence.Sum(e=>e.Items.Count(i=>i.SoldMicro>0UL))} replay=true");
                    }
                }
                var aiFoodRows = aiRows.Where(r => r.Commodity.Commodity.Value is >= 3U and <= 8U).ToArray();
                BigInteger aiOutput = aiFoodRows.Aggregate(BigInteger.Zero, (sum,r)=>sum+r.Commodity.ProducedMicro);
                BigInteger aiImports = aiRows.Aggregate(BigInteger.Zero, (sum,r)=>sum+r.Commodity.ImportedMicro);
                Assert.Equal(aiQuantum.WorldFoodMicro, aiOutput);
                Assert.Equal(aiImports, aiRows.Aggregate(BigInteger.Zero, (sum,r)=>sum+r.Commodity.ExportedMicro));
                Assert.Equal(aiOutput, aiFoodRows.Aggregate(BigInteger.Zero, (sum,r)=>sum+r.Commodity.ReceivedMicro));
                Assert.Null(aiReceipt.PurchasedBirth);
                Assert.Null(aiReceipt.PurchasedFunding);
                if (autonomousCalibration == 1)
                {
                    Assert.Empty(aiReceipt.PersistentEdits);
                    Assert.Empty(aiReceipt.PersistentFunding);
                    Assert.Empty(aiReceipt.ProductiveFunding);
                    Assert.All(aiNext.Workers.Workers, w => Assert.Equal(byOwner[w.Owner].Node, w.TacticalTileId));
                }
                foreach (var aiOwner in owners)
                {
                    var aiAccount = aiNext.Treasury.Get(aiOwner);
                    var aiOldAccount = aiPrevious.Treasury.Get(aiOwner);
                    BigInteger aiRoadDebit = aiReceipt.PersistentFunding.Where(e=>e.Investor==aiOwner)
                        .Aggregate(BigInteger.Zero,(sum,e)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(e.MoneyMicro));
                    BigInteger aiProductiveDebit = aiReceipt.ProductiveFunding.Where(e=>e.Investor==aiOwner)
                        .Aggregate(BigInteger.Zero,(sum,e)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(e.MoneyMicro));
                    BigInteger aiDebit = aiRoadDebit + aiProductiveDebit;
                    Assert.Equal(aiOldAccount.TotalInfrastructureInvestmentScaled + aiDebit, aiAccount.TotalInfrastructureInvestmentScaled);
                    Assert.Equal(aiOldAccount.CashScaled - aiDebit + aiSale.Credits.Single(c=>c.Civilization==aiOwner).CashCreditScaled, aiAccount.CashScaled);
                    var aiOwnerReadings = aiLedger.Records.Where(r=>r.Owner==aiOwner).ToArray();
                    var aiOwnerFood = aiFoodRows.Where(r=>r.Owner==aiOwner).ToArray();
                    var aiOwnerPeople = aiNext.Workers.Workers.Where(w=>w.Owner==aiOwner).ToArray();
                    int aiMoves = aiReceipt.PersistentEdits.Count(e=>e.Edit.Issuer==aiOwner &&
                        e.Edit.Kind==FoundationPersistentOrderEditKind.Insert && e.Edit.OrderKind==FoundationWorkerOrderKind.Move);
                    int aiRoadOrders = aiReceipt.PersistentFunding.Count(e=>e.Investor==aiOwner);
                    int aiProductiveOrders = aiReceipt.ProductiveFunding.Count(e=>e.Investor==aiOwner);
                    long aiTravel = aiTimeline.Slices.Where(r=>aiCensus[r.Worker].Owner==aiOwner && r.Activity==PhysicalWorkerActivity.Traveling).Sum(r=>(long)r.DurationMicro);
                    long aiProduce = aiTimeline.Slices.Where(r=>aiCensus[r.Worker].Owner==aiOwner && r.Activity==PhysicalWorkerActivity.Producing).Sum(r=>(long)r.DurationMicro);
                    if (IsIntegrated(aiOwner))
                        Assert.InRange(aiMoves + aiRoadOrders + aiProductiveOrders, 0, 1);
                    if (!IsAutonomous(aiOwner))
                    {
                        Assert.DoesNotContain(aiReceipt.PersistentEdits, e => e.Edit.Issuer == aiOwner);
                        Assert.Equal(0, aiRoadOrders);
                        Assert.Equal(0, aiProductiveOrders);
                        Assert.Equal(0L, aiTravel);
                        Assert.All(aiOwnerPeople, w => Assert.Equal(byOwner[w.Owner].Node, w.TacticalTileId));
                    }
                    var aiRoads = aiNext.Constructions.Projects.Where(p => p.Investor == aiOwner).ToArray();
                    var aiPlants = aiNext.ProductiveInfrastructure.Projects.Where(p => p.Investor == aiOwner).ToArray();
                    BigInteger aiRoadActive = aiRoads.Where(p=>p.IsActivated).Aggregate(BigInteger.Zero,(sum,p)=>sum+p.FundedMoneyMicro);
                    BigInteger aiRoadPending = aiRoads.Where(p=>!p.IsActivated).Aggregate(BigInteger.Zero,(sum,p)=>sum+p.FundedMoneyMicro);
                    BigInteger aiPlantActive = aiPlants.Where(p=>p.IsActivated).Aggregate(BigInteger.Zero,(sum,p)=>sum+p.FundedMoneyMicro);
                    BigInteger aiPlantPending = aiPlants.Where(p=>!p.IsActivated).Aggregate(BigInteger.Zero,(sum,p)=>sum+p.FundedMoneyMicro);
                    BigInteger aiWork = aiRoads.Aggregate(BigInteger.Zero,(sum,p)=>sum+p.CompletedWorkMicro) +
                        aiPlants.Aggregate(BigInteger.Zero,(sum,p)=>sum+p.CompletedWorkMicro);
                    BigInteger aiPreviousWork = aiPrevious.Constructions.Projects.Where(p=>p.Investor==aiOwner).Aggregate(BigInteger.Zero,(sum,p)=>sum+p.CompletedWorkMicro) +
                        aiPrevious.ProductiveInfrastructure.Projects.Where(p=>p.Investor==aiOwner).Aggregate(BigInteger.Zero,(sum,p)=>sum+p.CompletedWorkMicro);
                    var aiOwnerRows = aiRows.Where(r=>r.Owner==aiOwner).ToArray();
                    if (autonomousCalibration is 8 or 9)
                        Console.WriteLine($"GA_NEXT_R241R_ROLE arm={aiArm} cycle={aiCycle} owner={aiOwner.Value} role={(IsShort(aiOwner) ? "short" : "long")} imports_micro={aiOwnerRows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.ImportedMicro)} exports_micro={aiOwnerRows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.ExportedMicro)} replay=true");
                    if (autonomousCalibration is 6 or 7)
                        Console.WriteLine($"GA_NEXT_R241R_ROLE arm={aiArm} cycle={aiCycle} owner={aiOwner.Value} role={(IsIntegrated(aiOwner) ? "integrated" : "legacy")} imports_micro={aiOwnerRows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.ImportedMicro)} exports_micro={aiOwnerRows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.ExportedMicro)} replay=true");
                    Console.WriteLine($"GA_NEXT_R241J_CAPITAL freight_factor={freightFactor} opportunity={opportunityFlag} arm={aiArm} cycle={aiCycle} owner={aiOwner.Value} autonomous={(IsAutonomous(aiOwner)?1:0)} credit_scaled={aiSale.Credits.Single(c=>c.Civilization==aiOwner).CashCreditScaled} income_scaled={aiAccount.TotalSettledEconomicIncomeScaled} road_active_micro={aiRoadActive} road_pending_micro={aiRoadPending} productive_active_micro={aiPlantActive} productive_pending_micro={aiPlantPending} road_completed={aiRoads.Count(p=>p.IsActivated)} productive_completed={aiPlants.Count(p=>p.IsActivated)} work_delta_micro={aiWork-aiPreviousWork} produce_time_micro={aiProduce}");
                    foreach (var aiItem in items)
                    {
                        var aiItemRows = aiOwnerRows.Where(r=>r.Commodity.Commodity==aiItem).ToArray();
                        Console.WriteLine($"GA_NEXT_R241J_ITEM freight_factor={freightFactor} opportunity={opportunityFlag} arm={aiArm} cycle={aiCycle} owner={aiOwner.Value} item={aiItem.Value} produced_micro={aiItemRows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.ProducedMicro)} received_micro={aiItemRows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.ReceivedMicro)} imported_micro={aiItemRows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.ImportedMicro)} exported_micro={aiItemRows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.ExportedMicro)} gross_scaled={aiItemRows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.GrossSalesScaled)}");
                    }
                    Console.WriteLine($"GA_NEXT_R241I_REGION freight_factor={freightFactor} opportunity={opportunityFlag} arm={aiArm} cycle={aiCycle} owner={aiOwner.Value} opening={aiOwnerReadings.Length} closing={aiOwnerPeople.Length} births={aiBirth.Newborns.Count(w=>w.Owner==aiOwner)} sites={aiOwnerPeople.Select(w=>w.TacticalTileId).Distinct().Count()} moves={aiMoves} road_orders={aiRoadOrders} productive_orders={aiProductiveOrders} road_debit_scaled={aiRoadDebit} productive_debit_scaled={aiProductiveDebit} travel_micro={aiTravel} food_micro={aiOwnerFood.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.ProducedMicro)} received_micro={aiOwnerFood.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.ReceivedMicro)} h_sum_micro={aiOwnerReadings.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.EfficiencyMicro)} zero_h={aiOwnerReadings.Count(r=>r.EfficiencyMicro.IsZero)} cash_scaled={aiAccount.CashScaled}");
                }
                Console.WriteLine($"GA_NEXT_R241I_CLOSE freight_factor={freightFactor} opportunity={opportunityFlag} arm={aiArm} cycle={aiCycle} opening={aiCensus.Count} closing={aiNext.Workers.Workers.Count} births={aiBirth.Newborns.Count} inherited={aiLedger.Inherited.Count} inherited_replaced={aiPrior.Inherited.Count} food_micro={aiOutput} imports_micro={aiImports} goods_micro={aiSale.ProducedGoodsMicro} h_sum_micro={aiLedger.Records.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.EfficiencyMicro)} gross_scaled={aiSale.GrossSalesScaled} freight_scaled={aiSale.PhysicalFreightScaled} replay=true");
            }
            Assert.Equal(openingHash, hasher.Compute(opening));
            return;
        }
        if (singletonGrowthCalibration)
        {
            Assert.Equal(2, opening.Workers.Workers.Count);
            Assert.All(owners, owner => Assert.Single(opening.Workers.Workers, w => w.Owner == owner));
            var singletonBirthPhase = new FoundationTemporalCollectiveTurnPhase(world, incidence,
                new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), market, fine, signature,
                persistentMoneyMicroPerWholeWork: constructionRate, agriculture: agriculture,
                enableDemographicGrowth: true, enableExperimentalAutomaticBase: true,
                enableLocalPriceAllocation: true, enableDefaultAutomaticBase: true,
                enableExclusiveNodeLabor: true, minerals: minerals,
                inventoryDemandPolicy: FoundationInventoryDemandPolicy.CreateCandidate(), automaticBirths: true);
            string growthTag = growingStrategyCalibration ? "GA_NEXT_R241H" : "GA_NEXT_R241G";
            var strategyActor = opening.Workers.Workers.Single(w => w.Owner == donor).Id;
            foreach (string growthArm in growingStrategyCalibration
                ? new[] { "control", "farm", "road", "expand" } : new[] { "fixed", "growth" })
            {
                bool grows = growingStrategyCalibration || growthArm == "growth";
                var growthPhase = grows ? singletonBirthPhase : phase;
                var growthState = opening;
                ulong strategyBudget = 0UL;
                ulong strategyPriorWork = 0UL;
                for (ulong growthCycle = 1UL; growthCycle <= 12UL; growthCycle++)
                {
                    var growthPrevious = growthState;
                    var growthBefore = hasher.Compute(growthPrevious);
                    var growthContext = new SimulationContext(new TurnNumber(growthCycle), new SimulationSeed(712UL));
                    var growthCensus = growthPrevious.Workers.Workers.ToDictionary(w => w.Id);
                    var growthPrior = growthPrevious.HumanEfficiency!;
                    var growthCommands = growthCycle == 1UL ? growthCensus.Values.OrderBy(w => w.Id.Value).Select((w,i) =>
                        (ISimulationCommand)new FoundationPersistentOrderEditCommand(
                            new CommandId(growthContext.Turn, (ulong)i + 1UL),
                            new FoundationPersistentOrderEdit(w.Owner,w.Id,FoundationPersistentOrderEditKind.SetBaseActivity,
                                BaseActivity: new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Automatic)))).ToArray()
                        : Array.Empty<ISimulationCommand>();
                    if (growingStrategyCalibration && growthCycle == 4UL)
                    {
                        BigInteger strategyEarned = growthPrevious.Treasury.Get(donor).CashScaled - opening.Treasury.Get(donor).CashScaled;
                        Assert.True(strategyEarned.Sign > 0);
                        strategyBudget = checked((ulong)BigInteger.Min(2_000_000UL,
                            strategyEarned / (4 * GlobalArenaMoneyScale.FromMoneyMicro(1UL))));
                        Assert.InRange(strategyBudget, 1UL, 2_000_000UL);
                        Assert.True(GlobalArenaMoneyScale.FromMoneyMicro(strategyBudget) * 4 <= strategyEarned);
                        Console.WriteLine($"GA_NEXT_R241H_FORK freight_factor={freightFactor} opportunity={(geographicOpportunity ? 1 : 0)} arm={growthArm} budget_micro={strategyBudget} earned_scaled={strategyEarned} opening={growthCensus.Count} hash={growthBefore.HexDigest}");
                        if (growthArm == "farm")
                            growthCommands = new ISimulationCommand[] { new FoundationProductiveFundingCommand(
                                new CommandId(growthContext.Turn, 1UL), donor, farmTarget, strategyBudget)
                                { Assignments = new[] { new FoundationFundedWorkerInsertion(strategyActor, 0) } } };
                        else if (growthArm == "road")
                            growthCommands = new ISimulationCommand[] { new FoundationFundedWorkerIntentCommand(
                                new CommandId(growthContext.Turn, 1UL), donor, rescueEdge, strategyBudget,
                                new[] { new FoundationFundedWorkerInsertion(strategyActor, 0) }) };
                        else if (growthArm == "expand")
                            growthCommands = new ISimulationCommand[] { new FoundationPersistentOrderEditCommand(
                                new CommandId(growthContext.Turn, 1UL), new FoundationPersistentOrderEdit(donor, strategyActor,
                                    FoundationPersistentOrderEditKind.Insert, Index: 0,
                                    OrderKind: FoundationWorkerOrderKind.Move, Destination: expansionTarget!.Value)) };
                    }
                    var growthResult = growthPhase.Resolve(new TurnResolutionInput(growthPrevious, growthCommands, growthContext), growthPrevious);
                    growthState = growthResult.ResultingWorldState;
                    var growthSale = Assert.Single(growthResult.Events.OfType<FoundationTemporalSalesSettledEvent>());
                    var growthTimeline = Assert.Single(growthResult.Events.OfType<FoundationPersistentWorkerTurnEvent>());
                    var growthLedger = growthState.HumanEfficiency!;
                    var growthFood = growthSale.FoodIntake!;
                    var growthBirth = growthResult.Events.OfType<FoundationPhysicalBirthBatchEvent>().SingleOrDefault();
                    Assert.Equal(grows, growthBirth is not null);
                    int growthBirthCount = growthBirth?.Newborns.Count ?? 0;
                    if (grows)
                    {
                        Assert.Same(growthBirth, growthResult.Events.Last());
                        Assert.IsType<FoundationTemporalSalesSettledEvent>(growthResult.Events.Reverse().Skip(1).First());
                    }
                    Assert.Equal(growthCycle, growthLedger.SourceCycle);
                    Assert.Equal(growthCycle, growthState.Treasury.LastSettledEconomicCycleOrdinal);
                    Assert.True(growthLedger.Records.Select(r => r.Worker).ToHashSet().SetEquals(growthCensus.Keys));
                    Assert.True(growthTimeline.Slices.Select(r => r.Worker).ToHashSet().SetEquals(growthCensus.Keys));
                    Assert.Equal(growthCensus.Count * 6, growthFood.Count);
                    Assert.Equal(growthCensus.Count + growthBirthCount, growthState.Workers.Workers.Count);
                    Assert.Equal(growthBirthCount, growthLedger.Inherited.Count);
                    Assert.All(growthTimeline.Slices.GroupBy(r => r.Worker), g => Assert.Equal(1_000_000L, g.Sum(r => (long)r.DurationMicro)));
                    Assert.Equal(growthSale.GrossSalesScaled, growthSale.TotalCivilizationCreditsScaled + growthSale.PhysicalFreightScaled);
                    Assert.Equal(growthBefore, hasher.Compute(growthPrevious));
                    Assert.Equal(hasher.Compute(growthState), hasher.Compute(growthPhase.ReplayPersistentJournal(growthPrevious, growthResult.EventLog, growthContext)));
                    foreach (var reading in growthLedger.Records)
                    {
                        var independentlyMeasured = FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,
                            growthFood.Where(f => f.Worker == reading.Worker).Select(f =>
                                new FoundationRootNutritionInput(f.Commodity, f.ConsumedMicro, 1_000_000UL)), 11UL, 25UL);
                        Assert.Equal(independentlyMeasured.EfficiencyMicro, reading.EfficiencyMicro);
                    }
                    foreach (var oldInheritance in growthPrior.Inherited)
                    {
                        Assert.Equal(oldInheritance.EfficiencyMicro, growthPrior.ReadProductionEfficiency(growthCensus[oldInheritance.Worker], growthCycle - 1UL));
                        Assert.Contains(growthLedger.Records, r => r.Worker == oldInheritance.Worker);
                        Assert.DoesNotContain(growthLedger.Inherited, r => r.Worker == oldInheritance.Worker);
                    }
                    if (growthBirth is not null)
                    {
                        var growthParents = growthBirth.SelectedParents!;
                        for (int childIndex = 0; childIndex < growthBirth.Newborns.Count; childIndex++)
                        {
                            var newborn = growthBirth.Newborns[childIndex];
                            var parentReading = growthLedger.Records.Single(r => r.Worker == growthParents[childIndex]);
                            var newbornReading = growthLedger.Inherited.Single(r => r.Worker == newborn.Id);
                            Assert.Equal(parentReading.Worker, newbornReading.Origin);
                            Assert.Equal(parentReading.Owner, newborn.Owner);
                            Assert.Equal(parentReading.EfficiencyMicro, newbornReading.EfficiencyMicro);
                            Assert.Equal(parentReading.EfficiencyMicro, growthLedger.ReadProductionEfficiency(newborn, growthCycle));
                            Assert.Equal(newborn.TacticalTileId, newborn.NatalNode);
                            Assert.DoesNotContain(growthTimeline.Slices, r => r.Worker == newborn.Id);
                            Assert.DoesNotContain(growthFood, r => r.Worker == newborn.Id);
                            Assert.Empty(growthState.WorkerOrders.Queues.Single(q => q.Worker == newborn.Id).Orders);
                        }
                    }
                    var growthQuantum = FoundationProductionQuantumAudit.Evaluate(growthPrevious, growthTimeline.Slices, agriculture,
                        minerals, growthFood, growthSale.ProducedGoodsMicro);
                    var growthRows = growthSale.AuditedLocalEconomics!.Rows;
                    var growthFoodRows = growthRows.Where(r => r.Commodity.Commodity.Value is >= 3U and <= 8U).ToArray();
                    BigInteger growthOutput = growthFoodRows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.ProducedMicro);
                    BigInteger growthImports = growthRows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.ImportedMicro);
                    Assert.Equal(growthQuantum.WorldFoodMicro,growthOutput);
                    Assert.Equal(growthImports,growthRows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.ExportedMicro));
                    Assert.Equal(growthOutput,growthFoodRows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.ReceivedMicro));
                    ulong strategyWork = 0UL, strategyRequired = 0UL;
                    bool strategyActivated = false;
                    bool strategyFunded = growingStrategyCalibration && growthCycle >= 4UL &&
                        (growthArm == "farm" || growthArm == "road");
                    ulong strategyFarmCapital = growthState.ProductiveInfrastructure.Read(farmTarget).ActivatedCapitalMoneyMicro;
                    var strategyRoad = growthState.Transport.Edges.Single(e => e.Edge == rescueEdge);
                    ulong strategyRoadCapital = strategyRoad.CommittedInvestmentMoneyMicro.GetValueOrDefault();
                    if (strategyFunded && growthArm == "farm")
                    {
                        var strategyProject = Assert.Single(growthState.ProductiveInfrastructure.Projects);
                        Assert.Equal(farmTarget, strategyProject.Target);
                        strategyWork = strategyProject.CompletedWorkMicro;
                        strategyRequired = strategyProject.RequiredWorkMicro;
                        strategyActivated = strategyProject.IsActivated;
                        Assert.Empty(growthState.Constructions.Projects);
                    }
                    else if (strategyFunded && growthArm == "road")
                    {
                        var strategyProject = Assert.Single(growthState.Constructions.Projects);
                        Assert.Equal(rescueEdge, strategyProject.Edge);
                        strategyWork = strategyProject.CompletedWorkMicro;
                        strategyRequired = strategyProject.RequiredWorkMicro;
                        strategyActivated = strategyProject.IsActivated;
                        Assert.Empty(growthState.ProductiveInfrastructure.Projects);
                    }
                    else
                    {
                        Assert.Empty(growthState.Constructions.Projects);
                        Assert.Empty(growthState.ProductiveInfrastructure.Projects);
                    }
                    Assert.Equal(strategyActivated && growthArm == "farm" ? strategyBudget : 0UL, strategyFarmCapital);
                    Assert.Equal(strategyActivated && growthArm == "road" ? strategyBudget : 0UL, strategyRoadCapital);
                    Assert.Equal(strategyFunded ? strategyBudget : 0UL, strategyRequired);
                    Assert.InRange(strategyWork, strategyPriorWork, strategyRequired);
                    Assert.InRange(strategyWork - strategyPriorWork, 0UL, 1_000_000UL);
                    Assert.Equal(strategyFunded && strategyWork == strategyRequired, strategyActivated);
                    if (growingStrategyCalibration)
                    {
                        var strategySlices = growthTimeline.Slices.Where(r => r.Worker == strategyActor).ToArray();
                        long strategyTravel = strategySlices.Where(r => r.Activity == PhysicalWorkerActivity.Traveling).Sum(r => (long)r.DurationMicro);
                        long strategyTargetWork = strategySlices.Where(r => r.Activity == PhysicalWorkerActivity.Producing &&
                            r.Node == expansionTarget!.Value).Sum(r => (long)r.DurationMicro);
                        var strategyActorAfter = growthState.Workers.Workers.Single(w => w.Id == strategyActor);
                        Assert.All(growthState.Workers.Workers, w =>
                            Assert.True(w.TacticalTileId == byOwner[w.Owner].Node ||
                                (growthArm == "expand" && w.Owner == donor && w.TacticalTileId == expansionTarget)));
                        if (growthCycle == 12UL && strategyFunded) Assert.True(strategyActivated);
                        if (growthCycle == 12UL && growthArm == "expand")
                            Assert.Equal(expansionTarget, strategyActorAfter.TacticalTileId);
                        Console.WriteLine($"GA_NEXT_R241H_ACTION freight_factor={freightFactor} opportunity={(geographicOpportunity ? 1 : 0)} arm={growthArm} cycle={growthCycle} actor={strategyActor.Value} money_micro={(strategyFunded ? strategyBudget : 0UL)} work_micro={strategyWork} work_this_close_micro={strategyWork - strategyPriorWork} activated={(strategyActivated ? 1 : 0)} farm_capital_micro={strategyFarmCapital} road_capital_micro={strategyRoadCapital} travel_micro={strategyTravel} target_work_micro={strategyTargetWork} at_target={(strategyActorAfter.TacticalTileId == expansionTarget ? 1 : 0)} donor_sites={growthState.Workers.Workers.Where(w => w.Owner == donor).Select(w => w.TacticalTileId).Distinct().Count()} freight_cost_micro={FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(strategyRoad)}");
                    }
                    else
                        Assert.All(growthState.Workers.Workers,w=>Assert.Equal(byOwner[w.Owner].Node,w.TacticalTileId));
                    strategyPriorWork = strategyWork;
                    foreach (var growthOwner in owners)
                    {
                        var growthAccount = growthState.Treasury.Get(growthOwner);
                        var strategyDebit = GlobalArenaMoneyScale.FromMoneyMicro(strategyFunded && growthOwner == donor ? strategyBudget : 0UL);
                        Assert.Equal(opening.Treasury.Get(growthOwner).TotalInfrastructureInvestmentScaled + strategyDebit,growthAccount.TotalInfrastructureInvestmentScaled);
                        Assert.Equal(opening.Treasury.Get(growthOwner).CashScaled - strategyDebit + growthAccount.TotalSettledEconomicIncomeScaled -
                            opening.Treasury.Get(growthOwner).TotalSettledEconomicIncomeScaled,growthAccount.CashScaled);
                        var ownerReadings = growthLedger.Records.Where(r=>r.Owner==growthOwner).ToArray();
                        var ownerRows = growthFoodRows.Where(r=>r.Owner==growthOwner).ToArray();
                        Console.WriteLine($"{growthTag}_REGION freight_factor={freightFactor} ground_hops={tradeGroundHops}{(growingStrategyCalibration ? $" opportunity={(geographicOpportunity ? 1 : 0)}" : "")} arm={growthArm} cycle={growthCycle} owner={growthOwner.Value} opening={ownerReadings.Length} closing={growthState.Workers.Workers.Count(w=>w.Owner==growthOwner)} births={growthBirth?.Newborns.Count(w=>w.Owner==growthOwner) ?? 0} food_micro={ownerRows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.ProducedMicro)} received_micro={ownerRows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Commodity.ReceivedMicro)} h_sum_micro={ownerReadings.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.EfficiencyMicro)} zero_h={ownerReadings.Count(r=>r.EfficiencyMicro.IsZero)} cash_scaled={growthAccount.CashScaled}");
                    }
                    Console.WriteLine($"{growthTag}_CLOSE freight_factor={freightFactor} ground_hops={tradeGroundHops}{(growingStrategyCalibration ? $" opportunity={(geographicOpportunity ? 1 : 0)}" : "")} arm={growthArm} cycle={growthCycle} opening={growthCensus.Count} closing={growthState.Workers.Workers.Count} births={growthBirthCount} inherited={growthLedger.Inherited.Count} inherited_zero={growthLedger.Inherited.Count(r=>r.EfficiencyMicro.IsZero)} inherited_replaced={growthPrior.Inherited.Count} food_micro={growthOutput} imports_micro={growthImports} goods_micro={growthSale.ProducedGoodsMicro} h_sum_micro={growthLedger.Records.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.EfficiencyMicro)} gross_scaled={growthSale.GrossSalesScaled} freight_scaled={growthSale.PhysicalFreightScaled} replay=true");
                }
                Assert.Equal(openingHash, hasher.Compute(opening));
            }
            return;
        }
        if (mineralAccessCalibration)
        {
            var common = opening;
            for (ulong cycle = 1UL; cycle <= 3UL; cycle++)
                common = Close(common, cycle, 0, "mineral_common", automatic: true, releaseToAutomatic: cycle == 1UL).Next;
            var commonHash = hasher.Compute(common);
            foreach (string arm in new[] { "control", "auto", "mine" })
            {
                var state = common;
                for (ulong cycle = 4UL; cycle <= 15UL; cycle++)
                {
                    var close = Close(state, cycle, 0, arm, automatic: true,
                        moveExpansion: arm != "control" && cycle == 4UL,
                        designateAccessMineral: arm == "mine" && cycle == 6UL);
                    state = close.Next;
                    Assert.Empty(state.Constructions.Projects);
                    Assert.Empty(state.ProductiveInfrastructure.Projects);
                    foreach (var owner in owners)
                    {
                        var account = state.Treasury.Get(owner);
                        Assert.Equal(common.Treasury.Get(owner).TotalInfrastructureInvestmentScaled, account.TotalInfrastructureInvestmentScaled);
                        Assert.Equal(common.Treasury.Get(owner).CashScaled + account.TotalSettledEconomicIncomeScaled -
                            common.Treasury.Get(owner).TotalSettledEconomicIncomeScaled, account.CashScaled);
                    }
                    var sale = close.Sale;
                    var foodRows = sale.AuditedLocalEconomics!.Rows.Where(r => r.Commodity.Commodity.Value is >= 3U and <= 8U).ToArray();
                    Console.WriteLine($"GA_NEXT_R241F_CLOSE freight_factor={freightFactor} arm={arm} cycle={cycle} food_micro={foodRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ProducedMicro)} food_imports_micro={foodRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ImportedMicro)} goods_micro={sale.ProducedGoodsMicro} gross_scaled={sale.GrossSalesScaled} freight_scaled={sale.PhysicalFreightScaled} h_sum_micro={state.HumanEfficiency!.Records.Aggregate(BigInteger.Zero, (sum, r) => sum + r.EfficiencyMicro)} donor_cash_scaled={state.Treasury.Get(donor).CashScaled} recipient_cash_scaled={state.Treasury.Get(recipient).CashScaled} replay=true");
                }
                Assert.Equal(commonHash, hasher.Compute(common));
            }
            Assert.Equal(openingHash, hasher.Compute(opening));
            return;
        }
        if (tradeGroundHops > 0)
        {
            var state = opening;
            for (ulong cycle = 1UL; cycle <= 12UL; cycle++)
            {
                var close = Close(state, cycle, 0, "trade_distance", automatic: true, releaseToAutomatic: cycle == 1UL);
                state = close.Next;
                var sale = close.Sale;
                Assert.All(state.Workers.Workers, w => Assert.Equal(byOwner[w.Owner].Node, w.TacticalTileId));
                Assert.Empty(state.Constructions.Projects);
                Assert.Empty(state.ProductiveInfrastructure.Projects);
                var rows = sale.AuditedLocalEconomics!.Rows;
                var foodRows = rows.Where(r => r.Commodity.Commodity.Value is >= 3U and <= 8U).ToArray();
                var imports = rows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ImportedMicro);
                var exports = rows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ExportedMicro);
                Assert.Equal(imports, exports);
                foreach (var owner in owners)
                {
                    var account = state.Treasury.Get(owner);
                    Assert.Equal(opening.Treasury.Get(owner).TotalInfrastructureInvestmentScaled, account.TotalInfrastructureInvestmentScaled);
                    Assert.Equal(opening.Treasury.Get(owner).CashScaled + account.TotalSettledEconomicIncomeScaled -
                        opening.Treasury.Get(owner).TotalSettledEconomicIncomeScaled, account.CashScaled);
                }
                var food = foodRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ProducedMicro);
                var foodImports = foodRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ImportedMicro);
                var donorImports = rows.Where(r => r.Owner == donor).Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ImportedMicro);
                var recipientImports = rows.Where(r => r.Owner == recipient).Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ImportedMicro);
                Assert.Equal(imports, donorImports + recipientImports);
                Console.WriteLine($"GA_NEXT_R241D_CLOSE freight_factor={freightFactor} ground_hops={tradeGroundHops} cycle={cycle} imports_micro={imports} food_imports_micro={foodImports} donor_imports_micro={donorImports} recipient_imports_micro={recipientImports} food_micro={food} goods_micro={sale.ProducedGoodsMicro} freight_scaled={sale.PhysicalFreightScaled} gross_scaled={sale.GrossSalesScaled} h_sum_micro={state.HumanEfficiency!.Records.Aggregate(BigInteger.Zero, (sum, r) => sum + r.EfficiencyMicro)} donor_cash_scaled={state.Treasury.Get(donor).CashScaled} recipient_cash_scaled={state.Treasury.Get(recipient).CashScaled} replay=true");
            }
            Assert.Equal(openingHash, hasher.Compute(opening));
            return;
        }
        if (calibrationWorkRate.HasValue)
        {
            bool sensitivity = calibrationFarmReference.HasValue;
            string tag = geographicOpportunity ? "GA_NEXT_R241E" : expansionCalibration ? "GA_NEXT_R241C" : sensitivity ? "GA_NEXT_R241B" : "GA_NEXT_R241A";
            ulong finalCycle = sensitivity ? 15UL : 9UL;
            // Compare actual competing uses of the same earned budget.
            // Keep starting cash, geography, work rate and actual earned-budget rule matched.
            var common = opening;
            for (ulong cycle = 1UL; cycle <= 3UL; cycle++)
                common = Close(common, cycle, 0, "calibration_common", automatic: true,
                    releaseToAutomatic: cycle == 1UL).Next;
            var commonHash = hasher.Compute(common);
            BigInteger earned = common.Treasury.Get(donor).CashScaled - opening.Treasury.Get(donor).CashScaled;
            Assert.True(earned.Sign > 0);
            rescueMoney = checked((ulong)BigInteger.Min(2_000_000UL,
                earned / (4 * GlobalArenaMoneyScale.FromMoneyMicro(1UL))));
            Assert.InRange(rescueMoney, 1UL, 2_000_000UL);
            Assert.True(GlobalArenaMoneyScale.FromMoneyMicro(rescueMoney) * 4 <= earned);
            Console.WriteLine($"{tag}_BUDGET freight_factor={freightFactor} work_rate_micro={constructionRate} money_micro={rescueMoney} earned_scaled={earned} road_base_reference_micro={roadBaseReference} road_reference_micro={naturalEdge.NaturalConstructionCostMoneyMicro!.Value} farm_reference_micro={farmReference}");
            var builder = common.Workers.Workers.Where(w => w.Owner == donor).OrderBy(w => w.Id.Value).First();
            foreach (string arm in expansionCalibration ? new[] { "control", "farm", "expand" } : new[] { "control", "road", "farm" })
            {
                var state = common;
                ulong priorWork = 0UL;
                for (ulong cycle = 4UL; cycle <= finalCycle; cycle++)
                {
                    var previous = state;
                    var previousCapital = previous.ProductiveInfrastructure.Read(farmTarget).ActivatedCapitalMoneyMicro;
                    var baseQuote = agriculture.Resolve(pair.Donor.Node, pair.Donor.Crop).WholeTurnOutput;
                    var profile = FoundationTechnicalProductionCatalog.For(crops[pair.Donor.Crop]) with
                    { ReferenceCapitalMoneyMicro = farmReference };
                    Assert.Equal(farmReference, previous.ProductiveInfrastructure.Read(farmTarget).ReferenceMoneyMicro);
                    var technical = FoundationTemporalEconomicTurnProjector.ResolveOpeningOutput(previous, builder,
                        pair.Donor.Node, PhysicalWorkerOccupation.Agriculture, (byte)pair.Donor.Crop, agriculture, minerals: minerals);
                    Assert.Equal(profile.Output(baseQuote, previousCapital), technical.WholeTurnOutput);
                    var close = Close(previous, cycle, 0, "calibration_" + arm, automatic: true,
                        fundRescue: arm == "road" && cycle == 4UL, fundFarm: arm == "farm" && cycle == 4UL,
                        moveExpansion: arm == "expand" && cycle == 4UL);
                    state = close.Next;
                    var sale = close.Sale;
                    var road = state.Transport.Edges.Single(e => e.Edge == rescueEdge);
                    var roadCapital = road.CommittedInvestmentMoneyMicro.GetValueOrDefault();
                    var farmCapital = state.ProductiveInfrastructure.Read(farmTarget).ActivatedCapitalMoneyMicro;
                    ulong work = 0UL, required = 0UL;
                    bool activated = false;
                    if (arm == "road")
                    {
                        var p = Assert.Single(state.Constructions.Projects, p => p.Edge == rescueEdge);
                        work = p.CompletedWorkMicro; required = p.RequiredWorkMicro; activated = p.IsActivated;
                        Assert.Equal(activated ? rescueMoney : 0UL, roadCapital);
                        Assert.Equal(0UL, farmCapital);
                    }
                    else if (arm == "farm")
                    {
                        var p = Assert.Single(state.ProductiveInfrastructure.Projects, p => p.Target == farmTarget);
                        work = p.CompletedWorkMicro; required = p.RequiredWorkMicro; activated = p.IsActivated;
                        Assert.Equal(activated ? rescueMoney : 0UL, farmCapital);
                        Assert.Equal(0UL, roadCapital);
                    }
                    else
                    {
                        Assert.Equal(0UL, farmCapital);
                        Assert.Equal(0UL, roadCapital);
                    }
                    Assert.InRange(work, priorWork, required);
                    Assert.InRange(work - priorWork, 0UL, 1_000_000UL);
                    bool fundedArm = arm == "road" || arm == "farm";
                    Assert.Equal(fundedArm && work == required, activated);
                    var account = state.Treasury.Get(donor);
                    var debit = GlobalArenaMoneyScale.FromMoneyMicro(fundedArm ? rescueMoney : 0UL);
                    Assert.Equal(common.Treasury.Get(donor).TotalInfrastructureInvestmentScaled + debit,
                        account.TotalInfrastructureInvestmentScaled);
                    Assert.Equal(common.Treasury.Get(donor).CashScaled - debit +
                        account.TotalSettledEconomicIncomeScaled - common.Treasury.Get(donor).TotalSettledEconomicIncomeScaled,
                        account.CashScaled);
                    ulong cost = FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(road);
                    Assert.Equal(FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(naturalEdge, roadCapital), cost);
                    var rows = sale.AuditedLocalEconomics!.Rows.Where(r => r.Commodity.Commodity.Value is >= 3U and <= 8U).ToArray();
                    var foodOutput = rows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ProducedMicro);
                    var imports = rows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ImportedMicro);
                    var h = state.HumanEfficiency!.Records;
                    Console.WriteLine($"{tag}_CLOSE freight_factor={freightFactor} work_rate_micro={constructionRate} road_base_reference_micro={roadBaseReference} road_reference_micro={naturalEdge.NaturalConstructionCostMoneyMicro!.Value} farm_reference_micro={farmReference} arm={arm} cycle={cycle} money_micro={(fundedArm ? rescueMoney : 0UL)} work_micro={work} required_work_micro={required} work_this_close_micro={work - priorWork} activated={(activated ? 1 : 0)} road_capital_micro={roadCapital} farm_capital_micro={farmCapital} freight_cost_micro={cost} farm_opening_quote_micro={technical.WholeTurnOutput} food_micro={foodOutput} imports_micro={imports} goods_micro={sale.ProducedGoodsMicro} donor_cash_scaled={account.CashScaled} donor_credit_scaled={sale.Credits.Single(c => c.Civilization == donor).CashCreditScaled} donor_income_since_fork_scaled={account.TotalSettledEconomicIncomeScaled - common.Treasury.Get(donor).TotalSettledEconomicIncomeScaled} gross_scaled={sale.GrossSalesScaled} freight_scaled={sale.PhysicalFreightScaled} h_sum_micro={h.Aggregate(BigInteger.Zero, (sum, row) => sum + row.EfficiencyMicro)} zero_h={h.Count(row => row.EfficiencyMicro.IsZero)} replay=true");
                    if (geographicOpportunity)
                    {
                        var donorFoodRows = rows.Where(r => r.Owner == donor).ToArray();
                        var recipientFoodRows = rows.Where(r => r.Owner == recipient).ToArray();
                        var donorFood = donorFoodRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ProducedMicro);
                        var recipientFood = recipientFoodRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ProducedMicro);
                        Assert.Equal(foodOutput, donorFood + recipientFood);
                        Console.WriteLine($"GA_NEXT_R241E_REGION freight_factor={freightFactor} farm_reference_micro={farmReference} arm={arm} cycle={cycle} donor_food_micro={donorFood} recipient_food_micro={recipientFood} donor_received_micro={donorFoodRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ReceivedMicro)} recipient_received_micro={recipientFoodRows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ReceivedMicro)} donor_h_micro={h.Where(r => r.Owner == donor).Aggregate(BigInteger.Zero, (sum, r) => sum + r.EfficiencyMicro)} recipient_h_micro={h.Where(r => r.Owner == recipient).Aggregate(BigInteger.Zero, (sum, r) => sum + r.EfficiencyMicro)}");
                    }
                    priorWork = work;
                    if (cycle == finalCycle && fundedArm)
                        Assert.True(activated);
                    if (cycle == finalCycle && arm == "expand")
                        Assert.Equal(expansionTarget, state.Workers.Workers.Single(w => w.Id == builder.Id).TacticalTileId);
                }
                Assert.Equal(commonHash, hasher.Compute(common));
            }
            Assert.Equal(openingHash, hasher.Compute(opening));
            return;
        }
        if (fractionalInheritance)
        {
            // Actual scarce food, not an injected H. All workers farm;
            // reduce the technical crop reference only in this QA fixture.
            var birthPhase = new FoundationTemporalCollectiveTurnPhase(world, incidence,
                new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), market, fine, signature,
                persistentMoneyMicroPerWholeWork: constructionRate, agriculture: agriculture,
                enableDemographicGrowth: true, enableExperimentalAutomaticBase: true,
                enableLocalPriceAllocation: true, enableDefaultAutomaticBase: true,
                enableExclusiveNodeLabor: true, minerals: minerals, automaticBirths: true);
            var state = opening;
            int replaced = 0;
            int changed = 0;
            for (ulong cycle = 1UL; cycle <= 5UL; cycle++)
            {
                var previous = state;
                var context = new SimulationContext(new TurnNumber(cycle), new SimulationSeed(712UL));
                var before = hasher.Compute(previous);
                var census = previous.Workers.Workers.ToDictionary(w => w.Id);
                var prior = previous.HumanEfficiency!;
                var commands = census.Values.OrderBy(w => w.Id.Value).Select((w, i) =>
                    (ISimulationCommand)new FoundationPersistentOrderEditCommand(
                        new CommandId(context.Turn, (ulong)i + 1UL),
                        new FoundationPersistentOrderEdit(w.Owner, w.Id,
                            FoundationPersistentOrderEditKind.SetBaseActivity,
                            BaseActivity: new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Manual,
                                PhysicalWorkerOccupation.Agriculture, (byte)byOwner[w.Owner].Crop)))).ToArray();
                var result = birthPhase.Resolve(new TurnResolutionInput(previous, commands, context), previous);
                state = result.ResultingWorldState;
                var sale = Assert.Single(result.Events.OfType<FoundationTemporalSalesSettledEvent>());
                var timeline = Assert.Single(result.Events.OfType<FoundationPersistentWorkerTurnEvent>());
                var birth = Assert.IsType<FoundationPhysicalBirthBatchEvent>(result.Events.Last());
                var ledger = state.HumanEfficiency!;
                var food = sale.FoodIntake!;
                Assert.Equal(cycle, ledger.SourceCycle);
                Assert.Equal(38U, hasher.Compute(state).FormatVersion);
                Assert.True(ledger.Records.Select(r => r.Worker).ToHashSet().SetEquals(census.Keys));
                Assert.Equal(census.Count * 6, food.Count);
                Assert.Equal(census.Count + birth.Newborns.Count, state.Workers.Workers.Count);
                Assert.All(timeline.Slices.GroupBy(s => s.Worker), g =>
                    Assert.Equal(1_000_000L, g.Sum(s => (long)s.DurationMicro)));
                Assert.Equal(sale.GrossSalesScaled, sale.TotalCivilizationCreditsScaled + sale.PhysicalFreightScaled);
                Assert.Equal(before, hasher.Compute(previous));
                Assert.Equal(hasher.Compute(state),
                    hasher.Compute(birthPhase.ReplayPersistentJournal(previous, result.EventLog, context)));
                foreach (var row in ledger.Records)
                {
                    var reading = FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,
                        food.Where(f => f.Worker == row.Worker).Select(f =>
                            new FoundationRootNutritionInput(f.Commodity, f.ConsumedMicro, 1_000_000UL)), 11UL, 25UL);
                    Assert.Equal(reading.EfficiencyMicro, row.EfficiencyMicro);
                }
                var quantum = FoundationProductionQuantumAudit.Evaluate(previous, timeline.Slices, agriculture,
                    minerals, food, sale.ProducedGoodsMicro);
                Assert.True(quantum.WorldFoodMicro > 0);
                foreach (var old in prior.Inherited)
                {
                    var child = census[old.Worker];
                    Assert.Equal(old.EfficiencyMicro, prior.ReadProductionEfficiency(child, cycle - 1UL));
                    var actual = ledger.Records.Single(r => r.Worker == child.Id);
                    Assert.DoesNotContain(ledger.Inherited, r => r.Worker == child.Id);
                    Assert.Equal(actual.EfficiencyMicro, ledger.ReadProductionEfficiency(child, cycle));
                    replaced++;
                    if (actual.EfficiencyMicro != old.EfficiencyMicro) changed++;
                }
                Assert.Equal(cycle == 1UL ? 0 : 2, birth.Newborns.Count);
                Assert.Equal(birth.Newborns.Count, ledger.Inherited.Count);
                var parents = birth.SelectedParents!;
                for (int i = 0; i < birth.Newborns.Count; i++)
                {
                    var child = birth.Newborns[i];
                    var inherited = ledger.Inherited.Single(r => r.Worker == child.Id);
                    var origin = ledger.Records.Single(r => r.Worker == parents[i]);
                    Assert.Equal(origin.Worker, inherited.Origin);
                    Assert.Equal(origin.Owner, child.Owner);
                    Assert.Equal(origin.EfficiencyMicro, inherited.EfficiencyMicro);
                    Assert.True(inherited.EfficiencyMicro > 0 && inherited.EfficiencyMicro < 1_000_000);
                    Assert.Equal(inherited.EfficiencyMicro, ledger.ReadProductionEfficiency(child, cycle));
                    Assert.DoesNotContain(timeline.Slices, s => s.Worker == child.Id);
                    Assert.DoesNotContain(food, f => f.Worker == child.Id);
                    Assert.Empty(state.WorkerOrders.Queues.Single(q => q.Worker == child.Id).Orders);
                    // A different, valid same-owner worker is not the selected origin.
                    var wrong = parents.ToArray();
                    wrong[i] = census.Values.Where(w => w.Owner == child.Owner && w.Id != parents[i])
                        .OrderBy(w => w.Id.Value).First().Id;
                    var forged = birth with { SelectedParents = wrong };
                    var log = new SimulationEventLog(result.EventLog.Entries.Select((e, j) =>
                        new SimulationEventLogEntry(checked((ulong)j + 1UL),
                            e.Event is FoundationPhysicalBirthBatchEvent ? forged : e.Event, true, true)).ToArray());
                    Assert.Throws<InvalidOperationException>(() =>
                        birthPhase.ReplayPersistentJournal(previous, log, context));
                }
                var template = census.Values.First();
                var unknown = new PhysicalWorkerRuntimeRecord(
                    new PhysicalWorkerId(checked(state.Workers.Workers.Max(w => w.Id.Value) + 1UL)),
                    template.Owner, template.CellId, template.Commodity, template.OutputMicroPerTurn,
                    PhysicalWorkerActivity.Other, tacticalTileId: template.TacticalTileId,
                    occupation: PhysicalWorkerOccupation.Unassigned, birthWaitTurns: 0UL);
                Assert.Throws<InvalidOperationException>(() => ledger.ReadProductionEfficiency(unknown, cycle));
                Assert.Throws<InvalidOperationException>(() =>
                    ledger.ReadProductionEfficiency(template, cycle - 1UL));
                Console.WriteLine($"GA_NEXT_R240N64_CLOSE cycle={cycle} opening={census.Count} inherited={ledger.Inherited.Count} min_inherited_micro={ledger.Inherited.Select(r => r.EfficiencyMicro).DefaultIfEmpty(BigInteger.Zero).Min()} max_inherited_micro={ledger.Inherited.Select(r => r.EfficiencyMicro).DefaultIfEmpty(BigInteger.Zero).Max()} replaced_total={replaced} changed_total={changed} food_micro={quantum.WorldFoodMicro} replay=true");
            }
            Assert.Equal(6, replaced);
            Assert.True(changed > 0);
            Assert.Equal(openingHash, hasher.Compute(opening));
            return;
        }
        var baseline = Close(opening, 1UL, 6, "common");
        Assert.True(Food(baseline.Sale) > 0);
        Assert.All(baseline.Next.HumanEfficiency!.Records, r => Assert.True(r.EfficiencyMicro.Sign > 0));

        // Five closes with progressively reduced agricultural labor, then
        // four restored closes. No required terminal or recovery outcome.
        int[] stressFarmers = budgetedRescue
            ? new[] { 4, 2, 1, 1, 1, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6 }
            : new[] { 4, 2, 1, 1, 1, 6, 6, 6, 6 };
        var control = baseline;
        var stress = baseline;
        var rescue = baseline;
        var earlyAuto = baseline;
        var lateAuto = baseline;
        var demographicFork = baseline;
        for (int i = 0; i < stressFarmers.Length; i++)
        {
            ulong cycle = (ulong)i + 2UL;
            control = Close(control.Next, cycle, 6, "control");
            stress = Close(stress.Next, cycle, stressFarmers[i], "stress");
            Assert.True(Food(control.Sale) > 0);
            Assert.All(control.Next.HumanEfficiency!.Records, r => Assert.True(r.EfficiencyMicro.Sign > 0));
            if (cycle == 2UL)
                Assert.True(Food(stress.Sale) < Food(control.Sale));
            if (demographicRecovery && cycle == 6UL)
                demographicFork = stress;
            if (automaticRecovery)
            {
                if (cycle == 3UL) earlyAuto = stress;
                if (cycle == 6UL) lateAuto = stress;
                if (cycle >= 4UL)
                    earlyAuto = Close(earlyAuto.Next, cycle, 0, "early_auto",
                        automatic: true, releaseToAutomatic: cycle == 4UL);
                if (cycle >= 7UL)
                    lateAuto = Close(lateAuto.Next, cycle, 0, "late_auto",
                        automatic: true, releaseToAutomatic: cycle == 7UL);
            }
            if (!logisticRescue && !budgetedRescue) continue;
            if (cycle == 6UL)
            {
                Assert.All(stress.Next.HumanEfficiency!.Records.Where(r => r.Owner == recipient),
                    r => Assert.True(r.EfficiencyMicro.IsZero));
                rescue = stress;
                if (budgetedRescue)
                {
                    // No new money: spend at most 25% of the accumulated net
                    // cash above the shared opening treasury, capped at six
                    // money units (six full work-turns at the fixture rate).
                    BigInteger earned = rescue.Next.Treasury.Get(donor).CashScaled -
                        opening.Treasury.Get(donor).CashScaled;
                    Assert.True(earned.Sign > 0);
                    BigInteger microScale = GlobalArenaMoneyScale.FromMoneyMicro(1UL);
                    rescueMoney = checked((ulong)BigInteger.Min(6_000_000UL, earned / (4 * microScale)));
                    Assert.InRange(rescueMoney, 1UL, 6_000_000UL);
                    Assert.True(GlobalArenaMoneyScale.FromMoneyMicro(rescueMoney) * 4 <= earned);
                    Console.WriteLine($"GA_NEXT_R240N56_BUDGET cycle=6 earned_scaled={earned} investment_micro={rescueMoney} rate_micro={constructionRate} projected_cost_micro={FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(naturalEdge, rescueMoney)}");
                }
            }
            if (cycle < 7UL) continue;
            var previouslyZero = rescue.Next.HumanEfficiency!.Records.Where(r => r.Owner == recipient)
                .All(r => r.EfficiencyMicro.IsZero);
            rescue = Close(rescue.Next, cycle, 6, "rescue", fundRescue: cycle == 7UL);
            Assert.All(stress.Next.HumanEfficiency!.Records.Where(r => r.Owner == recipient),
                r => Assert.True(r.EfficiencyMicro.IsZero));
            var local = rescue.Sale.AuditedLocalEconomics!.Read(recipient, pair.Recipient.Node)!
                .Where(r => r.Commodity.Value is >= 3U and <= 8U).ToArray();
            var localH = rescue.Next.HumanEfficiency!.Records.Where(r => r.Owner == recipient).ToArray();
            Assert.Equal(3, localH.Length);
            BigInteger imports = local.Aggregate(BigInteger.Zero, (sum, row) => sum + row.ImportedMicro);
            BigInteger produced = local.Aggregate(BigInteger.Zero, (sum, row) => sum + row.ProducedMicro);
            Console.WriteLine($"GA_NEXT_R240N55_RESCUE cycle={cycle} imports_micro={imports} output_micro={produced} zero_h={localH.Count(r => r.EfficiencyMicro.IsZero)} replay=true");
            if (previouslyZero)
            {
                Assert.Equal(BigInteger.Zero, produced);
                Assert.Equal(imports, rescue.Sale.FoodIntake!.Where(f => localH.Select(r => r.Worker).Contains(f.Worker))
                    .Aggregate(BigInteger.Zero, (sum, f) => sum + f.ConsumedMicro));
                if (localH.Any(r => r.EfficiencyMicro.Sign > 0))
                    Assert.True(imports > 0);
            }
            if (!budgetedRescue && !calibrationWorkRate.HasValue)
            {
                if (cycle == 9UL)
                    Assert.All(localH, r => Assert.True(r.EfficiencyMicro.Sign > 0));
                if (cycle == 10UL)
                    Assert.True(produced > 0);
            }
            else
            {
                var project = Assert.Single(rescue.Next.Constructions.Projects, p => p.Edge == rescueEdge);
                var edge = rescue.Next.Transport.Edges.Single(e => e.Edge == rescueEdge);
                ulong cost = FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(edge);
                Assert.Equal(project.IsActivated ? rescueMoney : 0UL, edge.CommittedInvestmentMoneyMicro.GetValueOrDefault());
                Assert.Equal(FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(naturalEdge,
                    project.IsActivated ? rescueMoney : 0UL), cost);
                Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(rescueMoney), rescue.Next.Treasury.Get(donor).TotalInfrastructureInvestmentScaled);
                Assert.Equal(0UL, stress.Next.Transport.Edges.Single(e => e.Edge == rescueEdge).CommittedInvestmentMoneyMicro.GetValueOrDefault());
                if (!project.IsActivated)
                    Assert.All(localH, r => Assert.True(r.EfficiencyMicro.IsZero));
                Console.WriteLine($"GA_NEXT_R240N56_CLOSE cycle={cycle} required_work_micro={project.RequiredWorkMicro} completed_work_micro={project.CompletedWorkMicro} activated={(project.IsActivated ? 1 : 0)} cost_micro={cost} imports_micro={imports} output_micro={produced} h_sum_micro={localH.Aggregate(BigInteger.Zero, (sum, r) => sum + r.EfficiencyMicro)} zero_h={localH.Count(r => r.EfficiencyMicro.IsZero)} donor_cash_scaled={rescue.Next.Treasury.Get(donor).CashScaled} replay=true");
                if (cycle == 16UL)
                    Assert.True(project.IsActivated);
            }
        }
        if (demographicRecovery)
        {
            // Controlled fork: birth policy disabled through the induced
            // scarcity, then enabled with the already initialized zero-based
            // waiting counters. No worker or nutrition record injected.
            var frozen = demographicFork.Next;
            var frozenHash = hasher.Compute(frozen);
            Assert.Equal(6, frozen.Workers.Workers.Count);
            Assert.All(frozen.HumanEfficiency!.Records.Where(r => r.Owner == recipient),
                r => Assert.True(r.EfficiencyMicro.IsZero));
            Assert.All(frozen.Workers.Workers, w => Assert.Equal(0UL, w.BirthWaitTurns!.Value));
            var originalRecipient = frozen.Workers.Workers.Where(w => w.Owner == recipient)
                .Select(w => w.Id).ToHashSet();
            Assert.Equal(3, originalRecipient.Count);
            var birthPhase = new FoundationTemporalCollectiveTurnPhase(world, incidence,
                new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), market, fine, signature,
                persistentMoneyMicroPerWholeWork: constructionRate, agriculture: agriculture,
                enableDemographicGrowth: true, enableExperimentalAutomaticBase: true,
                enableLocalPriceAllocation: true, enableDefaultAutomaticBase: true,
                enableExclusiveNodeLabor: true, minerals: minerals,
                inventoryDemandPolicy: FoundationInventoryDemandPolicy.CreateCandidate(), automaticBirths: true);
            var fixedState = frozen;
            var growing = frozen;
            for (ulong cycle = 7UL; cycle <= 12UL; cycle++)
            {
                fixedState = Close(fixedState, cycle, 0, "birth_fixed", automatic: true,
                    releaseToAutomatic: cycle == 7UL).Next;
                Assert.All(fixedState.HumanEfficiency!.Records.Where(r => r.Owner == recipient),
                    r => Assert.True(r.EfficiencyMicro.IsZero));

                var context = new SimulationContext(new TurnNumber(cycle), new SimulationSeed(712UL));
                var previous = growing;
                var before = hasher.Compute(previous);
                var census = previous.Workers.Workers.ToDictionary(w => w.Id);
                var prior = previous.HumanEfficiency!;
                var priorIds = prior.Records.Select(r => r.Worker).ToHashSet();
                var bootstrap = census.Values.Where(w => !priorIds.Contains(w.Id)).Select(w => w.Id).ToHashSet();
                if (inheritedRecovery)
                {
                    Assert.True(prior.Inherited.Select(r => r.Worker).ToHashSet().SetEquals(bootstrap));
                    Assert.Equal(38U, hasher.Compute(previous).FormatVersion);
                    foreach (var row in prior.Inherited)
                    {
                        Assert.Equal(prior.Records.Single(r => r.Worker == row.Origin).EfficiencyMicro, row.EfficiencyMicro);
                        Assert.Equal(row.EfficiencyMicro, prior.ReadProductionEfficiency(census[row.Worker], cycle - 1UL));
                    }
                }
                else
                    Assert.All(census.Values.Where(w => bootstrap.Contains(w.Id)), w =>
                        Assert.Equal(new BigInteger(1_000_000), prior.ReadProductionEfficiency(w, cycle - 1UL)));
                var commands = cycle == 7UL ? census.Values.OrderBy(w => w.Id.Value).Select((w, i) =>
                    (ISimulationCommand)new FoundationPersistentOrderEditCommand(
                        new CommandId(context.Turn, (ulong)i + 1UL),
                        new FoundationPersistentOrderEdit(w.Owner, w.Id,
                            FoundationPersistentOrderEditKind.SetBaseActivity,
                            BaseActivity: new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Automatic)))).ToArray()
                    : Array.Empty<ISimulationCommand>();
                var result = birthPhase.Resolve(new TurnResolutionInput(previous, commands, context), previous);
                growing = result.ResultingWorldState;
                var sale = Assert.Single(result.Events.OfType<FoundationTemporalSalesSettledEvent>());
                var timeline = Assert.Single(result.Events.OfType<FoundationPersistentWorkerTurnEvent>());
                var birth = Assert.IsType<FoundationPhysicalBirthBatchEvent>(result.Events.Last());
                Assert.IsType<FoundationTemporalSalesSettledEvent>(result.Events.Reverse().Skip(1).First());
                var ledger = growing.HumanEfficiency!;
                var food = sale.FoodIntake!;
                Assert.Equal(cycle, ledger.SourceCycle);
                Assert.Equal(cycle, growing.Treasury.LastSettledEconomicCycleOrdinal);
                Assert.Equal(census.Count, ledger.Records.Count);
                Assert.True(ledger.Records.Select(r => r.Worker).ToHashSet().SetEquals(census.Keys));
                Assert.Equal(census.Count + birth.Newborns.Count, growing.Workers.Workers.Count);
                Assert.Equal(census.Count * 6, food.Count);
                Assert.True(timeline.Slices.Select(s => s.Worker).ToHashSet().SetEquals(census.Keys));
                Assert.All(timeline.Slices.GroupBy(s => s.Worker), g =>
                    Assert.Equal(1_000_000L, g.Sum(s => (long)s.DurationMicro)));
                Assert.Equal(sale.GrossSalesScaled, sale.TotalCivilizationCreditsScaled + sale.PhysicalFreightScaled);
                Assert.Equal(hasher.Compute(growing),
                    hasher.Compute(birthPhase.ReplayPersistentJournal(previous, result.EventLog, context)));
                Assert.Equal(before, hasher.Compute(previous));
                Assert.Equal(frozenHash, hasher.Compute(frozen));
                foreach (var row in ledger.Records)
                {
                    var expected = FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,
                        food.Where(f => f.Worker == row.Worker).Select(f =>
                            new FoundationRootNutritionInput(f.Commodity, f.ConsumedMicro, 1_000_000UL)), 11UL, 25UL);
                    Assert.Equal(expected.EfficiencyMicro, row.EfficiencyMicro);
                }
                foreach (var child in birth.Newborns)
                {
                    Assert.DoesNotContain(ledger.Records, r => r.Worker == child.Id);
                    Assert.DoesNotContain(timeline.Slices, s => s.Worker == child.Id);
                    Assert.Equal(child.TacticalTileId, child.NatalNode);
                    Assert.Equal(0UL, child.BirthWaitTurns!.Value);
                }
                if (inheritedRecovery)
                {
                    Assert.Equal(38U, hasher.Compute(growing).FormatVersion);
                    Assert.Equal(birth.Newborns.Count, ledger.Inherited.Count);
                    var parents = birth.SelectedParents!;
                    for (int i = 0; i < birth.Newborns.Count; i++)
                    {
                        var child = birth.Newborns[i];
                        var parent = ledger.Records.Single(r => r.Worker == parents[i]);
                        var inherited = ledger.Inherited.Single(r => r.Worker == child.Id);
                        Assert.Equal(parent.Worker, inherited.Origin);
                        Assert.Equal(parent.Owner, child.Owner);
                        Assert.Equal(parent.EfficiencyMicro, inherited.EfficiencyMicro);
                        Assert.Equal(parent.EfficiencyMicro, ledger.ReadProductionEfficiency(child, cycle));
                        Assert.Empty(growing.WorkerOrders.Queues.Single(q => q.Worker == child.Id).Orders);
                    }
                    Assert.DoesNotContain(ledger.Inherited, r => bootstrap.Contains(r.Worker));
                    Assert.All(bootstrap, id => Assert.Contains(ledger.Records, r => r.Worker == id));
                    if (cycle >= 8UL)
                    {
                        Assert.True(ledger.Inherited.Single(r => r.Owner == donor).EfficiencyMicro > 1_000_000);
                        Assert.True(ledger.Inherited.Single(r => r.Owner == recipient).EfficiencyMicro.IsZero);
                        // Forged parent association must not survive the authoritative replay.
                        var forged = birth with { SelectedParents = parents.Reverse().ToArray() };
                        var log = new SimulationEventLog(result.EventLog.Entries.Select((e, i) =>
                            new SimulationEventLogEntry(checked((ulong)i + 1UL),
                                e.Event is FoundationPhysicalBirthBatchEvent ? forged : e.Event, true, true)).ToArray());
                        Assert.Throws<InvalidOperationException>(() => birthPhase.ReplayPersistentJournal(previous, log, context));
                    }
                }
                Assert.Equal(cycle == 7UL ? 0 : 2, birth.Newborns.Count);
                if (cycle >= 8UL)
                    Assert.Single(birth.Newborns, w => w.Owner == recipient);
                var quantum = FoundationProductionQuantumAudit.Evaluate(previous, timeline.Slices, agriculture,
                    minerals, food, sale.ProducedGoodsMicro);
                var local = sale.AuditedLocalEconomics!.Rows.Where(r => r.Owner == recipient &&
                    r.Commodity.Commodity.Value is >= 3U and <= 8U).ToArray();
                BigInteger output = local.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ProducedMicro);
                BigInteger imports = local.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ImportedMicro);
                var recipientOpening = census.Values.Where(w => w.Owner == recipient).ToArray();
                var localIds = recipientOpening.Select(w => w.Id).ToHashSet();
                var intake = food.Where(f => localIds.Contains(f.Worker)).Aggregate(BigInteger.Zero, (sum, f) => sum + f.ConsumedMicro);
                Assert.Equal(intake, local.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Commodity.ReceivedMicro));
                var legacyRecords = ledger.Records.Where(r => originalRecipient.Contains(r.Worker)).ToArray();
                if (cycle <= 8UL || inheritedRecovery)
                {
                    Assert.Equal(BigInteger.Zero, output);
                    Assert.All(legacyRecords, r => Assert.True(r.EfficiencyMicro.IsZero));
                }
                if (inheritedRecovery)
                {
                    Assert.Equal(BigInteger.Zero, imports);
                    Assert.Equal(BigInteger.Zero, intake);
                    Assert.All(ledger.Records.Where(r => r.Owner == recipient), r => Assert.True(r.EfficiencyMicro.IsZero));
                    Console.WriteLine($"GA_NEXT_R240N63_CLOSE cycle={cycle} opening={census.Count} newborns={birth.Newborns.Count} inherited={ledger.Inherited.Count} inherited_zero={ledger.Inherited.Count(r => r.EfficiencyMicro.IsZero)} inherited_above_one={ledger.Inherited.Count(r => r.EfficiencyMicro > 1_000_000)} recipient_food_micro={output} recipient_imports_micro={imports} original_zero_h={legacyRecords.Count(r => r.EfficiencyMicro.IsZero)} replay=true");
                }
                Console.WriteLine($"GA_NEXT_R240N62_CLOSE cycle={cycle} opening={census.Count} newborns={birth.Newborns.Count} recipient_opening={recipientOpening.Length} recipient_bootstrap={recipientOpening.Count(w => bootstrap.Contains(w.Id))} recipient_births={birth.Newborns.Count(w => w.Owner == recipient)} recipient_food_micro={output} recipient_imports_micro={imports} recipient_intake_micro={intake} original_zero_h={legacyRecords.Count(r => r.EfficiencyMicro.IsZero)} original_h_sum_micro={legacyRecords.Aggregate(BigInteger.Zero, (sum, r) => sum + r.EfficiencyMicro)} world_food_micro={quantum.WorldFoodMicro} replay=true");
            }
        }
        Assert.Equal(openingHash, hasher.Compute(opening));
    }

}
