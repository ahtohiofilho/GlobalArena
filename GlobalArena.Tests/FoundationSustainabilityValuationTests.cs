using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationSustainabilityValuationTests
{
    private static BigInteger Money(ulong micro) => GlobalArenaMoneyScale.FromMoneyMicro(micro);

    [Fact]
    public void ObservedZeroIsNotMissingAndAllDemandIsValued()
    {
        var r = FoundationSustainabilityValuationCandidate.Evaluate(Money(0), Money(3_000_000),
            new (ulong, ulong?)[] { (1_000_000, 2_000_000), (500_000, null),
                (4_000_000, 0), (0, null) });
        Assert.Equal(new BigInteger(5_000_000), r.ObservedDemandMicro);
        Assert.Equal(new BigInteger(500_000), r.UnpricedDemandMicro);
        Assert.Equal(Money(2_000_000), r.ObservedBurdenScaled);
        Assert.Equal(Money(500_000), r.ReferenceBurdenScaled);
        Assert.Equal(Money(2_500_000), r.TotalBurdenScaled);
        Assert.Equal(Money(500_000), r.OperatingResultScaled);
        Assert.Equal(Money(500_000), r.ProjectedCashScaled);
        Assert.Equal(BigInteger.Zero, r.UncoveredScaled);
        Assert.False(r.IsCommitted);
    }

    [Theory]
    [InlineData(0UL, 0UL, 2_000_000UL)]
    [InlineData(1_000_000UL, 0UL, 1_000_000UL)]
    [InlineData(2_000_000UL, 0UL, 0UL)]
    [InlineData(3_000_000UL, 1_000_000UL, 0UL)]
    public void DeficitConsumesCashBeforeUncoveredPressure(ulong cash, ulong remaining, ulong uncovered)
    {
        var r = FoundationSustainabilityValuationCandidate.Evaluate(Money(cash), Money(1_000_000),
            new (ulong, ulong?)[] { (3_000_000, null) });
        Assert.Equal(-Money(2_000_000), r.OperatingResultScaled);
        Assert.Equal(Money(remaining), r.ProjectedCashScaled);
        Assert.Equal(Money(uncovered), r.UncoveredScaled);
        Assert.Equal(Money(cash) + r.OperatingResultScaled, r.ProjectedCashScaled - r.UncoveredScaled);
    }

    [Fact]
    public void ExactArithmeticPreservesLocationSpecificQuotesAndLargeQuantities()
    {
        var rows = new (ulong, ulong?)[] { (ulong.MaxValue, ulong.MaxValue), (1, 2), (1, 3), (1, null) };
        var r = FoundationSustainabilityValuationCandidate.Evaluate(BigInteger.Zero, BigInteger.Zero, rows);
        var reverse = FoundationSustainabilityValuationCandidate.Evaluate(BigInteger.Zero, BigInteger.Zero, rows.Reverse());
        Assert.Equal(r, reverse);
        Assert.Equal(((BigInteger)ulong.MaxValue * ulong.MaxValue + 5) *
            FoundationPhysicalEconomicAccountingProposal.BasisPoints, r.ObservedBurdenScaled);
        Assert.Equal(r.TotalBurdenScaled, r.UncoveredScaled);
        Assert.Equal(BigInteger.Zero, r.ProjectedCashScaled);
    }

    [Fact]
    public void NoDemandAndInvalidCashAreExplicit()
    {
        var empty = Array.Empty<(ulong, ulong?)>();
        var r = FoundationSustainabilityValuationCandidate.Evaluate(Money(1), Money(2), empty);
        Assert.Equal(Money(3), r.ProjectedCashScaled);
        Assert.Equal(BigInteger.Zero, r.TotalBurdenScaled);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationSustainabilityValuationCandidate.Evaluate(-Money(1), Money(2), empty));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationSustainabilityValuationCandidate.Evaluate(Money(1), -Money(2), empty));
    }

    // Characterization only: this documents the current candidate's incentive
    // discontinuity, not an approved gameplay rule or a solver certification.
    [Fact]
    public void MissingReferenceCanMakeStoppingScarceProductionImproveCandidateResult()
    {
        // D=1, Q=1/4, p=sqrt(D/Q)=2; one owner sells locally, no freight.
        var scarce = FoundationSustainabilityValuationCandidate.Evaluate(Money(0),
            Money(500_000), new (ulong, ulong?)[] { (1_000_000, 2_000_000) });
        var absent = FoundationSustainabilityValuationCandidate.Evaluate(Money(0),
            Money(0), new (ulong, ulong?)[] { (1_000_000, null) });
        Assert.Equal(-Money(1_500_000), scarce.OperatingResultScaled);
        Assert.Equal(-Money(1_000_000), absent.OperatingResultScaled);
        Assert.Equal(Money(500_000),
            absent.OperatingResultScaled - scarce.OperatingResultScaled);
        Assert.False(scarce.IsCommitted);
        Assert.False(absent.IsCommitted);
    }

    [Fact]
    public void MissingReferenceIsNotAnObservedQuoteAndCannotCreateRevenue()
    {
        var r = FoundationSustainabilityValuationCandidate.Evaluate(Money(2_000_000),
            Money(0), new (ulong, ulong?)[] { (1_000_000, null), (1_000_000, 0) });
        Assert.Equal(new BigInteger(1_000_000), r.UnpricedDemandMicro);
        Assert.Equal(new BigInteger(1_000_000), r.ObservedDemandMicro);
        Assert.Equal(Money(1_000_000), r.ReferenceBurdenScaled);
        Assert.Equal(BigInteger.Zero, r.ObservedBurdenScaled);
        Assert.Equal(Money(1_000_000), r.ProjectedCashScaled);
        Assert.False(r.IsCommitted);
    }
}
