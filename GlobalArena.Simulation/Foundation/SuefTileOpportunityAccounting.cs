using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// An observed unmet need differs from an unobserved market. Preserve
// physical demand and actual fulfillment evidence even if cash cost is zero.
internal sealed record SuefTileMaintenanceDelta(CivilizationId Owner,PhysicalTacticalTileId Node,
    CommodityId Item,BigInteger DemandChangeMicro,bool SettledMaintenance,
    FoundationRealizedMaintenanceReading? Observation)
{
    internal BigInteger? CostScaled=>!SettledMaintenance||DemandChangeMicro.IsZero?BigInteger.Zero:
        Observation is {DemandMicro:>0UL} observed?
            DemandChangeMicro*observed.BurdenScaled/observed.DemandMicro:null;
}

// Common conditional monetary basis for the cheap opportunity screen.
// Owner cash receives own sales before own revenue tax; the existing
// supplier signal already nets physical freight and external tolls.
// Forecast maintenance at the actual preceding realized burden per unit
// of demand, holding the realized fulfillment ratio and price constant.
// No market solve, no imputed price or claim that unmet needs disappear.
internal sealed class SuefTileOpportunityAccounting
{
    private readonly bool _settled;
    private readonly Dictionary<(CivilizationId Owner,PhysicalTacticalTileId Node,CommodityId Item),
        FoundationRealizedMaintenanceReading> _observations;

    internal SuefTileOpportunityAccounting(bool settled,IEnumerable<SuefRealizedMaintenance.Bucket>? buckets)
    {
        if(settled&&buckets is null)
            throw new InvalidOperationException("Settled maintenance requires accepted observations.");
        _settled=settled;
        _observations=settled?buckets!.ToDictionary(b=>(b.Owner,b.Node,b.Item),b=>b.Market):
            new();
    }

    internal static SuefTileOpportunityAccounting From(SuefFirstEconomicPublication accepted,bool settled)
        =>new(settled,accepted.Maintenance?.Buckets);

    internal static BigInteger Receipt(SuefMarketSignals signals,CivilizationId owner,
        PhysicalTacticalTileId node,CommodityId item,ulong need,ulong quantity)
        =>signals.Adjust(owner,node,item,FoundationLocalBaseCalendarPlanner.LocalMarginalGross(
            need,0UL,0UL,quantity))*FoundationPhysicalEconomicAccountingProposal.BasisPoints;

    internal SuefTileMaintenanceDelta Maintenance(CivilizationId owner,PhysicalTacticalTileId node,
        CommodityId item,BigInteger change)
        =>new(owner,node,item,change,_settled,_observations.GetValueOrDefault((owner,node,item)));

    // Signed deltas: removing demand reverses the same conditional cost.
    // Truncation toward zero is symmetric; no per-worker repeated floor.
    internal static BigInteger? Total(IEnumerable<SuefTileMaintenanceDelta> changes)
    {
        BigInteger total=0;
        foreach(var change in changes)
        {
            if(change.CostScaled is not { } cost)return null;
            total+=cost;
        }
        return total;
    }
}
