using System.Globalization;
using System.Text;

namespace GlobalArena.World;

/// <summary>LAB-02B: local read-only preview from actual fine polygons.
/// Radius is measured in graph steps; regional overlays are not consulted.</summary>
public static class SuefTerrainPreview
{
    public static string Render(SuefFineTerrainCandidate world,
        StrategicCellId focus, int radius = 5)
    {
        ArgumentNullException.ThrowIfNull(world);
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
        svg.AppendLine("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"960\" height=\"1050\" viewBox=\"0 0 960 1050\">");
        svg.AppendLine("<rect width=\"960\" height=\"1050\" fill=\"#14212c\"/>");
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
            svg.Append("\" fill=\"").Append(Color(tile))
                .AppendLine("\" stroke=\"#253743\" stroke-width=\"1.2\" stroke-linejoin=\"round\"/>");
        }
        svg.AppendLine("<circle cx=\"480\" cy=\"480\" r=\"6\" fill=\"none\" stroke=\"white\" stroke-width=\"2\"/>");
        var legend = new (string Name, string Color)[] {
            ("Ocean", "#487ca7"), ("Desert", "#d5b476"), ("Steppe", "#a9a56a"),
            ("Prairie", "#9fbd79"), ("Forest", "#3d744b"), ("Hills", "#a38a68"),
            ("Mountains", "#9b9ca1"), ("Firm sea ice", "#d9edf2") };
        for (int i = 0; i < legend.Length; i++)
        {
            int x = 24 + (i % 4) * 234, y = 955 + (i / 4) * 33;
            svg.AppendLine(FormattableString.Invariant($"<rect x=\"{x}\" y=\"{y}\" width=\"18\" height=\"18\" fill=\"{legend[i].Color}\"/><text x=\"{x+27}\" y=\"{y+15}\" fill=\"white\" font-size=\"17\">{legend[i].Name}</text>"));
        }
        return svg.AppendLine("</svg>").ToString();
    }

    private static string Color(SuefFineTerrainCandidate.Tile tile)
    {
        if (tile.SurfaceCandidate == FoundationFineSurfaceKind.FirmSeaIce) return "#d9edf2";
        return tile.TerrainCandidate switch
        {
            ExperimentalProceduralBiomeClassifier.Biome.Ocean => "#487ca7",
            ExperimentalProceduralBiomeClassifier.Biome.Desert => "#d5b476",
            ExperimentalProceduralBiomeClassifier.Biome.Steppe => "#a9a56a",
            ExperimentalProceduralBiomeClassifier.Biome.Prairie => "#9fbd79",
            ExperimentalProceduralBiomeClassifier.Biome.Forest => "#3d744b",
            ExperimentalProceduralBiomeClassifier.Biome.Hills => "#a38a68",
            ExperimentalProceduralBiomeClassifier.Biome.Mountains => "#9b9ca1",
            _ => throw new InvalidOperationException("Unknown reference terrain.")
        };
    }
}
