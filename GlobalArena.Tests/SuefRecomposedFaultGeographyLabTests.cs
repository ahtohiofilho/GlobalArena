using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedFaultGeographyLabTests
{
    [Theory]
    [InlineData(104729UL,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(271828UL,SuefPlanetMorphologyLab.Model.ArcBelts)]
    [InlineData(987654321UL,SuefPlanetMorphologyLab.Model.IslandChains)]
    [InlineData(20261013UL,SuefPlanetMorphologyLab.Model.BalancedMultiscale)]
    [InlineData(20261014UL,SuefPlanetMorphologyLab.Model.RiftedMultiscale)]
    [InlineData(314159265UL,SuefPlanetMorphologyLab.Model.EllipticalMultiscale)]
    public void RecomposeClimateAndCoastBeforeRoutingWithoutForcingWaterfalls(ulong seed,SuefPlanetMorphologyLab.Model model)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var prepared=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},model);
        var surface=prepared.Surface;var source=surface.Source;var world=source.World;var topology=world.PhysicalTopology;
        var field=source.SharedRelief!;var geometry=prepared.PhysicalGeometry;long sea=world.SeaLevelRaw;
        var plain=SuefFaultBankRelief.FromProjection(topology,field,
            SuefRegionalFaultLab.Project(topology,geometry,field,seed,false));
        var faulted=SuefFaultBankRelief.FromProjection(topology,field,
            SuefRegionalFaultLab.Project(topology,geometry,field,seed,true));
        long loss=surface.Loss.CoefficientRaw;
        var control=SuefRecomposedFaultGeographyLab.Read(source,geometry,plain,loss,false);
        var ordinarySampled=SuefRecomposedFaultGeographyLab.Read(source,geometry,plain,loss,true);
        var shifted=SuefRecomposedFaultGeographyLab.Read(source,geometry,faulted,loss,true);
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        for(int i=0;i<world.Tiles.Count;i++)
        {
            var old=world.Tiles[i];var t=control.Tiles[i];
            Assert.Equal(old.ElevationRaw,t.ElevationRaw);
            Assert.Equal(old.TemperatureRaw,t.TemperatureRaw);
            Assert.Equal(old.MoistureRaw,t.MoistureRaw);
            Assert.Equal(old.SurfaceCandidate,t.Surface);
            Assert.Equal(source.TileLiquidRunoffRaw[i],t.LiquidRunoffRaw);
        }
        Assert.Equal(source.TotalLiquidRunoffRaw,control.Balance.InputRaw);
        foreach(var n in control.Graph.Nodes)
        {
            Assert.Equal(source.VertexLocalRunoffRaw[checked((int)n.Vertex.Value-1)],control.Graph.Sources[n.Index]);
            Assert.Equal(source.SpillLevelsSumRaw[n.Vertex],control.Drainage.EscapeLevels[n.Index]);
        }
        foreach(var r in new[]{control,ordinarySampled,shifted})
        {
            Assert.Equal(r.Tiles.Sum(t=>t.LiquidRunoffRaw),r.Balance.InputRaw);
            Assert.Equal(r.Balance.InputRaw,r.Balance.CoastalRaw+r.Balance.LossRaw);
            Assert.Equal(r.Graph.Nodes.Count,r.Drainage.ReachedNodes);
            Assert.Equal(r.Ocean.Count,r.Tiles.Count(t=>t.Surface!=FoundationFineSurfaceKind.Land));
            Assert.All(r.Tiles,t=>{
                Assert.Equal(r.Ocean.Contains(t.Cell),t.Surface!=FoundationFineSurfaceKind.Land);
                if(r.Ocean.Contains(t.Cell)){Assert.True(t.ElevationRaw<=sea);Assert.Equal(0L,t.LiquidRunoffRaw);}
                Assert.Equal(world.Tiles[I(t.Cell)].MoistureRaw,t.MoistureRaw);
            });
            Assert.All(r.WholeTiles.Values.SelectMany(t=>t),id=>Assert.False(r.Ocean.Contains(id)));
        }
        var split=faulted.SplitEdges.ToHashSet();
        var gate=SuefTierDropMaterializationAudit.Read(shifted.Graph,shifted.Balance,surface.GameplayRiverCutoffRaw!.Value,split);
        var earlier=SuefTierDropMaterializationAudit.Read(shifted.Graph,shifted.Balance,4_000_000,split);
        int Diff(IReadOnlySet<StrategicCellId> a,IReadOnlySet<StrategicCellId> b)=>a.Except(b).Count()+b.Except(a).Count();
        int coast=0,resolvedCoast=0,land=0;
        foreach(var e in split.Select(id=>topology.Edges[checked((int)id.Value-1)]))
        {
            var a=e.IncidentCellIds[0];var b=e.IncidentCellIds[1];
            var sa=shifted.Tiles[I(a)].Surface;var sb=shifted.Tiles[I(b)].Surface;
            if(sa==FoundationFineSurfaceKind.Land&&sb==FoundationFineSurfaceKind.Land)land++;
            else if((sa==FoundationFineSurfaceKind.Land&&sb==FoundationFineSurfaceKind.OpenWater)||
                (sb==FoundationFineSurfaceKind.Land&&sa==FoundationFineSurfaceKind.OpenWater))
            {
                coast++;var dry=sa==FoundationFineSurfaceKind.Land?a:b;var wet=dry==a?b:a;
                Assert.True(shifted.Ocean.Contains(wet));
                if(SuefFaultQuadraticResistance.Coast(faulted.Bank(e.Id,dry),faulted.Bank(e.Id,wet),
                    faulted.Center(dry),sea,100_000).HasValue)resolvedCoast++;
            }
        }
        Console.WriteLine(FormattableString.Invariant(
            $"GA_FAULT_RECOMPOSE seed={seed} model={model} ocean_control={control.Ocean.Count} ocean_sampled_plain={ordinarySampled.Ocean.Count} ocean_sampled_fault={shifted.Ocean.Count} sampling_mask_delta={Diff(control.Ocean,ordinarySampled.Ocean)} fault_mask_delta={Diff(ordinarySampled.Ocean,shifted.Ocean)} temperature_changed={shifted.Tiles.Count(t=>t.TemperatureRaw!=ordinarySampled.Tiles[I(t.Cell)].TemperatureRaw)} surface_changed={shifted.Tiles.Count(t=>t.Surface!=ordinarySampled.Tiles[I(t.Cell)].Surface)} runoff_changed={shifted.Tiles.Count(t=>t.LiquidRunoffRaw!=ordinarySampled.Tiles[I(t.Cell)].LiquidRunoffRaw)} runoff_plain={ordinarySampled.Balance.InputRaw} runoff_fault={shifted.Balance.InputRaw} loss_plain={ordinarySampled.Balance.LossRaw} loss_fault={shifted.Balance.LossRaw} split_land={land} split_open_coast={coast} resolved_coast={resolvedCoast} potential_drops={gate.Drops.Count} max_drop={gate.MaximumDropRaw} local_eligible={gate.LocalEligible} earlier_eligible={earlier.LocalEligible}"));
        SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,surface);
    }
}
