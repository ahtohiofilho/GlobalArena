using System.Xml.Linq;

namespace GlobalArena.World;

public enum SuefExplorationStepResult : byte
{
    Moved, InvalidTile, NotAdjacent, Unknown, WaterBlocked
}

/// <summary>Explicit regional reference to a reached physical anchor, not ownership.</summary>
public readonly record struct SuefRegionalAnchorCandidate(
    StrategicCellId Region, PhysicalTacticalTileId Tile);

/// <summary>One undirected regional connection witness, not a market edge.</summary>
public sealed record SuefRegionalConnectionCandidate(
    StrategicCellId FromRegion, StrategicCellId ToRegion,
    IReadOnlyList<PhysicalTacticalTileId> PhysicalRoute, long Effort);

/// <summary>LAB-04B: one experimental land scout on the integrated candidate.
/// One neighboring physical tile per step, with finite categorical effort. No region ownership, turn costs,
/// combat, persistence, naval travel, or authoritative game state.</summary>
public sealed class SuefMovementExplorationCandidate
{
    private readonly SuefRetentionIntegratedCandidate? _surface;
    private readonly SuefPreparedFaultWorld? _faultSurface;
    private readonly StrategicTopology _topology;
    private readonly HashSet<StrategicCellId> _known = new();
    private readonly HashSet<StrategicCellId> _visited = new();
    private readonly HashSet<StrategicEdgeId> _rivers;
    public PhysicalTacticalTileId Position { get; private set; }
    public int StepCount { get; private set; }
    public long EffortSpent { get; private set; }
    public long RiverCutoffRaw { get; }
    internal object SurfaceSource => _faultSurface is { } fault ? fault : _surface!;
    internal StrategicTopology PhysicalTopology => _topology;
    internal SuefRetentionIntegratedCandidate PhysicalSurface => _surface??
        throw new InvalidOperationException("Recomposed exploration cannot use the native donor surface.");

    public SuefMovementExplorationCandidate(SuefRetentionIntegratedCandidate surface,
        PhysicalTacticalTileId start, long? riverCutoffRaw = null)
    {
        ArgumentNullException.ThrowIfNull(surface);
        _surface = surface;
        _topology = surface.Source.World.PhysicalTopology;
        // Reuse the LAB-03I review reference, not a final canonical cutoff.
        RiverCutoffRaw = surface.ResolveRiverCutoff(riverCutoffRaw ?? SuefRetentionIntegratedCandidate.ScaleCutoff(
            4_000_000, 10 * 48 * 48 + 2, _topology.Cells.Count));
        _rivers = surface.RiversForGameplay(RiverCutoffRaw).Select(r => r.Residual.Edge).ToHashSet();
        Start(start);
    }

    // The materialized reach set is authoritative for this detached
    // candidate. Never select the donor's rivers or a local-only cutoff.
    public static SuefMovementExplorationCandidate FromPreparedFault(SuefPreparedFaultWorld world,
        PhysicalTacticalTileId start) => new(world,start);

    private SuefMovementExplorationCandidate(SuefPreparedFaultWorld world,PhysicalTacticalTileId start)
    {
        ArgumentNullException.ThrowIfNull(world);
        _faultSurface=world;
        _topology=world.Topology;
        RiverCutoffRaw=world.Donor.Surface.GameplayRiverCutoffRaw??
            throw new InvalidOperationException("Recomposed world has no bound river policy.");
        _rivers=world.Rivers.Rivers.Where(r=>r.IsRiver&&r.Edge.HasValue)
            .Select(r=>r.Edge!.Value).ToHashSet();
        Start(start);
    }

    private void Start(PhysicalTacticalTileId start)
    {
        if (!IsLocal(start) || !IsLand(start.FineStrategicCellId))
            throw new ArgumentException("The scout must start on a local terrestrial tile.", nameof(start));
        Position = start;
        Reveal();
    }

    private SuefTerrainKind TerrainAt(StrategicCellId id)=>_faultSurface is { } fault?
        fault.Soil[checked((int)id.Value-1)].Terrain:PhysicalSurface.TerrainAt(id);

    private bool IsLocal(PhysicalTacticalTileId id) =>
        id.IsValid && id.FineGoldbergParameters == _topology.Parameters &&
        id.FineStrategicCellId.Value <= (ulong)_topology.Cells.Count;

    private IReadOnlyList<StrategicCellId> Neighbors(StrategicCellId id) =>
        _topology.Cells[checked((int)id.Value - 1)].AdjacentCellIds;

    private PhysicalTacticalTileId Id(StrategicCellId id) => new(_topology.Parameters, id);

    // Only the discrete terrain/surface contract participates in movement.
    // All terrestrial categories remain walkable; their effort is categorical.
    private bool IsLand(StrategicCellId id) =>
        (_faultSurface is { } fault?fault.SurfaceAt(id):PhysicalSurface.SurfaceAt(id)) == FoundationFineSurfaceKind.Land;

    private void Reveal()
    {
        var at = Position.FineStrategicCellId;
        _visited.Add(at);
        _known.Add(at);
        _known.UnionWith(Neighbors(at));
    }

    public IReadOnlyList<PhysicalTacticalTileId> KnownTiles =>
        Array.AsReadOnly(_known.OrderBy(id => id.Value).Select(Id).ToArray());

    public SuefTerrainKind? KnownTerrainAt(PhysicalTacticalTileId id) =>
        IsLocal(id) && _known.Contains(id.FineStrategicCellId)
            ? TerrainAt(id.FineStrategicCellId) : null;

    private bool EdgeKnown(StrategicEdgeId edgeId)
    {
        var edge = _topology.Edges[checked((int)edgeId.Value - 1)];
        return edge.IncidentCellIds.All(_known.Contains) &&
            edge.IncidentVertexIds.All(v => _topology.Vertices[checked((int)v.Value - 1)]
                .IncidentCellIds.All(_known.Contains));
    }

    // Same discovery predicate as the visible river layer: never infer an
    // ordinary crossing from the absence of a revealed river.
    private StrategicEdgeId? KnownEdgeAt(PhysicalTacticalTileId from,
        PhysicalTacticalTileId to)
    {
        if (!IsLocal(from) || !IsLocal(to)) return null;
        var a = from.FineStrategicCellId;
        var b = to.FineStrategicCellId;
        if (!_known.Contains(a) || !_known.Contains(b) || !Neighbors(a).Contains(b))
            return null;
        foreach (var edgeId in _topology.Cells[checked((int)a.Value - 1)].IncidentEdgeIds)
        {
            var edge = _topology.Edges[checked((int)edgeId.Value - 1)];
            if (!edge.IncidentCellIds.Contains(b)) continue;
            if (!EdgeKnown(edgeId)) return null;
            return edgeId;
        }
        throw new InvalidOperationException("Adjacent physical tiles must share an edge.");
    }

    public SuefTacticalCrossingKind? KnownCrossingAt(PhysicalTacticalTileId from,PhysicalTacticalTileId to)
    {
        var edge=KnownEdgeAt(from,to);
        return edge.HasValue?(_rivers.Contains(edge.Value)?SuefTacticalCrossingKind.River:SuefTacticalCrossingKind.Ordinary):null;
    }

    // Admission uses only revealed incidence and the final physical land
    // domain. It does not evaluate an ordinal terrain or movement score.
    public PhysicalTacticalEdgeId? KnownLandEdgeAt(PhysicalTacticalTileId from,PhysicalTacticalTileId to)
    {
        var edge=KnownEdgeAt(from,to);
        return edge.HasValue&&IsLand(from.FineStrategicCellId)&&IsLand(to.FineStrategicCellId)?
            new PhysicalTacticalEdgeId(_topology.Parameters,edge.Value):null;
    }

    public int? KnownStepEffort(PhysicalTacticalTileId from, PhysicalTacticalTileId to)
    {
        var crossing = KnownCrossingAt(from, to);
        if (!crossing.HasValue) return null;
        return SuefTacticalMovementRules.StepEffort(TerrainAt(from.FineStrategicCellId),
            TerrainAt(to.FineStrategicCellId), crossing.Value);
    }

    public SuefExplorationStepResult TryStep(PhysicalTacticalTileId target)
    {
        if (!IsLocal(target)) return SuefExplorationStepResult.InvalidTile;
        var id = target.FineStrategicCellId;
        if (!_known.Contains(id)) return SuefExplorationStepResult.Unknown;
        if (!Neighbors(Position.FineStrategicCellId).Contains(id))
            return SuefExplorationStepResult.NotAdjacent;
        if (!IsLand(id)) return SuefExplorationStepResult.WaterBlocked;
        var effort = KnownStepEffort(Position, target);
        if (!effort.HasValue) return SuefExplorationStepResult.Unknown;
        int steps = checked(StepCount + 1);
        long spent = checked(EffortSpent + effort.Value);
        Position = target;
        StepCount = steps;
        EffortSpent = spent;
        Reveal();
        return SuefExplorationStepResult.Moved;
    }

    /// <summary>Minimum categorical effort through known tiles and crossings.
    /// Includes current position; empty if target is unknown or unreachable.
    /// Does not inspect terrain on unknown tiles or mutate exploration.</summary>
    public IReadOnlyList<PhysicalTacticalTileId> PlanKnownRoute(PhysicalTacticalTileId target) =>
        PlanKnownRoute(Position, target);

    private IReadOnlyList<PhysicalTacticalTileId> PlanKnownRoute(
        PhysicalTacticalTileId origin, PhysicalTacticalTileId target)
    {
        if (!IsLocal(origin) || !IsLocal(target)) return Array.Empty<PhysicalTacticalTileId>();
        var goal = target.FineStrategicCellId;
        var start = origin.FineStrategicCellId;
        if (!_known.Contains(start) || !_known.Contains(goal) || !IsLand(start) || !IsLand(goal))
            return Array.Empty<PhysicalTacticalTileId>();
        var prev = new Dictionary<StrategicCellId, StrategicCellId> { [start] = start };
        var distance = new Dictionary<StrategicCellId, long> { [start] = 0 };
        var queue = new PriorityQueue<StrategicCellId, (long Effort, ulong Id)>();
        queue.Enqueue(start, (0, start.Value));
        while (queue.TryDequeue(out var at, out var priority))
        {
            if (distance[at] != priority.Effort) continue;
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
                var effort = KnownStepEffort(Id(at), Id(next));
                if (!effort.HasValue) continue;
                long total = checked(priority.Effort + effort.Value);
                if (distance.TryGetValue(next, out long prior) && prior <= total) continue;
                distance[next] = total;
                prev[next] = at;
                queue.Enqueue(next, (total, next.Value));
            }
        }
        return Array.Empty<PhysicalTacticalTileId>();
    }

    /// <summary>LAB-05A: an experimental connection between explicitly reached
    /// terrestrial anchors of two adjacent regional boards. Neither regional
    /// center nor board membership constrains the physical route. An anchor
    /// shared by the selected pair is not a sufficient witness in this test.
    /// No authoritative discovery, market edge, freight cost or infrastructure.</summary>
    public SuefRegionalConnectionCandidate? DeriveKnownRegionalConnection(
        StrategicTopology regions, StrategicCellId fromRegion, StrategicCellId toRegion,
        PhysicalTacticalTileId fromAnchor, PhysicalTacticalTileId toAnchor)
    {
        ArgumentNullException.ThrowIfNull(regions);
        if (!IsLocal(fromAnchor) || !IsLocal(toAnchor) ||
            !_visited.Contains(fromAnchor.FineStrategicCellId) ||
            !_visited.Contains(toAnchor.FineStrategicCellId) ||
            fromAnchor == toAnchor)
            return null;
        if (!fromRegion.IsValid || !toRegion.IsValid ||
            fromRegion.Value > (ulong)regions.Cells.Count ||
            toRegion.Value > (ulong)regions.Cells.Count ||
            !regions.Cells[checked((int)fromRegion.Value - 1)].AdjacentCellIds.Contains(toRegion))
            return null;
        var boards = SuefGeometricIncidenceProbe.BoardTiles(_topology, regions,
            new[] { fromRegion, toRegion });
        return DeriveWithBoards(boards, fromRegion, toRegion, fromAnchor, toAnchor);
    }

    private SuefRegionalConnectionCandidate? DeriveWithBoards(
        IReadOnlyDictionary<StrategicCellId, IReadOnlyList<StrategicCellId>> boards,
        StrategicCellId fromRegion, StrategicCellId toRegion,
        PhysicalTacticalTileId fromAnchor, PhysicalTacticalTileId toAnchor)
    {
        var a = fromAnchor.FineStrategicCellId;
        var b = toAnchor.FineStrategicCellId;
        if (!boards[fromRegion].Contains(a) || boards[toRegion].Contains(a) ||
            !boards[toRegion].Contains(b) || boards[fromRegion].Contains(b))
            return null;
        // Canonical endpoint ordering also resolves equal-effort tie breaks
        // identically when the caller requests the reverse direction.
        bool reverse = fromRegion.Value > toRegion.Value;
        var route = reverse ? PlanKnownRoute(toAnchor, fromAnchor) :
            PlanKnownRoute(fromAnchor, toAnchor);
        if (route.Count == 0) return null;
        long effort = 0;
        for (int i = 1; i < route.Count; i++)
            effort = checked(effort + KnownStepEffort(route[i - 1], route[i])!.Value);
        return new(fromRegion, toRegion,
            reverse ? Array.AsReadOnly(route.Reverse().ToArray()) : route, effort);
    }

    /// <summary>LAB-05B: enumerate distinct physically anchored witnesses,
    /// without collapsing different endpoints into a single regional edge.
    /// Only explicitly supplied, reached anchors are eligible. No automatic
    /// placement, ownership, economic edge selection or persistence.</summary>
    public IReadOnlyList<SuefRegionalConnectionCandidate> DeriveKnownRegionalConnections(
        StrategicTopology regions, IEnumerable<SuefRegionalAnchorCandidate> anchors)
    {
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(anchors);
        var eligible = anchors.Distinct()
            .Where(a => a.Region.IsValid && a.Region.Value <= (ulong)regions.Cells.Count &&
                IsLocal(a.Tile) && _visited.Contains(a.Tile.FineStrategicCellId))
            .OrderBy(a => a.Region.Value).ThenBy(a => a.Tile.FineStrategicCellId.Value)
            .GroupBy(a => a.Region).ToDictionary(g => g.Key, g => g.ToArray());
        if (eligible.Count < 2) return Array.Empty<SuefRegionalConnectionCandidate>();
        var boards = SuefGeometricIncidenceProbe.BoardTiles(_topology, regions,
            eligible.Keys.OrderBy(r => r.Value).ToArray());
        var links = new List<SuefRegionalConnectionCandidate>();
        foreach (var from in eligible.Keys.OrderBy(r => r.Value))
        foreach (var to in regions.Cells[checked((int)from.Value - 1)].AdjacentCellIds
            .Where(r => r.Value > from.Value && eligible.ContainsKey(r)).OrderBy(r => r.Value))
        foreach (var a in eligible[from])
        foreach (var b in eligible[to])
        {
            if (a.Tile == b.Tile) continue;
            var link = DeriveWithBoards(boards, from, to, a.Tile, b.Tile);
            if (link is not null) links.Add(link);
        }
        return Array.AsReadOnly(links.ToArray());
    }

    /// <summary>Physical connector between two reached anchors. Regional
    /// labels alone never establish continuity; different endpoints require
    /// a known traversable path and its own effort. Same tile costs zero.
    /// This is not a regional or economic routing engine.</summary>
    public IReadOnlyList<PhysicalTacticalTileId> PlanKnownAnchorConnector(
        PhysicalTacticalTileId from, PhysicalTacticalTileId to)
    {
        if (!IsLocal(from) || !IsLocal(to) ||
            !_visited.Contains(from.FineStrategicCellId) ||
            !_visited.Contains(to.FineStrategicCellId))
            return Array.Empty<PhysicalTacticalTileId>();
        return PlanKnownRoute(from, to);
    }

    /// <summary>Diagnostic local view with actual polygon geometry, fog and
    /// scout marker. Unknown terrain, provenance, glyphs and incident river
    /// metadata are removed, not merely covered with another graphic.</summary>
    public string RenderForReview(int radius, long riverCutoffRaw)
    {
        if (riverCutoffRaw != RiverCutoffRaw)
            throw new ArgumentException("Review must use the same river mask as movement.", nameof(riverCutoffRaw));
        if(_faultSurface is not null)
            throw new NotSupportedException("Native SVG review cannot render recomposed exploration.");
        var document = XDocument.Parse(PhysicalSurface.RenderForReview(
            Position.FineStrategicCellId, radius, RiverCutoffRaw));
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
            var edgeId = _topology.Edges[checked((int)id - 1)].Id;
            if (!_rivers.Contains(edgeId)||!EdgeKnown(edgeId)) { line.Remove(); continue; }
            line.Attribute("data-flow")?.Remove();
            line.SetAttributeValue("data-crossing", SuefTacticalCrossingKind.River.ToString());
        }
        root.Elements(ns + "text").Single(t => (string?)t.Attribute("y") == "32").Value =
            FormattableString.Invariant($"Physical exploration | G({_topology.Parameters.M},{_topology.Parameters.N})");
        // Do not expose counts derived from hidden rivers.
        root.Elements(ns + "text").Single(t => (string?)t.Attribute("y") == "52").Value =
            FormattableString.Invariant($"LAB-04B | steps {StepCount} | effort {EffortSpent} | explored {_known.Count}");
        root.Elements(ns + "circle").Single().SetAttributeValue("data-scout-tile", Position.FineStrategicCellId.Value);
        root.Elements(ns + "circle").Single().SetAttributeValue("fill", "#f7d878");
        return document.ToString(SaveOptions.DisableFormatting);
    }
}
