using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTerritorialSequentialStep(PhysicalWorkerId Worker,PhysicalTacticalTileId Node,
    SuefTerritorialSelectionReading Selection,BigInteger BeforeScaled,BigInteger AfterScaled);
internal sealed record SuefTerritorialSequentialReading(ulong SourceCycle,
    IReadOnlyList<SuefTerritorialSequentialStep> Steps,IReadOnlyList<SuefLocalOccupationOrder> ProposedOrders,
    int QuoteCount,long Lots,long ReservedLots);

// One detached pass, idle first then stable worker identity. Every accepted
// occupation changes the next worker's baseline in the same opening.
// No canonical state edits, turn advances or automatic order submission.
internal static class SuefTerritorialSequentialPreview
{
    internal static SuefTerritorialSequentialReading Plan(SuefConsecutiveEconomicSession session,
        CivilizationId owner,IReadOnlyList<PhysicalWorkerId> candidates,int maxQuotes,long maxLots,
        BigInteger marginScaled)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(candidates);
        if(candidates.Count==0 || candidates.Distinct().Count()!=candidates.Count ||
            maxQuotes<=0 || maxLots<=0 || marginScaled.Sign<0)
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
        long lots=0,reserved=0;
        foreach(var w in ordered)
        {
            var node=w.TacticalTileId!.Value;
            // Each call prechecks its entire remaining worst-case lot
            // allowance. Debit that bound rather than lending it twice.
            var evidence=SuefTerritorialBilateralPreview.Compare(session,owner,node,w.Id,
                maxQuotes-quotes,maxLots-reserved,planned);
            var decision=SuefTerritorialSelectionPreview.Select(evidence,marginScaled);
            quotes=checked(quotes+evidence.QuoteCount);
            lots=checked(lots+evidence.Lots);
            reserved=checked(reserved+evidence.LotBound);
            var before=evidence.Options[0].TwoCloseResultScaled;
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
        if(quotes>maxQuotes || reserved>maxLots || lots>reserved ||
            !ReferenceEquals(opening,session.Current) || !ReferenceEquals(prior,session.LatestAccepted))
            throw new InvalidOperationException("Sequential preview violated budget or opening identity.");
        return new(opening.Revision,steps.AsReadOnly(),orders.AsReadOnly(),quotes,lots,reserved);
    }
}
