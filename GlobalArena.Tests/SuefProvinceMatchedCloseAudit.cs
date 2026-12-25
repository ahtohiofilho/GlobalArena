using System.Diagnostics;
using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

// Matched detached close experiment, not a new publication path.
// The order-only arm separates lot ordering from joint quota planning.
internal static class SuefProvinceMatchedCloseAudit
{
    internal static void Read(SuefAquaticResourceScope.Shared.ExactOpening opening,
        FoundationPhysicalCommodityMarketInputs market,FoundationCommodityCargoConversionPolicy cargo,
        IReadOnlyDictionary<CivilizationId,uint> taxes,CivilizationId[] owners,ulong expected,
        uint congestion,uint learning,IReadOnlyDictionary<StrategicCellId,StrategicCellId> regions,
        HashSet<ulong> corridor,int physical,string stock)
    {
        var partition=new FoundationProvincePriceDiagnostic(market,opening.Sellers,regions);
        var ordered=market.SupplyLots.GroupBy(l=>(partition.Component(l.Tile),l.Owner,l.Occupation,l.Commodity))
            .SelectMany(g=>g).ToArray();
        var reordered=new FoundationPhysicalCommodityMarketInputs(market.DemandByCivilization.ToArray(),
            market.MarketDemand.ToArray(),ordered,market.Commodities,market.DistinctWorkers,
            market.TotalCommodityDemandMicro,market.TotalActiveCapacityMicroPerTurn);
        Assert.Equal(market.SupplyLots.Count,ordered.Length);
        Assert.True(market.SupplyLots.ToHashSet().SetEquals(ordered));
        string[] modes={"fine","fine_full_reference","fine_audit_reference","fine_workspace_reference","fine_witness_reference","fine_global_reference","pooled","order_only","joint"};
        bool IsFine(string mode)=>mode=="fine"||mode=="fine_global_reference"||mode=="fine_witness_reference"||mode=="fine_workspace_reference"||mode=="fine_audit_reference"||mode=="fine_full_reference";
        var globalDemand=market.MarketDemand.ToLookup(d=>d.Commodity);
        long globalRows=0,knownRows=0,globalTargets=0,knownTargets=0;
        foreach(var lot in market.SupplyLots)
        {
            globalRows+=globalDemand[lot.Commodity].Count();
            knownRows+=globalDemand[lot.Commodity].Count(d=>opening.Sellers[lot.Owner].KnowsGround(d.Tile.FineStrategicCellId));
        }
        foreach(var origin in market.SupplyLots.GroupBy(l=>(l.Owner,l.Tile)))
        {
            var targets=origin.Select(l=>l.Commodity).Distinct().SelectMany(c=>globalDemand[c])
                .Select(d=>d.Tile.FineStrategicCellId).Distinct().ToArray();
            globalTargets+=targets.Length;
            knownTargets+=targets.Count(opening.Sellers[origin.Key.Owner].KnowsGround);
        }
        Assert.True(knownRows<=globalRows&&knownTargets<=globalTargets);
        Console.WriteLine($"GA_ECON_KNOWN_INDEX physical={physical} stock={stock} global_demand_visits={globalRows} known_demand_visits={knownRows} global_target_slots={globalTargets} known_target_slots={knownTargets}");
        var reference=new Dictionary<string,SuefEconomicCloseResult>();
        var times=modes.ToDictionary(m=>m,_=>new List<long>());
        var allocated=modes.ToDictionary(m=>m,_=>new List<long>());
        var collections=modes.ToDictionary(m=>m,_=>new int[3]);
        var observedHeap=modes.ToDictionary(m=>m,_=>new List<long>());
        var observedWorkingSet=modes.ToDictionary(m=>m,_=>new List<long>());
        using var process=Process.GetCurrentProcess();
        SuefEconomicCloseResult Close(string mode)
        {
            var diagnostic=IsFine(mode)?null:new FoundationProvinceAllocationDiagnostic(regions,false,true,mode=="joint");
            return SuefEconomicClose.EvaluateExact(opening,mode=="order_only"?reordered:market,cargo,taxes,owners,
                expected,congestion,learning,diagnostic,
                referenceGlobalTargets:mode=="fine_global_reference"||mode=="fine_full_reference",
                referenceExactWitness:mode=="fine_witness_reference"||mode=="fine_full_reference",
                referenceFreshWorkspace:mode=="fine_workspace_reference"||mode=="fine_full_reference",
                referenceAuditStorage:mode=="fine_audit_reference"||mode=="fine_full_reference");
        }
        // One untimed warm-up per mode and nine balanced rotations:
        // each mode occupies every ordinal once, on the same frozen input.
        foreach(var mode in modes)reference.Add(mode,Close(mode));
        VerifyRepeat("fine_global_reference",reference["fine"]);
        VerifyRepeat("fine_witness_reference",reference["fine"]);
        VerifyRepeat("fine_workspace_reference",reference["fine"]);
        VerifyRepeat("fine_audit_reference",reference["fine"]);
        VerifyRepeat("fine_full_reference",reference["fine"]);
        for(int round=0;round<modes.Length;round++)
            for(int offset=0;offset<modes.Length;offset++)
            {
                string mode=modes[(round+offset)%modes.Length];
                int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
                long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                var result=Close(mode);
                long us=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                long alloc=GC.GetAllocatedBytesForCurrentThread()-bytes;
                collections[mode][0]+=GC.CollectionCount(0)-g0;
                collections[mode][1]+=GC.CollectionCount(1)-g1;
                collections[mode][2]+=GC.CollectionCount(2)-g2;
                times[mode].Add(us);allocated[mode].Add(alloc);
                // Post-close process snapshots, not per-operation peaks.
                // Measurements occur before assertions and outside the timer.
                long heap=GC.GetTotalMemory(false);
                process.Refresh();
                long workingSet=process.WorkingSet64;
                observedHeap[mode].Add(heap);observedWorkingSet[mode].Add(workingSet);
                VerifyRepeat(mode,result);
                Console.WriteLine($"GA_PROVINCE_MATCHED_SAMPLE physical={physical} stock={stock} mode={mode} round={round+1} position={offset+1} elapsed_us={us} thread_alloc_bytes={alloc} observed_managed_bytes={heap} observed_working_set_bytes={workingSet}");
            }

        var full=times["fine_full_reference"].Order().ToArray();
        var optimized=times["fine"].Order().ToArray();
        var fullBytes=allocated["fine_full_reference"].Order().ToArray();
        var optimizedBytes=allocated["fine"].Order().ToArray();
        Console.WriteLine($"GA_ECON_INTEGRATED physical={physical} stock={stock} samples={full.Length} reference_us={full[full.Length/2]} optimized_us={optimized[optimized.Length/2]} reference_alloc_bytes={fullBytes[fullBytes.Length/2]} optimized_alloc_bytes={optimizedBytes[optimizedBytes.Length/2]} exact_equivalence=true");
        process.Refresh();
        Console.WriteLine($"GA_ECON_PROCESS_WATERMARK physical={physical} stock={stock} process_lifetime_peak_working_set_bytes={process.PeakWorkingSet64} scope=entire_test_process");
        ulong Sum(IEnumerable<ulong> rows)=>rows.Aggregate(0UL,(a,b)=>checked(a+b));
        BigInteger Net(FoundationRiverShadowArm arm,CivilizationId owner)
            =>arm.Sales.Where(s=>s.Seller==owner).Aggregate(BigInteger.Zero,(a,s)=>a+s.NetScaled);
        var fine=reference["fine"].Market;
        var baseline=fine.MarketTotals.ToDictionary(t=>(t.Tile,t.Buyer,t.Commodity));
        var orderControl=reference["order_only"].Market.MarketTotals.ToDictionary(t=>(t.Tile,t.Buyer,t.Commodity));
        foreach(var mode in modes)
        {
            var result=reference[mode];var arm=result.Market;
            var ts=times[mode].Order().ToArray();var bs=allocated[mode].Order().ToArray();
            BigInteger delta=0,orderDelta=0,ownerNetL1=0;
            foreach(var t in arm.MarketTotals)
            {
                var key=(t.Tile,t.Buyer,t.Commodity);
                delta+=BigInteger.Abs(new BigInteger(t.AllocatedGoodsMicro)-baseline[key].AllocatedGoodsMicro);
                orderDelta+=BigInteger.Abs(new BigInteger(t.AllocatedGoodsMicro)-orderControl[key].AllocatedGoodsMicro);
            }
            foreach(var owner in owners)
            {
                var prior=Net(fine,owner);var actual=Net(arm,owner);
                ownerNetL1+=BigInteger.Abs(actual-prior);
                Console.WriteLine($"GA_PROVINCE_MATCHED_OWNER physical={physical} stock={stock} mode={mode} owner={owner.Value} reference_net={prior} net={actual}");
            }
            bool Cross(FoundationRiverShadowSale s)=>regions[s.Source.FineStrategicCellId]!=regions[s.Destination.FineStrategicCellId];
            bool Short(FoundationRiverShadowSale s)=>s.Route.Links.Count<=3&&s.Route.Links.All(l=>l.Kind==FoundationMixedFreightLinkKind.Ground);
            bool Via(FoundationRiverShadowSale s)=>s.Route.Links.Any(l=>l.GroundEdge is { } e&&corridor.Contains(e.Value));
            ulong cross=Sum(arm.Sales.Where(Cross).Select(s=>s.GoodsMicro));
            ulong parallel=Sum(arm.Sales.Where(s=>Cross(s)&&Short(s)&&!Via(s)).Select(s=>s.GoodsMicro));
            ulong international=Sum(arm.Sales.Where(s=>s.Seller!=s.Buyer).Select(s=>s.GoodsMicro));
            if(!IsFine(mode))
            {
                foreach(var g in arm.Sales.GroupBy(s=>(partition.Component(s.Destination),s.Commodity)))
                {
                    ulong demand=Sum(market.MarketDemand.Where(d=>partition.Component(d.Tile)==g.Key.Item1&&d.Commodity==g.Key.Commodity).Select(d=>d.DemandMicro));
                    ulong goods=Sum(g.Select(s=>s.GoodsMicro));
                    ulong price=checked((ulong)FoundationPhysicalMarginalIntegratedUtility.IntegerSqrt(
                        new BigInteger(demand)*1_000_000UL*1_000_000UL/goods));
                    Assert.All(g,s=>Assert.Equal(price,s.PriceMicro));
                }
            }
            Console.WriteLine($"GA_PROVINCE_MATCHED_SUMMARY physical={physical} stock={stock} mode={mode} samples={ts.Length} median_us={(ts[(ts.Length-1)/2]+ts[ts.Length/2])/2} min_us={ts[0]} max_us={ts[^1]} median_alloc_bytes={(bs[(bs.Length-1)/2]+bs[bs.Length/2])/2} lots={market.SupplyLots.Count} physical_markets={market.MarketDemand.Count} pools={partition.PoolCount} order_changed={!ordered.SequenceEqual(market.SupplyLots)} sold={arm.SoldGoodsMicro} sales={arm.Sales.Count} cross_region={cross} short_parallel={parallel} international={international} delivery_l1_micro={delta} order_control_l1_micro={orderDelta} owner_net_l1_scaled={ownerNetL1} gross_scaled={arm.GrossScaled} freight_scaled={arm.FreightScaled} net_scaled={arm.NetScaled}");
            Console.WriteLine($"GA_ECON_INTEGRATED_MEMORY physical={physical} stock={stock} mode={mode} samples={ts.Length} gc0={collections[mode][0]} gc1={collections[mode][1]} gc2={collections[mode][2]} max_observed_managed_bytes={observedHeap[mode].Max()} max_observed_working_set_bytes={observedWorkingSet[mode].Max()} scope=shared_process_post_close");
            // Profile a separate replay, never mix instrumentation with timing.
            using var phases=FoundationTurnProfiler.Begin(true)!;
            VerifyRepeat(mode,Close(mode));
            foreach(var row in phases.Read())
                Console.WriteLine($"GA_PROVINCE_MATCHED_PHASE physical={physical} stock={stock} mode={mode} phase={row.Phase} calls={row.Calls} inclusive_us={row.ElapsedMicroseconds} thread_alloc_bytes={row.AllocatedBytes}");
        }

        void VerifyRepeat(string mode,SuefEconomicCloseResult result)
        {
            var arm=result.Market;var first=reference[mode];
            Assert.Equal(expected,arm.SoldGoodsMicro);
            Assert.Equal(arm.GrossScaled,arm.FreightScaled+arm.TreasuryCreditScaled);
            Assert.All(arm.Sales,s=>Assert.True(s.NetScaled.Sign>=0));
            Assert.Equal(first.Market.Sales.Select(s=>(s.Ordinal,s.Seller,s.Buyer,s.Source,s.Destination,
                s.Commodity,s.Occupation,s.GoodsMicro,s.PriceMicro,s.GrossScaled,s.FreightScaled,s.TollScaled,s.TaxScaled,s.NetScaled)).ToArray(),
                arm.Sales.Select(s=>(s.Ordinal,s.Seller,s.Buyer,s.Source,s.Destination,s.Commodity,s.Occupation,
                    s.GoodsMicro,s.PriceMicro,s.GrossScaled,s.FreightScaled,s.TollScaled,s.TaxScaled,s.NetScaled)).ToArray());
            if(IsFine(mode))
            {
                Assert.Equal(first.Market.MarketTotals.ToArray(),arm.MarketTotals.ToArray());
                for(int i=0;i<arm.Sales.Count;i++)
                {
                    var a=first.Market.Sales[i];var b=arm.Sales[i];
                    Assert.Equal(a.Route.Links.ToArray(),b.Route.Links.ToArray());
                    Assert.Equal(a.ExactAutonomyRoute!.Cost,b.ExactAutonomyRoute!.Cost);
                    Assert.Equal(a.ExactAutonomyRoute.Steps.ToArray(),b.ExactAutonomyRoute.Steps.ToArray());
                }
                // Compare actual independent receipts, not just the
                // winning search witnesses or aggregate financial totals.
                Assert.Equal(first.Market.RouteAudits.Count,arm.RouteAudits.Count);
                for(int i=0;i<arm.RouteAudits.Count;i++)
                {
                    var a=first.Market.RouteAudits[i];var b=arm.RouteAudits[i];
                    Assert.Equal(a.Seller,b.Seller);Assert.Equal(a.CargoUnitCode,b.CargoUnitCode);
                    Assert.Equal(a.DeliveredCargoMicro,b.DeliveredCargoMicro);
                    Assert.Equal(a.TraversalCargoMicro,b.TraversalCargoMicro);
                    Assert.Equal(a.CoastalScaleCargoMicro,b.CoastalScaleCargoMicro);
                    Assert.Equal(a.PhysicalFreightScaled,b.PhysicalFreightScaled);
                    Assert.Equal(a.ExternalTollsScaled,b.ExternalTollsScaled);
                    Assert.Equal(a.Loads.ToArray(),b.Loads.ToArray());
                    Assert.Equal(a.OwnerTolls.ToArray(),b.OwnerTolls.ToArray());
                    Assert.Equal(a.CoastalScaleLoads.ToArray(),b.CoastalScaleLoads.ToArray());
                    Assert.Equal(a.Deliveries.Count,b.Deliveries.Count);
                    for(int j=0;j<b.Deliveries.Count;j++)
                    {
                        var x=a.Deliveries[j];var y=b.Deliveries[j];
                        Assert.Equal((x.DeliveryOrdinal,x.Commodity,x.CargoMicro,x.Origin,x.Destination,x.PhysicalFreightScaled,x.ExternalTollsScaled),
                            (y.DeliveryOrdinal,y.Commodity,y.CargoMicro,y.Origin,y.Destination,y.PhysicalFreightScaled,y.ExternalTollsScaled));
                        Assert.Equal(x.Steps.ToArray(),y.Steps.ToArray());
                        Assert.Equal(x.CoastalScales.ToArray(),y.CoastalScales.ToArray());
                    }
                }
                Assert.Equal(first.NextAquaticHistory.Memory.Count,result.NextAquaticHistory.Memory.Count);
                Assert.All(first.NextAquaticHistory.Memory,p=>Assert.Equal(p.Value,result.NextAquaticHistory.Memory[p.Key]));
                Assert.Equal(first.NextAquaticHistory.References.Count,result.NextAquaticHistory.References.Count);
                Assert.All(first.NextAquaticHistory.References,p=>Assert.Equal(p.Value,result.NextAquaticHistory.References[p.Key]));
            }
            Assert.Equal(first.Accounting.Accounts.ToArray(),result.Accounting.Accounts.ToArray());
            Assert.Equal(first.NextAquaticHistory.Quotes.ToArray(),result.NextAquaticHistory.Quotes.ToArray());
        }
    }
}
