using System.Numerics;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefBasicRevenueReferenceTests
{
    private const ulong U=1_000_000UL;
    [Fact]
    public void RevenueUsesPositiveLandBestCropAndSameCommodityDemandWithoutPrematureRounding()
    {
        var r=SuefBasicRevenueReference.FromNaturalCropField(
            new[]{true,false,true,true},new[]{U/2,100*U,0UL,11*U/10},5*U/4);
        Assert.Equal(new BigInteger(1_600_000),r.CropOutputSumMicro);
        Assert.Equal(2,r.ProductiveLandTiles);
        Assert.Equal(5*U/4,r.BasalDemandMicro);
        Assert.Equal(U,r.RevenueMicro);
        var fractional=SuefBasicRevenueReference.FromNaturalCropField(new[]{true,true},
            new[]{1UL,2UL},6UL);
        Assert.Equal(3UL,fractional.RevenueMicro); // sqrt(1.5 * 6), not sqrt(1 * 6)
        var wide=SuefBasicRevenueReference.FromNaturalCropField(new[]{true,true},
            new[]{ulong.MaxValue,ulong.MaxValue},ulong.MaxValue);
        Assert.Equal(ulong.MaxValue,wide.RevenueMicro);
    }

    [Fact]
    public void FourfoldNaturalYieldDoublesRevenueAtFixedDemand()
    {
        SuefBasicRevenueReference R(ulong g)=>SuefBasicRevenueReference.FromNaturalCropField(
            new[]{true},new[]{g},U);
        Assert.Equal(U/2,R(U/4).RevenueMicro);
        Assert.Equal(U,R(U).RevenueMicro);
        Assert.Equal(2*U,R(4*U).RevenueMicro);
        Assert.Throws<ArgumentException>(()=>SuefBasicRevenueReference.FromNaturalCropField(
            new[]{false,true},new[]{U,0UL},U));
        Assert.Throws<ArgumentException>(()=>SuefBasicRevenueReference.FromNaturalCropField(
            new[]{true},new[]{U},0UL));
    }

    [Fact]
    public void FamilyScaleAndProgressionAreIndependentAndCanBeTestedFromBelow()
    {
        var r=SuefBasicRevenueReference.FromNaturalCropField(new[]{true},new[]{U},U);
        Assert.Equal(new[]{2*U,4*U,8*U,16*U},r.CreateLadder(2,4,2,1).Levels.ToArray());
        Assert.Equal(new[]{2*U,6*U,18*U,54*U},r.CreateLadder(3,4,2,1).Levels.ToArray());
        Assert.Equal(new[]{2*U,8*U,32*U,128*U},r.CreateLadder(4,4,2,1).Levels.ToArray());
        Assert.Equal(new[]{333333UL,666666UL,1333333UL},r.CreateLadder(2,3,1,3).Levels.ToArray());
        Assert.Equal(2*U,r.CreateLadder(2,4,2,1).QuoteNext(2*U)!.AdditionalMoneyMicro);
        Assert.Throws<ArgumentOutOfRangeException>(()=>r.CreateLadder(1,4,1,1));
        Assert.Throws<ArgumentOutOfRangeException>(()=>r.CreateLadder(2,4,1,0));
        Assert.Throws<InvalidOperationException>(()=>r.CreateLadder(2,4,1,ulong.MaxValue));
        Assert.Throws<OverflowException>(()=>r.CreateLadder(2,128,1,1));
        Assert.Equal(U,r.RevenueMicro);
    }
}
