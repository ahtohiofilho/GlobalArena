using GlobalArena.Runtime;
using GlobalArena.World;
using Session = GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefAdmittedNaturalTerminal(CivilizationId Seller,FoundationAquaticBankAccess Access);

/// <summary>In-memory replay witness for one timed economic close. Not an
/// authenticated or persisted event, not a treasury credit authorization.
/// The precise immutable policy objects remain attached to the witness.
/// Rebuild allocation and route audits independently rather than importing
/// a caller's money, history or discovery rows.</summary>
internal sealed record SuefTimedCloseWitness(
    WorldStateHash Beginning,WorldStateHash Ending,string ScheduleDigest,
    SuefPhysicalCalendarPolicy TimePolicy,
    FoundationAuthoritativeEconomicSettlementPolicy Settlement,
    SuefEconomicCyclePolicy CyclePolicy,SuefBoundNaturalLogistics Provider,
    IReadOnlyList<SuefFounderStep> Commands,
    IReadOnlyList<SuefFounderStep> AutomaticMigrationCommands,
    IReadOnlyList<SuefEdgeFundingOrder> Funding,
    IReadOnlyList<FoundationConstructionWorkerAssignment> Construction,
    IReadOnlyList<SuefPaidServiceOrder> ServiceOrders,
    IReadOnlyList<SuefLocalActivityOrder> ActivityOrders,
    IReadOnlyList<SuefProductiveFundingOrder> ProductiveFunding,
    IReadOnlyList<FoundationProductiveWorkerAssignment> ProductiveConstruction,
    IReadOnlyList<SuefLocalOccupationOrder> OccupationOrders,
    bool ReassessActive,
    IReadOnlyList<SuefGrowthPurchaseOrder> GrowthOrders,
    IReadOnlyList<SuefGrowthPurchaseReservation> GrowthReservations,
    IReadOnlyList<PhysicalTacticalTileId> LocalEventNodes,
    IReadOnlyList<PhysicalTacticalTileId> MarketEventNodes,
    IReadOnlyList<PhysicalTacticalTileId> LogisticsEventNodes,
    IReadOnlyList<FoundationPersistentWorkerSlice> Timeline,
    IReadOnlyList<SuefCalendarMotionEvent> MotionEvents,
    IReadOnlyList<FoundationPriorNodeWork> ClosedWork,
    IReadOnlyList<SuefAdmittedNaturalTerminal> AdmittedTerminals,
    IReadOnlyList<FoundationPhysicalCommodityDemandLine> Demand,
    IReadOnlyList<FoundationPhysicalSupplyLot> Supply,
    IReadOnlyList<FoundationPhysicalEconomicAccountingLine> Lines,
    IReadOnlyList<FoundationPhysicalEconomicAccountTotal> Accounts,
    SuefAquaticResourceScope.Shared.Checkpoint History)
{
    internal bool TileProductivity {get;init;}
    // In-memory counterfactual only; never admitted by canonical replay.
    internal bool HypotheticalGrowth {get;init;}
    internal SuefElectricalTurn? Electrical { get; init; }
    internal IReadOnlyList<SuefElectricalFundingOrder> ElectricalFunding { get; init; }=Array.Empty<SuefElectricalFundingOrder>();
    internal IReadOnlyList<SuefElectricalWorkOrder> ElectricalWork { get; init; }=Array.Empty<SuefElectricalWorkOrder>();
    internal IReadOnlyList<SuefMilitaryUnitDemand> MilitaryDemand {get;init;}=Array.Empty<SuefMilitaryUnitDemand>();
    internal IReadOnlyList<SuefMilitaryUnitDemand> UnreachableMilitaryDemand {get;init;}=Array.Empty<SuefMilitaryUnitDemand>();
    internal IReadOnlyList<SuefMilitarySupplyPolicy.LastLegClaim> MilitaryLastLeg {get;init;}=Array.Empty<SuefMilitarySupplyPolicy.LastLegClaim>();
    internal IReadOnlyList<SuefMilitaryUnitDemand> MilitaryProcurement=>SuefMilitarySupplyPolicy.AdmittedClaims(MilitaryDemand,UnreachableMilitaryDemand);
    internal IReadOnlyList<SuefMilitaryInfrastructureOrder> MilitaryInfrastructure {get;init;}=Array.Empty<SuefMilitaryInfrastructureOrder>();
    internal IReadOnlyList<SuefMilitaryHostilityOrder> MilitaryHostility {get;init;}=Array.Empty<SuefMilitaryHostilityOrder>();
    internal IReadOnlyList<SuefMilitaryEngagementOrder> MilitaryEngagements {get;init;}=Array.Empty<SuefMilitaryEngagementOrder>();
    internal IReadOnlyList<SuefMilitaryEngagementOrder> MilitaryRetaliations {get;init;}=Array.Empty<SuefMilitaryEngagementOrder>();
    internal IReadOnlyList<SuefMilitaryMoveOrder> MilitaryMoves {get;init;}=Array.Empty<SuefMilitaryMoveOrder>();
    internal IReadOnlyList<SuefMilitaryNauticalTraversal> MilitaryNauticalTraversals {get;init;}=Array.Empty<SuefMilitaryNauticalTraversal>();
    internal IReadOnlyList<SuefMilitaryCoastalTraversal> MilitaryCoastalTraversals {get;init;}=Array.Empty<SuefMilitaryCoastalTraversal>();
    internal IReadOnlyList<SuefMilitaryGroundTraversal> MilitaryGroundTraversals {get;init;}=Array.Empty<SuefMilitaryGroundTraversal>();
    internal IReadOnlyList<SuefMilitaryMovementContact> MilitaryContacts {get;init;}=Array.Empty<SuefMilitaryMovementContact>();
    internal IReadOnlyList<SuefMilitaryPurchaseOrder> MilitaryPurchases {get;init;}=Array.Empty<SuefMilitaryPurchaseOrder>();
    internal IReadOnlyList<SuefIndustrialFundingOrder> IndustrialFunding { get; init; }=Array.Empty<SuefIndustrialFundingOrder>();
    internal IReadOnlyList<SuefIndustrialWorkOrder> IndustrialWork { get; init; }=Array.Empty<SuefIndustrialWorkOrder>();
}

/// <summary>Bind one verified calendar to one independently audited
/// close. Natural costs and rights remain unchanged; seller visibility
/// is captured at end of the completed movements, for settlement only.
/// Never retroactively use that knowledge for earlier movement admission
/// or authorize ports by the current turn's labor. No state publication.</summary>
internal sealed class SuefTimedEconomicClose
{
    internal SuefPhysicalCalendar Physical { get; }
    internal SuefBoundNaturalLogistics.Opening Logistics { get; }
    internal SuefEconomicCycle Economic { get; }
    internal SuefTimedCloseWitness Witness { get; }
    internal SuefAquaticResourceScope.Shared.Checkpoint? PriorLogisticsHistory {get;}
    internal SuefBoundNaturalLogistics EffectiveProvider { get; }

    private SuefTimedEconomicClose(SuefPhysicalCalendar physical,SuefBoundNaturalLogistics.Opening logistics,
        SuefEconomicCycle economic,SuefTimedCloseWitness witness,SuefBoundNaturalLogistics effectiveProvider,
        SuefAquaticResourceScope.Shared.Checkpoint? priorLogisticsHistory)
    {
        Physical=physical; Logistics=logistics; Economic=economic; Witness=witness; EffectiveProvider=effectiveProvider;
        PriorLogisticsHistory=priorLogisticsHistory;
    }

    internal static SuefTimedEconomicClose Evaluate(Session session,IEnumerable<SuefFounderStep> commands,
        SuefPhysicalCalendarPolicy time,SuefBoundNaturalLogistics provider,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy policy,
        SuefFirstEconomicPublication? previous=null,IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null,
        IEnumerable<SuefElectricalFundingOrder>? electricalFunding=null,
        IEnumerable<SuefElectricalWorkOrder>? electricalWork=null,
        IEnumerable<SuefIndustrialFundingOrder>? industrialFunding=null,
        IEnumerable<SuefIndustrialWorkOrder>? industrialWork=null,IEnumerable<SuefMilitaryPurchaseOrder>? militaryPurchases=null,IEnumerable<SuefMilitaryMoveOrder>? militaryMoves=null,IEnumerable<SuefMilitaryEngagementOrder>? militaryEngagements=null,IEnumerable<SuefMilitaryHostilityOrder>? militaryHostility=null,IEnumerable<SuefMilitaryInfrastructureOrder>? militaryInfrastructure=null,bool tileProductivity=false,FoundationTileSpecializationState? tileSpecialization=null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(settlement);
        ArgumentNullException.ThrowIfNull(policy);
        policy.RequireValid();
        var beginning=session.Current;
        if (beginning.Revision!=(previous?.Economic.Ordinal ?? 0UL) ||
            (previous is not null && (beginning.Treasury.LastSettledCargoUnitCode!=policy.Cargo.CargoUnitCode ||
                previous.Hash!=new CanonicalWorldStateHasher().Compute(beginning))))
            throw new InvalidOperationException("Timed close requires its preceding economic cycle.");
        var roster=beginning.Civilizations.Civilizations;
        var taxes=settlement.TaxRates.ToDictionary(r=>r.Civilization,r=>r.GrossRevenueBasisPoints);
        if (!ReferenceEquals(policy.Cargo,settlement.Cargo) || !roster.ToHashSet().SetEquals(taxes.Keys))
            throw new ArgumentException("Exact tax roster and cargo policy required.");
        var unitMoves=militaryMoves?.ToArray()??Array.Empty<SuefMilitaryMoveOrder>();
        if(unitMoves.Any(o=>o is null))throw new ArgumentException("Null military movement.");
        if(unitMoves.Any(o=>o.IsQualified)&&
            (provider.Policy.RiverLoadCongestion!=true||provider.MilitaryUnits?.Supply?.TemporalSupply!=true||
             provider.MilitaryUnits?.UnifiedTemporalMovement!=true||provider.MilitaryUnits?.TemporalFixedDomains!=true||
             provider.MilitaryUnits?.SurfaceNavalEnabled!=true||provider.MilitaryUnits?.PersistentEmbarkation!=true))
            throw new InvalidOperationException("Qualified river movement requires the integrated publication contract.");
        if(provider.MilitaryUnits?.SimultaneousGroundMovement==true)
            unitMoves=unitMoves.OrderBy(o=>o.Unit.Value).ToArray();
        var engagements=militaryEngagements?.ToArray()??Array.Empty<SuefMilitaryEngagementOrder>();
        if(engagements.Any(o=>o is null))throw new ArgumentException("Null military engagement.");
        if(provider.MilitaryUnits?.SimultaneousCombat==true)
            engagements=engagements.OrderBy(o=>o.Attacker.Value).ThenBy(o=>o.Defender.Value).ToArray();
        var combat=provider.MilitaryUnits?.Combat;
        combat?.RequireRoster(roster);
        var declarations=militaryHostility?.ToArray()??Array.Empty<SuefMilitaryHostilityOrder>();
        var infrastructure=militaryInfrastructure?.ToArray()??Array.Empty<SuefMilitaryInfrastructureOrder>();
        var diplomacy=beginning.Diplomacy;
        if(declarations.Length!=0)
        {
            if(combat is null || engagements.Length!=0 || infrastructure.Length!=0)
                throw new InvalidOperationException("Declare hostility separately from engagements.");
            diplomacy=combat.Declare(diplomacy,roster,declarations);
        }
        IReadOnlyList<SuefMilitaryEngagementOrder> retaliations=Array.Empty<SuefMilitaryEngagementOrder>();
        if(engagements.Length!=0)
        {
            if(combat is null)throw new InvalidOperationException("Military engagement disabled.");
            var known=new Dictionary<CivilizationId,HashSet<(PhysicalTacticalTileId,PhysicalTacticalTileId)>>();
            bool Known(CivilizationId owner,PhysicalTacticalTileId a,PhysicalTacticalTileId b)
            {
                if(!known.TryGetValue(owner,out var crossings))
                    known.Add(owner,crossings=session.KnownLand(owner).Crossings
                        .SelectMany(c=>new[]{(c.A,c.B),(c.B,c.A)}).ToHashSet());
                return crossings.Contains((a,b));
            }
            var catalogue=provider.MilitaryUnits;
            var rangeGraphs=new Dictionary<CivilizationId,SuefGroundEngagementRange>();
            SuefVisibilitySnapshot? visibility=null;
            var detectedByOwner=new Dictionary<CivilizationId,HashSet<MilitaryUnitId>>();
            bool InRange(MilitaryUnitRuntimeState a,MilitaryUnitRuntimeState b)
            {
                if(catalogue?.Detection is { } detection)
                {
                    if(!detectedByOwner.TryGetValue(a.Owner,out var detected))
                    {
                        visibility??=SuefVisibilitySnapshot.Build(previous?.State??beginning,provider.Geography,previous,detection);
                        detected=visibility.For(a.Owner).DetectedMilitary.Select(u=>u.Unit).ToHashSet();
                        detectedByOwner.Add(a.Owner,detected);
                    }
                    if(!detected.Contains(b.Id))return false;
                }
                if(a.Position?.River.HasValue==true||b.Position?.River.HasValue==true)
                {
                    if(catalogue?.SurfaceNavalEnabled!=true||catalogue.ProfileFor(a)!.Range==0U)
                        return false;
                    if(a.IsAir||b.IsAir)
                    {
                        var aircraft=a.IsAir?a:b;
                        var vessel=a.IsAir?b:a;
                        return catalogue.AirEnabled&&vessel.IsAtSea&&
                            aircraft.Position?.Tile is { } airTile&&vessel.Position?.River is { } riverEdge&&
                            provider.KnownMilitaryAirRiverRange(session.Knowledge(a.Owner),airTile,riverEdge);
                    }
                    // Preserve the naval/land separation and one-join range.
                    return a.IsAtSea&&b.IsAtSea&&
                        !a.IsAir&&!b.IsAir&&catalogue.ProfileFor(a)!.Range>0U&&
                        provider.KnownMilitaryWaterJoin(session.Knowledge(a.Owner),a.Position!.Value,b.Position!.Value,
                            catalogue.SubmarineEnabled&&a.IsSubmerged!=b.IsSubmerged);
                }
                if(catalogue?.AirEnabled==true && (a.IsAir || b.IsAir))
                    return catalogue.ProfileFor(a)!.Range>0U && (a.TacticalTile==b.TacticalTile
                        ?session.IsKnownMilitaryAirTile(a.Owner,a.TacticalTile!.Value)
                        :session.IsKnownMilitaryAirCrossing(a.Owner,a.TacticalTile!.Value,b.TacticalTile!.Value));
                if(catalogue?.SurfaceNavalEnabled==true && (a.IsAtSea || b.IsAtSea))
                    return a.IsAtSea && b.IsAtSea && catalogue.ProfileFor(a)!.Range>0U &&
                        (catalogue.SubmarineEnabled && a.IsSubmerged!=b.IsSubmerged && a.TacticalTile==b.TacticalTile
                            ?session.IsKnownMilitaryOcean(a.Owner,a.TacticalTile!.Value)
                            :session.IsKnownMilitarySeaCrossing(a.Owner,a.TacticalTile!.Value,b.TacticalTile!.Value));
                if(!rangeGraphs.TryGetValue(a.Owner,out var graph))
                {
                    visibility??=SuefVisibilitySnapshot.Build(previous?.State??beginning,provider.Geography,previous,catalogue?.Detection);
                    graph=new SuefGroundEngagementRange(session.KnownLand(a.Owner).Crossings.Select(c=>(c.A,c.B)),
                        visibility.For(a.Owner).UnitVisible);
                    rangeGraphs.Add(a.Owner,graph);
                }
                return graph.CanReach(a.TacticalTile!.Value,b.TacticalTile!.Value,catalogue!.ProfileFor(a)!.Range);
            }
            combat.Validate(beginning.Warfare.Units,engagements,unitMoves.Select(o=>o.Unit),Known,beginning.Diplomacy,catalogue,InRange);
            if(catalogue?.GroundRangeEnabled==true)
            {
                var units=beginning.Warfare.Units.ToDictionary(u=>u.Id);
                retaliations=Array.AsReadOnly(engagements.Select(o=>(Source:units[o.Defender],Target:units[o.Attacker]))
                    .Where(p=>catalogue.CanEngage(p.Source,p.Target) && InRange(p.Source,p.Target))
                    .Select(p=>new SuefMilitaryEngagementOrder(p.Source.Owner,p.Source.Id,p.Target.Id))
                    .Distinct().OrderBy(o=>o.Attacker.Value).ThenBy(o=>o.Defender.Value).ToArray());
            }
        }
        if(infrastructure.Length!=0)
            SuefMilitaryInfrastructureDamage.Validate(session,combat,infrastructure,unitMoves.Select(o=>o.Unit)
                .Concat(engagements.SelectMany(o=>new[]{o.Attacker,o.Defender})),provider.MilitaryUnits);
        var purchases=militaryPurchases?.ToArray()??Array.Empty<SuefMilitaryPurchaseOrder>();
        if(purchases.Any(o=>o is null))throw new ArgumentException("Null military purchase.");
        var factoryFunding=industrialFunding?.ToArray()??Array.Empty<SuefIndustrialFundingOrder>();
        var factoryWork=industrialWork?.ToArray()??Array.Empty<SuefIndustrialWorkOrder>();
        if(factoryFunding.Any(o=>o is null)||factoryWork.Any(o=>o is null))throw new ArgumentException("Null industrial order.");
        var energyFunding=electricalFunding?.ToArray()??Array.Empty<SuefElectricalFundingOrder>();
        var energyWork=electricalWork?.ToArray()??Array.Empty<SuefElectricalWorkOrder>();
        if(energyFunding.Any(o=>o is null) || energyWork.Any(o=>o is null))
            throw new ArgumentException("Null electrical order.");
        var orders=funding?.ToArray() ?? Array.Empty<SuefEdgeFundingOrder>();
        var assignments=construction?.ToArray() ?? Array.Empty<FoundationConstructionWorkerAssignment>();
        var changes=serviceOrders?.ToArray() ?? Array.Empty<SuefPaidServiceOrder>();
        var effectiveProvider=provider.ApplyServiceOrders(roster,changes);
        // All valid orders take effect together for this settlement, not
        // for already executed physical movement or preceding natural work.
        var canonicalChanges=changes.OrderBy(o=>o.Kind).ThenBy(o=>o.Owner.Value).ThenBy(o=>o.Seller.Value).ToArray();
        var local=activityOrders?.ToArray() ?? Array.Empty<SuefLocalActivityOrder>();
        if(local.Any(o=>o is null || !o.Worker.IsValid)) throw new ArgumentException("Invalid local activity order.");
        var canonicalLocal=local.OrderBy(o=>o.Worker.Value).ToArray();
        var productive=productiveFunding?.ToArray() ?? Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray() ?? Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupationChanges=occupationOrders?.ToArray() ?? Array.Empty<SuefLocalOccupationOrder>();
        if(occupationChanges.Any(o=>o is null || !o.Worker.IsValid)) throw new ArgumentException("Invalid local occupation order.");
        var canonicalOccupation=occupationChanges.OrderBy(o=>o.Worker.Value).ToArray();
        var affected=effectiveProvider.AutomaticLocalEvents?SuefLocalEconomicEvents.AffectedNodes(previous):Array.Empty<PhysicalTacticalTileId>();
        var marketSignals=effectiveProvider.MarketEventThresholdBasisPoints.HasValue && previous is not null
            ? SuefMarketSignals.From(previous.Witness.Demand,previous.Witness.Supply,previous.Witness.Lines):null;
        if(marketSignals is not null)
            affected=affected.Concat(previous!.Witness.MarketEventNodes).Concat(previous.Witness.LogisticsEventNodes)
                .Distinct().OrderBy(n=>n.FineStrategicCellId.Value).ToArray();
        var manualCommands=commands.ToArray();
        var growth=growthOrders?.ToArray() ?? Array.Empty<SuefGrowthPurchaseOrder>();
        if(growth.Any(o=>o is null || !o.Owner.IsValid || o.Quantity==0UL)) throw new ArgumentException("Invalid growth order.");
        // Eliminated identities remain in the accounting roster, not the
        // command roster. Worker/unit ownership validation handles orders
        // tied to living entities; reject direct owner-funded orders here.
        if(beginning.Diplomacy.EliminatedCivilizations.Count!=0)
        {
            var retired=beginning.Diplomacy;
            if(orders.Any(o=>retired.IsEliminated(o.Investor))||
                productive.Any(o=>retired.IsEliminated(o.Investor))||
                energyFunding.Any(o=>retired.IsEliminated(o.Owner))||
                factoryFunding.Any(o=>retired.IsEliminated(o.Owner))||
                purchases.Any(o=>retired.IsEliminated(o.Owner))||
                growth.Any(o=>retired.IsEliminated(o.Owner))||
                changes.Any(o=>retired.IsEliminated(o.Owner)||retired.IsEliminated(o.Seller)))
                throw new InvalidOperationException("Eliminated civilizations cannot submit new funding, purchase or service orders.");
        }
        var canonicalGrowth=growth.OrderBy(o=>o.Owner.Value).ToArray();
        if(effectiveProvider.PurchasedGrowth is null && (growth.Length!=0 || beginning.PurchasedDemography.IsInitialized))
            throw new InvalidOperationException("Purchased growth is not enabled.");
        if(effectiveProvider.PurchasedGrowth is not null && beginning.Workers.Workers.Any(w=>w.BirthWaitTurns.HasValue || w.UniformCityDemography))
            throw new InvalidOperationException("Purchased growth cannot use reproductive waiting counters.");
        if(effectiveProvider.AutomaticMigration is { } migration && !roster.Contains(migration.Owner))
            throw new ArgumentException("Automatic migration owner outside civilization roster.");
        // Conservative laboratory arbitration: any explicit order or carried
        // journey takes precedence; no simultaneous speculative commitments.
        var automaticCommands=manualCommands.Length==0 && orders.Length==0 && assignments.Length==0 &&
            changes.Length==0 && local.Length==0 && productive.Length==0 && productiveWork.Length==0 &&
            canonicalOccupation.Length==0 && growth.Length==0 && beginning.EdgeTravels.Pending.Count==0
            ? SuefAutomaticMigrationPlanner.Plan(session,previous,effectiveProvider,settlement.Demand,time,affected.ToHashSet(),reassessActive)
            : Array.Empty<SuefFounderStep>();
        // Do not infer next local isolation across unresolved new movements,
        // construction or agreements. Human production orders are handled
        // by the native per-node exclusion inside the allocation boundary.
        var nutritionPrior=effectiveProvider.LocalNutritionAllocationBudget.HasValue &&
            manualCommands.Length==0 && automaticCommands.Length==0 && orders.Length==0 &&
            assignments.Length==0 && changes.Length==0 && productive.Length==0 &&
            productiveWork.Length==0 && beginning.EdgeTravels.Pending.Count==0 ? previous:null;
        var physical=SuefPhysicalCalendar.Evaluate(session,manualCommands.Concat(automaticCommands),time,settlement.Demand,orders,effectiveProvider,assignments,canonicalLocal,productive,productiveWork,canonicalOccupation,reassessActive,affected.ToHashSet(),marketSignals,nutritionPrior,previous?.Witness.Electrical?.Installation,energyFunding,energyWork,factoryFunding,factoryWork,purchases,unitMoves,diplomacy,previous?.Economic.History,policy,previous,tileProductivity,tileSpecialization);
        var growthReservations=Array.Empty<SuefGrowthPurchaseReservation>();
        if(effectiveProvider.PurchasedGrowth is { } growthPrice)
        {
            var ledger=beginning.PurchasedDemography;
            if(!ledger.IsInitialized)
            {
                if(beginning.Revision!=0UL) throw new InvalidOperationException("Missing purchased growth history.");
                ledger=FoundationPurchasedDemographyRuntimeState.CreateOpening(roster
                    .Select(c=>(c,(ulong)beginning.Workers.Workers.Count(w=>w.Owner==c))),growthPrice.InitialMoneyMicro,1UL);
            }
            if(ledger.InitialMoneyMicro!=growthPrice.InitialMoneyMicro)
                throw new InvalidOperationException("Purchased growth price changed.");
            growthReservations=SuefPurchasedGrowthAdmission.Plan(physical,effectiveProvider.Geography,ledger,canonicalGrowth)
                .Reservations.ToArray();
        }
        var opening=physical.CaptureSettlementLogistics(effectiveProvider,previous);
        // Supply and worker-backed demand locations must be known to their
        // own civilization, even if not known to every other seller.
        physical.RequireSettlementKnowledge(opening.Land);
        var economic=SuefEconomicCycle.Close(checked(beginning.Revision+1UL),previous?.Economic,policy,opening.Shared,opening.Land,
            physical.Market,taxes,roster,physical.Calendar.TotalProductionMicro,effectiveProvider,physical.MilitaryLastLeg,physical.MilitaryGroundTraversals,physical.MilitaryCoastalTraversals,physical.MilitarySupplyOpening,physical.MilitaryNauticalTraversals);
        var accounting=economic.Result.Accounting;
        var marketEvents=marketSignals is not null && effectiveProvider.MarketEventThresholdBasisPoints is { } threshold
            ? SuefMarketSignals.From(physical.Market.DemandByCivilization,physical.Market.SupplyLots,accounting.Lines)
                .ChangedNodes(marketSignals,threshold):Array.Empty<PhysicalTacticalTileId>();
        var logisticsEvents=effectiveProvider.MarketEventThresholdBasisPoints.HasValue
            ? SuefLogisticsEconomicEvents.AffectedNodes(effectiveProvider.Geography,previous,physical.Ending,
                physical.Timeline,economic.Result.Market.Sales,canonicalChanges):Array.Empty<PhysicalTacticalTileId>();
        var owners=beginning.Workers.Workers.ToDictionary(w=>w.Id,w=>w.Owner);
        var work=FoundationClosedNodeWorkProjector.Capture(physical.Timeline,owners);
        var terminals=opening.Aquatic.OrderBy(p=>p.Key.Value)
            .SelectMany(p=>p.Value.AdmittedPorts.Select(a=>new SuefAdmittedNaturalTerminal(p.Key,a))).ToArray();
        var electrical=effectiveProvider.Electrical is { } electricalPolicy
            ?SuefElectricalTurn.Evaluate(session,physical,effectiveProvider,previous?.Witness.Electrical,taxes,
                growthReservations.Where(r=>r.Owner==electricalPolicy.Owner).Aggregate(System.Numerics.BigInteger.Zero,
                    (sum,r)=>sum+r.MoneyMicro*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro)):null;
        var witness=new SuefTimedCloseWitness(physical.Before,physical.After,
            physical.Calendar.Presence.ScheduleDigest,time,settlement,policy,provider,
            Array.AsReadOnly(manualCommands),Array.AsReadOnly(automaticCommands),Array.AsReadOnly(orders),Array.AsReadOnly(assignments),Array.AsReadOnly(canonicalChanges),Array.AsReadOnly(canonicalLocal),Array.AsReadOnly(productive),Array.AsReadOnly(productiveWork),Array.AsReadOnly(canonicalOccupation),reassessActive,Array.AsReadOnly(canonicalGrowth),Array.AsReadOnly(growthReservations),Array.AsReadOnly(affected),Array.AsReadOnly(marketEvents),Array.AsReadOnly(logisticsEvents),
            physical.Timeline,physical.MotionEvents,Array.AsReadOnly(work),
            Array.AsReadOnly(terminals),physical.Market.DemandByCivilization,
            physical.Market.SupplyLots,accounting.Lines,accounting.Accounts,economic.History) {TileProductivity=tileProductivity,Electrical=electrical,ElectricalFunding=Array.AsReadOnly(energyFunding),ElectricalWork=Array.AsReadOnly(energyWork),IndustrialFunding=Array.AsReadOnly(factoryFunding),IndustrialWork=Array.AsReadOnly(factoryWork),MilitaryPurchases=Array.AsReadOnly(purchases),MilitaryMoves=Array.AsReadOnly(unitMoves),MilitaryEngagements=Array.AsReadOnly(engagements),MilitaryHostility=Array.AsReadOnly(declarations),MilitaryInfrastructure=Array.AsReadOnly(infrastructure),MilitaryDemand=physical.MilitaryDemand,UnreachableMilitaryDemand=physical.UnreachableMilitaryDemand,MilitaryLastLeg=physical.MilitaryLastLeg,MilitaryContacts=physical.MilitaryContacts,MilitaryGroundTraversals=physical.MilitaryGroundTraversals,MilitaryCoastalTraversals=physical.MilitaryCoastalTraversals,MilitaryNauticalTraversals=physical.MilitaryNauticalTraversals,MilitaryRetaliations=retaliations};
        if (!ReferenceEquals(session.Current,physical.Beginning))
            throw new InvalidOperationException("Source changed during close.");
        return new(physical,opening,economic,witness,effectiveProvider,previous?.Economic.History);
    }

    // In the stationary primary profile, birth and debit follow the
    // market. Reuse one ordinary market proposal; never call the draw.
    internal SuefTimedEconomicClose WithHypotheticalSingleBirth(CivilizationId owner,PhysicalWorkerId parent)
    {
        var beginning=Physical.Beginning;var ending=Physical.Ending;
        if(!Witness.TileProductivity||Witness.HypotheticalGrowth||EffectiveProvider.PurchasedGrowth is not { } price||
            EffectiveProvider.Electrical is not null||EffectiveProvider.IndustrialWorkMoneyMicro.HasValue||
            EffectiveProvider.MilitaryUnits is not null||EffectiveProvider.AutomaticMigration is not null||
            EffectiveProvider.AutomaticIdleAllocation||!EffectiveProvider.SettleExperimentalMaintenance||
            Witness.Commands.Count!=0||Witness.AutomaticMigrationCommands.Count!=0||
            Witness.Funding.Count!=0||Witness.Construction.Count!=0||Witness.ServiceOrders.Count!=0||
            Witness.ActivityOrders.Count!=0||Witness.ProductiveFunding.Count!=0||Witness.ProductiveConstruction.Count!=0||
            Witness.OccupationOrders.Count!=0||Witness.ReassessActive||
            Witness.GrowthOrders.Count!=0||Witness.GrowthReservations.Count!=0||
            !beginning.PurchasedDemography.IsInitialized||!beginning.Treasury.HasClosedEconomicCycle||
            beginning.EdgeTravels.Pending.Count!=0||beginning.Constructions.Projects.Any(p=>!p.IsActivated)||
            beginning.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated))
            throw new InvalidOperationException("Require ordinary stationary primary close for hypothetical birth.");
        var selected=SuefPurchasedGrowthAdmission.EligibleParents(ending,EffectiveProvider.Geography,owner)
            .SingleOrDefault(p=>p.Worker==parent)??
            throw new ArgumentException("Hypothetical parent must belong to native pool.");
        var ledger=beginning.PurchasedDemography;
        if(ledger.InitialMoneyMicro!=price.InitialMoneyMicro)
            throw new InvalidOperationException("Hypothetical price differs from opening ledger.");
        var account=ledger.Get(owner);
        var budget=System.Numerics.BigInteger.Max(System.Numerics.BigInteger.Zero,
            System.Numerics.BigInteger.Min(beginning.Treasury.Get(owner).CashScaled,ending.Treasury.Get(owner).CashScaled))/
            GlobalArenaMoneyScale.ExactScaledPerMoneyMicro;
        var money=price.QuoteBatchWithinBudget(account,1UL,budget)??
            throw new InvalidOperationException("Hypothetical purchase not affordable before sale.");
        var reservation=new SuefGrowthPurchaseReservation(owner,account.PurchasedWorkers,money,
            Array.AsReadOnly(new[]{selected}));
        var witness=Witness with {HypotheticalGrowth=true,
            GrowthOrders=Array.AsReadOnly(new[]{new SuefGrowthPurchaseOrder(owner,1UL)}),
            GrowthReservations=Array.AsReadOnly(new[]{reservation})};
        return new(Physical,Logistics,Economic,witness,EffectiveProvider,PriorLogisticsHistory);
    }

    /// <summary>Recompute and return fresh evidence, never publish the
    /// expected witness. Exact comparison of ordered commands/time, market
    /// inputs, monetary lines/accounts, and sparse next-cycle history.</summary>
    internal static SuefTimedEconomicClose ReplayAndVerify(Session session,SuefTimedCloseWitness expected,
        SuefFirstEconomicPublication? previous=null,FoundationTileSpecializationState? tileSpecialization=null)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(session);
        if(expected.HypotheticalGrowth)throw new InvalidOperationException("Hypothetical growth is not canonical replay evidence.");
        if (new CanonicalWorldStateHasher().Compute(session.Current)!=expected.Beginning)
            throw new InvalidOperationException("Close witness has a different beginning state.");
        var replay=Evaluate(session,expected.Commands,expected.TimePolicy,expected.Provider,
            expected.Settlement,expected.CyclePolicy,previous,expected.Funding,expected.Construction,expected.ServiceOrders,expected.ActivityOrders,expected.ProductiveFunding,expected.ProductiveConstruction,expected.OccupationOrders,expected.ReassessActive,expected.GrowthOrders,expected.ElectricalFunding,expected.ElectricalWork,expected.IndustrialFunding,expected.IndustrialWork,expected.MilitaryPurchases,expected.MilitaryMoves,expected.MilitaryEngagements,expected.MilitaryHostility,expected.MilitaryInfrastructure,expected.TileProductivity,tileSpecialization);
        var actual=replay.Witness;
        if (actual.Ending!=expected.Ending || actual.ScheduleDigest!=expected.ScheduleDigest ||
            !actual.AutomaticMigrationCommands.SequenceEqual(expected.AutomaticMigrationCommands) ||
            !actual.Funding.SequenceEqual(expected.Funding) ||
            !actual.Construction.SequenceEqual(expected.Construction) ||
            !actual.ServiceOrders.SequenceEqual(expected.ServiceOrders) ||
            !actual.ActivityOrders.SequenceEqual(expected.ActivityOrders) ||
            !actual.ProductiveFunding.SequenceEqual(expected.ProductiveFunding) ||
            !actual.ProductiveConstruction.SequenceEqual(expected.ProductiveConstruction) ||
            !actual.OccupationOrders.SequenceEqual(expected.OccupationOrders) ||
            actual.ReassessActive!=expected.ReassessActive ||
            !actual.GrowthOrders.SequenceEqual(expected.GrowthOrders) ||
            !actual.ElectricalFunding.SequenceEqual(expected.ElectricalFunding) ||
            !actual.ElectricalWork.SequenceEqual(expected.ElectricalWork) ||
            !actual.MilitaryPurchases.SequenceEqual(expected.MilitaryPurchases) ||
            !actual.MilitaryMoves.SequenceEqual(expected.MilitaryMoves) ||
            !actual.MilitaryContacts.SequenceEqual(expected.MilitaryContacts) ||
            !actual.MilitaryGroundTraversals.SequenceEqual(expected.MilitaryGroundTraversals) ||
            !actual.MilitaryCoastalTraversals.SequenceEqual(expected.MilitaryCoastalTraversals) ||
            !actual.MilitaryNauticalTraversals.SequenceEqual(expected.MilitaryNauticalTraversals) ||
            !actual.MilitaryEngagements.SequenceEqual(expected.MilitaryEngagements) ||
            !actual.MilitaryRetaliations.SequenceEqual(expected.MilitaryRetaliations) ||
            !actual.MilitaryHostility.SequenceEqual(expected.MilitaryHostility) ||
            !actual.MilitaryInfrastructure.SequenceEqual(expected.MilitaryInfrastructure) ||
            !actual.MilitaryDemand.SequenceEqual(expected.MilitaryDemand) ||
            !actual.UnreachableMilitaryDemand.SequenceEqual(expected.UnreachableMilitaryDemand) ||
            !actual.MilitaryLastLeg.SequenceEqual(expected.MilitaryLastLeg) ||
            !actual.IndustrialFunding.SequenceEqual(expected.IndustrialFunding) ||
            !actual.IndustrialWork.SequenceEqual(expected.IndustrialWork) ||
            actual.GrowthReservations.Count!=expected.GrowthReservations.Count ||
            actual.GrowthReservations.Where((r,i)=>r.Owner!=expected.GrowthReservations[i].Owner ||
                r.PreviousPurchases!=expected.GrowthReservations[i].PreviousPurchases || r.MoneyMicro!=expected.GrowthReservations[i].MoneyMicro ||
                !r.Parents.SequenceEqual(expected.GrowthReservations[i].Parents)).Any() ||
            !actual.LocalEventNodes.SequenceEqual(expected.LocalEventNodes) ||
            !actual.MarketEventNodes.SequenceEqual(expected.MarketEventNodes) ||
            !actual.LogisticsEventNodes.SequenceEqual(expected.LogisticsEventNodes) ||
            !actual.Timeline.SequenceEqual(expected.Timeline) ||
            !actual.MotionEvents.SequenceEqual(expected.MotionEvents) ||
            !actual.ClosedWork.SequenceEqual(expected.ClosedWork) ||
            !actual.AdmittedTerminals.SequenceEqual(expected.AdmittedTerminals) ||
            !actual.Demand.SequenceEqual(expected.Demand) || !actual.Supply.SequenceEqual(expected.Supply) ||
            !actual.Lines.SequenceEqual(expected.Lines) || !actual.Accounts.SequenceEqual(expected.Accounts) ||
            !SameHistory(actual.History,expected.History) ||
            (actual.Electrical is null)!=(expected.Electrical is null) ||
            (actual.Electrical is { } energy && !energy.Digest().SequenceEqual(expected.Electrical!.Digest())))
            throw new InvalidOperationException("Timed economic witness differs from independently reconstructed close.");
        return replay;
    }

    private static bool SameHistory(SuefAquaticResourceScope.Shared.Checkpoint a,
        SuefAquaticResourceScope.Shared.Checkpoint b)
        => a.Identity==b.Identity && a.SeaReference==b.SeaReference &&
            a.Profiles.SequenceEqual(b.Profiles) &&
            SameMap(a.ReadSurcharges(),b.ReadSurcharges()) &&
            SameMap(a.ReadResiduals(),b.ReadResiduals()) && SameMap(a.References,b.References);

    private static bool SameMap<TKey,TValue>(IReadOnlyDictionary<TKey,TValue> a,
        IReadOnlyDictionary<TKey,TValue> b) where TKey:notnull
        => a.Count==b.Count && a.All(p=>b.TryGetValue(p.Key,out var value) &&
            EqualityComparer<TValue>.Default.Equals(p.Value,value));
}
