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
