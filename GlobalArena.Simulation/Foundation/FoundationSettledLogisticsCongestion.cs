using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Explicit experimental calibration and optional market activation.
/// The mode is immutable from the first close; no gameplay defaults.</summary>
public sealed record FoundationLogisticsCongestionResearchPolicy(
    FoundationLogisticsSensitivityReferences Sensitivity, long RiverReferenceFlowRaw,
    ulong RiverReferenceCargoMicro, uint SmoothingDenominator, bool ApplyToMarket = false);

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
        var p = RequireOpeningPolicy(opening.Treasury, policy);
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

    internal static CivilizationLogisticsCongestionPolicy RequireOpeningPolicy(
        CivilizationTreasuryRuntimeState treasury, FoundationLogisticsCongestionResearchPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy.Sensitivity);
        var p = new CivilizationLogisticsCongestionPolicy(policy.Sensitivity.GroundMicro,
            policy.Sensitivity.PortMicro, policy.Sensitivity.RiverMicro, policy.RiverReferenceFlowRaw,
            policy.RiverReferenceCargoMicro, policy.SmoothingDenominator, policy.ApplyToMarket);
        var prior = treasury.LogisticsCongestionMemory;
        if ((prior is null && treasury.HasClosedEconomicCycle) || (prior is not null && prior.Policy != p))
            throw new InvalidOperationException("Missing preceding congestion memory or changed research policy.");
        return p;
    }

    internal static IReadOnlyDictionary<FoundationLogisticsResourceKey, (ulong Forward, ulong Reverse)>? Read(
        CivilizationTreasuryRuntimeState treasury) =>
        treasury.LogisticsCongestionMemory?.Rows.ToDictionary(r =>
            new FoundationLogisticsResourceKey((FoundationLogisticsResourceKind)r.Kind, r.Primary, r.Secondary),
            r => (r.Forward, r.Reverse));
}
