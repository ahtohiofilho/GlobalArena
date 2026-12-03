using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationInventoryDemandProvenanceTests
{
    [Fact]
    public void ResidualMicroUnitsPreserveAggregateAndStableAssetIdentity()
    {
        var fine = new GoldbergParameters(3, 0);
        var node = new PhysicalTacticalTileId(fine, new StrategicCellId(1UL));
        var owner = new CivilizationId(1U);
        var item = new CommodityId(1U);
        var farm = new FoundationProductiveTarget(node, FoundationProductiveActivity.Agriculture);
        var forest = new FoundationProductiveTarget(node, FoundationProductiveActivity.Forestry);
        var stone = new FoundationProductiveTarget(node, FoundationProductiveActivity.Mining);
        var rows = new FoundationInventoryDemandProjector.Contribution[]
        {
            new(owner, node, item, FoundationInventoryDemandSource.Agriculture, farm, null, 10UL, 16),
            new(owner, node, item, FoundationInventoryDemandSource.Forestry, forest, null, 20UL, 16),
            new(owner, node, item, FoundationInventoryDemandSource.Stone, stone, null, 30UL, 9)
        };
        var a = FoundationInventoryDemandProjector.Attribute(rows, 10);
        var b = FoundationInventoryDemandProjector.Attribute(rows.Reverse(), 10);
        Assert.Equal(a, b);
        Assert.Equal(4UL, a.Aggregate(0UL, (sum, row) => sum + row.DemandMicro));
        Assert.Equal(2UL, a.Single(r => r.Target == farm).DemandMicro);
        Assert.Equal(1UL, a.Single(r => r.Target == forest).DemandMicro);
        Assert.Equal(1UL, a.Single(r => r.Target == stone).DemandMicro);
        Assert.All(a, r => Assert.Equal(rows.Single(x => x.Target == r.Target).Numerator, r.Numerator));
        Assert.Throws<InvalidOperationException>(() =>
            FoundationInventoryDemandProjector.Attribute(rows.Append(rows[0]), 10));
    }

    [Fact]
    public void SeparateOwnersNodesAndItemsNeverShareRoundingResiduals()
    {
        var fine = new GoldbergParameters(3, 0);
        var a = new PhysicalTacticalTileId(fine, new StrategicCellId(1UL));
        var b = new PhysicalTacticalTileId(fine, new StrategicCellId(2UL));
        FoundationInventoryDemandProjector.Contribution Row(uint owner, PhysicalTacticalTileId node, uint item) =>
            new(new CivilizationId(owner), node, new CommodityId(item),
                FoundationInventoryDemandSource.Agriculture,
                new FoundationProductiveTarget(node, FoundationProductiveActivity.Agriculture), null, 1UL, 9);
        var rows = new[] { Row(1U, a, 1U), Row(2U, a, 1U), Row(1U, b, 1U), Row(1U, a, 2U) };
        var allocated = FoundationInventoryDemandProjector.Attribute(rows, new BigInteger(10));
        Assert.Equal(4, allocated.Length);
        Assert.All(allocated, r => Assert.Equal(0UL, r.DemandMicro));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationInventoryDemandProjector.Attribute(rows, BigInteger.Zero));
    }
}
