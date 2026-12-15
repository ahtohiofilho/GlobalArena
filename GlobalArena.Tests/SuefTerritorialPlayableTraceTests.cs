using System.Diagnostics;
using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using Xunit;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefTerritorialPlayableTraceTests
{
    private readonly ITestOutputHelper _output;
    public SuefTerritorialPlayableTraceTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void TerritorialPurchasedChildrenStartAssignedForNextCycle()
    {
        var config=SuefExperimentalStartup.TerritorialCandidate(20261013UL,48,7);
        var game=config.Start();
        var session=game.Session;
        Assert.True(session.CurrentProvider.TerritorialProduction!.AllocateNewborns);
        bool humanBirth=false,aiBirth=false;
        PhysicalWorkerId humanChild=default;
        for(int i=0;i<16 && (!humanBirth || !aiBirth);i++)
        {
            if(!humanBirth && game.Player.Growth.CanAddOne)Assert.True(game.Player.TryBuyWorker());
            var before=session.Current;
            var reference=session.ForkForDiagnostics();
            var close=game.Player.AdvanceWithReceipt().Publication;
            var ids=before.Workers.Workers.Select(w=>w.Id).ToHashSet();
            var newborns=close.State.Workers.Workers.Where(w=>!ids.Contains(w.Id)).ToArray();
            Assert.Equal(close.Witness.GrowthReservations.Sum(r=>r.Parents.Count),newborns.Length);
            Assert.Equal(before.Revision+1UL,close.State.Revision);
            Assert.Equal(i+1,session.Accepted.Count);
            if(newborns.Length==0)continue;
            Assert.Equal(newborns.Length,close.NewbornOccupations.Count);
            Assert.Equal(close.Hash,reference.AdvanceVerified(close.Witness).Hash);
            foreach(var child in newborns)
            {
                var order=Assert.Single(close.NewbornOccupations,o=>o.Worker==child.Id);
                Assert.Equal(PhysicalWorkerActivity.Producing,child.Activity);
                Assert.Equal(order.Commodity,child.Commodity);
                Assert.Equal(order.Occupation,child.Occupation);
                Assert.Equal(child.NatalNode,child.TacticalTileId);
                Assert.DoesNotContain(close.Witness.Timeline,s=>s.Worker==child.Id);
                Assert.DoesNotContain(close.Witness.OccupationOrders,o=>o.Worker==child.Id);
                Assert.DoesNotContain(close.State.HumanEfficiency!.Records,h=>h.Worker==child.Id);
                if(child.Owner==config.Human){humanBirth=true;humanChild=child.Id;}
                else aiBirth=true;
                _output.WriteLine($"CONS03 NEWBORN turn={close.State.Revision} owner={child.Owner.Value} worker={child.Id.Value} item={child.Commodity.Value} producing_next=true");
            }
        }
        Assert.True(humanBirth && aiBirth);
        var own=Assert.Single(game.Player.Snapshot().Workers,w=>w.Worker==humanChild);
        var alternative=game.Player.ProductionChoices(humanChild).First(c=>c.Commodity!=own.Commodity);
        game.Player.QueueProduction(humanChild,alternative.Occupation,alternative.Commodity);
        var changed=game.Player.AdvanceWithReceipt().Publication;
        Assert.Equal(alternative.Commodity,changed.State.Workers.Workers.Single(w=>w.Id==humanChild).Commodity);
        Assert.Contains(changed.Witness.OccupationOrders,o=>o.Worker==humanChild && o.Commodity==alternative.Commodity);
        Assert.Contains(changed.Witness.Timeline,s=>s.Worker==humanChild);
    }

    [Fact]
    public void CompletedHumanMoveReassessesDestinationAndAllowsExplicitOverride()
    {
        var recipe=new SuefCandidateRecipe(20261013UL,48,2,SuefCandidateSaveFile.TerritorialArrivalRecipeVersion);
        var game=SuefCandidateGame.Start(recipe);
        var session=game.Game.Session;
        var player=game.Game.Player;
        var owner=player.Owner;
        Assert.Equal(owner,session.CurrentProvider.TerritorialProduction!.AutomaticArrivalOwner);
        var oldRecipe=recipe with {Version=SuefCandidateSaveFile.TerritorialRecipeVersion};
        var control=SuefCandidateGame.Start(oldRecipe);
        Assert.Null(control.Game.Session.CurrentProvider.TerritorialProduction!.AutomaticArrivalOwner);
        var worker=Assert.Single(session.Current.Workers.Workers,w=>w.Owner==owner);
        var origin=worker.TacticalTileId!.Value;
        var primary=session.CurrentProvider.PrimaryProduction!;
        var target=session.KnownGroundCrossings(owner)
            .Where(c=>c.A==origin || c.B==origin)
            .Select(c=>c.A==origin?c.B:c.A)
            .Where(n=>primary.QuoteWithCapital(session.Current,owner,n,worker.Occupation!.Value,worker.Commodity).WholeTurnOutput>0UL)
            .First(n=>session.CurrentProvider.PrimaryProduction is not null &&
                recipe.Compose().Rules.Settlement.Demand.Commodities.Count(i=>
                    primary.QuoteWithCapital(session.Current,owner,n,SuefLocalGrowthSurplus.Role(i),i).WholeTurnOutput>0UL)>1);
        player.QueueMove(worker.Id,target);
        control.Game.Player.QueueMove(worker.Id,target);
        SuefFirstEconomicPublication? arrival=null;
        for(int i=0;i<8;i++)
        {
            var reference=session.ForkForDiagnostics();
            var close=player.AdvanceWithReceipt().Publication;
            var oldClose=control.Game.Player.AdvanceWithReceipt().Publication;
            Assert.Equal(close.Hash,reference.AdvanceVerified(close.Witness).Hash);
            Assert.Empty(oldClose.ArrivalReassessments);
            Assert.Equal(oldClose.State.Revision,close.State.Revision);
            Assert.Equal(oldClose.State.Treasury.Get(owner).CashScaled,close.State.Treasury.Get(owner).CashScaled);
            Assert.Equal(oldClose.Witness.Timeline.ToArray(),close.Witness.Timeline.ToArray());
            var resident=close.State.Workers.Workers.Single(w=>w.Id==worker.Id);
            if(close.State.EdgeTravels.Pending.Any(p=>p.Worker==worker.Id))
            {
                Assert.Empty(close.ArrivalReassessments);
                continue;
            }
            Assert.Equal(target,resident.TacticalTileId);
            Assert.Equal(worker.Id,Assert.Single(close.ArrivalReassessments));
            Assert.Equal(PhysicalWorkerActivity.Producing,resident.Activity);
            var prior=control.Game.Session;
            var paths=prior.CaptureMultiOwnerTerritorialPaths(16,1024L,10_000_000L);
            var ranking=SuefMultiOwnerTerritorialBaseline.RankOccupations(prior,paths,owner,target,worker.Id,1024,100_000L,BigInteger.Zero);
            var best=ranking.Alternatives.Where(r=>r.Viable && !r.IntroducesOwnZeroH && r.GainScaled.HasValue)
                .OrderByDescending(r=>r.GainScaled).ThenBy(r=>r.Item.Value).First();
            Assert.Equal(best.Item,resident.Commodity);
            arrival=close;
            _output.WriteLine($"LABOR01 ARRIVAL turn={close.State.Revision} worker={worker.Id.Value} old_item={worker.Commodity.Value} selected_item={resident.Commodity.Value} target={target.FineStrategicCellId.Value} verified=true");
            break;
        }
        Assert.NotNull(arrival);
        var selected=Assert.Single(player.Snapshot().Workers,w=>w.Worker==worker.Id);
        var alternative=player.ProductionChoices(worker.Id).First(c=>c.Commodity!=selected.Commodity);
        player.QueueProduction(worker.Id,alternative.Occupation,alternative.Commodity);
        var changed=player.AdvanceWithReceipt().Publication;
        Assert.Empty(changed.ArrivalReassessments);
        Assert.Contains(changed.Witness.OccupationOrders,o=>o.Worker==worker.Id && o.Commodity==alternative.Commodity);
        Assert.Equal(alternative.Commodity,changed.State.Workers.Workers.Single(w=>w.Id==worker.Id).Commodity);
        var folder=Path.Combine(Path.GetTempPath(),"ga-arrival-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var file=Path.Combine(folder,"territorial.gasuef");
            game.Save(file);
            var restored=SuefCandidateGame.Load(file);
            Assert.Equal(recipe,restored.Recipe);
            Assert.Equal(session.Accepted.Select(p=>p.Hash).ToArray(),restored.Game.Session.Accepted.Select(p=>p.Hash).ToArray());
            Assert.Equal(player.AdvanceWithReceipt().Publication.Hash,restored.Game.Player.AdvanceWithReceipt().Publication.Hash);
        }
        finally {Directory.Delete(folder,recursive:true);}
    }

    // Measure native close and full trusted orchestration at the SAME
    // opening. Timings are diagnostic, never machine-dependent pass gates.
    [Theory]
    [InlineData(48,7)]
    [InlineData(96,7)]
    public void RepresentativeTerritorialTurnWorkIsBounded(int physical,int civilizations)
    {
        const int turns=12;
        var startup=Stopwatch.StartNew();
        var config=SuefExperimentalStartup.TerritorialCandidate(20261013UL,physical,civilizations,allocateNewborns:false);
        var game=config.Start();
        startup.Stop();
        var session=game.Session;
        var nativeTimes=new List<long>();
        var integratedTimes=new List<long>();
        int deferred=0,provincial=0,strategic=0,births=0,funded=0,detachedBound=0;
        for(int i=0;i<turns;i++)
        {
            var before=session.Current;
            var continuation=game.Player.CaptureContinuation();
            var reference=session.ForkForDiagnostics();
            var timer=Stopwatch.StartNew();
            var native=reference.Advance(Array.Empty<SuefFounderStep>());
            timer.Stop();
            long nativeMs=timer.ElapsedMilliseconds;
            timer.Restart();
            var receipt=game.Player.AdvanceWithReceipt();
            timer.Stop();
            long integratedMs=timer.ElapsedMilliseconds;
            nativeTimes.Add(nativeMs);integratedTimes.Add(integratedMs);
            Assert.Same(receipt.Publication,session.LatestAccepted);
            Assert.Equal(before.Revision+1UL,session.Current.Revision);
            Assert.Equal(i+1,session.Accepted.Count);
            var witness=receipt.Publication.Witness;
            births+=witness.GrowthReservations.Sum(r=>r.Parents.Count);
            funded+=witness.Funding.Count+witness.ProductiveFunding.Count;
            var slot=receipt.ScheduledExpansion;
            var strategy=receipt.StrategicExpansion;
            Assert.True((slot is null)!=(strategy is null));
            if(slot?.Turn.Status==SuefProvincialExpansionTurnStatus.CadenceDeferred)
            {
                deferred++;
                Assert.Null(slot.Selected);
                Assert.Null(slot.Turn.Ranking);
                Assert.Null(slot.Turn.Automation);
                Assert.Null(continuation.ExpansionRoster!.Commitment);
                Assert.Null(continuation.StrategicCommitment);
                Assert.Equal(continuation.ExpansionRoster.LastReviewed,slot.Next.LastReviewed);
                Assert.Equal(native.Hash,receipt.Publication.Hash);
            }
            int bound=0;
            if(slot?.Turn.Ranking is { } ranking)
            {
                provincial++;
                Assert.InRange(ranking.Alternatives.Count,0,3);
                Assert.InRange(ranking.QuoteBoundUsed,0,96);
                Assert.InRange(ranking.BuyerCheckBoundUsed,0L,1536L);
                bound=slot.Turn.Automation?.Investment?.Review.DetachedCloseBound ??
                    slot.Turn.BareComparisons.Sum(c=>c.Stay.Turns.Count+c.Expand.Turns.Count);
                if(slot.Turn.Automation?.Bare?.Comparison is { } bare)
                    bound=bare.Stay.Turns.Count+bare.Expand.Turns.Count;
                Assert.InRange(bound,0,20);
            }
            if(strategy?.Selection is { } selection)
            {
                strategic++;
                Assert.InRange(selection.Shortlist.QuotesUsed,0,32);
                bound=selection.DetachedClosesUsed;
                Assert.InRange(bound,0,16);
            }
            detachedBound+=bound;
            _output.WriteLine($"CONS03 PERF physical={physical} owners={civilizations} turn={session.Current.Revision} workers={session.Current.Workers.Workers.Count} native_ms={nativeMs} integrated_ms={integratedMs} status={slot?.Turn.Status.ToString()??strategy!.Status.ToString()} review_detached_bound={bound} quotes={slot?.Turn.Ranking?.QuoteBoundUsed??strategy?.Selection?.Shortlist.QuotesUsed??0}");
        }
        Assert.Equal(1,session.Current.Workers.Workers.Count(w=>w.Owner==config.Human));
        Assert.True(deferred>0,"The integrated ordinary game should exercise at least one quiet native-only provincial slot.");
        _output.WriteLine($"CONS03 PERF_RESULT physical={physical} owners={civilizations} turns={turns} startup_ms={startup.ElapsedMilliseconds} native_mean_ms={nativeTimes.Average():F1} native_max_ms={nativeTimes.Max()} integrated_mean_ms={integratedTimes.Average():F1} integrated_max_ms={integratedTimes.Max()} deferred={deferred} provincial={provincial} strategic={strategic} expansion_detached_bound={detachedBound} births={births} funded={funded}");
    }

    [Fact]
    public void OrdinaryGameSharesNativeTurnSlotWithStrategicAi()
    {
        var config=SuefExperimentalStartup.TerritorialCandidate(20261013UL,48,3,allocateNewborns:false);
        Assert.All(config.Ai,r=>Assert.True(r.EnableTerritorialStrategic));
        Assert.All(SuefExperimentalStartup.Candidate(20261013UL,48,3).Ai,r=>Assert.False(r.EnableTerritorialStrategic));
        var game=config.Start();
        var session=game.Session;
        int strategicSlots=0,ranked=0;
        var reviewed=new HashSet<CivilizationId>();
        for(int i=0;i<16;i++)
        {
            var before=session.Current;
            var old=game.Player.CaptureContinuation();
            var timer=Stopwatch.StartNew();
            var receipt=game.Player.AdvanceWithReceipt();
            timer.Stop();
            Assert.Same(receipt.Publication,session.LatestAccepted);
            Assert.Equal(before.Revision+1UL,session.Current.Revision);
            Assert.Equal(i+1,session.Accepted.Count);
            var next=game.Player.CaptureContinuation();
            if(receipt.StrategicExpansion is not { } turn)
            {
                Assert.NotNull(receipt.ScheduledExpansion);
                Assert.Null(old.StrategicCommitment);
                continue;
            }
            strategicSlots++;
            Assert.Null(receipt.ScheduledExpansion);
            Assert.Null(receipt.Expansion);
            Assert.Equal(old.ExpansionRoster!.LastReviewed,next.ExpansionRoster!.LastReviewed);
            Assert.Null(next.ExpansionRoster.Commitment);
            Assert.Equal(turn.Commitment,next.StrategicCommitment);
            Assert.Empty(receipt.Publication.Witness.Funding);
            Assert.Empty(receipt.Publication.Witness.ProductiveFunding);
            Assert.Empty(receipt.Publication.Witness.GrowthReservations);
            Assert.All(receipt.Publication.Witness.Commands,c=>Assert.NotEqual(config.Human,c.Owner));
            if(turn.Selection is { } selection)
            {
                ranked++;
                Assert.Equal(0UL,before.Revision%4UL);
                var ai=config.Ai.OrderBy(r=>r.Owner.Value).ToArray();
                var owner=ai[(int)((before.Revision/4UL-1UL)%(ulong)ai.Length)].Owner;
                reviewed.Add(owner);
                Assert.InRange(selection.Shortlist.Discovery.EdgeChecks,0,128);
                Assert.InRange(selection.Shortlist.Discovery.Candidates.Count,0,16);
                Assert.InRange(selection.Shortlist.QuotesUsed,0,32);
                Assert.InRange(selection.DetachedClosesUsed,0,16);
                Assert.All(selection.Shortlist.Discovery.Candidates,c=>{
                    Assert.Equal(owner,c.FirstStep.Owner);
                    Assert.NotEqual(c.SourceProvince,c.DestinationProvince);
                });
                _output.WriteLine($"CONS03 STRATEGIC turn={session.Current.Revision} owner={owner.Value} elapsed_ms={timer.ElapsedMilliseconds} candidates={selection.Shortlist.Discovery.Candidates.Count} quotes={selection.Shortlist.QuotesUsed} detached={selection.DetachedClosesUsed} strategy={selection.Strategy} moves={receipt.Publication.Witness.Commands.Count}");
            }
            if(next.StrategicCommitment is not null)
            {
                using var stream=new MemoryStream();
                Assert.Throws<InvalidDataException>(()=>SuefPlayerContinuationArchive.Write(stream,config.World.Physical,next));
                // In-memory continuation validates the existing accepted route.
                var restored=SuefPlayerSession.RestoreContinuation(session,config.Human,config.Ai,next);
                Assert.Equal(next.StrategicCommitment!.FirstCloseHash,restored.CaptureContinuation().StrategicCommitment!.FirstCloseHash);
            }
        }
        Assert.True(strategicSlots>0);
        Assert.True(ranked>0);
        Assert.Equal(1,session.Current.Workers.Workers.Count(w=>w.Owner==config.Human));
        _output.WriteLine($"CONS03 STRATEGIC_RESULT slots={strategicSlots} ranked={ranked} owners={reviewed.Count}");
    }

    [Fact]
    public void OrdinaryFounderGameReportsActualMultiOwnerProgress()
    {
        const int turns=20;
        var integrated=SuefExperimentalStartup.TerritorialCandidate(20261013UL,48,3,allocateNewborns:false);
        var config=integrated with {Ai=Array.AsReadOnly(integrated.Ai.Select(r=>r with {EnableTerritorialStrategic=false}).ToArray())};
        var game=config.Start();
        var session=game.Session;
        var owners=config.Roster.Civilizations.OrderBy(o=>o.Value).ToArray();
        var aiOwners=config.Ai.Select(r=>r.Owner).OrderBy(o=>o.Value).ToArray();
        Assert.All(config.Ai,r=>Assert.True(r.EnableTerritorialBootstrap));
        Assert.All(SuefExperimentalStartup.Candidate(20261013UL,48,3).Ai,r=>Assert.False(r.EnableTerritorialBootstrap));
        var scopes=game.Player.CaptureContinuation().ExpansionRoster!.Requests;
        Assert.Equal(aiOwners,scopes.Select(r=>r.Policy.Owner).OrderBy(o=>o.Value).ToArray());
        Assert.All(scopes,r=>{
            Assert.Equal(SuefProvincialExpansionMode.WithInvestments,r.Permission.Mode);
            Assert.Equal(r.Policy.Owner,r.InvestmentPolicy!.Owner);
            Assert.Equal(200_000UL,r.InvestmentPolicy.MaxMoneyMicro);
            Assert.Equal(100_000UL,r.InvestmentPolicy.MinimumCashReserveMoneyMicro);
            Assert.Equal(20,r.InvestmentSizes!.MaxDetachedCloses);
        });
        Assert.Equal(owners.Length,session.Current.Workers.Workers.Count);
        var reviewed=new HashSet<CivilizationId>();
        int births=0,moves=0,funding=0,occupationOrders=0,evaluated=0,exact=0,rejected=0,investmentReviews=0,repeatBirths=0;
        for(int i=0;i<turns;i++)
        {
            var before=session.Current;
            var timer=Stopwatch.StartNew();
            var receipt=game.Player.AdvanceWithReceipt();
            timer.Stop();
            var close=receipt.Publication;
            var witness=close.Witness;
            var slot=receipt.ScheduledExpansion!;
            Assert.NotNull(slot);
            Assert.Same(close,session.LatestAccepted);
            Assert.Same(close.State,session.Current);
            Assert.Equal(before.Revision+1UL,close.State.Revision);
            Assert.Equal(i+1,session.Accepted.Count);
            Assert.Empty(receipt.Decisions);
            Assert.Equal(aiOwners,receipt.DeferredOwners.ToArray());
            int born=witness.GrowthReservations.Sum(r=>r.Parents.Count);
            Assert.Equal(before.Workers.Workers.Count+born,close.State.Workers.Workers.Count);
            Assert.InRange(born,0,1);
            Assert.All(witness.GrowthReservations,r=>Assert.Contains(r.Owner,aiOwners));
            foreach(var reservation in witness.GrowthReservations)
            {
                var openingAccount=before.PurchasedDemography.Get(reservation.Owner);
                Assert.Equal(openingAccount.PurchasedWorkers,reservation.PreviousPurchases);
                Assert.Equal(new BigInteger(before.PurchasedDemography.InitialMoneyMicro)<<checked((int)reservation.PreviousPurchases),reservation.MoneyMicro);
                Assert.Equal(openingAccount.PurchasedWorkers+1UL,close.State.PurchasedDemography.Get(reservation.Owner).PurchasedWorkers);
                Assert.True(before.Treasury.Get(reservation.Owner).CashScaled>=
                    reservation.MoneyMicro*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
                var parents=before.Workers.Workers.Where(w=>w.Owner==reservation.Owner).ToArray();
                Assert.Single(parents.Select(w=>(w.CellId,w.TacticalTileId)).Distinct());
                Assert.All(parents,w=>Assert.Equal(PhysicalWorkerActivity.Producing,w.Activity));
                if(close.State.HumanEfficiency!.InheritsNewbornEfficiency)
                    Assert.Single(parents.Select(w=>close.State.HumanEfficiency.ReadProductionEfficiency(w,close.State.Revision)).Distinct());
                if(reservation.PreviousPurchases>0UL)repeatBirths++;
                _output.WriteLine($"CONS03 GROWTH turn={close.State.Revision} owner={reservation.Owner.Value} previous={reservation.PreviousPurchases} cost_micro={reservation.MoneyMicro} parent_count={parents.Length}");
            }
            Assert.All(witness.OccupationOrders,r=>Assert.Contains(r.Owner,aiOwners));
            births+=born;
            moves+=witness.Commands.Count;
            funding+=witness.Funding.Count+witness.ProductiveFunding.Count;
            var paid=witness.Funding.Select(o=>(o.Investor,o.MoneyMicro))
                .Concat(witness.ProductiveFunding.Select(o=>(o.Investor,o.MoneyMicro))).ToArray();
            foreach(var group in paid.GroupBy(o=>o.Investor))
            {
                Assert.Contains(group.Key,aiOwners);
                ulong spent=group.Aggregate(0UL,(sum,o)=>checked(sum+o.MoneyMicro));
                Assert.InRange(spent,1UL,200_000UL);
                Assert.True(before.Treasury.Get(group.Key).CashScaled>=
                    GlobalArenaMoneyScale.FromMoneyMicro(spent+100_000UL));
            }
            occupationOrders+=witness.OccupationOrders.Count;
            var ranking=slot.Turn.Ranking;
            if(ranking is not null)
            {
                Assert.True(slot.Selected.HasValue);
                var selected=slot.Selected.Value;
                reviewed.Add(selected.Owner);
                var request=scopes.Single(r=>SuefProvincialExpansionScope.From(r)==selected);
                Assert.InRange(ranking.Discovery.Examined,0,request.MaxCandidates);
                Assert.InRange(ranking.Alternatives.Count,0,request.MaxEvaluations);
                evaluated+=ranking.Alternatives.Count;
                foreach(var alternative in ranking.Alternatives)
                    _output.WriteLine($"CONS03 SCREEN turn={close.State.Revision} owner={selected.Owner.Value} status={alternative.Status} score_scaled={alternative.ScoreScaled}");
                Assert.InRange(ranking.QuoteBoundUsed,0,request.MaxQuotes);
                Assert.InRange(ranking.BuyerCheckBoundUsed,0L,request.MaxBuyerChecks);
                Assert.InRange(ranking.PathPairs,0L,request.MaxPairs);
                Assert.InRange(ranking.GraphLocations,0L,request.MaxGraphLocations);
                Assert.All(witness.Commands,c=>Assert.Equal(selected.Owner,c.Owner));
                var trials=slot.Turn.BareComparisons;
                var promising=ranking.Alternatives.Where(a=>a.Status==SuefProvincialExpansionScreenStatus.Promising)
                    .Select(a=>a.Candidate.Step).Take(1).ToArray();
                Assert.InRange(trials.Count,0,promising.Length);
                Assert.Equal(promising.Take(trials.Count).ToArray(),trials.Select(c=>c.Step).ToArray());
                exact+=trials.Count;
                foreach(var trial in trials)
                {
                    var status=SuefProvincialEconomicExpansion.NativeStatus(trial,request.Policy.MarginScaled);
                    if(status!=SuefProvincialEconomicExpansionStatus.Submitted)rejected++;
                    Assert.Equal(request.Policy.HorizonTurns,trial.Stay.Turns.Count);
                    Assert.Equal(request.Policy.HorizonTurns,trial.Expand.Turns.Count);
                    _output.WriteLine($"CONS03 EXACT turn={close.State.Revision} owner={selected.Owner.Value} worker={trial.Step.Worker.Value} target={trial.Step.Target.FineStrategicCellId.Value} status={status} travel_micro={trial.CrossingDurationMicro} operating_delta={trial.IncrementalOperatingResultScaled} cash_delta={trial.IncrementalClosingCashScaled}");
                }
                if(slot.Turn.Automation?.Investment is { } investment)
                {
                    Assert.Empty(trials);
                    Assert.Same(close,investment.Publication);
                    Assert.InRange(investment.Review.DetachedCloseBound,1,request.InvestmentSizes!.MaxDetachedCloses);
                    var c=investment.Review.Comparison??throw new InvalidOperationException("Missing matched investment evidence.");
                    investmentReviews++;
                    var expected=investment.Strategy switch
                    {
                        SuefProvincialExpansionStrategy.Stay=>c.Bare.Stay.Turns[0].Hash,
                        SuefProvincialExpansionStrategy.Bare=>c.Bare.Expand.Turns[0].Hash,
                        SuefProvincialExpansionStrategy.Logistics=>c.Logistics.Invested[0].Close.Hash,
                        SuefProvincialExpansionStrategy.Productive=>c.Productive.Invested[0].Close.Hash,
                        SuefProvincialExpansionStrategy.Combined=>c.Combined[0].Close.Hash,
                        _=>throw new InvalidOperationException("Unknown expansion strategy.")
                    };
                    Assert.Equal(expected,close.Hash);
                    Assert.Equal(investment.Strategy==SuefProvincialExpansionStrategy.Stay?0:1,witness.Commands.Count);
                    Assert.Equal(investment.Strategy is SuefProvincialExpansionStrategy.Logistics or SuefProvincialExpansionStrategy.Combined?1:0,witness.Funding.Count);
                    Assert.Equal(investment.Strategy is SuefProvincialExpansionStrategy.Productive or SuefProvincialExpansionStrategy.Combined?1:0,witness.ProductiveFunding.Count);
                    _output.WriteLine($"CONS03 INVEST turn={close.State.Revision} owner={selected.Owner.Value} strategy={investment.Strategy} status={investment.Review.Status} detached_bound={investment.Review.DetachedCloseBound} bare_cash_delta={c.Bare.IncrementalClosingCashScaled} ground_cash_delta={c.Logistics.IncrementalCashAgainstStayScaled} productive_cash_delta={c.Productive.IncrementalCashAgainstStayScaled} combined_cash_delta={c.IncrementalCashAgainstStayScaled}");
                }
                else if(slot.Turn.Automation?.Bare is { } bare)
                {
                    Assert.Empty(trials);
                    Assert.Same(close,bare.Publication);
                    Assert.Empty(paid);
                    exact++;
                }
                else if(promising.Length!=0 && slot.Turn.Automation is null)
                {
                    Assert.NotEmpty(trials);
                    var accepted=trials.LastOrDefault(c=>SuefProvincialEconomicExpansion.NativeStatus(c,request.Policy.MarginScaled)==SuefProvincialEconomicExpansionStatus.Submitted);
                    if(accepted is null)
                    {
                        Assert.Equal(promising.Length,trials.Count);
                        Assert.Empty(witness.Commands);
                        Assert.Equal(trials[0].Stay.Turns[0].Hash,close.Hash);
                    }
                    else
                    {
                        Assert.Same(trials[^1],accepted);
                        Assert.Equal(accepted.Step,Assert.Single(witness.Commands));
                        Assert.Equal(accepted.Expand.Turns[0].Hash,close.Hash);
                    }
                }
            }
            _output.WriteLine($"CONS03 TURN turn={close.State.Revision} elapsed_ms={timer.ElapsedMilliseconds} status={slot.Turn.Status} selected={slot.Selected?.Owner.Value ?? 0UL} candidates={ranking?.Discovery.Candidates.Count ?? 0} examined={ranking?.Discovery.Examined ?? 0} evaluated={ranking?.Alternatives.Count ?? 0} preferred={(ranking?.Preferred is not null ? 1 : 0)} limited={(ranking?.BudgetLimited==true ? 1 : 0)} quotes={ranking?.QuoteBoundUsed ?? 0} buyer_checks={ranking?.BuyerCheckBoundUsed ?? 0} path_pairs={ranking?.PathPairs ?? 0} graph_locations={ranking?.GraphLocations ?? 0} births={born} moves={witness.Commands.Count} funding={witness.Funding.Count+witness.ProductiveFunding.Count} construction_assignments={witness.Construction.Count+witness.ProductiveConstruction.Count} occupation_orders={witness.OccupationOrders.Count} deferred_h7={receipt.DeferredOwners.Count}");
            foreach(var owner in owners)
            {
                var report=SuefPlayerEconomicReport.Read(owner,session.Accepted);
                var row=report.History[^1];
                Assert.Equal(close.State.Treasury.Get(owner).CashScaled,row.CashScaled);
                Assert.True(row.MaintenanceSettled);
                var people=close.State.Workers.Workers.Where(w=>w.Owner==owner).ToArray();
                Assert.Equal(people.Length,row.Population);
                var produced=report.Commodities.Aggregate(BigInteger.Zero,(sum,c)=>sum+c.ProducedMicro);
                var sold=report.Commodities.Aggregate(BigInteger.Zero,(sum,c)=>sum+c.DomesticSoldMicro+c.ExportedMicro);
                var imported=report.Commodities.Aggregate(BigInteger.Zero,(sum,c)=>sum+c.ImportedMicro);
                int donors=people.Where(w=>w.TacticalTileId.HasValue &&
                    w.Activity!=PhysicalWorkerActivity.Traveling).GroupBy(w=>w.TacticalTileId!.Value)
                    .Count(g=>g.Count()>=2 && g.Any(w=>w.Activity==PhysicalWorkerActivity.Producing));
                _output.WriteLine($"CONS03 OWNER turn={row.Turn} owner={owner.Value} population={row.Population} cash_scaled={row.CashScaled} operating_scaled={row.OperatingResultScaled} production_micro={produced} sold_micro={sold} imports_micro={imported} growth_debit_scaled={row.GrowthDebitScaled} investment_debit_scaled={row.InfrastructureDebitScaled} maintenance_scaled={row.MaintenanceDebitScaled} active_projects={close.State.Constructions.Projects.Count(p=>p.Investor==owner && p.IsActivated)+close.State.ProductiveInfrastructure.Projects.Count(p=>p.Investor==owner && p.IsActivated)} idle={people.Count(w=>w.Activity==PhysicalWorkerActivity.Other)} pending_travel={close.State.EdgeTravels.Pending.Count(p=>p.Owner==owner)} donor_nodes={donors}");
            }
        }
        // No required winner, injected cash, duplicate founders or artificial
        // margin. A rejected payback estimate is not coerced into a purchase.
        Assert.True(births>=aiOwners.Length);
        Assert.All(aiOwners,owner=>Assert.True(session.Current.PurchasedDemography.Get(owner).PurchasedWorkers>=1UL));
        Assert.True(occupationOrders>=aiOwners.Length);
        // Known ordinary seed reached two real donor nuclei in CONS-03B.
        // Require actual economic evaluation, not an artificially winning move.
        Assert.True(evaluated>0,"The integrated expansion budget must admit a complete comparison after founder growth.");
        Assert.True(exact+investmentReviews>0,"Admissible candidates must receive native review.");
        Assert.True(investmentReviews>0,"The integrated founder game must reach an actual funded alternative comparison.");
        Assert.Equal(1,session.Current.Workers.Workers.Count(w=>w.Owner==config.Human));
        _output.WriteLine($"CONS03 RESULT turns={turns} owners={owners.Length} reviewed_owners={reviewed.Count} births={births} moves={moves} funding={funding} occupation_orders={occupationOrders} evaluated={evaluated} exact={exact} rejected={rejected} investment_reviews={investmentReviews} repeat_births={repeatBirths}");
    }
}
