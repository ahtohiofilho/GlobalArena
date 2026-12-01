using GlobalArena.Foundation.Agriculture;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

/// <summary>R238E.6C.3D: compare candidate stone exposure without changing
/// the production world, signed geography, or current economy.</summary>
public sealed class FoundationGeographicResourceBalanceTests
{
    private const int Scale = FoundationLandClimateResponse.Scale;
    private sealed record Profile(string Name, int Floor, int Altitude, int Slope, int CoverPenalty);
    private static readonly Profile[] Profiles =
    {
        new("legacy", 500_000, 350_000, 150_000, 0),
        new("mild", 400_000, 200_000, 400_000, 250_000),
        new("moderate", 300_000, 200_000, 500_000, 350_000),
        new("strong", 200_000, 200_000, 600_000, 500_000)
    };

    // Test-only alternatives. Signed slope is an existing relief proxy;
    // forest suitability approximates cover rather than a physical deposit.
    private static int Stone(Profile profile, int altitude, int slope, long temperature, long moisture)
    {
        if (profile.Name == "legacy")
            return FoundationLandClimateResponse.StoneFactorMicro(altitude, slope, temperature);
        long relief = profile.Floor + ((long)profile.Altitude * altitude + (long)profile.Slope * slope) / Scale;
        long cover = Scale - (long)profile.CoverPenalty *
            FoundationLandClimateResponse.ForestryFactorMicro(temperature, moisture) / Scale;
        long snowAccess = Scale - 600_000L * FoundationLandClimateResponse.SnowCoverageMicro(temperature) / Scale;
        return checked((int)(relief * cover / Scale * snowAccess / Scale));
    }

    [Fact]
    public void R238E6C3DExposureAlternativesAreBoundedAndMonotone()
    {
        foreach (var p in Profiles)
        {
            Assert.Equal(Scale, p.Floor + p.Altitude + p.Slope);
            foreach (long t in new[] { -700_000L, -625_000L, 0L })
            foreach (int a in new[] { 0, 500_000, Scale })
            foreach (int s in new[] { 0, 500_000, Scale })
            {
                int dry = Stone(p, a, s, t, 0L);
                int wet = Stone(p, a, s, t, Scale);
                Assert.InRange(dry, 1, Scale);
                Assert.InRange(wet, 1, dry);
                Assert.True(Stone(p, Scale, s, t, Scale) >= wet);
                Assert.True(Stone(p, a, Scale, t, Scale) >= wet);
            }
        }
    }

    private sealed record Tile(PhysicalTacticalTileId Node, int Wood, int Altitude,
        int Slope, long Temperature, long Moisture, ulong Crop, int Index);

    [Theory]
    [InlineData(20261012)]
    [InlineData(20261013)]
    [InlineData(20261014)]
    [InlineData(20261015)]
    [InlineData(20261016)]
    [InlineData(20261017)]
    public void R238E6C3DPlanetAndSettlementWeightedAvailability(int seed)
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed((ulong)seed), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var fine = FoundationFineFirstPhysicalGeography.Generate(demo.Session.GeneratedWorld, demo.Incidence);
        var items = CropCatalog.All.ToDictionary(c => c.Id, c => new CommodityId((uint)c.Id + 2U));
        var policy = new FoundationAgriculturalProductionPolicy(fine, demo.Incidence, items, 1_000_000UL,
            new FoundationBasicResourceProductionPolicy(new CommodityId(1U), new CommodityId(2U), 1_000_000UL, 1_000_000UL));
        var cells = demo.Incidence.FineTopology.Cells.ToArray();
        long maxElevation = fine.FineElevationRaw.Max();
        var land = new List<Tile>();
        foreach (var cell in cells)
        {
            int i = checked((int)cell.Id.Value - 1);
            if (fine.SurfaceAtIndex(i) != FoundationFineSurfaceKind.Land) continue;
            var node = new PhysicalTacticalTileId(demo.Incidence.Refinement.FineParameters, cell.Id);
            var adjacent = cell.AdjacentCellIds.Select(id =>
                checked((int)fine.FineElevationRaw[checked((int)id.Value - 1)])).ToArray();
            int slope = AgriculturalLogicalSlope.Estimate(checked((int)fine.FineElevationRaw[i]), adjacent);
            int altitude = checked((int)((fine.FineElevationRaw[i] - fine.SeaLevelRaw) * (long)Scale /
                (maxElevation - fine.SeaLevelRaw)));
            ulong crop = CropCatalog.All.Max(c => policy.Resolve(node, c.Id).WholeTurnOutput);
            int wood = checked((int)policy.LimitForestryByClimate(node, (ulong)Scale));
            land.Add(new Tile(node, wood, altitude, slope, fine.FineTemperatureRaw[i],
                fine.FineMoistureRaw[i], crop, i));
        }
        Assert.Equal(fine.LandTileCount, land.Count);
        var warm = land.Where(t => FoundationLandClimateResponse.SnowCoverageMicro(t.Temperature) == 0).ToArray();
        var cultivable = land.Where(t => t.Crop > 0UL).OrderByDescending(t => t.Crop)
            .ThenBy(t => t.Index).ToArray();
        Assert.NotEmpty(warm);
        Assert.NotEmpty(cultivable);
        var top = cultivable.Take((cultivable.Length + 3) / 4).ToArray();
        ulong cropWeight = land.Aggregate(0UL, (sum, t) => checked(sum + t.Crop));
        Assert.True(cropWeight > 0UL);
        var byIndex = land.ToDictionary(t => t.Index);
        ulong Mean(IEnumerable<Tile> tiles, Func<Tile, ulong> value)
        {
            var values = tiles.Select(value).ToArray();
            return values.Aggregate(0UL, (sum, x) => checked(sum + x)) / (ulong)values.Length;
        }
        ulong Weighted(Func<Tile, ulong> value) => checked((ulong)(land.Aggregate((UInt128)0,
            (sum, t) => checked(sum + (UInt128)t.Crop * value(t))) / cropWeight));
        ulong Percentile(Func<Tile, ulong> value, int percent)
        {
            var sorted = land.Select(value).OrderBy(v => v).ToArray();
            return sorted[(sorted.Length - 1) * percent / 100];
        }
        ulong Nearby(Tile tile, Func<Tile, ulong> value)
        {
            // Geometric one-edge opportunity only; not a trade-route solver.
            ulong best = value(tile);
            foreach (var id in cells[tile.Index].AdjacentCellIds)
            {
                int i = checked((int)id.Value - 1);
                if (byIndex.TryGetValue(i, out var neighbor) &&
                    fine.CrossingAtIndices(tile.Index, i) == FoundationFineTransportCrossingKind.Ground)
                    best = Math.Max(best, value(neighbor));
            }
            return best;
        }
        ulong Wood(Tile t) => (ulong)t.Wood;
        var woodTech = FoundationTechnicalProductionCatalog.For(new CommodityId(1U));
        var stoneTech = FoundationTechnicalProductionCatalog.For(new CommodityId(2U));
        foreach (var p in Profiles)
        {
            ulong Rock(Tile t) => (ulong)Stone(p, t.Altitude, t.Slope, t.Temperature, t.Moisture);
            Assert.All(land, t => Assert.InRange(Rock(t), 1UL, (ulong)Scale));
            if (p.Name == "legacy")
                Assert.All(land, t => Assert.Equal(policy.LimitStoneByRelief(t.Node, (ulong)Scale), Rock(t)));
            Console.WriteLine(FormattableString.Invariant(
                $"R238E6C3D_GEOGRAPHY seed={seed} profile={p.Name} land={land.Count} warm={warm.Length} crop_weight={cropWeight} wood_mean={Mean(land, Wood)} stone_mean={Mean(land, Rock)} wood_p10={Percentile(Wood, 10)} stone_p10={Percentile(Rock, 10)} wood_p50={Percentile(Wood, 50)} stone_p50={Percentile(Rock, 50)} wood_p90={Percentile(Wood, 90)} stone_p90={Percentile(Rock, 90)} wood_ge25={land.Count(t => Wood(t) >= 250_000UL)} stone_ge25={land.Count(t => Rock(t) >= 250_000UL)} wood_warm={Mean(warm, Wood)} stone_warm={Mean(warm, Rock)} wood_crop={Weighted(Wood)} stone_crop={Weighted(Rock)} wood_top={Mean(top, Wood)} stone_top={Mean(top, Rock)} wood_near={Weighted(t => Nearby(t, Wood))} stone_near={Weighted(t => Nearby(t, Rock))} wood_primitive_crop={Weighted(t => woodTech.Output(Wood(t), 0UL))} stone_primitive_crop={Weighted(t => stoneTech.Output(Rock(t), 0UL))}"));
        }
    }
}
