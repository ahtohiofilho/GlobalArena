using System.Numerics;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationAiExpansionEstimateTests
{
    private static readonly CommodityId A=new(1U),B=new(2U);
    private static readonly PhysicalTacticalTileId Source=new(new GoldbergParameters(18,0),new(1UL));
    private static readonly PhysicalTacticalTileId Destination=new(new GoldbergParameters(18,0),new(2UL));
    private static FoundationAiRealizedIncomeEvidence Evidence() =>
        new(new CivilizationId(1UL),Source,1UL,default,1_000_000UL,100,
            new[]{new FoundationAiObservedItemIncome(A,10UL,100),new FoundationAiObservedItemIncome(B,0UL,0)});
    private static FoundationAiExpansionEstimate Estimate(ulong origin,ulong dest,ulong unknown=0UL,ulong delay=1_400_000UL) =>
        FoundationAiExpansionEstimate.Create(1UL,new PhysicalWorkerId(1UL),new(Source,Destination,0,0,delay),Evidence(),
            new Dictionary<CommodityId,ulong>{{A,origin}},new Dictionary<CommodityId,ulong>{{A,dest},{B,unknown}});
    [Fact]
    public void SameObservedUnitRevenueAndActualDelayDetermineIncrement()
    {
        var result=Estimate(10UL,20UL);
        Assert.Equal(new BigInteger(100),result.SourceNet!.Value);
        Assert.Equal(new BigInteger(200),result.DestinationNet!.Value);
        Assert.Equal(new BigInteger(100),result.Quote!.IncrementalNetIncomePerTurnScaled);
        Assert.Equal(new BigInteger(720_000_000),FoundationEconomicOpportunityComparison.Evaluate(result.Quote,10_000_000UL).IncrementalMoneyNumerator);
    }
    [Fact]
    public void UnknownDestinationActivityIsNotValuedAtZero()
    {
        var result=Estimate(10UL,0UL,10UL);
        Assert.Null(result.DestinationNet);
        Assert.Null(result.Quote);
        Assert.Equal(1,result.DestinationUnknownItems);
        var partial=Estimate(10UL,20UL,10UL);
        Assert.NotNull(partial.Quote);
        Assert.Equal(1,partial.DestinationUnknownItems);
        Assert.Equal(new BigInteger(200),partial.DestinationNet!.Value);
    }
    [Fact]
    public void PhysicalZeroAndKnownUnprofitableExpansionRemainDistinguishable()
    {
        var zero=Estimate(10UL,0UL);
        Assert.Equal(BigInteger.Zero,zero.DestinationNet!.Value);
        Assert.NotNull(zero.Quote);
        Assert.True(FoundationEconomicOpportunityComparison.Evaluate(zero.Quote!,10_000_000UL).IncrementalMoneyNumerator<0);
        Assert.True(FoundationEconomicOpportunityComparison.Evaluate(Estimate(10UL,20UL,delay:9_000_000UL).Quote!,10_000_000UL).IncrementalMoneyNumerator<0);
    }
}
