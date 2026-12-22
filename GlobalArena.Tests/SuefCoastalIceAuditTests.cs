using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

// Observational audit of the actual reported planet, not a new ice law.
// No expectation that one group must be colder or that any pair must flip.
public sealed class SuefCoastalIceAuditTests
{
    private readonly ITestOutputHelper _output;
    public SuefCoastalIceAuditTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void ReadOceanIceWithAndWithoutExposedBanks()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var geography=world.Geography;
        long sea=geography.SeaLevelRaw;
        long threshold=FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw;
        var ocean=geography.Ocean;
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        double Latitude(StrategicCellId id)
        {
            var p=world.Geometry.Cells[I(id)].Center;
            return Math.Clamp(p.Z/Math.Sqrt(p.X*p.X+p.Y*p.Y+p.Z*p.Z),-1d,1d);
        }
        long At(StrategicCellId id,long height,long moisture)
            =>ExperimentalIceTemperatureComposer.ComputeRaw(Latitude(id),height,moisture,true,sea);
        bool Frozen(long t)=>t<=threshold;
        bool Exposed(StrategicCellId id)=>world.Topology.Cells[I(id)].IncidentEdgeIds.Any(e=>{
            var bank=world.Relief.Bank(e,id);
            return Enumerable.Range(0,5).Any(j=>bank.At(j)>sea);
        });
        var rows=ocean.OrderBy(id=>id.Value).Select(id=>{
            var t=geography.Tiles[I(id)];
            long recomputed=At(id,t.ElevationRaw,t.MoistureRaw);
            Assert.Equal(t.TemperatureRaw,recomputed);
            Assert.True(t.ElevationRaw<=sea);
            Assert.Equal(Frozen(recomputed),t.Surface==FoundationFineSurfaceKind.FirmSeaIce);
            Assert.Equal(Frozen(recomputed),world.Soil[I(id)].Terrain==SuefTerrainKind.FrozenWater);
            return (Id:id,Exposed:Exposed(id),Frozen:Frozen(recomputed),Height:t.ElevationRaw,
                Moisture:t.MoistureRaw,Temperature:recomputed,Latitude:Latitude(id),
                AtSea:At(id,sea,t.MoistureRaw));
        }).ToArray();
        Assert.NotEmpty(rows);
        _output.WriteLine($"GA_FAULT_TILE_INSPECT ICE_DATUM seed=104729 sea_raw={sea} threshold={threshold} ocean={rows.Length}");
        void Report(string label)
        {
            var source=label=="all"?rows:rows.Where(r=>Math.Abs(r.Latitude)>=0.5d).ToArray();
            foreach(var g in source.GroupBy(r=>r.Exposed).OrderBy(g=>g.Key))
            {
                _output.WriteLine(FormattableString.Invariant(
                    $"GA_FAULT_TILE_INSPECT ICE_GROUP scope={label} exposed={g.Key} n={g.Count()} frozen={g.Count(r=>r.Frozen)} mean_abs_sin_lat={g.Average(r=>Math.Abs(r.Latitude)):F5} mean_center_rel_sea={g.Average(r=>(double)r.Height-sea):F1} mean_moisture={g.Average(r=>(double)r.Moisture):F1} mean_temp={g.Average(r=>(double)r.Temperature):F1} at_sea_frozen={g.Count(r=>Frozen(r.AtSea))} depth_only_cools={g.Count(r=>r.Temperature<r.AtSea)} depth_only_warms={g.Count(r=>r.Temperature>r.AtSea)}"));
            }
        }
        Report("all");Report("abs_sin_lat_ge_half");
        foreach(var g in rows.GroupBy(r=>Math.Min(8,(int)(Math.Asin(Math.Abs(r.Latitude))*180d/Math.PI/10d))).OrderBy(g=>g.Key))
        {
            var e=g.Where(r=>r.Exposed).ToArray();var d=g.Where(r=>!r.Exposed).ToArray();
            _output.WriteLine($"GA_FAULT_TILE_INSPECT ICE_LAT band={g.Key*10}-{(g.Key+1)*10} exposed={e.Length} exposed_frozen={e.Count(r=>r.Frozen)} submerged={d.Length} submerged_frozen={d.Count(r=>r.Frozen)}");
        }
        var byId=rows.ToDictionary(r=>r.Id);
        int pairs=0,exposedOnly=0,submergedOnly=0,depthAloneFreeze=0,depthAloneThaw=0,
            moistureAloneFreeze=0,moistureAloneThaw=0,reported=0;
        foreach(var edge in world.Topology.Edges)
        {
            if(!byId.TryGetValue(edge.IncidentCellIds[0],out var a)||
                !byId.TryGetValue(edge.IncidentCellIds[1],out var b)||a.Exposed==b.Exposed)continue;
            var e=a.Exposed?a:b;var d=a.Exposed?b:a;
            pairs++;
            if(e.Frozen&&!d.Frozen)exposedOnly++;
            if(!e.Frozen&&d.Frozen)submergedOnly++;
            // Substitute ONE input while retaining the exposed tile's
            // own latitude and other inputs. This is not a new climate.
            long withDepth=At(e.Id,d.Height,e.Moisture);
            long withMoisture=At(e.Id,e.Height,d.Moisture);
            if(!e.Frozen&&Frozen(withDepth))depthAloneFreeze++;
            if(e.Frozen&&!Frozen(withDepth))depthAloneThaw++;
            if(!e.Frozen&&Frozen(withMoisture))moistureAloneFreeze++;
            if(e.Frozen&&!Frozen(withMoisture))moistureAloneThaw++;
            if(e.Frozen!=d.Frozen&&reported++<12)
                _output.WriteLine($"GA_FAULT_TILE_INSPECT ICE_PAIR exposed={e.Id.Value} submerged={d.Id.Value} exposed_frozen={e.Frozen} T={e.Temperature}/{d.Temperature} center_rel={e.Height-sea}/{d.Height-sea} moisture={e.Moisture}/{d.Moisture} exposed_with_neighbor_depth={withDepth} exposed_with_neighbor_moisture={withMoisture}");
        }
        Assert.Equal(ocean.Count,rows.Length);
        _output.WriteLine($"GA_FAULT_TILE_INSPECT ICE_PAIR_SUMMARY adjacent_pairs={pairs} exposed_only_frozen={exposedOnly} submerged_only_frozen={submergedOnly} exposed_freeze_on_depth_swap={depthAloneFreeze} exposed_thaw_on_depth_swap={depthAloneThaw} exposed_freeze_on_moisture_swap={moistureAloneFreeze} exposed_thaw_on_moisture_swap={moistureAloneThaw}");
    }
}
