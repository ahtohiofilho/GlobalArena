using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefAiLogisticsCandidate(SuefEdgeFundingOrder Funding,
    PhysicalWorkerId Builder,ulong RequiredWorkMicro,BigInteger ObservedOwnCargoMicro,
    ulong FreeRateSavingMicro,FoundationEconomicOpportunityScore Score);

/// <summary>Fixed observed own traffic proxy for one terrestrial crossing.
/// Only the native free-rate saving is counted, not speculative rerouting,
/// future tariff income, congestion relief or consolidation improvement.
/// One stationary builder, at most one turn of work; explicit budget.
/// </summary>
internal static class SuefAiLogisticsOpportunity
{
    internal static SuefAiLogisticsCandidate? FindBest(Session physical,SuefFirstEconomicPublication previous,
        SuefBoundNaturalLogistics provider,CivilizationId owner,ulong horizon,BigInteger reserve,
        ulong money,int maxChecks)
    {
        var state=physical.Current;
        if(provider.InventoryDemand is not null || money==0UL || maxChecks<=0 || provider.Policy.ConstructionMoneyMicroPerWholeWork is not { } rate ||
            money>rate || state.EdgeTravels.Pending.Any(p=>p.Owner==owner) ||
            !ReferenceEquals(previous.State,state) ||
            state.Treasury.Get(owner).CashScaled-reserve<GlobalArenaMoneyScale.FromMoneyMicro(money))
            return null;
        const ulong whole=1_000_000UL;
        var work=FoundationConstructionWorkPolicy.RequiredWorkMicro(money,rate);
        var sales=previous.Economic.Result.Market.Sales.Where(s=>s.Seller==owner).ToArray();
        var topology=provider.Geography.Surface.Source.World.PhysicalTopology;
        var traffic=new Dictionary<PhysicalTacticalEdgeId,BigInteger>();
        foreach(var sale in sales)
        foreach(var link in sale.Route.Links)
        {
            if(link.Kind!=FoundationMixedFreightLinkKind.Ground || link.GroundEdge is not { } ground) continue;
            var edge=new PhysicalTacticalEdgeId(topology.Parameters,ground);
            traffic[edge]=traffic.GetValueOrDefault(edge)+previous.Economic.Policy.Cargo.CargoMicro(sale.Commodity,sale.GoodsMicro);
        }
        var residents=state.Workers.Workers.Where(w=>w.TacticalTileId.HasValue)
            .ToLookup(w=>w.TacticalTileId!.Value);
        var gross=sales.GroupBy(s=>s.Source).ToDictionary(g=>g.Key,
            g=>g.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.GrossScaled));
        var projects=state.Constructions.Projects.Where(p=>!p.SuefRiverBank.HasValue).ToLookup(p=>p.Edge);
        SuefAiLogisticsCandidate? best=null;
        // Largest observed own cargo first; the bound counts examined
        // resources, not just successful candidates.
        foreach(var pair in traffic.OrderByDescending(p=>p.Value).ThenBy(p=>p.Key.FineStrategicEdgeId.Value).Take(maxChecks))
        {
            var edge=pair.Key;
            if(pair.Value.Sign<=0 || projects[edge].Any(p=>!p.IsActivated || p.Investor!=owner)) continue;
            var ends=topology.Edges[checked((int)edge.FineStrategicEdgeId.Value-1)].IncidentCellIds
                .Select(id=>new PhysicalTacticalTileId(topology.Parameters,id)).ToArray();
            var people=ends.SelectMany(n=>residents[n]).OrderBy(w=>w.Id.Value).ToArray();
            // Avoid competing claims by AI owners at opposite ends.
            if(people.Any(w=>w.Owner!=owner)) continue;
            var builders=people.Where(w=>w.Activity==PhysicalWorkerActivity.Producing &&
                physical.IsKnownConstructionSite(owner,edge,w.TacticalTileId)).ToArray();
            if(builders.Length==0) continue;
            var active=projects[edge].Aggregate(0UL,(sum,p)=>checked(sum+p.FundedMoneyMicro));
            if(ulong.MaxValue-active<money) continue;
            var natural=provider.NaturalStock(edge);
            ulong surviving=SuefCapitalRead.Surviving(state,new(owner,null,edge,null),active);
            var stock=natural with { CommittedInvestmentMoneyMicro=surviving };
            ulong before=FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(stock);
            ulong after=FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(stock,money);
            if(after>=before) continue;
            var gain=pair.Value*(before-after)*FoundationPhysicalEconomicAccountingProposal.BasisPoints;
            // Observed gross and cargo already include the settled H.
            // No second H multiplier or prediction of future nutrition.
            // Whole node gross is a deliberately conservative proxy for
            // a single builder's lost receipts; unchanged historic traffic
            // and prices are conditional estimates, not a new market solve.
            BigInteger Loss(PhysicalWorkerRuntimeRecord w)=>
                (gross.GetValueOrDefault(w.TacticalTileId!.Value)*work+whole-1UL)/whole;
            var builder=builders.OrderBy(Loss).ThenBy(w=>w.Id.Value).First();
            var quote=new FoundationEconomicOpportunityQuote(FoundationEconomicOpportunityKind.Logistics,
                edge.FineStrategicEdgeId.Value,whole,GlobalArenaMoneyScale.FromMoneyMicro(money),Loss(builder),gain);
            var score=FoundationEconomicOpportunityComparison.Evaluate(quote,horizon);
            if(score.IncrementalMoneyNumerator.Sign>0 &&
                (best is null || score.IncrementalMoneyNumerator>best.Score.IncrementalMoneyNumerator))
                best=new(new(owner,edge,money),builder.Id,work,pair.Value,before-after,score);
        }
        return best;
    }
}
