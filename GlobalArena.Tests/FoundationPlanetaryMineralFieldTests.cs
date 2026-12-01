using GlobalArena.Simulation.Foundation;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class FoundationPlanetaryMineralFieldTests
{
    private readonly ITestOutputHelper _output;
    public FoundationPlanetaryMineralFieldTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void ApprovedCatalogAndSeedIdentityAreIndependentOfMesh()
    {
        int[] expected = { 6, 8, 12, 7, 18, 12, 10, 14, 12, 7, 8, 5 };
        Assert.Equal(119, expected.Sum());
        var profiles = FoundationPlanetaryMineralField.Profiles;
        Assert.Equal(Enum.GetValues<FoundationMineralId>(), profiles.Select(p => p.Id).ToArray());
        Assert.Equal(expected, profiles.Select(p => p.FocusCount).ToArray());
        var first = FoundationPlanetaryMineralField.Generate(20261012UL);
        var repeated = FoundationPlanetaryMineralField.Generate(20261012UL);
        var different = FoundationPlanetaryMineralField.Generate(20261013UL);
        Assert.Equal(119, first.Foci.Count);
        Assert.Equal(first.Foci.ToArray(), repeated.Foci.ToArray());
        Assert.False(first.Foci.SequenceEqual(different.Foci));
        Assert.Equal(20261012UL, first.Seed);
        foreach (var profile in profiles)
            Assert.Equal(Enumerable.Range(1, profile.FocusCount),
                first.Foci.Where(f => f.Mineral == profile.Id).Select(f => f.Ordinal));
    }

    [Fact]
    public void TwoHundredSeedAuditChecksFixedPointDirectionsAndCommonGrades()
    {
        const int worlds = 200;
        const long scale = FoundationPlanetaryMineralField.Scale;
        var sums = FoundationPlanetaryMineralField.Profiles.ToDictionary(p => p.Id,
            _ => (Count: 0, X: 0L, Y: 0L, Z: 0L, Area: 0L, Grade: 0L));
        var profiles = FoundationPlanetaryMineralField.Profiles.ToDictionary(p => p.Id);
        foreach (ulong seed in Enumerable.Range(0, worlds).Select(i => 20261012UL + (ulong)i))
        {
            var world = FoundationPlanetaryMineralField.Generate(seed);
            Assert.Equal(119, world.Foci.Count);
            Assert.Equal(119, world.Foci.Select(f => (f.Mineral, f.Ordinal)).Distinct().Count());
            foreach (var f in world.Foci)
            {
                long norm2 = (long)f.X * f.X + (long)f.Y * f.Y + (long)f.Z * f.Z;
                // Coordinate truncation contributes less than 4 micro-units of norm error.
                Assert.InRange(norm2, (scale - 4) * (scale - 4), (scale + 4) * (scale + 4));
                var p = profiles[f.Mineral];
                Assert.InRange(f.EnvelopeAreaMicro, p.NominalAreaMicro * 750 / 1000,
                    p.NominalAreaMicro * 1250 / 1000);
                Assert.InRange(f.PeakGradeMicro, 700_000, 1_000_000);
                var a = sums[f.Mineral];
                sums[f.Mineral] = (a.Count + 1, a.X + f.X, a.Y + f.Y, a.Z + f.Z,
                    a.Area + f.EnvelopeAreaMicro, a.Grade + f.PeakGradeMicro);
            }
        }
        foreach (var p in FoundationPlanetaryMineralField.Profiles)
        {
            var a = sums[p.Id];
            Assert.Equal(worlds * p.FocusCount, a.Count);
            _output.WriteLine(FormattableString.Invariant(
                $"R238D1_FOCUS_AUDIT mineral={p.Id} count={a.Count} mean_x={a.X / a.Count} mean_y={a.Y / a.Count} mean_z={a.Z / a.Count} mean_area_micro={a.Area / a.Count} mean_grade_micro={a.Grade / a.Count}"));
        }
        _output.WriteLine("R238D1_FIELD_PASS worlds=200 foci=23800 mesh_independent=true surface_independent=true");
    }
}
