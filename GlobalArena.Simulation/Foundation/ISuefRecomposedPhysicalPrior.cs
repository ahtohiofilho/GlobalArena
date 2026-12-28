using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Only the preceding accepted physical evidence needed by calendar and
// terminal admission. No market-specific receipts or economic authority.
internal interface ISuefRecomposedPhysicalPrior
{
    WorldState State {get;}
    FoundationTileSpecializationState Specialization {get;}
    FoundationElectricalInstallation? ElectricalInstallation {get;}
    IReadOnlyList<FoundationPriorNodeWork> ClosedWork {get;}
}
