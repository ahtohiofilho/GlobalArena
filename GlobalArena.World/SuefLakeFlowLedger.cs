namespace GlobalArena.World;

public readonly record struct SuefLakeFlowReading(StrategicCellId Lake, int VertexCount,
    int Inlets, int Outlets, long IncomingRaw, long LocalRunoffRaw, long OutgoingRaw);

public readonly record struct SuefLakeExitLink(StrategicCellId FromLake, StrategicEdgeId Exit,
    StrategicCellId? NextLake);

/// <summary>LAB-03F: gross flux across proposed lake interfaces on the unchanged
/// B.2 graph. Not actual lake inflow, evaporation, storage or a new river graph.</summary>
public sealed class SuefLakeFlowLedger
{
    public IReadOnlyList<SuefLakeFlowReading> Lakes { get; }
    public IReadOnlyList<SuefLakeExitLink> ExitLinks { get; }
    public int UnresolvedContractedNodes { get; }

    private SuefLakeFlowLedger(SuefLakeFlowReading[] lakes, SuefLakeExitLink[] links, int unresolved)
    {
        Lakes = Array.AsReadOnly(lakes);
        ExitLinks = Array.AsReadOnly(links);
        UnresolvedContractedNodes = unresolved;
    }

    public static SuefLakeFlowLedger Generate(SuefEdgeDrainageCandidate drainage,
        SuefRetentionProjectionProfile profile)
    {
        ArgumentNullException.ThrowIfNull(drainage);
        var audit = SuefRetentionTopologyAudit.Generate(drainage, profile);
        var world = drainage.World;
        var topology = world.PhysicalTopology;
        int C(StrategicCellId id) => checked((int)id.Value - 1);
        int E(StrategicEdgeId id) => checked((int)id.Value - 1);
        var water = audit.Geometry.Where(g => SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))
            .Select(g => g.Previous.Tile.FineStrategicCellId).ToHashSet();
        var owner = new Dictionary<StrategicVertexId, StrategicCellId>();
        var visited = new HashSet<StrategicCellId>();
        foreach (var lake in audit.Lakes)
        {
            var queue = new Queue<StrategicCellId>();
            if (!water.Contains(lake.Id) || !visited.Add(lake.Id))
                throw new InvalidOperationException("Invalid proposed lake component.");
            queue.Enqueue(lake.Id);
            int count = 0;
            while (queue.TryDequeue(out var at))
            {
                count++;
                foreach (var v in topology.Cells[C(at)].IncidentVertexIds)
                    if (!owner.TryAdd(v, lake.Id) && owner[v] != lake.Id)
                        throw new InvalidOperationException("Ambiguous proposed lake vertex.");
                foreach (var next in topology.Cells[C(at)].AdjacentCellIds)
                    if (water.Contains(next) && visited.Add(next)) queue.Enqueue(next);
            }
            if (count != lake.TileCount)
                throw new InvalidOperationException("Inconsistent proposed lake component.");
        }
        if (visited.Count != water.Count)
            throw new InvalidOperationException("Unassigned proposed lake tiles.");

        // Independently account local runoff using the same canonical cell /
        // edge / endpoint remainder allocation as B.2's original source.
        // No use of the LAB-03D loss proxy as a flow or evaporation quantity.
        var local = new Dictionary<StrategicCellId, long>();
        foreach (var cell in topology.Cells)
        {
            var tile = world.Tiles[C(cell.Id)];
            if (tile.SurfaceCandidate != FoundationFineSurfaceKind.Land ||
                !cell.IncidentVertexIds.Any(owner.ContainsKey)) continue;
            long runoff = FoundationThermalRunoff.LiquidRaw(tile.MoistureRaw, tile.TemperatureRaw,
                FoundationThermalRunoffProfile.R243Q);
            var edges = cell.IncidentEdgeIds;
            long quotient = runoff / edges.Count, remainder = runoff % edges.Count;
            for (int j = 0; j < edges.Count; j++)
            {
                long share = quotient + (j < remainder ? 1L : 0L);
                var ends = topology.Edges[E(edges[j])].IncidentVertexIds;
                if (owner.TryGetValue(ends[0], out var a))
                    local[a] = checked(local.GetValueOrDefault(a) + share / 2 + share % 2);
                if (owner.TryGetValue(ends[1], out var b))
                    local[b] = checked(local.GetValueOrDefault(b) + share / 2);
            }
        }
        var outgoing = drainage.Edges.ToDictionary(e => e.Flow.From, e => e.Flow);
        if (owner.Keys.Any(v => !outgoing.ContainsKey(v)))
            throw new InvalidOperationException("Proposed lake touches an original terminal; ledger requires explicit terminal semantics.");
        var ins = new Dictionary<StrategicCellId, (int Count, long Flow)>();
        var outs = new Dictionary<StrategicCellId, (int Count, long Flow)>();
        var links = new List<SuefLakeExitLink>();
        foreach (var row in drainage.Edges)
        {
            var f = row.Flow;
            bool fromLake = owner.TryGetValue(f.From, out var a);
            bool toLake = owner.TryGetValue(f.To, out var b);
            if (fromLake && toLake && a == b) continue;
            if (toLake)
            {
                var prior = ins.GetValueOrDefault(b);
                ins[b] = (prior.Count + 1, checked(prior.Flow + f.FlowRaw));
            }
            if (!fromLake) continue;
            var old = outs.GetValueOrDefault(a);
            outs[a] = (old.Count + 1, checked(old.Flow + f.FlowRaw));
            var at = f.To;
            StrategicCellId? target = null;
            while (true)
            {
                if (owner.TryGetValue(at, out var nextLake)) { target = nextLake; break; }
                if (!outgoing.TryGetValue(at, out var next)) break;
                at = next.To;
            }
            links.Add(new(a, f.Edge, target));
        }
        var vertexCounts = owner.Values.GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
        var readings = audit.Lakes.Select(l =>
        {
            var input = ins.GetValueOrDefault(l.Id);
            var output = outs.GetValueOrDefault(l.Id);
            long source = local.GetValueOrDefault(l.Id);
            if (checked(input.Flow + source) != output.Flow)
                throw new InvalidOperationException("Original lake interface flux does not balance.");
            return new SuefLakeFlowReading(l.Id, vertexCounts[l.Id], input.Count, output.Count,
                input.Flow, source, output.Flow);
        }).ToArray();

        // Contracting geographically adjacent water into one node can create
        // cycles even though the original vertex graph is acyclic. Test the
        // induced lake-to-lake graph, including self reentry, without routing it.
        var indegree = audit.Lakes.ToDictionary(l => l.Id, _ => 0);
        var adjacency = links.Where(l => l.NextLake.HasValue).ToLookup(l => l.FromLake);
        foreach (var l in links)
            if (l.NextLake is { } target) indegree[target]++;
        var ready = new Queue<StrategicCellId>(indegree.Where(p => p.Value == 0).Select(p => p.Key));
        int resolved = 0;
        while (ready.TryDequeue(out var id))
        {
            resolved++;
            foreach (var l in adjacency[id])
                if (--indegree[l.NextLake!.Value] == 0) ready.Enqueue(l.NextLake.Value);
        }
        return new(readings, links.ToArray(), readings.Length - resolved);
    }
}
