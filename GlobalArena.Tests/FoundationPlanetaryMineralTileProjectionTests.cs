using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class FoundationPlanetaryMineralTileProjectionTests
{
    private readonly ITestOutputHelper _output;
    public FoundationPlanetaryMineralTileProjectionTests(ITestOutputHelper output) => _output = output;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(12)]
    [InlineData(18)]
    public void R238D2EveryFocusSurvivesProjectionEvenOnTwelveTiles(int m)
    {
        const ulong seed = 20261012UL;
        var field = FoundationPlanetaryMineralField.Generate(seed);
        var world = new DeterministicWorldGenerator().Generate(new WorldGenerationRequest(
            new WorldSeed(seed), WorldGenerationVersion.Initial, new GoldbergParameters(m, 0)));
        var projection = FoundationPlanetaryMineralTileProjection.BuildGeology(field, world);
        Assert.Equal(10 * m * m + 2, projection.NodeCount);
        CheckConservation(field, projection);
        Assert.Throws<InvalidOperationException>(() => projection.GetTerrestrial(0, FoundationMineralId.Gold));
        Assert.Throws<ArgumentException>(() => FoundationPlanetaryMineralTileProjection.BuildGeology(
            FoundationPlanetaryMineralField.Generate(seed + 1UL), world));
        var repeated = FoundationPlanetaryMineralTileProjection.BuildGeology(field, world);
        Assert.Equal(projection.Contributions.ToArray(), repeated.Contributions.ToArray());
        _output.WriteLine($"R238D2_DIGEST raw_G{m}_seed{seed} {Digest(projection)}");
    }

    [Theory]
    [InlineData(2, 20261012)]
    [InlineData(2, 20261014)]
    [InlineData(3, 20261012)]
    [InlineData(3, 20261014)]
    public void R238D2SignedLandMaskDoesNotEraseSubmergedGeology(int coarseM, int seedNumber)
    {
        ulong seed = checked((ulong)seedNumber);
        var field = FoundationPlanetaryMineralField.Generate(seed);
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(seed), WorldGenerationVersion.Initial,
                new GoldbergParameters(coarseM, 0)), workersPerCivilization: 1);
        var fine = FoundationFineFirstPhysicalGeography.Generate(demo.Session.GeneratedWorld, demo.Incidence);
        var projection = FoundationPlanetaryMineralTileProjection.Build(field, fine, demo.Incidence);
        CheckConservation(field, projection);
        Assert.Same(fine.Minerals, fine.Minerals);
        Assert.Same(fine.MineralField, fine.MineralField);
        Assert.Equal(field.Foci.ToArray(), fine.MineralField.Foci.ToArray());
        Assert.Equal(projection.Contributions.ToArray(), fine.Minerals.Contributions.ToArray());
        Assert.Equal(Digest(projection, true), Digest(fine.Minerals, true));
        var rawWorld = new DeterministicWorldGenerator().Generate(new WorldGenerationRequest(
            new WorldSeed(seed), WorldGenerationVersion.Initial, fine.FineParameters));
        var raw = FoundationPlanetaryMineralTileProjection.BuildGeology(field, rawWorld);
        Assert.Equal(raw.Contributions.ToArray(), projection.Contributions.ToArray());
        long landArea = 0, oceanArea = 0;
        int absent = 0;
        foreach (var profile in FoundationPlanetaryMineralField.Profiles)
        {
            int emerged = 0, submerged = 0, seaIce = 0;
            for (int i = 0; i < projection.NodeCount; i++)
            {
                var geological = projection.GetGeological(i, profile.Id);
                var access = projection.GetTerrestrial(i, profile.Id);
                var surface = fine.SurfaceAtIndex(i);
                if (surface == FoundationFineSurfaceKind.Land)
                {
                    Assert.Equal(geological, access);
                    landArea += geological.AreaPico;
                    if (geological.AreaPico > 0) emerged++;
                }
                else
                {
                    Assert.Equal(default(FoundationMineralTilePotential), access);
                    oceanArea += geological.AreaPico;
                    if (geological.AreaPico > 0)
                    {
                        submerged++;
                        if (surface == FoundationFineSurfaceKind.FirmSeaIce) seaIce++;
                    }
                }
            }
            if (emerged == 0) absent++;
            _output.WriteLine($"R238D2_MINERAL seed={seed} fine={coarseM * 6} mineral={profile.Id} emerged={emerged} submerged={submerged} under_sea_ice={seaIce}");
        }
        Assert.True(landArea > 0);
        Assert.True(oceanArea > 0);
        Assert.Throws<ArgumentException>(() => FoundationPlanetaryMineralTileProjection.Build(
            FoundationPlanetaryMineralField.Generate(seed + 1UL), fine, demo.Incidence));
        _output.WriteLine($"R238D2_SUMMARY seed={seed} fine={coarseM * 6} absent={absent} land_area_pico={landArea} submerged_area_pico={oceanArea}");
        _output.WriteLine($"R238D2_DIGEST signed_G{coarseM * 6}_seed{seed} {Digest(projection, true)}");
    }

    private static void CheckConservation(FoundationPlanetaryMineralField field,
        FoundationPlanetaryMineralTileProjection projection)
    {
        var profiles = FoundationPlanetaryMineralField.Profiles.ToDictionary(p => p.Id);
        var groups = projection.Contributions.GroupBy(c => (c.Mineral, c.FocusOrdinal))
            .ToDictionary(g => g.Key, g => g.ToArray());
        Assert.Equal(119, groups.Count);
        foreach (var focus in field.Foci)
        {
            var rows = groups[(focus.Mineral, focus.Ordinal)];
            long expected = (long)focus.EnvelopeAreaMicro * profiles[focus.Mineral].SpatialFillPermille * 1000L;
            Assert.Equal(expected, rows.Sum(c => c.AreaPico));
            Assert.Equal(rows.Length, rows.Select(c => c.NodeIndex).Distinct().Count());
            Assert.All(rows, c =>
            {
                Assert.InRange(c.NodeIndex, 0, projection.NodeCount - 1);
                Assert.True(c.AreaPico > 0);
                Assert.InRange(c.PeakGradeMicro, 350_000, focus.PeakGradeMicro);
            });
        }
        var byTile = projection.Contributions.GroupBy(c => (c.NodeIndex, c.Mineral))
            .ToDictionary(g => g.Key, g => new FoundationMineralTilePotential(
                g.Sum(c => c.AreaPico), g.Max(c => c.PeakGradeMicro)));
        for (int i = 0; i < projection.NodeCount; i++)
        foreach (var p in profiles.Values)
            Assert.Equal(byTile.GetValueOrDefault((i, p.Id)), projection.GetGeological(i, p.Id));
        Assert.Throws<ArgumentOutOfRangeException>(() => projection.GetGeological(-1, FoundationMineralId.Gold));
        Assert.Throws<ArgumentOutOfRangeException>(() => projection.GetGeological(0, (FoundationMineralId)0));
    }

    private static string Digest(FoundationPlanetaryMineralTileProjection p, bool signed = false)
    {
        var data = new StringBuilder();
        foreach (var row in p.Contributions)
            data.Append(FormattableString.Invariant($"{(byte)row.Mineral}:{row.FocusOrdinal}:{row.NodeIndex}:{row.AreaPico}:{row.PeakGradeMicro};"));
        if (signed)
            for (int i = 0; i < p.NodeCount; i++)
            foreach (var mineral in FoundationPlanetaryMineralField.Profiles)
            {
                var v = p.GetTerrestrial(i, mineral.Id);
                data.Append(FormattableString.Invariant($"{i}:{(byte)mineral.Id}:{v.AreaPico}:{v.PeakGradeMicro};"));
            }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(data.ToString())));
    }
}
