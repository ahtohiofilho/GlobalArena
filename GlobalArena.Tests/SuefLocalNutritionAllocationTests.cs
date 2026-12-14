using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefLocalNutritionAllocationTests
{
    private readonly ITestOutputHelper _output;
    public SuefLocalNutritionAllocationTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void NativeOptInUsesNutritionObjectiveAndReplaysWhileHistoricalRecipeRemainsUnchanged()
    {
        // Reuse one geography. The historical recipe has a known first
        // affordable purchase at close 5 and known exact close-2 hash.
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,7,1U);
        var old=config.Start();
        old.Player.Advance();old.Player.Advance();
        Assert.Equal("C614DC7CADFD84D4E8B49585E5D504BBB895BD31F03B6452F176EC37BB9E3993",
            old.Session.LatestAccepted!.Hash.HexDigest);
        Assert.Null(old.Session.CurrentProvider.LocalNutritionAllocationBudget);
        var experimental=config with {Rules=config.Rules with {LocalNutritionAllocationBudget=100_000L}};
        var game=SuefNewGame.StartPrepared(old.Geography,experimental.Rules,experimental.Roster,
            experimental.Human,experimental.Ai);
        Assert.Equal(100_000L,game.Session.CurrentProvider.LocalNutritionAllocationBudget);
        var session=game.Session;var owner=config.Human;
        for(int i=0;i<5;i++) game.Player.Advance();
        Assert.True(game.Player.TryBuyWorker());
        game.Player.Advance();
        var opening=session.Current;var previous=session.LatestAccepted!;
        var provider=session.CurrentProvider;
        var people=opening.Workers.Workers.Where(w=>w.Owner==owner).OrderBy(w=>w.Id.Value).ToArray();
        Assert.Equal(2,people.Length);
        var node=people[0].TacticalTileId!.Value;
        Assert.All(people,w=>Assert.Equal(node,w.TacticalTileId!.Value));
        var demand=config.Rules.Settlement.Demand;
        var installed=SuefInstalledDemand.Project(opening,provider,provider.InventoryDemand!).Demand;
        var intensity=demand.Commodities.ToDictionary(i=>i,i=>
            demand.IntensityMicroPerWorker(Enum.GetValues<FoundationPhysicalDemandProfile>()[0],i));
        var scope=SuefLocalNutritionAllocation.Create(opening,provider.PrimaryProduction!,intensity,people,
            new HashSet<PhysicalWorkerId>(),installed,previous,100_000L);
        Assert.Contains(node,scope.Keys);
        Assert.Empty(SuefLocalNutritionAllocation.Create(opening,provider.PrimaryProduction!,intensity,people,
            new HashSet<PhysicalWorkerId>(),installed,previous,1L));
        Assert.Empty(SuefLocalNutritionAllocation.Create(opening,provider.PrimaryProduction!,intensity,people,
            new HashSet<PhysicalWorkerId>{people[0].Id},installed,previous,100_000L));
        var affected=SuefLocalEconomicEvents.AffectedNodes(previous).Concat(previous.Witness.MarketEventNodes)
            .Concat(previous.Witness.LogisticsEventNodes).ToHashSet();
        var signals=SuefMarketSignals.From(previous.Witness.Demand,previous.Witness.Supply,previous.Witness.Lines);
        var proposed=SuefIdleLocalAllocation.Plan(opening,provider.PrimaryProduction!,demand,
            new HashSet<PhysicalWorkerId>(),false,affected,signals,installed,previous,100_000L);
        var gross=SuefIdleLocalAllocation.Plan(opening,provider.PrimaryProduction!,demand,
            new HashSet<PhysicalWorkerId>(),false,affected,signals,installed);
        var ownProposed=proposed.Where(p=>p.Owner==owner).ToArray();
        var ownGross=gross.Where(p=>p.Owner==owner).ToArray();
        Assert.NotEmpty(ownProposed);
        Assert.False(ownProposed.SequenceEqual(ownGross));
        var expected=people.ToDictionary(w=>w.Id,w=>w.Commodity);
        foreach(var order in ownProposed) expected[order.Worker]=order.Commodity;
        var closed=game.Player.AdvanceWithReceipt().Publication;
        Assert.All(closed.State.Workers.Workers.Where(w=>w.Owner==owner),w=>
            Assert.Equal(expected[w.Id],w.Commodity));
        using var replay=new MemoryStream();
        SuefEconomicReplayArchive.Write(replay,session);
        var bytes=replay.ToArray();
        Assert.Throws<InvalidDataException>(()=>config.RestoreAcceptedPrepared(new MemoryStream(bytes),game.Geography));
        var restored=experimental.RestoreAcceptedPrepared(new MemoryStream(bytes),game.Geography);
        Assert.Equal(closed.Hash,restored.Session.LatestAccepted!.Hash);
        var resumed=SuefPlayerSession.RestoreContinuation(restored.Session,owner,experimental.Ai,
            game.Player.CaptureContinuation());
        // Explicit production retains precedence even if its objective is
        // different. Choose an actual viable non-incumbent crop.
        var worker=closed.State.Workers.Workers.First(w=>w.Owner==owner);
        var manual=game.Player.ProductionChoices(worker.Id).First(c=>
            c.Commodity!=worker.Commodity && c.Occupation==PhysicalWorkerOccupation.Agriculture);
        game.Player.QueueProduction(worker.Id,manual.Occupation,manual.Commodity);
        resumed.QueueProduction(worker.Id,manual.Occupation,manual.Commodity);
        var next=game.Player.AdvanceWithReceipt().Publication;
        var nextRestored=resumed.AdvanceWithReceipt().Publication;
        Assert.Equal(next.Hash,nextRestored.Hash);
        Assert.Equal(manual.Commodity,next.State.Workers.Workers.Single(w=>w.Id==worker.Id).Commodity);
        _output.WriteLine($"J6C3C1 RESULT seed=20261013 residents=2 nutrition_orders={ownProposed.Length} gross_orders={ownGross.Length} old_hash=true replay=true manual=true next_hash=true");
    }
}
