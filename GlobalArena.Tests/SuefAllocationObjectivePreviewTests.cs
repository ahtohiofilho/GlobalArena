using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefAllocationObjectivePreviewTests
{
    private static CommodityId Item(uint id)=>new(id);
    private static PhysicalWorkerId Worker(ulong id)=>new(id);
    private static SuefLocalGrowthCommodity[] Rows(int population,ulong crop=0UL,ulong stone=0UL)
        =>Enumerable.Range(1,20).Select(i=>
        {
            ulong d=i<=2?1_000_000UL:i<=8?1_250_000UL:50_000UL;
            return new SuefLocalGrowthCommodity(Item((uint)i),checked((ulong)population*d),
                0UL,d,i==4?crop:i==2?stone:0UL);
        }).ToArray();
    private static SuefLocalGrowthChoice[] Choices(ulong crop,ulong alternative=0UL,ulong stone=0UL)
        =>Enumerable.Range(1,20).Select(i=>new SuefLocalGrowthChoice(
            SuefLocalGrowthSurplus.Role(Item((uint)i)),Item((uint)i),
            i==4?crop:i==3?alternative:i==2?stone:0UL)).ToArray();
    private static SuefAllocationObjectiveReading Read(SuefLocalGrowthCommodity[] rows,
        SuefLocalGrowthChoice[] choices,SuefAllocationPreviewResident[] residents,ulong id)
        =>SuefAllocationObjectivePreview.Compare(rows,choices,residents,Worker(id),1_000_000UL,11UL,25UL);

    [Fact]
    public void ObservedD5D7GrossAndTwoCloseSurplusRankDifferentOccupations()
    {
        var people=new[]{new SuefAllocationPreviewResident(Worker(1),Item(4),1_298_592UL),
            new SuefAllocationPreviewResident(Worker(8),Item(4),1_298_592UL)};
        var result=Read(Rows(2,3_386_700UL),Choices(1_303_990UL,1_112_362UL),people,8UL);
        Assert.Equal(Item(3U),result.Gross.Item);
        Assert.Equal(Item(4U),result.CurrentSurplus.Item);
        Assert.Equal(Item(4U),result.TwoCloseSurplus.Item);
        Assert.Equal(Item(4U),result.NutritionAware.Item);
        Assert.Equal(new BigInteger(15_289_046_318_200_000L),result.TwoCloseSurplus.TwoCloseSurplus);
        Assert.Equal(BigInteger.Zero,result.Gross.TwoCloseSurplus);
        Assert.All(result.Gross.First.Diets,d=>Assert.Equal(new BigInteger(1_407_309),d.EfficiencyMicro));
        Assert.All(result.TwoCloseSurplus.First.Diets,d=>Assert.Equal(new BigInteger(1_301_287),d.EfficiencyMicro));
    }

    [Fact]
    public void SeedBObservedWeakCropAndStoneShowZeroCashTieButDifferentNutrition()
    {
        // Reconstructed stone technical quote 349383 micro is one of the
        // integer quotes consistent with actual output 70191 at H=.200900.
        // Compare local conditional alternatives, not a new native close.
        var people=new[]{new SuefAllocationPreviewResident(Worker(1),Item(4),200_900UL)};
        var result=Read(Rows(1,23_638UL),Choices(117_664UL,stone:349_383UL),people,1UL);
        Assert.Equal(Item(2U),result.Gross.Item);
        Assert.Equal(BigInteger.Zero,result.Gross.TwoCloseSurplus);
        Assert.Equal(1,result.Gross.ZeroNextH);
        Assert.Equal(Item(4U),result.NutritionAware.Item);
        Assert.Equal(BigInteger.Zero,result.NutritionAware.TwoCloseSurplus);
        Assert.Equal(0,result.NutritionAware.ZeroNextH);
        Assert.Equal(new BigInteger(153_746),Assert.Single(result.NutritionAware.First.Diets).EfficiencyMicro);
    }

    [Fact]
    public void SurplusAloneCanPreferExhaustingFoodAndTieBreakDoesNotInventOutput()
    {
        var people=new[]{new SuefAllocationPreviewResident(Worker(1),Item(4),1_000_000UL)};
        var result=Read(Rows(1,500_000UL),Choices(500_000UL,stone:3_000_000UL),people,1UL);
        Assert.Equal(Item(2U),result.TwoCloseSurplus.Item);
        Assert.True(result.TwoCloseSurplus.TwoCloseSurplus>BigInteger.Zero);
        Assert.Equal(1,result.TwoCloseSurplus.ZeroNextH);
        Assert.Equal(Item(4U),result.NutritionAware.Item);
        Assert.Equal(0,result.NutritionAware.ZeroNextH);
        var idle=Read(Rows(1),Choices(500_000UL,stone:3_000_000UL),
            new[]{new SuefAllocationPreviewResident(Worker(1),null,BigInteger.Zero)},1UL);
        Assert.Null(idle.NutritionAware.Item);
        Assert.Single(idle.Options);
        Assert.Throws<ArgumentException>(()=>Read(Rows(1,499_999UL),Choices(500_000UL),people,1UL));
    }
}
