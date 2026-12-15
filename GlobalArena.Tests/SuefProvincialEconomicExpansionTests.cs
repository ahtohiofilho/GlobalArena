using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefProvincialEconomicExpansionTests
{
    private readonly ITestOutputHelper _output;
    public SuefProvincialEconomicExpansionTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void StrategicDiscoveryUsesKnownLandAndNativeRegionTransitionWithoutPublishing()
    {
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),
            template.World,1);
        // The financed reference needs earned cash, not merely a
        // positive technical crop quote. Use the already established
        // prosperous QA calibration; no change to production defaults.
        config=config with {Rules=config.Rules with {
            Production=config.Rules.Production with {CropYieldMicro=6_250_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();
        var rules=config.Rules;
        var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var founder=game.Session.Current.Workers.Workers.Single();
        var owner=founder.Owner;
        var topology=geography.Surface.Source.World.PhysicalTopology;
        // Build a real boundary fixture from the generated land and the
        // native overlapping-board rule. No invented crossing or terrain.
        var regions=geography.Boards.OrderBy(p=>p.Key.Value).SelectMany(p=>p.Value.Select(tile=>(Tile:tile,Region:p.Key)))
            .GroupBy(p=>p.Tile).ToDictionary(g=>g.Key,g=>g.First().Region);
        var boundary=topology.Cells.Where(c=>geography.Surface.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land)
            .Select(c=>(Cell:c,Region:regions[c.Id]))
            .Where(c=>c.Cell.AdjacentCellIds.Any(n=>geography.Surface.SurfaceAt(n)==FoundationFineSurfaceKind.Land &&
                !geography.Boards[c.Region].Contains(n)))
            .Select(c=>(c.Cell,c.Region,Node:new PhysicalTacticalTileId(topology.Parameters,c.Cell.Id)))
            .Where(c=>c.Cell.AdjacentCellIds.Any(n=>!geography.Boards[c.Region].Contains(n) &&
                geography.Surface.SurfaceAt(n)==FoundationFineSurfaceKind.Land &&
                primary.Quote(new PhysicalTacticalTileId(topology.Parameters,n),
                    founder.Occupation!.Value,founder.Commodity).WholeTurnOutput>0UL))
            .OrderByDescending(c=>primary.Quote(c.Node,founder.Occupation!.Value,founder.Commodity).WholeTurnOutput)
            .ThenBy(c=>c.Cell.Id.Value).First();
        var production=primary.Quote(boundary.Node,founder.Occupation!.Value,founder.Commodity).WholeTurnOutput;
        var people=new[]{founder.Id,new PhysicalWorkerId(founder.Id.Value+1UL)}
            .Select(id=>new PhysicalWorkerRuntimeRecord(id,owner,boundary.Region,founder.Commodity,
                production,PhysicalWorkerActivity.Producing,founder.DemandMultiplierMicro,
                boundary.Node,founder.Occupation)).ToArray();
        var genesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            new PhysicalWorkerRuntimeState(people,true,true),rules.Nutrition);
        var projection=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),
            6_000_000UL,topology.Parameters);
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            inventoryDemand:rules.InventoryDemand,settleExperimentalMaintenance:true,territorialProduction:projection);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var empty=Array.Empty<SuefFounderStep>();
        var opening=session.Advance(empty);
        var policy=new SuefStrategicExpansionPolicy(owner,4,100,20);
        var reading=session.DiscoverStrategicExpansion(policy);
        Assert.NotEmpty(reading.Candidates);
        Assert.InRange(reading.EdgeChecks,1,policy.MaxEdgeChecks);
        Assert.InRange(reading.Candidates.Count,1,policy.MaxCandidates);
        var known=session.KnownGroundCrossings(owner);
        foreach(var candidate in reading.Candidates)
        {
            Assert.Equal(owner,candidate.FirstStep.Owner);
            Assert.Equal(boundary.Region,candidate.SourceProvince);
            Assert.NotEqual(boundary.Region,candidate.DestinationProvince);
            Assert.Equal(boundary.Node,candidate.Route[0]);
            Assert.Equal(candidate.Route[1],candidate.FirstStep.Target);
            Assert.InRange(candidate.Hops,1,policy.MaxHops);
            Assert.True(candidate.FirstCrossingDurationMicro>0UL);
            Assert.Equal(candidate.Route.Count,candidate.Route.Distinct().Count());
            Assert.Contains(candidate.Destination.FineStrategicCellId,geography.Boards[candidate.DestinationProvince]);
            for(int i=1;i<candidate.Route.Count;i++)
                Assert.Contains(known,c=>c.A==candidate.Route[i-1] && c.B==candidate.Route[i] ||
                    c.B==candidate.Route[i-1] && c.A==candidate.Route[i]);
        }
        var adjacent=Assert.Single(reading.Candidates.Where(c=>c.Hops==1).Take(1));
        Assert.DoesNotContain(adjacent.Destination.FineStrategicCellId,geography.Boards[boundary.Region]);
        var provincial=session.DiscoverProvincialExpansion(new(owner,boundary.Region,4,BigInteger.Zero),100);
        Assert.DoesNotContain(provincial.Candidates,c=>c.Step.Target==adjacent.Destination);
        var limited=session.DiscoverStrategicExpansion(policy with {MaxEdgeChecks=1});
        Assert.InRange(limited.EdgeChecks,0,1);
        var zero=session.DiscoverStrategicExpansion(policy with {MaxCandidates=0});
        Assert.True(zero.Truncated);
        Assert.Empty(zero.Candidates);
        Assert.Equal(0,zero.EdgeChecks);
        var repeated=session.DiscoverStrategicExpansion(policy);
        Assert.Equal(reading.Candidates.Select(c=>c.FirstStep).ToArray(),repeated.Candidates.Select(c=>c.FirstStep).ToArray());
        Assert.Equal(reading.Candidates.Select(c=>c.Destination).ToArray(),repeated.Candidates.Select(c=>c.Destination).ToArray());
        Assert.Same(opening,session.LatestAccepted);
        Assert.Single(session.Accepted);
        // Execute only the separately validated first crossing on a fork.
        var moved=session.ForkForDiagnostics();
        var close=moved.Advance(new[]{adjacent.FirstStep});
        for(int i=0;i<8 && close.State.EdgeTravels.Pending.Count!=0;i++)close=moved.Advance(empty);
        var worker=close.State.Workers.Workers.Single(w=>w.Id==adjacent.FirstStep.Worker);
        Assert.Equal(adjacent.Destination,worker.TacticalTileId);
        Assert.Equal(adjacent.DestinationProvince,worker.CellId);
        Assert.Same(opening,session.LatestAccepted);

        // A strategic adjacent route must reproduce the existing native
        // matched colonization evidence, despite crossing the province.
        var insufficient=session.ReviewStrategicExpansion(policy,adjacent,4,BigInteger.Zero,7);
        Assert.Equal(SuefStrategicExpansionReviewStatus.BudgetExceeded,insufficient.Status);
        Assert.Equal(8,insufficient.DetachedCloseBound);
        Assert.Null(insufficient.Stay);
        Assert.Null(insufficient.Expand);
        Assert.Throws<ArgumentException>(()=>session.ReviewStrategicExpansion(policy,
            adjacent with {DestinationProvince=boundary.Region},4,BigInteger.Zero,8));
        Assert.Throws<ArgumentException>(()=>session.ReviewStrategicExpansion(policy,adjacent,9,BigInteger.Zero,18));
        var matched=session.CompareAdjacentColonization(adjacent.FirstStep,4);
        var review=session.ReviewStrategicExpansion(policy,adjacent,4,BigInteger.Zero,8);
        Assert.Equal(opening.Hash,review.OpeningHash);
        Assert.Equal(matched.Arrived,review.Arrived);
        Assert.Equal(matched.Stay.Turns.Select(c=>c.Hash).ToArray(),review.Stay!.Turns.Select(c=>c.Hash).ToArray());
        Assert.Equal(matched.Expand.Turns.Select(c=>c.Hash).ToArray(),review.Expand!.Turns.Select(c=>c.Hash).ToArray());
        Assert.Equal(matched.IncrementalOperatingResultScaled,review.IncrementalOperatingResultScaled);
        Assert.Equal(matched.IncrementalClosingCashScaled,review.IncrementalClosingCashScaled);
        Assert.Equal(!matched.Arrived?SuefStrategicExpansionReviewStatus.Incomplete:
            SuefProvincialEconomicExpansion.Qualifies(true,matched.IncrementalOperatingResultScaled,
                matched.IncrementalClosingCashScaled,BigInteger.Zero)?
                SuefStrategicExpansionReviewStatus.Promising:SuefStrategicExpansionReviewStatus.NoImprovement,review.Status);
        Assert.Same(opening,session.LatestAccepted);
        Assert.Single(session.Accepted);
        _output.WriteLine($"PE7B RESULT hops={adjacent.Hops} arrived={review.Arrived} status={review.Status} operating_delta={review.IncrementalOperatingResultScaled} cash_delta={review.IncrementalClosingCashScaled} closes={review.DetachedCloseBound}");

        var zeroQuotes=session.RankStrategicExpansion(policy,4,0);
        Assert.Empty(zeroQuotes.Alternatives);
        Assert.Equal(0,zeroQuotes.QuotesUsed);
        var shortlist=session.RankStrategicExpansion(policy,4,4);
        Assert.InRange(shortlist.QuotesUsed,0,4);
        Assert.Equal(shortlist.Alternatives.Count*2,shortlist.QuotesUsed);
        Assert.NotEmpty(shortlist.Alternatives);
        Assert.Equal(shortlist.Alternatives.OrderByDescending(r=>r.ScoreScaled).ToArray(),
            shortlist.Alternatives.ToArray());
        foreach(var row in shortlist.Alternatives)
        {
            Assert.Contains(reading.Candidates,c=>c.FirstStep==row.Candidate.FirstStep &&
                c.Route.SequenceEqual(row.Candidate.Route));
            var lines=opening.Witness.Lines.Where(l=>l.Seller==owner &&
                l.SourceTile==row.Candidate.FirstStep.Origin && l.Commodity==founder.Commodity).ToArray();
            Assert.Equal(lines.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.GoodsMicro),row.ObservedSoldMicro);
            Assert.Equal(lines.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.SellerNetScaled+l.SellerTaxScaled),
                row.ObservedReceiptsScaled);
            ulong delay=Math.Min(4_000_000UL,row.Candidate.FirstCrossingDurationMicro+
                (ulong)(row.Candidate.Hops-1)*1_000_000UL);
            Assert.Equal(((BigInteger)row.DestinationOutputMicro*(4_000_000UL-delay)-
                (BigInteger)row.SourceOutputMicro*4_000_000UL)*row.ObservedReceiptsScaled/
                (row.ObservedSoldMicro*1_000_000UL),row.ScoreScaled);
        }
        var denied=session.SelectStrategicExpansion(policy,4,4,BigInteger.Zero,7);
        Assert.Equal(SuefStrategicExpansionReviewStatus.BudgetExceeded,denied.Review!.Status);
        Assert.Null(denied.Selected);
        var selected=session.SelectStrategicExpansion(policy,4,4,BigInteger.Zero,8);
        var preferred=shortlist.Preferred!;
        Assert.Equal(preferred.Destination,selected.Review!.Candidate.Destination);
        var direct=session.ReviewStrategicExpansion(policy,preferred,4,BigInteger.Zero,8);
        Assert.Equal(direct.Status,selected.Review.Status);
        Assert.Equal(direct.Expand!.Turns.Select(c=>c.Hash).ToArray(),
            selected.Review.Expand!.Turns.Select(c=>c.Hash).ToArray());
        Assert.Equal(direct.Status==SuefStrategicExpansionReviewStatus.Promising,selected.Selected is not null);

        // An explicit civilization-wide investment trial must not borrow
        // permission from provincial automation. Use an admissible known
        // adjacent site and earned opening cash, no fabricated treasury.
        var trial=reading.Candidates.First(c=>c.Hops==1 && primary.SupportsTarget(
            FoundationTerritorialProductionPolicy.Target(c.Destination,founder.Occupation!.Value,founder.Commodity)));
        var trialTarget=FoundationTerritorialProductionPolicy.Target(trial.Destination,
            founder.Occupation!.Value,founder.Commodity);
        var builder=people.Single(w=>w.Id!=trial.FirstStep.Worker);
        var investment=new SuefStrategicExpansionInvestmentPolicy(owner,true,true,2UL,0UL);
        var noPermission=session.ReviewStrategicExpansionWithInvestments(policy,trial,
            investment with {AllowProductive=false},1UL,1UL,4,BigInteger.Zero,20);
        Assert.Equal(SuefStrategicExpansionInvestmentStatus.NotAuthorized,noPermission.Status);
        Assert.Null(noPermission.Comparison);
        var insufficientCloses=session.ReviewStrategicExpansionWithInvestments(policy,trial,investment,
            1UL,1UL,4,BigInteger.Zero,19);
        Assert.Equal(SuefStrategicExpansionInvestmentStatus.BudgetExceeded,insufficientCloses.Status);
        Assert.Equal(20,insufficientCloses.DetachedCloseBound);
        Assert.Null(insufficientCloses.Comparison);
        var noCash=session.ReviewStrategicExpansionWithInvestments(policy,trial,
            investment with {MinimumCashReserveMoneyMicro=ulong.MaxValue},1UL,1UL,4,BigInteger.Zero,20);
        Assert.Equal(SuefStrategicExpansionInvestmentStatus.InsufficientCash,noCash.Status);
        Assert.Null(noCash.Comparison);
        Assert.True(opening.State.Treasury.Get(owner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(2UL));
        var investmentReview=session.ReviewStrategicExpansionWithInvestments(policy,trial,investment,
            1UL,1UL,4,BigInteger.One<<120,20);
        Assert.Equal(SuefStrategicExpansionInvestmentStatus.Reviewed,investmentReview.Status);
        Assert.Equal(SuefProvincialExpansionStrategy.Stay,investmentReview.Strategy);
        var comparison=investmentReview.Comparison!;
        var reference=session.CompareAdjacentColonizationWithCombined(trial.FirstStep,builder.Id,trialTarget,
            1UL,1UL,4,BigInteger.Zero);
        Assert.Equal(reference.Bare.Stay.Turns.Select(c=>c.Hash).ToArray(),comparison.Bare.Stay.Turns.Select(c=>c.Hash).ToArray());
        Assert.Equal(reference.Bare.Expand.Turns.Select(c=>c.Hash).ToArray(),comparison.Bare.Expand.Turns.Select(c=>c.Hash).ToArray());
        Assert.Equal(reference.Logistics.Invested.Select(c=>c.Close.Hash).ToArray(),comparison.Logistics.Invested.Select(c=>c.Close.Hash).ToArray());
        Assert.Equal(reference.Productive.Invested.Select(c=>c.Close.Hash).ToArray(),comparison.Productive.Invested.Select(c=>c.Close.Hash).ToArray());
        Assert.Equal(reference.Combined.Select(c=>c.Close.Hash).ToArray(),comparison.Combined.Select(c=>c.Close.Hash).ToArray());
        Assert.Equal(reference.IncrementalCashAgainstStayScaled,comparison.IncrementalCashAgainstStayScaled);
        Assert.Equal(reference.IncrementalCashAgainstBareScaled,comparison.IncrementalCashAgainstBareScaled);

        // Constrain discovery to one crossing, then compare the integrated
        // selection to a direct reference on exactly its shortlisted route.
        // The full five-arm comparison must not be preceded by a bare solve.
        var adjacentPolicy=policy with {MaxHops=1};
        var fundedShortlist=session.RankStrategicExpansion(adjacentPolicy,4,40);
        Assert.NotNull(fundedShortlist.Preferred);
        var chosen=fundedShortlist.Preferred!;
        var integrated=session.SelectStrategicExpansionWithInvestments(adjacentPolicy,4,40,
            BigInteger.Zero,20,investment,1UL,1UL);
        Assert.Equal(chosen.Destination,integrated.Investment!.Candidate.Destination);
        Assert.Equal(chosen.FirstStep,integrated.Investment.Candidate.FirstStep);
        var directFunded=session.ReviewStrategicExpansionWithInvestments(adjacentPolicy,chosen,
            investment,1UL,1UL,4,BigInteger.Zero,20);
        Assert.Equal(directFunded.Status,integrated.Investment.Status);
        if(directFunded.Status==SuefStrategicExpansionInvestmentStatus.Reviewed)
        {
            Assert.Null(integrated.Bare);
            Assert.Equal(20,integrated.DetachedClosesUsed);
            Assert.Equal(directFunded.Strategy,integrated.Strategy);
            Assert.Equal(directFunded.Comparison!.Combined.Select(c=>c.Close.Hash).ToArray(),
                integrated.Investment.Comparison!.Combined.Select(c=>c.Close.Hash).ToArray());
        }
        else
        {
            Assert.Equal(SuefStrategicExpansionInvestmentStatus.UnavailableSite,directFunded.Status);
            Assert.NotNull(integrated.Bare);
            Assert.Equal(8,integrated.DetachedClosesUsed);
        }
        var bareReference=session.ReviewStrategicExpansion(adjacentPolicy,chosen,4,BigInteger.Zero,8);
        var fallback=session.SelectStrategicExpansionWithInvestments(adjacentPolicy,4,40,
            BigInteger.Zero,8,investment,1UL,1UL);
        Assert.Equal(SuefStrategicExpansionInvestmentStatus.BudgetExceeded,fallback.Investment!.Status);
        Assert.Equal(8,fallback.DetachedClosesUsed);
        Assert.Equal(bareReference.Status,fallback.Bare!.Status);
        Assert.Equal(bareReference.Expand!.Turns.Select(c=>c.Hash).ToArray(),
            fallback.Bare.Expand!.Turns.Select(c=>c.Hash).ToArray());
        var deniedInvestment=session.SelectStrategicExpansionWithInvestments(adjacentPolicy,4,40,
            BigInteger.Zero,8,investment with {AllowLogistics=false},1UL,1UL);
        Assert.Equal(SuefStrategicExpansionInvestmentStatus.NotAuthorized,deniedInvestment.Investment!.Status);
        Assert.Equal(fallback.Strategy,deniedInvestment.Strategy);
        Assert.Equal(8,deniedInvestment.DetachedClosesUsed);
        var noReview=session.SelectStrategicExpansionWithInvestments(adjacentPolicy,4,40,
            BigInteger.Zero,7,investment,1UL,1UL);
        Assert.Equal(SuefStrategicExpansionReviewStatus.BudgetExceeded,noReview.Bare!.Status);
        Assert.Null(noReview.Strategy);
        Assert.Null(noReview.Selected);
        Assert.Equal(0,noReview.DetachedClosesUsed);
        var noCandidate=session.SelectStrategicExpansionWithInvestments(adjacentPolicy,4,0,
            BigInteger.Zero,20,investment,1UL,1UL);
        Assert.Null(noCandidate.Investment);
        Assert.Null(noCandidate.Bare);
        Assert.Equal(0,noCandidate.DetachedClosesUsed);

        // No budget and an intentionally high margin must produce exactly
        // one native stay close, never a hidden relocation or debit.
        var noBudgetLive=session.ForkForDiagnostics();
        var ordinary=session.ForkForDiagnostics().Advance(empty);
        var noBudgetTurn=noBudgetLive.AdvanceWithStrategicExpansion(adjacentPolicy,4,40,
            BigInteger.Zero,7,investment,1UL,1UL);
        Assert.Null(noBudgetTurn.Selection.Strategy);
        Assert.Null(noBudgetTurn.Commitment);
        Assert.Equal(ordinary.Hash,noBudgetTurn.Publication.Hash);
        Assert.Equal(session.Accepted.Count+1,noBudgetLive.Accepted.Count);
        var stayLive=session.ForkForDiagnostics();
        var stayTurn=stayLive.AdvanceWithStrategicExpansion(adjacentPolicy,4,40,
            BigInteger.One<<120,20,investment,1UL,1UL);
        Assert.Equal(SuefProvincialExpansionStrategy.Stay,stayTurn.Selection.Strategy);
        Assert.Null(stayTurn.Commitment);
        Assert.Equal(ordinary.Hash,stayTurn.Publication.Hash);
        Assert.Empty(stayTurn.Publication.Witness.Commands);
        Assert.Empty(stayTurn.Publication.Witness.Funding);
        Assert.Empty(stayTurn.Publication.Witness.ProductiveFunding);
        Assert.Same(opening,session.LatestAccepted);

        // Build a distinct real two-hop boundary fixture. The previous
        // out-and-back route crossed the regional boundary and could retain
        // the destination's sticky region on return, making that province
        // already occupied. Scout inside the source board instead.
        bool Land(StrategicCellId id)=>geography.Surface.SurfaceAt(id)==FoundationFineSurfaceKind.Land;
        ulong Yield(StrategicCellId id)=>primary.Quote(new PhysicalTacticalTileId(topology.Parameters,id),
            founder.Occupation!.Value,founder.Commodity).WholeTurnOutput;
        var twoHop=topology.Cells.Where(c=>Land(c.Id))
            .Select(c=>(Cell:c,Region:regions[c.Id],Output:Yield(c.Id)))
            .Where(c=>c.Output>0UL)
            .SelectMany(c=>c.Cell.AdjacentCellIds.Where(mid=>Land(mid) && geography.Boards[c.Region].Contains(mid))
                .SelectMany(mid=>topology.Cells[checked((int)mid.Value-1)].AdjacentCellIds
                    .Where(end=>Land(end) && end!=c.Cell.Id && !c.Cell.AdjacentCellIds.Contains(end) &&
                        !geography.Boards[c.Region].Contains(end) && Yield(end)>0UL)
                    .Select(end=>(Source:c.Cell.Id,c.Region,c.Output,Mid:mid,End:end))))
            .OrderByDescending(c=>c.Output).ThenBy(c=>c.Source.Value).ThenBy(c=>c.Mid.Value)
            .ThenBy(c=>c.End.Value).First();
        var sourceNode=new PhysicalTacticalTileId(topology.Parameters,twoHop.Source);
        var middleNode=new PhysicalTacticalTileId(topology.Parameters,twoHop.Mid);
        var endNode=new PhysicalTacticalTileId(topology.Parameters,twoHop.End);
        var expeditionPeople=people.Select(w=>new PhysicalWorkerRuntimeRecord(w.Id,owner,twoHop.Region,
            w.Commodity,twoHop.Output,PhysicalWorkerActivity.Producing,w.DemandMultiplierMicro,
            sourceNode,w.Occupation)).ToArray();
        var expeditionGenesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            new PhysicalWorkerRuntimeState(expeditionPeople,true,true),rules.Nutrition);
        var explored=new SuefConsecutiveEconomicSession(expeditionGenesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        explored.Advance(empty);
        var scoutId=expeditionPeople.MinBy(w=>w.Id.Value)!.Id;
        var outward=explored.Advance(new[]{new SuefFounderStep(owner,scoutId,sourceNode,middleNode)});
        for(int i=0;i<8 && outward.State.EdgeTravels.Pending.Count!=0;i++)outward=explored.Advance(empty);
        Assert.Empty(outward.State.EdgeTravels.Pending);
        var back=explored.Advance(new[]{new SuefFounderStep(owner,scoutId,middleNode,sourceNode)});
        for(int i=0;i<8 && back.State.EdgeTravels.Pending.Count!=0;i++)back=explored.Advance(empty);
        Assert.Empty(back.State.EdgeTravels.Pending);
        Assert.All(back.State.Workers.Workers,w=>{
            Assert.Equal(sourceNode,w.TacticalTileId);
            Assert.Equal(twoHop.Region,w.CellId);
        });
        Assert.Contains(explored.KnownGroundCrossings(owner),c=>
            c.A==middleNode && c.B==endNode || c.B==middleNode && c.A==endNode);
        var multiPolicy=policy with {MaxHops=2,MaxCandidates=100,MaxEdgeChecks=1000};
        var multiDiscovery=explored.DiscoverStrategicExpansion(multiPolicy);
        var multiRoute=Assert.Single(multiDiscovery.Candidates.Where(c=>c.Hops==2 &&
            c.Destination==endNode).Take(1));
        Assert.True(back.State.Treasury.Get(owner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(2UL));
        var multiDenied=explored.ReviewStrategicExpansionWithInvestments(multiPolicy,multiRoute,
            investment,1UL,1UL,8,BigInteger.Zero,39);
        Assert.Equal(SuefStrategicExpansionInvestmentStatus.BudgetExceeded,multiDenied.Status);
        var multiReview=explored.ReviewStrategicExpansionWithInvestments(multiPolicy,multiRoute,
            investment,1UL,1UL,8,BigInteger.One<<120,40);
        Assert.Equal(SuefStrategicExpansionInvestmentStatus.Reviewed,multiReview.Status);
        Assert.Equal(SuefProvincialExpansionStrategy.Stay,multiReview.Strategy);
        Assert.Null(multiReview.Comparison);
        var arms=multiReview.RouteComparison!;
        Assert.NotNull(arms);
        Assert.Equal(40,multiReview.DetachedCloseBound);
        Assert.Equal(multiRoute.Destination,arms.ProductiveFunding.Target.Node);
        Assert.Equal(8,arms.Combined.Count);
        var bareMulti=explored.ReviewStrategicExpansion(multiPolicy,multiRoute,8,BigInteger.Zero,16);
        Assert.Equal(bareMulti.Expand!.Turns.Select(c=>c.Hash).ToArray(),
            arms.Bare.Expand!.Turns.Select(c=>c.Hash).ToArray());
        Assert.All(arms.Logistics,c=>Assert.Equal(0UL,c.ProductiveCompletedWorkMicro));
        Assert.All(arms.Productive,c=>Assert.Equal(0UL,c.GroundCompletedWorkMicro));
        Assert.All(arms.Combined.Where(c=>c.Close.WorkerNode!=multiRoute.Destination || c.Close.JourneyPending),
            c=>Assert.Equal(0UL,c.ProductiveCompletedWorkMicro));
        Assert.True(arms.Arrived(arms.Combined));
        Assert.True(arms.Combined[^1].GroundActivated);
        Assert.True(arms.Combined[^1].ProductiveActivated);
        Assert.InRange(arms.GroundHop,1,multiRoute.Hops);
        // Force the second edge as an explicit reference trial, without
        // changing automatic selection or the live world. The colonist
        // must actually stop at the near bank, complete work and depart
        // on a subsequent close.
        var intermediate=explored.ReviewStrategicExpansionWithInvestments(multiPolicy,multiRoute,
            investment,1UL,1UL,8,BigInteger.One<<120,40,trialGroundHop:2);
        Assert.Equal(SuefStrategicExpansionInvestmentStatus.Reviewed,intermediate.Status);
        var middleArms=intermediate.RouteComparison!;
        Assert.Equal(2,middleArms.GroundHop);
        Assert.Equal(multiRoute.FirstStep.Worker,middleArms.Builder);
        var edgeId=topology.Cells[checked((int)multiRoute.Route[1].FineStrategicCellId.Value-1)].IncidentEdgeIds
            .Single(e=>topology.Edges[checked((int)e.Value-1)].IncidentCellIds.Contains(multiRoute.Destination.FineStrategicCellId));
        Assert.Equal(new PhysicalTacticalEdgeId(topology.Parameters,edgeId),middleArms.GroundFunding.Edge);
        Assert.Equal(arms.Bare.Expand!.Turns.Select(c=>c.Hash).ToArray(),
            middleArms.Bare.Expand!.Turns.Select(c=>c.Hash).ToArray());
        Assert.Equal(arms.Productive.Select(c=>c.Close.Hash).ToArray(),
            middleArms.Productive.Select(c=>c.Close.Hash).ToArray());
        foreach(var arm in new[]{middleArms.Logistics,middleArms.Combined})
        {
            var activation=arm.First(c=>c.GroundActivated);
            Assert.Equal(multiRoute.Route[1],activation.Close.WorkerNode);
            Assert.False(activation.Close.JourneyPending);
            Assert.All(arm.TakeWhile(c=>!c.GroundActivated),c=>Assert.NotEqual(multiRoute.Destination,c.Close.WorkerNode));
            Assert.True(middleArms.Arrived(arm));
        }
        Assert.True(middleArms.Combined[^1].ProductiveActivated);
        var invalidHop=explored.ReviewStrategicExpansionWithInvestments(multiPolicy,multiRoute,
            investment,1UL,1UL,8,BigInteger.Zero,40,trialGroundHop:3);
        Assert.Equal(SuefStrategicExpansionInvestmentStatus.UnsupportedRoute,invalidHop.Status);

        // Actual economic choice, not a forced synthetic winning receipt.
        // Compare the first accepted close against the selected native arm.
        var live=explored.ForkForDiagnostics();
        var execution=live.AdvanceWithStrategicExpansion(multiPolicy,8,40,BigInteger.Zero,40,investment,1UL,1UL);
        var selection=execution.Selection;
        Assert.Equal(explored.Accepted.Count+1,live.Accepted.Count);
        Assert.Same(execution.Publication,live.LatestAccepted);
        var chosenStrategy=selection.Strategy;
        if(selection.Selected is { } chosenRoute)
        {
            Assert.Equal(chosenRoute.FirstStep,Assert.Single(execution.Publication.Witness.Commands));
            var actual=execution.Publication.State.Workers.Workers.Single(w=>w.Id==chosenRoute.FirstStep.Worker);
            var g=chosenStrategy is SuefProvincialExpansionStrategy.Logistics or SuefProvincialExpansionStrategy.Combined;
            var p=chosenStrategy is SuefProvincialExpansionStrategy.Productive or SuefProvincialExpansionStrategy.Combined;
            Assert.Equal(g?1:0,execution.Publication.Witness.Funding.Count);
            Assert.Equal(p?1:0,execution.Publication.Witness.ProductiveFunding.Count);
            bool completed=actual.TacticalTileId==chosenRoute.Destination &&
                !execution.Publication.State.EdgeTravels.Pending.Any(j=>j.Worker==actual.Id) &&
                execution.Publication.State.Constructions.Projects.All(x=>x.IsActivated) &&
                execution.Publication.State.ProductiveInfrastructure.Projects.All(x=>x.IsActivated);
            Assert.Equal(!completed,execution.Commitment is not null);
            if(execution.Commitment is { } commitment)
            {
                Assert.Equal(execution.Publication.Hash,commitment.FirstCloseHash);
                Assert.Equal(chosenStrategy,commitment.Strategy);
                Assert.Equal(g,commitment.GroundProjectId.HasValue);
                Assert.Equal(p,commitment.ProductiveProjectId.HasValue);
            }
        }
        else
        {
            Assert.Null(execution.Commitment);
            Assert.Empty(execution.Publication.Witness.Commands);
            Assert.Empty(execution.Publication.Witness.Funding);
            Assert.Empty(execution.Publication.Witness.ProductiveFunding);
            Assert.Equal(explored.ForkForDiagnostics().Advance(empty).Hash,execution.Publication.Hash);
        }
        _output.WriteLine($"PE7D1 RESULT strategy={chosenStrategy} selected={selection.Selected is not null} commitment={execution.Commitment is not null}");

        // Exercise continuation even if the actual economic selector chose
        // stay. Use an actual native funded first close, not a forged
        // profitable review, and compare the accepted intermediate route
        // against the independently simulated combined arm.
        var committed=explored.ForkForDiagnostics();
        var firstClose=committed.Advance(new[]{multiRoute.FirstStep},
            funding:new[]{middleArms.GroundFunding},productiveFunding:new[]{middleArms.ProductiveFunding});
        Assert.Equal(middleArms.Combined[0].Close.Hash,firstClose.Hash);
        var identity=new SuefStrategicExpansionCommitment(multiRoute,firstClose.Hash,
            SuefProvincialExpansionStrategy.Combined,2,multiRoute.FirstStep.Worker,
            Assert.Single(firstClose.State.Constructions.Projects).Id,
            Assert.Single(firstClose.State.ProductiveInfrastructure.Projects).Id);
        Assert.Throws<InvalidOperationException>(()=>committed.PrepareStrategicExpansionContinuation(
            identity with {ProductiveProjectId=999UL},firstClose));
        Assert.Throws<InvalidOperationException>(()=>committed.PrepareStrategicExpansionContinuation(
            identity with {GroundHop=1},firstClose));
        var paused=committed.ContinueStrategicExpansion(identity,firstClose,true);
        Assert.Equal(SuefStrategicContinuationStatus.Deferred,paused.Status);
        Assert.Null(paused.Publication);
        Assert.Same(firstClose,committed.LatestAccepted);
        Assert.Throws<InvalidOperationException>(()=>committed.PrepareStrategicExpansionContinuation(
            identity with {Candidate=multiRoute with {FirstCrossingDurationMicro=multiRoute.FirstCrossingDurationMicro+1UL}},firstClose));

        // Save the exact accepted replay and its separate bounded
        // strategic intent. Reconstruct on a fresh session, not a fork
        // sharing the in-memory commitment or native publication objects.
        var mutableRoute=multiRoute.Route.ToArray();
        var controller=SuefStrategicCommitmentController.Attach(committed,owner,
            identity with {Candidate=multiRoute with {Route=mutableRoute}});
        mutableRoute[^1]=mutableRoute[0];
        Assert.Equal(multiRoute.Destination,controller.Commitment!.Candidate.Destination);
        using var strategicReplay=new MemoryStream();
        using var strategicArchive=new MemoryStream();
        SuefEconomicReplayArchive.Write(strategicReplay,committed);
        controller.Write(strategicArchive);
        var payload=strategicArchive.ToArray();
        strategicReplay.Position=0;strategicArchive.Position=0;
        var restoredSession=SuefEconomicReplayArchive.Read(strategicReplay,geography,rules.Time,provider,
            rules.Settlement,rules.Cycle);
        var restored=SuefStrategicCommitmentArchive.Read(strategicArchive,restoredSession,owner);
        Assert.Equal(firstClose.Hash,restoredSession.LatestAccepted!.Hash);
        Assert.Equal(identity.FirstCloseHash,restored.Commitment!.FirstCloseHash);
        Assert.Equal(identity.Candidate.Route.ToArray(),restored.Commitment.Candidate.Route.ToArray());
        Assert.Equal(identity.GroundProjectId,restored.Commitment.GroundProjectId);
        Assert.Equal(identity.ProductiveProjectId,restored.Commitment.ProductiveProjectId);
        // Exercise the new composite wire envelope on the same actual
        // strategic commitment. This one-owner fixture tests the codec,
        // not admission of a human strategic order by the player host.
        // This fixture intentionally has no purchased-growth provider.
        // Supply only the empty player-intent wire rows and the genuine
        // accepted strategic identity; do not construct a gameplay host.
        var wireIntent=new SuefPlayerContinuation(firstClose.Hash,owner,0UL,
            Array.Empty<SuefFounderStep>(),Array.Empty<SuefLocalOccupationOrder>(),
            Array.Empty<SuefProductiveFundingOrder>(),Array.Empty<SuefPlayerProductiveWork>(),
            Array.Empty<SuefEdgeFundingOrder>(),Array.Empty<SuefPlayerGroundWork>(),
            new(false,Array.Empty<CivilizationId>()))
        {StrategicCommitment=identity};
        using var composite=new MemoryStream();
        SuefTerritorialContinuationEnvelope.Write(composite,topology.Parameters,wireIntent);
        var compositeBytes=composite.ToArray();
        var decoded=SuefTerritorialContinuationEnvelope.Read(new MemoryStream(compositeBytes),
            topology.Parameters,restoredSession);
        Assert.Equal(wireIntent.OpeningHash,decoded.OpeningHash);
        Assert.Equal(identity.FirstCloseHash,decoded.StrategicCommitment!.FirstCloseHash);
        Assert.Equal(identity.Candidate.Route.ToArray(),decoded.StrategicCommitment.Candidate.Route.ToArray());
        Assert.Equal(identity.GroundProjectId,decoded.StrategicCommitment.GroundProjectId);
        Assert.Equal(identity.ProductiveProjectId,decoded.StrategicCommitment.ProductiveProjectId);
        Assert.Throws<InvalidDataException>(()=>SuefTerritorialContinuationEnvelope.Read(
            new MemoryStream(compositeBytes[..^1]),topology.Parameters,restoredSession));
        Assert.Throws<InvalidDataException>(()=>SuefTerritorialContinuationEnvelope.Read(
            new MemoryStream(compositeBytes),topology.Parameters,explored));
        Assert.Equal(SuefStrategicContinuationStatus.Deferred,restored.Continue(true).Status);
        Assert.Throws<InvalidDataException>(()=>SuefStrategicCommitmentArchive.Read(
            new MemoryStream(payload),explored,owner));
        var corrupted=payload.ToArray();corrupted[12]^=1;
        Assert.Throws<InvalidDataException>(()=>SuefStrategicCommitmentArchive.Read(
            new MemoryStream(corrupted),restoredSession,owner));
        Assert.Throws<InvalidDataException>(()=>SuefStrategicCommitmentArchive.Read(
            new MemoryStream(payload[..^1]),restoredSession,owner));
        var current=firstClose;
        for(int i=1;i<8;i++)
        {
            var plan=committed.PrepareStrategicExpansionContinuation(identity,current);
            Assert.NotEqual(SuefStrategicContinuationStatus.Deferred,plan.Status);
            Assert.Same(current,committed.LatestAccepted);
            var continuation=committed.ContinueStrategicExpansion(identity,current);
            current=continuation.Publication??committed.Advance(empty);
            Assert.Equal(middleArms.Combined[i].Close.Hash,current.Hash);
            var resumed=restored.Continue();
            var restoredClose=resumed.Publication??restoredSession.Advance(empty);
            Assert.Equal(current.Hash,restoredClose.Hash);
            Assert.Empty(restoredClose.Witness.Funding);
            Assert.Empty(restoredClose.Witness.ProductiveFunding);
            Assert.Empty(current.Witness.Funding);
            Assert.Empty(current.Witness.ProductiveFunding);
        }
        Assert.Equal(SuefStrategicContinuationStatus.Complete,
            committed.PrepareStrategicExpansionContinuation(identity,current).Status);
        Assert.Equal(SuefStrategicContinuationStatus.Complete,restored.Continue().Status);
        Assert.Null(restored.Commitment);
        Assert.Throws<InvalidOperationException>(()=>restored.Write(new MemoryStream()));
        Assert.Equal(current.Hash,restoredSession.LatestAccepted!.Hash);
        Assert.True(Assert.Single(current.State.Constructions.Projects).IsActivated);
        Assert.True(Assert.Single(current.State.ProductiveInfrastructure.Projects).IsActivated);
        Assert.Equal(multiRoute.Destination,current.State.Workers.Workers.Single(w=>w.Id==multiRoute.FirstStep.Worker).TacticalTileId);
        Assert.Same(back,explored.LatestAccepted);
        Assert.Same(back,explored.LatestAccepted);
        Assert.Empty(explored.Current.Constructions.Projects);
        Assert.Empty(explored.Current.ProductiveInfrastructure.Projects);
        Assert.Empty(session.Current.Constructions.Projects);
        Assert.Empty(session.Current.ProductiveInfrastructure.Projects);
        Assert.Same(opening,session.LatestAccepted);
        Assert.Single(session.Accepted);
    }

    [Fact]
    public void TwoCivilizationsRotateBoundedReviewsAndPreserveNativeTurnAuthority()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var game=config.Start();
        var rules=config.Rules;
        var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var founders=game.Session.Current.Workers.Workers.OrderBy(w=>w.Owner.Value).ToArray();
        Assert.Equal(2,founders.Length);
        Assert.Equal(2,founders.Select(w=>w.Owner).Distinct().Count());
        Assert.Equal(2,founders.Select(w=>w.TacticalTileId).Distinct().Count());
        var people=founders.Concat(founders.Select((w,i)=>new PhysicalWorkerRuntimeRecord(
            new PhysicalWorkerId(founders.Max(f=>f.Id.Value)+(ulong)i+1UL),w.Owner,w.CellId,
            w.Commodity,w.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,
            w.DemandMultiplierMicro,w.TacticalTileId!.Value,w.Occupation))).ToArray();
        var genesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            new PhysicalWorkerRuntimeState(people,true,true),rules.Nutrition);
        var physical=founders[0].TacticalTileId!.Value.FineGoldbergParameters;
        var projection=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),
            6_000_000UL,physical);
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            purchasedGrowth:rules.Growth,inventoryDemand:rules.InventoryDemand,
            settleExperimentalMaintenance:true,territorialProduction:projection);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var empty=Array.Empty<SuefFounderStep>();
        var opening=session.Advance(empty);
        // Strategic automation uses the actual nonhuman roster, not the
        // player's civilization. Isolate this host from provincial tests.
        var strategicSession=session.ForkForDiagnostics();
        var host=new SuefDemographicInteractionHost(strategicSession,config.Human);
        var aiOwner=Assert.Single(config.Ai).Owner;
        var strategic=new SuefStrategicExpansionTurnRequest(new(aiOwner,4,100,20),4,40,
            BigInteger.One<<120,20,new(aiOwner,true,true,2UL,0UL),1UL,1UL);
        Assert.Throws<ArgumentException>(()=>host.Advance(config.Ai,empty,strategic:strategic with {
            Policy=strategic.Policy with {Owner=config.Human},
            Investment=strategic.Investment with {Owner=config.Human}}));
        Assert.Same(opening,strategicSession.LatestAccepted);
        var expectedStrategic=strategicSession.ForkForDiagnostics().AdvanceWithStrategicExpansion(
            strategic.Policy,4,40,strategic.MarginScaled,20,strategic.Investment,1UL,1UL);
        var strategicReceipt=host.Advance(config.Ai,empty,strategic:strategic);
        var strategicTurn=strategicReceipt.StrategicExpansion!;
        Assert.Equal(SuefStrategicExpansionTurnStatus.Ranked,strategicTurn.Status);
        Assert.Equal(expectedStrategic.Publication.Hash,strategicReceipt.Publication.Hash);
        Assert.NotNull(strategicTurn.Selection);
        Assert.Null(strategicTurn.Commitment);
        Assert.All(strategicTurn.Selection!.Shortlist.Discovery.Candidates,c=>Assert.Equal(aiOwner,c.FirstStep.Owner));
        Assert.InRange(strategicTurn.Selection.DetachedClosesUsed,0,20);
        Assert.Empty(strategicReceipt.Decisions);
        Assert.Equal(new[]{aiOwner},strategicReceipt.DeferredOwners.ToArray());
        Assert.Empty(strategicReceipt.Publication.Witness.Commands);
        Assert.Empty(strategicReceipt.Publication.Witness.Funding);
        Assert.Empty(strategicReceipt.Publication.Witness.ProductiveFunding);
        Assert.Equal(2,strategicSession.Accepted.Count);
        // Reassessment is intentionally disabled in this territorial
        // profile. Verify rejection without losing the host opening,
        // then exercise priority with a genuine change of local activity.
        var beforeManual=strategicSession.LatestAccepted;
        Assert.Throws<InvalidOperationException>(()=>host.Advance(config.Ai,empty,
            reassessActive:true,strategic:strategic));
        Assert.Same(beforeManual,strategicSession.LatestAccepted);
        var resident=strategicSession.Current.Workers.Workers.First(w=>w.Owner==config.Human &&
            w.Activity==PhysicalWorkerActivity.Producing &&
            w.Occupation is (PhysicalWorkerOccupation.Agriculture or PhysicalWorkerOccupation.Forestry or PhysicalWorkerOccupation.Mining));
        var explicitActivity=new[]{new SuefLocalActivityOrder(resident.Owner,resident.Id,
            resident.TacticalTileId!.Value,PhysicalWorkerActivity.Other)};
        var expectedManual=strategicSession.ForkForDiagnostics().Advance(empty,activityOrders:explicitActivity);
        var manual=host.Advance(config.Ai,empty,activityOrders:explicitActivity,strategic:strategic);
        Assert.Equal(PhysicalWorkerActivity.Other,manual.Publication.State.Workers.Workers.Single(w=>w.Id==resident.Id).Activity);
        Assert.Equal(SuefStrategicExpansionTurnStatus.ExplicitOrders,manual.StrategicExpansion!.Status);
        Assert.Null(manual.StrategicExpansion.Selection);
        Assert.Equal(expectedManual.Hash,manual.Publication.Hash);
        var expectedDisabled=strategicSession.ForkForDiagnostics().Advance(empty);
        var disabled=host.Advance(config.Ai,empty,strategic:strategic with {Enabled=false});
        Assert.Equal(SuefStrategicExpansionTurnStatus.Disabled,disabled.StrategicExpansion!.Status);
        Assert.Equal(expectedDisabled.Hash,disabled.Publication.Hash);
        Assert.Equal(4,strategicSession.Accepted.Count);
        Assert.Same(opening,session.LatestAccepted);

        // Deliberately high advisory margin isolates scheduling and exact
        // native no-order parity from the economic result of this seed.
        // Both real owners still receive their bounded market review.
        var requests=founders.Select(w=>new SuefProvincialExpansionTurnRequest(
            new(w.Owner,w.CellId,4,BigInteger.One<<120),
            new(w.CellId,SuefProvincialExpansionMode.Bare),100,1,8,100L,8,100L,10_000_000L)).ToArray();
        var player=new SuefPlayerSession(session,config.Human,config.Ai);
        player.ConfigureCollectiveProvincialExpansion(requests.Reverse().ToArray());
        int examinedOwners=0;
        for(int i=0;i<4;i++)
        {
            var request=requests[i%requests.Length];
            var previous=session.LatestAccepted!;
            var native=session.ForkForDiagnostics().Advance(empty);
            var result=player.AdvanceWithReceipt();
            var slot=result.ScheduledExpansion!;
            Assert.Equal(SuefProvincialExpansionScope.From(request),slot.Selected);
            Assert.Equal(slot.Selected,slot.Next.LastReviewed);
            Assert.Equal(SuefProvincialExpansionTurnStatus.Ranked,slot.Turn.Status);
            var ranking=slot.Turn.Ranking!;
            Assert.NotNull(ranking);
            Assert.All(ranking.Discovery.Candidates,c=>Assert.Equal(request.Policy.Owner,c.Step.Owner));
            Assert.All(ranking.Alternatives,r=>Assert.Equal(request.Policy.Owner,r.Candidate.Step.Owner));
            Assert.InRange(ranking.Alternatives.Count,0,request.MaxEvaluations);
            Assert.InRange(ranking.QuoteBoundUsed,0,request.MaxQuotes);
            Assert.InRange(ranking.BuyerCheckBoundUsed,0L,request.MaxBuyerChecks);
            Assert.InRange(ranking.PathPairs,0L,request.MaxPairs);
            Assert.InRange(ranking.GraphLocations,0L,request.MaxGraphLocations);
            if(ranking.Alternatives.Count!=0)examinedOwners++;
            Assert.Null(ranking.Preferred);
            Assert.Equal(native.Hash,result.Publication.Hash);
            Assert.Same(result.Publication,session.LatestAccepted);
            Assert.Equal(previous.State.Revision+1UL,result.Publication.State.Revision);
            Assert.Equal(i+2,session.Accepted.Count);
            Assert.Empty(result.Publication.Witness.Commands);
            Assert.Empty(result.Publication.Witness.Funding);
            Assert.Empty(result.Publication.Witness.ProductiveFunding);
            Assert.Empty(result.Decisions);
            Assert.Equal(config.Ai.Select(r=>r.Owner).OrderBy(o=>o.Value).ToArray(),result.DeferredOwners.ToArray());
            foreach(var owner in config.Roster.Civilizations)
                Assert.Equal(native.State.Treasury.Get(owner).CashScaled,result.Publication.State.Treasury.Get(owner).CashScaled);
        }
        Assert.True(examinedOwners>0,"At least one real multi-owner market screen must run.");
        Assert.Equal(1UL,opening.State.Revision);

        // Preserve actual multi-owner rotation through the real economic
        // replay and player archive, not just a copied scheduling cursor.
        using var economicArchive=new MemoryStream();
        using var playerArchive=new MemoryStream();
        SuefEconomicReplayArchive.Write(economicArchive,session);
        SuefPlayerContinuationArchive.Write(playerArchive,physical,player.CaptureContinuation());
        economicArchive.Position=0;playerArchive.Position=0;
        var replay=SuefEconomicReplayArchive.Read(economicArchive,geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        var intent=SuefPlayerContinuationArchive.Read(playerArchive,physical);
        var restored=SuefPlayerSession.RestoreContinuation(replay,config.Human,config.Ai,intent);
        Assert.Equal(SuefProvincialExpansionScope.From(requests[^1]),intent.ExpansionRoster!.LastReviewed);
        var originalNext=player.AdvanceWithReceipt();
        var replayNext=restored.AdvanceWithReceipt();
        Assert.Equal(SuefProvincialExpansionScope.From(requests[0]),replayNext.ScheduledExpansion!.Selected);
        Assert.Equal(originalNext.Publication.Hash,replayNext.Publication.Hash);

        // Restore normal margin for both owners. Compare the scheduler
        // against one direct native review of the next owner only; never
        // force a movement or a funded winner to obtain a passing result.
        var ordinary=requests.Select(r=>r with {Policy=r.Policy with {MarginScaled=BigInteger.Zero}}).ToArray();
        restored.ConfigureCollectiveProvincialExpansion(ordinary);
        var expected=replay.ForkForDiagnostics();
        var next=ordinary[1];
        var direct=expected.AdvanceWithProvincialExpansionTurn(next.Policy,next.Permission,
            next.MaxCandidates,next.MaxEvaluations,next.MaxQuotes,next.MaxBuyerChecks,
            next.MaxOrigins,next.MaxPairs,next.MaxGraphLocations,empty);
        var actual=restored.AdvanceWithReceipt();
        Assert.Equal(SuefProvincialExpansionScope.From(next),actual.ScheduledExpansion!.Selected);
        Assert.Equal(direct.Publication.Hash,actual.Publication.Hash);
        Assert.Equal(direct.Status,actual.Expansion!.Status);
        Assert.All(actual.Publication.Witness.Commands,c=>Assert.Equal(next.Policy.Owner,c.Owner));
        Assert.All(actual.Publication.Witness.Commands,c=>Assert.Contains(c.Target.FineStrategicCellId,
            geography.Boards[next.Policy.Province]));
        Assert.Empty(actual.Publication.Witness.Funding);
        Assert.Empty(actual.Publication.Witness.ProductiveFunding);
    }

    [Fact]
    public void AffordableTerritorialInvestmentReviewAndSelectedTrajectoryMatchNativeCloses()
    {
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),
            template.World,1);
        // Reuse the prosperous QA crop profile from the territorial capital
        // fixture. Cash must come from accepted economic closes, not a grant.
        config=config with {Rules=config.Rules with {
            Production=config.Rules.Production with {CropYieldMicro=6_250_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();
        var rules=config.Rules;
        var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var founder=game.Session.Current.Workers.Workers.Single();
        var owner=founder.Owner;
        var origin=founder.TacticalTileId!.Value;
        var second=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(founder.Id.Value+1UL),owner,
            founder.CellId,founder.Commodity,founder.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,
            founder.DemandMultiplierMicro,origin,founder.Occupation);
        var genesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            new PhysicalWorkerRuntimeState(new[]{founder,second},true,true),rules.Nutrition);
        var projection=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),
            6_000_000UL,origin.FineGoldbergParameters);
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            inventoryDemand:rules.InventoryDemand,settleExperimentalMaintenance:true,territorialProduction:projection);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var empty=Array.Empty<SuefFounderStep>();
        var opening=session.Advance(empty);
        const ulong amount=100_000UL;
        var total=GlobalArenaMoneyScale.FromMoneyMicro(amount)*2;
        Assert.True(opening.State.Treasury.Get(owner).CashScaled>=total);
        var policy=new SuefProvincialEconomicExpansionPolicy(owner,founder.CellId,4,BigInteger.Zero);
        var sizes=new SuefProvincialExpansionInvestmentSizes(amount,amount,20);
        var plans=session.DiscoverProvincialExpansion(policy,100).Candidates
            .Where(c=>c.Step.Worker==second.Id)
            .Select(c=>session.DiscoverProvincialExpansionInvestmentPlan(policy,c.Step,sizes))
            .OfType<SuefProvincialExpansionInvestmentPlan>()
            .OrderByDescending(p=>primary.Quote(p.Candidate.Target,second.Occupation!.Value,second.Commodity).WholeTurnOutput)
            .ThenBy(p=>p.Candidate.Target.FineStrategicCellId.Value).ToArray();
        Assert.NotEmpty(plans);
        var plan=plans[0];
        var step=plan.Candidate;
        var permission=new SuefProvincialExpansionPermission(policy.Province,SuefProvincialExpansionMode.WithInvestments);
        var investment=new SuefProvincialInvestmentPolicy(owner,new[]{
            new SuefProvincialInvestmentPermission(policy.Province,true,true,2*amount)},2*amount,0UL);
        // High test-only margin makes the bare advisory screen weak.
        // An authorized full investment review may still run; no candidate
        // can bypass the native five-way economic selection.
        var weakPolicy=policy with {MarginScaled=BigInteger.One<<120};
        var weakRanking=session.RankProvincialExpansion(weakPolicy,100,1,4,100L,4,100L,10_000_000L);
        Assert.Null(weakRanking.Preferred);
        Assert.NotNull(weakRanking.InvestmentTrial);
        var weakStep=weakRanking.InvestmentTrial.GetValueOrDefault();
        var weakPlan=session.DiscoverProvincialExpansionInvestmentPlan(weakPolicy,weakStep,sizes);
        Assert.NotNull(weakPlan);
        var weakNative=session.ForkForDiagnostics().AdvanceWithPermittedProvincialExpansion(
            weakPolicy,permission,investment,weakStep,weakPlan!.Builder,weakPlan.Target,amount,amount,20);
        var weakTurn=session.ForkForDiagnostics().AdvanceWithProvincialExpansionTurn(
            weakPolicy,permission,100,1,4,100L,4,100L,10_000_000L,empty,
            investmentPolicy:investment,investmentSizes:sizes);
        Assert.Equal(SuefProvincialExpansionAutomationStatus.InvestmentReviewed,weakTurn.Automation!.Status);
        Assert.Equal(weakNative.Investment!.Publication.Hash,weakTurn.Publication.Hash);
        Assert.Equal(SuefProvincialExpansionStrategy.Stay,weakTurn.Automation.Investment!.Strategy);
        var deniedTrial=session.ForkForDiagnostics().AdvanceWithProvincialExpansionTurn(
            weakPolicy,permission,100,1,4,100L,4,100L,10_000_000L,empty,
            investmentPolicy:investment,investmentSizes:sizes with {MaxDetachedCloses=19});
        Assert.Null(deniedTrial.Automation);
        Assert.Equal(weakTurn.Publication.Hash,deniedTrial.Publication.Hash);
        Assert.Empty(deniedTrial.Publication.Witness.Funding);
        var riskOnly=weakRanking with {Alternatives=weakRanking.Alternatives.Select(r=>
            r with {Status=SuefProvincialExpansionScreenStatus.NutritionRisk}).ToArray()};
        Assert.Null(riskOnly.InvestmentTrial);
        Assert.Same(opening,session.LatestAccepted);

        var selected=session.ForkForDiagnostics();
        var result=selected.AdvanceWithPermittedProvincialExpansion(policy,permission,investment,step,
            plan.Builder,plan.Target,amount,amount,20);
        Assert.Equal(SuefProvincialExpansionAutomationStatus.InvestmentReviewed,result.Status);
        Assert.Null(result.Bare);
        var execution=result.Investment!;
        Assert.NotNull(execution);
        var comparison=execution.Review.Comparison!;
        Assert.NotNull(comparison);
        Assert.Equal(20,execution.Review.DetachedCloseBound);
        Assert.Equal(opening.Hash,comparison.Bare.OpeningHash);
        Assert.Equal(total,comparison.InvestmentScaled);
        Assert.Same(opening,session.LatestAccepted);
        Assert.Equal(2,selected.Accepted.Count);

        // Compare every accepted turn of the selected strategy against its
        // own detached evidence, not against an assumed profitable outcome.
        var expected=execution.Strategy switch
        {
            SuefProvincialExpansionStrategy.Logistics=>comparison.Logistics.Invested.Select(t=>t.Close).ToArray(),
            SuefProvincialExpansionStrategy.Productive=>comparison.Productive.Invested.Select(t=>t.Close).ToArray(),
            SuefProvincialExpansionStrategy.Combined=>comparison.Combined.Select(t=>t.Close).ToArray(),
            SuefProvincialExpansionStrategy.Bare=>comparison.Bare.Expand.Turns.ToArray(),
            _=>comparison.Bare.Stay.Turns.ToArray()
        };
        var current=execution.Publication;
        Assert.Equal(expected[0].Hash,current.Hash);
        for(int i=1;i<4;i++)
        {
            var continued=selected.ContinueProvincialExpansionInvestment(execution,current);
            Assert.NotEqual(SuefProvincialExpansionContinuationStatus.Deferred,continued.Status);
            current=continued.Publication??selected.Advance(empty);
            Assert.Equal(expected[i].Hash,current.Hash);
        }
        Assert.Equal(expected[^1].CashScaled,current.State.Treasury.Get(owner).CashScaled);
        Assert.Equal(5,selected.Accepted.Count);
        Assert.Same(opening,session.LatestAccepted);

        // Independently execute the affordable combined arm, even if its
        // economics reject it. This proves actual territorial funding,
        // construction, commissioning and exact four-close cash accounting.
        var funded=session.ForkForDiagnostics();
        var groundId=1UL;var productiveId=1UL;
        SuefProvincialExpansionCommitmentIdentity? identity=null;
        var replay=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        Assert.Equal(opening.Hash,replay.AdvanceVerified(opening.Witness).Hash);
        for(int i=0;i<4;i++)
        {
            var state=funded.Current;
            var journey=state.EdgeTravels.Pending.SingleOrDefault(p=>p.Worker==step.Worker);
            bool local=i==0?comparison.Bare.CrossingDurationMicro<1_000_000UL:
                journey is not null?journey.RemainingMicro<1_000_000UL:
                state.Workers.Workers.Single(w=>w.Id==step.Worker).TacticalTileId==step.Target;
            bool groundPending=i==0 || !state.Constructions.Projects.Single(p=>p.Id==groundId).IsActivated;
            bool productivePending=i==0 || !state.ProductiveInfrastructure.Projects.Single(p=>p.Id==productiveId).IsActivated;
            var close=funded.Advance(i==0?new[]{step}:empty,
                funding:i==0?new[]{comparison.Logistics.Funding}:Array.Empty<SuefEdgeFundingOrder>(),
                construction:groundPending?new[]{new FoundationConstructionWorkerAssignment(plan.Builder,groundId)}:
                    Array.Empty<FoundationConstructionWorkerAssignment>(),
                productiveFunding:i==0?new[]{comparison.Productive.Funding}:Array.Empty<SuefProductiveFundingOrder>(),
                productiveConstruction:productivePending && local?new[]{new FoundationProductiveWorkerAssignment(step.Worker,productiveId)}:
                    Array.Empty<FoundationProductiveWorkerAssignment>());
            Assert.Equal(comparison.Combined[i].Close.Hash,close.Hash);
            var restored=replay.AdvanceVerified(close.Witness);
            Assert.Equal(close.Hash,restored.Hash);
            if(i==0)
            {
                // Test the compact identity on the funded arm without
                // pretending that the selector necessarily chose it.
                var fundedExecution=new SuefProvincialExpansionInvestmentExecution(
                    execution.Review,SuefProvincialExpansionStrategy.Combined,close);
                identity=funded.CaptureProvincialExpansionCommitmentIdentity(fundedExecution);
                Assert.NotNull(identity);
                var request=new SuefProvincialExpansionTurnRequest(policy,permission,100,1,4,6L,2,2L,2_000_000L,
                    investment,InvestmentSizes:sizes);
                var savedState=new SuefProvincialExpansionSavedState(request,identity);
                var intent=new SuefPlayerContinuation(close.Hash,owner,0UL,Array.Empty<SuefFounderStep>(),
                    Array.Empty<SuefLocalOccupationOrder>(),Array.Empty<SuefProductiveFundingOrder>(),
                    Array.Empty<SuefPlayerProductiveWork>(),Array.Empty<SuefEdgeFundingOrder>(),
                    Array.Empty<SuefPlayerGroundWork>(),new(false,Array.Empty<CivilizationId>())) {Expansion=savedState};
                using(var archive=new MemoryStream())
                {
                    SuefPlayerContinuationArchive.Write(archive,origin.FineGoldbergParameters,intent);
                    archive.Position=0;
                    var decoded=SuefPlayerContinuationArchive.Read(archive,origin.FineGoldbergParameters);
                    Assert.Equal(identity,decoded.Expansion!.Commitment);
                    Assert.Equal(request.Policy,decoded.Expansion.Request.Policy);
                    Assert.Equal(request.Permission,decoded.Expansion.Request.Permission);
                    Assert.Equal(sizes,decoded.Expansion.Request.InvestmentSizes);
                    Assert.Equal(investment.Provinces.ToArray(),decoded.Expansion.Request.InvestmentPolicy!.Provinces.ToArray());
                    replay.RequireProvincialExpansionIdentityScope(decoded.Expansion.Request.Policy,decoded.Expansion.Commitment!,restored);
                }
                Assert.Throws<InvalidOperationException>(()=>replay.PrepareProvincialExpansionContinuation(
                    identity! with {GroundProjectId=999UL},restored));
                Assert.Throws<InvalidOperationException>(()=>replay.PrepareProvincialExpansionContinuation(
                    identity! with {FundingHash=opening.Hash},restored));
            }
            var originalPlan=funded.PrepareProvincialExpansionContinuation(identity!,close);
            var restoredPlan=replay.PrepareProvincialExpansionContinuation(identity!,restored);
            Assert.Equal(originalPlan.Status,restoredPlan.Status);
            Assert.Equal(originalPlan.Ground.ToArray(),restoredPlan.Ground.ToArray());
            Assert.Equal(originalPlan.Productive.ToArray(),restoredPlan.Productive.ToArray());
        }
        Assert.Equal(SuefProvincialExpansionContinuationPlanStatus.Complete,
            replay.PrepareProvincialExpansionContinuation(identity!,replay.LatestAccepted!).Status);
        Assert.True(Assert.Single(funded.Current.Constructions.Projects).IsActivated);
        Assert.True(Assert.Single(funded.Current.ProductiveInfrastructure.Projects).IsActivated);
        Assert.True(comparison.Arrived);
        Assert.Equal(comparison.ClosingCashScaled,funded.Current.Treasury.Get(owner).CashScaled);
        Assert.Same(opening,session.LatestAccepted);
        // Full paired economic/player payload roundtrip on genuinely
        // unfinished projects. Use the purchased-growth-capable profile
        // required by the real player boundary; no purchases or cash grants.
        var playableProvider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            purchasedGrowth:rules.Growth,inventoryDemand:rules.InventoryDemand,
            settleExperimentalMaintenance:true,territorialProduction:projection);
        var live=new SuefConsecutiveEconomicSession(genesis,rules.Time,playableProvider,rules.Settlement,rules.Cycle);
        live.Advance(empty);
        var pending=live.Advance(new[]{step},funding:new[]{comparison.Logistics.Funding},
            productiveFunding:new[]{comparison.Productive.Funding});
        Assert.False(Assert.Single(pending.State.Constructions.Projects).IsActivated);
        Assert.False(Assert.Single(pending.State.ProductiveInfrastructure.Projects).IsActivated);
        var carriedIdentity=new SuefProvincialExpansionCommitmentIdentity(pending.Hash,step,plan.Builder,1UL,1UL);
        var pausedRequest=new SuefProvincialExpansionTurnRequest(policy,
            permission with {Mode=SuefProvincialExpansionMode.Manual},100,0,0,0L,2,2L,2_000_000L,
            investment,InvestmentSizes:sizes);
        // Funded scope precedes the next rotation slot, including manual
        // pause. Removing it is rejected before any publication.
        var scheduleBranch=live.ForkForDiagnostics();
        var fundedScope=SuefProvincialExpansionScope.From(pausedRequest);
        var differentProvince=geography.Boards.Keys.Where(p=>p!=policy.Province &&
            !geography.Boards[p].Contains(step.Origin.FineStrategicCellId) &&
            !geography.Boards[p].Contains(step.Target.FineStrategicCellId)).OrderBy(p=>p.Value).First();
        var other=pausedRequest with {Policy=policy with {Province=differentProvince},
            Permission=new(differentProvince,SuefProvincialExpansionMode.Bare),
            InvestmentPolicy=null,InvestmentSizes=null};
        var carriedSchedule=new SuefProvincialExpansionSchedule(fundedScope,fundedScope,new(null,pending,carriedIdentity));
        Assert.Throws<InvalidOperationException>(()=>scheduleBranch.AdvanceWithCollectiveProvincialExpansion(
            new[]{other},carriedSchedule,empty));
        Assert.Same(pending,scheduleBranch.LatestAccepted);
        var manualOther=other with {Permission=other.Permission with {Mode=SuefProvincialExpansionMode.Manual}};
        var pausedSlot=scheduleBranch.AdvanceWithCollectiveProvincialExpansion(new[]{manualOther,pausedRequest},carriedSchedule,empty);
        Assert.Equal(fundedScope,pausedSlot.Selected);
        Assert.Equal(SuefProvincialExpansionTurnStatus.Disabled,pausedSlot.Turn.Status);
        Assert.Equal(fundedScope,pausedSlot.Next.FundedScope);
        Assert.Equal(carriedIdentity,pausedSlot.Next.Commitment!.Identity);
        var resumedSlot=scheduleBranch.AdvanceWithCollectiveProvincialExpansion(
            new[]{other,pausedRequest with {Permission=permission}},pausedSlot.Next,empty);
        Assert.Equal(fundedScope,resumedSlot.Selected);
        Assert.Equal(SuefProvincialExpansionTurnStatus.CommitmentAdvanced,resumedSlot.Turn.Status);
        Assert.Null(resumedSlot.Turn.Ranking);
        Assert.Empty(resumedSlot.Turn.Publication.Witness.Funding);
        Assert.Empty(resumedSlot.Turn.Publication.Witness.ProductiveFunding);
        Assert.Same(pending,live.LatestAccepted);

        // Pause does not monopolize the global review slot once all travel
        // is settled. The existing paid projects remain untouched.
        var parkedBranch=live.ForkForDiagnostics();
        var parkedOpening=pending;
        for(int i=0;i<4 && parkedOpening.State.EdgeTravels.Pending.Count!=0;i++)
            parkedOpening=parkedBranch.Advance(empty);
        Assert.Empty(parkedOpening.State.EdgeTravels.Pending);
        var parkedSchedule=carriedSchedule with {Commitment=carriedSchedule.Commitment! with {Opening=parkedOpening}};
        var expectedParked=parkedBranch.ForkForDiagnostics().Advance(empty);
        var parkedTurn=parkedBranch.AdvanceWithCollectiveProvincialExpansion(
            new[]{other,pausedRequest},parkedSchedule,empty);
        Assert.Equal(SuefProvincialExpansionScope.From(other),parkedTurn.Selected);
        Assert.Equal(SuefProvincialExpansionTurnStatus.Ranked,parkedTurn.Turn.Status);
        Assert.Equal(expectedParked.Hash,parkedTurn.Turn.Publication.Hash);
        Assert.Equal(fundedScope,parkedTurn.Next.FundedScope);
        Assert.Equal(carriedIdentity,parkedTurn.Next.Commitment!.Identity);
        Assert.Equal(parkedTurn.Selected,parkedTurn.Next.LastReviewed);
        Assert.Empty(parkedTurn.Turn.Publication.Witness.Funding);
        Assert.Empty(parkedTurn.Turn.Publication.Witness.ProductiveFunding);
        Assert.False(Assert.Single(parkedBranch.Current.Constructions.Projects).IsActivated);
        Assert.False(Assert.Single(parkedBranch.Current.ProductiveInfrastructure.Projects).IsActivated);
        var afterPark=parkedBranch.AdvanceWithCollectiveProvincialExpansion(
            new[]{other,pausedRequest with {Permission=permission}},parkedTurn.Next,empty);
        Assert.Equal(fundedScope,afterPark.Selected);
        Assert.Equal(SuefProvincialExpansionTurnStatus.CommitmentAdvanced,afterPark.Turn.Status);
        Assert.Empty(afterPark.Turn.Publication.Witness.Funding);

        // Exercise the real market screen with a stationary dormant ground
        // project (no labor). This is an advisory rank, never a new funding
        // authorization. The accepted opening and project remain unchanged.
        var dormant=session.ForkForDiagnostics();
        var dormantOpening=dormant.Advance(empty,funding:new[]{comparison.Logistics.Funding});
        Assert.False(Assert.Single(dormantOpening.State.Constructions.Projects).IsActivated);
        var dormantRanking=dormant.RankProvincialExpansion(policy,100,1,4,100L,4,100L,10_000_000L,
            allowDormantWork:true);
        Assert.NotEmpty(dormantRanking.Alternatives);
        Assert.Equal(4,dormantRanking.QuoteBoundUsed);
        Assert.Same(dormantOpening,dormant.LatestAccepted);
        Assert.False(Assert.Single(dormant.Current.Constructions.Projects).IsActivated);
        Assert.Throws<ArgumentException>(()=>dormant.AdvanceWithProvincialExpansionTurn(
            policy,permission,100,1,4,100L,4,100L,10_000_000L,empty,allowDormantWork:true));

        // The same funded identity also survives a collective v3 archive.
        // Restore the roster against a separate accepted fork and compare
        // its paused turn with the previously validated native scheduler.
        var rosterSource=new SuefPlayerSession(live,owner,Array.Empty<SuefAiGrowthRequest>());
        var fundedRosterIntent=rosterSource.CaptureContinuation() with
            {ExpansionRoster=new(new[]{manualOther,pausedRequest},fundedScope,fundedScope,carriedIdentity)};
        using(var fundedRosterArchive=new MemoryStream())
        {
            SuefPlayerContinuationArchive.Write(fundedRosterArchive,origin.FineGoldbergParameters,fundedRosterIntent);
            fundedRosterArchive.Position=0;
            var decoded=SuefPlayerContinuationArchive.Read(fundedRosterArchive,origin.FineGoldbergParameters);
            Assert.Equal(carriedIdentity,decoded.ExpansionRoster!.Commitment);
            Assert.Equal(fundedScope,decoded.ExpansionRoster.FundedScope);
            var restoredFundedSession=live.ForkForDiagnostics();
            var restoredFunded=SuefPlayerSession.RestoreContinuation(restoredFundedSession,owner,
                Array.Empty<SuefAiGrowthRequest>(),decoded);
            Assert.Throws<InvalidOperationException>(()=>restoredFunded.ConfigureCollectiveProvincialExpansion(new[]{other}));
            var pausedRoster=restoredFunded.AdvanceWithReceipt();
            Assert.Equal(pausedSlot.Turn.Publication.Hash,pausedRoster.Publication.Hash);
            Assert.Equal(fundedScope,pausedRoster.ScheduledExpansion!.Next.FundedScope);
            restoredFunded.ConfigureCollectiveProvincialExpansion(new[]{other,pausedRequest with {Permission=permission}});
            var resumedRoster=restoredFunded.AdvanceWithReceipt();
            Assert.Equal(resumedSlot.Turn.Publication.Hash,resumedRoster.Publication.Hash);
            Assert.Empty(resumedRoster.Publication.Witness.Funding);
            Assert.Empty(resumedRoster.Publication.Witness.ProductiveFunding);
        }

        var seedController=new SuefPlayerSession(live,owner,Array.Empty<SuefAiGrowthRequest>());
        var initialIntent=seedController.CaptureContinuation() with
            {Expansion=new(pausedRequest,carriedIdentity)};
        var livePlayer=SuefPlayerSession.RestoreContinuation(live,owner,Array.Empty<SuefAiGrowthRequest>(),initialIntent);
        Assert.Throws<InvalidOperationException>(()=>livePlayer.ConfigureProvincialExpansion(null));
        using var economicArchive=new MemoryStream();
        using var playerArchive=new MemoryStream();
        SuefEconomicReplayArchive.Write(economicArchive,live);
        SuefPlayerContinuationArchive.Write(playerArchive,origin.FineGoldbergParameters,livePlayer.CaptureContinuation());
        economicArchive.Position=0;playerArchive.Position=0;
        var loaded=SuefEconomicReplayArchive.Read(economicArchive,geography,rules.Time,playableProvider,
            rules.Settlement,rules.Cycle);
        var loadedIntent=SuefPlayerContinuationArchive.Read(playerArchive,origin.FineGoldbergParameters);
        Assert.Equal(pending.Hash,loaded.LatestAccepted!.Hash);
        Assert.Equal(carriedIdentity,loadedIntent.Expansion!.Commitment);
        Assert.Throws<InvalidDataException>(()=>SuefPlayerSession.RestoreContinuation(loaded,owner,
            Array.Empty<SuefAiGrowthRequest>(),loadedIntent with
            {Expansion=loadedIntent.Expansion with {Commitment=carriedIdentity with {ProductiveProjectId=999UL}}}));
        Assert.Same(loaded.LatestAccepted.State,loaded.Current);
        var loadedPlayer=SuefPlayerSession.RestoreContinuation(loaded,owner,Array.Empty<SuefAiGrowthRequest>(),loadedIntent);
        var paused=livePlayer.AdvanceWithReceipt();
        var restoredPause=loadedPlayer.AdvanceWithReceipt();
        Assert.Equal(SuefProvincialExpansionTurnStatus.Disabled,restoredPause.Expansion!.Status);
        Assert.Equal(paused.Publication.Hash,restoredPause.Publication.Hash);
        Assert.Equal(carriedIdentity,loadedPlayer.CaptureContinuation().Expansion!.Commitment);
        Assert.Empty(restoredPause.Publication.Witness.Funding);
        Assert.Empty(restoredPause.Publication.Witness.ProductiveFunding);
        Assert.False(Assert.Single(loaded.Current.Constructions.Projects).IsActivated);
        Assert.False(Assert.Single(loaded.Current.ProductiveInfrastructure.Projects).IsActivated);
        var resume=pausedRequest with {Permission=permission};
        livePlayer.ConfigureProvincialExpansion(resume);
        loadedPlayer.ConfigureProvincialExpansion(resume);
        bool completed=false;
        for(int i=0;i<5;i++)
        {
            int before=loaded.Accepted.Count;
            var uninterrupted=livePlayer.AdvanceWithReceipt();
            var afterLoad=loadedPlayer.AdvanceWithReceipt();
            Assert.Equal(uninterrupted.Publication.Hash,afterLoad.Publication.Hash);
            Assert.Equal(uninterrupted.Expansion!.Status,afterLoad.Expansion!.Status);
            Assert.Equal(before+1,loaded.Accepted.Count);
            Assert.Empty(afterLoad.Publication.Witness.Funding);
            Assert.Empty(afterLoad.Publication.Witness.ProductiveFunding);
            if(loadedPlayer.CaptureContinuation().Expansion!.Commitment is null)
            {completed=true;break;}
        }
        Assert.True(completed);
        Assert.True(Assert.Single(loaded.Current.Constructions.Projects).IsActivated);
        Assert.True(Assert.Single(loaded.Current.ProductiveInfrastructure.Projects).IsActivated);
        Assert.Equal(live.Current.Treasury.Get(owner).CashScaled,loaded.Current.Treasury.Get(owner).CashScaled);
        loadedPlayer.ConfigureProvincialExpansion(null);
        Assert.Null(loadedPlayer.CaptureContinuation().Expansion);
        _output.WriteLine($"PE6C3D RESULT strategy={execution.Strategy} combined_status={execution.Review.Status} opening_cash={opening.State.Treasury.Get(owner).CashScaled} investment={total} bare_delta={comparison.Bare.IncrementalClosingCashScaled} ground_delta={comparison.Logistics.IncrementalCashAgainstStayScaled} productive_delta={comparison.Productive.IncrementalCashAgainstStayScaled} combined_delta={comparison.IncrementalCashAgainstStayScaled} exact_selected=true exact_funded=true");
    }

    [Fact]
    public void ProvincialExpansionUsesTerritorialNativeEvidenceAndNeverCrossesManagementScope()
    {
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        template=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),template.World,1);
        var game=template.Start();
        var rules=template.Rules;
        var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var founder=game.Session.Current.Workers.Workers.Single(w=>w.Owner==template.Human);
        var owner=founder.Owner;
        var origin=founder.TacticalTileId!.Value;
        var founderOutput=primary.Quote(origin,founder.Occupation!.Value,founder.Commodity).WholeTurnOutput;
        var second=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(founder.Id.Value+1000UL),owner,
            founder.CellId,founder.Commodity,founderOutput,PhysicalWorkerActivity.Producing,
            founder.DemandMultiplierMicro,origin,founder.Occupation.Value);
        var genesis=WorldState.SuefGenesisExploration.Create(geography,template.Roster,
            new PhysicalWorkerRuntimeState(new[]{founder,second},true,true),rules.Nutrition);
        var projection=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),
            6_000_000UL,origin.FineGoldbergParameters);
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            inventoryDemand:rules.InventoryDemand,settleExperimentalMaintenance:true,territorialProduction:projection);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var accepted=session.Advance(Array.Empty<SuefFounderStep>());
        Assert.NotNull(accepted.Maintenance);

        var board=geography.Boards[founder.CellId].ToHashSet();
        var target=session.KnownGroundCrossings(owner)
            .Where(c=>c.A==origin || c.B==origin)
            .Select(c=>c.A==origin?c.B:c.A)
            .Where(t=>board.Contains(t.FineStrategicCellId) &&
                session.Current.Workers.Workers.All(w=>w.TacticalTileId!=t))
            .OrderBy(t=>t.FineStrategicCellId.Value).First();
        var step=new SuefFounderStep(owner,second.Id,origin,target);
        var discoveryPolicy=new SuefProvincialEconomicExpansionPolicy(owner,founder.CellId,4,BigInteger.Zero);
        var sizes=new SuefProvincialExpansionInvestmentSizes(1UL,1UL,20);
        Assert.Throws<ArgumentException>(()=>session.DiscoverProvincialExpansionInvestmentPlan(
            discoveryPolicy,step,sizes with {LogisticsMoneyMicro=0UL}));
        var localPlan=session.DiscoverProvincialExpansionInvestmentPlan(discoveryPolicy,step,sizes);
        var localTarget=FoundationTerritorialProductionPolicy.Target(step.Target,second.Occupation!.Value,second.Commodity);
        if(!localTarget.Mineral.HasValue && primary.SupportsTarget(localTarget))
        {
            Assert.NotNull(localPlan);
            Assert.Equal(step,localPlan!.Candidate);
            Assert.Equal(founder.Id,localPlan.Builder);
            Assert.Equal(localTarget,localPlan.Target);
            Assert.Equal(1UL,localPlan.LogisticsMoneyMicro);
            Assert.Equal(1UL,localPlan.ProductiveMoneyMicro);
            Assert.Equal(20,localPlan.MaxDetachedCloses);
        }
        else Assert.Null(localPlan);
        Assert.Equal(localPlan,session.DiscoverProvincialExpansionInvestmentPlan(discoveryPolicy,step,sizes));
        Assert.Same(accepted,session.LatestAccepted);
        var none=session.DiscoverProvincialExpansion(discoveryPolicy,0);
        Assert.Empty(none.Candidates);
        Assert.Equal(0,none.Examined);
        Assert.True(none.Truncated);
        var discovered=session.DiscoverProvincialExpansion(discoveryPolicy,100);
        Assert.False(discovered.Truncated);
        Assert.InRange(discovered.Examined,1,100);
        Assert.Equal(accepted.State.Revision,discovered.SourceCycle);
        var repeated=session.DiscoverProvincialExpansion(discoveryPolicy,100);
        Assert.Equal(discovered.Candidates.ToArray(),repeated.Candidates.ToArray());
        var one=session.DiscoverProvincialExpansion(discoveryPolicy,1);
        Assert.Equal(1,one.Examined);
        Assert.True(one.Truncated);
        Assert.All(discovered.Candidates,c=>{
            Assert.Equal(owner,c.Step.Owner);
            Assert.Equal(origin,c.Step.Origin);
            Assert.Contains(c.Step.Target.FineStrategicCellId,board);
            Assert.DoesNotContain(session.Current.Workers.Workers,w=>w.TacticalTileId==c.Step.Target);
            Assert.True(SuefProvincialEconomicExpansion.CanArriveWithin(c.CrossingDurationMicro,4));
        });
        Assert.Same(accepted,session.LatestAccepted);
        var limitedInvestment=session.ReviewProvincialExpansionWithLogistics(discoveryPolicy,step,
            founder.Id,1UL,BigInteger.Zero,11);
        Assert.Equal(SuefProvincialExpansionInvestmentStatus.BudgetExceeded,limitedInvestment.Status);
        Assert.Null(limitedInvestment.Comparison);
        Assert.Equal(12,limitedInvestment.DetachedCloseBound);
        var unaffordable=session.ReviewProvincialExpansionWithLogistics(discoveryPolicy,step,
            founder.Id,1UL,BigInteger.Max(BigInteger.Zero,session.Current.Treasury.Get(owner).CashScaled)+1,12);
        Assert.Equal(SuefProvincialExpansionInvestmentStatus.InsufficientCash,unaffordable.Status);
        Assert.Null(unaffordable.Comparison);
        Assert.Same(accepted,session.LatestAccepted);
        var productiveTarget=FoundationTerritorialProductionPolicy.Target(target,PhysicalWorkerOccupation.Agriculture,new CommodityId(3U));
        var productiveLimited=session.ReviewProvincialExpansionWithProductive(discoveryPolicy,step,
            productiveTarget,1UL,BigInteger.Zero,11);
        Assert.Equal(SuefProvincialExpansionInvestmentStatus.BudgetExceeded,productiveLimited.Status);
        Assert.Null(productiveLimited.Comparison);
        Assert.Equal(12,productiveLimited.DetachedCloseBound);
        var productiveUnaffordable=session.ReviewProvincialExpansionWithProductive(discoveryPolicy,step,
            productiveTarget,1UL,BigInteger.Max(BigInteger.Zero,session.Current.Treasury.Get(owner).CashScaled)+1,12);
        Assert.Equal(SuefProvincialExpansionInvestmentStatus.InsufficientCash,productiveUnaffordable.Status);
        Assert.Null(productiveUnaffordable.Comparison);
        var wrongTarget=FoundationTerritorialProductionPolicy.Target(origin,PhysicalWorkerOccupation.Agriculture,new CommodityId(3U));
        Assert.Throws<ArgumentException>(()=>session.ReviewProvincialExpansionWithProductive(discoveryPolicy,step,
            wrongTarget,1UL,BigInteger.Zero,12));
        Assert.Same(accepted,session.LatestAccepted);
        var combinedLimited=session.ReviewProvincialExpansionWithCombined(discoveryPolicy,step,
            founder.Id,productiveTarget,1UL,1UL,BigInteger.Zero,19);
        Assert.Equal(SuefProvincialExpansionInvestmentStatus.BudgetExceeded,combinedLimited.Status);
        Assert.Null(combinedLimited.Comparison);
        Assert.Equal(20,combinedLimited.DetachedCloseBound);
        var combinedUnaffordable=session.ReviewProvincialExpansionWithCombined(discoveryPolicy,step,
            founder.Id,productiveTarget,1UL,1UL,BigInteger.Max(BigInteger.Zero,session.Current.Treasury.Get(owner).CashScaled)+1,20);
        Assert.Equal(SuefProvincialExpansionInvestmentStatus.InsufficientCash,combinedUnaffordable.Status);
        Assert.Null(combinedUnaffordable.Comparison);
        Assert.Throws<ArgumentException>(()=>session.ReviewProvincialExpansionWithCombined(discoveryPolicy,step,
            founder.Id,wrongTarget,1UL,1UL,BigInteger.Zero,20));
        Assert.Same(accepted,session.LatestAccepted);
        var preview=session.PreviewProvincialExpansionProduction(
            new SuefProvincialEconomicExpansionPolicy(owner,founder.CellId,4,BigInteger.Zero),step,4);
        Assert.False(preview.BudgetExceeded);
        Assert.Equal(4,preview.QuoteCount);
        Assert.Equal(2,preview.Rows!.Count);
        Assert.Equal(accepted.Hash,session.LatestAccepted!.Hash);
        var limited=session.PreviewProvincialExpansionProduction(
            new SuefProvincialEconomicExpansionPolicy(owner,founder.CellId,4,BigInteger.Zero),step,3);
        Assert.True(limited.BudgetExceeded);
        Assert.Equal(0,limited.QuoteCount);
        Assert.Equal(4,limited.QuoteBound);
        Assert.Equal(accepted.Hash,session.LatestAccepted!.Hash);
        var comparison=session.CompareAdjacentColonization(step,4);
        var allowed=new SuefProvincialInvestmentPolicy(owner,new[]{
            new SuefProvincialInvestmentPermission(founder.CellId,true,true,1UL)},1UL,0UL);
        var manual=new SuefProvincialExpansionPermission(founder.CellId,SuefProvincialExpansionMode.Manual);
        var enabled=manual with {Mode=SuefProvincialExpansionMode.WithInvestments};
        var permissionSession=session.ForkForDiagnostics();
        var off=permissionSession.AdvanceWithPermittedProvincialExpansion(discoveryPolicy,manual,allowed,step,
            founder.Id,productiveTarget,1UL,1UL,20);
        Assert.Equal(SuefProvincialExpansionAutomationStatus.Deferred,off.Status);
        var manualPriority=permissionSession.AdvanceWithPermittedProvincialExpansion(discoveryPolicy,enabled,allowed,step,
            founder.Id,productiveTarget,1UL,1UL,20,true);
        Assert.Equal(SuefProvincialExpansionAutomationStatus.Deferred,manualPriority.Status);
        var capped=permissionSession.AdvanceWithPermittedProvincialExpansion(discoveryPolicy,enabled,allowed,step,
            founder.Id,productiveTarget,1UL,1UL,7);
        Assert.Equal(SuefProvincialExpansionAutomationStatus.BudgetLimited,capped.Status);
        Assert.Same(accepted.State,permissionSession.Current);
        var fallback=permissionSession.AdvanceWithPermittedProvincialExpansion(discoveryPolicy,enabled,allowed,step,
            founder.Id,productiveTarget,1UL,1UL,20);
        Assert.Equal(SuefProvincialExpansionAutomationStatus.BareReviewed,fallback.Status);
        Assert.Null(fallback.Investment);
        Assert.NotNull(fallback.Bare);
        Assert.Equal(accepted.State.Constructions.Projects.Count,permissionSession.Current.Constructions.Projects.Count);
        Assert.Equal(accepted.State.ProductiveInfrastructure.Projects.Count,permissionSession.Current.ProductiveInfrastructure.Projects.Count);
        Assert.True(SuefProvincialEconomicExpansion.FitsInvestmentLimit(1,2,3,4));
        Assert.False(SuefProvincialEconomicExpansion.FitsInvestmentLimit(1,2,4,2));
        Assert.False(SuefProvincialEconomicExpansion.FitsInvestmentLimit(ulong.MaxValue,1,ulong.MaxValue,ulong.MaxValue));
        var disabledTurn=session.ForkForDiagnostics();
        var disabledReceipt=disabledTurn.AdvanceWithProvincialExpansionTurn(discoveryPolicy,manual,
            100,0,0,0L,2,2L,2_000_000L,Array.Empty<SuefFounderStep>());
        Assert.Equal(SuefProvincialExpansionTurnStatus.Disabled,disabledReceipt.Status);
        Assert.Null(disabledReceipt.Ranking);
        Assert.Equal(comparison.Stay.Turns[0].Hash,disabledReceipt.Publication.Hash);
        var explicitTurn=session.ForkForDiagnostics();
        var explicitReceipt=explicitTurn.AdvanceWithProvincialExpansionTurn(discoveryPolicy,enabled,
            100,0,0,0L,2,2L,2_000_000L,new[]{step});
        Assert.Equal(SuefProvincialExpansionTurnStatus.ExplicitOrders,explicitReceipt.Status);
        Assert.Null(explicitReceipt.Ranking);
        Assert.Equal(comparison.Expand.Turns[0].Hash,explicitReceipt.Publication.Hash);
        var request=new SuefProvincialExpansionTurnRequest(discoveryPolicy,enabled,
            100,0,0,0L,2,2L,2_000_000L);
        // One bounded review across a roster, regardless of input order.
        // A second known province need not contain a resident to be a
        // valid opt-in scope; the existing discovery returns no candidates.
        var rotationProvince=geography.Boards.Keys.Where(p=>p!=founder.CellId)
            .OrderBy(p=>p.Value).First();
        var otherRequest=request with {Policy=discoveryPolicy with {Province=rotationProvince},
            Permission=enabled with {Province=rotationProvince}};
        var ordered=new[]{request,otherRequest}.OrderBy(r=>r.Policy.Province.Value).ToArray();
        var roster=ordered.Reverse().ToArray();
        var scheduler=session.ForkForDiagnostics();
        var initialSchedule=new SuefProvincialExpansionSchedule();
        Assert.Throws<ArgumentException>(()=>scheduler.AdvanceWithCollectiveProvincialExpansion(
            new[]{request,request},initialSchedule,Array.Empty<SuefFounderStep>()));
        Assert.Same(accepted,scheduler.LatestAccepted);
        var firstSlot=scheduler.AdvanceWithCollectiveProvincialExpansion(roster,initialSchedule,Array.Empty<SuefFounderStep>());
        Assert.Equal(SuefProvincialExpansionScope.From(ordered[0]),firstSlot.Selected);
        Assert.Equal(firstSlot.Selected,firstSlot.Next.LastReviewed);
        Assert.NotNull(firstSlot.Turn.Ranking);
        Assert.Equal(session.Accepted.Count+1,scheduler.Accepted.Count);
        var secondSlot=scheduler.AdvanceWithCollectiveProvincialExpansion(ordered,firstSlot.Next,Array.Empty<SuefFounderStep>());
        Assert.Equal(SuefProvincialExpansionScope.From(ordered[1]),secondSlot.Selected);
        Assert.Equal(secondSlot.Selected,secondSlot.Next.LastReviewed);
        var wrapped=scheduler.AdvanceWithCollectiveProvincialExpansion(roster,secondSlot.Next,Array.Empty<SuefFounderStep>());
        Assert.Equal(firstSlot.Selected,wrapped.Selected);
        Assert.Equal(session.Accepted.Count+3,scheduler.Accepted.Count);
        var disabledRoster=roster.Select(r=>r with {Permission=r.Permission with {Mode=SuefProvincialExpansionMode.Manual}}).ToArray();
        var noSlot=scheduler.AdvanceWithCollectiveProvincialExpansion(disabledRoster,wrapped.Next,Array.Empty<SuefFounderStep>());
        Assert.Null(noSlot.Selected);
        Assert.Equal(SuefProvincialExpansionTurnStatus.Disabled,noSlot.Turn.Status);
        Assert.Equal(wrapped.Next,noSlot.Next);
        var explicitScheduler=session.ForkForDiagnostics();
        var explicitSlot=explicitScheduler.AdvanceWithCollectiveProvincialExpansion(roster,firstSlot.Next,new[]{step});
        Assert.Null(explicitSlot.Selected);
        Assert.Equal(firstSlot.Next,explicitSlot.Next);
        Assert.Equal(comparison.Expand.Turns[0].Hash,explicitSlot.Turn.Publication.Hash);
        Assert.Same(accepted,session.LatestAccepted);

        var collective=session.ForkForDiagnostics();
        Assert.Throws<ArgumentException>(()=>collective.RequireProvincialExpansionTurnRequest(
            request with {InvestmentSizes=sizes}));
        Assert.Throws<ArgumentException>(()=>collective.RequireProvincialExpansionTurnRequest(
            request with {InvestmentPolicy=allowed,InvestmentSizes=sizes with {ProductiveMoneyMicro=0UL}}));
        collective.RequireProvincialExpansionTurnRequest(request with {InvestmentPolicy=allowed,InvestmentSizes=sizes});
        var aiRequest=new SuefAiGrowthRequest(owner,1_000_000UL,BigInteger.Zero,1);
        var collectiveReceipt=collective.AdvanceWithAiGrowth(new[]{aiRequest},
            Array.Empty<SuefGrowthPurchaseDraft>(),Array.Empty<SuefFounderStep>(),expansion:request);
        Assert.NotNull(collectiveReceipt.Expansion);
        Assert.Equal(SuefProvincialExpansionTurnStatus.Ranked,collectiveReceipt.Expansion!.Status);
        Assert.Equal(comparison.Stay.Turns[0].Hash,collectiveReceipt.Publication.Hash);
        Assert.Same(collectiveReceipt.Publication,collective.LatestAccepted);
        Assert.Empty(collectiveReceipt.Decisions);
        Assert.Equal(owner,Assert.Single(collectiveReceipt.DeferredOwners));
        Assert.Equal(session.Accepted.Count+1,collective.Accepted.Count);
        var scheduledAi=session.ForkForDiagnostics();
        var scheduledAiReceipt=scheduledAi.AdvanceWithAiGrowth(new[]{aiRequest},
            Array.Empty<SuefGrowthPurchaseDraft>(),Array.Empty<SuefFounderStep>(),
            expansionRoster:roster,expansionSchedule:initialSchedule);
        Assert.Equal(firstSlot.Selected,scheduledAiReceipt.ScheduledExpansion!.Selected);
        Assert.Equal(firstSlot.Turn.Publication.Hash,scheduledAiReceipt.Publication.Hash);
        Assert.Equal(owner,Assert.Single(scheduledAiReceipt.DeferredOwners));
        Assert.Empty(scheduledAiReceipt.Decisions);
        Assert.Equal(session.Accepted.Count+1,scheduledAi.Accepted.Count);

        // Use the real UI-neutral player boundary with a purchased-growth
        // policy but no purchase. One native close per advance, opt-in only.
        var playerProvider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            purchasedGrowth:rules.Growth,inventoryDemand:rules.InventoryDemand,
            settleExperimentalMaintenance:true,territorialProduction:projection);
        var playerSession=new SuefConsecutiveEconomicSession(genesis,rules.Time,playerProvider,rules.Settlement,rules.Cycle);
        var player=new SuefPlayerSession(playerSession,owner,Array.Empty<SuefAiGrowthRequest>());
        player.ConfigureProvincialExpansion(request with {Permission=manual});
        var saved=player.CaptureContinuation();
        Assert.NotNull(saved.Expansion);
        using(var stream=new MemoryStream())
        {
            SuefPlayerContinuationArchive.Write(stream,origin.FineGoldbergParameters,saved);
            stream.Position=0;
            var decoded=SuefPlayerContinuationArchive.Read(stream,origin.FineGoldbergParameters);
            Assert.Equal(saved.Expansion,decoded.Expansion);
            var restored= SuefPlayerSession.RestoreContinuation(playerSession.ForkForDiagnostics(),owner,
                Array.Empty<SuefAiGrowthRequest>(),decoded);
            Assert.Equal(saved.Expansion,restored.CaptureContinuation().Expansion);
        }
        var initial=player.AdvanceWithReceipt();
        Assert.Equal(SuefProvincialExpansionTurnStatus.Disabled,initial.Expansion!.Status);
        player.ConfigureProvincialExpansion(request);
        var ordinary=playerSession.ForkForDiagnostics().Advance(Array.Empty<SuefFounderStep>());
        var quiet=player.AdvanceWithReceipt();
        Assert.Equal(SuefProvincialExpansionTurnStatus.Ranked,quiet.Expansion!.Status);
        Assert.Equal(ordinary.Hash,quiet.Publication.Hash);
        player.QueueMove(step.Worker,step.Target);
        var manualExpected=playerSession.ForkForDiagnostics().Advance(new[]{step});
        var manualClose=player.AdvanceWithReceipt();
        Assert.Equal(SuefProvincialExpansionTurnStatus.ExplicitOrders,manualClose.Expansion!.Status);
        Assert.Equal(manualExpected.Hash,manualClose.Publication.Hash);
        Assert.Equal(3,playerSession.Accepted.Count);
        player.ConfigureProvincialExpansion(null);
        Assert.Empty(player.CaptureContinuation().Moves);

        // Real player/demographic boundary with a fresh stationary opening.
        // Only accepted reviewed turns advance the roster cursor.
        var rosterSession=new SuefConsecutiveEconomicSession(genesis,rules.Time,playerProvider,rules.Settlement,rules.Cycle);
        rosterSession.Advance(Array.Empty<SuefFounderStep>());
        var rosterPlayer=new SuefPlayerSession(rosterSession,owner,Array.Empty<SuefAiGrowthRequest>());
        rosterPlayer.ConfigureCollectiveProvincialExpansion(roster);
        Assert.Throws<InvalidOperationException>(()=>rosterPlayer.ConfigureProvincialExpansion(request));
        Assert.NotNull(rosterPlayer.CaptureContinuation().ExpansionRoster);
        Assert.Throws<ArgumentException>(()=>rosterPlayer.ConfigureCollectiveProvincialExpansion(new[]{request,request}));
        var rosterFirst=rosterPlayer.AdvanceWithReceipt();
        Assert.Equal(SuefProvincialExpansionScope.From(ordered[0]),rosterFirst.ScheduledExpansion!.Selected);
        Assert.Same(rosterFirst.Expansion,rosterFirst.ScheduledExpansion.Turn);
        rosterPlayer.ConfigureCollectiveProvincialExpansion(ordered);
        var rosterIntent=rosterPlayer.CaptureContinuation();
        Assert.Equal(rosterFirst.ScheduledExpansion.Next.LastReviewed,rosterIntent.ExpansionRoster!.LastReviewed);
        using var rosterArchive=new MemoryStream();
        SuefPlayerContinuationArchive.Write(rosterArchive,origin.FineGoldbergParameters,rosterIntent);
        rosterArchive.Position=0;
        var decodedRoster=SuefPlayerContinuationArchive.Read(rosterArchive,origin.FineGoldbergParameters);
        Assert.Equal(rosterIntent.ExpansionRoster.LastReviewed,decodedRoster.ExpansionRoster!.LastReviewed);
        Assert.Equal(ordered,decodedRoster.ExpansionRoster.Requests.ToArray());
        var restoredRosterSession=rosterSession.ForkForDiagnostics();
        var restoredRosterPlayer=SuefPlayerSession.RestoreContinuation(restoredRosterSession,owner,
            Array.Empty<SuefAiGrowthRequest>(),decodedRoster);
        var rosterSecond=rosterPlayer.AdvanceWithReceipt();
        var restoredRosterSecond=restoredRosterPlayer.AdvanceWithReceipt();
        Assert.Equal(rosterSecond.Publication.Hash,restoredRosterSecond.Publication.Hash);
        Assert.Equal(rosterSecond.ScheduledExpansion!.Selected,restoredRosterSecond.ScheduledExpansion!.Selected);
        Assert.Equal(SuefProvincialExpansionScope.From(ordered[1]),rosterSecond.ScheduledExpansion!.Selected);
        Assert.Equal(3,rosterSession.Accepted.Count);
        rosterPlayer.QueueMove(step.Worker,step.Target);
        var rosterManualExpected=rosterSession.ForkForDiagnostics().Advance(new[]{step});
        var rosterManual=rosterPlayer.AdvanceWithReceipt();
        Assert.Equal(SuefProvincialExpansionTurnStatus.ExplicitOrders,rosterManual.Expansion!.Status);
        Assert.Null(rosterManual.ScheduledExpansion!.Selected);
        Assert.Equal(rosterSecond.ScheduledExpansion.Next,rosterManual.ScheduledExpansion.Next);
        Assert.Equal(rosterManualExpected.Hash,rosterManual.Publication.Hash);
        Assert.Equal(4,rosterSession.Accepted.Count);
        rosterPlayer.ConfigureCollectiveProvincialExpansion(null);
        Assert.Null(rosterPlayer.CaptureContinuation().Expansion);
        Assert.Null(rosterPlayer.CaptureContinuation().ExpansionRoster);
        Assert.Same(accepted,session.LatestAccepted);

        var automaticTurn=session.ForkForDiagnostics();
        var automaticReceipt=automaticTurn.AdvanceWithProvincialExpansionTurn(discoveryPolicy,enabled,
            100,0,0,0L,2,2L,2_000_000L,Array.Empty<SuefFounderStep>());
        Assert.Equal(SuefProvincialExpansionTurnStatus.Ranked,automaticReceipt.Status);
        Assert.NotNull(automaticReceipt.Ranking);
        Assert.Equal(comparison.Stay.Turns[0].Hash,automaticReceipt.Publication.Hash);
        Assert.Null(automaticReceipt.Automation);
        Assert.Null(automaticReceipt.Commitment);
        Assert.Same(accepted,session.LatestAccepted);
        var deniedSession=session.ForkForDiagnostics();
        var denied=deniedSession.AdvanceWithProvincialExpansionInvestment(discoveryPolicy,step,
            founder.Id,productiveTarget,1UL,1UL,BigInteger.Zero,19);
        Assert.Equal(SuefProvincialExpansionStrategy.Stay,denied.Strategy);
        Assert.Equal(SuefProvincialExpansionInvestmentStatus.BudgetExceeded,denied.Review.Status);
        Assert.Equal(comparison.Stay.Turns[0].Hash,denied.Publication.Hash);
        var deferred=deniedSession.ContinueProvincialExpansionInvestment(denied,denied.Publication,true);
        Assert.Equal(SuefProvincialExpansionContinuationStatus.Deferred,deferred.Status);
        Assert.Null(deferred.Publication);
        var complete=deniedSession.ContinueProvincialExpansionInvestment(denied,denied.Publication);
        Assert.Equal(SuefProvincialExpansionContinuationStatus.Complete,complete.Status);
        Assert.Null(complete.Publication);
        Assert.Same(denied.Publication,deniedSession.LatestAccepted);
        var completedTurn=deniedSession.AdvanceWithProvincialExpansionTurn(discoveryPolicy,enabled,
            100,0,0,0L,2,2L,2_000_000L,Array.Empty<SuefFounderStep>(),
            commitment:new SuefProvincialExpansionCommitment(denied,denied.Publication));
        Assert.Equal(SuefProvincialExpansionTurnStatus.Ranked,completedTurn.Status);
        Assert.Null(completedTurn.Commitment);
        Assert.NotNull(completedTurn.Ranking);
        Assert.Same(completedTurn.Publication,deniedSession.LatestAccepted);
        Assert.Throws<InvalidOperationException>(()=>session.ContinueProvincialExpansionInvestment(denied,accepted));
        Assert.Same(accepted,session.LatestAccepted);
        Assert.Equal(comparison.CrossingDurationMicro,preview.CrossingDurationMicro);
        if(SuefProvincialEconomicExpansion.CanArriveWithin(preview.CrossingDurationMicro,4))
            Assert.Contains(discovered.Candidates,c=>c.Step==step && c.CrossingDurationMicro==preview.CrossingDurationMicro);
        if(SuefProvincialEconomicExpansion.CanArriveWithin(preview.CrossingDurationMicro,4))
        {
            var pathPolicy=new SuefProvincialEconomicExpansionPolicy(owner,founder.CellId,4,BigInteger.Zero);
            Assert.ThrowsAny<InvalidOperationException>(()=>session.CaptureProvincialExpansionPaths(pathPolicy,step,1,100L,1_000_000L));
            var paths=session.CaptureProvincialExpansionPaths(pathPolicy,step,2,2L,1_000_000L);
            Assert.Contains(target,paths.Nodes);
            Assert.Contains((owner,target),paths.Origins);
            Assert.Contains((owner,origin),paths.Origins);
            Assert.Equal(2L,paths.PairCount);
            Assert.Equal(step,paths.ConditionalExpansion);
            Assert.Throws<InvalidOperationException>(()=>paths.Read(session));
            var rates=paths.Read(session,expectedExpansion:step);
            Assert.Contains((owner,origin,target),rates.Keys);
            Assert.Contains((owner,target,origin),rates.Keys);
            Assert.Throws<InvalidOperationException>(()=>paths.Read(session.ForkForDiagnostics(),expectedExpansion:step));
            var baseline=session.CaptureMultiOwnerTerritorialPaths(2,2L,1_000_000L);
            Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.CompareExpansion(
                session,baseline,paths,step,3,6L));
            Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerTerritorialBaseline.CompareExpansion(
                session,baseline,paths,step,4,5L));
            var market=SuefMultiOwnerTerritorialBaseline.CompareExpansion(session,baseline,paths,step,4,6L);
            Assert.Equal(4,market.QuoteCount);
            Assert.Equal(6L,market.BuyerCheckBound);
            Assert.InRange(market.BuyerChecks,0L,6L);
            Assert.Contains(market.Expanded.Inputs.DemandByCivilization,d=>d.Tile==target && d.Owner==owner);
            Assert.DoesNotContain(market.Stay.Inputs.DemandByCivilization,d=>d.Tile==target);
            Assert.Equal(market.Expanded.OperatingResultsScaled[owner]-market.Stay.OperatingResultsScaled[owner],
                market.OperatingGainScaled);
            var economic=session.ScreenProvincialExpansion(pathPolicy,step,baseline,paths,4,6L);
            Assert.NotNull(economic.Market);
            Assert.Equal(market.OperatingGainScaled,economic.Market!.OperatingGainScaled);
            var opportunity=BigInteger.Max(BigInteger.Zero,market.Stay.OperatingResultsScaled[owner])/2;
            Assert.Equal(SuefProvincialEconomicExpansion.TimeAdjustedScore(market.OperatingGainScaled,
                opportunity,preview.CrossingDurationMicro,4),economic.ScoreScaled);
            Assert.Equal(market.IntroducesOwnZeroH?SuefProvincialExpansionScreenStatus.NutritionRisk:
                economic.ScoreScaled>BigInteger.Zero?SuefProvincialExpansionScreenStatus.Promising:
                    SuefProvincialExpansionScreenStatus.LowPriority,economic.Status);
            var ranking=session.RankProvincialExpansion(pathPolicy,100,1,4,6L,2,2L,2_000_000L);
            Assert.Single(ranking.Alternatives);
            Assert.Equal(4,ranking.QuoteBoundUsed);
            Assert.Equal(6L,ranking.BuyerCheckBoundUsed);
            Assert.Equal(2,ranking.PathCaptures);
            Assert.InRange(ranking.PathPairs,0L,2L);
            Assert.InRange(ranking.GraphLocations,1L,2_000_000L);
            Assert.Equal(discovered.Candidates[0],ranking.Alternatives[0].Candidate);
            var zeroDiscovery=session.RankProvincialExpansion(pathPolicy,0,1,4,6L,2,2L,2_000_000L);
            Assert.True(zeroDiscovery.Discovery.Truncated);
            Assert.True(zeroDiscovery.BudgetLimited);
            Assert.Equal(0,zeroDiscovery.PathCaptures);
            var zeroBuyers=session.RankProvincialExpansion(pathPolicy,100,1,4,0L,2,2L,2_000_000L);
            Assert.True(zeroBuyers.BudgetLimited);
            Assert.Equal(0,zeroBuyers.PathCaptures);
            var noBudget=session.RankProvincialExpansion(pathPolicy,100,1,0,6L,2,2L,2_000_000L);
            Assert.True(noBudget.BudgetLimited);
            Assert.Empty(noBudget.Alternatives);
            Assert.Equal(0,noBudget.PathCaptures);
            var executionSession=session.ForkForDiagnostics();
            var executed=executionSession.AdvanceWithRankedProvincialExpansion(pathPolicy,100,1,4,6L,2,2L,2_000_000L);
            Assert.Equal(ranking.Alternatives.ToArray(),executed.Ranking.Alternatives.ToArray());
            if(ranking.Preferred is { } preferred)
            {
                var expected=session.ForkForDiagnostics().AdvanceWithScreenedProvincialEconomicExpansion(pathPolicy,preferred);
                Assert.Equal(expected.Status,executed.Execution.Status);
                Assert.Equal(expected.Publication.Hash,executed.Execution.Publication.Hash);
                Assert.NotNull(executed.Execution.Comparison);

                var candidateWorker=session.Current.Workers.Workers.Single(w=>w.Id==preferred.Worker);
                var investmentBuilder=session.Current.Workers.Workers.Single(w=>w.Owner==preferred.Owner &&
                    w.Id!=preferred.Worker && w.TacticalTileId==preferred.Origin);
                var investmentTarget=FoundationTerritorialProductionPolicy.Target(preferred.Target,
                    candidateWorker.Occupation!.Value,candidateWorker.Commodity);
                var investmentPermission=new SuefProvincialInvestmentPolicy(owner,new[]{
                    new SuefProvincialInvestmentPermission(founder.CellId,true,true,2UL)},2UL,0UL);
                var plan=new SuefProvincialExpansionInvestmentPlan(preferred,investmentBuilder.Id,
                    investmentTarget,1UL,1UL,20);
                var directInvestment=session.ForkForDiagnostics().AdvanceWithPermittedProvincialExpansion(
                    pathPolicy,enabled,investmentPermission,preferred,investmentBuilder.Id,investmentTarget,
                    1UL,1UL,20);
                var integratedInvestment=session.ForkForDiagnostics().AdvanceWithProvincialExpansionTurn(
                    pathPolicy,enabled,100,1,4,6L,2,2L,2_000_000L,Array.Empty<SuefFounderStep>(),
                    investmentPolicy:investmentPermission,investmentPlan:plan);
                Assert.Equal(SuefProvincialExpansionTurnStatus.Ranked,integratedInvestment.Status);
                Assert.NotNull(integratedInvestment.Automation);
                Assert.Equal(directInvestment.Status,integratedInvestment.Automation!.Status);
                var autoPlan=session.DiscoverProvincialExpansionInvestmentPlan(pathPolicy,preferred,sizes);
                if(autoPlan is not null)
                {
                    Assert.Equal(plan,autoPlan);
                    var derived=session.ForkForDiagnostics().AdvanceWithProvincialExpansionTurn(
                        pathPolicy,enabled,100,1,4,6L,2,2L,2_000_000L,Array.Empty<SuefFounderStep>(),
                        investmentPolicy:investmentPermission,investmentSizes:sizes);
                    Assert.Equal(integratedInvestment.Publication.Hash,derived.Publication.Hash);
                    Assert.Equal(integratedInvestment.Automation.Status,derived.Automation!.Status);
                    Assert.Equal(integratedInvestment.Commitment is not null,derived.Commitment is not null);
                }
                if(directInvestment.Investment is { } selected)
                {
                    Assert.Equal(selected.Publication.Hash,integratedInvestment.Publication.Hash);
                    bool fundedStrategy=selected.Strategy is SuefProvincialExpansionStrategy.Logistics or
                        SuefProvincialExpansionStrategy.Productive or SuefProvincialExpansionStrategy.Combined;
                    Assert.Equal(fundedStrategy,integratedInvestment.Commitment is not null);
                }
                else
                {
                    Assert.NotNull(directInvestment.Bare);
                    Assert.Equal(directInvestment.Bare!.Publication.Hash,integratedInvestment.Publication.Hash);
                    Assert.Null(integratedInvestment.Commitment);
                }
            }
            else
            {
                Assert.Equal(SuefProvincialEconomicExpansionStatus.NoPreferredCandidate,executed.Execution.Status);
                Assert.Null(executed.Execution.Comparison);
                Assert.Null(executed.Execution.Submitted);
                Assert.Equal(comparison.Stay.Turns[0].Hash,executed.Execution.Publication.Hash);
            }
            Assert.Same(executionSession.LatestAccepted,executed.Execution.Publication);
            Assert.Same(accepted,session.LatestAccepted);
        }
        var budgetSession=session.ForkForDiagnostics();
        var budgetExecution=budgetSession.AdvanceWithRankedProvincialExpansion(discoveryPolicy,100,0,0,0L,2,2L,2_000_000L);
        Assert.Equal(SuefProvincialEconomicExpansionStatus.NoPreferredCandidate,budgetExecution.Execution.Status);
        Assert.Null(budgetExecution.Execution.Comparison);
        Assert.Null(budgetExecution.Execution.Submitted);
        Assert.Equal(0,budgetExecution.Ranking.PathCaptures);
        Assert.Equal(comparison.Stay.Turns[0].Hash,budgetExecution.Execution.Publication.Hash);
        Assert.Same(accepted,session.LatestAccepted);
        var review=session.ForkForDiagnostics();
        var policy=new SuefProvincialEconomicExpansionPolicy(owner,founder.CellId,4,BigInteger.Zero);
        var receipt=review.AdvanceWithProvincialEconomicExpansion(policy,step);

        var screened=session.ForkForDiagnostics();
        var screenedReceipt=screened.AdvanceWithScreenedProvincialEconomicExpansion(policy,step);
        if(SuefProvincialEconomicExpansion.CanArriveWithin(comparison.CrossingDurationMicro,4))
        {
            Assert.Equal(receipt.Status,screenedReceipt.Status);
            Assert.Equal(receipt.Publication.Hash,screenedReceipt.Publication.Hash);
            Assert.NotNull(screenedReceipt.Comparison);
        }
        else
        {
            Assert.Equal(SuefProvincialEconomicExpansionStatus.TravelBeyondHorizon,screenedReceipt.Status);
            Assert.Null(screenedReceipt.Comparison);
            Assert.Equal(comparison.Stay.Turns[0].Hash,screenedReceipt.Publication.Hash);
        }

        bool qualifies=comparison.Arrived &&
            SuefProvincialEconomicExpansion.Qualifies(true,comparison.IncrementalOperatingResultScaled,
                comparison.IncrementalClosingCashScaled,BigInteger.Zero);
        if(qualifies)Assert.Equal(step,receipt.Submitted);
        else Assert.Null(receipt.Submitted);
        if(receipt.Status==SuefProvincialEconomicExpansionStatus.Submitted)
            Assert.Equal(comparison.Expand.Turns[0].Hash,receipt.Publication.Hash);
        else
            Assert.Equal(comparison.Stay.Turns[0].Hash,receipt.Publication.Hash);

        var otherProvince=geography.Boards.Keys.First(p=>p!=founder.CellId);
        var invalid=new SuefProvincialEconomicExpansionPolicy(owner,otherProvince,4,BigInteger.Zero);
        var untouched=session.ForkForDiagnostics();
        Assert.Throws<ArgumentException>(()=>untouched.AdvanceWithProvincialEconomicExpansion(invalid,step));
        Assert.Same(session.Current,untouched.Current);

        Assert.Throws<ArgumentException>(()=>untouched.AdvanceWithScreenedProvincialEconomicExpansion(invalid,step));
        Assert.Same(session.Current,untouched.Current);
        Assert.True(SuefProvincialEconomicExpansion.CanArriveWithin(4_000_000UL,4));
        Assert.False(SuefProvincialEconomicExpansion.CanArriveWithin(4_000_001UL,4));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefProvincialEconomicExpansion.CanArriveWithin(1,0));
        Assert.Equal(new BigInteger(25),SuefProvincialEconomicExpansion.TimeAdjustedScore(10,10,750_000UL,4));
        Assert.Equal(new BigInteger(-40),SuefProvincialEconomicExpansion.TimeAdjustedScore(10,10,4_000_000UL,4));
        Assert.Equal(new BigInteger(-4),SuefProvincialEconomicExpansion.TimeAdjustedScore(-1,0,0UL,4));
        Assert.Throws<ArgumentException>(()=>SuefProvincialEconomicExpansion.TimeAdjustedScore(10,10,4_000_001UL,4));
        Assert.Equal(SuefProvincialExpansionInvestmentStatus.Promising,
            SuefProvincialEconomicExpansion.EvaluateInvestment(true,true,10,8,3,1));
        Assert.Equal(SuefProvincialExpansionInvestmentStatus.NoImprovement,
            SuefProvincialEconomicExpansion.EvaluateInvestment(true,true,10,8,1,1));
        Assert.Equal(SuefProvincialExpansionInvestmentStatus.Incomplete,
            SuefProvincialEconomicExpansion.EvaluateInvestment(true,false,10,8,3,1));
        Assert.Equal(SuefProvincialExpansionInvestmentStatus.Promising,
            SuefProvincialEconomicExpansion.EvaluateCombinedInvestment(true,true,true,20,15,10,5,4,1));
        Assert.Equal(SuefProvincialExpansionInvestmentStatus.NoImprovement,
            SuefProvincialEconomicExpansion.EvaluateCombinedInvestment(true,true,true,20,15,10,1,4,1));
        Assert.Equal(SuefProvincialExpansionInvestmentStatus.NoImprovement,
            SuefProvincialEconomicExpansion.EvaluateCombinedInvestment(true,true,true,20,15,10,5,0,1));
        Assert.Equal(SuefProvincialExpansionInvestmentStatus.Incomplete,
            SuefProvincialEconomicExpansion.EvaluateCombinedInvestment(true,true,false,20,15,10,5,4,1));
        Assert.Equal(SuefProvincialExpansionStrategy.Productive,
            SuefProvincialEconomicExpansion.SelectInvestmentStrategy(1,true,5,5,true,10,8,3,true,12,10,5,false,20));
        Assert.Equal(SuefProvincialExpansionStrategy.Combined,
            SuefProvincialEconomicExpansion.SelectInvestmentStrategy(1,true,5,5,true,10,8,3,true,12,10,5,true,20));
        Assert.Equal(SuefProvincialExpansionStrategy.Stay,
            SuefProvincialEconomicExpansion.SelectInvestmentStrategy(1,false,5,5,false,10,8,3,false,12,10,5,false,20));
        Assert.True(SuefProvincialEconomicExpansion.Qualifies(true,2,2,1));
        Assert.False(SuefProvincialEconomicExpansion.Qualifies(true,1,2,1));
        Assert.False(SuefProvincialEconomicExpansion.Qualifies(false,2,2,1));
    }
}
