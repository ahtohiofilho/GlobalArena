using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// A fixed maintenance rate per installed capital, not a physical recipe
// per unit of output. Explicit coefficients only, no default balance.
internal sealed record SuefIndustrialMaintenanceCoefficient(SuefIndustrialFamily Family,
    CommodityId Item,ulong MicroGoodsPerWholeCapital);

internal sealed class SuefIndustrialMaintenancePolicy
{
    internal IReadOnlyList<SuefIndustrialMaintenanceCoefficient> Coefficients {get;}
    private readonly IReadOnlyDictionary<SuefIndustrialFamily,SuefIndustrialMaintenanceCoefficient[]> _families;
    internal SuefIndustrialMaintenancePolicy(IEnumerable<SuefIndustrialMaintenanceCoefficient> coefficients)
    {
        ArgumentNullException.ThrowIfNull(coefficients);
        var rows=coefficients.ToArray();
        if(rows.Length==0 || rows.Any(r=>r is null || !Enum.IsDefined(r.Family) || r.Item.Value is not (1U or 2U or >=9U and <=21U) ||
            r.MicroGoodsPerWholeCapital==0UL) ||
            rows.Select(r=>(r.Family,r.Item)).Distinct().Count()!=rows.Length ||
            !CompleteFamilyDomains(rows.Select(r=>r.Family)))
            throw new ArgumentException("Require explicit unique nonempty maintenance basket for each industrial family.");
        Coefficients=Array.AsReadOnly(rows.OrderBy(r=>r.Family).ThenBy(r=>r.Item.Value).ToArray());
        _families=Coefficients.GroupBy(r=>r.Family).ToDictionary(g=>g.Key,g=>g.ToArray());
    }

    private static bool CompleteFamilyDomains(IEnumerable<SuefIndustrialFamily> families)
    {
        var set=families.ToHashSet();
        return (set.Overlaps(SuefIndustrialFamilies.Civilian)?SuefIndustrialFamilies.Civilian.All(set.Contains):true) &&
            (set.Overlaps(SuefIndustrialFamilies.Military)?SuefIndustrialFamilies.Military.All(set.Contains):true);
    }
    internal bool Supports(SuefIndustrialFamily family)=>_families.ContainsKey(family);
    // In the recomposed economy the existing electricity coefficient is
    // an operating claim. Cargo coefficients remain material upkeep.
    internal bool RequiresOperatingElectricity(SuefIndustrialFamily family)
        =>_families.TryGetValue(family,out var rows)&&rows.Any(r=>r.Item==FoundationElectricityCommodity.Item);

    // Project ONLY the real commissioned capital in the opening treasury.
    // Keep exact provenance by family, and floor after aggregation at each
    // owner/node/item. Electricity is separated for the existing grid.
    internal sealed record Contribution(CivilizationId Owner,PhysicalTacticalTileId Node,
        SuefIndustrialFamily Family,CommodityId Item,BigInteger Numerator,ulong DemandMicro=0UL);
    internal sealed record Reading(IReadOnlyList<FoundationPhysicalPresenceDemand> Cargo,
        IReadOnlyList<FoundationElectricalDemand> Electricity,IReadOnlyList<Contribution> Contributions);

    // Shared native/forecast cargo admission. The grid remains separate.
    internal static IReadOnlyList<FoundationPhysicalPresenceDemand> MergeCargo(
        IReadOnlyList<FoundationPhysicalPresenceDemand> installed,Reading? industry)
    {
        if(industry is not {Cargo.Count:>0})return installed;
        return Array.AsReadOnly(installed.Concat(industry.Cargo)
            .GroupBy(d=>(d.Owner,d.Node,d.Commodity))
            .OrderBy(g=>g.Key.Owner.Value).ThenBy(g=>g.Key.Node.FineStrategicCellId.Value).ThenBy(g=>g.Key.Commodity.Value)
            .Select(g=>new FoundationPhysicalPresenceDemand(g.Key.Owner,g.Key.Node,g.Key.Commodity,
                g.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)))).ToArray());
    }

    internal Reading Project(CivilizationTreasuryRuntimeState opening)
    {
        ArgumentNullException.ThrowIfNull(opening);
        var raw=new List<Contribution>();
        foreach(var pool in opening.SuefIndustrialProjects.Where(p=>p.Activated && p.SurvivingMoneyMicro>0UL)
            .GroupBy(p=>(p.Owner,p.Node,p.Family)))
        {
            var capital=pool.Aggregate(BigInteger.Zero,(sum,p)=>sum+p.SurvivingMoneyMicro);
            foreach(var r in _families[pool.Key.Family])
                raw.Add(new(pool.Key.Owner,pool.Key.Node,pool.Key.Family,r.Item,
                    capital*r.MicroGoodsPerWholeCapital));
        }
        var cargo=new List<FoundationPhysicalPresenceDemand>();
        var electricity=new List<FoundationElectricalDemand>();
        var attributed=new List<Contribution>();
        foreach(var group in raw.GroupBy(r=>(r.Owner,r.Node,r.Item))
            .OrderBy(g=>g.Key.Owner.Value).ThenBy(g=>g.Key.Node.FineStrategicCellId.Value)
            .ThenBy(g=>g.Key.Item.Value))
        {
            // Largest remainder preserves the group floor and gives each
            // family an exact integer claim on the same market receipt.
            var ordered=group.OrderByDescending(r=>r.Numerator%1_000_000UL).ThenBy(r=>r.Family).ToArray();
            var residual=ordered.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Numerator%1_000_000UL)/1_000_000UL;
            for(int i=0;i<ordered.Length;i++)
                attributed.Add(ordered[i] with {DemandMicro=checked((ulong)(ordered[i].Numerator/1_000_000UL+
                    (i<residual?BigInteger.One:BigInteger.Zero)))});
            ulong q=checked((ulong)(ordered.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Numerator)/1_000_000UL));
            if(q==0UL)continue;
            if(group.Key.Item==FoundationElectricityCommodity.Item)
                electricity.Add(new(new FoundationElectricalEndpoint(group.Key.Owner,group.Key.Node),q));
            else cargo.Add(new(group.Key.Owner,group.Key.Node,group.Key.Item,q));
        }
        return new(cargo.AsReadOnly(),electricity.AsReadOnly(),Array.AsReadOnly(attributed.OrderBy(r=>r.Owner.Value)
            .ThenBy(r=>r.Node.FineStrategicCellId.Value).ThenBy(r=>r.Item.Value).ThenBy(r=>r.Family).ToArray()));
    }
}
