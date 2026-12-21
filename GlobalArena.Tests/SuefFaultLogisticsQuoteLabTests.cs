using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefFaultLogisticsQuoteLabTests
{
    private static FoundationNaturalLogisticsCostPreview Operating()=>new(250_000,250_000,100_000,100_000,125_000,true)
        {SampledCrossingRelief=true,WetSoilMicro=50_000};
    private static FoundationMonetaryConstructionPolicy Construction()=>new(100,200,100,1000,true)
        {SampledLandRelief=true};

    [Theory]
    [InlineData(0L)]
    [InlineData(10_001L)]
    [InlineData(4_000_000L)]
    public void OrdinaryCrossingRetainsExactOperatingAndCapitalQuote(long variation)
    {
        var op=Operating();var capital=Construction();
        var reading=new SuefFaultQuadraticResistance.Reading(1,variation,0,0);
        const long flow=8_000_000;
        var q=SuefFaultLogisticsQuoteLab.Ground(op,capital,reading,100_000,700_000,-200_000,400_000,flow);
        Assert.Equal(op.Ground(100_000,700_000,-200_000,400_000,variation,flow),q.Rate);
        Assert.Equal(op.Ground(100_000,700_000,-200_000,400_000,variation,0),q.NonChannelRate);
        Assert.Equal(capital.LandCapitalReferenceMoneyMicro(variation,flow),q.CapitalReference);
        Assert.Equal(op.Access(100_000,700_000,variation),
            SuefFaultLogisticsQuoteLab.Coast(op,reading,100_000,700_000));
    }

    [Fact]
    public void LargeWallHasFiniteQuoteAndCapitalStillReducesCostWithoutQuarticConstruction()
    {
        var op=Operating();var capital=Construction();
        var high=new SuefFaultBankRelief.Profile(800_000,800_000,800_000,800_000,800_000);
        var low=new SuefFaultBankRelief.Profile(-800_000,-800_000,-800_000,-800_000,-800_000);
        var reading=SuefFaultQuadraticResistance.Ground(high,low,800_000,-800_000,100_000);
        Assert.Equal(27_200_000L,reading.ResistanceRaw);
        var q=SuefFaultLogisticsQuoteLab.Ground(op,capital,reading,0,1_000_000,0,1_000_000,0);
        Assert.Equal(7_100_000UL,q.Rate);
        Assert.Equal(2660UL,q.CapitalReference);
        Assert.Equal(q.NonChannelRate,q.Rate);
        Assert.Throws<ArgumentOutOfRangeException>(()=>op.Ground(0,1_000_000,0,1_000_000,reading.ResistanceRaw,0));
        Assert.Equal(q.Rate,FoundationInfrastructureCapitalResponse.ProjectUnitCost(q.Rate,0,q.CapitalReference));
        ulong first=FoundationInfrastructureCapitalResponse.ProjectUnitCost(q.Rate,q.CapitalReference,q.CapitalReference);
        ulong second=FoundationInfrastructureCapitalResponse.ProjectUnitCost(q.Rate,checked(4*q.CapitalReference),q.CapitalReference);
        Assert.True(first<q.Rate&&second<first&&second>0);
        var coast=SuefFaultQuadraticResistance.Coast(high,low,800_000,0,100_000);
        Assert.True(coast.HasValue);
        Assert.Equal(2_075_000UL,SuefFaultLogisticsQuoteLab.Coast(op,coast.Value,0,1_000_000));
        var reversed=SuefFaultQuadraticResistance.Ground(low,high,-800_000,800_000,100_000);
        Assert.Equal(q,SuefFaultLogisticsQuoteLab.Ground(op,capital,reversed,0,1_000_000,0,1_000_000,0));
        Assert.Throws<ArgumentException>(()=>SuefFaultLogisticsQuoteLab.Ground(op,capital,
            new(1,4_000_001,1,1),0,1_000_000,0,1_000_000,0));
    }
}
