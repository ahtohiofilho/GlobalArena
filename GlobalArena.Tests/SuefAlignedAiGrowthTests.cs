using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefAlignedAiGrowthTests
{
    private readonly ITestOutputHelper _output;
    public SuefAlignedAiGrowthTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void ExplicitV4UsesActualAlignedAiPurchasesAndRestoresContinuation()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,7,4U);
        var game=config.Start();
        var session=game.Session;
        int evaluated=0,purchases=0,refusals=0,repeated=0;
        void Observe(SuefAiGrowthTurnReceipt receipt,WorldState opening)
        {
            foreach(var row in receipt.Decisions)
            {
                var assessment=row.Result.Assessment;
                if(assessment?.Evidence!=SuefAiGrowthEvidence.CompleteConditional) continue;
                evaluated++;
                var forecast=Assert.IsType<SuefLocalGrowthPopulationForecastResult>(assessment.PopulationForecast);
                Assert.True(forecast.NutritionAware);
                Assert.Equal(SuefLocalPopulationEvidence.CompleteConditional,assessment.PopulationEvidence);
                var quote=Assert.IsType<FoundationEconomicOpportunityQuote>(assessment.GrowthQuote);
                Assert.Equal(forecast.MinimumExpectedScaled,quote.IncrementalNetIncomePerTurnScaled);
                var prior=opening.PurchasedDemography.Get(row.Owner).PurchasedWorkers;
                var price=config.Rules.Growth.QuoteBatchWithinBudget(opening.PurchasedDemography.Get(row.Owner),1UL,
                    BigInteger.Max(BigInteger.Zero,opening.Treasury.Get(row.Owner).CashScaled)/
                    GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
                Assert.NotNull(price);
                Assert.Equal(price!.Value*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro,quote.UpfrontMoneyScaled);
                var score=FoundationEconomicOpportunityComparison.Evaluate(quote,8_000_000UL);
                var reservations=receipt.Publication.Witness.GrowthReservations.Where(r=>r.Owner==row.Owner).ToArray();
                if(score.IncrementalMoneyNumerator.Sign>0)
                {
                    Assert.NotNull(assessment.PurchaseDraft);
                    Assert.Single(reservations);
                    Assert.Single(reservations[0].Parents);
                    Assert.Equal(prior+1UL,session.Current.PurchasedDemography.Get(row.Owner).PurchasedWorkers);
                    purchases++;
                    if(prior>0UL) repeated++;
                }
                else
                {
                    Assert.Null(assessment.PurchaseDraft);
                    Assert.Empty(reservations);
                    Assert.Equal(prior,session.Current.PurchasedDemography.Get(row.Owner).PurchasedWorkers);
                    refusals++;
                }
            }
            Assert.All(receipt.Publication.Witness.GrowthReservations,reservation=>
                Assert.Contains(receipt.Decisions,d=>d.Owner==reservation.Owner &&
                    d.Result.Assessment?.PurchaseDraft is not null));
        }
        for(int turn=0;turn<7;turn++)
        {
            var opening=session.Current;
            Observe(game.Player.AdvanceWithReceipt(),opening);
        }
        // Native evidence, not injected cash, subsidy or forced birth.
        // If the seed never buys, report the genuine failure to establish
        // a positive case; do not weaken the admission criterion.
        Assert.True(evaluated>0);
        Assert.True(purchases>0);
        Assert.Equal(evaluated,purchases+refusals);
        using var replay=new MemoryStream();
        SuefEconomicReplayArchive.Write(replay,session);
        using var intent=new MemoryStream();
        SuefPlayerContinuationArchive.Write(intent,config.World.Physical,game.Player.CaptureContinuation());
        using var envelope=new MemoryStream();
        SuefCandidateSaveFile.Write(envelope,new SuefCandidateRecipe(20261013UL,48,7,4U),
            replay.ToArray(),intent.ToArray());
        envelope.Position=0;
        var payload=SuefCandidateSaveFile.Read(envelope);
        var oldConfig=SuefExperimentalStartup.Candidate(20261013UL,48,7,3U);
        Assert.Throws<InvalidDataException>(()=>oldConfig.RestoreAcceptedPrepared(new MemoryStream(payload.Replay),game.Geography));
        var restored=payload.Recipe.Compose().RestoreAcceptedPrepared(new MemoryStream(payload.Replay),game.Geography);
        Assert.Equal(session.LatestAccepted!.Hash,restored.Session.LatestAccepted!.Hash);
        var resumed=SuefPlayerSession.RestoreContinuation(restored.Session,config.Human,config.Ai,
            SuefPlayerContinuationArchive.Read(new MemoryStream(payload.Continuation),config.World.Physical));
        var before=session.Current;
        var next=game.Player.AdvanceWithReceipt();
        var replayed=resumed.AdvanceWithReceipt();
        Observe(next,before);
        Assert.Equal(next.Publication.Hash,replayed.Publication.Hash);
        Assert.Equal(next.Decisions.Select(d=>(d.Owner,d.Result.Triggers,d.Result.Assessment?.Evidence,
            d.Result.Assessment?.GrowthQuote)).ToArray(),
            replayed.Decisions.Select(d=>(d.Owner,d.Result.Triggers,d.Result.Assessment?.Evidence,
            d.Result.Assessment?.GrowthQuote)).ToArray());
        // An explicit human order invalidates the experimental shared scope.
        var human=session.Current.Workers.Workers.First(w=>w.Owner==config.Human);
        var manual=game.Player.ProductionChoices(human.Id).First(c=>c.Commodity!=human.Commodity &&
            c.Occupation==PhysicalWorkerOccupation.Agriculture);
        game.Player.QueueProduction(human.Id,manual.Occupation,manual.Commodity);
        var deferred=game.Player.AdvanceWithReceipt();
        Assert.Empty(deferred.Decisions);
        Assert.Empty(deferred.Publication.Witness.GrowthReservations);
        Assert.Equal(config.Ai.Select(r=>r.Owner).OrderBy(o=>o.Value).ToArray(),deferred.DeferredOwners.ToArray());
        Assert.Equal(manual.Commodity,session.Current.Workers.Workers.Single(w=>w.Id==human.Id).Commodity);
        Assert.Equal(evaluated,purchases+refusals);
        _output.WriteLine($"J6C3C3A RESULT seed=20261013 recipe=4 turns=8 evaluated={evaluated} purchases={purchases} refusals={refusals} repeated={repeated} next_hash=true explicit_deferral=true");
    }
}
