using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefConnectedOceanTests
{
    [Theory]
    [InlineData(123456789UL)]
    [InlineData(20261013UL)]
    [InlineData(104729UL)]
    [InlineData(4294967291UL)]
    public void InlandBelowDatumWaterIsNotAnUnlimitedOceanSink(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefConnectedOcean);
        var old=SuefNewGame.Prepare(config.World with {GeographyComparison=SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEffectiveMoisture});
        var prepared=SuefNewGame.Prepare(config.World);
        var a=old.Surface;
        var b=prepared.Surface;
        var w=a.Source.World;var next=b.Source.World;var topology=w.PhysicalTopology;
        int I(ulong id)=>checked((int)id-1);
        Assert.False(w.UsesConnectedOcean);
        Assert.True(next.UsesConnectedOcean);
        Assert.Equal(w.SeaLevelRaw,next.SeaLevelRaw);
        Assert.Equal(w.Tiles.Select(t=>t.ElevationRaw),next.Tiles.Select(t=>t.ElevationRaw));
        Assert.Equal(w.Tiles.Select(t=>t.TemperatureRaw),next.Tiles.Select(t=>t.TemperatureRaw));
        Assert.Equal(w.Tiles.Select(t=>t.MoistureRaw),next.Tiles.Select(t=>t.MoistureRaw));
        Assert.Equal(a.Source.SharedRelief!.Boundaries.ToArray(),b.Source.SharedRelief!.Boundaries.ToArray());
        Assert.Equal(a.Source.SharedRelief!.VertexElevationRaw.ToArray(),b.Source.SharedRelief!.VertexElevationRaw.ToArray());
        var ocean=SuefOceanConnectivity.Read(topology,w.Tiles.Select(t=>t.ElevationRaw).ToArray(),w.SeaLevelRaw);
        Assert.NotEmpty(ocean.Components);
        var inland=ocean.Components.Skip(1).SelectMany(c=>c.Tiles).ToHashSet();
        foreach(var cell in topology.Cells)
        {
            var id=cell.Id;
            Assert.Equal(!ocean.OceanTiles.Contains(id),next.Tiles[I(id.Value)].SurfaceCandidate==FoundationFineSurfaceKind.Land);
            if(ocean.OceanTiles.Contains(id))
                Assert.Equal(a.TerrainAt(id),b.TerrainAt(id));
            if(inland.Contains(id))
            {
                Assert.True(w.Tiles[I(id.Value)].ElevationRaw<=w.SeaLevelRaw);
                Assert.True(b.SurfaceAt(id)==FoundationFineSurfaceKind.Land||b.IsProposedLake(id));
            }
        }
        foreach(var v in b.Loss.Flow.Vertices.Where(v=>v.IsCoastalTerminal))
        {
            var cells=topology.Vertices[I(v.Vertex.Value)].IncidentCellIds;
            Assert.Contains(cells,id=>ocean.OceanTiles.Contains(id));
            Assert.Contains(cells,id=>!ocean.OceanTiles.Contains(id));
        }
        Assert.Equal(b.Source.TotalLiquidRunoffRaw,b.Loss.Flow.TotalAppliedLossRaw+b.Loss.Flow.CoastalRunoffRaw);
        Assert.All(b.Equilibrium!.Basins,r=>Assert.Equal(r.Balance.SupplyRaw,r.Balance.LossRaw+r.Balance.OutletRaw));
        Assert.Equal(4_000_000L,b.GameplayRiverCutoffRaw);
        Assert.Equal(8_000_000L,b.GameplayTributaryCutoffRaw);
        Assert.Equal(16_000_000L,b.GameplayMouthCutoffRaw);
        SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,b);
        Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_CONNECTED_OCEAN seed={seed} water_components={ocean.Components.Count} main_ocean={ocean.OceanTiles.Count} isolated_water_tiles={inland.Count} largest_inland={ocean.Components.Skip(1).Select(c=>c.Tiles.Count).DefaultIfEmpty(0).Max()} retained_inland={inland.Count(b.IsProposedLake)} dry_inland={inland.Count(id=>b.SurfaceAt(id)==FoundationFineSurfaceKind.Land)} old_rivers={a.GameplayRivers.Count} new_rivers={b.GameplayRivers.Count} old_lakes={a.Geometry.Geometry.Count(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))} new_lakes={b.Geometry.Geometry.Count(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))}"));
        if(seed==123456789UL)
        {
            var observed=new StrategicCellId(9655UL);
            var component=ocean.Components.Single(c=>c.Tiles.Contains(observed));
            Assert.Contains(observed,inland);
            Assert.Null(SuefLakeHydrologyAudit.Read(a,observed));
            var corners=component.Tiles.SelectMany(id=>topology.Cells[I(id.Value)].IncidentVertexIds).ToHashSet();
            long previousReceipt=a.Loss.Flow.Vertices.Where(v=>v.IsCoastalTerminal&&corners.Contains(v.Vertex)).Sum(v=>v.RemainingRaw);
            var report=SuefLakeHydrologyAudit.Read(b,observed,includeExpansion:true);
            Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_OBSERVED_CONNECTED_OCEAN tile=9655 component_tiles={component.Tiles.Count} previous_ocean_receipt={previousReceipt} ground={next.Tiles[I(observed.Value)].ElevationRaw} datum={next.SeaLevelRaw} new_terrain={b.TerrainAt(observed)} retained={b.IsProposedLake(observed)} supply={report?.Equilibrium.Balance.SupplyRaw} loss={report?.Equilibrium.Balance.LossRaw} outlet={report?.Equilibrium.Balance.OutletRaw} expansion_area={report?.ConnectedExpansion?.Result.Balance.AreaMicro}"));
            // Exercise the actual opening and turn, including economic and
            // cartographic consumers of below-datum land. No alternate state.
            var game=config.Start();
            Assert.Equal(prepared.PhysicalIdentity,game.Geography.PhysicalIdentity);
            var normal=game.Player.Map(1_000_000L);
            var review=game.Player.ReviewGeography(1_000_000L,normal);
            Assert.True(review.UsesConnectedOcean);
            var row=review.Tiles.Single(t=>t.State.Tile.FineStrategicCellId==observed);
            Assert.Equal(b.TerrainAt(observed),row.State.Terrain);
            Assert.Equal(next.Tiles[I(observed.Value)].ElevationRaw-next.SeaLevelRaw,row.RelativeElevationRaw);
            if(b.IsProposedLake(observed))Assert.NotNull(row.RelativeWaterLevelRaw);
            game.Player.Advance();
            Assert.Equal(1UL,game.Player.Snapshot().Turn);
        }
    }
}
