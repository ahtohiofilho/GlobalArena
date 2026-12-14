using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationTerritorialCalendarProjectionTests
{
    [Fact]
    public void NominalTileCapacityIsIndependentOfWorldSize()
    {
        var policy=FoundationTerritorialProductionPolicy.SurfaceCandidate();
        var g48=new GoldbergParameters(48,0);
        var g96=new GoldbergParameters(96,0);
        const ulong capacity=6_000_000UL;
        var small=new FoundationTerritorialProjection(policy,capacity,g48);
        var large=new FoundationTerritorialProjection(policy,capacity,g96);
        Assert.Equal(capacity,small.CapacityMicro);
        Assert.Equal(capacity,large.CapacityMicro);
        var pressure=FoundationTerritorialProductionResponse.Pressure(new[]{(8_000_000UL,1_000_000U)});
        ulong Output(FoundationTerritorialProjection p)=>FoundationTerritorialProductionResponse.Project(
            1_000_000UL,0UL,1_000_000UL,1_000_000U,8_000_000UL,pressure,p.CapacityMicro,1_000_000U);
        Assert.Equal(Output(small),Output(large));
        Assert.Throws<ArgumentException>(()=>new FoundationTerritorialProjection(policy,999_999UL,g96));
        Assert.Throws<ArgumentException>(()=>small.Require(new PhysicalTacticalTileId(g96,new StrategicCellId(1UL))));
    }

    [Fact]
    public void DetachedCalendarUsesActualSharedLoadAndPreservesLegacyProjection()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,7,1U);
        var game=config.Start();var session=game.Session;
        for(int i=0;i<5;i++)game.Player.Advance();
        Assert.True(game.Player.TryBuyWorker());
        game.Player.Advance();game.Player.Advance();
        var opening=session.Current;var accepted=session.LatestAccepted;
        Assert.False(opening.ProductiveInfrastructure.IsInitialized);
        var people=opening.Workers.Workers.ToArray();
        var own=people.Where(w=>w.Owner==config.Human).ToArray();
        Assert.Equal(2,own.Length);
        Assert.All(own,w=>Assert.Equal(PhysicalWorkerActivity.Producing,w.Activity));
        Assert.Equal(own[0].TacticalTileId,own[1].TacticalTileId);
        Assert.All(own,w=>Assert.InRange(w.Commodity.Value,1U,8U));
        var primary=session.CurrentProvider.PrimaryProduction!;
        var items=Enumerable.Range(1,20).Select(i=>new CommodityId((uint)i)).ToArray();
        var demand=new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(p=>items.Select(i=>
                new FoundationActivityCommodityDemandCoefficient(p,i,i.Value>=9U?50_000UL:i.Value<=2U?1_000_000UL:1_250_000UL))));
        // Explicit stationary hypothetical calendar, not a new accepted close.
        var timeline=people.Select(w=>new FoundationPersistentWorkerSlice(w.Id,w.TacticalTileId!.Value,0U,1_000_000U,
            w.Activity==PhysicalWorkerActivity.Producing?PhysicalWorkerActivity.Producing:PhysicalWorkerActivity.Other,
            w.Activity==PhysicalWorkerActivity.Producing?w.Occupation!.Value:PhysicalWorkerOccupation.Unassigned,null)).ToArray();
        var resolution=own[0].TacticalTileId!.Value.FineGoldbergParameters;
        var policy=FoundationTerritorialProductionPolicy.SurfaceCandidate();
        var projection=new FoundationTerritorialProjection(policy,6_000_000UL,resolution);
        var ordinary=FoundationTemporalEconomicTurnProjector.ProjectPersistent(opening,timeline,demand,suefProduction:primary);
        var detached=FoundationTemporalEconomicTurnProjector.ProjectPersistent(opening,timeline,demand,suefProduction:primary,territorial:projection);
        var reverse=FoundationTemporalEconomicTurnProjector.ProjectPersistent(opening,timeline.Reverse().ToArray(),demand,suefProduction:primary,territorial:projection);
        Assert.Equal(ordinary.TotalPresenceMicro,detached.TotalPresenceMicro);
        Assert.Equal(ordinary.TotalProductiveEffortMicro,detached.TotalProductiveEffortMicro);
        Assert.Equal(detached.Production.ToArray(),reverse.Production.ToArray());
        Assert.False(detached.IsCommitted);
        Assert.Equal(ordinary.Production.Count,detached.Production.Count);
        foreach(var row in detached.Production)
        {
            var before=ordinary.Production.Single(p=>p.Worker==row.Worker);
            Assert.Equal(before.EffortMicro,row.EffortMicro);
            Assert.Equal(before.Commodity,row.Commodity);
            Assert.True(row.ProducedMicro<=before.ProducedMicro);
        }
        Assert.Contains(detached.Production,r=>r.Owner==config.Human &&
            r.ProducedMicro<ordinary.Production.Single(p=>p.Worker==r.Worker).ProducedMicro);
        // One-worker mineral quote must recover the exact primitive law.
        var node=own[0].TacticalTileId!.Value;
        foreach(var mineral in FoundationMineralCommodityCatalog.Minerals)
        {
            var item=FoundationMineralCommodityCatalog.CommodityFor(mineral);
            var single=FoundationTerritorialProductionLoads.FromUses(policy,new[]{
                new FoundationTerritorialProductiveUse(own[0].Id,config.Human,node,PhysicalWorkerOccupation.Mining,item,1_000_000UL)});
            Assert.Equal(primary.QuoteWithCapital(opening,config.Human,node,PhysicalWorkerOccupation.Mining,item),
                primary.QuoteTerritorial(opening,config.Human,node,PhysicalWorkerOccupation.Mining,item,projection,single));
        }
        Assert.Same(opening,session.Current);
        Assert.Same(accepted,session.LatestAccepted);
    }
}
