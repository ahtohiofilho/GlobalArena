using System.Diagnostics;
using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

// Deliberate cost characterization, not a balance test or timing gate.
// Same generated planet, founding census, policies and accepted opening.
// Prohibitive decision margin isolates additional planning cost without
// making either comparison branch change the economic trajectory.
public sealed class SuefTileDiscoveryCostDiagnosticsTests
{
    private readonly ITestOutputHelper _output;
    public SuefTileDiscoveryCostDiagnosticsTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void ObservePairedOrdinaryAndIntegratedTurnsOnSevenFounderPlanet()
    {
        const ulong seed=20261013UL;
        var setup=Stopwatch.StartNew();
        var config=SuefExperimentalStartup.Candidate(seed,48,7,1U);
        var game=config.Start();var rules=config.Rules;var geography=game.Geography;
        var genesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            game.Session.Current.Workers,rules.Nutrition);
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,
            primaryProduction:game.Session.CurrentProvider.PrimaryProduction!,
            // Tile productivity uses its own discovery scheduler; the
            // legacy market-event threshold requires legacy auto-allocation,
            // which is intentionally disabled in both measured branches.
            purchasedGrowth:rules.Growth,inventoryDemand:rules.InventoryDemand,
            capitalTrackingInertiaDenominator:rules.CapitalLossPolicy?.Inertia.Denominator,
            capitalLossPreviewPolicy:rules.CapitalLossPolicy,settleExperimentalMaintenance:true);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,
            rules.Settlement,rules.Cycle,specializeTiles:true,tileProductivity:true);
        setup.Stop();
        var none=Array.Empty<SuefFounderStep>();
        var warmup=Stopwatch.StartNew();
        session.Advance(none);
        warmup.Stop();
        var opening=session.Current;
        Assert.Equal(7,opening.Workers.Workers.Count);
        Assert.Equal(7,opening.Civilizations.Civilizations.Count);
        _output.WriteLine(FormattableString.Invariant(
            $"GA_ECON_TERR06C WORLD seed={seed} physical=48 regional=8 workers={opening.Workers.Workers.Count} setup_ms={setup.Elapsed.TotalMilliseconds:F3} initial_close_ms={warmup.Elapsed.TotalMilliseconds:F3}"));
        // Existing laboratory sizing references, not gameplay calibration.
        // All families enabled; native eligibility determines actual work.
        const ulong amount=100_000UL;
        var limits=new SuefTileShortlistLimits(4,1024,100_000L,16,1024L,10_000_000L,16,16);
        var owners=opening.Workers.Workers.Where(w=>w.Owner!=config.Human)
            .OrderBy(w=>w.Owner.Value).Select(w=>new SuefTileDiscoveryRequest(w.Owner,2,0,
                SuefTileFinalistObjective.CashAndSurvivingCapital,BigInteger.Pow(10,100),limits,
                true,true,true,null,new SuefProvincialInvestmentPolicy(w.Owner,
                    new[]{new SuefProvincialInvestmentPermission(w.CellId,true,false,amount)},amount,0UL),
                new[]{amount})).ToArray();
        Assert.Equal(6,owners.Length);
        var request=new SuefCollectiveTileDiscoveryRequest(owners,limits);
        var ordinary=session.ForkForDiagnostics();
        var integrated=session.ForkForDiagnostics();
        ordinary.MeasureTurnPhases=true;integrated.MeasureTurnPhases=true;
        double ordinaryTotal=0,integratedTotal=0;
        long ordinaryBytes=0,integratedBytes=0;
        int completed=0,refused=0,nativeCloses=0;
        // Two paired observations on successive accepted openings.
        // Alternate order to reduce systematic warm-cache/JIT advantage.
        for(int i=0;i<2;i++)
        {
            var before=ordinary.Current.Revision;
            Assert.Equal(before,integrated.Current.Revision);
            SuefFirstEconomicPublication? plain=null;
            SuefCollectiveTileDiscoveryReceipt? review=null;
            double plainMs=0,reviewMs=0;
            long plainBytes=0,reviewBytes=0;
            void Ordinary()
            {
                long at=Stopwatch.GetTimestamp(),allocated=GC.GetAllocatedBytesForCurrentThread();
                plain=ordinary.Advance(none);
                plainMs=Stopwatch.GetElapsedTime(at).TotalMilliseconds;
                plainBytes=GC.GetAllocatedBytesForCurrentThread()-allocated;
            }
            void Integrated()
            {
                long at=Stopwatch.GetTimestamp(),allocated=GC.GetAllocatedBytesForCurrentThread();
                review=integrated.AdvanceWithCollectiveTileDiscovery(request,none);
                reviewMs=Stopwatch.GetElapsedTime(at).TotalMilliseconds;
                reviewBytes=GC.GetAllocatedBytesForCurrentThread()-allocated;
            }
            if(i==0){Ordinary();Integrated();}else{Integrated();Ordinary();}
            Assert.NotNull(plain);Assert.NotNull(review);
            Assert.Null(review!.Review?.Decision.Selected);
            Assert.Equal(plain!.Hash,review.Publication.Hash);
            Assert.Equal(before+1UL,review.Publication.State.Revision);
            Assert.Equal(owners[i].Owner,review.AssessedOwner);
            var shortlist=review.Review?.Shortlist;
            int closes=shortlist?.Review.NativeCloseCount??0;
            if(shortlist is not null)
            {
                completed++;
                Assert.InRange(shortlist.ExaminedCandidates,0,limits.MaxCandidates);
                Assert.InRange(shortlist.QuoteCount,0,limits.MaxQuotes);
                Assert.InRange(shortlist.BuyerChecks,0L,limits.MaxBuyerChecks);
                Assert.InRange(closes,0,limits.MaxNativeCloses);
            }
            if(review.Status==SuefTerritorialAutomationStatus.BudgetDeferred)refused++;
            nativeCloses+=closes;
            var phase=integrated.LastTurnPhaseMetrics!;
            var plainPhase=ordinary.LastTurnPhaseMetrics!;
            double acceptedMs=(phase.Proposal?.Milliseconds??0)+phase.Verification.Milliseconds+phase.Publication.Milliseconds;
            double plainAcceptedMs=(plainPhase.Proposal?.Milliseconds??0)+plainPhase.Verification.Milliseconds+plainPhase.Publication.Milliseconds;
            ordinaryTotal+=plainMs;integratedTotal+=reviewMs;
            ordinaryBytes+=plainBytes;integratedBytes+=reviewBytes;
            _output.WriteLine(FormattableString.Invariant(
                $"GA_ECON_TERR06C PAIR turn={before+1UL} owner={review.AssessedOwner?.Value} status={review.Status} ordinary_ms={plainMs:F3} integrated_ms={reviewMs:F3} ordinary_accepted_ms={plainAcceptedMs:F3} integrated_accepted_ms={acceptedMs:F3} integrated_other_ms={reviewMs-acceptedMs:F3} ordinary_bytes={plainBytes} integrated_bytes={reviewBytes} candidates={shortlist?.ExaminedCandidates} quotes={shortlist?.QuoteCount} buyer_checks={shortlist?.BuyerChecks} investment_checks={shortlist?.InvestmentChecks} growth_cohorts={shortlist?.GrowthCohorts} growth_evidence={shortlist?.Growth?.Evidence} completed_logical_closes={closes} next_family_limit={review.Review?.NextFamilyLimit} hash={plain.Hash.HexDigest}"));
        }
        Assert.Same(opening,session.Current);
        _output.WriteLine(FormattableString.Invariant(
            $"GA_ECON_TERR06C SUMMARY pairs=2 completed_reviews={completed} budget_refusals={refused} completed_logical_closes={nativeCloses} ordinary_total_ms={ordinaryTotal:F3} integrated_total_ms={integratedTotal:F3} extra_total_ms={integratedTotal-ordinaryTotal:F3} ordinary_bytes={ordinaryBytes} integrated_bytes={integratedBytes}"));
    }
}
