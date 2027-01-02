using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefCapitalDegradationResponseTests
{
    private static readonly CommodityId Wood=new(1U),Stone=new(2U);
    private static readonly SuefSustainabilityPressure.AssetKey Asset=new(new CivilizationId(1UL),null,
        new FoundationProductiveTarget(new PhysicalTacticalTileId(new GoldbergParameters(3,0),
            new StrategicCellId(1UL)),FoundationProductiveActivity.Agriculture),null,null);
    private static SuefSustainabilityPressure.Material Material(CommodityId item,ulong demand,
        ulong fulfilled,ulong denominator)=>new(Asset,item,demand,fulfilled,denominator-fulfilled,denominator);
    private static BigInteger Scale=>SuefCapitalDegradationResponse.Scale;

    [Fact]
    public void WeightedNormalizedBasketUsesExplicitWeightsNotRawGoods()
    {
        var rows=new[]{Material(Wood,1UL,1UL,1UL),Material(Stone,ulong.MaxValue,0UL,1UL)};
        var weights=new SuefCapitalDegradationResponse.Weight[]{new(Wood,9UL),new(Stone,7UL)};
        var response=SuefCapitalDegradationResponse.Evaluate(rows,weights);
        Assert.Equal(new BigInteger(9),response.FulfilledNumerator);
        Assert.Equal(new BigInteger(16),response.FulfilledDenominator);
        Assert.Equal(Scale/4,response.IntensityScaled);
        Assert.Equal(response,SuefCapitalDegradationResponse.Evaluate(rows.Reverse(),weights.Reverse()));
        Assert.Equal(response,SuefCapitalDegradationResponse.Evaluate(
            new[]{rows[0] with {DemandMicro=ulong.MaxValue},rows[1] with {DemandMicro=BigInteger.One}},weights));
        Assert.Throws<ArgumentException>(()=>SuefCapitalDegradationResponse.Evaluate(rows,weights.Take(1)));
        Assert.Throws<ArgumentException>(()=>SuefCapitalDegradationResponse.Evaluate(rows,new[]{weights[0],weights[0]}));
    }

    [Fact]
    public void MilitaryBasketReusesWeightedRootAndSurvivingIntegrity()
    {
        var unit=new MilitaryUnitRuntimeState(new MilitaryUnitId(1UL),new CivilizationId(1UL),new StrategicCellId(1UL))
        {UnitType=1U,Family=SuefIndustrialFamily.Infantry,
            TacticalTile=new PhysicalTacticalTileId(new GoldbergParameters(3,0),new StrategicCellId(1UL)),AcquisitionMoneyMicro=100UL};
        var key=new SuefSustainabilityPressure.AssetKey(unit.Owner,null,null,null,null,MilitaryUnit:unit.Id);
        var rows=new[]{new SuefSustainabilityPressure.Material(key,Wood,100UL,9UL,7UL,16UL),
            new SuefSustainabilityPressure.Material(key,Stone,1000UL,9UL,7UL,16UL)};
        var weights=new[]{new SuefCapitalDegradationResponse.Weight(Wood,2UL),new SuefCapitalDegradationResponse.Weight(Stone,1UL)};
        var response=SuefCapitalDegradationResponse.Evaluate(rows,weights);
        Assert.Equal(Scale/4,response.IntensityScaled);
        var first=SuefCapitalDegradationResponse.Advance(unit.IntegrityMicro,response,new(1UL,10UL));
        var damaged=unit.WithVerifiedIntegrity(first.SurvivingCapitalMicro,first.Residual.Numerator);
        Assert.Equal(975_000UL,damaged.IntegrityMicro);
        var second=SuefCapitalDegradationResponse.Advance(damaged.IntegrityMicro,response,new(1UL,10UL),first.Residual);
        Assert.Equal(950_625UL,second.SurvivingCapitalMicro);
        var full=SuefCapitalDegradationResponse.Advance(damaged.IntegrityMicro,
            SuefCapitalDegradationResponse.FromFulfillment(1UL,1UL),new(1UL,10UL),first.Residual);
        Assert.Equal(damaged.IntegrityMicro,full.SurvivingCapitalMicro);
        var lost=damaged.WithVerifiedIntegrity(0UL,BigInteger.Zero);
        Assert.False(lost.IsActiveSuefUnit);
        Assert.Equal(unit.AcquisitionMoneyMicro,lost.AcquisitionMoneyMicro);
        Assert.Throws<InvalidOperationException>(()=>damaged.WithVerifiedIntegrity(unit.IntegrityMicro,BigInteger.Zero));
    }

    [Fact]
    public void RootResponseHasExactBoundsAndNoMildDeficitImmunity()
    {
        var empty=SuefCapitalDegradationResponse.Evaluate(Array.Empty<SuefSustainabilityPressure.Material>(),
            Array.Empty<SuefCapitalDegradationResponse.Weight>());
        Assert.Equal(BigInteger.Zero,empty.IntensityScaled);
        Assert.Equal(BigInteger.One,empty.FulfilledNumerator);
        Assert.Equal(BigInteger.Zero,SuefCapitalDegradationResponse.FromFulfillment(1,1).IntensityScaled);
        Assert.Equal(Scale,SuefCapitalDegradationResponse.FromFulfillment(0,1).IntensityScaled);
        var mild=SuefCapitalDegradationResponse.FromFulfillment(9,10).IntensityScaled;
        Assert.InRange(mild,Scale*51/1000,Scale*52/1000);
        var severe=SuefCapitalDegradationResponse.FromFulfillment(1,10).IntensityScaled;
        Assert.True(severe>mild);
        Assert.True(severe-SuefCapitalDegradationResponse.FromFulfillment(2,10).IntensityScaled>
            SuefCapitalDegradationResponse.FromFulfillment(8,10).IntensityScaled-mild);
        Assert.Equal(BigInteger.One,SuefCapitalDegradationResponse.FromFulfillment(Scale*Scale-1,Scale*Scale).IntensityScaled);
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefCapitalDegradationResponse.FromFulfillment(2,1));
    }

    [Fact]
    public void FractionalLossAccumulatesWithoutCashOrNewCapital()
    {
        var inertia=new SuefCapitalDegradationResponse.Inertia(1,4);
        var absent=SuefCapitalDegradationResponse.FromFulfillment(0,1);
        var step=SuefCapitalDegradationResponse.Advance(1,absent,inertia);
        Assert.Equal(0UL,step.LostCapitalMicro);
        Assert.Equal(Scale,step.Residual.Numerator);
        var healthy=SuefCapitalDegradationResponse.Advance(1,
            SuefCapitalDegradationResponse.FromFulfillment(1,1),inertia,step.Residual);
        Assert.Equal(0UL,healthy.LostCapitalMicro);
        Assert.Equal(step.Residual,healthy.Residual);
        for(int i=0;i<3;i++)
            step=SuefCapitalDegradationResponse.Advance(step.SurvivingCapitalMicro,absent,inertia,step.Residual);
        Assert.Equal(1UL,step.LostCapitalMicro);
        Assert.Equal(0UL,step.SurvivingCapitalMicro);
        Assert.Equal(BigInteger.Zero,step.Residual.Numerator);
        Assert.Equal(0UL,SuefCapitalDegradationResponse.Advance(0,absent,inertia,step.Residual).LostCapitalMicro);
        Assert.Throws<ArgumentException>(()=>SuefCapitalDegradationResponse.Advance(1,absent,
            new(1,5),healthy.Residual));
        Assert.Throws<ArgumentException>(()=>SuefCapitalDegradationResponse.Advance(1,absent,new(2,1)));
    }

    [Fact]
    public void InertiaPreservesStockInMildShortageAndMakesPersistentShortageMatter()
    {
        // Explicit diagnostic coefficient only, not an approved gameplay value.
        var inertia=new SuefCapitalDegradationResponse.Inertia(1,10);
        var mild=SuefCapitalDegradationResponse.FromFulfillment(9,10);
        var severe=SuefCapitalDegradationResponse.FromFulfillment(1,10);
        ulong Simulate(SuefCapitalDegradationResponse.Response response,int turns)
        {
            ulong stock=1_000_000UL;
            SuefCapitalDegradationResponse.Carry? carry=null;
            for(int i=0;i<turns;i++)
            {
                var next=SuefCapitalDegradationResponse.Advance(stock,response,inertia,carry);
                Assert.Equal(stock,next.SurvivingCapitalMicro+next.LostCapitalMicro);
                Assert.InRange(next.Residual.Numerator,BigInteger.Zero,next.Residual.Denominator-1);
                stock=next.SurvivingCapitalMicro; carry=next.Residual;
            }
            return stock;
        }
        Assert.InRange(Simulate(mild,1),994_000UL,995_000UL);
        Assert.InRange(Simulate(mild,20),900_000UL,910_000UL);
        Assert.InRange(Simulate(severe,20),240_000UL,250_000UL);
        Assert.True(Simulate(mild,100)<Simulate(mild,20));
        Assert.Equal(Simulate(severe,20),Simulate(severe,20));
        Assert.Equal(1_000_000UL,Simulate(SuefCapitalDegradationResponse.FromFulfillment(1,1),100));
        var complete=SuefCapitalDegradationResponse.Advance(ulong.MaxValue,
            SuefCapitalDegradationResponse.FromFulfillment(0,1),new(1,1));
        Assert.Equal(ulong.MaxValue,complete.LostCapitalMicro);
        Assert.Equal(0UL,complete.SurvivingCapitalMicro);
    }

    [Fact]
    public void PersistentAbsentInputIsIndependentOfPositiveNeedScaleAndDistinctFromNoNeed()
    {
        var inertia=new SuefCapitalDegradationResponse.Inertia(1,10);
        var weights=new[]{new SuefCapitalDegradationResponse.Weight(Wood,1UL),
            new SuefCapitalDegradationResponse.Weight(Stone,1UL)};
        var absent=SuefCapitalDegradationResponse.FromFulfillment(0,1);
        foreach(ulong need in new[]{100_000UL,10_000UL,1_000UL,1UL})
        {
            var response=SuefCapitalDegradationResponse.Evaluate(
                new[]{Material(Wood,need,0,1),Material(Stone,need,0,1)},weights);
            Assert.Equal(absent,response);
            Assert.Equal(100_000UL,SuefCapitalDegradationResponse.Advance(1_000_000,response,inertia).LostCapitalMicro);
        }
        var noNeed=SuefCapitalDegradationResponse.Evaluate(Array.Empty<SuefSustainabilityPressure.Material>(),
            Array.Empty<SuefCapitalDegradationResponse.Weight>());
        Assert.Equal(0UL,SuefCapitalDegradationResponse.Advance(1_000_000,noNeed,inertia).LostCapitalMicro);
        // Constant-response sensitivity only; no future market or receipts
        // assumed. Exact carry, real monetary capital, no floor or rescue.
        foreach(ulong denominator in new[]{10UL,50UL,100UL})
        {
            ulong stock=1_000_000;
            SuefCapitalDegradationResponse.Carry? carry=null;
            for(int turn=1;turn<=100;turn++)
            {
                var next=SuefCapitalDegradationResponse.Advance(stock,absent,new(1,denominator),carry);
                Assert.Equal(stock,next.SurvivingCapitalMicro+next.LostCapitalMicro);
                stock=next.SurvivingCapitalMicro;carry=next.Residual;
                if(turn is 5 or 10 or 20 or 50 or 100)
                    Console.WriteLine($"GA_ECON_WEAR_HORIZON inertia=1/{denominator} turns={turn} surviving_micro={stock}");
            }
        }
    }
}
