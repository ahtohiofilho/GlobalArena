using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationRiverCalibrationTests
{
    [Theory]
    [InlineData(20261012UL)]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void R243GRiverThresholdSensitivityPreservesProceduralDrainage(ulong seed)
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(seed),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var boundary = FoundationFineBoundaryHydrology.Generate(
            FoundationFineHydrology.Generate(world, incidence, fine));
        var raw = boundary.Edges.ToArray();
        var vertices = boundary.Vertices.ToDictionary(v => v.Vertex);
        int profiles = 0;
        foreach (long riverMin in new[] { 500_000L, 1_000_000L, 1_500_000L, 2_000_000L })
        foreach (long navMin in new[] { riverMin, riverMin * 3 / 2, riverMin * 2 })
        {
            int lastNav = -1, lastCanon = -1;
            foreach (long maxDrop in new[] { 100_000L, 200_000L, 400_000L })
            {
                var thresholds = new FoundationFineRiverThresholds(riverMin, navMin, maxDrop);
                var result = FoundationFineRiverClassification.Generate(boundary, thresholds);
                var repeated = FoundationFineRiverClassification.Generate(boundary, thresholds);
                Assert.Equal(boundary.SourceIdentity, result.SourceIdentity);
                Assert.Equal(raw, result.Readings.Select(r => r.Flow).ToArray());
                Assert.Equal(result.Readings.ToArray(), repeated.Readings.ToArray());
                var readings = result.Readings;
                var canon = readings.Where(r => r.Kind != FoundationFineRiverKind.NotCanonized).ToArray();
                var nav = readings.Where(r => r.Kind == FoundationFineRiverKind.NavigableCandidate).ToArray();
                var outgoing = readings.ToDictionary(r => r.Flow.From);
                var navOutgoing = nav.ToDictionary(r => r.Flow.From);
                int highFlow = 0, coastCanon = 0, coastNav = 0, interruptions = 0, longest = 0;
                foreach (var r in readings)
                {
                    long flow = r.Flow.FlowRaw;
                    long drop = r.DropSumRaw;
                    Assert.Equal(vertices[r.Flow.From].ElevationSumRaw - vertices[r.Flow.To].ElevationSumRaw, drop);
                    var expected = flow < riverMin ? FoundationFineRiverKind.NotCanonized :
                        flow >= navMin && drop <= maxDrop ? FoundationFineRiverKind.NavigableCandidate :
                        FoundationFineRiverKind.River;
                    Assert.Equal(expected, r.Kind);
                    if (flow >= navMin) highFlow++;
                    bool coast = vertices[r.Flow.To].Kind == FoundationBoundaryHydrologyVertexKind.CoastalOutlet;
                    if (r.Kind != FoundationFineRiverKind.NotCanonized)
                    {
                        if (coast) coastCanon++;
                        if (outgoing.TryGetValue(r.Flow.To, out var next))
                        {
                            Assert.True(next.Flow.FlowRaw >= flow);
                            Assert.NotEqual(FoundationFineRiverKind.NotCanonized, next.Kind);
                        }
                    }
                    if (r.Kind != FoundationFineRiverKind.NavigableCandidate) continue;
                    if (coast) coastNav++;
                    if (outgoing.TryGetValue(r.Flow.To, out var downstream) &&
                        downstream.Kind != FoundationFineRiverKind.NavigableCandidate)
                    {
                        // Accumulated flow cannot decrease here; the interruption
                        // must be explained by the independent drop criterion.
                        Assert.True(downstream.Flow.FlowRaw >= navMin);
                        Assert.True(downstream.DropSumRaw > maxDrop);
                        interruptions++;
                    }
                    int length = 1;
                    var end = r.Flow.To;
                    while (navOutgoing.TryGetValue(end, out var step))
                    {
                        length++;
                        Assert.True(length <= nav.Length, "Cycle in downhill navigation candidates");
                        end = step.Flow.To;
                    }
                    longest = Math.Max(longest, length);
                }
                Assert.True(nav.Length <= highFlow && highFlow <= canon.Length);
                Assert.True(nav.Length >= lastNav);
                if (lastCanon >= 0) Assert.Equal(lastCanon, canon.Length);
                lastNav = nav.Length;
                lastCanon = canon.Length;
                profiles++;
                Console.WriteLine($"GA_NEXT_R243G_PROFILE seed={seed} river_min={riverMin} nav_min={navMin} drop_max={maxDrop} canonical={canon.Length} nonnav={canon.Length-nav.Length} navigable={nav.Length} high_flow={highFlow} drop_excluded={highFlow-nav.Length} coast_canonical={coastCanon} coast_navigable={coastNav} interruptions={interruptions} longest_chain={longest}");
            }
        }
        Assert.Equal(36, profiles);
        Assert.Equal(raw, boundary.Edges.ToArray());
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
        Console.WriteLine($"GA_NEXT_R243G_PASS seed={seed} profiles={profiles} raw_edges={raw.Length} state_preserved=true");
    }
}
