using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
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

    [Theory]
    [InlineData(100UL, 0UL, 0UL, 100UL, 0UL)]
    [InlineData(100UL, 40UL, 40UL, 60UL, 0UL)]
    [InlineData(100UL, 100UL, 100UL, 0UL, 0UL)]
    [InlineData(100UL, 150UL, 100UL, 0UL, 50UL)]
    [InlineData(0UL, 0UL, 0UL, 0UL, 0UL)]
    public void RealizedMaintenanceConservesBothNeedsAndReceipts(
        ulong demand, ulong received, ulong maintained, ulong unmet, ulong excess)
    {
        ulong? price = received == 0UL ? null : 2_000_000UL;
        var r = FoundationRealizedMaintenance.Evaluate(demand, received, price);
        Assert.Equal(maintained, r.MaintainedMicro);
        Assert.Equal(unmet, r.UnmetMicro);
        Assert.Equal(excess, r.ExcessMicro);
        Assert.Equal((BigInteger)maintained * 2_000_000 *
            FoundationPhysicalEconomicAccountingProposal.BasisPoints, r.BurdenScaled);
        Assert.Equal(demand, r.MaintainedMicro + r.UnmetMicro);
        Assert.Equal(received, r.MaintainedMicro + r.ExcessMicro);
    }

    [Fact]
    public void SharedLocalQuoteDoesNotChargeAnOwnerWithoutReceipts()
    {
        var absent = FoundationRealizedMaintenance.Evaluate(100, 0, 2_000_000);
        var present = FoundationRealizedMaintenance.Evaluate(100, 40, 2_000_000);
        Assert.Equal(BigInteger.Zero, absent.BurdenScaled);
        Assert.Equal(100UL, absent.UnmetMicro);
        Assert.Equal(60UL, present.UnmetMicro);
        Assert.Equal(40UL, present.MaintainedMicro);
        Assert.Throws<InvalidOperationException>(() =>
            FoundationRealizedMaintenance.Evaluate(100, 1, null));
        Assert.Throws<InvalidOperationException>(() =>
            FoundationRealizedMaintenance.Evaluate(0, 1, 1));
    }

    [Fact]
    public void RealizedMaintenanceKeepsObservedZeroAndExactLargeAmounts()
    {
        var free = FoundationRealizedMaintenance.Evaluate(100, 40, 0);
        Assert.Equal(BigInteger.Zero, free.BurdenScaled);
        Assert.Equal(60UL, free.UnmetMicro);
        var large = FoundationRealizedMaintenance.Evaluate(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue);
        Assert.Equal((BigInteger)ulong.MaxValue * ulong.MaxValue *
            FoundationPhysicalEconomicAccountingProposal.BasisPoints, large.BurdenScaled);
        Assert.Equal(0UL, large.UnmetMicro);
    }

    [Fact]
    public void ScarceProductionImprovesMaterialSustenanceWithoutInventingCash()
    {
        var absent = FoundationRealizedMaintenance.Evaluate(1_000_000, 0, null);
        var scarce = FoundationRealizedMaintenance.Evaluate(1_000_000, 250_000, 2_000_000);
        var abundant = FoundationRealizedMaintenance.Evaluate(1_000_000, 4_000_000, 500_000);
        Assert.Equal(BigInteger.Zero, absent.BurdenScaled);
        Assert.Equal(BigInteger.Zero, Money(500_000) - scarce.BurdenScaled);
        Assert.Equal(Money(1_500_000), Money(2_000_000) - abundant.BurdenScaled);
        Assert.True(scarce.UnmetMicro < absent.UnmetMicro);
        Assert.Equal(0UL, abundant.UnmetMicro);
    }

    [Theory]
    [InlineData(0UL)]
    [InlineData(1UL)]
    [InlineData(3UL)]
    [InlineData(4UL)]
    public void AssetMaintenancePreservesExactFractionalShares(ulong received)
    {
        var node = new PhysicalTacticalTileId(new GoldbergParameters(3, 0), new StrategicCellId(1UL));
        var owner = new CivilizationId(1U);
        var item = new CommodityId(1U);
        var farm = new FoundationProductiveTarget(node, FoundationProductiveActivity.Agriculture);
        var forest = new FoundationProductiveTarget(node, FoundationProductiveActivity.Forestry);
        var rows = new FoundationAssetMaintenance.Contribution[]
        {
            new(owner, node, item, null, farm, null, 1),
            new(owner, node, item, null, forest, null, 2)
        };
        var market = FoundationRealizedMaintenance.Evaluate(3, received, received == 0 ? null : 2UL);
        var shares = FoundationAssetMaintenance.Attribute(market, rows);
        Assert.All(shares, r => Assert.Equal(3UL, r.Denominator));
        Assert.Equal(new BigInteger(market.MaintainedMicro), shares[0].MaintainedNumerator);
        Assert.Equal(2 * new BigInteger(market.MaintainedMicro), shares[1].MaintainedNumerator);
        Assert.Equal(3 * new BigInteger(market.UnmetMicro),
            shares.Aggregate(BigInteger.Zero, (s, r) => s + r.UnmetNumerator));
        Assert.Equal(3 * market.BurdenScaled,
            shares.Aggregate(BigInteger.Zero, (s, r) => s + r.BurdenNumerator));
        Assert.Equal(shares, FoundationAssetMaintenance.Attribute(market, rows.Reverse()).Reverse().ToArray());
        Assert.Throws<InvalidOperationException>(() => FoundationAssetMaintenance.Attribute(market,
            new[] { rows[0], rows[1] with { Owner = new CivilizationId(2U) } }));
        Assert.Throws<InvalidOperationException>(() => FoundationAssetMaintenance.Attribute(market,
            new[] { rows[0], rows[1] with { Target = farm } }));
        Assert.Throws<InvalidOperationException>(() => FoundationAssetMaintenance.Attribute(market,
            new[] { rows[0] }));
    }
}
