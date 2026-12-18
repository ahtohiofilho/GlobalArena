using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefWetSoilResistanceTests
{
    [Theory]
    [InlineData(0L,0UL)]
    [InlineData(500_000L,0UL)]
    [InlineData(625_000L,7_812UL)]
    [InlineData(750_000L,31_250UL)]
    [InlineData(875_000L,70_312UL)]
    [InlineData(1_000_000L,125_000UL)]
    public void DiffuseSoilResistanceIsContinuousAndIndependentOfRiverFlow(long moisture,ulong expected)
    {
        var baseline=new FoundationNaturalLogisticsCostPreview(250_000UL,0UL,0UL,100_000UL,125_000UL);
        var wet=baseline with {WetSoilMicro=125_000UL};
        Assert.Equal(expected,wet.WetSoil(moisture));
        foreach(long flow in new[]{0L,2_000_000L,8_000_000L})
        {
            Assert.Equal(baseline.Ground(0,moisture,0,moisture,0,flow)+expected,
                wet.Ground(0,moisture,0,moisture,0,flow));
            Assert.Equal(baseline.Ground(0,moisture,0,0,0,flow)+expected/2,
                wet.Ground(0,moisture,0,0,0,flow));
            Assert.Equal(baseline.Transverse(flow),wet.Transverse(flow));
        }
        Assert.Equal(baseline.Access(0,moisture,0)+expected/2,wet.Access(0,moisture,0));
        Assert.Equal(0UL,baseline.WetSoil(moisture));
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void NativeNaturalStockAddsSoilResistanceWithoutChangingGeographyOrConstruction(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroRelief);
        var geography=SuefNewGame.Prepare(config.World);
        var surface=geography.Surface;
        var policy=config.Rules.Logistics;
        Assert.Equal(125_000UL,policy.Operating.WetSoilMicro);
        var baseline=policy with {Operating=policy.Operating with {WetSoilMicro=0UL}};
        var control=new SuefBoundNaturalLogistics(geography,baseline);
        var actual=new SuefBoundNaturalLogistics(geography,policy);
        var world=surface.Source.World;
        int I(ulong id)=>checked((int)id-1);
        int ground=0,changed=0,nonriverChanged=0,coast=0;
        ulong largest=0;
        foreach(var edge in world.PhysicalTopology.Edges)
        {
            var a=edge.IncidentCellIds[0];var b=edge.IncidentCellIds[1];
            var sa=surface.SurfaceAt(a);var sb=surface.SurfaceAt(b);
            bool landA=sa==FoundationFineSurfaceKind.Land,landB=sb==FoundationFineSurfaceKind.Land;
            var ta=world.Tiles[I(a.Value)];var tb=world.Tiles[I(b.Value)];
            ulong extra;
            if(landA&&landB)
            {
                ground++;
                extra=(policy.Operating.WetSoil(ta.MoistureRaw)+policy.Operating.WetSoil(tb.MoistureRaw))/2;
                if(extra>0)
                {
                    changed++;
                    if(!surface.HasGameplayRiver(edge.Id))nonriverChanged++;
                }
                largest=Math.Max(largest,extra);
            }
            else if((landA&&sb==FoundationFineSurfaceKind.OpenWater)||(landB&&sa==FoundationFineSurfaceKind.OpenWater))
            {
                coast++;
                extra=policy.Operating.WetSoil(landA?ta.MoistureRaw:tb.MoistureRaw)/2;
            }
            else continue;
            var id=new PhysicalTacticalEdgeId(world.PhysicalTopology.Parameters,edge.Id);
            var old=control.NaturalStock(id);var row=actual.NaturalStock(id);
            Assert.Equal(old.FreePhysicalCostMicroPerWholeCargoUnit+extra,row.FreePhysicalCostMicroPerWholeCargoUnit);
            Assert.Equal(old.NaturalConstructionCostMoneyMicro,row.NaturalConstructionCostMoneyMicro);
        }
        Assert.True(ground>0&&coast>0&&changed>0&&nonriverChanged>0);
        Assert.InRange(largest,1UL,125_000UL);
        Assert.Equal(seed==20261013UL?2948:1839,surface.GameplayRivers.Count);
        Assert.Equal(surface.Source.TotalLiquidRunoffRaw,surface.Loss.Flow.CoastalRunoffRaw+surface.Loss.Flow.TotalAppliedLossRaw);
        var rules=config.Rules;
        Assert.NotEqual(Convert.ToHexString(SuefEconomicReplayArchive.PolicyDigest(rules.Time,control,rules.Settlement,rules.Cycle)),
            Convert.ToHexString(SuefEconomicReplayArchive.PolicyDigest(rules.Time,actual,rules.Settlement,rules.Cycle)));
        Assert.Equal(0UL,SuefExperimentalStartup.MilitaryCandidate(seed,48,7).Rules.Logistics.Operating.WetSoilMicro);
        Console.WriteLine(FormattableString.Invariant($"GA_ECONGEO01 seed={seed} ground={ground} changed={changed} nonriver_changed={nonriverChanged} coast={coast} maximum_extra={largest}"));
    }
}
