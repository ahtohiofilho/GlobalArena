using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

public sealed record FoundationRiverShadowSale(ulong Ordinal, CivilizationId Seller,
    CivilizationId Buyer, PhysicalWorkerOccupation Occupation, PhysicalTacticalTileId Source,
    PhysicalTacticalTileId Destination, CommodityId Commodity, ulong GoodsMicro,
    FoundationSpillMixedRoute Route, ulong PriceMicro, BigInteger GrossScaled,
    BigInteger FreightScaled, BigInteger TollScaled, BigInteger TaxScaled, BigInteger NetScaled)
{
    // Detached nonlinear candidates retain the complete priced service witness.
    // Route.Links is a geometry projection in that mode, not additive audit evidence.
    // Stationary stop tolls are present in AutonomyRoute and TollScaled,
    // not in Route.Links or its link-only ExternalTariffHalfMicro.
    public FoundationCoastalRouteResult? AutonomyRoute { get; init; }
    // Exact market pilot: Route is a geometry projection, not a narrow monetary witness.
    internal FoundationExactAutonomySearchResult? ExactAutonomyRoute {get;init;}
}

public sealed record FoundationRiverShadowArm(bool IncludesHydrology,
    IReadOnlyList<FoundationRiverShadowSale> Sales,
    IReadOnlyList<FoundationPhysicalMarketAllocationTotal> MarketTotals,
    IReadOnlyList<FoundationMixedRouteAuditResult> RouteAudits,
    ulong SoldGoodsMicro, ulong RemoteGoodsMicro, ulong RiverGoodsMicro,
    BigInteger GrossScaled, BigInteger FreightScaled, BigInteger TollScaled,
    BigInteger TaxScaled, BigInteger NetScaled, BigInteger TreasuryCreditScaled)
{
    // Only populated by the actual mixed journal allocation entry.
    internal IReadOnlyList<FoundationLogisticsResourceLoad>? AuditedResourceLoads { get; init; }
    internal IReadOnlyList<FoundationLogisticsResourceProfile>? AuditedResourceProfiles { get; init; }
    internal IReadOnlyDictionary<ulong, ulong>? AuditedGroundCapacities { get; init; }
    internal IReadOnlyDictionary<FoundationUseConsolidationKey,ulong>? AuditedUniversalReferences { get; init; }
    internal IReadOnlyDictionary<FoundationUseConsolidationKey,ulong>? AuditedUniversalLoads { get; init; }
    internal IReadOnlyDictionary<CivilizationId, FoundationSpillMixedFreightPreview>? AuditedOpeningGraphs { get; init; }
    internal IReadOnlyDictionary<CivilizationId, FoundationMaritimeLegIndex>? AuditedAutonomyIndices { get; init; }
}

public sealed record FoundationRiverShadowComparison(FoundationRiverShadowArm Baseline,
    FoundationRiverShadowArm Hydrology);

public sealed record FoundationRiverCongestionShadowCycle(
    int Cycle, FoundationRiverShadowArm Market,
    IReadOnlyList<FoundationLogisticsResourceLoad> Loads,
    IReadOnlyList<FoundationLogisticsResourceQuote> OpeningQuotes,
    IReadOnlyList<FoundationLogisticsResourceQuote> NextQuotes,
    int ChangedResourceLoads);

internal sealed record FoundationConsolidationShadowCycle(
    int Cycle, FoundationRiverShadowArm Market,
    IReadOnlyDictionary<FoundationUseConsolidationKey,ulong> Loads,
    IReadOnlyDictionary<FoundationUseConsolidationKey,uint> OpeningMemory,
    IReadOnlyDictionary<FoundationUseConsolidationKey,uint> NextMemory,
    IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)> OpeningCongestion,
    IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)> NextCongestion,
    int ChangedResources, BigInteger AbsoluteCargoChange);

/// <summary>R244A: paired one-census progressive research. Both arms use
/// identical marginal water-filling, prices, taxes, cargo conversion, order
/// and safety bound. A is the ordinary ground/coast/sea graph; B adds the
/// R243U river nodes, banks, directional quotes and transverse penalty.
/// No temporal activity, future turn, journal or treasury mutation.</summary>
public static class FoundationRiverShadowMarket
{
    private const ulong Micro = FoundationPhysicalMarginalMarketDistributor.Micro;
    private const uint Basis = FoundationPhysicalEconomicAccountingProposal.BasisPoints;

    private sealed record MarketRoute(FoundationSpillMixedRoute Geometry, FoundationCoastalRouteResult? Autonomy = null,
        FoundationExactAutonomySearchResult? Exact=null)
    {
        public BigInteger CostExact => Geometry.ExactCost.Exact;
    }

    private sealed record Buyer(FoundationPhysicalCommodityDemandLine Demand,
        MarketRoute Route, BigInteger BaseQuoteScaled,
        BigInteger CostScaled, ulong PreviousGoodsMicro, ulong CargoQuantum,
        ulong MaximumAdditionalGoodsMicro = ulong.MaxValue)
        : FoundationPhysicalMarginalMarketDistributor.IMarginalBuyer;

    private sealed record Allocation(ulong Ordinal, FoundationPhysicalSupplyLot Lot,
        CivilizationId Buyer, PhysicalTacticalTileId Destination, ulong Goods,
        MarketRoute Route);

    public static FoundationRiverShadowComparison Compare(WorldState snapshot,
        WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography, FoundationGameplayEconomicConfiguration policy,
        uint crossingMultiplier = 4U)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(policy);
        var market = FoundationPhysicalCommodityDemandProjector.Project(snapshot.Workers, policy.Settlement.Demand);
        return CompareInputs(snapshot, world, incidence, geography, policy, market, crossingMultiplier);
    }

    /// <summary>R244C: both arms consume the same actual temporal production
    /// and presence, optionally including the existing signed inventory
    /// projector's demand. Opening capital is common to both arms. This
    /// remains detached: no treasury, journal, prices or activity published.
    /// </summary>
    public static FoundationRiverShadowComparison CompareTemporal(WorldState opening,
        WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography, FoundationGameplayEconomicConfiguration policy,
        FoundationTemporalEconomicTurnInputs temporal,
        FoundationInventoryDemandProjector? inventory = null, uint crossingMultiplier = 4U)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(temporal);
        var demand = inventory is null ? Array.Empty<FoundationPhysicalPresenceDemand>() : inventory.Project(opening);
        var market = FoundationTemporalNativeMarketInputs.FromTemporal(opening, temporal,
            policy.Settlement.Demand, demand);
        var result = CompareInputs(opening, world, incidence, geography, policy, market, crossingMultiplier);
        if (result.Baseline.SoldGoodsMicro != temporal.TotalProductionMicro ||
            result.Hydrology.SoldGoodsMicro != temporal.TotalProductionMicro)
            throw new InvalidOperationException("Paired temporal research lost real production.");
        return result;
    }

    /// <summary>R246B4: fixed-census research, not real game turns.
    /// One market allocation per cycle. Seller-specific tariffs remain
    /// separate, while all audited cargo feeds one shared resource history.
    /// A zero-load opening quote is the fixed-freight control. No new
    /// routes or settlement are published; capital and census stay frozen.</summary>
    public static IReadOnlyList<FoundationRiverCongestionShadowCycle> EvaluateLaggedCongestion(
        WorldState snapshot, WorldGenerationResult world,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography geography,
        FoundationGameplayEconomicConfiguration policy,
        FoundationCanonicalRiverCapacityPreview potential,
        FoundationLogisticsSensitivityReferences sensitivity,
        int cycles, uint smoothingDenominator)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(potential);
        if (cycles <= 0 || smoothingDenominator == 0)
            throw new ArgumentOutOfRangeException(nameof(cycles));
        var before = new CanonicalWorldStateHasher().Compute(snapshot);
        var market = FoundationPhysicalCommodityDemandProjector.Project(snapshot.Workers, policy.Settlement.Demand);
        var cargo = policy.Settlement.Cargo;
        var taxes = policy.Settlement.TaxRates.ToDictionary(t => t.Civilization, t => t.GrossRevenueBasisPoints);
        if (!market.Commodities.SequenceEqual(cargo.Commodities) ||
            !taxes.Keys.ToHashSet().SetEquals(snapshot.Civilizations.Civilizations) ||
            taxes.Values.Any(t => t > Basis))
            throw new InvalidOperationException("Invalid common market policy.");
        var sellers = market.SupplyLots.Select(l => l.Owner).Distinct().OrderBy(x => x.Value).ToArray();
        if (sellers.Length == 0)
            throw new InvalidOperationException("Congestion experiment requires actual supply.");
        var baseGraphs = new Dictionary<CivilizationId, FoundationSpillMixedFreightPreview>();
        IReadOnlyList<FoundationLogisticsResourceProfile>? profiles = null;
        foreach (var seller in sellers)
        {
            var entry = FoundationLogisticsResourceCongestionPreview.FromSnapshot(
                potential, snapshot, world, incidence, geography,
                policy.OperatingTransport, policy.MonetaryConstruction, seller, sensitivity);
            if (profiles is not null && !profiles.SequenceEqual(entry.Profiles))
                throw new InvalidOperationException("Physical resource profiles cannot vary by seller.");
            profiles ??= entry.Profiles;
            baseGraphs.Add(seller, entry.Graph);
        }
        var shared = profiles!;
        var empty = Array.Empty<FoundationLogisticsResourceLoad>();
        IReadOnlyList<FoundationLogisticsResourceQuote> opening =
            FoundationLogisticsResourceCongestionPreview.Next(shared, empty, smoothingDenominator);
        var previousLoads = new Dictionary<FoundationLogisticsResourceKey, ulong>();
        var result = new List<FoundationRiverCongestionShadowCycle>();
        for (int index = 0; index < cycles; index++)
        {
            // Reprice only from the original graph, never from an already
            // surcharged graph. The allocator sees a frozen quote throughout.
            var graphs = index == 0 ? baseGraphs : baseGraphs.ToDictionary(
                g => g.Key, g => g.Value.WithResourceCongestion(potential, opening));
            var arm = Allocate(market, cargo, taxes, graphs, true,
                policy.Settlement.UseBoundedSafeProgressiveRoutes);
            if (arm.SoldGoodsMicro != market.TotalActiveCapacityMicroPerTurn ||
                arm.GrossScaled != arm.FreightScaled + arm.TreasuryCreditScaled ||
                arm.RouteAudits.Any(a => a.CargoUnitCode != cargo.CargoUnitCode))
                throw new InvalidOperationException("Congestion shadow reconciliation failed.");
            // All seller graphs were built from the same snapshot and share
            // the same physical resource profiles. The load projector checks
            // directed adjacency, not tariff or quote.
            var loads = FoundationLogisticsResourceLoadPreview.Project(
                potential, baseGraphs[sellers[0]], arm.RouteAudits.SelectMany(a => a.Loads));
            var next = FoundationLogisticsResourceCongestionPreview.Next(
                shared, loads, smoothingDenominator, opening);
            var currentLoads = loads.ToDictionary(l => l.Resource, l => l.CargoMicro);
            int changed = currentLoads.Keys.Union(previousLoads.Keys)
                .Count(k => currentLoads.GetValueOrDefault(k) != previousLoads.GetValueOrDefault(k));
            result.Add(new(index + 1, arm, loads, opening, next, changed));
            previousLoads = currentLoads;
            opening = next;
        }
        if (new CanonicalWorldStateHasher().Compute(snapshot) != before)
            throw new InvalidOperationException("Congestion research modified the snapshot.");
        return Array.AsReadOnly(result.ToArray());
    }

    private static FoundationRiverShadowComparison CompareInputs(WorldState snapshot,
        WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography, FoundationGameplayEconomicConfiguration policy,
        FoundationPhysicalCommodityMarketInputs market, uint crossingMultiplier)
    {
        var cargo = policy.Settlement.Cargo;
        var taxes = policy.Settlement.TaxRates.ToDictionary(t => t.Civilization, t => t.GrossRevenueBasisPoints);
        if (!market.Commodities.SequenceEqual(cargo.Commodities) ||
            !taxes.Keys.ToHashSet().SetEquals(snapshot.Civilizations.Civilizations) ||
            taxes.Values.Any(t => t > Basis))
            throw new InvalidOperationException("Invalid common market/cargo/tax policy.");
        var sellers = market.SupplyLots.Select(l => l.Owner).Distinct().OrderBy(x => x.Value).ToArray();
        var before = new CanonicalWorldStateHasher().Compute(snapshot);
        FoundationRiverShadowArm Run(bool hydro)
        {
            var graphs = sellers.ToDictionary(s => s, s => FoundationSpillMixedFreightPreview.FromSnapshot(
                snapshot, world, incidence, geography, policy.OperatingTransport, policy.MonetaryConstruction,
                s, crossingMultiplier, includeHydrology: hydro));
            return Allocate(market, cargo, taxes, graphs, hydro);
        }
        var a = Run(false);
        var b = Run(true);
        if (a.SoldGoodsMicro != b.SoldGoodsMicro || a.SoldGoodsMicro != market.TotalActiveCapacityMicroPerTurn ||
            new CanonicalWorldStateHasher().Compute(snapshot) != before)
            throw new InvalidOperationException("Paired research lost output or modified state.");
        return new(a,b);
    }

    // Single-arm entry for the explicit journal integration. No second
    // allocation or comparison is required to settle a selected graph.
    internal static FoundationRiverShadowArm EvaluateMixedInputs(WorldState freightSource,
        WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography, FoundationGameplayEconomicConfiguration policy,
        FoundationPhysicalCommodityMarketInputs market,
        FoundationLogisticsCongestionResearchPolicy? congestion = null)
    {
        if (congestion?.MaritimeAutonomy is not null)
            throw new InvalidOperationException("Configured autonomy requires nonlinear market evidence.");
        return EvaluateMixedInputsCore(freightSource, world, incidence, geography, policy, market,
            congestion, null);
    }

    /// <summary>Detached complete market allocation, with no journal or treasury
    /// publication. Uses exactly the same frozen graph and allocator as the mixed
    /// market, but a separately audited nonlinear aquatic service price.</summary>
    public static FoundationRiverShadowArm EvaluateAutonomyCandidate(WorldState freightSource,
        WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography, FoundationGameplayEconomicConfiguration policy,
        FoundationPhysicalCommodityMarketInputs market, ulong referenceAutonomyHalfEdges,
        FoundationMaritimeAutonomyLaw law, FoundationLogisticsCongestionResearchPolicy? congestion = null)
    {
        ArgumentNullException.ThrowIfNull(freightSource);
        if (congestion?.MaritimeAutonomy is { } configured &&
            (configured.ReferenceAutonomyHalfEdges != referenceAutonomyHalfEdges || configured.Law != law))
            throw new InvalidOperationException("Autonomy candidate differs from configured policy.");
        _ = FoundationMaritimeAutonomyPreview.Quote(
            policy.OperatingTransport.Sea.FreePhysicalCostMicroPerWholeCargoUnit, 0,
            referenceAutonomyHalfEdges, FoundationMaritimeAutonomyPreview.CapabilityScale, law);
        var hash = new CanonicalWorldStateHasher().Compute(freightSource);
        var arm = EvaluateMixedInputsCore(freightSource, world, incidence, geography, policy, market,
            congestion, (referenceAutonomyHalfEdges, law));
        if (new CanonicalWorldStateHasher().Compute(freightSource) != hash)
            throw new InvalidOperationException("Autonomy candidate changed frozen state.");
        return arm;
    }

    /// <summary>R247K detached matched primitive census. The two arms
    /// share the research natural rates and market inputs; only longitudinal
    /// river eligibility and associated water quotes differ. Never publishes
    /// an authoritative market, and rejects titled primitive graphs.</summary>
    internal static FoundationRiverShadowComparison ComparePrimitiveProceduralResearch(
        WorldState snapshot, WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography, FoundationGameplayEconomicConfiguration policy,
        FoundationPhysicalCommodityMarketInputs market, Func<StrategicEdgeId,ulong> groundRate,
        Func<FoundationAquaticBankAccess,ulong> shoreRate, ulong referenceAutonomyHalfEdges,
        FoundationMaritimeAutonomyLaw law)
    {
        var hash = new CanonicalWorldStateHasher().Compute(snapshot);
        var cargo = policy.Settlement.Cargo;
        var taxes = policy.Settlement.TaxRates.ToDictionary(t => t.Civilization,t => t.GrossRevenueBasisPoints);
        if (!market.Commodities.SequenceEqual(cargo.Commodities) ||
            !taxes.Keys.ToHashSet().SetEquals(snapshot.Civilizations.Civilizations) ||
            taxes.Values.Any(t => t > Basis))
            throw new InvalidOperationException("Invalid matched primitive market policy.");
        var sellers = market.SupplyLots.Select(l => l.Owner).Distinct().OrderBy(c => c.Value).ToArray();
        if (sellers.Length == 0) throw new InvalidOperationException("Primitive market research requires actual supply.");
        var control = sellers.ToDictionary(s => s, s =>
            FoundationSpillMixedFreightPreview.FromSnapshot(snapshot,world,incidence,geography,
                policy.OperatingTransport,policy.MonetaryConstruction,s)
                .WithPrimitiveNaturalResearchRates(groundRate,shoreRate));
        var procedural = control.ToDictionary(g => g.Key,g =>
            g.Value.WithProceduralNavigationResearch(world,incidence,geography,
                policy.OperatingTransport,policy.MonetaryConstruction,shoreRate));
        FoundationRiverShadowArm Run(Dictionary<CivilizationId,FoundationSpillMixedFreightPreview> graphs,
            bool expanded)
        {
            var indices = graphs.ToDictionary(g => g.Key,g => new FoundationMaritimeLegIndex(
                g.Value,snapshot,policy.OperatingTransport.Sea.FreePhysicalCostMicroPerWholeCargoUnit,
                referenceAutonomyHalfEdges,law,true));
            var arm = Allocate(market,cargo,taxes,graphs,true,policy.Settlement.UseBoundedSafeProgressiveRoutes,indices);
            if (arm.RouteAudits.Count != graphs.Count ||
                !arm.RouteAudits.Select(a => a.Seller).ToHashSet().SetEquals(graphs.Keys) ||
                arm.RouteAudits.Any(a => a.CargoUnitCode != cargo.CargoUnitCode))
                throw new InvalidOperationException("Incomplete primitive seller audit.");
            var directed = arm.RouteAudits.SelectMany(a => a.Loads);
            var representative = graphs[sellers[0]];
            var loads = expanded
                ? FoundationLogisticsResourceLoadPreview.ProjectProceduralResearch(representative,directed)
                : FoundationLogisticsResourceLoadPreview.ProjectAuditedGraph(representative,directed);
            return arm with { AuditedResourceLoads = loads };
        }
        var a = Run(control,false);
        var b = Run(procedural,true);
        if (a.SoldGoodsMicro != market.TotalActiveCapacityMicroPerTurn ||
            b.SoldGoodsMicro != a.SoldGoodsMicro ||
            new CanonicalWorldStateHasher().Compute(snapshot) != hash)
            throw new InvalidOperationException("Primitive market lost output or changed signed state.");
        return new(a,b);
    }

    // R247N: same frozen primitive census and base graph for each cycle.
    // The two independent arms differ only by consolidation activation.
    // Closing loads are actual allocated and audited traversals; they can
    // affect only the next opening, not the current market.
    internal static IReadOnlyList<FoundationConsolidationShadowCycle> EvaluatePrimitiveConsolidationResearch(
        WorldState snapshot, WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography, FoundationGameplayEconomicConfiguration policy,
        FoundationPhysicalCommodityMarketInputs market, Func<StrategicEdgeId,ulong> groundRate,
        Func<FoundationAquaticBankAccess,ulong> shoreRate, ulong referenceAutonomyHalfEdges,
        FoundationMaritimeAutonomyLaw law, FoundationLogisticsSensitivityReferences sensitivity,
        long referenceFlow, ulong referenceCargo, ulong seaLearningCargo, int cycles,
        uint congestionDenominator, uint consolidationDenominator, uint groundPenaltyMicro,
        IReadOnlyDictionary<FoundationUseConsolidationKey,uint>? initialMemory = null,
        IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>? initialCongestion = null,
        IReadOnlyDictionary<FoundationUseConsolidationKey,ulong>? initialLoads = null)
    {
        if (cycles <= 0 || congestionDenominator == 0 || consolidationDenominator == 0)
            throw new ArgumentOutOfRangeException(nameof(cycles));
        var before = new CanonicalWorldStateHasher().Compute(snapshot);
        var cargo = policy.Settlement.Cargo;
        var taxes = policy.Settlement.TaxRates.ToDictionary(t => t.Civilization,t => t.GrossRevenueBasisPoints);
        if (!market.Commodities.SequenceEqual(cargo.Commodities) ||
            !taxes.Keys.ToHashSet().SetEquals(snapshot.Civilizations.Civilizations) || taxes.Values.Any(t => t > Basis))
            throw new InvalidOperationException("Invalid temporal research policy.");
        var sellers = market.SupplyLots.Select(l => l.Owner).Distinct().OrderBy(c => c.Value).ToArray();
        FoundationSpillMixedFreightPreview Build(CivilizationId seller) =>
            FoundationSpillMixedFreightPreview.FromSnapshot(snapshot,world,incidence,geography,
                policy.OperatingTransport,policy.MonetaryConstruction,seller)
                .WithPrimitiveNaturalResearchRates(groundRate,shoreRate)
                .WithProceduralNavigationResearch(world,incidence,geography,
                    policy.OperatingTransport,policy.MonetaryConstruction,shoreRate);
        var baseGraphs = sellers.ToDictionary(s => s,Build);
        // A production-free turn still has physical resources and must age history.
        var representative = sellers.Length == 0
            ? Build(snapshot.Civilizations.Civilizations.OrderBy(c => c.Value).First())
            : baseGraphs[sellers[0]];
        var profiles = FoundationLogisticsResourceCongestionPreview.ProfilesFromAuditedGraph(
            representative,snapshot,sensitivity,referenceFlow,referenceCargo);
        foreach (var graph in baseGraphs.Values)
            if (!profiles.SequenceEqual(FoundationLogisticsResourceCongestionPreview.ProfilesFromAuditedGraph(
                graph,snapshot,sensitivity,referenceFlow,referenceCargo)))
                throw new InvalidOperationException("Research resource profiles differ by seller.");
        var references = FoundationUniversalUseConsolidationPreview.References(representative,profiles,seaLearningCargo);
        IReadOnlyDictionary<FoundationUseConsolidationKey,uint> memory =
            new Dictionary<FoundationUseConsolidationKey,uint>(initialMemory ??
                new Dictionary<FoundationUseConsolidationKey,uint>());
        IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)> opening =
            new Dictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>(initialCongestion ??
                new Dictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>());
        IReadOnlyDictionary<FoundationUseConsolidationKey,ulong> previousLoads =
            new Dictionary<FoundationUseConsolidationKey,ulong>(initialLoads ??
                new Dictionary<FoundationUseConsolidationKey,ulong>());
        var finiteKeys = profiles.Select(p => p.Resource).ToHashSet();
        if (memory.Keys.Any(k => !references.ContainsKey(k)) ||
            memory.Values.Any(p => p >= FoundationGroundUseConsolidationPreview.ShareScale) ||
            (groundPenaltyMicro == 0 && memory.Count != 0) ||
            opening.Keys.Any(k => !finiteKeys.Contains(k)) ||
            previousLoads.Keys.Any(k => !references.ContainsKey(k)))
            throw new ArgumentException("Invalid detached opening logistics history.");
        var result = new List<FoundationConsolidationShadowCycle>();
        for (int cycle = 1; cycle <= cycles; cycle++)
        {
            var graphs = baseGraphs.ToDictionary(g => g.Key,g =>
                g.Value.WithUniversalConsolidationResearch(profiles,memory,opening,groundPenaltyMicro,referenceFlow,referenceCargo));
            var indices = graphs.ToDictionary(g => g.Key,g => new FoundationMaritimeLegIndex(g.Value,snapshot,
                policy.OperatingTransport.Sea.FreePhysicalCostMicroPerWholeCargoUnit,
                referenceAutonomyHalfEdges,law,true,allowSeaConsolidation:true));
            var arm = Allocate(market,cargo,taxes,graphs,true,policy.Settlement.UseBoundedSafeProgressiveRoutes,indices);
            if (arm.SoldGoodsMicro != market.TotalActiveCapacityMicroPerTurn ||
                arm.GrossScaled != arm.FreightScaled+arm.TreasuryCreditScaled ||
                arm.RouteAudits.Count != graphs.Count ||
                !arm.RouteAudits.Select(a => a.Seller).ToHashSet().SetEquals(graphs.Keys) ||
                arm.RouteAudits.Any(a => a.CargoUnitCode != cargo.CargoUnitCode))
                throw new InvalidOperationException("Temporal market reconciliation failed.");
            var directed = arm.RouteAudits.SelectMany(a => a.Loads).ToArray();
            var finite = FoundationLogisticsResourceLoadPreview.ProjectProceduralResearch(representative,directed);
            var actual = FoundationUniversalUseConsolidationPreview.Project(representative,directed);
            var next = FoundationLogisticsResourceCongestionPreview.NextSparse(profiles,finite,congestionDenominator,opening)
                .Where(q => q.ForwardNextSurchargeHalfMicro != 0 || q.ReverseNextSurchargeHalfMicro != 0)
                .ToDictionary(q => q.Profile.Resource,q => (q.ForwardNextSurchargeHalfMicro,q.ReverseNextSurchargeHalfMicro));
            // Disabled control has no memory publication; both arms still
            // project the same kinds of actual traversal for churn metrics.
            var nextMemory = groundPenaltyMicro == 0 ? memory :
                FoundationUniversalUseConsolidationPreview.Next(references,actual,memory,consolidationDenominator);
            var changed = previousLoads.Keys.Union(actual.Keys)
                .Where(k => previousLoads.GetValueOrDefault(k) != actual.GetValueOrDefault(k)).ToArray();
            var churn = changed.Aggregate(BigInteger.Zero,(sum,k) => sum +
                BigInteger.Abs(new BigInteger(actual.GetValueOrDefault(k))-previousLoads.GetValueOrDefault(k)));
            result.Add(new(cycle,arm with { AuditedResourceLoads = finite },actual,memory,nextMemory,
                opening,next,changed.Length,churn));
            memory = nextMemory;
            opening = next;
            previousLoads = actual;
        }
        if (new CanonicalWorldStateHasher().Compute(snapshot) != before)
            throw new InvalidOperationException("Temporal research changed signed state.");
        return Array.AsReadOnly(result.ToArray());
    }

    // R247P: one native worker-time market close. Explicit prior history
    // permits a new temporal input each turn; no canonical publication.
    internal static FoundationConsolidationShadowCycle EvaluateTemporalConsolidationResearch(
        WorldState snapshot, WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography, FoundationGameplayEconomicConfiguration policy,
        FoundationTemporalEconomicTurnInputs temporal, Func<StrategicEdgeId,ulong> groundRate,
        Func<FoundationAquaticBankAccess,ulong> shoreRate, ulong referenceAutonomyHalfEdges,
        FoundationMaritimeAutonomyLaw law, FoundationLogisticsSensitivityReferences sensitivity,
        long referenceFlow, ulong referenceCargo, ulong seaLearningCargo,
        uint congestionDenominator, uint consolidationDenominator, uint groundPenaltyMicro,
        FoundationConsolidationShadowCycle? prior = null,
        FoundationInventoryDemandProjector? inventory = null)
    {
        var demand = inventory is null ? Array.Empty<FoundationPhysicalPresenceDemand>() : inventory.Project(snapshot);
        var market = FoundationTemporalNativeMarketInputs.FromTemporal(snapshot,temporal,
            policy.Settlement.Demand,demand);
        var closed = EvaluatePrimitiveConsolidationResearch(snapshot,world,incidence,geography,policy,
            market,groundRate,shoreRate,referenceAutonomyHalfEdges,law,sensitivity,referenceFlow,
            referenceCargo,seaLearningCargo,1,congestionDenominator,consolidationDenominator,
            groundPenaltyMicro,prior?.NextMemory,prior?.NextCongestion,prior?.Loads).Single();
        if (closed.Market.SoldGoodsMicro != temporal.TotalProductionMicro)
            throw new InvalidOperationException("Detached temporal close lost native production.");
        return closed with { Cycle = checked((prior?.Cycle ?? 0) + 1) };
    }

    private static FoundationRiverShadowArm EvaluateMixedInputsCore(WorldState freightSource,
        WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography, FoundationGameplayEconomicConfiguration policy,
        FoundationPhysicalCommodityMarketInputs market, FoundationLogisticsCongestionResearchPolicy? congestion,
        (ulong ReferenceAutonomy, FoundationMaritimeAutonomyLaw Law)? autonomy)
    {
        var cargo = policy.Settlement.Cargo;
        var taxes = policy.Settlement.TaxRates.ToDictionary(t => t.Civilization, t => t.GrossRevenueBasisPoints);
        if (!market.Commodities.SequenceEqual(cargo.Commodities) ||
            !taxes.Keys.ToHashSet().SetEquals(freightSource.Civilizations.Civilizations) ||
            taxes.Values.Any(t => t > Basis))
            throw new InvalidOperationException("Invalid mixed market policy.");
        var graphs = market.SupplyLots.Select(l => l.Owner).Distinct().OrderBy(c => c.Value)
            .ToDictionary(s => s, s =>
            {
                using var measurement = FoundationTurnProfiler.Measure("market_graph_build");
                return FoundationSpillMixedFreightPreview.FromSnapshot(
                    freightSource, world, incidence, geography, policy.OperatingTransport, policy.MonetaryConstruction, s,
                    proceduralRiverNavigation: congestion?.ProceduralRiverNavigation == true,
                    progressiveNaturalCosts: congestion?.ProgressiveNaturalCosts == true,
                     reducedTransferCosts: congestion?.ReducedTransferCosts == true);
            });
        IReadOnlyList<FoundationLogisticsResourceProfile>? profiles = null;
        IReadOnlyDictionary<ulong, ulong>? groundCapacities = null;
        FoundationSpillMixedFreightPreview? universalBase = null;
        IReadOnlyDictionary<FoundationUseConsolidationKey,ulong>? universalReferences = null;
        if (congestion is not null)
        {
            using var measurement = FoundationTurnProfiler.Measure("market_congestion_profiles");
            // Even an empty production cycle must decay prior surcharges.
            var graph = graphs.Count == 0
                ? FoundationSpillMixedFreightPreview.FromSnapshot(freightSource, world, incidence,
                    geography, policy.OperatingTransport, policy.MonetaryConstruction,
                    freightSource.Civilizations.Civilizations.OrderBy(c => c.Value).First(),
                    proceduralRiverNavigation: congestion.ProceduralRiverNavigation,
                    progressiveNaturalCosts: congestion.ProgressiveNaturalCosts,
                     reducedTransferCosts: congestion.ReducedTransferCosts)
                : graphs.OrderBy(g => g.Key.Value).First().Value;
            profiles = FoundationLogisticsResourceCongestionPreview.ProfilesFromAuditedGraph(
                graph, freightSource, congestion.Sensitivity,
                congestion.RiverReferenceFlowRaw, congestion.RiverReferenceCargoMicro,
                includeRiverHalfReaches: !congestion.ExcludeLongitudinalRiverCongestion);
            if (congestion.UniversalConsolidation is { } u)
            {
                universalBase = graph;
                universalReferences = FoundationUniversalUseConsolidationPreview.References(graph,profiles,u.SeaLearningCargoMicro);
            }
            if (congestion.GroundConsolidation is not null)
            {
                // Only actual land-to-land ground links, including transverse
                // river crossings; exclude ice travel, ports and navigation.
                groundCapacities = graph.Links.Where(l =>
                    l.Kind == FoundationMixedFreightLinkKind.Ground &&
                    l.A.Kind == FoundationMixedLocationKind.GroundTile &&
                    l.B.Kind == FoundationMixedLocationKind.GroundTile &&
                    geography.SurfaceAtIndex(checked((int)l.A.Ordinal - 1)) == FoundationFineSurfaceKind.Land &&
                    geography.SurfaceAtIndex(checked((int)l.B.Ordinal - 1)) == FoundationFineSurfaceKind.Land)
                    .ToDictionary(l => l.GroundEdge!.Value.Value, l => l.ReferenceCargoMicro);
            }
        }
        if (congestion is not null)
        {
            using var measurement = FoundationTurnProfiler.Measure("market_logistics_repricing");
            _ = FoundationSettledLogisticsCongestion.RequireOpeningPolicy(freightSource.Treasury, congestion);
            var sparse = (congestion.ApplyToMarket
                ? FoundationSettledLogisticsCongestion.Read(freightSource.Treasury) : null) ??
                new Dictionary<FoundationLogisticsResourceKey, (ulong Forward, ulong Reverse)>();
            Dictionary<ulong, ulong>? virginAdditions = null;
            if (congestion.GroundConsolidation is { } ground)
            {
                var prior = FoundationSettledLogisticsCongestion.ReadGround(freightSource.Treasury) ??
                    new Dictionary<ulong, uint>();
                if (prior.Keys.Any(k => !groundCapacities!.ContainsKey(k)))
                    throw new InvalidOperationException("Unknown opening consolidation resource.");
                virginAdditions = profiles!.Where(p =>
                    p.Resource.Kind == FoundationLogisticsResourceKind.GroundCrossing &&
                    groundCapacities!.ContainsKey(p.Resource.Primary))
                    .ToDictionary(p => p.Resource.Primary, p => checked(
                        FoundationGroundUseConsolidationPreview.Quote(p.ForwardFreeHalfMicro,
                            ground.VirginPenaltyMicro, prior.GetValueOrDefault(p.Resource.Primary,
                                FoundationGroundUseConsolidationPreview.ShareScale)) - p.ForwardFreeHalfMicro));
            }
            if (congestion.UniversalConsolidation is { } universal)
            {
                var prior = FoundationSettledLogisticsCongestion.ReadUniversal(freightSource.Treasury) ??
                    new Dictionary<FoundationUseConsolidationKey,uint>();
                if (prior.Keys.Any(k => !universalReferences!.ContainsKey(k)))
                    throw new InvalidOperationException("Unknown opening universal consolidation resource.");
                graphs = graphs.ToDictionary(g => g.Key,g => g.Value.WithUniversalConsolidationResearch(
                    profiles!,prior,sparse,universal.VirginPenaltyMicro,congestion.RiverReferenceFlowRaw,
                    congestion.RiverReferenceCargoMicro));
            }
            else if (sparse.Count > 0 || virginAdditions is not null)
            {
                // Same original free-flow graph and one additive repricing.
                // No feedback of virgin penalty into the congestion formula.
                graphs = graphs.ToDictionary(g => g.Key, g => g.Value.WithOpeningCongestion(
                    profiles!, sparse, congestion.RiverReferenceFlowRaw, congestion.RiverReferenceCargoMicro,
                    virginAdditions, includeRiverHalfReaches: !congestion.ExcludeLongitudinalRiverCongestion));
            }
        }
        var indices = autonomy is { } settings ? graphs.ToDictionary(g => g.Key, g =>
        {
            using var measurement = FoundationTurnProfiler.Measure("market_autonomy_index");
            return new FoundationMaritimeLegIndex(g.Value, freightSource,
                policy.OperatingTransport.Sea.FreePhysicalCostMicroPerWholeCargoUnit,
                settings.ReferenceAutonomy, settings.Law, includeRiverNavigation: true,
                allowSeaConsolidation: congestion?.UniversalConsolidation is not null);
        }) : null;
        var arm = Allocate(market, cargo, taxes, graphs, true,
            policy.Settlement.UseBoundedSafeProgressiveRoutes, indices);
        if (!arm.RouteAudits.Select(a => a.Seller).ToHashSet().SetEquals(graphs.Keys) ||
            arm.RouteAudits.Count != graphs.Count ||
            arm.RouteAudits.Any(a => a.CargoUnitCode != cargo.CargoUnitCode))
            throw new InvalidOperationException("Mixed resource evidence requires complete seller audits.");
        // Each seller's deliveries were already validated by Allocate.
        // Physical adjacency is common across these snapshot graphs; only
        // seller-specific tariffs differ. Project each traversal exactly once.
        using var resourceMeasurement = FoundationTurnProfiler.Measure("market_resource_projection");
        var loads = graphs.Count == 0 ? Array.Empty<FoundationLogisticsResourceLoad>() :
            congestion?.ProceduralRiverNavigation == true
            ? FoundationLogisticsResourceLoadPreview.ProjectProceduralResearch(
                graphs.OrderBy(g => g.Key.Value).First().Value,arm.RouteAudits.SelectMany(a => a.Loads))
            : FoundationLogisticsResourceLoadPreview.ProjectAuditedGraph(
                graphs.OrderBy(g => g.Key.Value).First().Value,
                arm.RouteAudits.SelectMany(a => a.Loads),
                includeRiverHalfReaches: congestion?.ExcludeLongitudinalRiverCongestion != true);
        return arm with { AuditedResourceLoads = loads, AuditedResourceProfiles = profiles,
            AuditedGroundCapacities = groundCapacities,
            AuditedUniversalReferences = universalReferences,
            AuditedUniversalLoads = universalBase is null ? null :
                FoundationUniversalUseConsolidationPreview.Project(universalBase,arm.RouteAudits.SelectMany(a => a.Loads)),
            AuditedOpeningGraphs = indices is not null || congestion?.ApplyToMarket == true ||
                congestion?.GroundConsolidation is not null ? graphs : null,
            AuditedAutonomyIndices = indices };
    }

    /// <summary>Detached SUEF graph adapter to the native multi-lot
    /// allocator. No signed temporal input or treasury authority implied.
    /// The established allocation, pricing and receipt accounting remain
    /// the single implementation for both graph families.</summary>
    internal static FoundationRiverShadowArm EvaluateSuefCandidate(
        FoundationPhysicalCommodityMarketInputs market, FoundationCommodityCargoConversionPolicy cargo,
        IReadOnlyDictionary<CivilizationId,uint> taxes,
        IReadOnlyDictionary<CivilizationId,SuefFrozenMixedFreight> graphs)
        => EvaluateSuefCore(market,cargo,taxes,graphs,null);

    internal static FoundationRiverShadowArm EvaluateSuefAutonomy(
        FoundationPhysicalCommodityMarketInputs market,FoundationCommodityCargoConversionPolicy cargo,
        IReadOnlyDictionary<CivilizationId,uint> taxes,
        IReadOnlyDictionary<CivilizationId,SuefAutonomyOpening> openings)
    {
        ArgumentNullException.ThrowIfNull(openings);
        return EvaluateSuefCore(market,cargo,taxes,openings.ToDictionary(p=>p.Key,p=>p.Value.Graph),openings);
    }

    /// <summary>Only registered frozen coastal openings may enter the
    /// allocator. Geometry remains a projection; the independent segmented
    /// audit supplies all money and stationary operation receipts.</summary>
    internal static FoundationRiverShadowArm EvaluateSuefCoastalScales(
        FoundationPhysicalCommodityMarketInputs market,FoundationCommodityCargoConversionPolicy cargo,
        IReadOnlyDictionary<CivilizationId,uint> taxes,
        IReadOnlyDictionary<CivilizationId,SuefCoastalScaleOpening> openings)
    {
        ArgumentNullException.ThrowIfNull(openings);
        if (openings.Any(p=>p.Value is null || !p.Value.HistoryBound || p.Key!=p.Value.Autonomy.Graph.Seller))
            throw new ArgumentException("Market requires registered seller coastal openings.",nameof(openings));
        var autonomy=openings.ToDictionary(p=>p.Key,p=>p.Value.Autonomy);
        return EvaluateSuefCore(market,cargo,taxes,autonomy.ToDictionary(p=>p.Key,p=>p.Value.Graph),autonomy,openings);
    }

    internal static FoundationRiverShadowArm EvaluateSuefExact(
        FoundationPhysicalCommodityMarketInputs market,FoundationCommodityCargoConversionPolicy cargo,
        IReadOnlyDictionary<CivilizationId,uint> taxes,
        IReadOnlyDictionary<CivilizationId,SuefExactAutonomyOpening> openings,
        FoundationProvinceAllocationDiagnostic? provinceDiagnostic=null,bool referenceGlobalTargets=false,bool referenceExactWitness=false,bool referenceFreshWorkspace=false,bool referenceAuditStorage=false)
    {
        ArgumentNullException.ThrowIfNull(openings);
        if(openings.Any(p=>p.Value is null||p.Key!=p.Value.Graph.Seller))
            throw new ArgumentException("Exact market requires registered seller openings.");
        return EvaluateSuefCore(market,cargo,taxes,openings.ToDictionary(p=>p.Key,p=>p.Value.Graph),null,
            exact:openings,provinceDiagnostic:provinceDiagnostic,referenceGlobalTargets:referenceGlobalTargets,referenceExactWitness:referenceExactWitness,referenceFreshWorkspace:referenceFreshWorkspace,referenceAuditStorage:referenceAuditStorage);
    }

    private static FoundationRiverShadowArm EvaluateSuefCore(
        FoundationPhysicalCommodityMarketInputs market,FoundationCommodityCargoConversionPolicy cargo,
        IReadOnlyDictionary<CivilizationId,uint> taxes,
        IReadOnlyDictionary<CivilizationId,SuefFrozenMixedFreight> graphs,
        IReadOnlyDictionary<CivilizationId,SuefAutonomyOpening>? openings,
        IReadOnlyDictionary<CivilizationId,SuefCoastalScaleOpening>? scales=null,
        IReadOnlyDictionary<CivilizationId,SuefExactAutonomyOpening>? exact=null,
        FoundationProvinceAllocationDiagnostic? provinceDiagnostic=null,bool referenceGlobalTargets=false,bool referenceExactWitness=false,bool referenceFreshWorkspace=false,bool referenceAuditStorage=false)
    {
        ArgumentNullException.ThrowIfNull(market);
        ArgumentNullException.ThrowIfNull(cargo);
        ArgumentNullException.ThrowIfNull(taxes);
        ArgumentNullException.ThrowIfNull(graphs);
        var sellers = market.SupplyLots.Select(l => l.Owner).ToHashSet();
        if (!market.Commodities.SequenceEqual(cargo.Commodities) ||
            (scales is null&&exact is null ? !sellers.SetEquals(graphs.Keys) : !sellers.IsSubsetOf(graphs.Keys)) ||
            graphs.Keys.Any(s => !taxes.ContainsKey(s)) ||
            taxes.Any(p => !p.Key.IsValid || p.Value > Basis) ||
            graphs.Any(p => p.Key != p.Value.Seller) ||
            graphs.Values.Select(g=>(g.RecomposedBinding,
                Native:g.RecomposedBinding is null?g.Identity:null)).Distinct().Count()>1)
            throw new ArgumentException("Inconsistent detached mixed market inputs.");
        if (graphs.Count > 0)
        {
            var graph=graphs.Values.First();
            var parameters=graph.PhysicalParameters;
            ulong count=graph.RecomposedBinding is null?(ulong)graph.Identity.TileCount:parameters.StrategicCellCount;
            if (market.SupplyLots.Select(l => l.Tile).Concat(market.MarketDemand.Select(d => d.Tile))
                .Any(t => !t.IsValid || t.FineGoldbergParameters != parameters ||
                    t.FineStrategicCellId.Value > count))
                throw new ArgumentException("Market tile outside the prepared physical domain.");
        }
        return Allocate(market,cargo,taxes,new Dictionary<CivilizationId,FoundationSpillMixedFreightPreview>(),
            true,useBoundedSafeRoutes:true,suef:graphs,suefAutonomy:openings,suefScales:scales,suefExact:exact,
            provinceDiagnostic:provinceDiagnostic,referenceGlobalTargets:referenceGlobalTargets,referenceExactWitness:referenceExactWitness,referenceFreshWorkspace:referenceFreshWorkspace,referenceAuditStorage:referenceAuditStorage);
    }

    private static FoundationRiverShadowArm Allocate(FoundationPhysicalCommodityMarketInputs market,
        FoundationCommodityCargoConversionPolicy cargo, IReadOnlyDictionary<CivilizationId,uint> taxes,
        IReadOnlyDictionary<CivilizationId,FoundationSpillMixedFreightPreview> graphs, bool hydro,
        bool useBoundedSafeRoutes = false,
        IReadOnlyDictionary<CivilizationId, FoundationMaritimeLegIndex>? indices = null,
        IReadOnlyDictionary<CivilizationId,SuefFrozenMixedFreight>? suef = null,
        IReadOnlyDictionary<CivilizationId,SuefAutonomyOpening>? suefAutonomy = null,
        IReadOnlyDictionary<CivilizationId,SuefCoastalScaleOpening>? suefScales = null,
        IReadOnlyDictionary<CivilizationId,SuefExactAutonomyOpening>? suefExact=null,
        FoundationProvinceAllocationDiagnostic? provinceDiagnostic=null,bool referenceGlobalTargets=false,bool referenceExactWitness=false,bool referenceFreshWorkspace=false,bool referenceAuditStorage=false)
    {
        if(provinceDiagnostic is not null&&suefExact is null)
            throw new ArgumentException("Provincial diagnostic requires detached exact seller openings.");
        var pooled=provinceDiagnostic?.PooledPrices==true?provinceDiagnostic.BeginPools(market,suefExact!):null;
        var diagnosticComponents=provinceDiagnostic is null||pooled is not null?null:
            suefExact!.ToDictionary(p=>p.Key,p=>provinceDiagnostic.Components(p.Value.Graph));
        using var allocationMeasurement = FoundationTurnProfiler.Measure("market_allocate_total");
        var direct = indices?.ToDictionary(g => g.Key, g => new FoundationDirectAutonomyRoutePreview(g.Value));
        var exactSearch=suefExact?.ToDictionary(p=>p.Key,p=>p.Value.CreateSearch());
        MarketRoute? FindLinear(CivilizationId seller, PhysicalTacticalTileId from, PhysicalTacticalTileId to)
        {
            using var measurement = FoundationTurnProfiler.Measure("market_route_search");
            var legacy = graphs[seller].FindRoute(Ground(from), Ground(to));
            return legacy is null ? null : new MarketRoute(legacy);
        }
        MarketRoute? Materialize(CivilizationId seller, FoundationDirectAutonomySearchResult? result)
        {
            if (result is null) return null;
            var links = new List<FoundationSpillMixedLink>();
            foreach (var step in result.Route.Steps)
            {
                if (step.GroundLink is { } ground) links.Add(ground);
                else if (step.MaritimeLeg is { } leg)
                {
                    links.Add(suefAutonomy is null ? indices![seller].Terminal(leg.Origin) : suefAutonomy[seller].Terminal(leg.Origin));
                    links.AddRange(leg.AquaticWitness);
                    links.Add(suefAutonomy is null ? indices![seller].Terminal(leg.Destination) : suefAutonomy[seller].Terminal(leg.Destination));
                }
                else throw new InvalidOperationException("Missing autonomy geometry.");
            }
            return new MarketRoute(new FoundationSpillMixedRoute(result.Route.CostHalfMicro,
                Array.AsReadOnly(links.ToArray())), result.Route);
        }
        var owners = FoundationPhysicalMarginalMarketDistributor.IndexRealBuyers(market);
        var delivered = market.MarketDemand.ToDictionary(d => (d.Tile,d.Commodity), _ => 0UL);
        var ownerGoods = market.DemandByCivilization.ToDictionary(d => (d.Tile,d.Owner,d.Commodity), _ => 0UL);
        var supply = market.SupplyLots.GroupBy(l => l.Commodity)
            .ToDictionary(g => g.Key, g => g.Aggregate(0UL,(s,l) => checked(s+l.CapacityMicroPerTurn)));
        var allocations = new List<Allocation>();
        var routes = new Dictionary<(CivilizationId,PhysicalTacticalTileId,PhysicalTacticalTileId),MarketRoute?>();
        var demandByCommodity = market.MarketDemand.ToLookup(d => d.Commodity);
        // Unknown ground targets always received null from FindKnownRoutes.
        // Index only admitted ground endpoints once per productive seller,
        // retaining native demand order and all actual known destinations.
        // No distance cutoff, price screening or cross-turn cache.
        var knownDemand=exactSearch is null||referenceGlobalTargets?null:
            market.SupplyLots.Select(l=>l.Owner).Distinct().ToDictionary(owner=>owner,
                owner=>market.MarketDemand.Where(d=>suefExact![owner].KnowsGround(d.Tile.FineStrategicCellId))
                    .ToLookup(d=>d.Commodity));
        IEnumerable<FoundationPhysicalCommodityMarketDemand> DemandFor(CivilizationId seller,CommodityId commodity)
            =>knownDemand is null?demandByCommodity[commodity]:knownDemand[seller][commodity];
        if(knownDemand is not null&&market.SupplyLots.Any(l=>!suefExact![l.Owner].KnowsGround(l.Tile.FineStrategicCellId)))
            throw new ArgumentException("Unknown detached origin.");
        // Same union of admitted endpoint queries per seller/origin.
        var targetsByOrigin = direct is null && suef is null ? null : market.SupplyLots
            .GroupBy(l => (l.Owner, l.Tile))
            .ToDictionary(g => g.Key, g => g.Select(l => l.Commodity).Distinct()
                .SelectMany(c => DemandFor(g.Key.Owner,c)).Select(d => d.Tile).Distinct().ToArray());
        FoundationMixedLocation Ground(PhysicalTacticalTileId tile) => FoundationMixedLocation.Ground(tile.FineStrategicCellId);
        var localRemaining = useBoundedSafeRoutes ? market.SupplyLots.GroupBy(l => (l.Tile,l.Commodity))
            .ToDictionary(g => g.Key, g => g.Aggregate(0UL, (sum,l) => checked(sum+l.CapacityMicroPerTurn))) : null;
        var lockedCaps = new Dictionary<(PhysicalTacticalTileId, CommodityId), ulong>();
        if (localRemaining is not null && localRemaining.Keys.Any(k => !delivered.ContainsKey(k)))
            throw new InvalidOperationException("Bounded mixed market requires positive local demand at each supply site.");
        List<Buyer> BuildBuyers(FoundationPhysicalSupplyLot lot)
        {
            var buyers = new List<Buyer>();
            ulong cargoPerGood = cargo.CargoMicro(lot.Commodity, Micro);
            ulong quantum = Micro / FoundationPhysicalMarginalMarketDistributor.Gcd(Micro,cargoPerGood);
            foreach (var d in DemandFor(lot.Owner,lot.Commodity))
            {
                var key = (lot.Owner,lot.Tile,d.Tile);
                if (!routes.TryGetValue(key,out var route))
                {
                    if(exactSearch is not null)
                    {
                        using var measurement=FoundationTurnProfiler.Measure("market_route_search");
                        var targets=targetsByOrigin![(lot.Owner,lot.Tile)];
                        var found=suefExact![lot.Owner].FindKnownRoutes(exactSearch[lot.Owner],lot.Tile.FineStrategicCellId,
                            targets.Select(t=>t.FineStrategicCellId),referenceExactWitness,referenceFreshWorkspace);
                        foreach(var target in targets)
                        {
                            var quote=found[target.FineStrategicCellId];
                            // Keep admitted link identities; prices live in
                            // the exact chronological witness, not these links.
                            routes.Add((lot.Owner,lot.Tile,target),quote is null?null:
                                new MarketRoute(new FoundationSpillMixedRoute(0UL,Array.AsReadOnly(
                                    quote.Steps.Where(s=>s.Link is not null).Select(s=>s.Link!).ToArray()))
                                    {ExactCost=quote.Cost},Exact:quote));
                        }
                        route=routes[key];
                    }
                    else if (suefAutonomy is not null)
                    {
                        using var measurement=FoundationTurnProfiler.Measure("market_route_search");
                        var targets=targetsByOrigin![(lot.Owner,lot.Tile)];
                        var targetIds=targets.Select(t=>t.FineStrategicCellId);
                        var found=suefScales is null
                            ? suefAutonomy[lot.Owner].FindRoutes(lot.Tile.FineStrategicCellId,targetIds)
                            : suefScales[lot.Owner].FindRoutes(lot.Tile.FineStrategicCellId,targetIds);
                        foreach (var target in targets)
                            routes.Add((lot.Owner,lot.Tile,target),Materialize(lot.Owner,found[target.FineStrategicCellId]));
                        route=routes[key];
                    }
                    else if (suef is not null)
                    {
                        using var measurement = FoundationTurnProfiler.Measure("market_route_search");
                        var targets = targetsByOrigin![(lot.Owner,lot.Tile)];
                        var found = suef[lot.Owner].FindRoutes(Ground(lot.Tile),targets.Select(Ground));
                        foreach (var target in targets)
                        {
                            var quote = found[Ground(target)];
                            routes.Add((lot.Owner,lot.Tile,target),quote is null ? null : new MarketRoute(quote));
                        }
                        route = routes[key];
                    }
                    else if (direct is null)
                        routes.Add(key, route = FindLinear(lot.Owner, lot.Tile, d.Tile));
                    else
                    {
                        using var measurement = FoundationTurnProfiler.Measure("market_route_search");
                        var targets = targetsByOrigin![(lot.Owner, lot.Tile)];
                        var found = direct[lot.Owner].FindRoutes(lot.Tile.FineStrategicCellId,
                            targets.Select(t => t.FineStrategicCellId));
                        foreach (var target in targets)
                            routes.Add((lot.Owner, lot.Tile, target),
                                Materialize(lot.Owner, found[target.FineStrategicCellId]));
                        route = routes[key];
                    }
                }
                if (route is null) continue;
                // Both arms use double score scale, preserving odd half-rate
                // quotes without rounding or changing the universal price.
                BigInteger cost = new BigInteger(cargoPerGood) * route.CostExact;
                ulong additional = ulong.MaxValue;
                if (pooled is not null)
                {
                    // The pooled planner applies the joint residual cap
                    // once per price pool, not independently per tile.
                }
                else if (useBoundedSafeRoutes)
                {
                    var marketKey = (d.Tile,d.Commodity);
                    ulong cap = Math.Min(lockedCaps.GetValueOrDefault(marketKey, ulong.MaxValue),
                        FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(
                            d.DemandMicro, cost, taxes[lot.Owner], scoreScaleMultiplier: 2U));
                    additional = FoundationPhysicalMarginalMarketDistributor.RemainingSafeCapacity(
                        cap, delivered[marketKey], localRemaining!.GetValueOrDefault(marketKey));
                    if (additional < quantum) continue;
                }
                else
                {
                    BigInteger minPrice = FoundationPhysicalMarginalIntegratedUtility.IntegerSqrt(
                        new BigInteger(d.DemandMicro)*Micro*Micro/supply[lot.Commodity]);
                    if (minPrice*Micro*2*(Basis-taxes[lot.Owner]) < cost*Basis) continue;
                }
                buyers.Add(new(FoundationPhysicalMarginalMarketDistributor.SharedDemand(d,owners),
                    route,new BigInteger(FoundationPhysicalUniversalMarketPricing.UnitQuoteMicroPerWholeCommodityUnit)*Micro*2,
                    cost,delivered[(d.Tile,d.Commodity)],quantum,additional));
            }
            return buyers;
        }
        void ProcessLot(FoundationPhysicalSupplyLot lot,List<Buyer>? prepared=null,
            FoundationProvincePriceDiagnostic.Quota[]? plan=null)
        {
            using var lotMeasurement = FoundationTurnProfiler.Measure("market_lot_total");
            if (localRemaining is not null) localRemaining[(lot.Tile,lot.Commodity)] -= lot.CapacityMicroPerTurn;
            if(plan is null)pooled?.Release(lot);
            // Earlier source members may have changed physical delivery
            // counts. Refresh local marginal quantities before each split.
            var buyers=prepared is null?BuildBuyers(lot):prepared.Select(b=>
                b with {PreviousGoodsMicro=delivered[(b.Demand.Tile,b.Demand.Commodity)]}).ToList();
            ulong cargoPerGood=cargo.CargoMicro(lot.Commodity,Micro);
            ulong quantum=Micro/FoundationPhysicalMarginalMarketDistributor.Gcd(Micro,cargoPerGood);
            ulong[] quanta;
            using (FoundationTurnProfiler.Measure("market_lot_distribute"))
                quanta = plan is not null
                    ?pooled!.DistributeJoint(buyers,lot,plan)
                    :pooled is not null
                    ?pooled.Distribute(buyers,lot,taxes[lot.Owner])
                    :provinceDiagnostic is null
                    ?FoundationPhysicalMarginalMarketDistributor.DistributeOneLot(buyers,lot.CapacityMicroPerTurn)
                    :provinceDiagnostic.Distribute(buyers,buyers.Select(b=>
                    {
                        var province=provinceDiagnostic.Region(b.Demand.Tile);
                        var links=b.Route.Geometry.Links;
                        bool singleton=b.Demand.Tile==lot.Tile||
                            links.Any(l=>l.Kind!=FoundationMixedFreightLinkKind.Ground)||
                            (provinceDiagnostic.PreserveShortCrossProvince&&links.Count<=3&&
                                province!=provinceDiagnostic.Region(lot.Tile));
                        var tile=b.Demand.Tile.FineStrategicCellId;
                        return new FoundationProvinceAllocationDiagnostic.GroupKey(province,
                            singleton?tile.Value:diagnosticComponents![lot.Owner][tile],singleton);
                    }).ToArray(),lot.CapacityMicroPerTurn);
            ulong lotSold = 0;
            for (int i=0;i<buyers.Count;i++)
            {
                ulong goods = checked(quanta[i]*quantum);
                if (goods == 0) continue;
                var b = buyers[i];
                var key = (b.Demand.Tile,b.Demand.Commodity);
                delivered[key] = checked(delivered[key]+goods);
                if(pooled is not null)
                    pooled.Accept(b.Demand.Tile,lot.Commodity,b.CostScaled,taxes[lot.Owner],goods);
                else if (useBoundedSafeRoutes)
                {
                    ulong cap = Math.Min(lockedCaps.GetValueOrDefault(key, ulong.MaxValue),
                        FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(
                            b.Demand.DemandMicro, b.CostScaled, taxes[lot.Owner], scoreScaleMultiplier: 2U));
                    lockedCaps[key] = cap;
                    if (delivered[key] > cap || localRemaining!.GetValueOrDefault(key) > cap - delivered[key])
                        throw new InvalidOperationException("Mixed destination exceeded its safe final capacity.");
                }
                lotSold = checked(lotSold+goods);
                foreach (var share in FoundationPhysicalMarginalMarketDistributor.AttributeRealBuyers(
                    owners,b.Demand.Tile,lot.Commodity,goods,quantum))
                {
                    if (share.GoodsMicro == 0) continue;
                    var ownerKey = (b.Demand.Tile,share.Owner,lot.Commodity);
                    ownerGoods[ownerKey] = checked(ownerGoods[ownerKey]+share.GoodsMicro);
                    allocations.Add(new(checked((ulong)allocations.Count+1),lot,share.Owner,
                        b.Demand.Tile,share.GoodsMicro,b.Route));
                }
            }
            if (lotSold != lot.CapacityMicroPerTurn) throw new InvalidOperationException("Lot not conserved.");
        }
        // The default path retains the original order and does not
        // allocate singleton batch arrays or a grouping index.
        if(provinceDiagnostic?.JointSources!=true)
        {
            foreach(var lot in market.SupplyLots)ProcessLot(lot);
        }
        else
        {
            var batches=market.SupplyLots.GroupBy(l=>(pooled!.Component(l.Tile),l.Owner,l.Occupation,l.Commodity));
            foreach(var group in batches)
            {
                var batch=group.ToArray();
                if(batch.Length==1){ProcessLot(batch[0]);continue;}
                var prepared=batch.Select(BuildBuyers).ToArray();
                var plan=pooled!.TryJoint(batch,
                    prepared.Select(b=>(IReadOnlyList<FoundationPhysicalMarginalMarketDistributor.IMarginalBuyer>)b).ToArray(),
                    taxes[batch[0].Owner]);
                for(int i=0;i<batch.Length;i++)ProcessLot(batch[i],prepared[i],plan?[i]);
            }
        }
        IEnumerable<FoundationMixedDeliveryEvidence> Evidence(CivilizationId seller) =>
            allocations.Where(a => a.Lot.Owner == seller).Select(a =>
                new FoundationMixedDeliveryEvidence(a.Ordinal,a.Lot.Commodity,cargo.CargoMicro(a.Lot.Commodity,a.Goods),
                    cargo.CargoUnitCode,Ground(a.Lot.Tile),Ground(a.Destination),a.Route.Geometry));
        IEnumerable<FoundationAutonomyDeliveryEvidence> AutonomyEvidence(CivilizationId seller) =>
            allocations.Where(a=>a.Lot.Owner==seller).Select(a=>
                new FoundationAutonomyDeliveryEvidence(a.Ordinal,a.Lot.Commodity,cargo.CargoMicro(a.Lot.Commodity,a.Goods),
                    cargo.CargoUnitCode,Ground(a.Lot.Tile),Ground(a.Destination),
                    a.Route.Autonomy ?? throw new InvalidOperationException("Missing nonlinear evidence.")));
        var audits = suef is not null ? suef.OrderBy(g => g.Key.Value).Select(g =>
        {
            using var measurement = FoundationTurnProfiler.Measure("market_route_audit");
            if(suefExact is not null)
                return FoundationMixedRouteAuditor.AuditSuefExact(suefExact[g.Key],cargo.CargoUnitCode,
                    allocations.Where(a=>a.Lot.Owner==g.Key).Select(a=>new FoundationExactAutonomyDeliveryEvidence(
                        a.Ordinal,a.Lot.Commodity,cargo.CargoMicro(a.Lot.Commodity,a.Goods),cargo.CargoUnitCode,
                        Ground(a.Lot.Tile),Ground(a.Destination),a.Route.Exact??throw new InvalidOperationException("Missing exact route."))),referenceAuditStorage);
            if (suefScales is not null)
                return FoundationMixedRouteAuditor.AuditSuefCoastalScales(suefScales[g.Key],
                    cargo.CargoUnitCode,AutonomyEvidence(g.Key));
            return suefAutonomy is null
                ? FoundationMixedRouteAuditor.AuditSuefCandidate(g.Value,cargo.CargoUnitCode,Evidence(g.Key))
                : FoundationMixedRouteAuditor.AuditSuefAutonomy(suefAutonomy[g.Key],cargo.CargoUnitCode,AutonomyEvidence(g.Key));
        }).ToArray() : graphs.OrderBy(g => g.Key.Value).Select(g =>
        {
            using var measurement = FoundationTurnProfiler.Measure("market_route_audit");
            return indices is null
            ? FoundationMixedRouteAuditor.Audit(g.Value,cargo.CargoUnitCode,Evidence(g.Key))
            : FoundationMixedRouteAuditor.AuditAutonomy(indices[g.Key],cargo.CargoUnitCode,
                AutonomyEvidence(g.Key));
        }).ToArray();
        using var accountingMeasurement = FoundationTurnProfiler.Measure("market_accounting");
        var receipts = audits.SelectMany(a => a.Deliveries).ToDictionary(a => a.DeliveryOrdinal);
        var demands = market.MarketDemand.ToDictionary(d => (d.Tile,d.Commodity), d => d.DemandMicro);
        // Final delivered quantities are immutable here. Compute the same
        // exact integer market price once per served physical market, not
        // once per seller/buyer allocation. Unserved markets need no price.
        var prices = new Dictionary<(PhysicalTacticalTileId,CommodityId),ulong>();
        var sales = allocations.Select(a =>
        {
            var key = (a.Destination,a.Lot.Commodity);
            if(!prices.TryGetValue(key,out ulong price))
            {
                price = pooled is not null?pooled.Price(a.Destination,a.Lot.Commodity):
                    checked((ulong)FoundationPhysicalMarginalIntegratedUtility.IntegerSqrt(
                    new BigInteger(demands[key])*Micro*Micro/delivered[key]));
                prices.Add(key,price);
            }
            var r = receipts[a.Ordinal];
            BigInteger gross = new BigInteger(a.Goods)*price*Basis;
            BigInteger tax = new BigInteger(a.Goods)*price*taxes[a.Lot.Owner];
            BigInteger net = gross-r.PhysicalFreightScaled-r.ExternalTollsScaled-tax;
            if (net.Sign < 0) throw new InvalidOperationException("Negative-return candidate.");
            return new FoundationRiverShadowSale(a.Ordinal,a.Lot.Owner,a.Buyer,a.Lot.Occupation,
                a.Lot.Tile,a.Destination,a.Lot.Commodity,a.Goods,a.Route.Geometry,price,gross,
                r.PhysicalFreightScaled,r.ExternalTollsScaled,tax,net) { AutonomyRoute = a.Route.Autonomy,ExactAutonomyRoute=a.Route.Exact };
        }).ToArray();
        var totals = market.DemandByCivilization.Select(d => new FoundationPhysicalMarketAllocationTotal(
            d.Tile,d.Owner,d.Commodity,d.DemandMicro,ownerGoods[(d.Tile,d.Owner,d.Commodity)])).ToArray();
        ulong SumGoods(IEnumerable<FoundationRiverShadowSale> rows) =>
            rows.Aggregate(0UL,(s,r)=>checked(s+r.GoodsMicro));
        BigInteger SumMoney(Func<FoundationRiverShadowSale,BigInteger> value) =>
            sales.Aggregate(BigInteger.Zero,(s,r)=>s+value(r));
        ulong sold=SumGoods(sales);
        var gross=SumMoney(s=>s.GrossScaled); var freight=SumMoney(s=>s.FreightScaled);
        var toll=SumMoney(s=>s.TollScaled); var taxTotal=SumMoney(s=>s.TaxScaled); var netTotal=SumMoney(s=>s.NetScaled);
        var credit=netTotal+taxTotal+toll;
        if (sold != market.TotalActiveCapacityMicroPerTurn ||
            totals.Aggregate(0UL,(s,r)=>checked(s+r.AllocatedGoodsMicro)) != sold ||
            gross != freight+credit || toll != audits.SelectMany(a=>a.OwnerTolls).Aggregate(BigInteger.Zero,(s,r)=>s+r.IncomeScaled) ||
            freight != audits.Aggregate(BigInteger.Zero,(s,r)=>s+r.PhysicalFreightScaled))
            throw new InvalidOperationException("Shadow market accounting failed.");
        // Independently aggregate real-buyer totals once. Keep the same
        // checked sum and per-market comparison, including zero deliveries.
        var attributed = new Dictionary<(PhysicalTacticalTileId,CommodityId),ulong>();
        foreach(var total in totals)
        {
            var key=(total.Tile,total.Commodity);
            attributed[key]=checked(attributed.GetValueOrDefault(key)+total.AllocatedGoodsMicro);
        }
        foreach (var d in market.MarketDemand)
            if (attributed.GetValueOrDefault((d.Tile,d.Commodity)) != delivered[(d.Tile,d.Commodity)])
                throw new InvalidOperationException("Shared market attribution mismatch.");
        ulong riverGoods=SumGoods(sales.Where(s=>s.Route.Links.Any(l=>
            l.A.Kind==FoundationMixedLocationKind.RiverEdge || l.B.Kind==FoundationMixedLocationKind.RiverEdge)));
        if (!hydro && riverGoods!=0) throw new InvalidOperationException("Baseline uses a river.");
        return new(hydro,Array.AsReadOnly(sales),Array.AsReadOnly(totals),Array.AsReadOnly(audits),
            sold,SumGoods(sales.Where(s=>s.Source!=s.Destination)),riverGoods,gross,freight,toll,taxTotal,netTotal,credit);
    }
}
