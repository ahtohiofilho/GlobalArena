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
    public StrategicScalarField ClimateMoisture { get; }
    public StrategicScalarField RetainedRunoff { get; }
    public bool ThermalRunoffEnabled { get; }

    private FoundationFineHydrology(FoundationFineFirstWorldgenIdentity sourceIdentity,
        StrategicHydrologyFieldSet fields, StrategicScalarField climateMoisture,
        StrategicScalarField retainedRunoff, bool thermalRunoffEnabled)
    {
        SourceIdentity = sourceIdentity;
        Fields = fields;
        ClimateMoisture = climateMoisture;
        RetainedRunoff = retainedRunoff;
        ThermalRunoffEnabled = thermalRunoffEnabled;
    }

    public static FoundationFineHydrology Generate(WorldGenerationResult world,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography geography,
        bool thermalRunoff = false,
        FoundationThermalRunoffProfile thermalProfile = FoundationThermalRunoffProfile.R243P)
    {
        ArgumentNullException.ThrowIfNull(geography);
        var identity = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, geography);
        // Same topology contract and hydrology algorithm as the strategic
        // generator, but all physical inputs come from the fine fields.
        var graph = new StrategicSurfaceGraph(incidence.FineTopology);
        var elevation = new StrategicScalarField(graph, geography.FineElevationRaw);
        var landWater = new StrategicLandWaterMap(elevation, new StrategicSeaLevel(geography.SeaLevelRaw));
        var moisture = new StrategicScalarField(graph, geography.FineMoistureRaw);
        var liquid = geography.FineMoistureRaw.ToArray();
        var retained = new long[liquid.Length];
        if (thermalRunoff)
        {
            for (int i = 0; i < liquid.Length; i++)
            {
                if (landWater.GetKind(i) != StrategicLandWaterKind.Land) continue;
                liquid[i] = FoundationThermalRunoff.LiquidRaw(moisture.GetRawValue(i),
                    geography.FineTemperatureRaw[i], thermalProfile);
                retained[i] = moisture.GetRawValue(i) - liquid[i];
            }
        }
        // Water cells remain terminal; no local runoff is injected there.
        var availability = thermalRunoff ? new StrategicScalarField(graph, liquid) : moisture;
        var fields = StrategicHydrologyFieldGenerator.Generate(elevation, landWater, availability);
        return new FoundationFineHydrology(identity, fields, moisture,
            new StrategicScalarField(graph, retained), thermalRunoff);
    }
}
