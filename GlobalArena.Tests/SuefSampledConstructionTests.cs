using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefSampledConstructionTests
{
    [Theory]
    [InlineData(0L,100UL)]
    [InlineData(100_000L,110UL)]
    [InlineData(200_000L,140UL)]
    [InlineData(500_000L,350UL)]
    [InlineData(1_000_000L,1100UL)]
    [InlineData(4_000_000L,16100UL)]
    public void ExistingQuadraticReferenceAcceptsSampledVerticalVariation(long variation,ulong expected)
    {
        var policy=new FoundationMonetaryConstructionPolicy(100UL,200UL,100UL,1000UL)
            {SampledLandRelief=true};
        Assert.Equal(expected,policy.LandCapitalReferenceMoneyMicro(variation,0L));
        Assert.Equal(expected,policy.LandCapitalReferenceMoneyMicro(variation,8_000_000L));
        Assert.Throws<ArgumentOutOfRangeException>(()=>policy.LandCapitalReferenceMoneyMicro(-1L,0L));
        Assert.Throws<ArgumentOutOfRangeException>(()=>policy.LandCapitalReferenceMoneyMicro(4_000_001L,0L));
        var legacy=new FoundationMonetaryConstructionPolicy(100UL,200UL,100UL,1000UL);
        Assert.Throws<ArgumentOutOfRangeException>(()=>legacy.LandCapitalReferenceMoneyMicro(2_000_001L,0L));
        var river=new FoundationMonetaryConstructionPolicy(100UL,200UL,100UL,1000UL,true)
            {SampledLandRelief=true};
        Assert.Equal(expected+river.RiverConstructionSurchargeMoneyMicro(8_000_000L),
            river.LandCapitalReferenceMoneyMicro(variation,8_000_000L));
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void NativeCapitalReferenceUsesSameCrossingAndLeavesOperatingResistanceUnchanged(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroRelief);
        var geography=SuefNewGame.Prepare(config.World);
        var surface=geography.Surface;
        var world=surface.Source.World;
        var policy=config.Rules.Logistics;
        var c=policy.Construction;
        Assert.True(c.SampledLandRelief);
        Assert.Equal(1000UL,c.LandHeightSquaredCostMoneyMicro);
        var centerPolicy=new FoundationMonetaryConstructionPolicy(c.LandBaseCostMoneyMicro,
            c.CoastBaseCostMoneyMicro,c.SeaBaseCostMoneyMicro,c.LandHeightSquaredCostMoneyMicro,c.IncludeRiverConstructionWidth);
        var flatPolicy=new FoundationMonetaryConstructionPolicy(c.LandBaseCostMoneyMicro,
            c.CoastBaseCostMoneyMicro,c.SeaBaseCostMoneyMicro,0UL,c.IncludeRiverConstructionWidth);
        var center=new SuefBoundNaturalLogistics(geography,policy with {Construction=centerPolicy});
        var flat=new SuefBoundNaturalLogistics(geography,policy with {Construction=flatPolicy});
        var actual=new SuefBoundNaturalLogistics(geography,policy);
        int ground=0,changed=0,boundaryExtra=0,coast=0;
        ulong max=0;
        foreach(var edge in world.PhysicalTopology.Edges)
        {
            var a=edge.IncidentCellIds[0];var b=edge.IncidentCellIds[1];
            var sa=surface.SurfaceAt(a);var sb=surface.SurfaceAt(b);
            var id=new PhysicalTacticalEdgeId(world.PhysicalTopology.Parameters,edge.Id);
            bool land=sa==FoundationFineSurfaceKind.Land&&sb==FoundationFineSurfaceKind.Land;
            bool shore=(sa==FoundationFineSurfaceKind.Land&&sb==FoundationFineSurfaceKind.OpenWater)||
                (sb==FoundationFineSurfaceKind.Land&&sa==FoundationFineSurfaceKind.OpenWater);
            if(!land&&!shore)continue;
            var row=actual.NaturalStock(id);var old=center.NaturalStock(id);var bare=flat.NaturalStock(id);
            Assert.Equal(old.FreePhysicalCostMicroPerWholeCargoUnit,row.FreePhysicalCostMicroPerWholeCargoUnit);
            Assert.Equal(bare.FreePhysicalCostMicroPerWholeCargoUnit,row.FreePhysicalCostMicroPerWholeCargoUnit);
            if(shore)
            {
                coast++;
                Assert.Equal((ulong?)c.CoastBaseCostMoneyMicro,row.NaturalConstructionCostMoneyMicro);
                Assert.Equal(old.NaturalConstructionCostMoneyMicro,row.NaturalConstructionCostMoneyMicro);
                continue;
            }
            ground++;
            var boundary=surface.Source.SharedRelief!.Boundaries[checked((int)edge.Id.Value-1)];
            ulong variation=(ulong)boundary.MinimumSampledVariationRaw;
            ulong delta=(ulong)Math.Abs(boundary.CenterDeltaRaw);
            ulong extra=(ulong)((UInt128)1000UL*variation*variation/1_000_000UL/1_000_000UL);
            ulong centerExtra=(ulong)((UInt128)1000UL*delta*delta/1_000_000UL/1_000_000UL);
            Assert.Equal((ulong?)(bare.NaturalConstructionCostMoneyMicro!.Value+extra),row.NaturalConstructionCostMoneyMicro);
            Assert.Equal((ulong?)(bare.NaturalConstructionCostMoneyMicro!.Value+centerExtra),old.NaturalConstructionCostMoneyMicro);
            Assert.Equal(flat.PhysicalGroundEffortMicro(id),actual.PhysicalGroundEffortMicro(id));
            if(extra>0UL)changed++;
            if(extra>centerExtra)boundaryExtra++;
            max=Math.Max(max,extra);
            ulong capital=100UL;
            Assert.True(actual.MilitaryDepartureRate(id,capital)>=flat.MilitaryDepartureRate(id,capital));
        }
        Assert.True(ground>0&&coast>0&&changed>0&&boundaryExtra>0&&max>0UL);
        var rules=config.Rules;
        Assert.NotEqual(Convert.ToHexString(SuefEconomicReplayArchive.PolicyDigest(rules.Time,center,rules.Settlement,rules.Cycle)),
            Convert.ToHexString(SuefEconomicReplayArchive.PolicyDigest(rules.Time,actual,rules.Settlement,rules.Cycle)));
        var historical=SuefExperimentalStartup.MilitaryCandidate(seed,48,7).Rules.Logistics.Construction;
        Assert.False(historical.SampledLandRelief);
        Assert.Equal(0UL,historical.LandHeightSquaredCostMoneyMicro);
        Console.WriteLine(FormattableString.Invariant($"GA_GEOCLEANUP01 seed={seed} ground={ground} changed={changed} boundary_extra={boundaryExtra} coast={coast} max_extra={max}"));
    }
}
