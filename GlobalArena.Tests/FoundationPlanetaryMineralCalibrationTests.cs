using System.Diagnostics;
using System.Globalization;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

/// <summary>Read-only statistical calibration. Normal regression runs one
/// seed per resolution; the dedicated workflow runs four fixed 50-seed shards.
/// No economic, political or mineral balance assumption can modify a world.</summary>
public sealed class FoundationPlanetaryMineralCalibrationTests
{
    private readonly ITestOutputHelper _output;
    public FoundationPlanetaryMineralCalibrationTests(ITestOutputHelper output) => _output = output;

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void R238D3AuditSignedPlanets(int coarseM)
    {
        string? configured = Environment.GetEnvironmentVariable("GA_NEXT_R238D3_SHARD");
        string? output = Environment.GetEnvironmentVariable("GA_NEXT_R238D3_OUTPUT");
        int shard = 0, worlds = 1;
        if (configured is not null)
        {
            Assert.True(int.TryParse(configured, out shard) && shard >= 0 && shard < 4);
            Assert.False(string.IsNullOrWhiteSpace(output));
            worlds = 50;
        }
        int fineM = coarseM * 6;
        var mineralRows = new List<string>
        {
            "seed,fine,mineral,land_tiles,geological_tiles,emerged,submerged,sea_ice,frozen_land,emerged_foci,components,largest_component,land_area_pico,total_area_pico,land_grade_sum,land_grade_max,founder1_distance,founder2_distance"
        };
        var worldRows = new List<string>
        {
            "seed,fine,nodes,land_tiles,missing,empty_land,multi_land,max_multiplicity,founder1_surface,founder2_surface,projection_ms"
        };
        int[] missingHistogram = new int[13];
        for (int index = 0; index < worlds; index++)
        {
            ulong seed = 20261012UL + (ulong)(shard * 50 + index);
            var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
                new WorldGenerationRequest(new WorldSeed(seed), WorldGenerationVersion.Initial,
                    new GoldbergParameters(coarseM, 0)), workersPerCivilization: 1);
            var fine = FoundationFineFirstPhysicalGeography.Generate(demo.Session.GeneratedWorld, demo.Incidence);
            var field = FoundationPlanetaryMineralField.Generate(seed);
            var timer = Stopwatch.StartNew();
            var projection = FoundationPlanetaryMineralTileProjection.Build(field, fine, demo.Incidence);
            timer.Stop();
            int count = projection.NodeCount;
            Assert.Equal(10 * fineM * fineM + 2, count);
            var surface = Enumerable.Range(0, count).Select(fine.SurfaceAtIndex).ToArray();
            bool[] land = surface.Select(s => s == FoundationFineSurfaceKind.Land).ToArray();
            int landCount = land.Count(x => x);
            Assert.Equal(fine.LandTileCount, landCount);
            var neighbors = demo.Incidence.FineTopology.Cells.Select(c => c.AdjacentCellIds
                .Select(id => checked((int)id.Value - 1)).ToArray()).ToArray();
            // Actual QA founder positions, not invented political territory.
            // The fine-first promotion preserves these physical identities.
            var founders = demo.Snapshot.Workers.Workers.OrderBy(w => w.Owner.Value).ToArray();
            Assert.Equal(2, founders.Length);
            int[] homes = founders.Select(w => checked((int)w.TacticalTileId!.Value.FineStrategicCellId.Value - 1)).ToArray();
            int[][] distances = homes.Select(h => GroundDistances(h, fine, neighbors)).ToArray();
            var foci = projection.Contributions.GroupBy(c => c.Mineral).ToDictionary(g => g.Key, g => g.ToArray());
            int[] multiplicity = new int[count];
            int absent = 0;
            foreach (var p in FoundationPlanetaryMineralField.Profiles)
            {
                var rows = foci[p.Id];
                var expectedFoci = field.Foci.Where(f => f.Mineral == p.Id).ToArray();
                Assert.Equal(p.FocusCount, rows.Select(r => r.FocusOrdinal).Distinct().Count());
                foreach (var f in expectedFoci)
                    Assert.Equal((long)f.EnvelopeAreaMicro * p.SpatialFillPermille * 1000L,
                        rows.Where(r => r.FocusOrdinal == f.Ordinal).Sum(r => r.AreaPico));
                int emerged = 0, submerged = 0, ice = 0, frozen = 0, peak = 0;
                long landArea = 0, totalArea = 0, gradeSum = 0;
                var occupied = new bool[count];
                int[] nearest = { int.MaxValue, int.MaxValue };
                for (int i = 0; i < count; i++)
                {
                    var raw = projection.GetGeological(i, p.Id);
                    var access = projection.GetTerrestrial(i, p.Id);
                    Assert.Equal(land[i] ? raw : default, access);
                    totalArea += raw.AreaPico;
                    if (raw.AreaPico == 0) continue;
                    if (!land[i])
                    {
                        submerged++;
                        if (surface[i] == FoundationFineSurfaceKind.FirmSeaIce) ice++;
                        continue;
                    }
                    emerged++;
                    occupied[i] = true;
                    multiplicity[i]++;
                    landArea += access.AreaPico;
                    gradeSum += access.PeakGradeMicro;
                    peak = Math.Max(peak, access.PeakGradeMicro);
                    if (FoundationLandClimateResponse.SnowCoverageMicro(fine.FineTemperatureRaw[i]) ==
                        FoundationLandClimateResponse.Scale) frozen++;
                    for (int c = 0; c < 2; c++)
                        if (distances[c][i] >= 0) nearest[c] = Math.Min(nearest[c], distances[c][i]);
                }
                Assert.Equal(rows.Sum(r => r.AreaPico), totalArea);
                Assert.Equal(rows.Where(r => land[r.NodeIndex]).Sum(r => r.AreaPico), landArea);
                Assert.Equal(emerged == 0, landArea == 0);
                int emergedFoci = rows.Where(r => land[r.NodeIndex]).Select(r => r.FocusOrdinal).Distinct().Count();
                var sizes = Components(occupied, neighbors);
                Assert.Equal(emerged, sizes.Sum());
                if (emerged == 0) absent++;
                int d1 = nearest[0] == int.MaxValue ? -1 : nearest[0];
                int d2 = nearest[1] == int.MaxValue ? -1 : nearest[1];
                mineralRows.Add(FormattableString.Invariant(
                    $"{seed},{fineM},{p.Id},{landCount},{emerged + submerged},{emerged},{submerged},{ice},{frozen},{emergedFoci},{sizes.Count},{sizes.DefaultIfEmpty(0).Max()},{landArea},{totalArea},{gradeSum},{peak},{d1},{d2}"));
            }
            int empty = Enumerable.Range(0, count).Count(i => land[i] && multiplicity[i] == 0);
            int multi = Enumerable.Range(0, count).Count(i => land[i] && multiplicity[i] >= 2);
            missingHistogram[absent]++;
            worldRows.Add(FormattableString.Invariant(
                $"{seed},{fineM},{count},{landCount},{absent},{empty},{multi},{multiplicity.Max()},{surface[homes[0]]},{surface[homes[1]]},{timer.ElapsedMilliseconds}"));
        }
        if (configured is not null)
        {
            Directory.CreateDirectory(output!);
            File.WriteAllLines(Path.Combine(output!, $"G{fineM}-shard{shard}-minerals.csv"), mineralRows);
            File.WriteAllLines(Path.Combine(output!, $"G{fineM}-shard{shard}-worlds.csv"), worldRows);
        }
        _output.WriteLine(FormattableString.Invariant(
            $"R238D3_SHARD_PASS fine={fineM} shard={shard} worlds={worlds} rows={worlds * 12} missing_histogram={string.Join(",", missingHistogram)}"));
    }

    private static int[] GroundDistances(int start, FoundationFineFirstPhysicalGeography fine, int[][] neighbors)
    {
        var result = Enumerable.Repeat(-1, neighbors.Length).ToArray();
        if (!fine.CanTraverseOnFoot(start)) return result;
        var queue = new Queue<int>();
        result[start] = 0;
        queue.Enqueue(start);
        while (queue.TryDequeue(out int at))
        foreach (int next in neighbors[at])
        {
            if (result[next] >= 0 || fine.CrossingAtIndices(at, next) != FoundationFineTransportCrossingKind.Ground) continue;
            result[next] = result[at] + 1;
            queue.Enqueue(next);
        }
        return result;
    }

    private static List<int> Components(bool[] occupied, int[][] neighbors)
    {
        var seen = new bool[occupied.Length];
        var result = new List<int>();
        var queue = new Queue<int>();
        for (int i = 0; i < occupied.Length; i++)
        {
            if (!occupied[i] || seen[i]) continue;
            seen[i] = true;
            queue.Enqueue(i);
            int size = 0;
            while (queue.TryDequeue(out int at))
            {
                size++;
                foreach (int next in neighbors[at])
                {
                    if (!occupied[next] || seen[next]) continue;
                    seen[next] = true;
                    queue.Enqueue(next);
                }
            }
            result.Add(size);
        }
        return result;
    }
}
