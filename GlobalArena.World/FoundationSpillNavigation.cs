namespace GlobalArena.World;

/// <summary>R243R continuous navigation suitability on the B.2 hydraulic
/// spill-level proxy, not measured depth, discharge, current or water surface.
/// One logical edge length. Flat reaches are valid. No lake or ship authorization.</summary>
public readonly record struct FoundationSpillNavigationReading(
    FoundationSpillEdgeReading Edge, long HeadDropSumRaw, double SuitabilityRaw,
    FoundationFineRiverKind Kind);

public static class FoundationSpillNavigation
{
    public const long RiverMinimumFlowRaw = 500_000L;
    public const long NavigationReferenceFlowRaw = 1_000_000L;
    // R243G used a three-cell vertex elevation sum with 400000 reference.
    // B.2 levels use two-bank sums; compare the same mean-elevation scale.
    public const double ReferenceHeadDropSumRaw = 400_000.0 * 2 / 3;

    public static double Suitability(long flowRaw, long headDropSumRaw)
    {
        if (flowRaw < 0) throw new ArgumentOutOfRangeException(nameof(flowRaw));
        if (headDropSumRaw < 0) throw new ArgumentOutOfRangeException(nameof(headDropSumRaw));
        return flowRaw / (1.0 + headDropSumRaw / ReferenceHeadDropSumRaw);
    }

    public static IReadOnlyList<FoundationSpillNavigationReading> Generate(
        FoundationFineSpillBasinDrainage drainage)
    {
        ArgumentNullException.ThrowIfNull(drainage);
        var readings = drainage.Edges.Select(edge =>
        {
            long head = checked(drainage.SpillLevelsSumRaw[edge.Flow.From] -
                drainage.SpillLevelsSumRaw[edge.Flow.To]);
            double score = Suitability(edge.Flow.FlowRaw, head);
            // Use exact cross-multiplication for the discrete boundary;
            // the continuous score is diagnostic and cannot affect replay.
            bool navigable = (Int128)edge.Flow.FlowRaw * 800_000 >=
                (Int128)NavigationReferenceFlowRaw * (800_000 + (Int128)3 * head);
            var kind = edge.Flow.FlowRaw < RiverMinimumFlowRaw
                ? FoundationFineRiverKind.NotCanonized
                : navigable ? FoundationFineRiverKind.NavigableCandidate
                    : FoundationFineRiverKind.River;
            return new FoundationSpillNavigationReading(edge, head, score, kind);
        }).ToArray();
        return Array.AsReadOnly(readings);
    }
}
