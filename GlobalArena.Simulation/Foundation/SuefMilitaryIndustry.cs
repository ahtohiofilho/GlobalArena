using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

// No weapons commodity, stockpile, invented troop count or automatic spawn.
// This is the actual surviving installed capability available to the future
// mobilization law. One physical site and family per reading.
internal sealed record SuefMilitaryIndustryCapacity(PhysicalTacticalTileId Node,SuefIndustrialFamily Family,
    BigInteger FundedMoneyMicro,BigInteger SurvivingMoneyMicro);

internal static class SuefMilitaryIndustry
{
    internal static bool IsSite(Session fork,SuefPreparedWorldGeography geography,CivilizationId owner,
        PhysicalTacticalTileId node,SuefIndustrialFamily family)
    {
        if(!SuefIndustrialFamilies.IsMilitary(family) || !fork.KnownLand(owner).Land.Contains(node))return false;
        if(family!=SuefIndustrialFamily.Naval)return true;
        var surface=geography.Surface;
        var topology=surface.Source.World.PhysicalTopology;
        var cell=topology.Cells[checked((int)node.FineStrategicCellId.Value-1)];
        // Require a known, usable ocean-facing crossing, not an inland
        // lake or frozen water. The shipyard is anchored on the land tile.
        return cell.IncidentEdgeIds.Any(id=>
            topology.Edges[checked((int)id.Value-1)].IncidentCellIds.Any(n=>
                surface.SurfaceAt(n)==FoundationFineSurfaceKind.OpenWater && !surface.IsProposedLake(n)) &&
            fork.IsKnownConstructionSite(owner,new PhysicalTacticalEdgeId(topology.Parameters,id),node));
    }

    internal static IReadOnlyList<SuefMilitaryIndustryCapacity> Read(CivilizationTreasuryRuntimeState treasury,CivilizationId owner)
        =>Array.AsReadOnly(treasury.SuefIndustrialProjects.Where(p=>p.Owner==owner && p.Activated &&
            SuefIndustrialFamilies.IsMilitary(p.Family)).GroupBy(p=>(p.Node,p.Family))
            .OrderBy(g=>g.Key.Node.FineStrategicCellId.Value).ThenBy(g=>g.Key.Family)
            .Select(g=>new SuefMilitaryIndustryCapacity(g.Key.Node,g.Key.Family,
                g.Aggregate(BigInteger.Zero,(sum,p)=>sum+p.FundedMoneyMicro),
                g.Aggregate(BigInteger.Zero,(sum,p)=>sum+p.SurvivingMoneyMicro))).ToArray());
}
