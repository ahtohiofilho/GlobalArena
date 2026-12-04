using GlobalArena.Runtime;
using GlobalArena.Runtime.PersistentOrders;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Explicit experimental opt-in, no default installation or demographic
// purchase policy. Ordinary automatic production and births remain native.
internal sealed class FoundationPersistentIntegratedEconomicAiPolicy : FoundationPersistentEconomicAiPolicy
{
    private readonly FoundationAiStrategicPreference _preference;
    internal FoundationPersistentIntegratedEconomicAiPolicy(FoundationAiStrategicPreference preference)
        => _preference=preference??throw new ArgumentNullException(nameof(preference));

    internal override bool RequiresStrategicEstimates=>true;
    // Retain the ordinary quote authorizations at the host boundary.
    internal override bool RequiresExpansionCandidates=>true;
    internal override bool RequiresInvestmentCandidates=>true;
    internal override bool RequiresProductiveCandidates=>true;

    public override IReadOnlyList<FoundationPersistentOrderEdit> PlanPersistent(FoundationPersistentAiView view)
        => PlanStrategicTurn(view).Edits;
    public override FoundationAiFundingIntent? PlanFunding(FoundationPersistentAiView view)
        => PlanStrategicTurn(view).Funding;

    internal override (IReadOnlyList<FoundationPersistentOrderEdit> Edits,FoundationAiFundingIntent? Funding,
        FoundationAiProductiveFundingIntent? Productive) PlanStrategicTurn(FoundationPersistentAiView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var empty=Array.Empty<FoundationPersistentOrderEdit>();
        if(!view.DefaultAutomaticBase || !view.AutomaticBaseAvailable || view.OwnCashScaled is not { } cash)
            return (empty,null,null);
        var available=view.Workers.Where(w=>!w.Crossing && w.Activity!=PhysicalWorkerActivity.Traveling &&
            w.Queue.Orders.Count==0 && w.Queue.BaseActivity?.Mode!=FoundationWorkerBaseMode.Manual)
            .GroupBy(w=>w.Node).ToDictionary(g=>g.Key,g=>g.OrderBy(w=>w.Id.Value).ToArray());
        var occupied=view.Workers.Select(w=>w.Node).ToHashSet();
        var reserved=view.Workers.SelectMany(w=>w.Queue.Orders)
            .Where(o=>o.Kind==FoundationWorkerOrderKind.Move && o.Destination.HasValue)
            .Select(o=>o.Destination!.Value).ToHashSet();
        bool HasBuilders(PhysicalTacticalTileId node)=>available.TryGetValue(node,out var local)&&local.Length>=3;
        bool Authorized(FoundationAiStrategicCandidate candidate)
        {
            if(candidate.Expansion is { } e)
                return !e.Edge.IsNaval && !occupied.Contains(e.Edge.Destination) && !reserved.Contains(e.Edge.Destination) &&
                    view.AdjacentOpportunities.Contains(e.Edge) && HasBuilders(e.Edge.Source) &&
                    available[e.Edge.Source].Any(w=>w.Id==e.Worker);
            if(candidate.Logistics is { } l)
                return view.FundingAvailable && view.InvestmentOpportunities.Contains(l.Candidate) && HasBuilders(l.Candidate.Source);
            if(candidate.Productive is { } p)
                return view.FundingAvailable && view.ProductiveOpportunities.Contains(p.Candidate) && HasBuilders(p.Candidate.Target.Node);
            return false;
        }
        var inventory=view.StrategicCandidates.Where(Authorized).ToArray();
        var best=FoundationAiStrategicComparison.Decide(inventory,_preference,cash).Selected?.Candidate;
        if(best?.Expansion is { } move)
            return (Array.AsReadOnly(new[]{new FoundationPersistentOrderEdit(view.Owner,move.Worker,
                FoundationPersistentOrderEditKind.Insert,Index:0,
                OrderKind:FoundationWorkerOrderKind.Move,Destination:move.Edge.Destination)}),null,null);
        if(best?.Logistics is { } road)
            return (empty,new FoundationAiFundingIntent(road.Candidate.Edge,road.Candidate.MoneyMicro,
                Array.AsReadOnly(new[]{new FoundationFundedWorkerInsertion(available[road.Candidate.Source][^1].Id,0)})),null);
        if(best?.Productive is { } capital)
            return (empty,null,new FoundationAiProductiveFundingIntent(capital.Candidate.Target,capital.Candidate.MoneyMicro,
                Array.AsReadOnly(new[]{new FoundationFundedWorkerInsertion(available[capital.Candidate.Target.Node][^1].Id,0)})));
        return (empty,null,null);
    }
}
