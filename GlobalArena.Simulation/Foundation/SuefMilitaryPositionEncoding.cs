using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// The physical resolution is bound by the signed world, not repeated
// in each position. Tile and river ordinals occupy separate namespaces.
internal static class SuefMilitaryPositionEncoding
{
    internal static bool RequiresQualifiedFormat(MilitaryUnitRuntimeState unit)
        =>unit.Position?.River.HasValue==true||unit.PendingPositionTravel?.Target.River.HasValue==true||
            unit.WaitingTransport?.Position.River.HasValue==true;

    internal static (uint Kind,ulong Ordinal) Parts(SuefMilitaryPosition position)
    {
        if(!position.IsValid)throw new InvalidOperationException("Cannot encode invalid military position.");
        return position.Tile is { } tile?(1U,tile.FineStrategicCellId.Value):
            (2U,position.River!.Value.FineStrategicEdgeId.Value);
    }

    internal static void Write(BinaryWriter writer,SuefMilitaryPosition position)
    {
        var (kind,ordinal)=Parts(position);
        writer.Write(kind);writer.Write(ordinal);
    }

    // Qualified move readers will use this same contract. Bounds are
    // checked against the exact bound topology; no bank surrogate.
    internal static SuefMilitaryPosition Read(BinaryReader reader,StrategicTopology topology)
    {
        uint kind=reader.ReadUInt32();
        ulong ordinal=reader.ReadUInt64();
        if(ordinal==0UL)throw new InvalidDataException("Invalid military position ordinal.");
        return kind switch
        {
            1U when ordinal<=(ulong)topology.Cells.Count=>SuefMilitaryPosition.AtTile(
                new PhysicalTacticalTileId(topology.Parameters,new StrategicCellId(ordinal))),
            2U when ordinal<=(ulong)topology.Edges.Count=>SuefMilitaryPosition.AtRiver(
                new PhysicalTacticalEdgeId(topology.Parameters,new StrategicEdgeId(ordinal))),
            _=>throw new InvalidDataException("Unknown or out-of-bounds military position.")
        };
    }

    // Include the complete frozen route, not merely its total: different
    // resource witnesses with equal prices must not hash identically.
    internal static void WriteSupplyRoute(BinaryWriter w,SuefMilitaryAquaticSupplyRoute route)
    {
        void Access(FoundationAquaticBankAccess a)
        {w.Write(a.Land.Value);w.Write((byte)a.Water.Kind);w.Write(a.Water.Ordinal);}
        void Link(FoundationSpillMixedLink l)
        {
            w.Write((byte)l.A.Kind);w.Write(l.A.Ordinal);w.Write((byte)l.B.Kind);w.Write(l.B.Ordinal);
            w.Write((byte)l.Kind);w.Write(l.AtoBHalfMicro);w.Write(l.BtoAHalfMicro);w.Write(l.ReferenceCargoMicro);
            w.Write(l.GroundEdge.HasValue);if(l.GroundEdge is { } edge)w.Write(edge.Value);
            w.Write(l.PortAccess.HasValue);if(l.PortAccess is { } port)Access(port);
            w.Write(l.InventoryEdge.HasValue);if(l.InventoryEdge is { } inventory)w.Write(inventory.FineStrategicEdgeId.Value);
            w.Write(l.InfrastructureOwner.HasValue);if(l.InfrastructureOwner is { } owner)w.Write(owner.Value);
            w.Write(l.SellerTariffHalfMicro);w.Write(l.MouthSeaConsolidationHalfMicro);w.Write(l.TouchesFirmSeaIce);
        }
        Access(route.Origin);Write(w,route.Destination);Link(route.Departure);
        w.Write(route.AquaticWitness.Count);
        foreach(var link in route.AquaticWitness)Link(link);
        w.Write(route.CapabilityMicro);w.Write(route.SeaDistanceHalfEdges);w.Write(route.DepartureHalfMicro);
        w.Write(route.SeaPhysicalHalfMicro);w.Write(route.RiverPhysicalHalfMicro);w.Write(route.SeaConsolidationHalfMicro);
    }
}
