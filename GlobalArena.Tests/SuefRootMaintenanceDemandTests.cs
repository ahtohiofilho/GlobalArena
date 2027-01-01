using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefRootMaintenanceDemandTests
{
    private const ulong U=1_000_000UL;
    private static readonly FoundationCapitalInvestmentLadder Ladder=SuefBasicStructuralCalibration.Ladder(4);
    private const SuefLevelMaintenanceDemand.ExposureLaw Root=SuefLevelMaintenanceDemand.ExposureLaw.SquareRoot;

    private static BigInteger Total(SuefLevelMaintenanceDemand.Reading r)
        =>r.Rows.Aggregate(BigInteger.Zero,(sum,row)=>sum+row.Numerator);

    [Fact]
    public void NominalRungsPreservePrimitiveCompositionAndRootExposureForEverySource()
    {
        var policy=FoundationInventoryDemandPolicy.CreateMaturingCandidate();
        BigInteger scale=SuefLevelMaintenanceDemand.RootScale;
        foreach(var source in Enum.GetValues<FoundationInventoryDemandSource>())
        {
            var l1=SuefLevelMaintenanceDemand.Read(policy,Ladder,source,U);
            Assert.Empty(SuefLevelMaintenanceDemand.Read(policy,Ladder,source,0,Root).Rows);
            for(int level=1;level<=4;level++)
            {
                var result=SuefLevelMaintenanceDemand.Read(policy,Ladder,source,Ladder.Levels[level-1],Root);
                Assert.Equal(l1.Rows.Select(r=>r.Commodity),result.Rows.Select(r=>r.Commodity));
                var q=FoundationInfrastructureCapitalResponse.IntegerSquareRoot(level*scale*scale);
                Assert.True(q*q<=level*scale*scale&&(q+1)*(q+1)>level*scale*scale);
                foreach(var row in result.Rows)
                {
                    var baseline=l1.Rows.Single(r=>r.Commodity==row.Commodity);
                    Assert.Equal(baseline.Numerator*q*result.Denominator,
                        row.Numerator*scale*l1.Denominator);
                }
                if(level==1||level==4)
                    Assert.Equal(Total(l1)*(level==1?1:2)*result.Denominator,
                        Total(result)*l1.Denominator);
            }
        }
        var sourceFarm=FoundationInventoryDemandSource.Agriculture;
        var floors=Enumerable.Range(1,4).Select(level=>{
            var r=SuefLevelMaintenanceDemand.Read(policy,Ladder,sourceFarm,Ladder.Levels[level-1],Root);
            return Total(r)/r.Denominator;
        }).ToArray();
        Assert.Equal(new BigInteger[]{207000,292742,358534,414000},floors);
        Console.WriteLine($"GA_ECON_ROOT_MAINT farm_micro={string.Join(",",floors)}");
    }

    [Fact]
    public void WornStockInterpolatesContinuouslyWithoutFloorOrRoundingPerAsset()
    {
        var policy=FoundationInventoryDemandPolicy.CreateCandidate();
        var source=FoundationInventoryDemandSource.Agriculture;
        SuefLevelMaintenanceDemand.Reading Read(ulong stock)
            =>SuefLevelMaintenanceDemand.Read(policy,Ladder,source,stock,Root);
        var half=Read(U/2);var first=Read(U);
        Assert.Equal(Total(first),2*Total(half));
        Assert.Equal(first.Denominator,half.Denominator);
        var second=Read(2*U);var midpoint=Read(3*U/2);
        Assert.Equal(Total(first)+Total(second),2*Total(midpoint));
        foreach(ulong stock in Ladder.Levels.Take(3))
        {
            var below=Read(stock-1);var at=Read(stock);var above=Read(stock+1);
            Assert.True(Total(below)<=Total(at)&&Total(at)<=Total(above));
            Assert.True(Total(above)-Total(below)<at.Denominator);
        }
        Assert.Throws<ArgumentException>(()=>Read(8*U+1));
    }

    [Fact]
    public void MaterialTransitionsRemainAtOriginalCapitalCoordinatesAndNonnegative()
    {
        var source=FoundationInventoryDemandSource.Agriculture;
        var primitive=FoundationInventoryDemandPolicy.CreateCandidate();
        var policy=new FoundationInventoryDemandPolicy(primitive.Coefficients,new[]{
            new FoundationInventoryDemandTransition(source,new CommodityId(1U),U,2*U,200_000UL),
            new FoundationInventoryDemandTransition(source,new CommodityId(2U),U,2*U,0UL),
            new FoundationInventoryDemandTransition(source,new CommodityId(13U),U,2*U,100_000UL)});
        SuefLevelMaintenanceDemand.Reading Read(ulong stock)
            =>SuefLevelMaintenanceDemand.Read(policy,Ladder,source,stock,Root);
        var l1=Read(U);var l2=Read(2*U);var l3=Read(4*U);
        BigInteger scale=SuefLevelMaintenanceDemand.RootScale;
        var q=FoundationInfrastructureCapitalResponse.IntegerSquareRoot(2*scale*scale);
        BigInteger Value(SuefLevelMaintenanceDemand.Reading r,uint item)
            =>r.Rows.SingleOrDefault(x=>x.Commodity.Value==item)?.Numerator??BigInteger.Zero;
        Assert.Equal(BigInteger.Zero,Value(l1,13));
        // The original [L1,L2] average marginal rates are
        // 150k wood, 50k stone and 50k new iron per unit exposure.
        foreach(var (item,rate) in new (uint,ulong)[]{(1,150_000),(2,50_000),(13,50_000)})
            Assert.Equal((Value(l2,item)-Value(l1,item))*scale,
                l2.Denominator*rate*(q-scale));
        Assert.Equal(Value(l2,2),Value(l3,2));
        Assert.True(Value(l3,13)>Value(l2,13));
    }

    [Fact]
    public void ReferenceComparisonUsesExistingD1WithNoProfitAssertion()
    {
        var policy=FoundationInventoryDemandPolicy.CreateMaturingCandidate();
        foreach(var (item,source) in new[]{
            (1U,FoundationInventoryDemandSource.Forestry),(2U,FoundationInventoryDemandSource.Stone),
            (3U,FoundationInventoryDemandSource.Agriculture)})
        foreach(ulong natural in new[]{U,1_500_000UL})
        foreach(int dry in new[]{1000,4000})
        for(int level=1;level<=4;level++)
        foreach(int workers in new[]{1,level}.Distinct())
        {
            ulong stock=Ladder.Levels[level-1];
            BigInteger effort=(BigInteger)workers*U;
            var asset=new FoundationLevelTerritorialProductivity.Asset(1,stock,stock,
                FoundationTechnicalProductionCatalog.For(new CommodityId(item)).ReferenceCapitalMoneyMicro,
                natural,effort,effort*U);
            var output=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,1000,dry,
                new[]{new FoundationContinuousTerritorialProductivity.Use(asset,1_000_000,1_000_000)}).Sites.Single().Output;
            var root=SuefLevelMaintenanceDemand.Read(policy,Ladder,source,stock,Root);
            var linear=SuefLevelMaintenanceDemand.Read(policy,Ladder,source,stock);
            Assert.True(Total(root)*linear.Denominator<=Total(linear)*root.Denominator);
            Console.WriteLine($"GA_ECON_ROOT_REFERENCE family={source} natural={natural} dry={dry} level={level} workers={workers} output_micro={output} root_upkeep_micro={Total(root)/root.Denominator} linear_upkeep_micro={Total(linear)/linear.Denominator}");
        }
    }
}
