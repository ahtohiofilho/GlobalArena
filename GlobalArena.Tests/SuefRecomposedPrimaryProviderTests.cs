using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedPrimaryProviderTests
{
    [Fact]
    public void PreparedProductionUsesFinalLandMaskAndSeedStableMinerals()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var rules=config.Rules;
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var primary=consumers.CreatePrimaryProduction();
        var minerals=primary.Minerals!;
        Assert.NotNull(minerals);
        var nativeMinerals=new SuefMineralProduction(donor,rules.MineralYieldMicro!.Value);
        var native=new SuefPrimaryProduction(donor,rules.Production,primary.Crops,primary.Wood,primary.Stone,nativeMinerals);
        Assert.NotEqual(nativeMinerals.Digest,minerals.Digest);
        Assert.Throws<ArgumentException>(()=>SuefPrimaryProduction.FromPreparedFault(consumers,nativeMinerals));
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var opening=SuefNewGame.ComposeFaultGenesis(consumers,founders,config.Roster,rules.Nutrition);
        primary.Require(opening,rules.Settlement.Demand);
        Assert.Throws<InvalidOperationException>(()=>native.Require(opening,rules.Settlement.Demand));
        var nativeOpening=WorldState.CreateSuefBound(donor,config.Roster,
            SuefNewGame.PlaceFounders(donor,native,config.Roster,true,rules.FounderMinimumCropOutputMicro),rules.Nutrition);
        native.Require(nativeOpening,rules.Settlement.Demand);
        Assert.Throws<InvalidOperationException>(()=>primary.Require(nativeOpening,rules.Settlement.Demand));
        int changedAccess=0,landDeposits=0,waterDeposits=0,water=0;
        foreach(var cell in world.Topology.Cells)
        {
            int i=checked((int)cell.Id.Value-1);
            var node=new PhysicalTacticalTileId(world.Topology.Parameters,cell.Id);
            bool land=world.SurfaceAt(cell.Id)==FoundationFineSurfaceKind.Land;
            bool donorLand=donor.Surface.SurfaceAt(cell.Id)==FoundationFineSurfaceKind.Land;
            if(!land)water++;
            var row=consumers.Production[i];
            int column=0;
            foreach(var crop in CropCatalog.All)
            {
                ulong quote=primary.Quote(node,PhysicalWorkerOccupation.Agriculture,primary.Crops[crop.Id]).WholeTurnOutput;
                Assert.Equal(row.Crops[column++],quote);
                if(!land)Assert.Equal(0UL,quote);
            }
            Assert.Equal(row.Wood,primary.Quote(node,PhysicalWorkerOccupation.Forestry,primary.Wood).WholeTurnOutput);
            Assert.Equal(row.Stone,primary.Quote(node,PhysicalWorkerOccupation.Mining,primary.Stone).WholeTurnOutput);
            if(!land){Assert.Equal(0UL,row.Wood);Assert.Equal(0UL,row.Stone);}
            foreach(var p in FoundationPlanetaryMineralField.Profiles)
            {
                var geological=minerals.Geological(node,p.Id);
                Assert.Equal(nativeMinerals.Geological(node,p.Id),geological);
                var access=minerals.Terrestrial(node,p.Id);
                Assert.Equal(land?geological:default,access);
                if(geological.AreaPico>0)
                {
                    if(land)landDeposits++;else waterDeposits++;
                    if(land!=donorLand)changedAccess++;
                }
                var item=FoundationMineralCommodityCatalog.CommodityFor(p.Id);
                Assert.Equal(minerals.Quote(node,p.Id),primary.Quote(node,PhysicalWorkerOccupation.Mining,item));
                if(!land)Assert.Equal(0UL,minerals.GeographicOutput(node,p.Id));
            }
        }
        Assert.True(water>0&&landDeposits>0&&waterDeposits>0);
        var lake=new PhysicalTacticalTileId(world.Topology.Parameters,new StrategicCellId(16011UL));
        Assert.False(world.SurfaceAt(lake.FineStrategicCellId)==FoundationFineSurfaceKind.Land);
        Assert.All(primary.Crops.Values,item=>Assert.Equal(0UL,primary.Quote(lake,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput));
        foreach(var worker in opening.Workers.Workers)
        {
            Assert.True(worker.Occupation.HasValue);
            var occupation=worker.Occupation!.Value;
            var quote=primary.Quote(worker.TacticalTileId!.Value,occupation,worker.Commodity);
            Assert.Equal(worker.OutputMicroPerTurn,quote.WholeTurnOutput);
            var inputs=primary.TileProductivityInputs(opening,worker.Owner,worker.TacticalTileId.Value,occupation,worker.Commodity);
            Assert.Equal(quote.WholeTurnOutput,inputs.Natural);Assert.Equal(0UL,inputs.Surviving);
        }
        Assert.Throws<ArgumentException>(()=>primary.Quote(default,PhysicalWorkerOccupation.Forestry,primary.Wood));
        Assert.Throws<ArgumentException>(()=>primary.Quote(lake,PhysicalWorkerOccupation.Forestry,primary.Stone));
        Console.WriteLine($"GA_FAULT_PRIMARY water={water} land_deposits={landDeposits} water_deposits={waterDeposits} changed_access={changedAccess}");
    }
}
