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
    internal static bool Allows(WorldState opening,SuefPrimaryProduction primary,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerOccupation occupation,CommodityId item)
        =>Allows(primary.TileProductivityInputs(opening,owner,node,occupation,item));

    internal static bool Allows((ulong Natural,ulong Surviving,ulong Reference) inputs)
        =>inputs.Natural>0UL&&inputs.Surviving>0UL;
}
