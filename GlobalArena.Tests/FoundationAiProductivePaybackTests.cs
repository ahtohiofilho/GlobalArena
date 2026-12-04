using System.Numerics;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationAiProductivePaybackTests
{
    private const ulong T=1_000_000UL;
    private static readonly CommodityId A=new(1U),B=new(2U);
    private static readonly PhysicalTacticalTileId Node=new(new GoldbergParameters(18,0),new(1UL));
    private static FoundationEconomicOpportunityQuote Quote(FoundationEconomicOpportunityKind kind, long gain=10) =>
        new(kind,1UL,2*T,20,5,gain);

    [Fact]
    public void PaybackIncludesDelayForgoneProductionAndUpfrontMoney()
    {
        var q=Quote(FoundationEconomicOpportunityKind.Expansion);
        Assert.Equal(new BigInteger(5*T),FoundationAiPaybackPreference.BreakEvenMicro(q)!.Value);
        Assert.Equal(BigInteger.Zero,FoundationEconomicOpportunityComparison.Evaluate(q,5*T).IncrementalMoneyNumerator);
        Assert.True(FoundationEconomicOpportunityComparison.Evaluate(q,5*T-1UL).IncrementalMoneyNumerator<0);
        Assert.Null(FoundationAiPaybackPreference.BreakEvenMicro(Quote(FoundationEconomicOpportunityKind.Expansion,0)));
        Assert.Null(FoundationAiPaybackPreference.BreakEvenMicro(Quote(FoundationEconomicOpportunityKind.Expansion,-1)));
    }

    [Fact]
    public void SameEconomicQuoteCanPassDifferentProfileThresholdsWithoutChangingItsScore()
    {
        var patient=new FoundationAiPaybackPreference(5*T,3*T,8*T);
        var cautious=new FoundationAiPaybackPreference(4*T,3*T,8*T);
        var q=Quote(FoundationEconomicOpportunityKind.Expansion);
        Assert.True(patient.Accepts(q));
        Assert.False(cautious.Accepts(q));
        Assert.False(patient.Accepts(q with {Kind=FoundationEconomicOpportunityKind.Logistics}));
        Assert.True(cautious.Accepts(q with {Kind=FoundationEconomicOpportunityKind.ProductiveCapital}));
        Assert.Equal(new BigInteger(50)*T,FoundationEconomicOpportunityComparison.Evaluate(q,10*T).IncrementalMoneyNumerator);
        Assert.Throws<ArgumentOutOfRangeException>(()=>new FoundationAiPaybackPreference(0,3*T,8*T).Accepts(q));
    }

    [Fact]
    public void FractionalPaybackRoundsUpAndLargeValuesRemainExact()
    {
        var q=new FoundationEconomicOpportunityQuote(FoundationEconomicOpportunityKind.Expansion,1UL,1UL,1,0,3);
        Assert.Equal(new BigInteger(333_335),FoundationAiPaybackPreference.BreakEvenMicro(q)!.Value);
        var large=q with {UpfrontMoneyScaled=BigInteger.Pow(10,40),IncrementalNetIncomePerTurnScaled=1};
        Assert.Equal(BigInteger.Pow(10,40)*T+1,FoundationAiPaybackPreference.BreakEvenMicro(large)!.Value);
    }

    private static FoundationAiProductiveOpportunity Candidate() =>
        new(new FoundationProductiveTarget(Node,FoundationProductiveActivity.Forestry),2*T,1_400_000UL,0,0);

    private static FoundationAiRealizedIncomeEvidence Evidence() =>
        new(new CivilizationId(1UL),Node,1UL,default,2*T,100,
            new[]{new FoundationAiObservedItemIncome(A,10UL,100),new FoundationAiObservedItemIncome(B,0UL,0)});

    [Fact]
    public void ProductiveGainUsesObservedNetAndCapitalResponseRatherThanGrossPrice()
    {
        var e=FoundationAiProductiveEstimate.Create(1UL,Candidate(),Evidence(),
            new[]{new FoundationAiCapitalOutputChange(A,10UL,15UL)},20);
        Assert.Equal(1,e.ObservedItems);
        Assert.Equal(0,e.UnknownItems);
        var q=e.Quote!;
        Assert.Equal(new BigInteger(50),q.IncrementalNetIncomePerTurnScaled);
        Assert.Equal(new BigInteger(50),q.ForgoneNetIncomePerTurnScaled);
        Assert.Equal(2*T,q.DelayMicro);
        Assert.Equal(new BigInteger(4_400_000),FoundationAiPaybackPreference.BreakEvenMicro(q)!.Value);
    }

    [Fact]
    public void MissingSalesAndZeroTechnicalBaselineDoNotFabricateReturn()
    {
        var unknown=FoundationAiProductiveEstimate.Create(1UL,Candidate(),Evidence(),
            new[]{new FoundationAiCapitalOutputChange(B,10UL,15UL)},20);
        Assert.Null(unknown.Quote);
        Assert.Equal(1,unknown.UnknownItems);
        var partial=FoundationAiProductiveEstimate.Create(1UL,Candidate(),Evidence(),
            new[]{new FoundationAiCapitalOutputChange(A,10UL,15UL),new FoundationAiCapitalOutputChange(B,0UL,10UL)},20);
        Assert.Equal(1,partial.UnknownItems);
        Assert.Equal(new BigInteger(50),partial.Quote!.IncrementalNetIncomePerTurnScaled);
    }
}
