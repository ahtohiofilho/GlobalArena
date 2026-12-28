using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed partial class SuefProvinceGroundCorridors
{
    // Regions are actual contiguous geographic neighbors, independent
    // of ownership, economic size and whether a seller knows the border.
    internal static IReadOnlyDictionary<StrategicCellId,HashSet<StrategicCellId>> RegionalRings(
        StrategicTopology topology,IReadOnlyDictionary<StrategicCellId,StrategicCellId> regions)
    {
        var rings=regions.Values.Distinct().ToDictionary(p=>p,p=>new HashSet<StrategicCellId>{p});
        foreach(var edge in topology.Edges)
        {
            var a=regions[edge.IncidentCellIds[0]];var b=regions[edge.IncidentCellIds[1]];
            if(a!=b){rings[a].Add(b);rings[b].Add(a);}
        }
        return rings;
    }

    // Site-resolved quantities/prices are independent of routing
    // resolution. The existing coarse network has NOT been subdivided.
    // One global frontier per productive coarse domain, one ground
    // frontier per distinct seller/source site, confined to its ring.
    // Only successful receipt paths are materialized after clearing.
    internal SuefProvinceSharedMarketPlan ClearHybrid(SuefProvinceLocalEconomy coarse,
        SuefProvinceLocalEconomy sites,SuefProvinceSharedDemand shared,
        IReadOnlyList<SuefProvinceGroundCostAdmission> costs,SuefProvinceMixedNetwork network,
        IReadOnlyDictionary<StrategicCellId,HashSet<StrategicCellId>> rings,
        FoundationCommodityCargoConversionPolicy cargo,IReadOnlyDictionary<CivilizationId,uint> taxes,
        Action<IReadOnlyList<SuefProvinceMarketQuote>>? inspectQuotes=null)
    {
        if(coarse.SiteRefined||!sites.SiteRefined||coarse.Gross.SourceCycle!=SourceCycle||
            sites.Gross.SourceCycle!=SourceCycle||shared.SourceCycle!=SourceCycle)
            throw new ArgumentException("Require matching coarse routing and fine economic inventories.");
        var poolTiles=shared.Members.GroupBy(m=>m.Pool).ToDictionary(g=>g.Key,g=>g.Select(m=>m.Tile).Distinct().Single());
        var admissions=sites.ReadDemandAdmissions();
        var buyers=shared.Pools.SelectMany(p=>admissions[poolTiles[p.Key]].Select(d=>
            (Pool:p.Key,Tile:poolTiles[p.Key],Domain:coarse.DomainOf(d.Owner,poolTiles[p.Key]))))
            .ToLookup(b=>(b.Domain.Owner,b.Pool.Commodity));
        var sources=sites.Domains.SelectMany(d=>d.Quantities.Where(q=>q.ProducedMicro>0UL)
            .Select(q=>new SuefProvinceMarketSupply(new(d.Key,q.Commodity),q.ProducedMicro))).ToArray();
        var sourceTiles=sources.Select(s=>s.Key.Domain).Distinct().ToDictionary(d=>d,d=>
            sites.TryEconomicAnchor(d,out var t)?t:throw new InvalidOperationException("Missing economic source site."));
        var coarseOrigin=sourceTiles.ToDictionary(p=>p.Key,p=>coarse.DomainOf(p.Key.Owner,p.Value));
        var global=new Dictionary<SuefProvinceLocalDomainKey,IReadOnlyDictionary<SuefProvinceLocalDomainKey,SuefProvinceMixedRoute?>>();
        using(FoundationTurnProfiler.Measure("province.hybrid_global_routes"))
        foreach(var group in sources.GroupBy(s=>coarseOrigin[s.Key.Domain]))
        {
            var targets=group.SelectMany(s=>buyers[(s.Key.Domain.Owner,s.Key.Commodity)]).Select(b=>b.Domain).Distinct().ToArray();
            if(targets.Length>0)global.Add(group.Key,network.FindRoutes(group.Key,targets));
        }
        var local=new Dictionary<SuefProvinceLocalDomainKey,Dictionary<PhysicalTacticalTileId,Label>>();
        var quotes=new List<SuefProvinceMarketQuote>();
        var byOwner=sources.ToLookup(s=>s.Key.Domain.Owner);
        using(FoundationTurnProfiler.Measure("province.hybrid_regional_quotes"))
        foreach(var seller in costs.OrderBy(c=>c.Owner.Value))
        {
            var outgoing=seller.Land.ToDictionary(t=>t,_=>new List<Arc>());
            foreach(var edge in seller.Links.OrderBy(e=>e.Edge.FineStrategicEdgeId.Value))
            {
                outgoing[edge.A].Add(new(edge.A,edge.B,edge.Edge,edge.AB,edge.Tariff,edge.ReferenceCargo,edge.InfrastructureOwner));
                outgoing[edge.B].Add(new(edge.B,edge.A,edge.Edge,edge.BA,edge.Tariff,edge.ReferenceCargo,edge.InfrastructureOwner));
            }
            var province=seller.Land.ToDictionary(t=>t,t=>coarse.DomainOf(seller.Owner,t).Province);
            foreach(var group in byOwner[seller.Owner].GroupBy(s=>s.Key.Domain))
            {
                var origin=sourceTiles[group.Key];var ring=rings[group.Key.Province];
                var pending=group.SelectMany(s=>buyers[(seller.Owner,s.Key.Commodity)])
                    .Where(b=>ring.Contains(b.Domain.Province)).Select(b=>b.Tile).ToHashSet();
                var labels=new Dictionary<PhysicalTacticalTileId,Label>{{origin,new(BigInteger.Zero,BigInteger.Zero,null)}};
                var queue=new PriorityQueue<PhysicalTacticalTileId,(BigInteger Cost,ulong Tile)>();
                queue.Enqueue(origin,(BigInteger.Zero,origin.FineStrategicCellId.Value));
                while(pending.Count>0&&queue.TryDequeue(out var at,out var priority))
                {
                    var label=labels[at];if(label.Cost!=priority.Cost)continue;
                    pending.Remove(at);if(pending.Count==0)break;
                    foreach(var arc in outgoing[at])
                    {
                        if(!ring.Contains(province[arc.To]))continue;
                        var cost=label.Cost+arc.Rate+arc.Tariff;
                        if(labels.TryGetValue(arc.To,out var old)&&old.Cost<=cost)continue;
                        labels[arc.To]=new(label.Physical+arc.Rate,label.Tariff+arc.Tariff,arc);
                        queue.Enqueue(arc.To,(cost,arc.To.FineStrategicCellId.Value));
                    }
                }
                local.Add(group.Key,labels);
                foreach(var source in group)
                    foreach(var buyer in buyers[(seller.Owner,source.Key.Commodity)])
                    {
                        var route=GlobalRoute(source.Key.Domain,buyer.Domain);
                        var rate=GlobalRate(source.Key.Domain,buyer.Domain,buyer.Tile,route);
                        var direct=labels.GetValueOrDefault(buyer.Tile);
                        if(PreferDirect(direct,rate))
                            quotes.Add(new(source.Key,buyer.Pool,direct!.Physical,direct.Tariff));
                        else if(rate is { } value)
                            quotes.Add(new(source.Key,buyer.Pool,value.Physical,value.Tariff));
                    }
            }
        }
        SuefProvinceMixedRoute? GlobalRoute(SuefProvinceLocalDomainKey source,SuefProvinceLocalDomainKey target)
            =>global.TryGetValue(coarseOrigin[source],out var paths)?paths.GetValueOrDefault(target):null;
        (BigInteger Physical,BigInteger Tariff)? GlobalRate(SuefProvinceLocalDomainKey source,
            SuefProvinceLocalDomainKey target,PhysicalTacticalTileId tile,SuefProvinceMixedRoute? route)
        {
            if(route is null)return null;
            var a=_settlementTrees[coarseOrigin[source]].Reverse[sourceTiles[source]];
            var b=_settlementTrees[target].Forward[tile];
            return (a.Physical+route.PhysicalHalfMicro+b.Physical,a.Tariff+route.TariffHalfMicro+b.Tariff);
        }
        static bool PreferDirect(Label? direct,(BigInteger Physical,BigInteger Tariff)? other)
            =>direct is not null&&(other is null||direct.Cost<=other.Value.Physical+other.Value.Tariff);
        inspectQuotes?.Invoke(quotes.AsReadOnly());
        SuefProvinceMarketPlan market;
        using(FoundationTurnProfiler.Measure("province.hybrid_clearing"))
            market=SuefProvinceMarketClearing.Clear(SourceCycle,sources,shared.Pools,quotes,cargo,taxes,
                new HashSet<(SuefProvinceSupplyKey,SuefProvincePricePoolKey)>(),protectZeroCostCapacity:true);
        using var materialize=FoundationTurnProfiler.Measure("province.hybrid_receipt_paths");
        int regional=0;
        var receipts=market.Receipts.Select(r=>
        {
            var source=r.Source.Domain;var tile=poolTiles[r.Target];
            var target=coarse.DomainOf(source.Owner,tile);
            var route=GlobalRoute(source,target);var rate=GlobalRate(source,target,tile,route);
            var labels=local[source];var direct=labels.GetValueOrDefault(tile);
            if(!PreferDirect(direct,rate))
                return new SuefProvinceReceiptRoute(target,route??throw new InvalidOperationException("Missing global witness."))
                    {PhysicalSource=coarseOrigin[source]};
            var path=new List<SuefProvinceDirectGroundStep>();var cursor=tile;
            while(cursor!=sourceTiles[source])
            {
                var step=labels[cursor].Step??throw new InvalidOperationException("Missing regional witness.");
                path.Add(new(step.From,step.To,step.Edge,step.Rate,step.Tariff,step.Reference,step.InfrastructureOwner));
                cursor=step.From;
            }
            path.Reverse();regional++;
            return new SuefProvinceReceiptRoute(target,new(direct!.Physical,direct.Tariff,Array.Empty<SuefProvinceMixedLeg>()))
                {PhysicalSource=coarseOrigin[source],DirectGround=path.AsReadOnly()};
        }).ToArray();
        return new(market,global.Count,quotes.Count,Array.AsReadOnly(receipts))
            {RegionalSearches=local.Count,RegionalReceipts=regional};
    }
}
