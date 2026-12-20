using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Detached opening quote, not a realized maintenance receipt. The civilian
// procurement ends at Origin.Land; military delivery ends on actual water.
internal sealed record SuefMilitaryAquaticSupplyRoute(FoundationAquaticBankAccess Origin,
    SuefMilitaryPosition Destination,FoundationSpillMixedLink Departure,
    IReadOnlyList<FoundationSpillMixedLink> AquaticWitness,ulong CapabilityMicro,
    ulong SeaDistanceHalfEdges,ulong DepartureHalfMicro,ulong SeaPhysicalHalfMicro,
    ulong RiverPhysicalHalfMicro,ulong SeaConsolidationHalfMicro)
{
    internal ulong TotalHalfMicro=>checked(DepartureHalfMicro+SeaPhysicalHalfMicro+
        RiverPhysicalHalfMicro+SeaConsolidationHalfMicro);
}
