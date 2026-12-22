namespace GlobalArena.World;

/// <summary>Immutable revealed physical knowledge, not ownership, visited
/// anchors, or operational permission. Exact surface-instance provenance.</summary>
public sealed class SuefRevealedTerritorySnapshot
{
    internal object SurfaceSource {get;}
    private readonly StrategicTopology _topology;
    internal SuefRetentionIntegratedCandidate PhysicalSurface => SurfaceSource as SuefRetentionIntegratedCandidate??
        throw new InvalidOperationException("Recomposed knowledge cannot use the native donor surface.");
    public long RiverCutoffRaw { get; }
    public IReadOnlyList<PhysicalTacticalTileId> KnownTiles { get; }

    internal SuefRevealedTerritorySnapshot(SuefRetentionIntegratedCandidate surface,
        long cutoff, IReadOnlyList<PhysicalTacticalTileId> known)
    {
        SurfaceSource=surface;
        _topology=surface.Source.World.PhysicalTopology;
        RiverCutoffRaw = cutoff;
        KnownTiles = known;
    }

    internal SuefRevealedTerritorySnapshot(object source,StrategicTopology topology,
        long cutoff,IReadOnlyList<PhysicalTacticalTileId> known)
    {
        SurfaceSource=source;_topology=topology;RiverCutoffRaw=cutoff;KnownTiles=known;
    }

    // Exact-instance provenance for local geometry queries that do not
    // need to build a whole revealed transport graph.
    public bool BelongsTo(SuefRetentionIntegratedCandidate surface)=>ReferenceEquals(SurfaceSource,surface);
    public bool BelongsToFault(SuefPreparedFaultWorld world)=>ReferenceEquals(SurfaceSource,world);

    // Detached projection only; the caller owns authoritative admission.
    public SuefRevealedTerritorySnapshot WithAdditionalKnownTiles(IEnumerable<PhysicalTacticalTileId> tiles)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        var topology=_topology;
        var extra=tiles.ToArray();
        if(extra.Any(t=>!t.IsValid || t.FineGoldbergParameters!=topology.Parameters ||
            t.FineStrategicCellId.Value>(ulong)topology.Cells.Count))
            throw new ArgumentException("Knowledge outside bound physical topology.",nameof(tiles));
        return new(SurfaceSource,_topology,RiverCutoffRaw,Array.AsReadOnly(KnownTiles.Concat(extra).Distinct()
            .OrderBy(t=>t.FineStrategicCellId.Value).ToArray()));
    }

    // Detached projection, not discovery authority.
    public static SuefRevealedTerritorySnapshot FromPreparedFault(SuefPreparedFaultWorld world,
        IEnumerable<PhysicalTacticalTileId> known)
    {
        ArgumentNullException.ThrowIfNull(world);
        long cutoff=world.Donor.Surface.GameplayRiverCutoffRaw??
            throw new InvalidOperationException("Recomposed knowledge requires its bound river policy.");
        return new SuefRevealedTerritorySnapshot(world,world.Topology,cutoff,
            Array.Empty<PhysicalTacticalTileId>()).WithAdditionalKnownTiles(known);
    }

    public static SuefRevealedTerritorySnapshot EmptyFromScout(SuefMovementExplorationCandidate scout)
    {
        ArgumentNullException.ThrowIfNull(scout);
        return new(scout.SurfaceSource,scout.PhysicalTopology,scout.RiverCutoffRaw,Array.Empty<PhysicalTacticalTileId>());
    }

    public static SuefRevealedTerritorySnapshot FromScout(SuefMovementExplorationCandidate scout)
    {
        ArgumentNullException.ThrowIfNull(scout);
        return new(scout.SurfaceSource,scout.PhysicalTopology,scout.RiverCutoffRaw,scout.KnownTiles);
    }
}

/// <summary>Detached monotonic shared exploration. One instance per caller
/// territory scope; only observations from the same physical surface and
/// movement review mask are accepted. Caller must establish scout ownership.
/// No automatic revelation, teleportation, transfer of reached anchors,
/// authoritative civilization state, or persistence.</summary>
public sealed class SuefRevealedTerritoryCandidate
{
    private readonly object _surface;
    private readonly StrategicTopology _topology;
    private readonly long _cutoff;
    private readonly HashSet<PhysicalTacticalTileId> _known = new();

    public SuefRevealedTerritoryCandidate(SuefMovementExplorationCandidate initial)
    {
        ArgumentNullException.ThrowIfNull(initial);
        _surface = initial.SurfaceSource;
        _topology=initial.PhysicalTopology;
        _cutoff = initial.RiverCutoffRaw;
        Observe(initial);
    }

    public void Observe(SuefMovementExplorationCandidate scout)
    {
        ArgumentNullException.ThrowIfNull(scout);
        if (!ReferenceEquals(scout.SurfaceSource, _surface) || scout.RiverCutoffRaw != _cutoff)
            throw new ArgumentException("Observation belongs to another physical surface or review mask.", nameof(scout));
        _known.UnionWith(scout.KnownTiles);
    }

    public SuefRevealedTerritorySnapshot Freeze() =>
        new(_surface,_topology,_cutoff,Array.AsReadOnly(_known.OrderBy(t => t.FineStrategicCellId.Value).ToArray()));
}
