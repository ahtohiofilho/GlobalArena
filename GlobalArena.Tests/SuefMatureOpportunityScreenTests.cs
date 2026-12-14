using System.Diagnostics;
using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

// A deterministic discovery diagnostic, not an automated investment order.
// Validate the top screened candidate and an independent first-in-order control.
public sealed class SuefMatureOpportunityScreenTests
{
    private readonly ITestOutputHelper _output;
    public SuefMatureOpportunityScreenTests(ITestOutputHelper output)=>_output=output;
    private sealed record Candidate(int Ordinal,SuefFounderStep Step,FoundationProductiveTarget Target,
        ulong Ground,ulong Productive,int Turns,BigInteger[] Forecast)
    {
        internal BigInteger BestExpansion=>Forecast.Skip(1).Max();
    }

    private static BigInteger[] Vector(SuefAdjacentColonizationTrajectory t)=>new BigInteger[]{
        0,t.IncrementalOperatingResultScaled!.Value,t.LogisticsCashDeltaAgainstStayScaled!.Value,
        t.ProductiveCashDeltaAgainstStayScaled!.Value,t.CombinedCashDeltaAgainstStayScaled!.Value};
    private static BigInteger[] Vector(SuefColonizationCombinedComparison t)=>new BigInteger[]{
        0,t.Bare.IncrementalClosingCashScaled,t.Logistics.IncrementalCashAgainstStayScaled,
        t.Productive.IncrementalCashAgainstStayScaled,t.IncrementalCashAgainstStayScaled};
    private static int Best(BigInteger[] values)=>Enumerable.Range(0,values.Length)
        .OrderByDescending(i=>values[i]).ThenBy(i=>i).First();

    [Fact]
    public void ScreenLargerNativePopulationAtCommonHorizonAndValidateTopAndControl()
    {
        const int maxDestinations=2,targetPopulation=4,latestPurchaseOpening=24;
        var profiles=new[]{(Ground:100_000UL,Productive:100_000UL,Turns:8),
            (Ground:500_000UL,Productive:100_000UL,Turns:8),
            (Ground:100_000UL,Productive:500_000UL,Turns:8)};
        int screened=0,complete=0,refused=0,positiveForecasts=0,validated=0,positiveNative=0,
            falsePositive=0,falseNegative=0,correct=0,worldsComplete=0,
            forecastInvestmentImprovement=0,nativeInvestmentImprovement=0,
            investmentFalsePositive=0,investmentFalseNegative=0,pairAgreements=0;
        BigInteger maxRegret=BigInteger.Zero;
        foreach(ulong seed in new[]{20261014UL,20261015UL})
        {
            var config=SuefExperimentalStartup.Candidate(seed,48,7,4U);
            var game=config.Start();var session=game.Session;var owner=config.Human;
            int Population()=>session.Current.Workers.Workers.Count(w=>w.Owner==owner);
            for(int i=0;i<5;i++)game.Player.Advance();
            int admitted=0;
            while(Population()<targetPopulation && session.Current.Revision<=(ulong)latestPurchaseOpening)
            {
                if(game.Player.TryBuyWorker())admitted++;
                game.Player.Advance();
            }
            if(Population()>=3){game.Player.Advance();game.Player.Advance();}
            var opening=session.Current;var accepted=session.LatestAccepted;
            int count=session.Accepted.Count;
            var workers=opening.Workers.Workers.Where(w=>w.Owner==owner).OrderBy(w=>w.Id.Value).ToArray();
            string worldKey=$"seed={seed} population={workers.Length} admitted_purchases={admitted} opening={opening.Revision} cash_scaled={opening.Treasury.Get(owner).CashScaled} items={string.Join(",",workers.Select(w=>w.Commodity.Value))}";
            if(workers.Length is <3 or >targetPopulation || workers[^1].TacticalTileId is not { } origin ||
                workers.Any(w=>w.TacticalTileId!=origin || w.Activity!=PhysicalWorkerActivity.Producing))
            {
                _output.WriteLine($"J6C4E5B WORLD {worldKey} status=NoLargerStationaryNucleus screened=0 complete=0 refused=0 validated=0");
                continue;
            }
            var surface=game.Geography.Surface;var topology=surface.Source.World.PhysicalTopology;
            var destinations=new List<PhysicalTacticalTileId>();
            foreach(var n in topology.Cells[checked((int)origin.FineStrategicCellId.Value-1)].AdjacentCellIds
                .Where(n=>surface.SurfaceAt(n)==FoundationFineSurfaceKind.Land).OrderBy(n=>n.Value))
            {
                var candidate=new PhysicalTacticalTileId(topology.Parameters,n);
                try {game.Player.QueueMove(workers[^1].Id,candidate);}
                catch(ArgumentException){continue;}
                Assert.True(game.Player.CancelMove(workers[^1].Id));
                destinations.Add(candidate);
                if(destinations.Count==maxDestinations)break;
            }
            var primary=session.CurrentProvider.PrimaryProduction!;
            var candidates=new List<Candidate>();
            int ordinal=0,worldRefused=0,worldPositive=0,worldValidated=0;
            var timer=Stopwatch.StartNew();
            foreach(var destination in destinations)
            foreach(var activity in Enum.GetValues<FoundationProductiveActivity>().OrderBy(a=>a))
            {
                var target=new FoundationProductiveTarget(destination,activity);
                if(!primary.SupportsTarget(target))continue;
                var step=new SuefFounderStep(owner,workers[^1].Id,origin,destination);
                foreach(var profile in profiles)
                {
                    ordinal++;screened++;
                    long allocationBound=SuefAdjacentAllocationShadow.RequiredEvaluations(workers.Length,profile.Turns);
                    long lotBound=5L*profile.Turns*20*2;
                    var reading=session.EstimateAdjacentColonizationWithCombined(step,workers[0].Id,target,
                        profile.Ground,profile.Productive,profile.Turns,100_000L,BigInteger.Zero,allocationBound,lotBound);
                    string key=$"seed={seed} ordinal={ordinal} destination={destination.FineStrategicCellId.Value} activity={activity} turns={profile.Turns} ground={profile.Ground} productive={profile.Productive}";
                    if(reading.Evidence!=SuefAdjacentEstimateEvidence.CompleteConditional)
                    {
                        refused++;worldRefused++;
                        Assert.Null(reading.Combined);
                        _output.WriteLine($"J6C4E5B SCREEN {key} status={reading.Evidence}");
                        continue;
                    }
                    Assert.True(reading.SequentialMarket);Assert.True(reading.AllocationShadow);
                    Assert.True(reading.SequentialLots<=lotBound);
                    Assert.True(reading.AllocationEvaluations<=allocationBound);
                    var forecast=Vector(reading);
                    var c=new Candidate(ordinal,step,target,profile.Ground,profile.Productive,profile.Turns,forecast);
                    candidates.Add(c);complete++;
                    if(c.BestExpansion.Sign>0){positiveForecasts++;worldPositive++;}
                    if(forecast.Skip(2).Max()>forecast[1])forecastInvestmentImprovement++;
                    _output.WriteLine($"J6C4E5B SCREEN {key} status=CompleteConditional estimate={string.Join(",",forecast)}");
                }
            }
            timer.Stop();
            double screenMs=timer.Elapsed.TotalMilliseconds;
            if(candidates.Count>0)
            {
                worldsComplete++;
                // All profiles share eight closes. No averaging across
                // horizons, no optimization or assumption of terminal value.
                var top=candidates.OrderByDescending(c=>c.BestExpansion).ThenBy(c=>c.Ordinal).First();
                var control=candidates.Where(c=>c.Ordinal!=top.Ordinal).OrderBy(c=>c.Ordinal).FirstOrDefault();
                foreach(var selected in new[]{top,control}.OfType<Candidate>())
                {
                    timer.Restart();
                    var native=session.CompareAdjacentColonizationWithCombined(selected.Step,workers[0].Id,
                        selected.Target,selected.Ground,selected.Productive,selected.Turns,BigInteger.Zero);
                    timer.Stop();
                    var actual=Vector(native);int predicted=Best(selected.Forecast),best=Best(actual);
                    long allocationBound=SuefAdjacentAllocationShadow.RequiredEvaluations(workers.Length,selected.Turns);
                    long lotBound=5L*selected.Turns*20*2;
                    var fixedSequential=session.EstimateAdjacentColonizationWithCombined(selected.Step,workers[0].Id,
                        selected.Target,selected.Ground,selected.Productive,selected.Turns,100_000L,BigInteger.Zero,0L,lotBound);
                    var adaptive=session.EstimateAdjacentColonizationWithCombined(selected.Step,workers[0].Id,
                        selected.Target,selected.Ground,selected.Productive,selected.Turns,100_000L,BigInteger.Zero,allocationBound,lotBound);
                    Assert.Equal(selected.Forecast,Vector(adaptive));
                    // Explicit zero reserve and zero stress are diagnostic controls.
                    var decision=SuefAdjacentDecisionEvidence.Read(fixedSequential,adaptive,BigInteger.Zero,BigInteger.Zero);
                    long stayBound=(long)SuefAdjacentStayNutritionPlan.RequiredWork(workers.Length,20,selected.Turns);
                    var insufficient=session.EstimateAdjacentColonizationWithCombined(selected.Step,workers[0].Id,
                        selected.Target,selected.Ground,selected.Productive,selected.Turns,100_000L,BigInteger.Zero,
                        allocationBound,lotBound,stayBound-1);
                    Assert.Equal(SuefAdjacentEstimateEvidence.WorkBudgetExceeded,insufficient.Evidence);
                    var refined=session.EstimateAdjacentColonizationWithCombined(selected.Step,workers[0].Id,
                        selected.Target,selected.Ground,selected.Productive,selected.Turns,100_000L,BigInteger.Zero,
                        allocationBound,lotBound,stayBound);
                    Assert.Equal(SuefAdjacentEstimateEvidence.CompleteConditional,refined.Evidence);
                    Assert.Equal(stayBound,refined.StayNutritionWorkBound);
                    Assert.InRange(refined.StayNutritionWork,0L,stayBound);
                    var stayError=adaptive.Stay!.OperatingResultScaled-native.Bare.Stay.OperatingResultScaled;
                    var refinedError=refined.Stay!.OperatingResultScaled-native.Bare.Stay.OperatingResultScaled;
                    var oldArms=new[]{adaptive.Expand!,adaptive.Logistics!,adaptive.Productive!,adaptive.Combined!};
                    var newArms=new[]{refined.Expand!,refined.Logistics!,refined.Productive!,refined.Combined!};
                    for(int arm=0;arm<oldArms.Length;arm++)
                    {
                        Assert.Equal(oldArms[arm].OperatingResultScaled,newArms[arm].OperatingResultScaled);
                        Assert.Equal(oldArms[arm].Turns.SelectMany(t=>t.Workers).ToArray(),
                            newArms[arm].Turns.SelectMany(t=>t.Workers).ToArray());
                    }
                    int occupationDifferences=0;
                    for(int turn=0;turn<selected.Turns;turn++)
                    {
                        var expected=native.Bare.Stay.Turns[turn];
                        var projected=refined.Stay.Turns[turn];
                        int differences=projected.Workers.Count(w=>w.ProjectedItem!=expected.Workers.Single(n=>n.Worker==w.Worker).Item);
                        occupationDifferences+=differences;
                        _output.WriteLine($"J6C4E5D TURN seed={seed} ordinal={selected.Ordinal} turn={turn+1} native_op={expected.Economy.ObservedOperatingResultScaled} fixed_op={adaptive.Stay.Turns[turn].Market.OperatingResultScaled} refined_op={projected.Market.OperatingResultScaled} occupation_differences={differences} work={projected.StayNutritionWork}");
                    }
                    var refinedVector=Vector(refined);
                    Assert.Equal(selected.Forecast[1]+stayError-refinedError,refinedVector[1]);
                    _output.WriteLine($"J6C4E5D CASE seed={seed} ordinal={selected.Ordinal} fixed_stay_error_scaled={stayError} refined_stay_error_scaled={refinedError} occupation_differences={occupationDifferences} refined_best={Best(refinedVector)} regret_scaled={actual[best]-actual[Best(refinedVector)]} work={refined.StayNutritionWork} bound={stayBound} expansion_unchanged=true");
                    var bareError=adaptive.Expand!.OperatingResultScaled-native.Bare.Expand.OperatingResultScaled;
                    var groundError=adaptive.LogisticsCashDeltaAgainstStayScaled!.Value-actual[2]+stayError;
                    var productiveError=adaptive.ProductiveCashDeltaAgainstStayScaled!.Value-actual[3]+stayError;
                    var combinedError=adaptive.CombinedCashDeltaAgainstStayScaled!.Value-actual[4]+stayError;
                    Assert.Equal(selected.Forecast[1]-actual[1],bareError-stayError);
                    if(fixedSequential.Evidence==SuefAdjacentEstimateEvidence.CompleteConditional)
                    {
                        Assert.Throws<ArgumentException>(()=>SuefAdjacentDecisionEvidence.Read(
                            fixedSequential with { Identity=null },adaptive,BigInteger.Zero,BigInteger.Zero));
                    }
                    var decisionIndex=(int)(decision.Candidate??SuefAdjacentDecisionArm.Stay);
                    var decisionRegret=actual[best]-actual[decisionIndex];
                    _output.WriteLine($"J6C4E5C CASE seed={seed} ordinal={selected.Ordinal} status={decision.Status} candidate={decisionIndex} decision_regret_scaled={decisionRegret} investment_improves_bare={decision.InvestmentImprovesBare} stay_error_scaled={stayError} bare_error_scaled={bareError} ground_error_scaled={groundError} productive_error_scaled={productiveError} combined_error_scaled={combinedError} fixed_status={fixedSequential.Evidence}");
                    var regret=actual[best]-actual[predicted];
                    bool forecastPositive=selected.BestExpansion.Sign>0,realPositive=actual.Skip(1).Max().Sign>0;
                    if(realPositive)positiveNative++;
                    bool forecastInvestment=selected.Forecast.Skip(2).Max()>selected.Forecast[1];
                    bool realInvestment=actual.Skip(2).Max()>actual[1];
                    if(realInvestment)nativeInvestmentImprovement++;
                    if(forecastInvestment && !realInvestment)investmentFalsePositive++;
                    if(!forecastInvestment && realInvestment)investmentFalseNegative++;
                    int pairs=0;
                    for(int i=0;i<actual.Length;i++)for(int j=i+1;j<actual.Length;j++)
                        if((selected.Forecast[i]-selected.Forecast[j]).Sign==(actual[i]-actual[j]).Sign)pairs++;
                    pairAgreements+=pairs;
                    if(forecastPositive && !realPositive)falsePositive++;
                    if(!forecastPositive && realPositive)falseNegative++;
                    if(regret.IsZero)correct++;
                    maxRegret=BigInteger.Max(maxRegret,regret);
                    validated++;worldValidated++;
                    _output.WriteLine(FormattableString.Invariant(
                        $"J6C4E5B EXACT seed={seed} ordinal={selected.Ordinal} role={(selected.Ordinal==top.Ordinal?"top":"control")} turns={selected.Turns} estimate={string.Join(",",selected.Forecast)} actual={string.Join(",",actual)} predicted_best={predicted} actual_best={best} forecast_positive={forecastPositive} native_positive={realPositive} forecast_investment_improvement={forecastInvestment} native_investment_improvement={realInvestment} pair_agreements={pairs} regret_scaled={regret} native_ms={timer.Elapsed.TotalMilliseconds:F3}"));
                }
            }
            Assert.Same(opening,session.Current);Assert.Same(accepted,session.LatestAccepted);
            Assert.Equal(count,session.Accepted.Count);
            Assert.Equal(ordinal,candidates.Count+worldRefused);
            _output.WriteLine(FormattableString.Invariant(
                $"J6C4E5B WORLD {worldKey} status=Screened destinations={destinations.Count} screened={ordinal} complete={candidates.Count} refused={worldRefused} positive_forecasts={worldPositive} validated={worldValidated} screen_ms={screenMs:F3}"));
        }
        Assert.InRange(validated,worldsComplete,2*worldsComplete);
        Assert.InRange(worldsComplete,0,2);
        Assert.Equal(screened,complete+refused);
        _output.WriteLine($"J6C4E5B RESULT worlds=2 screened={screened} complete={complete} refused={refused} positive_forecasts={positiveForecasts} exact_validated={validated} native_positive={positiveNative} false_positive={falsePositive} false_negative={falseNegative} best_correct={correct} pair_agreements={pairAgreements} pair_total={10*validated} forecast_investment_improvement={forecastInvestmentImprovement} native_investment_improvement={nativeInvestmentImprovement} investment_false_positive={investmentFalsePositive} investment_false_negative={investmentFalseNegative} worlds_complete={worldsComplete} max_regret_scaled={maxRegret} unchanged=true");
    }
}
