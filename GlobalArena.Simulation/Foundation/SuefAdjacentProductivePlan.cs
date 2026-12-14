using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Detached single basic productive asset. Opening surviving stock affects
// technical output and installed demand; commissioning is never retroactive.
internal sealed record SuefAdjacentProductivePlan(CivilizationId Owner,FoundationProductiveTarget Target,
    ulong MoneyMicro,ulong RequiredWorkMicro,ulong ReferenceMoneyMicro,
    FoundationInventoryDemandPolicy Inventory,SuefCapitalLossPreviewPolicy? Loss)
{
    internal BigInteger InvestmentScaled=>GlobalArenaMoneyScale.FromMoneyMicro(MoneyMicro);
    internal FoundationInventoryDemandSource Source=>FoundationInventoryDemandProjector.Source(Target);
    internal ulong Output(PhysicalWorkerRuntimeRecord worker,PhysicalTacticalTileId node,
        ulong natural,ulong openingCapital)=>Output(worker.Owner,worker.Commodity,worker.Occupation!.Value,node,natural,openingCapital);

    internal ulong Output(CivilizationId owner,CommodityId item,PhysicalWorkerOccupation occupation,
        PhysicalTacticalTileId node,ulong natural,ulong openingCapital)
    {
        if(openingCapital==0UL || owner!=Owner || node!=Target.Node ||
            item.Value>8U) return natural;
        var activity=occupation switch
        {
            PhysicalWorkerOccupation.Agriculture=>FoundationProductiveActivity.Agriculture,
            PhysicalWorkerOccupation.Forestry=>FoundationProductiveActivity.Forestry,
            PhysicalWorkerOccupation.Mining=>FoundationProductiveActivity.Mining,
            _=>throw new ArgumentException("Invalid productive occupation.")
        };
        return activity==Target.Activity?FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(
            natural,openingCapital,ReferenceMoneyMicro):natural;
    }

    internal IReadOnlyDictionary<CommodityId,ulong> Demand(ulong openingCapital)=>
        Inventory.Integrate(Source,openingCapital).ToDictionary(r=>r.Commodity,
            r=>checked((ulong)(r.Numerator/(1_000_000UL*Inventory.IntegrationDenominator))));

    internal SuefCapitalDegradationResponse.Step? Degrade(ulong openingCapital,
        IReadOnlyDictionary<CommodityId,ulong> need,IReadOnlyList<SuefTwoNodeCommodityEstimate> market,
        SuefCapitalDegradationResponse.Carry? carry)
    {
        if(openingCapital==0UL || Loss is not {ApplyExperimentalLoss:true} policy) return null;
        var shares=new List<SuefRealizedMaintenance.Share>();
        foreach(var row in market)
        {
            ulong demand=need.GetValueOrDefault(row.Input.Item);
            if(demand==0UL) continue;
            var m=row.DestinationMaintenance;
            var asset=new SuefRealizedMaintenance.Asset(Owner,Target.Node,row.Input.Item,null,Target,null,null,demand);
            shares.Add(new(asset,m.DemandMicro,(BigInteger)demand*m.MaintainedMicro,
                (BigInteger)demand*m.UnmetMicro,demand*m.BurdenScaled));
        }
        var materials=SuefSustainabilityPressure.ReadMaterials(shares);
        var weights=materials.Select(m=>new SuefCapitalDegradationResponse.Weight(m.Item,
            policy.Weights.Single(w=>w.Source==Source && w.Item==m.Item).Value));
        var response=SuefCapitalDegradationResponse.Evaluate(materials,weights);
        return SuefCapitalDegradationResponse.Advance(openingCapital,response,policy.Inertia,carry);
    }
}
