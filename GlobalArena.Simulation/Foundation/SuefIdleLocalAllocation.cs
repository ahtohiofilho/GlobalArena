using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Bounded opening-node proxy for idle workers and explicitly triggered
// stationary producer reassessment. Same native local marginal gross law;
// no extra market solver, migration or override of explicit work.
internal static class SuefIdleLocalAllocation
{
    internal static IReadOnlyList<SuefLocalOccupationOrder> Plan(WorldState opening,
        SuefPrimaryProduction primary,FoundationActivityCommodityDemandPolicy demand,
        IReadOnlySet<PhysicalWorkerId> excluded,bool reassessActive=false,
        IReadOnlySet<PhysicalTacticalTileId>? affectedNodes=null,SuefMarketSignals? marketSignals=null,
        IReadOnlyList<FoundationPhysicalPresenceDemand>? installed=null,
        SuefFirstEconomicPublication? nutritionPrior=null,long? nutritionBudget=null)
    {
        primary.Require(opening,demand);
        var people=opening.Workers.Workers;
        var candidates=people.Where(w=>(w.Activity==PhysicalWorkerActivity.Other ||
            ((reassessActive || (w.TacticalTileId is { } node && affectedNodes?.Contains(node)==true)) &&
                w.Activity==PhysicalWorkerActivity.Producing)) &&
            w.TacticalTileId.HasValue && !excluded.Contains(w.Id)).OrderBy(w=>w.Id.Value).ToArray();
        if(candidates.Length==0) return Array.Empty<SuefLocalOccupationOrder>();
        // Same restriction as the existing marginal local experiment.
        // Never treat changed occupation-specific demand as a fixed quantity.
        var intensity=demand.Commodities.ToDictionary(item=>item,item=>
        {
            var values=Enum.GetValues<FoundationPhysicalDemandProfile>()
                .Select(p=>demand.IntensityMicroPerWorker(p,item)).Distinct().ToArray();
            if(values.Length!=1 || values[0]==0UL)
                throw new InvalidOperationException("Automatic local marginal allocation requires positive occupation-independent demand.");
            return values[0];
        });
        var nodes=candidates.Select(w=>w.TacticalTileId!.Value).ToHashSet();
        var localDemand=new Dictionary<(PhysicalTacticalTileId,CommodityId),ulong>();
        foreach(var row in installed??Array.Empty<FoundationPhysicalPresenceDemand>())
        {
            if(!nodes.Contains(row.Node)) continue;
            var key=(row.Node,row.Commodity);
            localDemand[key]=checked(localDemand.GetValueOrDefault(key)+row.DemandMicro);
        }
        var total=new Dictionary<(PhysicalTacticalTileId,CommodityId),ulong>();
        var own=new Dictionary<(CivilizationId,PhysicalTacticalTileId,CommodityId),ulong>();
        void Reserve(CivilizationId owner,PhysicalTacticalTileId node,CommodityId item,ulong goods)
        {
            var key=(node,item); var ownerKey=(owner,node,item);
            total[key]=checked(total.GetValueOrDefault(key)+goods);
            own[ownerKey]=checked(own.GetValueOrDefault(ownerKey)+goods);
        }
        void Release(CivilizationId owner,PhysicalTacticalTileId node,CommodityId item,ulong goods)
        {
            var key=(node,item); var ownerKey=(owner,node,item);
            total[key]=checked(total.GetValueOrDefault(key)-goods);
            own[ownerKey]=checked(own.GetValueOrDefault(ownerKey)-goods);
        }
        BigInteger Marginal(CivilizationId owner,PhysicalTacticalTileId node,CommodityId item,ulong goods)
        {
            var local=FoundationLocalBaseCalendarPlanner.LocalMarginalGross(localDemand.GetValueOrDefault((node,item)),
                total.GetValueOrDefault((node,item)),own.GetValueOrDefault((owner,node,item)),goods);
            return marketSignals?.Adjust(owner,node,item,local) ?? local;
        }
        // Only stationary opening people at relevant nodes. Excluded moving
        // or building workers may contribute real demand later; their effort
        // is deliberately not predicted in this bounded opening proxy.
        foreach(var w in people)
        {
            if(w.TacticalTileId is not { } node || !nodes.Contains(node) || excluded.Contains(w.Id)) continue;
            foreach(var pair in intensity)
            {
                var key=(node,pair.Key);
                ulong quantity=checked((ulong)((UInt128)w.DemandMultiplierMicro*pair.Value/1_000_000U));
                localDemand[key]=checked(localDemand.GetValueOrDefault(key)+quantity);
            }
            if(w.Activity==PhysicalWorkerActivity.Producing && w.Occupation is { } occupation)
            {
                var quote=primary.QuoteWithCapital(opening,w.Owner,node,occupation,w.Commodity);
                Reserve(w.Owner,node,quote.Commodity,FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(
                    opening,w,quote.WholeTurnOutput,1_000_000UL));
            }
        }
        IEnumerable<(PhysicalWorkerOccupation Role,CommodityId Item)> options=primary.Crops.Values.Select(c=>(Role:PhysicalWorkerOccupation.Agriculture,Item:c))
            .Append((Role:PhysicalWorkerOccupation.Forestry,Item:primary.Wood))
            .Append((Role:PhysicalWorkerOccupation.Mining,Item:primary.Stone));
        if(primary.Minerals is not null)
            options=options.Concat(FoundationMineralCommodityCatalog.Commodities.Select(c=>(Role:PhysicalWorkerOccupation.Mining,Item:c)));
        var choices=options.OrderBy(c=>c.Role).ThenBy(c=>c.Item.Value).ToArray();
        var nutritionNodes=nutritionBudget is { } budget && nutritionPrior is not null?
            SuefLocalNutritionAllocation.Create(opening,primary,intensity,candidates,excluded,
                installed??Array.Empty<FoundationPhysicalPresenceDemand>(),nutritionPrior,budget):null;
        var output=new List<SuefLocalOccupationOrder>();
        // Rotate deterministic order to avoid permanent first-ID priority.
        int offset=(int)(opening.Revision%(ulong)candidates.Length);
        foreach(var w in candidates.Skip(offset).Concat(candidates.Take(offset)))
        {
            var node=w.TacticalTileId!.Value;
            if(nutritionNodes is not null && nutritionNodes.TryGetValue(node,out var localPlan))
            {
                var next=localPlan.Choose(w.Id);
                if(next is { } item && (w.Activity!=PhysicalWorkerActivity.Producing || w.Commodity!=item))
                    output.Add(new(w.Owner,w.Id,node,SuefLocalGrowthSurplus.Role(item),item));
                continue;
            }
            ulong incumbentGoods=0UL;
            BigInteger best=BigInteger.Zero;
            if(w.Activity==PhysicalWorkerActivity.Producing)
            {
                var incumbent=primary.QuoteWithCapital(opening,w.Owner,node,w.Occupation!.Value,w.Commodity);
                incumbentGoods=FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(opening,w,incumbent.WholeTurnOutput,1_000_000UL);
                Release(w.Owner,node,w.Commodity,incumbentGoods);
                // Value of restoring the removed incumbent, not its average
                // revenue. A change must beat this opportunity cost strictly.
                best=Marginal(w.Owner,node,w.Commodity,incumbentGoods);
            }
            SuefLocalOccupationOrder? selected=null; ulong selectedGoods=0UL;
            foreach(var choice in choices)
            {
                var quote=primary.QuoteWithCapital(opening,w.Owner,node,choice.Role,choice.Item);
                ulong goods=FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(opening,w,quote.WholeTurnOutput,1_000_000UL);
                if(w.Activity==PhysicalWorkerActivity.Producing && w.Occupation==choice.Role && w.Commodity==choice.Item) continue;
                if(goods==0UL) continue;
                var score=Marginal(w.Owner,node,choice.Item,goods);
                if(score>best)
                {
                    best=score; selected=new(w.Owner,w.Id,node,choice.Role,choice.Item); selectedGoods=goods;
                }
            }
            if(selected is null)
            {
                if(w.Activity==PhysicalWorkerActivity.Producing) Reserve(w.Owner,node,w.Commodity,incumbentGoods);
                continue;
            }
            output.Add(selected);
            Reserve(w.Owner,node,selected.Commodity,selectedGoods);
        }
        return Array.AsReadOnly(output.ToArray());
    }
}
