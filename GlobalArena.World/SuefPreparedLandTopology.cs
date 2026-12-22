namespace GlobalArena.World;

public readonly record struct SuefPreparedLandCrossing(
    PhysicalTacticalEdgeId Edge, PhysicalTacticalTileId A, PhysicalTacticalTileId B);

/// <summary>Immutable physical preparation, independent of regional
/// aggregation, capital, seller and exploration. Experimental only.
/// Store the complete incidence once; capture only the revealed subset.</summary>
public sealed class SuefPreparedLandTopology
{
    private sealed record SuefPreparedLandCrossingEntry(SuefPreparedLandCrossing Value, StrategicCellId[] Required);
    private readonly object _surface;
    private readonly SuefPhysicalGeographyIdentity? _nativeIdentity;
    private readonly StrategicTopology _topology;
    private readonly SuefPreparedLandCrossingEntry?[] _edges;
    private readonly bool[] _land;
    public SuefPhysicalGeographyIdentity Identity => _nativeIdentity??
        throw new InvalidOperationException("Use the explicit recomposed geography binding, not native identity.");
    public SuefRecomposedGeographyBinding? RecomposedBinding {get;}
    public GoldbergParameters PhysicalParameters=>_topology.Parameters;
    public int EdgeCount => _edges.Length;
    public int TileCount => _land.Length;

    public SuefPreparedLandTopology(SuefRetentionIntegratedCandidate surface)
        :this(surface??throw new ArgumentNullException(nameof(surface)),surface.Source.World.PhysicalTopology,
            surface.SurfaceAt,SuefPhysicalGeographySignature.Compute(surface),null) { }

    public static SuefPreparedLandTopology FromPreparedFault(SuefPreparedFaultWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return new(world,world.Topology,world.SurfaceAt,null,SuefRecomposedGeographyBinding.FromPrepared(world));
    }

    private SuefPreparedLandTopology(object source,StrategicTopology topology,
        Func<StrategicCellId,FoundationFineSurfaceKind> surfaceAt,
        SuefPhysicalGeographyIdentity? nativeIdentity,SuefRecomposedGeographyBinding? recomposedBinding)
    {
        _surface=source;_topology=topology;_nativeIdentity=nativeIdentity;RecomposedBinding=recomposedBinding;
        _land = _topology.Cells.Select(c => surfaceAt(c.Id) == FoundationFineSurfaceKind.Land).ToArray();
        _edges = new SuefPreparedLandCrossingEntry?[_topology.Edges.Count];
        foreach (var edge in _topology.Edges)
        {
            var a = edge.IncidentCellIds[0];
            var b = edge.IncidentCellIds[1];
            if (!_land[checked((int)a.Value - 1)] || !_land[checked((int)b.Value - 1)]) continue;
            var required = edge.IncidentCellIds.Concat(edge.IncidentVertexIds.SelectMany(v =>
                _topology.Vertices[checked((int)v.Value - 1)].IncidentCellIds))
                .Distinct().OrderBy(c => c.Value).ToArray();
            _edges[checked((int)edge.Id.Value - 1)] = new(
                new(new(_topology.Parameters, edge.Id), new(_topology.Parameters, a), new(_topology.Parameters, b)), required);
        }
    }

    public bool ContainsTerrestrialCrossing(PhysicalTacticalEdgeId edge) =>
        edge.FineGoldbergParameters == _topology.Parameters &&
        edge.FineStrategicEdgeId.Value > 0 &&
        edge.FineStrategicEdgeId.Value <= (ulong)_edges.Length &&
        _edges[checked((int)edge.FineStrategicEdgeId.Value - 1)] is not null;

    /// <summary>Copy knowledge into a frozen read model. The exact surface
    /// object is required, not merely an equal seed or resolution. No
    /// discovery is performed. Matches the scout's existing edge predicate.</summary>
    public (IReadOnlyList<PhysicalTacticalTileId> Land, IReadOnlyList<SuefPreparedLandCrossing> Crossings)
        Capture(SuefMovementExplorationCandidate scout)
    {
        return CaptureTerritory(SuefRevealedTerritorySnapshot.FromScout(scout));
    }

    public (IReadOnlyList<PhysicalTacticalTileId> Land, IReadOnlyList<SuefPreparedLandCrossing> Crossings)
        CaptureTerritory(SuefRevealedTerritorySnapshot territory)
    {
        ArgumentNullException.ThrowIfNull(territory);
        if (!ReferenceEquals(territory.SurfaceSource, _surface))
            throw new ArgumentException("Territory belongs to another physical surface.", nameof(territory));
        var known = territory.KnownTiles.Select(t => t.FineStrategicCellId).ToHashSet();
        var land = known.Where(c => _land[checked((int)c.Value - 1)])
            .OrderBy(c => c.Value).Select(c => new PhysicalTacticalTileId(_topology.Parameters, c)).ToArray();
        var candidates = land.SelectMany(t => _topology.Cells[checked((int)t.FineStrategicCellId.Value - 1)].IncidentEdgeIds)
            .Distinct().OrderBy(e => e.Value);
        var crossings = new List<SuefPreparedLandCrossing>();
        foreach (var id in candidates)
            if (_edges[checked((int)id.Value - 1)] is { } edge && edge.Required.All(known.Contains))
                crossings.Add(edge.Value);
        return (Array.AsReadOnly(land), Array.AsReadOnly(crossings.ToArray()));
    }
}
