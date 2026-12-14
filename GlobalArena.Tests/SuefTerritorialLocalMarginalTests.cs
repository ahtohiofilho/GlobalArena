using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTerritorialLocalMarginalTests
{
    [Fact]
    public void AddingProducerRepricesEveryIncumbentAndMatchesNativeSupply()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var game=config.Start();
        var geography=game.Geography;
        var rules=config.Rules;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var people=game.Session.Current.Workers.Workers.ToArray();
        var first=people.Single(w=>w.Owner==config.Human);
        var node=first.TacticalTileId!.Value;
        var next=people.Max(w=>w.Id.Value)+1UL;
        var second=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(next),first.Owner,first.CellId,
            first.Commodity,first.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,
            first.DemandMultiplierMicro,node,first.Occupation);
        var idle=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(next+1UL),first.Owner,first.CellId,
            first.Commodity,first.OutputMicroPerTurn,PhysicalWorkerActivity.Other,
            first.DemandMultiplierMicro,node,PhysicalWorkerOccupation.Unassigned);
        var founders=new PhysicalWorkerRuntimeState(people.Append(second).Append(idle),true,true);
        var genesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,founders,rules.Nutrition);
        var opening=genesis.Current;
        var projection=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),
            6_000_000UL,node.FineGoldbergParameters);
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            territorialProduction:projection);
        SuefTerritorialMarginalReading Compare(int budget)=>SuefTerritorialLocalMarginal.Compare(
            opening,primary,projection,rules.Settlement.Demand,first.Owner,node,idle.Id,
            first.Occupation!.Value,first.Commodity,budget);
        Assert.Throws<InvalidOperationException>(()=>Compare(4));
        var estimate=Compare(5);
        Assert.Equal(5,estimate.QuoteCount);
        Assert.Equal(2,estimate.Before.Count);
        Assert.Equal(3,estimate.After.Count);
        foreach(var old in estimate.Before)
            Assert.True(estimate.After.Single(w=>w.Worker==old.Worker).GoodsMicro<old.GoodsMicro);
        var row=estimate.Items.Single(r=>r.Item==first.Commodity);
        Assert.True(row.AfterSupplyMicro>row.BeforeSupplyMicro);
        Assert.True(row.AfterSupplyMicro-row.BeforeSupplyMicro<estimate.After.Single(w=>w.Worker==idle.Id).GoodsMicro);
        Assert.True(estimate.GrossDeltaMicroSquared.Sign>0);
        Assert.Equal(estimate.GrossDeltaMicroSquared,row.GrossDeltaMicroSquared);
        var noChange=SuefTerritorialLocalMarginal.Compare(opening,primary,projection,rules.Settlement.Demand,
            first.Owner,node,first.Id,first.Occupation!.Value,first.Commodity,4);
        Assert.Equal(System.Numerics.BigInteger.Zero,noChange.GrossDeltaMicroSquared);
        Assert.Equal(noChange.Before.ToArray(),noChange.After.ToArray());

        SuefConsecutiveEconomicSession Session()=>new(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var stay=Session().Advance(Array.Empty<SuefFounderStep>());
        var moved=Session().Advance(Array.Empty<SuefFounderStep>(),occupationOrders:new[]{
            new SuefLocalOccupationOrder(first.Owner,idle.Id,node,first.Occupation!.Value,first.Commodity)});
        foreach(var item in estimate.Items)
        {
            ulong Supply(SuefFirstEconomicPublication close)=>close.Witness.Supply
                .Where(s=>s.Owner==first.Owner && s.Tile==node && s.Commodity==item.Item)
                .Aggregate(0UL,(sum,s)=>checked(sum+s.CapacityMicroPerTurn));
            ulong Demand(SuefFirstEconomicPublication close)=>close.Witness.Demand
                .Where(d=>d.Owner==first.Owner && d.Tile==node && d.Commodity==item.Item)
                .Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro));
            Assert.Equal(item.BeforeSupplyMicro,Supply(stay));
            Assert.Equal(item.AfterSupplyMicro,Supply(moved));
            Assert.Equal(item.DemandMicro,Demand(stay));
            Assert.Equal(item.DemandMicro,Demand(moved));
        }
        Assert.Same(opening,genesis.Current);
        Assert.Equal(0UL,opening.Revision);
    }
}
