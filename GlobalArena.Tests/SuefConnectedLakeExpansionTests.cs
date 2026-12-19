using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefConnectedLakeExpansionTests
{
    [Fact]
    public void SupplyRaisesStageAndInundatesNewAreaWhileAlternativeOutletsShareFlow()
    {
        var rating=new SuefOutletRating(100,100,100,0.5,0.5,100,100);
        var first=new SuefExpansionOutlet(new StrategicEdgeId(1UL),rating);
        var second=new SuefExpansionOutlet(new StrategicEdgeId(2UL),rating);
        var bands=new[]{
            new SuefLakeAreaBand(0,100,1_000_000L,100),
            new SuefLakeAreaBand(100,300,1_000_000L,100)};
        var low=SuefConnectedLakeExpansionCandidate.Solve(50,0,500,bands,new[]{first,second});
        Assert.Equal(50L,low.Balance.LevelSumRaw);
        Assert.Equal(500_000L,low.Balance.AreaMicro);
        Assert.Empty(low.Outlets);
        var high=SuefConnectedLakeExpansionCandidate.Solve(350,0,500,bands,new[]{second,first});
        Assert.Equal(200L,high.Balance.LevelSumRaw);
        Assert.Equal(1_500_000L,high.Balance.AreaMicro);
        Assert.Equal(150L,high.Balance.LossRaw);
        Assert.Equal(200L,high.Balance.OutletRaw);
        Assert.Equal(new[]{first.Edge,second.Edge},high.Outlets.Select(o=>o.Edge));
        Assert.All(high.Outlets,o=>Assert.Equal(100L,o.FlowRaw));
        var single=SuefConnectedLakeExpansionCandidate.Solve(350,0,500,bands,new[]{first});
        Assert.True(single.Balance.LevelSumRaw>high.Balance.LevelSumRaw);
        Assert.True(single.Balance.AreaMicro>high.Balance.AreaMicro);
        var limited=SuefConnectedLakeExpansionCandidate.Solve(350,0,150,bands,new[]{first,second});
        Assert.True(limited.Balance.UnresolvedRaw>0);
        Assert.Equal(350L,limited.Balance.LossRaw+limited.Outlets.Sum(o=>o.FlowRaw)+limited.Balance.UnresolvedRaw);
        var rounded=SuefConnectedLakeExpansionCandidate.Solve(351,0,500,bands,new[]{first,second});
        Assert.Equal(351L,rounded.Balance.LossRaw+rounded.Outlets.Sum(o=>o.FlowRaw));
        Assert.All(rounded.Outlets,o=>Assert.InRange(o.FlowRaw,0L,o.CapacityRaw));
        Assert.Equal(rounded.Outlets.ToArray(),SuefConnectedLakeExpansionCandidate.Solve(351,0,500,bands,new[]{second,first}).Outlets.ToArray());
    }

    [Theory]
    [InlineData(123456789UL)]
    [InlineData(20261013UL)]
    [InlineData(104729UL)]
    [InlineData(4294967291UL)]
    public void ConnectedNativeFootprintConservesSupplyAndRemainsOutsideCanonicalState(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEffectiveMoisture);
        var prepared=SuefNewGame.Prepare(config.World);
        var s=prepared.Surface;
        var eq=Assert.IsType<SuefLakeEquilibrium>(s.Equilibrium);
        var byBasin=eq.Basins.ToDictionary(b=>b.Basin);
        var chosen=s.Geometry.Geometry.Where(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain)&&
            byBasin[g.Previous.Basin].Balance.OutletRaw>0).GroupBy(g=>g.Previous.Basin)
            .Where(g=>g.Count()<=2).OrderByDescending(g=>byBasin[g.Key].Balance.SupplyRaw).Take(3)
            .Select(g=>g.First().Previous.Tile.FineStrategicCellId).ToArray();
        Assert.NotEmpty(chosen);
        if(seed==123456789UL)
        {
            var observed=new StrategicCellId(9655UL);
            var report= SuefLakeHydrologyAudit.Read(s,observed,includeExpansion:true);
            if(report is { } a)
            {
                var b=a.Equilibrium.Balance;
                var x=a.ConnectedExpansion;
                Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_OBSERVED_LAKE tile=9655 basin={a.Equilibrium.Basin.Value} supply={b.SupplyRaw} original_tiles={a.BasinLakeTiles} outlet={b.OutletRaw} expanded_area={x?.Result.Balance.AreaMicro} expanded_whole={x?.Tiles.Count(t=>t.WholeWater)}"));
            }
            else Console.WriteLine($"GA_WORLDGEN_OBSERVED_LAKE tile=9655 no_retained_balance terrain={s.TerrainAt(observed)}");
        }
        foreach(var tile in chosen)
        {
            var report=Assert.IsType<SuefLakeAuditReading>(SuefLakeHydrologyAudit.Read(s,tile,includeExpansion:true));
            var isolated=Assert.IsType<SuefLakeHydraulicReading>(report.HydraulicCandidate);
            var expanded=Assert.IsType<SuefConnectedLakeExpansion>(report.ConnectedExpansion);
            var old=report.Equilibrium.Balance;
            var b=expanded.Result.Balance;
            Assert.Equal(old.SupplyRaw,b.SupplyRaw);
            Assert.Equal(old.SupplyRaw,b.LossRaw+b.OutletRaw+b.UnresolvedRaw);
            Assert.Equal(b.OutletRaw,expanded.Result.Outlets.Sum(o=>o.FlowRaw));
            Assert.Equal(0L,b.UnresolvedRaw);
            Assert.InRange(b.LevelSumRaw,old.LevelSumRaw,isolated.Candidate.LevelSumRaw);
            Assert.True(b.AreaMicro>=old.AreaMicro);
            Assert.Equal(b.AreaMicro,expanded.Tiles.Sum(t=>t.AreaMicro));
            Assert.Equal(expanded.Tiles.Count,expanded.Tiles.Select(t=>t.Tile).Distinct().Count());
            Assert.All(expanded.Result.Outlets,o=>{Assert.InRange(o.FlowRaw,0L,o.CapacityRaw);Assert.True(o.CrestSumRaw<b.LevelSumRaw);});
            foreach(var wet in expanded.Tiles)
            {
                Assert.InRange(wet.AreaMicro,1L,1_000_000L);
                Assert.Equal(FoundationFineSurfaceKind.Land,s.Source.World.Tiles[checked((int)wet.Tile.Value-1)].SurfaceCandidate);
                if(wet.WholeWater)Assert.Equal(1_000_000L,wet.AreaMicro);
            }
            int additional=expanded.Tiles.Count(t=>t.WholeWater&&s.SurfaceAt(t.Tile)==FoundationFineSurfaceKind.Land);
            Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_CONNECTED_LAKE seed={seed} tile={tile.Value} basin={expanded.Basin.Value} original_tiles={report.BasinLakeTiles} supply={b.SupplyRaw} level={old.LevelSumRaw}/{b.LevelSumRaw}/{isolated.Candidate.LevelSumRaw} area={old.AreaMicro}/{b.AreaMicro} new_whole={additional} wet_tiles={expanded.Tiles.Count} outlets={expanded.Result.Outlets.Count(o=>o.FlowRaw>0)} loss={old.LossRaw}/{b.LossRaw} discharge={b.OutletRaw} other_contacts={expanded.OtherBasinContacts} unresolved={b.UnresolvedRaw}"));
        }
        SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,s);
    }
}
