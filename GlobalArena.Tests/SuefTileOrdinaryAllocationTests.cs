using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTileOrdinaryAllocationTests
{
    [Fact]
    public void AuthorizedAndRunningSelectionTakePrecedenceWithoutQuotes()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var game=config.Start();var opening=game.Session.Current;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var first=opening.Workers.Workers.Single(w=>w.Owner==config.Human);
        var node=first.TacticalTileId!.Value;
        var labor=new[]{new SuefTileAvailableLabor(first,1_000_000U)};
        var active=new FoundationTileSpecialization(node,first.Occupation!.Value,first.Commodity);
        var alternate=new FoundationTileSpecialization(node,PhysicalWorkerOccupation.Agriculture,
            primary.Crops.Values.First(i=>i!=first.Commodity));
        var demand=new Dictionary<CommodityId,ulong>();
        var stay=SuefTileOrdinaryAllocation.Choose(opening,primary,node,labor,demand,incumbent:active);
        Assert.Equal(active,stay.Selection);
        Assert.Equal(0,stay.Quotes);
        Assert.Null(stay.EstimatedRevenue);
        var change=SuefTileOrdinaryAllocation.Choose(opening,primary,node,labor,demand,authorized:alternate,incumbent:active);
        Assert.Equal(alternate,change.Selection);
        Assert.Equal(0,change.Quotes);
    }

    [Fact]
    public void EmptyTileRanksCohortOnceByExistingRevenueProxyRegardlessOfPriorIntent()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var game=config.Start();var opening=game.Session.Current;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var first=opening.Workers.Workers.Single(w=>w.Owner==config.Human);
        var node=first.TacticalTileId!.Value;
        var alternate=primary.Crops.Values.First(i=>i!=first.Commodity);
        var second=new PhysicalWorkerRuntimeRecord(new(opening.Workers.Workers.Max(w=>w.Id.Value)+1UL),
            first.Owner,first.CellId,alternate,first.OutputMicroPerTurn,PhysicalWorkerActivity.Other,
            first.DemandMultiplierMicro,node,PhysicalWorkerOccupation.Agriculture);
        var labor=new[]{new SuefTileAvailableLabor(first,1_000_000U),new SuefTileAvailableLabor(second,500_000U)};
        var options=primary.Crops.Values.Select(item=>(Role:PhysicalWorkerOccupation.Agriculture,Item:item))
            .Append((Role:PhysicalWorkerOccupation.Forestry,Item:primary.Wood))
            .Append((Role:PhysicalWorkerOccupation.Mining,Item:primary.Stone));
        if(primary.Minerals is not null)options=options.Concat(FoundationMineralCommodityCatalog.Commodities
            .Select(item=>(Role:PhysicalWorkerOccupation.Mining,Item:item)));
        var catalogue=options.OrderBy(o=>o.Role).ThenBy(o=>o.Item.Value).ToArray();
        var demand=catalogue.ToDictionary(o=>o.Item,o=>1_000_000UL+o.Item.Value*10_000UL);
        // Neutral genesis H, no installed capital. Independently compute
        // the same one-cohort revenue with the native total-output law.
        var expected=catalogue.Select(o=>(o.Role,o.Item,
            Natural:primary.Quote(node,o.Role,o.Item).WholeTurnOutput))
            .Where(o=>o.Natural>0UL).Select(o=>(o.Role,o.Item,Score:
                FoundationLocalBaseCalendarPlanner.LocalMarginalGross(demand[o.Item],0UL,0UL,
                    checked((ulong)FoundationTileProductivityLaw.TotalOutputMicro(o.Natural,1_500_000,0,1)))))
            .OrderByDescending(o=>o.Score).ThenBy(o=>o.Role).ThenBy(o=>o.Item.Value).First();
        var selected=SuefTileOrdinaryAllocation.Choose(opening,primary,node,labor,demand);
        Assert.Equal(new FoundationTileSpecialization(node,expected.Role,expected.Item),selected.Selection);
        Assert.Equal((BigInteger?)expected.Score,selected.EstimatedRevenue);
        Assert.Equal(catalogue.Length,selected.Quotes);
        Assert.Equal(selected,SuefTileOrdinaryAllocation.Choose(opening,primary,node,labor.Reverse().ToArray(),demand));
        var tie=SuefTileOrdinaryAllocation.Choose(opening,primary,node,labor,new Dictionary<CommodityId,ulong>());
        var firstViable=catalogue.First(o=>primary.Quote(node,o.Role,o.Item).WholeTurnOutput>0UL);
        Assert.Equal(new FoundationTileSpecialization(node,firstViable.Role,firstViable.Item),tie.Selection);
        Assert.Equal((BigInteger?)BigInteger.Zero,tie.EstimatedRevenue);
    }
}
