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
    // Replay/claim grouping compares the contents of the immutable witness,
    // not the allocation identity of its read-only link array.
    public bool Equals(SuefMilitaryAquaticSupplyRoute? other)
        =>other is not null&&Origin==other.Origin&&Destination==other.Destination&&
            Departure==other.Departure&&CapabilityMicro==other.CapabilityMicro&&
            SeaDistanceHalfEdges==other.SeaDistanceHalfEdges&&DepartureHalfMicro==other.DepartureHalfMicro&&
            SeaPhysicalHalfMicro==other.SeaPhysicalHalfMicro&&RiverPhysicalHalfMicro==other.RiverPhysicalHalfMicro&&
            SeaConsolidationHalfMicro==other.SeaConsolidationHalfMicro&&AquaticWitness.SequenceEqual(other.AquaticWitness);

    public override int GetHashCode()
    {
        var hash=new HashCode();
        hash.Add(Origin);hash.Add(Destination);hash.Add(Departure);hash.Add(CapabilityMicro);
        hash.Add(SeaDistanceHalfEdges);hash.Add(DepartureHalfMicro);hash.Add(SeaPhysicalHalfMicro);
        hash.Add(RiverPhysicalHalfMicro);hash.Add(SeaConsolidationHalfMicro);
        foreach(var link in AquaticWitness)hash.Add(link);
        return hash.ToHashCode();
    }

    internal ulong TotalHalfMicro=>checked(DepartureHalfMicro+SeaPhysicalHalfMicro+
        RiverPhysicalHalfMicro+SeaConsolidationHalfMicro);
}
