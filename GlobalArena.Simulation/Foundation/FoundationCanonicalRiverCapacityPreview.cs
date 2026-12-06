using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Direction-independent physical half-reach identity. The
/// containing signed world scopes the edge and its endpoint. A bank
/// access and a transverse ground crossing are different resources.</summary>
public readonly record struct FoundationRiverHalfReachKey(
    StrategicEdgeId Edge, StrategicVertexId Endpoint);

public sealed record FoundationCanonicalRiverCapacityReading(
    FoundationRiverThermalReading River, ulong NaturalReferenceCargoMicro,
    FoundationRiverDirectionalRate DirectionalRate,
    FoundationRiverHalfReachKey FromHalf, FoundationRiverHalfReachKey ToHalf);

/// <summary>R246A detached natural inventory, not operating eligibility,
/// constructed ports, settled load, congestion history or an active graph.</summary>
public sealed class FoundationCanonicalRiverCapacityPreview
{
    public FoundationFineAquaticTopology PotentialTopology { get; }
    public IReadOnlyList<FoundationCanonicalRiverCapacityReading> Reaches { get; }
    public FoundationAquaticPortPreview NaturalPorts { get; }

    private FoundationCanonicalRiverCapacityPreview(FoundationFineAquaticTopology topology,
        FoundationCanonicalRiverCapacityReading[] reaches, FoundationAquaticPortPreview ports)
    {
        PotentialTopology = topology;
        Reaches = Array.AsReadOnly(reaches);
        NaturalPorts = ports;
    }

    // Provisional K = Kref * Q/Qref. Round upward only to the discrete
    // cargo quantum; no physical capacity ceiling or thermal gate.
    public static ulong ReferenceCapacity(long flowRaw, long referenceFlowRaw,
        ulong referenceCargoMicro)
    {
        if (flowRaw <= 0) throw new ArgumentOutOfRangeException(nameof(flowRaw));
        if (referenceFlowRaw <= 0) throw new ArgumentOutOfRangeException(nameof(referenceFlowRaw));
        if (referenceCargoMicro == 0 || referenceCargoMicro == ulong.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(referenceCargoMicro));
        UInt128 numerator = (UInt128)(ulong)flowRaw * referenceCargoMicro;
        UInt128 capacity = (numerator + (ulong)referenceFlowRaw - 1) / (ulong)referenceFlowRaw;
        if (capacity >= ulong.MaxValue)
            throw new OverflowException("Finite river capacity exceeds the representable domain.");
        return checked((ulong)capacity);
    }

    public static FoundationCanonicalRiverCapacityPreview Generate(
        WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography,
        FoundationNaturalTransportSeedingPolicy operatingPolicy,
        FoundationMonetaryConstructionPolicy monetaryPolicy,
        long referenceFlowRaw, ulong referenceCargoMicro)
    {
        ArgumentNullException.ThrowIfNull(operatingPolicy);
        ArgumentNullException.ThrowIfNull(monetaryPolicy);
        _ = ReferenceCapacity(referenceFlowRaw, referenceFlowRaw, referenceCargoMicro);
        var topology = FoundationFineAquaticTopology.GenerateCanonicalRiverPotential(
            world, incidence, geography, out var thermal);
        var reaches = thermal.Readings.Where(r => r.Kind != FoundationFineRiverKind.NotCanonized)
            .OrderBy(r => r.Hydraulic.Edge.Flow.Edge.Value)
            .Select(r =>
            {
                var flow = r.Hydraulic.Edge.Flow;
                return new FoundationCanonicalRiverCapacityReading(r,
                    ReferenceCapacity(flow.FlowRaw, referenceFlowRaw, referenceCargoMicro),
                    FoundationRiverDirectionalFreightPreview.Quote(
                        operatingPolicy.Sea.FreePhysicalCostMicroPerWholeCargoUnit,
                        r.Hydraulic.HeadDropSumRaw),
                    new(flow.Edge, flow.From), new(flow.Edge, flow.To));
            }).ToArray();
        var ports = FoundationAquaticPortPreview.Generate(topology, operatingPolicy, monetaryPolicy);
        return new(topology, reaches, ports);
    }
}
