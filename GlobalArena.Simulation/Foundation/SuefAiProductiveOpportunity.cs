using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefAiProductiveCandidate(SuefProductiveFundingOrder Funding,
    PhysicalWorkerId Builder,ulong RequiredWorkMicro,FoundationEconomicOpportunityScore Score);

/// <summary>Bounded same-node, one-worker, one-turn construction alternative.
/// Uses the established capital response and local marginal receipt proxy.
/// No hypothetical treasury, project reservation, market solve or foreign
/// production estimate. The amount and candidate budget are explicit inputs.</summary>
internal static class SuefAiProductiveOpportunity
{
    internal static SuefAiProductiveCandidate? FindBest(WorldState state,SuefFirstEconomicPublication previous,
        SuefBoundNaturalLogistics provider,FoundationActivityCommodityDemandPolicy demand,
        CivilizationId owner,ulong horizon,BigInteger reserve,ulong money,int maxChecks)
    {
        if(money==0UL || maxChecks<=0 || provider.PrimaryProduction is not { Minerals:null } primary ||
            provider.Policy.ConstructionMoneyMicroPerWholeWork is not { } rate || money>rate ||
            !provider.AutomaticIdleAllocation ||
            state.EdgeTravels.Pending.Any(p=>p.Owner==owner) || !ReferenceEquals(previous.State,state) ||
            state.Treasury.Get(owner).CashScaled-reserve<GlobalArenaMoneyScale.FromMoneyMicro(money))
            return null;
        var intensity=new Dictionary<CommodityId,ulong>();
        foreach(var item in demand.Commodities)
        {
            var values=Enum.GetValues<FoundationPhysicalDemandProfile>()
                .Select(p=>demand.IntensityMicroPerWorker(p,item)).Distinct().ToArray();
            if(values.Length!=1 || values[0]==0UL) return null;
            intensity.Add(item,values[0]);
        }
        primary.Require(state,demand);
        var ledger=state.ProductiveInfrastructure.IsInitialized?state.ProductiveInfrastructure:
            FoundationProductiveInfrastructureRuntimeState.CreateEmpty(primary.CapitalReferences());
        var signals=SuefMarketSignals.From(previous.Witness.Demand,previous.Witness.Supply,previous.Witness.Lines);
        var work=FoundationConstructionWorkPolicy.RequiredWorkMicro(money,rate);
        const ulong whole=1_000_000UL;
        var residents=state.Workers.Workers.Where(w=>w.TacticalTileId.HasValue)
            .ToLookup(w=>w.TacticalTileId!.Value);
        var nodes=state.Workers.Workers.Where(w=>w.Owner==owner && w.TacticalTileId.HasValue &&
            w.Activity==PhysicalWorkerActivity.Producing).Select(w=>w.TacticalTileId!.Value)
            .Distinct().OrderBy(n=>n.FineStrategicCellId.Value).ToArray();
        if(nodes.Length==0) return null;
        int offset=(int)(state.Revision%(ulong)nodes.Length),checks=0;
        SuefAiProductiveCandidate? best=null;
        foreach(var node in nodes.Skip(offset).Concat(nodes.Take(offset)))
        {
            var people=residents[node].OrderBy(w=>w.Id.Value).ToArray();
            if(people.Any(w=>w.Owner!=owner || w.Activity!=PhysicalWorkerActivity.Producing)) continue;
            var supply=new Dictionary<CommodityId,ulong>();
            var needs=new Dictionary<CommodityId,ulong>();
            foreach(var w in people)
            {
                foreach(var p in intensity)
                    needs[p.Key]=checked(needs.GetValueOrDefault(p.Key)+(ulong)((UInt128)w.DemandMultiplierMicro*p.Value/whole));
                ulong goods=FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(state,w,
                    primary.QuoteWithCapital(state,owner,node,w.Occupation!.Value,w.Commodity).WholeTurnOutput,whole);
                supply[w.Commodity]=checked(supply.GetValueOrDefault(w.Commodity)+goods);
            }
            ulong Effective(PhysicalWorkerRuntimeRecord w,ulong technical,ulong duration=whole)=>
                FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(state,w,technical,duration);
            BigInteger Receipt(CommodityId item,ulong quantity)=>signals.Adjust(owner,node,item,
                FoundationLocalBaseCalendarPlanner.LocalMarginalGross(needs[item],0UL,0UL,quantity))*
                FoundationPhysicalEconomicAccountingProposal.BasisPoints;
            foreach(var group in people.GroupBy(w=>w.Occupation!.Value).OrderBy(g=>g.Key))
            {
                if(checks++>=maxChecks) return best;
                var activity=group.Key switch {
                    PhysicalWorkerOccupation.Agriculture=>FoundationProductiveActivity.Agriculture,
                    PhysicalWorkerOccupation.Forestry=>FoundationProductiveActivity.Forestry,
                    PhysicalWorkerOccupation.Mining=>FoundationProductiveActivity.Mining,
                    _=>throw new InvalidOperationException("Invalid primary producer.") };
                var target=new FoundationProductiveTarget(node,activity);
                var capital=ledger.Read(target);
                if(capital.PendingCapitalMoneyMicro!=0UL ||
                    (capital.ReservedOwner.HasValue && capital.ReservedOwner!=owner) ||
                    ulong.MaxValue-capital.ActivatedCapitalMoneyMicro<money) continue;
                var increased=new Dictionary<CommodityId,ulong>(supply);
                foreach(var w in group)
                {
                    var before=primary.QuoteWithCapital(state,owner,node,group.Key,w.Commodity).WholeTurnOutput;
                    var natural=primary.Quote(node,group.Key,w.Commodity).WholeTurnOutput;
                    var after=FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(natural,
                        capital.ActivatedCapitalMoneyMicro+money,capital.ReferenceMoneyMicro);
                    increased[w.Commodity]=checked(increased[w.Commodity]-Effective(w,before)+Effective(w,after));
                }
                var gain=increased.Aggregate(BigInteger.Zero,(sum,p)=>sum+Receipt(p.Key,p.Value)-Receipt(p.Key,supply[p.Key]));
                if(gain.Sign<=0) continue;
                // Choose the least expensive builder among these producers,
                // with exact residual production and unchanged demand.
                PhysicalWorkerId builder=default;
                BigInteger? loss=null;
                foreach(var w in group)
                {
                    ulong technical=primary.QuoteWithCapital(state,owner,node,group.Key,w.Commodity).WholeTurnOutput;
                    ulong output=Effective(w,technical);
                    ulong residual=Effective(w,technical,whole-work);
                    var lost=Receipt(w.Commodity,supply[w.Commodity])-
                        Receipt(w.Commodity,supply[w.Commodity]-output+residual);
                    if(lost.Sign<0) continue;
                    if(loss is null || lost<loss.Value) { loss=lost; builder=w.Id; }
                }
                if(loss is null) continue;
                // Production reads opening capital; even a partial-turn
                // completion first benefits the following turn.
                var quote=new FoundationEconomicOpportunityQuote(FoundationEconomicOpportunityKind.ProductiveCapital,
                    checked(node.FineStrategicCellId.Value*4UL+(ulong)activity),whole,
                    GlobalArenaMoneyScale.FromMoneyMicro(money),loss.Value,gain);
                var score=FoundationEconomicOpportunityComparison.Evaluate(quote,horizon);
                if(score.IncrementalMoneyNumerator.Sign>0 &&
                    (best is null || score.IncrementalMoneyNumerator>best.Score.IncrementalMoneyNumerator))
                    best=new(new(owner,target,money),builder,work,score);
            }
        }
        return best;
    }
}
