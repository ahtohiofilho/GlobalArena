using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Aggregate the two assets before rounding at each physical market.
// Preserve individual attributed demand for independent material loss.
internal sealed record SuefAdjacentInstalledDemand(IReadOnlyDictionary<CommodityId,ulong> GroundOrigin,
    IReadOnlyDictionary<CommodityId,ulong> GroundDestination,IReadOnlyDictionary<CommodityId,ulong> ProductiveDestination)
{
    internal static SuefAdjacentInstalledDemand Project(SuefAdjacentLogisticsPlan? ground,ulong groundCapital,
        SuefAdjacentProductivePlan? productive,ulong productiveCapital)
    {
        var inventory=ground?.Inventory??productive?.Inventory;
        var raw=new List<FoundationInventoryDemandProjector.Contribution>();
        if(ground is not null && groundCapital>0UL)
            foreach(var row in ground.Inventory.Integrate(FoundationInventoryDemandSource.GroundLogistics,groundCapital))
            {
                raw.Add(new(ground.Owner,ground.Origin,row.Commodity,FoundationInventoryDemandSource.GroundLogistics,
                    null,ground.Edge,groundCapital,row.Numerator));
                raw.Add(new(ground.Owner,ground.Destination,row.Commodity,FoundationInventoryDemandSource.GroundLogistics,
                    null,ground.Edge,groundCapital,row.Numerator));
            }
        if(productive is not null && productiveCapital>0UL)
            foreach(var row in productive.Inventory.Integrate(productive.Source,productiveCapital))
                raw.Add(new(productive.Owner,productive.Target.Node,row.Commodity,productive.Source,
                    productive.Target,null,productiveCapital,2*row.Numerator));
        var rows=FoundationInventoryDemandProjector.Attribute(raw,2_000_000UL*(inventory?.IntegrationDenominator??BigInteger.One));
        return new(rows.Where(r=>r.Edge.HasValue && r.Node==ground!.Origin).ToDictionary(r=>r.Commodity,r=>r.DemandMicro),
            rows.Where(r=>r.Edge.HasValue && r.Node==ground!.Destination).ToDictionary(r=>r.Commodity,r=>r.DemandMicro),
            rows.Where(r=>r.Target.HasValue).ToDictionary(r=>r.Commodity,r=>r.DemandMicro));
    }
}
