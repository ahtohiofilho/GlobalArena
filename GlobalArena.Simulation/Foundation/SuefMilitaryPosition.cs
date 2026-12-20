using GlobalArena.World;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Transient occupancy projection. Unit retains its authoritative metadata;
// Position is the actual resolved location in the supplied opening, never a
// fabricated relocation of the runtime unit to one of the river banks.
// Only a verified caller may supply geometry, domain and movement admission.
internal readonly record struct SuefPositionedMilitaryUnit(MilitaryUnitRuntimeState Unit,SuefMilitaryPosition Position);
internal readonly record struct SuefPositionedMilitaryMove(CivilizationId Owner,MilitaryUnitId Unit,
    SuefMilitaryPosition Origin,SuefMilitaryPosition Target);
