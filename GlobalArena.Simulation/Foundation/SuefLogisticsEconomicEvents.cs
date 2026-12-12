using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Discrete invalidation from actual commercial corridors and
/// commissioned assets. No speculative route queries or second market.
/// A lost flow is an observed trade change, not proof of a physical blockade.
/// Changes in cargo amount alone are not changes in corridor identity.</summary>
internal static class SuefLogisticsEconomicEvents
{
    private readonly record struct Flow(CivilizationId Seller,CivilizationId Buyer,
        PhysicalTacticalTileId Source,PhysicalTacticalTileId Destination,CommodityId Item);
    private readonly record struct Hop(FoundationMixedFreightLinkKind Kind,FoundationMixedLocation A,FoundationMixedLocation B);
    private static Dictionary<Flow,HashSet<Hop>> Corridors(IEnumerable<FoundationRiverShadowSale> sales)
    {
        var result=new Dictionary<Flow,HashSet<Hop>>();
        foreach(var sale in sales)
        {
            if(sale.GoodsMicro==0UL || sale.Source==sale.Destination) continue;
            var key=new Flow(sale.Seller,sale.Buyer,sale.Source,sale.Destination,sale.Commodity);
            if(!result.TryGetValue(key,out var hops)) result.Add(key,hops=new());
            foreach(var link in sale.Route.Links)
            {
                var a=link.A; var b=link.B;
                if(((int)a.Kind,a.Ordinal).CompareTo(((int)b.Kind,b.Ordinal))>0) (a,b)=(b,a);
                hops.Add(new(link.Kind,a,b));
            }
        }
        return result;
    }

    internal static PhysicalTacticalTileId[] ChangedSources(IEnumerable<FoundationRiverShadowSale> prior,
        IEnumerable<FoundationRiverShadowSale> current)
    {
        var before=Corridors(prior); var after=Corridors(current);
        var nodes=new HashSet<PhysicalTacticalTileId>();
        foreach(var key in before.Keys.Concat(after.Keys).Distinct())
            if(!before.TryGetValue(key,out var old) || !after.TryGetValue(key,out var next) || !old.SetEquals(next))
                nodes.Add(key.Source);
        return nodes.OrderBy(n=>n.FineStrategicCellId.Value).ToArray();
    }

    internal static PhysicalTacticalTileId[] AffectedNodes(SuefPreparedWorldGeography geography,
        SuefFirstEconomicPublication? previous,WorldState ending,
        IReadOnlyList<FoundationPersistentWorkerSlice> timeline,IReadOnlyList<FoundationRiverShadowSale> current,
        IReadOnlyList<SuefPaidServiceOrder> changes)
    {
        if(previous is null) return Array.Empty<PhysicalTacticalTileId>(); // establish baseline
        var prior=previous.Economic.Result.Market.Sales;
        var nodes=ChangedSources(prior,current).ToHashSet();
        var topology=geography.Surface.Source.World.PhysicalTopology;
        var worked=timeline.Where(s=>s.ProjectId.HasValue && s.DurationMicro>0U)
            .Select(s=>s.ProjectId!.Value).ToHashSet();
        var completed=ending.Constructions.Projects.Where(p=>p.IsActivated && worked.Contains(p.Id)).ToArray();
        var edges=completed.Where(p=>!p.SuefRiverBank.HasValue).Select(p=>p.Edge).ToHashSet();
        var banks=completed.Where(p=>p.SuefRiverBank.HasValue)
            .Select(p=>new FoundationAquaticBankAccess(p.SuefRiverBank!.Value,
                FoundationAquaticLocation.River(p.Edge.FineStrategicEdgeId))).ToHashSet();
        // Local opportunity even if no sale has yet used a new asset.
        foreach(var project in completed)
        {
            var ends=topology.Edges[checked((int)project.Edge.FineStrategicEdgeId.Value-1)].IncidentCellIds;
            foreach(var cell in ends)
                if((!project.SuefRiverBank.HasValue || cell==project.SuefRiverBank.Value) &&
                    geography.Surface.SurfaceAt(cell)==FoundationFineSurfaceKind.Land)
                    nodes.Add(new(topology.Parameters,cell));
        }
        // Compare accepted prior/current paths for actual exposure. Bank
        // assets are distinguished from the ground crossing on the same edge.
        var services=changes.Select(c=>(c.Seller,c.Owner,c.Kind)).ToHashSet();
        if(edges.Count>0 || banks.Count>0 || services.Count>0)
            foreach(var sale in prior.Concat(current))
            {
                if(sale.GoodsMicro==0UL) continue;
                foreach(var link in sale.Route.Links)
                {
                    bool asset=(link.InventoryEdge is { } edge && edges.Contains(edge)) ||
                        (link.PortAccess is { } access && banks.Contains(access));
                    bool agreement=link.InfrastructureOwner is { } owner &&
                        ((link.Kind==FoundationMixedFreightLinkKind.Ground &&
                            services.Contains((sale.Seller,owner,SuefPaidServiceKind.Ground))) ||
                         (link.Kind==FoundationMixedFreightLinkKind.PortAccess &&
                            services.Contains((sale.Seller,owner,SuefPaidServiceKind.Terminal))));
                    if(asset || agreement) { nodes.Add(sale.Source); break; }
                }
            }
        return nodes.OrderBy(n=>n.FineStrategicCellId.Value).ToArray();
    }
}
