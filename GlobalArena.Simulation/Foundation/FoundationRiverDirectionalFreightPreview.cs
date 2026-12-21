using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

public readonly record struct FoundationRiverDirectionalRate(
    ulong DownstreamUnitCostMicro, ulong UpstreamUnitCostMicro);

/// <summary>One whole navigable reach, oriented by the B.2 flow. No link
/// between reach midpoints is implied; junction accounting is a later gate.</summary>
public readonly record struct FoundationRiverDirectionalReading(
    FoundationRiverThermalReading River, FoundationRiverDirectionalRate Rate);

/// <summary>Detached natural physical quote. The normalized hydraulic head
/// is a current proxy, not measured velocity. No tariff, congestion, capital,
/// voyage permission, or settlement. Preserve the input river classification.</summary>
public sealed class FoundationRiverDirectionalFreightPreview
{
    public FoundationFineFirstWorldgenIdentity SourceIdentity { get; }
    public ulong StillWaterUnitCostMicro { get; }
    public IReadOnlyList<FoundationRiverDirectionalReading> Readings { get; }

    private FoundationRiverDirectionalFreightPreview(FoundationFineFirstWorldgenIdentity identity,
        ulong stillWaterUnitCostMicro, FoundationRiverDirectionalReading[] readings)
    {
        SourceIdentity = identity;
        StillWaterUnitCostMicro = stillWaterUnitCostMicro;
        Readings = Array.AsReadOnly(readings);
    }

    // r = H/(2*(H+Href)), Href = 800000/3 (R243R).
    // C_down = C0/(1+r); C_up = C0/(1-r).
    // Exact rational quotes rounded upward once per whole reach.
    // BigInteger avoids intermediate overflow and checked conversion
    // rejects a final rate outside the representable monetary domain.
    public static FoundationRiverDirectionalRate Quote(ulong stillWaterUnitCostMicro, long headDropSumRaw)
    {
        if (stillWaterUnitCostMicro == 0UL)
            throw new ArgumentOutOfRangeException(nameof(stillWaterUnitCostMicro));
        if (headDropSumRaw < 0L)
            throw new ArgumentOutOfRangeException(nameof(headDropSumRaw));
        BigInteger h = (BigInteger)3 * headDropSumRaw;
        BigInteger d = 2 * (800_000 + h);
        BigInteger numerator = (BigInteger)stillWaterUnitCostMicro * d;
        ulong Rate(BigInteger denominator) =>
            checked((ulong)((numerator + denominator - BigInteger.One) / denominator));
        return new(Rate(d + h), Rate(d - h));
    }

    // Explicit research law: excess cost tends toward zero as effective
    // flow grows, and diverges at zero. Existing hydraulic suitability
    // inputs (flow, head and thermal availability) are reused as exact
    // rational factors. No new flow threshold or cartographic dependency.
    internal static ulong ProceduralExcess(FoundationRiverThermalReading row, ulong seaReference)
    {
        return ProceduralExcess(row.Hydraulic.Edge.Flow.FlowRaw,row.Hydraulic.HeadDropSumRaw,
            row.AvailabilityMicro,seaReference);
    }

    internal static ulong ProceduralExcess(long flow,long head,int availability,ulong seaReference)
    {
        if(flow<=0||head<0||availability<=0||seaReference==0)
            throw new ArgumentOutOfRangeException(nameof(flow));
        BigInteger n=(BigInteger)seaReference*FoundationSpillNavigation.NavigationReferenceFlowRaw*
            FoundationFineRiverThermalNavigation.Scale*(800_000+(BigInteger)3*head);
        BigInteger d=(BigInteger)flow*availability*800_000;
        return checked((ulong)((n+d-1)/d));
    }

    internal static FoundationRiverDirectionalFreightPreview GenerateProceduralResearch(
        FoundationFineRiverThermalNavigation thermal, ulong stillWaterUnitCostMicro)
    {
        var readings = thermal.Readings
            .Where(r => r.Hydraulic.Edge.Flow.FlowRaw > 0 && r.AvailabilityMicro > 0)
            .Select(r =>
            {
                var current = Quote(stillWaterUnitCostMicro, r.Hydraulic.HeadDropSumRaw);
                ulong extra = ProceduralExcess(r, stillWaterUnitCostMicro);
                return new FoundationRiverDirectionalReading(r, new(
                    checked(current.DownstreamUnitCostMicro + extra),
                    checked(current.UpstreamUnitCostMicro + extra)));
            }).ToArray();
        return new(thermal.SourceIdentity, stillWaterUnitCostMicro, readings);
    }

    public static FoundationRiverDirectionalFreightPreview Generate(
        FoundationFineRiverThermalNavigation thermal, ulong stillWaterUnitCostMicro)
    {
        ArgumentNullException.ThrowIfNull(thermal);
        if (stillWaterUnitCostMicro == 0UL)
            throw new ArgumentOutOfRangeException(nameof(stillWaterUnitCostMicro));
        var readings = thermal.Readings
            .Where(row => row.Kind == FoundationFineRiverKind.NavigableCandidate)
            .Select(row => new FoundationRiverDirectionalReading(row,
                Quote(stillWaterUnitCostMicro, row.Hydraulic.HeadDropSumRaw))).ToArray();
        return new(thermal.SourceIdentity, stillWaterUnitCostMicro, readings);
    }
}
