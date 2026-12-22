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
        foreach(bool enabled in new[]{true,false})
        {
            var world=SuefPreparedFaultWorld.Prepare(donor,enabled);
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
    }
}
