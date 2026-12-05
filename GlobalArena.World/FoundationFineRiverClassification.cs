namespace GlobalArena.World;

public enum FoundationFineRiverKind : byte
{
    NotCanonized = 0, River = 1, NavigableCandidate = 2
}

/// <summary>Explicit exploratory thresholds in the raw runoff and elevation
/// sum scales. No default values or claim of physical discharge or slope.</summary>
public readonly record struct FoundationFineRiverThresholds(
    long RiverMinimumFlowRaw, long NavigableMinimumFlowRaw, long NavigableMaximumDropSumRaw)
{
    // R243G evidence on three G18 fixtures. Explicit experimental reference,
    // not a default or a cross-resolution physical calibration.
    public static FoundationFineRiverThresholds R243GProvisionalG18 =>
        new(500_000L, 1_000_000L, 400_000L);
}

public readonly record struct FoundationFineRiverReading(
    FoundationBoundaryHydrologyEdge Flow, long DropSumRaw, FoundationFineRiverKind Kind);

/// <summary>Read-only classification of all directed raw boundary edges.
/// A candidate is not an authorized navigable location or transport link.</summary>
public sealed class FoundationFineRiverClassification
{
    public FoundationFineFirstWorldgenIdentity SourceIdentity { get; }
    public FoundationFineRiverThresholds Thresholds { get; }
    public IReadOnlyList<FoundationFineRiverReading> Readings { get; }

    private FoundationFineRiverClassification(FoundationFineFirstWorldgenIdentity identity,
        FoundationFineRiverThresholds thresholds, FoundationFineRiverReading[] readings)
    {
        SourceIdentity = identity;
        Thresholds = thresholds;
        Readings = Array.AsReadOnly(readings);
    }

    public static FoundationFineRiverClassification Generate(FoundationFineBoundaryHydrology boundary,
        FoundationFineRiverThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        if (thresholds.RiverMinimumFlowRaw <= 0L ||
            thresholds.NavigableMinimumFlowRaw < thresholds.RiverMinimumFlowRaw ||
            thresholds.NavigableMaximumDropSumRaw <= 0L)
            throw new ArgumentOutOfRangeException(nameof(thresholds));
        var vertices = boundary.Vertices.ToDictionary(v => v.Vertex);
        var readings = boundary.Edges.Select(edge =>
        {
            long drop = checked(vertices[edge.From].ElevationSumRaw - vertices[edge.To].ElevationSumRaw);
            if (drop <= 0L || edge.FlowRaw < 0L)
                throw new InvalidOperationException("Invalid boundary drainage.");
            var kind = edge.FlowRaw < thresholds.RiverMinimumFlowRaw ? FoundationFineRiverKind.NotCanonized :
                edge.FlowRaw >= thresholds.NavigableMinimumFlowRaw &&
                drop <= thresholds.NavigableMaximumDropSumRaw ? FoundationFineRiverKind.NavigableCandidate :
                FoundationFineRiverKind.River;
            return new FoundationFineRiverReading(edge, drop, kind);
        }).ToArray();
        return new FoundationFineRiverClassification(boundary.SourceIdentity, thresholds, readings);
    }
}
