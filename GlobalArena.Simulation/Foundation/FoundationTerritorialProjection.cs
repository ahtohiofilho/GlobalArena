using GlobalArena.World;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Explicit detached experiment. A physical tile is the nominal spatial
// unit; physical resolution changes world extent, not local capacity.
// No production default; capacity supplied by caller.
internal sealed class FoundationTerritorialProjection
{
    internal FoundationTerritorialProductionPolicy Policy { get; }
    internal ulong CapacityMicro { get; }
    internal GoldbergParameters PhysicalParameters { get; }
    // Explicit experimental playable rule; historical territorial contracts stay unchanged.
    internal bool AllocateNewborns { get; init; }
    // Automatic destination assignment for the human owner only.
    internal CivilizationId? AutomaticArrivalOwner { get; init; }
    internal SuefIndustrialEffectsPolicy? IndustrialEffects { get; init; }

    internal FoundationTerritorialProjection(FoundationTerritorialProductionPolicy policy,
        ulong referenceCapacityMicro,GoldbergParameters physical)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if(!physical.IsValid || referenceCapacityMicro<FoundationTerritorialProductionResponse.Whole)
            throw new ArgumentException("Require explicit physical resolution and valid local reference capacity.");
        CapacityMicro=referenceCapacityMicro;
        Policy=policy;
        PhysicalParameters=physical;
    }

    internal void Require(PhysicalTacticalTileId node)
    {
        if(!node.IsValid || node.FineGoldbergParameters!=PhysicalParameters ||
            node.FineStrategicCellId.Value>PhysicalParameters.StrategicCellCount)
            throw new ArgumentException("Foreign territorial projection node.");
    }
}
