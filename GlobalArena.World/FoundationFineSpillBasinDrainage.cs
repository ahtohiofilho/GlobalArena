namespace GlobalArena.World;

/// <summary>A connected equal-escape-level component, not a measured lake.
/// Potential tiles require every corner to belong to this component and
/// cell elevation below its level. This deliberately conservative proxy
/// does not establish lake area, storage, water balance or wetness.</summary>
public sealed record FoundationSpillBasinComponent(
    StrategicVertexId Id, long SpillLevelSumRaw,
    IReadOnlyList<StrategicVertexId> Vertices,
    IReadOnlyList<StrategicCellId> PotentialWholeTiles,
    StrategicEdgeId OutletEdge, StrategicVertexId OutletFrom, StrategicVertexId OutletTo);

/// <summary>Plan B.2 first gate: consolidate connected retention-bearing
/// components at a common spill level. Choose one external outlet and
/// orient internal paths toward it. This is a static component projection,
/// not a full nested depression hierarchy or finite reservoir simulation.</summary>
public sealed class FoundationFineSpillBasinDrainage
{
    public FoundationFineFirstWorldgenIdentity SourceIdentity { get; }
    public IReadOnlyList<FoundationSpillBasinComponent> Basins { get; }
    public IReadOnlyList<FoundationSpillEdgeReading> Edges { get; }
    public long CoastalRunoffRaw { get; }
    public IReadOnlyDictionary<StrategicVertexId, long> SpillLevelsSumRaw { get; }

    private FoundationFineSpillBasinDrainage(FoundationFineFirstWorldgenIdentity identity,
        FoundationSpillBasinComponent[] basins, FoundationSpillEdgeReading[] edges, long coast,
        IReadOnlyDictionary<StrategicVertexId, long> spillLevels)
    {
        SourceIdentity = identity;
        Basins = Array.AsReadOnly(basins);
        Edges = Array.AsReadOnly(edges);
        CoastalRunoffRaw = coast;
        SpillLevelsSumRaw = spillLevels;
    }

    public static FoundationFineSpillBasinDrainage Generate(FoundationFineHydrology hydrology)
    {
        ArgumentNullException.ThrowIfNull(hydrology);
        var fields = hydrology.Fields;
        var raw = GenerateRaw(fields.Elevation, fields.LandWater, fields.WaterAvailability);
        return new(hydrology.SourceIdentity, raw.Basins, raw.Edges, raw.CoastalRunoff, raw.SpillLevels);
    }

    internal static (FoundationSpillBasinComponent[] Basins, FoundationSpillEdgeReading[] Edges,
        long CoastalRunoff, IReadOnlyDictionary<StrategicVertexId, long> SpillLevels)
        GenerateRaw(StrategicScalarField elevation, StrategicLandWaterMap landWater,
            StrategicScalarField availability, IReadOnlyList<long>? sampledSills=null, IReadOnlyList<long>? sampledFloors=null,IReadOnlyList<long>? localRunoff=null,bool preferDownhill=false)
    {
        var spill = FoundationFineSpillDrainage.GenerateRaw(elevation, landWater, availability, sampledSills, sampledFloors,localRunoff,preferDownhill);
        var topology = elevation.SurfaceGraph.StrategicTopology;
        int V(StrategicVertexId id) => checked((int)id.Value - 1);
        int E(StrategicEdgeId id) => checked((int)id.Value - 1);
        int C(StrategicCellId id) => checked((int)id.Value - 1);
        int n = topology.Vertices.Count;
        var by = spill.Vertices.ToDictionary(v => V(v.Vertex));
        var neighbors = Enumerable.Range(0, n)
            .Select(_ => new List<(int To, int Edge, long Sill)>()).ToArray();
        foreach (var edge in topology.Edges)
        {
            if (!edge.IncidentCellIds.All(c => landWater.GetKind(C(c)) == StrategicLandWaterKind.Land))
                continue;
            int a = V(edge.IncidentVertexIds[0]), b = V(edge.IncidentVertexIds[1]);
            long sill = sampledSills?[E(edge.Id)] ?? edge.IncidentCellIds.Sum(c => elevation.GetRawValue(C(c)));
            neighbors[a].Add((b, E(edge.Id), sill));
            neighbors[b].Add((a, E(edge.Id), sill));
        }
        var parent = Enumerable.Repeat(-1, n).ToArray();
        var parentEdge = Enumerable.Repeat(-1, n).ToArray();
        var parentSill = new long[n];
        foreach (var row in spill.Edges)
        {
            int i = V(row.Flow.From);
            parent[i] = V(row.Flow.To);
            parentEdge[i] = E(row.Flow.Edge);
            parentSill[i] = row.BankSillSumRaw;
        }
        var visited = new bool[n];
        var basins = new List<FoundationSpillBasinComponent>();
        foreach (int start in by.Keys.OrderBy(i => i))
        {
            if (visited[start] || by[start].Downstream is null) continue;
            long level = by[start].SpillLevelSumRaw;
            var members = new List<int>();
            var queue = new Queue<int>();
            visited[start] = true;
            queue.Enqueue(start);
            while (queue.TryDequeue(out int at))
            {
                members.Add(at);
                foreach (var link in neighbors[at])
                    if (!visited[link.To] && by.TryGetValue(link.To, out var target) &&
                        target.Downstream is not null && target.SpillLevelSumRaw == level && link.Sill <= level)
                    {
                        visited[link.To] = true;
                        queue.Enqueue(link.To);
                    }
            }
            // A sampled boundary may reach sea level between two land
            // centers. Sea-connected flats already have an acyclic shore
            // path and cannot inundate any above-sea cell center. Keep
            // that path, rather than invent a positive inland spill level.
            bool atSea=sampledSills is not null&&level<=checked(2L*landWater.SeaLevel.RawValue);
            // With an explicit connected-ocean mask, below-datum inland
            // land can retain water even at the reference sea level.
            // Such a component can discharge to a same-level coastal root.
            if(atSea&&(!landWater.UsesExplicitLandMask||
                !members.SelectMany(i=>topology.Vertices[i].IncidentCellIds).Any(c=>
                    landWater.GetKind(C(c))==StrategicLandWaterKind.Land&&
                    elevation.GetRawValue(C(c))<landWater.SeaLevel.RawValue)))continue;
            if (!members.Any(i => by[i].RetentionPotentialSumRaw > 0L)) continue;
            var memberSet = members.ToHashSet();
            var exits = members.SelectMany(i => neighbors[i]
                .Where(l => !memberSet.Contains(l.To) && by.TryGetValue(l.To, out var t) &&
                    (t.SpillLevelSumRaw < level || atSea&&t.Downstream is null&&t.SpillLevelSumRaw==level) && l.Sill <= level)
                .Select(l => (From: i, l.To, l.Edge, l.Sill)))
                .OrderBy(l => l.Sill).ThenBy(l => by[l.To].SpillLevelSumRaw)
                .ThenBy(l => l.Edge).ThenBy(l => l.From).ToArray();
            if (exits.Length == 0)
                throw new InvalidOperationException("Retention component has no external spill outlet.");
            var exit = exits[0];
            parent[exit.From] = exit.To;
            parentEdge[exit.From] = exit.Edge;
            parentSill[exit.From] = exit.Sill;
            // Orient all internal paths toward the selected outlet. The BFS
            // rank decreases internally; the spill level decreases externally.
            var oriented = new HashSet<int> { exit.From };
            queue.Enqueue(exit.From);
            while (queue.TryDequeue(out int at))
                foreach (var link in neighbors[at].OrderBy(l => l.Edge))
                    if (memberSet.Contains(link.To) && link.Sill <= level && oriented.Add(link.To))
                    {
                        parent[link.To] = at;
                        parentEdge[link.To] = link.Edge;
                        parentSill[link.To] = link.Sill;
                        queue.Enqueue(link.To);
                    }
            if (oriented.Count != members.Count)
                throw new InvalidOperationException("Incomplete basin outlet tree.");
            var tiles = members.SelectMany(i => topology.Vertices[i].IncidentCellIds).Distinct()
                .Where(c => landWater.GetKind(C(c)) == StrategicLandWaterKind.Land &&
                    checked(2L * elevation.GetRawValue(C(c))) < level &&
                    topology.Cells[C(c)].IncidentVertexIds.All(v => memberSet.Contains(V(v))))
                .OrderBy(c => c.Value).ToArray();
            basins.Add(new(topology.Vertices[start].Id, level,
                Array.AsReadOnly(members.OrderBy(i => i).Select(i => topology.Vertices[i].Id).ToArray()),
                Array.AsReadOnly(tiles), topology.Edges[exit.Edge].Id,
                topology.Vertices[exit.From].Id, topology.Vertices[exit.To].Id));
        }
        // Recompute runoff exactly once on the revised graph. No repeated
        // filling or circulation; fail closed if a cycle somehow exists.
        var indegree = new int[n];
        var accumulated = new long[n];
        foreach (var (i, vertex) in by)
        {
            accumulated[i] = vertex.LocalRunoffRaw;
            if (parent[i] >= 0) indegree[parent[i]]++;
        }
        var leaves = new PriorityQueue<int, int>();
        foreach (int i in by.Keys)
            if (indegree[i] == 0) leaves.Enqueue(i, i);
        var flows = new List<FoundationSpillEdgeReading>();
        int processed = 0;
        long coastal = 0L;
        while (leaves.TryDequeue(out int i, out _))
        {
            processed++;
            int to = parent[i];
            if (to < 0)
            {
                if (by[i].Downstream is not null)
                    throw new InvalidOperationException("Unexpected inland terminal.");
                coastal = checked(coastal + accumulated[i]);
                continue;
            }
            accumulated[to] = checked(accumulated[to] + accumulated[i]);
            flows.Add(new(new FoundationBoundaryHydrologyEdge(topology.Edges[parentEdge[i]].Id,
                topology.Vertices[i].Id, topology.Vertices[to].Id, accumulated[i]), parentSill[i]));
            if (--indegree[to] == 0) leaves.Enqueue(to, to);
        }
        if (processed != by.Count || coastal != spill.Vertices.Sum(v => v.LocalRunoffRaw))
            throw new InvalidOperationException("Basin drainage cycle or runoff imbalance.");
        return (basins.ToArray(), flows.OrderBy(e => e.Flow.Edge.Value).ToArray(), coastal,
            new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicVertexId, long>(
                spill.Vertices.ToDictionary(v => v.Vertex, v => v.SpillLevelSumRaw)));
    }
}
