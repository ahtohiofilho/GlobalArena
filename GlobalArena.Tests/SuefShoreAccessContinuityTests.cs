using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefShoreAccessContinuityTests
{
    private static SuefFaultBankRelief.Profile Flat(long h)=>new(h,h,h,h,h);

    [Fact]
    public void RecessedShoreUsesActualDryFanApproachAndNotSeabed()
    {
        var dry=Flat(500);var wet=Flat(300);
        Assert.Null(SuefFaultQuadraticResistance.Coast(dry,wet,500,0,100));
        var r=SuefFaultQuadraticResistance.CoastViaWaterFan(dry,wet,500,-100,0,100);
        Assert.Equal(300L,r.WetApproachRaw);
        Assert.Equal(200L,r.Crossing.WallRaw);
        Assert.Equal(500L,r.Crossing.LinearRaw);
        Assert.Equal(900L,r.Crossing.ResistanceRaw);
        Assert.Equal(r,SuefFaultQuadraticResistance.CoastViaWaterFan(dry,wet,500,-900,0,100));
        var policy=new FoundationNaturalLogisticsCostPreview(250_000,250_000,100_000,100_000,125_000,true)
            {SampledCrossingRelief=true};
        Assert.True(SuefFaultLogisticsQuoteLab.Coast(policy,r.Crossing,0,500_000)>0);
        Assert.Throws<ArgumentException>(()=>SuefFaultQuadraticResistance.CoastViaWaterFan(dry,wet,500,1,0,100));
    }

    [Fact]
    public void ExposedCliffKeepsPreviousDirectQuoteAndCanChooseAnAlternativeFan()
    {
        var dry=Flat(500);var wet=Flat(-100);
        var direct=SuefFaultQuadraticResistance.Coast(dry,wet,500,0,100);
        Assert.True(direct.HasValue);
        var r=SuefFaultQuadraticResistance.CoastViaWaterFan(dry,wet,500,-500,0,100);
        Assert.Equal(direct.Value,r.Crossing);
        Assert.Equal(0L,r.WetApproachRaw);
        var varied=new SuefFaultBankRelief.Profile(-100,-100,300,-100,-100);
        var alternate=SuefFaultQuadraticResistance.CoastViaWaterFan(dry,varied,500,-500,0,100);
        Assert.Equal(2,alternate.Crossing.Sample);
        Assert.Equal(900L,alternate.Crossing.ResistanceRaw);
    }

    [Fact]
    public void DistinctWaterLevelsAndDryCrestsAreSeparateWitnesses()
    {
        var edge=new StrategicEdgeId(1);
        var a=new SuefTierOpenWaterContactLab.Reading(edge,200,200,250,true);
        Assert.True(a.EqualDatum);Assert.False(a.SharedWetContact);
        var b=a with {SecondLevelSumRaw=300,CrestSumRaw=150};
        Assert.False(b.EqualDatum);Assert.True(b.SharedWetContact);
    }
}
