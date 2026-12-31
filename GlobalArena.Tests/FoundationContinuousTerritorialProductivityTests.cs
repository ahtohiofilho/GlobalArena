using System.Numerics;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationContinuousTerritorialProductivityTests
{
    private const ulong U=1_000_000;
    private static readonly FoundationCapitalInvestmentLadder Ladder=SuefBasicStructuralCalibration.Ladder(4);

    private static FoundationContinuousTerritorialProductivity.Use Use(ulong id,int level,int workers,
        uint contribution=1_000_000,uint exposure=1_000_000,ulong? surviving=null)
    {
        ulong stock=Ladder.Levels[level-1];
        BigInteger effort=(BigInteger)workers*U;
        return new(new(id,stock,surviving??stock,2*U,U,effort,effort*U),contribution,exposure);
    }

    [Fact]
    public void DensityOneIsAnUnboundedReferenceAndEarlyAgricultureGrowsLessThanProportionally()
    {
        Assert.Equal(1UL,FoundationContinuousTerritorialProductivity.ReferenceDensity);
        var first=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,1000,1000,new[]{Use(1,1,1)});
        var second=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,1000,1000,new[]{Use(1,2,2)});
        Assert.Equal(first.PressureDenominator,first.TotalPressureNumerator);
        Assert.Equal(3*second.PressureDenominator,second.TotalPressureNumerator);
        var a=Assert.Single(first.Sites);var b=Assert.Single(second.Sites);
        Assert.Equal(new BigInteger(2),a.CongestionNumerator);
        Assert.Equal(BigInteger.One,a.CongestionDenominator);
        Assert.Equal(new BigInteger(4),b.CongestionNumerator);
        Assert.Equal(BigInteger.One,b.CongestionDenominator);
        Assert.True(b.Output>a.Output&&b.Output<2*a.Output);
        Assert.True(b.TechnicalOutput>2*a.TechnicalOutput);
        Console.WriteLine($"GA_TERRITORIAL11_REFERENCE l1_pressure=1 l2_pressure=3 l1_output={a.Output} l2_output={b.Output} l2_vs_two_l1_bp={b.Output*10000/(2*a.Output)}");
    }

    [Fact]
    public void InstalledIdleStockAndSharedPressureDoNotDependOnNutritionOrTitleSplitting()
    {
        var crop=Use(1,2,2);
        var wood=Use(2,1,0);
        var alone=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,1000,1000,new[]{crop});
        var shared=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,1000,1000,new[]{crop,wood});
        Assert.Equal(7*shared.PressureDenominator,2*shared.TotalPressureNumerator);
        Assert.True(shared.Sites[0].Output<alone.Sites[0].Output);
        Assert.Equal(BigInteger.Zero,shared.Sites[1].Output);
        var worn=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,1000,1000,
            new[]{crop,wood with {Asset=wood.Asset with {Surviving=0}}});
        Assert.Equal(shared.TotalPressureNumerator,worn.TotalPressureNumerator);
        Assert.Equal(shared.Sites.ToArray(),worn.Sites.ToArray());
        var weak=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,1000,1000,
            new[]{crop with {Asset=crop.Asset with {Work=0}},wood});
        Assert.Equal(shared.TotalPressureNumerator,weak.TotalPressureNumerator);
        Assert.Equal(BigInteger.Zero,weak.Sites[0].Output);
        var reversed=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,1000,1000,new[]{wood,crop});
        Assert.Equal(shared.Sites.ToArray(),reversed.Sites.ToArray());
        Assert.Throws<ArgumentException>(()=>FoundationContinuousTerritorialProductivity.Evaluate(
            Ladder,1000,1000,new[]{crop,crop}));
    }

    [Fact]
    public void SmallerDrySurfaceAndGreaterIntensityIncreasePressureWithoutAdmissionBarrier()
    {
        var crop=Use(1,2,2);
        var full=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,1000,1000,new[]{crop});
        var half=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,1000,500,new[]{crop});
        var tiny=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,1000,1,new[]{crop});
        Assert.Equal(full.TotalPressureNumerator,half.TotalPressureNumerator);
        Assert.Equal(full.PressureDenominator,2*half.PressureDenominator);
        Assert.True(full.Sites[0].Output>half.Sites[0].Output&&half.Sites[0].Output>tiny.Sites[0].Output);
        Assert.True(tiny.Sites[0].Output>0);
        var low=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,1000,1000,
            new[]{crop with {ContributionMicro=250_000,ExposureMicro=250_000}});
        Assert.Equal(full.TotalPressureNumerator,4*low.TotalPressureNumerator);
        Assert.True(low.Sites[0].Output>full.Sites[0].Output);
        // Zero intensity is a mathematical control, not a logistics
        // asset admitted to the productive calendar.
        var zero=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,1000,1000,
            new[]{crop with {ContributionMicro=0,ExposureMicro=0}});
        Assert.Equal(BigInteger.Zero,zero.TotalPressureNumerator);
        Assert.Equal(zero.Sites[0].TechnicalOutput,zero.Sites[0].Output);
        Assert.Throws<ArgumentOutOfRangeException>(()=>FoundationContinuousTerritorialProductivity.Evaluate(
            Ladder,1000,0,new[]{crop}));
    }

    [Fact]
    public void FiveHundredWorkersAndConceptualLevelFiveHundredAreNotTerritoriallyRejected()
    {
        BigInteger previous=0;
        for(int n=1;n<=500;n++)
        {
            var reading=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,1000,1000,new[]{Use(1,1,n)});
            var site=Assert.Single(reading.Sites);
            Assert.Equal((n+1)*reading.PressureDenominator,2*reading.TotalPressureNumerator);
            Assert.True(site.Output>=previous);
            previous=site.Output;
        }
        // Synthetic linear stock ladder ONLY to exercise 500 distinct
        // levels without overflowing the current ulong base-two stock.
        // Not a change to the real money catalogue or a proposed cost law.
        var wide=new FoundationCapitalInvestmentLadder(Enumerable.Range(1,500).Select(i=>(ulong)i*U));
        var asset=new FoundationLevelTerritorialProductivity.Asset(1,500*U,500*U,2*U,U,500*U,(BigInteger)500*U*U);
        var high=FoundationContinuousTerritorialProductivity.Evaluate(wide,1000,1000,
            new[]{new FoundationContinuousTerritorialProductivity.Use(asset,1_000_000,1_000_000)});
        Assert.Equal(125250*high.PressureDenominator,high.TotalPressureNumerator);
        Assert.Equal(500,high.Sites[0].CommissionedLevel);
        Assert.True(high.Sites[0].Output>0);
        Console.WriteLine($"GA_TERRITORIAL11_HIGH l1_500_output={previous} l500_pressure=125250 l500_output={high.Sites[0].Output} synthetic_ladder=true");
    }

    [Fact]
    public void FractionsAndLargePressureRetainExactCongestionAndOneWorkWeight()
    {
        var crop=Use(1,3,1) with {Asset=Use(1,3,1).Asset with
            {Effort=333_333,Work=(BigInteger)333_333*U}};
        BigInteger area=BigInteger.Pow(10,40)+1;
        var result=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,area,17,new[]{crop});
        var site=Assert.Single(result.Sites);
        Assert.Equal(area*3*(333_333+U)*U,result.TotalPressureNumerator);
        Assert.Equal((result.PressureDenominator+result.TotalPressureNumerator)*site.CongestionDenominator,
            site.CongestionNumerator*result.PressureDenominator);
        Assert.Equal(FoundationMonotoneLevelProductivity.Output(Ladder,crop.Asset,
            site.CongestionDenominator,site.CongestionNumerator),site.Output);
        var doubled=FoundationContinuousTerritorialProductivity.Evaluate(Ladder,area,17,
            new[]{crop with {Asset=crop.Asset with {Work=2*crop.Asset.Work}}});
        Assert.Equal(result.TotalPressureNumerator,doubled.TotalPressureNumerator);
        Assert.InRange(doubled.Sites[0].Output,2*site.Output,2*site.Output+1);
    }
}
