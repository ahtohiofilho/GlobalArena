using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTerritorialCloseTests
{
    [Fact]
    public void ManualTerritorialCloseUsesNativeSettlementAndPolicyBoundReplay()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var game=config.Start();
        var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var rules=config.Rules;
        var people=game.Session.Current.Workers.Workers.ToArray();
        var first=people.Single(w=>w.Owner==config.Human);
        var node=first.TacticalTileId!.Value;
        var duplicate=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(people.Max(w=>w.Id.Value)+1UL),
            first.Owner,first.CellId,first.Commodity,first.OutputMicroPerTurn,first.Activity,
            first.DemandMultiplierMicro,node,first.Occupation);
        var founders=new PhysicalWorkerRuntimeState(people.Append(duplicate),true,true);
        var genesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,founders,rules.Nutrition);
        var policy=FoundationTerritorialProductionPolicy.SurfaceCandidate();
        var projection=new FoundationTerritorialProjection(policy,6_000_000UL,node.FineGoldbergParameters);
        SuefBoundNaturalLogistics Provider(FoundationTerritorialProjection? selected)=>
            new(geography,rules.Logistics,primaryProduction:primary,territorialProduction:selected);
        var ordinary=Provider(null);
        var territorial=Provider(projection);
        Assert.Throws<ArgumentException>(()=>new SuefBoundNaturalLogistics(geography,rules.Logistics,
            primaryProduction:primary,automaticIdleAllocation:true,territorialProduction:projection));
        var withGrowth=new SuefBoundNaturalLogistics(geography,rules.Logistics,
            primaryProduction:primary,purchasedGrowth:rules.Growth,territorialProduction:projection);
        Assert.Same(projection,withGrowth.TerritorialProduction);
        Assert.Same(rules.Growth,withGrowth.PurchasedGrowth);
        var control=new SuefConsecutiveEconomicSession(genesis,rules.Time,ordinary,rules.Settlement,rules.Cycle);
        var experiment=new SuefConsecutiveEconomicSession(genesis,rules.Time,territorial,rules.Settlement,rules.Cycle);
        Assert.False(control.PolicyDigest().SequenceEqual(experiment.PolicyDigest()));
        var commands=Array.Empty<SuefFounderStep>();
        var before=control.Advance(commands);
        var after=experiment.Advance(commands);
        Assert.Equal(1UL,after.State.Revision);
        Assert.Equal(before.Witness.Demand.ToArray(),after.Witness.Demand.ToArray());
        Assert.Equal(before.Witness.Timeline.ToArray(),after.Witness.Timeline.ToArray());
        var natural=primary.QuoteWithCapital(genesis.Current,first.Owner,node,first.Occupation!.Value,first.Commodity).WholeTurnOutput;
        Assert.True(natural>0UL);
        ulong reduced=FoundationTerritorialProductionResponse.Project(natural,0UL,1_000_000UL,
            1_000_000U,2_000_000UL,FoundationTerritorialProductionResponse.Pressure(new[]{(2_000_000UL,1_000_000U)}),
            6_000_000UL,1_000_000U);
        var oldLot=before.Witness.Supply.Single(s=>s.Owner==first.Owner && s.Tile==node);
        var newLot=after.Witness.Supply.Single(s=>s.Owner==first.Owner && s.Tile==node);
        Assert.Equal(2UL*natural,oldLot.CapacityMicroPerTurn);
        Assert.Equal(2UL*reduced,newLot.CapacityMicroPerTurn);
        Assert.True(newLot.CapacityMicroPerTurn<oldLot.CapacityMicroPerTurn);
        Assert.NotEqual(before.Hash,after.Hash);
        var other=experiment.CurrentProvider.ApplyServiceOrders(config.Roster.Civilizations,
            new[]{new SuefPaidServiceOrder(first.Owner,people.Single(w=>w.Owner!=first.Owner).Owner,SuefPaidServiceKind.Ground,1UL)});
        Assert.Same(projection,other.TerritorialProduction);
        var second=experiment.Advance(commands);
        using var archive=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive,experiment);
        var bytes=archive.ToArray();
        SuefConsecutiveEconomicSession Restore(SuefBoundNaturalLogistics provider)=>
            SuefEconomicReplayArchive.Read(new MemoryStream(bytes,false),geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        var replay=Restore(territorial);
        Assert.Equal(second.Hash,replay.LatestAccepted!.Hash);
        Assert.Equal(experiment.Accepted.Select(a=>a.Hash).ToArray(),replay.Accepted.Select(a=>a.Hash).ToArray());
        Assert.Throws<InvalidDataException>(()=>Restore(ordinary));
        Assert.Throws<InvalidDataException>(()=>Restore(Provider(new FoundationTerritorialProjection(policy,7_000_000UL,node.FineGoldbergParameters))));
        Assert.Equal(0UL,genesis.Current.Revision);
    }
}
