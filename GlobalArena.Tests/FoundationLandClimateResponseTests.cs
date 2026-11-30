using GlobalArena.Foundation.Agriculture;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class FoundationLandClimateResponseTests
{
    private readonly ITestOutputHelper _output;
    public FoundationLandClimateResponseTests(ITestOutputHelper output) => _output = output;

    [Theory]
    [InlineData(-1000000, 1000000)]
    [InlineData(-700000, 1000000)]
    [InlineData(-662500, 843750)]
    [InlineData(-625000, 500000)]
    [InlineData(-587500, 156250)]
    [InlineData(-550000, 0)]
    [InlineData(0, 0)]
    public void R238CSharedSnowAndProductionAreComplementary(int temperature, int snow)
    {
        Assert.Equal(snow, FoundationLandClimateResponse.SnowCoverageMicro(temperature));
        int factor = FoundationLandClimateResponse.Scale - snow;
        Assert.Equal(factor, FoundationLandClimateResponse.AgricultureFactorMicro(temperature));
        Assert.Equal((ulong)factor, FoundationLandClimateResponse.LimitAgriculturalOutput(1_000_000UL, temperature));
        Assert.Equal(0UL, FoundationLandClimateResponse.LimitAgriculturalOutput(0UL, temperature));
        Assert.Equal(checked((ulong)((UInt128)ulong.MaxValue * (uint)factor / 1_000_000U)),
            FoundationLandClimateResponse.LimitAgriculturalOutput(ulong.MaxValue, temperature));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, 100000, 0)]
    [InlineData(0, 425000, 500000)]
    [InlineData(0, 750000, 1000000)]
    [InlineData(-625000, 425000, 250000)]
    [InlineData(-700000, 1000000, 0)]
    public void R238C1ForestryRequiresBothClimateInputs(int temperature, int moisture, int expected)
    {
        Assert.Equal(expected, FoundationLandClimateResponse.ForestryFactorMicro(temperature, moisture));
        Assert.Equal((ulong)expected, FoundationLandClimateResponse.LimitForestryOutput(1_000_000UL, temperature, moisture));
        Assert.Equal(checked((ulong)((UInt128)ulong.MaxValue * (uint)expected / 1_000_000U)),
            FoundationLandClimateResponse.LimitForestryOutput(ulong.MaxValue, temperature, moisture));
    }

    [Theory]
    [InlineData(0, 0, 0, 500000)]
    [InlineData(1000000, 1000000, 0, 1000000)]
    [InlineData(1000000, 0, 0, 850000)]
    [InlineData(0, 1000000, 0, 650000)]
    [InlineData(0, 0, -700000, 200000)]
    [InlineData(1000000, 1000000, -700000, 400000)]
    [InlineData(1000000, 1000000, -625000, 700000)]
    public void R238C2StoneReliefAndIceAreContinuousAndNeverEliminateLandPotential(
        int altitude, int slope, int temperature, int expected)
    {
        Assert.Equal(expected, FoundationLandClimateResponse.StoneFactorMicro(altitude, slope, temperature));
        Assert.Equal((ulong)expected, FoundationLandClimateResponse.LimitStoneOutput(1_000_000UL, altitude, slope, temperature));
        Assert.Equal(checked((ulong)((UInt128)ulong.MaxValue * (uint)expected / 1_000_000U)),
            FoundationLandClimateResponse.LimitStoneOutput(ulong.MaxValue, altitude, slope, temperature));
    }

    [Fact]
    public void R238CColdLimitationIsMonotoneAndBounded()
    {
        int previous = 0;
        for (long t = -1_000_000; t <= 1_000_000; t += 100)
        {
            int factor = FoundationLandClimateResponse.AgricultureFactorMicro(t);
            Assert.InRange(factor, 0, 1_000_000);
            Assert.True(factor >= previous);
            previous = factor;
        }
        Assert.Equal(1_000_000, previous);
    }

    [Theory]
    [InlineData(3, 20261012)]
    [InlineData(3, 20261013)]
    [InlineData(2, 20261012)]
    public void R238CCanonicalCropPolicyUsesSignedClimateOnEveryFineTile(int coarseM, int seedNumber)
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed((ulong)seedNumber), WorldGenerationVersion.Initial,
                new GoldbergParameters(coarseM, 0)), workersPerCivilization: 1);
        var fine = FoundationFineFirstPhysicalGeography.Generate(demo.Session.GeneratedWorld, demo.Incidence);
        var items = CropCatalog.All.ToDictionary(c => c.Id, c => new CommodityId((uint)c.Id));
        const ulong baseYield = 1_000_000;
        var policy = new FoundationAgriculturalProductionPolicy(fine, demo.Incidence, items, baseYield);
        int frozen = 0, transitional = 0, warm = 0, water = 0;
        long maxElevation = fine.FineElevationRaw.Max();
        foreach (var cell in demo.Incidence.FineTopology.Cells)
        {
            int i = checked((int)cell.Id.Value - 1);
            bool land = fine.SurfaceAtIndex(i) == FoundationFineSurfaceKind.Land;
            int factor = FoundationLandClimateResponse.AgricultureFactorMicro(fine.FineTemperatureRaw[i]);
            if (!land) water++;
            else if (factor == 0) frozen++;
            else if (factor == FoundationLandClimateResponse.Scale) warm++;
            else transitional++;
            var node = new PhysicalTacticalTileId(demo.Incidence.Refinement.FineParameters, cell.Id);
            var adjacent = cell.AdjacentCellIds.Select(id =>
                checked((int)fine.FineElevationRaw[checked((int)id.Value - 1)])).ToArray();
            var agricultureNode = new AgriculturalNode(
                checked((int)fine.FineTemperatureRaw[i]), checked((int)fine.FineMoistureRaw[i]),
                AgriculturalLogicalSlope.Estimate(checked((int)fine.FineElevationRaw[i]), adjacent), land);
            Assert.Equal(land ? (ulong)factor : 0UL, policy.LimitByClimate(node, baseYield));
            ulong expectedWood = land
                ? (ulong)factor * (ulong)FoundationLandClimateResponse.ForestryMoistureFactorMicro(fine.FineMoistureRaw[i]) / 1_000_000UL
                : 0UL;
            Assert.Equal(expectedWood, policy.LimitForestryByClimate(node, baseYield));
            int altitude = land ? checked((int)((fine.FineElevationRaw[i] - fine.SeaLevelRaw) * 1_000_000L /
                (maxElevation - fine.SeaLevelRaw))) : 0;
            ulong expectedStone = land
                ? (ulong)FoundationLandClimateResponse.StoneFactorMicro(altitude, agricultureNode.SlopeRaw, fine.FineTemperatureRaw[i])
                : 0UL;
            Assert.Equal(expectedStone, policy.LimitStoneByRelief(node, baseYield));
            if (land) Assert.InRange(expectedStone, 200_000UL, 1_000_000UL);
            foreach (var crop in CropCatalog.All)
            {
                ulong unconstrained = (ulong)AgriculturalSuitability.Evaluate(crop.Id, agricultureNode);
                ulong expected = land ? unconstrained * (ulong)factor / 1_000_000UL : 0UL;
                var actual = policy.Resolve(node, crop.Id);
                Assert.Equal(items[crop.Id], actual.Commodity);
                Assert.Equal(expected, actual.WholeTurnOutput);
            }
        }
        Assert.True(warm > 0);
        Assert.True(water > 0);
        Assert.Equal(fine.LandTileCount, frozen + transitional + warm);
        _output.WriteLine(FormattableString.Invariant(
            $"R238C_CLIMATE seed={seedNumber} fine={coarseM * 6} full_snow_land={frozen} transition_land={transitional} warm_land={warm} water={water}"));
    }
}
