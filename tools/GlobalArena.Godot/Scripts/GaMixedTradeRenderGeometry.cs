using System;
using System.Collections.Generic;
using System.Linq;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Godot;

namespace GlobalArena.Godot;

// Shared view-only geometry; no market or route search. The caller must
// supply authorized published cargo before drawing in normal gameplay.
internal readonly record struct GaTradeRenderBand(Vector3 A, Vector3 B, float Width);

internal static class GaMixedTradeRenderGeometry
{
    internal static SphericalPoint3 Resolve(StrategicSphericalGeometry geometry,
        StrategicTopology topology, FoundationMixedTradeAnchor anchor)
    {
        return anchor.Kind switch
        {
            FoundationMixedTradeAnchorKind.TileCenter =>
                geometry.GetCell(new StrategicCellId(anchor.Ordinal)).Center,
            FoundationMixedTradeAnchorKind.BoundaryVertex =>
                geometry.GetVertex(new StrategicVertexId(anchor.Ordinal)).Position,
            FoundationMixedTradeAnchorKind.RiverMidpoint => Midpoint(geometry,
                topology.Edges[checked((int)anchor.Ordinal - 1)]),
            _ => throw new InvalidOperationException("Unknown mixed trade anchor.")
        };
    }

    private static SphericalPoint3 Midpoint(StrategicSphericalGeometry geometry, StrategicEdge edge)
    {
        var a = geometry.GetVertex(edge.IncidentVertexIds[0]).Position;
        var b = geometry.GetVertex(edge.IncidentVertexIds[1]).Position;
        return new SphericalPoint3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    }

    internal static bool Resident(StrategicTopology topology, FoundationMixedTradeAnchor anchor,
        Func<ulong, bool> contains)
    {
        return anchor.Kind switch
        {
            FoundationMixedTradeAnchorKind.TileCenter => contains(anchor.Ordinal),
            FoundationMixedTradeAnchorKind.RiverMidpoint =>
                topology.Edges[checked((int)anchor.Ordinal - 1)].IncidentCellIds.Any(c => contains(c.Value)),
            FoundationMixedTradeAnchorKind.BoundaryVertex =>
                topology.Vertices[checked((int)anchor.Ordinal - 1)].IncidentCellIds.Any(c => contains(c.Value)),
            _ => throw new InvalidOperationException("Unknown mixed trade anchor.")
        };
    }

    internal static GaTradeRenderBand Build(FoundationMixedTradeAnchor a,
        FoundationMixedTradeAnchor b, ulong cargo, Func<FoundationMixedTradeAnchor, Vector3> position,
        bool strategic)
    {
        if (a == b || cargo == 0UL) throw new InvalidOperationException("Invalid trade ink segment.");
        Vector3 p = position(a), q = position(b);
        if (!p.IsFinite() || !q.IsFinite() || p.DistanceSquaredTo(q) < 1e-12f)
            throw new InvalidOperationException("Degenerate mixed trade ink.");
        return new(p, q, strategic ? GaCartographicStyle.StrategicTradeWidth(cargo)
            : GaCartographicStyle.TradeWidth(cargo));
    }

    internal static FoundationMixedTradeAnchor Center(ulong id) =>
        new(FoundationMixedTradeAnchorKind.TileCenter, id);
}
