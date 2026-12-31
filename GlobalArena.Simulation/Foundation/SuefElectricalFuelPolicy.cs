using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Explicit fixed operating-input coefficient, not output-metered burn,
// stockpile, or approved recipe. Fuel received this turn establishes
// operating readiness for the next turn only. No unused quantity carries.
internal sealed record SuefElectricalFuelReference(FoundationGeneratorFamily Family,CommodityId Item,
    ulong MicroGoodsPerWholeCapacity);

internal sealed class SuefElectricalFuelPolicy
{
    private readonly IReadOnlyDictionary<FoundationGeneratorFamily,SuefElectricalFuelReference> _references;
    internal SuefElectricalFuelPolicy(IEnumerable<SuefElectricalFuelReference> references)
    {
        var rows=references.ToArray();
        var coal=FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.Coal);
        var petroleum=FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.PetroleumGas);
        var uranium=FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.Uranium);
        if(rows.Length!=2||rows.Any(r=>r is null||r.MicroGoodsPerWholeCapacity==0UL||
            (r.Family==FoundationGeneratorFamily.Thermal?r.Item!=coal&&r.Item!=petroleum:
                r.Family!=FoundationGeneratorFamily.Nuclear||r.Item!=uranium))||
            rows.Select(r=>r.Family).Distinct().Count()!=2)
            throw new ArgumentException("Require explicit thermal and nuclear operating fuel references.");
        _references=rows.ToDictionary(r=>r.Family);
    }

    internal SuefRealizedMaintenance.Asset[] Project(FoundationGeneratorFleet? opening,CivilizationTreasuryRuntimeState? treasury=null)
    {
        if(opening is null)return Array.Empty<SuefRealizedMaintenance.Asset>();
        var capital=treasury?.SuefElectricalProjects.ToDictionary(p=>p.Key);
        return opening.Projects.Where(p=>p.IsActivated&&_references.ContainsKey(p.Family))
            .Select(p=>
            {
                var r=_references[p.Family];
                // Round required indivisible microgoods upward, never
                // allow tiny positive-capacity plants to run fuel-free.
                ulong rated=opening.RatedCapacity(p);
                if(capital is not null)rated=SuefElectricalMaintenancePolicy.ScaleCapacity(rated,capital[(p.Id,p.HydroEdge)]);
                ulong need=checked((ulong)(((BigInteger)rated*r.MicroGoodsPerWholeCapacity+999_999UL)/1_000_000UL));
                return new SuefRealizedMaintenance.Asset(p.Owner,p.Node,r.Item,null,null,null,null,need,FuelGeneratorId:p.Id);
            }).Where(a=>a.DemandMicro>0UL).OrderBy(a=>a.FuelGeneratorId).ToArray();
    }

    internal static IReadOnlyList<FoundationPhysicalPresenceDemand> MergeCargo(
        IReadOnlyList<FoundationPhysicalPresenceDemand> installed,IReadOnlyList<SuefRealizedMaintenance.Asset> fuel)
    {
        if(fuel.Count==0)return installed;
        return Array.AsReadOnly(installed.Concat(fuel.Select(a=>new FoundationPhysicalPresenceDemand(a.Owner,a.Node,a.Item,a.DemandMicro)))
            .GroupBy(a=>(a.Owner,a.Node,a.Commodity)).OrderBy(g=>g.Key.Owner.Value)
            .ThenBy(g=>g.Key.Node.FineStrategicCellId.Value).ThenBy(g=>g.Key.Commodity.Value)
            .Select(g=>new FoundationPhysicalPresenceDemand(g.Key.Owner,g.Key.Node,g.Key.Commodity,
                g.Aggregate(0UL,(sum,a)=>checked(sum+a.DemandMicro)))).ToArray());
    }

    internal ulong Available(FoundationGeneratorProject plant,ulong natural,SuefRealizedMaintenance.Share? receipt)
    {
        if(!_references.TryGetValue(plant.Family,out var r))return natural;
        if(receipt is null||natural==0UL)return 0UL;
        var a=receipt.Asset;
        BigInteger demand=(BigInteger)a.DemandMicro*receipt.Denominator;
        if(a.FuelGeneratorId!=plant.Id||a.Owner!=plant.Owner||a.Node!=plant.Node||a.Item!=r.Item||
            demand<=0||receipt.MaintainedNumerator<0||receipt.UnmetNumerator<0||
            receipt.MaintainedNumerator+receipt.UnmetNumerator!=demand)
            throw new InvalidOperationException("Require actual matching prior operating receipt.");
        return SuefOperatingInputAvailability.Limit(natural,receipt.MaintainedNumerator,receipt.UnmetNumerator,demand);
    }

    internal void WriteIdentity(BinaryWriter w)
    {
        w.Write("GA-SUEF-RECOMPOSED-ELECTRICAL-FUEL-V1");
        foreach(var r in _references.Values.OrderBy(r=>r.Family))
        {w.Write((uint)r.Family);w.Write(r.Item.Value);w.Write(r.MicroGoodsPerWholeCapacity);}
    }
}
