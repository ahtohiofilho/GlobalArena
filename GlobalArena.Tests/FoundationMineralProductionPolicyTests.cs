using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class FoundationMineralProductionPolicyTests
{
    private readonly ITestOutputHelper _output;
    public FoundationMineralProductionPolicyTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void R238E1CommodityMappingPreservesAllEightExistingItems()
    {
        var crops = CropCatalog.All.Select(c => new CommodityId((uint)c.Id + 2U));
        var existing = new[] { new CommodityId(1U), new CommodityId(2U) }.Concat(crops).ToArray();
        Assert.Equal(Enumerable.Range(1, 8).Select(i => (uint)i), existing.Select(c => c.Value).OrderBy(v => v));
        var minerals = FoundationMineralCommodityCatalog.Commodities;
        Assert.Equal(Enumerable.Range(9, 12).Select(i => (uint)i), minerals.Select(c => c.Value));
        Assert.Equal(20, existing.Concat(minerals).Distinct().Count());
        foreach (var mineral in Enum.GetValues<FoundationMineralId>())
        {
            var commodity = FoundationMineralCommodityCatalog.CommodityFor(mineral);
            Assert.True(FoundationMineralCommodityCatalog.TryGetMineral(commodity, out var decoded));
            Assert.Equal(mineral, decoded);
        }
        foreach (var commodity in existing.Append(default).Append(new CommodityId(21U)))
            Assert.False(FoundationMineralCommodityCatalog.TryGetMineral(commodity, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationMineralCommodityCatalog.CommodityFor((FoundationMineralId)0));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationMineralCommodityCatalog.CommodityFor((FoundationMineralId)13));
    }

    [Theory]
    [InlineData(2, 20261012)]
    [InlineData(2, 20261014)]
    [InlineData(3, 20261012)]
    [InlineData(3, 20261014)]
    public void R238E1EveryMineralQuoteUsesSignedTerrestrialGrade(int coarseM, int seedNumber)
    {
        var host = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed((ulong)seedNumber), WorldGenerationVersion.Initial,
                new GoldbergParameters(coarseM, 0)), workersPerCivilization: 1);
        var world = host.Session.GeneratedWorld;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, host.Incidence);
        var identity = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, host.Incidence, fine);
        var binding = RuntimeWorldBinding.FromFineFirst(world, host.Incidence, fine, identity);
        var policy = new FoundationMineralProductionPolicy(world, host.Incidence, fine, binding, 1_000_000UL);
        var wide = new FoundationMineralProductionPolicy(world, host.Incidence, fine, binding, ulong.MaxValue);
        int positive = 0, marine = 0, ice = 0, emptyLand = 0, polar = 0;
        var before = host.StateHash;
        foreach (var cell in host.Incidence.FineTopology.Cells)
        {
            int i = checked((int)cell.Id.Value - 1);
            var node = new PhysicalTacticalTileId(fine.FineParameters, cell.Id);
            var surface = fine.SurfaceAtIndex(i);
            var available = new List<FoundationMineralProductionQuote>();
            foreach (var mineral in FoundationMineralCommodityCatalog.Minerals)
            {
                var geological = fine.Minerals.GetGeological(i, mineral);
                var expected = fine.Minerals.GetTerrestrial(i, mineral);
                var quote = policy.Resolve(node, mineral);
                Assert.Equal(mineral, quote.Mineral);
                Assert.Equal(FoundationMineralCommodityCatalog.CommodityFor(mineral), quote.Commodity);
                Assert.Equal(expected.AreaPico, quote.AreaPico);
                Assert.Equal(expected.PeakGradeMicro, quote.GradeMicro);
                Assert.Equal((ulong)expected.PeakGradeMicro, quote.WholeTurnOutputMicro);
                Assert.Equal((ulong)((UInt128)ulong.MaxValue * (uint)expected.PeakGradeMicro / 1_000_000U),
                    wide.Resolve(node, mineral).WholeTurnOutputMicro);
                if (surface != FoundationFineSurfaceKind.Land)
                {
                    Assert.Equal(0UL, quote.WholeTurnOutputMicro);
                    if (geological.AreaPico > 0 && surface == FoundationFineSurfaceKind.OpenWater) marine++;
                    if (geological.AreaPico > 0 && surface == FoundationFineSurfaceKind.FirmSeaIce) ice++;
                }
                else if (geological.AreaPico == 0)
                {
                    Assert.Equal(0UL, quote.WholeTurnOutputMicro);
                    emptyLand++;
                }
                else
                {
                    Assert.True(quote.WholeTurnOutputMicro > 0);
                    available.Add(quote);
                    positive++;
                    if (FoundationLandClimateResponse.SnowCoverageMicro(fine.FineTemperatureRaw[i]) ==
                        FoundationLandClimateResponse.Scale) polar++;
                }
                // Illustrative 2% primitive efficiency, not a balance
                // decision. Every accessible terrestrial grade in this
                // audit supports positive production without investment.
                ulong primitive = FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(
                    quote.WholeTurnOutputMicro, 0UL, 1_000_000UL, 20_000U);
                ulong improved = FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(
                    quote.WholeTurnOutputMicro, 249_600UL, 1_000_000UL, 20_000U);
                Assert.Equal(quote.WholeTurnOutputMicro / 50UL, primitive);
                Assert.Equal(quote.WholeTurnOutputMicro / 2UL, improved);
                Assert.Equal(quote.WholeTurnOutputMicro > 0UL, primitive > 0UL);
                // Existing capital response cannot create ore where none is available.
                Assert.Equal(2UL * quote.WholeTurnOutputMicro,
                    FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(
                        quote.WholeTurnOutputMicro, 3_000_000UL, 1_000_000UL));
            }
            Assert.Equal(available.ToArray(), policy.AvailableAt(node).ToArray());
        }
        Assert.True(positive > 0 && marine > 0 && emptyLand > 0);
        Assert.Equal(before, host.StateHash);
        var physicalIdentity = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, host.Incidence, fine);
        var physicalBinding = RuntimeWorldBinding.FromFineFirst(world, host.Incidence, fine, physicalIdentity);
        Assert.Throws<ArgumentException>(() => new FoundationMineralProductionPolicy(world, host.Incidence, fine, physicalBinding, 1UL));
        var foreign = FoundationFineFirstPhysicalGeography.Generate(world, host.Incidence, 45);
        Assert.Throws<ArgumentException>(() => new FoundationMineralProductionPolicy(world, host.Incidence, foreign, binding, 1UL));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FoundationMineralProductionPolicy(world, host.Incidence, fine, binding, 0UL));
        Assert.Throws<ArgumentOutOfRangeException>(() => policy.Resolve(default, FoundationMineralId.Gold));
        _output.WriteLine($"R238E1_PRODUCTION_PASS fine={coarseM * 6} seed={seedNumber} terrestrial={positive} marine_hidden={marine} sea_ice_hidden={ice} empty_land={emptyLand} frozen_land={polar}");
    }
}
