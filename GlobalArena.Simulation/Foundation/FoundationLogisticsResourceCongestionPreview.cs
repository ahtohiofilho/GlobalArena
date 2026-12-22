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
    ulong? ReferenceConstructionMoneyMicro = null)
{
    // Only natural calibrated aquatic resources carry this exact finite
    // scale. Integral cargo remains a compatibility projection.
    internal FoundationFractionalCargo? FractionalReference {get;init;}
}

public sealed record FoundationLogisticsResourceQuote(
    FoundationLogisticsResourceProfile Profile, ulong EffectiveReferenceCargoMicro,
    ulong ObservedCargoMicro, ulong ForwardNextSurchargeHalfMicro,
    ulong ReverseNextSurchargeHalfMicro)
{
    private FoundationWideMoney _forward=new(ForwardNextSurchargeHalfMicro);
    private FoundationWideMoney _reverse=new(ReverseNextSurchargeHalfMicro);
    public ulong ForwardNextSurchargeHalfMicro {get=>_forward.ToUInt64();init=>_forward=new(value);}
    public ulong ReverseNextSurchargeHalfMicro {get=>_reverse.ToUInt64();init=>_reverse=new(value);}
    internal FoundationWideMoney ForwardExact {get=>_forward;init=>_forward=value;}
    internal FoundationWideMoney ReverseExact {get=>_reverse;init=>_reverse=value;}
    internal FoundationWideMoney ForwardExactRate=>new FoundationWideMoney(Profile.ForwardFreeHalfMicro)+_forward;
    internal FoundationWideMoney ReverseExactRate=>new FoundationWideMoney(Profile.ReverseFreeHalfMicro)+_reverse;
    internal bool HasSurcharge=>_forward!=default||_reverse!=default;
    internal bool RequiresWideRate=>ForwardExactRate.Tier!=0||ReverseExactRate.Tier!=0;
    public ulong ForwardNextRateHalfMicro => ForwardExactRate.ToUInt64();
    public ulong ReverseNextRateHalfMicro => ReverseExactRate.ToUInt64();
    public override string ToString()=>$"{Profile.Resource}: {_forward.Exact}/{_reverse.Exact}";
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
        return BuildProfilesCore(potential.Reaches, graph, sensitivity, snapshot);
    }

    // Use the already-generated operational directional readings, avoiding
    // a second hydrology/topology generation during a real economic close.
    internal static IReadOnlyList<FoundationLogisticsResourceProfile> ProfilesFromAuditedGraph(
        FoundationSpillMixedFreightPreview graph, WorldState snapshot,
        FoundationLogisticsSensitivityReferences sensitivity, long referenceFlow, ulong referenceCargo,
        bool includeRiverHalfReaches = true)
    {
        IEnumerable<FoundationCanonicalRiverCapacityReading> readings = includeRiverHalfReaches
            ? OperationalReaches(graph, referenceFlow, referenceCargo).Values
            : Array.Empty<FoundationCanonicalRiverCapacityReading>();
        return BuildProfilesCore(readings, graph, sensitivity, snapshot, includeRiverHalfReaches);
    }

    internal static IReadOnlyDictionary<ulong, FoundationCanonicalRiverCapacityReading> OperationalReaches(
        FoundationSpillMixedFreightPreview graph, long referenceFlow, ulong referenceCargo)
    {
        _ = FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(referenceFlow, referenceFlow, referenceCargo);
        return graph.Directional.Readings.Select(r =>
        {
            var f = r.River.Hydraulic.Edge.Flow;
            return new FoundationCanonicalRiverCapacityReading(r.River,
                FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(f.FlowRaw, referenceFlow, referenceCargo),
                r.Rate, new(f.Edge, f.From), new(f.Edge, f.To));
        }).ToDictionary(r => r.FromHalf.Edge.Value);
    }

    private static IReadOnlyList<FoundationLogisticsResourceProfile> BuildProfilesCore(
        IEnumerable<FoundationCanonicalRiverCapacityReading> readings,
        FoundationSpillMixedFreightPreview graph,
        FoundationLogisticsSensitivityReferences sensitivity, WorldState? snapshot, bool includeRiverHalfReaches = true)
    {
        ArgumentNullException.ThrowIfNull(sensitivity);
        var inventory = snapshot?.Transport.Edges.ToDictionary(e => e.Edge);
        foreach (uint alpha in new[] { sensitivity.GroundMicro, sensitivity.PortMicro, sensitivity.RiverMicro })
            if (alpha > FoundationCapitalSensitiveCongestionPreview.SensitivityScale)
                throw new ArgumentOutOfRangeException(nameof(sensitivity));
        var reaches = readings.ToDictionary(r => r.FromHalf.Edge.Value);
        var profiles = new Dictionary<FoundationLogisticsResourceKey, FoundationLogisticsResourceProfile>();
        foreach (var link in graph.Links)
        foreach (var key in FoundationLogisticsResourceLoadPreview.ResourcesForLink(link, reaches, includeRiverHalfReaches))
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
    /// exactly the same resource set. Preserve the previous monetary
    /// surcharge across capital/profile changes and relax toward the new
    /// target; do not erase congestion on investment. Inputs must be scoped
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
        return NextCore(rows, cargo, smoothingDenominator,
            old?.ToDictionary(x => x.Key, x => (x.Value.ForwardNextSurchargeHalfMicro,
                x.Value.ReverseNextSurchargeHalfMicro)));
    }

    internal static IReadOnlyList<FoundationLogisticsResourceQuote> NextSparse(
        IEnumerable<FoundationLogisticsResourceProfile> profiles,
        IEnumerable<FoundationLogisticsResourceLoad> loads, uint smoothingDenominator,
        IReadOnlyDictionary<FoundationLogisticsResourceKey, (ulong Forward, ulong Reverse)> previous)
    {
        var rows = profiles.ToDictionary(p => p.Resource);
        var cargo = loads.ToDictionary(l => l.Resource, l => l.CargoMicro);
        if (smoothingDenominator == 0 || cargo.Keys.Any(k => !rows.ContainsKey(k)) ||
            previous.Keys.Any(k => !rows.ContainsKey(k)))
            throw new InvalidOperationException("Unknown resource or invalid smoothing in canonical candidate update.");
        return NextCore(rows, cargo, smoothingDenominator, previous);
    }

    // Shared recomposed history can now carry extreme calibrated prices
    // without narrowing. Noncalibrated resources keep the old checked
    // behavior until the universal route/settlement migration.
    internal static IReadOnlyList<FoundationLogisticsResourceQuote> NextSparseExact(
        IEnumerable<FoundationLogisticsResourceProfile> profiles,
        IEnumerable<FoundationLogisticsResourceLoad> loads,uint smoothingDenominator,
        IReadOnlyDictionary<FoundationLogisticsResourceKey,(FoundationWideMoney Forward,FoundationWideMoney Reverse)> previous)
    {
        var rows=profiles.ToDictionary(p=>p.Resource);
        var cargo=loads.ToDictionary(l=>l.Resource,l=>l.CargoMicro);
        if(smoothingDenominator==0||cargo.Keys.Any(k=>!rows.ContainsKey(k))||previous.Keys.Any(k=>!rows.ContainsKey(k)))
            throw new InvalidOperationException("Unknown resource or invalid smoothing in exact candidate update.");
        var result=new List<FoundationLogisticsResourceQuote>(rows.Count);
        foreach(var p in rows.Values.OrderBy(p=>p.Resource.Kind).ThenBy(p=>p.Resource.Primary).ThenBy(p=>p.Resource.Secondary))
        {
            ulong capacity=EffectiveReference(p),load=cargo.GetValueOrDefault(p.Resource);
            var prior=previous.GetValueOrDefault(p.Resource);
            FoundationWideMoney Update(ulong free,FoundationWideMoney old)=>p.FractionalReference is { } exact?
                FoundationCapitalSensitiveCongestionPreview.NextFiniteSurcharge(free,old,load,exact,p.PrimitiveSensitivityMicro,smoothingDenominator):
                new FoundationWideMoney(FoundationCapitalSensitiveCongestionPreview.NextSurcharge(
                    free,old.ToUInt64(),load,capacity,p.PrimitiveSensitivityMicro,smoothingDenominator,
                    p.ActivatedCapitalMoneyMicro,p.ReferenceConstructionMoneyMicro));
            result.Add(new(p,capacity,load,0UL,0UL)
                {ForwardExact=Update(p.ForwardFreeHalfMicro,prior.Forward),ReverseExact=Update(p.ReverseFreeHalfMicro,prior.Reverse)});
        }
        return result.AsReadOnly();
    }

    // Opening-only physical rebase. No observed traffic, target rate or
    // historical relaxation is evaluated at this boundary.
    internal static FoundationLogisticsResourceQuote RebaseOpening(
        FoundationLogisticsResourceProfile profile,FoundationLogisticsResourceQuote? previous=null)
    {
        if(previous is not null && previous.Profile.Resource!=profile.Resource)
            throw new ArgumentException("Congestion memory belongs to another resource.");
        return new(profile,EffectiveReference(profile),previous?.ObservedCargoMicro??0UL,0UL,0UL)
            {ForwardExact=previous?.ForwardExact??default,ReverseExact=previous?.ReverseExact??default};
    }

    private static ulong EffectiveReference(FoundationLogisticsResourceProfile p)
    {
        if (p.Resource.Primary == 0UL || !Enum.IsDefined(p.Resource.Kind) ||
            (p.Resource.Kind == FoundationLogisticsResourceKind.GroundCrossing
                ? p.Resource.Secondary != 0UL : p.Resource.Secondary == 0UL) ||
            p.ForwardFreeHalfMicro == 0UL || p.ReverseFreeHalfMicro == 0UL ||
            p.PrimitiveSensitivityMicro > FoundationCapitalSensitiveCongestionPreview.SensitivityScale ||
            p.ReferenceConstructionMoneyMicro == 0UL ||
            p.NaturalReferenceCargoMicro == 0UL ||
            p.NaturalReferenceCargoMicro == ulong.MaxValue ||
            (p.Resource.Kind != FoundationLogisticsResourceKind.RiverHalfReach &&
                p.ForwardFreeHalfMicro != p.ReverseFreeHalfMicro) ||
            (p.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach &&
                p.ActivatedCapitalMoneyMicro != 0UL) ||
            (p.Resource.Kind == FoundationLogisticsResourceKind.InteriorWaterSeam &&
                (p.ActivatedCapitalMoneyMicro != 0UL || p.ReferenceConstructionMoneyMicro.HasValue)) ||
            (p.Resource.Kind == FoundationLogisticsResourceKind.OpenWaterBorder &&
                (p.Resource.Primary >= p.Resource.Secondary || p.ActivatedCapitalMoneyMicro != 0UL || p.ReferenceConstructionMoneyMicro.HasValue)))
            throw new ArgumentException("Invalid finite resource profile.", nameof(p));
        if(p.FractionalReference is { } exact &&
            (p.Resource.Kind is not (FoundationLogisticsResourceKind.RiverHalfReach or FoundationLogisticsResourceKind.OpenWaterBorder or FoundationLogisticsResourceKind.InteriorWaterSeam)||
             p.ActivatedCapitalMoneyMicro!=0UL||p.ReferenceConstructionMoneyMicro.HasValue||
             exact.Ceiling()!=p.NaturalReferenceCargoMicro))
            throw new ArgumentException("Invalid fractional natural capacity.",nameof(p));
        return p.ActivatedCapitalMoneyMicro == 0UL ? p.NaturalReferenceCargoMicro :
            FoundationLogisticsCapitalComparisonPreview.ProjectUniversalFiniteReferenceCargo(
                p.NaturalReferenceCargoMicro, p.ActivatedCapitalMoneyMicro,
                p.ReferenceConstructionMoneyMicro ?? throw new ArgumentException("Missing capital reference."));
    }

    private static ulong NarrowFinite(ulong free,ulong previous,ulong load,FoundationFractionalCargo capacity,uint sensitivity,uint relaxation)
    {
        var next=FoundationCapitalSensitiveCongestionPreview.NextFiniteSurcharge(free,new FoundationWideMoney(previous),load,capacity,sensitivity,relaxation);
        _=(new FoundationWideMoney(free)+next).ToUInt64();
        return next.ToUInt64();
    }

    private static IReadOnlyList<FoundationLogisticsResourceQuote> NextCore(
        IReadOnlyDictionary<FoundationLogisticsResourceKey, FoundationLogisticsResourceProfile> rows,
        IReadOnlyDictionary<FoundationLogisticsResourceKey, ulong> cargo, uint smoothingDenominator,
        IReadOnlyDictionary<FoundationLogisticsResourceKey, (ulong Forward, ulong Reverse)>? previous)
    {
        var next = new List<FoundationLogisticsResourceQuote>(rows.Count);
        foreach (var p in rows.Values.OrderBy(x => x.Resource.Kind)
            .ThenBy(x => x.Resource.Primary).ThenBy(x => x.Resource.Secondary))
        {
            ulong capacity = EffectiveReference(p);
            var prior = previous?.GetValueOrDefault(p.Resource) ?? (0UL, 0UL);
            ulong load = cargo.GetValueOrDefault(p.Resource);
            ulong Update(ulong free, ulong priorSurcharge) => p.FractionalReference is { } exact?
                NarrowFinite(free,priorSurcharge,load,exact,p.PrimitiveSensitivityMicro,smoothingDenominator):
                FoundationCapitalSensitiveCongestionPreview.NextSurcharge(
                    free, priorSurcharge, load, capacity, p.PrimitiveSensitivityMicro,
                    smoothingDenominator, p.ActivatedCapitalMoneyMicro, p.ReferenceConstructionMoneyMicro);
            next.Add(new(p, capacity, load,
                Update(p.ForwardFreeHalfMicro, prior.Item1),
                Update(p.ReverseFreeHalfMicro, prior.Item2)));
        }
        return Array.AsReadOnly(next.ToArray());
    }
}
