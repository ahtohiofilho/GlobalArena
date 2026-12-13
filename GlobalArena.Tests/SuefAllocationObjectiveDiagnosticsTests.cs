using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefAllocationObjectiveDiagnosticsTests
{
    [Fact]
    public void ObservedD3AndD4LocalOutputsRankGrossAndOperatingSurplusDifferently()
    {
        // Actual close 7 outputs from D3 and D4, same opening H,
        // population, need, seed and no external trade. Isolated local
        // owner with no freight; own tax returns to the same treasury.
        const ulong need=2_500_000UL,founder=1_693_350UL,alternative=1_444_504UL;
        var basis=FoundationPhysicalEconomicAccountingProposal.BasisPoints;
        BigInteger Gross(ulong existing,ulong added)=>
            FoundationLocalBaseCalendarPlanner.LocalMarginalGross(need,existing,existing,added)*basis;
        (BigInteger Revenue,BigInteger Burden,BigInteger Surplus) Read(ulong q)
        {
            if(q==0UL) return (BigInteger.Zero,BigInteger.Zero,BigInteger.Zero);
            ulong price=checked((ulong)FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
                (BigInteger)need*1_000_000UL*1_000_000UL/q));
            var revenue=Gross(0UL,q);
            var burden=FoundationRealizedMaintenance.Evaluate(need,q,price).BurdenScaled;
            Assert.Equal((BigInteger)q*price*basis,revenue);
            return (revenue,burden,revenue-burden);
        }
        var mono=Read(2*founder);
        var a=Read(founder);
        var b=Read(alternative);
        Assert.Equal(new BigInteger(29_097_679_725_000_000L),mono.Revenue);
        Assert.Equal(new BigInteger(21_479_375_000_000_000L),mono.Burden);
        Assert.Equal(new BigInteger(7_618_304_725_000_000L),mono.Surplus);
        Assert.Equal(new BigInteger(39_578_453_153_360_000L),a.Revenue+b.Revenue);
        Assert.Equal(a.Revenue+b.Revenue,a.Burden+b.Burden);
        Assert.Equal(BigInteger.Zero,a.Surplus+b.Surplus);
        // Existing local gross proxy prefers the unserved crop.
        Assert.True(Gross(0UL,alternative)>Gross(founder,founder));
        // Yet the isolated current-close surplus ranks the options oppositely.
        Assert.True(mono.Surplus>a.Surplus+b.Surplus);
        Assert.Equal(mono.Revenue-a.Revenue,Gross(founder,founder));
        Console.WriteLine("RECD5 observed_outputs=true local_gross_diversifies=true surplus_prefers_concentration=true diagnostic_only=true");
    }
}
