using System.Diagnostics;
using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Detached source-aggregation admission census and lossless economic
// projection. No relocated production, invented route, or price override.
internal static class SuefProvinceConsolidationAudit
{
    private sealed record Source(FoundationPhysicalSupplyLot Lot,StrategicCellId Component,
        Dictionary<StrategicCellId,BigInteger> PoolCosts);
    private enum RouteClass { SameTile, ShortGround, LongGround, Mixed }
    private sealed record Flow(StrategicCellId Origin,StrategicCellId Destination,
        CivilizationId Seller,CivilizationId Buyer,PhysicalWorkerOccupation Occupation,
        CommodityId Commodity,RouteClass Class,ulong Goods,ulong Cargo,BigInteger Gross,
        BigInteger Freight,BigInteger Toll,BigInteger Tax,BigInteger Net);
    internal static void Read(SuefAquaticResourceScope.Shared.ExactOpening opening,
        FoundationPhysicalCommodityMarketInputs market,FoundationProvincePriceDiagnostic pools,
        FoundationRiverShadowArm arm,FoundationCommodityCargoConversionPolicy cargo,
        IReadOnlyDictionary<StrategicCellId,StrategicCellId> regions,int physical,string stock)
    {
        ulong Sum(IEnumerable<ulong> values)=>values.Aggregate(0UL,(a,b)=>checked(a+b));
        BigInteger Money<T>(IEnumerable<T> rows,Func<T,BigInteger> read)
            =>rows.Aggregate(BigInteger.Zero,(a,b)=>a+read(b));
        var demands=market.MarketDemand.ToLookup(d=>d.Commodity);
        var sources=new List<Source>();
        long start=Stopwatch.GetTimestamp();
        // Query exact native routes for every original productive origin;
        // include unsold opportunities, unlike the retrospective flow audit.
        foreach(var seller in market.SupplyLots.GroupBy(l=>l.Owner).OrderBy(g=>g.Key.Value))
        {
            var local=opening.Sellers[seller.Key];
            var search=local.CreateSearch();
            foreach(var origin in seller.GroupBy(l=>l.Tile).OrderBy(g=>g.Key.FineStrategicCellId.Value))
            {
                var targets=origin.SelectMany(l=>demands[l.Commodity]).Select(d=>d.Tile)
                    .Distinct().OrderBy(t=>t.FineStrategicCellId.Value).ToArray();
                var routes=local.FindKnownRoutes(search,origin.Key.FineStrategicCellId,
                    targets.Select(t=>t.FineStrategicCellId));
                foreach(var lot in origin)
                {
                    var costs=demands[lot.Commodity].Where(d=>routes[d.Tile.FineStrategicCellId] is not null)
                        .GroupBy(d=>pools.Component(d.Tile))
                        .ToDictionary(g=>g.Key,g=>g.Max(d=>routes[d.Tile.FineStrategicCellId]!.Cost.Exact));
                    var component=pools.Component(lot.Tile);
                    Assert.Contains(component,costs.Keys);
                    sources.Add(new(lot,component,costs));
                }
            }
        }
        long queryUs=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        var groups=sources.GroupBy(s=>(s.Component,s.Lot.Owner,s.Lot.Occupation,s.Lot.Commodity)).ToArray();
        // Stronger screening than a province key: a common reachable
        // destination-pool set. This is necessary for this proposed
        // batching policy, not sufficient for joint residual-cap allocation.
        string Signature(Source s)=>string.Join(",",s.PoolCosts.Keys.OrderBy(k=>k.Value).Select(k=>k.Value));
        var compatible=groups.SelectMany(g=>g.GroupBy(Signature)).Select(g=>g.ToArray()).ToArray();
        Assert.Equal(market.SupplyLots.Count,compatible.Sum(g=>g.Length));
        Assert.Equal(market.TotalActiveCapacityMicroPerTurn,Sum(compatible.SelectMany(g=>g).Select(s=>s.Lot.CapacityMicroPerTurn)));
        int equalProxyGroups=0,divergentGroups=0;
        ulong multiGoods=0,equalProxyGoods=0;
        BigInteger maxSpread=0;
        long sourcePoolQuotes=sources.Sum(s=>(long)s.PoolCosts.Count);
        long batchPoolQuotes=compatible.Sum(g=>(long)g[0].PoolCosts.Count);
        foreach(var group in compatible.Where(g=>g.Length>1))
        {
            ulong goods=Sum(group.Select(s=>s.Lot.CapacityMicroPerTurn));
            multiGoods=checked(multiGoods+goods);
            bool same=true;
            foreach(var destination in group[0].PoolCosts.Keys)
            {
                var values=group.Select(s=>s.PoolCosts[destination]).ToArray();
                BigInteger spread=values.Max()-values.Min();
                maxSpread=BigInteger.Max(maxSpread,spread);
                if(spread!=0)same=false;
            }
            if(same){equalProxyGroups++;equalProxyGoods=checked(equalProxyGoods+goods);}
            else divergentGroups++;
        }
        Console.WriteLine($"GA_PROVINCE_SOURCE_BATCH physical={physical} stock={stock} lots={sources.Count} component_owner_lots={groups.Length} compatible_batches={compatible.Length} multi_batches={compatible.Count(g=>g.Length>1)} multi_goods={multiGoods} equal_proxy_batches={equalProxyGroups} equal_proxy_goods={equalProxyGoods} divergent_batches={divergentGroups} max_proxy_spread={maxSpread} source_pool_quotes={sourcePoolQuotes} possible_batch_pool_quotes={batchPoolQuotes} audit_query_us={queryUs}");

        // Consolidate actual sales, not estimates. Keep the route category
        // separate so short direct imports cannot disappear in the ledger.
        // Original sales and their exact witnesses remain authoritative.
        RouteClass Classify(FoundationRiverShadowSale s)=>s.Source==s.Destination?RouteClass.SameTile:
            s.Route.Links.Count==0||s.Route.Links.Any(l=>l.Kind!=FoundationMixedFreightLinkKind.Ground)?RouteClass.Mixed:
            s.Route.Links.Count<=3?RouteClass.ShortGround:RouteClass.LongGround;
        start=Stopwatch.GetTimestamp();
        var rows=arm.Sales.GroupBy(s=>(Origin:pools.Component(s.Source),Destination:pools.Component(s.Destination),
            s.Seller,s.Buyer,s.Occupation,s.Commodity,Class:Classify(s)))
            .Select(g=>new Flow(g.Key.Origin,g.Key.Destination,g.Key.Seller,g.Key.Buyer,g.Key.Occupation,
                g.Key.Commodity,g.Key.Class,Sum(g.Select(s=>s.GoodsMicro)),
                Sum(g.Select(s=>cargo.CargoMicro(s.Commodity,s.GoodsMicro))),
                Money(g,s=>s.GrossScaled),Money(g,s=>s.FreightScaled),Money(g,s=>s.TollScaled),
                Money(g,s=>s.TaxScaled),Money(g,s=>s.NetScaled))).ToArray();
        long ledgerUs=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        Assert.Equal(arm.SoldGoodsMicro,Sum(rows.Select(r=>r.Goods)));
        Assert.Equal(Sum(arm.Sales.Select(s=>cargo.CargoMicro(s.Commodity,s.GoodsMicro))),Sum(rows.Select(r=>r.Cargo)));
        Assert.Equal(arm.GrossScaled,Money(rows,r=>r.Gross));
        Assert.Equal(arm.FreightScaled,Money(rows,r=>r.Freight));
        Assert.Equal(arm.TollScaled,Money(rows,r=>r.Toll));
        Assert.Equal(arm.TaxScaled,Money(rows,r=>r.Tax));
        Assert.Equal(arm.NetScaled,Money(rows,r=>r.Net));
        Assert.All(rows,r=>Assert.Equal(r.Gross,r.Freight+r.Toll+r.Tax+r.Net));
        var byOwner=rows.ToLookup(r=>(r.Seller,r.Buyer,r.Occupation,r.Commodity));
        foreach(var group in arm.Sales.GroupBy(s=>(s.Seller,s.Buyer,s.Occupation,s.Commodity)))
        {
            var compact=byOwner[group.Key];
            Assert.Equal(Sum(group.Select(s=>s.GoodsMicro)),Sum(compact.Select(r=>r.Goods)));
            Assert.Equal(Money(group,s=>s.NetScaled),Money(compact,r=>r.Net));
            Assert.Equal(Money(group,s=>s.TaxScaled),Money(compact,r=>r.Tax));
            Assert.Equal(Money(group,s=>s.TollScaled),Money(compact,r=>r.Toll));
            Assert.Equal(Money(group,s=>s.FreightScaled),Money(compact,r=>r.Freight));
        }
        ulong shortCross=Sum(rows.Where(r=>r.Class==RouteClass.ShortGround&&regions[r.Origin]!=regions[r.Destination]).Select(r=>r.Goods));
        Assert.Equal(Sum(arm.Sales.Where(s=>Classify(s)==RouteClass.ShortGround&&
            regions[s.Source.FineStrategicCellId]!=regions[s.Destination.FineStrategicCellId]).Select(s=>s.GoodsMicro)),shortCross);
        Console.WriteLine($"GA_PROVINCE_FLOW_LEDGER physical={physical} stock={stock} physical_sales={arm.Sales.Count} consolidated_rows={rows.Length} short_cross={shortCross} short_ground_rows={rows.Count(r=>r.Class==RouteClass.ShortGround)} mixed_rows={rows.Count(r=>r.Class==RouteClass.Mixed)} goods={arm.SoldGoodsMicro} ledger_us={ledgerUs}");
    }
}
