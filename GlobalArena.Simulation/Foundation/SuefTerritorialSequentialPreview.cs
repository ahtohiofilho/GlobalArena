using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTerritorialSequentialStep(PhysicalWorkerId Worker,PhysicalTacticalTileId Node,
    SuefTerritorialSelectionReading Selection,BigInteger BeforeScaled,BigInteger AfterScaled);
internal sealed record SuefTerritorialSequentialReading(ulong SourceCycle,
    IReadOnlyList<SuefTerritorialSequentialStep> Steps,IReadOnlyList<SuefLocalOccupationOrder> ProposedOrders,
    int QuoteCount,long Lots,long ReservedLots);

internal sealed record SuefTerritorialNetworkPlan(ulong SourceCycle,
    IReadOnlyList<SuefTerritorialSequentialStep> Steps,IReadOnlyList<SuefLocalOccupationOrder> ProposedOrders,
    int QuoteCount,long Lots,long BuyerChecks,long ReservedBuyerChecks);

// One detached pass, idle first then stable worker identity. Every accepted
// occupation changes the next worker's baseline in the same opening.
// No canonical state edits, turn advances or automatic order submission.
internal static class SuefTerritorialSequentialPreview
{
    internal static SuefTerritorialSequentialReading Plan(SuefConsecutiveEconomicSession session,
        CivilizationId owner,IReadOnlyList<PhysicalWorkerId> candidates,int maxQuotes,long maxLots,
        BigInteger marginScaled)
    {
        var plan=PlanCore(session,owner,candidates,maxQuotes,maxLots,marginScaled,null);
        return new(plan.SourceCycle,plan.Steps,plan.ProposedOrders,plan.QuoteCount,plan.Lots,plan.ReservedBuyerChecks);
    }

    internal static SuefTerritorialNetworkPlan PlanNetwork(SuefConsecutiveEconomicSession session,
        SuefTerritorialPathMatrix paths,CivilizationId owner,IReadOnlyList<PhysicalWorkerId> candidates,
        int maxQuotes,long maxBuyerChecks,BigInteger marginScaled)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _=paths.Read(session,owner);
        return PlanCore(session,owner,candidates,maxQuotes,maxBuyerChecks,marginScaled,paths);
    }

    private static SuefTerritorialNetworkPlan PlanCore(SuefConsecutiveEconomicSession session,
        CivilizationId owner,IReadOnlyList<PhysicalWorkerId> candidates,int maxQuotes,long maxWork,
        BigInteger marginScaled,SuefTerritorialPathMatrix? paths)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(candidates);
        if(candidates.Count==0 || candidates.Distinct().Count()!=candidates.Count ||
            maxQuotes<=0 || maxWork<=0 || marginScaled.Sign<0)
            throw new ArgumentException("Require unique candidates and explicit positive work budgets.");
        var opening=session.Current;
        var prior=session.LatestAccepted??throw new InvalidOperationException("Require accepted opening.");
        var people=opening.Workers.Workers.ToDictionary(w=>w.Id);
        if(candidates.Any(id=>!people.TryGetValue(id,out var w) || w.Owner!=owner || !w.TacticalTileId.HasValue ||
            w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            throw new ArgumentException("Require own stationary candidates.");
        var ordered=candidates.Select(id=>people[id]).OrderBy(w=>w.Activity==PhysicalWorkerActivity.Other?0:1)
            .ThenBy(w=>w.Id.Value).ToArray();
        var planned=new Dictionary<PhysicalWorkerId,CommodityId>();
        var orders=new List<SuefLocalOccupationOrder>();
        var steps=new List<SuefTerritorialSequentialStep>();
        int quotes=0;
        long lots=0,work=0,reserved=0;
        foreach(var w in ordered)
        {
            var node=w.TacticalTileId!.Value;
            // Debit a conservative allowance for each full evaluation;
            // the network counter is buyer checks, not physical shipments.
            SuefTerritorialSelectionReading decision;
            BigInteger before;
            long actual,bound;
            if(paths is null)
            {
                var evidence=SuefTerritorialBilateralPreview.Compare(session,owner,node,w.Id,
                    maxQuotes-quotes,maxWork-reserved,planned);
                decision=SuefTerritorialSelectionPreview.Select(evidence,marginScaled);
                before=evidence.Options[0].TwoCloseResultScaled;
                actual=evidence.Lots;bound=evidence.LotBound;
            }
            else
            {
                var evidence=SuefTerritorialNetworkPreview.Compare(session,paths,owner,node,w.Id,
                    maxQuotes-quotes,maxWork-reserved,planned);
                decision=SuefTerritorialSelectionPreview.Select(evidence,marginScaled);
                before=evidence.Options[0].TwoCloseResultScaled;
                actual=evidence.BuyerChecks;bound=evidence.BuyerCheckBound;
            }
            quotes=checked(quotes+decision.QuoteCount);
            lots=checked(lots+decision.Lots);
            work=checked(work+actual);
            reserved=checked(reserved+bound);
            if(steps.Count>0 && before!=steps[^1].AfterScaled)
                throw new InvalidOperationException("Sequential baseline did not preserve the prior projected result.");
            var after=before+decision.GainScaled;
            if(decision.Status==SuefTerritorialSelectionStatus.ConditionalSwitch)
            {
                var item=decision.Candidate!.Value;
                planned.Add(w.Id,item);
                orders.Add(new(owner,w.Id,node,SuefLocalGrowthSurplus.Role(item),item));
            }
            steps.Add(new(w.Id,node,decision,before,after));
        }
        if(quotes>maxQuotes || reserved>maxWork || work>reserved ||
            !ReferenceEquals(opening,session.Current) || !ReferenceEquals(prior,session.LatestAccepted))
            throw new InvalidOperationException("Sequential preview violated budget or opening identity.");
        return new(opening.Revision,steps.AsReadOnly(),orders.AsReadOnly(),quotes,lots,work,reserved);
    }
}
