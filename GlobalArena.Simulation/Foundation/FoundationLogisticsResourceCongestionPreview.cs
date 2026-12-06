using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Explicit experimental sensitivity references, with one port
/// value for maritime and river access. No gameplay defaults.</summary>
public sealed record FoundationLogisticsSensitivityReferences(
    uint GroundMicro, uint PortMicro, uint RiverMicro);

/// <summary>Both directions use the same observed physical cargo and
/// reference capacity. Rates use the mixed graph's half-money-micro unit.
/// For river halves forward means downstream, reverse upstream; ground
/// and ports are symmetric. Free costs already include activated capital.</summary>
public sealed record FoundationLogisticsResourceProfile(
    FoundationLogisticsResourceKey Resource, ulong ForwardFreeHalfMicro,
    ulong ReverseFreeHalfMicro, ulong NaturalReferenceCargoMicro,
    uint PrimitiveSensitivityMicro, ulong ActivatedCapitalMoneyMicro = 0UL,
    ulong? ReferenceConstructionMoneyMicro = null);

public sealed record FoundationLogisticsResourceQuote(
    FoundationLogisticsResourceProfile Profile, ulong EffectiveReferenceCargoMicro,
    ulong ObservedCargoMicro, ulong ForwardNextSurchargeHalfMicro,
    ulong ReverseNextSurchargeHalfMicro)
{
    public ulong ForwardNextRateHalfMicro => checked(Profile.ForwardFreeHalfMicro + ForwardNextSurchargeHalfMicro);
    public ulong ReverseNextRateHalfMicro => checked(Profile.ReverseFreeHalfMicro + ReverseNextSurchargeHalfMicro);
}

/// <summary>R246B3A detached integrated resource quotation. All input
/// cargo is experimental, never a proof of settlement. No live graph
/// mutation, tariff changes, historical publication or market allocation.</summary>
public static class FoundationLogisticsResourceCongestionPreview
{
    // Natural-only graph adapter. Snapshot-backed capital and river-bank
    // inventory must be integrated at a separate authoritative boundary.
    public static IReadOnlyList<FoundationLogisticsResourceProfile> NaturalProfiles(
        FoundationCanonicalRiverCapacityPreview potential,
        FoundationSpillMixedFreightPreview graph,
        FoundationLogisticsSensitivityReferences sensitivity)
    {
        ArgumentNullException.ThrowIfNull(graph);
        if (graph.QuotedSeller.HasValue)
            throw new InvalidOperationException("Natural profiles require a natural graph.");
        return BuildProfiles(potential, graph, sensitivity, null);
    }

    /// <summary>Read-only snapshot-backed experiment. Construct graph and
    /// profiles from the same validated snapshot; no caller-supplied capital.
    /// River banks remain natural-only until independent inventory exists.</summary>
    public static (FoundationSpillMixedFreightPreview Graph,
        IReadOnlyList<FoundationLogisticsResourceProfile> Profiles) FromSnapshot(
        FoundationCanonicalRiverCapacityPreview potential, WorldState snapshot,
        WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography,
        FoundationNaturalTransportSeedingPolicy operatingPolicy,
        FoundationMonetaryConstructionPolicy monetaryPolicy, CivilizationId seller,
        FoundationLogisticsSensitivityReferences sensitivity,
        uint crossingMultiplier = 4U, bool includeHydrology = true)
    {
        var graph = FoundationSpillMixedFreightPreview.FromSnapshot(snapshot,
            world, incidence, geography, operatingPolicy, monetaryPolicy, seller,
            crossingMultiplier, includeHydrology);
        return (graph, BuildProfiles(potential, graph, sensitivity, snapshot));
    }

    private static IReadOnlyList<FoundationLogisticsResourceProfile> BuildProfiles(
        FoundationCanonicalRiverCapacityPreview potential,
        FoundationSpillMixedFreightPreview graph,
        FoundationLogisticsSensitivityReferences sensitivity, WorldState? snapshot)
    {
        ArgumentNullException.ThrowIfNull(potential);
        ArgumentNullException.ThrowIfNull(sensitivity);
        if (potential.PotentialTopology.SourceIdentity != graph.Topology.SourceIdentity ||
            potential.PotentialTopology.FineParameters != graph.Topology.FineParameters)
            throw new InvalidOperationException("Resource profiles require a matching signed world.");
        var inventory = snapshot?.Transport.Edges.ToDictionary(e => e.Edge);
        foreach (uint alpha in new[] { sensitivity.GroundMicro, sensitivity.PortMicro, sensitivity.RiverMicro })
            if (alpha > FoundationCapitalSensitiveCongestionPreview.SensitivityScale)
                throw new ArgumentOutOfRangeException(nameof(sensitivity));
        var reaches = potential.Reaches.ToDictionary(r => r.FromHalf.Edge.Value);
        var profiles = new Dictionary<FoundationLogisticsResourceKey, FoundationLogisticsResourceProfile>();
        foreach (var link in graph.Links)
        foreach (var key in FoundationLogisticsResourceLoadPreview.ResourcesForLink(link, reaches))
        {
            FoundationLogisticsResourceProfile row;
            if (key.Kind == FoundationLogisticsResourceKind.RiverHalfReach)
            {
                var reach = reaches[key.Primary];
                row = new(key, reach.DirectionalRate.DownstreamUnitCostMicro,
                    reach.DirectionalRate.UpstreamUnitCostMicro,
                    reach.NaturalReferenceCargoMicro, sensitivity.RiverMicro);
            }
            else
            {
                row = new(key, link.AtoBHalfMicro, link.BtoAHalfMicro,
                    link.ReferenceCargoMicro, key.Kind == FoundationLogisticsResourceKind.GroundCrossing
                        ? sensitivity.GroundMicro : sensitivity.PortMicro);
            }
            if (inventory is not null &&
                key.Kind is FoundationLogisticsResourceKind.GroundCrossing or FoundationLogisticsResourceKind.MaritimeAccess)
            {
                if (link.InventoryEdge is not { } id || !inventory.TryGetValue(id, out var asset) ||
                    asset.CargoMicroAtReferenceLoad != row.NaturalReferenceCargoMicro)
                    throw new InvalidOperationException("Missing or incompatible snapshot crossing.");
                row = row with
                {
                    ActivatedCapitalMoneyMicro = asset.CommittedInvestmentMoneyMicro ?? 0UL,
                    ReferenceConstructionMoneyMicro = asset.NaturalConstructionCostMoneyMicro
                };
            }
            if (!profiles.TryAdd(key, row) && profiles[key] != row)
                throw new InvalidOperationException("Conflicting profile for shared resource.");
        }
        return Array.AsReadOnly(profiles.Values.OrderBy(x => x.Resource.Kind)
            .ThenBy(x => x.Resource.Primary).ThenBy(x => x.Resource.Secondary).ToArray());
    }

    /// <summary>One candidate update per finite resource, including unused
    /// resources so previous surcharge decays. Prior state must describe
    /// exactly the same resource set; profile changes invalidate only their
    /// own carried surcharge per the historical rule. Inputs must be scoped
    /// by caller to one signed world, one common cargo unit and one cycle.</summary>
    public static IReadOnlyList<FoundationLogisticsResourceQuote> Next(
        IEnumerable<FoundationLogisticsResourceProfile> profiles,
        IEnumerable<FoundationLogisticsResourceLoad> loads,
        uint smoothingDenominator,
        IEnumerable<FoundationLogisticsResourceQuote>? previous = null)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(loads);
        if (smoothingDenominator == 0U)
            throw new ArgumentOutOfRangeException(nameof(smoothingDenominator));
        var rows = profiles.ToDictionary(p => p.Resource);
        var cargo = loads.ToDictionary(l => l.Resource, l => l.CargoMicro);
        if (cargo.Keys.Any(k => !rows.ContainsKey(k)))
            throw new ArgumentException("Load has no declared finite resource.", nameof(loads));
        var old = previous?.ToDictionary(p => p.Profile.Resource);
        if (old is not null && (old.Count != rows.Count || old.Keys.Any(k => !rows.ContainsKey(k))))
            throw new ArgumentException("Previous resource coverage differs.", nameof(previous));
        var next = new List<FoundationLogisticsResourceQuote>(rows.Count);
        foreach (var p in rows.Values.OrderBy(x => x.Resource.Kind)
            .ThenBy(x => x.Resource.Primary).ThenBy(x => x.Resource.Secondary))
        {
            if (p.Resource.Primary == 0UL || !Enum.IsDefined(p.Resource.Kind) ||
                (p.Resource.Kind == FoundationLogisticsResourceKind.GroundCrossing
                    ? p.Resource.Secondary != 0UL : p.Resource.Secondary == 0UL) ||
                p.NaturalReferenceCargoMicro == 0UL ||
                p.NaturalReferenceCargoMicro == ulong.MaxValue ||
                (p.Resource.Kind != FoundationLogisticsResourceKind.RiverHalfReach &&
                    p.ForwardFreeHalfMicro != p.ReverseFreeHalfMicro) ||
                (p.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach &&
                    p.ActivatedCapitalMoneyMicro != 0UL))
                throw new ArgumentException("Invalid finite resource profile.", nameof(profiles));
            ulong capacity = p.ActivatedCapitalMoneyMicro == 0UL ? p.NaturalReferenceCargoMicro :
                FoundationLogisticsCapitalComparisonPreview.ProjectUniversalFiniteReferenceCargo(
                    p.NaturalReferenceCargoMicro, p.ActivatedCapitalMoneyMicro,
                    p.ReferenceConstructionMoneyMicro ?? throw new ArgumentException("Missing capital reference."));
            var prior = old?.GetValueOrDefault(p.Resource);
            bool carry = prior is not null && prior.Profile == p &&
                prior.EffectiveReferenceCargoMicro == capacity;
            ulong load = cargo.GetValueOrDefault(p.Resource);
            ulong Update(ulong free, ulong priorSurcharge) =>
                FoundationCapitalSensitiveCongestionPreview.NextSurcharge(
                    free, priorSurcharge, load, capacity, p.PrimitiveSensitivityMicro,
                    smoothingDenominator, p.ActivatedCapitalMoneyMicro, p.ReferenceConstructionMoneyMicro);
            next.Add(new(p, capacity, load,
                Update(p.ForwardFreeHalfMicro, carry ? prior!.ForwardNextSurchargeHalfMicro : 0UL),
                Update(p.ReverseFreeHalfMicro, carry ? prior!.ReverseNextSurchargeHalfMicro : 0UL)));
        }
        return Array.AsReadOnly(next.ToArray());
    }
}
