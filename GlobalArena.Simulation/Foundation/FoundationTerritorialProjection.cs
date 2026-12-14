using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Explicit detached experiment, normalized by mean physical cell area.
// No production default; reference resolution and capacity supplied by caller.
internal sealed class FoundationTerritorialProjection
{
    internal FoundationTerritorialProductionPolicy Policy { get; }
    internal ulong CapacityMicro { get; }
    internal GoldbergParameters PhysicalParameters { get; }

    internal FoundationTerritorialProjection(FoundationTerritorialProductionPolicy policy,
        GoldbergParameters reference,ulong referenceCapacityMicro,GoldbergParameters physical)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if(!reference.IsValid || !physical.IsValid || referenceCapacityMicro<FoundationTerritorialProductionResponse.Whole)
            throw new ArgumentException("Require explicit physical resolution and valid reference capacity.");
        var capacity=(BigInteger)referenceCapacityMicro*reference.StrategicCellCount/physical.StrategicCellCount;
        if(capacity<FoundationTerritorialProductionResponse.Whole)
            throw new ArgumentException("Scaled capacity is below the supported one-worker reference; do not silently clamp.");
        CapacityMicro=checked((ulong)capacity);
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
