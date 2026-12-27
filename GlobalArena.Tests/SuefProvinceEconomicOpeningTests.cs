using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefProvinceEconomicOpeningTests
{
    private static readonly GoldbergParameters Physical=new(48,0);
    private static readonly CommodityId Food=new(3),Wood=new(1);
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static PhysicalTacticalTileId Tile(ulong id)=>new(Physical,new StrategicCellId(id));
    private static StrategicCellId Province(PhysicalTacticalTileId tile)
        =>new(tile.FineStrategicCellId.Value<=3UL?1UL:2UL);

    private static FoundationPhysicalCommodityMarketInputs Inputs(
        FoundationPhysicalCommodityDemandLine[] demands,FoundationPhysicalSupplyLot[] supply)
    {
        var markets=demands.GroupBy(d=>(d.Tile,d.Commodity))
            .Select(g=>new FoundationPhysicalCommodityMarketDemand(g.Key.Tile,g.Key.Commodity,
                g.Sum(d=>d.WorkerCount),g.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)))).ToArray();
        return new(demands,markets,supply,new[]{Food,Wood},2,
            demands.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)),
            supply.Aggregate(0UL,(sum,s)=>checked(sum+s.CapacityMicroPerTurn)));
    }

    [Fact]
    public void GrossRowsRetainOwnershipAndCommodityWithoutCreatingNetOrders()
    {
        var market=Inputs(new[]{
            new FoundationPhysicalCommodityDemandLine(Tile(1),A,Food,1,30UL),
            new FoundationPhysicalCommodityDemandLine(Tile(2),A,Food,1,20UL),
            new FoundationPhysicalCommodityDemandLine(Tile(2),B,Food,1,8UL),
            // Infrastructure demand without a worker is still demand.
            new FoundationPhysicalCommodityDemandLine(Tile(4),B,Wood,0,12UL)},
            new[]{
                new FoundationPhysicalSupplyLot(Tile(1),A,PhysicalWorkerOccupation.Agriculture,Food,1,40UL),
                new FoundationPhysicalSupplyLot(Tile(3),A,PhysicalWorkerOccupation.Agriculture,Food,1,20UL),
                new FoundationPhysicalSupplyLot(Tile(4),A,PhysicalWorkerOccupation.Forestry,Wood,1,25UL)});
        var result=SuefProvinceEconomicOpeningProjector.Project(7UL,market,Province);
        Assert.Equal(7UL,result.SourceCycle);
        Assert.Equal(new[]{
            new SuefProvinceCommodityOpening(new(new(1UL),A,Food),60UL,50UL),
            new SuefProvinceCommodityOpening(new(new(1UL),B,Food),0UL,8UL),
            new SuefProvinceCommodityOpening(new(new(2UL),A,Wood),25UL,0UL),
            new SuefProvinceCommodityOpening(new(new(2UL),B,Wood),0UL,12UL)},result.Rows.ToArray());
        Assert.Equal(new[]{Wood,Food},result.Commodities.ToArray());
    }

    [Fact]
    public void RearrangementWithinProvinceDoesNotChangeGrossBoundaryRows()
    {
        FoundationPhysicalCommodityMarketInputs Market(ulong tile)
            =>Inputs(new[]{new FoundationPhysicalCommodityDemandLine(Tile(tile),A,Food,1,100UL)},
                new[]{new FoundationPhysicalSupplyLot(Tile(tile),A,PhysicalWorkerOccupation.Agriculture,Food,1,75UL)});
        var first=SuefProvinceEconomicOpeningProjector.Project(1UL,Market(1),Province);
        var relocated=SuefProvinceEconomicOpeningProjector.Project(1UL,Market(3),Province);
        Assert.Equal(first.Rows.ToArray(),relocated.Rows.ToArray());
        var different=SuefProvinceEconomicOpeningProjector.Project(1UL,Market(4),Province);
        Assert.NotEqual(first.Rows.Single().Key,different.Rows.Single().Key);
        // This is the gross-quantity interface, not a claim that local
        // relocation has identical freight or external feasible offers.
    }

    [Fact]
    public void InvalidPartitionAndInconsistentMarketDemandAreRejected()
    {
        var market=Inputs(new[]{new FoundationPhysicalCommodityDemandLine(Tile(1),A,Food,1,10UL)},
            Array.Empty<FoundationPhysicalSupplyLot>());
        Assert.Throws<ArgumentException>(()=>SuefProvinceEconomicOpeningProjector.Project(1UL,market,_=>default));
        // Same planet total, wrong province. A global total alone cannot certify the projection.
        var invalid=new FoundationPhysicalCommodityMarketInputs(market.DemandByCivilization.ToArray(),
            new[]{new FoundationPhysicalCommodityMarketDemand(Tile(4),Food,1,10UL)},
            market.SupplyLots,market.Commodities,1,10UL,0UL);
        Assert.Throws<InvalidOperationException>(()=>SuefProvinceEconomicOpeningProjector.Project(1UL,invalid,Province));
        var row=new SuefProvinceCommodityOpening(new(new(1UL),A,Food),1UL,1UL);
        Assert.Throws<ArgumentException>(()=>new SuefProvinceEconomicOpening(1UL,new[]{Food},new[]{row,row}));
        Assert.Throws<ArgumentException>(()=>new SuefProvinceEconomicOpening(1UL,new[]{Food},
            new[]{row with {ProducedMicro=0UL,DemandMicro=0UL}}));
    }

    [Fact]
    public void AcceptedRecomposedG48G12OpeningProjectsWithoutMutatingNativeState()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,config.Rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,config.Rules.Nutrition);
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true);
        var accepted=SuefRecomposedFirstPublication.Publish(source,Array.Empty<SuefFounderStep>(),config.Rules.Time,
            provider,config.Rules.Settlement,config.Rules.Cycle);
        var before=accepted.Hash;
        var native=accepted.Close.Physical.Market;
        var result=SuefProvinceEconomicOpeningProjector.Capture(accepted);
        Assert.NotEmpty(result.Rows);
        Assert.Equal(accepted.State.Revision,result.SourceCycle);
        Assert.Equal(native.TotalActiveCapacityMicroPerTurn,result.Rows.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro)));
        Assert.Equal(native.TotalCommodityDemandMicro,result.Rows.Aggregate(0UL,(sum,r)=>checked(sum+r.DemandMicro)));
        var partition=accepted.ProvincePresence!;
        Assert.NotNull(partition);
        foreach(var row in result.Rows)
        {
            var key=row.Key;
            Assert.Equal(native.SupplyLots.Where(l=>l.Owner==key.Owner&&l.Commodity==key.Commodity&&partition.ProvinceOf(l.Tile)==key.Province)
                .Aggregate(0UL,(sum,l)=>checked(sum+l.CapacityMicroPerTurn)),row.ProducedMicro);
            Assert.Equal(native.DemandByCivilization.Where(d=>d.Owner==key.Owner&&d.Commodity==key.Commodity&&partition.ProvinceOf(d.Tile)==key.Province)
                .Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)),row.DemandMicro);
        }
        Assert.Equal(result.Rows.ToArray(),SuefProvinceEconomicOpeningProjector.Capture(accepted).Rows.ToArray());
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(accepted.State));
        Console.WriteLine($"GA_PROVINCE_ECON07A_PASS cycle={result.SourceCycle} provinces={result.Rows.Select(r=>r.Key.Province).Distinct().Count()} gross_rows={result.Rows.Count} fine_supply={native.SupplyLots.Count} fine_demand={native.DemandByCivilization.Count} conserved=true unchanged=true");
    }
}
