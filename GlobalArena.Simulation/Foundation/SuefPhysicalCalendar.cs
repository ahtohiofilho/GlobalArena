using GlobalArena.Runtime;
using GlobalArena.World;
using Session = GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Explicit laboratory conversion of categorical physical effort to
/// time. No monetary freight-to-speed conversion or production default.
/// Round each indivisible completed crossing upward to micro-turn units.</summary>
internal sealed record SuefPhysicalCalendarPolicy(uint EffortUnitsPerTurn)
{
    internal bool PhysicalGroundEffort {get;init;}

    // Quote is authorized by the existing scout before accessing the
    // bound physical cache. The same clock serves execution and forecasts.
    internal ulong DurationMicro((int Effort,PhysicalTacticalEdgeId Edge) crossing,SuefBoundNaturalLogistics? provider)
    {
        if(!PhysicalGroundEffort)return DurationMicro(crossing.Effort);
        if(EffortUnitsPerTurn==0U||provider is null||!provider.Policy.Operating.SampledCrossingRelief||
            !provider.Geography.Surface.GameplayRiverCutoffRaw.HasValue)
            throw new InvalidOperationException("Physical worker travel requires bound continuous logistics and positive speed.");
        return DurationPhysicalMicro(provider.PhysicalGroundEffortMicro(crossing.Edge));
    }

    internal ulong DurationPhysicalMicro(ulong effort)
    {
        if(EffortUnitsPerTurn==0U||effort==0UL)
            throw new ArgumentException("Positive physical effort and speed required.");
        return effort/EffortUnitsPerTurn+(effort%EffortUnitsPerTurn==0UL?0UL:1UL);
    }

    internal ulong DurationMicro(long effort)
    {
        if (EffortUnitsPerTurn==0U || effort<=0L)
            throw new ArgumentException("Positive effort and explicit movement speed required.");
        UInt128 numerator=(UInt128)(ulong)effort*FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro;
        return checked((ulong)((numerator+EffortUnitsPerTurn-1U)/EffortUnitsPerTurn));
    }
}

// Local whole-turn activity change. No caller-provided production quote.
internal sealed record SuefLocalActivityOrder(CivilizationId Owner,PhysicalWorkerId Worker,
    PhysicalTacticalTileId Node,PhysicalWorkerActivity Activity);

// Explicit primary intent, no quoted yield or automatic economic ranking.
internal sealed record SuefLocalOccupationOrder(CivilizationId Owner,PhysicalWorkerId Worker,
    PhysicalTacticalTileId Node,PhysicalWorkerOccupation Occupation,CommodityId Commodity);

internal enum SuefCalendarMotionKind : byte { Arrive, Carry, DepartOrContinue }

/// <summary>Derived chronological movement evidence, not a caller event
/// or a separately mutable clock. At equal time finish all arrivals/carries
/// before departures, with worker identity as the deterministic tie-break.</summary>
internal sealed record SuefCalendarMotionEvent(uint AtMicro,SuefFounderStep Step,SuefCalendarMotionKind Kind);

/// <summary>One uncommitted physical turn proposal derived by replaying
/// actual movement on an independent fork. No caller duration, presence,
/// production, final position or discovery rows. Incomplete crossings are
/// canonical pending journeys and auto-continue before new movement.
/// Only actual arrival reveals geography; no free intermediate position.</summary>
internal sealed class SuefPhysicalCalendar
{
    private readonly Session _endingSession;
    internal WorldState Beginning { get; }
    internal WorldState Ending { get; }
    internal WorldStateHash Before { get; }
    internal WorldStateHash After { get; }
    internal IReadOnlyList<SuefFounderStep> Commands { get; }
    internal IReadOnlyList<FoundationPersistentWorkerSlice> Timeline { get; }
    internal IReadOnlyList<SuefNaturalFoodCollectionReading> NaturalCollection {get;private init;}=Array.Empty<SuefNaturalFoodCollectionReading>();
    // Exact census used by the economic projector, after admitted time-zero
    // occupation orders and before motion/construction. Not closing workers.
    internal IReadOnlyList<PhysicalWorkerRuntimeRecord> ProductionWorkers {get;private init;}=Array.Empty<PhysicalWorkerRuntimeRecord>();
    internal IReadOnlyList<SuefCalendarMotionEvent> MotionEvents { get; }
    internal FoundationTemporalEconomicTurnInputs Calendar { get; private set; }
    internal FoundationPhysicalCommodityMarketInputs Market { get; private set; }
    internal SuefInstalledDemand.Reading? InstalledDemand { get; }
    internal SuefIndustrialMaintenancePolicy.Reading? IndustrialDemand { get; private init; }
    internal IReadOnlyList<SuefRealizedMaintenance.Asset> ElectricalFuelDemand {get;private init;}=Array.Empty<SuefRealizedMaintenance.Asset>();
    internal IReadOnlyList<SuefRealizedMaintenance.Asset> ElectricalMaintenanceDemand {get;private init;}=Array.Empty<SuefRealizedMaintenance.Asset>();
    internal IReadOnlyList<SuefMilitaryUnitDemand> MilitaryDemand {get;private init;}=Array.Empty<SuefMilitaryUnitDemand>();
    internal IReadOnlyList<SuefMilitaryUnitDemand> UnreachableMilitaryDemand {get;private init;}=Array.Empty<SuefMilitaryUnitDemand>();
    internal IReadOnlyList<SuefMilitarySupplyPolicy.LastLegClaim> MilitaryLastLeg {get;private init;}=Array.Empty<SuefMilitarySupplyPolicy.LastLegClaim>();
    internal SuefAquaticResourceScope.Shared.Opening? MilitarySupplyOpening {get;private init;}
    internal IReadOnlyList<SuefMilitaryUnitDemand> MilitaryProcurement=>SuefMilitarySupplyPolicy.AdmittedClaims(MilitaryDemand,UnreachableMilitaryDemand);
    internal IReadOnlyList<SuefMilitaryNauticalTraversal> MilitaryNauticalTraversals {get;private init;}=Array.Empty<SuefMilitaryNauticalTraversal>();
    internal IReadOnlyList<SuefMilitaryCoastalTraversal> MilitaryCoastalTraversals {get;private init;}=Array.Empty<SuefMilitaryCoastalTraversal>();
    internal IReadOnlyList<SuefMilitaryGroundTraversal> MilitaryGroundTraversals {get;private init;}=Array.Empty<SuefMilitaryGroundTraversal>();
    // Candidate traversals are only a profile reservation; cargo is admitted
    // after verified combat and successful relocation.
    internal IReadOnlyList<SuefMilitaryGroundTraversal> DeferredGroundTraversals {get;private init;}=Array.Empty<SuefMilitaryGroundTraversal>();
    internal IReadOnlyList<SuefMilitaryMovementContact> MilitaryContacts {get;private init;}=Array.Empty<SuefMilitaryMovementContact>();
    internal IReadOnlyList<MilitaryUnitRuntimeState> DeferredMilitaryAdvances {get;private init;}=Array.Empty<MilitaryUnitRuntimeState>();
    internal FoundationElectricalInstallation? ElectricalInstallation { get; private init; }
    internal bool MilitaryExploration {get;private init;}
    internal bool PersistentConquest {get;private init;}
    internal bool CaptureWorkers {get;private init;}
    internal bool CaptureIndustry {get;private init;}
    internal bool CaptureProductive {get;private init;}
    internal bool CaptureGenerators {get;private init;}
    internal bool CaptureEdges {get;private init;}
    internal bool TerritorialTitles {get;private init;}
    internal IReadOnlyList<SuefConquestTitle>? LandArrivals=>TerritorialTitles?_endingSession.VerifiedLandArrivals:null;

    private SuefPhysicalCalendar(WorldState beginning,Session ending,SuefFounderStep[] commands,
        FoundationPersistentWorkerSlice[] timeline,SuefCalendarMotionEvent[] motionEvents,
        FoundationTemporalEconomicTurnInputs calendar,
        FoundationPhysicalCommodityMarketInputs market,SuefInstalledDemand.Reading? installedDemand)
    {
        _endingSession=ending;
        Beginning=beginning; Ending=ending.Current;
        var hasher=new CanonicalWorldStateHasher();
        Before=hasher.Compute(beginning); After=hasher.Compute(Ending);
        Commands=Array.AsReadOnly(commands);
        Timeline=Array.AsReadOnly(timeline);
        MotionEvents=Array.AsReadOnly(motionEvents);
        Calendar=calendar; Market=market; InstalledDemand=installedDemand;
    }

    private bool _electricalProductivityApplied;
    // Private proposal only, after actual dispatch and before cargo allocation.
    // Never change the verified worker calendar, presence or treasury.
    internal void ApplyElectricalProductivity(SuefElectricalTurn electrical,uint maximumBonusMicro)
    {
        if(_electricalProductivityApplied||!ReferenceEquals(ElectricalInstallation,electrical.Installation)||
            Beginning.WorldBinding?.IsRecomposedSuefWorld!=true)
            throw new InvalidOperationException("Require one actual recomposed grid response.");
        (Calendar,Market)=SuefElectricalProductivity.Project(Calendar,Market,electrical.Close.Balance,maximumBonusMicro);
        _electricalProductivityApplied=true;
    }

    // Freeze settlement visibility only after verified completed movements.
    // No access to the mutable fork escapes this calendar.
    internal SuefBoundNaturalLogistics.Opening CaptureSettlementLogistics(SuefBoundNaturalLogistics provider,
        SuefFirstEconomicPublication? previous=null)
    {
        var opening=provider.Capture(_endingSession,Beginning,previous,
            MilitaryGroundTraversals.Concat(DeferredGroundTraversals).ToArray(),MilitaryCoastalTraversals,MilitaryNauticalTraversals);
        if (opening.StateHash!=After)
            throw new InvalidOperationException("Settlement logistics does not match verified ending state.");
        return opening;
    }

    // Same ending-state visibility boundary as the native settlement.
    // The private calendar fork may contain an unfinished crossing;
    // its worker stays at the origin and has acquired no new knowledge.
    internal SuefRecomposedLogisticsOpeningProvider.Capture CaptureRecomposedSettlementLogistics(
        SuefRecomposedLogisticsOpeningProvider provider,ISuefRecomposedPhysicalPrior? previous=null)
    {
        if(!ReferenceEquals(Ending,_endingSession.Current)||
            new CanonicalWorldStateHasher().Compute(Ending)!=After)
            throw new InvalidOperationException("Calendar ending evidence changed.");
        if((Beginning.Revision==0UL)!=(previous is null)||
            (previous is not null&&!ReferenceEquals(previous.State,Beginning)))
            throw new ArgumentException("Settlement requires the actual preceding publication.");
        var result=provider.CaptureCalendarEnding(_endingSession,previous);
        RequireSettlementKnowledge(result.Land);
        return result;
    }

    internal void RequireSettlementKnowledge(IReadOnlyDictionary<CivilizationId,SuefFrozenLandFreight> land)
    {
        foreach(var lot in Market.SupplyLots)
            if(!land[lot.Owner].KnownLand.Contains(lot.Tile))
                throw new InvalidOperationException("Production is outside seller settlement knowledge.");
        foreach(var row in Market.DemandByCivilization)
            if(!land[row.Owner].KnownLand.Contains(row.Tile))
                throw new InvalidOperationException("Demand is outside owner settlement knowledge.");
    }

    internal Session ForkPublished(WorldState published,bool allowAssignedNewborns=false,
        IReadOnlySet<PhysicalWorkerId>? reassignedArrivals=null,
        IReadOnlyList<SuefGrowthPurchaseReservation>? verifiedGrowth=null)
    {
        var fork=_endingSession.Fork();
        fork.AdoptVerifiedPublication(Ending,published,allowAssignedNewborns,reassignedArrivals,DeferredMilitaryAdvances,MilitaryExploration,PersistentConquest,CaptureWorkers,CaptureIndustry,CaptureProductive,CaptureGenerators,CaptureEdges,TerritorialTitles,
            verifiedGrowth?.OrderBy(r=>r.Owner.Value).SelectMany(r=>r.Parents.Select(p=>p.Worker)).ToArray());
        return fork;
    }

    // Explicit civilian proposal. Later openings must retain the exact
    // accepted specialization ledger, not reconstruct it from residents.
    internal static SuefPhysicalCalendar EvaluateRecomposed(Session session,IEnumerable<SuefFounderStep> commands,
        SuefPhysicalCalendarPolicy policy,FoundationActivityCommodityDemandPolicy demand,
        SuefRecomposedCalendarProvider provider,ISuefRecomposedPhysicalPrior? previous=null,
        IReadOnlyList<SuefProductiveFundingOrder>? productiveFunding=null,
        IReadOnlyList<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IReadOnlyList<SuefEdgeFundingOrder>? edgeFunding=null,
        IReadOnlyList<FoundationConstructionWorkerAssignment>? edgeConstruction=null,
        IReadOnlyList<SuefLocalOccupationOrder>? occupationOrders=null,
        IReadOnlyList<SuefElectricalFundingOrder>? electricalFunding=null,
        IReadOnlyList<SuefElectricalWorkOrder>? electricalWork=null,
        IReadOnlyList<SuefIndustrialFundingOrder>? industrialFunding=null,
        IReadOnlyList<SuefIndustrialWorkOrder>? industrialWork=null,
        IReadOnlyList<PhysicalWorkerId>? laborCultivation=null)
    {
        ArgumentNullException.ThrowIfNull(provider);
        if((session.Current.Revision==0UL)!=(previous is null)||
            (previous is not null&&!ReferenceEquals(previous.State,session.Current)))
            throw new ArgumentException("Calendar requires exact prior civilian publication.");
        if(previous is SuefProvinceStationaryPublication provincial&&
            (provider.RootMaintenanceExperiment||provincial.RootMaintenanceEnabled)&&
            !provincial.HasExactCalendarProvider(provider))
            throw new ArgumentException("Cannot substitute a root maintenance calendar provider after genesis.");
        var specialization=previous?.Specialization??provider.OpeningSpecialization(session.Current);
        if(specialization.MultipleTargets!=provider.ContinuousTerritorialExperiment)
            throw new ArgumentException("Cannot change the territorial experiment during an accepted session.");
        if(provider.NaturalCollectionCandidate&&!provider.ExplicitProductionAdmission&&occupationOrders is {Count:>0})
            throw new ArgumentException("Explicit occupation conversion not qualified for collection candidate.");
        return Evaluate(session,commands,policy,demand,tileProductivity:true,
            tileSpecialization:specialization,recomposed:provider,recomposedPrevious:previous,
            productiveFunding:productiveFunding,productiveConstruction:productiveConstruction,
            funding:edgeFunding,construction:edgeConstruction,occupationOrders:occupationOrders,
            electricalPrior:previous?.ElectricalInstallation,electricalFunding:electricalFunding,electricalWork:electricalWork,
            industrialFunding:industrialFunding,industrialWork:industrialWork,laborCultivation:laborCultivation);
    }

    internal static SuefPhysicalCalendar Evaluate(Session session,IEnumerable<SuefFounderStep> commands,
        SuefPhysicalCalendarPolicy policy,FoundationActivityCommodityDemandPolicy demand,
        IReadOnlyList<SuefEdgeFundingOrder>? funding=null,SuefBoundNaturalLogistics? fundingProvider=null,
        IReadOnlyList<FoundationConstructionWorkerAssignment>? construction=null,
        IReadOnlyList<SuefLocalActivityOrder>? activityOrders=null,
        IReadOnlyList<SuefProductiveFundingOrder>? productiveFunding=null,
        IReadOnlyList<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IReadOnlyList<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IReadOnlySet<PhysicalTacticalTileId>? affectedNodes=null,SuefMarketSignals? marketSignals=null,
        SuefFirstEconomicPublication? nutritionPrior=null,
        FoundationElectricalInstallation? electricalPrior=null,
        IReadOnlyList<SuefElectricalFundingOrder>? electricalFunding=null,
        IReadOnlyList<SuefElectricalWorkOrder>? electricalWork=null,
        IReadOnlyList<SuefIndustrialFundingOrder>? industrialFunding=null,
        IReadOnlyList<SuefIndustrialWorkOrder>? industrialWork=null,
        IReadOnlyList<SuefMilitaryPurchaseOrder>? militaryPurchases=null,IReadOnlyList<SuefMilitaryMoveOrder>? militaryMoves=null,BaselineDiplomacyRuntimeState? declaredDiplomacy=null,
        SuefAquaticResourceScope.Shared.Checkpoint? priorLogisticsHistory=null,
        SuefEconomicCyclePolicy? aquaticSupplyPolicy=null,SuefFirstEconomicPublication? aquaticSupplyPrevious=null,bool tileProductivity=false,
        FoundationTileSpecializationState? tileSpecialization=null,SuefRecomposedCalendarProvider? recomposed=null,
        ISuefRecomposedPhysicalPrior? recomposedPrevious=null,
        IReadOnlyList<PhysicalWorkerId>? laborCultivation=null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(demand);
        var beginning=session.Current;
        if(beginning.WorldBinding?.IsRecomposedSuefWorld==true)
        {
            if(recomposed is null||recomposed.Binding!=beginning.WorldBinding||fundingProvider is not null||
                (beginning.Revision==0UL)!=(recomposedPrevious is null)||
                (recomposedPrevious is not null&&(!ReferenceEquals(recomposedPrevious.State,beginning)||
                    !ReferenceEquals(recomposedPrevious.Specialization,tileSpecialization)))||
                (beginning.Revision==0UL&&beginning.EdgeTravels.IsInitialized)||
                !policy.PhysicalGroundEffort||!tileProductivity||tileSpecialization is null||
                (beginning.Revision==0UL&&(funding is {Count:>0}||construction is {Count:>0}||
                    productiveFunding is {Count:>0}||productiveConstruction is {Count:>0}))||
                activityOrders is {Count:>0}||(beginning.Revision==0UL&&occupationOrders is {Count:>0})||reassessActive||
                ((beginning.Revision==0UL||recomposed.ElectricalConstruction is null)&&
                    (electricalFunding is {Count:>0}||electricalWork is {Count:>0}))||
                !ReferenceEquals(electricalPrior,recomposedPrevious?.ElectricalInstallation)||
                (recomposed.ElectricalConstruction is null&&electricalPrior is not null)||
                ((beginning.Revision==0UL||recomposed.IndustrialConstructionRate is null)&&
                    (industrialFunding is {Count:>0}||industrialWork is {Count:>0}))||
                (recomposed.IndustrialConstructionRate is null&&beginning.Treasury.SuefIndustrialProjects.Count!=0)||
                militaryPurchases is {Count:>0}||militaryMoves is {Count:>0}||declaredDiplomacy is not null||
                affectedNodes is not null||marketSignals is not null||nutritionPrior is not null||
                priorLogisticsHistory is not null||aquaticSupplyPrevious is not null||
                aquaticSupplyPolicy is not null)
                throw new ArgumentException("Recomposed calendar requires a bound civilian opening and its accepted history.");
            recomposed.Primary.Require(beginning,demand);
        }
        else if(recomposed is not null||recomposedPrevious is not null)
            throw new ArgumentException("Foreign recomposed calendar provider.");
        var boundPrimary=recomposed?.Primary??fundingProvider?.PrimaryProduction;
        if (policy.EffortUnitsPerTurn==0U ||
            beginning.Revision!=beginning.Treasury.LastSettledEconomicCycleOrdinal ||
            beginning.SuefExploration is null || beginning.Transport.IsInitialized ||
            !beginning.Workers.Workers.Where(w=>w.Activity==PhysicalWorkerActivity.Traveling).Select(w=>w.Id)
                .ToHashSet().SetEquals(beginning.EdgeTravels.Pending.Select(p=>p.Worker)))
            throw new ArgumentException("Calendar requires bound SUEF with exact carried journeys and explicit speed.");
        var installedReading=recomposed is { } actual?actual.ReadInstalled(beginning):
            fundingProvider?.InventoryDemand is { } inventory
            ? SuefInstalledDemand.Project(beginning,fundingProvider,inventory):null;
        var installed=installedReading?.Demand??Array.Empty<FoundationPhysicalPresenceDemand>();
        var industrialReading=(recomposed?.IndustrialMaintenance??fundingProvider?.IndustrialMaintenance)?.Project(beginning.Treasury);
        installed=SuefIndustrialMaintenancePolicy.MergeCargo(installed,industrialReading);
        var fuel=recomposed?.ElectricalFuel?.Project(electricalPrior?.Fleet,beginning.Treasury)??Array.Empty<SuefRealizedMaintenance.Asset>();
        var electricalMaintenance=recomposed?.ElectricalMaintenance?.Project(beginning.Treasury,recomposed.World.Topology)??Array.Empty<SuefRealizedMaintenance.Asset>();
        installed=SuefElectricalFuelPolicy.MergeCargo(installed,fuel.Concat(electricalMaintenance).ToArray());
        var militaryDemand=fundingProvider?.MilitaryUnits?.Project(beginning)??Array.Empty<SuefMilitaryUnitDemand>();
        var steps=commands.ToArray();
        var fork=session.Fork();
        var hasher=new CanonicalWorldStateHasher();
        if (hasher.Compute(fork.Current)!=hasher.Compute(beginning))
            throw new InvalidOperationException("Fork does not reconstruct opening.");
        var purchases=militaryPurchases??Array.Empty<SuefMilitaryPurchaseOrder>();
        if(purchases.Count!=0)
        {
            var military=fundingProvider?.MilitaryUnits??throw new InvalidOperationException("Military unit purchases disabled.");
            military.Purchase(fork,beginning,purchases);
        }
        else if(beginning.Warfare.Units.Any(u=>u.UnitType!=0U) && fundingProvider?.MilitaryUnits is null)
            throw new InvalidOperationException("Military policy cannot disappear.");
        IReadOnlyList<SuefMilitaryMovementContact> militaryContacts=Array.Empty<SuefMilitaryMovementContact>();
        IReadOnlyList<MilitaryUnitRuntimeState> deferredAdvances=Array.Empty<MilitaryUnitRuntimeState>();
        var groundTraversals=fundingProvider?.Policy.RiverLoadCongestion==true?new List<SuefMilitaryGroundTraversal>():null;
        var coastalTraversals=groundTraversals is null?null:new List<SuefMilitaryCoastalTraversal>();
        var nauticalTraversals=groundTraversals is null?null:new List<SuefMilitaryNauticalTraversal>();
        if(militaryMoves is {Count:>0} || beginning.Warfare.Units.Any(u=>u.PendingPositionTravel is not null))
            militaryDemand=(fundingProvider?.MilitaryUnits??throw new InvalidOperationException("Military movement disabled."))
                .Move(fork,beginning,militaryMoves??Array.Empty<SuefMilitaryMoveOrder>(),out militaryContacts,out deferredAdvances,fundingProvider,groundTraversals,priorLogisticsHistory,coastalTraversals,nauticalTraversals);
        var deferredGround=new List<SuefMilitaryGroundTraversal>();
        if(groundTraversals is not null&&deferredAdvances.Count!=0)
        {
            var units=fork.Current.Warfare.Units.ToDictionary(u=>u.Id);
            var military=fundingProvider!.MilitaryUnits!;
            foreach(var owner in deferredAdvances.GroupBy(u=>u.Owner))
            {
                var known=fork.KnownLand(owner.Key).Crossings.SelectMany(c=>new[]{(From:c.A,To:c.B,c.Edge),(From:c.B,To:c.A,c.Edge)})
                    .ToDictionary(c=>(c.From,c.To),c=>c.Edge);
                foreach(var preview in owner)
                {
                    var unit=units[preview.Id];
                    var edge=known[(unit.TacticalTile!.Value,preview.TacticalTile!.Value)];
                    deferredGround.Add(new(unit.Id,unit.Owner,edge,military.TransportLoadFor(unit)));
                }
            }
        }
        if(fundingProvider?.MilitaryUnits is {RetainTemporaryTransport:true} transport)
        {
            var interceptors=beginning.Warfare.Units.Where(u=>u.IsActiveSuefUnit && u.IsSurfaceWarship &&
                (transport.ProfileFor(u)!.EngageableDomains & SuefMilitaryDomain.SurfaceNaval)!=0)
                .Select(u=>u.Id).ToHashSet();
            fork.ResolveVerifiedWaitingTransportInterception(interceptors);
        }
        var supplyPolicy=fundingProvider?.MilitaryUnits?.Supply;
        SuefAquaticResourceScope.Shared.Opening? militaryAquaticOpening=null;
        var riverSupplyAnchors=beginning.Constructions.Projects.Where(p=>p.IsActivated&&p.SuefRiverBank.HasValue)
            .Select(p=>(p.Investor,Bank:p.SuefRiverBank!.Value)).ToHashSet();
        if(militaryDemand.Any(n=>n.Remote?.Position.River.HasValue==true||
            supplyPolicy?.TemporalSupply==true&&n.Remote is {Air:false}&&
            riverSupplyAnchors.Contains((n.Owner,n.Node.FineStrategicCellId))))
        {
            if(supplyPolicy?.TemporalSupply!=true||aquaticSupplyPolicy is null||
                (beginning.Revision!=0UL&&aquaticSupplyPrevious is null))
                throw new InvalidOperationException("River demand requires the verified opening logistics policy and publication.");
            aquaticSupplyPolicy.RequireValid();
            // Procurement uses the original session: no discovery, port
            // capital or conquest acquired later in the turn may create
            // retroactive supply access. No extra graph for tile-only games.
            var supplyCapture=fundingProvider!.Capture(session,beginning,aquaticSupplyPrevious);
            supplyCapture.Shared.RequireCyclePolicy(aquaticSupplyPolicy);
            var prior=aquaticSupplyPrevious is null?null:supplyCapture.Shared.Restore(aquaticSupplyPrevious.Economic.History);
            militaryAquaticOpening=supplyCapture.Shared.Freeze(supplyCapture.Land,
                aquaticSupplyPolicy.ReferenceAutonomyHalfEdges,aquaticSupplyPolicy.AutonomyLaw,
                prior,aquaticSupplyPolicy.PenaltyMicro);
        }
        var temporal=supplyPolicy?.TemporalSupply==true
            ?supplyPolicy.TemporalClaims(beginning,fundingProvider!.Geography,fundingProvider.MilitaryUnits!,militaryDemand,declaredDiplomacy,militaryAquaticOpening)
            :((IReadOnlyList<SuefMilitaryUnitDemand> Unreachable,IReadOnlyList<SuefMilitarySupplyPolicy.LastLegClaim> LastLeg)?)null;
        var access=supplyPolicy?.NativeProcurement==true && temporal is null
            ?supplyPolicy.Project(beginning,fundingProvider!.Geography,fundingProvider.MilitaryUnits!,declaredDiplomacy):null;
        var unreachable=temporal?.Unreachable??(access is not null
            ?SuefMilitarySupplyPolicy.UnreachableClaims(militaryDemand,access)
            :Array.Empty<SuefMilitaryUnitDemand>());
        var admittedMilitary=SuefMilitarySupplyPolicy.AdmittedClaims(militaryDemand,unreachable);
        var lastLeg=temporal?.LastLeg??(supplyPolicy?.LastLegWork==true && access is not null
            ?SuefMilitarySupplyPolicy.RequestedLastLeg(admittedMilitary,access)
            :Array.Empty<SuefMilitarySupplyPolicy.LastLegClaim>());
        installed=SuefMilitaryUnitPolicy.MergeCargo(installed,admittedMilitary);
        // Fund at time zero from opening cash, before any production or
        // movement. Failed batches remain private and are discarded.
        if (funding is { Count: >0 })
        {
            if(recomposed is { } actualProvider)
                foreach(var order in funding) actualProvider.ReserveEdge(fork,order);
            else
            {
                if (fundingProvider is null) throw new ArgumentException("Funding needs a bound provider.");
                foreach(var order in funding) fundingProvider.Reserve(fork,order);
            }
        }
        if(productiveFunding is { Count: >0 })
        {
            if(recomposed is { } bound)
            {
                foreach(var order in productiveFunding)
                {
                    if(!bound.ContinuousTerritorialExperiment&&tileSpecialization!.Read(order.Target.Node) is not null&&!tileSpecialization.UsesCapital(order.Target))
                        throw new InvalidOperationException("Funding conflicts with opening tile specialization.");
                    bound.ReserveProductive(fork,order);
                }
            }
            else
            {
                if(fundingProvider is null) throw new ArgumentException("Productive funding needs a bound provider.");
                foreach(var order in productiveFunding) fundingProvider.ReserveProductive(fork,order);
            }
        }
        // Match the native local-event whole-turn boundary: local activity
        // cannot share a worker's turn with travel or explicit construction.
        var energyFunding=electricalFunding??Array.Empty<SuefElectricalFundingOrder>();
        var energyWork=electricalWork??Array.Empty<SuefElectricalWorkOrder>();
        if(energyWork.Any(o=>o is null || !o.Worker.IsValid) ||
            energyWork.Select(o=>o.Worker).Distinct().Count()!=energyWork.Count ||
            energyWork.Any(o=>construction?.Any(a=>a.Worker==o.Worker)==true ||
                productiveConstruction?.Any(a=>a.Worker==o.Worker)==true ||
                activityOrders?.Any(a=>a.Worker==o.Worker)==true || occupationOrders?.Any(a=>a.Worker==o.Worker)==true))
            throw new ArgumentException("Conflicting electrical construction assignments.");
        FoundationElectricalInstallation? electrical=null;
        if(recomposed?.ElectricalConstruction is not null)
            electrical=SuefElectricalConstructionCalendar.ReserveRecomposed(fork,recomposed,electricalPrior,energyFunding);
        else if(fundingProvider?.Electrical?.ManualOrders==true)
        {
            // Native close always supplies the accepted installation after
            // genesis. Pure primary/growth previews without prior electrical
            // evidence need no electrical work or dispatch.
            if(electricalPrior is not null || beginning.Treasury.SuefElectricalProjects.Count==0 ||
                energyFunding.Count!=0 || energyWork.Count!=0)
                electrical=SuefElectricalConstructionCalendar.Reserve(fork,fundingProvider,electricalPrior,energyFunding);
        }
        else if(energyFunding.Count!=0 || energyWork.Count!=0)
            throw new InvalidOperationException("Manual electrical orders are disabled.");
        var factoryFunding=industrialFunding??Array.Empty<SuefIndustrialFundingOrder>();
        var factoryWork=industrialWork??Array.Empty<SuefIndustrialWorkOrder>();
        if(factoryWork.Any(o=>o is null || !o.Worker.IsValid || o.ProjectId==0UL) ||
            factoryWork.Select(o=>o.Worker).Distinct().Count()!=factoryWork.Count ||
            factoryWork.Any(o=>energyWork.Any(a=>a.Worker==o.Worker) ||
                construction?.Any(a=>a.Worker==o.Worker)==true ||
                productiveConstruction?.Any(a=>a.Worker==o.Worker)==true ||
                activityOrders?.Any(a=>a.Worker==o.Worker)==true ||
                occupationOrders?.Any(a=>a.Worker==o.Worker)==true))
            throw new ArgumentException("Conflicting industrial construction assignments.");
        if(recomposed?.IndustrialConstructionRate is not null)
            SuefIndustrialConstructionCalendar.ReserveRecomposed(fork,recomposed,factoryFunding);
        else if(fundingProvider?.IndustrialWorkMoneyMicro is not null)
            SuefIndustrialConstructionCalendar.Reserve(fork,fundingProvider,factoryFunding);
        else if(factoryFunding.Count!=0 || factoryWork.Count!=0 || beginning.Treasury.SuefIndustrialProjects.Count!=0)
            throw new InvalidOperationException("Industrial construction is disabled.");
        var laborStarts=laborCultivation??Array.Empty<PhysicalWorkerId>();
        IReadOnlyList<FoundationProductiveWorkerAssignment> productiveWork=productiveConstruction??Array.Empty<FoundationProductiveWorkerAssignment>();
        if(laborStarts.Count!=0)
        {
            var quote=recomposed?.LaborCultivation??throw new InvalidOperationException("Labor cultivation policy disabled.");
            if(laborStarts.Distinct().Count()!=laborStarts.Count||
                laborStarts.Any(id=>steps.Any(s=>s.Worker==id)||productiveWork.Any(a=>a.Worker==id)||
                    construction?.Any(a=>a.Worker==id)==true))
                throw new ArgumentException("Labor cultivation requires a distinct stationary worker and no conflicting work.");
            var starts=new List<FoundationProductiveWorkerAssignment>();
            foreach(var id in laborStarts.OrderBy(w=>w.Value))
            {
                var person=beginning.Workers.Workers.SingleOrDefault(w=>w.Id==id);
                if(person is null||person.TacticalTileId is not { } node||
                    tileSpecialization!.Read(node) is not null||
                    !boundPrimary!.SupportsTarget(new(node,FoundationProductiveActivity.Agriculture)))
                    throw new InvalidOperationException("Labor cultivation requires a viable virgin agricultural site.");
                ulong project=fork.ReserveVerifiedLaborCultivation(id,quote.NominalCapitalMicro,quote.RequiredWorkMicro,boundPrimary.CapitalReferences());
                starts.Add(new(id,project));
            }
            productiveWork=productiveWork.Concat(starts).ToArray();
        }
        if(productiveWork.Any(a=>a is null) || productiveWork.Select(a=>a.Worker).Distinct().Count()!=productiveWork.Count ||
            productiveWork.Any(a=>construction?.Any(b=>b is not null && b.Worker==a.Worker)==true))
            throw new ArgumentException("Conflicting typed construction assignments.",nameof(productiveConstruction));
        var local=activityOrders ?? Array.Empty<SuefLocalActivityOrder>();
        if(local.Any(o=>o is null) || local.Select(o=>o.Worker).Distinct().Count()!=local.Count ||
            local.Any(o=>steps.Any(s=>s.Worker==o.Worker) ||
                (construction?.Any(a=>a.Worker==o.Worker) ?? false) || productiveWork.Any(a=>a.Worker==o.Worker)))
            throw new ArgumentException("Conflicting local activity orders.",nameof(activityOrders));
        foreach(var order in local.OrderBy(o=>o.Worker.Value))
            fork.ApplyVerifiedLocalActivity(order.Owner,order.Worker,order.Node,order.Activity);
        var occupations=occupationOrders ?? Array.Empty<SuefLocalOccupationOrder>();
        if(occupations.Any(o=>o is null) || occupations.Select(o=>o.Worker).Distinct().Count()!=occupations.Count ||
            occupations.Any(o=>!o.Worker.IsValid || !o.Commodity.IsValid ||
                steps.Any(s=>s.Worker==o.Worker) || local.Any(a=>a.Worker==o.Worker) ||
                construction?.Any(a=>a.Worker==o.Worker)==true || productiveWork.Any(a=>a.Worker==o.Worker)))
            throw new ArgumentException("Conflicting local occupation orders.",nameof(occupationOrders));
        if(occupations.Count>0)
        {
            var primary=boundPrimary ?? throw new InvalidOperationException("Reassignment requires bound primary production.");
            primary.Require(fork.Current,demand);
            var openingPeople=beginning.Workers.Workers.ToDictionary(w=>w.Id);
            foreach(var order in occupations.OrderBy(o=>o.Worker.Value))
            {
                // Authorize the actual node before evaluating a resource,
                // never permit a remote deposit query through this command.
                if(!openingPeople.TryGetValue(order.Worker,out var person) || person.Owner!=order.Owner ||
                    person.TacticalTileId!=order.Node || person.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) ||
                    beginning.EdgeTravels.Pending.Any(p=>p.Worker==order.Worker) ||
                    !demand.Commodities.Contains(order.Commodity))
                    throw new ArgumentException("Reassignment requires own stationary worker and configured commodity.");
                if(recomposed?.ExplicitProductionAdmission==true)
                {
                    if(!SuefProductiveInfrastructureAdmission.Allows(beginning,primary,order.Owner,order.Node,order.Occupation,order.Commodity))
                        throw new InvalidOperationException("Explicit production requires an owned viable opening productive asset.");
                }
                else if(primary.QuoteWithCapital(fork.Current,order.Owner,order.Node,order.Occupation,order.Commodity).WholeTurnOutput==0UL)
                    throw new InvalidOperationException("No viable local productive output for the requested commodity.");
                // The explicit worker HUD may reaffirm an existing productive
                // intent in a batch with another worker's new command.
                // Admission above is still mandatory. Do not invoke the
                // native changed-intent transition for an identical record.
                if(recomposed?.ExplicitProductionAdmission==true&&
                    person.Activity==PhysicalWorkerActivity.Producing&&person.Occupation==order.Occupation&&
                    person.Commodity==order.Commodity)continue;
                fork.ApplyVerifiedLocalOccupation(order.Owner,order.Worker,order.Node,order.Occupation,order.Commodity);
            }
        }
        // The native projector receives the verified time-zero census. At
        // this point funding may be reserved, but no work has activated new
        // capital. No modification of the shared temporal projection law.
        bool automatic=fundingProvider?.AutomaticIdleAllocation==true;
        if(reassessActive && !automatic) throw new InvalidOperationException("Active reassessment requires automatic allocation policy.");
        if(automatic)
        {
            var excluded=steps.Select(s=>s.Worker).Concat(local.Select(o=>o.Worker))
                .Concat(occupations.Select(o=>o.Worker)).Concat(productiveWork.Select(a=>a.Worker))
                .Concat((construction??Array.Empty<FoundationConstructionWorkerAssignment>()).Select(a=>a.Worker))
                .Concat(beginning.EdgeTravels.Pending.Select(p=>p.Worker)).ToHashSet();
            var planned=SuefIdleLocalAllocation.Plan(fork.Current,fundingProvider!.PrimaryProduction!,demand,excluded,reassessActive,affectedNodes,marketSignals,installed,
                nutritionPrior,fundingProvider.LocalNutritionAllocationBudget);
            foreach(var order in planned)
                fork.ApplyVerifiedLocalOccupation(order.Owner,order.Worker,order.Node,order.Occupation,order.Commodity);
        }
        var productionOpening=occupations.Count==0&&!automatic?beginning:fork.Current;
        const uint whole=FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro;
        var workers=beginning.Workers.Workers.ToDictionary(w=>w.Id);
        var cursor=workers.Keys.ToDictionary(id=>id,_=>0U);
        var timeline=new List<FoundationPersistentWorkerSlice>();
        var capitalizedTiles=recomposed?.NaturalCollectionCandidate==true?
            SuefProductiveInfrastructureAdmission.CapitalizedTiles(beginning):null;
        bool wildTravel=recomposed?.WildTravelCollection==true;
        var travelCollection=wildTravel?new HashSet<(PhysicalWorkerId Worker,uint Start)>():null;
        // Explicit candidate only qualifies individual adjacent commands.
        // Persistent multi-destination orders are a separate policy gate.
        if(wildTravel&&steps.GroupBy(s=>s.Worker).Any(g=>g.Count()>1))
            throw new ArgumentException("Wild travel collection qualification accepts one adjacent command per worker per close.");
        // Commands are ordered within each worker, not across workers.
        // Scheduling has no effect on other workers' individual budgets.
        var commandsByWorker=workers.Keys.ToDictionary(id=>id,_=>new Queue<SuefFounderStep>());
        foreach(var step in steps)
        {
            if (!workers.TryGetValue(step.Worker,out var worker) || worker.Owner!=step.Owner)
                throw new ArgumentException("Calendar command has foreign worker.",nameof(commands));
            commandsByWorker[step.Worker].Enqueue(step);
        }
        var events=new List<SuefCalendarMotionEvent>();
        var queue=new PriorityQueue<(SuefFounderStep Step,ulong Duration,uint Start,bool Finish),
            (uint Time,int Phase,ulong Worker)>();
        void EnqueueDeparture(SuefFounderStep step,uint time) =>
            queue.Enqueue((step,0UL,time,false),(time,1,step.Worker.Value));
        void ScheduleNext(PhysicalWorkerId worker)
        {
            if (commandsByWorker[worker].Count==0) return;
            if (cursor[worker]==whole || fork.Current.EdgeTravels.Pending.Any(p=>p.Worker==worker))
                throw new ArgumentException("Calendar command has no available time or replaces pending travel.",nameof(commands));
            EnqueueDeparture(commandsByWorker[worker].Dequeue(),cursor[worker]);
        }
        // At time zero, carried journeys take precedence in their own
        // queues. Do not advance them ahead of other workers' earlier events.
        foreach(var worker in beginning.Workers.Workers)
        {
            var pending=beginning.EdgeTravels.Pending.SingleOrDefault(p=>p.Worker==worker.Id);
            if (pending is not null)
                EnqueueDeparture(new(pending.Owner,pending.Worker,pending.Source,pending.Destination),0U);
            else ScheduleNext(worker.Id);
        }
        while(queue.TryDequeue(out var action,out var priority))
        {
            var step=action.Step;
            if (fork.Position(step.Owner,step.Worker)!=step.Origin)
                throw new ArgumentException("Calendar command has stale origin.",nameof(commands));
            if (!action.Finish)
            {
                var quote=fork.QuoteTimedStep(step,includeLegacyEffort:!policy.PhysicalGroundEffort); // own scout only, at departure time
                var pending=fork.Current.EdgeTravels.Pending.SingleOrDefault(p=>p.Worker==step.Worker);
                ulong duration=pending?.OriginalDurationMicro ?? (recomposed is null?
                    policy.DurationMicro(quote,fundingProvider):policy.DurationPhysicalMicro(recomposed.GroundEffort(quote.Edge)));
                ulong remaining=pending?.RemainingMicro ?? duration;
                uint start=action.Start;
                // The existing physical ledger attributes an unfinished edge
                // to its departure tile until verified arrival. Use that same
                // tile, including carried crossings, for collection time.
                if(wildTravel&&!capitalizedTiles!.Contains(step.Origin))
                {
                    uint collectionTime=(whole-start)/2U;
                    if(collectionTime>0U)
                    {
                        travelCollection!.Add((step.Worker,start));
                        timeline.Add(new(step.Worker,step.Origin,start,collectionTime,
                            PhysicalWorkerActivity.Other,PhysicalWorkerOccupation.Unassigned,null));
                        start=checked(start+collectionTime);
                    }
                }
                uint spent=checked((uint)Math.Min(remaining,(ulong)(whole-start)));
                if (spent==0U) throw new InvalidOperationException("Scheduled crossing has no time.");
                uint finish=checked(start+spent);
                events.Add(new(start,step,SuefCalendarMotionKind.DepartOrContinue));
                // The private fork is changed at arrival or end-of-turn
                // carry only. There is no premature discovery during transit.
                queue.Enqueue((step,duration,start,true),(finish,0,step.Worker.Value));
            }
            else
            {
                uint spent=fork.SpendTimedCrossing(step,action.Duration,whole-action.Start,recomposed is not null);
                if (checked(action.Start+spent)!=priority.Time)
                    throw new InvalidOperationException("Scheduled crossing duration changed.");
                timeline.Add(new(step.Worker,step.Origin,action.Start,spent,
                    PhysicalWorkerActivity.Traveling,workers[step.Worker].Occupation!.Value,null));
                cursor[step.Worker]=priority.Time;
                bool carried=fork.Current.EdgeTravels.Pending.Any(p=>p.Worker==step.Worker);
                events.Add(new(priority.Time,step,carried?SuefCalendarMotionKind.Carry:SuefCalendarMotionKind.Arrive));
                ScheduleNext(step.Worker);
            }
        }
        // Explicit work follows each worker's ordered movement prefix.
        // Work completion commissions the project. The single closing
        // market captures the finished stock, never retroactively reprices
        // physical movement or an earlier market (none exists in this turn).
        SuefTerrestrialConstructionCalendar.Apply(fork,construction ??
            Array.Empty<FoundationConstructionWorkerAssignment>(),cursor,timeline,
            recomposed?.WildConstructionCollection==true?capitalizedTiles:null);
        SuefTerrestrialConstructionCalendar.ApplyProductive(fork,productiveWork,cursor,timeline,
            recomposed?.WildConstructionCollection==true?capitalizedTiles:null);
        // In the explicit candidate a construction order replaces the old
        // producing intent. Completing the project is not a production order.
        if(recomposed?.ExplicitProductionAdmission==true&&(productiveWork.Count!=0||construction is {Count:>0}))
        {
            var builders=productiveWork.Select(a=>a.Worker).Concat(
                (construction??Array.Empty<FoundationConstructionWorkerAssignment>()).Select(a=>a.Worker)).ToHashSet();
            foreach(var worker in fork.Current.Workers.Workers.Where(w=>builders.Contains(w.Id)&&
                w.Activity==PhysicalWorkerActivity.Producing).ToArray())
                fork.ApplyVerifiedLocalActivity(worker.Owner,worker.Id,worker.TacticalTileId!.Value,PhysicalWorkerActivity.Other);
        }
        if(electrical is not null)electrical=SuefElectricalConstructionCalendar.Work(fork,electrical,energyWork,cursor,timeline);
        SuefIndustrialConstructionCalendar.Work(fork,factoryWork,cursor,timeline);
        // Ordinary assignment consumes only the available remainder of a
        // worker-turn. Resolve all arrivals together, never by worker ID.
        // Explicit idle lasts this close; temporary work retains priority.
        HashSet<PhysicalWorkerId>? collectors=recomposed?.NaturalCollectionCandidate==true?new():null;
        if(tileProductivity)
        {
            if(tileSpecialization is null)
                throw new InvalidOperationException("Specialized allocation requires the session opening selection.");
            var primary=boundPrimary??throw new InvalidOperationException("Tile productivity requires primary provider.");
            var arrived=events.Where(e=>e.Kind==SuefCalendarMotionKind.Arrive).Select(e=>e.Step.Worker).ToHashSet();
            var explicitIdle=local.Where(o=>o.Activity==PhysicalWorkerActivity.Other).Select(o=>o.Worker).ToHashSet();
            var explicitWorkers=occupations.Select(o=>o.Worker).ToHashSet();
            var proposals=occupations.ToLookup(o=>o.Node);
            var installedByNode=installed.ToLookup(r=>r.Node);
            var groups=fork.Current.Workers.Workers.Where(w=>w.Activity is PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)
                .GroupBy(w=>w.TacticalTileId!.Value).ToArray();
            foreach(var group in groups)
            {
                var people=group.ToArray();
                var candidates=people.Where(w=>!explicitIdle.Contains(w.Id)&&cursor[w.Id]<whole).ToArray();
                if(collectors is not null)
                {
                    if(recomposed!.ExplicitProductionAdmission)
                    {
                        // A real stationary producing intent can continue,
                        // including an explicit time-zero order. Arrival and
                        // commissioning alone never authorize a new worker.
                        var admitted=people.Where(w=>!arrived.Contains(w.Id)&&w.Activity==PhysicalWorkerActivity.Producing&&
                            SuefProductiveInfrastructureAdmission.Allows(beginning,primary,w.Owner,group.Key,w.Occupation!.Value,w.Commodity))
                            .Select(w=>w.Id).ToHashSet();
                        var active=people.Where(w=>admitted.Contains(w.Id)&&cursor[w.Id]<whole).ToArray();
                        if(recomposed.ContinuousTerritorialExperiment)
                        {
                            if(active.GroupBy(w=>FoundationTerritorialProductionPolicy.Target(group.Key,w.Occupation!.Value,w.Commodity))
                                .Any(g=>g.Select(w=>w.Commodity).Distinct().Skip(1).Any()))
                                throw new InvalidOperationException("A shared productive asset still requires one commodity.");
                        }
                        else if(active.Select(w=>(w.Occupation,w.Commodity)).Distinct().Skip(1).Any())
                            throw new InvalidOperationException("Explicit productive intents on one tile must be compatible.");
                        foreach(var w in people)
                        {
                            if(admitted.Contains(w.Id))continue;
                            if(w.Activity==PhysicalWorkerActivity.Producing)
                                fork.ApplyVerifiedLocalActivity(w.Owner,w.Id,group.Key,PhysicalWorkerActivity.Other);
                            if(!capitalizedTiles!.Contains(group.Key)&&cursor[w.Id]<whole&&!explicitIdle.Contains(w.Id))
                                collectors.Add(w.Id);
                        }
                        continue;
                    }
                    // Keep an admitted historical activity first. Otherwise
                    // rank installed alternatives using only admitted labor.
                    // Collection and ordinary output never coexist on a tile.
                    var installedChoice=SuefInstalledOrdinarySelection.Choose(beginning,primary,demand,group.Key,
                        people,candidates.Select(w=>new SuefTileAvailableLabor(w,whole-cursor[w.Id])).ToArray(),
                        installedByNode[group.Key],tileSpecialization.Read(group.Key));
                    foreach(var w in people)
                    {
                        if(installedChoice is not null&&cursor[w.Id]<whole&&
                            SuefProductiveInfrastructureAdmission.Allows(beginning,primary,w.Owner,group.Key,installedChoice.Occupation,installedChoice.Item))
                        {
                            if(w.Activity!=PhysicalWorkerActivity.Producing||w.Occupation!=installedChoice.Occupation||w.Commodity!=installedChoice.Item)
                                fork.ApplyVerifiedLocalOccupation(w.Owner,w.Id,group.Key,installedChoice.Occupation,installedChoice.Item);
                        }
                        else
                        {
                            if(w.Activity==PhysicalWorkerActivity.Producing)
                                fork.ApplyVerifiedLocalActivity(w.Owner,w.Id,group.Key,PhysicalWorkerActivity.Other);
                            // No fallback for a capitalized tile even when
                            // none of its present workers can operate the asset.
                            if(installedChoice is null&&!capitalizedTiles!.Contains(group.Key)&&
                                cursor[w.Id]<whole&&!explicitIdle.Contains(w.Id))
                                collectors.Add(w.Id);
                        }
                    }
                    continue;
                }
                var running=people.Where(w=>w.Activity==PhysicalWorkerActivity.Producing&&!arrived.Contains(w.Id)&&
                    !explicitWorkers.Contains(w.Id)).Select(w=>new FoundationTileSpecialization(group.Key,w.Occupation!.Value,w.Commodity))
                    .Distinct().ToArray();
                var requested=proposals[group.Key].Select(o=>new FoundationTileSpecialization(group.Key,o.Occupation,o.Commodity))
                    .Distinct().ToArray();
                if(running.Length>1||running.Length==1&&requested.Any(r=>r!=running[0]))
                    throw new InvalidOperationException("Collective conversion requires compatible incumbent orders.");
                if(candidates.Length==0)
                {
                    // A final-microturn arrival has no work left. Do not
                    // leave incompatible producing intent for next turn.
                    foreach(var w in people.Where(w=>arrived.Contains(w.Id)&&w.Activity==PhysicalWorkerActivity.Producing))
                        fork.ApplyVerifiedLocalActivity(w.Owner,w.Id,group.Key,PhysicalWorkerActivity.Other);
                    continue;
                }
                if(requested.Length==0&&running.Length==1&&people.All(w=>w.Activity==PhysicalWorkerActivity.Producing&&
                    !arrived.Contains(w.Id)))continue;
                var authority=requested.Length==1?requested[0]:null;
                var incumbent=running.SingleOrDefault();
                var needs=authority is null&&incumbent is null?
                    SuefTileOrdinaryAllocation.Need(demand,people,installedByNode[group.Key]):new Dictionary<CommodityId,ulong>();
                var choice=SuefTileOrdinaryAllocation.Choose(beginning,primary,group.Key,
                    candidates.Select(w=>new SuefTileAvailableLabor(w,whole-cursor[w.Id])).ToArray(),needs,
                    authority,incumbent,marketSignals,requested.Length>1?requested.Select(r=>r.Item).ToHashSet():null).Selection;
                if(choice is null)
                {
                    foreach(var w in people.Where(w=>arrived.Contains(w.Id)&&w.Activity==PhysicalWorkerActivity.Producing))
                        fork.ApplyVerifiedLocalActivity(w.Owner,w.Id,group.Key,PhysicalWorkerActivity.Other);
                    continue;
                }
                // Already-committed stationary work is not reallocated.
                // Completed arrivals with zero residual can inherit the
                // selected intent for the next close without any output now.
                foreach(var w in people.Where(w=>!explicitIdle.Contains(w.Id)&&(cursor[w.Id]<whole||arrived.Contains(w.Id))))
                    if(w.Activity!=PhysicalWorkerActivity.Producing||w.Occupation!=choice.Occupation||w.Commodity!=choice.Item)
                        fork.ApplyVerifiedLocalOccupation(w.Owner,w.Id,group.Key,choice.Occupation,choice.Item);
            }
        }
        // Independent clocks, no global serial worker time. A pending
        // journey consumes all available time; compatible arrival resumes work.
        foreach(var worker in beginning.Workers.Workers)
        {
            uint spent=cursor[worker.Id];
            if (spent<whole)
            {
                var final=fork.Current.Workers.Workers.Single(w=>w.Id==worker.Id);
                timeline.Add(new(worker.Id,final.TacticalTileId!.Value,spent,whole-spent,
                    final.Activity,final.Occupation!.Value,null));
            }
        }
        if(declaredDiplomacy is not null)fork.ApplyVerifiedMilitaryHostility(declaredDiplomacy);
        var ordered=timeline.OrderBy(s=>s.Worker.Value).ThenBy(s=>s.StartMicro).ToArray();
        var collection=collectors is null?null: SuefNaturalFoodCollection.ReadClassified(
            beginning,boundPrimary!,fork.Current.Workers.Workers.ToDictionary(w=>w.Id),ordered,collectors,travelCollection);
        var calendar=FoundationTemporalEconomicTurnProjector.ProjectPersistent(productionOpening,ordered,demand,
            retainWorkerDemand:installedReading is not null,suefProduction:boundPrimary,
            territorial:fundingProvider?.TerritorialProduction,tileProductivity:tileProductivity,
            tileProductionPeople:tileProductivity?fork.Current.Workers.Workers.ToDictionary(w=>w.Id):null,
            naturalCollection:collection,allowTravelCollection:wildTravel,
            continuousProvider:recomposed?.ContinuousTerritorialExperiment==true?recomposed:null);
        var market=FoundationTemporalNativeMarketInputs.FromTemporal(productionOpening,calendar,demand,installed);
        if (!ReferenceEquals(beginning,session.Current))
            throw new InvalidOperationException("Source changed during calendar proposal.");
        return new(beginning,fork,steps,ordered,events.ToArray(),calendar,market,installedReading) {NaturalCollection=collection??Array.Empty<SuefNaturalFoodCollectionReading>(),ProductionWorkers=tileProductivity?fork.Current.Workers.Workers:productionOpening.Workers.Workers,ElectricalInstallation=electrical,IndustrialDemand=industrialReading,ElectricalFuelDemand=fuel,ElectricalMaintenanceDemand=electricalMaintenance,MilitaryDemand=militaryDemand,UnreachableMilitaryDemand=unreachable,MilitaryLastLeg=lastLeg,MilitarySupplyOpening=militaryAquaticOpening,MilitaryContacts=militaryContacts,MilitaryNauticalTraversals=nauticalTraversals?.AsReadOnly()??(IReadOnlyList<SuefMilitaryNauticalTraversal>)Array.Empty<SuefMilitaryNauticalTraversal>(),MilitaryCoastalTraversals=coastalTraversals?.AsReadOnly()??(IReadOnlyList<SuefMilitaryCoastalTraversal>)Array.Empty<SuefMilitaryCoastalTraversal>(),MilitaryGroundTraversals=groundTraversals?.AsReadOnly()??(IReadOnlyList<SuefMilitaryGroundTraversal>)Array.Empty<SuefMilitaryGroundTraversal>(),DeferredMilitaryAdvances=deferredAdvances,DeferredGroundTraversals=Array.AsReadOnly(deferredGround.OrderBy(t=>t.Unit.Value).ToArray()),MilitaryExploration=fundingProvider?.MilitaryUnits?.MilitaryExploration==true,PersistentConquest=fundingProvider?.MilitaryUnits?.PersistentConquest==true,CaptureWorkers=fundingProvider?.MilitaryUnits?.CaptureWorkers==true,CaptureIndustry=fundingProvider?.MilitaryUnits?.CaptureIndustry==true,CaptureProductive=fundingProvider?.MilitaryUnits?.CaptureProductive==true,CaptureGenerators=fundingProvider?.MilitaryUnits?.CaptureGenerators==true,CaptureEdges=fundingProvider?.MilitaryUnits?.CaptureEdges==true,TerritorialTitles=fundingProvider?.MilitaryUnits?.TerritorialTitles==true};
    }
}
