namespace GlobalArena.World;

/// <summary>Thermal availability is an experimental navigation multiplier,
/// not an ice thickness, measured liquid fraction, or vessel authorization.
/// The underlying river flow and geometry are never modified.</summary>
public readonly record struct FoundationRiverThermalReading(
    FoundationSpillNavigationReading Hydraulic, double BankTemperatureRaw,
    double FlowProtectionRaw, int AvailabilityMicro, double EffectiveSuitabilityRaw,
    FoundationFineRiverKind Kind);

public sealed class FoundationFineRiverThermalNavigation
{
    public FoundationFineSpillBasinDrainage Drainage { get; }
    public FoundationFineFirstWorldgenIdentity SourceIdentity => Drainage.SourceIdentity;
    public IReadOnlyList<FoundationRiverThermalReading> Readings { get; }

    public const int Scale = 1_000_000;
    // Reuse R243Q's existing shift magnitude as a bounded experimental
    // protection span, not a claim about actual freeze temperature.
    public const long MaximumFlowProtectionRaw =
        FoundationThermalRunoff.CenterRaw - FoundationThermalRunoff.R243QCenterRaw;

    private FoundationFineRiverThermalNavigation(FoundationFineSpillBasinDrainage drainage,
        FoundationRiverThermalReading[] readings)
    {
        Drainage = drainage;
        Readings = Array.AsReadOnly(readings);
    }

    public static double FlowProtectionRaw(long flowRaw)
    {
        if (flowRaw < 0) throw new ArgumentOutOfRangeException(nameof(flowRaw));
        return MaximumFlowProtectionRaw *
            (flowRaw / ((double)flowRaw + FoundationSpillNavigation.NavigationReferenceFlowRaw));
    }

    public static double Availability(double bankTemperatureRaw, long flowRaw)
    {
        if (!double.IsFinite(bankTemperatureRaw) || bankTemperatureRaw < -Scale || bankTemperatureRaw > Scale)
            throw new ArgumentOutOfRangeException(nameof(bankTemperatureRaw));
        double protection = FlowProtectionRaw(flowRaw);
        double relative = (bankTemperatureRaw - FoundationThermalRunoff.R243QCenterRaw + protection) / Scale;
        return 1.0 / (1.0 + Math.Exp(-FoundationThermalRunoff.SensitivityPerNormalizedUnit * relative));
    }

    public static int AvailabilityMicro(double bankTemperatureRaw, long flowRaw) =>
        checked((int)Math.Round(Availability(bankTemperatureRaw, flowRaw) * Scale,
            MidpointRounding.AwayFromZero));

    public static FoundationFineRiverKind Classify(FoundationSpillNavigationReading hydraulic,
        int availabilityMicro)
    {
        if (availabilityMicro < 0 || availabilityMicro > Scale)
            throw new ArgumentOutOfRangeException(nameof(availabilityMicro));
        if (hydraulic.Kind != FoundationFineRiverKind.NavigableCandidate)
            return hydraulic.Kind;
        // Same R243R exact threshold after a single fixed-point availability
        // factor; no independent freezing cutoffs and no change to river mask.
        bool navigable = (Int128)hydraulic.Edge.Flow.FlowRaw * 800_000 * availabilityMicro >=
            (Int128)FoundationSpillNavigation.NavigationReferenceFlowRaw *
            (800_000 + (Int128)3 * hydraulic.HeadDropSumRaw) * Scale;
        return navigable ? FoundationFineRiverKind.NavigableCandidate : FoundationFineRiverKind.River;
    }

    public static FoundationFineRiverThermalNavigation Generate(WorldGenerationResult world,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography geography)
    {
        // Construct the approved R243Q B.2 input here: callers cannot
        // accidentally combine a legacy/raw runoff profile and signed climate.
        var hydro = FoundationFineHydrology.Generate(world, incidence, geography, thermalRunoff: true,
            thermalProfile: FoundationThermalRunoffProfile.R243Q);
        var drainage = FoundationFineSpillBasinDrainage.Generate(hydro);
        var hydraulic = FoundationSpillNavigation.Generate(drainage);
        var topology = incidence.FineTopology;
        var readings = hydraulic.Select(row =>
        {
            var flow = row.Edge.Flow;
            var edge = topology.Edges[checked((int)flow.Edge.Value - 1)];
            if (edge.IncidentCellIds.Count != 2 ||
                edge.IncidentCellIds.Any(id => geography.SurfaceAtIndex(checked((int)id.Value - 1)) != FoundationFineSurfaceKind.Land))
                throw new InvalidOperationException("River thermal response requires two signed land banks.");
            double temperature = edge.IncidentCellIds.Sum(id =>
                geography.FineTemperatureRaw[checked((int)id.Value - 1)]) / 2.0;
            int availability = AvailabilityMicro(temperature, flow.FlowRaw);
            return new FoundationRiverThermalReading(row, temperature, FlowProtectionRaw(flow.FlowRaw),
                availability, row.SuitabilityRaw * (availability / (double)Scale),
                Classify(row, availability));
        }).ToArray();
        return new(drainage, readings);
    }
}
