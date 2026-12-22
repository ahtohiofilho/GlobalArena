using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Separate identities from the congestion ledger: open ocean has memory,
// but no finite congestion resource. No canonical state or price activation.
internal enum FoundationUseConsolidationKind : byte
{
    GroundCrossing = 1, MaritimeAccess = 2, RiverBankAccess = 3,
    RiverHalfReach = 4, OpenSeaEdge = 5, MouthSeaHalf = 6
}

internal readonly record struct FoundationUseConsolidationKey(
    FoundationUseConsolidationKind Kind, ulong Primary, ulong Secondary = 0);

internal static class FoundationUniversalUseConsolidationPreview
{
    private const uint Scale = FoundationGroundUseConsolidationPreview.ShareScale;

    internal static uint PenaltyMicro(FoundationUseConsolidationKind kind, uint groundPenaltyMicro)
    {
        uint relative = kind switch
        {
            FoundationUseConsolidationKind.GroundCrossing or
            FoundationUseConsolidationKind.MaritimeAccess or
            FoundationUseConsolidationKind.RiverBankAccess => Scale,
            FoundationUseConsolidationKind.RiverHalfReach => 400_000U,
            FoundationUseConsolidationKind.OpenSeaEdge or FoundationUseConsolidationKind.MouthSeaHalf => 100_000U,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        return checked((uint)(((ulong)groundPenaltyMicro * relative + Scale / 2) / Scale));
    }

    internal static ulong Quote(FoundationUseConsolidationKind kind, ulong baseFreeCost,
        uint groundPenaltyMicro, uint residualShareMicro) =>
        FoundationGroundUseConsolidationPreview.Quote(baseFreeCost,
            PenaltyMicro(kind,groundPenaltyMicro),residualShareMicro);

    internal static FoundationUseConsolidationKey Finite(FoundationLogisticsResourceKey key) =>
        new(key.Kind switch
        {
            FoundationLogisticsResourceKind.GroundCrossing => FoundationUseConsolidationKind.GroundCrossing,
            FoundationLogisticsResourceKind.MaritimeAccess => FoundationUseConsolidationKind.MaritimeAccess,
            FoundationLogisticsResourceKind.RiverBankAccess => FoundationUseConsolidationKind.RiverBankAccess,
            FoundationLogisticsResourceKind.RiverHalfReach => FoundationUseConsolidationKind.RiverHalfReach,
            FoundationLogisticsResourceKind.OpenWaterBorder => FoundationUseConsolidationKind.OpenSeaEdge,
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        },key.Primary,key.Secondary);

    internal static bool OpenSea(FoundationMixedLocation a, FoundationMixedLocation b) =>
        a.Kind == FoundationMixedLocationKind.SeaTile && b.Kind == FoundationMixedLocationKind.SeaTile;

    internal static FoundationUseConsolidationKey Sea(FoundationMixedLocation a, FoundationMixedLocation b) =>
        new(FoundationUseConsolidationKind.OpenSeaEdge,Math.Min(a.Ordinal,b.Ordinal),Math.Max(a.Ordinal,b.Ordinal));

    // A mouth has one river half and one ocean half. Its ocean key is
    // typed and orientation independent (river edge, sea tile).
    internal static bool Mouth(FoundationMixedLocation a, FoundationMixedLocation b) =>
        (a.Kind == FoundationMixedLocationKind.RiverEdge && b.Kind == FoundationMixedLocationKind.SeaTile) ||
        (b.Kind == FoundationMixedLocationKind.RiverEdge && a.Kind == FoundationMixedLocationKind.SeaTile);

    internal static FoundationUseConsolidationKey MouthSea(FoundationMixedLocation a, FoundationMixedLocation b)
    {
        if (!Mouth(a,b)) throw new ArgumentException("Expected river-sea mouth.");
        return new(FoundationUseConsolidationKind.MouthSeaHalf,
            a.Kind == FoundationMixedLocationKind.RiverEdge ? a.Ordinal : b.Ordinal,
            a.Kind == FoundationMixedLocationKind.SeaTile ? a.Ordinal : b.Ordinal);
    }

    // Keep finite congestion on firm-ice ground crossings, but exclude
    // natural familiarity there (same surface rule as settled ground memory).
    private static HashSet<FoundationLogisticsResourceKey> IceCrossings(FoundationSpillMixedFreightPreview graph) =>
        graph.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Ground && l.TouchesFirmSeaIce)
            .Select(l => new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,
                l.GroundEdge!.Value.Value)).ToHashSet();

    // Finite references are natural (not capital-expanded capacity).
    // Ocean learning cargo is explicitly supplied, never an ocean capacity.
    internal static IReadOnlyDictionary<FoundationUseConsolidationKey,ulong> References(
        FoundationSpillMixedFreightPreview graph, IEnumerable<FoundationLogisticsResourceProfile> finite,
        ulong seaLearningCargoMicro)
    {
        ValidateReference(seaLearningCargoMicro);
        var ice = IceCrossings(graph);
        var result = finite.Where(p => !ice.Contains(p.Resource))
            .ToDictionary(p => Finite(p.Resource),p => p.NaturalReferenceCargoMicro);
        foreach (var link in graph.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic))
        {
            if (OpenSea(link.A,link.B)) result.Add(Sea(link.A,link.B),seaLearningCargoMicro);
            else if (Mouth(link.A,link.B)) result.Add(MouthSea(link.A,link.B),seaLearningCargoMicro);
        }
        foreach (ulong reference in result.Values) ValidateReference(reference);
        return result;
    }

    // Reuse the existing validated river/ground/port decomposition.
    // Every traversal is validated before adding ocean-only memory cargo.
    // A river-sea link contributes one finite river half and one separate
    // non-capacity-limited sea half. Both see the same traversed cargo.
    internal static IReadOnlyDictionary<FoundationUseConsolidationKey,ulong> Project(
        FoundationSpillMixedFreightPreview graph, IEnumerable<FoundationMixedDirectedCargoLoad> directedLoads)
    {
        var rows = directedLoads.ToArray();
        var ice = IceCrossings(graph);
        var result = FoundationLogisticsResourceLoadPreview.ProjectProceduralResearch(graph,rows)
            .Where(l => !ice.Contains(l.Resource)).ToDictionary(l => Finite(l.Resource),l => l.CargoMicro);
        foreach (var row in rows.Where(r => r.Kind == FoundationMixedFreightLinkKind.Aquatic &&
            (OpenSea(r.From,r.To) || Mouth(r.From,r.To))))
        {
            var key = OpenSea(row.From,row.To) ? Sea(row.From,row.To) : MouthSea(row.From,row.To);
            result[key] = checked(result.GetValueOrDefault(key)+row.CargoMicro);
        }
        return result;
    }

    // Missing prior rows mean fully unfamiliar; process prior and actual
    // used keys only. Idle recovery removes fully recovered rows.
    // Same temporal law and 2x recovery denominator as ground.
    internal static IReadOnlyDictionary<FoundationUseConsolidationKey,uint> Next(
        IReadOnlyDictionary<FoundationUseConsolidationKey,ulong> references,
        IReadOnlyDictionary<FoundationUseConsolidationKey,ulong> observed,
        IReadOnlyDictionary<FoundationUseConsolidationKey,uint> prior,
        uint relaxationDenominator)
    {
        if (relaxationDenominator == 0 || relaxationDenominator > uint.MaxValue / 2)
            throw new ArgumentOutOfRangeException(nameof(relaxationDenominator));
        var result = new Dictionary<FoundationUseConsolidationKey,uint>();
        foreach (var key in prior.Keys.Union(observed.Keys).OrderBy(k => k.Kind).ThenBy(k => k.Primary).ThenBy(k => k.Secondary))
        {
            if (!references.TryGetValue(key,out ulong reference))
                throw new ArgumentException("Unknown consolidation resource.");
            ValidateReference(reference);
            uint residual = FoundationGroundUseConsolidationPreview.NextResidualShare(
                prior.GetValueOrDefault(key,Scale),observed.GetValueOrDefault(key),reference,relaxationDenominator);
            if (residual != Scale) result.Add(key,residual);
        }
        return result;
    }

    private static void ValidateReference(ulong reference)
    {
        if (reference == 0 || reference == ulong.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(reference),"Learning reference must be finite and positive.");
    }
}
