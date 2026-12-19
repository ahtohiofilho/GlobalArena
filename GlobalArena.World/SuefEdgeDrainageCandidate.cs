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
    private readonly IReadOnlyList<long>? _sampledSills;
    public bool UsesSampledBoundaries=>_sampledSills is not null;
    public FoundationThermalRunoffProfile ThermalProfile {get;}
    public IReadOnlyList<long> TileLiquidRunoffRaw {get;}
    public SuefPhysicalReliefProjection? SharedRelief {get;}
    public IReadOnlyList<long> VertexLocalRunoffRaw {get;}
    public bool UsesGradientRunoff {get;}
    public bool PrefersDownhill {get;}

    // Shared input for routing AND retention connectivity, in the legacy
    // two-height units. The default remains the historical bank sum.
    public long SillSumRaw(StrategicEdgeId id)
    {
        int i=checked((int)id.Value-1);
        return _sampledSills?[i] ?? World.PhysicalTopology.Edges[i].IncidentCellIds
            .Sum(c=>World.Tiles[checked((int)c.Value-1)].ElevationRaw);
    }

    private SuefEdgeDrainageCandidate(SuefFineTerrainCandidate world,
        FoundationSpillBasinComponent[] basins, FoundationSpillEdgeReading[] edges,
        IReadOnlyDictionary<StrategicVertexId, long> levels, long total, long coastal, IReadOnlyList<long>? sampledSills,
        FoundationThermalRunoffProfile thermalProfile,long[] liquid,SuefPhysicalReliefProjection? sharedRelief,long[] localRunoff,bool gradientRunoff,bool preferDownhill)
    {
        World = world;
        Basins = Array.AsReadOnly(basins);
        Edges = Array.AsReadOnly(edges);
        SpillLevelsSumRaw = levels;
        TotalLiquidRunoffRaw = total;
        CoastalRunoffRaw = coastal;
        _sampledSills=sampledSills;
        ThermalProfile=thermalProfile;
        TileLiquidRunoffRaw=Array.AsReadOnly(liquid);
        SharedRelief=sharedRelief;
        VertexLocalRunoffRaw=Array.AsReadOnly(localRunoff);
        UsesGradientRunoff=gradientRunoff;
        PrefersDownhill=preferDownhill;
    }

    public static SuefEdgeDrainageCandidate Generate(SuefFineTerrainCandidate world)
        => GenerateCore(world,null,null,FoundationThermalRunoffProfile.R243Q);

    // Provisional 09B1 field only. Do not bind this diagnostic to a
    // historical saved recipe, or silently mix unrelated height samples.
    public static SuefEdgeDrainageCandidate GenerateFromSharedFieldForAudit(SuefFineTerrainCandidate world,
        FoundationThermalRunoffProfile thermalProfile=FoundationThermalRunoffProfile.R243Q,bool gradientRunoff=false,double microWeight=3.0,bool preferDownhill=false)
    {
        ArgumentNullException.ThrowIfNull(world);
        if(world.Volcanism is not null)throw new ArgumentException("Volcanic boundary sampling is not calibrated.",nameof(world));
        var field=SuefPhysicalReliefProjection.GenerateForAudit(world.PhysicalTopology,world.Seed,microWeight:microWeight);
        if(!field.Tiles.Select(t=>t.CenterRaw).SequenceEqual(world.Tiles.Select(t=>t.ElevationRaw)))
            throw new ArgumentException("Shared field must match all world center heights.",nameof(world));
        return GenerateWithSharedReliefForAudit(world,field,thermalProfile,gradientRunoff,preferDownhill);
    }

    internal static SuefEdgeDrainageCandidate GenerateWithSharedReliefForAudit(SuefFineTerrainCandidate world,
        SuefPhysicalReliefProjection field,FoundationThermalRunoffProfile thermalProfile,bool gradientRunoff,bool preferDownhill)
    {
        if(!field.Tiles.Select(t=>t.CenterRaw).SequenceEqual(world.Tiles.Select(t=>t.ElevationRaw)))
            throw new ArgumentException("Shared field must match the recomposed terrain.");
        // Along-edge overflow needs to clear the highest sampled point,
        // not the lowest crossing point used for cross-edge movement.
        var sills=Array.AsReadOnly(field.Boundaries.Select(e=>checked(2L*e.MaximumSampleRaw)).ToArray());
        var floors=Array.AsReadOnly(field.VertexElevationRaw.Select(h=>checked(2L*h)).ToArray());
        return GenerateCore(world,sills,floors,thermalProfile,field,gradientRunoff,preferDownhill);
    }

    private static SuefEdgeDrainageCandidate GenerateCore(SuefFineTerrainCandidate world,IReadOnlyList<long>? sills,IReadOnlyList<long>? floors,FoundationThermalRunoffProfile thermalProfile,SuefPhysicalReliefProjection? sharedRelief=null,bool gradientRunoff=false,bool preferDownhill=false)
    {
        ArgumentNullException.ThrowIfNull(world);
        var graph = new StrategicSurfaceGraph(world.PhysicalTopology);
        var elevation = new StrategicScalarField(graph, world.Tiles.Select(t => t.ElevationRaw).ToArray());
        var landWater = new StrategicLandWaterMap(elevation, new StrategicSeaLevel(world.SeaLevelRaw),
            world.UsesConnectedOcean?world.Tiles.Select(t=>t.SurfaceCandidate==FoundationFineSurfaceKind.Land).ToArray():null);
        var liquid = world.Tiles.Select(t => t.SurfaceCandidate == FoundationFineSurfaceKind.Land
            ? FoundationThermalRunoff.LiquidRaw(t.MoistureRaw, t.TemperatureRaw,
                thermalProfile)
            : 0L).ToArray();
        var localRunoff=FoundationLocalRunoffAllocation.Generate(world.PhysicalTopology,liquid,
            gradientRunoff?world.Tiles.Select(t=>t.ElevationRaw).ToArray():null,
            gradientRunoff?sharedRelief!.VertexElevationRaw:null);
        var raw = FoundationFineSpillBasinDrainage.GenerateRaw(elevation, landWater,
            new StrategicScalarField(graph, liquid),sills,floors,localRunoff,preferDownhill);
        long total = liquid.Sum();
        if (raw.CoastalRunoff != total)
            throw new InvalidOperationException("Physical edge drainage lost liquid runoff.");
        return new(world, raw.Basins, raw.Edges, raw.SpillLevels, total, raw.CoastalRunoff,sills,thermalProfile,liquid,sharedRelief,localRunoff,gradientRunoff,preferDownhill);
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
