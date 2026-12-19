using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLakeHydrologyAuditTests
{
    [Fact]
    public void ReviewReportsActualBasinBalanceAndDoesNotChangePlayerAuthority()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(123456789UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefMatured);
        var game=config.Start();
        var s=game.Geography.Surface;
        var before=game.Player.CaptureContinuation();
        var normal=game.Player.Map(1_000_000L);
        var review=game.Player.ReviewGeography(1_000_000L,normal);
        var lakeTiles=s.Geometry.Geometry.Where(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain)).ToArray();
        Assert.NotEmpty(lakeTiles);
        var selected=lakeTiles[0].Previous.Tile;
        Assert.Throws<ArgumentException>(()=>game.Player.ReviewLakeHydrology(normal,selected));
        var reports=lakeTiles.GroupBy(g=>g.Previous.Basin).Select(g=>
            Assert.IsType<SuefLakeAuditReading>(game.Player.ReviewLakeHydrology(review,g.First().Previous.Tile))).ToArray();
        var raw=s.Edges.ToDictionary(e=>e.Residual.Edge);
        var vertices=s.Loss.Flow.Vertices.ToDictionary(v=>v.Vertex);
        foreach(var a in reports)
        {
            var b=a.Equilibrium.Balance;
            Assert.Equal(b.SupplyRaw,a.LocalSupplyRaw+a.ImportedSupplyRaw);
            Assert.Equal(b.SupplyRaw,b.LossRaw+b.OutletRaw);
            Assert.Equal(b.LossRaw,a.LossOnMappedLakeRaw+a.LossOutsideMappedLakeRaw);
            Assert.True(a.LossOutsideMappedLakeRaw>=0);
            Assert.Equal(a.ImportedSupplyRaw,a.BasinImports.Sum(r=>r.Residual.FlowRaw));
            Assert.NotEmpty(a.OutletPath);
            Assert.Equal(a.Equilibrium.OutletEdge,a.OutletPath[0].Reading.Residual.Edge);
            Assert.Equal(b.OutletRaw,a.OutletPath[0].Reading.Residual.FlowRaw);
            Assert.Equal(a.CoastalTerminal,a.OutletPath[^1].Reading.Residual.To);
            Assert.True(vertices[a.CoastalTerminal].IsCoastalTerminal);
            Assert.Equal(vertices[a.CoastalTerminal].RemainingRaw,a.CoastalReceiptRaw);
            foreach(var reach in a.OutletPath)
            {
                var id=reach.Reading.Residual.Edge;
                Assert.Equal(raw[id],reach.Reading);
                Assert.Equal(s.HasGameplayRiver(id),reach.Materialized);
                var mouth=s.ReceivingMouths[id];
                Assert.Equal(mouth.TerminalFlowRaw,reach.ReceivingMouthRaw);
                Assert.Equal(mouth.BranchFlowRaw,reach.BranchMouthRaw);
            }
        }
        // Identify objective candidates matching the reported two-tile
        // scenario. No screenshot-to-ID inference or assumed direction.
        foreach(var a in reports.Where(a=>a.ComponentTiles<=2)
            .OrderByDescending(a=>a.Equilibrium.Balance.SupplyRaw).Take(12))
        {
            var b=a.Equilibrium.Balance;
            // A fully materialized dry outlet path is a valid witness.
            // Never read Value from the default (invalid) edge identity.
            SuefLakeAuditReach? gap=a.OutletPath.Where(r=>r.Reading.IsRiver&&!r.Materialized)
                .Select(r=>(SuefLakeAuditReach?)r).FirstOrDefault();
            string gapDetails=gap is { } g?
                FormattableString.Invariant($"first_gap={g.Reading.Residual.Edge.Value} gap_flow={g.Reading.Residual.FlowRaw} gap_mouth={g.ReceivingMouthRaw}/{g.RequiredMouthRaw} gap_branch={g.BranchMouthRaw}"):
                "first_gap=none gap_flow=na gap_mouth=na gap_branch=na";
            Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_HYDRO_AUDIT seed=123456789 tile={a.SelectedTile.Value} component_tiles={a.ComponentTiles} component_basins={a.ComponentBasins} basin={a.Equilibrium.Basin.Value} basin_tiles={a.BasinLakeTiles} supply={b.SupplyRaw} local={a.LocalSupplyRaw} imported={a.ImportedSupplyRaw} loss={b.LossRaw} partial_loss={a.LossOutsideMappedLakeRaw} outlet={b.OutletRaw} area_micro={b.AreaMicro} depth={a.MeanDepthRaw:F1} level={b.LevelSumRaw}/{a.Equilibrium.SpillLevelSumRaw} coast_connected={a.CanonicalOceanConnection} outlet_edge={a.Equilibrium.OutletEdge.Value} outlet_visible={a.OutletPath[0].Materialized} {gapDetails} coast_receipt={a.CoastalReceiptRaw}"));
        }
        var largest=reports.Where(r=>r.HydraulicCandidate.HasValue)
            .OrderByDescending(r=>r.Equilibrium.Balance.SupplyRaw).First();
        var expansionTile=lakeTiles.First(g=>g.Previous.Tile.FineStrategicCellId==largest.SelectedTile).Previous.Tile;
        Assert.Throws<ArgumentException>(()=>game.Player.ReviewLakeHydrology(normal,expansionTile,includeExpansion:true));
        var expansionReport=Assert.IsType<SuefLakeAuditReading>(game.Player.ReviewLakeHydrology(review,expansionTile,includeExpansion:true));
        Assert.NotNull(expansionReport.ConnectedExpansion);
        Assert.Null(largest.ConnectedExpansion);
        var after=game.Player.CaptureContinuation();
        Assert.Equal(before.OpeningHash,after.OpeningHash);
        Assert.Equal(normal.Tiles.Select(t=>t.State.Tile),game.Player.Map(1_000_000L).Tiles.Select(t=>t.State.Tile));
        Assert.Equal(game.Geography.PhysicalIdentity,SuefPhysicalGeographySignature.Compute(s));
    }
}
