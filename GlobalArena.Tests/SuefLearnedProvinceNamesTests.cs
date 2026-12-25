using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLearnedProvinceNamesTests
{
    [Fact]
    public void LearnedNameSurvivesLostSightButLaterRemoteNamingIsNotDisclosed()
    {
        var a=new CivilizationId(1);var b=new CivilizationId(2);
        var first=new StrategicCellId(10);var later=new StrategicCellId(20);
        var opening=SuefProvinceNameAssignment.Empty(104729,1442)
            .Append(new[]{new SuefProvinceNamingRequest(first,a)});
        var empty=SuefLearnedProvinceNames.Empty;
        var observed=empty.Observe(opening,new[]{(a,first),(a,later),(a,first)});
        Assert.False(empty.Knows(a,first));
        Assert.Equal(opening.Names[first].DisplayName,observed.Read(a,first,opening));
        Assert.Null(observed.Read(b,first,opening));
        Assert.False(observed.Knows(a,later));
        var named=opening.Append(new[]{new SuefProvinceNamingRequest(later,b)});
        var next=observed.Observe(named,new[]{(b,later)});
        Assert.Equal(opening.Names[first].DisplayName,next.Read(a,first,named));
        Assert.Null(next.Read(a,later,named));
        Assert.Equal(named.Names[later].DisplayName,next.Read(b,later,named));
        Assert.False(observed.Knows(b,later));
        Assert.Same(next,next.Observe(named,Array.Empty<(CivilizationId,StrategicCellId)>()));
        Assert.Same(next,next.Observe(named,new[]{(b,later),(a,first)}));
        var rediscovered=next.Observe(named,new[]{(a,later)});
        Assert.Equal(new[]{first,later},rediscovered.For(a).ToArray());
        Assert.Equal(new[]{later},rediscovered.For(b).ToArray());
        Assert.Equal(named.Names[later].DisplayName,rediscovered.Read(a,later,named));
        Assert.Null(next.Read(a,later,named));
        Assert.Throws<NotSupportedException>(()=>((IList<StrategicCellId>)rediscovered.For(a))[0]=later);
    }

    [Fact]
    public void AcceptedExactG12ReplayReconstructsNamesAndLearnedMemory()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        config=config with {World=config.World with {Regional=new GoldbergParameters(12,0)}};
        var (source,provider,policy)=config.PrepareRecomposedCivilian(
            SuefPlanetMorphologyLab.Model.CurrentParent,true,100_000,calibratedShoreline:true);
        var commands=Array.Empty<SuefFounderStep>();
        var first=SuefRecomposedFirstPublication.Publish(source,commands,config.Rules.Time,provider,
            config.Rules.Settlement,policy);
        var second=first.Advance(commands);
        Assert.NotNull(second.ProvincePresence);
        using var archive=new MemoryStream();
        SuefExactCivilianReplayArchive.Write(archive,second);
        archive.Position=0;
        var restored=SuefExactCivilianReplayArchive.Read(archive,source,config.Rules.Time,provider,
            config.Rules.Settlement,policy);
        Assert.Equal(second.Hash,restored.Hash);
        Assert.Equal(second.ProvincePresence!.Assignment.Names.Values.OrderBy(n=>n.Province.Value).ToArray(),
            restored.ProvincePresence!.Assignment.Names.Values.OrderBy(n=>n.Province.Value).ToArray());
        foreach(var owner in second.State.Civilizations.Civilizations)
        {
            Assert.NotEmpty(second.LearnedProvinceNames.For(owner));
            Assert.Equal(second.LearnedProvinceNames.For(owner).ToArray(),restored.LearnedProvinceNames.For(owner).ToArray());
            var expected=second.ReadPlayer(owner).Snapshot;
            var actual=restored.ReadPlayer(owner).Snapshot;
            Assert.Equal(expected.Tiles.Select(t=>(t.Tile,t.ProvinceName)).ToArray(),
                actual.Tiles.Select(t=>(t.Tile,t.ProvinceName)).ToArray());
            Assert.Equal(expected.Workers.Select(w=>(w.Worker,w.DisplayName)).ToArray(),
                actual.Workers.Select(w=>(w.Worker,w.DisplayName)).ToArray());
        }
        Assert.Equal(0UL,source.Current.Revision);
        Console.WriteLine($"GA_SUEF_LEARNED_NAMES_REPLAY turns={restored.State.Revision} names={restored.ProvincePresence.Assignment.Names.Count} matched=true");
    }
}
