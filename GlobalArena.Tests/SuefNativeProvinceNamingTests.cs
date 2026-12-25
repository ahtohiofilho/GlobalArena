using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefNativeProvinceNamingTests
{
    [Fact]
    public void NativeG12NamesFollowAcceptedCivilianArrivalsAndReplay()
    {
        var config=SuefExperimentalStartup.Candidate(104729UL,48,7,1U);
        config=config with {World=config.World with {Regional=new GoldbergParameters(12,0)},
            Rules=config.Rules with {Time=config.Rules.Time with {EffortUnitsPerTurn=1_000_000U}}};
        var game=config.Start();
        var session=game.Session;
        var provider=session.CurrentProvider;
        var genesis=session.Current;
        var opening=session.ReadProvinceNaming();
        var history=opening.Presence!;
        Assert.NotNull(history);
        var expected=genesis.Workers.Workers.GroupBy(w=>history.ProvinceOf(w.TacticalTileId!.Value))
            .ToDictionary(g=>g.Key,g=>g.OrderBy(w=>w.Id.Value).First().Owner);
        Assert.Equal(expected.Count,history.Assignment.Names.Count);
        foreach(var row in expected)
            Assert.Equal(row.Value,history.Assignment.Names[row.Key].FirstOwner);

        var none=Array.Empty<SuefFounderStep>();
        session.Advance(none);
        var occupied=session.Current.Workers.Workers.Select(w=>w.TacticalTileId!.Value).ToHashSet();
        var choices=session.Current.Workers.Workers.SelectMany(w=>
            session.KnownGroundCrossings(w.Owner).Where(c=>c.A==w.TacticalTileId||c.B==w.TacticalTileId)
                .Select(c=>new SuefFounderStep(w.Owner,w.Id,w.TacticalTileId!.Value,
                    c.A==w.TacticalTileId?c.B:c.A)))
            .Where(step=>!occupied.Contains(step.Target)&&!expected.ContainsKey(history.ProvinceOf(step.Target)))
            .OrderBy(step=>step.Worker.Value).ThenBy(step=>step.Target.FineStrategicCellId.Value).ToArray();
        Assert.NotEmpty(choices);
        var move=choices[0];var province=history.ProvinceOf(move.Target);
        // A revealed destination does not name a province.
        Assert.False(session.ReadProvinceNaming().Presence!.Assignment.Names.ContainsKey(province));
        var close=session.Advance(new[]{move});
        Assert.Contains(close.Witness.MotionEvents,e=>e.Kind==SuefCalendarMotionKind.Arrive&&e.Step==move);
        var named=session.ReadProvinceNaming();
        Assert.Equal(expected.Count+1,named.Presence!.Assignment.Names.Count);
        Assert.Equal(move.Owner,named.Presence.Assignment.Names[province].FirstOwner);
        Assert.True(named.Learned.Knows(move.Owner,province));
        Assert.False(history.Assignment.Names.ContainsKey(province));
        Assert.Same(named.Presence,session.ReadProvinceNaming().Presence);
        foreach(var row in history.Assignment.Names)
            Assert.Equal(row.Value,named.Presence.Assignment.Names[row.Key]);

        using var archive=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive,session);archive.Position=0;
        var restored=SuefEconomicReplayArchive.Read(archive,game.Geography,config.Rules.Time,provider,
            config.Rules.Settlement,config.Rules.Cycle);
        Assert.Equal(close.Hash,new CanonicalWorldStateHasher().Compute(restored.Current));
        var rebuilt=restored.ReadProvinceNaming();
        Assert.Equal(named.Presence.Assignment.Names.Values.OrderBy(n=>n.Province.Value).ToArray(),
            rebuilt.Presence!.Assignment.Names.Values.OrderBy(n=>n.Province.Value).ToArray());
        foreach(var owner in config.Roster.Civilizations)
        {
            Assert.Equal(named.Learned.For(owner).ToArray(),rebuilt.Learned.For(owner).ToArray());
        }
        var snapshot=new SuefPlayerSession(session,config.Human,config.Ai).Snapshot();
        Assert.All(snapshot.Tiles,t=>Assert.Equal(named.Learned.Read(config.Human,
            named.Presence.ProvinceOf(t.Tile),named.Presence.Assignment),t.ProvinceName));
        Console.WriteLine($"GA_NATIVE_CIVILIAN_NAMES founders={expected.Count} final={named.Presence.Assignment.Names.Count} replay=true");
    }
}
