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

    [Fact]
    public void TwoCloseLocalDiagnosticSeparatesSurplusAndFutureProductivity()
    {
        // D3/D4 common opening 6, equal H, actual stationary crop yields.
        // Technical quotes are uniquely recovered from floor(q = quote*H/1e6):
        // 1693350 at H=1298592 -> 1303990; 1444504 -> 1112362.
        // Restrict to isolated own-only, two residents, no installed assets,
        // no external deliveries, equal full-turn presence, frozen occupations.
        const ulong need=2_500_000UL,quoteA=1_303_990UL,quoteB=1_112_362UL;
        const ulong micro=1_000_000UL;
        var openingH=new BigInteger(1_298_592);
        var basis=FoundationPhysicalEconomicAccountingProposal.BasisPoints;
        (BigInteger Surplus,BigInteger Revenue,BigInteger Burden,BigInteger H1,BigInteger H2,ulong A,ulong B)
            Close(bool concentrated,BigInteger h1,BigInteger h2)
        {
            ulong a=checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(quoteA,micro,h1));
            ulong b=checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(concentrated?quoteA:quoteB,micro,h2));
            ulong cropA=concentrated?checked(a+b):a,cropB=concentrated?0UL:b;
            var revenue=BigInteger.Zero;
            var burden=BigInteger.Zero;
            foreach(var q in new[]{cropA,cropB})
            {
                if(q==0UL) continue;
                ulong price=checked((ulong)FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
                    (BigInteger)need*micro*micro/q));
                revenue+=(BigInteger)q*price*basis;
                burden+=FoundationRealizedMaintenance.Evaluate(need,q,price).BurdenScaled;
            }
            var workers=new[]{(new PhysicalWorkerId(1UL),micro),(new PhysicalWorkerId(8UL),micro)};
            var sharesA=FoundationSettledFoodIntake.Split(cropA,workers).ToDictionary(x=>x.Worker,x=>x.Quantity);
            var sharesB=FoundationSettledFoodIntake.Split(cropB,workers).ToDictionary(x=>x.Worker,x=>x.Quantity);
            BigInteger Nutrition(PhysicalWorkerId worker)=>FoundationRootNutritionFixedPoint.Evaluate(micro,
                Enumerable.Range(3,6).Select(i=>new FoundationRootNutritionInput(new CommodityId((uint)i),
                    i==4?sharesA[worker]:i==3?sharesB[worker]:0UL,micro)),11UL,25UL).EfficiencyMicro;
            return (revenue-burden,revenue,burden,Nutrition(workers[0].Item1),Nutrition(workers[1].Item1),cropA,cropB);
        }
        var mono=Close(true,openingH,openingH);
        var diverse=Close(false,openingH,openingH);
        Assert.Equal(3_386_700UL,mono.A);
        Assert.Equal(1_693_350UL,diverse.A);
        Assert.Equal(1_444_504UL,diverse.B);
        Assert.Equal(new BigInteger(7_618_304_725_000_000L),mono.Surplus);
        Assert.Equal(BigInteger.Zero,diverse.Surplus);
        Assert.Equal(new BigInteger(1_301_287),mono.H1);
        Assert.Equal(new BigInteger(1_301_287),mono.H2);
        Assert.Equal(new BigInteger(1_407_309),diverse.H1);
        Assert.Equal(new BigInteger(1_407_309),diverse.H2);
        var monoNext=Close(true,mono.H1,mono.H2);
        var diverseNext=Close(false,diverse.H1,diverse.H2);
        Assert.True(mono.Surplus+monoNext.Surplus>diverse.Surplus+diverseNext.Surplus);
        Assert.True(diverseNext.H1>monoNext.H1);
        Assert.True(diverseNext.H2>monoNext.H2);
        Console.WriteLine($"RECD7 two_close=true mono_surplus_scaled={mono.Surplus+monoNext.Surplus} diverse_surplus_scaled={diverse.Surplus+diverseNext.Surplus} mono_h_micro={monoNext.H1} diverse_h_micro={diverseNext.H1} diagnostic_only=true");
    }
}
