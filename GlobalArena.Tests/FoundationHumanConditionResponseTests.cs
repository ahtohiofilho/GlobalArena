using System.Numerics;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationHumanConditionResponseTests
{
    private static readonly FoundationHumanConditionResponse.Inertia Rate=new(1,10);

    [Theory]
    [InlineData(1_000_000,500_000,950_000)]
    [InlineData(1_000_000,0,900_000)]
    [InlineData(500_000,1_000_000,550_000)]
    [InlineData(0,1_000_000,100_000)]
    [InlineData(1_000_000,2_000_000,1_100_000)]
    [InlineData(1_000_000,1_000_000,1_000_000)]
    [InlineData(1,0,0)]
    [InlineData(0,1,1)]
    public void ExactResponseMovesTowardActualTarget(int current,int target,int expected)
        =>Assert.Equal(new BigInteger(expected),FoundationHumanConditionResponse.Advance(current,target,Rate));

    [Theory]
    [InlineData(0)]
    [InlineData(500_000)]
    [InlineData(1_500_000)]
    public void LongShortageOrRecoveryConvergesWithoutArtificialFloorOrCap(int target)
    {
        BigInteger h=1_000_000;
        for(int turn=0;turn<300;turn++)
        {
            var next=FoundationHumanConditionResponse.Advance(h,target,Rate);
            Assert.InRange(next,BigInteger.Min(h,target),BigInteger.Max(h,target));
            if(h!=target)Assert.True(BigInteger.Abs(next-target)<BigInteger.Abs(h-target));
            h=next;
        }
        Assert.Equal(new BigInteger(target),h);
    }

    [Fact]
    public void ExplicitInertiaAndUnboundedFixedPointValues()
    {
        Assert.Throws<ArgumentOutOfRangeException>(()=>new FoundationHumanConditionResponse.Inertia(0,10));
        Assert.Throws<ArgumentOutOfRangeException>(()=>new FoundationHumanConditionResponse.Inertia(1,0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>new FoundationHumanConditionResponse.Inertia(11,10));
        Assert.Throws<ArgumentOutOfRangeException>(()=>FoundationHumanConditionResponse.Advance(-1,0,Rate));
        Assert.Throws<ArgumentOutOfRangeException>(()=>FoundationHumanConditionResponse.Advance(0,-1,Rate));
        BigInteger huge=BigInteger.Pow(10,80);
        Assert.Equal(huge/10,FoundationHumanConditionResponse.Advance(0,huge,Rate));
        Assert.Equal(huge,FoundationHumanConditionResponse.Advance(0,huge,new(1,1)));
    }
}
