using System;
using System.Collections.Generic;
using System.Linq;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Godot;

namespace GlobalArena.Godot;

public partial class GlobePreview
{
    // Same normalized spherical positions and cartographic widths as the
    // existing great-circle/horizon-clipped ink. Not a publication API.
    internal IReadOnlyList<GaTradeRenderBand> BuildMixedSphericalTradeBands(
        StrategicTopology topology, IReadOnlyList<FoundationMixedTradeGeometrySegment> segments)
    {
        var geometry = _signedG18RouteGeometry ?? throw new InvalidOperationException("Missing signed globe geometry.");
        if (_signedG18Geography is null || topology.Parameters != _signedG18Geography.FineParameters)
            throw new InvalidOperationException("Foreign globe topology.");
        return segments.Select(row => GaMixedTradeRenderGeometry.Build(row.A, row.B, row.TotalCargoMicro,
            anchor => ToGodot(GaMixedTradeRenderGeometry.Resolve(geometry, topology, anchor)).Normalized(),
            strategic: true)).ToArray();
    }

    internal void AssertMixedSphericalPublication(StrategicTopology topology,
        IReadOnlyList<FoundationMixedTradeGeometrySegment> segments)
    {
        var expected = BuildMixedSphericalTradeBands(topology, segments);
        if (!_mixedSphericalTradeBands.SequenceEqual(expected) || _sphericalTradeBands.Count != 0 ||
            VisibleSphericalSettledTradeCrossings != expected.Count || HasSphericalTradeInk != (expected.Count > 0))
            throw new InvalidOperationException("Published mixed strategic ink mismatch.");
        ExerciseMixedSphericalTradeGeometry(topology, segments);
    }

    internal void ExerciseMixedSphericalTradeGeometry(StrategicTopology topology,
        IReadOnlyList<FoundationMixedTradeGeometrySegment> segments)
    {
        var bands = BuildMixedSphericalTradeBands(topology, segments);
        if (bands.Count != segments.Count) throw new InvalidOperationException("Lost mixed globe segment.");
        foreach (var band in bands)
        {
            var near = (band.A + band.B).Normalized() * 3f;
            if (!ClipTradeArc(band.A, band.B, near, out _, out _) ||
                ClipTradeArc(band.A, band.B, -near, out _, out _))
                throw new InvalidOperationException("Mixed route horizon clipping failed.");
        }
    }
}

public partial class TacticalContextPreview
{
    internal void AssertMixedTacticalPublication(IReadOnlyList<FoundationMixedTradeGeometrySegment> segments)
    {
        var expected = BuildMixedTacticalTradeBands(segments);
        if (!_mixedTacticalTradeBands.SequenceEqual(expected) || _tradeBands.Count != 0 ||
            VisibleSettledTradeCrossings != expected.Count || IsSettledTradeLayerVisible != (expected.Count > 0))
            throw new InvalidOperationException("Published mixed tactical ink mismatch.");
    }

    private Vector3 TacticalTradeCenter(FoundationMixedTradeAnchor anchor) =>
        TryGetSitePolygonCentroid(anchor.Ordinal, out var center) ? center : _tileCenters[anchor.Ordinal];

    // The same resident geometry, centroid and local projection as the
    // normal ink, with edge/vertex anchors on the rendered river itself.
    // No normal route publication until the participant read boundary exists.
    internal IReadOnlyList<GaTradeRenderBand> BuildMixedTacticalTradeBands(
        IReadOnlyList<FoundationMixedTradeGeometrySegment> segments)
    {
        if (_cachedPhysicalMap is null || _cachedFineWorld is null) return Array.Empty<GaTradeRenderBand>();
        var topology = _cachedPhysicalMap.FineTopology;
        var geometry = _cachedFineWorld.StrategicSphericalGeometry;
        bool Resident(FoundationMixedTradeAnchor anchor) =>
            GaMixedTradeRenderGeometry.Resident(topology, anchor, id => _renderedPhysicalTileIds.Contains(id)) &&
            (anchor.Kind != FoundationMixedTradeAnchorKind.TileCenter || _tileCenters.ContainsKey(anchor.Ordinal)) &&
            ConvertPoint(GaMixedTradeRenderGeometry.Resolve(geometry, topology, anchor)).Dot(_surfaceNormal) > 0.00001f;
        Vector3 Position(FoundationMixedTradeAnchor anchor) =>
            anchor.Kind == FoundationMixedTradeAnchorKind.TileCenter ? TacticalTradeCenter(anchor)
                : Flatten(GaMixedTradeRenderGeometry.Resolve(geometry, topology, anchor));
        return segments.Where(row => Resident(row.A) && Resident(row.B))
            .Select(row => GaMixedTradeRenderGeometry.Build(row.A, row.B, row.TotalCargoMicro,
                Position, strategic: false)).ToArray();
    }
}
