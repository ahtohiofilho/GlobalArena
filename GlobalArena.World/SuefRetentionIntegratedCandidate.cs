using System.Globalization;
using System.Xml.Linq;

namespace GlobalArena.World;

public enum SuefRetentionEdgeRole : byte
{
    TerrestrialRiver, LakeInlet, LakeOutlet, LakeToLakeContact, Shore, Submerged
}

public readonly record struct SuefIntegratedRiverReading(
    FoundationBoundaryHydrologyEdge Residual, SuefRetentionEdgeRole Role)
{
    public bool IsRiver => Role is not (SuefRetentionEdgeRole.Shore or SuefRetentionEdgeRole.Submerged);
}

/// <summary>Detached LAB-03I review package. Discrete surface proposal and
/// visible river mask share one footprint; the original drainage remains the
/// internal runoff ledger. Contact roles are geometric, not hydraulic claims.</summary>
public sealed class SuefRetentionIntegratedCandidate
{
    public SuefEdgeDrainageCandidate Source { get; }
    public SuefRetentionProjectionProfile GeometryProfile { get; }
    public SuefRetentionTopologyAudit Geometry { get; }
    public SuefLakeLossCandidate Loss { get; }
    public IReadOnlyList<SuefIntegratedRiverReading> Edges { get; }
    public IReadOnlyDictionary<StrategicCellId, SuefTerrainKind> ChangedTerrain { get; }
    public long UnmetLossRaw => Loss.TotalRequestedLossRaw - Loss.Flow.TotalAppliedLossRaw;

    private SuefRetentionIntegratedCandidate(SuefEdgeDrainageCandidate source,
        SuefRetentionProjectionProfile profile, SuefRetentionTopologyAudit geometry,
        SuefLakeLossCandidate loss)
    {
        Source = source;
        GeometryProfile = profile;
        Geometry = geometry;
        Loss = loss;
        var changed = geometry.Geometry.Where(g => g.RefinedTerrain != g.Previous.OriginalTerrain)
            .ToDictionary(g => g.Previous.Tile.FineStrategicCellId, g => g.RefinedTerrain);
        ChangedTerrain = new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicCellId, SuefTerrainKind>(changed);
        var residual = loss.Flow.Edges.ToDictionary(e => e.Edge);
        Edges = Array.AsReadOnly(geometry.Edges.Select(e => new SuefIntegratedRiverReading(
            residual[e.Edge], Classify(e))).ToArray());
    }

    public static SuefRetentionIntegratedCandidate Generate(SuefEdgeDrainageCandidate source,
        SuefRetentionProjectionProfile profile, long lossCoefficientRaw)
    {
        ArgumentNullException.ThrowIfNull(source);
        var geometry = SuefRetentionTopologyAudit.Generate(source, profile);
        var loss = SuefLakeLossCandidate.Generate(source, profile, new[] { lossCoefficientRaw }).Single();
        return new(source, profile, geometry, loss);
    }

    public static SuefRetentionEdgeRole Classify(SuefRetentionEdgeReading edge) =>
        edge.NewWaterBanks switch
        {
            2 => SuefRetentionEdgeRole.Submerged,
            1 => SuefRetentionEdgeRole.Shore,
            0 when edge.FromTouchesNewWater && edge.ToTouchesNewWater => SuefRetentionEdgeRole.LakeToLakeContact,
            0 when edge.FromTouchesNewWater => SuefRetentionEdgeRole.LakeOutlet,
            0 when edge.ToTouchesNewWater => SuefRetentionEdgeRole.LakeInlet,
            0 => SuefRetentionEdgeRole.TerrestrialRiver,
            _ => throw new ArgumentOutOfRangeException(nameof(edge))
        };

    public IReadOnlyList<SuefIntegratedRiverReading> MaterializedRivers(long cutoffRaw)
    {
        if (cutoffRaw <= 0) throw new ArgumentOutOfRangeException(nameof(cutoffRaw));
        return Array.AsReadOnly(Edges.Where(e => e.IsRiver && e.Residual.FlowRaw >= cutoffRaw).ToArray());
    }

    // The raw source is a sum of per-tile contributions, not an invariant
    // physical discharge. Compare an equal-cutoff control with a tile-count
    // normalized cutoff; this is not exact spherical area normalization.
    public static long ScaleCutoff(long referenceCutoff, int referenceTiles, int targetTiles)
    {
        if (referenceCutoff <= 0 || referenceTiles <= 0 || targetTiles <= 0)
            throw new ArgumentOutOfRangeException(nameof(referenceCutoff));
        return Math.Max(1L, checked((long)(((Int128)referenceCutoff * targetTiles + referenceTiles / 2) / referenceTiles)));
    }

    public string Render(StrategicCellId focus, int radius, long cutoffRaw)
    {
        var selected = MaterializedRivers(cutoffRaw).ToDictionary(e => e.Residual.Edge.Value);
        var document = XDocument.Parse(SuefTerrainPreview.Render(Source.World, focus, radius, Source, cutoffRaw));
        var root = document.Root!;
        XNamespace ns = root.Name.Namespace;
        var changes = ChangedTerrain.ToDictionary(p => p.Key.Value, p => p.Value);
        foreach (var polygon in root.Elements(ns + "polygon"))
        {
            ulong id = (ulong)polygon.Attribute("data-tile-id")!;
            if (!changes.TryGetValue(id, out var terrain)) continue;
            polygon.SetAttributeValue("data-original-terrain", (string?)polygon.Attribute("data-terrain"));
            polygon.SetAttributeValue("data-terrain", terrain.ToString());
            polygon.SetAttributeValue("data-surface", SuefTerrainClassifier.Surface(terrain).ToString());
            polygon.SetAttributeValue("fill", terrain switch
            {
                SuefTerrainKind.OpenWater => "#487ca7",
                SuefTerrainKind.FrozenWater => "#badfeb",
                SuefTerrainKind.Wetland => "#638d82",
                _ => throw new InvalidOperationException("Unexpected retention terrain.")
            });
        }
        foreach (var line in root.Elements(ns + "line").ToArray())
        {
            ulong id = (ulong)line.Attribute("data-river-edge")!;
            if (!selected.TryGetValue(id, out var edge)) { line.Remove(); continue; }
            line.SetAttributeValue("data-flow", edge.Residual.FlowRaw.ToString(CultureInfo.InvariantCulture));
            line.SetAttributeValue("data-river-role", edge.Role.ToString());
        }
        var heading = root.Elements(ns + "text").Single(t => (string?)t.Attribute("y") == "52");
        heading.Value = FormattableString.Invariant($"LAB-03I | residual rivers | cutoff {cutoffRaw} | visible {root.Elements(ns + "line").Count()}");
        return document.ToString(SaveOptions.DisableFormatting);
    }
}
