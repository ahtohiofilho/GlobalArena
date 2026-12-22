using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTileOccupationPreviewTests
{
    [Fact]
    public void CollectiveSwitchAndIdleJoinMatchNativeSupplyWithoutChangingOpening()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var game=config.Start();
        var rules=config.Rules;var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var people=game.Session.Current.Workers.Workers.ToArray();
        var first=people.Single(w=>w.Owner==config.Human);
        var node=first.TacticalTileId!.Value;
        ulong last=people.Max(w=>w.Id.Value);
        PhysicalWorkerRuntimeRecord Add(ulong id,PhysicalWorkerActivity activity)=>
            new(new(id),first.Owner,first.CellId,first.Commodity,first.OutputMicroPerTurn,
                activity,first.DemandMultiplierMicro,node,first.Occupation);
        var second=Add(last+1,PhysicalWorkerActivity.Producing);
        var idle=Add(last+2,PhysicalWorkerActivity.Other);
        var genesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            new PhysicalWorkerRuntimeState(people.Append(second).Append(idle),true,true),rules.Nutrition);
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle,
            specializeTiles:true,tileProductivity:true);
        var commands=Array.Empty<SuefFounderStep>();
        var initial=session.Advance(commands);
        Assert.Equal(PhysicalWorkerActivity.Producing,initial.State.Workers.Workers.Single(w=>w.Id==idle.Id).Activity);
        // Explicit idle applies only to that turn. Next ordinary close
        // and baseline estimate must both include the available worker.
        session.Advance(commands,activityOrders:new[]{new SuefLocalActivityOrder(first.Owner,idle.Id,node,PhysicalWorkerActivity.Other)});
        var opening=session.Current;
        var selection=session.TileSpecialization;
        Assert.Throws<InvalidOperationException>(()=>session.PreviewTileOccupation(first.Owner,node,idle.Id,1));
        var read=session.PreviewTileOccupation(first.Owner,node,idle.Id,100);
        Assert.Equal(3,read.Baseline.Count);
        Assert.True(read.QuoteCount<=100);
        var join=Assert.Single(read.Options,o=>o.Item==first.Commodity);
        Assert.Empty(join.Orders);
        var change=read.Options.First(o=>o.Item!=first.Commodity&&o.Occupation==PhysicalWorkerOccupation.Agriculture);
        Assert.Equal(3,change.Orders.Count);
        Assert.All(change.Orders,o=>Assert.Equal(change.Item,o.Commodity));
        foreach(var option in new[]{join,change})
        {
            var fork=session.ForkForDiagnostics();
            Assert.Throws<InvalidOperationException>(()=>read.RequireMatches(fork));
            var close=fork.Advance(commands,occupationOrders:option.Orders);
            ulong actual=close.Witness.Supply.Where(l=>l.Tile==node&&l.Owner==first.Owner)
                .Aggregate(0UL,(sum,l)=>checked(sum+l.CapacityMicroPerTurn));
            Assert.Equal(option.Production.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro)),actual);
            Assert.Equal(option.Item,fork.TileSpecialization!.Read(node)!.Item);
        }
        Assert.Same(opening,session.Current);
        Assert.Same(selection,session.TileSpecialization);
        Assert.True(read.IsCurrent);
        read.RequireMatches(session);
        session.Advance(commands,occupationOrders:join.Orders);
        Assert.False(read.IsCurrent);
        Assert.Throws<InvalidOperationException>(()=>read.RequireMatches(session));
        Assert.Equal(0UL,genesis.Current.Revision);
    }
}
