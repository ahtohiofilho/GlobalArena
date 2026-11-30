using System.Globalization;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

/// <summary>Read-only calibration using the same canonical fine geography as
/// the active Godot startup. Not a balance acceptance threshold.</summary>
public sealed class FoundationMineralCalibrationTests
{
    private readonly ITestOutputHelper _output;
    public FoundationMineralCalibrationTests(ITestOutputHelper output) => _output = output;

    [Theory]
    [InlineData(3, 20261012)]
    [InlineData(3, 20261013)]
    [InlineData(3, 20261014)]
    [InlineData(3, 20261015)]
    [InlineData(2, 20261012)]
    [InlineData(2, 20261013)]
    [InlineData(2, 20261014)]
    [InlineData(2, 20261015)]
    public void R238BReadOnlyPlanetaryMineralAudit(int coarseM, int seedNumber)
    {
        ulong seed = checked((ulong)seedNumber);
        var coarse = new GoldbergParameters(coarseM, 0);
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(seed), WorldGenerationVersion.Initial, coarse),
            workersPerCivilization: 1);
        var fine = FoundationFineFirstPhysicalGeography.Generate(demo.Session.GeneratedWorld, demo.Incidence);
        var projection = FoundationMineralGeographyProjection.Build(seed, fine, demo.Incidence);
        int count = projection.NodeCount;
        Assert.Equal(10 * coarseM * 6 * coarseM * 6 + 2, count);
        var land = Enumerable.Range(0, count)
            .Select(i => fine.SurfaceAtIndex(i) == FoundationFineSurfaceKind.Land).ToArray();
        int landCount = land.Count(x => x);
        Assert.InRange(landCount, 1, count);
        var neighbors = Enumerable.Range(0, count).Select(_ => new List<int>()).ToArray();
        foreach (var edge in demo.Incidence.FineTopology.Edges)
        {
            int a = checked((int)edge.IncidentCellIds[0].Value - 1);
            int b = checked((int)edge.IncidentCellIds[1].Value - 1);
            neighbors[a].Add(b);
            neighbors[b].Add(a);
        }

        var multiplicity = new int[count];
        int absentMinerals = 0;
        _output.WriteLine(FormattableString.Invariant(
            $"R238B_WORLD seed={seed} coarse={coarseM} fine={coarseM * 6} nodes={count} land={landCount} version={FoundationMineralGeographyProjection.AlgorithmVersion}"));
        _output.WriteLine("R238B_COLUMNS mineral occupied coverage_bp components singletons largest mean_grade peak_grade");

        foreach (var profile in FoundationMineralGeographyProjection.Profiles)
        {
            var grade = new int[count];
            long gradeSum = 0;
            int occupied = 0;
            int peak = 0;
            for (int i = 0; i < count; i++)
            {
                grade[i] = projection.GetGrade(i, profile.Id);
                Assert.InRange(grade[i], 0, FoundationMineralGeographyProjection.GradeScale);
                if (!land[i]) Assert.Equal(0, grade[i]);
                if (grade[i] == 0) continue;
                occupied++;
                multiplicity[i]++;
                gradeSum += grade[i];
                peak = Math.Max(peak, grade[i]);
            }

            var seen = new bool[count];
            var queue = new Queue<int>();
            var sizes = new List<int>();
            for (int i = 0; i < count; i++)
            {
                if (grade[i] == 0 || seen[i]) continue;
                seen[i] = true;
                queue.Enqueue(i);
                int size = 0;
                while (queue.TryDequeue(out int current))
                {
                    size++;
                    foreach (int next in neighbors[current])
                    {
                        if (seen[next] || grade[next] == 0) continue;
                        seen[next] = true;
                        queue.Enqueue(next);
                    }
                }
                sizes.Add(size);
            }
            Assert.Equal(occupied, sizes.Sum());
            Assert.InRange(occupied, 0, landCount);
            if (occupied == 0) absentMinerals++;
            int coverageBp = checked((int)((long)occupied * 10_000 / landCount));
            int largest = sizes.Count == 0 ? 0 : sizes.Max();
            long mean = occupied == 0 ? 0 : gradeSum / occupied;
            _output.WriteLine(FormattableString.Invariant(
                $"R238B_MINERAL {profile.Id} {occupied} {coverageBp} {sizes.Count} {sizes.Count(s => s == 1)} {largest} {mean} {peak}"));
        }

        int[] histogram = new int[FoundationMineralGeographyProjection.Profiles.Count + 1];
        for (int i = 0; i < count; i++)
            if (land[i]) histogram[multiplicity[i]]++;
            else Assert.Equal(0, multiplicity[i]);
        Assert.Equal(landCount, histogram.Sum());
        _output.WriteLine(FormattableString.Invariant(
            $"R238B_SUMMARY seed={seed} fine={coarseM * 6} absent={absentMinerals} empty_land={histogram[0]} multi_land={histogram.Skip(2).Sum()}"));
        _output.WriteLine("R238B_MULTIPLICITY " + string.Join(",", histogram.Select(x => x.ToString(CultureInfo.InvariantCulture))));
    }
}
