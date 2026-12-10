namespace GlobalArena.World;

public readonly record struct SuefRetentionGeometryReading(
    SuefRetentionTerrainProposal Previous, int SpillCorners, int ConnectedCorners,
    SuefTerrainKind RefinedTerrain);

public readonly record struct SuefRetentionEdgeReading(
    StrategicEdgeId Edge, int NewWaterBanks, bool FromTouchesNewWater,
    bool ToTouchesNewWater, long OriginalFlowRaw);

public readonly record struct SuefRetentionLakeComponent(
    StrategicCellId Id, int TileCount, int BasinCount, bool TouchesOriginalWater);

/// <summary>LAB-03E: compare LAB-03D proposals with a connected, below-level
/// bank-sill proxy. Only diagnostic; no surface, routing or water-budget mutation.</summary>
public sealed class SuefRetentionTopologyAudit
{
    public IReadOnlyList<SuefRetentionGeometryReading> Geometry { get; }
    public IReadOnlyList<SuefRetentionEdgeReading> Edges { get; }
    public IReadOnlyList<SuefRetentionLakeComponent> Lakes { get; }

    private SuefRetentionTopologyAudit(SuefRetentionGeometryReading[] geometry,
        SuefRetentionEdgeReading[] edges, SuefRetentionLakeComponent[] lakes)
    {
        Geometry = Array.AsReadOnly(geometry);
        Edges = Array.AsReadOnly(edges);
        Lakes = Array.AsReadOnly(lakes);
    }

    public static bool IsLake(SuefTerrainKind terrain) =>
        terrain is SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater;

    public static SuefRetentionTopologyAudit Generate(SuefEdgeDrainageCandidate drainage,
        SuefRetentionProjectionProfile profile)
    {
        ArgumentNullException.ThrowIfNull(drainage);
        var world = drainage.World;
        var topology = world.PhysicalTopology;
        int V(StrategicVertexId id) => checked((int)id.Value - 1);
        int C(StrategicCellId id) => checked((int)id.Value - 1);
        int E(StrategicEdgeId id) => checked((int)id.Value - 1);
        bool Land(StrategicCellId id) =>
            world.Tiles[C(id)].SurfaceCandidate == FoundationFineSurfaceKind.Land;
        var projection = SuefRetentionProjection.Generate(drainage, profile);
        var levels = projection.Basins.ToDictionary(b => b.Basin, b => b.CandidateLevelSumRaw);
        var original = SuefRetentionAudit.Generate(drainage).ToDictionary(r => r.Tile);
        var basinMembers = drainage.Basins.ToDictionary(b => b.Id, b => b.Vertices.ToHashSet());
        var subcomponent = new Dictionary<StrategicVertexId, StrategicVertexId>();
        foreach (var basin in drainage.Basins.OrderBy(b => b.Id.Value))
        {
            if (!levels.TryGetValue(basin.Id, out long level)) continue;
            var members = basinMembers[basin.Id];
            foreach (var start in basin.Vertices.OrderBy(v => v.Value))
            {
                if (subcomponent.ContainsKey(start)) continue;
                var queue = new Queue<StrategicVertexId>();
                // A vertex with no below-level internal connection is dry.
                foreach (var edgeId in topology.Vertices[V(start)].IncidentEdgeIds)
                {
                    var edge = topology.Edges[E(edgeId)];
                    if (!edge.IncidentCellIds.All(Land) ||
                        !edge.IncidentVertexIds.All(members.Contains) ||
                        edge.IncidentCellIds.Sum(c => world.Tiles[C(c)].ElevationRaw) >= level)
                        continue;
                    subcomponent.Add(start, start);
                    queue.Enqueue(start);
                    break;
                }
                while (queue.TryDequeue(out var at))
                {
                    foreach (var edgeId in topology.Vertices[V(at)].IncidentEdgeIds)
                    {
                        var edge = topology.Edges[E(edgeId)];
                        if (!edge.IncidentCellIds.All(Land) ||
                            !edge.IncidentVertexIds.All(members.Contains) ||
                            edge.IncidentCellIds.Sum(c => world.Tiles[C(c)].ElevationRaw) >= level)
                            continue;
                        var next = edge.IncidentVertexIds.Single(v => v != at);
                        if (subcomponent.TryAdd(next, start)) queue.Enqueue(next);
                    }
                }
            }
        }

        var geometry = new List<SuefRetentionGeometryReading>();
        var water = new Dictionary<StrategicCellId, StrategicVertexId>();
        foreach (var p in projection.Proposals)
        {
            var row = original[p.Tile];
            var tileId = p.Tile.FineStrategicCellId;
            var tile = world.Tiles[C(tileId)];
            // Count only corners in the assigned basin AND in one connected
            // subcomponent. Never combine disjoint pockets or different basins.
            var members = basinMembers[p.Basin];
            int covered = topology.Cells[C(tileId)].IncidentVertexIds
                .Where(v => members.Contains(v) && subcomponent.ContainsKey(v))
                .GroupBy(v => subcomponent[v]).Select(g => g.Count()).DefaultIfEmpty(0).Max();
            var refined = SuefRetentionProjection.Classify(row with { CoveredCorners = covered },
                tile.TemperatureRaw, p.CandidateDepthSumRaw, profile.MinimumLakeDepthSumRaw);
            geometry.Add(new(p, row.CoveredCorners, covered, refined));
            if (IsLake(refined)) water.Add(tileId, p.Basin);
        }

        bool Touches(StrategicVertexId v) =>
            topology.Vertices[V(v)].IncidentCellIds.Any(water.ContainsKey);
        var edges = drainage.Edges.Select(r =>
        {
            var f = r.Flow;
            var edge = topology.Edges[E(f.Edge)];
            return new SuefRetentionEdgeReading(f.Edge, edge.IncidentCellIds.Count(water.ContainsKey),
                Touches(f.From), Touches(f.To), f.FlowRaw);
        }).ToArray();

        // Connected discrete lake tiles (edge adjacency, not corner contact).
        // Cross-basin adjacency and original sea contact are reported, not merged
        // into any hydrologic model or silently resolved.
        var lakes = new List<SuefRetentionLakeComponent>();
        var visited = new HashSet<StrategicCellId>();
        foreach (var start in water.Keys.OrderBy(c => c.Value))
        {
            if (!visited.Add(start)) continue;
            var queue = new Queue<StrategicCellId>();
            var basins = new HashSet<StrategicVertexId>();
            int count = 0;
            bool coastal = false;
            queue.Enqueue(start);
            while (queue.TryDequeue(out var at))
            {
                count++;
                basins.Add(water[at]);
                foreach (var next in topology.Cells[C(at)].AdjacentCellIds)
                {
                    if (!Land(next)) coastal = true;
                    if (water.ContainsKey(next) && visited.Add(next)) queue.Enqueue(next);
                }
            }
            lakes.Add(new(start, count, basins.Count, coastal));
        }
        return new(geometry.ToArray(), edges, lakes.ToArray());
    }
}
