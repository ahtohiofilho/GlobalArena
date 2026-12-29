using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefProductiveInfrastructureAdmissionTests
{
    [Theory]
    [InlineData(0UL,0UL,false)]
    [InlineData(0UL,1UL,false)]
    [InlineData(1UL,0UL,false)]
    [InlineData(1UL,1UL,true)]
    [InlineData(1_000_000UL,1UL,true)]
    [InlineData(ulong.MaxValue,ulong.MaxValue,true)]
    public void OrdinaryProductionNeedsViabilityAndSurvivingStockNotAnArbitraryThreshold(ulong natural,ulong surviving,bool allowed)
        =>Assert.Equal(allowed,SuefProductiveInfrastructureAdmission.Allows((natural,surviving,1_000_000UL)));
}
