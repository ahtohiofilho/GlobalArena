using System.Numerics;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefNaturalFoodCollectionTests
{
    [Theory]
    [InlineData(1_000_000UL,1_000_000U,1_000_000UL,500_000UL)]
    [InlineData(1_000_000UL,400_000U,1_000_000UL,200_000UL)]
    [InlineData(1_000_000UL,400_000U,500_000UL,100_000UL)]
    [InlineData(3UL,1_000_000U,2_000_000UL,3UL)]
    [InlineData(0UL,1_000_000U,1_000_000UL,0UL)]
    [InlineData(1_000_000UL,0U,1_000_000UL,0UL)]
    [InlineData(1_000_000UL,1_000_000U,0UL,0UL)]
    public void HalfNaturalYieldTimesActualTimeAndPriorEfficiency(ulong natural,uint time,ulong h,ulong expected)
        =>Assert.Equal(expected,SuefNaturalFoodCollection.Quantity(natural,time,h));

    [Fact]
    public void ExactWideArithmeticRejectsInvalidTimeAndEfficiency()
    {
        Assert.Equal(ulong.MaxValue/2,SuefNaturalFoodCollection.Quantity(ulong.MaxValue,1_000_000U,1_000_000UL));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefNaturalFoodCollection.Quantity(1,1_000_001U,1));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefNaturalFoodCollection.Quantity(1,1,-BigInteger.One));
        Assert.Throws<OverflowException>(()=>SuefNaturalFoodCollection.Quantity(ulong.MaxValue,1_000_000U,3_000_000UL));
    }
}
