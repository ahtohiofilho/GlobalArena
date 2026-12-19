using System.Globalization;
using System.Xml.Linq;

namespace GlobalArena.World;

public enum SuefRetentionEdgeRole : byte
{
    TerrestrialRiver, LakeInlet, LakeOutlet, LakeToLakeContact, Shore, Submerged
}

public readonly record struct SuefOverflowLakeReading(StrategicVertexId Basin,long LevelSumRaw,
    StrategicEdgeId OutletEdge,StrategicVertexId OutletFrom,StrategicVertexId OutletTo,long OutletFlowRaw);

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
    public bool OverflowAtSpill {get;}
    public SuefLakeEquilibrium? Equilibrium {get;}
    public IReadOnlyList<long>? EffectiveSoilMoisture {get;}
    public long EffectiveMoistureAt(StrategicCellId id)
    {
        int i=checked((int)id.Value-1);
        return EffectiveSoilMoisture?[i]??Source.World.Tiles[i].MoistureRaw;
    }
    public IReadOnlyList<SuefOverflowLakeReading> OverflowLakes {get;}
    public IReadOnlyList<SuefIntegratedRiverReading> Edges { get; }
    // Null preserves the historical positive-flow economic domain and
    // caller-specific movement/cartography masks. Explicit preview policy
    // binds one immutable gameplay set without changing raw hydrology.
    public long? GameplayRiverCutoffRaw {get;}
    public long? GameplayMouthCutoffRaw {get;}
    public long? GameplayTributaryCutoffRaw {get;}
    public bool UsesLakeMouthAttribution {get;}
    public bool UsesLakeReceivingMouths {get;}
    public SuefLakeOceanConnectionResult? LakeOceanConnection {get;}
    public SuefLakeCourseBoundaries? LakeCourseBoundaries {get;}
    public IReadOnlyDictionary<StrategicEdgeId,SuefRiverReceivingMouth> ReceivingMouths {get;}
    public IReadOnlyDictionary<StrategicEdgeId,SuefLakeMouthConnection> LakeMouthConnections {get;}
    public IReadOnlyDictionary<StrategicEdgeId,long> BranchMouthDischargeByEdge {get;}
    public IReadOnlyDictionary<StrategicEdgeId,long> TerminalDischargeByEdge {get;}
    public IReadOnlyList<SuefIntegratedRiverReading> GameplayRivers {get;}
    private readonly HashSet<StrategicEdgeId> _gameplayRiverIds;
    public bool HasGameplayRiver(StrategicEdgeId edge)=>_gameplayRiverIds.Contains(edge);
    public long ResolveRiverCutoff(long requested)=>requested<=0?throw new ArgumentOutOfRangeException(nameof(requested)):GameplayRiverCutoffRaw??requested;
    // Bound gameplay consumers must not bypass the mouth filter by
    // recomputing a purely local flow mask. Detached audits may still do so.
    public IReadOnlyList<SuefIntegratedRiverReading> RiversForGameplay(long requested)
    {
        long cutoff=ResolveRiverCutoff(requested);
        return GameplayRiverCutoffRaw.HasValue?GameplayRivers:MaterializedRivers(cutoff);
    }
    public IReadOnlyDictionary<StrategicCellId, SuefTerrainKind> ChangedTerrain { get; }
    public long UnmetLossRaw => Loss.TotalRequestedLossRaw - Loss.Flow.TotalAppliedLossRaw;

    private SuefRetentionIntegratedCandidate(SuefEdgeDrainageCandidate source,
        SuefRetentionProjectionProfile profile, SuefRetentionTopologyAudit geometry,
        SuefLakeLossCandidate loss,bool overflowAtSpill,long? gameplayRiverCutoffRaw,long? gameplayMouthCutoffRaw,long? gameplayTributaryCutoffRaw,bool lakeMouthAttribution,bool lakeReceivingMouths,bool lakeOceanConnectedCutoff,SuefLakeEquilibrium? equilibrium,bool effectiveSoilMoisture)
    {
        Source = source;
        GeometryProfile = profile;
        Geometry = geometry;
        Loss = loss;
        OverflowAtSpill=overflowAtSpill;
        Equilibrium=equilibrium;
        GameplayRiverCutoffRaw=gameplayRiverCutoffRaw;
        GameplayMouthCutoffRaw=gameplayMouthCutoffRaw;
        GameplayTributaryCutoffRaw=gameplayTributaryCutoffRaw;
        var changed = geometry.Geometry.Where(g => g.RefinedTerrain != g.Previous.OriginalTerrain)
            .ToDictionary(g => g.Previous.Tile.FineStrategicCellId, g => g.RefinedTerrain);
        var residual = loss.Flow.Edges.ToDictionary(e => e.Edge);
        Edges = Array.AsReadOnly(geometry.Edges.Select(e => new SuefIntegratedRiverReading(
            residual[e.Edge], Classify(e))).ToArray());
        EffectiveSoilMoisture=effectiveSoilMoisture?SuefEffectiveSoilMoisture.Generate(source,geometry,Edges):null;
        if(EffectiveSoilMoisture is { } moisture)
        {
            // Preserve original climate thresholds; do not repartition the
            // planet into new quartiles or change physical water categories.
            var thresholds=ExperimentalPlanetMoistureQuartiles.Calculate(source.World.Tiles.Select(t=>t.MoistureRaw).ToArray());
            foreach(var t in source.World.Tiles)
            {
                var id=t.Id.FineStrategicCellId;
                if(changed.ContainsKey(id)||t.SurfaceCandidate!=FoundationFineSurfaceKind.Land)continue;
                var revised=SuefTerrainClassifier.Classify(Math.Max(1L,t.ElevationRaw-source.World.SeaLevelRaw),t.ReliefRaw,t.TemperatureRaw,
                    ExperimentalPlanetMoistureQuartiles.Classify(moisture[checked((int)id.Value-1)],thresholds));
                if(revised!=t.TerrainCandidate)changed.Add(id,revised);
            }
        }
        ChangedTerrain = new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicCellId, SuefTerrainKind>(changed);
        TerminalDischargeByEdge=gameplayMouthCutoffRaw.HasValue?
            SuefRiverMouthDischarge.Compute(loss.Flow):
            new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicEdgeId,long>(new Dictionary<StrategicEdgeId,long>());
        UsesLakeMouthAttribution=lakeMouthAttribution;
        LakeMouthConnections=lakeMouthAttribution?
            SuefLakeMouthAttribution.Compute(source.World.PhysicalTopology,geometry,Edges):
            new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicEdgeId,SuefLakeMouthConnection>(new Dictionary<StrategicEdgeId,SuefLakeMouthConnection>());
        UsesLakeReceivingMouths=lakeReceivingMouths;
        LakeCourseBoundaries=lakeReceivingMouths?
            SuefLakeCourseBoundaryPolicy.Compute(source.World.PhysicalTopology,geometry,Edges,gameplayRiverCutoffRaw!.Value):null;
        ReceivingMouths=LakeCourseBoundaries is { } boundaries?
            SuefRiverMouthDischarge.ComputeReceivingMouths(loss.Flow.Edges,loss.Flow.Vertices.Where(v=>v.IsCoastalTerminal).Select(v=>v.Vertex),boundaries.Inlets):
            new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicEdgeId,SuefRiverReceivingMouth>(new Dictionary<StrategicEdgeId,SuefRiverReceivingMouth>());
        BranchMouthDischargeByEdge=lakeReceivingMouths?
            new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicEdgeId,long>(ReceivingMouths.ToDictionary(p=>p.Key,p=>p.Value.BranchFlowRaw)):
            gameplayTributaryCutoffRaw.HasValue?
            SuefRiverMouthDischarge.ComputeBranchMouths(loss.Flow.Edges,loss.Flow.Vertices.Where(v=>v.IsCoastalTerminal).Select(v=>v.Vertex),LakeMouthConnections):
            new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicEdgeId,long>(new Dictionary<StrategicEdgeId,long>());
        LakeOceanConnection=lakeOceanConnectedCutoff?
            SuefLakeOceanConnectionPolicy.Compute(source.World.PhysicalTopology,geometry,Edges,LakeCourseBoundaries!,ReceivingMouths,
                loss.Flow.Vertices.Where(v=>v.IsCoastalTerminal).Select(v=>v.Vertex),
                gameplayRiverCutoffRaw!.Value,gameplayTributaryCutoffRaw!.Value,gameplayMouthCutoffRaw!.Value):null;
        GameplayRivers=LakeOceanConnection?.Rivers??Array.AsReadOnly(Edges.Where(e=>e.IsRiver&&e.Residual.FlowRaw>=(GameplayRiverCutoffRaw??1L)&&
            (LakeCourseBoundaries is null||!LakeCourseBoundaries.SameLakeReturns.Contains(e.Residual.Edge))&&
            (!GameplayMouthCutoffRaw.HasValue||(lakeReceivingMouths?
                ReceivingMouths[e.Residual.Edge].TerminalFlowRaw>=(ReceivingMouths[e.Residual.Edge].Lake?GameplayTributaryCutoffRaw!.Value:GameplayMouthCutoffRaw.Value):
                TerminalDischargeByEdge[e.Residual.Edge]>=GameplayMouthCutoffRaw.Value))&&
            (!GameplayTributaryCutoffRaw.HasValue||BranchMouthDischargeByEdge[e.Residual.Edge]>=GameplayTributaryCutoffRaw.Value)).ToArray());
        _gameplayRiverIds=GameplayRivers.Select(e=>e.Residual.Edge).ToHashSet();
        var lakeBasins=geometry.Geometry.Where(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))
            .Select(g=>g.Previous.Basin).ToHashSet();
        var overflowing=equilibrium?.Basins.Where(r=>r.Balance.OutletRaw>0&&r.Balance.LevelSumRaw==r.SpillLevelSumRaw)
            .Select(r=>r.Basin).ToHashSet();
        OverflowLakes=Array.AsReadOnly(overflowAtSpill?source.Basins.Where(b=>lakeBasins.Contains(b.Id)&&
            (overflowing is null||overflowing.Contains(b.Id)))
            .Select(b=>new SuefOverflowLakeReading(b.Id,b.SpillLevelSumRaw,b.OutletEdge,b.OutletFrom,b.OutletTo,
                residual[b.OutletEdge].FlowRaw)).ToArray():Array.Empty<SuefOverflowLakeReading>());
        if(OverflowLakes.Any(b=>b.OutletFlowRaw<=0))throw new InvalidOperationException("Overflow lake without positive outlet supply.");
    }

    public static SuefRetentionIntegratedCandidate Generate(SuefEdgeDrainageCandidate source,
        SuefRetentionProjectionProfile profile, long lossCoefficientRaw,bool overflowAtSpill=false,long? gameplayRiverCutoffRaw=null,long? gameplayMouthCutoffRaw=null,long? gameplayTributaryCutoffRaw=null,bool lakeMouthAttribution=false,bool lakeReceivingMouths=false,bool lakeOceanConnectedCutoff=false,bool lakeEquilibrium=false,bool effectiveSoilMoisture=false)
    {
        ArgumentNullException.ThrowIfNull(source);
        if(gameplayRiverCutoffRaw is <=0)throw new ArgumentOutOfRangeException(nameof(gameplayRiverCutoffRaw));
        if(gameplayMouthCutoffRaw is <=0||(gameplayMouthCutoffRaw.HasValue&&!gameplayRiverCutoffRaw.HasValue))
            throw new ArgumentOutOfRangeException(nameof(gameplayMouthCutoffRaw));
        if(gameplayTributaryCutoffRaw is <=0||(gameplayTributaryCutoffRaw.HasValue&&!gameplayMouthCutoffRaw.HasValue))
            throw new ArgumentOutOfRangeException(nameof(gameplayTributaryCutoffRaw));
        if(gameplayRiverCutoffRaw.HasValue&&source.SharedRelief is null)throw new ArgumentException("Canonical gameplay river experiment requires continuous relief.");
        if((lakeMouthAttribution||lakeReceivingMouths)&&(!overflowAtSpill||!gameplayTributaryCutoffRaw.HasValue))
            throw new ArgumentException("Lake mouth attribution requires overflow and canonical tributary policy.");
        if(lakeOceanConnectedCutoff&&!lakeReceivingMouths)throw new ArgumentException("Ocean-connected lake threshold requires receiving-mouth policy.");
        if(lakeMouthAttribution&&lakeReceivingMouths)throw new ArgumentException("Select one lake mouth policy.");
        if(lakeEquilibrium&&(!overflowAtSpill||!lakeOceanConnectedCutoff))
            throw new ArgumentException("Equilibrium requires shared spill routing and ocean-dependent receiving mouths.");
        if(effectiveSoilMoisture&&!lakeEquilibrium)throw new ArgumentException("Effective moisture requires solved retention.");
        var equilibrium=lakeEquilibrium?SuefLakeEquilibrium.Generate(source,profile,lossCoefficientRaw):null;
        var geometry=equilibrium?.Geometry??SuefRetentionTopologyAudit.Generate(source,profile,overflowAtSpill?lossCoefficientRaw:null);
        var loss=equilibrium?.Loss??SuefLakeLossCandidate.GenerateForGeometry(source,geometry,new[]{lossCoefficientRaw},overflowAtSpill).Single();
        return new(source, profile, geometry, loss,overflowAtSpill,gameplayRiverCutoffRaw,gameplayMouthCutoffRaw,gameplayTributaryCutoffRaw,lakeMouthAttribution,lakeReceivingMouths,lakeOceanConnectedCutoff,equilibrium,effectiveSoilMoisture);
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

    // Query the proposed discrete surface in this candidate's physical world.
    // Original raw geography remains available only via Source; consumers
    // must not infer a second terrain category from elevation or relief.
    public SuefTerrainKind TerrainAt(StrategicCellId id)
    {
        if (!id.IsValid || id.Value > (ulong)Source.World.Tiles.Count)
            throw new ArgumentOutOfRangeException(nameof(id));
        return ChangedTerrain.GetValueOrDefault(id,
            Source.World.Tiles[checked((int)id.Value - 1)].TerrainCandidate);
    }

    public FoundationFineSurfaceKind SurfaceAt(StrategicCellId id) =>
        SuefTerrainClassifier.Surface(TerrainAt(id));

    public bool IsProposedLake(StrategicCellId id) =>
        SuefRetentionTopologyAudit.IsLake(TerrainAt(id)) && ChangedTerrain.ContainsKey(id);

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

    /// <summary>Review-only glyphs derive exclusively from the final discrete
    /// terrain category. They do not change the existing projection, tile
    /// boundaries, river incidence, elevation or movement rules.</summary>
    public string RenderForReview(StrategicCellId focus, int radius, long cutoffRaw)
    {
        var document = XDocument.Parse(Render(focus, radius, cutoffRaw));
        var root = document.Root!;
        XNamespace ns = root.Name.Namespace;
        var polygons = root.Elements(ns + "polygon").ToArray();
        var overlay = new XElement(ns + "g", new XAttribute("data-terrain-glyphs", "1"),
            new XAttribute("pointer-events", "none"));
        foreach (var polygon in polygons)
        {
            ulong id = (ulong)polygon.Attribute("data-tile-id")!;
            var terrain = Enum.Parse<SuefTerrainKind>((string)polygon.Attribute("data-terrain")!);
            var glyphs = SuefRetentionReviewGlyphs.For(terrain);
            if (glyphs.Count == 0) continue;
            var points = ((string)polygon.Attribute("points")!)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Split(','))
                .Select(p => (X: double.Parse(p[0], CultureInfo.InvariantCulture),
                    Y: double.Parse(p[1], CultureInfo.InvariantCulture))).ToArray();
            double cx = points.Average(p => p.X), cy = points.Average(p => p.Y);
            // Use the nearest boundary-line distance as an inradius proxy;
            // even distorted pentagons keep symbols away from river edges.
            double inset = double.PositiveInfinity;
            for (int i = 0; i < points.Length; i++)
            {
                var a = points[i]; var b = points[(i + 1) % points.Length];
                double dx = b.X - a.X, dy = b.Y - a.Y;
                inset = Math.Min(inset, Math.Abs(dx * (a.Y - cy) - dy * (a.X - cx)) /
                    Math.Sqrt(dx * dx + dy * dy));
            }
            if (!double.IsFinite(inset) || inset <= 0) continue;
            var group = new XElement(ns + "g",
                new XAttribute("data-glyph-tile", id),
                new XAttribute("data-glyph-kind", terrain),
                new XAttribute("transform", FormattableString.Invariant(
                    $"translate({cx:F4} {cy:F4}) scale({inset / 14:F5})")));
            foreach (var glyph in glyphs)
                group.Add(new XElement(ns + "path",
                    new XAttribute("d", glyph.Path),
                    new XAttribute("fill", glyph.Fill),
                    new XAttribute("stroke", glyph.Stroke),
                    new XAttribute("stroke-width", "1.1"),
                    new XAttribute("stroke-linejoin", "round"),
                    new XAttribute("stroke-linecap", "round")));
            overlay.Add(group);
        }
        // Insert after polygons and before river lines; river graphics retain
        // priority over all terrain markings.
        polygons.Last().AddAfterSelf(overlay);
        return document.ToString(SaveOptions.DisableFormatting);
    }
}
