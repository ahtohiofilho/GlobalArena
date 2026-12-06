using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Explicit candidate calibration, no defaults, never applied
/// to the commercial graph by this checkpoint.</summary>
public sealed record FoundationLogisticsCongestionResearchPolicy(
    FoundationLogisticsSensitivityReferences Sensitivity, long RiverReferenceFlowRaw,
    ulong RiverReferenceCargoMicro, uint SmoothingDenominator);

internal static class FoundationSettledLogisticsCongestion
{
    internal static CivilizationLogisticsCongestionMemory Next(WorldState opening,
        FoundationSettledLogisticsCargo cargo, FoundationLogisticsCongestionResearchPolicy policy,
        IReadOnlyList<FoundationLogisticsResourceProfile> profiles)
    {
        if (opening.WorldBinding != cargo.Binding ||
            cargo.Cycle != checked(opening.Treasury.LastSettledEconomicCycleOrdinal + 1UL) ||
            (opening.Treasury.HasClosedEconomicCycle &&
                opening.Treasury.LastSettledCargoUnitCode != cargo.CargoUnitCode))
            throw new InvalidOperationException("Candidate congestion requires consecutive signed close evidence.");
        var p = new CivilizationLogisticsCongestionPolicy(policy.Sensitivity.GroundMicro,
            policy.Sensitivity.PortMicro, policy.Sensitivity.RiverMicro, policy.RiverReferenceFlowRaw,
            policy.RiverReferenceCargoMicro, policy.SmoothingDenominator);
        var prior = opening.Treasury.LogisticsCongestionMemory;
        if ((prior is null && cargo.Cycle != 1) || (prior is not null && prior.Policy != p))
            throw new InvalidOperationException("Missing preceding congestion memory or changed research policy.");
        var sparse = Read(opening.Treasury) ??
            new Dictionary<FoundationLogisticsResourceKey, (ulong Forward, ulong Reverse)>();
        var quotes = FoundationLogisticsResourceCongestionPreview.NextSparse(profiles, cargo.Rows,
            policy.SmoothingDenominator, sparse);
        var rows = quotes.Where(q => q.ForwardNextSurchargeHalfMicro != 0 || q.ReverseNextSurchargeHalfMicro != 0)
            .Select(q => new CivilizationLogisticsSurcharge((byte)q.Profile.Resource.Kind,
                q.Profile.Resource.Primary, q.Profile.Resource.Secondary,
                q.ForwardNextSurchargeHalfMicro, q.ReverseNextSurchargeHalfMicro)).ToArray();
        return new(p, Array.AsReadOnly(rows));
    }

    internal static IReadOnlyDictionary<FoundationLogisticsResourceKey, (ulong Forward, ulong Reverse)>? Read(
        CivilizationTreasuryRuntimeState treasury) =>
        treasury.LogisticsCongestionMemory?.Rows.ToDictionary(r =>
            new FoundationLogisticsResourceKey((FoundationLogisticsResourceKind)r.Kind, r.Primary, r.Secondary),
            r => (r.Forward, r.Reverse));
}
