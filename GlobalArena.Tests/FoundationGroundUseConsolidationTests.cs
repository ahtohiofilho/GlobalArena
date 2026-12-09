using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationGroundUseConsolidationTests
{
    [Fact]
    public void VirginPenaltyIsAdditionalAndFullyConsolidatedCostIsUnchanged()
    {
        ulong Quote(uint p) => FoundationGroundUseConsolidationPreview.Quote(100_000UL, 250_000U, p);
        Assert.Equal(125_000UL, Quote(1_000_000U));
        Assert.Equal(112_500UL, Quote(500_000U));
        Assert.Equal(106_250UL, Quote(250_000U));
        Assert.Equal(103_125UL, Quote(125_000U));
        Assert.Equal(100_000UL, Quote(0U));
        Assert.Equal(100_000UL, FoundationGroundUseConsolidationPreview.Quote(100_000UL, 0U, 1_000_000U));
    }

    [Fact]
    public void RecoveryHasTwiceTheConsolidationInertiaForMatchedGaps()
    {
        const uint scale = FoundationGroundUseConsolidationPreview.ShareScale;
        // 9K has target 0.1; abandonment has target 1.0.
        // Equal gaps close by 1/2 and 1/4 respectively, up to rounding.
        uint consolidating = scale;
        uint recovering = 100_000U;
        for (int i = 0; i < 64; i++)
        {
            uint nextC = FoundationGroundUseConsolidationPreview.NextResidualShare(consolidating, 900, 100, 2);
            uint nextR = FoundationGroundUseConsolidationPreview.NextResidualShare(recovering, 0, 100, 2);
            Assert.InRange(nextC, 100_000U, consolidating);
            Assert.InRange(nextR, recovering, scale);
            uint gapC = consolidating - 100_000U;
            uint gapR = scale - recovering;
            Assert.Equal((gapC + 1U) / 2U, consolidating - nextC);
            Assert.Equal((gapR + 3U) / 4U, nextR - recovering);
            if (i == 0)
            {
                Assert.Equal(550_000U, nextC);
                Assert.Equal(325_000U, nextR);
            }
            if (i == 1) Assert.Equal(493_750U, nextR);
            consolidating = nextC;
            recovering = nextR;
        }
        Assert.Equal(100_000U, consolidating);
        Assert.Equal(scale, recovering);
    }

    [Fact]
    public void TrafficDeterminesContinuousTargetWithoutBinaryUseGate()
    {
        uint Next(uint p, ulong load, uint d = 2) =>
            FoundationGroundUseConsolidationPreview.NextResidualShare(p, load, 100, d);
        Assert.Equal(750_000U, Next(1_000_000, 100));
        Assert.Equal(125_000U, Next(0, 100));
        Assert.Equal(500_000U, Next(500_000, 100));
        Assert.Equal(250_000U, Next(0, 0));
        Assert.Equal(625_000U, Next(500_000, 0));
        Assert.True(Next(0, 1) < Next(0, 0));
        uint last = Next(500_000, 0, 1);
        for (ulong load = 1; load <= 1000; load++)
        {
            uint next = Next(500_000, load, 1);
            Assert.InRange(next, 0U, last);
            last = next;
        }
        Assert.Equal(0U, FoundationGroundUseConsolidationPreview.NextResidualShare(0, ulong.MaxValue, 1, 1));
    }

    [Fact]
    public void VirginResistanceAndCongestionRemainAdditiveWithoutChangingBaseOrCapacity()
    {
        const ulong baseCost = 100_000UL;
        ulong Rate(uint penalty, uint alpha) =>
            checked(FoundationGroundUseConsolidationPreview.Quote(baseCost, penalty, 500_000U) +
                (FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(baseCost, 100, 100, alpha) - baseCost));
        Assert.Equal(100_000UL, Rate(0, 0));
        Assert.Equal(112_500UL, Rate(250_000, 0));
        Assert.Equal(200_000UL, Rate(0, 1_000_000));
        Assert.Equal(212_500UL, Rate(250_000, 1_000_000));
    }

    [Fact]
    public void InvalidInputsAndOverflowFailClosed()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationGroundUseConsolidationPreview.Quote(0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationGroundUseConsolidationPreview.Quote(100, 0, 1_000_001));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationGroundUseConsolidationPreview.NextResidualShare(0, 1, 0, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationGroundUseConsolidationPreview.NextResidualShare(0, 1, ulong.MaxValue, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationGroundUseConsolidationPreview.NextResidualShare(1_000_001, 1, 100, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationGroundUseConsolidationPreview.NextResidualShare(0, 1, 100, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationGroundUseConsolidationPreview.NextResidualShare(0, 1, 100, uint.MaxValue));
        Assert.Equal(ulong.MaxValue, FoundationGroundUseConsolidationPreview.Quote(ulong.MaxValue, 0, 1_000_000));
        Assert.Throws<OverflowException>(() => FoundationGroundUseConsolidationPreview.Quote(ulong.MaxValue, 250_000, 1_000_000));
    }

    [Fact]
    public void UniversalAmplitudesReuseTheSameTemporalLaw()
    {
        var cases = new[] {
            (FoundationUseConsolidationKind.GroundCrossing,250_000U,125_000UL),
            (FoundationUseConsolidationKind.MaritimeAccess,250_000U,125_000UL),
            (FoundationUseConsolidationKind.RiverBankAccess,250_000U,125_000UL),
            (FoundationUseConsolidationKind.RiverHalfReach,100_000U,110_000UL),
            (FoundationUseConsolidationKind.OpenSeaEdge,25_000U,102_500UL)
        };
        foreach (var (kind,penalty,cost) in cases)
        {
            Assert.Equal(penalty,FoundationUniversalUseConsolidationPreview.PenaltyMicro(kind,250_000U));
            Assert.Equal(cost,FoundationUniversalUseConsolidationPreview.Quote(kind,100_000UL,250_000U,1_000_000U));
            Assert.Equal(100_000UL,FoundationUniversalUseConsolidationPreview.Quote(kind,100_000UL,250_000U,0U));
        }
        var refs = cases.Select(c => new FoundationUseConsolidationKey(c.Item1,1UL,
            c.Item1 == FoundationUseConsolidationKind.GroundCrossing ? 0UL : 2UL))
            .ToDictionary(k => k,_ => 100UL);
        var observed = refs.Keys.ToDictionary(k => k,_ => 100UL);
        var empty = new Dictionary<FoundationUseConsolidationKey,uint>();
        var idle = new Dictionary<FoundationUseConsolidationKey,ulong>();
        var used = FoundationUniversalUseConsolidationPreview.Next(refs,observed,empty,2);
        Assert.Equal(refs.Count,used.Count);
        Assert.All(used.Values,p => Assert.Equal(750_000U,p));
        var recovered = FoundationUniversalUseConsolidationPreview.Next(refs,idle,used,2);
        Assert.All(recovered.Values,p => Assert.Equal(812_500U,p));
        for (int i = 0; i < 80; i++)
            recovered = FoundationUniversalUseConsolidationPreview.Next(refs,idle,recovered,2);
        Assert.Empty(recovered);
        Assert.Empty(FoundationUniversalUseConsolidationPreview.Next(refs,idle,empty,2));
        Assert.Throws<ArgumentException>(() => FoundationUniversalUseConsolidationPreview.Next(
            refs,new Dictionary<FoundationUseConsolidationKey,ulong> {
                [new(FoundationUseConsolidationKind.OpenSeaEdge,5,6)] = 1UL },empty,2));
    }
}
