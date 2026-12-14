using System.Numerics;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationTerritorialProductionResponseTests
{
    private const ulong U=1_000_000UL;
    private const uint W=1_000_000U;
    private static BigInteger Pressure(ulong effort)=>FoundationTerritorialProductionResponse.Pressure(new[]{(effort,W)});
    private static ulong Quote(ulong effort,BigInteger pressure,ulong capital=0UL,uint exposure=W,ulong capacity=4*U)=>
        FoundationTerritorialProductionResponse.Project(U,capital,U,W,effort,pressure,capacity,exposure);

    [Fact]
    public void OneWorkerAndUnsharedPartialUsePreserveExistingTechnicalLaw()
    {
        foreach(uint primitive in new[]{20_000U,200_000U,W})
        foreach(ulong capital in new[]{0UL,1UL,U,4*U})
        foreach(ulong effort in new[]{0UL,U/2,U})
        {
            ulong expected=FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(U,capital,U,primitive);
            Assert.Equal(expected,FoundationTerritorialProductionResponse.Project(
                U,capital,U,primitive,effort,Pressure(effort),4*U,W));
        }
        Assert.Equal(0UL,FoundationTerritorialProductionResponse.Project(0UL,4*U,U,W,8*U,Pressure(8*U),4*U,W));
    }

    [Fact]
    public void SharedPressureUsesActualEffortAndExplicitExposureNotMoney()
    {
        var farm=Pressure(U);
        var shared=FoundationTerritorialProductionResponse.Pressure(new[]{(U,W),(U,W)});
        var half=FoundationTerritorialProductionResponse.Pressure(new[]{(U,W),(U/2,W)});
        var independent=FoundationTerritorialProductionResponse.Pressure(new[]{(U,W),(100*U,0U)});
        Assert.Equal(farm,independent);
        Assert.Equal((BigInteger)U*U*2,shared);
        Assert.Equal(1_000_000UL,Quote(U,farm));
        Assert.Equal(894_427UL,Quote(U,shared));
        Assert.True(Quote(U,half)>Quote(U,shared));
        Assert.True(Quote(U,half)<Quote(U,farm));
        Assert.Equal(Quote(U,farm),Quote(U,shared,exposure:0U));
        Assert.Equal(Quote(U,shared),Quote(U,shared,capital:0UL));
        Assert.True(Quote(U,shared,capital:4*U)>Quote(U,shared));
        // Fractional weights aggregate exactly; no per-worker truncation.
        Assert.Equal(new BigInteger(2),FoundationTerritorialProductionResponse.Pressure(new[]{(1UL,1U),(1UL,1U)}));
    }

    [Fact]
    public void CapitalCapacityDilutesAtFixedStockButProportionalInvestmentRestoresMultiplier()
    {
        ulong one=Quote(U,Pressure(U),4*U,0U);
        Assert.Equal(2_236_067UL,one);
        Assert.Equal(1_414_213UL,Quote(4*U,Pressure(4*U),4*U,0U));
        Assert.Equal(one,Quote(4*U,Pressure(4*U),16*U,0U));
        Assert.True(Quote(4*U,Pressure(4*U),16*U)<one);
    }

    [Fact]
    public void HomogeneousAggregateOutputIncreasesWithDiminishingIncrementWithoutHardCeiling()
    {
        foreach(ulong capital in new[]{0UL,U,4*U,100*U})
        foreach(ulong capacity in new[]{U,4*U,16*U})
        {
            BigInteger previous=0,previousGain=0;
            for(ulong n=1;n<=64;n++)
            {
                var total=(BigInteger)n*Quote(n*U,Pressure(n*U),capital,W,capacity);
                var gain=total-previous;
                Assert.True(gain>0);
                // Individual technical quotes are integer micro-units.
                // Allow only the aggregate rounding envelope between steps.
                if(n>1)Assert.True(gain<=previousGain+4*n);
                previousGain=gain;previous=total;
            }
        }
    }

    [Fact]
    public void ExactCombinedResponseUsesOneFinalFloorAndRejectsInvalidInputs()
    {
        const ulong g=1_234_567UL,k=2*U,i=7*U,l=3*U,c=4*U;
        const uint primitive=200_000U,exposure=500_000U;
        var p=Pressure(5*U);
        ulong q=FoundationTerritorialProductionResponse.Project(g,i,k,primitive,l,p,c,exposure);
        BigInteger u=U,u2=u*u;
        BigInteger numerator=((BigInteger)k*l*primitive*primitive+(BigInteger)i*u2*u)*c*u2;
        BigInteger denominator=(BigInteger)k*l*u2*((BigInteger)c*u2+(p-u2)*exposure);
        Assert.True((BigInteger)q*q*denominator<=(BigInteger)g*g*numerator);
        Assert.True(((BigInteger)q+1)*(q+1)*denominator>(BigInteger)g*g*numerator);
        Assert.Throws<ArgumentOutOfRangeException>(()=>Quote(U,-1));
        Assert.Throws<ArgumentOutOfRangeException>(()=>Quote(U,p,capacity:U-1));
        Assert.Throws<ArgumentOutOfRangeException>(()=>Quote(U,p,exposure:W+1));
        Assert.Throws<ArgumentOutOfRangeException>(()=>FoundationTerritorialProductionResponse.Pressure(new[]{(U,W+1)}));
        Assert.Throws<ArgumentOutOfRangeException>(()=>FoundationTerritorialProductionResponse.Project(U,0UL,0UL,W,U,p,U,W));
    }
}
