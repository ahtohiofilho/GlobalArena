using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Conditional local scope for the native calendar, not a market solver.
// Scope is derived from the verified prior witness and current census;
// a failed evidence/budget gate falls back to the existing gross allocator.
internal static class SuefLocalNutritionAllocation
{
    internal sealed class NodePlan
    {
        private readonly SuefLocalGrowthCommodity[] _rows;
        private readonly SuefLocalGrowthChoice[] _choices;
        private readonly SuefAllocationPreviewResident[] _residents;
        private readonly ulong _conversion,_betaNumerator,_betaDenominator;
        private readonly Dictionary<CommodityId,ulong> _technical;
        internal NodePlan(SuefLocalGrowthCommodity[] rows,SuefLocalGrowthChoice[] choices,
            SuefAllocationPreviewResident[] residents,FoundationHumanEfficiencyRuntimeState nutrition)
        {
            _rows=rows;_choices=choices;_residents=residents;
            _conversion=nutrition.SubsistenceMicroPerWholeGood;
            _betaNumerator=nutrition.BetaNumerator;_betaDenominator=nutrition.BetaDenominator;
            _technical=choices.ToDictionary(c=>c.Item,c=>c.TechnicalOutputMicro);
        }
        internal CommodityId? Choose(PhysicalWorkerId worker)
        {
            var rows=_rows.Select(r=>r with {
                ExistingSupplyMicro=_residents.Where(w=>w.Item==r.Item).Aggregate(0UL,(sum,w)=>checked(sum+
                    (ulong)FoundationRootNutritionFixedPoint.ProjectGoods(_technical[r.Item],1_000_000UL,w.EfficiencyMicro)))
            }).ToArray();
            var reading=SuefAllocationObjectivePreview.Compare(rows,_choices,_residents,worker,
                _conversion,_betaNumerator,_betaDenominator);
            var next=reading.NutritionAware.Item;
            int index=Array.FindIndex(_residents,w=>w.Worker==worker);
            _residents[index]=_residents[index] with {Item=next};
            return next;
        }
    }

    internal static BigInteger RequiredWork(int residents,int commodities,int candidates)
        =>(BigInteger)2*residents*commodities*(commodities+1)*candidates;

    internal static IReadOnlyDictionary<PhysicalTacticalTileId,NodePlan> Create(
        WorldState opening,SuefPrimaryProduction primary,IReadOnlyDictionary<CommodityId,ulong> intensity,
        IReadOnlyList<PhysicalWorkerRuntimeRecord> candidates,IReadOnlySet<PhysicalWorkerId> excluded,
        IReadOnlyList<FoundationPhysicalPresenceDemand> installed,SuefFirstEconomicPublication previous,long budget)
    {
        var result=new Dictionary<PhysicalTacticalTileId,NodePlan>();
        if(budget<=0L || previous.State.Revision!=opening.Revision ||
            opening.HumanEfficiency is not {AppliesToProduction:true} nutrition ||
            nutrition.SourceCycle!=opening.Revision ||
            intensity.Count!=20 || !intensity.Keys.Select(i=>i.Value).OrderBy(i=>i)
                .SequenceEqual(Enumerable.Range(1,20).Select(i=>(uint)i)) ||
            intensity.Values.Any(d=>d==0UL)) return result;
        var people=opening.Workers.Workers;
        var byOwner=people.ToLookup(w=>w.Owner);
        var byNode=people.Where(w=>w.TacticalTileId.HasValue).ToLookup(w=>w.TacticalTileId!.Value);
        var priorByWorker=previous.Witness.Timeline.ToLookup(s=>s.Worker);
        var priorByNode=previous.Witness.Timeline.ToLookup(s=>s.Node);
        var inherited=nutrition.Inherited.ToDictionary(r=>r.Worker);
        var origins=previous.Witness.GrowthReservations.SelectMany(r=>r.Parents.Select(p=>
            (Owner:r.Owner,Worker:p.Worker,Node:p.Node))).ToHashSet();
        var blockedOwners=new HashSet<CivilizationId>();
        var blockedNodes=new HashSet<PhysicalTacticalTileId>();
        foreach(var line in previous.Witness.Lines)
        {
            if(line.Seller==line.Buyer && line.SourceTile==line.BuyerTile &&
                line.PhysicalFreightScaled.IsZero && line.ExternalTollsScaled.IsZero) continue;
            blockedOwners.Add(line.Seller);blockedOwners.Add(line.Buyer);
            blockedNodes.Add(line.SourceTile);blockedNodes.Add(line.BuyerTile);
        }
        foreach(var row in installed)
        { blockedOwners.Add(row.Owner);blockedNodes.Add(row.Node); }
        foreach(var p in opening.Constructions.Projects) blockedOwners.Add(p.Investor);
        foreach(var p in opening.ProductiveInfrastructure.Projects) blockedOwners.Add(p.Investor);
        foreach(var p in opening.EdgeTravels.Pending) blockedOwners.Add(p.Owner);
        foreach(var group in candidates.GroupBy(w=>w.TacticalTileId!.Value)
            .OrderBy(g=>g.Key.FineStrategicCellId.Value))
        {
            var node=group.Key;
            var local=byNode[node].OrderBy(w=>w.Id.Value).ToArray();
            var owner=group.First().Owner;
            if(local.Length==0 || blockedOwners.Contains(owner) || blockedNodes.Contains(node) ||
                byOwner[owner].Count()!=local.Length ||
                local.Any(w=>w.Owner!=owner || excluded.Contains(w.Id) ||
                    w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) ||
                    (w.Activity==PhysicalWorkerActivity.Producing &&
                        (!intensity.ContainsKey(w.Commodity) || w.Occupation!=SuefLocalGrowthSurplus.Role(w.Commodity)))))
                continue;
            var ids=local.Select(w=>w.Id).ToHashSet();
            if(priorByNode[node].Any(s=>!ids.Contains(s.Worker))) continue;
            bool Stationary(PhysicalWorkerRuntimeRecord w)
            {
                var slices=priorByWorker[w.Id].ToArray();
                if(slices.Length==0)
                    return w.Activity==PhysicalWorkerActivity.Other &&
                        inherited.TryGetValue(w.Id,out var birth) && birth.Owner==owner &&
                        origins.Contains((owner,birth.Origin,node));
                return slices.All(s=>s.Node==node && s.Activity==w.Activity) &&
                    slices.Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro))==1_000_000UL;
            }
            if(local.Any(w=>!Stationary(w))) continue;
            // Upper bound in modeled resident/commodity option pairs, not
            // milliseconds. Admit an entire node or none; never partly apply
            // two different objectives to workers in the same local market.
            var work=RequiredWork(local.Length,intensity.Count,group.Count());
            if(work>budget) continue;
            var choices=intensity.Keys.OrderBy(i=>i.Value).Select(item=>
            {
                var role=SuefLocalGrowthSurplus.Role(item);
                return new SuefLocalGrowthChoice(role,item,primary.QuoteWithCapital(opening,owner,node,role,item).WholeTurnOutput);
            }).ToArray();
            var rows=intensity.OrderBy(p=>p.Key.Value).Select(pair=>new SuefLocalGrowthCommodity(pair.Key,
                local.Aggregate(0UL,(sum,w)=>checked(sum+(ulong)((UInt128)w.DemandMultiplierMicro*pair.Value/1_000_000U))),
                0UL,pair.Value,0UL)).ToArray();
            if(rows.Any(r=>r.ExistingWorkerDemandMicro==0UL)) continue;
            var residents=local.Select(w=>new SuefAllocationPreviewResident(w.Id,
                w.Activity==PhysicalWorkerActivity.Producing?w.Commodity:null,
                nutrition.ReadProductionEfficiency(w,opening.Revision))).ToArray();
            result.Add(node,new NodePlan(rows,choices,residents,nutrition));
            budget-=(long)work;
        }
        return result;
    }
}
