using System.Diagnostics;
using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

// Diagnostic, not an authorization gate: report every predeclared case,
// including refusal, and do not tune the economy to improve the score.
public sealed class SuefAdjacentEstimatorCalibrationTests
{
    private readonly ITestOutputHelper _output;
    public SuefAdjacentEstimatorCalibrationTests(ITestOutputHelper output)=>_output=output;

    private sealed record RankReading(int PredictedBest,int ActualBest,bool BestCorrect,
        bool ExpansionBestCorrect,int PairAgreements,BigInteger Regret,BigInteger MaximumAbsoluteError);
    private static RankReading Compare(BigInteger[] estimate,BigInteger[] actual)
    {
        int Best(BigInteger[] values,int start)=>Enumerable.Range(start,values.Length-start)
            .OrderByDescending(i=>values[i]).ThenBy(i=>i).First();
        int predicted=Best(estimate,0),real=Best(actual,0),expansion=Best(estimate,1);
        int pairs=0;
        for(int i=0;i<estimate.Length;i++)
            for(int j=i+1;j<estimate.Length;j++)
                if((estimate[i]-estimate[j]).Sign==(actual[i]-actual[j]).Sign) pairs++;
        return new(predicted,real,actual[predicted]==actual[real],
            actual[expansion]==actual[Best(actual,1)],pairs,actual[real]-actual[predicted],
            estimate.Zip(actual,(e,a)=>BigInteger.Abs(e-a)).Max());
    }

    [Fact]
    public void RankingHandlesTiesWrongExpansionChoiceAndRealCashRegret()
    {
        BigInteger[] actual={0,-9,-2,-3,-2};
        var tie=Compare(new BigInteger[]{0,-8,-3,-4,-1},actual);
        Assert.True(tie.BestCorrect);Assert.True(tie.ExpansionBestCorrect);
        Assert.Equal(BigInteger.Zero,tie.Regret);
        Assert.Equal(9,tie.PairAgreements);
        var wrong=Compare(new BigInteger[]{0,-9,-2,5,-2},actual);
        Assert.False(wrong.BestCorrect);Assert.False(wrong.ExpansionBestCorrect);
        Assert.Equal(new BigInteger(3),wrong.Regret);
        Assert.Equal(new BigInteger(8),wrong.MaximumAbsoluteError);
    }

    [Fact]
    public void ObservePredeclaredSeedsAndHorizonsAgainstFiveNativeAlternatives()=>
        Observe("J6C4E4A",new[]{(Seed:20261013UL,Recipe:1U),(Seed:20261014UL,Recipe:1U)},
            new[]{(Turns:4,Ground:100_000UL,Productive:100_000UL),
                (Turns:8,Ground:200_000UL,Productive:100_000UL)},true);

    [Fact]
    public void ObserveViableFounderRecipesWithoutSyntheticPurchases()=>
        Observe("J6C4E4B",new[]{(Seed:20261012UL,Recipe:2U),(Seed:20261014UL,Recipe:2U),
            (Seed:20261015UL,Recipe:2U),(Seed:20261014UL,Recipe:4U)},
            new[]{(Turns:4,Ground:100_000UL,Productive:100_000UL)},false);

    private void Observe(string tag,(ulong Seed,uint Recipe)[] worlds,
        (int Turns,ulong Ground,ulong Productive)[] variants,bool requireAnchor)
    {
        int attempted=0,complete=0,refused=0,best=0,expansionBest=0,pairs=0;
        var evaluatedSeeds=new HashSet<ulong>();
        var evaluatedWorlds=new HashSet<(ulong Seed,uint Recipe)>();
        int nativePositive=0,estimatedPositive=0,falsePositive=0,falseNegative=0;
        double pairedEstimateMs=0;
        long pairedEstimateBytes=0;
        BigInteger maxError=BigInteger.Zero,maxRegret=BigInteger.Zero;
        double estimateMs=0,nativeMs=0;
        long estimateBytes=0,nativeBytes=0;
        bool anchor=false;
        foreach(var (seed,recipe) in worlds)
        {
            var config=SuefExperimentalStartup.Candidate(seed,48,7,recipe);
            var game=config.Start();var session=game.Session;var owner=config.Human;
            for(int i=0;i<5;i++) game.Player.Advance();
            bool bought=game.Player.TryBuyWorker();
            for(int i=0;i<3 && !bought;i++)
            { game.Player.Advance();bought=game.Player.TryBuyWorker(); }
            if(bought) { game.Player.Advance();game.Player.Advance(); }
            var opening=session.Current;var accepted=session.LatestAccepted!;
            int count=session.Accepted.Count;
            var workers=opening.Workers.Workers.Where(w=>w.Owner==owner).OrderBy(w=>w.Id.Value).ToArray();
            string? unavailable=!bought?"NoPurchase":workers.Length!=2?"UnexpectedPopulation":null;
            PhysicalTacticalTileId? destination=null;
            PhysicalTacticalTileId origin=default;
            FoundationProductiveTarget? target=null;
            if(unavailable is null)
            {
                if(workers[1].TacticalTileId is not { } node || workers[0].TacticalTileId!=node ||
                    workers.Any(w=>w.Activity!=PhysicalWorkerActivity.Producing))
                    unavailable="NoStationarySourcePair";
                else
                {
                    origin=node;
                    var surface=game.Geography.Surface;var topology=surface.Source.World.PhysicalTopology;
                    foreach(var n in topology.Cells[checked((int)origin.FineStrategicCellId.Value-1)].AdjacentCellIds
                        .Where(n=>surface.SurfaceAt(n)==FoundationFineSurfaceKind.Land).OrderBy(n=>n.Value))
                    {
                        var candidate=new PhysicalTacticalTileId(topology.Parameters,n);
                        try { game.Player.QueueMove(workers[1].Id,candidate);destination=candidate;break; }
                        catch(ArgumentException) { }
                    }
                    if(destination is null) unavailable="NoKnownLandCrossing";
                    else
                    {
                        Assert.True(game.Player.CancelMove(workers[1].Id));
                        var primary=session.CurrentProvider.PrimaryProduction!;
                        target=Enum.GetValues<FoundationProductiveActivity>()
                            .Select(a=>(FoundationProductiveTarget?)new FoundationProductiveTarget(destination!.Value,a))
                            .FirstOrDefault(t=>primary.SupportsTarget(t!.Value));
                        if(target is null) unavailable="NoBasicTarget";
                    }
                }
            }
            foreach(var v in variants)
            {
                attempted++;
                string key=$"seed={seed} recipe={recipe} turns={v.Turns} ground_micro={v.Ground} productive_micro={v.Productive} opening={opening.Revision} cash_scaled={opening.Treasury.Get(owner).CashScaled}";
                if(unavailable is not null)
                {
                    refused++;_output.WriteLine($"{tag} CASE {key} status={unavailable}");continue;
                }
                var step=new SuefFounderStep(owner,workers[1].Id,origin,destination!.Value);
                long before=GC.GetAllocatedBytesForCurrentThread();
                var timer=Stopwatch.StartNew();
                var estimate=session.EstimateAdjacentColonizationWithCombined(step,workers[0].Id,target!.Value,
                    v.Ground,v.Productive,v.Turns,100_000L,BigInteger.Zero);
                timer.Stop();
                long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
                double ms=timer.Elapsed.TotalMilliseconds;
                estimateMs+=ms;estimateBytes+=allocated;
                Assert.Same(opening,session.Current);Assert.Same(accepted,session.LatestAccepted);
                Assert.Equal(count,session.Accepted.Count);
                if(estimate.Evidence!=SuefAdjacentEstimateEvidence.CompleteConditional)
                {
                    Assert.Null(estimate.CombinedCashDeltaAgainstStayScaled);
                    refused++;_output.WriteLine(FormattableString.Invariant(
                        $"{tag} CASE {key} status={estimate.Evidence} estimate_ms={ms:F3} estimate_bytes={allocated}"));
                    continue;
                }
                before=GC.GetAllocatedBytesForCurrentThread();timer.Restart();
                var exact=session.CompareAdjacentColonizationWithCombined(step,workers[0].Id,target!.Value,
                    v.Ground,v.Productive,v.Turns,BigInteger.Zero);
                timer.Stop();
                long exactAllocated=GC.GetAllocatedBytesForCurrentThread()-before;
                double exactMs=timer.Elapsed.TotalMilliseconds;
                nativeMs+=exactMs;nativeBytes+=exactAllocated;
                pairedEstimateMs+=ms;pairedEstimateBytes+=allocated;
                BigInteger[] e={0,estimate.IncrementalOperatingResultScaled!.Value,
                    estimate.LogisticsCashDeltaAgainstStayScaled!.Value,estimate.ProductiveCashDeltaAgainstStayScaled!.Value,
                    estimate.CombinedCashDeltaAgainstStayScaled!.Value};
                BigInteger[] a={0,exact.Bare.IncrementalClosingCashScaled,exact.Logistics.IncrementalCashAgainstStayScaled,
                    exact.Productive.IncrementalCashAgainstStayScaled,exact.IncrementalCashAgainstStayScaled};
                var rank=Compare(e,a);
                complete++;evaluatedSeeds.Add(seed);evaluatedWorlds.Add((seed,recipe));
                bool realPositive=a.Skip(1).Max().Sign>0,forecastPositive=e.Skip(1).Max().Sign>0;
                if(realPositive)nativePositive++;
                if(forecastPositive)estimatedPositive++;
                if(forecastPositive && !realPositive)falsePositive++;
                if(!forecastPositive && realPositive)falseNegative++;
                if(rank.BestCorrect)best++;
                if(rank.ExpansionBestCorrect)expansionBest++;
                pairs+=rank.PairAgreements;
                maxError=BigInteger.Max(maxError,rank.MaximumAbsoluteError);
                maxRegret=BigInteger.Max(maxRegret,rank.Regret);
                Assert.True(rank.Regret.Sign>=0);
                Assert.True(estimate.TotalSearchComparisons<=estimate.ComparisonBound);
                Assert.Same(opening,session.Current);Assert.Same(accepted,session.LatestAccepted);
                Assert.Equal(count,session.Accepted.Count);
                if(requireAnchor && seed==20261013UL && recipe==1U && v.Turns==4)
                {
                    anchor=true;
                    Assert.True(rank.BestCorrect);Assert.True(rank.ExpansionBestCorrect);
                    Assert.Equal(10,rank.PairAgreements);
                    Assert.Equal(new BigInteger(-3419511678045000L),a[4]);
                }
                _output.WriteLine(FormattableString.Invariant(
                    $"{tag} CASE {key} status=CompleteConditional estimate={string.Join(",",e)} actual={string.Join(",",a)} predicted_best={rank.PredictedBest} actual_best={rank.ActualBest} best_correct={rank.BestCorrect} expansion_correct={rank.ExpansionBestCorrect} native_positive={realPositive} estimated_positive={forecastPositive} pair_agreements={rank.PairAgreements} regret_scaled={rank.Regret} max_error_scaled={rank.MaximumAbsoluteError} estimate_ms={ms:F3} native_ms={exactMs:F3} estimate_bytes={allocated} native_bytes={exactAllocated} comparisons={estimate.TotalSearchComparisons} bound={estimate.ComparisonBound}"));
            }
        }
        if(requireAnchor) Assert.True(anchor);
        Assert.Equal(worlds.Length*variants.Length,attempted);Assert.Equal(attempted,complete+refused);
        _output.WriteLine(FormattableString.Invariant(
            $"{tag} RESULT attempted={attempted} complete={complete} refused={refused} seeds_evaluated={evaluatedSeeds.Count} worlds_evaluated={evaluatedWorlds.Count} native_positive={nativePositive} estimated_positive={estimatedPositive} false_positive={falsePositive} false_negative={falseNegative} best_correct={best} expansion_correct={expansionBest} pair_agreements={pairs} pair_total={10*complete} max_error_scaled={maxError} max_regret_scaled={maxRegret} estimate_ms={estimateMs:F3} native_ms={nativeMs:F3} estimate_bytes={estimateBytes} native_bytes={nativeBytes} paired_estimate_ms={pairedEstimateMs:F3} paired_estimate_bytes={pairedEstimateBytes} unchanged=true"));
    }
}
