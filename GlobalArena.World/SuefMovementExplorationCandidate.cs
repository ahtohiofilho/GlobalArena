using System.Xml.Linq;

namespace GlobalArena.World;

public enum SuefExplorationStepResult : byte
{
    Moved, InvalidTile, NotAdjacent, Unknown, WaterBlocked
}

/// <summary>LAB-04A: one experimental land scout on the integrated candidate.
/// One neighboring physical tile per step. No region ownership, time costs,
/// combat, persistence, naval travel, or authoritative game state.</summary>
public sealed class SuefMovementExplorationCandidate
{
    private readonly SuefRetentionIntegratedCandidate _surface;
    private readonly StrategicTopology _topology;
    private readonly HashSet<StrategicCellId> _known = new();
    public PhysicalTacticalTileId Position { get; private set; }
    public int StepCount { get; private set; }

    public SuefMovementExplorationCandidate(SuefRetentionIntegratedCandidate surface,
        PhysicalTacticalTileId start)
    {
        ArgumentNullException.ThrowIfNull(surface);
        _surface = surface;
        _topology = surface.Source.World.PhysicalTopology;
        if (!IsLocal(start) || !IsLand(start.FineStrategicCellId))
            throw new ArgumentException("The scout must start on a local terrestrial tile.", nameof(start));
        Position = start;
        Reveal();
    }

    private bool IsLocal(PhysicalTacticalTileId id) =>
        id.IsValid && id.FineGoldbergParameters == _topology.Parameters &&
        id.FineStrategicCellId.Value <= (ulong)_topology.Cells.Count;

    private IReadOnlyList<StrategicCellId> Neighbors(StrategicCellId id) =>
        _topology.Cells[checked((int)id.Value - 1)].AdjacentCellIds;

    private PhysicalTacticalTileId Id(StrategicCellId id) => new(_topology.Parameters, id);

    // Only the discrete terrain/surface contract participates in movement.
    // All terrestrial categories are walkable in this first smoke experiment.
    private bool IsLand(StrategicCellId id) =>
        _surface.SurfaceAt(id) == FoundationFineSurfaceKind.Land;

    private void Reveal()
    {
        var at = Position.FineStrategicCellId;
        _known.Add(at);
        _known.UnionWith(Neighbors(at));
    }

    public IReadOnlyList<PhysicalTacticalTileId> KnownTiles =>
        Array.AsReadOnly(_known.OrderBy(id => id.Value).Select(Id).ToArray());

    public SuefTerrainKind? KnownTerrainAt(PhysicalTacticalTileId id) =>
        IsLocal(id) && _known.Contains(id.FineStrategicCellId)
            ? _surface.TerrainAt(id.FineStrategicCellId) : null;

    public SuefExplorationStepResult TryStep(PhysicalTacticalTileId target)
    {
        if (!IsLocal(target)) return SuefExplorationStepResult.InvalidTile;
        var id = target.FineStrategicCellId;
        if (!_known.Contains(id)) return SuefExplorationStepResult.Unknown;
        if (!Neighbors(Position.FineStrategicCellId).Contains(id))
            return SuefExplorationStepResult.NotAdjacent;
        if (!IsLand(id)) return SuefExplorationStepResult.WaterBlocked;
        int steps = checked(StepCount + 1);
        Position = target;
        StepCount = steps;
        Reveal();
        return SuefExplorationStepResult.Moved;
    }

    /// <summary>Shortest step-count path through previously explored land.
    /// Includes current position; empty if target is unknown or unreachable.
    /// Does not inspect terrain on unknown tiles or mutate exploration.</summary>
    public IReadOnlyList<PhysicalTacticalTileId> PlanKnownRoute(PhysicalTacticalTileId target)
    {
        if (!IsLocal(target)) return Array.Empty<PhysicalTacticalTileId>();
        var goal = target.FineStrategicCellId;
        var start = Position.FineStrategicCellId;
        if (!_known.Contains(goal) || !IsLand(goal)) return Array.Empty<PhysicalTacticalTileId>();
        var prev = new Dictionary<StrategicCellId, StrategicCellId> { [start] = start };
        var queue = new Queue<StrategicCellId>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var at))
        {
            if (at == goal)
            {
                var route = new List<PhysicalTacticalTileId> { Id(at) };
                while (at != start)
                {
                    at = prev[at];
                    route.Add(Id(at));
                }
                route.Reverse();
                return Array.AsReadOnly(route.ToArray());
            }
            foreach (var next in Neighbors(at).OrderBy(id => id.Value))
            {
                if (!_known.Contains(next) || prev.ContainsKey(next) || !IsLand(next)) continue;
                prev.Add(next, at);
                queue.Enqueue(next);
            }
        }
        return Array.Empty<PhysicalTacticalTileId>();
    }

    /// <summary>Diagnostic local view with actual polygon geometry, fog and
    /// scout marker. Unknown terrain, provenance, glyphs and incident river
    /// metadata are removed, not merely covered with another graphic.</summary>
    public string RenderForReview(int radius, long riverCutoffRaw)
    {
        var document = XDocument.Parse(_surface.RenderForReview(
            Position.FineStrategicCellId, radius, riverCutoffRaw));
        var root = document.Root!;
        XNamespace ns = root.Name.Namespace;
        var polygons = root.Elements(ns + "polygon").ToArray();
        var knownIds = _known.Select(v => v.Value).ToHashSet();
        foreach (var p in polygons)
        {
            ulong id = (ulong)p.Attribute("data-tile-id")!;
            if (knownIds.Contains(id)) continue;
            p.Attribute("data-terrain")?.Remove();
            p.Attribute("data-original-terrain")?.Remove();
            p.Attribute("data-surface")?.Remove();
            p.SetAttributeValue("data-unknown", "1");
            p.SetAttributeValue("fill", "#263642");
        }
        foreach (var g in root.Descendants(ns + "g").Where(e => e.Attribute("data-glyph-tile") != null).ToArray())
            if (!knownIds.Contains((ulong)g.Attribute("data-glyph-tile")!)) g.Remove();
        foreach (var line in root.Elements(ns + "line").ToArray())
        {
            ulong id = (ulong)line.Attribute("data-river-edge")!;
            var edge = _topology.Edges[checked((int)id - 1)];
            if (!edge.IncidentCellIds.All(c => knownIds.Contains(c.Value)) ||
                !edge.IncidentVertexIds.All(v => _topology.Vertices[checked((int)v.Value - 1)]
                    .IncidentCellIds.All(c => knownIds.Contains(c.Value)))) line.Remove();
        }
        root.Elements(ns + "text").Single(t => (string?)t.Attribute("y") == "32").Value =
            FormattableString.Invariant($"Physical exploration | G({_topology.Parameters.M},{_topology.Parameters.N})");
        // Do not expose counts derived from hidden rivers.
        root.Elements(ns + "text").Single(t => (string?)t.Attribute("y") == "52").Value =
            FormattableString.Invariant($"LAB-04A | steps {StepCount} | explored {_known.Count}");
        root.Elements(ns + "circle").Single().SetAttributeValue("data-scout-tile", Position.FineStrategicCellId.Value);
        root.Elements(ns + "circle").Single().SetAttributeValue("fill", "#f7d878");
        return document.ToString(SaveOptions.DisableFormatting);
    }
}
