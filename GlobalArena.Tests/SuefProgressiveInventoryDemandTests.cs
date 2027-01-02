using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefProgressiveInventoryDemandTests
{
    [Fact]
    public void PrimitiveCapitalAndDeferredSectorsHaveNoMaterialDemand()
    {
        var policy = SuefProgressiveInventoryDemand.Basic(2_000_000UL, 3_000_000UL);
        foreach (var source in Enum.GetValues<FoundationInventoryDemandSource>())
        {
            Assert.Empty(policy.Integrate(source, 0UL));
            Assert.Empty(policy.Integrate(source, 1_000_000UL));
            Assert.Empty(policy.Integrate(source, 2_000_000UL));
        }
        Assert.Empty(policy.Integrate(FoundationInventoryDemandSource.GroundLogistics, 3_000_000UL));
        Assert.Empty(policy.Integrate(FoundationInventoryDemandSource.Uranium, ulong.MaxValue));
        Assert.Empty(policy.Integrate(FoundationInventoryDemandSource.PortLogistics, ulong.MaxValue));
        Assert.Throws<ArgumentException>(() => SuefProgressiveInventoryDemand.Basic(0UL, 1UL));
        Assert.Throws<ArgumentException>(() => SuefProgressiveInventoryDemand.Basic(1UL, 0UL));
    }

    [Theory]
    [InlineData(1_000_000UL, 0UL)]
    [InlineData(2_000_000UL, 100_000UL)]
    [InlineData(4_000_000UL, 300_000UL)]
    [InlineData(8_000_000UL, 700_000UL)]
    [InlineData(1_500_000UL, 50_000UL)]
    public void AgriculturalDemandTracksSurvivingCapitalAboveReference(ulong capital, ulong expected)
    {
        var policy = SuefProgressiveInventoryDemand.Basic(1_000_000UL, 1_000_000UL);
        var rows = policy.Integrate(FoundationInventoryDemandSource.Agriculture, capital).ToArray();
        if (expected == 0UL) { Assert.Empty(rows); return; }
        Assert.Equal(new uint[] {1U, 2U}, rows.Select(r => r.Commodity.Value).ToArray());
        Assert.All(rows, r => Assert.Equal((BigInteger)expected * 1_000_000UL * policy.IntegrationDenominator, r.Numerator));
    }

    [Fact]
    public void MatrixAndRoadEndpointSplitPreserveExactAttribution()
    {
        var policy = SuefProgressiveInventoryDemand.Basic(1_000_000UL, 2_000_000UL);
        Assert.Equal(BigInteger.One, policy.IntegrationDenominator);
        var forest = Assert.Single(policy.Integrate(FoundationInventoryDemandSource.Forestry, 2_000_000UL));
        var stone = Assert.Single(policy.Integrate(FoundationInventoryDemandSource.Stone, 2_000_000UL));
        Assert.Equal(2U, forest.Commodity.Value);
        Assert.Equal(1U, stone.Commodity.Value);
        Assert.Equal(new BigInteger(50_000_000_000UL), forest.Numerator);
        Assert.Equal(forest.Numerator, stone.Numerator);
        var fine = new GoldbergParameters(3, 0);
        var a = new PhysicalTacticalTileId(fine, new StrategicCellId(1UL));
        var b = new PhysicalTacticalTileId(fine, new StrategicCellId(2UL));
        var owner = new CivilizationId(1UL);
        var edge = new PhysicalTacticalEdgeId(fine, new StrategicEdgeId(1UL));
        var road = policy.Integrate(FoundationInventoryDemandSource.GroundLogistics, 4_000_000UL).ToArray();
        var raw = road.SelectMany(r => new[] {a,b}.Select(node =>
            new FoundationInventoryDemandProjector.Contribution(owner,node,r.Commodity,
                FoundationInventoryDemandSource.GroundLogistics,null,edge,4_000_000UL,r.Numerator))).ToArray();
        var attributed = FoundationInventoryDemandProjector.Attribute(raw, 2_000_000UL * policy.IntegrationDenominator);
        Assert.Equal(4, attributed.Length);
        Assert.Equal(100_000UL, attributed.Where(r => r.Commodity.Value == 1U).Aggregate(0UL,(s,r)=>s+r.DemandMicro));
        Assert.Equal(200_000UL, attributed.Where(r => r.Commodity.Value == 2U).Aggregate(0UL,(s,r)=>s+r.DemandMicro));
    }

    [Fact]
    public void LegacyAdmissionStaysStrictAndExistingRampArithmeticIsUnchanged()
    {
        var old = FoundationInventoryDemandPolicy.CreateCandidate();
        var transition = new FoundationInventoryDemandTransition(FoundationInventoryDemandSource.Agriculture,
            new CommodityId(1U),1_000_000UL,1_000_000UL,100_000UL);
        Assert.Throws<ArgumentException>(()=>new FoundationInventoryDemandPolicy(old.Coefficients,new[]{transition}));
        Assert.Throws<ArgumentException>(()=>new FoundationInventoryDemandPolicy(Array.Empty<FoundationInventoryDemandCoefficient>()));
        var ramp = new FoundationInventoryDemandTransition(FoundationInventoryDemandSource.Agriculture,
            new CommodityId(1U),1_000_000UL,3_000_000UL,300_000UL);
        var legacy = new FoundationInventoryDemandPolicy(old.Coefficients,new[]{ramp});
        var mixed = new FoundationInventoryDemandPolicy(old.Coefficients,new[]{
            ramp, new FoundationInventoryDemandTransition(FoundationInventoryDemandSource.Stone,
                new CommodityId(1U),1_000_000UL,1_000_000UL,100_000UL)},true);
        var x = legacy.Integrate(FoundationInventoryDemandSource.Agriculture,2_000_000UL).ToArray();
        var y = mixed.Integrate(FoundationInventoryDemandSource.Agriculture,2_000_000UL).ToArray();
        Assert.Equal(legacy.IntegrationDenominator,mixed.IntegrationDenominator);
        Assert.Equal(x,y);
        Assert.Equal((BigInteger)250_000UL*1_000_000UL*legacy.IntegrationDenominator,
            x.Single(r=>r.Commodity.Value==1U).Numerator);
        Assert.Equal((BigInteger)150_000UL*1_000_000UL*mixed.IntegrationDenominator,
            mixed.Integrate(FoundationInventoryDemandSource.Stone,2_000_000UL).Single(r=>r.Commodity.Value==1U).Numerator);
    }

    [Fact]
    public void PrimitiveThresholdComposesWithRootExposureRatherThanExponentialMoney()
    {
        var ladder=SuefBasicStructuralCalibration.Ladder(4);
        var policy=SuefProgressiveInventoryDemand.Basic(1_000_000UL,1_000_000UL);
        foreach(var source in new[]{FoundationInventoryDemandSource.Agriculture,FoundationInventoryDemandSource.Forestry,
            FoundationInventoryDemandSource.Stone,FoundationInventoryDemandSource.GroundLogistics})
        {
            SuefLevelMaintenanceDemand.Reading Read(ulong stock)=>SuefLevelMaintenanceDemand.Read(policy,ladder,source,stock,
                SuefLevelMaintenanceDemand.ExposureLaw.SquareRoot);
            Assert.Empty(Read(0).Rows);
            Assert.Empty(Read(1_000_000).Rows);
            var l4=Read(8_000_000);
            var rates=policy.Transitions.Where(r=>r.Source==source).ToDictionary(r=>r.Commodity,r=>r.AdvancedMicroGoodsPerWholeCapital);
            Assert.Equal(rates.Count,l4.Rows.Count);
            foreach(var row in l4.Rows)
                Assert.Equal((BigInteger)rates[row.Commodity]*l4.Denominator,row.Numerator);
            var l2=Read(2_000_000);
            var half=Read(1_500_000);
            foreach(var row in l2.Rows)
                Assert.Equal(row.Numerator,2*half.Rows.Single(r=>r.Commodity==row.Commodity).Numerator);
            Console.WriteLine($"GA_ECON_PRIMITIVE_ROOT source={source} l1=0 l2_micro={l2.Rows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Numerator)/l2.Denominator} l4_micro={l4.Rows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Numerator)/l4.Denominator}");
        }
    }
}
