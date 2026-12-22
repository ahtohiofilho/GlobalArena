using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTileAvailableLabor(PhysicalWorkerRuntimeRecord Worker,uint EffortMicro);
internal sealed record SuefTileOrdinaryChoice(FoundationTileSpecialization? Selection,BigInteger? EstimatedRevenue,
    int Quotes);

/// <summary>Cheap territorial entry decision, not an occupation-change
/// optimizer. The caller supplies the actual available cohort, not a
/// hypothetical population target. Opening capital and prior H are fixed.
/// </summary>
internal static class SuefTileOrdinaryAllocation
{
    internal static PhysicalWorkerRuntimeRecord Assign(PhysicalWorkerRuntimeRecord worker,FoundationTileSpecialization selected)
        =>new(worker.Id,worker.Owner,worker.CellId,selected.Item,worker.OutputMicroPerTurn,
            PhysicalWorkerActivity.Producing,worker.DemandMultiplierMicro,worker.TacticalTileId,selected.Occupation,
            worker.NatalNode,worker.NatalCity,worker.BirthWaitTurns,worker.UniformCityDemography);

    internal static IReadOnlyDictionary<CommodityId,ulong> Need(FoundationActivityCommodityDemandPolicy demand,
        IEnumerable<PhysicalWorkerRuntimeRecord> residents,IEnumerable<FoundationPhysicalPresenceDemand> installed)
    {
        var people=residents.ToArray();
        var result=new Dictionary<CommodityId,ulong>();
        foreach(var item in demand.Commodities)
        {
            var rates=Enum.GetValues<FoundationPhysicalDemandProfile>()
                .Select(p=>demand.IntensityMicroPerWorker(p,item)).Distinct().ToArray();
            if(rates.Length!=1)throw new InvalidOperationException("Require occupation-independent ordinary allocation demand.");
            result[item]=people.Aggregate(0UL,(sum,w)=>checked(sum+
                (ulong)((UInt128)w.DemandMultiplierMicro*rates[0]/1_000_000UL)));
        }
        foreach(var row in installed)result[row.Commodity]=checked(result[row.Commodity]+row.DemandMicro);
        return result;
    }

    internal static SuefMarketSignals? Signals(SuefConsecutiveEconomicSession session)=>
        session.CurrentProvider.MarketEventThresholdBasisPoints.HasValue&&session.LatestAccepted is { } prior?
            SuefMarketSignals.From(prior.Witness.Demand,prior.Witness.Supply,prior.Witness.Lines):null;

    // Stationary forecasts use the very same ordinary selection as the
    // live calendar. Count catalogue probes before evaluating them.
    internal static int StationaryQuoteBound(IEnumerable<PhysicalWorkerRuntimeRecord> residents,int items)=>
        residents.GroupBy(w=>w.TacticalTileId!.Value)
            .Sum(g=>checked(g.Select(w=>w.Owner).Distinct().Count()*(g.Any(w=>w.Activity==PhysicalWorkerActivity.Producing)?0:items)));

    internal static PhysicalWorkerRuntimeRecord[] Stationary(WorldState opening,SuefPrimaryProduction primary,
        FoundationActivityCommodityDemandPolicy demand,IEnumerable<PhysicalWorkerRuntimeRecord> residents,
        IReadOnlyList<FoundationPhysicalPresenceDemand> installed,SuefMarketSignals? signals,out int quotes)
    {
        quotes=0;
        var result=new List<PhysicalWorkerRuntimeRecord>();
        var byNode=installed.ToLookup(r=>r.Node);
        foreach(var group in residents.GroupBy(w=>w.TacticalTileId!.Value))
        {
            var people=group.ToArray();
            if(people.All(w=>w.Activity==PhysicalWorkerActivity.Producing))
            {
                result.AddRange(people);continue;
            }
            var intents=people.Where(w=>w.Activity==PhysicalWorkerActivity.Producing)
                .Select(w=>new FoundationTileSpecialization(group.Key,w.Occupation!.Value,w.Commodity)).Distinct().ToArray();
            if(intents.Length>1)throw new InvalidOperationException("Mixed running specialization.");
            var active=intents.SingleOrDefault();
            var selected=Choose(opening,primary,group.Key,people.Select(w=>new SuefTileAvailableLabor(w,1_000_000U)).ToArray(),
                active is null?Need(demand,people,byNode[group.Key]):new Dictionary<CommodityId,ulong>(),incumbent:active,signals:signals);
            quotes=checked(quotes+selected.Quotes);
            result.AddRange(selected.Selection is { } choice?people.Select(w=>Assign(w,choice)):people);
        }
        return result.OrderBy(w=>w.Id.Value).ToArray();
    }

    // Shared catalogue for ordinary entry and conversion discovery.
    internal static IEnumerable<(PhysicalWorkerOccupation Role,CommodityId Item)> PrimaryOptions(SuefPrimaryProduction primary)
    {
        var options=primary.Crops.Values.Select(item=>(Role:PhysicalWorkerOccupation.Agriculture,Item:item))
            .Append((Role:PhysicalWorkerOccupation.Forestry,Item:primary.Wood))
            .Append((Role:PhysicalWorkerOccupation.Mining,Item:primary.Stone));
        if(primary.Minerals is not null)options=options.Concat(FoundationMineralCommodityCatalog.Commodities
            .Select(item=>(Role:PhysicalWorkerOccupation.Mining,Item:item)));
        return options;
    }

    internal static SuefTileOrdinaryChoice Choose(WorldState opening,SuefPrimaryProduction primary,
        PhysicalTacticalTileId node,IReadOnlyList<SuefTileAvailableLabor> labor,
        IReadOnlyDictionary<CommodityId,ulong> localDemand,
        FoundationTileSpecialization? authorized=null,FoundationTileSpecialization? incumbent=null,
        SuefMarketSignals? signals=null,IReadOnlySet<CommodityId>? allowed=null)
    {
        if(!node.IsValid||labor.Count==0||labor.Any(l=>l.EffortMicro==0U||
            l.EffortMicro>FoundationTileProductivityLaw.Whole||
            !l.Worker.Id.IsValid||!l.Worker.Owner.IsValid)||
            labor.Select(l=>l.Worker.Id).Distinct().Count()!=labor.Count)
            throw new ArgumentException("Require nonempty unique available labor at a valid tile.");
        // An authorized territorial decision (manual or accepted automation)
        // is authoritative. A running activity is next. No economic scan
        // on either path, and no argument for a dormant historic selection.
        if(authorized is not null||incumbent is not null)
        {
            var selected=(authorized??incumbent)!;
            if(selected.Node!=node)throw new ArgumentException("Foreign tile selection.");
            _=FoundationTerritorialProductionPolicy.Target(node,selected.Occupation,selected.Item);
            return new(selected,null,0);
        }
        BigInteger n=labor.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.EffortMicro);
        var teams=labor.GroupBy(l=>l.Worker.Owner).OrderBy(g=>g.Key.Value)
            .Select(g=>(Owner:g.Key,Work:g.Aggregate(BigInteger.Zero,(sum,l)=>sum+
                l.EffortMicro*(opening.HumanEfficiency is {AppliesToProduction:true} ledger?
                    ledger.ReadProductionEfficiency(l.Worker,opening.Treasury.LastSettledEconomicCycleOrdinal):
                    FoundationTileProductivityLaw.Whole)))).ToArray();
        var options=PrimaryOptions(primary);
        FoundationTileSpecialization? best=null;
        BigInteger bestScore=0;
        int quotes=0;
        foreach(var option in options.Where(o=>allowed is null||allowed.Contains(o.Item)).OrderBy(o=>o.Role).ThenBy(o=>o.Item.Value))
        {
            var supplies=new ulong[teams.Length];
            ulong total=0;
            bool viable=false;
            for(int i=0;i<teams.Length;i++)
            {
                var input=primary.TileProductivityInputs(opening,teams[i].Owner,node,option.Role,option.Item);
                quotes=checked(quotes+1);
                viable|=input.Natural>0UL;
                supplies[i]=checked((ulong)FoundationTileProductivityLaw.EffectiveOutputMicro(
                    input.Natural,n,input.Surviving,input.Reference,teams[i].Work));
                total=checked(total+supplies[i]);
            }
            if(!viable)continue;
            // Same local gross proxy as the ordinary allocator. For shared
            // tiles use one physical price, apportion gross by owner output,
            // and apply only that owner's previous realized market signal.
            BigInteger gross=FoundationLocalBaseCalendarPlanner.LocalMarginalGross(
                localDemand.GetValueOrDefault(option.Item),0UL,0UL,total);
            BigInteger score=0;
            for(int i=0;i<teams.Length;i++)
            {
                BigInteger share=total==0UL?BigInteger.Zero:gross*supplies[i]/total;
                score+=signals?.Adjust(teams[i].Owner,node,option.Item,share)??share;
            }
            // Exact tie: same role/item ordering as the previous idle
            // allocator. Even if H or demand is zero, choose a technically
            // viable activity instead of manufacturing an extra idle rule.
            if(best is null||score>bestScore)
            {
                best=new(node,option.Role,option.Item);
                bestScore=score;
            }
        }
        return new(best,best is null?null:bestScore,quotes);
    }
}
