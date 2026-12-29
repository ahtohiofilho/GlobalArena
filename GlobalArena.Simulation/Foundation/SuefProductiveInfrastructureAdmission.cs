using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Candidate ordinary production admission, not a new productivity law.
// Read the SAME opening asset and natural quote as the productivity
// projector. Pending money is not installed infrastructure. Preserve
// existing owner-specific productive capital title; no foreign access
// rights, collection or labor-only genesis are inferred here.
internal static class SuefProductiveInfrastructureAdmission
{
    // Physical tile-level subsistence boundary, independent of title,
    // commodity, current activity or actual market receipts. Pending
    // projects and logistics edges do not constitute productive capital.
    // Use opening surviving stock: new commissioning changes the rule
    // on the next calendar, never retroactively.
    internal static HashSet<PhysicalTacticalTileId> CapitalizedTiles(WorldState opening)
    {
        var result=new HashSet<PhysicalTacticalTileId>();
        if(!opening.ProductiveInfrastructure.IsInitialized)return result;
        foreach(var target in opening.ProductiveInfrastructure.Projects.Where(p=>p.IsActivated)
            .Select(p=>p.Target).Distinct())
        {
            if(SuefCapitalRead.Productive(opening,opening.ProductiveInfrastructure.Read(target))>0UL)
                result.Add(target.Node);
        }
        return result;
    }

    internal static bool Allows(WorldState opening,SuefPrimaryProduction primary,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerOccupation occupation,CommodityId item)
        =>Allows(primary.TileProductivityInputs(opening,owner,node,occupation,item));

    internal static bool Allows((ulong Natural,ulong Surviving,ulong Reference) inputs)
        =>inputs.Natural>0UL&&inputs.Surviving>0UL;
}
