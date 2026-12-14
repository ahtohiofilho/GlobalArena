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
                if(recipe==4U && seed==20261014UL)
                {
                    TraceV4(step,workers,estimate,exact);
                    var allocationBound=SuefAdjacentAllocationShadow.RequiredEvaluations(workers.Length,v.Turns);
                    var exhausted=session.EstimateAdjacentColonizationWithCombined(step,workers[0].Id,target!.Value,
                        v.Ground,v.Productive,v.Turns,100_000L,BigInteger.Zero,allocationBound-1);
                    Assert.Equal(SuefAdjacentEstimateEvidence.WorkBudgetExceeded,exhausted.Evidence);
                    Assert.Null(exhausted.Combined);
                    var watch=Stopwatch.StartNew();
                    var adaptive=session.EstimateAdjacentColonizationWithCombined(step,workers[0].Id,target!.Value,
                        v.Ground,v.Productive,v.Turns,100_000L,BigInteger.Zero,allocationBound);
                    watch.Stop();
                    double adaptiveMs=watch.Elapsed.TotalMilliseconds;
                    long lotBound=5L*v.Turns*20*2;
                    var lotExhausted=session.EstimateAdjacentColonizationWithCombined(step,workers[0].Id,target!.Value,
                        v.Ground,v.Productive,v.Turns,100_000L,BigInteger.Zero,0L,lotBound-1);
                    Assert.Equal(SuefAdjacentEstimateEvidence.WorkBudgetExceeded,lotExhausted.Evidence);
                    Assert.Null(lotExhausted.Combined);
                    foreach(bool adapt in new[]{false,true})
                    {
                        watch.Restart();
                        var sequential=session.EstimateAdjacentColonizationWithCombined(step,workers[0].Id,target!.Value,
                            v.Ground,v.Productive,v.Turns,100_000L,BigInteger.Zero,adapt?allocationBound:0L,lotBound);
                        watch.Stop();
                        TraceSequential(step,estimate,sequential,exact,a,adapt,watch.Elapsed.TotalMilliseconds);
                    }
                    if(adaptive.Evidence==SuefAdjacentEstimateEvidence.CompleteConditional)
                        TraceAllocationShadow(workers,estimate,adaptive,a,adaptiveMs);
                    else
                    {
                        Assert.Equal(SuefAdjacentEstimateEvidence.NoAdmissibleAllocation,adaptive.Evidence);
                        Assert.Null(adaptive.Combined);
                        _output.WriteLine($"J6C4E4D1 RESULT seed=20261014 recipe=4 status={adaptive.Evidence} allocation_bound={allocationBound} unchanged=true");
                    }
                }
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
    // Audit the actual occupation changes, not a causal claim that all
    // forecast error comes from allocation. Report per-close monetary and
    // physical evidence without rerunning any native branch.
    private void TraceV4(SuefFounderStep step,PhysicalWorkerRuntimeRecord[] opening,
        SuefAdjacentColonizationTrajectory estimate,SuefColonizationCombinedComparison exact)
    {
        var arms=new[]{(Name:"stay",Forecast:estimate.Stay!,Native:exact.Bare.Stay.Turns),
            (Name:"bare",Forecast:estimate.Expand!,Native:exact.Bare.Expand.Turns),
            (Name:"logistics",Forecast:estimate.Logistics!,Native:(IReadOnlyList<SuefColonizationTurn>)exact.Logistics.Invested.Select(t=>t.Close).ToArray()),
            (Name:"productive",Forecast:estimate.Productive!,Native:(IReadOnlyList<SuefColonizationTurn>)exact.Productive.Invested.Select(t=>t.Close).ToArray()),
            (Name:"combined",Forecast:estimate.Combined!,Native:(IReadOnlyList<SuefColonizationTurn>)exact.Combined.Select(t=>t.Close).ToArray())};
        int changedTurns=0,changedWorkers=0,firstDivergentProductive=0;
        BigInteger productiveError=BigInteger.Zero,stayError=BigInteger.Zero;
        foreach(var arm in arms)
        {
            var prior=opening.ToDictionary(w=>w.Id,w=>w.Commodity);
            BigInteger accumulated=BigInteger.Zero;
            for(int i=0;i<arm.Native.Count;i++)
            {
                var n=arm.Native[i];var f=arm.Forecast.Turns[i];
                Assert.Equal(opening.Select(w=>w.Id).ToArray(),n.Workers.Select(w=>w.Worker).ToArray());
                int changes=n.Workers.Count(w=>w.Item!=prior[w.Worker]);
                int fixedDifferences=n.Workers.Count(w=>w.Item!=opening.Single(p=>p.Id==w.Worker).Commodity);
                changedWorkers+=changes;
                if(changes>0)changedTurns++;
                BigInteger op=n.Economy.ObservedOperatingResultScaled!.Value;
                BigInteger error=f.Market.OperatingResultScaled-op;
                accumulated+=error;
                BigInteger supplyError=BigInteger.Zero,receiptError=BigInteger.Zero;
                // Count differing commodity/node rows, never add unlike goods.
                foreach(var row in f.Market.Commodities)
                {
                    foreach(var at in new[]{(Node:step.Origin,Supply:row.Input.OriginSupplyMicro,Receipt:row.OriginReceivedMicro),
                        (Node:step.Target,Supply:row.Input.DestinationSupplyMicro,Receipt:row.DestinationReceivedMicro)})
                    {
                        var actual=n.Economy.Rows.SingleOrDefault(r=>r.Node==at.Node && r.Item==row.Input.Item);
                        if(at.Supply!=(actual?.ProducedMicro??BigInteger.Zero))supplyError++;
                        if(at.Receipt!=(actual?.ReceivedMicro??BigInteger.Zero))receiptError++;
                    }
                }
                if(arm.Name=="productive" && firstDivergentProductive==0 &&
                    (!error.IsZero || !supplyError.IsZero || !receiptError.IsZero || fixedDifferences>0))
                    firstDivergentProductive=i+1;
                string people=string.Join(";",n.Workers.Select(w=>
                {
                    var shadow=f.Workers.Single(p=>p.Worker==w.Worker);
                    return $"{w.Worker.Value}:{opening.Single(p=>p.Id==w.Worker).Commodity.Value}:{prior[w.Worker].Value}:{w.Item.Value}:{w.Node?.FineStrategicCellId.Value}:{shadow.ProductiveTimeMicro}:{w.ProductiveTimeMicro}:{shadow.ClosingEfficiencyMicro}:{w.ClosingEfficiencyMicro}";
                }));
                _output.WriteLine($"J6C4E4C TURN arm={arm.Name} turn={i+1} forecast_op={f.Market.OperatingResultScaled} actual_op={op} error_scaled={error} changed_workers={changes} fixed_differences={fixedDifferences} supply_rows_differ={supplyError} receipt_rows_differ={receiptError} affected={string.Join(",",n.AffectedNodes.Select(x=>x.FineStrategicCellId.Value))} workers={people}");
                prior=n.Workers.ToDictionary(w=>w.Worker,w=>w.Item);
            }
            if(arm.Name=="stay")stayError=accumulated;
            if(arm.Name=="productive")productiveError=accumulated;
        }
        var deltaError=estimate.ProductiveCashDeltaAgainstStayScaled!.Value-exact.Productive.IncrementalCashAgainstStayScaled;
        Assert.Equal(deltaError,productiveError-stayError);
        Assert.Equal(new BigInteger(14510546488385000L),deltaError);
        Assert.True(firstDivergentProductive>0);
        _output.WriteLine($"J6C4E4C RESULT seed=20261014 recipe=4 arms=5 turns=4 changed_turns={changedTurns} changed_workers={changedWorkers} first_productive_divergence={firstDivergentProductive} productive_op_error_scaled={productiveError} stay_op_error_scaled={stayError} productive_delta_error_scaled={deltaError} reconciled=true");
    }

    [Fact]
    public void BasicShadowUsesStrictOpportunityCostAndConservesReservedSupply()
    {
        var a=new CommodityId(3U);var b=new CommodityId(4U);
        var demand=new Dictionary<CommodityId,ulong>{{a,1_000_000UL},{b,1_000_000UL}};
        var supply=new Dictionary<CommodityId,ulong>{{a,1_000_000UL}};
        var choices=new[]{a,b};
        Assert.Equal(a,SuefAdjacentAllocationShadow.Choose(a,choices,demand,supply,_=>1_000_000UL,(_,score)=>score));
        Assert.Equal(1_000_000UL,supply[a]);
        Assert.Equal(b,SuefAdjacentAllocationShadow.Choose(a,choices,demand,supply,
            item=>item==b?2_000_000UL:1_000_000UL,(_,score)=>score));
        Assert.Equal(0UL,supply[a]);Assert.Equal(2_000_000UL,supply[b]);
        Assert.Equal(192L,SuefAdjacentAllocationShadow.RequiredEvaluations(2,4));
    }

    private void TraceAllocationShadow(PhysicalWorkerRuntimeRecord[] people,
        SuefAdjacentColonizationTrajectory baseline,SuefAdjacentColonizationTrajectory adaptive,
        BigInteger[] actual,double elapsedMs)
    {
        Assert.True(adaptive.AllocationShadow);
        Assert.Equal(192L,adaptive.AllocationEvaluationBound);
        Assert.InRange(adaptive.AllocationEvaluations,1L,adaptive.AllocationEvaluationBound);
        Assert.Equal(baseline.Stay!.OperatingResultScaled,adaptive.Stay!.OperatingResultScaled);
        var arms=new[]{(Fixed:baseline.Expand!,Adaptive:adaptive.Expand!),
            (Fixed:baseline.Logistics!,Adaptive:adaptive.Logistics!),
            (Fixed:baseline.Productive!,Adaptive:adaptive.Productive!),
            (Fixed:baseline.Combined!,Adaptive:adaptive.Combined!)};
        int changed=0;
        foreach(var arm in arms)
        {
            Assert.Equal(arm.Fixed.Turns[0].Market.OperatingResultScaled,arm.Adaptive.Turns[0].Market.OperatingResultScaled);
            Assert.Equal(0L,arm.Adaptive.Turns[0].AllocationEvaluations);
            for(int i=0;i<arm.Adaptive.Turns.Count;i++)
            {
                var turn=arm.Adaptive.Turns[i];
                foreach(var w in turn.Workers)
                {
                    Assert.InRange(w.ProjectedItem.Value,1U,8U);
                    Assert.Equal(arm.Fixed.Turns[i].Workers.Single(p=>p.Worker==w.Worker).ProductiveTimeMicro,w.ProductiveTimeMicro);
                    if(w.ProjectedItem!=people.Single(p=>p.Id==w.Worker).Commodity)changed++;
                }
            }
        }
        BigInteger[] fixedVector={0,baseline.IncrementalOperatingResultScaled!.Value,
            baseline.LogisticsCashDeltaAgainstStayScaled!.Value,baseline.ProductiveCashDeltaAgainstStayScaled!.Value,
            baseline.CombinedCashDeltaAgainstStayScaled!.Value};
        BigInteger[] adaptiveVector={0,adaptive.IncrementalOperatingResultScaled!.Value,
            adaptive.LogisticsCashDeltaAgainstStayScaled!.Value,adaptive.ProductiveCashDeltaAgainstStayScaled!.Value,
            adaptive.CombinedCashDeltaAgainstStayScaled!.Value};
        var before=Compare(fixedVector,actual);var after=Compare(adaptiveVector,actual);
        _output.WriteLine(FormattableString.Invariant($"J6C4E4D1 RESULT seed=20261014 recipe=4 status=CompleteConditional estimate={string.Join(",",adaptiveVector)} actual={string.Join(",",actual)} fixed_max_error_scaled={before.MaximumAbsoluteError} adaptive_max_error_scaled={after.MaximumAbsoluteError} fixed_pair_agreements={before.PairAgreements} adaptive_pair_agreements={after.PairAgreements} adaptive_regret_scaled={after.Regret} changed_worker_turns={changed} allocation_evaluations={adaptive.AllocationEvaluations} allocation_bound={adaptive.AllocationEvaluationBound} estimate_ms={elapsedMs:F3} unchanged=true"));
    }

    [Fact]
    public void SequentialLotsPreserveCounterflowCanonicalOrderAndSaleSafety()
    {
        var origin=new PhysicalTacticalTileId(new GoldbergParameters(48,0),new StrategicCellId(2UL));
        var destination=new PhysicalTacticalTileId(new GoldbergParameters(48,0),new StrategicCellId(1UL));
        var owner=new CivilizationId(1UL);
        var row=new SuefTwoNodeCommodityInput(new CommodityId(3U),1_000_000UL,1_000_000UL,1_000_000UL,1_000_000UL);
        var reading=Assert.IsType<SuefTwoNodeCommodityEstimate>(SuefTwoNodeSequentialMarket.Evaluate(row,owner,origin,destination,500_001UL,100U));
        Assert.Equal(2,reading.SequentialLots);
        Assert.Equal(2_000_000UL,reading.OriginReceivedMicro+reading.DestinationReceivedMicro);
        Assert.True(reading.OriginToDestinationMicro>0UL);
        Assert.True(reading.DestinationToOriginMicro>0UL);
        Assert.Equal(((BigInteger)reading.OriginToDestinationMicro+reading.DestinationToOriginMicro)*500_001UL*5_000U,reading.FreightScaled);
        var reverse=Assert.IsType<SuefTwoNodeCommodityEstimate>(SuefTwoNodeSequentialMarket.Evaluate(row,owner,destination,origin,500_001UL,100U));
        Assert.Equal(reading.OriginReceivedMicro,reverse.DestinationReceivedMicro);
        Assert.Equal(reading.OriginToDestinationMicro,reverse.DestinationToOriginMicro);
        var blocked=Assert.IsType<SuefTwoNodeCommodityEstimate>(SuefTwoNodeSequentialMarket.Evaluate(row,owner,origin,destination,10_000_000UL,100U));
        Assert.Equal(0UL,blocked.OriginToDestinationMicro);
        Assert.Equal(0UL,blocked.DestinationToOriginMicro);
        Assert.Equal(BigInteger.Zero,blocked.FreightScaled);
        Assert.Null(SuefTwoNodeSequentialMarket.Evaluate(row with {OriginDemandMicro=0UL},owner,origin,destination,0UL,100U));
    }

    private void TraceSequential(SuefFounderStep step,SuefAdjacentColonizationTrajectory baseline,
        SuefAdjacentColonizationTrajectory sequential,SuefColonizationCombinedComparison exact,
        BigInteger[] actual,bool adaptive,double ms)
    {
        if(sequential.Evidence!=SuefAdjacentEstimateEvidence.CompleteConditional)
        {
            Assert.Equal(SuefAdjacentEstimateEvidence.NoAdmissibleAllocation,sequential.Evidence);
            Assert.Null(sequential.Combined);
            _output.WriteLine($"J6C4E4D2 RESULT seed=20261014 recipe=4 adaptive={adaptive} status={sequential.Evidence}");
            return;
        }
        Assert.True(sequential.SequentialMarket);
        Assert.Equal(800L,sequential.SequentialLotBound);
        Assert.InRange(sequential.SequentialLots,1L,sequential.SequentialLotBound);
        Assert.Equal(0L,sequential.TotalSearchComparisons);
        Assert.Equal(baseline.Stay!.OperatingResultScaled,sequential.Stay!.OperatingResultScaled);
        var arms=new[]{(Name:"bare",Fixed:baseline.Expand!,Sequential:sequential.Expand!,Native:exact.Bare.Expand.Turns[0]),
            (Name:"logistics",Fixed:baseline.Logistics!,Sequential:sequential.Logistics!,Native:exact.Logistics.Invested[0].Close),
            (Name:"productive",Fixed:baseline.Productive!,Sequential:sequential.Productive!,Native:exact.Productive.Invested[0].Close),
            (Name:"combined",Fixed:baseline.Combined!,Sequential:sequential.Combined!,Native:exact.Combined[0].Close)};
        foreach(var arm in arms)
        {
            var f=arm.Fixed.Turns[0];var s=arm.Sequential.Turns[0];var n=arm.Native;
            Assert.Equal(f.Workers.Select(w=>w.ProjectedItem).ToArray(),s.Workers.Select(w=>w.ProjectedItem).ToArray());
            int oldDifferences=0,newDifferences=0;
            foreach(var item in f.Market.Commodities)
            {
                var next=s.Market.Commodities.Single(x=>x.Input.Item==item.Input.Item);
                Assert.Equal(item.Input,next.Input);
                foreach(bool destination in new[]{false,true})
                {
                    var node=destination?step.Target:step.Origin;
                    var received=n.Economy.Rows.SingleOrDefault(r=>r.Node==node && r.Item==item.Input.Item)?.ReceivedMicro??BigInteger.Zero;
                    if(received!=(destination?item.DestinationReceivedMicro:item.OriginReceivedMicro))oldDifferences++;
                    if(received!=(destination?next.DestinationReceivedMicro:next.OriginReceivedMicro))newDifferences++;
                }
            }
            _output.WriteLine($"J6C4E4D2 FIRST adaptive={adaptive} arm={arm.Name} fixed_receipt_rows_differ={oldDifferences} sequential_receipt_rows_differ={newDifferences} fixed_error_scaled={f.Market.OperatingResultScaled-n.Economy.ObservedOperatingResultScaled!.Value} sequential_error_scaled={s.Market.OperatingResultScaled-n.Economy.ObservedOperatingResultScaled!.Value}");
        }
        BigInteger[] vector={0,sequential.IncrementalOperatingResultScaled!.Value,
            sequential.LogisticsCashDeltaAgainstStayScaled!.Value,sequential.ProductiveCashDeltaAgainstStayScaled!.Value,
            sequential.CombinedCashDeltaAgainstStayScaled!.Value};
        var rank=Compare(vector,actual);
        _output.WriteLine(FormattableString.Invariant($"J6C4E4D2 RESULT seed=20261014 recipe=4 adaptive={adaptive} status=CompleteConditional estimate={string.Join(",",vector)} actual={string.Join(",",actual)} max_error_scaled={rank.MaximumAbsoluteError} pair_agreements={rank.PairAgreements} regret_scaled={rank.Regret} sequential_lots={sequential.SequentialLots} lot_bound={sequential.SequentialLotBound} allocation_evaluations={sequential.AllocationEvaluations} estimate_ms={ms:F3}"));
    }
}
