using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// The holdout was declared in WORLDGEN-AUDIT-01 before the final
// physical and river-density calibration. Measure, do not tune.
public sealed class SuefFinalGeographyHoldoutTests
{
    public static IEnumerable<object[]> Seeds()=>SuefMultiSeedGeographyAuditTests.HoldoutSeeds.Select(s=>new object[]{s});

    [Theory]
    [MemberData(nameof(Seeds))]
    public void IndependentFinalGeography(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers);
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var prepared=SuefNewGame.Prepare(config.World);
        long elapsed=clock.ElapsedMilliseconds;
        var s=prepared.Surface;
        var w=s.Source.World;
        var topology=w.PhysicalTopology;
        var field=s.Source.SharedRelief!;
        int I(StrategicCellId id)=>checked((int)id.Value-1);

        // Compare selection on the same raw source, not another random world.
        var control=SuefRetentionIntegratedCandidate.Generate(s.Source,config.World.Retention,
            config.World.RetentionLossRaw,overflowAtSpill:true,gameplayRiverCutoffRaw:4_000_000L,
            gameplayMouthCutoffRaw:16_000_000L,gameplayTributaryCutoffRaw:8_000_000L,
            lakeReceivingMouths:true,lakeOceanConnectedCutoff:true,lakeEquilibrium:true,effectiveSoilMoisture:true);

        Assert.True(w.UsesConnectedOcean);
        Assert.Equal(8_000_000L,s.GameplayRiverCutoffRaw);
        Assert.Equal(16_000_000L,s.GameplayTributaryCutoffRaw);
        Assert.Equal(32_000_000L,s.GameplayMouthCutoffRaw);
        Assert.Equal(control.Geometry.Geometry.ToArray(),s.Geometry.Geometry.ToArray());
        Assert.Equal(control.Geometry.Lakes.ToArray(),s.Geometry.Lakes.ToArray());
        Assert.Equal(control.Equilibrium!.Basins.ToArray(),s.Equilibrium!.Basins.ToArray());
        Assert.Equal(control.Edges.ToArray(),s.Edges.ToArray());
        Assert.Equal(control.EffectiveSoilMoisture!.ToArray(),s.EffectiveSoilMoisture!.ToArray());
        Assert.Equal(control.ChangedTerrain.OrderBy(p=>p.Key.Value),s.ChangedTerrain.OrderBy(p=>p.Key.Value));
        Assert.Equal(s.Source.TotalLiquidRunoffRaw,s.Source.CoastalRunoffRaw);
        Assert.Equal(s.Source.TotalLiquidRunoffRaw,s.Loss.Flow.TotalAppliedLossRaw+s.Loss.Flow.CoastalRunoffRaw);
        Assert.All(s.Equilibrium!.Basins,r=>Assert.Equal(r.Balance.SupplyRaw,r.Balance.LossRaw+r.Balance.OutletRaw));
        Assert.True(s.GameplayRivers.Count<=control.GameplayRivers.Count);
        Assert.All(s.GameplayRivers,row=>{
            var id=row.Residual.Edge;
            var mouth=s.ReceivingMouths[id];
            long required=mouth.Lake&&s.LakeOceanConnection!.ConnectedInlets.Contains(mouth.TerminalEdge)?16_000_000L:32_000_000L;
            Assert.True(row.Residual.FlowRaw>=8_000_000L);
            Assert.True(mouth.TerminalFlowRaw>=required);
            Assert.True(mouth.BranchFlowRaw>=16_000_000L);
            Assert.True(control.HasGameplayRiver(id));
        });
        SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,s);

        var ocean=SuefOceanConnectivity.Read(topology,w.Tiles.Select(t=>t.ElevationRaw).ToArray(),w.SeaLevelRaw);
        var inland=ocean.Components.Skip(1).SelectMany(c=>c.Tiles).ToArray();
        foreach(var cell in topology.Cells)
            Assert.Equal(!ocean.OceanTiles.Contains(cell.Id),w.Tiles[I(cell.Id)].SurfaceCandidate==FoundationFineSurfaceKind.Land);
        foreach(var v in s.Loss.Flow.Vertices.Where(v=>v.IsCoastalTerminal))
        {
            var cells=topology.Vertices[checked((int)v.Vertex.Value-1)].IncidentCellIds;
            Assert.Contains(cells,id=>ocean.OceanTiles.Contains(id));
            Assert.Contains(cells,id=>!ocean.OceanTiles.Contains(id));
        }

        var land=topology.Cells.Where(c=>s.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land).Select(c=>c.Id).ToArray();
        var mountains=land.Where(id=>s.TerrainAt(id) is SuefTerrainKind.RockyMountain or SuefTerrainKind.FrozenMountain).ToHashSet();
        var frozen=land.Count(id=>w.Tiles[I(id)].TemperatureRaw<=SuefTerrainClassifier.FrozenLandTemperatureRaw);
        var geometry=prepared.PhysicalGeometry;
        int Band(StrategicCellId id)
        {
            double latitude=Math.Asin(Math.Clamp(geometry.Cells[I(id)].Center.Z,-1.0,1.0))*180.0/Math.PI;
            return Math.Clamp((int)Math.Floor((latitude+90.0)/30.0),0,5);
        }
        var latLand=new int[6];var latMountains=new int[6];
        foreach(var id in land)latLand[Band(id)]++;
        foreach(var id in mountains)latMountains[Band(id)]++;
        Assert.Equal(land.Length,latLand.Sum());
        Assert.Equal(mountains.Count,latMountains.Sum());
        long Q(IEnumerable<long> values,double p)
        {
            var sorted=values.Order().ToArray();
            return sorted.Length==0?-1L:sorted[(int)Math.Floor((sorted.Length-1)*p)];
        }
        var crossings=field.Boundaries.Where(e=>s.SurfaceAt(e.First)==FoundationFineSurfaceKind.Land&&
            s.SurfaceAt(e.Second)==FoundationFineSurfaceKind.Land).Select(e=>e.MinimumSampledVariationRaw).ToArray();
        var terminals=s.Loss.Flow.Vertices.Where(v=>v.IsCoastalTerminal).Select(v=>v.Vertex).ToHashSet();
        int OceanMouths(SuefRetentionIntegratedCandidate x)=>x.GameplayRivers.Count(r=>terminals.Contains(r.Residual.To));
        int LakeMouths(SuefRetentionIntegratedCandidate x)=>x.GameplayRivers.Count(r=>x.LakeCourseBoundaries!.Inlets.Contains(r.Residual.Edge));
        int Branches(SuefRetentionIntegratedCandidate x)=>x.GameplayRivers.GroupBy(r=>r.Residual.To).Sum(g=>Math.Max(0,g.Count()-1));
        var lakes=s.Geometry.Geometry.Count(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain));
        var singleLakes=s.Geometry.Lakes.Count(l=>l.TileCount==1);
        var lakeBasins=s.Geometry.Geometry.Where(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))
            .GroupBy(g=>g.Previous.Basin).ToDictionary(g=>g.Key,g=>g.Count());
        var smallHighSupply=s.Equilibrium!.Basins.Where(b=>lakeBasins.GetValueOrDefault(b.Basin)==1&&b.Balance.SupplyRaw>=32_000_000L).ToArray();
        var moisture=s.EffectiveSoilMoisture!;
        // Metrics are descriptive, not aesthetic acceptance gates. A dry
        // seed may legitimately produce no materialized river at all.
        Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_FINAL_HOLDOUT seed={seed} land={land.Length} mountains={mountains.Count} frozen={frozen} lat_land={string.Join(",",latLand)} lat_mountains={string.Join(",",latMountains)} relief90={Q(land.Select(id=>field.Tiles[I(id)].ReliefRaw),0.9)} crossing90={Q(crossings,0.9)} ocean_tiles={ocean.OceanTiles.Count} isolated_tiles={inland.Length} retained_inland={inland.Count(s.IsProposedLake)} lakes={s.Geometry.Lakes.Count} lake_tiles={lakes} single_lakes={singleLakes} small_high_supply_basins={smallHighSupply.Length} small_high_supply_overflow={smallHighSupply.Count(b=>b.Balance.OutletRaw>0)} reaches={control.GameplayRivers.Count}/{s.GameplayRivers.Count} ocean_mouths={OceanMouths(control)}/{OceanMouths(s)} lake_mouths={LakeMouths(control)}/{LakeMouths(s)} junction_branches={Branches(control)}/{Branches(s)} runoff={s.Source.TotalLiquidRunoffRaw} loss={s.Loss.Flow.TotalAppliedLossRaw} wetter_land={land.Count(id=>moisture[I(id)]>w.Tiles[I(id)].MoistureRaw)} prepare_ms={elapsed}"));
    }
}
