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
        string[] modes={"fine","pooled","order_only","joint"};
        var reference=new Dictionary<string,SuefEconomicCloseResult>();
        var times=modes.ToDictionary(m=>m,_=>new List<long>());
        var allocated=modes.ToDictionary(m=>m,_=>new List<long>());
        SuefEconomicCloseResult Close(string mode)
        {
            var diagnostic=mode=="fine"?null:new FoundationProvinceAllocationDiagnostic(regions,false,true,mode=="joint");
            return SuefEconomicClose.EvaluateExact(opening,mode=="order_only"?reordered:market,cargo,taxes,owners,
                expected,congestion,learning,diagnostic);
        }
        // One untimed warm-up per mode and four balanced rotations:
        // each mode occupies every ordinal once, on the same frozen input.
        foreach(var mode in modes)reference.Add(mode,Close(mode));
        for(int round=0;round<modes.Length;round++)
            for(int offset=0;offset<modes.Length;offset++)
            {
                string mode=modes[(round+offset)%modes.Length];
                long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                var result=Close(mode);
                long us=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                long alloc=GC.GetAllocatedBytesForCurrentThread()-bytes;
                times[mode].Add(us);allocated[mode].Add(alloc);
                VerifyRepeat(mode,result);
                Console.WriteLine($"GA_PROVINCE_MATCHED_SAMPLE physical={physical} stock={stock} mode={mode} round={round+1} position={offset+1} elapsed_us={us} thread_alloc_bytes={alloc}");
            }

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
            if(mode!="fine")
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
            Console.WriteLine($"GA_PROVINCE_MATCHED_SUMMARY physical={physical} stock={stock} mode={mode} samples=4 median_us={(ts[1]+ts[2])/2} min_us={ts[0]} max_us={ts[3]} median_alloc_bytes={(bs[1]+bs[2])/2} lots={market.SupplyLots.Count} physical_markets={market.MarketDemand.Count} pools={partition.PoolCount} order_changed={!ordered.SequenceEqual(market.SupplyLots)} sold={arm.SoldGoodsMicro} sales={arm.Sales.Count} cross_region={cross} short_parallel={parallel} international={international} delivery_l1_micro={delta} order_control_l1_micro={orderDelta} owner_net_l1_scaled={ownerNetL1} gross_scaled={arm.GrossScaled} freight_scaled={arm.FreightScaled} net_scaled={arm.NetScaled}");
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
            Assert.Equal(first.Accounting.Accounts.ToArray(),result.Accounting.Accounts.ToArray());
            Assert.Equal(first.NextAquaticHistory.Quotes.ToArray(),result.NextAquaticHistory.Quotes.ToArray());
        }
    }
}
