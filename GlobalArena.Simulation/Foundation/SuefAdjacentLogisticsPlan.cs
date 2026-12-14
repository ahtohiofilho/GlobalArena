using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Detached single new ground asset; no canonical construction or stock writer.
// Keep congestion surcharge and learning residual frozen at the opening.
internal sealed record SuefAdjacentLogisticsPlan(PhysicalWorkerId Builder,CivilizationId Owner,
    PhysicalTacticalEdgeId Edge,PhysicalTacticalTileId Origin,PhysicalTacticalTileId Destination,
    ulong MoneyMicro,ulong RequiredWorkMicro,PhysicalTransportEdgeRuntimeRecord Natural,
    uint PenaltyMicro,uint ResidualMicro,ulong SurchargeHalfMicro,
    FoundationInventoryDemandPolicy Inventory,SuefCapitalLossPreviewPolicy? Loss)
{
    internal BigInteger InvestmentScaled=>GlobalArenaMoneyScale.FromMoneyMicro(MoneyMicro);

    internal ulong Rate(ulong activeCapital)
    {
        ulong free=checked(2UL*FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(Natural,activeCapital));
        return checked(FoundationUniversalUseConsolidationPreview.Quote(FoundationUseConsolidationKind.GroundCrossing,
            free,PenaltyMicro,ResidualMicro)+SurchargeHalfMicro);
    }

    // The existing installed demand integral is divided equally across
    // endpoints and floored independently, exactly as a sole native asset.
    internal IReadOnlyDictionary<CommodityId,ulong> EndpointDemand(ulong openingCapital)=>
        Inventory.Integrate(FoundationInventoryDemandSource.GroundLogistics,openingCapital)
            .ToDictionary(r=>r.Commodity,r=>checked((ulong)(r.Numerator/(2_000_000UL*Inventory.IntegrationDenominator))));

    internal SuefCapitalDegradationResponse.Step? Degrade(ulong openingCapital,
        IReadOnlyDictionary<CommodityId,ulong> need,IReadOnlyList<SuefTwoNodeCommodityEstimate> market,
        SuefCapitalDegradationResponse.Carry? carry,IReadOnlyDictionary<CommodityId,ulong>? destinationNeed=null)
    {
        if(openingCapital==0UL || Loss is not {ApplyExperimentalLoss:true} policy) return null;
        // Native asset shares are proportional to each endpoint's total
        // demand. Aggregate same-good material ratios before applying weights.
        var shares=new List<SuefRealizedMaintenance.Share>();
        foreach(var row in market)
        {
            void Add(PhysicalTacticalTileId node,FoundationRealizedMaintenanceReading m,ulong demand)
            {
                if(demand==0UL) return;
                var asset=new SuefRealizedMaintenance.Asset(Owner,node,row.Input.Item,null,null,Edge,null,demand);
                shares.Add(new(asset,m.DemandMicro,(BigInteger)demand*m.MaintainedMicro,
                    (BigInteger)demand*m.UnmetMicro,demand*m.BurdenScaled));
            }
            Add(Origin,row.OriginMaintenance,need.GetValueOrDefault(row.Input.Item));
            Add(Destination,row.DestinationMaintenance,(destinationNeed??need).GetValueOrDefault(row.Input.Item));
        }
        var materials=SuefSustainabilityPressure.ReadMaterials(shares);
        var weights=materials.Select(m=>new SuefCapitalDegradationResponse.Weight(m.Item,
            policy.Weights.Single(w=>w.Source==FoundationInventoryDemandSource.GroundLogistics && w.Item==m.Item).Value));
        var response=SuefCapitalDegradationResponse.Evaluate(materials,weights);
        return SuefCapitalDegradationResponse.Advance(openingCapital,response,policy.Inertia,carry);
    }
}
