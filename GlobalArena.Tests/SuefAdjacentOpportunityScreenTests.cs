using System.Diagnostics;
using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

// A deterministic discovery diagnostic, not an automated investment order.
// Validate the top screened candidate and an independent first-in-order control.
public sealed class SuefAdjacentOpportunityScreenTests
{
    private readonly ITestOutputHelper _output;
    public SuefAdjacentOpportunityScreenTests(ITestOutputHelper output)=>_output=output;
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
    public void ScreenKnownAdjacentDestinationsAndValidateTopAndIndependentControl()
    {
        const int maxDestinations=3;
        var profiles=new[]{(Ground:100_000UL,Productive:100_000UL,Turns:4),
            (Ground:300_000UL,Productive:100_000UL,Turns:8)};
        int screened=0,complete=0,refused=0,positiveForecasts=0,validated=0,positiveNative=0,
            falsePositive=0,falseNegative=0,correct=0;
        BigInteger maxRegret=BigInteger.Zero;
        foreach(ulong seed in new[]{20261014UL,20261015UL})
        {
            var config=SuefExperimentalStartup.Candidate(seed,48,7,4U);
            var game=config.Start();var session=game.Session;var owner=config.Human;
            for(int i=0;i<5;i++)game.Player.Advance();
            bool bought=game.Player.TryBuyWorker();
            for(int i=0;i<3 && !bought;i++)
            {game.Player.Advance();bought=game.Player.TryBuyWorker();}
            if(bought){game.Player.Advance();game.Player.Advance();}
            var opening=session.Current;var accepted=session.LatestAccepted;
            int count=session.Accepted.Count;
            var workers=opening.Workers.Workers.Where(w=>w.Owner==owner).OrderBy(w=>w.Id.Value).ToArray();
            if(!bought || workers.Length!=2 || workers[1].TacticalTileId is not { } origin ||
                workers[0].TacticalTileId!=origin || workers.Any(w=>w.Activity!=PhysicalWorkerActivity.Producing))
            {
                _output.WriteLine($"J6C4E5A WORLD seed={seed} status=NoStationarySourcePair screened=0 complete=0 validated=0");
                continue;
            }
            var surface=game.Geography.Surface;var topology=surface.Source.World.PhysicalTopology;
            var destinations=new List<PhysicalTacticalTileId>();
            foreach(var n in topology.Cells[checked((int)origin.FineStrategicCellId.Value-1)].AdjacentCellIds
                .Where(n=>surface.SurfaceAt(n)==FoundationFineSurfaceKind.Land).OrderBy(n=>n.Value))
            {
                var candidate=new PhysicalTacticalTileId(topology.Parameters,n);
                try {game.Player.QueueMove(workers[1].Id,candidate);}
                catch(ArgumentException){continue;}
                Assert.True(game.Player.CancelMove(workers[1].Id));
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
                var step=new SuefFounderStep(owner,workers[1].Id,origin,destination);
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
                        _output.WriteLine($"J6C4E5A SCREEN {key} status={reading.Evidence}");
                        continue;
                    }
                    Assert.True(reading.SequentialMarket);Assert.True(reading.AllocationShadow);
                    Assert.True(reading.SequentialLots<=lotBound);
                    Assert.True(reading.AllocationEvaluations<=allocationBound);
                    var forecast=Vector(reading);
                    var c=new Candidate(ordinal,step,target,profile.Ground,profile.Productive,profile.Turns,forecast);
                    candidates.Add(c);complete++;
                    if(c.BestExpansion.Sign>0){positiveForecasts++;worldPositive++;}
                    _output.WriteLine($"J6C4E5A SCREEN {key} status=CompleteConditional estimate={string.Join(",",forecast)}");
                }
            }
            timer.Stop();
            double screenMs=timer.Elapsed.TotalMilliseconds;
            if(candidates.Count>0)
            {
                // Compare like horizons by normalizing net cash over the
                // horizon only for shortlist ranking; each exact comparison
                // uses its own full horizon, including stay.
                var top=candidates.OrderByDescending(c=>c.BestExpansion*8/c.Turns).ThenBy(c=>c.Ordinal).First();
                var control=candidates.Where(c=>c.Ordinal!=top.Ordinal).OrderBy(c=>c.Ordinal).FirstOrDefault();
                foreach(var selected in new[]{top,control}.OfType<Candidate>())
                {
                    timer.Restart();
                    var native=session.CompareAdjacentColonizationWithCombined(selected.Step,workers[0].Id,
                        selected.Target,selected.Ground,selected.Productive,selected.Turns,BigInteger.Zero);
                    timer.Stop();
                    var actual=Vector(native);int predicted=Best(selected.Forecast),best=Best(actual);
                    var regret=actual[best]-actual[predicted];
                    bool forecastPositive=selected.BestExpansion.Sign>0,realPositive=actual.Skip(1).Max().Sign>0;
                    if(realPositive)positiveNative++;
                    if(forecastPositive && !realPositive)falsePositive++;
                    if(!forecastPositive && realPositive)falseNegative++;
                    if(regret.IsZero)correct++;
                    maxRegret=BigInteger.Max(maxRegret,regret);
                    validated++;worldValidated++;
                    _output.WriteLine(FormattableString.Invariant(
                        $"J6C4E5A EXACT seed={seed} ordinal={selected.Ordinal} role={(selected.Ordinal==top.Ordinal?"top":"control")} turns={selected.Turns} estimate={string.Join(",",selected.Forecast)} actual={string.Join(",",actual)} predicted_best={predicted} actual_best={best} forecast_positive={forecastPositive} native_positive={realPositive} regret_scaled={regret} native_ms={timer.Elapsed.TotalMilliseconds:F3}"));
                }
            }
            Assert.Same(opening,session.Current);Assert.Same(accepted,session.LatestAccepted);
            Assert.Equal(count,session.Accepted.Count);
            Assert.Equal(ordinal,candidates.Count+worldRefused);
            _output.WriteLine(FormattableString.Invariant(
                $"J6C4E5A WORLD seed={seed} status=Screened destinations={destinations.Count} screened={ordinal} complete={candidates.Count} refused={worldRefused} positive_forecasts={worldPositive} validated={worldValidated} screen_ms={screenMs:F3}"));
        }
        Assert.True(complete>0);
        Assert.InRange(validated,1,4);
        Assert.Equal(screened,complete+refused);
        _output.WriteLine($"J6C4E5A RESULT worlds=2 screened={screened} complete={complete} refused={refused} positive_forecasts={positiveForecasts} exact_validated={validated} native_positive={positiveNative} false_positive={falsePositive} false_negative={falseNegative} best_correct={correct} max_regret_scaled={maxRegret} unchanged=true");
    }
}
