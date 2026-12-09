using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

public sealed record FoundationGroundConsolidationResearchPolicy(uint VirginPenaltyMicro, uint RelaxationDenominator);
public sealed record FoundationUniversalConsolidationResearchPolicy(uint VirginPenaltyMicro,
    uint RelaxationDenominator, ulong SeaLearningCargoMicro);
public sealed record FoundationMaritimeAutonomyResearchPolicy(
    ulong ReferenceAutonomyHalfEdges, FoundationMaritimeAutonomyLaw Law);

/// <summary>Explicit experimental calibration and optional market activation.
/// The mode is immutable from the first close; no gameplay defaults.</summary>
public sealed record FoundationLogisticsCongestionResearchPolicy(
    FoundationLogisticsSensitivityReferences Sensitivity, long RiverReferenceFlowRaw,
    ulong RiverReferenceCargoMicro, uint SmoothingDenominator, bool ApplyToMarket = false,
    FoundationGroundConsolidationResearchPolicy? GroundConsolidation = null,
    FoundationMaritimeAutonomyResearchPolicy? MaritimeAutonomy = null,
    bool ExcludeLongitudinalRiverCongestion = false,
    FoundationUniversalConsolidationResearchPolicy? UniversalConsolidation = null,
    bool ProceduralRiverNavigation = false,
    bool ProgressiveNaturalCosts = false,
    bool ReducedTransferCosts = false);

internal static class FoundationSettledLogisticsCongestion
{
    internal static CivilizationLogisticsCongestionMemory Next(WorldState opening,
        FoundationSettledLogisticsCargo cargo, FoundationLogisticsCongestionResearchPolicy policy,
        IReadOnlyList<FoundationLogisticsResourceProfile> profiles,
        IReadOnlyDictionary<ulong, ulong>? groundCapacities = null,
        IReadOnlyDictionary<FoundationUseConsolidationKey,ulong>? universalReferences = null,
        IReadOnlyDictionary<FoundationUseConsolidationKey,ulong>? universalLoads = null)
    {
        if (opening.WorldBinding != cargo.Binding ||
            cargo.Cycle != checked(opening.Treasury.LastSettledEconomicCycleOrdinal + 1UL) ||
            (opening.Treasury.HasClosedEconomicCycle &&
                opening.Treasury.LastSettledCargoUnitCode != cargo.CargoUnitCode))
            throw new InvalidOperationException("Candidate congestion requires consecutive signed close evidence.");
        var p = RequireOpeningPolicy(opening.Treasury, policy);
        var sparse = Read(opening.Treasury) ??
            new Dictionary<FoundationLogisticsResourceKey, (ulong Forward, ulong Reverse)>();
        if (policy.ExcludeLongitudinalRiverCongestion &&
            (profiles.Any(r => r.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach) ||
             cargo.Rows.Any(r => r.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach) ||
             sparse.Keys.Any(r => r.Kind == FoundationLogisticsResourceKind.RiverHalfReach)))
            throw new InvalidOperationException("Excluded longitudinal congestion resource reached settlement.");
        var quotes = FoundationLogisticsResourceCongestionPreview.NextSparse(profiles, cargo.Rows,
            policy.SmoothingDenominator, sparse);
        var rows = quotes.Where(q => q.ForwardNextSurchargeHalfMicro != 0 || q.ReverseNextSurchargeHalfMicro != 0)
            .Select(q => new CivilizationLogisticsSurcharge((byte)q.Profile.Resource.Kind,
                q.Profile.Resource.Primary, q.Profile.Resource.Secondary,
                q.ForwardNextSurchargeHalfMicro, q.ReverseNextSurchargeHalfMicro)).ToArray();
        IReadOnlyList<CivilizationGroundResidual>? residuals = null;
        if (policy.GroundConsolidation is { } ground)
        {
            if (groundCapacities is null)
                throw new InvalidOperationException("Missing signed ground eligibility.");
            var prior = ReadGround(opening.Treasury) ?? new Dictionary<ulong, uint>();
            if (prior.Keys.Any(k => !groundCapacities.ContainsKey(k)))
                throw new InvalidOperationException("Unknown prior consolidation resource.");
            var used = cargo.Rows.Where(r => r.Resource.Kind == FoundationLogisticsResourceKind.GroundCrossing &&
                groundCapacities.ContainsKey(r.Resource.Primary))
                .ToDictionary(r => r.Resource.Primary, r => r.CargoMicro);
            var updated = prior.Keys.Union(used.Keys).OrderBy(k => k).Select(k =>
                new CivilizationGroundResidual(k, FoundationGroundUseConsolidationPreview.NextResidualShare(
                    prior.GetValueOrDefault(k, FoundationGroundUseConsolidationPreview.ShareScale),
                    used.GetValueOrDefault(k), groundCapacities[k], ground.RelaxationDenominator)))
                .Where(r => r.ResidualMicro != FoundationGroundUseConsolidationPreview.ShareScale).ToArray();
            residuals = Array.AsReadOnly(updated);
        }
        IReadOnlyList<CivilizationUniversalResidual>? universal = null;
        if (policy.UniversalConsolidation is { } u)
        {
            if (universalReferences is null || universalLoads is null)
                throw new InvalidOperationException("Missing audited universal consolidation evidence.");
            var prior = ReadUniversal(opening.Treasury) ?? new Dictionary<FoundationUseConsolidationKey,uint>();
            var next = FoundationUniversalUseConsolidationPreview.Next(universalReferences,
                universalLoads,prior,u.RelaxationDenominator);
            universal = Array.AsReadOnly(next.Select(kv => new CivilizationUniversalResidual(
                (byte)kv.Key.Kind,kv.Key.Primary,kv.Key.Secondary,kv.Value)).ToArray());
        }
        else if (universalReferences is not null || universalLoads is not null)
            throw new InvalidOperationException("Unexpected universal consolidation evidence.");
        return new(p, Array.AsReadOnly(rows), residuals, universal);
    }

    internal static CivilizationLogisticsCongestionPolicy RequireOpeningPolicy(
        CivilizationTreasuryRuntimeState treasury, FoundationLogisticsCongestionResearchPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy.Sensitivity);
        var p = new CivilizationLogisticsCongestionPolicy(policy.Sensitivity.GroundMicro,
            policy.Sensitivity.PortMicro, policy.Sensitivity.RiverMicro, policy.RiverReferenceFlowRaw,
            policy.RiverReferenceCargoMicro, policy.SmoothingDenominator, policy.ApplyToMarket,
            policy.GroundConsolidation is { } ground ? new(ground.VirginPenaltyMicro, ground.RelaxationDenominator) : null,
            policy.MaritimeAutonomy is { } autonomy ? new(autonomy.ReferenceAutonomyHalfEdges, (byte)autonomy.Law) : null,
            policy.ExcludeLongitudinalRiverCongestion,
            policy.UniversalConsolidation is { } u ? new(u.VirginPenaltyMicro,u.RelaxationDenominator,u.SeaLearningCargoMicro) : null,
            policy.ProceduralRiverNavigation, policy.ProgressiveNaturalCosts, policy.ReducedTransferCosts);
        if (policy.MaritimeAutonomy is { } a &&
            (!policy.ApplyToMarket || a.ReferenceAutonomyHalfEdges == 0UL || !Enum.IsDefined(a.Law)))
            throw new ArgumentOutOfRangeException(nameof(policy));
        if (policy.GroundConsolidation is { } g &&
            (g.RelaxationDenominator == 0U || g.RelaxationDenominator > uint.MaxValue /
                FoundationGroundUseConsolidationPreview.RecoveryInertiaMultiplier))
            throw new ArgumentOutOfRangeException(nameof(policy));
        if (policy.UniversalConsolidation is { } universal &&
            (!policy.ApplyToMarket || policy.MaritimeAutonomy is null || policy.GroundConsolidation is not null ||
             policy.ExcludeLongitudinalRiverCongestion || universal.VirginPenaltyMicro == 0U ||
             universal.VirginPenaltyMicro > 1_000_000U || universal.RelaxationDenominator == 0U ||
             universal.RelaxationDenominator > uint.MaxValue / 2U || universal.SeaLearningCargoMicro == 0UL ||
             universal.SeaLearningCargoMicro == ulong.MaxValue))
            throw new ArgumentOutOfRangeException(nameof(policy));
        if (policy.ProceduralRiverNavigation && policy.UniversalConsolidation is null)
            throw new ArgumentException("Procedural river navigation requires universal logistics policy.",nameof(policy));
        if (policy.ProgressiveNaturalCosts && !policy.ProceduralRiverNavigation)
            throw new ArgumentException("Progressive natural costs require procedural navigation.",nameof(policy));
        if (policy.ReducedTransferCosts && !policy.ProgressiveNaturalCosts)
            throw new ArgumentException("Reduced transfer requires progressive natural costs.",nameof(policy));
        var prior = treasury.LogisticsCongestionMemory;
        if ((prior is null && treasury.HasClosedEconomicCycle) || (prior is not null && prior.Policy != p))
            throw new InvalidOperationException("Missing preceding congestion memory or changed research policy.");
        return p;
    }

    // Read the persisted policy as a Foundation value, without exposing
    // the Runtime's internal canonical memory or granting new assembly access.
    internal static FoundationMaritimeAutonomyResearchPolicy? ReadAutonomy(CivilizationTreasuryRuntimeState treasury) =>
        treasury.LogisticsCongestionMemory?.Policy.MaritimeAutonomy is { } autonomy
            ? new FoundationMaritimeAutonomyResearchPolicy(autonomy.ReferenceAutonomyHalfEdges,
                (FoundationMaritimeAutonomyLaw)autonomy.Law)
            : null;

    internal static IReadOnlyDictionary<FoundationUseConsolidationKey,uint>? ReadUniversal(
        CivilizationTreasuryRuntimeState treasury) =>
        treasury.LogisticsCongestionMemory?.UniversalResiduals?.ToDictionary(r =>
            new FoundationUseConsolidationKey((FoundationUseConsolidationKind)r.Kind,r.Primary,r.Secondary),
            r => r.ResidualMicro);

    internal static IReadOnlyDictionary<ulong, uint>? ReadGround(CivilizationTreasuryRuntimeState treasury) =>
        treasury.LogisticsCongestionMemory?.GroundResiduals?.ToDictionary(r => r.Edge, r => r.ResidualMicro);

    internal static IReadOnlyDictionary<FoundationLogisticsResourceKey, (ulong Forward, ulong Reverse)>? Read(
        CivilizationTreasuryRuntimeState treasury) =>
        treasury.LogisticsCongestionMemory?.Rows.ToDictionary(r =>
            new FoundationLogisticsResourceKey((FoundationLogisticsResourceKind)r.Kind, r.Primary, r.Secondary),
            r => (r.Forward, r.Reverse));
}
