using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTileFinalistReviewTests
{
    [Fact]
    public void DiscoveryCapacityShrinksOnlyAfterRefusalAndRetainsSingleton()
    {
        var full=SuefTileDiscoveryCapacity.Full;
        Assert.Equal(4,full.FamilyLimit);
        var reduced=full.AfterRefusal(4);
        Assert.Equal(3,reduced.FamilyLimit);
        Assert.Equal(1,reduced.AfterRefusal(2).FamilyLimit);
        Assert.Equal(1,reduced.AfterRefusal(1).FamilyLimit);
        Assert.Equal(4,full.FamilyLimit);
        Assert.Throws<ArgumentOutOfRangeException>(()=>reduced.AfterRefusal(4));
        Assert.Throws<ArgumentOutOfRangeException>(()=>reduced.AfterRefusal(0));
    }

    [Fact]
    public void CashRankUsesExactLotteryValueStrictMarginAndStableTies()
    {
        var conversion=new SuefTileFinalistCashChoice(SuefTileFinalistKind.Specialization,10,1);
        var migration=new SuefTileFinalistCashChoice(SuefTileFinalistKind.Migration,10,1);
        var growth=new SuefTileFinalistCashChoice(SuefTileFinalistKind.DemographicGrowth,31,3);
        var rows=new[]{conversion,migration,growth};
        Assert.Equal(growth,SuefTileFinalistCashDecision.Select(rows,10));
        Assert.Equal(growth,SuefTileFinalistCashDecision.Select(rows.Reverse(),0));
        Assert.Null(SuefTileFinalistCashDecision.Select(rows,11));
        Assert.Equal(conversion,SuefTileFinalistCashDecision.Select(new[]{migration,conversion,growth with {Numerator=30}},0));
        Assert.Null(SuefTileFinalistCashDecision.Select(new[]{growth with {Numerator=0}},0));
        Assert.Null(SuefTileFinalistCashDecision.Select(Array.Empty<SuefTileFinalistCashChoice>(),0));
        Assert.Throws<ArgumentException>(()=>SuefTileFinalistCashDecision.Select(new[]{growth with {Denominator=0}},0));
        Assert.Throws<ArgumentException>(()=>SuefTileFinalistCashDecision.Select(new[]{growth,growth},0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefTileFinalistCashDecision.Select(rows,-1));
    }

    [Fact]
    public void AllFinalistsShareNativeHorizonAndCompleteLotteryDoesNotDraw()
    {
        const ulong U=1_000_000UL;
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),template.World,1);
        config=config with {Rules=config.Rules with {
            Production=config.Rules.Production with {CropYieldMicro=6_250_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();var rules=config.Rules;var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var first=Assert.Single(game.Session.Current.Workers.Workers);
        var owner=first.Owner;var node=first.TacticalTileId!.Value;
        var second=new PhysicalWorkerRuntimeRecord(new(first.Id.Value+1UL),owner,first.CellId,
            first.Commodity,first.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,first.DemandMultiplierMicro,node,first.Occupation);
        var topology=geography.Surface.Source.World.PhysicalTopology;
        WorldState.SuefGenesisExploration? genesis=null;SuefFounderStep step=default;
        foreach(var other in topology.Cells[checked((int)node.FineStrategicCellId.Value-1)].AdjacentCellIds
            .Where(id=>geography.Surface.SurfaceAt(id)==FoundationFineSurfaceKind.Land)
            .Select(id=>new PhysicalTacticalTileId(topology.Parameters,id))
            .SelectMany(tile=>primary.Crops.Values.Select(item=>(Tile:tile,Item:item,
                Output:primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput)))
            .Where(c=>c.Output>0UL).OrderByDescending(c=>c.Output)
            .ThenBy(c=>c.Tile.FineStrategicCellId.Value).ThenBy(c=>c.Item.Value))
        {
            var region=geography.Boards.Where(p=>p.Value.Contains(other.Tile.FineStrategicCellId))
                .OrderBy(p=>p.Key.Value).First().Key;
            var third=new PhysicalWorkerRuntimeRecord(new(first.Id.Value+2UL),owner,region,other.Item,other.Output,
                PhysicalWorkerActivity.Producing,first.DemandMultiplierMicro,other.Tile,PhysicalWorkerOccupation.Agriculture);
            var proposed=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
                new PhysicalWorkerRuntimeState(new[]{first,second,third},true,true),rules.Nutrition);
            if(!proposed.KnownLand(owner).Crossings.Any(e=>
                (e.A==node&&e.B==other.Tile)||(e.B==node&&e.A==other.Tile)))continue;
            genesis=proposed;step=new(owner,third.Id,other.Tile,node);break;
        }
        Assert.NotNull(genesis);
        int effort=genesis!.QuoteTimedStep(step).Effort;
        var time=new SuefPhysicalCalendarPolicy(checked((uint)(effort*2)));
        var loss=rules.CapitalLossPolicy!;
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            purchasedGrowth:new SuefPurchasedGrowthPricePolicy(1UL),inventoryDemand:rules.InventoryDemand!,
            capitalTrackingInertiaDenominator:loss.Inertia.Denominator,capitalLossPreviewPolicy:loss,settleExperimentalMaintenance:true);
        var session=new SuefConsecutiveEconomicSession(genesis,time,provider,rules.Settlement,rules.Cycle,
            specializeTiles:true,tileProductivity:true);
        var none=Array.Empty<SuefFounderStep>();session.Advance(none);
        var opening=session.Current;var accepted=session.LatestAccepted;
        var paths=session.CaptureMultiOwnerTerritorialPaths(2,2L,int.MaxValue);
        var specialization=session.PreviewTileNutritionHorizon(paths,owner,node,first.Id,200,2000L);
        var selected=specialization.Options.Where(o=>o.First.Choice!.Orders.Count>0)
            .OrderByDescending(o=>o.Result(owner)).ThenBy(o=>o.First.Choice!.Item.Value).First();
        // The initial native economy must be able to afford the small
        // real funding; no cash injection or changed production contract.
        const ulong amount=1_000UL;
        Assert.True(opening.Treasury.Get(owner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(amount));
        var funding=new SuefProductiveFundingOrder(owner,
            new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture),amount);
        var permission=new SuefProvincialInvestmentPolicy(owner,
            new[]{new SuefProvincialInvestmentPermission(first.CellId,true,false,amount)},amount,0UL);
        var investment=session.AssessTileProductiveInvestment(permission,first.CellId,funding,second.Id,2*U);
        var migration=session.AssessTileMigration(step,2*U,0,200);
        var growth=session.AssessTileGrowth(owner,2*U,0,3);
        Assert.Equal(SuefAiGrowthEvidence.CompleteConditional,growth.Evidence);
        Assert.Equal(3,growth.ParentCount);
        var baselineFirst=session.ForkForDiagnostics().Advance(none);
        var parents=SuefPurchasedGrowthAdmission.EligibleParents(opening,geography,owner);
        var actualGroups=SuefTileBirthEquivalence.Capture(baselineFirst.State,parents);
        Assert.Equal(3,actualGroups.Sum(g=>g.ParentCount));
        int required=2*(4+actualGroups.Length);
        Assert.Throws<SuefTileShortlistBudgetExceededException>(()=>session.CompareTileFinalists(owner,2,required-1,specialization,migration,investment,growth));
        var limits=new SuefTileShortlistLimits(4,1000,10000L,2,2L,int.MaxValue,3,required);
        var request=new SuefTileShortlistRequest(owner,2,0,
            new[]{new SuefTileSpecializationNomination(node,first.Id)},new[]{step},permission,
            new[]{new SuefTileInvestmentNomination(first.CellId,funding,second.Id)},true,limits);
        Assert.Throws<SuefTileShortlistBudgetExceededException>(()=>session.ReviewTileShortlist(request with {Limits=limits with {MaxCandidates=3}}));
        Assert.Throws<SuefTileShortlistBudgetExceededException>(()=>session.ReviewTileShortlist(request with {Limits=limits with {MaxQuotes=1}}));
        var shortlist=session.ReviewTileShortlist(request);
        Assert.Equal(4,shortlist.ExaminedCandidates);
        Assert.Equal(1,shortlist.InvestmentChecks);
        Assert.Equal(growth.Cohorts.Count,shortlist.GrowthCohorts);
        Assert.Equal(shortlist.Specialization!.QuoteCount+shortlist.Migration!.QuoteCount,shortlist.QuoteCount);
        Assert.Equal(shortlist.Specialization.BuyerChecks,shortlist.BuyerChecks);
        Assert.Equal(step,shortlist.Migration.Step);
        Assert.Equal(funding,Assert.Single(shortlist.Investment!.Draft.Productive));
        Assert.Equal(growth.Score,shortlist.Growth!.Score);
        Assert.Equal(specialization.Improvement?.Result(owner),shortlist.Specialization.Improvement?.Result(owner));
        var review=shortlist.Review;
        // Exercise real discovery using the existing small world, with
        // an explicit prohibitive margin to isolate scheduling from
        // speculative interventions. One slot rotates across families.
        var discovery=new SuefTileDiscoveryRequest(owner,2,0,SuefTileFinalistObjective.CashAndSurvivingCapital,
            BigInteger.Pow(10,100),limits with {MaxCandidates=1,MaxNativeCloses=16},
            true,true,true,null,permission,new[]{amount});
        var rotating=session.ForkForDiagnostics();
        var one=rotating.AdvanceWithDiscoveredTileOpportunities(discovery,none);
        Assert.Equal(SuefTerritorialAutomationStatus.Planned,one.Status);
        Assert.Single(one.Specializations);Assert.Empty(one.Migrations);
        Assert.Empty(one.Investments);Assert.False(one.GrowthNominated);Assert.Null(one.Decision.Selected);
        Assert.Equal(review.Baseline[0].Hash,one.Decision.Publication.Hash);
        var two=rotating.AdvanceWithDiscoveredTileOpportunities(discovery,none);
        // Migration may become unaffordable; whichever family is next,
        // it must not repeat the first specialization ahead of the tail.
        Assert.Empty(two.Specializations);
        Assert.True(two.Migrations.Count+two.Investments.Count+(two.GrowthNominated?1:0)<=1);
        Assert.Null(two.Decision.Selected);
        var budgetFork=session.ForkForDiagnostics();
        var tight=discovery with {Limits=discovery.Limits with {MaxQuotes=1}};
        var deferredDiscovery=budgetFork.AdvanceWithDiscoveredTileOpportunities(tight,none);
        Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,deferredDiscovery.Status);
        Assert.Null(deferredDiscovery.Shortlist);Assert.True(deferredDiscovery.RemainingSpecializations>0);
        Assert.Equal(review.Baseline[0].Hash,deferredDiscovery.Decision.Publication.Hash);
        Assert.Equal(0,deferredDiscovery.LastFamily);
        Assert.Equal(1,deferredDiscovery.NextFamilyLimit);
        // A failed conversion must not monopolize the next opening.
        // Growth remains explicitly enabled even if cash later falls.
        var retry=budgetFork.AdvanceWithDiscoveredTileOpportunities(tight,none);
        Assert.Empty(retry.Specializations);
        Assert.True(retry.Migrations.Count+retry.Investments.Count+(retry.GrowthNominated?1:0)<=1);
        Assert.Null(retry.Decision.Selected);
        // Force a refused multi-family batch and confirm that its next
        // review is smaller without consuming unreviewed conversion heads.
        var batchFork=session.ForkForDiagnostics();
        var batch=tight with {Limits=tight.Limits with {MaxCandidates=4}};
        var refused=batchFork.AdvanceWithDiscoveredTileOpportunities(batch,none);
        Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,refused.Status);
        int families=(refused.Specializations.Count>0?1:0)+(refused.Migrations.Count>0?1:0)+
            (refused.Investments.Count>0?1:0)+(refused.GrowthNominated?1:0);
        Assert.True(families>1);
        Assert.Equal(families-1,refused.NextFamilyLimit);
        Assert.True(refused.RemainingSpecializations>0);
        var smaller=batchFork.AdvanceWithDiscoveredTileOpportunities(batch,none);
        int attempted=(smaller.Specializations.Count>0?1:0)+(smaller.Migrations.Count>0?1:0)+
            (smaller.Investments.Count>0?1:0)+(smaller.GrowthNominated?1:0);
        Assert.True(attempted<=refused.NextFamilyLimit);
        Assert.Null(smaller.Decision.Selected);
        // Budget or policy edits explicitly allow the original capacity.
        var reset=batchFork.AdvanceWithDiscoveredTileOpportunities(batch with {
            EnableSpecialization=false,EnableMigration=false,EnableGrowth=false,
            InvestmentSizes=Array.Empty<ulong>()},none);
        Assert.Equal(SuefTerritorialAutomationStatus.DisabledScope,reset.Status);
        Assert.Equal(4,reset.NextFamilyLimit);
        var disabled=session.ForkForDiagnostics().AdvanceWithDiscoveredTileOpportunities(
            discovery with {EnabledProvinces=Array.Empty<StrategicCellId>(),EnableGrowth=false},none);
        Assert.Equal(SuefTerritorialAutomationStatus.DisabledScope,disabled.Status);
        Assert.Null(disabled.Shortlist);Assert.Equal(review.Baseline[0].Hash,disabled.Decision.Publication.Hash);
        var explicitDiscovery=session.ForkForDiagnostics().AdvanceWithDiscoveredTileOpportunities(discovery,new[]{step});
        Assert.Equal(SuefTerritorialAutomationStatus.ExplicitOrders,explicitDiscovery.Status);
        Assert.True(explicitDiscovery.Decision.DeferredForExplicitOrders);
        Assert.Null(explicitDiscovery.Shortlist);
        Assert.Equal(review.Alternatives.Single(a=>a.Kind==SuefTileFinalistKind.Migration).Turns[0].Hash,
            explicitDiscovery.Decision.Publication.Hash);
        Assert.Same(opening,session.Current);
        Assert.True(review.IsCurrent);Assert.Same(opening,session.Current);Assert.Same(accepted,session.LatestAccepted);
        Assert.Equal(required,review.NativeCloseCount);
        Assert.Equal(3,review.Alternatives.Count);
        Assert.Empty(review.Deferred);
        var lottery=Assert.IsType<SuefTileGrowthFinalist>(review.Growth);
        Assert.Equal(3,lottery.ParentCount);
        Assert.Equal(actualGroups.Length,lottery.Outcomes.Count);
        Assert.Equal(2,lottery.Outcomes.Where(o=>o.Node==node).Sum(o=>o.ParentCount));
        Assert.Equal(1,Assert.Single(lottery.Outcomes,o=>o.Node==step.Origin).ParentCount);
        // Full per-parent enumeration is retained only as a diagnostic
        // oracle. Compare the complete multiset of native cash paths,
        // not just one sampled parent or rounded expected money.
        var ungrouped=session.ReviewHypotheticalGrowth(owner,parents,growth.PurchaseCostScaled!.Value,
            2,baselineFirst,6,groupEquivalent:false);
        Assert.Equal(3,ungrouped.Length);
        foreach(var nodeGroup in ungrouped.GroupBy(o=>o.Node))
        {
            string Path(SuefTileGrowthFinalistOutcome o)=>string.Join("|",o.CashByTurnScaled)+":"+string.Join("|",o.CapitalByTurnScaled);
            var expected=nodeGroup.Select(Path).OrderBy(x=>x).ToArray();
            var compressed=lottery.Outcomes.Where(o=>o.Node==nodeGroup.Key)
                .SelectMany(o=>Enumerable.Repeat(Path(o),o.ParentCount))
                .OrderBy(x=>x).ToArray();
            Assert.Equal(expected,compressed);
        }
        Assert.All(lottery.Outcomes,o=>Assert.Equal(review.Baseline[0].CashScaled-growth.PurchaseCostScaled!.Value,o.CashByTurnScaled[0]));
        Assert.Equal(lottery.Outcomes.Aggregate(BigInteger.Zero,(sum,o)=>sum+
            o.ParentCount*(o.CashByTurnScaled[^1]-review.Baseline[^1].CashScaled)),lottery.IncrementalCashNumerator);
        Assert.Equal(lottery.Outcomes.Aggregate(BigInteger.Zero,(sum,o)=>sum+
            o.ParentCount*(o.CapitalByTurnScaled[^1]-review.Baseline[^1].SurvivingCapitalScaled)),lottery.IncrementalCapitalNumerator);
        Assert.All(lottery.Outcomes,o=>Assert.Equal(review.Baseline[0].SurvivingCapitalScaled,o.CapitalByTurnScaled[0]));
        // Actual purchase only in the regression oracle, after forecast.
        var actual=session.ForkForDiagnostics();
        var birth=actual.AdvanceWithGrowthDrafts(new[]{actual.PrepareGrowthDraft(owner).WithQuantity(1UL)},none);
        var afterBirth=actual.Advance(none);
        var bornAt=Assert.Single(Assert.Single(birth.Witness.GrowthReservations).Parents).Node;
        Assert.Contains(lottery.Outcomes,o=>o.Node==bornAt&&o.CashByTurnScaled.SequenceEqual(
            new[]{birth.State.Treasury.Get(owner).CashScaled,afterBirth.State.Treasury.Get(owner).CashScaled}));
        Assert.Throws<SuefTileShortlistBudgetExceededException>(()=>session.CompareTileFinalists(owner,2,2*(1+actualGroups.Length)-1,growth:growth));
        var denied=session.AssessTileGrowth(owner,2*U,opening.Treasury.Get(owner).CashScaled,3);
        var deferred=session.CompareTileFinalists(owner,2,1,growth:denied);
        Assert.Equal(0,deferred.NativeCloseCount);Assert.Null(deferred.Growth);
        Assert.Equal(SuefTileFinalistDeferralReason.GrowthEvidenceIncomplete,Assert.Single(deferred.Deferred).Reason);
        var rejected=Assert.Throws<InvalidOperationException>(()=>session.AdvanceVerified(accepted!.Witness with {HypotheticalGrowth=true}));
        Assert.Contains("Hypothetical growth",rejected.Message);
        Assert.Throws<InvalidOperationException>(()=>session.ForkForDiagnostics().CompareTileFinalists(owner,2,8,migration:migration));
        void Verify(IReadOnlyList<SuefTileFinalistTurn> rows,Func<SuefConsecutiveEconomicSession,SuefFirstEconomicPublication> firstClose)
        {
            var fork=session.ForkForDiagnostics();
            var closes=new[]{firstClose(fork),fork.Advance(none)};
            Assert.Equal(closes.Select(c=>c.Hash).ToArray(),rows.Select(r=>r.Hash).ToArray());
            for(int i=0;i<rows.Count;i++)
            {
                Assert.Empty(closes[i].Witness.GrowthReservations);
                var finance=closes[i].Sustainability!.Finances.Single(f=>f.Owner==owner);
                Assert.Equal(closes[i].State.Treasury.Get(owner).CashScaled,rows[i].CashScaled);
                Assert.Equal(finance.OperatingResultScaled,rows[i].OperatingResultScaled);
                Assert.Equal(finance.BurdenScaled,rows[i].MaintenanceScaled);
                var state=closes[i].State;
                var stocks=SuefSurvivingCapitalLedger.Commissioned(state.Constructions,state.ProductiveInfrastructure);
                var expectedStock=stocks.Where(p=>p.Key.Owner==owner).Aggregate(BigInteger.Zero,(sum,p)=>sum+
                    (p.Value-(state.SuefCapitalTracking?.Read(p.Key,p.Value).CumulativeLossMoneyMicro??0UL))*
                    GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
                Assert.Equal(expectedStock,rows[i].SurvivingCapitalScaled);
                Assert.Equal(rows[i].CashScaled+expectedStock,rows[i].CashAndCapitalScaled);
            }
        }
        Verify(review.Baseline,fork=>fork.Advance(none));
        foreach(var arm in review.Alternatives)
        {
            Assert.Equal(arm.Turns[^1].CashScaled-review.Baseline[^1].CashScaled,arm.IncrementalClosingCashScaled);
            Assert.Equal(arm.Turns[^1].SurvivingCapitalScaled-review.Baseline[^1].SurvivingCapitalScaled,
                arm.IncrementalClosingCapitalScaled);
            switch(arm.Kind)
            {
                case SuefTileFinalistKind.Specialization:
                    Verify(arm.Turns,fork=>fork.Advance(none,occupationOrders:selected.First.Choice!.Orders));break;
                case SuefTileFinalistKind.Migration:
                    Verify(arm.Turns,fork=>fork.Advance(new[]{step}));break;
                case SuefTileFinalistKind.ProductiveCapital:
                    Verify(arm.Turns,fork=>fork.Advance(none,productiveFunding:new[]{funding},
                        productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(second.Id,1UL)}));break;
                default:throw new InvalidOperationException("Unexpected finalist.");
            }
        }
        var capitalArm=review.Alternatives.Single(a=>a.Kind==SuefTileFinalistKind.ProductiveCapital);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(amount),capitalArm.Turns[0].SurvivingCapitalScaled);
        Assert.InRange(capitalArm.Turns[^1].SurvivingCapitalScaled,BigInteger.Zero,capitalArm.Turns[0].SurvivingCapitalScaled);
        // Manual commands take precedence even if a current review exists.
        // An empty review needs no detached closes.
        var manual=session.ForkForDiagnostics();
        var manualReview=manual.CompareTileFinalists(owner,2,1);
        var manualClose=manual.AdvanceWithTileFinalistCashDecision(manualReview,0,new[]{step});
        Assert.True(manualClose.DeferredForExplicitOrders);Assert.Null(manualClose.Selected);
        Assert.Equal(review.Alternatives.Single(a=>a.Kind==SuefTileFinalistKind.Migration).Turns[0].Hash,
            manualClose.Publication.Hash);
        Assert.Throws<InvalidOperationException>(()=>session.ForkForDiagnostics()
            .AdvanceWithTileFinalistCashDecision(review,0,none));
        Assert.Null(review.SelectCashChoice(BigInteger.Pow(10,100)));
        var winner=review.SelectCashChoice(0);
        // Independent exact inequality check against every reviewed arm.
        if(winner is not null)
        {
            Assert.True(winner.Numerator.Sign>0);
            foreach(var arm in review.Alternatives)
                Assert.True(winner.Numerator>=arm.IncrementalClosingCashScaled*winner.Denominator);
            Assert.True(winner.Numerator*lottery.ParentCount>=lottery.IncrementalCashNumerator*winner.Denominator);
        }
        else
        {
            Assert.All(review.Alternatives,a=>Assert.True(a.IncrementalClosingCashScaled.Sign<=0));
            Assert.True(lottery.IncrementalCashNumerator.Sign<=0);
        }
        var objective=SuefTileFinalistObjective.CashAndSurvivingCapital;
        var bookWinner=review.SelectChoice(0,objective);
        Assert.Null(review.SelectChoice(BigInteger.Pow(10,100),objective));
        if(bookWinner is not null)
        {
            Assert.True(bookWinner.Numerator.Sign>0);
            foreach(var arm in review.Alternatives)
                Assert.True(bookWinner.Numerator>=arm.IncrementalCashAndCapitalScaled*bookWinner.Denominator);
            Assert.True(bookWinner.Numerator*lottery.ParentCount>=lottery.IncrementalCashAndCapitalNumerator*bookWinner.Denominator);
        }
        else
        {
            Assert.All(review.Alternatives,a=>Assert.True(a.IncrementalCashAndCapitalScaled.Sign<=0));
            Assert.True(lottery.IncrementalCashAndCapitalNumerator.Sign<=0);
        }
        // Execute the explicitly selected book basis, not the old cash winner.
        var executed=session.AdvanceWithTileFinalistDecision(review,objective,0,none);
        Assert.Equal(objective,executed.Objective);
        Assert.False(executed.DeferredForExplicitOrders);Assert.Equal(bookWinner,executed.Selected);
        Assert.Equal(opening.Revision+1UL,executed.Publication.State.Revision);
        var expectedHash=bookWinner is null?review.Baseline[0].Hash:
            bookWinner.Kind==SuefTileFinalistKind.DemographicGrowth?birth.Hash:
                review.Alternatives.Single(a=>a.Kind==bookWinner.Kind).Turns[0].Hash;
        Assert.Equal(expectedHash,executed.Publication.Hash);
        Assert.False(review.IsCurrent);Assert.Throws<InvalidOperationException>(()=>review.RequireMatches(session));
        Assert.Throws<InvalidOperationException>(()=>session.AdvanceWithTileFinalistCashDecision(review,0,none));
    }
}
