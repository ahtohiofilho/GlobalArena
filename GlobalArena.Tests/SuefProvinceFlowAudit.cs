using System.Diagnostics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Evaluate routing approximation on accepted real market deliveries, not
// on an unweighted all-pairs matrix. Never reallocate or settle these sales.
internal static class SuefProvinceFlowAudit
{
    private sealed class Volume
    {
        internal int Sales;
        internal ulong Goods;
        internal ulong Cargo;
        internal void Add(FoundationRiverShadowSale sale,FoundationCommodityCargoConversionPolicy cargo)
        {
            Sales++;
            Goods=checked(Goods+sale.GoodsMicro);
            Cargo=checked(Cargo+cargo.CargoMicro(sale.Commodity,sale.GoodsMicro));
        }
    }

    internal static void Read(SuefAquaticResourceScope.Shared.ExactOpening opening,
        FoundationPhysicalCommodityMarketInputs inputs,FoundationRiverShadowArm market,
        FoundationCommodityCargoConversionPolicy cargo,
        IReadOnlyDictionary<StrategicCellId,StrategicCellId> regions,
        HashSet<ulong> corridor,int physical,string stock)
    {
        StrategicCellId Province(PhysicalTacticalTileId tile)=>regions[tile.FineStrategicCellId];
        bool Cross(FoundationRiverShadowSale s)=>Province(s.Source)!=Province(s.Destination);
        bool UsesCorridor(FoundationRiverShadowSale s)=>s.Route.Links.Any(l=>
            l.GroundEdge is { } e&&corridor.Contains(e.Value));
        var all=new Volume();var local=new Volume();var shortGround=new Volume();
        var longGround=new Volume();var mixed=new Volume();var cross=new Volume();
        var crossShort=new Volume();var crossShortParallel=new Volume();
        var crossParallel=new Volume();var international=new Volume();
        var ground=new List<FoundationRiverShadowSale>();
        foreach(var sale in market.Sales)
        {
            all.Add(sale,cargo);
            if(Cross(sale))
            {
                cross.Add(sale,cargo);
                if(!UsesCorridor(sale))crossParallel.Add(sale,cargo);
            }
            if(sale.Seller!=sale.Buyer)international.Add(sale,cargo);
            if(sale.Source==sale.Destination){local.Add(sale,cargo);continue;}
            if(sale.Route.Links.Count==0||sale.Route.Links.Any(l=>l.Kind!=FoundationMixedFreightLinkKind.Ground))
            {mixed.Add(sale,cargo);continue;}
            ground.Add(sale);
            if(sale.Route.Links.Count<=3)
            {
                shortGround.Add(sale,cargo);
                if(Cross(sale))
                {
                    crossShort.Add(sale,cargo);
                    if(!UsesCorridor(sale))crossShortParallel.Add(sale,cargo);
                }
            }
            else longGround.Add(sale,cargo);
        }
        Assert.Equal(market.SoldGoodsMicro,all.Goods);
        Assert.Equal(all.Goods,checked(local.Goods+shortGround.Goods+longGround.Goods+mixed.Goods));
        Assert.Equal(all.Cargo,checked(local.Cargo+shortGround.Cargo+longGround.Cargo+mixed.Cargo));
        Assert.Equal(market.RemoteGoodsMicro,checked(shortGround.Goods+longGround.Goods+mixed.Goods));
        Assert.NotEmpty(ground);
        foreach(var (kind,v) in new[]{("all",all),("same_tile",local),("ground_1_3",shortGround),
            ("ground_4_plus",longGround),("mixed_or_other",mixed),("cross_province",cross),
            ("cross_province_short_ground",crossShort),("cross_province_short_parallel",crossShortParallel),
            ("cross_province_parallel",crossParallel),("international",international)})
            Console.WriteLine($"GA_PROVINCE_FLOW physical={physical} stock={stock} category={kind} sales={v.Sales} goods={v.Goods} cargo={v.Cargo}");

        // Grouping-only lower-dimensional opportunity census. No new price
        // or implicit connectivity. Physical rows remain authoritative.
        var lots=inputs.SupplyLots.GroupBy(l=>(Province(l.Tile),l.Owner,l.Occupation,l.Commodity)).ToArray();
        var demand=inputs.DemandByCivilization.GroupBy(d=>(Province(d.Tile),d.Owner,d.Commodity)).ToArray();
        var markets=inputs.DemandByCivilization.GroupBy(d=>(Province(d.Tile),d.Commodity)).ToArray();
        var trade=market.Sales.GroupBy(s=>(Province(s.Source),Province(s.Destination),s.Seller,s.Buyer,s.Occupation,s.Commodity)).ToArray();
        ulong Sum(IEnumerable<ulong> values)=>values.Aggregate(0UL,(a,b)=>checked(a+b));
        Assert.Equal(inputs.TotalActiveCapacityMicroPerTurn,Sum(lots.Select(g=>Sum(g.Select(l=>l.CapacityMicroPerTurn)))));
        Assert.Equal(Sum(inputs.DemandByCivilization.Select(d=>d.DemandMicro)),Sum(demand.Select(g=>Sum(g.Select(d=>d.DemandMicro)))));
        Assert.Equal(market.SoldGoodsMicro,Sum(trade.Select(g=>Sum(g.Select(s=>s.GoodsMicro)))));
        Console.WriteLine($"GA_PROVINCE_GROUPING physical={physical} stock={stock} physical_lots={inputs.SupplyLots.Count} province_owner_lots={lots.Length} physical_demand_rows={inputs.DemandByCivilization.Count} province_owner_demand_rows={demand.Length} physical_markets={inputs.DemandByCivilization.Select(d=>(d.Tile,d.Commodity)).Distinct().Count()} province_markets={markets.Length} physical_sales={market.Sales.Count} province_owner_flows={trade.Length}");

        // Actual admitted seller graph, with all known positive-demand and
        // supply endpoints registered, not only hindsight sale destinations.
        // Only ground-only, nonlocal accepted sales are audited here.
        var exact=new Volume();var missed=new Volume();var overpriced=new Volume();
        var shortMissed=new Volume();var shortOverpriced=new Volume();
        int pairs=0,exactPairs=0,missedPairs=0,overpricedPairs=0,anchors=0,nodes=0;
        long directUs=0,sparseUs=0,directAlloc=0,sparseAlloc=0,setupUs=0;
        long sparseStates=0,sparseSettled=0,fineSettled=0;
        double maxExcess=0;
        foreach(var group in ground.GroupBy(s=>s.Seller).OrderBy(g=>g.Key.Value))
        {
            var graph=opening.Sellers[group.Key].Graph;
            var partition=graph.Locations.Where(n=>n.Kind==FoundationMixedLocationKind.GroundTile)
                .ToDictionary(n=>n.Ordinal,n=>regions[new StrategicCellId(n.Ordinal)].Value);
            var links=graph.Links.Where(l=>l.Kind==FoundationMixedFreightLinkKind.Ground).ToArray();
            var endpoints=inputs.DemandByCivilization.Select(d=>d.Tile)
                .Concat(inputs.SupplyLots.Where(l=>l.Owner==group.Key).Select(l=>l.Tile))
                .Select(t=>t.FineStrategicCellId.Value).Where(partition.ContainsKey).Distinct().Order().ToArray();
            var valid=endpoints.ToHashSet();
            Assert.All(group,s=>
            {
                Assert.Contains(s.Source.FineStrategicCellId.Value,valid);
                Assert.Contains(s.Destination.FineStrategicCellId.Value,valid);
            });
            long start=Stopwatch.GetTimestamp();
            var fine=new SuefProvinceGroundOverlay(partition,links,endpoints);
            var sparse=new SuefProvinceSparseCorridors(partition,links,endpoints);
            setupUs+=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            anchors+=sparse.Anchors;nodes+=partition.Count;
            var admitted=links.ToHashSet();
            foreach(var origin in group.GroupBy(s=>s.Source.FineStrategicCellId.Value).OrderBy(g=>g.Key))
            {
                var targets=origin.Select(s=>s.Destination.FineStrategicCellId.Value).Distinct().Order().ToArray();
                long bytes=GC.GetAllocatedBytesForCurrentThread();start=Stopwatch.GetTimestamp();
                var reference=fine.FindFine(origin.Key,targets);
                directUs+=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                directAlloc+=GC.GetAllocatedBytesForCurrentThread()-bytes;
                bytes=GC.GetAllocatedBytesForCurrentThread();start=Stopwatch.GetTimestamp();
                var candidate=sparse.Find(origin.Key,targets,SuefProvinceSparseCorridors.Mode.Candidate);
                sparseUs+=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                sparseAlloc+=GC.GetAllocatedBytesForCurrentThread()-bytes;
                var certified=sparse.Find(origin.Key,targets,SuefProvinceSparseCorridors.Mode.Certified);
                foreach(var target in targets)
                {
                    var minimum=reference[target];
                    Assert.NotNull(minimum); // accepted ground sale proves reachability
                    Assert.Equal(minimum!.Cost,certified[target]!.Cost);
                    var route=candidate[target];
                    pairs++;
                    if(route is null)missedPairs++;
                    else
                    {
                        Audit(origin.Key,target,route,admitted);
                        Assert.True(route.Cost>=minimum.Cost);
                        if(route.Cost==minimum.Cost)exactPairs++;
                        else
                        {
                            overpricedPairs++;
                            maxExcess=Math.Max(maxExcess,(double)(route.Cost-minimum.Cost)/(double)minimum.Cost);
                        }
                    }
                }
                foreach(var sale in origin)
                {
                    ulong destination=sale.Destination.FineStrategicCellId.Value;
                    var minimum=reference[destination]!;
                    var route=candidate[destination];
                    // Compare the accepted route's geometry to the same
                    // frozen additive ground rates, not its sale revenue.
                    var original=new SuefProvinceGroundOverlay.Route(
                        Cost(origin.Key,destination,sale.Route.Links),sale.Route.Links);
                    Audit(origin.Key,destination,original,admitted);
                    Assert.True(minimum.Cost<=original.Cost);
                    if(route is null)
                    {
                        missed.Add(sale,cargo);
                        if(sale.Route.Links.Count<=3)shortMissed.Add(sale,cargo);
                    }
                    else if(route.Cost==minimum.Cost)exact.Add(sale,cargo);
                    else
                    {
                        overpriced.Add(sale,cargo);
                        if(sale.Route.Links.Count<=3)shortOverpriced.Add(sale,cargo);
                    }
                }
            }
            sparseStates+=sparse.LocalStates;sparseSettled+=sparse.SparseSettled;fineSettled+=fine.FineSettled;
        }
        Assert.Equal(pairs,exactPairs+missedPairs+overpricedPairs);
        Assert.Equal(checked(shortGround.Goods+longGround.Goods),checked(exact.Goods+missed.Goods+overpriced.Goods));
        Assert.Equal(checked(shortGround.Cargo+longGround.Cargo),checked(exact.Cargo+missed.Cargo+overpriced.Cargo));
        // Any accepted ground path <=3 hops is itself an admitted shortcut.
        Assert.Equal(0UL,shortMissed.Goods);
        foreach(var (kind,v) in new[]{("exact",exact),("missed",missed),("overpriced",overpriced),
            ("short_missed",shortMissed),("short_overpriced",shortOverpriced)})
            Console.WriteLine($"GA_PROVINCE_FLOW_SPARSE physical={physical} stock={stock} category={kind} sales={v.Sales} goods={v.Goods} cargo={v.Cargo}");
        Console.WriteLine(FormattableString.Invariant($"GA_PROVINCE_FLOW_QUERY physical={physical} stock={stock} seller_nodes={nodes} seller_anchors={anchors} pairs={pairs} exact={exactPairs} missed={missedPairs} overpriced={overpricedPairs} max_excess={maxExcess:F6} setup_us={setupUs} direct_us={directUs} candidate_us={sparseUs} direct_alloc_bytes={directAlloc} candidate_alloc_bytes={sparseAlloc} local_states={sparseStates} sparse_settled_with_certification={sparseSettled} direct_settled={fineSettled}"));
    }

    private static UInt128 Cost(ulong source,ulong target,IReadOnlyList<FoundationSpillMixedLink> links)
    {
        ulong at=source;UInt128 cost=0UL;
        foreach(var link in links)
        {
            Assert.True(link.A.Ordinal==at||link.B.Ordinal==at);
            bool forward=link.A.Ordinal==at;
            cost=checked(cost+(forward?link.AtoBHalfMicro:link.BtoAHalfMicro)+link.SellerTariffHalfMicro);
            at=forward?link.B.Ordinal:link.A.Ordinal;
        }
        Assert.Equal(target,at);return cost;
    }

    private static void Audit(ulong source,ulong target,SuefProvinceGroundOverlay.Route route,
        HashSet<FoundationSpillMixedLink> links)
    {
        Assert.All(route.Links,l=>Assert.Contains(l,links));
        Assert.Equal(route.Cost,Cost(source,target,route.Links));
    }
}
