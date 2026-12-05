using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record FoundationSellerEdgeCargo(CivilizationId Seller,PhysicalTacticalEdgeId Edge,ulong CargoMicro);

// Derived server-only evidence; no buyer or foreign counterparty information
// is given to the policy. All routes originate in the already audited plan.
internal sealed class FoundationSettledSellerCargo
{
    internal ulong Cycle {get;}
    internal IReadOnlyList<FoundationSellerEdgeCargo> Rows {get;}
    private readonly Dictionary<(CivilizationId,PhysicalTacticalEdgeId),ulong> _bySeller;
    private FoundationSettledSellerCargo(ulong cycle,FoundationSellerEdgeCargo[] rows)
    {
        Cycle=cycle;
        Rows=Array.AsReadOnly(rows);
        _bySeller=rows.ToDictionary(r=>(r.Seller,r.Edge),r=>r.CargoMicro);
    }
    internal ulong Read(CivilizationId seller,PhysicalTacticalEdgeId edge) =>
        _bySeller.GetValueOrDefault((seller,edge));
    internal bool Identical(FoundationSettledSellerCargo other) =>
        Cycle==other.Cycle && Rows.SequenceEqual(other.Rows);

    // Preserve the existing physical-edge investment read contract. New
    // river reaches/banks have no installed inventory identity; never
    // reinterpret longitudinal navigation as a transverse ground crossing.
    internal static FoundationSettledSellerCargo FromMixedAudits(ulong cycle, WorldState freightSource,
        PhysicalTacticalIncidenceMap incidence, IReadOnlyList<FoundationMixedRouteAuditResult> audits)
    {
        if (cycle == 0UL) throw new ArgumentOutOfRangeException(nameof(cycle));
        var edges = freightSource.Transport.Edges.Select(e => e.Edge).ToHashSet();
        var seaEdges = incidence.FineTopology.Edges.ToDictionary(e =>
            (Math.Min(e.IncidentCellIds[0].Value,e.IncidentCellIds[1].Value),
             Math.Max(e.IncidentCellIds[0].Value,e.IncidentCellIds[1].Value)),
            e => new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters,e.Id));
        var loads = new Dictionary<(CivilizationId Seller,PhysicalTacticalEdgeId Edge),ulong>();
        foreach (var audit in audits)
        foreach (var delivery in audit.Deliveries)
        foreach (var step in delivery.Steps)
        {
            var id = step.InventoryEdge;
            if (!id.HasValue && step.Kind == FoundationMixedFreightLinkKind.Aquatic &&
                step.From.Kind == FoundationMixedLocationKind.SeaTile && step.To.Kind == FoundationMixedLocationKind.SeaTile)
                id = seaEdges[(Math.Min(step.From.Ordinal,step.To.Ordinal), Math.Max(step.From.Ordinal,step.To.Ordinal))];
            if (!id.HasValue) continue;
            if (!edges.Contains(id.Value)) throw new InvalidOperationException("Unknown mixed inventory crossing.");
            var key = (audit.Seller,id.Value);
            loads[key] = checked(loads.GetValueOrDefault(key) + delivery.CargoMicro);
        }
        return new(cycle,loads.OrderBy(x=>x.Key.Seller.Value)
            .ThenBy(x=>x.Key.Edge.FineStrategicEdgeId.Value)
            .Select(x=>new FoundationSellerEdgeCargo(x.Key.Seller,x.Key.Edge,x.Value)).ToArray());
    }

    internal static FoundationSettledSellerCargo FromDistribution(ulong cycle,
        FoundationCommodityCargoConversionPolicy cargo,FoundationPhysicalGlobalMarginalCoordinationPlan distribution)
    {
        if(cycle==0UL) throw new ArgumentOutOfRangeException(nameof(cycle));
        var audited=distribution.AllocationAudit.Freight.UsedEdges;
        static (ulong,ulong) Pair(PhysicalTacticalTileId a,PhysicalTacticalTileId b) =>
            (Math.Min(a.FineStrategicCellId.Value,b.FineStrategicCellId.Value),
             Math.Max(a.FineStrategicCellId.Value,b.FineStrategicCellId.Value));
        var edges=audited.ToDictionary(e=>Pair(e.FirstTile,e.SecondTile),e=>e.Edge);
        var loads=new Dictionary<(CivilizationId Seller,PhysicalTacticalEdgeId Edge),ulong>();
        var total=new Dictionary<PhysicalTacticalEdgeId,ulong>();
        foreach(var delivery in distribution.Candidates)
        {
            ulong volume=cargo.CargoMicro(delivery.Commodity,delivery.GoodsMicro);
            var route=delivery.RouteTiles;
            for(int i=1;i<route.Count;i++)
            {
                var edge=edges[Pair(route[i-1],route[i])];
                var key=(delivery.Seller,edge);
                loads[key]=checked(loads.GetValueOrDefault(key)+volume);
                total[edge]=checked(total.GetValueOrDefault(edge)+volume);
            }
        }
        if(total.Count!=audited.Count ||
            audited.Any(e=>total.GetValueOrDefault(e.Edge)!=e.TotalCargoMicro))
            throw new InvalidOperationException("Seller attribution must conserve audited edge cargo.");
        return new(cycle,loads.OrderBy(x=>x.Key.Seller.Value)
            .ThenBy(x=>x.Key.Edge.FineStrategicEdgeId.Value)
            .Select(x=>new FoundationSellerEdgeCargo(x.Key.Seller,x.Key.Edge,x.Value)).ToArray());
    }
}
