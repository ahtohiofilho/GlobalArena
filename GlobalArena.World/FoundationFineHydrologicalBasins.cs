namespace GlobalArena.World;

/// <summary>A catchment is identified by its terminal fine tile, not by
/// enumeration order. Flow is the dimensionless runoff proxy of R243A.</summary>
public readonly record struct FoundationFineHydrologicalBasin(
    PhysicalTacticalTileId Terminal, StrategicHydrologyNodeKind TerminalKind,
    int LandTileCount, long TotalRunoffRaw);

/// <summary>Detached partition of geological land into terminal catchments.
/// Marine tiles are not members; a marine terminal identifies a catchment
/// only if at least one land tile drains to it. Inland sinks are not lakes.</summary>
public sealed class FoundationFineHydrologicalBasins
{
    private readonly int[] _terminalByNode;
    private readonly IReadOnlyDictionary<int, FoundationFineHydrologicalBasin> _byTerminal;
    public FoundationFineFirstWorldgenIdentity SourceIdentity { get; }
    public IReadOnlyList<FoundationFineHydrologicalBasin> Basins { get; }

    private FoundationFineHydrologicalBasins(FoundationFineFirstWorldgenIdentity sourceIdentity,
        int[] terminalByNode, Dictionary<int, FoundationFineHydrologicalBasin> byTerminal)
    {
        SourceIdentity = sourceIdentity;
        _terminalByNode = terminalByNode;
        _byTerminal = new System.Collections.ObjectModel.ReadOnlyDictionary<int, FoundationFineHydrologicalBasin>(byTerminal);
        Basins = Array.AsReadOnly(byTerminal.OrderBy(p => p.Key).Select(p => p.Value).ToArray());
    }

    public static FoundationFineHydrologicalBasins Generate(FoundationFineHydrology hydrology)
    {
        ArgumentNullException.ThrowIfNull(hydrology);
        var fields = hydrology.Fields;
        var identity = hydrology.SourceIdentity;
        int n = fields.Count;
        var terminal = Enumerable.Repeat(-1, n).ToArray();
        var counts = new int[n];
        var runoff = new long[n];
        // Resolve downstream paths iteratively, memoizing their terminal.
        // Strict descent is already certified by the underlying generator.
        var path = new List<int>();
        for (int i = 0; i < n; i++)
        {
            if (terminal[i] >= 0) continue;
            path.Clear();
            int current = i;
            while (terminal[current] < 0)
            {
                path.Add(current);
                int? next = fields.GetDownstreamNodeIndex(current);
                if (!next.HasValue)
                {
                    terminal[current] = current;
                    break;
                }
                if (fields.Elevation.GetRawValue(next.Value) >= fields.Elevation.GetRawValue(current))
                    throw new InvalidOperationException("Non-descending analytical drainage.");
                current = next.Value;
            }
            int destination = terminal[current];
            foreach (int node in path) terminal[node] = destination;
        }
        for (int i = 0; i < n; i++)
        {
            if (fields.LandWater.GetKind(i) != StrategicLandWaterKind.Land) continue;
            int t = terminal[i];
            counts[t] = checked(counts[t] + 1);
            runoff[t] = checked(runoff[t] + fields.WaterAvailability.GetRawValue(i));
        }
        var basins = new Dictionary<int, FoundationFineHydrologicalBasin>();
        for (int t = 0; t < n; t++)
        {
            if (counts[t] == 0) continue;
            var kind = fields.GetNodeKind(t);
            if (kind == StrategicHydrologyNodeKind.Downstream ||
                fields.FlowAccumulation.GetRawValue(t) != runoff[t])
                throw new InvalidOperationException("Inconsistent terminal catchment.");
            basins.Add(t, new FoundationFineHydrologicalBasin(
                new PhysicalTacticalTileId(identity.FineParameters, fields.SurfaceGraph.GetCellId(t)),
                kind, counts[t], runoff[t]));
        }
        // Marine destinations remain basin IDs, but are not land members.
        for (int i = 0; i < n; i++)
            if (fields.LandWater.GetKind(i) != StrategicLandWaterKind.Land) terminal[i] = -1;
        return new FoundationFineHydrologicalBasins(identity, terminal, basins);
    }

    public FoundationFineHydrologicalBasin? Read(PhysicalTacticalTileId landNode)
    {
        if (!landNode.IsValid || landNode.FineGoldbergParameters != SourceIdentity.FineParameters ||
            landNode.FineStrategicCellId.Value > (ulong)_terminalByNode.Length)
            throw new ArgumentOutOfRangeException(nameof(landNode));
        int terminal = _terminalByNode[checked((int)landNode.FineStrategicCellId.Value - 1)];
        return terminal < 0 ? null : _byTerminal[terminal];
    }
}
