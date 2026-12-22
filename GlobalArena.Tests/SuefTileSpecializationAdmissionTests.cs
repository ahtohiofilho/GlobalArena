using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTileSpecializationAdmissionTests
{
    [Fact]
    public void VerifiedNativeCloseRejectsConflictAtomicallyAndRetainsIdleSelection()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var game=config.Start();
        var geography=game.Geography;
        var rules=config.Rules;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var people=game.Session.Current.Workers.Workers.ToArray();
        var first=people.Single(w=>w.Owner==config.Human);
        var node=first.TacticalTileId!.Value;
        var duplicate=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(people.Max(w=>w.Id.Value)+1UL),
            first.Owner,first.CellId,first.Commodity,first.OutputMicroPerTurn,first.Activity,
            first.DemandMultiplierMicro,node,first.Occupation);
        var founders=new PhysicalWorkerRuntimeState(people.Append(duplicate),true,true);
        var genesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,founders,rules.Nutrition);
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary);
        var control=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var candidate=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle,specializeTiles:true);
        Assert.Null(control.TileSpecialization);
        Assert.Equal(first.Commodity,candidate.TileSpecialization!.Read(node)!.Item);
        var commands=Array.Empty<SuefFounderStep>();
        var a=control.Advance(commands);
        var b=candidate.Advance(commands);
        Assert.Equal(a.Hash,b.Hash); // no new productivity law or legacy hash change
        var opening=candidate.Current;
        var selected=candidate.TileSpecialization!;
        var alternative=primary.Crops.Values.OrderBy(i=>i.Value).First(i=>i!=first.Commodity&&
            primary.QuoteWithCapital(opening,first.Owner,node,PhysicalWorkerOccupation.Agriculture,i).WholeTurnOutput>0UL);
        SuefLocalOccupationOrder Choose(PhysicalWorkerRuntimeRecord w)=>new(w.Owner,w.Id,node,PhysicalWorkerOccupation.Agriculture,alternative);
        Assert.Throws<InvalidOperationException>(()=>candidate.Advance(commands,occupationOrders:new[]{Choose(first)}));
        Assert.Same(opening,candidate.Current);
        Assert.Same(selected,candidate.TileSpecialization);
        Assert.Single(candidate.Accepted);
        // Forks inherit the immutable selection, but cannot mutate the source.
        var fork=candidate.ForkForDiagnostics();
        var switched=fork.Advance(commands,occupationOrders:new[]{Choose(first),Choose(duplicate)});
        Assert.Equal(alternative,fork.TileSpecialization!.Read(node)!.Item);
        Assert.Equal(first.Commodity,candidate.TileSpecialization!.Read(node)!.Item);
        var actual=candidate.Advance(commands,occupationOrders:new[]{Choose(duplicate),Choose(first)});
        Assert.Equal(switched.Hash,actual.Hash);
        Assert.Equal(alternative,candidate.TileSpecialization!.Read(node)!.Item);
        var idle=new[]{new SuefLocalActivityOrder(first.Owner,first.Id,node,PhysicalWorkerActivity.Other),
            new SuefLocalActivityOrder(duplicate.Owner,duplicate.Id,node,PhysicalWorkerActivity.Other)};
        candidate.Advance(commands,activityOrders:idle);
        candidate.Advance(commands);
        Assert.Equal(alternative,candidate.TileSpecialization!.Read(node)!.Item);
        Assert.DoesNotContain(candidate.LatestAccepted!.Witness.Supply,l=>l.Tile==node);
        Assert.NotEqual(candidate.OpeningSpecializationDigest,candidate.SpecializationDigest);
        Assert.Equal(fork.SpecializationDigest,candidate.SpecializationDigestAt(1));
        // Versioned replay reconstructs the persistent idle selection, and
        // the same archive cannot be read as a legacy unspecialized session.
        byte[] Save(SuefConsecutiveEconomicSession session)
        {
            using var stream=new MemoryStream();
            SuefEconomicReplayArchive.Write(stream,session);
            return stream.ToArray();
        }
        SuefConsecutiveEconomicSession Restore(byte[] bytes,bool enabled)=>
            SuefEconomicReplayArchive.Read(new MemoryStream(bytes,false),geography,rules.Time,provider,
                rules.Settlement,rules.Cycle,specializeTiles:enabled);
        var archive=Save(candidate);
        Assert.False(control.PolicyDigest().SequenceEqual(candidate.PolicyDigest()));
        Assert.Throws<InvalidDataException>(()=>Restore(archive,false));
        Assert.Throws<InvalidDataException>(()=>Restore(Save(control),true));
        var restored=Restore(archive,true);
        Assert.Equal(candidate.LatestAccepted!.Hash,restored.LatestAccepted!.Hash);
        Assert.Equal(candidate.SpecializationDigest,restored.SpecializationDigest);
        Assert.True(candidate.TileSpecialization!.Rows.SequenceEqual(restored.TileSpecialization!.Rows));
        Assert.Equal(alternative,restored.TileSpecialization.Read(node)!.Item);
        Assert.Equal(archive,Save(restored));
        var damaged=archive.ToArray();
        damaged[^1]^=1;
        Assert.Throws<InvalidDataException>(()=>Restore(damaged,true));
        var zero=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle,specializeTiles:true);
        var zeroRestored=Restore(Save(zero),true);
        Assert.Equal(zero.OpeningSpecializationDigest,zeroRestored.SpecializationDigest);
        Assert.Equal(first.Commodity,zeroRestored.TileSpecialization!.Read(node)!.Item);
        Assert.Equal(0UL,genesis.Current.Revision);
    }
}
