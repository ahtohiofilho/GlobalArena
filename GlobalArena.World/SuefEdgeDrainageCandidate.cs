namespace GlobalArena.World;

/// <summary>
/// LAB-03A: detached B.2 drainage on the physical polygon boundaries.
/// Uses the same terrain fields and topology as the tactical board, with
/// no regional incidence, fabricated world identity or gameplay activation.
/// Discharge is a continuous runoff proxy; a cutoff is a generation-time
/// materialization choice, not a movement penalty.
/// </summary>
public sealed class SuefEdgeDrainageCandidate
{
    public SuefFineTerrainCandidate World { get; }
    public IReadOnlyList<FoundationSpillBasinComponent> Basins { get; }
    public IReadOnlyList<FoundationSpillEdgeReading> Edges { get; }
    public IReadOnlyDictionary<StrategicVertexId, long> SpillLevelsSumRaw { get; }
    public long TotalLiquidRunoffRaw { get; }
    public long CoastalRunoffRaw { get; }

    private SuefEdgeDrainageCandidate(SuefFineTerrainCandidate world,
        FoundationSpillBasinComponent[] basins, FoundationSpillEdgeReading[] edges,
        IReadOnlyDictionary<StrategicVertexId, long> levels, long total, long coastal)
    {
        World = world;
        Basins = Array.AsReadOnly(basins);
        Edges = Array.AsReadOnly(edges);
        SpillLevelsSumRaw = levels;
        TotalLiquidRunoffRaw = total;
        CoastalRunoffRaw = coastal;
    }

    public static SuefEdgeDrainageCandidate Generate(SuefFineTerrainCandidate world)
    {
        ArgumentNullException.ThrowIfNull(world);
        var graph = new StrategicSurfaceGraph(world.PhysicalTopology);
        var elevation = new StrategicScalarField(graph, world.Tiles.Select(t => t.ElevationRaw).ToArray());
        var landWater = new StrategicLandWaterMap(elevation, new StrategicSeaLevel(world.SeaLevelRaw));
        var liquid = world.Tiles.Select(t => t.SurfaceCandidate == FoundationFineSurfaceKind.Land
            ? FoundationThermalRunoff.LiquidRaw(t.MoistureRaw, t.TemperatureRaw,
                FoundationThermalRunoffProfile.R243Q)
            : 0L).ToArray();
        var raw = FoundationFineSpillBasinDrainage.GenerateRaw(elevation, landWater,
            new StrategicScalarField(graph, liquid));
        long total = liquid.Sum();
        if (raw.CoastalRunoff != total)
            throw new InvalidOperationException("Physical edge drainage lost liquid runoff.");
        return new(world, raw.Basins, raw.Edges, raw.SpillLevels, total, raw.CoastalRunoff);
    }

    // A materialized river is a physical edge ID, scoped to World.PhysicalTopology.
    // No river tile type, navigability, crossing cost or width is selected here.
    public IReadOnlyList<StrategicEdgeId> MaterializedEdges(long minimumFlowRaw)
    {
        if (minimumFlowRaw <= 0) throw new ArgumentOutOfRangeException(nameof(minimumFlowRaw));
        return Array.AsReadOnly(Edges.Where(e => e.Flow.FlowRaw >= minimumFlowRaw)
            .Select(e => e.Flow.Edge).ToArray());
    }
}
