using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefFaultTileInspectionTests
{
    private readonly ITestOutputHelper _output;
    public SuefFaultTileInspectionTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void ReadReportedSeedAndTileFromPreparedFaultWorld()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var id=new StrategicCellId(1038UL);
        var on=SuefPreparedFaultWorld.Prepare(donor,true);
        var off=SuefPreparedFaultWorld.Prepare(donor,false);
        foreach(var world in new[]{on,off})
        {
            bool enabled=world.FaultsEnabled;
            var reading=SuefFaultTileInspection.Read(world,id);
            Assert.Equal(id,reading.Tile.Cell);
            Assert.Equal(world.Relief.Center(id)-world.Geography.SeaLevelRaw,reading.Tile.CenterRaw);
            Assert.Equal(world.Topology.Cells[1037].IncidentEdgeIds.Count,reading.Banks.Count);
            if(reading.Tile.Ocean)Assert.Equal(0L,reading.Tile.WaterLevelSumRaw);
            if(reading.Balance is { } b)
            {
                Assert.Equal(b.SupplyRaw,b.LossRaw+b.OutletRaw);
                Assert.Equal(b.LevelSumRaw-2L*world.Geography.SeaLevelRaw,reading.Tile.WaterLevelSumRaw);
            }
            foreach(var edge in reading.Banks)
            {
                Assert.Equal(5,edge.OwnRaw.Count);Assert.Equal(5,edge.AcrossRaw.Count);
                Assert.Equal(world.Relief.Bank(edge.Edge,id).At(2)-world.Geography.SeaLevelRaw,edge.OwnRaw[2]);
                Assert.Equal(world.Relief.Bank(edge.Edge,edge.Neighbor.Cell).At(2)-world.Geography.SeaLevelRaw,edge.AcrossRaw[2]);
                if(!enabled)Assert.Equal(edge.OwnRaw.ToArray(),edge.AcrossRaw.ToArray());
            }
            _output.WriteLine($"GA_FAULT_TILE_INSPECT faults={enabled} "+SuefFaultTileInspection.Format(reading).Replace("\n"," | "));
        }
        AuditSplitShorelines(on,off);
        // Actual user-selected tile and retained basin from the F10
        // capture. Reuse the two worlds, without another generation.
        var lakeId=new StrategicCellId(16011UL);
        var lake=SuefFaultTileInspection.Read(on,lakeId);
        Assert.False(lake.Tile.Ocean);
        Assert.Equal(9165,lake.Tile.Basin);
        Assert.NotNull(lake.Balance);
        var balance=lake.Balance!.Value;
        Assert.Equal(balance.SupplyRaw,balance.LossRaw+balance.OutletRaw);
        Assert.Equal(lake.SpillLevelSumRaw,lake.Tile.WaterLevelSumRaw);
        var walls=lake.Banks.Where(b=>on.Relief.IsSplit(b.Edge)).ToArray();
        Assert.Equal(3,walls.Length);
        Assert.All(walls,b=>{
            Assert.All(b.OwnRaw,h=>Assert.True(2L*h<lake.Tile.WaterLevelSumRaw!.Value));
            Assert.All(b.AcrossRaw,h=>Assert.True(2L*h>lake.Tile.WaterLevelSumRaw!.Value));
        });
        var route=lake.OutletRoute!;
        Assert.NotEmpty(route.Reaches);
        Assert.Equal(balance.OutletRaw,route.Reaches[0].FlowRaw);
        Assert.True(route.CoastalTerminal);
        for(int i=0;i<route.Reaches.Count;i++)
        {
            var row=route.Reaches[i];
            Assert.True(row.FromEscapeSumRaw>=row.ToEscapeSumRaw);
            if(i>0)Assert.Equal(route.Reaches[i-1].To,row.From);
            Assert.Equal(row.VisibleRole.HasValue,on.Rivers.Rivers.Any(r=>r.Flow.Link==row.Link));
        }
        _output.WriteLine("GA_FAULT_TILE_INSPECT SELECTED_ON "+SuefFaultTileInspection.Format(lake).Replace("\n"," | "));
        _output.WriteLine("GA_FAULT_TILE_INSPECT SELECTED_OFF "+SuefFaultTileInspection.Format(SuefFaultTileInspection.Read(off,lakeId)).Replace("\n"," | "));
    }

    // Audit the reported planet, without selecting cases by their visual
    // appearance or assuming all blue tiles are inland lakes. A wet tile
    // may not actually touch its nominal boundary after mesh clipping.
    private void AuditSplitShorelines(SuefPreparedFaultWorld on,SuefPreparedFaultWorld off)
    {
        var lakes=on.Retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain))
            .ToDictionary(r=>r.Cell,r=>r.Basin);
        var oldLakes=off.Retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain))
            .ToDictionary(r=>r.Cell,r=>r.Basin);
        var balances=on.Retention.Balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance);
        var oldBalances=off.Retention.Balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance);
        var basins=on.Geography.Basins.Basins.ToDictionary(b=>b.Id);
        var graph=on.Geography.Graph;
        var corners=graph.CornerNodes!;
        string Kind(SuefPreparedFaultWorld w,IReadOnlyDictionary<StrategicCellId,int> retained,StrategicCellId c)
            =>w.Geography.Ocean.Contains(c)?"ocean":retained.ContainsKey(c)?"lake":"land";
        long? Stage(SuefPreparedFaultWorld w,IReadOnlyDictionary<StrategicCellId,int> retained,
            IReadOnlyDictionary<int,SuefLakeBalance> levels,StrategicCellId c)
            =>w.Geography.Ocean.Contains(c)?checked(2L*w.Geography.SeaLevelRaw):
                retained.TryGetValue(c,out int b)?levels[b].LevelSumRaw:null;
        int split=0,wetDry=0,bothWet=0,bothDry=0,upper=0,lower=0,mixed=0,equal=0,noContact=0;
        int upperLake=0,upperOcean=0,upperLakeChanged=0,lowerEscape=0,reported=0;
        foreach(var id in on.Relief.SplitEdges)
        {
            split++;
            var edge=on.Topology.Edges[checked((int)id.Value-1)];
            var a=edge.IncidentCellIds[0];var b=edge.IncidentCellIds[1];
            var sa=Stage(on,lakes,balances,a);var sb=Stage(on,lakes,balances,b);
            if(sa.HasValue&&sb.HasValue){bothWet++;continue;}
            if(!sa.HasValue&&!sb.HasValue){bothDry++;continue;}
            wetDry++;
            var wet=sa.HasValue?a:b;var dry=sa.HasValue?b:a;long stage=(sa??sb)!.Value;
            var p=on.Relief.Bank(id,wet);var q=on.Relief.Bank(id,dry);
            int[] touching=Enumerable.Range(0,5).Where(i=>checked(2L*p.At(i))<stage).ToArray();
            if(touching.Length==0){noContact++;continue;}
            bool high=touching.Any(i=>p.At(i)>q.At(i));
            bool low=touching.Any(i=>p.At(i)<q.At(i));
            if(high&&low)mixed++;
            else if(high)upper++;
            else if(low)lower++;
            else equal++;
            if(!high)continue;
            string kind=Kind(on,lakes,wet);
            string before=Kind(off,oldLakes,wet);
            long? previousStage=Stage(off,oldLakes,oldBalances,wet);
            bool changed=before!=kind||previousStage!=stage||
                on.Relief.Center(wet)!=off.Relief.Center(wet);
            string escape="not-applicable",spill="none",balanceText="none";
            if(lakes.TryGetValue(wet,out int basin))
            {
                upperLake++;
                if(changed)upperLakeChanged++;
                var balance=balances[basin];var contract=basins[basin];
                Assert.Equal(balance.SupplyRaw,balance.LossRaw+balance.OutletRaw);
                Assert.True(balance.LevelSumRaw<=contract.LevelSumRaw);
                // Only compare actual corner nodes wetted by this plane.
                // A lower escape is a diagnostic flag, not a proof of
                // leakage: the whole-tile fan is a retention proxy.
                var heads=edge.IncidentVertexIds.Select((v,i)=>(v,Sample:i*4))
                    .Where(row=>touching.Contains(row.Sample)&&corners.ContainsKey((row.v,wet)))
                    .Select(row=>on.Geography.Drainage.EscapeLevels[corners[(row.v,wet)]]).ToArray();
                if(heads.Any(h=>h<stage))lowerEscape++;
                escape=heads.Length==0?"no-wetted-endpoint":string.Join(",",heads.Select(h=>h-2L*on.Geography.SeaLevelRaw));
                spill=(contract.LevelSumRaw-2L*on.Geography.SeaLevelRaw).ToString();
                balanceText=$"{balance.SupplyRaw}/{balance.LossRaw}/{balance.OutletRaw}";
            }
            else upperOcean++;
            if(reported++<24)
                _output.WriteLine($"GA_FAULT_TILE_INSPECT SHORE edge={id.Value} wet_tile={wet.Value} dry_tile={dry.Value} kind={kind} prior={before} changed={changed} mixed={low} wet_samples={string.Join(",",touching)} stage2={stage-2L*on.Geography.SeaLevelRaw} own={string.Join(",",Enumerable.Range(0,5).Select(i=>p.At(i)-on.Geography.SeaLevelRaw))} across={string.Join(",",Enumerable.Range(0,5).Select(i=>q.At(i)-on.Geography.SeaLevelRaw))} spill2={spill} corner_escape2={escape} supply_loss_outlet={balanceText}");
        }
        Assert.Equal(on.Relief.SplitEdgeCount,split);
        Assert.Equal(split,wetDry+bothWet+bothDry);
        Assert.Equal(wetDry,upper+lower+mixed+equal+noContact);
        Assert.Equal(upper+mixed,upperLake+upperOcean);
        _output.WriteLine($"GA_FAULT_TILE_INSPECT SHORE_SUMMARY seed=104729 model=CurrentParent split={split} wet_dry={wetDry} both_wet={bothWet} both_dry={bothDry} upper_contact={upper} lower_contact={lower} mixed_contact={mixed} equal_contact={equal} no_contact={noContact} upper_lake_including_mixed={upperLake} upper_ocean_including_mixed={upperOcean} upper_lake_changed={upperLakeChanged} lower_corner_escape_flags={lowerEscape}");
    }
}
