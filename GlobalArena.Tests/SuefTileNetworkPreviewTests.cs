using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTileNetworkPreviewTests
{
    [Fact]
    public void ConnectedCollectiveAlternativesUseSharedPathsAndMatchNativeSettlement()
    {
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),
            template.World,1);
        var game=config.Start();var rules=config.Rules;var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var first=Assert.Single(game.Session.Current.Workers.Workers);
        var owner=first.Owner;var node=first.TacticalTileId!.Value;
        var surface=geography.Surface;var topology=surface.Source.World.PhysicalTopology;
        var second=new PhysicalWorkerRuntimeRecord(new(first.Id.Value+1UL),owner,first.CellId,
            first.Commodity,first.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,first.DemandMultiplierMicro,node,first.Occupation);
        WorldState.SuefGenesisExploration? genesis=null;
        PhysicalTacticalTileId source=default;
        var candidates=topology.Cells[checked((int)node.FineStrategicCellId.Value-1)].AdjacentCellIds
            .Where(id=>surface.SurfaceAt(id)==FoundationFineSurfaceKind.Land)
            .Select(id=>new PhysicalTacticalTileId(topology.Parameters,id))
            .SelectMany(tile=>primary.Crops.Values.Select(item=>(Tile:tile,Item:item,
                Output:primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput)))
            .Where(c=>c.Output>0UL).OrderByDescending(c=>c.Output)
            .ThenBy(c=>c.Tile.FineStrategicCellId.Value).ThenBy(c=>c.Item.Value);
        foreach(var c in candidates)
        {
            var region=geography.Boards.Where(p=>p.Value.Contains(c.Tile.FineStrategicCellId))
                .OrderBy(p=>p.Key.Value).First().Key;
            var supplier=new PhysicalWorkerRuntimeRecord(new(first.Id.Value+2UL),owner,region,c.Item,c.Output,
                PhysicalWorkerActivity.Producing,first.DemandMultiplierMicro,c.Tile,PhysicalWorkerOccupation.Agriculture);
            var proposed=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
                new PhysicalWorkerRuntimeState(new[]{first,second,supplier},true,true),rules.Nutrition);
            if(!proposed.KnownLand(owner).Crossings.Any(e=>
                (e.A==node&&e.B==c.Tile)||(e.B==node&&e.A==c.Tile)))continue;
            genesis=proposed;source=c.Tile;break;
        }
        Assert.NotNull(genesis);
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            inventoryDemand:rules.InventoryDemand,settleExperimentalMaintenance:true);
        var session=new SuefConsecutiveEconomicSession(genesis!,rules.Time,provider,rules.Settlement,rules.Cycle,
            specializeTiles:true,tileProductivity:true);
        var commands=Array.Empty<SuefFounderStep>();
        session.Advance(commands);
        var opening=session.Current;
        var paths=session.CaptureTerritorialPaths(owner,2,2L,int.MaxValue);
        Assert.Equal(2,paths.OriginSearches);
        Assert.Contains(source,paths.Nodes);
        Assert.Throws<InvalidOperationException>(()=>session.PreviewTileNetwork(paths,owner,node,first.Id,100,1L));
        var read=session.PreviewTileNetwork(paths,owner,node,first.Id,100,1000L);
        Assert.InRange(read.BuyerChecks,1L,read.BuyerCheckBound);
        Assert.True(read.QuoteCount<=100);
        var change=read.Options.First(o=>o.Choice!.Item!=first.Commodity&&o.Choice.Occupation==PhysicalWorkerOccupation.Agriculture);
        Assert.Equal(2,change.Choice!.Orders.Count);
        foreach(var market in read.Baseline.Goods.Where(g=>g.Item!=first.Commodity&&g.Item!=change.Choice.Item))
            Assert.Same(market,change.Goods.Single(g=>g.Item==market.Item));
        foreach(var arm in new[]{read.Baseline,change})
        {
            var fork=session.ForkForDiagnostics();
            var close=fork.Advance(commands,occupationOrders:arm.Choice?.Orders);
            foreach(var good in arm.Goods)
                foreach(var market in good.Nodes)
                {
                    ulong supply=close.Witness.Supply.Where(l=>l.Tile==market.Input.Node&&l.Commodity==good.Item)
                        .Aggregate(0UL,(sum,l)=>checked(sum+l.CapacityMicroPerTurn));
                    ulong received=close.Witness.Lines.Where(l=>l.BuyerTile==market.Input.Node&&l.Commodity==good.Item)
                        .Aggregate(0UL,(sum,l)=>checked(sum+l.GoodsMicro));
                    Assert.Equal(market.Input.SupplyMicro,supply);
                    Assert.Equal(market.ReceivedMicro,received);
                }
            Assert.Equal(arm.OperatingResultScaled,Assert.Single(close.Sustainability!.Finances).OperatingResultScaled);
        }
        Assert.Same(opening,session.Current);
        Assert.True(read.IsCurrent);
        session.Advance(commands);
        Assert.False(read.IsCurrent);
        Assert.Throws<InvalidOperationException>(()=>read.RequireMatches(session));
    }
}
