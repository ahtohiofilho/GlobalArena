using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefLevelMaintenanceDemandTests
{
    private const ulong U=1_000_000UL;
    private static readonly FoundationCapitalInvestmentLadder Ladder=SuefBasicStructuralCalibration.Ladder(4);

    private static void Equal(SuefLevelMaintenanceDemand.Reading reading,uint item,ulong expected)
        =>Assert.Equal((BigInteger)expected*reading.Denominator,
            reading.Rows.SingleOrDefault(r=>r.Commodity.Value==item)?.Numerator??BigInteger.Zero);

    [Fact]
    public void PrimitiveRungsRetainL1BasketAndGrowLinearlyForAllSources()
    {
        var policy=FoundationInventoryDemandPolicy.CreateMaturingCandidate();
        foreach(var source in Enum.GetValues<FoundationInventoryDemandSource>())
        {
            var original=policy.Integrate(source,U).ToDictionary(r=>r.Commodity,r=>r.Numerator);
            Assert.Empty(SuefLevelMaintenanceDemand.Read(policy,Ladder,source,0).Rows);
            for(int level=1;level<=4;level++)
            {
                var result=SuefLevelMaintenanceDemand.Read(policy,Ladder,source,Ladder.Levels[level-1]);
                Assert.Equal(original.Count,result.Rows.Count);
                foreach(var row in result.Rows)
                    Assert.Equal(original[row.Commodity]*level*result.Denominator,
                        row.Numerator*U*policy.IntegrationDenominator);
            }
        }
        var agriculture=FoundationInventoryDemandSource.Agriculture;
        var l4=SuefLevelMaintenanceDemand.Read(policy,Ladder,agriculture,8*U);
        Equal(l4,1,400_000);Equal(l4,2,400_000);Equal(l4,17,20_000);
        Equal(l4,9,4_000);Equal(l4,10,4_000);
        Assert.Equal(828_000*l4.Denominator,l4.Rows.Aggregate(BigInteger.Zero,(s,r)=>s+r.Numerator));
        Console.WriteLine("GA_ECON_LEVEL_MAINT primitive_agriculture=207000,414000,621000,828000 old=207000,414000,828000,1656000");
    }

    [Fact]
    public void WornStockHasContinuousFractionalExposureAndNoPrimitiveFloor()
    {
        var policy=FoundationInventoryDemandPolicy.CreateCandidate();
        var source=FoundationInventoryDemandSource.Agriculture;
        foreach(var (stock,expected) in new (ulong,ulong)[]{
            (0,0),(U/2,50_000),(U,100_000),(3*U/2,150_000),
            (2*U,200_000),(3*U,250_000),(4*U,300_000),(6*U,350_000),(8*U,400_000)})
            Equal(SuefLevelMaintenanceDemand.Read(policy,Ladder,source,stock),1,expected);
        Assert.Throws<ArgumentException>(()=>SuefLevelMaintenanceDemand.Read(policy,Ladder,source,8*U+1));
        var uneven=new FoundationCapitalInvestmentLadder(new[]{2*U,5*U,9*U});
        Equal(SuefLevelMaintenanceDemand.Read(policy,uneven,source,9*U),1,600_000);
        Equal(SuefLevelMaintenanceDemand.Read(policy,uneven,source,7*U),1,500_000);
    }

    [Fact]
    public void ExistingMarginalCompositionTransitionsAreIntegratedAtActualCapitalCoordinates()
    {
        var source=FoundationInventoryDemandSource.Agriculture;
        var original=FoundationInventoryDemandPolicy.CreateCandidate();
        var policy=new FoundationInventoryDemandPolicy(original.Coefficients,new[]{
            new FoundationInventoryDemandTransition(source,new CommodityId(1U),U,2*U,200_000UL),
            new FoundationInventoryDemandTransition(source,new CommodityId(2U),U,2*U,0UL),
            new FoundationInventoryDemandTransition(source,new CommodityId(13U),U,2*U,100_000UL)});
        var l1=SuefLevelMaintenanceDemand.Read(policy,Ladder,source,U);
        Equal(l1,1,100_000);Equal(l1,2,100_000);Equal(l1,13,0);
        var l2=SuefLevelMaintenanceDemand.Read(policy,Ladder,source,2*U);
        Equal(l2,1,250_000);Equal(l2,2,150_000);Equal(l2,13,50_000);
        var l25=SuefLevelMaintenanceDemand.Read(policy,Ladder,source,3*U);
        Equal(l25,1,350_000);Equal(l25,2,150_000);Equal(l25,13,100_000);
        var l3=SuefLevelMaintenanceDemand.Read(policy,Ladder,source,4*U);
        Equal(l3,1,450_000);Equal(l3,2,150_000);Equal(l3,13,150_000);
        // No sudden jump or rounding at sub-micro level; the exact
        // integrated demand monotonically increases for every material.
        foreach(ulong boundary in new[]{U,2*U,4*U})
        {
            var before=SuefLevelMaintenanceDemand.Read(policy,Ladder,source,boundary-1);
            var at=SuefLevelMaintenanceDemand.Read(policy,Ladder,source,boundary);
            var after=SuefLevelMaintenanceDemand.Read(policy,Ladder,source,boundary+1);
            Assert.Equal(at.Denominator,before.Denominator);
            Assert.Equal(at.Denominator,after.Denominator);
            foreach(var row in at.Rows)
            {
                var b=before.Rows.SingleOrDefault(r=>r.Commodity==row.Commodity)?.Numerator??BigInteger.Zero;
                var a=after.Rows.Single(r=>r.Commodity==row.Commodity).Numerator;
                Assert.True(b<=row.Numerator&&row.Numerator<=a);
                Assert.True(a-b<at.Denominator);
            }
        }
    }

    [Fact]
    public void CompareReferenceUpgradesWithoutRequiringProfit()
    {
        var policy=FoundationInventoryDemandPolicy.CreateMaturingCandidate();
        foreach(var (item,source) in new[]{
            (1U,FoundationInventoryDemandSource.Forestry),(2U,FoundationInventoryDemandSource.Stone),
            (3U,FoundationInventoryDemandSource.Agriculture)})
        {
            var commodity=new CommodityId(item);
            var k=FoundationTechnicalProductionCatalog.For(commodity).ReferenceCapitalMoneyMicro;
            foreach(ulong natural in new[]{U,1_500_000UL})
            foreach(int dry in new[]{1000,4000})
            for(int level=1;level<=4;level++)
            foreach(int workers in new[]{1,level}.Distinct())
            {
                ulong stock=Ladder.Levels[level-1];
                BigInteger effort=(BigInteger)workers*U;
                var asset=new FoundationLevelTerritorialProductivity.Asset(1,stock,stock,k,natural,effort,effort*U);
                var output=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,1000,dry,
                    new[]{new FoundationContinuousTerritorialProductivity.Use(asset,1_000_000,1_000_000)}).Sites.Single().Output;
                var candidate=SuefLevelMaintenanceDemand.Read(policy,Ladder,source,stock);
                var linear=candidate.Rows.Aggregate(BigInteger.Zero,(s,r)=>s+r.Numerator)/candidate.Denominator;
                var old=policy.Integrate(source,stock).Aggregate(BigInteger.Zero,(s,r)=>s+r.Numerator)/(U*policy.IntegrationDenominator);
                Assert.True(linear<=old&&linear>0);
                Console.WriteLine($"GA_ECON_LEVEL_REFERENCE family={source} natural={natural} dry={dry} level={level} workers={workers} output_micro={output} old_upkeep_micro={old} linear_upkeep_micro={linear}");
            }
        }
    }
}
