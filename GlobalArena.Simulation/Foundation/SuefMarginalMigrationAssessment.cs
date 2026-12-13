using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefMigrationLocalMarket(PhysicalTacticalTileId Node,CommodityId Item,
    ulong DemandMicro,ulong TotalSupplyMicro,ulong OwnSupplyMicro);
internal sealed record SuefMigrationLocalScenario(IReadOnlyList<SuefMigrationLocalMarket> Markets,
    BigInteger OwnReceiptProxyScaled);
internal sealed record SuefMarginalMigrationAssessment(SuefFounderStep Step,
    PhysicalWorkerOccupation StayOccupation,CommodityId StayCommodity,
    SuefMigrationLocalScenario Stay,SuefMigrationLocalScenario Travel,SuefMigrationLocalScenario Arrive,
    FoundationEconomicOpportunityScore? Score,bool CashReserveSatisfied)
{
    // This is a bounded local receipt proxy, BEFORE revenue tax, not a
    // forecast of destination market equilibrium or authorization to move.
    internal static SuefMarginalMigrationAssessment Evaluate(Session physical,SuefFirstEconomicPublication? previous,
        SuefBoundNaturalLogistics provider,FoundationActivityCommodityDemandPolicy demand,
        SuefPhysicalCalendarPolicy time,SuefFounderStep step,ulong horizonMicro,BigInteger minimumCashScaled)
    {
        // Reuse the authorized G1 boundary, including exact accepted close,
        // scout crossing, stationary owner, cash reserve and mineral scope.
        var authorized=SuefMigrationAssessment.Evaluate(physical,previous,provider,demand,time,
            step,horizonMicro,minimumCashScaled);
        var opening=physical.Current;
        var primary=provider.PrimaryProduction!;
        var worker=opening.Workers.Workers.Single(w=>w.Id==step.Worker);
        var intensity=demand.Commodities.ToDictionary(item=>item,item=>
        {
            var values=Enum.GetValues<FoundationPhysicalDemandProfile>()
                .Select(p=>demand.IntensityMicroPerWorker(p,item)).Distinct().ToArray();
            if(values.Length!=1) throw new InvalidOperationException(
                "Marginal migration requires occupation-independent demand, as does local allocation.");
            return values[0];
        });
        var signals=SuefMarketSignals.From(previous!.Witness.Demand,previous.Witness.Supply,previous.Witness.Lines);
        var nodes=new[]{step.Origin,step.Target};
        var baseDemand=new Dictionary<(PhysicalTacticalTileId,CommodityId),ulong>();
        var baseTotal=new Dictionary<(PhysicalTacticalTileId,CommodityId),ulong>();
        var baseOwn=new Dictionary<(PhysicalTacticalTileId,CommodityId),ulong>();
        ulong DemandOf(PhysicalWorkerRuntimeRecord w,CommodityId item)=>
            checked((ulong)((UInt128)w.DemandMultiplierMicro*intensity[item]/1_000_000U));
        ulong Goods(PhysicalWorkerRuntimeRecord w,PhysicalTacticalTileId node,
            PhysicalWorkerOccupation role,CommodityId item)=>
            FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(opening,w,
                primary.QuoteWithCapital(opening,w.Owner,node,role,item).WholeTurnOutput,1_000_000UL);
        // Same stationary opening proxy as the local allocator. Only two
        // authorized physical nodes, no remote population or route search.
        foreach(var w in opening.Workers.Workers)
        {
            if(w.Id==worker.Id || w.TacticalTileId is not { } node || !nodes.Contains(node) ||
                w.Activity==PhysicalWorkerActivity.Traveling) continue;
            foreach(var item in demand.Commodities)
            {
                var key=(node,item);
                baseDemand[key]=checked(baseDemand.GetValueOrDefault(key)+DemandOf(w,item));
            }
            if(w.Activity!=PhysicalWorkerActivity.Producing) continue;
            var k=(node,w.Commodity);
            ulong goods=Goods(w,node,w.Occupation!.Value,w.Commodity);
            baseTotal[k]=checked(baseTotal.GetValueOrDefault(k)+goods);
            if(w.Owner==step.Owner) baseOwn[k]=checked(baseOwn.GetValueOrDefault(k)+goods);
        }
        SuefMigrationLocalScenario Scenario(PhysicalTacticalTileId resident,
            PhysicalWorkerOccupation? role,CommodityId? produced)
        {
            ulong extra=role.HasValue && produced.HasValue?Goods(worker,resident,role.Value,produced.Value):0UL;
            var rows=new List<SuefMigrationLocalMarket>();
            BigInteger receipt=BigInteger.Zero;
            foreach(var node in nodes)
            foreach(var item in demand.Commodities)
            {
                var key=(node,item);
                ulong d=checked(baseDemand.GetValueOrDefault(key)+(resident==node?DemandOf(worker,item):0UL));
                ulong added=resident==node && produced==item?extra:0UL;
                ulong total=checked(baseTotal.GetValueOrDefault(key)+added);
                ulong own=checked(baseOwn.GetValueOrDefault(key)+added);
                rows.Add(new(node,item,d,total,own));
                // Existing native price law: adding the whole own supply
                // to the competing supply gives exactly own*sqrt(D/Q).
                var gross=FoundationLocalBaseCalendarPlanner.LocalMarginalGross(d,total-own,0UL,own);
                receipt+=signals.Adjust(step.Owner,node,item,gross)*FoundationPhysicalEconomicAccountingProposal.BasisPoints;
            }
            return new(Array.AsReadOnly(rows.ToArray()),receipt);
        }
        var stayRole=worker.Occupation!.Value; var stayItem=worker.Commodity;
        var stay=Scenario(step.Origin,stayRole,stayItem);
        // The producer's origin is locally assessed. Do not extrapolate
        // these mineral choices to an unoccupied arrival destination.
        var options=primary.Crops.Values.Select(c=>(Role:PhysicalWorkerOccupation.Agriculture,Item:c))
            .Append((Role:PhysicalWorkerOccupation.Forestry,Item:primary.Wood))
            .Append((Role:PhysicalWorkerOccupation.Mining,Item:primary.Stone));
        if(primary.Minerals is not null)
            options=options.Concat(FoundationMineralCommodityCatalog.Commodities
                .Select(c=>(Role:PhysicalWorkerOccupation.Mining,Item:c)));
        var choices=options.OrderBy(c=>c.Role).ThenBy(c=>c.Item.Value);
        foreach(var choice in choices)
        {
            if(Goods(worker,step.Origin,choice.Role,choice.Item)==0UL) continue;
            var candidate=Scenario(step.Origin,choice.Role,choice.Item);
            if(candidate.OwnReceiptProxyScaled>stay.OwnReceiptProxyScaled)
            { stay=candidate; stayRole=choice.Role; stayItem=choice.Item; }
        }
        // Current land calendar keeps travelers' demand at the origin until
        // arrival; there is no production during travel. Arrival resumes
        // the current occupation, not a speculative simultaneous role order.
        var travel=Scenario(step.Origin,null,null);
        var arrive=Scenario(step.Target,worker.Occupation,worker.Commodity);
        var lost=stay.OwnReceiptProxyScaled-travel.OwnReceiptProxyScaled;
        var gain=arrive.OwnReceiptProxyScaled-stay.OwnReceiptProxyScaled;
        // Native comparator requires a nonnegative opportunity cost. If
        // integer quote effects violate that assumption, leave score absent.
        FoundationEconomicOpportunityScore? score=lost.Sign<0?null:
            FoundationEconomicOpportunityComparison.Evaluate(new FoundationEconomicOpportunityQuote(
                FoundationEconomicOpportunityKind.Expansion,step.Target.FineStrategicCellId.Value,
                authorized.Estimate.Edge.CrossingTimeMicro,BigInteger.Zero,lost,gain),horizonMicro);
        return new(step,stayRole,stayItem,stay,travel,arrive,score,authorized.CashReserveSatisfied);
    }
}
