using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationCapitalSensitiveCongestionTests
{
    private const uint Full = FoundationCapitalSensitiveCongestionPreview.SensitivityScale;

    [Fact]
    public void FullSensitivityIsTheExactLegacyQuarticForAllCapital()
    {
        foreach (ulong capacity in new[] { 1UL, 7UL, 999_999UL, 1_000_000UL, ulong.MaxValue })
        foreach (ulong load in new[] { 0UL, 1UL, capacity / 2, capacity == ulong.MaxValue ? 42UL : capacity })
        {
            ulong legacy = FoundationPhysicalEndogenousCongestionFeedback.CalculateCongestedRate(
                100_001UL, load, capacity);
            Assert.Equal(legacy, FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(
                100_001UL, load, capacity, Full));
            Assert.Equal(legacy, FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(
                100_001UL, load, capacity, Full, 999UL, 100UL));
        }
        Assert.Equal(100_001UL, FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(
            100_001UL, ulong.MaxValue, 1UL, 0U));
        Assert.Equal(100_001UL, FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(
            100_001UL, ulong.MaxValue, ulong.MaxValue, Full));
        Assert.Throws<OverflowException>(() =>
            FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(ulong.MaxValue, 2, 1, Full));
    }

    [Fact]
    public void CapitalIncreasesRelativeSensitivityWithoutIntroducingStages()
    {
        const uint primitive = 50_000U;
        const ulong cost = 100_000UL, capacity = 1_000_000UL, reference = 100UL;
        Assert.Equal(105_000UL, FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(
            cost, capacity, capacity, primitive));
        // F=2, alpha=(0.05*2)/(1+0.05)=2/21.
        Assert.Equal(109_524UL, FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(
            cost, capacity, capacity, primitive, 300UL, reference));
        ulong prior = 0;
        foreach (ulong investment in new[] { 0UL, 1UL, 10UL, 100UL, 300UL, 900UL, 10_000UL, 1_000_000UL })
        {
            ulong target = FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(
                cost, capacity, capacity, primitive, investment, reference);
            Assert.True(target >= prior);
            Assert.InRange(target, cost, cost * 2);
            prior = target;
        }
        ulong previous = 0;
        for (ulong load = 0; load <= 3 * capacity; load += capacity / 10)
        {
            ulong target = FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(
                cost, load, capacity, primitive, 300UL, reference);
            Assert.True(target >= previous);
            previous = target;
        }
    }

    [Fact]
    public void InvestmentBenefitHoldsAtFixedAbsoluteVolumeInIllustrativeSweep()
    {
        const ulong naturalCost = 1_000_000UL, naturalCapacity = 1_000_000UL, reference = 100UL;
        foreach (uint sensitivity in new[] { 50_000U, 500_000U, Full })
        foreach (ulong load in new[] { 0UL, 100_000UL, naturalCapacity, 3 * naturalCapacity })
        {
            ulong previous = ulong.MaxValue;
            foreach (ulong invested in new[] { 0UL, 1UL, 10UL, 100UL, 300UL, 900UL, 10_000UL })
            {
                ulong cost = FoundationInfrastructureCapitalResponse.ProjectUnitCost(
                    naturalCost, invested, reference);
                // Candidate sweep only: common square-root growth in capacity.
                // Not a production choice replacing legacy EffectiveReferenceCargo.
                ulong capacity = FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(
                    naturalCapacity, invested, reference);
                ulong target = FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(
                    cost, load, capacity, sensitivity, invested, reference);
                Assert.True(target <= previous);
                previous = target;
            }
        }
    }

    [Fact]
    public void NextSurchargeUsesSharedRelaxationAndRejectsInvalidInputs()
    {
        Assert.Equal(25_000UL, FoundationCapitalSensitiveCongestionPreview.NextSurcharge(
            100_000UL, 0UL, 100UL, 100UL, Full, 4U));
        Assert.Equal(18_750UL, FoundationCapitalSensitiveCongestionPreview.NextSurcharge(
            100_000UL, 25_000UL, 0UL, 100UL, Full, 4U));
        Assert.Equal(0UL, FoundationCapitalSensitiveCongestionPreview.NextSurcharge(
            100_000UL, 25_000UL, ulong.MaxValue, ulong.MaxValue, Full, 4U));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(100, 1, 1, Full + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(100, 1, 1, Full, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(100, 1, 1, Full, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(100, 1, 0, Full));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationCapitalSensitiveCongestionPreview.NextSurcharge(100, 0, 1, 1, Full, 0));
    }
}
