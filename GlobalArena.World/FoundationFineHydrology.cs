namespace GlobalArena.World;

/// <summary>
/// Detached natural fine-cell drainage. The analytical cell-to-cell transfer
/// graph is NOT the polygon-boundary river geometry. No river canonization,
/// hydraulic simulation, climate alteration, or runtime state is installed.
/// </summary>
public sealed class FoundationFineHydrology
{
    public FoundationFineFirstWorldgenIdentity SourceIdentity { get; }
    public StrategicHydrologyFieldSet Fields { get; }

    private FoundationFineHydrology(FoundationFineFirstWorldgenIdentity sourceIdentity,
        StrategicHydrologyFieldSet fields)
    {
        SourceIdentity = sourceIdentity;
        Fields = fields;
    }

    public static FoundationFineHydrology Generate(WorldGenerationResult world,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography geography)
    {
        ArgumentNullException.ThrowIfNull(geography);
        var identity = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, geography);
        // Same topology contract and hydrology algorithm as the strategic
        // generator, but all physical inputs come from the fine fields.
        var graph = new StrategicSurfaceGraph(incidence.FineTopology);
        var elevation = new StrategicScalarField(graph, geography.FineElevationRaw);
        var landWater = new StrategicLandWaterMap(elevation, new StrategicSeaLevel(geography.SeaLevelRaw));
        var moisture = new StrategicScalarField(graph, geography.FineMoistureRaw);
        var fields = StrategicHydrologyFieldGenerator.Generate(elevation, landWater, moisture);
        return new FoundationFineHydrology(identity, fields);
    }
}
