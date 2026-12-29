using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefBasicRevenuePreparedWorldTests
{
    [Theory]
    [InlineData(104729UL)]
    [InlineData(1618033UL)]
    public void ReadExactPreparedPlanetBeforeFounderPlacement(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000,
            allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var r=SuefBasicRevenueReference.Read(consumers,config.Rules.Settlement.Demand);
        var field=world.Topology.Cells.Select((c,i)=>(Land:world.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land,
            Best:consumers.Production[i].Crops.Max())).ToArray();
        var expected=field.Where(t=>t.Land&&t.Best>0UL).ToArray();
        Assert.Equal(expected.Length,r.ProductiveLandTiles);
        Assert.Equal(expected.Aggregate(BigInteger.Zero,(sum,t)=>sum+t.Best),r.CropOutputSumMicro);
        BigInteger rb=r.RevenueMicro;
        BigInteger radicand=r.CropOutputSumMicro*r.BasalDemandMicro;
        Assert.True(rb*rb*r.ProductiveLandTiles<=radicand&&(rb+1)*(rb+1)*r.ProductiveLandTiles>radicand);
        var again=SuefBasicRevenueReference.Read(consumers,config.Rules.Settlement.Demand);
        Assert.Equal(r.RevenueMicro,again.RevenueMicro);
        var land=field.Select(t=>t.Land).ToArray();var crop=field.Select(t=>t.Best).ToArray();
        var weights=SuefWeightedFounderPlacement.Weights(land,crop,new SuefFounderDistributionProfile(125,0));
        decimal mean=(decimal)r.CropOutputSumMicro/r.ProductiveLandTiles;
        for(int i=0;i<field.Length;i++)
            if(land[i]&&crop[i]>0UL)
                Assert.Equal(Math.Max(50L,(long)decimal.Round(1000m*crop[i]/mean,0,MidpointRounding.AwayFromZero)),weights[i]);
        Console.WriteLine($"GA_ECON_RB seed={seed} physical=48 model=CurrentParent productive_land={r.ProductiveLandTiles} sum_micro={r.CropOutputSumMicro} demand_micro={r.BasalDemandMicro} rb_micro={r.RevenueMicro} founder_metric_parity=true");
        foreach(uint factor in new[]{2U,3U,4U})
            Console.WriteLine($"GA_ECON_RB_LADDER seed={seed} factor={factor} alpha=1 levels={string.Join(",",r.CreateLadder(factor,6,1,1).Levels)}");
    }
}
