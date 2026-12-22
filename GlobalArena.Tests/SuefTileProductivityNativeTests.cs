using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTileProductivityNativeTests
{
    private const ulong U=1_000_000UL;
    [Fact]
    public void EffectiveWorkHasOneFinalFloorAndDoesNotReducePhysicalOccupation()
    {
        BigInteger n=2*U;
        Assert.Equal(FoundationTileProductivityLaw.TotalOutputMicro(U,n,0,U),
            FoundationTileProductivityLaw.EffectiveOutputMicro(U,n,0,U,n*U));
        Assert.Equal(new BigInteger(894_427),FoundationTileProductivityLaw.EffectiveOutputMicro(U,n,0,U,(BigInteger)U*U));
        Assert.Equal(new BigInteger(1_414_213),FoundationTileProductivityLaw.EffectiveOutputMicro(U,n,3*U,U,(BigInteger)U*U));
        Assert.Equal(BigInteger.Zero,FoundationTileProductivityLaw.EffectiveOutputMicro(U,n,3*U,U,0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>FoundationTileProductivityLaw.EffectiveOutputMicro(U,0,0,U,1));
    }

    [Fact]
    public void NativeMarketUsesNewLawAndReplayBindsItSeparatelyFromOldProfile()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var game=config.Start();
        var geography=game.Geography;var rules=config.Rules;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var people=game.Session.Current.Workers.Workers.ToArray();
        var first=people.Single(w=>w.Owner==config.Human);var node=first.TacticalTileId!.Value;
        var second=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(people.Max(w=>w.Id.Value)+1UL),
            first.Owner,first.CellId,first.Commodity,first.OutputMicroPerTurn,first.Activity,
            first.DemandMultiplierMicro,node,first.Occupation);
        var genesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            new PhysicalWorkerRuntimeState(people.Append(second),true,true),rules.Nutrition);
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary);
        var old=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle,specializeTiles:true);
        var candidate=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle,
            specializeTiles:true,tileProductivity:true);
        var commands=Array.Empty<SuefFounderStep>();
        var before=old.Advance(commands);var after=candidate.Advance(commands);
        ulong g=primary.Quote(node,first.Occupation!.Value,first.Commodity).WholeTurnOutput;
        Assert.True(g>0);
        ulong actual=Assert.Single(after.Witness.Supply.Where(s=>s.Tile==node&&s.Owner==first.Owner)).CapacityMicroPerTurn;
        Assert.Equal(checked((ulong)FoundationTileProductivityLaw.TotalOutputMicro(g,2*U,0,U)),actual);
        Assert.Equal(2*g,Assert.Single(before.Witness.Supply.Where(s=>s.Tile==node&&s.Owner==first.Owner)).CapacityMicroPerTurn);
        Assert.Equal(before.Witness.Demand.ToArray(),after.Witness.Demand.ToArray());
        Assert.NotEqual(before.Hash,after.Hash);
        Assert.Throws<ArgumentException>(()=>candidate.AdvanceVerified(before.Witness));
        var opening=candidate.Current;
        var next=candidate.Advance(commands);
        var input=primary.TileProductivityInputs(opening,first.Owner,node,first.Occupation.Value,first.Commodity);
        BigInteger work=opening.Workers.Workers.Where(w=>w.TacticalTileId==node&&w.Owner==first.Owner)
            .Aggregate(BigInteger.Zero,(sum,w)=>sum+U*(opening.HumanEfficiency is {AppliesToProduction:true} h?
                h.ReadProductionEfficiency(w,opening.Treasury.LastSettledEconomicCycleOrdinal):U));
        Assert.Equal(checked((ulong)FoundationTileProductivityLaw.EffectiveOutputMicro(input.Natural,2*U,input.Surviving,input.Reference,work)),
            next.Witness.Supply.Where(s=>s.Tile==node&&s.Owner==first.Owner).Aggregate(0UL,(sum,s)=>checked(sum+s.CapacityMicroPerTurn)));
        using var archive=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive,candidate);
        byte[] bytes=archive.ToArray();
        SuefConsecutiveEconomicSession Restore(bool enabled)=>SuefEconomicReplayArchive.Read(new MemoryStream(bytes,false),
            geography,rules.Time,provider,rules.Settlement,rules.Cycle,specializeTiles:true,tileProductivity:enabled);
        Assert.Throws<InvalidDataException>(()=>Restore(false));
        var restored=Restore(true);
        Assert.Equal(next.Hash,restored.LatestAccepted!.Hash);
        Assert.Equal(candidate.SpecializationDigest,restored.SpecializationDigest);
    }
}
