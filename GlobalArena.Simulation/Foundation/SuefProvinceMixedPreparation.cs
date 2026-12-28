using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Small, explicitly bounded qualification opening. Ground and water must
// see the SAME native repriced graph (prior congestion and consolidation).
// No fine market result is required. No all-pairs search on fine tiles.
internal sealed record SuefProvinceMixedPreparation(SuefProvinceLocalEconomy Local,
    SuefProvinceSharedDemand Shared,SuefProvinceGroundCorridors Ground,
    SuefProvinceAquaticGateways Aquatic,IReadOnlyList<SuefProvinceAquaticBatch> Batches,
    SuefProvinceMixedNetwork Network,long RequestedWaterTargets,int WaterSearches)
{
    internal IReadOnlyList<SuefProvinceGroundCostAdmission> Costs {get;init;}=Array.Empty<SuefProvinceGroundCostAdmission>();

    internal static SuefProvinceMixedPreparation Prepare(ulong cycle,
        FoundationPhysicalCommodityMarketInputs market,Func<PhysicalTacticalTileId,StrategicCellId> provinceOf,
        SuefAquaticResourceScope.Shared.ExactOpening opening,long maximumWaterTargets,
        SuefProvinceConsumptionHistory? history=null,bool refineEconomicSites=false)
    {
        if(maximumWaterTargets<0)throw new ArgumentOutOfRangeException(nameof(maximumWaterTargets));
        using var total=FoundationTurnProfiler.Measure("province.mixed_preparation.total");
        var costs=opening.Sellers.OrderBy(p=>p.Key.Value).Select(p=>
        {
            var exact=p.Value;var graph=exact.Graph;
            if(graph.Seller!=p.Key)throw new ArgumentException("Foreign native seller graph.");
            var nodes=graph.Locations.Where(n=>n.Kind==FoundationMixedLocationKind.GroundTile)
                .ToDictionary(n=>n.Ordinal,n=>new PhysicalTacticalTileId(graph.PhysicalParameters,new StrategicCellId(n.Ordinal)));
            var links=graph.Links.Where(l=>l.Kind==FoundationMixedFreightLinkKind.Ground).Select(l=>
            {
                if(exact.Directed(l.A,l.B).Exact!=l.AtoBHalfMicro||exact.Directed(l.B,l.A).Exact!=l.BtoAHalfMicro)
                    throw new InvalidOperationException("Ground rates differ from the frozen native opening.");
                return new SuefProvinceGroundCostLink(nodes[l.A.Ordinal],nodes[l.B.Ordinal],
                    l.InventoryEdge??throw new InvalidOperationException("Missing native ground edge."),
                    l.AtoBHalfMicro,l.BtoAHalfMicro,l.SellerTariffHalfMicro,l.ReferenceCargoMicro,l.InfrastructureOwner);
            }).ToArray();
            return new SuefProvinceGroundCostAdmission(p.Key,Array.AsReadOnly(nodes.Values.OrderBy(t=>t.FineStrategicCellId.Value).ToArray()),
                Array.AsReadOnly(links));
        }).ToArray();
        var local=SuefProvinceLocalEconomy.Prepare(cycle,market,provinceOf,costs.Select(c=>
            new SuefProvinceGroundAdmission(c.Owner,c.Land,Array.AsReadOnly(c.Links.Select(l=>
                new SuefProvinceGroundConnection(l.A,l.B)).ToArray()))),refineEconomicSites);
        var shared=SuefProvinceSharedDemand.Prepare(local);
        SuefProvinceAquaticGateways aquatic;
        using(FoundationTurnProfiler.Measure("province.mixed_preparation.gateways"))
            aquatic=SuefProvinceAquaticGateways.Prepare(local,opening.Sellers);
        var groups=aquatic.Gateways.GroupBy(g=>g.Key.Domain.Owner).Select(g=>g.Select(x=>x.Key).ToArray()).ToArray();
        long targets=groups.Aggregate(0L,(sum,g)=>checked(sum+(long)g.Length*(g.Length-1)));
        // The initial lab enumerates only representative gateway pairs.
        // Do not silently drop routes or grant new rights at the limit.
        if(targets>maximumWaterTargets)
            throw new InvalidOperationException($"Provincial aquatic qualification exceeds explicit gateway target budget. requested={targets} budget={maximumWaterTargets} gateways={aquatic.Gateways.Count}");
        var batches=new List<SuefProvinceAquaticBatch>();
        using(FoundationTurnProfiler.Measure("province.mixed_preparation.water_routes"))
            foreach(var group in groups)
                foreach(var source in group)
                    if(group.Length>1)batches.Add(aquatic.Qualify(source,group.Where(t=>t!=source)));
        SuefProvinceGroundCorridors ground;
        using(FoundationTurnProfiler.Measure("province.mixed_preparation.ground_corridors"))
            ground=SuefProvinceGroundCorridors.Prepare(local,costs,history:history,aquatic:aquatic,sharedDemand:shared);
        var network=SuefProvinceMixedNetwork.Compile(ground.AnchorDomains,ground.PassageQuotes,
            ground.TransitQuotes,ground.GatewayAccess,batches.SelectMany(b=>b.Quotes),allowInternalCrossings:refineEconomicSites);
        if(batches.Sum(b=>(long)b.RequestedTargets)!=targets)
            throw new InvalidOperationException("Gateway qualification budget mismatch.");
        return new(local,shared,ground,aquatic,batches.AsReadOnly(),network,targets,batches.Sum(b=>b.Searches)){Costs=Array.AsReadOnly(costs)};
    }
}
