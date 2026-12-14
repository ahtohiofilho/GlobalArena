using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefLocalGrowthPopulationForecastTests
{
    private static CommodityId Item(uint id)=>new(id);
    private static PhysicalWorkerId Worker(ulong id)=>new(id);
    private static SuefLocalGrowthCommodity[] Rows(int residents,ulong crop,ulong alternative=0UL)
        =>Enumerable.Range(1,20).Select(i=>
        {
            ulong d=i<=2?1_000_000UL:i<=8?1_250_000UL:50_000UL;
            return new SuefLocalGrowthCommodity(Item((uint)i),checked((ulong)residents*d),
                0UL,d,i==4?crop:i==3?alternative:0UL);
        }).ToArray();
    private static SuefLocalGrowthChoice[] Choices(ulong crop,ulong alternative=0UL)
        =>Enumerable.Range(1,20).Select(i=>new SuefLocalGrowthChoice(
            SuefLocalGrowthSurplus.Role(Item((uint)i)),Item((uint)i),i==4?crop:i==3?alternative:0UL)).ToArray();
    private static SuefLocalGrowthResident Resident(ulong id,uint item,ulong h)
        =>new(Worker(id),Item(item),new BigInteger(h));

    [Fact]
    public void SingleFounderAgreesWithExistingForwardForecastInOneCropCase()
    {
        var rows=Rows(1,1_500_000UL);
        var choices=Choices(1_500_000UL);
        var old=SuefLocalGrowthSurplus.ForecastSingleFounder(rows,choices,Worker(1),Worker(2),
            Item(4U),BigInteger.One*1_000_000UL,1_000_000UL,11UL,25UL);
        var result=Assert.IsType<SuefLocalGrowthPopulationForecastResult>(
            SuefLocalGrowthPopulationForecast.TryForecast(rows,choices,new[]{Resident(1,4,1_000_000UL)},
                Worker(2),1_000_000UL,11UL,25UL,100L));
        Assert.Equal(old.MinimumIncrementalScaled,result.MinimumExpectedScaled);
        Assert.Equal(old.MaximumIncrementalScaled,result.MaximumExpectedScaled);
        Assert.All(result.Cases,c=>Assert.Single(c.Parents));
    }

    [Fact]
    public void TwoResidentsPositiveReturnWithDifferentPriorHAndNoSecondPurchaseRuleHere()
    {
        var rows=Rows(2,3_000_000UL);
        var choices=Choices(1_500_000UL);
        var people=new[]{Resident(1,4,800_000UL),Resident(9,4,1_200_000UL)};
        var result=Assert.IsType<SuefLocalGrowthPopulationForecastResult>(
            SuefLocalGrowthPopulationForecast.TryForecast(rows,choices,people,Worker(10),1_000_000UL,11UL,25UL,1000L));
        Assert.Equal(3,result.Cases.Count);
        Assert.True(result.MinimumExpectedScaled>BigInteger.Zero);
        Assert.Equal(result.MinimumExpectedScaled,result.MaximumExpectedScaled);
        foreach(var c in result.Cases)
        {
            Assert.Equal(new[]{Worker(1),Worker(9)},c.Parents.Select(p=>p.Parent).ToArray());
            Assert.Equal(c.Parents[0].MinimumIncrementalScaled,c.Parents[1].MinimumIncrementalScaled);
            // Current food is evenly shared, regardless of prior H.
            // Next per-worker H is sqrt(1.5) floored to 1.224744.
            const ulong q=1_837_116UL;
            var expected=Profit(3*q,3_750_000UL)-Profit(2*q,2_500_000UL);
            Assert.Equal(expected,c.MinimumExpectedScaled);
        }
    }

    private static BigInteger Profit(ulong q,ulong d)
    {
        var price=FoundationInfrastructureCapitalResponse.IntegerSquareRoot((BigInteger)d*1_000_000UL*1_000_000UL/q);
        return (BigInteger)(q-d)*price*FoundationPhysicalEconomicAccountingProposal.BasisPoints;
    }

    [Fact]
    public void DiverseChoicesRetainAllParentsAndStableResultsRegardlessOfInputOrder()
    {
        var rows=Rows(2,1_693_350UL,1_444_504UL);
        var choices=Choices(1_303_990UL,1_112_362UL);
        var residents=new[]{Resident(3,4,1_298_592UL),Resident(7,3,1_298_592UL)};
        SuefLocalGrowthPopulationForecastResult Read(SuefLocalGrowthCommodity[] r,SuefLocalGrowthChoice[] c,SuefLocalGrowthResident[] p)
            =>Assert.IsType<SuefLocalGrowthPopulationForecastResult>(
                SuefLocalGrowthPopulationForecast.TryForecast(r,c,p,Worker(8),1_000_000UL,11UL,25UL,1000L));
        var a=Read(rows,choices,residents);
        var b=Read(rows.Reverse().ToArray(),choices.Reverse().ToArray(),residents.Reverse().ToArray());
        Assert.Equal(a.MinimumExpectedScaled,b.MinimumExpectedScaled);
        Assert.Equal(a.MaximumExpectedScaled,b.MaximumExpectedScaled);
        Assert.Equal(a.WorkerEvaluationBudget,b.WorkerEvaluationBudget);
        foreach(var c in a.Cases)
        {
            Assert.Equal(2,c.Parents.Count);
            Assert.True(c.MinimumExpectedScaled<=c.MaximumExpectedScaled);
            Assert.Equal(SuefLocalGrowthSurplus.ExpectedIncrementalSurplus(c.Parents.Select(p=>(1,p.MinimumIncrementalScaled))),c.MinimumExpectedScaled);
        }
        Assert.Equal(a.Cases.Min(c=>c.MinimumExpectedScaled),a.MinimumExpectedScaled);
        Assert.Equal(a.Cases.Max(c=>c.MaximumExpectedScaled),a.MaximumExpectedScaled);
    }

    [Fact]
    public void BudgetNeverSilentlyDropsParentsAndSupplyMustReconcile()
    {
        var rows=Rows(2,3_000_000UL);
        var choices=Choices(1_500_000UL);
        var people=new[]{Resident(1,4,1_000_000UL),Resident(2,4,1_000_000UL)};
        SuefLocalGrowthPopulationForecastResult? Read(long budget)=>SuefLocalGrowthPopulationForecast.TryForecast(
            rows,choices,people,Worker(3),1_000_000UL,11UL,25UL,budget);
        var result=Assert.IsType<SuefLocalGrowthPopulationForecastResult>(Read(1000L));
        Assert.Null(Read(result.WorkerEvaluationBudget-1L));
        Assert.NotNull(Read(result.WorkerEvaluationBudget));
        rows[3]=rows[3] with {ExistingSupplyMicro=2_999_999UL};
        Assert.Throws<ArgumentException>(()=>Read(1000L));
    }
}
