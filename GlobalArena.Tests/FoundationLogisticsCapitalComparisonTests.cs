using GlobalArena.Simulation.Foundation;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class FoundationLogisticsCapitalComparisonTests
{
    private readonly ITestOutputHelper _output;
    public FoundationLogisticsCapitalComparisonTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void SameCapitalSameCostBothCapacityLawsRemainMonotone()
    {
        const ulong natural = 1_000_000UL, reference = 100UL;
        foreach (uint alpha in new[] { 50_000U, 500_000U, 1_000_000U })
        foreach (ulong load in new[] { 0UL, 100_000UL, natural, 3 * natural })
        {
            FoundationLogisticsCapitalComparison? previous = null;
            foreach (ulong investment in new[] { 0UL, 1UL, 10UL, 25UL, 100UL, 300UL, 900UL, 10_000UL, 100_000UL })
            {
                var row = FoundationLogisticsCapitalComparisonPreview.Compare(
                    natural, natural, reference, investment, load, alpha);
                if (previous is not null)
                {
                    Assert.True(row.LegacyReferenceCargoMicro >= previous.LegacyReferenceCargoMicro);
                    Assert.True(row.UniversalReferenceCargoMicro >= previous.UniversalReferenceCargoMicro);
                    Assert.True(row.FreePhysicalCostMicro <= previous.FreePhysicalCostMicro);
                    Assert.True(row.LegacyTargetRateMicro <= previous.LegacyTargetRateMicro);
                    Assert.True(row.UniversalTargetRateMicro <= previous.UniversalTargetRateMicro);
                }
                if (investment == 0)
                {
                    Assert.Equal(natural, row.LegacyReferenceCargoMicro);
                    Assert.Equal(natural, row.UniversalReferenceCargoMicro);
                    Assert.Equal(row.LegacyTargetRateMicro, row.UniversalTargetRateMicro);
                }
                if (investment == reference)
                {
                    Assert.Equal(1_500_000UL, row.LegacyReferenceCargoMicro);
                    Assert.Equal(1_414_213UL, row.UniversalReferenceCargoMicro);
                }
                Assert.Equal(row, FoundationLogisticsCapitalComparisonPreview.Compare(
                    natural, natural, reference, investment, load, alpha));
                _output.WriteLine($"R246B2 alpha={alpha} load={load} investment={investment} cost={row.FreePhysicalCostMicro} K49={row.LegacyReferenceCargoMicro} Kcommon={row.UniversalReferenceCargoMicro} C49={row.LegacyTargetRateMicro} Ccommon={row.UniversalTargetRateMicro}");
                previous = row;
            }
        }
    }

    [Fact]
    public void CapacityGrowthCrossesWithoutChangingModeOrAddingACeiling()
    {
        const ulong natural = 1_000_000UL, reference = 100UL;
        var early = FoundationLogisticsCapitalComparisonPreview.Compare(natural, natural, reference, 100, natural, 50_000);
        var late = FoundationLogisticsCapitalComparisonPreview.Compare(natural, natural, reference, 10_000, natural, 50_000);
        Assert.True(early.LegacyReferenceCargoMicro > early.UniversalReferenceCargoMicro);
        Assert.True(late.UniversalReferenceCargoMicro > late.LegacyReferenceCargoMicro);
        Assert.True(late.LegacyReferenceCargoMicro > natural * 2);
        Assert.True(late.UniversalReferenceCargoMicro > natural * 2);
        Assert.True(early.LegacyTargetRateMicro <= early.UniversalTargetRateMicro);
        Assert.True(late.UniversalTargetRateMicro <= late.LegacyTargetRateMicro);
    }

    [Fact]
    public void FiniteCapacityCannotBecomeUnboundedAndReferencesAreExplicit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationLogisticsCapitalComparisonPreview.ProjectUniversalFiniteReferenceCargo(0, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationLogisticsCapitalComparisonPreview.ProjectUniversalFiniteReferenceCargo(ulong.MaxValue, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationLogisticsCapitalComparisonPreview.ProjectUniversalFiniteReferenceCargo(1, 0, 0));
        Assert.Throws<OverflowException>(() =>
            FoundationLogisticsCapitalComparisonPreview.ProjectUniversalFiniteReferenceCargo(ulong.MaxValue - 1, 3, 1));
    }
}
