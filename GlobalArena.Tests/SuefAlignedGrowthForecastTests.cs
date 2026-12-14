using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefAlignedGrowthForecastTests
{
    private readonly ITestOutputHelper _output;
    public SuefAlignedGrowthForecastTests(ITestOutputHelper output)=>_output=output;
    private static CommodityId Item(uint id)=>new(id);

    [Fact]
    public void SharedNutritionObjectiveChangesExpectedReturnWithoutChangingHistoricalGross()
    {
        // Exact D5/D7 opening quotes and H; one producer with possible
        // purchase. Same demand, inherited H, receipt and maintenance law.
        var rows=Enumerable.Range(1,20).Select(i=>
        {
            ulong d=i<=2?1_000_000UL:i<=8?1_250_000UL:50_000UL;
            return new SuefLocalGrowthCommodity(Item((uint)i),d,0UL,d,i==4?1_693_350UL:0UL);
        }).ToArray();
        var choices=rows.Select(r=>new SuefLocalGrowthChoice(SuefLocalGrowthSurplus.Role(r.Item),
            r.Item,r.Item==Item(4)?1_303_990UL:r.Item==Item(3)?1_112_362UL:0UL)).ToArray();
        var parent=new PhysicalWorkerId(1UL);
        var child=new PhysicalWorkerId(2UL);
        var people=new[]{new SuefLocalGrowthResident(parent,Item(4),new BigInteger(1_298_592))};
        SuefLocalGrowthPopulationForecastResult? Read(bool aligned,long budget=1_000_000L)
            =>SuefLocalGrowthPopulationForecast.TryForecast(rows,choices,people,child,
                1_000_000UL,11UL,25UL,budget,aligned);
        var gross=Assert.IsType<SuefLocalGrowthPopulationForecastResult>(Read(false));
        var aligned=Assert.IsType<SuefLocalGrowthPopulationForecastResult>(Read(true));
        Assert.False(gross.NutritionAware);
        Assert.True(aligned.NutritionAware);
        Assert.True(gross.MaximumExpectedScaled<0);
        Assert.Equal(new BigInteger(3_835_370_796_600_000L),aligned.MinimumExpectedScaled);
        Assert.Equal(aligned.MinimumExpectedScaled,aligned.MaximumExpectedScaled);
        Assert.All(aligned.Cases,c=>Assert.Equal(parent,Assert.Single(c.Parents).Parent));
        Assert.True(aligned.WorkerEvaluationBudget>gross.WorkerEvaluationBudget);
        Assert.Null(Read(true,aligned.WorkerEvaluationBudget-1L));
        Assert.NotNull(Read(true,aligned.WorkerEvaluationBudget));
        var cost=GlobalArenaMoneyScale.FromMoneyMicro(1_000_000UL);
        FoundationEconomicOpportunityQuote Quote(BigInteger delta)=>new(
            FoundationEconomicOpportunityKind.DemographicGrowth,1UL,1_000_000UL,cost,BigInteger.Zero,delta);
        Assert.Null(FoundationEconomicOpportunityComparison.Choose(new[]{Quote(gross.MinimumExpectedScaled)},8_000_000UL,cost));
        Assert.NotNull(FoundationEconomicOpportunityComparison.Choose(new[]{Quote(aligned.MinimumExpectedScaled)},8_000_000UL,cost));
    }

    [Fact]
    public void NativeOptInForecastContainsObservedPurchaseVersusNoPurchaseNextClose()
    {
        // Historical seed A gives a known affordable human purchase at
        // close 5. Opt-in local objective; no artificial treasury balance.
        var original=SuefExperimentalStartup.Candidate(20261013UL,48,7,1U);
        var config=original with {Rules=original.Rules with {LocalNutritionAllocationBudget=100_000L}};
        var game=config.Start();
        var session=game.Session;
        var owner=config.Human;
        var demand=config.Rules.Settlement.Demand;
        for(int i=0;i<5;i++) game.Player.Advance();
        var opening=session.Current;
        var reading=SuefLocalPopulationShadow.Read(session,demand,owner,1_000_000L);
        Assert.Equal(SuefLocalPopulationEvidence.CompleteConditional,reading.Evidence);
        var forecast=Assert.IsType<SuefLocalGrowthPopulationForecastResult>(reading.Forecast);
        Assert.True(forecast.NutritionAware);
        var quote=Assert.IsType<FoundationEconomicOpportunityQuote>(reading.Quote);
        Assert.Equal(forecast.MinimumExpectedScaled,quote.IncrementalNetIncomePerTurnScaled);
        Assert.Equal(SuefLocalPopulationEvidence.WorkBudgetExceeded,
            SuefLocalPopulationShadow.Read(session,demand,owner,forecast.WorkerEvaluationBudget-1L).Evidence);
        Assert.Same(opening,session.Current);
        // Replay the common opening on the same prepared geography; two
        // branches, only the ordinary human purchase order differs.
        using var archive=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive,session);
        var restored=config.RestoreAcceptedPrepared(new MemoryStream(archive.ToArray()),game.Geography);
        var baseline=SuefPlayerSession.RestoreContinuation(restored.Session,owner,config.Ai,
            game.Player.CaptureContinuation());
        Assert.True(game.Player.TryBuyWorker());
        var buyClose=game.Player.AdvanceWithReceipt().Publication;
        var noBuyClose=baseline.AdvanceWithReceipt().Publication;
        Assert.Single(buyClose.Witness.GrowthReservations,r=>r.Owner==owner);
        Assert.DoesNotContain(noBuyClose.Witness.GrowthReservations,r=>r.Owner==owner);
        var afterBuy=game.Player.AdvanceWithReceipt().Publication;
        var afterNoBuy=baseline.AdvanceWithReceipt().Publication;
        foreach(var close in new[]{buyClose,noBuyClose,afterBuy,afterNoBuy})
        {
            var node=close.State.Workers.Workers.First(w=>w.Owner==owner).TacticalTileId!.Value;
            Assert.All(close.Witness.Lines.Where(l=>l.Seller==owner || l.Buyer==owner ||
                l.SourceTile==node || l.BuyerTile==node),l=>
            {
                Assert.Equal(owner,l.Seller);Assert.Equal(owner,l.Buyer);
                Assert.Equal(node,l.SourceTile);Assert.Equal(node,l.BuyerTile);
                Assert.True(l.PhysicalFreightScaled.IsZero && l.ExternalTollsScaled.IsZero);
            });
        }
        // Use canonical cash differences across the second close, which
        // contains no purchase or infrastructure debit on either branch.
        var actual=(afterBuy.State.Treasury.Get(owner).CashScaled-buyClose.State.Treasury.Get(owner).CashScaled)-
            (afterNoBuy.State.Treasury.Get(owner).CashScaled-noBuyClose.State.Treasury.Get(owner).CashScaled);
        Assert.InRange(actual,forecast.MinimumExpectedScaled,forecast.MaximumExpectedScaled);
        var later=SuefLocalPopulationShadow.Read(session,demand,owner,1_000_000L);
        Assert.Equal(SuefLocalPopulationEvidence.CompleteConditional,later.Evidence);
        var second=Assert.IsType<SuefLocalGrowthPopulationForecastResult>(later.Forecast);
        Assert.True(second.NutritionAware);
        Assert.All(second.Cases,c=>Assert.Equal(2,c.Parents.Count));
        Assert.Equal(1UL,session.Current.PurchasedDemography.Get(owner).PurchasedWorkers);
        _output.WriteLine($"J6C3C2 RESULT seed=20261013 shared_opening=5 actual_delta_scaled={actual} min_scaled={forecast.MinimumExpectedScaled} max_scaled={forecast.MaximumExpectedScaled} second_min_scaled={second.MinimumExpectedScaled} second_max_scaled={second.MaximumExpectedScaled} second_affordable={later.Quote is not null} aligned=true");
    }
}
