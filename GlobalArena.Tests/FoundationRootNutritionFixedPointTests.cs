using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationRootNutritionFixedPointTests
{
    private static FoundationRootNutritionInput[] Mono(ulong q) =>
        Enumerable.Range(3, 6).Select(i => new FoundationRootNutritionInput(
            new CommodityId((uint)i), i == 3 ? q : 0UL, 1_000_000UL)).ToArray();

    [Theory]
    [InlineData(0UL, 0UL)]
    [InlineData(1UL, 1000UL)]
    [InlineData(10_000UL, 100_000UL)]
    [InlineData(900_000UL, 948_683UL)]
    [InlineData(1_000_000UL, 1_000_000UL)]
    [InlineData(4_000_000UL, 2_000_000UL)]
    [InlineData(900_000_000UL, 30_000_000UL)]
    public void ExactMonoRootHasNoGameplayCeiling(ulong q, ulong expected)
    {
        var r = FoundationRootNutritionFixedPoint.Evaluate(1_000_000, Mono(q), 11, 25);
        Assert.Equal(new BigInteger(expected), r.EfficiencyMicro);
        BigInteger x = r.QualityNumerator * 1_000_000_000_000UL;
        Assert.True(r.EfficiencyMicro * r.EfficiencyMicro * r.QualityDenominator <= x);
        Assert.True((r.EfficiencyMicro + 1) * (r.EfficiencyMicro + 1) * r.QualityDenominator > x);
    }

    [Fact]
    public void MixedDietAndExplicitConversionsHaveExactRationalQuality()
    {
        var foods = Mono(0).Select(r => r with { ReceivedMicro = 1_000_000 }).ToArray();
        var r = FoundationRootNutritionFixedPoint.Evaluate(1_000_000, foods, 11, 25);
        Assert.Equal(new BigInteger(216), r.QualityNumerator);
        Assert.Equal(new BigInteger(25), r.QualityDenominator);
        Assert.Equal(r, FoundationRootNutritionFixedPoint.Evaluate(1_000_000, foods.Reverse(), 11, 25));
        var converted = Mono(500_000);
        converted[0] = converted[0] with { SubsistenceMicroPerWholeGood = 2_000_000 };
        Assert.Equal(new BigInteger(1_000_000),
            FoundationRootNutritionFixedPoint.Evaluate(1_000_000, converted, 11, 25).EfficiencyMicro);
        Assert.Equal(new BigInteger(1_000_000),
            FoundationRootNutritionFixedPoint.Evaluate(500_000, Mono(500_000), 11, 25).EfficiencyMicro);
    }

    [Fact]
    public void WorkUsesOnlyPrecedingCloseAndConservesSplitTime()
    {
        var r = FoundationRootNutritionFixedPoint.Evaluate(1_000_000, Mono(900_000), 11, 25);
        var whole = FoundationRootNutritionFixedPoint.WorkFromPriorClose(10, 11, 1_000_000, r);
        var split = FoundationRootNutritionFixedPoint.WorkFromPriorClose(10, 11, 333_333, r) +
            FoundationRootNutritionFixedPoint.WorkFromPriorClose(10, 11, 666_667, r);
        Assert.Equal(whole, split);
        Assert.Equal(new BigInteger(948_683_000_000UL), whole);
        Assert.Throws<InvalidOperationException>(() =>
            FoundationRootNutritionFixedPoint.WorkFromPriorClose(10, 10, 1, r));
        Assert.Throws<InvalidOperationException>(() =>
            FoundationRootNutritionFixedPoint.WorkFromPriorClose(9, 11, 1, r));
        Assert.Throws<InvalidOperationException>(() =>
            FoundationRootNutritionFixedPoint.WorkFromPriorClose(0, 1, 1, r));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationRootNutritionFixedPoint.WorkNumerator(1, -BigInteger.One));
    }

    [Fact]
    public void HugeInputsAndMissingEvidenceAreExplicit()
    {
        var large = Mono(ulong.MaxValue).Select(r => r with
            { ReceivedMicro = ulong.MaxValue, SubsistenceMicroPerWholeGood = ulong.MaxValue }).ToArray();
        var r = FoundationRootNutritionFixedPoint.Evaluate(1, large, ulong.MaxValue, 1);
        Assert.True(r.EfficiencyMicro > ulong.MaxValue);
        Assert.Throws<ArgumentException>(() =>
            FoundationRootNutritionFixedPoint.Evaluate(1, Mono(1).Take(5), 11, 25));
        Assert.Throws<ArgumentException>(() =>
            FoundationRootNutritionFixedPoint.Evaluate(1, Mono(1).Take(5).Append(Mono(1)[0]), 11, 25));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationRootNutritionFixedPoint.Evaluate(0, Mono(1), 11, 25));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationRootNutritionFixedPoint.Evaluate(1, Mono(1), 11, 0));
    }

    [Theory]
    [InlineData(0UL, 0UL)]
    [InlineData(100_000UL, 100_000UL)]
    [InlineData(948_683UL, 948_683UL)]
    [InlineData(1_000_000UL, 1_000_000UL)]
    [InlineData(30_000_000UL, 30_000_000UL)]
    public void GoodsProjectionScalesWorkWithoutScalingTime(ulong h, ulong expected)
    {
        // Two goods per standard full-turn; half a turn of physical work.
        Assert.Equal(new BigInteger(expected),
            FoundationRootNutritionFixedPoint.ProjectGoods(2_000_000, 500_000, h));
    }

    [Fact]
    public void GoodsProjectionRoundsOnlyAtProductionBoundary()
    {
        Assert.Equal(BigInteger.One,
            FoundationRootNutritionFixedPoint.ProjectGoods(1, 500_000, 2_000_000));
        Assert.Equal(new BigInteger(ulong.MaxValue) * 30,
            FoundationRootNutritionFixedPoint.ProjectGoods(ulong.MaxValue, 1_000_000, 30_000_000));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationRootNutritionFixedPoint.ProjectGoods(1, 1_000_001, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationRootNutritionFixedPoint.ProjectGoods(1, 1, -BigInteger.One));
    }
}
