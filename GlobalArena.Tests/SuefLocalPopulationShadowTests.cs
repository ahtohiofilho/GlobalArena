using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefLocalPopulationShadowTests
{
    private readonly ITestOutputHelper _output;
    public SuefLocalPopulationShadowTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void NativePurchasedPopulationIsReadWithoutPublishingOrChangingAi()
    {
        // Historical V1 seed A has an observed affordable first purchase
        // at close 5. Use an ordinary human order, not injected cash or birth.
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,7,1U);
        var game=config.Start();
        var session=game.Session;
        var owner=config.Human;
        SuefLocalPopulationReading Read(long budget=1000L)=>SuefLocalPopulationShadow.Read(
            session,config.Rules.Settlement.Demand,owner,budget);
        Assert.Equal(SuefLocalPopulationEvidence.NoAcceptedClose,Read().Evidence);
        for(int turn=0;turn<5;turn++) game.Player.Advance();
        var single=Read();
        Assert.Equal(SuefLocalPopulationEvidence.CompleteConditional,single.Evidence);
        var first=Assert.IsType<FoundationEconomicOpportunityQuote>(single.Quote);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(1_000_000UL),first.UpfrontMoneyScaled);
        Assert.True(game.Player.TryBuyWorker());
        var purchase=game.Player.AdvanceWithReceipt().Publication;
        var reservation=Assert.Single(purchase.Witness.GrowthReservations,r=>r.Owner==owner);
        Assert.Single(reservation.Parents);
        Assert.Equal(1UL,session.Current.PurchasedDemography.Get(owner).PurchasedWorkers);
        // Newborn has no preceding full productive presence: do not invent it.
        Assert.Equal(SuefLocalPopulationEvidence.NonStationaryEvidence,Read().Evidence);
        game.Player.Advance();
        var opening=session.Current;
        var accepted=session.LatestAccepted;
        var continuation=game.Player.CaptureContinuation();
        var people=opening.Workers.Workers.Where(w=>w.Owner==owner).OrderBy(w=>w.Id.Value).ToArray();
        Assert.Equal(2,people.Length);
        var reading=Read();
        Assert.Equal(SuefLocalPopulationEvidence.CompleteConditional,reading.Evidence);
        var forecast=Assert.IsType<SuefLocalGrowthPopulationForecastResult>(reading.Forecast);
        Assert.Equal(3,forecast.Cases.Count);
        foreach(var c in forecast.Cases)
            Assert.Equal(people.Select(w=>w.Id).ToArray(),c.Parents.Select(p=>p.Parent).ToArray());
        Assert.Equal(SuefLocalPopulationEvidence.WorkBudgetExceeded,Read(forecast.WorkerEvaluationBudget-1L).Evidence);
        Assert.Null(Read(forecast.WorkerEvaluationBudget-1L).Forecast);
        var again=Read(forecast.WorkerEvaluationBudget);
        Assert.Equal(forecast.MinimumExpectedScaled,again.Forecast!.MinimumExpectedScaled);
        Assert.Equal(forecast.MaximumExpectedScaled,again.Forecast.MaximumExpectedScaled);
        var cash=opening.Treasury.Get(owner).CashScaled;
        var nextCost=GlobalArenaMoneyScale.FromMoneyMicro(2_000_000UL);
        if(cash>=nextCost)
        {
            var quote=Assert.IsType<FoundationEconomicOpportunityQuote>(reading.Quote);
            Assert.Equal(nextCost,quote.UpfrontMoneyScaled);
            Assert.Equal(forecast.MinimumExpectedScaled,quote.IncrementalNetIncomePerTurnScaled);
        }
        else Assert.Null(reading.Quote);
        Assert.Same(opening,session.Current);
        Assert.Same(accepted,session.LatestAccepted);
        Assert.Equal(7,session.Accepted.Count);
        Assert.Equal(continuation.OpeningHash,game.Player.CaptureContinuation().OpeningHash);
        Assert.Equal(1UL,opening.PurchasedDemography.Get(owner).PurchasedWorkers);
        _output.WriteLine($"J6C2C3B RESULT seed=20261013 recipe=1 turns=7 residents={people.Length} cases={forecast.Cases.Count} work={forecast.WorkerEvaluationBudget} min_scaled={forecast.MinimumExpectedScaled} max_scaled={forecast.MaximumExpectedScaled} cash_scaled={cash} second_cost_scaled={nextCost} second_affordable={reading.Quote is not null} unchanged=true");
    }
}
