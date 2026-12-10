using System.Globalization;
using System.Text;

namespace GlobalArena.World;

/// <summary>LAB-02B: local read-only preview from actual fine polygons.
/// Radius is measured in graph steps; regional overlays are not consulted.</summary>
public static class SuefTerrainPreview
{
    public static string Render(SuefFineTerrainCandidate world,
        StrategicCellId focus, int radius = 5,
        SuefEdgeDrainageCandidate? drainage = null, long minimumFlowRaw = 0)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (drainage is not null && (!ReferenceEquals(drainage.World, world) || minimumFlowRaw <= 0))
            throw new ArgumentException("River preview requires the same physical world and a positive cutoff.", nameof(drainage));
        if (drainage is null && minimumFlowRaw != 0)
            throw new ArgumentException("A cutoff requires physical drainage.", nameof(minimumFlowRaw));
        var topology = world.PhysicalTopology;
        if (!focus.IsValid || focus.Value > (ulong)topology.Cells.Count)
            throw new ArgumentOutOfRangeException(nameof(focus));
        if (radius < 0 || radius > 12)
            throw new ArgumentOutOfRangeException(nameof(radius));

        var geometry = StrategicSphericalGeometryGenerator.Generate(topology);
        var camera = TacticalCameraFrame.Create(geometry, focus);
        var seen = new HashSet<StrategicCellId> { focus };
        var queue = new Queue<(StrategicCellId Id, int Depth)>();
        queue.Enqueue((focus, 0));
        while (queue.Count > 0)
        {
            var (id, depth) = queue.Dequeue();
            if (depth == radius) continue;
            foreach (var next in topology.Cells[checked((int)id.Value - 1)].AdjacentCellIds)
                if (seen.Add(next)) queue.Enqueue((next, depth + 1));
        }

        var polygons = seen.OrderBy(id => id.Value).Select(id =>
        {
            var points = geometry.GetCell(id).BoundaryVertexIds
                .Select(v => TacticalSurfaceProjection.Project(camera, geometry.GetVertex(v).Position))
                .ToArray();
            if (points.Any(p => !p.IsFrontHemisphere))
                throw new NotSupportedException("Preview crosses the horizon; choose a smaller radius.");
            return (Id: id, Points: points);
        }).ToArray();
        double span = polygons.SelectMany(p => p.Points)
            .Max(p => Math.Max(Math.Abs(p.X), Math.Abs(p.Y)));
        if (!double.IsFinite(span) || span <= 0)
            throw new InvalidOperationException("Invalid preview extent.");

        var svg = new StringBuilder();
        svg.AppendLine("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"960\" height=\"1120\" viewBox=\"0 0 960 1120\">");
        svg.AppendLine("<rect width=\"960\" height=\"1120\" fill=\"#14212c\"/>");
        svg.AppendLine(FormattableString.Invariant($"<text x=\"24\" y=\"32\" fill=\"white\" font-size=\"20\">G({topology.Parameters.M},{topology.Parameters.N}) | seed {world.Seed} | focus {focus.Value} | radius {radius} | {seen.Count} tiles</text>"));
        foreach (var polygon in polygons)
        {
            var tile = world.Tiles[checked((int)polygon.Id.Value - 1)];
            svg.Append(FormattableString.Invariant($"<polygon data-tile-id=\"{polygon.Id.Value}\" data-terrain=\"{tile.TerrainCandidate}\" data-surface=\"{tile.SurfaceCandidate}\" points=\""));
            foreach (var point in polygon.Points)
            {
                svg.Append((480 + 420 * point.X / span).ToString("F4", CultureInfo.InvariantCulture))
                    .Append(',').Append((480 - 420 * point.Y / span).ToString("F4", CultureInfo.InvariantCulture))
                    .Append(' ');
            }
            svg.Append("\" fill=\"").Append(Color(tile.TerrainCandidate))
                .AppendLine("\" stroke=\"#253743\" stroke-width=\"1.2\" stroke-linejoin=\"round\"/>");
        }
        if (drainage is not null)
        {
            int visibleRivers = 0;
            foreach (var row in drainage.Edges)
            {
                if (row.Flow.FlowRaw < minimumFlowRaw) continue;
                var edge = topology.Edges[checked((int)row.Flow.Edge.Value - 1)];
                if (!edge.IncidentCellIds.Any(seen.Contains)) continue;
                var a = TacticalSurfaceProjection.Project(camera, geometry.GetVertex(row.Flow.From).Position);
                var b = TacticalSurfaceProjection.Project(camera, geometry.GetVertex(row.Flow.To).Position);
                // At least one selected bank owns the complete edge boundary.
                // Use exactly the same projection and fit as its tile polygon.
                svg.AppendLine(FormattableString.Invariant($"<line data-river-edge=\"{row.Flow.Edge.Value}\" data-from=\"{row.Flow.From.Value}\" data-to=\"{row.Flow.To.Value}\" data-flow=\"{row.Flow.FlowRaw}\" x1=\"{480 + 420 * a.X / span:F4}\" y1=\"{480 - 420 * a.Y / span:F4}\" x2=\"{480 + 420 * b.X / span:F4}\" y2=\"{480 - 420 * b.Y / span:F4}\" stroke=\"#48c5f5\" stroke-width=\"4\" stroke-linecap=\"round\"/>"));
                visibleRivers++;
            }
            svg.AppendLine(FormattableString.Invariant($"<text x=\"24\" y=\"52\" fill=\"#48c5f5\" font-size=\"16\">River edges | cutoff {minimumFlowRaw} | visible {visibleRivers} | uniform diagnostic width</text>"));
        }
        svg.AppendLine("<circle cx=\"480\" cy=\"480\" r=\"6\" fill=\"none\" stroke=\"white\" stroke-width=\"2\"/>");
        var legend = Enum.GetValues<SuefTerrainKind>();
        for (int i = 0; i < legend.Length; i++)
        {
            int x = 24 + (i % 4) * 234, y = 955 + (i / 4) * 33;
            svg.AppendLine(FormattableString.Invariant($"<rect x=\"{x}\" y=\"{y}\" width=\"18\" height=\"18\" fill=\"{Color(legend[i])}\"/><text x=\"{x+27}\" y=\"{y+15}\" fill=\"white\" font-size=\"17\">{Label(legend[i])}</text>"));
        }
        return svg.AppendLine("</svg>").ToString();
    }

    private static string Label(SuefTerrainKind kind) => kind switch
    {
        SuefTerrainKind.AridPlain => "Arid plain",
        SuefTerrainKind.GrasslandPlain => "Grassland plain",
        SuefTerrainKind.ForestPlain => "Forest plain",
        SuefTerrainKind.FrozenPlain => "Frozen plain",
        SuefTerrainKind.AridHill => "Arid hill",
        SuefTerrainKind.GrasslandHill => "Grassland hill",
        SuefTerrainKind.ForestHill => "Forest hill",
        SuefTerrainKind.FrozenHill => "Frozen hill",
        SuefTerrainKind.AridHighland => "Arid highland",
        SuefTerrainKind.VegetatedHighland => "Vegetated highland",
        SuefTerrainKind.FrozenHighland => "Frozen highland",
        SuefTerrainKind.RockyMountain => "Rocky mountain",
        SuefTerrainKind.FrozenMountain => "Frozen mountain",
        SuefTerrainKind.Wetland => "Wetland",
        SuefTerrainKind.OpenWater => "Open water",
        SuefTerrainKind.FrozenWater => "Frozen water",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static string Color(SuefTerrainKind kind) => kind switch
    {
        SuefTerrainKind.AridPlain => "#d5b476",
        SuefTerrainKind.GrasslandPlain => "#b6cf83",
        SuefTerrainKind.ForestPlain => "#4a9563",
        SuefTerrainKind.FrozenPlain => "#e0e9dd",
        SuefTerrainKind.AridHill => "#b78a48",
        SuefTerrainKind.GrasslandHill => "#8c9e5a",
        SuefTerrainKind.ForestHill => "#286042",
        SuefTerrainKind.FrozenHill => "#bfcac8",
        SuefTerrainKind.AridHighland => "#9d714e",
        SuefTerrainKind.VegetatedHighland => "#6e7950",
        SuefTerrainKind.FrozenHighland => "#9fadb5",
        SuefTerrainKind.RockyMountain => "#71696a",
        SuefTerrainKind.FrozenMountain => "#f4f4fa",
        SuefTerrainKind.Wetland => "#638d82",
        SuefTerrainKind.OpenWater => "#487ca7",
        SuefTerrainKind.FrozenWater => "#badfeb",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
