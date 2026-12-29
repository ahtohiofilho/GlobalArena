using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Deliberately detached evidence for two selected closes, not a new
// per-turn observer or a replacement for the actual market. Use the
// same admission, preparation, clearing, physical audit and nutrition
// readers as the hybrid publication; retain quote evidence locally.
internal static class SuefDiversificationFoodAccessAudit
{
    internal static void Verify(SuefPreparedFaultWorld world,SuefRecomposedCalendarProvider provider,
        SuefPhysicalCalendar physical,SuefProvinceStationaryPublication previous,SuefProvinceStationaryPublication accepted,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy policy,
        PhysicalWorkerId worker,CivilizationId owner,PhysicalTacticalTileId node,string scenario)
    {
        ulong cycle=accepted.State.Revision;
        Assert.Equal(previous.State.Revision+1UL,cycle);
        Assert.Equal(node,physical.Ending.Workers.Workers.Single(w=>w.Id==worker).TacticalTileId!.Value);
        var regions=new Dictionary<StrategicCellId,StrategicCellId>();
        foreach(var board in world.Donor.Boards.OrderBy(p=>p.Key.Value))
            foreach(var tile in board.Value)regions.TryAdd(tile,board.Key);
        Assert.Equal(world.Topology.Cells.Count,regions.Count);
        var capture=physical.CaptureRecomposedSettlementLogistics(provider.Logistics,previous);
        var scope=policy.ExperimentalShorelineMarket?capture.Shared.ForShorelineShadow():capture.Shared;
        scope.RequireCyclePolicy(policy);
        var opening=scope.FreezeExact(capture.Land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw,
            scope.Restore(previous.History),policy.PenaltyMicro);
        var prepared=SuefProvinceMixedPreparation.Prepare(cycle,physical.Market,t=>regions[t.FineStrategicCellId],
            opening,4096,previous.Finance.Consumption);
        var local=SuefProvinceLocalEconomy.Prepare(cycle,physical.Market,t=>regions[t.FineStrategicCellId],
            prepared.Costs.Select(c=>new SuefProvinceGroundAdmission(c.Owner,c.Land,
                c.Links.Select(l=>new SuefProvinceGroundConnection(l.A,l.B)).ToArray())),true);
        var shared=SuefProvinceSharedDemand.Prepare(local);
        var rings=SuefProvinceGroundCorridors.RegionalRings(world.Topology,regions);
        var taxes=settlement.TaxRates.ToDictionary(r=>r.Civilization,r=>r.GrossRevenueBasisPoints);
        IReadOnlyList<SuefProvinceMarketQuote>? witness=null;
        var plan=prepared.Ground.ClearHybrid(prepared.Local,local,shared,prepared.Costs,prepared.Network,rings,
            policy.Cargo,taxes,q=>witness=q.ToArray());
        Assert.NotNull(witness);
        Assert.All(plan.Market.Supply,row=>Assert.Equal(row.ProducedMicro,row.SoldMicro));
        var endpoints=SuefProvinceLocalEndpoints.Prepare(local,shared,physical.Market,plan.Market,policy.Cargo,true);
        var flow=prepared.Ground.AuditMixedFlows(plan,endpoints,prepared.Aquatic,prepared.Batches,policy.Cargo.CargoUnitCode);
        var finance=SuefProvinceFinancialSettlement.Close(plan.Market,endpoints,flow,taxes);
        var consumption=SuefProvinceConsumptionSettlement.Read(physical,plan.Market,endpoints,finance,provider.Primary,settlement.Demand);
        Assert.Equal(accepted.Finance.GrossScaled,finance.GrossScaled);
        Assert.Equal(accepted.Finance.FreightScaled,finance.FreightScaled);
        Assert.Equal(accepted.Finance.TollScaled,finance.TollScaled);
        Assert.Equal(accepted.Finance.NetScaled,finance.NetScaled);
        Assert.Equal(accepted.Finance.Treasuries.ToArray(),finance.Treasuries.ToArray());
        Assert.Equal(accepted.Consequences.Consumption.Nutrition!.Records.ToArray(),consumption.Nutrition!.Records.ToArray());
        Assert.Equal(accepted.Consequences.Consumption.Nutrition.Intake.ToArray(),consumption.Nutrition.Intake.ToArray());
        var h0=previous.State.HumanEfficiency!.Records.Single(r=>r.Worker==worker).EfficiencyMicro;
        var h1=consumption.Nutrition.Records.Single(r=>r.Worker==worker).EfficiencyMicro;
        Assert.True(h0.Sign>0);Assert.Equal(BigInteger.Zero,h1);
        var workerSlices=physical.Timeline.Where(t=>t.Worker==worker).ToArray();
        ulong work=workerSlices.Where(t=>t.ProductiveProjectId.HasValue).Aggregate(0UL,(sum,t)=>checked(sum+t.DurationMicro));
        ulong ordinary=workerSlices.Where(t=>t.Activity==PhysicalWorkerActivity.Producing).Aggregate(0UL,(sum,t)=>checked(sum+t.DurationMicro));
        ulong collected=physical.NaturalCollection.Where(r=>r.Worker==worker).Aggregate(0UL,(sum,r)=>checked(sum+r.CollectedMicro));
        ulong allDemand=0,allSupply=0,allDelivered=0;
        int allQuotes=0;
        var admitted=local.ReadDemandAdmissions()[node].Select(d=>d.Owner).ToHashSet();
        for(uint id=3U;id<=8U;id++)
        {
            var item=new CommodityId(id);
            var demand=shared.Members.Where(m=>m.Buyer==owner&&m.Tile==node&&m.Pool.Commodity==item).ToArray();
            var pools=demand.Select(m=>m.Pool).ToHashSet();
            var sources=plan.Market.Supply.Where(r=>r.Source.Commodity==item).ToArray();
            var quote=witness!.Where(q=>pools.Contains(q.Target)).ToArray();
            var members=endpoints.Receptions.Where(r=>r.Member.Buyer==owner&&r.Member.Tile==node&&r.Member.Pool.Commodity==item).ToArray();
            ulong requested=demand.Aggregate(0UL,(sum,r)=>checked(sum+r.DemandMicro));
            ulong supplied=sources.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro));
            ulong delivered=members.Aggregate(0UL,(sum,r)=>checked(sum+r.GoodsMicro));
            ulong intake=consumption.Nutrition.Intake.Where(r=>r.Worker==worker&&r.Commodity==item)
                .Aggregate(0UL,(sum,r)=>checked(sum+r.ConsumedMicro));
            Assert.Equal(0UL,intake);
            var sellers=sources.Select(r=>r.Source.Domain.Owner).Distinct().ToArray();
            int known=sellers.Count(o=>capture.Land[o].KnownLand.Contains(node));
            int admittedSellers=sellers.Count(admitted.Contains);
            int positiveCapacity=quote.Count(q=>FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(
                shared.Pools.Single(m=>m.Key==q.Target).DemandMicro,
                new BigInteger(policy.Cargo.CargoMicro(item,1_000_000UL))*(q.PhysicalHalfMicro+q.TariffHalfMicro),
                taxes[q.Source.Domain.Owner],2U)>0UL);
            var minCost=quote.Length==0?"none":quote.Min(q=>q.PhysicalHalfMicro+q.TariffHalfMicro).ToString();
            Console.WriteLine($"GA_ECON_CAPITAL05A2_FOOD case={scenario} cycle={cycle} item={id} requested={requested} planet_supply={supplied} sellers={sellers.Length} sellers_knowing_site={known} admitted_sellers={admittedSellers} quotes={quote.Length} positive_capacity={positiveCapacity} min_half_cost={minCost} delivered={delivered} intake={intake}");
            allDemand=checked(allDemand+requested);allSupply=checked(allSupply+supplied);
            allDelivered=checked(allDelivered+delivered);allQuotes=checked(allQuotes+quote.Length);
        }
        Assert.True(allSupply>0UL);Assert.True(allDemand>0UL);
        Console.WriteLine($"GA_ECON_CAPITAL05A2_SUMMARY case={scenario} cycle={cycle} owner={owner.Value} tile={node.FineStrategicCellId.Value} h_open={h0} h_close={h1} work={work} ordinary={ordinary} collected={collected} demand={allDemand} supply={allSupply} quotes={allQuotes} delivered={allDelivered} parity=true");
    }
}
