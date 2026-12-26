using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Closing installed capacity, not production orders, receipts or unit counts.
// Pending capital is already visible in OwnIndustrialProjects. Only
// commissioned capital contributes to these renewable opening budgets.
internal sealed record SuefPlayerIndustrialFamilyCapacity(SuefIndustrialFamily Family,
    BigInteger FundedMoneyMicro,BigInteger SurvivingMoneyMicro);
internal sealed record SuefPlayerIndustrialProvinceCapacity(StrategicCellId Province,
    SuefPlayerIndustrialFamilyCapacity Capacity);

internal sealed record SuefPlayerIndustrialCapacityReport(ulong SourceCycle,
    IReadOnlyList<SuefPlayerIndustrialFamilyCapacity> Families,
    IReadOnlyList<SuefMilitaryIndustryCapacity> Nodes,
    IReadOnlyList<SuefPlayerIndustrialProvinceCapacity> Provinces)
{
    private static SuefPlayerIndustrialFamilyCapacity Sum(SuefIndustrialFamily family,
        IEnumerable<SuefMilitaryIndustryCapacity> rows)
        =>new(family,rows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.FundedMoneyMicro),
            rows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.SurvivingMoneyMicro));

    internal static SuefPlayerIndustrialCapacityReport Project(WorldState accepted,CivilizationId owner,
        Func<PhysicalTacticalTileId,StrategicCellId>? provinceOf)
    {
        if(!accepted.Treasury.HasClosedEconomicCycle||accepted.Treasury.LastSettledEconomicCycleOrdinal!=accepted.Revision||
            !accepted.Civilizations.Civilizations.Contains(owner))
            throw new ArgumentException("Require an accepted economic close and roster owner.");
        // Own installations remain known as assets even when no worker
        // is currently present. No foreign projects or geography are read.
        var nodes=SuefMilitaryIndustry.Read(accepted.Treasury,owner);
        var families=nodes.GroupBy(n=>n.Family).OrderBy(g=>g.Key).Select(g=>Sum(g.Key,g)).ToArray();
        var provinces=provinceOf is null?Array.Empty<SuefPlayerIndustrialProvinceCapacity>():
            nodes.GroupBy(n=>(Province:provinceOf(n.Node),n.Family))
                .OrderBy(g=>g.Key.Province.Value).ThenBy(g=>g.Key.Family)
                .Select(g=>new SuefPlayerIndustrialProvinceCapacity(g.Key.Province,Sum(g.Key.Family,g))).ToArray();
        return new(accepted.Revision,Array.AsReadOnly(families),nodes,Array.AsReadOnly(provinces));
    }
}
