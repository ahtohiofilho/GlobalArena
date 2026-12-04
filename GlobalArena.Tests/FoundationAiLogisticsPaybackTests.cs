using System.Numerics;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationAiLogisticsPaybackTests
{
    private static readonly PhysicalTacticalTileId Node=new(new GoldbergParameters(18,0),new(1UL));
    private static FoundationAiInvestmentOpportunity Candidate() =>
        new(default,Node,10UL,1_000_000UL,100UL,80UL);
    private static FoundationAiRealizedIncomeEvidence Evidence(ulong time=1_000_000UL) =>
        new(new CivilizationId(1UL),Node,1UL,default,time,100_000,
            Array.Empty<FoundationAiObservedItemIncome>());
    [Fact]
    public void OnlySellerCargoEntersDirectSavingsAndExactPayback()
    {
        var e=FoundationAiLogisticsEstimate.Create(1UL,Candidate(),Evidence(),3UL,1_400_000UL,1_000_000);
        var q=e.Quote!;
        Assert.Equal(new BigInteger(600_000),q.IncrementalNetIncomePerTurnScaled);
        Assert.Equal(new BigInteger(100_000),q.ForgoneNetIncomePerTurnScaled);
        Assert.Equal(2_000_000UL,q.DelayMicro);
        Assert.Equal(new BigInteger(4_000_000),FoundationAiPaybackPreference.BreakEvenMicro(q)!.Value);
        Assert.False(new FoundationAiPaybackPreference(1_000_000,3_000_000,1_000_000).Accepts(q));
        Assert.True(new FoundationAiPaybackPreference(1_000_000,4_000_000,1_000_000).Accepts(q));
    }
    [Fact]
    public void BuyerOnlyParticipantHasNoDirectSellerSaving()
    {
        var q=FoundationAiLogisticsEstimate.Create(1UL,Candidate(),Evidence(),0UL,1_000_000UL,1_000_000).Quote!;
        Assert.Equal(BigInteger.Zero,q.IncrementalNetIncomePerTurnScaled);
        Assert.Null(FoundationAiPaybackPreference.BreakEvenMicro(q));
    }
    [Fact]
    public void MissingBuilderEvidenceIsNotAZeroCost()
    {
        Assert.Null(FoundationAiLogisticsEstimate.Create(1UL,Candidate(),Evidence(0),3UL,1_000_000UL,1_000_000).Quote);
        Assert.Throws<ArgumentException>(()=>FoundationAiLogisticsEstimate.Create(1UL,Candidate(),Evidence(),11UL,1_000_000UL,1_000_000));
    }
}
