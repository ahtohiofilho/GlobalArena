using System.Numerics;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationGroundUseConsolidationTests
{
    [Fact]
    public void VirginCostIsPreservedAndRepeatedUseHasDiminishingBenefit()
    {
        ulong Quote(ulong use) => FoundationGroundUseConsolidationPreview.Quote(100_000UL, 100UL, use, 250_000U);
        Assert.Equal(100_000UL, Quote(0));
        Assert.Equal(87_500UL, Quote(100));
        Assert.Equal(81_250UL, Quote(300));
        Assert.Equal(77_500UL, Quote(900));
        Assert.True(Quote(100) - Quote(300) > Quote(300) - Quote(900));
        ulong prior = Quote(0);
        for (ulong use = 1; use <= 1000; use++)
        {
            ulong next = Quote(use);
            Assert.InRange(next, 75_000UL, prior);
            prior = next;
        }
        Assert.Equal(75_001UL, FoundationGroundUseConsolidationPreview.Quote(
            100_000UL, 100UL, BigInteger.Pow(10, 50), 250_000U));
    }

    [Fact]
    public void ConsolidationAndCongestionUseDifferentObservationsWithoutChangingCapacityOrCapital()
    {
        ulong Rate(ulong use, ulong currentLoad, uint share, uint alpha)
        {
            ulong free = FoundationGroundUseConsolidationPreview.Quote(100_000UL, 100UL, use, share);
            return FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(free, currentLoad, 100UL, alpha);
        }
        Assert.Equal(100_000UL, Rate(300, 100, 0, 0));
        Assert.Equal(81_250UL, Rate(300, 100, 250_000, 0));
        Assert.Equal(200_000UL, Rate(300, 100, 0, 1_000_000));
        Assert.Equal(162_500UL, Rate(300, 100, 250_000, 1_000_000));
        Assert.Equal(81_250UL, Rate(300, 0, 250_000, 1_000_000));
        Assert.Equal(81_250UL, Rate(300, 0, 250_000, 0));
    }

    [Fact]
    public void InvalidInputsAndLargeCumulativeUseRemainExact()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationGroundUseConsolidationPreview.Quote(0, 100, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationGroundUseConsolidationPreview.Quote(100, 0, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationGroundUseConsolidationPreview.Quote(100, ulong.MaxValue, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationGroundUseConsolidationPreview.Quote(100, 100, -1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationGroundUseConsolidationPreview.Quote(100, 100, 1, 1_000_000));
        Assert.Equal(ulong.MaxValue, FoundationGroundUseConsolidationPreview.Quote(
            ulong.MaxValue, 100, BigInteger.Pow(10, 100), 0));
    }
}
