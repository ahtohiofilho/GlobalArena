using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationTemporalEconomicJournalGateTestsNumericBoundary
{
    private const ulong Micro = 1_000_000UL;

    private static FoundationRootNutritionFixedReading Read(ulong[] quantities,
        ulong conversion = Micro, ulong time = Micro)
        => FoundationRootNutritionFixedPoint.Evaluate(time,
            quantities.Select((q, i) => new FoundationRootNutritionInput(
                new CommodityId((uint)(3 + i)), q, conversion)), 11UL, 25UL);

    private static void AssertExactRoot(FoundationRootNutritionFixedReading r)
    {
        var scaled = r.QualityNumerator * Micro * Micro;
        var h = r.EfficiencyMicro;
        Assert.True(h.Sign >= 0);
        Assert.True(r.QualityDenominator.Sign > 0);
        Assert.True(h * h * r.QualityDenominator <= scaled);
        Assert.True((h + 1) * (h + 1) * r.QualityDenominator > scaled);
    }

    [Fact]
    public void R240N42PositiveCanonicalFoodCannotQuantizeEfficiencyToZero()
    {
        var empty = Read(new ulong[6]);
        Assert.Equal(BigInteger.Zero, empty.EfficiencyMicro);
        Assert.Equal(BigInteger.Zero, empty.QualityNumerator);
        AssertExactRoot(empty);
        for (int slot = 0; slot < 6; slot++)
        {
            BigInteger previous = 0;
            foreach (ulong amount in new ulong[] { 1, 2, 3, 4, 99, 100, 999, 1000,
                999999, Micro, Micro + 1, ulong.MaxValue })
            {
                var quantities = new ulong[6];
                quantities[slot] = amount;
                var r = Read(quantities);
                AssertExactRoot(r);
                Assert.True(r.EfficiencyMicro >= 1000);
                Assert.True(r.EfficiencyMicro >= previous);
                Assert.Equal((BigInteger)amount * r.QualityDenominator,
                    r.QualityNumerator * Micro);
                if (amount == 1UL) Assert.Equal(new BigInteger(1000), r.EfficiencyMicro);
                if (amount == Micro) Assert.Equal(new BigInteger(Micro), r.EfficiencyMicro);
                previous = r.EfficiencyMicro;
            }
        }
        var diverse = Read(Enumerable.Repeat(1UL, 6).ToArray());
        AssertExactRoot(diverse);
        Assert.True(diverse.EfficiencyMicro > Read(new ulong[] { 6, 0, 0, 0, 0, 0 }).EfficiencyMicro);
        AssertExactRoot(Read(Enumerable.Repeat(ulong.MaxValue, 6).ToArray()));
    }

    [Fact]
    public void R240N42GeneralizedRootCanQuantizeBelowCanonicalDomainWithoutInventingAFloor()
    {
        var one = new ulong[] { 1, 0, 0, 0, 0, 0 };
        var at = Read(one, 1, Micro);
        Assert.Equal(BigInteger.One, at.EfficiencyMicro);
        AssertExactRoot(at);
        var below = Read(one, 1, Micro + 1);
        Assert.True(below.QualityNumerator.Sign > 0);
        Assert.Equal(BigInteger.Zero, below.EfficiencyMicro);
        AssertExactRoot(below);
    }

    [Fact]
    public void R240N42PositiveEffectiveWorkMayStillBeBelowOneCommodityQuantum()
    {
        var h = Read(new ulong[] { 1, 0, 0, 0, 0, 0 }).EfficiencyMicro;
        Assert.True(FoundationRootNutritionFixedPoint.WorkNumerator(1, h).Sign > 0);
        Assert.Equal(BigInteger.Zero, FoundationRootNutritionFixedPoint.ProjectGoods(999, Micro, h));
        Assert.Equal(BigInteger.One, FoundationRootNutritionFixedPoint.ProjectGoods(1000, Micro, h));
        Assert.Equal(BigInteger.Zero, FoundationRootNutritionFixedPoint.ProjectGoods(Micro, 999, h));
        Assert.Equal(BigInteger.One, FoundationRootNutritionFixedPoint.ProjectGoods(Micro, 1000, h));
        Assert.Equal(BigInteger.Zero, FoundationRootNutritionFixedPoint.ProjectGoods(ulong.MaxValue, Micro, BigInteger.Zero));
        Assert.Equal(BigInteger.Zero, FoundationRootNutritionFixedPoint.ProjectGoods(0, Micro, h));
        Assert.Equal(BigInteger.Zero, FoundationRootNutritionFixedPoint.ProjectGoods(Micro, 0, h));
        Assert.Equal(new BigInteger(ulong.MaxValue),
            FoundationRootNutritionFixedPoint.ProjectGoods(ulong.MaxValue, Micro, Micro));
        Assert.Equal(new BigInteger(ulong.MaxValue) * 2,
            FoundationRootNutritionFixedPoint.ProjectGoods(ulong.MaxValue, Micro, 2 * Micro));
        Assert.Throws<OverflowException>(() => {
            _ = checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(ulong.MaxValue, Micro, 2 * Micro));
        });
    }
}
