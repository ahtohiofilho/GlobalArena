using System.Numerics;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>
/// System-originated closed temporal sale. Its amounts are independently
/// recomputed from an ordered, replay-verified R167 physical event journal,
/// never accepted from the sender as financial authority.
/// </summary>
public sealed class FoundationTemporalSalesSettledEvent : ISimulationEvent
{
    public EventId Id { get; }
    public WorldStateHash BeginningHash { get; }
    public WorldStateHash PreSettlementHash { get; }
    public ulong PreSettlementRevision { get; }
    public ulong EconomicCycleOrdinal { get; }
    public string ScheduleDigest { get; }
    public string CargoUnitCode { get; }
    public ulong ProducedGoodsMicro { get; }
    public bool UsedProgressiveDistribution { get; }
    public bool UsedSafeProgressiveRoutes { get; }
    public bool UsedBoundedSafeProgressiveRoutes { get; }
    public FoundationMaritimeAutonomyResearchPolicy? MaritimeAutonomy { get; }
    public FoundationUniversalConsolidationResearchPolicy? UniversalConsolidation { get; }
    public bool ProceduralRiverNavigation { get; }
    public bool ProgressiveNaturalCosts { get; }
    public bool ReducedTransferCosts { get; }
    public IReadOnlyList<FoundationWorkerFoodIntake>? FoodIntake { get; }
    public IReadOnlyList<FoundationOperationalFreightShadowEdge>? OperationalQuotes { get; }
    public BigInteger GrossSalesScaled { get; }
    public BigInteger PhysicalFreightScaled { get; }
    public BigInteger SellerNetScaled { get; }
    public BigInteger TaxesScaled { get; }
    public BigInteger ExternalTollsScaled { get; }
    public BigInteger TotalCivilizationCreditsScaled { get; }
    public IReadOnlyList<FoundationCivilizationEconomicSettlementCredit> Credits { get; }

    // Server-only derived evidence. Not part of the canonical world hash
    // and never exposed as a global route list to application clients.
    internal IReadOnlyDictionary<CivilizationId,
        IReadOnlyList<FoundationPhysicalTradeEdgeLoad>>? AuditedParticipantEdges { get; private set; }

    internal void AttachAuditedParticipantEdges(
        IReadOnlyDictionary<CivilizationId, IReadOnlyList<FoundationPhysicalTradeEdgeLoad>> edges)
    {
        if (AuditedParticipantEdges is not null)
            throw new InvalidOperationException("Temporal trade evidence is immutable.");
        AuditedParticipantEdges = edges ?? throw new ArgumentNullException(nameof(edges));
    }

    // Full mixed geometry alongside the real physical crossing subset. Not a public
    // settlement input and never inferred from an absent legacy edge list.
    internal IReadOnlyDictionary<CivilizationId, IReadOnlyList<FoundationMixedTradeGeometrySegment>>?
        AuditedMixedParticipantGeometry { get; private set; }
    public bool UsesMixedFreight => AuditedMixedParticipantGeometry is not null;
    internal void AttachAuditedMixedParticipantGeometry(
        IReadOnlyDictionary<CivilizationId, IReadOnlyList<FoundationMixedTradeGeometrySegment>> geometry)
    {
        if (AuditedMixedParticipantGeometry is not null)
            throw new InvalidOperationException("Mixed trade evidence is immutable.");
        AuditedMixedParticipantGeometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
    }

    // Private global physical resource loads, derived from mixed route audits.
    // Not participant geometry, a client input, or a persisted freight quote.
    internal FoundationSettledLogisticsCargo? AuditedLogisticsCargo { get; private set; }
    internal void AttachAuditedLogisticsCargo(FoundationSettledLogisticsCargo evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (AuditedLogisticsCargo is not null || !UsesMixedFreight ||
            evidence.Cycle != EconomicCycleOrdinal || evidence.CargoUnitCode != CargoUnitCode)
            throw new InvalidOperationException("Invalid or duplicate logistics cargo evidence.");
        AuditedLogisticsCargo = evidence;
    }

    // Private seller-paid physical cargo, independently rebuilt during replay.
    internal FoundationSettledSellerCargo? AuditedSellerCargo { get; private set; }
    internal void AttachAuditedSellerCargo(FoundationSettledSellerCargo evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (AuditedSellerCargo is not null || evidence.Cycle != EconomicCycleOrdinal)
            throw new InvalidOperationException("Invalid or duplicate seller cargo evidence.");
        AuditedSellerCargo=evidence;
    }

    // Derived server-only evidence, never an externally supplied price rule.
    internal FoundationSettledLocalPriceSnapshot? AuditedLocalPrices { get; private set; }

    internal void AttachAuditedLocalPrices(FoundationSettledLocalPriceSnapshot prices)
    {
        ArgumentNullException.ThrowIfNull(prices);
        if (AuditedLocalPrices is not null || prices.CycleOrdinal != EconomicCycleOrdinal)
            throw new InvalidOperationException("Invalid or duplicate local price evidence.");
        AuditedLocalPrices = prices;
    }

    internal FoundationSettledLocalEconomics? AuditedLocalEconomics { get; private set; }

    internal void AttachAuditedLocalEconomics(FoundationSettledLocalEconomics evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (AuditedLocalEconomics is not null || evidence.CycleOrdinal != EconomicCycleOrdinal)
            throw new InvalidOperationException("Invalid or duplicate local economic evidence.");
        AuditedLocalEconomics = evidence;
    }

    public FoundationTemporalSalesSettledEvent(
        EventId id, WorldStateHash beginningHash, WorldStateHash preSettlementHash,
        ulong preSettlementRevision, ulong cycleOrdinal, string digest,
        string cargoUnitCode, ulong goods, BigInteger gross,
        BigInteger freight, BigInteger net, BigInteger taxes,
        BigInteger tolls, IEnumerable<FoundationCivilizationEconomicSettlementCredit> credits,
        IReadOnlyList<FoundationWorkerFoodIntake>? foodIntake = null,
        IReadOnlyList<FoundationOperationalFreightShadowEdge>? operationalQuotes = null,
        bool usedProgressiveDistribution = false, bool usedSafeProgressiveRoutes = false,
        bool usedBoundedSafeProgressiveRoutes = false,
        FoundationMaritimeAutonomyResearchPolicy? maritimeAutonomy = null,
        FoundationUniversalConsolidationResearchPolicy? universalConsolidation = null,
        bool proceduralRiverNavigation = false, bool progressiveNaturalCosts = false,
        bool reducedTransferCosts = false)
    {
        ArgumentNullException.ThrowIfNull(credits);
        var lines = credits.OrderBy(c => c.Civilization.Value).ToArray();
        if (id.OriginKind != EventOriginKind.System ||
            id.SystemPhaseId != FoundationTemporalEconomicJournalGate.StablePhaseId ||
            id.SystemOrdinal != 1UL || cycleOrdinal == 0UL ||
            string.IsNullOrWhiteSpace(digest) ||
            string.IsNullOrWhiteSpace(cargoUnitCode) ||
            lines.Length == 0 || lines.Any(c => c is null ||
                !c.Civilization.IsValid || c.CashCreditScaled < 0 ||
                c.CashCreditScaled != c.SellerNetScaled + c.SellerTaxScaled +
                    c.OwnerTollIncomeScaled) ||
            lines.Select(c => c.Civilization).Distinct().Count() != lines.Length ||
            gross < 0 || freight < 0 || net < 0 || taxes < 0 || tolls < 0 ||
            gross != freight + net + taxes + tolls)
            throw new ArgumentException("Invalid or imbalanced temporal economic journal.");
        Id = id;
        BeginningHash = beginningHash;
        PreSettlementHash = preSettlementHash;
        PreSettlementRevision = preSettlementRevision;
        EconomicCycleOrdinal = cycleOrdinal;
        ScheduleDigest = digest;
        CargoUnitCode = cargoUnitCode;
        ProducedGoodsMicro = goods;
        if (usedSafeProgressiveRoutes && !usedProgressiveDistribution)
            throw new ArgumentException("Safe routes require progressive settlement evidence.");
        UsedProgressiveDistribution = usedProgressiveDistribution;
        if (usedBoundedSafeProgressiveRoutes && !usedSafeProgressiveRoutes)
            throw new ArgumentException("Bounded routes require safe progressive evidence.");
        UsedSafeProgressiveRoutes = usedSafeProgressiveRoutes;
        UsedBoundedSafeProgressiveRoutes = usedBoundedSafeProgressiveRoutes;
        if (maritimeAutonomy is { } autonomy &&
            (!usedProgressiveDistribution || autonomy.ReferenceAutonomyHalfEdges == 0UL || !Enum.IsDefined(autonomy.Law)))
            throw new ArgumentException("Invalid temporal autonomy evidence.");
        MaritimeAutonomy = maritimeAutonomy;
        if (universalConsolidation is { } u &&
            (maritimeAutonomy is null || u.VirginPenaltyMicro == 0U || u.VirginPenaltyMicro > 1_000_000U ||
             u.RelaxationDenominator == 0U || u.RelaxationDenominator > uint.MaxValue / 2U ||
             u.SeaLearningCargoMicro == 0UL || u.SeaLearningCargoMicro == ulong.MaxValue))
            throw new ArgumentException("Invalid temporal universal consolidation evidence.");
        UniversalConsolidation = universalConsolidation;
        if (proceduralRiverNavigation && universalConsolidation is null)
            throw new ArgumentException("Procedural river navigation requires universal policy evidence.");
        ProceduralRiverNavigation = proceduralRiverNavigation;
        if (progressiveNaturalCosts && !proceduralRiverNavigation)
            throw new ArgumentException("Progressive natural costs require procedural navigation evidence.");
        ProgressiveNaturalCosts = progressiveNaturalCosts;
        if (reducedTransferCosts && !progressiveNaturalCosts)
            throw new ArgumentException("Reduced transfer requires progressive natural cost evidence.");
        ReducedTransferCosts = reducedTransferCosts;
        FoodIntake = foodIntake is null ? null : Array.AsReadOnly(foodIntake.ToArray());
        OperationalQuotes = operationalQuotes is null ? null : Array.AsReadOnly(operationalQuotes.ToArray());
        GrossSalesScaled = gross;
        PhysicalFreightScaled = freight;
        SellerNetScaled = net;
        TaxesScaled = taxes;
        ExternalTollsScaled = tolls;
        Credits = Array.AsReadOnly(lines);
        TotalCivilizationCreditsScaled = lines.Aggregate(BigInteger.Zero,
            (sum, line) => sum + line.CashCreditScaled);
        if (TotalCivilizationCreditsScaled + freight != gross)
            throw new ArgumentException("Physical freight plus financial credits must match sales.");
    }
}

/// <summary>
/// R170 explicit, restricted authoritative integration gate. It publishes one
/// actual treasury credit after R167 movements and independently reproduces
/// every event before accepting the resulting canonical state hash.
/// This initial gate does not accept same-turn capital construction or other
/// worker commands; those must be integrated into the collective journal
/// before host opt-in can be enabled.
/// </summary>
public static class FoundationTemporalEconomicJournalGate
{
    public const string StablePhaseId =
        "foundation.verified-temporal-sales-treasury-v17";
    private static readonly CanonicalWorldStateHasher Hasher = new();

    public sealed record Receipt(
        FoundationTemporalSalesSettledEvent EconomicEvent,
        SimulationEventLog Journal,
        WorldState Next,
        WorldStateHash Hash,
        bool ReplayMatched);

    public static Receipt CloseAndReplay(
        WorldState beginning,
        IReadOnlyList<FoundationEdgeTravelTurnEvent> physicalEvents,
        PhysicalTacticalWorkerMoveEventExecutor movement,
        FoundationGroundEdgeTravelTimePolicy movementPolicy,
        PhysicalTacticalIncidenceMap incidence,
        FoundationAuthoritativeEconomicSettlementPolicy economicPolicy,
        SimulationContext context,
        FoundationFineFirstPhysicalGeography? signedFine = null)
    {
        ArgumentNullException.ThrowIfNull(physicalEvents);
        return CloseAndReplayWithInvestments(beginning,
            physicalEvents.Cast<ISimulationEvent>().ToArray(),
            movement, movementPolicy, incidence, economicPolicy, context,
            investmentExecutor: null, signedFine: signedFine);
    }

    /// <summary>
    /// R170 same-turn verified capital investment extension. Incoming
    /// events must be replayable commands, with all physical travel before
    /// all investments; funds are debited BEFORE fresh sales are credited.
    /// </summary>
    public static Receipt CloseAndReplayWithInvestments(
        WorldState beginning,
        IReadOnlyList<ISimulationEvent> physicalAndInvestmentEvents,
        PhysicalTacticalWorkerMoveEventExecutor movement,
        FoundationGroundEdgeTravelTimePolicy movementPolicy,
        PhysicalTacticalIncidenceMap incidence,
        FoundationAuthoritativeEconomicSettlementPolicy economicPolicy,
        SimulationContext context,
        FoundationMonetaryInfrastructureEventExecutor? investmentExecutor,
        FoundationFineFirstPhysicalGeography? signedFine = null,
        FoundationConstructionCollectiveTurnPhase? constructionPhase = null,
        FoundationPersistentWorkerTurnScheduler? persistentScheduler = null,
        FoundationFundedWorkerIntentJournal? fundedIntents = null,
        bool enableDemographicGrowth = false, FoundationAgriculturalProductionPolicy? agriculture = null, FoundationOperationalFreightShadowPolicy? operationalPolicy = null, bool enableNavalSettlement = false,
        FoundationInventoryDemandProjector? inventoryDemand = null, bool automaticBirths = false,
        FoundationMixedTemporalSettlementConfiguration? mixedSettlement = null)
    {
        ArgumentNullException.ThrowIfNull(beginning);
        ArgumentNullException.ThrowIfNull(physicalAndInvestmentEvents);
        if (!beginning.EdgeTravels.IsInitialized ||
            !beginning.Treasury.IsInitialized ||
            !beginning.Transport.HasMonetaryConstructionCosts)
            throw new InvalidOperationException(
                "Temporal cash cannot close without a bound opt-in world and funded treasury.");
        using var profile = FoundationTurnProfiler.Measure("journal_close_and_replay");
        var executor = new ReplayExecutor(beginning, movement, movementPolicy,
            incidence, economicPolicy, signedFine, investmentExecutor, constructionPhase, persistentScheduler, fundedIntents, enableDemographicGrowth, agriculture, operationalPolicy, enableNavalSettlement, inventoryDemand, automaticBirths, mixedSettlement);
        var staged = beginning;
        using (FoundationTurnProfiler.Measure("journal_stage_events"))
            foreach (var ev in physicalAndInvestmentEvents)
                staged = executor.Execute(staged, ev, context);
        if (beginning.PurchasedDemography.IsInitialized && executor.VerifiedDemographicFunding is null)
            throw new InvalidOperationException("Missing purchased demographic funding evidence.");
        var (settlement, expected) = Derive(beginning, staged,
            executor.VerifiedPhysicalEvents, executor.VerifiedLocalEvents,
            executor.VerifiedInvestmentCount,
            incidence, economicPolicy, context, signedFine, executor.VerifiedTimeline, agriculture, operationalPolicy,
            persistentScheduler?.UsesLocalPriceAllocation == true, enableNavalSettlement,
            persistentScheduler?.MineralPolicy, executor.VerifiedCalendarOpening, inventoryDemand, mixedSettlement);
        // Resolution solves once; the fresh journal executor below solves
        // independently once more. Avoid an unneeded third market pass.
        var actual = expected;
        var events = physicalAndInvestmentEvents.Append((ISimulationEvent)settlement).ToList();
        if (beginning.PurchasedDemography.IsInitialized)
        {
            var birth = FoundationPurchasedDemographicClose.Birth(beginning, actual,
                executor.VerifiedDemographicFunding!, movement, context);
            actual = birth.Next;
            events.Add(birth.Event);
        }
        if (enableDemographicGrowth)
        {
            var birth = FoundationPersistentDemographicClose.Record(beginning, actual,
                executor.VerifiedTimeline!, economicPolicy.Demand, movement, context, automaticBirths, signedFine);
            actual = birth.Next;
            events.Add(birth.Event);
        }
        if (enableNavalSettlement)
        {
            var naval = FoundationNavalSettlement.Record(beginning, actual, executor.VerifiedTimeline!, context);
            actual = naval.Next;
            events.Add(naval.Event);
        }
        var journal = new SimulationEventLog(events.Select((ev, index) =>
            new SimulationEventLogEntry(checked((ulong)index + 1UL), ev,
                wasEligible: true, wasExecuted: true)).ToArray());
        var independent = ReplayJournal(beginning, journal, movement,
            movementPolicy, incidence, economicPolicy, context, signedFine,
            investmentExecutor, constructionPhase, persistentScheduler, fundedIntents, enableDemographicGrowth, agriculture, operationalPolicy, enableNavalSettlement, inventoryDemand, automaticBirths, mixedSettlement);
        var hash = Hasher.Compute(actual);
        if (hash != Hasher.Compute(independent))
            throw new InvalidOperationException(
                "Temporal monetary close failed independent canonical journal replay.");
        return new Receipt(settlement, journal, actual, hash, true);
    }

    /// <summary>
    /// Externally auditable, independent replay boundary. A log without an
    /// executed SYSTEM sale, or with a duplicate sale, is never accepted.
    /// </summary>
    public static WorldState ReplayJournal(
        WorldState beginning, SimulationEventLog journal,
        PhysicalTacticalWorkerMoveEventExecutor movement,
        FoundationGroundEdgeTravelTimePolicy movementPolicy,
        PhysicalTacticalIncidenceMap incidence,
        FoundationAuthoritativeEconomicSettlementPolicy economicPolicy,
        SimulationContext context,
        FoundationFineFirstPhysicalGeography? signedFine = null,
        FoundationMonetaryInfrastructureEventExecutor? investmentExecutor = null,
        FoundationConstructionCollectiveTurnPhase? constructionPhase = null,
        FoundationPersistentWorkerTurnScheduler? persistentScheduler = null,
        FoundationFundedWorkerIntentJournal? fundedIntents = null,
        bool enableDemographicGrowth = false, FoundationAgriculturalProductionPolicy? agriculture = null, FoundationOperationalFreightShadowPolicy? operationalPolicy = null, bool enableNavalSettlement = false,
        FoundationInventoryDemandProjector? inventoryDemand = null, bool automaticBirths = false,
        FoundationMixedTemporalSettlementConfiguration? mixedSettlement = null)
    {
        ArgumentNullException.ThrowIfNull(beginning);
        ArgumentNullException.ThrowIfNull(journal);
        using var profile = FoundationTurnProfiler.Measure("independent_replay");
        var executor = new ReplayExecutor(beginning, movement, movementPolicy,
            incidence, economicPolicy, signedFine, investmentExecutor, constructionPhase, persistentScheduler, fundedIntents, enableDemographicGrowth, agriculture, operationalPolicy, enableNavalSettlement, inventoryDemand, automaticBirths, mixedSettlement);
        var state = new SimulationEventLogReplayer(executor).Replay(
            new SimulationReplayInput(beginning, journal, context));
        if (!executor.IsClosed)
            throw new InvalidOperationException(
                "The physical journal did not contain a completed temporal economic sale.");
        return state;
    }

    private static (
        FoundationTemporalSalesSettledEvent Event, WorldState State) Derive(
        WorldState beginning, WorldState staged,
        IReadOnlyList<FoundationEdgeTravelTurnEvent> physicalEvents,
        IReadOnlyList<PhysicalTacticalWorkerMovedEvent> localEvents,
        int investmentCount,
        PhysicalTacticalIncidenceMap incidence,
        FoundationAuthoritativeEconomicSettlementPolicy policy,
        SimulationContext context,
        FoundationFineFirstPhysicalGeography? signedFine,
        FoundationPersistentWorkerTurnEvent? timeline = null, FoundationAgriculturalProductionPolicy? agriculture = null, FoundationOperationalFreightShadowPolicy? operationalPolicy = null,
        bool retainLocalPriceHistory = false, bool enableNavalSettlement = false,
        FoundationMineralProductionPolicy? minerals = null, WorldState? verifiedCalendarOpening = null,
        FoundationInventoryDemandProjector? inventoryDemand = null,
        FoundationMixedTemporalSettlementConfiguration? mixedSettlement = null)
    {
        using var profile = FoundationTurnProfiler.Measure("economic_derive");
        if (policy.UseTemporalProgressiveDistribution && !retainLocalPriceHistory)
            throw new InvalidOperationException("Progressive settlement is restricted to the opt-in local price experiment.");
        if (beginning.WorkerOrders.IsInitialized != (timeline is not null))
            throw new InvalidOperationException("Persistent close requires exactly one verified timeline.");
        if (HashedBeginningInvalid(beginning, staged, investmentCount) ||
            physicalEvents.Any(ev => ev.Id.Turn != context.Turn) ||
            localEvents.Any(ev => ev.Id.Turn != context.Turn))
            throw new InvalidOperationException(
                "Temporal monetary evidence is not from one authoritative worker turn.");
        // Until the naval fare journal exists, never publish a collective
        // state that silently discards or defers a payable voyage contract.
        if (enableNavalSettlement && (beginning.EdgeTravels.NavalCargoMicroPerWorker is null || timeline is null || operationalPolicy is not null))
            throw new InvalidOperationException("Naval settlement requires priced persistent capital-only freight.");
        if (!enableNavalSettlement && (beginning.Treasury.LastNavalSettlementCycleOrdinal.HasValue ||
            beginning.EdgeTravels.NavalVoyages?.Any(v => v.PaidNumerator != 0UL) == true ||
            staged.EdgeTravels.NavalVoyages?.Any(v => v.PaidNumerator != 0UL) == true ||
            timeline?.NavalLandings.Any(l => l.Voyage.PaidNumerator != 0UL) == true))
            throw new InvalidOperationException("Payable naval voyages require the future naval financial settlement gate.");
        if (minerals is not null && (timeline is null || verifiedCalendarOpening is null))
            throw new InvalidOperationException("Mineral settlement requires a replay-verified calendar opening.");
        bool auditWorkerDemand = timeline is not null &&
            System.Environment.GetEnvironmentVariable("GA_NEXT_R240C1_WORKER_AUDIT") == "1" &&
            System.Environment.GetEnvironmentVariable("GA_NEXT_R239C_SMOKE") == "1";
        var calendar = timeline is null
            ? FoundationTemporalEconomicTurnProjector.Project(beginning, staged, physicalEvents, localEvents, policy.Demand)
            : FoundationTemporalEconomicTurnProjector.ProjectPersistent(beginning, timeline.Slices, policy.Demand, agriculture,
                minerals, allowAutomaticMinerals: minerals is not null && retainLocalPriceHistory,
                verifiedCalendarOpening: minerals is null ? null : verifiedCalendarOpening,
                retainWorkerDemand: auditWorkerDemand);
        if (auditWorkerDemand)
        {
            var contributions = calendar.Presence.WorkerDemandContributions ??
                throw new InvalidOperationException("Missing worker demand provenance.");
            var census = beginning.Workers.Workers.ToDictionary(w => w.Id, w => w.Owner);
            if (contributions.Any(r => !census.TryGetValue(r.Worker, out var owner) || owner != r.Owner))
                throw new InvalidOperationException("Foreign worker demand contributor.");
            var regrouped = contributions.GroupBy(r => (r.Owner, r.Node, r.Commodity))
                .Select(g => new FoundationPhysicalPresenceDemand(g.Key.Owner, g.Key.Node, g.Key.Commodity,
                    g.Aggregate(0UL, (sum, r) => checked(sum + r.DemandMicro))))
                .OrderBy(r => r.Owner.Value).ThenBy(r => r.Node.FineStrategicCellId.Value)
                .ThenBy(r => r.Commodity.Value).ToArray();
            if (!regrouped.SequenceEqual(calendar.Presence.Demand))
                throw new InvalidOperationException("Worker demand provenance differs from market demand.");
            Console.WriteLine($"GA_NEXT_R240C1_WORKER cycle={checked(staged.Treasury.LastSettledEconomicCycleOrdinal + 1UL)} contributors={contributions.Count} exact=true");
        }
        // The signed opening, not the post-command or post-construction state,
        // is the only source of installed demand. Replay derives it again.
        if (inventoryDemand is not null && (minerals is null || agriculture is null))
            throw new InvalidOperationException("Installed demand requires the full signed mineral economy.");
        bool auditInventory = inventoryDemand is not null &&
            System.Environment.GetEnvironmentVariable("GA_NEXT_R240C2_INVENTORY_AUDIT") == "1" &&
            System.Environment.GetEnvironmentVariable("GA_NEXT_R239C_SMOKE") == "1";
        var provenance = auditInventory ? inventoryDemand!.ProjectWithProvenance(beginning) : null;
        var installed = provenance?.Demand ?? inventoryDemand?.Project(beginning) ??
            Array.Empty<FoundationPhysicalPresenceDemand>();
        if (provenance is not null)
        {
            var regrouped = provenance.Contributions.GroupBy(r => (r.Owner, r.Node, r.Commodity))
                .Select(g =>
                {
                    ulong amount = g.Aggregate(0UL, (sum, r) => checked(sum + r.DemandMicro));
                    var exact = g.Aggregate(System.Numerics.BigInteger.Zero, (sum, r) => sum + r.Numerator);
                    if (amount != exact / provenance.Denominator)
                        throw new InvalidOperationException("Installed provenance floor mismatch.");
                    return new FoundationPhysicalPresenceDemand(g.Key.Owner, g.Key.Node, g.Key.Commodity, amount);
                }).Where(r => r.DemandMicro > 0UL)
                .OrderBy(r => r.Owner.Value).ThenBy(r => r.Node.FineStrategicCellId.Value)
                .ThenBy(r => r.Commodity.Value).ToArray();
            if (!regrouped.SequenceEqual(installed))
                throw new InvalidOperationException("Installed provenance differs from market demand.");
            var edgeLedger = beginning.Transport.Edges.ToDictionary(e => e.Edge);
            foreach (var row in provenance.Contributions)
            {
                if (row.Target is { } target)
                {
                    var capital = beginning.ProductiveInfrastructure.Read(target);
                    if (capital.ReservedOwner != row.Owner || capital.ActivatedCapitalMoneyMicro != row.InstalledMoneyMicro ||
                        target.Node != row.Node)
                        throw new InvalidOperationException("Invalid productive provenance source.");
                }
                else if (row.Edge is not { } edge || !edgeLedger.TryGetValue(edge, out var capital) ||
                    capital.InfrastructureOwner != row.Owner ||
                    capital.CommittedInvestmentMoneyMicro != row.InstalledMoneyMicro)
                    throw new InvalidOperationException("Invalid logistical provenance source.");
            }
            Console.WriteLine($"GA_NEXT_R240C2_INVENTORY cycle={checked(staged.Treasury.LastSettledEconomicCycleOrdinal + 1UL)} productive={provenance.Contributions.Count(r => r.Target.HasValue)} logistics={provenance.Contributions.Count(r => r.Edge.HasValue)} exact=true");
        }
        if (agriculture is not null && installed.Any(d => agriculture.Commodities.Contains(d.Commodity)))
            throw new InvalidOperationException("Food inventory demand requires a separate nutrition attribution contract.");
        var freightSource = beginning.Constructions.IsInitialized ? beginning : staged;
        ulong ordinal = checked(staged.Treasury.LastSettledEconomicCycleOrdinal + 1UL);
        var mixed = mixedSettlement is null ? null : FoundationMixedTemporalFinancialBridge.Evaluate(
            beginning, freightSource, incidence, signedFine!, calendar, policy, mixedSettlement, installed, ordinal);
        var financial = mixed is null ? FoundationTemporalFinancialReconciler.Evaluate(
            beginning, incidence, calendar, policy, signedFine, freightSource, operationalPolicy, installed) : null;
        var accounting = mixed?.Accounting ?? financial!.Accounting;
        if (staged.Treasury.HasClosedEconomicCycle &&
            staged.Treasury.LastSettledCargoUnitCode != policy.Cargo.CargoUnitCode)
            throw new InvalidOperationException(
                "Temporal market cannot change historical cargo units.");
        var credits = accounting.Accounts
            .Select(row => new FoundationCivilizationEconomicSettlementCredit(
                row.Civilization, row.SellerNetScaled, row.RevenueTaxScaled,
                row.TollIncomeScaled, row.SellerNetScaled +
                    row.RevenueTaxScaled + row.TollIncomeScaled)).ToArray();
        var quotes = FoundationPhysicalAuthoritativeTransportProjector
            .FromWorld(staged, incidence).Roads
            .ToDictionary(road => road.Edge,
                road => road.PhysicalCostMicroPerWholeCargoUnit);
        var nextFreight = staged.Transport.Edges.Select(edge =>
            new CivilizationSettledFreightQuote(edge.Edge,
                quotes[edge.Edge], edge.CargoMicroAtReferenceLoad, 0UL))
            .ToArray();
        var ev = new FoundationTemporalSalesSettledEvent(
            EventId.ForSystemPhase(context.Turn, StablePhaseId, 1UL),
            Hasher.Compute(beginning), Hasher.Compute(staged),
            staged.Revision, ordinal, calendar.Presence.ScheduleDigest,
            policy.Cargo.CargoUnitCode, calendar.TotalProductionMicro,
            accounting.GrossSalesScaled,
            accounting.PhysicalFreightScaled,
            accounting.NetSellerReceiptsScaled,
            accounting.RevenueTaxScaled,
            accounting.ExternalTollsScaled, credits,
            agriculture is null ? null : FoundationSettledFoodIntake.AttributeAccounting(beginning, calendar, accounting.Lines, agriculture.Commodities),
            financial?.OperationalQuotes, mixed is not null || policy.UseTemporalProgressiveDistribution,
            mixed is not null || policy.RequireSafeProgressiveRoutes, policy.UseBoundedSafeProgressiveRoutes,
            mixedSettlement?.CongestionResearch?.MaritimeAutonomy,
            mixedSettlement?.CongestionResearch?.UniversalConsolidation,
            mixedSettlement?.CongestionResearch?.ProceduralRiverNavigation == true,
            mixedSettlement?.CongestionResearch?.ProgressiveNaturalCosts == true,
            mixedSettlement?.CongestionResearch?.ReducedTransferCosts == true);
        if (System.Environment.GetEnvironmentVariable("GA_NEXT_R240N1_ROOT_AUDIT") == "1" &&
            System.Environment.GetEnvironmentVariable("GA_NEXT_R239C_SMOKE") == "1")
            FoundationSettledFoodIntake.ObserveRootNutrition(ordinal, beginning,
                ev.FoodIntake ?? throw new InvalidOperationException("Root audit requires settled food intake."));
        if (mixed is null)
            ev.AttachAuditedParticipantEdges(
                FoundationSettledTradeParticipantProjection.FromTemporalDistribution(
                    freightSource, incidence, policy.Cargo, financial!.Distribution));
        else
        {
            ev.AttachAuditedParticipantEdges(mixed.ParticipantCrossings);
            ev.AttachAuditedMixedParticipantGeometry(mixed.ParticipantGeometry);
            ev.AttachAuditedLogisticsCargo(mixed.LogisticsCargo);
        }
        // Explicit synthetic CI diagnostic only. Never alter the solver,
        // participant read contract, canonical state, or normal game output.
        if (mixed is null && System.Environment.GetEnvironmentVariable("GA_NEXT_R239F_TRADE_AUDIT") == "1" &&
            System.Environment.GetEnvironmentVariable("GA_NEXT_R239C_SMOKE") == "1")
        {
            var remote = accounting.Lines.Where(l => l.SourceTile != l.BuyerTile).ToArray();
            var worldEdges = financial!.Distribution.AllocationAudit.Freight.UsedEdges.Count;
            Console.WriteLine($"GA_NEXT_R239F_KERNEL cycle={ordinal} world_remote_deliveries={remote.Length} world_edges={worldEdges} world_freight_scaled={ev.PhysicalFreightScaled}");
            foreach (var owner in beginning.Civilizations.Civilizations)
            {
                var involved = remote.Where(l => l.Seller == owner || l.Buyer == owner).ToArray();
                var auditedEdges = ev.AuditedParticipantEdges![owner];
                ulong goods = involved.Aggregate(0UL, (sum, l) => checked(sum + l.GoodsMicro));
                string items = string.Join(",", involved.GroupBy(l => l.Commodity.Value).OrderBy(g => g.Key)
                    .Select(g => $"{g.Key}:{g.Aggregate(0UL, (sum, l) => checked(sum + l.GoodsMicro))}"));
                Console.WriteLine($"GA_NEXT_R239F_PARTICIPANT cycle={ordinal} owner={owner.Value} remote_deliveries={involved.Length} remote_goods_micro={goods} audited_edges={auditedEdges.Count} commodities={items}");
                if (involved.Length == 0 && auditedEdges.Count != 0)
                    throw new InvalidOperationException("Participant has audited crossings without remote accounting lines.");
            }
        }
        ev.AttachAuditedSellerCargo(mixed?.SellerCargo ?? FoundationSettledSellerCargo.FromDistribution(
            ordinal,policy.Cargo,financial!.Distribution));
        ev.AttachAuditedLocalPrices(FoundationSettledLocalPriceSnapshot.FromAccounting(
            ordinal, accounting.Lines));
        ev.AttachAuditedLocalEconomics(FoundationSettledLocalEconomics.FromClose(ordinal, calendar,
            accounting.Lines, ev.AuditedLocalPrices!, policy.Demand.Commodities, installed));
        if (System.Environment.GetEnvironmentVariable("GA_NEXT_R240A_SHADOW_AUDIT") == "1" &&
            System.Environment.GetEnvironmentVariable("GA_NEXT_R239C_SMOKE") == "1")
        {
            FoundationSustainabilityShadowAudit.Observe(staged, ordinal, calendar.Presence.Demand,
                installed, ev.AuditedLocalPrices!, accounting);
            FoundationRealizedMaintenance.Observe(staged, ordinal,
                ev.AuditedLocalEconomics!, accounting);
            if (auditWorkerDemand && provenance is not null)
            {
                var assetContributions = calendar.Presence.WorkerDemandContributions!
                    .Select(r => new FoundationAssetMaintenance.Contribution(r.Owner, r.Node,
                        r.Commodity, r.Worker, null, null, r.DemandMicro))
                    .Concat(provenance.Contributions.Select(r =>
                        new FoundationAssetMaintenance.Contribution(r.Owner, r.Node,
                            r.Commodity, null, r.Target, r.Edge, r.DemandMicro)));
                FoundationAssetMaintenance.Observe(ordinal, ev.AuditedLocalEconomics!,
                    assetContributions);
            }
        }
        if (System.Environment.GetEnvironmentVariable("GA_NEXT_R240B_SCALE_SCREEN") == "1" &&
            System.Environment.GetEnvironmentVariable("GA_NEXT_R239C_SMOKE") == "1")
            FoundationSustainabilityDemandScaleScreen.Evaluate(beginning, incidence, calendar, policy,
                signedFine, beginning.Constructions.IsInitialized ? beginning : staged, operationalPolicy, installed, ordinal);
        if (System.Environment.GetEnvironmentVariable("GA_NEXT_R240B1_COMPOSITION_SCREEN") == "1" &&
            System.Environment.GetEnvironmentVariable("GA_NEXT_R239C_SMOKE") == "1")
            FoundationSustainabilityDemandScaleScreen.EvaluateComposition(beginning, incidence, calendar, policy,
                signedFine, beginning.Constructions.IsInitialized ? beginning : staged, operationalPolicy, installed, ordinal);
        var amounts = ev.Credits.ToDictionary(c => c.Civilization,
            c => c.CashCreditScaled);
        var observed = retainLocalPriceHistory ? ev.AuditedLocalPrices!.Prices.Select(p =>
            new CivilizationObservedMarketPrice(p.Node, p.Commodity, p.PriceMicro, ordinal)) : null;
        var resourceHistory = (mixedSettlement?.RetainLogisticsCargoHistory == true || mixedSettlement?.CongestionResearch is not null)
            ? (ev.AuditedLogisticsCargo ?? throw new InvalidOperationException("Missing audited resource cargo."))
                .Rows.Select(r => new CivilizationSettledLogisticsResourceCargo(
                    (byte)r.Resource.Kind, r.Resource.Primary, r.Resource.Secondary, r.CargoMicro))
            : null;
        var state = staged.RecordAuditedEconomicCycle(
            ordinal, policy.Cargo.CargoUnitCode, amounts, nextFreight, observed, resourceHistory, mixed?.CongestionMemory);
        if (beginning.HumanEfficiency is { } efficiency)
        {
            if (!ReferenceEquals(staged.HumanEfficiency, efficiency) ||
                efficiency.SourceCycle != ordinal - 1UL || timeline is null || agriculture is null)
                throw new InvalidOperationException("Efficiency requires the preceding canonical ledger and actual food close.");
            var food = ev.FoodIntake ?? throw new InvalidOperationException("Missing canonical food intake.");
            var groups = food.GroupBy(r => r.Worker).ToDictionary(g => g.Key, g => g.ToArray());
            if (!groups.Keys.ToHashSet().SetEquals(beginning.Workers.Workers.Select(w => w.Id)))
                throw new InvalidOperationException("Efficiency intake must cover exactly the closing workers.");
            var rows = beginning.Workers.Workers.Select(w =>
            {
                var reading = FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,
                    groups[w.Id].Select(r => new FoundationRootNutritionInput(r.Commodity,
                        r.ConsumedMicro, efficiency.SubsistenceMicroPerWholeGood)),
                    efficiency.BetaNumerator, efficiency.BetaDenominator);
                return new FoundationWorkerEfficiencyRecord(w.Id, w.Owner, reading.EfficiencyMicro);
            }).ToArray();
            state = state.RecordAuditedHumanEfficiency(ordinal, rows);
        }
        state = state.AdvanceRevision();
        return (ev, state);
    }

    private static bool HashedBeginningInvalid(
        WorldState start, WorldState end, int investments) =>
        !start.EdgeTravels.IsInitialized ||
        start.WorldBinding != end.WorldBinding ||
        start.Civilizations != end.Civilizations ||
        (investments == 0 &&
            (start.Transport != end.Transport || start.Treasury != end.Treasury)) ||
        (investments > 0 &&
            (start.Treasury.LastSettledEconomicCycleOrdinal !=
                end.Treasury.LastSettledEconomicCycleOrdinal ||
             start.Treasury.LastSettledCargoUnitCode !=
                end.Treasury.LastSettledCargoUnitCode)) ||
        start.Workers.Workers.Count != end.Workers.Workers.Count;

    private static void RequireIdentical(
        FoundationTemporalSalesSettledEvent received,
        FoundationTemporalSalesSettledEvent expected)
    {
        if (received.Id != expected.Id ||
            received.BeginningHash != expected.BeginningHash ||
            received.PreSettlementHash != expected.PreSettlementHash ||
            received.PreSettlementRevision != expected.PreSettlementRevision ||
            received.EconomicCycleOrdinal != expected.EconomicCycleOrdinal ||
            received.ScheduleDigest != expected.ScheduleDigest ||
            received.CargoUnitCode != expected.CargoUnitCode ||
            received.ProducedGoodsMicro != expected.ProducedGoodsMicro ||
            received.UsedProgressiveDistribution != expected.UsedProgressiveDistribution ||
            received.UsedSafeProgressiveRoutes != expected.UsedSafeProgressiveRoutes ||
            received.UsedBoundedSafeProgressiveRoutes != expected.UsedBoundedSafeProgressiveRoutes ||
            received.MaritimeAutonomy != expected.MaritimeAutonomy ||
            received.UniversalConsolidation != expected.UniversalConsolidation ||
            received.ProceduralRiverNavigation != expected.ProceduralRiverNavigation ||
            received.ProgressiveNaturalCosts != expected.ProgressiveNaturalCosts ||
            received.ReducedTransferCosts != expected.ReducedTransferCosts ||
            received.GrossSalesScaled != expected.GrossSalesScaled ||
            received.PhysicalFreightScaled != expected.PhysicalFreightScaled ||
            received.SellerNetScaled != expected.SellerNetScaled ||
            received.TaxesScaled != expected.TaxesScaled ||
            received.ExternalTollsScaled != expected.ExternalTollsScaled ||
            received.TotalCivilizationCreditsScaled !=
                expected.TotalCivilizationCreditsScaled ||
            !received.Credits.SequenceEqual(expected.Credits) ||
            received.UsesMixedFreight != expected.UsesMixedFreight ||
            (expected.UsesMixedFreight &&
                !FoundationMixedTradeParticipantProjection.Identical(
                    received.AuditedMixedParticipantGeometry, expected.AuditedMixedParticipantGeometry)) ||
            !FoundationSettledTradeParticipantProjection.Identical(
                received.AuditedParticipantEdges, expected.AuditedParticipantEdges) ||
            (received.AuditedLogisticsCargo is not null &&
                (expected.AuditedLogisticsCargo is null ||
                 !received.AuditedLogisticsCargo.Identical(expected.AuditedLogisticsCargo))) ||
            (received.AuditedSellerCargo is not null &&
                (expected.AuditedSellerCargo is null || !received.AuditedSellerCargo.Identical(expected.AuditedSellerCargo))) ||
            (received.AuditedLocalPrices is not null &&
                (expected.AuditedLocalPrices is null || !received.AuditedLocalPrices.Identical(expected.AuditedLocalPrices))) ||
            (received.AuditedLocalEconomics is not null &&
                (expected.AuditedLocalEconomics is null || !received.AuditedLocalEconomics.Identical(expected.AuditedLocalEconomics))) ||
            (received.FoodIntake is null) != (expected.FoodIntake is null) ||
            (received.FoodIntake is not null && !received.FoodIntake.SequenceEqual(expected.FoodIntake!)) ||
            (received.OperationalQuotes is null) != (expected.OperationalQuotes is null) ||
            (received.OperationalQuotes is not null && !received.OperationalQuotes.SequenceEqual(expected.OperationalQuotes!)))
            throw new InvalidOperationException(
                "Forgery, duplicate, or stale temporal sale/cash journal event.");
    }

    private sealed class ReplayExecutor : ISimulationEventExecutor
    {
        private readonly WorldState _beginning;
        private readonly FoundationEdgeTravelEventExecutor _travel;
        private readonly PhysicalTacticalWorkerMoveEventExecutor _local;
        private readonly PhysicalTacticalIncidenceMap _incidence;
        private readonly FoundationAuthoritativeEconomicSettlementPolicy _policy;
        private readonly FoundationFineFirstPhysicalGeography? _signedFine;
        private readonly List<FoundationEdgeTravelTurnEvent> _events = new();
        private readonly List<PhysicalTacticalWorkerMovedEvent> _localEvents = new();
        private readonly HashSet<PhysicalWorkerId> _orderedWorkers = new();
        private readonly FoundationMonetaryInfrastructureEventExecutor? _investment;
        private readonly ISimulationEventExecutor? _construction;
        private bool _constructionWorkSeen;
        private bool _travelsStarted;
        private bool _investmentsStarted;
        private int _investmentCount;
        private bool _closed;
        private bool _birthsSeen;
        private bool _navalSeen;
        private readonly bool _navalSettlement;
        private readonly bool _growth;
        private readonly bool _automaticBirths;
        private readonly FoundationAgriculturalProductionPolicy? _agriculture;
        private readonly FoundationOperationalFreightShadowPolicy? _operationalPolicy;
        private readonly FoundationInventoryDemandProjector? _inventoryDemand;
        private readonly FoundationMixedTemporalSettlementConfiguration? _mixedSettlement;
        private readonly FoundationPersistentWorkerTurnScheduler? _scheduler;
        private readonly FoundationFundedWorkerIntentJournal? _fundedIntents;
        private readonly HashSet<EventId> _persistentIds = new();
        public FoundationPersistentWorkerTurnEvent? VerifiedTimeline { get; private set; }
        internal WorldState? VerifiedCalendarOpening { get; private set; }
        public FoundationPurchasedDemographicFundingEvent? VerifiedDemographicFunding { get; private set; }

        public IReadOnlyList<FoundationEdgeTravelTurnEvent> VerifiedPhysicalEvents => _events;
        public IReadOnlyList<PhysicalTacticalWorkerMovedEvent> VerifiedLocalEvents => _localEvents;
        public bool IsClosed => _closed && (!(_growth || _beginning.PurchasedDemography.IsInitialized) || _birthsSeen) && (!_navalSettlement || _navalSeen);
        public int VerifiedInvestmentCount => _investmentCount;

        public ReplayExecutor(
            WorldState beginning, PhysicalTacticalWorkerMoveEventExecutor movement,
            FoundationGroundEdgeTravelTimePolicy movementPolicy,
            PhysicalTacticalIncidenceMap incidence,
            FoundationAuthoritativeEconomicSettlementPolicy policy,
            FoundationFineFirstPhysicalGeography? signedFine,
            FoundationMonetaryInfrastructureEventExecutor? investment,
            FoundationConstructionCollectiveTurnPhase? constructionPhase,
            FoundationPersistentWorkerTurnScheduler? persistentScheduler,
            FoundationFundedWorkerIntentJournal? fundedIntents, bool enableDemographicGrowth, FoundationAgriculturalProductionPolicy? agriculture, FoundationOperationalFreightShadowPolicy? operationalPolicy, bool enableNavalSettlement,
            FoundationInventoryDemandProjector? inventoryDemand, bool automaticBirths,
            FoundationMixedTemporalSettlementConfiguration? mixedSettlement)
        {
            _beginning = beginning;
            _mixedSettlement = mixedSettlement;
            // Persistent land calendar, opening capital and installed
            // demand now reuse the normal replay and food attribution.
            // Operational quotes and actual naval worker presence still
            // require separate integration; do not silently drop either.
            if (mixedSettlement is not null && (signedFine is null ||
                !ReferenceEquals(policy, mixedSettlement.Gameplay.Settlement) ||
                operationalPolicy is not null || enableNavalSettlement ||
                beginning.EdgeTravels.NavalVoyages is not null ||
                (policy.UseTemporalProgressiveDistribution && !policy.RequireSafeProgressiveRoutes)))
                throw new InvalidOperationException("Mixed journal requires signed capital-only land worker scheduling and safe progressive policy.");
            _navalSettlement = enableNavalSettlement;
            if (_navalSettlement && (beginning.EdgeTravels.NavalCargoMicroPerWorker is null || persistentScheduler is null || operationalPolicy is not null))
                throw new InvalidOperationException("Naval settlement requires priced persistent capital-only freight.");
            if (!_navalSettlement && beginning.Treasury.LastNavalSettlementCycleOrdinal.HasValue)
                throw new InvalidOperationException("Cannot disable deployed naval settlement.");
            _growth = enableDemographicGrowth;
            _automaticBirths = automaticBirths;
            if (_automaticBirths && (!_growth || signedFine is null || persistentScheduler is null ||
                beginning.EdgeTravels.NavalVoyages is not null ||
                beginning.Workers.Workers.Any(w => !w.BirthWaitTurns.HasValue || w.UniformCityDemography)))
                throw new InvalidOperationException("Automatic birth policy requires signed persistent individual land growth.");
            if (beginning.PurchasedDemography.IsInitialized &&
                (_growth || beginning.EdgeTravels.NavalVoyages is not null || _navalSettlement ||
                 persistentScheduler is null || signedFine is null))
                throw new InvalidOperationException("Purchased demography requires signed land persistent settlement without legacy growth.");
            _agriculture = agriculture;
            _operationalPolicy = operationalPolicy;
            _inventoryDemand = inventoryDemand;
            operationalPolicy?.RequireValid();
            if (operationalPolicy is not null && (signedFine is null || persistentScheduler is null))
                throw new InvalidOperationException("Operational freight requires signed persistent scheduling.");
            if (agriculture is not null && (persistentScheduler is null || !ReferenceEquals(signedFine, agriculture.Geography)))
                throw new InvalidOperationException("Crop policy requires the same signed geography and persistent timeline.");
            if (_growth && (persistentScheduler is null || beginning.CityResidences.IsInitialized))
                throw new InvalidOperationException("Growth requires persistent physical census without legacy home schema.");
            _travel = new FoundationEdgeTravelEventExecutor(movement, movementPolicy);
            _local = movement;
            _incidence = incidence;
            _policy = policy;
            _signedFine = signedFine;
            _investment = investment;
            _scheduler = persistentScheduler;
            var minerals = _scheduler?.MineralPolicy;
            if (beginning.ProductiveInfrastructure.HasMineralReferences != (minerals is not null))
                throw new InvalidOperationException("Mineral collective policy and productive ledger must match.");
            if (minerals is not null &&
                (!ReferenceEquals(signedFine, minerals.Geography) || beginning.WorldBinding != minerals.WorldBinding ||
                 !beginning.ProductiveInfrastructure.References.SequenceEqual(
                    FoundationTechnicalProductionCatalog.ProductiveReferences(beginning.ProductiveInfrastructure.References
                        .Single(r => r.Activity == FoundationProductiveActivity.Agriculture).ConstructionMoneyMicro)
                        .OrderBy(r => r.Activity).ThenBy(r => r.Mineral)) ||
                 !policy.Demand.Commodities.Select(c => c.Value).OrderBy(v => v).SequenceEqual(Enumerable.Range(1, 20).Select(v => (uint)v)) ||
                 !policy.Cargo.Commodities.Select(c => c.Value).OrderBy(v => v).SequenceEqual(Enumerable.Range(1, 20).Select(v => (uint)v))))
                throw new InvalidOperationException("Mineral market requires exact signed world, technical references and twenty commodities.");
            _fundedIntents = fundedIntents;
            if (beginning.WorkerOrders.IsInitialized != (_scheduler is not null) ||
                (_scheduler is not null && (_fundedIntents is null || constructionPhase is not null)))
                throw new InvalidOperationException("Persistent replay requires matching exclusive executor configuration.");
            if (_scheduler is null && beginning.Constructions.IsInitialized != (constructionPhase is not null))
                throw new InvalidOperationException("Construction replay requires matching opt-in phase.");
            _construction = constructionPhase?.CreateReplayExecutor(movement);
        }

        public WorldState Execute(WorldState state, ISimulationEvent ev,
            SimulationContext context)
        {
            if (_closed)
            {
                if (_navalSeen) throw new InvalidOperationException("Naval settlement is the final event.");
                if (_beginning.PurchasedDemography.IsInitialized)
                {
                    if (_birthsSeen || ev is not FoundationPurchasedDemographicBirthEvent purchased ||
                        VerifiedDemographicFunding is null)
                        throw new InvalidOperationException("Expected exactly one purchased birth close.");
                    var result = FoundationPurchasedDemographicClose.ReplayBirth(_beginning, state,
                        VerifiedDemographicFunding, _local, context, purchased);
                    _birthsSeen = true;
                    return result;
                }
                if (_navalSettlement && (!_growth || _birthsSeen) && ev is FoundationNavalSettlementEvent naval)
                {
                    var result = FoundationNavalSettlement.Replay(_beginning, state, VerifiedTimeline!, context, naval);
                    _navalSeen = true;
                    return result;
                }
                if (!_growth || _birthsSeen || ev is not FoundationPhysicalBirthBatchEvent birth)
                    throw new InvalidOperationException("Unexpected event after economic close.");
                var next = FoundationPersistentDemographicClose.Replay(_beginning, state,
                    VerifiedTimeline!, _policy.Demand, _local, context, birth, _automaticBirths, _signedFine);
                _birthsSeen = true;
                return next;
            }
            if (ev is FoundationPurchasedDemographicFundingEvent funding)
            {
                if (!_beginning.PurchasedDemography.IsInitialized || VerifiedTimeline is null ||
                    VerifiedDemographicFunding is not null || !_persistentIds.Add(ev.Id) ||
                    funding.Commands.Any(c => _persistentIds.Contains(new EventId(c.Id, 1UL))))
                    throw new InvalidOperationException("Duplicate or misplaced demographic funding.");
                var verified = FoundationPurchasedDemographicClose.ReplayFunding(
                    _beginning, state, _signedFine!, context, funding);
                VerifiedDemographicFunding = verified.Verified;
                _investmentCount++;
                return verified.Next;
            }
            if (_scheduler is not null && ev is not FoundationTemporalSalesSettledEvent)
            {
                if (VerifiedTimeline is not null || !_persistentIds.Add(ev.Id))
                    throw new InvalidOperationException("Duplicate or late persistent operation.");
                if (ev is FoundationPersistentOrderEditEvent)
                    return new FoundationPersistentOrderEditJournal().Execute(state, ev, context);
                if (ev is FoundationFundedWorkerIntentEvent or FoundationProductiveFundingEvent)
                {
                    var funded = _fundedIntents!.Execute(state, ev, context);
                    _investmentCount++;
                    return funded;
                }
                if (ev is FoundationPersistentWorkerTurnEvent timeline)
                {
                    var next = _scheduler.Execute(state, timeline, context);
                    VerifiedTimeline = timeline;
                    if (_scheduler.MineralPolicy is not null) VerifiedCalendarOpening = state;
                    _investmentCount++; // scheduler may activate funded capital
                    return next;
                }
                throw new InvalidOperationException("Legacy operations cannot compete with persistent scheduling.");
            }
            if (ev is PhysicalTacticalWorkerMovedEvent local)
            {
                if (_travelsStarted || _investmentsStarted ||
                    local.Id.Turn != context.Turn ||
                    local.Source != local.Destination ||
                    local.TraversedEdge.HasValue ||
                    !_orderedWorkers.Add(local.WorkerId))
                    throw new InvalidOperationException(
                        "Temporal local orders require one canonical in-place event per worker.");
                var next = _local.Execute(state, local, context);
                _localEvents.Add(local);
                return next;
            }
            if (ev is FoundationEdgeTravelTurnEvent travel)
            {
                if (_investmentsStarted || travel.Id.Turn != context.Turn ||
                    !_orderedWorkers.Add(travel.WorkerId))
                    throw new InvalidOperationException(
                        "Duplicate physical traveler or mixed economic turns.");
                var next = _travel.Execute(state, travel, context);
                _travelsStarted = true;
                _events.Add(travel);
                return next;
            }
            if (ev is FoundationConstructionFundedEvent || ev is FoundationConstructionWorkBatchEvent)
            {
                if (_construction is null || _constructionWorkSeen)
                    throw new InvalidOperationException("Unexpected construction event or duplicate work batch.");
                if (ev is FoundationConstructionWorkBatchEvent batch)
                {
                    if (batch.Commands.Any(c => !_orderedWorkers.Add(c.WorkerId)))
                        throw new InvalidOperationException("Construction worker has competing orders.");
                    _constructionWorkSeen = true;
                }
                _investmentsStarted = true;
                var next = _construction.Execute(state, ev, context);
                _investmentCount = checked(_investmentCount + 1);
                return next;
            }
            if (ev is FoundationMonetaryInfrastructureInvestedEvent capital)
            {
                if (_investment is null || capital.Id.Turn != context.Turn)
                    throw new InvalidOperationException(
                        "Capital investments require a verified world-bound event executor.");
                _investmentsStarted = true;
                var next = _investment.Execute(state, capital, context);
                _investmentCount = checked(_investmentCount + 1);
                return next;
            }
            if (ev is not FoundationTemporalSalesSettledEvent monetary ||
                monetary.Id.Turn != context.Turn)
                throw new InvalidOperationException(
                    "Only canonical physical movements and one temporal SYSTEM sale are allowed.");
            if (_beginning.PurchasedDemography.IsInitialized && VerifiedDemographicFunding is null)
                throw new InvalidOperationException("Missing demographic funding before sale.");
            var (derived, after) = Derive(_beginning, state, _events,
                _localEvents, _investmentCount, _incidence, _policy,
                context, _signedFine, VerifiedTimeline, _agriculture, _operationalPolicy,
                _scheduler?.UsesLocalPriceAllocation == true, _navalSettlement,
                _scheduler?.MineralPolicy, VerifiedCalendarOpening, _inventoryDemand, _mixedSettlement);
            RequireIdentical(monetary, derived);
            // Older journals need not carry derived local prices. Rebuild
            // them only from the already independently verified close.
            if (monetary.AuditedLogisticsCargo is null && derived.AuditedLogisticsCargo is not null)
                monetary.AttachAuditedLogisticsCargo(derived.AuditedLogisticsCargo);
            if (monetary.AuditedSellerCargo is null && derived.AuditedSellerCargo is not null)
                monetary.AttachAuditedSellerCargo(derived.AuditedSellerCargo);
            if (monetary.AuditedLocalPrices is null)
                monetary.AttachAuditedLocalPrices(derived.AuditedLocalPrices!);
            if (monetary.AuditedLocalEconomics is null)
                monetary.AttachAuditedLocalEconomics(derived.AuditedLocalEconomics!);
            _closed = true;
            return after;
        }
    }
}
