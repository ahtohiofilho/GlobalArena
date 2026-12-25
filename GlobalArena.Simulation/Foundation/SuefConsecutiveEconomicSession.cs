using System.Numerics;
using System.Diagnostics;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session = GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

// Noncanonical optional diagnostics, never part of state or replay.
internal readonly record struct SuefPhaseSample(double Milliseconds,long AllocatedBytes);
internal sealed record SuefTurnPhaseMetrics(SuefPhaseSample? Proposal,SuefPhaseSample Verification,SuefPhaseSample Publication);

/// <summary>Single-writer laboratory session. Only accepted timed commands
/// and independently reconstructed economic closes can advance its private
/// physical branch, canonical cash and previous audited logistics checkpoint.
/// Fixed policies and original replay prefix are retained in memory. No
/// caller-supplied prior cycle or balance; no persisted save journal yet.</summary>
internal sealed class SuefConsecutiveEconomicSession
{
    private Session _physical;
    private readonly Session _opening;
    private SuefFirstEconomicPublication? _previous;
    private readonly SuefPhysicalCalendarPolicy _time;
    private readonly SuefBoundNaturalLogistics _openingProvider;
    private SuefBoundNaturalLogistics _provider;
    internal SuefBoundNaturalLogistics CurrentProvider=>_provider;
    // Detached diagnostic capture, never installed in the live session.
    internal SuefBoundNaturalLogistics.Opening AuditCapitalLogistics(SuefSurvivingCapitalLedger detached)
        =>_provider.AuditCapture(_physical,Current,_previous,detached);
    private readonly FoundationAuthoritativeEconomicSettlementPolicy _settlement;
    private readonly SuefEconomicCyclePolicy _policy;
    private readonly List<SuefFirstEconomicPublication> _accepted=new();

    // Scheduling metadata is session-local, not part of canonical state.
    private readonly Dictionary<CivilizationId,SuefTerritorialAutomationSweep> _occupationSweeps=new();
    private readonly Dictionary<CivilizationId,(SuefTileAutomationSweep Sweep,ulong Cycle)> _tileSweeps=new();
    private readonly Dictionary<CivilizationId,SuefTerritorialProvinceScope> _tileScopes=new();
    private readonly Dictionary<CivilizationId,SuefTileMigrationSchedule> _migrationSchedules=new();
    private readonly Dictionary<CivilizationId,SuefTileInvestmentSchedule> _tileInvestmentSchedules=new();
    private readonly Dictionary<CivilizationId,SuefTileGrowthSchedule> _tileGrowthSchedules=new();
    private readonly Dictionary<CivilizationId,SuefTileDiscoverySchedule> _tileDiscoverySchedules=new();
    private CivilizationId? _previousDiscoveryOwner;
    private readonly HashSet<CivilizationId> _pendingDiscoveryInputChanges=new();
    private CivilizationId? _previousTileOwner;
    private CivilizationId? _previousCollectiveFirst;
    private CivilizationId? _previousInvestmentFirst;
    // Read-only scheduling diagnostics, not canonical state.
    internal CivilizationId? LastInvestmentReviewOwner=>_previousInvestmentFirst;
    internal IReadOnlyList<CivilizationId> PendingInvestmentReviewOwners=>
        Array.AsReadOnly(_pendingInvestmentReviews.OrderBy(o=>o.Value).ToArray());
    private readonly HashSet<CivilizationId> _pendingInvestmentReviews=new();
    private readonly HashSet<CivilizationId> _knownInvestmentOwners=new();
    private readonly Dictionary<CivilizationId,SuefTerritorialProvinceScope> _collectiveProvinceScopes=new();
    private SuefVisibilitySnapshot? _visibility;
    private SuefProvincePresenceHistory? _nativeProvincePresence;
    private SuefLearnedProvinceNames _nativeLearnedNames=SuefLearnedProvinceNames.Empty;
    private int _nativeNamingCloses;
    // Explicit manual laboratory opt-in; never present in existing recipes.
    // Versioned replay binds this state independently of legacy world hashes.
    private FoundationTileSpecializationState? _tileSpecialization;
    internal bool TileProductivity {get;}
    private string? _openingSpecializationDigest;
    private readonly List<string> _specializationDigests=new();
    internal string? OpeningSpecializationDigest=>_openingSpecializationDigest;
    internal string? SpecializationDigest=>_specializationDigests.Count==0?_openingSpecializationDigest:_specializationDigests[^1];
    internal string SpecializationDigestAt(int index)=>_specializationDigests[index];
    internal FoundationTileSpecializationState? TileSpecialization=>_tileSpecialization;
    internal WorldState Current=>_physical.Current;
    // Bounded local opportunity screen for the new profile. No legacy
    // per-worker mixed commodity planner or automatic order submission.
    internal SuefTileOccupationPreview PreviewTileOccupation(CivilizationId owner,
        PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes)
    {
        if(!TileProductivity||_tileSpecialization is null)
            throw new InvalidOperationException("Require the specialized tile productivity profile.");
        return SuefTileOccupationPreview.Prepare(this,_settlement.Demand,owner,node,worker,maxQuotes);
    }

    internal SuefTileNetworkPreview PreviewTileNetwork(SuefTerritorialPathMatrix paths,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes,long maxBuyerChecks)
    {
        if(!TileProductivity||_tileSpecialization is null)
            throw new InvalidOperationException("Require specialized tile productivity.");
        return SuefTileNetworkPreview.Prepare(this,paths,_settlement.Demand,owner,node,worker,maxQuotes,maxBuyerChecks);
    }

    internal SuefTileMultiOwnerPreview PreviewTileMultiOwnerNetwork(SuefMultiOwnerTerritorialPaths paths,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes,long maxBuyerChecks)
    {
        if(!TileProductivity||_tileSpecialization is null)
            throw new InvalidOperationException("Require specialized tile productivity.");
        return SuefTileMultiOwnerPreview.Prepare(this,paths,_settlement.Demand,owner,node,worker,maxQuotes,maxBuyerChecks);
    }

    internal SuefTileNutritionHorizon PreviewTileNutritionHorizon(SuefMultiOwnerTerritorialPaths paths,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes,long maxBuyerChecks)
    {
        if(!TileProductivity||_tileSpecialization is null)
            throw new InvalidOperationException("Require specialized tile productivity.");
        return SuefTileNutritionHorizon.Prepare(this,paths,_settlement.Demand,owner,node,worker,maxQuotes,maxBuyerChecks);
    }

    // Explicit one-tile automation boundary for the specialized profile.
    // A prepared horizon is the only source of automatic orders. The
    // ordinary verified calendar, specialization admission and replay
    // remain the sole authority. No legacy mixed-commodity planner.
    internal SuefTerritorialOccupationTurnReceipt AdvanceWithTileNutritionHorizon(
        SuefTileNutritionHorizon horizon,BigInteger marginScaled,IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        ArgumentNullException.ThrowIfNull(horizon);
        ArgumentNullException.ThrowIfNull(commands);
        if(!TileProductivity||_tileSpecialization is null||marginScaled.Sign<0)
            throw new ArgumentException("Require specialized productivity and nonnegative decision margin.");
        horizon.RequireMatches(this);
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        var local=activityOrders?.ToArray()??Array.Empty<SuefLocalActivityOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var growth=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        bool defer=HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive);
        var automatic=defer?Array.Empty<SuefLocalOccupationOrder>():horizon.SelectOrders(marginScaled).ToArray();
        if(automatic.Any(o=>o.Owner!=horizon.Owner)||automatic.Select(o=>o.Node).Distinct().Count()>1)
            throw new InvalidOperationException("Automatic specialization must be one own collective tile.");
        horizon.RequireMatches(this);
        var publication=Advance(steps,ground,work,services,local,productive,productiveWork,
            occupations.Concat(automatic),reassessActive,growth);
        return new(publication,defer,Array.AsReadOnly(automatic));
    }

    // Single-owner compatibility entrypoint uses the same shared scheduler.
    internal SuefTileAutomationReceipt AdvanceWithTileAutomation(SuefTileAutomationRequest request,
        IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result=AdvanceWithCollectiveTileAutomation(new(new[]{
            new SuefTileAutomationOwner(request.Owner,request.MarginScaled,request.PlanningInputsChanged)},
            request.MaxOrigins,request.MaxPairs,request.MaxGraphLocations,request.MaxQuotes,request.MaxBuyerChecks),
            commands,funding,construction,serviceOrders,activityOrders,productiveFunding,productiveConstruction,
            occupationOrders,reassessActive,growthOrders);
        var own=result.Owners.Single();
        return new(result.Publication,result.Status,own.Triggers,result.AssessedTile,
            result.SubmittedAutomaticOrders,own.RemainingTiles,result.BudgetLimit);
    }

    // At most one global tile assessment per accepted close. Rotating
    // owners share the real market and one bounded path capture; never
    // combine independent counterfactuals from the same opening.
    internal SuefCollectiveTileAutomationReceipt AdvanceWithCollectiveTileAutomation(SuefCollectiveTileAutomationRequest request,
        IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Owners);
        ArgumentNullException.ThrowIfNull(commands);
        var opening=Current;var accepted=_previous;
        var owners=request.Owners.OrderBy(o=>o.Owner.Value).ToArray();
        if(owners.Length==0||owners.Select(o=>o.Owner).Distinct().Count()!=owners.Length||
            owners.Any(o=>!opening.Civilizations.Civilizations.Contains(o.Owner)||o.MarginScaled.Sign<0)||
            request.MaxOrigins<=0||request.MaxPairs<0L||request.MaxGraphLocations<=0L||
            request.MaxQuotes<=0||request.MaxBuyerChecks<=0L)
            throw new ArgumentException("Require distinct enabled owners and positive shared tile planning budgets.");
        var scopes=owners.ToDictionary(o=>o.Owner,o=>SuefTerritorialProvinceScope.Capture(o.EnabledProvinces,
            id=>_provider.Geography.Boards.ContainsKey(id)));
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        var local=activityOrders?.ToArray()??Array.Empty<SuefLocalActivityOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var growth=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        if(!ReferenceEquals(opening,Current)||!ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Opening changed during order collection.");
        var pending=owners.ToDictionary(o=>o.Owner,o=>_tileSweeps.TryGetValue(o.Owner,out var previous)?
            previous.Sweep:SuefTileAutomationSweep.Empty);
        var readings=new Dictionary<CivilizationId,SuefTileAutomationOwnerReading>();
        SuefCollectiveTileAutomationReceipt Publish(SuefTerritorialAutomationStatus status,
            CivilizationId? assessedOwner=null,PhysicalTacticalTileId? assessedTile=null,
            SuefTileNutritionHorizon? horizon=null,BigInteger margin=default,SuefTerritorialBudgetLimit? limit=null)
        {
            if(!ReferenceEquals(opening,Current)||!ReferenceEquals(accepted,_previous))
                throw new InvalidOperationException("Opening changed during collective tile scheduling.");
            var turn=horizon is null?new SuefTerritorialOccupationTurnReceipt(
                Advance(steps,ground,work,services,local,productive,productiveWork,occupations,reassessActive,growth),
                false,Array.Empty<SuefLocalOccupationOrder>()):
                AdvanceWithTileNutritionHorizon(horizon,margin,steps);
            foreach(var o in owners)
            {
                _tileSweeps[o.Owner]=(pending[o.Owner],turn.Publication.State.Revision);
                _tileScopes[o.Owner]=scopes[o.Owner];
            }
            if(assessedOwner.HasValue)_previousTileOwner=assessedOwner;
            return new(turn.Publication,status,Array.AsReadOnly(owners.Select(o=>readings[o.Owner]).ToArray()),
                assessedOwner,assessedTile,turn.SubmittedAutomaticOrders,limit);
        }
        SuefCollectiveTileAutomationReceipt Skip(SuefTerritorialAutomationStatus status)
        {
            foreach(var o in owners)
            {
                bool disabled=scopes[o.Owner].Disabled;
                pending[o.Owner]=disabled?SuefTileAutomationSweep.Empty:pending[o.Owner].RequestRefresh();
                readings[o.Owner]=new(o.Owner,disabled?SuefTerritorialAutomationStatus.DisabledScope:status,
                    SuefTerritorialAutomationTrigger.None,pending[o.Owner].RemainingCount);
            }
            return Publish(status);
        }
        if(HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive))
            return Skip(SuefTerritorialAutomationStatus.ExplicitOrders);
        if(accepted is null)return Skip(SuefTerritorialAutomationStatus.NoAcceptedOpening);
        if(!TileProductivity||_tileSpecialization is null||accepted.Maintenance is null||
            !_provider.SettleExperimentalMaintenance||_provider.PrimaryProduction is null||
            _provider.MilitaryUnits is not null||_provider.Electrical is not null||
            _provider.IndustrialWorkMoneyMicro.HasValue||
            opening.HumanEfficiency is not {AppliesToProduction:true} nutrition||
            nutrition.SourceCycle!=opening.Revision||opening.EdgeTravels.Pending.Count!=0||
            opening.Constructions.Projects.Any(p=>!p.IsActivated)||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue||!w.Occupation.HasValue||
                w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            return Skip(SuefTerritorialAutomationStatus.UnsupportedProfile);
        // Census once, one owner per eligible tile. Every resident's
        // administrative province must authorize the collective conversion.
        var byOwner=opening.Workers.Workers.GroupBy(w=>w.TacticalTileId!.Value)
            .Where(g=>g.Select(w=>w.Owner).Distinct().Count()==1)
            .ToLookup(g=>g.First().Owner);
        var candidates=new Dictionary<CivilizationId,SuefTileAutomationCandidate>();
        foreach(var o in owners)
        {
            var scope=scopes[o.Owner];
            var eligible=byOwner[o.Owner].Where(g=>g.All(w=>scope.Includes(w.CellId)))
                .Select(g=>new SuefTileAutomationCandidate(g.Key,g.OrderBy(w=>w.Activity==PhysicalWorkerActivity.Other?0:1)
                    .ThenBy(w=>w.Id.Value).First().Id,g.Any(w=>w.Activity==PhysicalWorkerActivity.Other))).ToArray();
            if(scope.Disabled||eligible.Length==0)
            {
                pending[o.Owner]=SuefTileAutomationSweep.Empty;
                readings[o.Owner]=new(o.Owner,scope.Disabled?SuefTerritorialAutomationStatus.DisabledScope:
                    SuefTerritorialAutomationStatus.NoCandidates,SuefTerritorialAutomationTrigger.None,0);
                continue;
            }
            bool changed=o.PlanningInputsChanged||!_tileSweeps.TryGetValue(o.Owner,out var priorSweep)||
                priorSweep.Cycle!=opening.Revision||!scope.Matches(_tileScopes.GetValueOrDefault(o.Owner,
                    SuefTerritorialProvinceScope.All));
            var events=SuefTerritorialAutomationEvents.Detect(opening,_accepted.Count>1?_accepted[^2].State:null,
                accepted,o.Owner,changed,_provider.MarketEventThresholdBasisPoints);
            if(!eligible.Any(c=>c.Idle))events&=~SuefTerritorialAutomationTrigger.IdleResident;
            var selection=pending[o.Owner].Select(eligible,events);
            pending[o.Owner]=selection.Sweep;
            if(selection.Candidate is { } candidate)candidates.Add(o.Owner,candidate);
            readings[o.Owner]=new(o.Owner,selection.Candidate is null?SuefTerritorialAutomationStatus.QuietOpening:
                SuefTerritorialAutomationStatus.AwaitingRotation,selection.Triggers,selection.Sweep.RemainingCount);
        }
        if(candidates.Count==0)return Publish(readings.Values.All(r=>r.Status==SuefTerritorialAutomationStatus.DisabledScope)?
            SuefTerritorialAutomationStatus.DisabledScope:readings.Values.All(r=>r.Status is
                SuefTerritorialAutomationStatus.NoCandidates or SuefTerritorialAutomationStatus.DisabledScope)?
                SuefTerritorialAutomationStatus.NoCandidates:SuefTerritorialAutomationStatus.QuietOpening);
        var chosen=SuefTerritorialOwnerRotation.Order(candidates.Keys,_previousTileOwner)[0];
        var selected=candidates[chosen];
        SuefTileNutritionHorizon horizon;
        try
        {
            var paths=CaptureMultiOwnerTerritorialPaths(request.MaxOrigins,request.MaxPairs,request.MaxGraphLocations,
                distinguishBudget:true);
            var items=_settlement.Demand.Commodities.Count;
            long origins=paths.Origins.Count,nodes=paths.Nodes.Count;
            long quoteBound=checked(2L*items+origins+(items+1L)*origins+
                SuefTileOrdinaryAllocation.StationaryQuoteBound(opening.Workers.Workers,items));
            long buyerBound=checked((3L*items+items+1L)*origins*nodes);
            if(request.MaxQuotes<quoteBound||request.MaxBuyerChecks<buyerBound)
                throw new SuefTerritorialBudgetExceededException(SuefTerritorialBudgetLimit.OccupationWork,
                    "Specialized occupation horizon budget exceeded.");
            horizon=PreviewTileNutritionHorizon(paths,chosen,selected.Node,selected.Worker,
                request.MaxQuotes,request.MaxBuyerChecks);
        }
        catch(SuefTerritorialBudgetExceededException exhausted)
        {
            // Global work limit applies to all owners. Keep all queues and
            // rotation unchanged; never consume an unassessed candidate.
            foreach(var o in candidates.Keys)
                readings[o]=readings[o] with {Status=SuefTerritorialAutomationStatus.BudgetDeferred};
            return Publish(SuefTerritorialAutomationStatus.BudgetDeferred,limit:exhausted.Limit);
        }
        pending[chosen]=pending[chosen].Complete(selected.Node);
        readings[chosen]=readings[chosen] with {Status=SuefTerritorialAutomationStatus.Planned,
            RemainingTiles=pending[chosen].RemainingCount};
        return Publish(SuefTerritorialAutomationStatus.Planned,chosen,selected.Node,horizon,
            owners.Single(o=>o.Owner==chosen).MarginScaled);
    }

    internal bool MeasureTurnPhases { get; set; }
    internal SuefTurnPhaseMetrics? LastTurnPhaseMetrics { get; private set; }

    private static SuefPhaseSample Sample(long at,long allocated)=>new(
        Stopwatch.GetElapsedTime(at).TotalMilliseconds,GC.GetAllocatedBytesForCurrentThread()-allocated);

    // Derived only from the current accepted world and its latest audited
    // sales. No caller-supplied observations, routes or geography.
    internal SuefOwnerVisibility VisibilityFor(CivilizationId owner)=>
        (_visibility ??= SuefVisibilitySnapshot.Build(Current,_provider.Geography,_previous,_provider.MilitaryUnits?.Detection)).For(owner);
    // Presentation-only incremental reconstruction from the accepted native
    // journal. A forecast that has no original genesis cannot disclose names.
    // No naming work is required by the ordinary economic close itself.
    internal (SuefProvincePresenceHistory? Presence,SuefLearnedProvinceNames Learned) ReadProvinceNaming()
    {
        var geography=_openingProvider.Geography;
        if(geography.RegionalTopology.Parameters!=new GoldbergParameters(12,0)||_opening.Current.Revision!=0UL)
            return (null,SuefLearnedProvinceNames.Empty);
        var presence=_nativeProvincePresence;
        var learned=_nativeLearnedNames;
        if(presence is null)
        {
            var genesis=_opening.Current;
            presence=SuefProvincePresenceHistory.BeginNative(geography,genesis)!;
            var initial=SuefVisibilitySnapshot.Build(genesis,geography,null,_openingProvider.MilitaryUnits?.Detection);
            learned=ObserveNames(learned,presence,genesis,initial);
        }
        for(int i=_nativeNamingCloses;i<_accepted.Count;i++)
        {
            var close=_accepted[i];
            var beginning=i==0?_opening.Current:_accepted[i-1].State;
            presence=presence.AdvanceNative(beginning,close);
            var visibility=i==_accepted.Count-1&&_visibility is not null?_visibility:
                SuefVisibilitySnapshot.Build(close.State,geography,close,close.Witness.Provider.MilitaryUnits?.Detection);
            learned=ObserveNames(learned,presence,close.State,visibility);
        }
        _nativeProvincePresence=presence;
        _nativeLearnedNames=learned;
        _nativeNamingCloses=_accepted.Count;
        return (presence,learned);
    }

    private static SuefLearnedProvinceNames ObserveNames(SuefLearnedProvinceNames learned,
        SuefProvincePresenceHistory presence,WorldState state,SuefVisibilitySnapshot visibility)
        =>learned.Observe(presence.Assignment,state.Civilizations.Civilizations.SelectMany(owner=>
            visibility.For(owner).Visible.Select(tile=>(owner,presence.ProvinceOf(tile)))));

    internal bool IsKnownConstructionSite(CivilizationId owner,PhysicalTacticalEdgeId edge,PhysicalTacticalTileId node,StrategicCellId? riverBank=null)=>
        _physical.IsKnownConstructionSite(owner,edge,node,riverBank);
    // Native owner-known land crossing census for bounded local discovery.
    // No hidden edge enumeration or new access rights.
    internal IReadOnlyList<(PhysicalTacticalEdgeId Edge,PhysicalTacticalTileId A,PhysicalTacticalTileId B)> KnownGroundCrossings(CivilizationId owner)
        =>_physical.KnownLand(owner).Crossings.Select(c=>(c.Edge,c.A,c.B)).ToArray();
    internal IReadOnlyList<SuefFirstEconomicPublication> Accepted=>Array.AsReadOnly(_accepted.ToArray());
    internal SuefFirstEconomicPublication? LatestAccepted=>_previous;

    // Inspect only the last actual accepted close. No hypothetical parent
    // input, counter mutation, newborn insertion or new journal event.
    internal SuefDemographicPlan PlanLastBirths(SuefDemographicCadence cadence)
    {
        if(_previous is null) throw new InvalidOperationException("Birth planning requires an accepted economic close.");
        var opening=_accepted.Count==1?_opening.Current:_accepted[^2].State;
        return SuefDemographicPlan.Evaluate(opening,_previous,_provider.Geography,cadence);
    }

    // Prepare once per accepted opening or change to the owner's pending
    // movement/funding plan. Repeated button clicks quote the frozen budget,
    // with no new calendar, market solve, draw, or state publication.
    internal SuefGrowthPurchaseBudget PreviewGrowthBudget(CivilizationId owner,
        IEnumerable<SuefFounderStep>? movement=null,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,bool auditCalendar=false)
    {
        var price=_provider.PurchasedGrowth ?? throw new InvalidOperationException("Purchased growth is not enabled.");
        if(!Current.Civilizations.Civilizations.Contains(owner))
            throw new ArgumentException("Unknown civilization purchase scope.");
        var steps=movement?.ToArray()??Array.Empty<SuefFounderStep>();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        if(steps.Any(s=>s.Owner!=owner) || ground.Any(o=>o is null || o.Investor!=owner) ||
            productive.Any(o=>o is null || o.Investor!=owner))
            throw new ArgumentException("Growth preview accepts only the owner's private plan.");
        if(Current.Workers.Workers.Any(w=>w.BirthWaitTurns.HasValue || w.UniformCityDemography))
            throw new InvalidOperationException("Purchased growth cannot use reproductive waiting counters.");
        var opening=Current;
        // On an accepted stationary opening with no planned reservations
        // or movement, the preview calendar cannot change pre-sale cash
        // or the land parent pool. Idle allocation changes only occupation
        // and Other/Producing status, both eligible. Carried journeys and
        // all explicit movement/funding keep the original calendar path.
        // auditCalendar is the exact reference path for diagnostic comparison.
        bool stationary=!auditCalendar && ReferenceEquals(_previous?.State,opening) &&
            opening.Treasury.HasClosedEconomicCycle && opening.PurchasedDemography.IsInitialized &&
            steps.Length==0 && ground.Length==0 && productive.Length==0 &&
            opening.EdgeTravels.Pending.Count==0 &&
            opening.Workers.Workers.All(w=>w.TacticalTileId.HasValue && w.Activity!=PhysicalWorkerActivity.Traveling);
        var ending=stationary?opening:SuefPhysicalCalendar.Evaluate(_physical,steps,_time,_settlement.Demand,
            ground,_provider,productiveFunding:productive).Ending;
        var account=opening.PurchasedDemography.IsInitialized?opening.PurchasedDemography.Get(owner):
            new FoundationPurchasedDemographyAccount(owner,(ulong)opening.Workers.Workers.Count(w=>w.Owner==owner),0UL);
        var cash=opening.Treasury.HasClosedEconomicCycle?
            System.Numerics.BigInteger.Min(opening.Treasury.Get(owner).CashScaled,ending.Treasury.Get(owner).CashScaled):
            System.Numerics.BigInteger.Zero;
        if(!ReferenceEquals(Current,opening))
            throw new InvalidOperationException("Opening changed during growth preview.");
        return new SuefGrowthPurchaseBudget(owner,opening.Revision,price,account,cash,
            SuefPurchasedGrowthAdmission.EligibleParents(ending,_provider.Geography,owner).Length);
    }

    internal SuefGrowthPurchaseDraft PrepareGrowthDraft(CivilizationId owner,
        IEnumerable<SuefFounderStep>? movement=null,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null)=>
        SuefGrowthPurchaseDraft.Prepare(this,owner,movement,funding,productiveFunding);

    // Collective host boundary: submit drafts only for this exact session and
    // opening, and only with the same owner movement/investment inputs.
    // Remaining commands still undergo the existing full authoritative close.
    internal SuefFirstEconomicPublication AdvanceWithGrowthDrafts(
        IEnumerable<SuefGrowthPurchaseDraft> drafts,IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        ArgumentNullException.ThrowIfNull(commands);
        var rows=drafts.ToArray();
        if(rows.Any(d=>d is null) || rows.Select(d=>d.Owner).Distinct().Count()!=rows.Length)
            throw new ArgumentException("Growth drafts must have unique owners.");
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var growth=new List<SuefGrowthPurchaseOrder>();
        foreach(var draft in rows.OrderBy(d=>d.Owner.Value))
        {
            draft.RequireMatches(this,steps,ground,productive);
            if(draft.PendingQuantity>0UL) growth.Add(draft.Budget.Order(draft.PendingQuantity));
        }
        return Advance(steps,ground,construction,serviceOrders,activityOrders,productive,
            productiveConstruction,occupationOrders,reassessActive,growth);
    }

    // Trusted AI planning caller supplies comparable alternative estimates,
    // not commands or arbitrary cash. Decision is detached until submitted.
    // Purchased growth is civilization-wide: the native lottery includes
    // every eligible parent, not a chosen province or optimized birthplace.
    // This isolated host never combines independent economic proposals.
    internal SuefTileGrowthAutomationReceipt AdvanceWithTileGrowthAutomation(
        SuefTileGrowthAutomationRequest request,IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        ArgumentNullException.ThrowIfNull(request);ArgumentNullException.ThrowIfNull(commands);
        var opening=Current;var accepted=_previous;
        if(!opening.Civilizations.Civilizations.Contains(request.Owner)||request.HorizonMicro==0UL||
            request.MinimumCashScaled.Sign<0||request.MarginScaled.Sign<0||request.MaxCohorts<=0)
            throw new ArgumentException("Require owner, horizon, reserve, margin and cohort budget.");
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        var local=activityOrders?.ToArray()??Array.Empty<SuefLocalActivityOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var growth=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        if(!ReferenceEquals(opening,Current)||!ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Opening changed during growth order collection.");
        SuefTileGrowthAutomationReceipt Publish(SuefTerritorialAutomationStatus status,bool refresh,
            SuefAiGrowthTrigger triggers=SuefAiGrowthTrigger.None,SuefTileGrowthEstimate? estimate=null,
            bool purchase=false)
        {
            if(!ReferenceEquals(opening,Current)||!ReferenceEquals(accepted,_previous))
                throw new InvalidOperationException("Opening changed during growth scheduling.");
            SuefFirstEconomicPublication close;
            if(purchase)
            {
                estimate!.RequireMatches(this);
                // Requote actual one-worker purchase against opening cash.
                // The draft exposes no draw and leaves native publication
                // responsible for the real lottery, debit and birth.
                var draft=PrepareGrowthDraft(request.Owner).WithQuantity(1UL);
                if(draft.Quote.RemainingCashScaled<request.MinimumCashScaled||
                    draft.Quote.PendingMoneyMicro*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro!=estimate.PurchaseCostScaled)
                    throw new InvalidOperationException("Growth admission no longer matches estimate.");
                close=AdvanceWithGrowthDrafts(new[]{draft},Array.Empty<SuefFounderStep>());
            }
            else close=Advance(steps,ground,work,services,local,productive,productiveWork,occupations,reassessActive,growth);
            _tileGrowthSchedules[request.Owner]=new(request with {PlanningInputsChanged=false},close.State.Revision,refresh);
            return new(close,status,triggers,estimate?.Evidence,estimate?.ParentCount??0,
                estimate?.Cohorts.Count??0,estimate?.Score,purchase);
        }
        if(HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive))
            return Publish(SuefTerritorialAutomationStatus.ExplicitOrders,request.Enabled);
        if(!request.Enabled)return Publish(SuefTerritorialAutomationStatus.DisabledScope,false);
        if(accepted is null)return Publish(SuefTerritorialAutomationStatus.NoAcceptedOpening,true);
        if(!TileProductivity||_tileSpecialization is null||_provider.PurchasedGrowth is not { } price||
            _provider.PrimaryProduction is null||_provider.MilitaryUnits is not null||_provider.Electrical is not null||
            _provider.IndustrialWorkMoneyMicro.HasValue||!_provider.SettleExperimentalMaintenance||
            _provider.InventoryDemand is null||accepted.Maintenance is null||!opening.PurchasedDemography.IsInitialized||
            opening.EdgeTravels.Pending.Count!=0||opening.Constructions.Projects.Any(p=>!p.IsActivated)||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue||w.Activity is not
                (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            return Publish(SuefTerritorialAutomationStatus.UnsupportedProfile,true);
        var previous=_tileGrowthSchedules.GetValueOrDefault(request.Owner);
        bool changed=request.PlanningInputsChanged||previous is null||previous.Refresh||
            previous.Cycle!=opening.Revision||previous.Request!=(request with {PlanningInputsChanged=false});
        var prior=_accepted.Count>1?_accepted[^2].State:null;
        var events=SuefAiGrowthEventGate.Detect(opening,prior,accepted,request.Owner,price,
            request.MinimumCashScaled,changed,nutritionThresholdBasisPoints:_provider.MarketEventThresholdBasisPoints);
        if(events==SuefAiGrowthTrigger.None)return Publish(SuefTerritorialAutomationStatus.QuietOpening,false);
        var estimate=AssessTileGrowth(request.Owner,request.HorizonMicro,request.MinimumCashScaled,request.MaxCohorts);
        var status=estimate.Evidence switch
        {
            SuefAiGrowthEvidence.NodeBudgetExceeded=>SuefTerritorialAutomationStatus.BudgetDeferred,
            SuefAiGrowthEvidence.NoEligibleParent=>SuefTerritorialAutomationStatus.NoCandidates,
            SuefAiGrowthEvidence.InsufficientCash=>SuefTerritorialAutomationStatus.QuietOpening,
            SuefAiGrowthEvidence.UnsupportedProfile=>SuefTerritorialAutomationStatus.UnsupportedProfile,
            _=>SuefTerritorialAutomationStatus.Planned
        };
        bool buy=estimate.IsCurrent&&SuefTileGrowthAutomation.Approves(estimate.Score,request.MarginScaled);
        // A refused or incomplete estimate is not cached as a price.
        // Review again on actual events or changed policy/budget, not
        // unconditionally on a quiet opening. A purchase requests review.
        return Publish(status,buy,events,estimate,buy);
    }

    // Only cash readings escape the private branches. No hypothetical
    // publication or journal can be submitted to the source session.
    internal SuefTileGrowthFinalistOutcome[] ReviewHypotheticalGrowth(CivilizationId owner,
        IReadOnlyList<SuefGrowthParent> parents,BigInteger cost,int turns,
        SuefFirstEconomicPublication baselineFirst,int maxNativeCloses,bool groupEquivalent=true)
    {
        var opening=Current;var accepted=_previous;
        if(!TileProductivity||_tileSpecialization is null||accepted is null||turns<2||
            !parents.SequenceEqual(SuefPurchasedGrowthAdmission.EligibleParents(opening,_provider.Geography,owner))||
            !parents.SequenceEqual(SuefPurchasedGrowthAdmission.EligibleParents(baselineFirst.State,_provider.Geography,owner))||
            baselineFirst.Witness.Beginning!=accepted.Hash||baselineFirst.State.Revision!=checked(opening.Revision+1UL)||
            baselineFirst.Witness.Commands.Count!=0||baselineFirst.Witness.OccupationOrders.Count!=0||
            baselineFirst.Witness.ProductiveFunding.Count!=0||baselineFirst.Witness.GrowthReservations.Count!=0||
            baselineFirst.Witness.HypotheticalGrowth||parents.Count==0||cost.Sign<=0)
            throw new InvalidOperationException("Require complete authorized hypothetical growth pool and ordinary closing diet.");
        var groups=SuefTileBirthEquivalence.Capture(baselineFirst.State,parents,groupEquivalent);
        if(checked(groups.Length*turns)>maxNativeCloses)
            throw new InvalidOperationException("Hypothetical grouped growth budget exceeded.");
        var none=Array.Empty<SuefFounderStep>();
        var ordinary=SuefTimedEconomicClose.Evaluate(_physical,none,_time,_provider,_settlement,_policy,accepted,
            tileProductivity:true,tileSpecialization:_tileSpecialization);
        var results=new List<SuefTileGrowthFinalistOutcome>();
        foreach(var group in groups)
        {
            var parent=group.Representative;
            var hypothetical=ordinary.WithHypotheticalSingleBirth(owner,parent.Worker);
            if(hypothetical.Witness.GrowthReservations.Single().MoneyMicro*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro!=cost)
                throw new InvalidOperationException("Hypothetical purchase differs from prepared price.");
            var specialization=SuefTileSpecializationAdmission.Advance(_tileSpecialization,hypothetical);
            var close=SuefFirstEconomicPublication.PublishVerified(hypothetical);
            var fork=new SuefConsecutiveEconomicSession(this);
            fork._physical=hypothetical.Physical.ForkPublished(close.State,verifiedGrowth:hypothetical.Witness.GrowthReservations);
            fork._previous=close;fork._provider=hypothetical.EffectiveProvider;
            fork._accepted.Add(close);fork._tileSpecialization=specialization;
            fork._specializationDigests.Add(SuefTileSpecializationEvidence.Compute(
                specialization,fork._provider.Geography,close.Hash));
            fork._visibility=null;
            var cash=new BigInteger[turns];cash[0]=close.State.Treasury.Get(owner).CashScaled;
            var capital=new BigInteger[turns];capital[0]=SuefTileFinalistCapital.Read(close.State,owner);
            for(int i=1;i<turns;i++)
            {
                var next=fork.Advance(none);
                if(next.Witness.GrowthReservations.Count!=0)
                    throw new InvalidOperationException("No later discretionary growth in hypothetical branch.");
                cash[i]=next.State.Treasury.Get(owner).CashScaled;
                capital[i]=SuefTileFinalistCapital.Read(next.State,owner);
            }
            results.Add(new(parent.Node,group.ParentCount,Array.AsReadOnly(cash),Array.AsReadOnly(capital)));
        }
        if(!ReferenceEquals(opening,Current)||!ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Hypothetical growth changed source.");
        return results.ToArray();
    }

    // Explicit opt-in to the finite-horizon cash objective. All manual
    // orders anywhere in the collective turn take precedence. Execute at
    // most one already reviewed action, never combine independent arms.
    internal SuefTileFinalistExecutionReceipt AdvanceWithTileFinalistCashDecision(
        SuefTileFinalistReview review,BigInteger marginScaled,IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
        =>AdvanceWithTileFinalistDecision(review,SuefTileFinalistObjective.CashOnly,marginScaled,
            commands,funding,construction,serviceOrders,activityOrders,productiveFunding,productiveConstruction,
            occupationOrders,reassessActive,growthOrders);

    internal SuefTileFinalistExecutionReceipt AdvanceWithTileFinalistDecision(
        SuefTileFinalistReview review,SuefTileFinalistObjective objective,BigInteger marginScaled,IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        ArgumentNullException.ThrowIfNull(review);ArgumentNullException.ThrowIfNull(commands);
        if(!Enum.IsDefined(objective))throw new ArgumentOutOfRangeException(nameof(objective));
        if(marginScaled.Sign<0)throw new ArgumentOutOfRangeException(nameof(marginScaled));
        review.RequireMatches(this);
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        var local=activityOrders?.ToArray()??Array.Empty<SuefLocalActivityOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var growth=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        review.RequireMatches(this);
        if(HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive))
            return new(Advance(steps,ground,work,services,local,productive,productiveWork,occupations,reassessActive,growth),true,null,objective);
        return review.ExecuteChoice(this,marginScaled,objective);
    }

    // Detached coordinated screening of an explicitly authorized finite
    // nomination batch. One shared opening, path capture, migration cache
    // and cumulative work limits. Never advance independent automation
    // hosts to discover what they would have submitted.
    // Explicitly authorized, single-owner rotating discovery. Persist
    // candidate identities only; every forecast belongs to this opening.
    private (SuefTileDiscoveryRequest Request,SuefTerritorialProvinceScope Scope) CaptureTileDiscoveryRequest(
        SuefTileDiscoveryRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Limits);ArgumentNullException.ThrowIfNull(request.InvestmentSizes);
        var opening=Current;var owner=request.Owner;var limits=request.Limits;
        if(!opening.Civilizations.Civilizations.Contains(owner)||request.Turns<2||
            request.MinimumCashScaled.Sign<0||request.MarginScaled.Sign<0||!Enum.IsDefined(request.Objective)||
            limits.MaxCandidates<=0||limits.MaxQuotes<=0||limits.MaxBuyerChecks<=0||limits.MaxOrigins<=0||
            limits.MaxPairs<=0||limits.MaxGraphLocations<=0||limits.MaxGrowthCohorts<=0||limits.MaxNativeCloses<=0)
            throw new ArgumentException("Require explicit owner, objective, horizon, reserve and positive limits.");
        var provinces=request.EnabledProvinces?.OrderBy(p=>p.Value).ToArray();
        var scope=SuefTerritorialProvinceScope.Capture(provinces,id=>_provider.Geography.Boards.ContainsKey(id));
        var sizes=request.InvestmentSizes.OrderBy(x=>x).ToArray();
        var investment=request.InvestmentPolicy;
        if(sizes.Any(x=>x==0UL)||sizes.Distinct().Count()!=sizes.Length||
            (sizes.Length!=0&&investment is null))
            throw new ArgumentException("Investment sizes require distinct positive amounts and explicit permission.");
        if(investment is not null)
        {
            ArgumentNullException.ThrowIfNull(investment.Provinces);
            var permissions=investment.Provinces.OrderBy(p=>p.Province.Value).ToArray();
            if(investment.Owner!=owner||permissions.Any(p=>!p.Province.IsValid||!_provider.Geography.Boards.ContainsKey(p.Province))||
                permissions.Select(p=>p.Province).Distinct().Count()!=permissions.Length)
                throw new ArgumentException("Require own distinct known investment provinces.");
            investment=investment with {Provinces=Array.AsReadOnly(permissions)};
        }
        request=request with {EnabledProvinces=provinces is null?null:Array.AsReadOnly(provinces),
            InvestmentSizes=Array.AsReadOnly(sizes),InvestmentPolicy=investment};
        return (request,scope);
    }

    // One owner receives the whole explicitly shared review budget per
    // collective close. No independent owner can multiply the budget or
    // publish an additional turn. Retain only noncanonical scheduling
    // metadata, never forecast evidence from an earlier opening.
    internal SuefCollectiveTileDiscoveryReceipt AdvanceWithCollectiveTileDiscovery(
        SuefCollectiveTileDiscoveryRequest request,IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        ArgumentNullException.ThrowIfNull(request);ArgumentNullException.ThrowIfNull(request.Owners);
        ArgumentNullException.ThrowIfNull(commands);ArgumentNullException.ThrowIfNull(request.Limits);
        var opening=Current;var accepted=_previous;
        var owners=request.Owners.ToArray();
        if(owners.Any(o=>o is null)||owners.Select(o=>o.Owner).Distinct().Count()!=owners.Length)
            throw new ArgumentException("Require distinct explicit collective discovery owners.");
        if(owners.Any(o=>o.Limits!=request.Limits))
            throw new ArgumentException("All discovery owners must share the collective work limits.");
        // Validate every authorization, including the owners not selected.
        var roster=owners.Select(CaptureTileDiscoveryRequest).OrderBy(o=>o.Request.Owner.Value).ToArray();
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        var local=activityOrders?.ToArray()??Array.Empty<SuefLocalActivityOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var growth=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        if(!ReferenceEquals(opening,Current)||!ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Opening changed during collective discovery capture.");
        var pending=_pendingDiscoveryInputChanges.Where(id=>roster.Any(r=>r.Request.Owner==id)).ToHashSet();
        foreach(var row in roster.Where(r=>r.Request.PlanningInputsChanged))pending.Add(row.Request.Owner);
        var population=opening.Workers.Workers.Select(w=>w.Owner).ToHashSet();
        bool Enabled((SuefTileDiscoveryRequest Request,SuefTerritorialProvinceScope Scope) row)
        {
            var r=row.Request;
            return (r.EnableGrowth&&_provider.PurchasedGrowth is not null)||
                (!row.Scope.Disabled&&(r.EnableSpecialization||r.EnableMigration||
                    (r.InvestmentSizes.Count!=0&&r.InvestmentPolicy is {MaxMoneyMicro:>0UL} policy&&
                        policy.Provinces.Any(p=>p.AllowProductive&&p.MaxMoneyMicro>0UL&&row.Scope.Includes(p.Province)))));
        }
        var eligible=roster.Where(r=>Enabled(r)&&population.Contains(r.Request.Owner))
            .Select(r=>r.Request.Owner).ToHashSet();
        var statuses=roster.ToDictionary(r=>r.Request.Owner,r=>!Enabled(r)?
            SuefTerritorialAutomationStatus.DisabledScope:!eligible.Contains(r.Request.Owner)?
                SuefTerritorialAutomationStatus.NoCandidates:SuefTerritorialAutomationStatus.AwaitingRotation);
        SuefCollectiveTileDiscoveryReceipt Finish(SuefFirstEconomicPublication close,
            SuefTerritorialAutomationStatus status,CivilizationId? assessed=null,SuefTileDiscoveryReceipt? review=null)
        {
            _pendingDiscoveryInputChanges.Clear();_pendingDiscoveryInputChanges.UnionWith(pending);
            return new(close,status,assessed,review,Array.AsReadOnly(roster.Select(r=>
                new SuefCollectiveTileDiscoveryOwnerReading(r.Request.Owner,statuses[r.Request.Owner])).ToArray()));
        }
        if(HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive))
        {
            foreach(var owner in eligible)statuses[owner]=SuefTerritorialAutomationStatus.ExplicitOrders;
            return Finish(Advance(steps,ground,work,services,local,productive,productiveWork,occupations,reassessActive,growth),
                SuefTerritorialAutomationStatus.ExplicitOrders);
        }
        if(eligible.Count==0)
            return Finish(Advance(steps),statuses.Values.All(s=>s==SuefTerritorialAutomationStatus.DisabledScope)?
                SuefTerritorialAutomationStatus.DisabledScope:SuefTerritorialAutomationStatus.NoCandidates);
        var chosen=SuefTerritorialOwnerRotation.Order(eligible,_previousDiscoveryOwner)[0];
        var selected=roster.Single(r=>r.Request.Owner==chosen).Request;
        var result=AdvanceWithDiscoveredTileOpportunities(selected with {PlanningInputsChanged=pending.Contains(chosen)},steps);
        statuses[chosen]=result.Status;
        pending.Remove(chosen);
        // Refused budget and quiet openings consume a scheduling slot;
        // a globally busy/unsupported opening does not skip an owner.
        if(result.Status is not (SuefTerritorialAutomationStatus.UnsupportedProfile or SuefTerritorialAutomationStatus.NoAcceptedOpening))
            _previousDiscoveryOwner=chosen;
        return Finish(result.Decision.Publication,result.Status,chosen,result);
    }

    internal SuefTileDiscoveryReceipt AdvanceWithDiscoveredTileOpportunities(
        SuefTileDiscoveryRequest request,IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        ArgumentNullException.ThrowIfNull(commands);
        var opening=Current;var accepted=_previous;
        var captured=CaptureTileDiscoveryRequest(request);
        request=captured.Request;var scope=captured.Scope;
        var owner=request.Owner;var limits=request.Limits;
        var sizes=request.InvestmentSizes.ToArray();var investment=request.InvestmentPolicy;
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        var local=activityOrders?.ToArray()??Array.Empty<SuefLocalActivityOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var growth=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        if(!ReferenceEquals(opening,Current)||!ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Opening changed during discovery capture.");
        var previous=_tileDiscoverySchedules.GetValueOrDefault(owner);
        bool policyChanged=request.PlanningInputsChanged||previous is null||!previous.Matches(request,scope);
        // A missed opening (manual close or another owner's review)
        // requests refresh but does not discard the finite sweep tail.
        bool changed=policyChanged||previous!.Cycle!=opening.Revision;
        var conversionSweep=policyChanged?SuefTileAutomationSweep.Empty:previous!.Conversions;
        var migrationSweep=policyChanged?SuefTileMigrationSweep.Empty:previous!.Migrations;
        var investmentSweep=policyChanged?SuefTileAutomationSweep.Empty:previous!.Investments;
        bool growthPending=!policyChanged&&previous!.GrowthPending;
        var capacity=policyChanged?SuefTileDiscoveryCapacity.Full:previous!.Capacity;
        int last=previous?.LastFamily??-1;
        var events=SuefTerritorialAutomationTrigger.None;
        var conversions=new List<SuefTileSpecializationNomination>();
        var migrations=new List<SuefFounderStep>();
        var investments=new List<SuefTileInvestmentNomination>();
        bool nominateGrowth=false;
        SuefTileDiscoveryReceipt Publish(SuefTerritorialAutomationStatus status,SuefTileShortlist? shortlist=null,bool refresh=false)
        {
            if(!ReferenceEquals(opening,Current)||!ReferenceEquals(accepted,_previous))
                throw new InvalidOperationException("Opening changed during coordinated discovery.");
            var decision=shortlist is null?new SuefTileFinalistExecutionReceipt(
                Advance(steps,ground,work,services,local,productive,productiveWork,occupations,reassessActive,growth),
                status==SuefTerritorialAutomationStatus.ExplicitOrders,null,request.Objective):
                shortlist.Review.ExecuteChoice(this,request.MarginScaled,request.Objective);
            if(refresh||decision.Selected is not null)
            {
                conversionSweep=conversionSweep.RequestRefresh();migrationSweep=migrationSweep.RequestRefresh();
                investmentSweep=investmentSweep.RequestRefresh();growthPending=request.EnableGrowth;
            }
            _tileDiscoverySchedules[owner]=new(request with {PlanningInputsChanged=false},scope,decision.Publication.State.Revision,
                conversionSweep,migrationSweep,investmentSweep,growthPending,last,capacity);
            return new(decision,status,events,shortlist,Array.AsReadOnly(conversions.ToArray()),
                Array.AsReadOnly(migrations.ToArray()),Array.AsReadOnly(investments.ToArray()),nominateGrowth,
                conversionSweep.RemainingCount,migrationSweep.RemainingCount,investmentSweep.RemainingCount,growthPending,
                capacity.FamilyLimit,last);
        }
        if(HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive))
            return Publish(SuefTerritorialAutomationStatus.ExplicitOrders,refresh:true);
        bool territorial=!scope.Disabled&&(request.EnableSpecialization||request.EnableMigration||
            (investment is not null&&sizes.Length!=0));
        if(!territorial&&!request.EnableGrowth)return Publish(SuefTerritorialAutomationStatus.DisabledScope);
        if(accepted is null)return Publish(SuefTerritorialAutomationStatus.NoAcceptedOpening,refresh:true);
        if(!TileProductivity||_tileSpecialization is null||accepted.Maintenance is null||
            !_provider.SettleExperimentalMaintenance||_provider.PrimaryProduction is not { } primary||
            _provider.AutomaticMigration is not null||_provider.AutomaticIdleAllocation||
            _provider.MilitaryUnits is not null||_provider.Electrical is not null||_provider.IndustrialWorkMoneyMicro.HasValue||
            opening.EdgeTravels.Pending.Count!=0||opening.Constructions.Projects.Any(p=>!p.IsActivated)||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue||
                w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            return Publish(SuefTerritorialAutomationStatus.UnsupportedProfile,refresh:true);
        var prior=_accepted.Count>1?_accepted[^2].State:null;
        BigInteger Reserve()=>BigInteger.Max(request.MinimumCashScaled,investment is null?BigInteger.Zero:
            GlobalArenaMoneyScale.FromMoneyMicro(investment.MinimumCashReserveMoneyMicro));
        bool CanSpend(WorldState state,ulong money,BigInteger reserve)=>state.Treasury.HasClosedEconomicCycle&&
            state.Treasury.Get(owner).CashScaled-reserve>=GlobalArenaMoneyScale.FromMoneyMicro(money);
        bool affordability=prior is not null&&(
            CanSpend(prior,0UL,request.MinimumCashScaled)!=CanSpend(opening,0UL,request.MinimumCashScaled)||
            sizes.Any(s=>CanSpend(prior,s,Reserve())!=CanSpend(opening,s,Reserve())));
        events=SuefTerritorialAutomationEvents.Detect(opening,prior,accepted,owner,changed||affordability,
            _provider.MarketEventThresholdBasisPoints);
        if(request.EnableGrowth&&_provider.PurchasedGrowth is { } price)
        {
            var birthEvents=SuefAiGrowthEventGate.Detect(opening,prior,accepted,owner,price,
                request.MinimumCashScaled,changed,nutritionThresholdBasisPoints:_provider.MarketEventThresholdBasisPoints);
            growthPending|=birthEvents!=SuefAiGrowthTrigger.None||events!=SuefTerritorialAutomationTrigger.None;
        }
        else growthPending=false;
        // Index residents once for discovery; no global market solve here.
        var residentGroups=opening.Workers.Workers.ToLookup(w=>w.TacticalTileId!.Value);
        var own=residentGroups.Where(g=>g.All(w=>w.Owner==owner)).ToArray();
        var scoped=own.Where(g=>g.All(w=>scope.Includes(w.CellId))).ToArray();
        var conversionCandidates=request.EnableSpecialization&&!scope.Disabled?
            scoped.Select(g=>new SuefTileAutomationCandidate(g.Key,g.OrderBy(w=>w.Activity==PhysicalWorkerActivity.Other?0:1)
                .ThenBy(w=>w.Id.Value).First().Id,g.Any(w=>w.Activity==PhysicalWorkerActivity.Other))).ToArray():
            Array.Empty<SuefTileAutomationCandidate>();
        var conversionPick=conversionSweep.Select(conversionCandidates,events);
        conversionSweep=conversionPick.Sweep;
        var migrationCandidates=Array.Empty<SuefFounderStep>();
        if(request.EnableMigration&&!scope.Disabled&&CanSpend(opening,0UL,request.MinimumCashScaled))
        {
            var adjacency=KnownGroundCrossings(owner).SelectMany(c=>new[]{(At:c.A,To:c.B),(At:c.B,To:c.A)})
                .Distinct().ToLookup(c=>c.At,c=>c.To);
            var visible=VisibilityFor(owner).UnitVisible.ToHashSet();
            migrationCandidates=scoped.SelectMany(g=>g.SelectMany(w=>adjacency[g.Key]
                .Where(target=>visible.Contains(target)&&residentGroups[target].All(r=>r.Owner==owner&&scope.Includes(r.CellId))&&
                    (primary.Minerals is null||residentGroups[target].Any())&&
                    scope.Includes(_physical.RegionAfterKnownStep(w.CellId,target.FineStrategicCellId)))
                .Select(target=>new SuefFounderStep(owner,w.Id,g.Key,target)))).ToArray();
        }
        var migrationPick=migrationSweep.Select(migrationCandidates,events);
        migrationSweep=migrationPick.Sweep;
        var sites=new Dictionary<PhysicalTacticalTileId,SuefTileInvestmentSite>();
        if(investment is not null&&!scope.Disabled&&sizes.Length!=0&&
            _provider.Policy.ConstructionMoneyMicroPerWholeWork is { } rate)
        {
            var permissions=investment.Provinces.Where(p=>p.AllowProductive&&p.MaxMoneyMicro>0UL).ToDictionary(p=>p.Province);
            var ledger=opening.ProductiveInfrastructure.IsInitialized?opening.ProductiveInfrastructure:
                FoundationProductiveInfrastructureRuntimeState.CreateEmpty(primary.CapitalReferences());
            BigInteger H(PhysicalWorkerRuntimeRecord w)=>opening.HumanEfficiency is {AppliesToProduction:true} nutrition?
                nutrition.ReadProductionEfficiency(w,opening.Treasury.LastSettledEconomicCycleOrdinal):FoundationTileProductivityLaw.Whole;
            foreach(var g in scoped)
            {
                if(g.Any(w=>!permissions.ContainsKey(w.CellId)))continue;
                var selection=_tileSpecialization.Read(g.Key);
                if(selection is null||!g.Any(w=>w.Activity==PhysicalWorkerActivity.Producing))continue;
                var target=FoundationTerritorialProductionPolicy.Target(g.Key,selection.Occupation,selection.Item);
                if(!primary.SupportsTarget(target))continue;
                var stock=ledger.Read(target);
                if(stock.PendingCapitalMoneyMicro!=0UL||(stock.ReservedOwner.HasValue&&stock.ReservedOwner!=owner))continue;
                ulong cap=Math.Min(Math.Min(investment.MaxMoneyMicro,rate),g.Min(w=>permissions[w.CellId].MaxMoneyMicro));
                cap=Math.Min(cap,ulong.MaxValue-stock.ActivatedCapitalMoneyMicro);
                var amounts=sizes.Where(s=>s<=cap&&CanSpend(opening,s,Reserve())).ToArray();
                if(amounts.Length==0)continue;
                var builder=g.OrderBy(H).ThenBy(w=>w.Id.Value).First();
                sites.Add(g.Key,new(target,builder.Id,builder.CellId,amounts));
            }
        }
        var investmentPick=investmentSweep.Select(sites.Select(p=>new SuefTileAutomationCandidate(p.Key,p.Value.Builder,false)).ToArray(),events);
        investmentSweep=investmentPick.Sweep;
        events|=conversionPick.Triggers|migrationPick.Triggers|investmentPick.Triggers;
        // One head per family; all affordable sizes of one site stay
        // together. Rotate scarce shared slots, drain finite tails first.
        int available=limits.MaxCandidates;
        int familyCount=0;
        int? firstAdmitted=null,lastAdmitted=null;
        bool blocked=false;
        foreach(int family in Enumerable.Range(1,4).Select(i=>(last+i)%4))
        {
            if(familyCount>=capacity.FamilyLimit)break;
            int count=family switch
            {
                0=>conversionPick.Candidate is null?0:1,
                1=>migrationPick.Candidates.Count==0?0:1,
                2=>investmentPick.Candidate is { } siteHead?sites[siteHead.Node].Sizes.Length:0,
                _=>growthPending?1:0
            };
            if(count==0)continue;
            if(count>available||(long)request.Turns*(familyCount+2)>limits.MaxNativeCloses)
            {blocked=true;continue;}
            switch(family)
            {
                case 0:
                    var c=conversionPick.Candidate!;
                    conversions.Add(new(c.Node,c.Worker));break;
                case 1:
                    var move=migrationPick.Candidates[0];
                    try{_physical.RequireKnownTimedEdge(move);}
                    catch(ArgumentException){migrationSweep=migrationSweep.Complete(1);continue;}
                    migrations.Add(move);break;
                case 2:
                    var site=sites[investmentPick.Candidate!.Node];
                    investments.AddRange(site.Sizes.Select(amount=>new SuefTileInvestmentNomination(site.Province,
                        new SuefProductiveFundingOrder(owner,site.Target,amount),site.Builder)));break;
                default:nominateGrowth=true;break;
            }
            available-=count;familyCount++;firstAdmitted??=family;lastAdmitted=family;
        }
        if(familyCount==0)return Publish(blocked?SuefTerritorialAutomationStatus.BudgetDeferred:
            SuefTerritorialAutomationStatus.QuietOpening);
        SuefTileShortlist shortlist;
        try
        {
            shortlist=ReviewTileShortlist(new(owner,request.Turns,request.MinimumCashScaled,
                conversions,migrations,investment,investments,nominateGrowth,limits));
        }
        catch(SuefTileShortlistBudgetExceededException){return DeferBudget();}
        catch(SuefTerritorialBudgetExceededException){return DeferBudget();}
        SuefTileDiscoveryReceipt DeferBudget()
        {
            // Do not rerun expensive forecasts in this opening, and do
            // not keep retrying the same impossible batch next turn.
            // Preserve every unreviewed head; reduce concurrency when a
            // batch fails, rotate past a failed singleton on next close.
            capacity=capacity.AfterRefusal(familyCount);
            last=firstAdmitted!.Value;
            return Publish(SuefTerritorialAutomationStatus.BudgetDeferred);
        }
        if(conversions.Count!=0)conversionSweep=conversionSweep.Complete(conversions[0].Node);
        if(migrations.Count!=0)migrationSweep=migrationSweep.Complete(1);
        if(investments.Count!=0)investmentSweep=investmentSweep.Complete(investments[0].Funding.Target.Node);
        if(nominateGrowth)growthPending=shortlist.Growth?.Evidence==SuefAiGrowthEvidence.NodeBudgetExceeded;
        last=lastAdmitted!.Value;
        return Publish(SuefTerritorialAutomationStatus.Planned,shortlist);
    }

    internal SuefTileShortlist ReviewTileShortlist(SuefTileShortlistRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var opening=Current;var accepted=_previous;
        var owner=request.Owner;var limits=request.Limits;
        ArgumentNullException.ThrowIfNull(limits);
        if(!opening.Civilizations.Civilizations.Contains(owner)||request.Turns<2||
            request.MinimumCashScaled.Sign<0||limits.MaxCandidates<=0||limits.MaxQuotes<=0||
            limits.MaxBuyerChecks<=0||limits.MaxOrigins<=0||limits.MaxPairs<=0||
            limits.MaxGraphLocations<=0||limits.MaxGrowthCohorts<=0||limits.MaxNativeCloses<=0)
            throw new ArgumentException("Require valid owner, horizon, reserve and positive shortlist limits.");
        if(!TileProductivity||_tileSpecialization is null||accepted is null||!ReferenceEquals(accepted.State,opening)||
            accepted.Maintenance is null||!_provider.SettleExperimentalMaintenance||_provider.PrimaryProduction is null||
            _provider.AutomaticMigration is not null||_provider.AutomaticIdleAllocation||
            _provider.MilitaryUnits is not null||_provider.Electrical is not null||_provider.IndustrialWorkMoneyMicro.HasValue||
            opening.EdgeTravels.Pending.Count!=0||opening.Constructions.Projects.Any(p=>!p.IsActivated)||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue||
                w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            throw new InvalidOperationException("Require accepted stationary specialized primary opening.");
        // Bound materialization too: each list has a known count and all
        // nominated rows must fit, not an input-order biased prefix.
        ArgumentNullException.ThrowIfNull(request.Specializations);
        ArgumentNullException.ThrowIfNull(request.Migrations);
        ArgumentNullException.ThrowIfNull(request.Investments);
        long nominated=(long)request.Specializations.Count+request.Migrations.Count+
            request.Investments.Count+(request.EnableGrowth?1L:0L);
        if(nominated>limits.MaxCandidates)
            throw new SuefTileShortlistBudgetExceededException("Shared shortlist candidate budget exceeded.");
        var conversions=request.Specializations.OrderBy(c=>c.Node.FineStrategicCellId.Value)
            .ThenBy(c=>c.Worker.Value).ToArray();
        var migrations=request.Migrations.OrderBy(c=>c.Worker.Value)
            .ThenBy(c=>c.Origin.FineStrategicCellId.Value).ThenBy(c=>c.Target.FineStrategicCellId.Value).ToArray();
        var investments=request.Investments.OrderBy(c=>c.Funding.Target.Node.FineStrategicCellId.Value)
            .ThenBy(c=>c.Funding.MoneyMicro).ThenBy(c=>c.Builder.Value).ToArray();
        if(conversions.Select(c=>c.Node).Distinct().Count()!=conversions.Length||
            migrations.Distinct().Count()!=migrations.Length||investments.Distinct().Count()!=investments.Length||
            migrations.Any(c=>c.Owner!=owner)||investments.Any(c=>c.Funding.Investor!=owner)||
            (investments.Length!=0&&request.InvestmentPolicy?.Owner!=owner))
            throw new ArgumentException("Require unique own nominations and explicit investment authority.");
        if(!ReferenceEquals(opening,Current)||!ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Opening changed during shortlist capture.");
        ulong horizon=checked((ulong)request.Turns*FoundationEconomicOpportunityComparison.MicroTurnsPerTurn);
        int quotes=0;long buyers=0;
        SuefTileNutritionHorizon? specialization=null;
        BigInteger? bestConversion=null;
        if(conversions.Length!=0)
        {
            var paths=CaptureMultiOwnerTerritorialPaths(limits.MaxOrigins,limits.MaxPairs,limits.MaxGraphLocations,true);
            int items=_settlement.Demand.Commodities.Count;
            long origins=paths.Origins.Count,nodes=paths.Nodes.Count;
            long quoteBound=checked(2L*items+origins+(items+1L)*origins+
                SuefTileOrdinaryAllocation.StationaryQuoteBound(opening.Workers.Workers,items));
            long buyerBound=checked((3L*items+items+1L)*origins*nodes);
            foreach(var c in conversions)
            {
                if(limits.MaxQuotes-quotes<quoteBound||limits.MaxBuyerChecks-buyers<buyerBound)
                    throw new SuefTileShortlistBudgetExceededException("Shared shortlist specialization work budget exceeded.");
                var reading=PreviewTileNutritionHorizon(paths,owner,c.Node,c.Worker,
                    limits.MaxQuotes-quotes,limits.MaxBuyerChecks-buyers);
                quotes=checked(quotes+reading.QuoteCount);buyers=checked(buyers+reading.BuyerChecks);
                var options=reading.Options.Where(o=>o.First.Choice!.Orders.Count!=0).ToArray();
                if(options.Length==0)continue;
                var gain=options.Max(o=>o.Result(owner))-reading.Baseline.Result(owner);
                if(!bestConversion.HasValue||gain>bestConversion.Value)
                {specialization=reading;bestConversion=gain;}
            }
        }
        SuefTileMigrationEstimate? migration=null;
        var inputs=migrations.Length==0?null:new SuefTileMigrationInputs(this,owner);
        foreach(var c in migrations)
        {
            if(limits.MaxQuotes-quotes<SuefTileMigrationEstimate.TechnicalQuoteBound(_settlement.Demand))
                throw new SuefTileShortlistBudgetExceededException("Shared shortlist migration work budget exceeded.");
            var reading=SuefTileMigrationEstimate.Prepare(this,_physical,_settlement.Demand,_time,c,horizon,
                request.MinimumCashScaled,limits.MaxQuotes-quotes,inputs);
            quotes=checked(quotes+reading.QuoteCount);
            if(!reading.CashReserveSatisfied||reading.DelayMicro>=horizon)continue;
            if(migration is null||SuefTileShortlist.Prefer(reading.Score,migration.Score))migration=reading;
        }
        SuefTileProductiveInvestmentEstimate? investment=null;
        foreach(var c in investments)
        {
            var reading=AssessTileProductiveInvestment(request.InvestmentPolicy!,c.Province,c.Funding,c.Builder,horizon);
            if(reading.Draft.CashAfterFundingScaled<request.MinimumCashScaled)continue;
            if(investment is null||SuefTileShortlist.Prefer(reading.Score,investment.Score))investment=reading;
        }
        var growth=request.EnableGrowth?AssessTileGrowth(owner,horizon,request.MinimumCashScaled,limits.MaxGrowthCohorts):null;
        if(!ReferenceEquals(opening,Current)||!ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Detached shortlist changed accepted opening.");
        var review=CompareTileFinalists(owner,request.Turns,limits.MaxNativeCloses,specialization,migration,investment,growth);
        return new(review,checked((int)nominated),quotes,buyers,investments.Length,growth?.Cohorts.Count??0,
            specialization,migration,investment,growth);
    }

    internal SuefTileFinalistReview CompareTileFinalists(CivilizationId owner,int turns,int maxNativeCloses,
        SuefTileNutritionHorizon? specialization=null,SuefTileMigrationEstimate? migration=null,
        SuefTileProductiveInvestmentEstimate? investment=null,SuefTileGrowthEstimate? growth=null)
        =>SuefTileFinalistReview.Prepare(this,owner,turns,maxNativeCloses,specialization,migration,investment,growth);

    internal SuefTileGrowthEstimate AssessTileGrowth(CivilizationId owner,ulong horizonMicro,
        BigInteger minimumCashScaled,int maxCohorts)
        =>SuefTileGrowthEstimate.Prepare(this,_settlement.Demand,owner,horizonMicro,minimumCashScaled,maxCohorts);

    internal SuefAiGrowthAssessment AssessGrowthOpportunity(CivilizationId owner,
        ulong horizonMicro,System.Numerics.BigInteger minimumCashScaled,int maxBirthNodes,
        IEnumerable<FoundationEconomicOpportunityQuote>? alternatives=null,bool localSurplusGrowth=false)=>
        SuefAiGrowthAssessment.Evaluate(this,_previous,_settlement.Demand,owner,horizonMicro,
            minimumCashScaled,maxBirthNodes,alternatives,localSurplusGrowth);

    // Event-driven planning boundary. No cached draft survives an opening;
    // a quiet close returns no decision rather than reusing a stale quote.
    internal SuefAiGrowthPlanningResult PlanGrowthOnEvents(CivilizationId owner,
        ulong horizonMicro,System.Numerics.BigInteger minimumCashScaled,int maxBirthNodes,
        IEnumerable<FoundationEconomicOpportunityQuote>? alternatives=null,bool planningInputsChanged=false,
        int maxMigrationChecks=0,ulong productiveMoneyMicro=0UL,int maxProductiveChecks=0,ulong logisticsMoneyMicro=0UL,int maxLogisticsChecks=0,bool localSurplusGrowth=false)
    {
        if(!Current.Civilizations.Civilizations.Contains(owner) || horizonMicro==0UL ||
            minimumCashScaled.Sign<0 || maxBirthNodes<=0 || maxMigrationChecks<0 || maxProductiveChecks<0 ||
            (productiveMoneyMicro==0UL)!=(maxProductiveChecks==0) || maxLogisticsChecks<0 ||
            (logisticsMoneyMicro==0UL)!=(maxLogisticsChecks==0))
            throw new ArgumentException("Explicit owner, horizon, reserve and positive node budget required.");
        var price=_provider.PurchasedGrowth??throw new InvalidOperationException("Purchased growth is not enabled.");
        if((maxMigrationChecks>0 || maxProductiveChecks>0 || maxLogisticsChecks>0) && _provider.AutomaticMigration is not null)
            throw new InvalidOperationException("Joint comparison cannot coexist with independent automatic migration.");
        var prior=_accepted.Count>1?_accepted[^2].State:null;
        var triggers=SuefAiGrowthEventGate.Detect(Current,prior,_previous,owner,price,
            minimumCashScaled,planningInputsChanged,maxMigrationChecks>0,productiveMoneyMicro,logisticsMoneyMicro,
            _provider.MarketEventThresholdBasisPoints);
        if(triggers==SuefAiGrowthTrigger.None) return new(triggers,null);
        // The aligned policy cannot evaluate competing gross proxies yet.
        // Suppress even their detached planners under this explicit profile.
        if(TileProductivity || _provider.TerritorialProduction is not null || (_provider.LocalNutritionAllocationBudget.HasValue &&
            (maxMigrationChecks>0 || maxProductiveChecks>0 || maxLogisticsChecks>0)))
            return new(triggers,new SuefAiGrowthAssessment(SuefAiGrowthEvidence.UnsupportedProfile,
                Array.Empty<SuefAiBirthNodeEstimate>(),null,null,null));
        if(maxMigrationChecks==0 && maxProductiveChecks==0 && maxLogisticsChecks==0)
            return new(triggers,AssessGrowthOpportunity(owner,horizonMicro,minimumCashScaled,maxBirthNodes,alternatives,localSurplusGrowth));

        var other=alternatives?.ToArray()??Array.Empty<FoundationEconomicOpportunityQuote>();
        if(other.Any(q=>q is null || (maxMigrationChecks>0 && q.Kind==FoundationEconomicOpportunityKind.Expansion) ||
            (maxProductiveChecks>0 && q.Kind==FoundationEconomicOpportunityKind.ProductiveCapital) ||
            (maxLogisticsChecks>0 && q.Kind==FoundationEconomicOpportunityKind.Logistics)))
            throw new ArgumentException("Joint comparison supplies its own enabled alternatives.");
        // The marginal migration model already uses prior-H effective goods.
        // Mineral scope is checked per endpoint; retain the demand exclusion.
        SuefMarginalMigrationAssessment? migration=null;
        if(maxMigrationChecks>0 && _provider.PrimaryProduction is not null && _provider.AutomaticIdleAllocation &&
            _settlement.Demand.Commodities.All(item=>
                Enum.GetValues<FoundationPhysicalDemandProfile>()
                    .Select(p=>_settlement.Demand.IntensityMicroPerWorker(p,item)).Distinct().Count()==1))
            migration=SuefAutomaticMigrationPlanner.FindBest(_physical,_previous,_provider,_settlement.Demand,
                _time,owner,horizonMicro,minimumCashScaled,maxMigrationChecks,
                new HashSet<PhysicalTacticalTileId>(),true);
        IEnumerable<FoundationEconomicOpportunityQuote> competing=other;
        if(migration?.Score is { } score) competing=competing.Append(score.Quote);
        var productive=maxProductiveChecks>0 && _previous is not null?
            SuefAiProductiveOpportunity.FindBest(Current,_previous,_provider,_settlement.Demand,
                owner,horizonMicro,minimumCashScaled,productiveMoneyMicro,maxProductiveChecks):null;
        if(productive is not null) competing=competing.Append(productive.Score.Quote);
        var logistics=maxLogisticsChecks>0 && _previous is not null?
            SuefAiLogisticsOpportunity.FindBest(_physical,_previous,_provider,owner,horizonMicro,
                minimumCashScaled,logisticsMoneyMicro,maxLogisticsChecks):null;
        if(logistics is not null) competing=competing.Append(logistics.Score.Quote);
        return new(triggers,AssessGrowthOpportunity(owner,horizonMicro,minimumCashScaled,maxBirthNodes,competing,localSurplusGrowth),migration,productive,logistics);
    }

    // Host-facing batch planner. Only explicitly named AI owners are
    // assessed. Ordinary human drafts stay outside this planning boundary.
    internal SuefAiGrowthBatch PlanAiGrowthBatch(IEnumerable<SuefAiGrowthRequest> requests)=>
        SuefAiGrowthBatch.Prepare(this,requests);

    // Operational SUEF turn boundary for an explicit AI roster. Decisions
    // are prepared only once in this call and submitted alongside human
    // drafts through the existing verified collective publication.
    // One native explicit-order priority gate for territorial automation.
    // Already collected arrays: no extra enumeration or planning policy.
    private static bool HasExplicitEconomicOrders(SuefFounderStep[] steps,
        SuefEdgeFundingOrder[] ground,FoundationConstructionWorkerAssignment[] work,
        SuefPaidServiceOrder[] services,SuefLocalActivityOrder[] local,
        SuefProductiveFundingOrder[] productive,FoundationProductiveWorkerAssignment[] productiveWork,
        SuefLocalOccupationOrder[] occupations,SuefGrowthPurchaseOrder[] growth,bool reassessActive)
        =>steps.Length!=0 || ground.Length!=0 || work.Length!=0 || services.Length!=0 ||
            local.Length!=0 || productive.Length!=0 || productiveWork.Length!=0 ||
            occupations.Length!=0 || growth.Length!=0 || reassessActive;

    // Opt-in territorial growth using the existing native purchase and
    // multicivilization occupation forecasts. At most one selected AI per
    // quiet close and two detached native closes per affordable review.
    // A repeated purchase is supported when the entire eligible pool has
    // one economic birth outcome; never optimize a sampled lottery draw.
    private (SuefGrowthPurchaseOrder? Growth,SuefLocalOccupationOrder? Occupation)
        ReviewTerritorialFounderBootstrap(SuefAiGrowthRequest[] requests,
            IReadOnlyList<SuefProvincialExpansionTurnRequest> roster)
    {
        var opening=Current;
        var prior=_previous;
        if(prior?.Sustainability is null || prior.Maintenance is null ||
            _provider.TerritorialProduction is null || _provider.PurchasedGrowth is null ||
            _provider.PrimaryProduction?.Minerals is null || !_provider.SettleExperimentalMaintenance ||
            opening.HumanEfficiency is not {AppliesToProduction:true} nutrition ||
            nutrition.SourceCycle!=opening.Revision || !opening.PurchasedDemography.IsInitialized ||
            opening.EdgeTravels.Pending.Count!=0 || opening.Constructions.Projects.Any(p=>!p.IsActivated) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated) ||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue || !w.Occupation.HasValue ||
                w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            return (null,null);
        var enabled=requests.Where(r=>r.EnableTerritorialBootstrap &&
            roster.Any(p=>p.Policy.Owner==r.Owner && p.Permission.Mode!=SuefProvincialExpansionMode.Manual))
            .OrderBy(r=>r.Owner.Value).ToArray();
        if(enabled.Length==0)return (null,null);
        var selected=enabled[(int)((opening.Revision-1UL)%(ulong)enabled.Length)];
        var people=opening.Workers.Workers.Where(w=>w.Owner==selected.Owner).ToArray();
        bool InScope(PhysicalWorkerRuntimeRecord worker)=>roster.Any(p=>p.Policy.Owner==worker.Owner &&
            p.Policy.Province==worker.CellId && p.Permission.Mode!=SuefProvincialExpansionMode.Manual);
        const int maxQuotes=1024;
        const long maxChecks=100_000L;
        SuefMultiOwnerTerritorialPaths Paths(SuefConsecutiveEconomicSession source)=>
            source.CaptureMultiOwnerTerritorialPaths(16,1024L,10_000_000L,distinguishBudget:true);
        SuefMultiOwnerOccupationRanking? Rank(SuefConsecutiveEconomicSession source,
            SuefMultiOwnerTerritorialPaths paths,PhysicalWorkerRuntimeRecord worker)
        {
            int producers=source.Current.Workers.Workers.Count(w=>w.Activity==PhysicalWorkerActivity.Producing);
            // Idle resident: reserve the entire 20-item ranking before work.
            if(2L*producers+20L*(1L+2L*(producers+1L))>maxQuotes ||
                2L*(producers+20L*(producers+1L))*paths.Nodes.Count>maxChecks)
                return null;
            return SuefMultiOwnerTerritorialBaseline.RankOccupations(source,paths,worker.Owner,
                worker.TacticalTileId!.Value,worker.Id,maxQuotes,maxChecks,System.Numerics.BigInteger.Zero);
        }
        try
        {
            // Assign actual idle residents first, without retaining any
            // detached occupation order. Never purchase more labor while
            // an existing resident remains without productive allocation.
            var idle=people.Where(w=>w.Activity==PhysicalWorkerActivity.Other &&
                w.Occupation==PhysicalWorkerOccupation.Unassigned && InScope(w))
                .OrderBy(w=>w.Id.Value).ToArray();
            if(idle.Length!=0)
                return (null,Rank(this,Paths(this),idle[0])?.Candidate);
            if(people.Length==0 || people.Any(w=>w.Activity!=PhysicalWorkerActivity.Producing || !InScope(w)) ||
                people.Select(w=>(w.CellId,w.TacticalTileId)).Distinct().Count()!=1)
                return (null,null);
            var horizon=Math.Min(8UL,selected.HorizonMicro/1_000_000UL);
            if(horizon<3UL)return (null,null);
            var budget=PreviewGrowthBudget(selected.Owner);
            // All actual residents must belong to the same eligible
            // birthplace. Mixed-node pools require a separate expected-value
            // forecast; do not use a sampled parent to decide whether to buy.
            if(budget.EligibleWorkerCount!=people.Length || budget.MaximumPurchasableQuantity==0UL)
                return (null,null);
            var quote=budget.Quote(1UL);
            var cost=quote.PendingMoneyMicro*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro;
            if(quote.RemainingCashScaled<selected.MinimumCashScaled)return (null,null);
            var operating=prior.Sustainability.Finances.Single(f=>f.Owner==selected.Owner).OperatingResultScaled;
            // Cheap cash-flow screen, not an incremental-return estimate.
            if(operating.Sign<=0 || operating*horizon<cost)return (null,null);
            var empty=Array.Empty<SuefFounderStep>();
            var order=budget.Order(1UL);
            var stay=ForkForDiagnostics();
            var controlClose=stay.Advance(empty);
            // Purchase occurs AFTER the common market/diet close. Check
            // equivalence of every eligible parent's economic inheritance
            // BEFORE executing a detached purchase. The inherited commodity
            // and output placeholders are immaterial for idle labor and
            // overwritten by explicit native primary occupation quotes.
            var closingH=controlClose.State.HumanEfficiency!;
            if(closingH.InheritsNewbornEfficiency &&
                people.Select(w=>closingH.ReadProductionEfficiency(w,controlClose.State.Revision))
                    .Distinct().Skip(1).Any())
                return (null,null);
            var existing=people.Select(w=>w.Id).ToHashSet();
            var bought=ForkForDiagnostics();
            var purchaseClose=bought.Advance(empty,growthOrders:new[]{order});
            var child=purchaseClose.State.Workers.Workers.Single(w=>w.Owner==selected.Owner && !existing.Contains(w.Id));
            bool immediate=_provider.TerritorialProduction is {AllocateNewborns:true};
            if(!immediate && (child.Activity!=PhysicalWorkerActivity.Other || child.Occupation!=PhysicalWorkerOccupation.Unassigned))
                throw new InvalidOperationException("Territorial purchased child differs from native idle admission.");
            if(immediate && child.Activity!=PhysicalWorkerActivity.Producing)return (null,null);
            var stayPaths=Paths(stay);
            var boughtPaths=Paths(bought);
            int baselineProducers=stay.Current.Workers.Workers.Count(w=>w.Activity==PhysicalWorkerActivity.Producing);
            if(2L*baselineProducers>maxQuotes || 2L*baselineProducers*stayPaths.Nodes.Count>maxChecks)
                return (null,null);
            var baseline=SuefMultiOwnerTerritorialBaseline.CompareTwoCloses(stay,stayPaths,maxQuotes,maxChecks);
            SuefMultiOwnerTwoCloseReading after;
            if(immediate)
            {
                int producers=bought.Current.Workers.Workers.Count(w=>w.Activity==PhysicalWorkerActivity.Producing);
                if(2L*producers>maxQuotes || 2L*producers*boughtPaths.Nodes.Count>maxChecks)return (null,null);
                after=SuefMultiOwnerTerritorialBaseline.CompareTwoCloses(bought,boughtPaths,maxQuotes,maxChecks);
            }
            else
            {
                var ranking=Rank(bought,boughtPaths,child);
                if(ranking?.Candidate is not { } candidate)return (null,null);
                after=SuefMultiOwnerTerritorialBaseline.CompareOccupation(bought,boughtPaths,candidate,maxQuotes,maxChecks).Alternative;
            }
            if(after.First.Nutrition.Records.Concat(after.Second.Nutrition.Records)
                .Any(h=>h.Owner==selected.Owner && h.EfficiencyMicro.IsZero))
                return (null,null);
            var incremental=after.Result(selected.Owner)-baseline.Result(selected.Owner);
            var closingDifference=purchaseClose.State.Treasury.Get(selected.Owner).CashScaled-
                controlClose.State.Treasury.Get(selected.Owner).CashScaled;
            // Conditional payback: extrapolate the observed two-close
            // marginal operating result over the remaining bounded horizon.
            // No claim of a full-horizon equilibrium or guaranteed return.
            if(incremental.Sign<=0 || 2*closingDifference+incremental*(horizon-1UL)<=0)
                return (null,null);
            return (order,null);
        }
        catch(SuefTerritorialBudgetExceededException)
        {
            return (null,null);
        }
    }

    internal SuefAiGrowthTurnReceipt AdvanceWithAiGrowth(
        IEnumerable<SuefAiGrowthRequest> aiRequests,
        IEnumerable<SuefGrowthPurchaseDraft> humanDrafts,
        IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        SuefProvincialExpansionTurnRequest? expansion=null,
        SuefProvincialExpansionCommitment? expansionCommitment=null,
        IReadOnlyList<SuefProvincialExpansionTurnRequest>? expansionRoster=null,
        SuefProvincialExpansionSchedule? expansionSchedule=null,
        SuefStrategicExpansionTurnRequest? strategic=null,
        SuefStrategicExpansionCommitment? strategicCommitment=null,
        IEnumerable<SuefElectricalFundingOrder>? electricalFunding=null,
        IEnumerable<SuefElectricalWorkOrder>? electricalWork=null,
        IEnumerable<SuefIndustrialFundingOrder>? industrialFunding=null,
        IEnumerable<SuefIndustrialWorkOrder>? industrialWork=null,IEnumerable<SuefMilitaryPurchaseOrder>? militaryPurchases=null,IEnumerable<SuefMilitaryMoveOrder>? militaryMoves=null,IEnumerable<SuefMilitaryEngagementOrder>? militaryEngagements=null,IEnumerable<SuefMilitaryHostilityOrder>? militaryHostility=null,IEnumerable<SuefMilitaryInfrastructureOrder>? militaryInfrastructure=null)
    {
        ArgumentNullException.ThrowIfNull(aiRequests);
        ArgumentNullException.ThrowIfNull(humanDrafts);
        ArgumentNullException.ThrowIfNull(commands);
        var opening=Current;
        var requests=aiRequests.ToArray();
        SuefAiGrowthBatch.RequireValidRequests(opening,requests);
        var ai= requests.Select(r=>r.Owner).ToHashSet();
        var humans=humanDrafts.ToArray();
        if(humans.Any(d=>d is null || ai.Contains(d.Owner)) ||
            humans.Select(d=>d.Owner).Distinct().Count()!=humans.Length)
            throw new ArgumentException("Human drafts and AI requests must have disjoint unique owners.");
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        var local=activityOrders?.ToArray()??Array.Empty<SuefLocalActivityOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        if(ground.Any(o=>o is null) || work.Any(o=>o is null) || services.Any(o=>o is null) ||
            local.Any(o=>o is null) || productive.Any(o=>o is null) ||
            productiveWork.Any(o=>o is null) || occupations.Any(o=>o is null))
            throw new ArgumentException("Null collective order.");
        foreach(var human in humans) human.RequireMatches(this,steps,ground,productive);

        // One dispatch boundary for the three existing expansion modes.
        // Preserve native purchase validation and defer incompatible H7.
        if(strategic is null && strategicCommitment is not null && expansionRoster is null ||
            expansion is null && expansionCommitment is not null ||
            (expansionRoster is null)!=(expansionSchedule is null) ||
            expansionRoster is not null && expansion is not null ||
            strategic is not null && (expansion is not null || expansionRoster is not null))
            throw new ArgumentException("Require one expansion coordination mode with matching commitment state.");

        var energyFunding=electricalFunding?.ToArray()??Array.Empty<SuefElectricalFundingOrder>();
        var energyWork=electricalWork?.ToArray()??Array.Empty<SuefElectricalWorkOrder>();
        var factoryFunding=industrialFunding?.ToArray()??Array.Empty<SuefIndustrialFundingOrder>();
        var factoryWork=industrialWork?.ToArray()??Array.Empty<SuefIndustrialWorkOrder>();
        bool hasEnergy=energyFunding.Length!=0 || energyWork.Length!=0;
        bool hasIndustry=factoryFunding.Length!=0 || factoryWork.Length!=0;
        var purchases=militaryPurchases?.ToArray()??Array.Empty<SuefMilitaryPurchaseOrder>();
        var unitMoves=militaryMoves?.ToArray()??Array.Empty<SuefMilitaryMoveOrder>();
        var engagements=militaryEngagements?.ToArray()??Array.Empty<SuefMilitaryEngagementOrder>();
        var declarations=militaryHostility?.ToArray()??Array.Empty<SuefMilitaryHostilityOrder>();
        var infrastructure=militaryInfrastructure?.ToArray()??Array.Empty<SuefMilitaryInfrastructureOrder>();
        if(hasEnergy || hasIndustry || purchases.Length!=0 || unitMoves.Length!=0 || engagements.Length!=0 || declarations.Length!=0 || infrastructure.Length!=0)
        {
            // Explicit human construction gets the native collective slot;
            // do not discard an already-funded AI expansion commitment.
            if((hasEnergy && _provider.Electrical?.ManualOrders!=true) ||
                (hasIndustry && !_provider.IndustrialWorkMoneyMicro.HasValue) || (purchases.Length!=0 && _provider.MilitaryUnits is null) || (unitMoves.Length!=0 && _provider.MilitaryUnits?.GroundEffortUnitsPerTurn is null) || (engagements.Length!=0 && _provider.MilitaryUnits?.Combat is null) || (declarations.Length!=0 && _provider.MilitaryUnits?.Combat?.UseRuntimeDiplomacy!=true) || (infrastructure.Length!=0 && _provider.MilitaryUnits?.Combat?.InfrastructureDamageMicro is null) || strategicCommitment is not null ||
                expansionCommitment is not null || expansionSchedule?.Commitment is not null)
                throw new InvalidOperationException("Explicit construction requires its native policy and no carried expansion commitment.");
            var energyGrowth=humans.Where(d=>d.PendingQuantity>0UL).OrderBy(d=>d.Owner.Value)
                .Select(d=>d.Budget.Order(d.PendingQuantity)).ToArray();
            var energyPublication=Advance(steps,ground,work,services,local,productive,productiveWork,occupations,
                reassessActive,energyGrowth,energyFunding,energyWork,factoryFunding,factoryWork,purchases,unitMoves,engagements,declarations,infrastructure);
            return new(energyPublication,Array.Empty<SuefAiGrowthOwnerDecision>(),
                Array.AsReadOnly(requests.Select(r=>r.Owner).OrderBy(o=>o.Value).ToArray()));
        }

        if(_provider.TerritorialProduction is not null || strategic is not null || expansionRoster is not null || expansion is not null)
        {
            var growth=humans.Where(d=>d.PendingQuantity>0UL).OrderBy(d=>d.Owner.Value)
                .Select(d=>d.Budget.Order(d.PendingQuantity)).ToArray();
            var deferredOwners=Array.AsReadOnly(requests.Select(r=>r.Owner).OrderBy(o=>o.Value).ToArray());
            SuefAiGrowthTurnReceipt Receipt(SuefFirstEconomicPublication publication)=>
                new(publication,Array.Empty<SuefAiGrowthOwnerDecision>(),deferredOwners);
            if(strategic is not null)
            {
                RequireStrategicExpansionTurnRequest(strategic);
                if(!ai.Contains(strategic.Policy.Owner))
                    throw new ArgumentException("Strategic automation requires a configured nonhuman owner.");
                var turn=AdvanceWithStrategicExpansionTurn(strategic,strategicCommitment,
                    steps,ground,work,services,local,productive,productiveWork,occupations,reassessActive,growth);
                return Receipt(turn.Publication) with {StrategicExpansion=turn};
            }
            if(expansionRoster is not null && expansionSchedule is not null)
            {
                // Strategic and provincial opportunities share the same
                // single native publication slot, never a second close.
                foreach(var row in expansionRoster)RequireProvincialExpansionTurnRequest(row);
                if(expansionRoster.Select(SuefProvincialExpansionScope.From).Distinct().Count()!=expansionRoster.Count ||
                    expansionSchedule.FundedScope.HasValue!=(expansionSchedule.Commitment is not null))
                    throw new ArgumentException("Require unique expansion scopes and matched funded identity.");
                var strategicOwners=requests.Where(r=>r.EnableTerritorialStrategic)
                    .Select(r=>r.Owner).OrderBy(o=>o.Value).ToArray();
                SuefAiGrowthTurnReceipt StrategicSlot(CivilizationId owner,SuefStrategicExpansionCommitment? carried)
                {
                    // Separate civilization-wide known-land review; no
                    // strategic expenditure authority in this first profile.
                    var request=new SuefStrategicExpansionTurnRequest(
                        new(owner,8,128,16),8,32,System.Numerics.BigInteger.Zero,16,
                        new(owner,false,false,0UL,0UL),100_000UL,100_000UL);
                    RequireStrategicExpansionTurnRequest(request);
                    var turn=AdvanceWithStrategicExpansionTurn(request,carried,steps,ground,work,
                        services,local,productive,productiveWork,occupations,reassessActive,growth);
                    return Receipt(turn.Publication) with {StrategicExpansion=turn};
                }
                if(strategicCommitment is not null)
                {
                    var owner=strategicCommitment.Candidate.FirstStep.Owner;
                    if(expansionSchedule.Commitment is not null || !strategicOwners.Contains(owner))
                        throw new InvalidOperationException("Strategic continuation requires its enabled AI and no provincial commitment.");
                    return StrategicSlot(owner,strategicCommitment);
                }
                // Existing funded continuation and explicit human/native
                // orders take priority; growth also retains its existing slot.
                if(requests.Any(r=>r.EnableTerritorialBootstrap) && expansionSchedule.Commitment is null &&
                    !expansionSchedule.FundedScope.HasValue &&
                    !HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive))
                {
                    var bootstrap=ReviewTerritorialFounderBootstrap(requests,expansionRoster);
                    if(bootstrap.Growth is { } purchase)growth=new[]{purchase};
                    if(bootstrap.Occupation is { } assignment)occupations=new[]{assignment};
                }
                // One strategic slot every four accepted openings, with
                // deterministic owner rotation independent of province cursor.
                // No new persistent rotation or speculative route state.
                if(strategicOwners.Length!=0 && opening.Revision>0UL && opening.Revision%4UL==0UL &&
                    expansionSchedule.Commitment is null &&
                    !HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive))
                {
                    var owner=strategicOwners[(int)((opening.Revision/4UL-1UL)%(ulong)strategicOwners.Length)];
                    return StrategicSlot(owner,null);
                }
                // CONS-04: the ordinary trace spent 20 detached closes
                // repeatedly reviewing losing provincial investments. In
                // the integrated profile leave one of four quiet openings
                // to the native economy alone; preserve the rotation cursor.
                // Fresh structural orders on the last close wake review
                // early. No stale forecast, cached price or saved cooldown.
                if(strategicOwners.Length!=0 && opening.Revision%4UL==2UL &&
                    expansionSchedule.Commitment is null && _previous is { } last &&
                    !HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive) &&
                    last.Witness.Commands.Count==0 && last.Witness.GrowthReservations.Count==0 &&
                    last.Witness.OccupationOrders.Count==0 && last.Witness.Funding.Count==0 &&
                    last.Witness.ProductiveFunding.Count==0 && last.Witness.Construction.Count==0 &&
                    last.Witness.ProductiveConstruction.Count==0)
                {
                    var quietPublication=Advance(steps,ground,work,services,local,productive,productiveWork,occupations,reassessActive,growth);
                    var quietTurn=new SuefProvincialExpansionTurn(SuefProvincialExpansionTurnStatus.CadenceDeferred,
                        quietPublication,null);
                    return Receipt(quietPublication) with {Expansion=quietTurn,
                        ScheduledExpansion=new(null,quietTurn,expansionSchedule)};
                }
                var scheduled=AdvanceWithCollectiveProvincialExpansion(expansionRoster,expansionSchedule,
                    steps,ground,work,services,local,productive,productiveWork,occupations,reassessActive,growth);
                return Receipt(scheduled.Turn.Publication) with {Expansion=scheduled.Turn,ScheduledExpansion=scheduled};
            }
            // An unconfigured territorial turn is still a native ordinary
            // close. Never call H7 just to return unsupported evidence.
            if(expansion is null)
                return Receipt(Advance(steps,ground,work,services,local,productive,productiveWork,occupations,reassessActive,growth));
            var scope=expansion;
            RequireProvincialExpansionTurnRequest(scope);
            var provincial=AdvanceWithProvincialExpansionTurn(scope.Policy,scope.Permission,
                scope.MaxCandidates,scope.MaxEvaluations,scope.MaxQuotes,scope.MaxBuyerChecks,
                scope.MaxOrigins,scope.MaxPairs,scope.MaxGraphLocations,
                steps,ground,work,services,local,productive,productiveWork,occupations,reassessActive,
                growth,scope.InvestmentPolicy,scope.InvestmentPlan,expansionCommitment,
                scope.InvestmentSizes);
            return Receipt(provincial.Publication) with {Expansion=provincial};
        }

        // H7 estimates assume no new same-owner commitments. Explicit
        // orders take priority; other owners may still evaluate growth.
        // Deferral is an evidence limitation, not a purchase admission rule.
        var busy=steps.Select(o=>o.Owner).Concat(ground.Select(o=>o.Investor))
            .Concat(productive.Select(o=>o.Investor)).Concat(local.Select(o=>o.Owner))
            .Concat(occupations.Select(o=>o.Owner)).Concat(services.SelectMany(o=>new[]{o.Owner,o.Seller}))
            .ToHashSet();
        var assigned=work.Select(o=>o.Worker).Concat(productiveWork.Select(o=>o.Worker)).ToHashSet();
        if(assigned.Count>0)
            foreach(var worker in opening.Workers.Workers)
                if(assigned.Contains(worker.Id)) busy.Add(worker.Owner);
        // Do not compete for a productive target already being explicitly
        // funded by another owner in this collective plan.
        var explicitNodes=productive.Select(o=>o.Target.Node).ToHashSet();
        if(explicitNodes.Count>0)
            foreach(var worker in opening.Workers.Workers)
                if(worker.TacticalTileId is { } node && explicitNodes.Contains(node))
                    busy.Add(worker.Owner);
        // Explicit ground funding takes priority over an AI title claim.
        // Defer only a logistics-enabled owner with a resident at that edge.
        if(ground.Length>0 && requests.Any(r=>r.MaxLogisticsChecks>0))
        {
            var topology=_provider.Geography.Surface.Source.World.PhysicalTopology;
            var explicitEnds=ground.Where(o=>!o.RiverBank.HasValue &&
                o.Edge.FineGoldbergParameters==topology.Parameters &&
                o.Edge.FineStrategicEdgeId.Value>0UL && o.Edge.FineStrategicEdgeId.Value<=(ulong)topology.Edges.Count)
                .SelectMany(o=>topology.Edges[checked((int)o.Edge.FineStrategicEdgeId.Value-1)].IncidentCellIds).ToHashSet();
            var logisticsOwners=requests.Where(r=>r.MaxLogisticsChecks>0).Select(r=>r.Owner).ToHashSet();
            foreach(var worker in opening.Workers.Workers)
                if(logisticsOwners.Contains(worker.Owner) && worker.TacticalTileId is { } node &&
                    explicitEnds.Contains(node.FineStrategicCellId)) busy.Add(worker.Owner);
        }
        // In the opt-in local model, orders elsewhere can invalidate the
        // shared allocation budget or force the calendar to use gross.
        // Defer all aligned planning until the explicit commitments close.
        bool deferAligned=_provider.LocalNutritionAllocationBudget.HasValue &&
            (steps.Length!=0 || ground.Length!=0 || work.Length!=0 || services.Length!=0 ||
                local.Length!=0 || productive.Length!=0 || productiveWork.Length!=0 ||
                occupations.Length!=0 || humans.Any(d=>d.PendingQuantity!=0UL) ||
                opening.EdgeTravels.Pending.Count!=0);
        var deferred=requests.Where(r=>deferAligned || reassessActive || busy.Contains(r.Owner))
            .Select(r=>r.Owner).OrderBy(o=>o.Value).ToArray();
        var deferredSet=deferred.ToHashSet();
        var batch=PlanAiGrowthBatch(requests.Where(r=>!deferredSet.Contains(r.Owner)));
        var drafts=humans.Concat(batch.PurchaseDrafts).ToArray();
        var selectedMoves=batch.Decisions.Select(d=>d.Result.SelectedMigration)
            .Where(step=>step.HasValue).Select(step=>step.GetValueOrDefault());
        var nextFunding=productive.ToList();
        var nextWork=productiveWork.ToList();
        ulong nextProject=opening.ProductiveInfrastructure.Projects.Count==0?0UL:opening.ProductiveInfrastructure.Projects[^1].Id;
        nextProject=checked(nextProject+(ulong)productive.Length);
        foreach(var candidate in batch.Decisions.Select(d=>d.Result.SelectedProductive).OfType<SuefAiProductiveCandidate>())
        {
            nextFunding.Add(candidate.Funding);
            nextWork.Add(new(candidate.Builder,checked(++nextProject)));
        }
        var nextGround=ground.ToList();
        var nextGroundWork=work.ToList();
        ulong nextGroundProject=opening.Constructions.Projects.Count==0?0UL:opening.Constructions.Projects[^1].Id;
        nextGroundProject=checked(nextGroundProject+(ulong)ground.Length);
        foreach(var candidate in batch.Decisions.Select(d=>d.Result.SelectedLogistics).OfType<SuefAiLogisticsCandidate>())
        {
            nextGround.Add(candidate.Funding);
            nextGroundWork.Add(new(candidate.Builder,checked(++nextGroundProject)));
        }
        var publication=AdvanceWithGrowthDrafts(drafts,steps.Concat(selectedMoves),nextGround,nextGroundWork,services,local,
            nextFunding,nextWork,occupations,reassessActive);
        return new(publication,batch.Decisions,Array.AsReadOnly(deferred));
    }

    // Explicit host opt-in. One owner, one bounded search, at most one
    // move and one native close. A separate unified opportunity host may
    // later arbitrate this against investment and specialization.
    internal SuefTileMigrationAutomationReceipt AdvanceWithTileMigrationAutomation(
        SuefTileMigrationAutomationRequest request,IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        ArgumentNullException.ThrowIfNull(request);ArgumentNullException.ThrowIfNull(commands);
        var opening=Current;var accepted=_previous;
        if(!opening.Civilizations.Civilizations.Contains(request.Owner)||request.HorizonMicro==0UL||
            request.MinimumCashScaled.Sign<0||request.MaxCandidateChecks<=0||request.MaxQuotes<=0)
            throw new ArgumentException("Require owner, positive horizon and budgets, nonnegative reserve.");
        var scope=SuefTerritorialProvinceScope.Capture(request.EnabledProvinces,id=>_provider.Geography.Boards.ContainsKey(id));
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        var local=activityOrders?.ToArray()??Array.Empty<SuefLocalActivityOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var growth=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        if(!ReferenceEquals(opening,Current)||!ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Opening changed during migration order collection.");
        var previous=_migrationSchedules.GetValueOrDefault(request.Owner);
        var sweep=previous?.Sweep??SuefTileMigrationSweep.Empty;
        SuefTileMigrationAutomationReceipt Publish(SuefTerritorialAutomationStatus status,SuefTileMigrationSweep next,
            SuefTerritorialAutomationTrigger triggers=SuefTerritorialAutomationTrigger.None,
            int examined=0,int estimates=0,int quotes=0,SuefTileMigrationEstimate? selected=null)
        {
            if(!ReferenceEquals(opening,Current)||!ReferenceEquals(accepted,_previous))
                throw new InvalidOperationException("Opening changed during migration scheduling.");
            selected?.RequireMatches(this);
            var automatic=selected is null?Array.Empty<SuefFounderStep>():new[]{selected.Step};
            var close=Advance(steps.Concat(automatic),ground,work,services,local,productive,productiveWork,
                occupations,reassessActive,growth);
            _migrationSchedules[request.Owner]=new(next,scope,close.State.Revision,request.HorizonMicro,request.MinimumCashScaled);
            return new(close,status,triggers,Array.AsReadOnly(automatic),examined,estimates,quotes,next.RemainingCount);
        }
        if(HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive))
            return Publish(SuefTerritorialAutomationStatus.ExplicitOrders,scope.Disabled?SuefTileMigrationSweep.Empty:sweep.RequestRefresh());
        if(scope.Disabled)return Publish(SuefTerritorialAutomationStatus.DisabledScope,SuefTileMigrationSweep.Empty);
        if(accepted is null)return Publish(SuefTerritorialAutomationStatus.NoAcceptedOpening,sweep.RequestRefresh());
        if(!TileProductivity||_tileSpecialization is null||_provider.PrimaryProduction is null||
            _provider.MilitaryUnits is not null||_provider.Electrical is not null||_provider.IndustrialWorkMoneyMicro.HasValue||
            opening.EdgeTravels.Pending.Count!=0||opening.Constructions.Projects.Any(p=>!p.IsActivated)||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue||w.Activity is not
                (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            return Publish(SuefTerritorialAutomationStatus.UnsupportedProfile,sweep.RequestRefresh());
        if(opening.Treasury.Get(request.Owner).CashScaled<request.MinimumCashScaled)
            return Publish(SuefTerritorialAutomationStatus.QuietOpening,sweep.RequestRefresh());
        bool changed=request.PlanningInputsChanged||previous is null||previous.Cycle!=opening.Revision||
            !scope.Matches(previous.Scope)||previous.HorizonMicro!=request.HorizonMicro||
            previous.MinimumCashScaled!=request.MinimumCashScaled;
        var events=SuefTerritorialAutomationEvents.Detect(opening,_accepted.Count>1?_accepted[^2].State:null,
            accepted,request.Owner,changed,_provider.MarketEventThresholdBasisPoints);
        if(!opening.Workers.Workers.Any(w=>w.Owner==request.Owner&&scope.Includes(w.CellId)&&w.Activity==PhysicalWorkerActivity.Other))
            events&=~SuefTerritorialAutomationTrigger.IdleResident;
        if(events==SuefTerritorialAutomationTrigger.None&&!sweep.NeedsReview)
            return Publish(SuefTerritorialAutomationStatus.QuietOpening,sweep);
        var people=opening.Workers.Workers.Where(w=>w.Owner==request.Owner&&scope.Includes(w.CellId)).ToArray();
        // Index actual known crossings once. The individual scout must
        // still authorize each checked edge before any production quote.
        var adjacency=KnownGroundCrossings(request.Owner).SelectMany(c=>new[]{(At:c.A,To:c.B),(At:c.B,To:c.A)})
            .Distinct().ToLookup(c=>c.At,c=>c.To);
        var visible=VisibilityFor(request.Owner).UnitVisible.ToHashSet();
        var residents=opening.Workers.Workers.ToLookup(w=>w.TacticalTileId!.Value);
        bool minerals=_provider.PrimaryProduction.Minerals is not null;
        var eligible=people.SelectMany(w=>adjacency[w.TacticalTileId!.Value]
            .Where(target=>visible.Contains(target)&&scope.Includes(_physical.RegionAfterKnownStep(w.CellId,target.FineStrategicCellId))&&
                residents[target].All(r=>r.Owner==request.Owner)&&(!minerals||residents[target].Any()))
            .Where(_=>residents[w.TacticalTileId!.Value].All(r=>r.Owner==request.Owner))
            .Select(target=>new SuefFounderStep(request.Owner,w.Id,w.TacticalTileId!.Value,target))).ToArray();
        if(eligible.Length==0)return Publish(SuefTerritorialAutomationStatus.NoCandidates,SuefTileMigrationSweep.Empty,events);
        var selection=sweep.Select(eligible,events);
        var nextSweep=selection.Sweep;
        if(selection.Candidates.Count==0)return Publish(SuefTerritorialAutomationStatus.QuietOpening,nextSweep,selection.Triggers);
        int examined=0,estimates=0,quotes=0;
        int bound=SuefTileMigrationEstimate.TechnicalQuoteBound(_settlement.Demand);
        SuefTileMigrationInputs? inputs=null;
        SuefTileMigrationEstimate? best=null;
        bool deferred=false;
        foreach(var candidate in selection.Candidates.Take(request.MaxCandidateChecks))
        {
            // Reserve the full conservative bound before any estimate.
            // A budget-deferred candidate stays at the unconsumed head.
            if(request.MaxQuotes-quotes<bound){deferred=true;break;}
            try{_physical.RequireKnownTimedEdge(candidate);}
            catch(ArgumentException){examined++;continue;}
            inputs??=new(this,request.Owner);
            var estimate=SuefTileMigrationEstimate.Prepare(this,_physical,_settlement.Demand,_time,candidate,
                request.HorizonMicro,request.MinimumCashScaled,request.MaxQuotes-quotes,inputs);
            examined++;estimates++;quotes=checked(quotes+estimate.QuoteCount);
            if(estimate.Improving&&(best is null||
                estimate.Score!.IncrementalMoneyNumerator>best.Score!.IncrementalMoneyNumerator))
                best=estimate;
        }
        nextSweep=nextSweep.Complete(examined);
        // Only one best positive opportunity in the examined batch. No
        // cached forecasts for the remainder; every later close re-quotes.
        if(best is not null)nextSweep=nextSweep.RequestRefresh();
        return Publish(deferred&&best is null?SuefTerritorialAutomationStatus.BudgetDeferred:
            SuefTerritorialAutomationStatus.Planned,nextSweep,selection.Triggers,examined,estimates,quotes,best);
    }

    // Explicit investment-only host. Review one site and a bounded
    // list of funding sizes against the same accepted opening.
    internal SuefTileInvestmentAutomationReceipt AdvanceWithTileInvestmentAutomation(
        SuefTileInvestmentAutomationRequest request,IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        ArgumentNullException.ThrowIfNull(request);ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(request.Policy);ArgumentNullException.ThrowIfNull(request.Policy.Provinces);
        ArgumentNullException.ThrowIfNull(request.Sizes);
        var opening=Current;var accepted=_previous;
        var policy=request.Policy;
        var permissions=policy.Provinces.OrderBy(p=>p.Province.Value).ToArray();
        var sizes=request.Sizes.OrderBy(s=>s).ToArray();
        if(!opening.Civilizations.Civilizations.Contains(policy.Owner)||request.HorizonMicro==0UL||
            request.MaxCandidateChecks<=0||request.MarginScaled.Sign<0||
            sizes.Length==0||sizes.Any(s=>s==0UL)||sizes.Distinct().Count()!=sizes.Length||
            permissions.Any(p=>!p.Province.IsValid||!_provider.Geography.Boards.ContainsKey(p.Province))||
            permissions.Select(p=>p.Province).Distinct().Count()!=permissions.Length)
            throw new ArgumentException("Require actual owner, valid permissions, unique positive sizes and explicit review limits.");
        policy=policy with {Provinces=Array.AsReadOnly(permissions)};
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        var local=activityOrders?.ToArray()??Array.Empty<SuefLocalActivityOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var growth=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        if(!ReferenceEquals(opening,Current)||!ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Opening changed during investment order collection.");
        var previous=_tileInvestmentSchedules.GetValueOrDefault(policy.Owner);
        var sweep=previous?.Sweep??SuefTileAutomationSweep.Empty;
        var limits=permissions.Where(p=>p.AllowProductive&&p.MaxMoneyMicro>0UL).ToDictionary(p=>p.Province);
        ulong affordable=0UL;
        if(opening.Treasury.HasClosedEconomicCycle)
        {
            var cash=opening.Treasury.Get(policy.Owner).CashScaled-GlobalArenaMoneyScale.FromMoneyMicro(policy.MinimumCashReserveMoneyMicro);
            affordable=sizes.Where(s=>s<=policy.MaxMoneyMicro&&GlobalArenaMoneyScale.FromMoneyMicro(s)<=cash)
                .DefaultIfEmpty(0UL).Max();
        }
        SuefTileInvestmentAutomationReceipt Publish(SuefTerritorialAutomationStatus status,SuefTileAutomationSweep next,
            SuefTerritorialAutomationTrigger triggers=SuefTerritorialAutomationTrigger.None,
            PhysicalTacticalTileId? assessed=null,int evaluated=0,SuefTileProductiveInvestmentEstimate? selected=null)
        {
            if(!ReferenceEquals(opening,Current)||!ReferenceEquals(accepted,_previous))
                throw new InvalidOperationException("Opening changed during investment scheduling.");
            SuefFirstEconomicPublication close;
            SuefProductiveFundingOrder? submitted=null;
            if(selected is null)
                close=Advance(steps,ground,work,services,local,productive,productiveWork,occupations,reassessActive,growth);
            else
            {
                selected.Draft.RequireMatches(this);
                submitted=selected.Draft.Productive.Single();
                // Draft already passed native funding validation under this
                // exact immutable permission snapshot and opening.
                ulong projectId=opening.ProductiveInfrastructure.Projects.Count==0?1UL:
                    checked(opening.ProductiveInfrastructure.Projects.Max(p=>p.Id)+1UL);
                close=AdvanceWithProvincialInvestmentDraft(selected.Draft,
                    productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(selected.Builder,projectId)});
            }
            _tileInvestmentSchedules[policy.Owner]=new(next,policy,Array.AsReadOnly(sizes),request.HorizonMicro,
                request.MarginScaled,affordable,close.State.Revision);
            return new(close,status,triggers,assessed,evaluated,submitted,selected?.Builder,next.RemainingCount);
        }
        bool disabled=limits.Count==0||policy.MaxMoneyMicro==0UL;
        if(HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive))
            return Publish(SuefTerritorialAutomationStatus.ExplicitOrders,disabled?SuefTileAutomationSweep.Empty:sweep.RequestRefresh());
        if(disabled)return Publish(SuefTerritorialAutomationStatus.DisabledScope,SuefTileAutomationSweep.Empty);
        if(accepted is null)return Publish(SuefTerritorialAutomationStatus.NoAcceptedOpening,sweep.RequestRefresh());
        if(!TileProductivity||_tileSpecialization is null||_provider.PrimaryProduction is not { } primary||
            _provider.Policy.ConstructionMoneyMicroPerWholeWork is not { } rate||
            _provider.MilitaryUnits is not null||_provider.Electrical is not null||_provider.IndustrialWorkMoneyMicro.HasValue||
            opening.EdgeTravels.Pending.Count!=0||opening.Constructions.Projects.Any(p=>!p.IsActivated)||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)||
            (_provider.InventoryDemand is not null&&(!_provider.SettleExperimentalMaintenance||accepted.Maintenance is null)))
            return Publish(SuefTerritorialAutomationStatus.UnsupportedProfile,sweep.RequestRefresh());
        if(affordable==0UL)return Publish(SuefTerritorialAutomationStatus.QuietOpening,sweep.RequestRefresh());
        bool changed=request.PlanningInputsChanged||previous is null||previous.Cycle!=opening.Revision||
            previous.HorizonMicro!=request.HorizonMicro||previous.MarginScaled!=request.MarginScaled||
            previous.AffordableSize!=affordable||previous.Policy.MaxMoneyMicro!=policy.MaxMoneyMicro||
            previous.Policy.MinimumCashReserveMoneyMicro!=policy.MinimumCashReserveMoneyMicro||
            !previous.Policy.Provinces.SequenceEqual(permissions)||!previous.Sizes.SequenceEqual(sizes);
        var events=SuefTerritorialAutomationEvents.Detect(opening,_accepted.Count>1?_accepted[^2].State:null,
            accepted,policy.Owner,changed,_provider.MarketEventThresholdBasisPoints);
        var ledger=opening.ProductiveInfrastructure.IsInitialized?opening.ProductiveInfrastructure:
            FoundationProductiveInfrastructureRuntimeState.CreateEmpty(primary.CapitalReferences());
        var sites=new Dictionary<PhysicalTacticalTileId,SuefTileInvestmentSite>();
        BigInteger H(PhysicalWorkerRuntimeRecord w)=>opening.HumanEfficiency is {AppliesToProduction:true} nutrition?
            nutrition.ReadProductionEfficiency(w,opening.Treasury.LastSettledEconomicCycleOrdinal):FoundationTileProductivityLaw.Whole;
        foreach(var group in opening.Workers.Workers.Where(w=>w.TacticalTileId.HasValue).GroupBy(w=>w.TacticalTileId!.Value))
        {
            if(group.Any(w=>w.Owner!=policy.Owner||!limits.ContainsKey(w.CellId)||
                w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))continue;
            var selection=_tileSpecialization.Read(group.Key);
            if(selection is null||!group.Any(w=>w.Activity==PhysicalWorkerActivity.Producing))continue;
            var target=FoundationTerritorialProductionPolicy.Target(group.Key,selection.Occupation,selection.Item);
            if(!primary.SupportsTarget(target))continue;
            var stock=ledger.Read(target);
            if(stock.PendingCapitalMoneyMicro!=0UL||(stock.ReservedOwner.HasValue&&stock.ReservedOwner!=policy.Owner))continue;
            ulong cap=Math.Min(Math.Min(affordable,rate),group.Min(w=>limits[w.CellId].MaxMoneyMicro));
            cap=Math.Min(cap,ulong.MaxValue-stock.ActivatedCapitalMoneyMicro);
            var amounts=sizes.Where(s=>s<=cap).ToArray();
            if(amounts.Length==0)continue;
            // For fixed construction time and N, sacrificing the lowest
            // effective worker effort maximizes construction-period output.
            var builder=group.OrderBy(H).ThenBy(w=>w.Id.Value).First();
            sites.Add(group.Key,new(target,builder.Id,builder.CellId,amounts));
        }
        if(sites.Count==0)return Publish(SuefTerritorialAutomationStatus.NoCandidates,SuefTileAutomationSweep.Empty,events);
        var pick=sweep.Select(sites.Select(p=>new SuefTileAutomationCandidate(p.Key,p.Value.Builder,false)).ToArray(),events);
        if(pick.Candidate is not { } candidate)
            return Publish(SuefTerritorialAutomationStatus.QuietOpening,pick.Sweep,pick.Triggers);
        var site=sites[candidate.Node];
        // Never rank an incomplete size list: defer this site intact.
        if(site.Sizes.Length>request.MaxCandidateChecks)
            return Publish(SuefTerritorialAutomationStatus.BudgetDeferred,pick.Sweep,pick.Triggers);
        var estimates=site.Sizes.Select(amount=>AssessTileProductiveInvestment(policy,site.Province,
            new SuefProductiveFundingOrder(policy.Owner,site.Target,amount),site.Builder,request.HorizonMicro)).ToArray();
        var best=SuefTileInvestmentAutomation.Select(estimates,request.MarginScaled,request.HorizonMicro);
        var remaining=pick.Sweep.Complete(candidate.Node);
        if(best is not null)remaining=remaining.RequestRefresh();
        return Publish(SuefTerritorialAutomationStatus.Planned,remaining,pick.Triggers,candidate.Node,estimates.Length,best);
    }

    internal SuefTileProductiveInvestmentEstimate AssessTileProductiveInvestment(
        SuefProvincialInvestmentPolicy policy,StrategicCellId province,SuefProductiveFundingOrder funding,
        PhysicalWorkerId builder,ulong horizonMicro)
    {
        if(!TileProductivity||_tileSpecialization is null)
            throw new InvalidOperationException("Require specialized tile productivity.");
        return SuefTileProductiveInvestmentEstimate.Prepare(this,_settlement.Demand,policy,province,funding,builder,horizonMicro);
    }

    internal SuefTileMigrationEstimate AssessTileMigration(SuefFounderStep step,ulong horizonMicro,
        BigInteger minimumCashScaled,int maxQuotes)
    {
        if(!TileProductivity||_tileSpecialization is null)
            throw new InvalidOperationException("Require specialized tile productivity.");
        return SuefTileMigrationEstimate.Prepare(this,_physical,_settlement.Demand,_time,step,
            horizonMicro,minimumCashScaled,maxQuotes);
    }

    internal SuefMarginalMigrationAssessment AssessMarginalMigration(SuefFounderStep step,ulong horizonMicro,
        System.Numerics.BigInteger minimumCashScaled)
    {
        if(TileProductivity||_provider.TerritorialProduction is not null)
            throw new InvalidOperationException("Migration estimator requires the matching territorial allocation profile.");
        return SuefMarginalMigrationAssessment.Evaluate(_physical,_previous,_provider,_settlement.Demand,_time,
            step,horizonMicro,minimumCashScaled);
    }

    // Consultative only; command admission remains with the physical calendar.
    internal SuefMigrationAssessment AssessMigration(SuefFounderStep step,ulong horizonMicro,
        System.Numerics.BigInteger minimumCashScaled)
    {
        if(TileProductivity||_provider.TerritorialProduction is not null)
            throw new InvalidOperationException("Migration estimator requires the matching territorial allocation profile.");
        return SuefMigrationAssessment.Evaluate(_physical,_previous,_provider,_settlement.Demand,_time,
            step,horizonMicro,minimumCashScaled);
    }

    internal SuefConsecutiveEconomicSession(Session genesis,SuefPhysicalCalendarPolicy time,
        SuefBoundNaturalLogistics provider,FoundationAuthoritativeEconomicSettlementPolicy settlement,
        SuefEconomicCyclePolicy policy,bool specializeTiles=false,bool tileProductivity=false)
    {
        ArgumentNullException.ThrowIfNull(genesis);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(settlement);
        ArgumentNullException.ThrowIfNull(policy);
        if (genesis.Current.Revision!=0UL || genesis.Current.Treasury.IsInitialized ||
            time.EffortUnitsPerTurn==0U || !ReferenceEquals(settlement.Cargo,policy.Cargo))
            throw new ArgumentException("Consecutive session requires unused genesis and fixed policies.");
        policy.RequireValid();
        _opening=genesis.Fork(); _physical=_opening.Fork();
        _time=time; _openingProvider=provider; _provider=provider; _settlement=settlement; _policy=policy;
        if(tileProductivity&&(!specializeTiles||provider.TerritorialProduction is not null||
            provider.IndustrialEffects is not null))
            throw new ArgumentException("Tile productivity requires manual specialization without the legacy territorial or industrial response.");
        TileProductivity=tileProductivity;
        if(specializeTiles)
        {
            _tileSpecialization=SuefTileSpecializationAdmission.Open(genesis.Current,provider);
            _openingSpecializationDigest=SuefTileSpecializationEvidence.Compute(_tileSpecialization,provider.Geography,
                new CanonicalWorldStateHasher().Compute(genesis.Current));
        }
    }

    // Private forecast view of a verified, not-yet-exposed publication.
    // Used only for the existing stationary occupation reader. Never
    // advances, saves, or becomes the authoritative gameplay session.
    private SuefConsecutiveEconomicSession(SuefTimedEconomicClose verified,SuefFirstEconomicPublication closing)
    {
        _physical=verified.Physical.ForkPublished(closing.State,verifiedGrowth:verified.Witness.GrowthReservations);
        _opening=_physical.Fork();
        _previous=closing;
        _accepted.Add(closing);
        _time=closing.Witness.TimePolicy;
        _provider=_openingProvider=verified.EffectiveProvider;
        _settlement=closing.Witness.Settlement;
        _policy=closing.Witness.CyclePolicy;
    }

    // Only actual final arrivals, including a carried journey finishing
    // this cycle. Never reveal or assign at an uncompleted crossing.
    internal static IReadOnlySet<PhysicalWorkerId> CompletedAutomaticArrivals(SuefTimedEconomicClose verified)
    {
        if(verified.EffectiveProvider.TerritorialProduction?.AutomaticArrivalOwner is not { } owner)
            return new HashSet<PhysicalWorkerId>();
        var arrived=verified.Physical.MotionEvents.Where(e=>e.Kind==SuefCalendarMotionKind.Arrive &&
            e.Step.Owner==owner).Select(e=>e.Step.Worker).ToHashSet();
        return verified.Physical.Ending.Workers.Workers.Where(w=>arrived.Contains(w.Id) &&
            w.Owner==owner && w.TacticalTileId.HasValue &&
            w.Activity is PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other &&
            !verified.Physical.Ending.EdgeTravels.Pending.Any(p=>p.Worker==w.Id))
            .Select(w=>w.Id).ToHashSet();
    }

    internal static SuefFirstEconomicPublication AssignVerifiedNextOccupations(SuefTimedEconomicClose verified,
        SuefFirstEconomicPublication closing,IReadOnlySet<PhysicalWorkerId> arrivals)
    {
        var view=new SuefConsecutiveEconomicSession(verified,closing);
        var primary=view._provider.PrimaryProduction!;
        var existing=verified.Physical.Ending.Workers.Workers.Select(w=>w.Id).ToHashSet();
        var workers=closing.State.Workers.Workers.Where(w=>
            arrivals.Contains(w.Id) || !existing.Contains(w.Id) &&
            verified.EffectiveProvider.TerritorialProduction is {AllocateNewborns:true})
            .OrderBy(w=>existing.Contains(w.Id)?1:0).ThenBy(w=>w.Id.Value).ToArray();
        var assignments=new List<SuefLocalOccupationOrder>();
        var reviewedArrivals=new List<PhysicalWorkerId>();
        int fullReviews=0;
        foreach(var original in workers)
        {
            var child=view.Current.Workers.Workers.Single(w=>w.Id==original.Id);
            bool arrived=arrivals.Contains(child.Id);
            var opening=view.Current;
            var node=child.TacticalTileId!.Value;
            if(arrived)
            {
                reviewedArrivals.Add(child.Id);
                // A carried occupation with zero technical output must
                // not win the incumbent comparison merely by existing.
                if(child.Activity==PhysicalWorkerActivity.Producing &&
                    primary.QuoteWithCapital(opening,child.Owner,node,child.Occupation!.Value,child.Commodity).WholeTurnOutput==0UL)
                {
                    view._physical.ApplyVerifiedLocalActivity(child.Owner,child.Id,node,PhysicalWorkerActivity.Other);
                    opening=view.Current;
                    child=opening.Workers.Workers.Single(w=>w.Id==child.Id);
                }
                view._previous=closing.WithNextOccupations(opening,assignments,reviewedArrivals);
            }
            SuefLocalOccupationOrder? choice=null;
            bool completedRanking=false;
            // Reuse the existing marginal market reader, not an extra
            // economic close. Fixed work ceiling; no recursive review.
            if(fullReviews<4 && opening.EdgeTravels.Pending.Count==0 &&
                opening.Constructions.Projects.All(p=>p.IsActivated) &&
                opening.ProductiveInfrastructure.Projects.All(p=>p.IsActivated) &&
                opening.Workers.Workers.All(w=>w.TacticalTileId.HasValue && w.Occupation.HasValue &&
                    w.Activity is PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other))
            {
                fullReviews++;
                try
                {
                    var paths=view.CaptureMultiOwnerTerritorialPaths(16,1024L,10_000_000L,distinguishBudget:true);
                    int producers=opening.Workers.Workers.Count(w=>w.Activity==PhysicalWorkerActivity.Producing);
                    if(2L*producers+20L*(1L+2L*(producers+1L))<=1024 &&
                        2L*(producers+20L*(producers+1L))*paths.Nodes.Count<=100_000L)
                    {
                        var ranking=SuefMultiOwnerTerritorialBaseline.RankOccupations(view,paths,
                            child.Owner,node,child.Id,1024,100_000L,System.Numerics.BigInteger.Zero);
                        completedRanking=true;
                        // Prefer working even if the best safe activity
                        // does not strictly outperform idle. Never choose
                        // an alternative introducing own zero nutrition.
                        var best=ranking.Alternatives.Where(r=>r.Viable && !r.IntroducesOwnZeroH && r.GainScaled.HasValue)
                            .OrderByDescending(r=>r.GainScaled).ThenBy(r=>r.Item.Value).FirstOrDefault();
                        if(best is not null)
                            choice=new(child.Owner,child.Id,node,SuefLocalGrowthSurplus.Role(best.Item),best.Item);
                    }
                }
                catch(SuefTerritorialBudgetExceededException) { }
            }
            if(!completedRanking)
            {
                // When the exact stationary reader is unavailable (travel,
                // construction or budget), keep a viable local occupation
                // inherited from the parent if possible; otherwise choose
                // the first viable crop, then another primary activity.
                // This is technical admission, not a claimed optimal price.
                var items=view._settlement.Demand.Commodities
                    .OrderBy(i=>i==child.Commodity?0:i.Value is >=3U and <=8U?1:2)
                    .ThenBy(i=>i.Value);
                foreach(var item in items)
                {
                    var role=SuefLocalGrowthSurplus.Role(item);
                    if(primary.QuoteWithCapital(opening,child.Owner,node,role,item).WholeTurnOutput==0UL)continue;
                    choice=new(child.Owner,child.Id,node,role,item);
                    break;
                }
            }
            // A valid incumbent may be the best destination occupation.
            // Do not issue a redundant transition or invent production.
            if(choice is null || child.Activity==PhysicalWorkerActivity.Producing &&
                child.Commodity==choice.Commodity && child.Occupation==choice.Occupation)continue;
            view._physical.ApplyVerifiedLocalOccupation(choice.Owner,choice.Worker,choice.Node,choice.Occupation,choice.Commodity);
            if(!arrived)assignments.Add(choice);
            view._previous=closing.WithNextOccupations(view.Current,assignments,reviewedArrivals);
        }
        return view._previous!;
    }

    // Diagnostic forks share immutable accepted publications and fixed
    // policies but own their physical scout branch, publication list and
    // subsequent provider. Never expose a writable fork to a player host.
    private SuefConsecutiveEconomicSession(SuefConsecutiveEconomicSession source)
    {
        _opening=source._opening.Fork();
        _physical=source._physical.Fork();
        _previous=source._previous;
        _time=source._time;
        _openingProvider=source._openingProvider;
        _provider=source._provider;
        _settlement=source._settlement;
        _policy=source._policy;
        _accepted.AddRange(source._accepted);
        _nativeProvincePresence=source._nativeProvincePresence;
        _nativeLearnedNames=source._nativeLearnedNames;
        _nativeNamingCloses=source._nativeNamingCloses;
        TileProductivity=source.TileProductivity;
        _tileSpecialization=source._tileSpecialization;
        _openingSpecializationDigest=source._openingSpecializationDigest;
        _specializationDigests.AddRange(source._specializationDigests);
        foreach(var entry in source._occupationSweeps)_occupationSweeps.Add(entry.Key,entry.Value);
        foreach(var entry in source._tileSweeps)_tileSweeps.Add(entry.Key,entry.Value);
        foreach(var entry in source._tileScopes)_tileScopes.Add(entry.Key,entry.Value);
        foreach(var entry in source._migrationSchedules)_migrationSchedules.Add(entry.Key,entry.Value);
        foreach(var entry in source._tileInvestmentSchedules)_tileInvestmentSchedules.Add(entry.Key,entry.Value);
        foreach(var entry in source._tileGrowthSchedules)_tileGrowthSchedules.Add(entry.Key,entry.Value);
        foreach(var entry in source._tileDiscoverySchedules)_tileDiscoverySchedules.Add(entry.Key,entry.Value);
        _previousDiscoveryOwner=source._previousDiscoveryOwner;
        _pendingDiscoveryInputChanges.UnionWith(source._pendingDiscoveryInputChanges);
        _previousTileOwner=source._previousTileOwner;
        _previousCollectiveFirst=source._previousCollectiveFirst;
        _previousInvestmentFirst=source._previousInvestmentFirst;
        _pendingInvestmentReviews.UnionWith(source._pendingInvestmentReviews);
        _knownInvestmentOwners.UnionWith(source._knownInvestmentOwners);
        foreach(var entry in source._collectiveProvinceScopes)_collectiveProvinceScopes.Add(entry.Key,entry.Value);
    }

    // Isolated laboratory branch; never publishes into the source session.
    internal SuefConsecutiveEconomicSession ForkForDiagnostics()=>new(this);

    // Exact bounded laboratory reference, not the normal AI planner.
    // Both branches use the same accepted opening, ordinary native closes
    // and no new discretionary orders other than the single tested move.
    internal SuefColonizationComparison CompareAdjacentColonization(SuefFounderStep step,int turns)
    {
        if(turns is <1 or >8)
            throw new ArgumentOutOfRangeException(nameof(turns),"Diagnostic horizon is one to eight closes.");
        var opening=Current;
        if(_previous is null || !ReferenceEquals(_previous.State,opening) ||
            _previous.Maintenance is null || !_provider.SettleExperimentalMaintenance ||
            _provider.AutomaticMigration is not null || opening.EdgeTravels.Pending.Count!=0)
            throw new InvalidOperationException("Require accepted maintenance evidence, no carried journeys or independent automatic migration.");
        var worker=opening.Workers.Workers.SingleOrDefault(w=>w.Id==step.Worker);
        if(worker is null || worker.Owner!=step.Owner || worker.TacticalTileId!=step.Origin ||
            worker.Activity!=PhysicalWorkerActivity.Producing ||
            !opening.Workers.Workers.Any(w=>w.Id!=step.Worker && w.Owner==step.Owner &&
                w.TacticalTileId==step.Origin && w.Activity!=PhysicalWorkerActivity.Traveling) ||
            opening.Workers.Workers.Any(w=>w.TacticalTileId==step.Target))
            throw new ArgumentException("Colonization reference requires own producer, retained source nucleus and unoccupied target.");
        // Native crossing validates actual position, known adjacency and
        // terrain before either counterfactual is evaluated.
        var crossing=_physical.QuoteTimedStep(step,includeLegacyEffort:!_time.PhysicalGroundEffort);
        ulong duration=_time.DurationMicro(crossing,_provider);
        var before=_previous.Hash;
        var stay=new SuefConsecutiveEconomicSession(this);
        var move=new SuefConsecutiveEconomicSession(this);
        var baseline=SuefColonizationComparison.Run(stay,step,turns,false);
        var expanded=SuefColonizationComparison.Run(move,step,turns,true);
        if(!ReferenceEquals(Current,opening) || _previous.Hash!=before)
            throw new InvalidOperationException("Detached comparison changed the source opening.");
        return new(step,before,duration,baseline,expanded);
    }

    // First live provincial expansion increment. The host supplies exactly one
    // already-known adjacent candidate; this path performs no global search.
    // Province scope is the worker's current strategic presentation region.
    // The detached native comparison retains the existing multi-owner market,
    // logistics, maintenance, nutrition and territorial-production laws.
    internal SuefProvincialEconomicExpansionReceipt AdvanceWithProvincialEconomicExpansion(
        SuefProvincialEconomicExpansionPolicy policy,SuefFounderStep candidate)
    {
        RequireProvincialExpansionCandidate(policy,candidate);
        var opening=Current;
        var accepted=_previous;
        var comparison=CompareAdjacentColonization(candidate,policy.HorizonTurns);
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Provincial expansion review changed the accepted opening.");
        var status=SuefProvincialEconomicExpansion.NativeStatus(comparison,policy.MarginScaled);
        if(status!=SuefProvincialEconomicExpansionStatus.Submitted)
        {
            var publication=Advance(Array.Empty<SuefFounderStep>());
            return new(publication,status,comparison,null);
        }
        var expanded=Advance(new[]{candidate});
        if(expanded.Hash!=comparison.Expand.Turns[0].Hash)
            throw new InvalidOperationException("Provincial expansion publication diverged from matched native evidence.");
        return new(expanded,status,comparison,candidate);
    }

    // Bounded native travel feasibility screen. No detached market closes.
    // A travel duration beyond the horizon cannot satisfy PE1's arrival gate.
    internal SuefProvincialEconomicExpansionReceipt AdvanceWithScreenedProvincialEconomicExpansion(
        SuefProvincialEconomicExpansionPolicy policy,SuefFounderStep candidate)
    {
        RequireProvincialExpansionCandidate(policy,candidate);
        var duration=_time.DurationMicro(_physical.QuoteTimedStep(candidate,includeLegacyEffort:!_time.PhysicalGroundEffort),_provider);
        if(!SuefProvincialEconomicExpansion.CanArriveWithin(duration,policy.HorizonTurns))
            return new(Advance(Array.Empty<SuefFounderStep>()),
                SuefProvincialEconomicExpansionStatus.TravelBeyondHorizon,null,null);
        return AdvanceWithProvincialEconomicExpansion(policy,candidate);
    }

    // Bounded ranking heuristic: charge foregone production contribution
    // during travel, then value remaining time at the post-arrival margin.
    // This is NOT a cash forecast or a conservative mathematical bound.
    // Never authorize a movement on this estimate alone.
    // Discover only owner-known adjacent land crossings, retaining one
    // stationary own resident at each source. Bound candidate quotes before
    // any economic forecast; ordering is deterministic, not a profit claim.
    internal SuefProvincialExpansionDiscovery DiscoverProvincialExpansion(
        SuefProvincialEconomicExpansionPolicy policy,int maxCandidates)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if(maxCandidates<0 || policy.HorizonTurns is <1 or >4 || policy.MarginScaled.Sign<0)
            throw new ArgumentException("Require bounded candidate discovery and valid policy.");
        var opening=Current;
        var accepted=_previous;
        if(accepted is null || !ReferenceEquals(accepted.State,opening) ||
            _provider.TerritorialProduction is null || accepted.Maintenance is null ||
            !_provider.SettleExperimentalMaintenance || _provider.AutomaticMigration is not null ||
            opening.EdgeTravels.Pending.Count!=0)
            throw new InvalidOperationException("Require accepted stationary territorial opening.");
        if(!opening.Civilizations.Civilizations.Contains(policy.Owner) ||
            !_provider.Geography.Boards.TryGetValue(policy.Province,out var board))
            throw new ArgumentException("Unknown provincial expansion scope.");
        var province=board.ToHashSet();
        var occupied=opening.Workers.Workers.Where(w=>w.TacticalTileId.HasValue)
            .Select(w=>w.TacticalTileId!.Value).ToHashSet();
        var own=opening.Workers.Workers.Where(w=>w.Owner==policy.Owner &&
            w.TacticalTileId.HasValue && w.Activity!=PhysicalWorkerActivity.Traveling)
            .ToLookup(w=>w.TacticalTileId!.Value);
        var crossings=KnownGroundCrossings(policy.Owner)
            .SelectMany(c=>new[]{(Origin:c.A,Target:c.B),(Origin:c.B,Target:c.A)})
            .Where(c=>province.Contains(c.Target.FineStrategicCellId) && !occupied.Contains(c.Target))
            .Distinct().ToLookup(c=>c.Origin,c=>c.Target);
        var rows=new List<SuefProvincialExpansionCandidate>();
        int examined=0;
        foreach(var worker in opening.Workers.Workers.Where(w=>w.Owner==policy.Owner &&
            w.CellId==policy.Province && w.Activity==PhysicalWorkerActivity.Producing &&
            w.TacticalTileId.HasValue).OrderBy(w=>w.Id.Value))
        {
            var origin=worker.TacticalTileId!.Value;
            if(own[origin].Count()<2)continue;
            foreach(var target in crossings[origin].OrderBy(t=>t.FineStrategicCellId.Value))
            {
                if(examined==maxCandidates)
                    return new(opening.Revision,rows.AsReadOnly(),examined,true);
                var candidate=new SuefFounderStep(policy.Owner,worker.Id,origin,target);
                var duration=_time.DurationMicro(_physical.QuoteTimedStep(candidate,includeLegacyEffort:!_time.PhysicalGroundEffort),_provider);
                examined++;
                if(SuefProvincialEconomicExpansion.CanArriveWithin(duration,policy.HorizonTurns))
                    rows.Add(new(candidate,duration));
            }
        }
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Expansion discovery changed opening.");
        return new(opening.Revision,rows.AsReadOnly(),examined,false);
    }

    // Separate civilization-wide discovery, not a relaxation of the
    // provincial economic admission. No market or detached close here.
    internal SuefStrategicExpansionDiscovery DiscoverStrategicExpansion(SuefStrategicExpansionPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if(policy.MaxHops is <1 or >16 || policy.MaxEdgeChecks<0 || policy.MaxCandidates<0)
            throw new ArgumentException("Require bounded strategic land discovery.");
        var opening=Current;
        var accepted=_previous;
        if(accepted is null || !ReferenceEquals(accepted.State,opening) ||
            accepted.Maintenance is null || _provider.TerritorialProduction is null ||
            !_provider.SettleExperimentalMaintenance || _provider.AutomaticMigration is not null ||
            opening.EdgeTravels.Pending.Count!=0)
            throw new InvalidOperationException("Require accepted stationary territorial opening.");
        if(!opening.Civilizations.Civilizations.Contains(policy.Owner))
            throw new ArgumentException("Unknown strategic expansion owner.");
        var people=opening.Workers.Workers.Where(w=>w.TacticalTileId.HasValue).ToArray();
        var occupied=people.Select(w=>w.TacticalTileId!.Value).ToHashSet();
        var occupiedRegions=people.Select(w=>w.CellId).ToHashSet();
        var foreignRegions=people.Where(w=>w.Owner!=policy.Owner).Select(w=>w.CellId).ToHashSet();
        var own=people.Where(w=>w.Owner==policy.Owner && w.Activity!=PhysicalWorkerActivity.Traveling)
            .GroupBy(w=>w.TacticalTileId!.Value).ToArray();
        // One donor per retained productive nucleus. Rotation among donors
        // can be layered later; deterministic ordering is explicit here.
        var donors=own.Where(g=>g.Count()>=2)
            .Select(g=>g.Where(w=>w.Activity==PhysicalWorkerActivity.Producing && w.Occupation.HasValue)
                .OrderBy(w=>w.Id.Value).FirstOrDefault())
            .OfType<PhysicalWorkerRuntimeRecord>().OrderBy(w=>w.Id.Value).ToArray();
        var candidates=new List<SuefStrategicExpansionCandidate>();
        int checkedEdges=0;
        if(policy.MaxCandidates==0 || policy.MaxEdgeChecks==0)
            return new(opening.Revision,candidates.AsReadOnly(),0,donors.Length!=0);
        var crossings=KnownGroundCrossings(policy.Owner)
            .SelectMany(c=>new[]{(Origin:c.A,Target:c.B),(Origin:c.B,Target:c.A)})
            .Distinct().OrderBy(c=>c.Target.FineStrategicCellId.Value).ToLookup(c=>c.Origin,c=>c.Target);
        foreach(var donor in donors)
        {
            var origin=donor.TacticalTileId!.Value;
            var frontier=new Queue<(PhysicalTacticalTileId[] Route,StrategicCellId Region,ulong FirstDuration)>();
            var visited=new HashSet<(PhysicalTacticalTileId,StrategicCellId)>{(origin,donor.CellId)};
            frontier.Enqueue((new[]{origin},donor.CellId,0UL));
            while(frontier.Count!=0)
            {
                var current=frontier.Dequeue();
                if(current.Route.Length-1>=policy.MaxHops)continue;
                foreach(var next in crossings[current.Route[^1]])
                {
                    if(checkedEdges>=policy.MaxEdgeChecks || candidates.Count>=policy.MaxCandidates)
                        return new(opening.Revision,candidates.AsReadOnly(),checkedEdges,true);
                    checkedEdges++;
                    // Conservative occupation rule: no occupied transit
                    // tile and no foreign resident province. Not ownership.
                    if(occupied.Contains(next) || current.Route.Contains(next))continue;
                    var region=_physical.RegionAfterKnownStep(current.Region,next.FineStrategicCellId);
                    if(foreignRegions.Contains(region) || !visited.Add((next,region)))continue;
                    var route=current.Route.Append(next).ToArray();
                    ulong firstDuration=current.FirstDuration;
                    var first=new SuefFounderStep(policy.Owner,donor.Id,origin,route[1]);
                    if(route.Length==2)
                    {
                        // Only the first step is an executable native quote.
                        // Later owner-known edges are advisory and revalidated
                        // when the worker reaches them.
                        firstDuration=_time.DurationMicro(_physical.QuoteTimedStep(first,includeLegacyEffort:!_time.PhysicalGroundEffort),_provider);
                    }
                    if(!occupiedRegions.Contains(region))
                        candidates.Add(new(first,donor.CellId,region,Array.AsReadOnly(route),firstDuration));
                    if(route.Length-1<policy.MaxHops)frontier.Enqueue((route,region,firstDuration));
                }
            }
        }
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Strategic discovery changed opening.");
        return new(opening.Revision,candidates.AsReadOnly(),checkedEdges,false);
    }

    // Cheap advisory shortlist. Quote only the moving producer's current
    // commodity at the two endpoints, with native territorial pressure
    // and opening nutrition. A realized own source price is a proxy, not
    // a destination price or an authorization to settle. No market solve.
    internal SuefStrategicExpansionShortlist RankStrategicExpansion(
        SuefStrategicExpansionPolicy policy,int horizonTurns,int maxQuotes)
    {
        if(horizonTurns is <1 or >8 || maxQuotes<0)
            throw new ArgumentException("Require bounded strategic shortlist horizon and quotes.");
        var discovery=DiscoverStrategicExpansion(policy);
        var opening=Current;
        var accepted=_previous!;
        var primary=_provider.PrimaryProduction??throw new InvalidOperationException("Require primary production.");
        var projection=_provider.TerritorialProduction!;
        var people=opening.Workers.Workers.Where(w=>w.Activity==PhysicalWorkerActivity.Producing &&
            w.TacticalTileId.HasValue && w.Occupation.HasValue).ToArray();
        var residents=people.ToLookup(w=>w.TacticalTileId!.Value);
        var workers=people.ToDictionary(w=>w.Id);
        var sales=accepted.Witness.Lines.Where(l=>l.Seller==policy.Owner)
            .GroupBy(l=>(l.SourceTile,l.Commodity)).ToDictionary(g=>g.Key,g=>(
                Goods:g.Aggregate(System.Numerics.BigInteger.Zero,(sum,l)=>sum+l.GoodsMicro),
                Receipts:g.Aggregate(System.Numerics.BigInteger.Zero,(sum,l)=>sum+l.SellerNetScaled+l.SellerTaxScaled)));
        int quotes=0,missing=0;
        bool limited=discovery.Truncated;
        var rows=new List<SuefStrategicExpansionScreenRow>();
        foreach(var candidate in discovery.Candidates)
        {
            if(candidate.Hops>horizonTurns || candidate.FirstCrossingDurationMicro>(ulong)horizonTurns*1_000_000UL)
                continue;
            var worker=workers[candidate.FirstStep.Worker];
            // Scouted terrain is not geological knowledge. Do not quote
            // a mineral destination before the existing evidence gate.
            if(FoundationMineralCommodityCatalog.TryGetMineral(worker.Commodity,out _) &&
                !SuefMigrationAssessment.HasLocalMineralEvidence(opening,policy.Owner,candidate.Destination) ||
                !sales.TryGetValue((candidate.FirstStep.Origin,worker.Commodity),out var income) ||
                income.Goods.Sign<=0 || income.Receipts.Sign<=0)
            { missing++;continue; }
            if(maxQuotes-quotes<2){limited=true;break;}
            var uses=residents[candidate.FirstStep.Origin].Concat(residents[candidate.Destination])
                .Select(w=>new FoundationTerritorialProductiveUse(w.Id,w.Owner,w.TacticalTileId!.Value,
                    w.Occupation!.Value,w.Commodity,1_000_000UL)).ToArray();
            var before=FoundationTerritorialProductionLoads.FromUses(projection.Policy,uses);
            var after=FoundationTerritorialProductionLoads.FromUses(projection.Policy,
                uses.Select(u=>u.Worker==worker.Id?u with {Node=candidate.Destination}:u).ToArray());
            ulong Output(PhysicalTacticalTileId node,FoundationTerritorialProductionLoads loads)=>
                FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(opening,worker,
                    primary.QuoteTerritorial(opening,worker.Owner,node,worker.Occupation!.Value,
                        worker.Commodity,projection,loads).WholeTurnOutput,1_000_000UL);
            ulong source=Output(candidate.FirstStep.Origin,before),destination=Output(candidate.Destination,after);
            quotes+=2;
            // Only first crossing duration is authoritative here. Later
            // hops are a one-turn-per-hop scheduling penalty, not a quoted
            // travel duration. Native review accounts for real transit.
            ulong horizon=(ulong)horizonTurns*1_000_000UL;
            ulong delay=Math.Min(horizon,checked(candidate.FirstCrossingDurationMicro+
                (ulong)(candidate.Hops-1)*1_000_000UL));
            var quantity=(System.Numerics.BigInteger)destination*(horizon-delay)-
                (System.Numerics.BigInteger)source*horizon;
            var score=quantity*income.Receipts/(income.Goods*1_000_000UL);
            rows.Add(new(candidate,source,destination,income.Goods,income.Receipts,score));
        }
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Strategic shortlist changed accepted opening.");
        return new(discovery,Array.AsReadOnly(rows.OrderByDescending(r=>r.ScoreScaled)
            .ThenBy(r=>r.Candidate.Hops).ThenBy(r=>r.Candidate.FirstStep.Worker.Value)
            .ThenBy(r=>r.Candidate.Destination.FineStrategicCellId.Value).ToArray()),quotes,missing,limited);
    }

    // At most one exact matched review, including a weak advisory score:
    // a source-price proxy must not become a new economic admission law.
    internal SuefStrategicExpansionSelection SelectStrategicExpansion(
        SuefStrategicExpansionPolicy policy,int horizonTurns,int maxQuotes,
        System.Numerics.BigInteger marginScaled,int maxDetachedCloses)
    {
        if(marginScaled.Sign<0 || maxDetachedCloses<0)
            throw new ArgumentException("Require nonnegative margin and detached close budget.");
        var shortlist=RankStrategicExpansion(policy,horizonTurns,maxQuotes);
        return new(shortlist,shortlist.Preferred is { } candidate?
            ReviewStrategicExpansion(policy,candidate,horizonTurns,marginScaled,maxDetachedCloses):null);
    }


    // Integrate the cheap shortlist with the existing native investment
    // reference. Never replace its chosen route with an easier funded site,
    // or exhaust the budget by first running a separate bare comparison.
    internal SuefStrategicExpansionInvestmentSelection SelectStrategicExpansionWithInvestments(
        SuefStrategicExpansionPolicy policy,int horizonTurns,int maxQuotes,
        System.Numerics.BigInteger marginScaled,int maxDetachedCloses,
        SuefStrategicExpansionInvestmentPolicy investment,ulong logisticsMoneyMicro,
        ulong productiveMoneyMicro)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(investment);
        if(investment.Owner!=policy.Owner || horizonTurns is <1 or >8 || maxQuotes<0 ||
            marginScaled.Sign<0 || maxDetachedCloses<0 ||
            logisticsMoneyMicro==0UL || productiveMoneyMicro==0UL)
            throw new ArgumentException("Require matching strategic owner, positive trial sizes and bounded review.");
        var opening=Current;
        var accepted=_previous;
        var shortlist=RankStrategicExpansion(policy,horizonTurns,maxQuotes);
        if(shortlist.Preferred is not { } candidate)
            return new(shortlist,null,null);
        var funded=ReviewStrategicExpansionWithInvestments(policy,candidate,investment,
            logisticsMoneyMicro,productiveMoneyMicro,horizonTurns,marginScaled,maxDetachedCloses);
        // Every non-reviewed funded outcome precedes detached simulation.
        // Preserve the refusal evidence and fall back only on this route.
        var bare=funded.Status==SuefStrategicExpansionInvestmentStatus.Reviewed?null:
            ReviewStrategicExpansion(policy,candidate,horizonTurns,marginScaled,maxDetachedCloses);
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Strategic selection changed accepted opening.");
        return new(shortlist,funded,bare);
    }

    internal void RequireStrategicExpansionTurnRequest(SuefStrategicExpansionTurnRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Policy);
        ArgumentNullException.ThrowIfNull(request.Investment);
        if(_provider.TerritorialProduction is null || !_provider.SettleExperimentalMaintenance ||
            _provider.AutomaticIdleAllocation || _provider.AutomaticMigration is not null)
            throw new InvalidOperationException("Strategic automation requires explicit territorial production.");
        if(!Current.Civilizations.Civilizations.Contains(request.Policy.Owner) ||
            request.Investment.Owner!=request.Policy.Owner ||
            request.Policy.MaxHops is <1 or >16 || request.Policy.MaxEdgeChecks<0 ||
            request.Policy.MaxCandidates<0 || request.HorizonTurns is <1 or >8 ||
            request.MaxQuotes<0 || request.MarginScaled.Sign<0 || request.MaxDetachedCloses<0 ||
            request.LogisticsMoneyMicro==0UL || request.ProductiveMoneyMicro==0UL)
            throw new ArgumentException("Require known strategic owner and bounded trial inputs.");
    }

    // Exactly one publication per host turn. Explicit orders (including
    // verified purchases) take precedence over strategic review and labor.
    // Existing commitment takes precedence over any new strategic review.
    private SuefStrategicExpansionTurn AdvanceWithStrategicExpansionTurn(
        SuefStrategicExpansionTurnRequest request,SuefStrategicExpansionCommitment? commitment,
        SuefFounderStep[] steps,SuefEdgeFundingOrder[] ground,FoundationConstructionWorkerAssignment[] work,
        SuefPaidServiceOrder[] services,SuefLocalActivityOrder[] local,SuefProductiveFundingOrder[] productive,
        FoundationProductiveWorkerAssignment[] productiveWork,SuefLocalOccupationOrder[] occupations,
        bool reassessActive,SuefGrowthPurchaseOrder[] growth)
    {
        bool explicitOrders=HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive);
        SuefStrategicContinuationPlan? plan=null;
        if(commitment is not null)
        {
            if(commitment.Candidate.FirstStep.Owner!=request.Policy.Owner || _previous is null)
                throw new InvalidOperationException("Strategic commitment scope differs from AI request.");
            commitment=commitment with {Candidate=commitment.Candidate with {
                Route=Array.AsReadOnly(commitment.Candidate.Route.ToArray())}};
            plan=PrepareStrategicExpansionContinuation(commitment,_previous,explicitOrders || !request.Enabled);
            if(plan.Status==SuefStrategicContinuationStatus.Complete)commitment=null;
        }
        if(explicitOrders)
            return new(SuefStrategicExpansionTurnStatus.ExplicitOrders,
                Advance(steps,ground,work,services,local,productive,productiveWork,occupations,reassessActive,growth),
                null,commitment);
        if(!request.Enabled)
            return new(SuefStrategicExpansionTurnStatus.Disabled,Advance(steps),null,commitment);
        if(plan is not null)
        {
            if(plan.Status==SuefStrategicContinuationStatus.Ready)
                return new(SuefStrategicExpansionTurnStatus.CommitmentAdvanced,
                    Advance(plan.Commands,construction:plan.Ground,productiveConstruction:plan.Productive),null,commitment);
            return new(plan.Status==SuefStrategicContinuationStatus.Complete?
                SuefStrategicExpansionTurnStatus.CommitmentComplete:SuefStrategicExpansionTurnStatus.CommitmentDeferred,
                Advance(steps),null,commitment);
        }
        if(_previous is null || _previous.Maintenance is null || Current.EdgeTravels.Pending.Count!=0 ||
            Current.Constructions.Projects.Any(p=>!p.IsActivated) ||
            Current.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated))
            return new(SuefStrategicExpansionTurnStatus.UnsupportedOpening,Advance(steps),null,null);
        var execution=AdvanceWithStrategicExpansion(request.Policy,request.HorizonTurns,request.MaxQuotes,
            request.MarginScaled,request.MaxDetachedCloses,request.Investment,
            request.LogisticsMoneyMicro,request.ProductiveMoneyMicro);
        return new(SuefStrategicExpansionTurnStatus.Ranked,execution.Publication,execution.Selection,execution.Commitment);
    }

    // Explicit single-owner opt-in. Recompute selection on the current
    // accepted opening; no caller-supplied review can authorize spending.
    // Publish only the first verified native close of the winning arm.
    internal SuefStrategicExpansionExecution AdvanceWithStrategicExpansion(
        SuefStrategicExpansionPolicy policy,int horizonTurns,int maxQuotes,
        System.Numerics.BigInteger marginScaled,int maxDetachedCloses,
        SuefStrategicExpansionInvestmentPolicy investment,ulong logisticsMoneyMicro,
        ulong productiveMoneyMicro)
    {
        var selection=SelectStrategicExpansionWithInvestments(policy,horizonTurns,maxQuotes,
            marginScaled,maxDetachedCloses,investment,logisticsMoneyMicro,productiveMoneyMicro);
        var strategy=selection.Strategy;
        var route=selection.Selected;
        if(route is null || strategy is null)
        {
            var baseline=selection.Investment?.Comparison?.Bare.Stay ??
                selection.Investment?.RouteComparison?.Bare.Stay ?? selection.Bare?.Stay;
            var stay=PublishStrategicFirstClose(Array.Empty<SuefFounderStep>(),baseline?.Turns[0].Hash);
            return new(selection,stay,null);
        }
        bool ground=strategy is SuefProvincialExpansionStrategy.Logistics or SuefProvincialExpansionStrategy.Combined;
        bool productive=strategy is SuefProvincialExpansionStrategy.Productive or SuefProvincialExpansionStrategy.Combined;
        SuefEdgeFundingOrder? groundFunding=null;
        SuefProductiveFundingOrder? productiveFunding=null;
        PhysicalWorkerId? builder=null;
        int groundHop=0;
        WorldStateHash expected;
        if(selection.Investment?.Comparison is { } adjacent)
        {
            if(ground){groundFunding=adjacent.Logistics.Funding;builder=adjacent.Logistics.Builder;groundHop=1;}
            if(productive)productiveFunding=adjacent.Productive.Funding;
            expected=strategy switch
            {
                SuefProvincialExpansionStrategy.Bare=>adjacent.Bare.Expand.Turns[0].Hash,
                SuefProvincialExpansionStrategy.Logistics=>adjacent.Logistics.Invested[0].Close.Hash,
                SuefProvincialExpansionStrategy.Productive=>adjacent.Productive.Invested[0].Close.Hash,
                SuefProvincialExpansionStrategy.Combined=>adjacent.Combined[0].Close.Hash,
                _=>throw new InvalidOperationException("Unknown strategic strategy.")
            };
        }
        else if(selection.Investment?.RouteComparison is { } multi)
        {
            if(ground){groundFunding=multi.GroundFunding;builder=multi.Builder;groundHop=multi.GroundHop;}
            if(productive)productiveFunding=multi.ProductiveFunding;
            expected=strategy switch
            {
                SuefProvincialExpansionStrategy.Bare=>multi.Bare.Expand!.Turns[0].Hash,
                SuefProvincialExpansionStrategy.Logistics=>multi.Logistics[0].Close.Hash,
                SuefProvincialExpansionStrategy.Productive=>multi.Productive[0].Close.Hash,
                SuefProvincialExpansionStrategy.Combined=>multi.Combined[0].Close.Hash,
                _=>throw new InvalidOperationException("Unknown strategic route strategy.")
            };
        }
        else if(strategy==SuefProvincialExpansionStrategy.Bare && selection.Bare?.Expand is { } bare)
            expected=bare.Turns[0].Hash;
        else throw new InvalidOperationException("Strategic selection lacks native evidence.");
        if(ground!=(groundFunding is not null) || productive!=(productiveFunding is not null))
            throw new InvalidOperationException("Strategic funding evidence does not match selected strategy.");
        ulong? groundId=ground?(Current.Constructions.Projects.Count==0?1UL:
            checked(Current.Constructions.Projects.Max(p=>p.Id)+1UL)):null;
        ulong? productiveId=productive?(Current.ProductiveInfrastructure.Projects.Count==0?1UL:
            checked(Current.ProductiveInfrastructure.Projects[^1].Id+1UL)):null;
        var publication=PublishStrategicFirstClose(new[]{route.FirstStep},expected,
            groundFunding is not null?new[]{groundFunding}:Array.Empty<SuefEdgeFundingOrder>(),
            ground && groundHop==1?new[]{new FoundationConstructionWorkerAssignment(builder!.Value,groundId!.Value)}:
                Array.Empty<FoundationConstructionWorkerAssignment>(),
            productiveFunding is not null?new[]{productiveFunding}:Array.Empty<SuefProductiveFundingOrder>(),
            productive && route.Hops==1 && route.FirstCrossingDurationMicro<1_000_000UL?
                new[]{new FoundationProductiveWorkerAssignment(route.FirstStep.Worker,productiveId!.Value)}:
                Array.Empty<FoundationProductiveWorkerAssignment>());
        var worker=publication.State.Workers.Workers.Single(w=>w.Id==route.FirstStep.Worker);
        bool complete=worker.TacticalTileId==route.Destination &&
            !publication.State.EdgeTravels.Pending.Any(p=>p.Worker==worker.Id) &&
            (!ground || publication.State.Constructions.Projects.Single(p=>p.Id==groundId).IsActivated) &&
            (!productive || publication.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==productiveId).IsActivated);
        return new(selection,publication,complete?null:
            new(route,publication.Hash,strategy.Value,groundHop,builder,groundId,productiveId));
    }

    // Resolve a compact identity against actual accepted first-close
    // movement and funding evidence. No detached economic review, new
    // funding, or caller-provided travel progress in continuation.
    internal SuefStrategicContinuationPlan PrepareStrategicExpansionContinuation(
        SuefStrategicExpansionCommitment commitment,SuefFirstEconomicPublication expectedOpening,
        bool manualCommitmentsPending=false)
    {
        ArgumentNullException.ThrowIfNull(commitment);
        RequireExpansionContinuationOpening(expectedOpening);
        var route=commitment.Candidate;
        ArgumentNullException.ThrowIfNull(route);
        var first=route.FirstStep;
        int index=_accepted.FindIndex(p=>p.Hash==commitment.FirstCloseHash);
        bool ground=commitment.Strategy is SuefProvincialExpansionStrategy.Logistics or SuefProvincialExpansionStrategy.Combined;
        bool productive=commitment.Strategy is SuefProvincialExpansionStrategy.Productive or SuefProvincialExpansionStrategy.Combined;
        if(index<0 || !Enum.IsDefined(commitment.Strategy) || commitment.Strategy==SuefProvincialExpansionStrategy.Stay ||
            route.Hops is <1 or >16 || route.Route.Distinct().Count()!=route.Route.Count ||
            route.Route[0]!=first.Origin || route.Route[1]!=first.Target ||
            ground!=commitment.GroundProjectId.HasValue || ground!=commitment.Builder.HasValue ||
            productive!=commitment.ProductiveProjectId.HasValue ||
            (ground?commitment.GroundHop<1 || commitment.GroundHop>route.Hops:commitment.GroundHop!=0))
            throw new InvalidOperationException("Invalid strategic commitment identity.");
        var accepted=_accepted[index];
        var source=index==0?_opening.Current:_accepted[index-1].State;
        var donor=source.Workers.Workers.SingleOrDefault(w=>w.Id==first.Worker);
        if(donor is null || donor.Owner!=first.Owner || donor.CellId!=route.SourceProvince ||
            donor.TacticalTileId!=first.Origin || donor.Activity!=PhysicalWorkerActivity.Producing ||
            !source.Workers.Workers.Any(w=>w.Id!=first.Worker && w.Owner==first.Owner &&
                w.TacticalTileId==first.Origin && w.Activity!=PhysicalWorkerActivity.Traveling) ||
            !accepted.Witness.Commands.SequenceEqual(new[]{first}) ||
            accepted.Witness.Funding.Count!=(ground?1:0) ||
            accepted.Witness.ProductiveFunding.Count!=(productive?1:0))
            throw new InvalidOperationException("Strategic commitment does not match accepted first close.");
        var carried=accepted.State.EdgeTravels.Pending.SingleOrDefault(p=>p.Worker==first.Worker);
        var arrived=accepted.Witness.MotionEvents.SingleOrDefault(e=>e.Step==first &&
            e.Kind==SuefCalendarMotionKind.Arrive);
        ulong firstDuration=carried is not null?carried.OriginalDurationMicro:(ulong)(arrived?.AtMicro??0U);
        if(firstDuration==0UL || firstDuration!=route.FirstCrossingDurationMicro)
            throw new InvalidOperationException("Strategic first crossing duration differs from accepted evidence.");
        var geography=_provider.Geography;
        var topology=geography.Surface.Source.World.PhysicalTopology;
        var known=source.SuefExploration!.KnownByOwner(first.Owner).ToHashSet();
        var occupied=source.Workers.Workers.Where(w=>w.TacticalTileId.HasValue)
            .Select(w=>w.TacticalTileId!.Value).ToHashSet();
        var foreign=source.Workers.Workers.Where(w=>w.Owner!=first.Owner).Select(w=>w.CellId).ToHashSet();
        var region=route.SourceProvince;
        var edges=new List<PhysicalTacticalEdgeId>();
        for(int hop=1;hop<=route.Hops;hop++)
        {
            var a=route.Route[hop-1];var b=route.Route[hop];
            if(!known.Contains(a) || !known.Contains(b) || occupied.Contains(b) ||
                geography.Surface.SurfaceAt(b.FineStrategicCellId)!=FoundationFineSurfaceKind.Land)
                throw new InvalidOperationException("Strategic route was not an empty known land route.");
            var incident=topology.Cells[checked((int)a.FineStrategicCellId.Value-1)].IncidentEdgeIds
                .Where(e=>topology.Edges[checked((int)e.Value-1)].IncidentCellIds.Contains(b.FineStrategicCellId)).ToArray();
            if(incident.Length!=1)throw new InvalidOperationException("Strategic route has a nonadjacent crossing.");
            var edge=topology.Edges[checked((int)incident[0].Value-1)];
            if(!edge.IncidentVertexIds.SelectMany(v=>topology.Vertices[checked((int)v.Value-1)].IncidentCellIds)
                .All(c=>known.Contains(new PhysicalTacticalTileId(topology.Parameters,c))))
                throw new InvalidOperationException("Strategic route used a previously unknown crossing.");
            edges.Add(new(topology.Parameters,incident[0]));
            region=_physical.RegionAfterKnownStep(region,b.FineStrategicCellId);
            if(foreign.Contains(region))throw new InvalidOperationException("Strategic route entered foreign resident province.");
        }
        if(region!=route.DestinationProvince || source.Workers.Workers.Any(w=>w.CellId==region))
            throw new InvalidOperationException("Strategic commitment destination was not a vacant province.");
        bool groundPending=false,productivePending=false;
        if(commitment.GroundProjectId is { } gid && commitment.Builder is { } builder)
        {
            var funded=accepted.State.Constructions.Projects.SingleOrDefault(p=>p.Id==gid);
            var project=Current.Constructions.Projects.SingleOrDefault(p=>p.Id==gid);
            if(funded is null || project is null || funded.Edge!=edges[commitment.GroundHop-1] ||
                funded.Investor!=first.Owner || funded.SuefRiverBank.HasValue ||
                source.Constructions.Projects.Any(p=>p.Id==gid) ||
                !accepted.Witness.Funding.Any(o=>o.Investor==first.Owner && o.Edge==funded.Edge &&
                    !o.RiverBank.HasValue && o.MoneyMicro==funded.FundedMoneyMicro) ||
                project.Edge!=funded.Edge || project.Investor!=funded.Investor ||
                project.FundedMoneyMicro!=funded.FundedMoneyMicro || project.RequiredWorkMicro!=funded.RequiredWorkMicro ||
                (commitment.GroundHop==1?
                    !source.Workers.Workers.Any(w=>w.Id==builder && w.Id!=first.Worker && w.Owner==first.Owner &&
                        w.TacticalTileId==first.Origin && w.Activity is PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other):
                    builder!=first.Worker))
                throw new InvalidOperationException("Strategic ground commitment changed.");
            groundPending=!project.IsActivated;
        }
        if(commitment.ProductiveProjectId is { } pid)
        {
            var funded=accepted.State.ProductiveInfrastructure.Projects.SingleOrDefault(p=>p.Id==pid);
            var project=Current.ProductiveInfrastructure.Projects.SingleOrDefault(p=>p.Id==pid);
            if(funded is null || project is null || funded.Investor!=first.Owner ||
                funded.Target.Node!=route.Destination || funded.Target.Mineral.HasValue ||
                source.ProductiveInfrastructure.Projects.Any(p=>p.Id==pid) ||
                !accepted.Witness.ProductiveFunding.Any(o=>o.Investor==first.Owner && o.Target==funded.Target &&
                    o.MoneyMicro==funded.FundedMoneyMicro) ||
                project.Target!=funded.Target || project.Investor!=funded.Investor ||
                project.FundedMoneyMicro!=funded.FundedMoneyMicro || project.RequiredWorkMicro!=funded.RequiredWorkMicro)
                throw new InvalidOperationException("Strategic productive commitment changed.");
            productivePending=!project.IsActivated;
        }
        var worker=Current.Workers.Workers.SingleOrDefault(w=>w.Id==first.Worker);
        var journey=Current.EdgeTravels.Pending.SingleOrDefault(p=>p.Worker==first.Worker);
        var deferred=SuefStrategicContinuationPlan.WithoutWork(SuefStrategicContinuationStatus.Deferred);
        // Derive progress from accepted commands, not a mutable caller cursor.
        int submitted=0;
        foreach(var command in _accepted.Skip(index).SelectMany(p=>p.Witness.Commands)
            .Where(c=>c.Worker==first.Worker))
        {
            if(submitted>=route.Hops || command.Owner!=first.Owner ||
                command.Origin!=route.Route[submitted] || command.Target!=route.Route[submitted+1])
                return deferred;
            submitted++;
        }
        if(worker is null || worker.Owner!=first.Owner || worker.Activity==PhysicalWorkerActivity.Military ||
            submitted==0 || worker.TacticalTileId!=route.Route[journey is null?submitted:submitted-1] ||
            journey is not null && (journey.Source!=route.Route[submitted-1] || journey.Destination!=route.Route[submitted]))
            return deferred;
        if(journey is null && submitted==route.Hops && !groundPending && !productivePending)
            return SuefStrategicContinuationPlan.WithoutWork(SuefStrategicContinuationStatus.Complete);
        if(manualCommitmentsPending || _provider.AutomaticIdleAllocation || _provider.AutomaticMigration is not null ||
            Current.EdgeTravels.Pending.Any(p=>p.Worker!=first.Worker) ||
            Current.Constructions.Projects.Any(p=>!p.IsActivated && p.Id!=commitment.GroundProjectId) ||
            Current.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated && p.Id!=commitment.ProductiveProjectId))
            return deferred;
        var commands=new List<SuefFounderStep>();
        var groundWork=new List<FoundationConstructionWorkerAssignment>();
        var productiveWork=new List<FoundationProductiveWorkerAssignment>();
        if(groundPending && commitment.GroundHop==1)
        {
            var retainedBuilder=Current.Workers.Workers.SingleOrDefault(w=>w.Id==commitment.Builder);
            if(retainedBuilder is null || retainedBuilder.Owner!=first.Owner || retainedBuilder.TacticalTileId!=first.Origin ||
                retainedBuilder.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other))
                return deferred;
            groundWork.Add(new(retainedBuilder.Id,commitment.GroundProjectId!.Value));
        }
        bool stop=groundPending && commitment.GroundHop>1 && journey is null && submitted==commitment.GroundHop-1;
        if(groundPending && commitment.GroundHop>1 && submitted>=commitment.GroundHop)return deferred;
        if(stop)groundWork.Add(new(first.Worker,commitment.GroundProjectId!.Value));
        bool localTime=journey is not null?journey.Destination==route.Destination && journey.RemainingMicro<1_000_000UL:
            submitted==route.Hops;
        if(!stop && journey is null && submitted<route.Hops)
        {
            var next=route.Route[submitted+1];
            if(Current.Workers.Workers.Any(w=>w.TacticalTileId==next))return deferred;
            var nextRegion=_physical.RegionAfterKnownStep(worker.CellId,next.FineStrategicCellId);
            if(Current.Workers.Workers.Any(w=>w.Owner!=first.Owner && w.CellId==nextRegion))return deferred;
            var step=new SuefFounderStep(first.Owner,first.Worker,route.Route[submitted],next);
            var duration=_time.DurationMicro(_physical.QuoteTimedStep(step,includeLegacyEffort:!_time.PhysicalGroundEffort),_provider);
            localTime=next==route.Destination && duration<1_000_000UL;
            commands.Add(step);
        }
        if(productivePending && localTime)productiveWork.Add(new(first.Worker,commitment.ProductiveProjectId!.Value));
        return new(SuefStrategicContinuationStatus.Ready,commands.AsReadOnly(),groundWork.AsReadOnly(),productiveWork.AsReadOnly());
    }

    internal SuefStrategicContinuation ContinueStrategicExpansion(
        SuefStrategicExpansionCommitment commitment,SuefFirstEconomicPublication expectedOpening,
        bool manualCommitmentsPending=false)
    {
        var plan=PrepareStrategicExpansionContinuation(commitment,expectedOpening,manualCommitmentsPending);
        return new(plan.Status,plan.Status==SuefStrategicContinuationStatus.Ready?
            Advance(plan.Commands,construction:plan.Ground,productiveConstruction:plan.Productive):null);
    }

    // Compare the proposal's publication hash before adopting anything.
    // Native replay/verification is still the only publication authority.
    private SuefFirstEconomicPublication PublishStrategicFirstClose(SuefFounderStep[] commands,
        WorldStateHash? expected,SuefEdgeFundingOrder[]? funding=null,
        FoundationConstructionWorkerAssignment[]? construction=null,
        SuefProductiveFundingOrder[]? productiveFunding=null,
        FoundationProductiveWorkerAssignment[]? productiveConstruction=null)
    {
        if(!expected.HasValue)return Advance(commands);
        var proposal=SuefTimedEconomicClose.Evaluate(_physical,commands,_time,_provider,
            _settlement,_policy,_previous,funding:funding,construction:construction,
            productiveFunding:productiveFunding,productiveConstruction:productiveConstruction,tileProductivity:TileProductivity,tileSpecialization:_tileSpecialization);
        var reading=SuefFirstEconomicPublication.PublishVerified(proposal);
        if(reading.Hash!=expected.Value)
            throw new InvalidOperationException("Strategic first close diverged from selected native arm.");
        return AdvanceVerified(proposal.Witness);
    }

    private SuefStrategicExpansionCandidate RequireStrategicReviewRoute(
        SuefStrategicExpansionPolicy policy,SuefStrategicExpansionCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(candidate);
        var opening=Current;
        if(_provider.AutomaticIdleAllocation ||
            opening.Constructions.Projects.Any(p=>!p.IsActivated) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated))
            throw new InvalidOperationException("Strategic review requires stationary production without independent allocation or pending work.");
        var discovery=DiscoverStrategicExpansion(policy);
        var route=discovery.Candidates.FirstOrDefault(c=>c.FirstStep==candidate.FirstStep &&
            c.SourceProvince==candidate.SourceProvince && c.DestinationProvince==candidate.DestinationProvince &&
            c.FirstCrossingDurationMicro==candidate.FirstCrossingDurationMicro &&
            c.Route.SequenceEqual(candidate.Route));
        if(route is null)throw new ArgumentException("Require a currently discoverable strategic route.",nameof(candidate));
        return route;
    }


    // Select at most one known available ground site. Actual own sale
    // traversals are a cheap usage proxy; no hypothetical freight price,
    // no summing physical quantities of different commodities.
    private SuefStrategicGroundSite? ChooseStrategicGroundSite(
        SuefStrategicExpansionCandidate route,PhysicalWorkerId retainedBuilder,int? trialGroundHop)
    {
        var owner=route.FirstStep.Owner;
        var topology=_provider.Geography.Surface.Source.World.PhysicalTopology;
        var occupied=Current.Constructions.Projects.Where(p=>!p.SuefRiverBank.HasValue)
            .Select(p=>p.Edge).ToHashSet();
        var sites=new List<SuefStrategicGroundSite>();
        for(int hop=1;hop<=route.Hops;hop++)
        {
            if(trialGroundHop.HasValue && trialGroundHop.Value!=hop)continue;
            var a=route.Route[hop-1];var b=route.Route[hop];
            var id=topology.Cells[checked((int)a.FineStrategicCellId.Value-1)].IncidentEdgeIds
                .Single(e=>topology.Edges[checked((int)e.Value-1)].IncidentCellIds.Contains(b.FineStrategicCellId));
            var edge=new PhysicalTacticalEdgeId(topology.Parameters,id);
            if(occupied.Contains(edge) || !_physical.IsKnownConstructionSite(owner,edge,a))continue;
            sites.Add(new(hop,edge,hop==1?retainedBuilder:route.FirstStep.Worker,0));
        }
        // Index route edge endpoints once. Bound the advisory scan to
        // realized own sales and their actual expanded ground links.
        var byPair=sites.ToDictionary(site=>{
            ulong a=route.Route[site.Hop-1].FineStrategicCellId.Value;
            ulong b=route.Route[site.Hop].FineStrategicCellId.Value;
            return (Math.Min(a,b),Math.Max(a,b));
        });
        var counts=sites.ToDictionary(site=>site.Hop,_=>0);
        foreach(var sale in _previous!.Economic.Result.Market.Sales.Where(s=>s.Seller==owner && s.GoodsMicro!=0UL))
        {
            var used=new HashSet<int>();
            foreach(var link in sale.Route.Links)
                if(link.A.Kind==FoundationMixedLocationKind.GroundTile &&
                    link.B.Kind==FoundationMixedLocationKind.GroundTile &&
                    byPair.TryGetValue((Math.Min(link.A.Ordinal,link.B.Ordinal),
                        Math.Max(link.A.Ordinal,link.B.Ordinal)),out var site))
                    used.Add(site.Hop);
            foreach(int hop in used)counts[hop]=checked(counts[hop]+1);
        }
        return sites.Select(site=>site with {ObservedSaleTraversals=counts[site.Hop]})
            .OrderByDescending(site=>site.ObservedSaleTraversals).ThenBy(site=>site.Hop).FirstOrDefault();
    }

    // First strategic financed reference: a genuine cross-province
    // adjacent route. Reuse the five native arms, rather than invent a
    // second construction, accounting or project activation mechanism.
    internal SuefStrategicExpansionInvestmentReview ReviewStrategicExpansionWithInvestments(
        SuefStrategicExpansionPolicy policy,SuefStrategicExpansionCandidate candidate,
        SuefStrategicExpansionInvestmentPolicy investment,ulong logisticsMoneyMicro,
        ulong productiveMoneyMicro,int horizonTurns,System.Numerics.BigInteger marginScaled,
        int maxDetachedCloses,int? trialGroundHop=null)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(investment);
        if(investment.Owner!=policy.Owner || horizonTurns is <1 or >8 ||
            logisticsMoneyMicro==0UL || productiveMoneyMicro==0UL ||
            marginScaled.Sign<0 || maxDetachedCloses<0)
            throw new ArgumentException("Require matching strategic owner, positive trial sizes and bounded horizon.");
        var opening=Current;
        var accepted=_previous;
        var route=RequireStrategicReviewRoute(policy,candidate);
        int bound=checked(5*horizonTurns);
        SuefStrategicExpansionInvestmentReview Missing(SuefStrategicExpansionInvestmentStatus status)
            =>new(route,accepted!.Hash,status,bound,null,null);
        if(route.Hops>horizonTurns || trialGroundHop is <1 || trialGroundHop>route.Hops)
            return Missing(SuefStrategicExpansionInvestmentStatus.UnsupportedRoute);
        if(!investment.AllowLogistics || !investment.AllowProductive ||
            !SuefProvincialEconomicExpansion.FitsInvestmentLimit(logisticsMoneyMicro,productiveMoneyMicro,
                investment.MaxMoneyMicro,investment.MaxMoneyMicro))
            return Missing(SuefStrategicExpansionInvestmentStatus.NotAuthorized);
        if(maxDetachedCloses<bound)
            return Missing(SuefStrategicExpansionInvestmentStatus.BudgetExceeded);
        var reserve=GlobalArenaMoneyScale.FromMoneyMicro(investment.MinimumCashReserveMoneyMicro);
        if(opening.Treasury.Get(policy.Owner).CashScaled-reserve<
            GlobalArenaMoneyScale.FromMoneyMicro(logisticsMoneyMicro)+GlobalArenaMoneyScale.FromMoneyMicro(productiveMoneyMicro))
            return Missing(SuefStrategicExpansionInvestmentStatus.InsufficientCash);
        var step=route.FirstStep;
        if(_provider.PrimaryProduction is not { } primary ||
            _provider.Policy.ConstructionMoneyMicroPerWholeWork is null)
            return Missing(SuefStrategicExpansionInvestmentStatus.UnavailableSite);
        var worker=opening.Workers.Workers.Single(w=>w.Id==step.Worker);
        if(worker.Occupation is not { } occupation ||
            FoundationMineralCommodityCatalog.TryGetMineral(worker.Commodity,out _))
            return Missing(SuefStrategicExpansionInvestmentStatus.UnavailableSite);
        var target=FoundationTerritorialProductionPolicy.Target(route.Destination,occupation,worker.Commodity);
        var builder=opening.Workers.Workers.Where(w=>w.Owner==policy.Owner && w.Id!=step.Worker &&
            w.TacticalTileId==step.Origin && w.Activity is PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)
            .OrderBy(w=>w.Id.Value).FirstOrDefault();
        if(builder is null || target.Mineral.HasValue || !primary.SupportsTarget(target) ||
            !_physical.Knowledge(policy.Owner).KnownTiles.Contains(target.Node) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>p.Target==target))
            return Missing(SuefStrategicExpansionInvestmentStatus.UnavailableSite);
        var site=ChooseStrategicGroundSite(route,builder.Id,trialGroundHop);
        if(site is null)return Missing(SuefStrategicExpansionInvestmentStatus.UnavailableSite);
        if(route.Hops>1)
        {
            var bare=ReviewStrategicExpansion(policy,route,horizonTurns,marginScaled,2*horizonTurns);
            var ground=new SuefEdgeFundingOrder(policy.Owner,site.Edge,logisticsMoneyMicro);
            var productive=new SuefProductiveFundingOrder(policy.Owner,target,productiveMoneyMicro);
            var multi=new SuefStrategicRouteInvestmentComparison(bare,ground,site.Builder,productive,
                RunStrategicInvestedRoute(route,horizonTurns,site.Builder,ground,null,site.Hop),
                RunStrategicInvestedRoute(route,horizonTurns,site.Builder,null,productive,site.Hop),
                RunStrategicInvestedRoute(route,horizonTurns,site.Builder,ground,productive,site.Hop))
                {GroundHop=site.Hop};
            if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
                throw new InvalidOperationException("Strategic route investment changed accepted opening.");
            return new(route,accepted!.Hash,SuefStrategicExpansionInvestmentStatus.Reviewed,bound,null,multi.Choose(marginScaled))
                {RouteComparison=multi};
        }
        var comparison=CompareAdjacentColonizationWithCombined(step,builder.Id,target,
            logisticsMoneyMicro,productiveMoneyMicro,horizonTurns,reserve);
        var combinedStatus=SuefProvincialEconomicExpansion.EvaluateCombinedInvestment(
            comparison.Arrived,comparison.Combined[^1].GroundActivated,comparison.Combined[^1].ProductiveActivated,
            comparison.OperatingResultScaled-comparison.Bare.Stay.OperatingResultScaled,
            comparison.IncrementalCashAgainstStayScaled,comparison.IncrementalCashAgainstBareScaled,
            comparison.IncrementalCashAgainstLogisticsScaled,comparison.IncrementalCashAgainstProductiveScaled,marginScaled);
        var strategy=ChooseMatchedExpansionStrategy(comparison,marginScaled,combinedStatus);
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Strategic investment review changed accepted opening.");
        return new(route,accepted!.Hash,SuefStrategicExpansionInvestmentStatus.Reviewed,bound,comparison,strategy);
    }


    // Same native one-new-crossing-per-close route schedule as the bare
    // reference. Fund once at opening. For an intermediate ground
    // project, the colonist stops on the near bank and works before
    // crossing; no assumed residual work on arrival at the intermediate
    // tile, and no simultaneous ground and productive assignment.
    private IReadOnlyList<SuefColonizationCombinedTurn> RunStrategicInvestedRoute(
        SuefStrategicExpansionCandidate route,int turns,PhysicalWorkerId builder,
        SuefEdgeFundingOrder? ground,SuefProductiveFundingOrder? productive,int groundHop)
    {
        var branch=new SuefConsecutiveEconomicSession(this);
        var opening=branch.Current;
        ulong groundId=opening.Constructions.Projects.Count==0?1UL:
            checked(opening.Constructions.Projects.Max(p=>p.Id)+1UL);
        ulong productiveId=opening.ProductiveInfrastructure.Projects.Count==0?1UL:
            checked(opening.ProductiveInfrastructure.Projects[^1].Id+1UL);
        var rows=new List<SuefColonizationCombinedTurn>(turns);
        var first=route.FirstStep;
        int nextHop=1;
        for(int i=0;i<turns;i++)
        {
            var state=branch.Current;
            var worker=state.Workers.Workers.Single(w=>w.Id==first.Worker);
            var journey=state.EdgeTravels.Pending.SingleOrDefault(p=>p.Worker==first.Worker);
            var commands=Array.Empty<SuefFounderStep>();
            bool groundPending=ground is not null && (i==0 || !state.Constructions.Projects.Single(p=>p.Id==groundId).IsActivated);
            bool stopForGround=groundPending && groundHop>1 && journey is null &&
                nextHop==groundHop && worker.TacticalTileId==route.Route[groundHop-1];
            bool localTime=journey is not null?
                journey.Destination==route.Destination && journey.RemainingMicro<1_000_000UL:
                worker.TacticalTileId==route.Destination;
            if(!stopForGround && nextHop<route.Route.Count && state.EdgeTravels.Pending.Count==0)
            {
                if(worker.Owner!=first.Owner || worker.TacticalTileId!=route.Route[nextHop-1] ||
                    state.Workers.Workers.Any(w=>w.TacticalTileId==route.Route[nextHop]))
                    throw new InvalidOperationException("Strategic invested route no longer admits its next crossing.");
                var step=new SuefFounderStep(first.Owner,first.Worker,route.Route[nextHop-1],route.Route[nextHop]);
                var duration=branch._time.DurationMicro(branch._physical.QuoteTimedStep(step,includeLegacyEffort:!branch._time.PhysicalGroundEffort),branch._provider);
                localTime=step.Target==route.Destination && duration<1_000_000UL;
                commands=new[]{step};
                nextHop++;
            }
            bool productivePending=productive is not null && (i==0 || !state.ProductiveInfrastructure.Projects.Single(p=>p.Id==productiveId).IsActivated);
            var close=branch.Advance(commands,
                funding:i==0 && ground is not null?new[]{ground}:Array.Empty<SuefEdgeFundingOrder>(),
                construction:groundPending && (groundHop==1 || stopForGround)?
                    new[]{new FoundationConstructionWorkerAssignment(builder,groundId)}:
                    Array.Empty<FoundationConstructionWorkerAssignment>(),
                productiveFunding:i==0 && productive is not null?new[]{productive}:Array.Empty<SuefProductiveFundingOrder>(),
                productiveConstruction:productivePending && localTime?
                    new[]{new FoundationProductiveWorkerAssignment(first.Worker,productiveId)}:
                    Array.Empty<FoundationProductiveWorkerAssignment>());
            var economy=SuefConnectedEconomy.Read(branch,first.Owner);
            if(economy is not {MaintenanceSettled:true,ObservedOperatingResultScaled:not null})
                throw new InvalidOperationException("Invested route lacks realized maintenance evidence.");
            ulong gw=0UL,pw=0UL,gs=0UL,ps=0UL;
            bool ga=false,pa=false;
            if(ground is not null)
            {
                var g=close.State.Constructions.Projects.Single(p=>p.Id==groundId);
                if(g.Edge!=ground.Edge || g.Investor!=first.Owner || g.FundedMoneyMicro!=ground.MoneyMicro)
                    throw new InvalidOperationException("Ground route project differs from funding.");
                gw=g.CompletedWorkMicro;ga=g.IsActivated;
                if(ga)gs=SuefCapitalRead.Surviving(close.State,new(first.Owner,null,ground.Edge,null),g.FundedMoneyMicro);
            }
            if(productive is not null)
            {
                var p=close.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==productiveId);
                if(p.Target!=productive.Target || p.Investor!=first.Owner || p.FundedMoneyMicro!=productive.MoneyMicro)
                    throw new InvalidOperationException("Productive route project differs from funding.");
                pw=p.CompletedWorkMicro;pa=p.IsActivated;
                if(pa)ps=SuefCapitalRead.Surviving(close.State,new(first.Owner,productive.Target,null,null),p.FundedMoneyMicro);
            }
            var evidence=SuefColonizationTurn.Capture(close,economy,first);
            if(evidence.WorkerNode==route.Destination && !evidence.JourneyPending &&
                close.State.Workers.Workers.Single(w=>w.Id==first.Worker).CellId!=route.DestinationProvince)
                throw new InvalidOperationException("Invested route arrived in unexpected province.");
            rows.Add(new(evidence,gw,ga,gs,pw,pa,ps));
        }
        return rows.AsReadOnly();
    }

    // Review exactly one currently discoverable route, over a matched
    // native horizon. Re-discover instead of accepting stale or invented
    // routes, then keep both economic branches detached from live authority.
    internal SuefStrategicExpansionReview ReviewStrategicExpansion(
        SuefStrategicExpansionPolicy policy,SuefStrategicExpansionCandidate candidate,
        int horizonTurns,System.Numerics.BigInteger marginScaled,int maxDetachedCloses)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(candidate);
        if(horizonTurns is <1 or >8 || marginScaled.Sign<0 || maxDetachedCloses<0)
            throw new ArgumentException("Require one-to-eight matched closes, nonnegative margin and explicit close budget.");
        var opening=Current;
        var accepted=_previous;
        var route=RequireStrategicReviewRoute(policy,candidate);
        int bound=checked(2*horizonTurns);
        if(maxDetachedCloses<bound)
            return new(route,accepted!.Hash,SuefStrategicExpansionReviewStatus.BudgetExceeded,bound,null,null);
        var stay=new SuefConsecutiveEconomicSession(this);
        var expand=new SuefConsecutiveEconomicSession(this);
        var baseline=SuefColonizationComparison.Run(stay,route.FirstStep,horizonTurns,false);
        var rows=new List<SuefColonizationTurn>(horizonTurns);
        int nextHop=1;
        for(int i=0;i<horizonTurns;i++)
        {
            var commands=Array.Empty<SuefFounderStep>();
            if(nextHop<route.Route.Count && expand.Current.EdgeTravels.Pending.Count==0)
            {
                var worker=expand.Current.Workers.Workers.Single(w=>w.Id==route.FirstStep.Worker);
                if(worker.Owner!=policy.Owner || worker.TacticalTileId!=route.Route[nextHop-1] ||
                    expand.Current.Workers.Workers.Any(w=>w.TacticalTileId==route.Route[nextHop]))
                    throw new InvalidOperationException("Strategic route no longer admits its next crossing.");
                // One new crossing per opening; retain actual carried travel.
                // Quote against the moving scout, not hypothetical new access.
                var step=new SuefFounderStep(policy.Owner,worker.Id,route.Route[nextHop-1],route.Route[nextHop]);
                _=expand._physical.RequireKnownTimedEdge(step);
                commands=new[]{step};
                nextHop++;
            }
            var close=expand.Advance(commands);
            var economy=SuefConnectedEconomy.Read(expand,policy.Owner);
            if(economy is not {MaintenanceSettled:true,ObservedOperatingResultScaled:not null})
                throw new InvalidOperationException("Strategic branch lacks realized maintenance evidence.");
            rows.Add(SuefColonizationTurn.Capture(close,economy,route.FirstStep));
        }
        var projected=new SuefColonizationScenario(rows.AsReadOnly());
        bool arrived=projected.Turns[^1].WorkerNode==route.Destination && !projected.Turns[^1].JourneyPending;
        if(arrived && expand.Current.Workers.Workers.Single(w=>w.Id==route.FirstStep.Worker).CellId!=route.DestinationProvince)
            throw new InvalidOperationException("Strategic arrival differs from native region transition.");
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Strategic review changed the accepted opening.");
        var status=!arrived?SuefStrategicExpansionReviewStatus.Incomplete:
            SuefProvincialEconomicExpansion.Qualifies(true,
                projected.OperatingResultScaled-baseline.OperatingResultScaled,
                projected.ClosingCashScaled-baseline.ClosingCashScaled,marginScaled)
                ?SuefStrategicExpansionReviewStatus.Promising:SuefStrategicExpansionReviewStatus.NoImprovement;
        return new(route,accepted!.Hash,status,bound,baseline,projected);
    }

    // Bounded economic ranking of discovered candidates. Reuse baseline
    // route evidence, charge every candidate's complete market budget, and
    // never publish an order from an advisory score.
    internal SuefProvincialExpansionRanking RankProvincialExpansion(
        SuefProvincialEconomicExpansionPolicy policy,int maxCandidates,int maxEvaluations,
        int maxQuotes,long maxBuyerChecks,int maxOrigins,long maxPairs,long maxGraphLocations,
        bool allowDormantWork=false)
    {
        if(maxEvaluations<0 || maxQuotes<0 || maxBuyerChecks<0 || maxOrigins<=0 ||
            maxPairs<0 || maxGraphLocations<=0)
            throw new ArgumentException("Require nonnegative ranking budgets and positive graph limits.");
        var discovery=DiscoverProvincialExpansion(policy,maxCandidates);
        var opening=Current;
        var accepted=_previous;
        var rows=new List<SuefProvincialExpansionRankRow>();
        int quotes=0;
        long checks=0,pairs=0,locations=0;
        int captures=0;
        bool limited=discovery.Truncated;
        if(discovery.Candidates.Count!=0 && maxEvaluations!=0)
        {
            int producers=opening.Workers.Workers.Count(w=>w.Activity==PhysicalWorkerActivity.Producing);
            int perCandidate=checked(2*producers);
            // At least one buyer node exists on each side of a comparison.
            // Do not capture even the baseline graph for a zero buyer budget.
            if(perCandidate>maxQuotes || perCandidate>maxBuyerChecks)limited=true;
            else
            {
                SuefMultiOwnerTerritorialPaths baseline;
                try { baseline=CaptureTerritorialPathsCore(maxOrigins,maxPairs,maxGraphLocations,true,null); }
                catch(SuefTerritorialBudgetExceededException)
                { return new(discovery,Array.Empty<SuefProvincialExpansionRankRow>(),true,0,0L,0,0L,0L); }
                captures++;pairs=baseline.PairCount;locations=baseline.GraphLocations;
                foreach(var candidate in discovery.Candidates)
                {
                    // One additional destination at most; reserve the bound
                    // before any candidate market or route capture.
                    long buyerBound=checked((long)producers*(2L*baseline.Nodes.Count+1L));
                    if(rows.Count==maxEvaluations || perCandidate>maxQuotes-quotes ||
                        buyerBound>maxBuyerChecks-checks || locations>=maxGraphLocations)
                    {limited=true;break;}
                    SuefMultiOwnerTerritorialPaths alternative;
                    try
                    {
                        alternative=CaptureProvincialExpansionPaths(policy,candidate.Step,maxOrigins,
                            maxPairs-pairs,maxGraphLocations-locations);
                    }
                    catch(SuefTerritorialBudgetExceededException)
                    {limited=true;break;}
                    captures++;pairs=checked(pairs+alternative.PairCount);
                    locations=checked(locations+alternative.GraphLocations);
                    var screen=ScreenProvincialExpansion(policy,candidate.Step,baseline,alternative,
                        maxQuotes-quotes,maxBuyerChecks-checks,allowDormantWork);
                    var market=screen.Market??throw new InvalidOperationException("Discovered candidate lost temporal feasibility.");
                    quotes=checked(quotes+market.QuoteBound);
                    checks=checked(checks+market.BuyerCheckBound);
                    rows.Add(new(candidate,screen.ScoreScaled!.Value,screen.Status));
                }
            }
        }
        else if(discovery.Candidates.Count!=0)limited=true;
        var ordered=rows.OrderBy(r=>r.Status==SuefProvincialExpansionScreenStatus.NutritionRisk)
            .ThenByDescending(r=>r.ScoreScaled).ThenBy(r=>r.Candidate.Step.Worker.Value)
            .ThenBy(r=>r.Candidate.Step.Target.FineStrategicCellId.Value).ToArray();
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Expansion ranking changed opening.");
        return new(discovery,Array.AsReadOnly(ordered),limited,quotes,checks,captures,pairs,locations);
    }

    // Explicit opt-in orchestration: recompute the ranking against this
    // opening, then submit at most one candidate to the native PE1 gate.
    // No external ranking can authorize movement or bypass native evidence.
    internal SuefRankedProvincialExpansionReceipt AdvanceWithRankedProvincialExpansion(
        SuefProvincialEconomicExpansionPolicy policy,int maxCandidates,int maxEvaluations,
        int maxQuotes,long maxBuyerChecks,int maxOrigins,long maxPairs,long maxGraphLocations)
    {
        var ranking=RankProvincialExpansion(policy,maxCandidates,maxEvaluations,maxQuotes,
            maxBuyerChecks,maxOrigins,maxPairs,maxGraphLocations);
        if(ranking.Preferred is not { } candidate)
            return new(ranking,new(Advance(Array.Empty<SuefFounderStep>()),
                SuefProvincialEconomicExpansionStatus.NoPreferredCandidate,null,null));
        return new(ranking,AdvanceWithScreenedProvincialEconomicExpansion(policy,candidate));
    }

    internal SuefProvincialExpansionEconomicScreen ScreenProvincialExpansion(
        SuefProvincialEconomicExpansionPolicy policy,SuefFounderStep candidate,
        SuefMultiOwnerTerritorialPaths baseline,SuefMultiOwnerTerritorialPaths alternative,
        int maxQuotes,long maxBuyerChecks,bool allowDormantWork=false)
    {
        RequireProvincialExpansionCandidate(policy,candidate);
        var duration=_time.DurationMicro(_physical.QuoteTimedStep(candidate,includeLegacyEffort:!_time.PhysicalGroundEffort),_provider);
        if(!SuefProvincialEconomicExpansion.CanArriveWithin(duration,policy.HorizonTurns))
            return new(duration,null,null,SuefProvincialExpansionScreenStatus.TravelBeyondHorizon);
        var market=SuefMultiOwnerTerritorialBaseline.CompareExpansion(this,baseline,alternative,candidate,
            maxQuotes,maxBuyerChecks,allowDormantWork);
        // Use the observed baseline owner result as an explicitly coarse
        // opportunity-cost proxy, apportioned over own producing workers.
        // Do not credit a negative baseline as a travel subsidy.
        int producers=Current.Workers.Workers.Count(w=>w.Owner==policy.Owner &&
            w.Activity==PhysicalWorkerActivity.Producing);
        var opportunity=System.Numerics.BigInteger.Max(System.Numerics.BigInteger.Zero,
            market.Stay.OperatingResultsScaled[policy.Owner])/producers;
        var score=SuefProvincialEconomicExpansion.TimeAdjustedScore(
            market.OperatingGainScaled,opportunity,duration,policy.HorizonTurns);
        var status=market.IntroducesOwnZeroH?SuefProvincialExpansionScreenStatus.NutritionRisk:
            score>policy.MarginScaled?SuefProvincialExpansionScreenStatus.Promising:
                SuefProvincialExpansionScreenStatus.LowPriority;
        return new(duration,market,score,status);
    }

    // Cheap local production evidence for ranking, not a profit forecast.
    // Only the affected endpoints are re-quoted; every owner's local effort
    // contributes to pressure. No route capture, market close or mutation.
    internal SuefProvincialExpansionProductionReading PreviewProvincialExpansionProduction(
        SuefProvincialEconomicExpansionPolicy policy,SuefFounderStep candidate,int maxQuotes)
    {
        RequireProvincialExpansionCandidate(policy,candidate);
        var opening=Current;
        var duration=_time.DurationMicro(_physical.QuoteTimedStep(candidate,includeLegacyEffort:!_time.PhysicalGroundEffort),_provider);
        if(maxQuotes<0)throw new ArgumentOutOfRangeException(nameof(maxQuotes));
        var projection=_provider.TerritorialProduction!;
        var primary=_provider.PrimaryProduction??throw new InvalidOperationException("Require primary production.");
        var people=opening.Workers.Workers.Where(w=>w.Activity==PhysicalWorkerActivity.Producing &&
            (w.TacticalTileId==candidate.Origin || w.TacticalTileId==candidate.Target))
            .OrderBy(w=>w.Id.Value).ToArray();
        int bound=checked(2*people.Length);
        if(bound>maxQuotes)
            return new(duration,0,bound,null);
        var before=people.Select(w=>new FoundationTerritorialProductiveUse(w.Id,w.Owner,w.TacticalTileId!.Value,
            w.Occupation!.Value,w.Commodity,1_000_000UL)).ToArray();
        var after=before.Select(u=>u.Worker==candidate.Worker?u with {Node=candidate.Target}:u).ToArray();
        var first=FoundationTerritorialProductionLoads.FromUses(projection.Policy,before);
        var second=FoundationTerritorialProductionLoads.FromUses(projection.Policy,after);
        var rows=new List<SuefProvincialExpansionProductionRow>();
        for(int i=0;i<before.Length;i++)
        {
            var a=before[i];var b=after[i];
            ulong oldOutput=primary.QuoteTerritorial(opening,a.Owner,a.Node,a.Occupation,a.Item,projection,first).WholeTurnOutput;
            ulong newOutput=primary.QuoteTerritorial(opening,b.Owner,b.Node,b.Occupation,b.Item,projection,second).WholeTurnOutput;
            rows.Add(new(a.Worker,a.Owner,a.Item,oldOutput,newOutput));
        }
        if(!ReferenceEquals(opening,Current))throw new InvalidOperationException("Production preview changed opening.");
        return new(duration,bound,bound,rows.AsReadOnly());
    }

    private void RequireProvincialExpansionCandidate(SuefProvincialEconomicExpansionPolicy policy,SuefFounderStep candidate)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if(policy.HorizonTurns is <1 or >4 || policy.MarginScaled.Sign<0)
            throw new ArgumentException("Require one-to-four close horizon and nonnegative expansion margin.");
        var opening=Current;
        var accepted=_previous;
        if(accepted is null || !ReferenceEquals(accepted.State,opening) ||
            _provider.TerritorialProduction is null || accepted.Maintenance is null ||
            !_provider.SettleExperimentalMaintenance || _provider.AutomaticMigration is not null ||
            opening.EdgeTravels.Pending.Count!=0)
            throw new InvalidOperationException("Provincial economic expansion requires an accepted territorial-production opening.");
        if(candidate.Owner!=policy.Owner ||
            !opening.Civilizations.Civilizations.Contains(policy.Owner) ||
            !_provider.Geography.Boards.TryGetValue(policy.Province,out var board))
            throw new ArgumentException("Require a known policy owner and province.");
        var worker=opening.Workers.Workers.SingleOrDefault(w=>w.Id==candidate.Worker);
        if(worker is null || worker.Owner!=policy.Owner || worker.CellId!=policy.Province ||
            worker.TacticalTileId!=candidate.Origin ||
            !board.Contains(candidate.Target.FineStrategicCellId) ||
            worker.Activity!=PhysicalWorkerActivity.Producing ||
            !opening.Workers.Workers.Any(w=>w.Id!=candidate.Worker && w.Owner==candidate.Owner &&
                w.TacticalTileId==candidate.Origin && w.Activity!=PhysicalWorkerActivity.Traveling) ||
            opening.Workers.Workers.Any(w=>w.TacticalTileId==candidate.Target))
            throw new ArgumentException("Candidate must expand one resident inside its current province.");
    }

    // One explicitly budgeted infrastructure alternative. Unlike the bare
    // ranking, this review may examine a candidate with low initial return.
    // Compare all three native branches, including actual funding and work.
    internal SuefProvincialExpansionLogisticsReview ReviewProvincialExpansionWithLogistics(
        SuefProvincialEconomicExpansionPolicy policy,SuefFounderStep candidate,
        PhysicalWorkerId builder,ulong moneyMicro,System.Numerics.BigInteger minimumCashScaled,
        int maxDetachedCloses)
    {
        RequireProvincialExpansionCandidate(policy,candidate);
        if(moneyMicro==0UL || minimumCashScaled.Sign<0 || maxDetachedCloses<0)
            throw new ArgumentException("Require positive funding, nonnegative reserve and explicit close budget.");
        var opening=Current;
        int bound=checked(3*policy.HorizonTurns);
        if(maxDetachedCloses<bound)
            return new(SuefProvincialExpansionInvestmentStatus.BudgetExceeded,null,bound);
        if(opening.Treasury.Get(policy.Owner).CashScaled-minimumCashScaled<
            GlobalArenaMoneyScale.FromMoneyMicro(moneyMicro))
            return new(SuefProvincialExpansionInvestmentStatus.InsufficientCash,null,bound);
        var reading=CompareAdjacentColonizationWithLogistics(candidate,builder,moneyMicro,
            policy.HorizonTurns,minimumCashScaled);
        var status=SuefProvincialEconomicExpansion.EvaluateInvestment(reading.Arrived,reading.Activated,
            reading.InvestedOperatingResultScaled-reading.Bare.Stay.OperatingResultScaled,
            reading.IncrementalCashAgainstStayScaled,reading.IncrementalCashAgainstBareScaled,policy.MarginScaled);
        if(!ReferenceEquals(opening,Current))
            throw new InvalidOperationException("Expansion investment review changed opening.");
        return new(status,reading,bound);
    }

    // Destination productive investment: native residual arrival labor only.
    internal SuefProvincialExpansionProductiveReview ReviewProvincialExpansionWithProductive(
        SuefProvincialEconomicExpansionPolicy policy,SuefFounderStep candidate,
        FoundationProductiveTarget target,ulong moneyMicro,System.Numerics.BigInteger minimumCashScaled,
        int maxDetachedCloses)
    {
        RequireProvincialExpansionCandidate(policy,candidate);
        if(moneyMicro==0UL || minimumCashScaled.Sign<0 || maxDetachedCloses<0 ||
            !target.IsValid || target.Node!=candidate.Target || target.Mineral.HasValue)
            throw new ArgumentException("Require valid basic destination target, positive funding, nonnegative reserve and explicit close budget.");
        var opening=Current;
        int bound=checked(3*policy.HorizonTurns);
        if(maxDetachedCloses<bound)
            return new(SuefProvincialExpansionInvestmentStatus.BudgetExceeded,null,bound);
        if(opening.Treasury.Get(policy.Owner).CashScaled-minimumCashScaled<
            GlobalArenaMoneyScale.FromMoneyMicro(moneyMicro))
            return new(SuefProvincialExpansionInvestmentStatus.InsufficientCash,null,bound);
        var reading=CompareAdjacentColonizationWithProductive(candidate,target,moneyMicro,
            policy.HorizonTurns,minimumCashScaled);
        var status=SuefProvincialEconomicExpansion.EvaluateInvestment(reading.Arrived,reading.Activated,
            reading.InvestedOperatingResultScaled-reading.Bare.Stay.OperatingResultScaled,
            reading.IncrementalCashAgainstStayScaled,reading.IncrementalCashAgainstBareScaled,policy.MarginScaled);
        if(!ReferenceEquals(opening,Current))
            throw new InvalidOperationException("Expansion investment review changed opening.");
        return new(status,reading,bound);
    }

    // Three matched alternatives: ordinary stay, bare adjacent expansion,
    // and expansion with one new funded terrestrial crossing. A different
    // retained resident builds; the colonist follows the ordinary calendar.
    internal SuefColonizationLogisticsComparison CompareAdjacentColonizationWithLogistics(
        SuefFounderStep step,PhysicalWorkerId builder,ulong moneyMicro,int turns,
        System.Numerics.BigInteger minimumCashScaled)
    {
        if(turns is <1 or >8 || moneyMicro==0UL || minimumCashScaled.Sign<0)
            throw new ArgumentException("Require bounded horizon, positive investment and nonnegative cash reserve.");
        var opening=Current;
        if(_previous is null || !ReferenceEquals(_previous.State,opening) ||
            _provider.Policy.ConstructionMoneyMicroPerWholeWork is not { } rate)
            throw new InvalidOperationException("Logistics scenario requires an accepted opening and construction policy.");
        var resident=opening.Workers.Workers.SingleOrDefault(w=>w.Id==builder);
        if(builder==step.Worker || resident is null || resident.Owner!=step.Owner ||
            resident.TacticalTileId!=step.Origin ||
            resident.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other))
            throw new ArgumentException("Require a separate own stationary source builder.");
        var crossing=_physical.QuoteTimedStep(step,includeLegacyEffort:!_time.PhysicalGroundEffort);
        var edge=crossing.Edge;
        if(!_physical.IsKnownConstructionSite(step.Owner,edge,step.Origin) ||
            opening.Constructions.Projects.Any(p=>p.Edge==edge && !p.SuefRiverBank.HasValue))
            throw new ArgumentException("Initial investment scenario requires a known crossing without a previous ground project.");
        var cost=GlobalArenaMoneyScale.FromMoneyMicro(moneyMicro);
        if(opening.Treasury.Get(step.Owner).CashScaled-minimumCashScaled<cost)
            throw new InvalidOperationException("Investment exceeds spendable opening cash.");
        ulong requiredWork=FoundationConstructionWorkPolicy.RequiredWorkMicro(moneyMicro,rate);
        var funding=new SuefEdgeFundingOrder(step.Owner,edge,moneyMicro);
        ulong projectId=opening.Constructions.Projects.Count==0?1UL:
            checked(opening.Constructions.Projects.Max(p=>p.Id)+1UL);
        var before=_previous.Hash;
        var comparison=CompareAdjacentColonization(step,turns);
        var invested=new SuefConsecutiveEconomicSession(this);
        var alternative=SuefColonizationLogisticsComparison.Run(invested,step,builder,funding,
            projectId,requiredWork,turns);
        if(!ReferenceEquals(Current,opening) || _previous.Hash!=before)
            throw new InvalidOperationException("Detached investment comparison changed the source opening.");
        return new(comparison,funding,builder,requiredWork,alternative);
    }

    // Separate alternative: fund one productive asset on the known
    // destination at time zero, then use only the colonist's available
    // local labor after actual arrival. No hidden mineral prospecting.
    internal SuefColonizationProductiveComparison CompareAdjacentColonizationWithProductive(
        SuefFounderStep step,FoundationProductiveTarget target,ulong moneyMicro,int turns,
        System.Numerics.BigInteger minimumCashScaled)
    {
        if(turns is <1 or >8 || moneyMicro==0UL || minimumCashScaled.Sign<0 ||
            !target.IsValid || target.Node!=step.Target || target.Mineral.HasValue)
            throw new ArgumentException("Require bounded horizon, positive investment, reserve and basic destination target.");
        var opening=Current;
        if(_previous is null || !ReferenceEquals(_previous.State,opening) ||
            _provider.PrimaryProduction is not { } primary ||
            _provider.Policy.ConstructionMoneyMicroPerWholeWork is not { } rate)
            throw new InvalidOperationException("Productive scenario requires accepted opening and construction policy.");
        // Validate known legal crossing before any geography-dependent quote.
        var crossing=_physical.QuoteTimedStep(step,includeLegacyEffort:!_time.PhysicalGroundEffort);
        if(!_physical.Knowledge(step.Owner).KnownTiles.Contains(target.Node) ||
            !primary.SupportsTarget(target) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>p.Target==target))
            throw new ArgumentException("Require a known viable destination without a previous target project.");
        var cost=GlobalArenaMoneyScale.FromMoneyMicro(moneyMicro);
        if(opening.Treasury.Get(step.Owner).CashScaled-minimumCashScaled<cost)
            throw new InvalidOperationException("Investment exceeds spendable opening cash.");
        ulong requiredWork=FoundationConstructionWorkPolicy.RequiredWorkMicro(moneyMicro,rate);
        var funding=new SuefProductiveFundingOrder(step.Owner,target,moneyMicro);
        ulong projectId=opening.ProductiveInfrastructure.Projects.Count==0?1UL:
            checked(opening.ProductiveInfrastructure.Projects[^1].Id+1UL);
        var before=_previous.Hash;
        var comparison=CompareAdjacentColonization(step,turns);
        var invested=new SuefConsecutiveEconomicSession(this);
        var alternative=SuefColonizationProductiveComparison.Run(invested,step,funding,
            projectId,requiredWork,_time.DurationMicro(crossing,_provider),turns);
        if(!ReferenceEquals(Current,opening) || _previous.Hash!=before)
            throw new InvalidOperationException("Detached productive comparison changed the source opening.");
        return new(comparison,funding,requiredWork,alternative);
    }

    // Both investments compete for one treasury. Compare the combined
    // option against all four native alternatives, not merely bare expansion.
    internal SuefProvincialExpansionCombinedReview ReviewProvincialExpansionWithCombined(
        SuefProvincialEconomicExpansionPolicy policy,SuefFounderStep candidate,
        PhysicalWorkerId builder,FoundationProductiveTarget target,
        ulong logisticsMoneyMicro,ulong productiveMoneyMicro,
        System.Numerics.BigInteger minimumCashScaled,int maxDetachedCloses)
    {
        RequireProvincialExpansionCandidate(policy,candidate);
        if(logisticsMoneyMicro==0UL || productiveMoneyMicro==0UL ||
            minimumCashScaled.Sign<0 || maxDetachedCloses<0 ||
            !target.IsValid || target.Node!=candidate.Target || target.Mineral.HasValue)
            throw new ArgumentException("Require valid destination, two positive investments, reserve and close budget.");
        var opening=Current;
        var accepted=_previous;
        int bound=checked(5*policy.HorizonTurns);
        if(maxDetachedCloses<bound)
            return new(SuefProvincialExpansionInvestmentStatus.BudgetExceeded,null,bound);
        var total=GlobalArenaMoneyScale.FromMoneyMicro(logisticsMoneyMicro)+
            GlobalArenaMoneyScale.FromMoneyMicro(productiveMoneyMicro);
        if(opening.Treasury.Get(policy.Owner).CashScaled-minimumCashScaled<total)
            return new(SuefProvincialExpansionInvestmentStatus.InsufficientCash,null,bound);
        var reading=CompareAdjacentColonizationWithCombined(candidate,builder,target,
            logisticsMoneyMicro,productiveMoneyMicro,policy.HorizonTurns,minimumCashScaled);
        var status=SuefProvincialEconomicExpansion.EvaluateCombinedInvestment(
            reading.Arrived,reading.Combined[^1].GroundActivated,reading.Combined[^1].ProductiveActivated,
            reading.OperatingResultScaled-reading.Bare.Stay.OperatingResultScaled,
            reading.IncrementalCashAgainstStayScaled,reading.IncrementalCashAgainstBareScaled,
            reading.IncrementalCashAgainstLogisticsScaled,reading.IncrementalCashAgainstProductiveScaled,
            policy.MarginScaled);
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Combined expansion review changed opening.");
        return new(status,reading,bound);
    }


    private static SuefProvincialExpansionStrategy ChooseMatchedExpansionStrategy(
        SuefColonizationCombinedComparison c,System.Numerics.BigInteger marginScaled,
        SuefProvincialExpansionInvestmentStatus combinedStatus)
        =>SuefProvincialEconomicExpansion.SelectInvestmentStrategy(
            marginScaled,c.Bare.Arrived,c.Bare.IncrementalOperatingResultScaled,
            c.Bare.IncrementalClosingCashScaled,
            c.Logistics.Arrived && c.Logistics.Activated,
            c.Logistics.InvestedOperatingResultScaled-c.Bare.Stay.OperatingResultScaled,
            c.Logistics.IncrementalCashAgainstStayScaled,c.Logistics.IncrementalCashAgainstBareScaled,
            c.Productive.Arrived && c.Productive.Activated,
            c.Productive.InvestedOperatingResultScaled-c.Bare.Stay.OperatingResultScaled,
            c.Productive.IncrementalCashAgainstStayScaled,c.Productive.IncrementalCashAgainstBareScaled,
            combinedStatus==SuefProvincialExpansionInvestmentStatus.Promising,c.IncrementalCashAgainstStayScaled);

    // Choose among the five matched alternatives using one shared native
    // comparison. Publish only the winning first close; later construction
    // assignments remain explicit commitments, not a hidden scheduler.
    internal SuefProvincialExpansionInvestmentExecution AdvanceWithProvincialExpansionInvestment(
        SuefProvincialEconomicExpansionPolicy policy,SuefFounderStep candidate,
        PhysicalWorkerId builder,FoundationProductiveTarget target,
        ulong logisticsMoneyMicro,ulong productiveMoneyMicro,
        System.Numerics.BigInteger minimumCashScaled,int maxDetachedCloses)
    {
        var review=ReviewProvincialExpansionWithCombined(policy,candidate,builder,target,
            logisticsMoneyMicro,productiveMoneyMicro,minimumCashScaled,maxDetachedCloses);
        if(review.Comparison is not { } c)
            return new(review,SuefProvincialExpansionStrategy.Stay,Advance(Array.Empty<SuefFounderStep>()));
        var strategy=ChooseMatchedExpansionStrategy(c,policy.MarginScaled,review.Status);
        bool ground=strategy is SuefProvincialExpansionStrategy.Logistics or SuefProvincialExpansionStrategy.Combined;
        bool productive=strategy is SuefProvincialExpansionStrategy.Productive or SuefProvincialExpansionStrategy.Combined;
        ulong groundId=Current.Constructions.Projects.Count==0?1UL:
            checked(Current.Constructions.Projects.Max(p=>p.Id)+1UL);
        ulong productiveId=Current.ProductiveInfrastructure.Projects.Count==0?1UL:
            checked(Current.ProductiveInfrastructure.Projects[^1].Id+1UL);
        var expected=strategy switch
        {
            SuefProvincialExpansionStrategy.Bare=>c.Bare.Expand.Turns[0].Hash,
            SuefProvincialExpansionStrategy.Logistics=>c.Logistics.Invested[0].Close.Hash,
            SuefProvincialExpansionStrategy.Productive=>c.Productive.Invested[0].Close.Hash,
            SuefProvincialExpansionStrategy.Combined=>c.Combined[0].Close.Hash,
            _=>c.Bare.Stay.Turns[0].Hash
        };
        var publication=Advance(strategy==SuefProvincialExpansionStrategy.Stay?Array.Empty<SuefFounderStep>():new[]{candidate},
            funding:ground?new[]{c.Logistics.Funding}:Array.Empty<SuefEdgeFundingOrder>(),
            construction:ground?new[]{new FoundationConstructionWorkerAssignment(builder,groundId)}:
                Array.Empty<FoundationConstructionWorkerAssignment>(),
            productiveFunding:productive?new[]{c.Productive.Funding}:Array.Empty<SuefProductiveFundingOrder>(),
            productiveConstruction:productive && c.Bare.CrossingDurationMicro<1_000_000UL?
                new[]{new FoundationProductiveWorkerAssignment(candidate.Worker,productiveId)}:
                Array.Empty<FoundationProductiveWorkerAssignment>());
        if(publication.Hash!=expected)
            throw new InvalidOperationException("Investment execution diverged from native matched first close.");
        return new(review,strategy,publication);
    }

    internal void RequireProvincialExpansionTurnRequest(SuefProvincialExpansionTurnRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Policy);
        ArgumentNullException.ThrowIfNull(request.Permission);
        if(_provider.TerritorialProduction is null || !_provider.SettleExperimentalMaintenance ||
            _provider.AutomaticIdleAllocation || _provider.AutomaticMigration is not null)
            throw new InvalidOperationException("Expansion coordination requires the explicit territorial profile.");
        if(!Current.Civilizations.Civilizations.Contains(request.Policy.Owner) ||
            !_provider.Geography.Boards.ContainsKey(request.Policy.Province) ||
            request.Policy.HorizonTurns is <1 or >4 || request.Policy.MarginScaled.Sign<0 ||
            request.Permission.Province!=request.Policy.Province || !Enum.IsDefined(request.Permission.Mode) ||
            request.InvestmentPolicy is { } investment && investment.Owner!=request.Policy.Owner ||
            request.InvestmentPlan is {MaxDetachedCloses:<0} ||
            request.InvestmentSizes is {IsValid:false} ||
            request.InvestmentSizes is not null && (request.InvestmentPlan is not null || request.InvestmentPolicy is null) ||
            request.MaxCandidates<0 || request.MaxEvaluations<0 || request.MaxQuotes<0 ||
            request.MaxBuyerChecks<0 || request.MaxOrigins<=0 || request.MaxPairs<0 ||
            request.MaxGraphLocations<=0)
            throw new ArgumentException("Require a known provincial scope, matching permission and bounded expansion review.");
    }

    internal void RequireProvincialExpansionIdentityScope(SuefProvincialEconomicExpansionPolicy policy,
        SuefProvincialExpansionCommitmentIdentity identity,SuefFirstEconomicPublication expectedOpening)
    {
        int index=_accepted.FindIndex(p=>p.Hash==identity.FundingHash);
        if(index<0)throw new InvalidOperationException("Unknown expansion funding publication.");
        var source=index==0?_opening.Current:_accepted[index-1].State;
        var step=identity.Step;
        if(step.Owner!=policy.Owner || !source.Workers.Workers.Any(w=>w.Id==step.Worker &&
            w.Owner==policy.Owner && w.CellId==policy.Province && w.TacticalTileId==step.Origin) ||
            !_provider.Geography.Boards.TryGetValue(policy.Province,out var board) ||
            !board.Contains(step.Target.FineStrategicCellId))
            throw new ArgumentException("Expansion commitment belongs to a different owner or province.");
        _=PrepareProvincialExpansionContinuation(identity,expectedOpening);
    }

    // Trusted collective expansion scheduler. One review budget per close,
    // deterministic owner/province rotation, funded labor before discovery.
    // The caller retains only the returned scheduling receipt after success.
    internal SuefProvincialExpansionScheduledTurn AdvanceWithCollectiveProvincialExpansion(
        IReadOnlyList<SuefProvincialExpansionTurnRequest> requests,
        SuefProvincialExpansionSchedule schedule,
        IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(commands);
        var opening=Current;
        var accepted=_previous;
        var rows=requests.ToArray();
        foreach(var row in rows)RequireProvincialExpansionTurnRequest(row);
        if(rows.Select(SuefProvincialExpansionScope.From).Distinct().Count()!=rows.Length ||
            schedule.FundedScope.HasValue!=(schedule.Commitment is not null))
            throw new ArgumentException("Require unique expansion scopes and a matched funded scope.");
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        var local=activityOrders?.ToArray()??Array.Empty<SuefLocalActivityOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var growth=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Opening changed during collective expansion collection.");
        bool explicitOrders=HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive);
        SuefProvincialExpansionTurnRequest? Rotate(IEnumerable<SuefProvincialExpansionTurnRequest> eligible)
        {
            var enabled=eligible.Where(r=>r.Permission.Mode!=SuefProvincialExpansionMode.Manual)
                .OrderBy(r=>r.Policy.Owner.Value).ThenBy(r=>r.Policy.Province.Value).ToArray();
            return schedule.LastReviewed is { } last
                ?enabled.FirstOrDefault(r=>r.Policy.Owner.Value>last.Owner.Value ||
                    r.Policy.Owner==last.Owner && r.Policy.Province.Value>last.Province.Value)
                    ??enabled.FirstOrDefault()
                :enabled.FirstOrDefault();
        }
        SuefProvincialExpansionTurnRequest? chosen=null;
        SuefProvincialExpansionCommitment? parked=null;
        if(schedule.FundedScope is { } funded)
        {
            chosen=rows.SingleOrDefault(r=>SuefProvincialExpansionScope.From(r)==funded)
                ??throw new InvalidOperationException("Retain the funded province in the roster, even if paused.");
            var carried=schedule.Commitment!;
            if(!ReferenceEquals(carried.Opening,accepted))
                throw new InvalidOperationException("Stale collective commitment opening.");
            var identity=carried.Identity??(carried.Execution is { } execution?
                CaptureProvincialExpansionCommitmentIdentity(execution):null);
            if(identity is not null)
            {
                RequireProvincialExpansionIdentityScope(chosen.Policy,identity,carried.Opening);
                var plan=PrepareProvincialExpansionContinuation(identity,carried.Opening);
                if(!explicitOrders && plan.Status==SuefProvincialExpansionContinuationPlanStatus.Complete)
                {
                    // Manual completion also releases the lock; no fresh
                    // funding is inferred from the completed identity.
                    schedule=schedule with {FundedScope=null,Commitment=null};
                    chosen=Rotate(rows);
                }
                else if(!explicitOrders &&
                    (chosen.Permission.Mode==SuefProvincialExpansionMode.Manual ||
                        plan.Status==SuefProvincialExpansionContinuationPlanStatus.Deferred) &&
                    opening.EdgeTravels.Pending.Count==0 &&
                    opening.Workers.Workers.All(w=>w.TacticalTileId.HasValue && w.Occupation.HasValue &&
                        w.Activity is PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) &&
                    opening.Constructions.Projects.All(p=>p.IsActivated || p.Id==identity.GroundProjectId) &&
                    opening.ProductiveInfrastructure.Projects.All(p=>p.IsActivated || p.Id==identity.ProductiveProjectId))
                {
                    // Only the verified parked projects may be dormant.
                    // Exclude scopes containing the pledged endpoints or
                    // displaced pledged labor. No second funded commitment.
                    var alternate=Rotate(rows.Where(r=>SuefProvincialExpansionScope.From(r)!=funded &&
                        !_provider.Geography.Boards[r.Policy.Province].Contains(identity.Step.Origin.FineStrategicCellId) &&
                        !_provider.Geography.Boards[r.Policy.Province].Contains(identity.Step.Target.FineStrategicCellId) &&
                        !opening.Workers.Workers.Any(w=>w.Owner==r.Policy.Owner && w.CellId==r.Policy.Province &&
                            (w.Id==identity.Step.Worker || w.Id==identity.GroundBuilder))));
                    if(alternate is not null)
                    {
                        parked=carried with {Identity=identity,Execution=null};
                        chosen=alternate with {Permission=alternate.Permission with {Mode=SuefProvincialExpansionMode.Bare}};
                    }
                }
            }
        }
        else if(!explicitOrders)chosen=Rotate(rows);
        if(chosen is null)
        {
            var publication=Advance(steps,ground,work,services,local,productive,productiveWork,occupations,reassessActive,growth);
            return new(null,new(explicitOrders?SuefProvincialExpansionTurnStatus.ExplicitOrders:
                SuefProvincialExpansionTurnStatus.Disabled,publication,null),schedule);
        }
        var scope=SuefProvincialExpansionScope.From(chosen);
        var turn=AdvanceWithProvincialExpansionTurn(chosen.Policy,chosen.Permission,
            chosen.MaxCandidates,chosen.MaxEvaluations,chosen.MaxQuotes,chosen.MaxBuyerChecks,
            chosen.MaxOrigins,chosen.MaxPairs,chosen.MaxGraphLocations,steps,ground,work,services,local,
            productive,productiveWork,occupations,reassessActive,growth,chosen.InvestmentPolicy,
            chosen.InvestmentPlan,parked is null?schedule.Commitment:null,chosen.InvestmentSizes,
            allowDormantWork:parked is not null);
        var next=new SuefProvincialExpansionSchedule(
            turn.Status==SuefProvincialExpansionTurnStatus.Ranked?scope:schedule.LastReviewed,
            parked is not null?schedule.FundedScope:turn.Commitment is null?null:scope,
            parked is not null?parked with {Opening=turn.Publication}:turn.Commitment);
        return new(scope,turn,next);
    }

    // Shared admission gate for a complete funded review. Keep the
    // same authorization and cash reserve in both ranked and direct paths.
    private bool CanReviewFundedProvincialExpansion(SuefProvincialEconomicExpansionPolicy policy,
        SuefProvincialExpansionPermission permission,SuefProvincialInvestmentPolicy investmentPolicy,
        ulong logisticsMoneyMicro,ulong productiveMoneyMicro,int maxDetachedCloses)
    {
        var permissions=investmentPolicy.Provinces.ToArray();
        if(permissions.Any(p=>p is null || !_provider.Geography.Boards.ContainsKey(p.Province)) ||
            permissions.Select(p=>p.Province).Distinct().Count()!=permissions.Length)
            throw new ArgumentException("Require unique known investment provinces.");
        var local=permissions.SingleOrDefault(p=>p.Province==policy.Province);
        var reserve=GlobalArenaMoneyScale.FromMoneyMicro(investmentPolicy.MinimumCashReserveMoneyMicro);
        return permission.Mode==SuefProvincialExpansionMode.WithInvestments &&
            local is {AllowLogistics:true,AllowProductive:true} &&
            SuefProvincialEconomicExpansion.FitsInvestmentLimit(logisticsMoneyMicro,productiveMoneyMicro,
                local.MaxMoneyMicro,investmentPolicy.MaxMoneyMicro) &&
            Current.Treasury.Get(policy.Owner).CashScaled-reserve>=
                GlobalArenaMoneyScale.FromMoneyMicro(logisticsMoneyMicro)+GlobalArenaMoneyScale.FromMoneyMicro(productiveMoneyMicro) &&
            maxDetachedCloses>=5*policy.HorizonTurns;
    }

    // Host-facing single-close arbitration. Explicit native orders retain
    // precedence. Accepted funded commitments are resumed before any new
    // discovery, while a new investment may only be selected for the actual
    // preferred ranked candidate. Every returned turn publishes exactly one
    // authoritative native close.
    internal SuefProvincialExpansionTurn AdvanceWithProvincialExpansionTurn(
        SuefProvincialEconomicExpansionPolicy policy,SuefProvincialExpansionPermission permission,
        int maxCandidates,int maxEvaluations,int maxQuotes,long maxBuyerChecks,
        int maxOrigins,long maxPairs,long maxGraphLocations,
        IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null,
        SuefProvincialInvestmentPolicy? investmentPolicy=null,
        SuefProvincialExpansionInvestmentPlan? investmentPlan=null,
        SuefProvincialExpansionCommitment? commitment=null,
        SuefProvincialExpansionInvestmentSizes? investmentSizes=null,bool allowDormantWork=false)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(permission);
        ArgumentNullException.ThrowIfNull(commands);
        var opening=Current;
        var accepted=_previous;
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        var local=activityOrders?.ToArray()??Array.Empty<SuefLocalActivityOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var growth=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Opening changed during expansion order collection.");
        if(permission.Province!=policy.Province || !Enum.IsDefined(permission.Mode) ||
            investmentPolicy is not null && investmentPolicy.Owner!=policy.Owner)
            throw new ArgumentException("Require matching expansion permission and investment scope.");
        if(investmentPlan is {MaxDetachedCloses:<0})
            throw new ArgumentOutOfRangeException(nameof(investmentPlan));
        if(investmentSizes is {IsValid:false} ||
            investmentSizes is not null && (investmentPlan is not null || investmentPolicy is null))
            throw new ArgumentException("Require valid trial sizes with investment permission and no competing explicit plan.");
        if(allowDormantWork && (permission.Mode!=SuefProvincialExpansionMode.Bare || commitment is not null))
            throw new ArgumentException("Dormant expansion is a bare review without a second commitment.");
        if(commitment is not null)
        {
            if(!ReferenceEquals(commitment.Opening,accepted))
                throw new InvalidOperationException("Expansion commitment is not bound to the accepted opening.");
            if(commitment.Identity is { } identity)
                RequireProvincialExpansionIdentityScope(policy,identity,commitment.Opening);
            else if(commitment.Execution is { } priorExecution)
            {
                if(!_accepted.Any(p=>ReferenceEquals(p,priorExecution.Publication)))
                    throw new InvalidOperationException("Expansion commitment is not an accepted execution.");
                if(CaptureProvincialExpansionCommitmentIdentity(priorExecution) is { } captured)
                {
                    RequireProvincialExpansionIdentityScope(policy,captured,commitment.Opening);
                    commitment=commitment with {Identity=captured,Execution=null};
                }
            }
            else throw new InvalidOperationException("Missing expansion continuation identity.");
        }

        if(HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive))
        {
            var publication=Advance(steps,ground,work,services,local,productive,productiveWork,occupations,reassessActive,growth);
            return new(SuefProvincialExpansionTurnStatus.ExplicitOrders,publication,null,null,
                commitment is null?null:commitment with {Opening=publication});
        }

        if(permission.Mode==SuefProvincialExpansionMode.Manual)
        {
            var publication=Advance(steps);
            return new(SuefProvincialExpansionTurnStatus.Disabled,publication,null,null,
                commitment is null?null:commitment with {Opening=publication});
        }

        if(commitment is not null)
        {
            var continued=commitment.Identity is { } identity
                ?ContinueProvincialExpansionInvestment(identity,commitment.Opening)
                :ContinueProvincialExpansionInvestment(commitment.Execution!,commitment.Opening);
            if(continued.Status==SuefProvincialExpansionContinuationStatus.Advanced)
            {
                var publication=continued.Publication??throw new InvalidOperationException("Advanced expansion continuation did not publish.");
                return new(SuefProvincialExpansionTurnStatus.CommitmentAdvanced,publication,null,null,
                    commitment with {Opening=publication});
            }
            if(continued.Status==SuefProvincialExpansionContinuationStatus.Deferred)
            {
                var publication=Advance(Array.Empty<SuefFounderStep>());
                return new(SuefProvincialExpansionTurnStatus.CommitmentDeferred,publication,null,null,
                    commitment with {Opening=publication});
            }
            commitment=null;
        }

        if(accepted is null || accepted.Maintenance is null || _provider.TerritorialProduction is null ||
            !_provider.SettleExperimentalMaintenance || _provider.AutomaticIdleAllocation ||
            _provider.AutomaticMigration is not null || opening.EdgeTravels.Pending.Count!=0 ||
            !allowDormantWork && (opening.Constructions.Projects.Any(p=>!p.IsActivated) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)) ||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue || !w.Occupation.HasValue ||
                w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)) ||
            opening.HumanEfficiency is not {AppliesToProduction:true} nutrition ||
            nutrition.SourceCycle!=opening.Revision)
            return new(SuefProvincialExpansionTurnStatus.UnsupportedOpening,Advance(steps),null);

        var ranking=RankProvincialExpansion(policy,maxCandidates,maxEvaluations,maxQuotes,maxBuyerChecks,
            maxOrigins,maxPairs,maxGraphLocations,allowDormantWork);
        var barePreferred=ranking.Preferred;
        var trial=barePreferred??(permission.Mode==SuefProvincialExpansionMode.WithInvestments &&
            investmentPolicy is not null?ranking.InvestmentTrial:null);
        if(trial is not { } preferred)
            return new(SuefProvincialExpansionTurnStatus.Ranked,
                Advance(Array.Empty<SuefFounderStep>()),ranking);

        // Resolve at most one current candidate. A low-priority bare
        // candidate may enter a full funded comparison, never a bare
        // fallback when authorization, cash or close budget is missing.
        if(permission.Mode==SuefProvincialExpansionMode.WithInvestments && investmentSizes is { } sizes)
            investmentPlan=DiscoverProvincialExpansionInvestmentPlan(policy,preferred,sizes);
        if(barePreferred is null &&
            (investmentPolicy is null || investmentPlan is not { } trialPlan || trialPlan.Candidate!=preferred ||
             !CanReviewFundedProvincialExpansion(policy,permission,investmentPolicy,trialPlan.LogisticsMoneyMicro,
                 trialPlan.ProductiveMoneyMicro,trialPlan.MaxDetachedCloses)))
            return new(SuefProvincialExpansionTurnStatus.Ranked,
                Advance(Array.Empty<SuefFounderStep>()),ranking);
        if(permission.Mode==SuefProvincialExpansionMode.WithInvestments &&
            investmentPolicy is not null && investmentPlan is { } plan && plan.Candidate==preferred)
        {
            var automation=AdvanceWithPermittedProvincialExpansion(policy,permission,investmentPolicy,preferred,
                plan.Builder,plan.Target,plan.LogisticsMoneyMicro,plan.ProductiveMoneyMicro,plan.MaxDetachedCloses);
            if(automation.Investment is { } investment)
            {
                bool funded=investment.Strategy is SuefProvincialExpansionStrategy.Logistics or
                    SuefProvincialExpansionStrategy.Productive or SuefProvincialExpansionStrategy.Combined;
                var next=funded?new SuefProvincialExpansionCommitment(null,investment.Publication,
                    CaptureProvincialExpansionCommitmentIdentity(investment)):null;
                return new(SuefProvincialExpansionTurnStatus.Ranked,investment.Publication,ranking,automation,next);
            }
            if(automation.Bare is { } bare)
                return new(SuefProvincialExpansionTurnStatus.Ranked,bare.Publication,ranking,automation);
            return new(SuefProvincialExpansionTurnStatus.Ranked,
                Advance(Array.Empty<SuefFounderStep>()),ranking,automation);
        }

        // A promising advisory score is not a native profit guarantee.
        // For a bare review, permit one runner-up when the first fails.
        // Both trials stay detached; never publish a rejected trial or
        // consume a second live turn. At most 4*horizon detached closes.
        var candidates=ranking.Alternatives
            .Where(r=>r.Status==SuefProvincialExpansionScreenStatus.Promising)
            .Take(permission.Mode==SuefProvincialExpansionMode.Bare && !allowDormantWork?2:1)
            .Select(r=>r.Candidate.Step).ToArray();
        var comparisons=new List<SuefColonizationComparison>(candidates.Length);
        SuefColonizationComparison? winner=null;
        foreach(var candidate in candidates)
        {
            RequireProvincialExpansionCandidate(policy,candidate);
            var comparison=CompareAdjacentColonization(candidate,policy.HorizonTurns);
            comparisons.Add(comparison);
            if(SuefProvincialEconomicExpansion.NativeStatus(comparison,policy.MarginScaled)
                !=SuefProvincialEconomicExpansionStatus.Submitted)continue;
            winner=comparison;
            break;
        }
        var close=Advance(winner is null?Array.Empty<SuefFounderStep>():new[]{winner.Step});
        var expected=winner is null?comparisons[0].Stay.Turns[0].Hash:winner.Expand.Turns[0].Hash;
        if(close.Hash!=expected)
            throw new InvalidOperationException("Provincial expansion publication diverged from matched native evidence.");
        return new(SuefProvincialExpansionTurnStatus.Ranked,close,ranking)
        {BareComparisons=comparisons.AsReadOnly()};
    }

    // Deterministic local discovery for a single ranked candidate. Use
    // the actual retained resident and the colonist's existing activity;
    // do not infer a different occupation, hidden asset or trial size.
    internal SuefProvincialExpansionInvestmentPlan? DiscoverProvincialExpansionInvestmentPlan(
        SuefProvincialEconomicExpansionPolicy policy,SuefFounderStep candidate,
        SuefProvincialExpansionInvestmentSizes sizes)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        if(!sizes.IsValid)throw new ArgumentException("Require positive trial sizes and nonnegative close budget.");
        RequireProvincialExpansionCandidate(policy,candidate);
        var opening=Current;
        if(_provider.PrimaryProduction is not { } primary ||
            _provider.Policy.ConstructionMoneyMicroPerWholeWork is null)
            return null;
        var worker=opening.Workers.Workers.Single(w=>w.Id==candidate.Worker);
        if(worker.Occupation is not { } occupation)return null;
        var target=FoundationTerritorialProductionPolicy.Target(candidate.Target,occupation,worker.Commodity);
        if(target.Mineral.HasValue || !primary.SupportsTarget(target) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>p.Target==target) ||
            !_physical.Knowledge(candidate.Owner).KnownTiles.Contains(target.Node))
            return null;
        var edge=_physical.RequireKnownTimedEdge(candidate);
        if(!_physical.IsKnownConstructionSite(candidate.Owner,edge,candidate.Origin) ||
            opening.Constructions.Projects.Any(p=>p.Edge==edge && !p.SuefRiverBank.HasValue))
            return null;
        var builder=opening.Workers.Workers.Where(w=>w.Owner==candidate.Owner &&
            w.Id!=candidate.Worker && w.TacticalTileId==candidate.Origin &&
            w.Activity is PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)
            .OrderBy(w=>w.Id.Value).FirstOrDefault();
        if(builder is null)return null;
        return new(candidate,builder.Id,target,sizes.LogisticsMoneyMicro,sizes.ProductiveMoneyMicro,sizes.MaxDetachedCloses);
    }

    // Permission-aware entry point. Manual commitments are handled by
    // the host; no turn is consumed here when automation is disabled.
    internal SuefProvincialExpansionAutomationReceipt AdvanceWithPermittedProvincialExpansion(
        SuefProvincialEconomicExpansionPolicy policy,SuefProvincialExpansionPermission permission,
        SuefProvincialInvestmentPolicy investmentPolicy,SuefFounderStep candidate,
        PhysicalWorkerId builder,FoundationProductiveTarget target,
        ulong logisticsMoneyMicro,ulong productiveMoneyMicro,int maxDetachedCloses,
        bool manualCommitmentsPending=false)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(permission);
        ArgumentNullException.ThrowIfNull(investmentPolicy);
        if(permission.Province!=policy.Province || investmentPolicy.Owner!=policy.Owner ||
            !Enum.IsDefined(permission.Mode))
            throw new ArgumentException("Require matching expansion and investment scopes.");
        if(manualCommitmentsPending || permission.Mode==SuefProvincialExpansionMode.Manual)
            return new(SuefProvincialExpansionAutomationStatus.Deferred,null,null);
        RequireProvincialExpansionCandidate(policy,candidate);
        if(maxDetachedCloses<0)throw new ArgumentOutOfRangeException(nameof(maxDetachedCloses));
        // Existing investment permission contracts are the sole expenditure
        // limits. Their resident-only draft cannot reserve an empty
        // destination; the native expansion comparison validates that site.
        var reserve=GlobalArenaMoneyScale.FromMoneyMicro(investmentPolicy.MinimumCashReserveMoneyMicro);
        if(CanReviewFundedProvincialExpansion(policy,permission,investmentPolicy,
            logisticsMoneyMicro,productiveMoneyMicro,maxDetachedCloses))
            return new(SuefProvincialExpansionAutomationStatus.InvestmentReviewed,null,
                AdvanceWithProvincialExpansionInvestment(policy,candidate,builder,target,
                    logisticsMoneyMicro,productiveMoneyMicro,reserve,maxDetachedCloses));
        if(maxDetachedCloses<2*policy.HorizonTurns)
            return new(SuefProvincialExpansionAutomationStatus.BudgetLimited,null,null);
        return new(SuefProvincialExpansionAutomationStatus.BareReviewed,
            AdvanceWithScreenedProvincialEconomicExpansion(policy,candidate),null);
    }

    // Continue only the projects actually funded by the accepted first close.
    // The caller retains this receipt; no new funding or hidden persistent state.
    internal SuefProvincialExpansionContinuation ContinueProvincialExpansionInvestment(
        SuefProvincialExpansionInvestmentExecution execution,
        SuefFirstEconomicPublication expectedOpening,
        bool manualCommitmentsPending=false)
    {
        var plan=PrepareProvincialExpansionContinuation(execution,expectedOpening,manualCommitmentsPending);
        if(plan.Status==SuefProvincialExpansionContinuationPlanStatus.Deferred)
            return new(SuefProvincialExpansionContinuationStatus.Deferred,null);
        if(plan.Status==SuefProvincialExpansionContinuationPlanStatus.Complete)
            return new(SuefProvincialExpansionContinuationStatus.Complete,null);
        return new(SuefProvincialExpansionContinuationStatus.Advanced,
            Advance(Array.Empty<SuefFounderStep>(),construction:plan.Ground,productiveConstruction:plan.Productive));
    }

    // Derive labor without publishing: a collective turn coordinator can
    // arbitrate these assignments before its single authoritative close.
    internal SuefProvincialExpansionContinuationPlan PrepareProvincialExpansionContinuation(
        SuefProvincialExpansionInvestmentExecution execution,
        SuefFirstEconomicPublication expectedOpening,
        bool manualCommitmentsPending=false)
    {
        ArgumentNullException.ThrowIfNull(execution);
        RequireExpansionContinuationOpening(expectedOpening);
        if(!_accepted.Any(p=>ReferenceEquals(p,execution.Publication)))
            throw new InvalidOperationException("Require accepted expansion execution.");
        if(manualCommitmentsPending)
            return SuefProvincialExpansionContinuationPlan.WithoutWork(SuefProvincialExpansionContinuationPlanStatus.Deferred);
        var identity=CaptureProvincialExpansionCommitmentIdentity(execution);
        return identity is null
            ?SuefProvincialExpansionContinuationPlan.WithoutWork(SuefProvincialExpansionContinuationPlanStatus.Complete)
            :PrepareProvincialExpansionContinuation(identity,expectedOpening);
    }

    internal SuefProvincialExpansionContinuation ContinueProvincialExpansionInvestment(
        SuefProvincialExpansionCommitmentIdentity identity,SuefFirstEconomicPublication expectedOpening)
    {
        var plan=PrepareProvincialExpansionContinuation(identity,expectedOpening);
        return plan.Status switch
        {
            SuefProvincialExpansionContinuationPlanStatus.Deferred=>new(SuefProvincialExpansionContinuationStatus.Deferred,null),
            SuefProvincialExpansionContinuationPlanStatus.Complete=>new(SuefProvincialExpansionContinuationStatus.Complete,null),
            _=>new(SuefProvincialExpansionContinuationStatus.Advanced,
                Advance(Array.Empty<SuefFounderStep>(),construction:plan.Ground,productiveConstruction:plan.Productive))
        };
    }

    private void RequireExpansionContinuationOpening(SuefFirstEconomicPublication expectedOpening)
    {
        if(!ReferenceEquals(expectedOpening,_previous) || !ReferenceEquals(expectedOpening.State,Current))
            throw new InvalidOperationException("Require current accepted expansion opening.");
    }

    internal SuefProvincialExpansionCommitmentIdentity? CaptureProvincialExpansionCommitmentIdentity(
        SuefProvincialExpansionInvestmentExecution execution)
    {
        ArgumentNullException.ThrowIfNull(execution);
        if(!_accepted.Any(p=>ReferenceEquals(p,execution.Publication)))
            throw new InvalidOperationException("Require accepted expansion execution.");
        if(execution.Review.Comparison is not { } c ||
            execution.Strategy is SuefProvincialExpansionStrategy.Stay or SuefProvincialExpansionStrategy.Bare)
            return null;
        var step=c.Bare.Step;
        bool ground=execution.Strategy is SuefProvincialExpansionStrategy.Logistics or SuefProvincialExpansionStrategy.Combined;
        bool productive=execution.Strategy is SuefProvincialExpansionStrategy.Productive or SuefProvincialExpansionStrategy.Combined;
        var state=execution.Publication.State;
        ulong? groundId=ground?state.Constructions.Projects.Single(p=>
            p.Edge==c.Logistics.Funding.Edge && p.Investor==step.Owner && !p.SuefRiverBank.HasValue).Id:null;
        ulong? productiveId=productive?state.ProductiveInfrastructure.Projects.Single(p=>
            p.Target==c.Productive.Funding.Target && p.Investor==step.Owner).Id:null;
        return new(execution.Publication.Hash,step,ground?c.Logistics.Builder:null,groundId,productiveId);
    }

    // Resolve against replayed accepted history, not object identity from a
    // detached forecast. Validate the actual first-close funding witness and
    // source census before any labor can be submitted.
    internal SuefProvincialExpansionContinuationPlan PrepareProvincialExpansionContinuation(
        SuefProvincialExpansionCommitmentIdentity identity,SuefFirstEconomicPublication expectedOpening)
    {
        ArgumentNullException.ThrowIfNull(identity);
        RequireExpansionContinuationOpening(expectedOpening);
        int index=_accepted.FindIndex(p=>p.Hash==identity.FundingHash);
        if(index<0 || (!identity.GroundProjectId.HasValue && !identity.ProductiveProjectId.HasValue) ||
            identity.GroundProjectId.HasValue!=identity.GroundBuilder.HasValue)
            throw new InvalidOperationException("Invalid expansion funding identity.");
        var publication=_accepted[index];
        var source=index==0?_opening.Current:_accepted[index-1].State;
        var step=identity.Step;
        if(!publication.Witness.Commands.Contains(step) ||
            !source.Workers.Workers.Any(w=>w.Id==step.Worker && w.Owner==step.Owner &&
                w.TacticalTileId==step.Origin))
            throw new InvalidOperationException("Expansion identity does not match accepted movement.");
        var groundWork=new List<FoundationConstructionWorkerAssignment>();
        var productiveWork=new List<FoundationProductiveWorkerAssignment>();
        bool pendingWork=false,deferred=false;
        if(identity.GroundProjectId is { } groundId && identity.GroundBuilder is { } builderId)
        {
            var funded=publication.State.Constructions.Projects.SingleOrDefault(p=>p.Id==groundId);
            var project=Current.Constructions.Projects.SingleOrDefault(p=>p.Id==groundId);
            var crossing=KnownGroundCrossings(step.Owner).Any(c=>funded is not null && c.Edge==funded.Edge &&
                (c.A==step.Origin && c.B==step.Target || c.B==step.Origin && c.A==step.Target));
            if(funded is null || project is null || funded.Investor!=step.Owner || funded.SuefRiverBank.HasValue ||
                !crossing || source.Constructions.Projects.Any(p=>p.Id==groundId) ||
                !publication.Witness.Funding.Any(o=>o.Investor==step.Owner && o.Edge==funded.Edge &&
                    !o.RiverBank.HasValue && o.MoneyMicro==funded.FundedMoneyMicro) ||
                !source.Workers.Workers.Any(w=>w.Id==builderId && w.Id!=step.Worker &&
                    w.Owner==step.Owner && w.TacticalTileId==step.Origin &&
                    w.Activity is PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) ||
                project.Edge!=funded.Edge || project.Investor!=funded.Investor ||
                project.FundedMoneyMicro!=funded.FundedMoneyMicro)
                throw new InvalidOperationException("Expansion ground commitment changed.");
            if(!project.IsActivated)
            {
                pendingWork=true;
                var builder=Current.Workers.Workers.SingleOrDefault(w=>w.Id==builderId);
                if(builder is null || builder.Owner!=step.Owner || builder.TacticalTileId!=step.Origin ||
                    builder.Activity==PhysicalWorkerActivity.Traveling)
                    deferred=true;
                else groundWork.Add(new(builderId,project.Id));
            }
        }
        if(identity.ProductiveProjectId is { } productiveId)
        {
            var funded=publication.State.ProductiveInfrastructure.Projects.SingleOrDefault(p=>p.Id==productiveId);
            var project=Current.ProductiveInfrastructure.Projects.SingleOrDefault(p=>p.Id==productiveId);
            if(funded is null || project is null || funded.Investor!=step.Owner || funded.Target.Node!=step.Target ||
                source.ProductiveInfrastructure.Projects.Any(p=>p.Id==productiveId) ||
                !publication.Witness.ProductiveFunding.Any(o=>o.Investor==step.Owner &&
                    o.Target==funded.Target && o.MoneyMicro==funded.FundedMoneyMicro) ||
                project.Target!=funded.Target || project.Investor!=funded.Investor ||
                project.FundedMoneyMicro!=funded.FundedMoneyMicro)
                throw new InvalidOperationException("Expansion productive commitment changed.");
            if(!project.IsActivated)
            {
                pendingWork=true;
                var worker=Current.Workers.Workers.SingleOrDefault(w=>w.Id==step.Worker);
                if(worker is null || worker.Owner!=step.Owner)deferred=true;
                else
                {
                    var journey=Current.EdgeTravels.Pending.SingleOrDefault(p=>p.Worker==step.Worker);
                    if(journey is not null)
                    {
                        if(journey.Destination!=step.Target)deferred=true;
                        else if(journey.RemainingMicro<1_000_000UL)
                            productiveWork.Add(new(step.Worker,project.Id));
                    }
                    else if(worker.TacticalTileId==step.Target)
                        productiveWork.Add(new(step.Worker,project.Id));
                    else deferred=true;
                }
            }
        }
        // Validate both funded identities even when one worker is unavailable.
        // A paused commitment must not hide a corrupted second project.
        if(deferred)return SuefProvincialExpansionContinuationPlan.WithoutWork(SuefProvincialExpansionContinuationPlanStatus.Deferred);
        if(!pendingWork)return SuefProvincialExpansionContinuationPlan.WithoutWork(SuefProvincialExpansionContinuationPlanStatus.Complete);
        return new(SuefProvincialExpansionContinuationPlanStatus.Ready,
            Array.AsReadOnly(groundWork.ToArray()),Array.AsReadOnly(productiveWork.ToArray()));
    }

    // Five matched alternatives with one shared baseline pair. Combined
    // funding must fit the same opening treasury, not two separate budgets.
    internal SuefColonizationCombinedComparison CompareAdjacentColonizationWithCombined(
        SuefFounderStep step,PhysicalWorkerId builder,FoundationProductiveTarget target,
        ulong logisticsMoneyMicro,ulong productiveMoneyMicro,int turns,
        System.Numerics.BigInteger minimumCashScaled)
    {
        if(turns is <1 or >8 || logisticsMoneyMicro==0UL || productiveMoneyMicro==0UL ||
            minimumCashScaled.Sign<0 || !target.IsValid || target.Node!=step.Target || target.Mineral.HasValue)
            throw new ArgumentException("Require bounded horizon, two positive investments, reserve and basic destination target.");
        var opening=Current;
        if(_previous is null || !ReferenceEquals(_previous.State,opening) ||
            _provider.PrimaryProduction is not { } primary ||
            _provider.Policy.ConstructionMoneyMicroPerWholeWork is not { } rate)
            throw new InvalidOperationException("Combined scenario requires accepted opening and construction policy.");
        var resident=opening.Workers.Workers.SingleOrDefault(w=>w.Id==builder);
        if(builder==step.Worker || resident is null || resident.Owner!=step.Owner ||
            resident.TacticalTileId!=step.Origin ||
            resident.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other))
            throw new ArgumentException("Require a separate own stationary source builder.");
        var crossing=_physical.QuoteTimedStep(step,includeLegacyEffort:!_time.PhysicalGroundEffort);
        var edge=crossing.Edge;
        if(!_physical.IsKnownConstructionSite(step.Owner,edge,step.Origin) ||
            opening.Constructions.Projects.Any(p=>p.Edge==edge && !p.SuefRiverBank.HasValue) ||
            !_physical.Knowledge(step.Owner).KnownTiles.Contains(target.Node) ||
            !primary.SupportsTarget(target) || opening.ProductiveInfrastructure.Projects.Any(p=>p.Target==target))
            throw new ArgumentException("Require known available ground edge and viable basic destination target.");
        var total=GlobalArenaMoneyScale.FromMoneyMicro(logisticsMoneyMicro)+
            GlobalArenaMoneyScale.FromMoneyMicro(productiveMoneyMicro);
        if(opening.Treasury.Get(step.Owner).CashScaled-minimumCashScaled<total)
            throw new InvalidOperationException("Combined investments exceed shared spendable opening cash.");
        var ground=new SuefEdgeFundingOrder(step.Owner,edge,logisticsMoneyMicro);
        var productive=new SuefProductiveFundingOrder(step.Owner,target,productiveMoneyMicro);
        ulong groundWork=FoundationConstructionWorkPolicy.RequiredWorkMicro(logisticsMoneyMicro,rate);
        ulong productiveWork=FoundationConstructionWorkPolicy.RequiredWorkMicro(productiveMoneyMicro,rate);
        ulong groundId=opening.Constructions.Projects.Count==0?1UL:
            checked(opening.Constructions.Projects.Max(p=>p.Id)+1UL);
        ulong productiveId=opening.ProductiveInfrastructure.Projects.Count==0?1UL:
            checked(opening.ProductiveInfrastructure.Projects[^1].Id+1UL);
        var before=_previous.Hash;
        var bare=CompareAdjacentColonization(step,turns);
        var logistics=new SuefColonizationLogisticsComparison(bare,ground,builder,groundWork,
            SuefColonizationLogisticsComparison.Run(new SuefConsecutiveEconomicSession(this),step,builder,
                ground,groundId,groundWork,turns));
        var production=new SuefColonizationProductiveComparison(bare,productive,productiveWork,
            SuefColonizationProductiveComparison.Run(new SuefConsecutiveEconomicSession(this),step,productive,
                productiveId,productiveWork,bare.CrossingDurationMicro,turns));
        var combined=SuefColonizationCombinedComparison.Run(new SuefConsecutiveEconomicSession(this),
            step,builder,ground,productive,groundId,productiveId,groundWork,productiveWork,
            bare.CrossingDurationMicro,turns);
        if(!ReferenceEquals(Current,opening) || _previous.Hash!=before)
            throw new InvalidOperationException("Detached combined comparison changed the source opening.");
        return new(logistics,production,combined);
    }

    // One candidate, bounded conditional trajectory. No fork, path search, global
    // market or new orders. The native scope and fixed-rate quote are
    // checked before any destination production estimate.
    internal SuefAdjacentColonizationEstimate EstimateAdjacentColonizationFirstClose(
        SuefFounderStep step,long maxSearchComparisons)=>
        EstimateAdjacentColonizationTrajectory(step,1,maxSearchComparisons).FirstClose();

    internal SuefAdjacentColonizationTrajectory EstimateAdjacentColonizationTrajectory(
        SuefFounderStep step,int turns,long maxSearchComparisons)=>
        EstimateAdjacentColonizationCore(step,turns,maxSearchComparisons,null,0UL,System.Numerics.BigInteger.Zero);

    internal SuefAdjacentColonizationTrajectory EstimateAdjacentColonizationWithLogistics(
        SuefFounderStep step,PhysicalWorkerId builder,ulong moneyMicro,int turns,long maxSearchComparisons,
        System.Numerics.BigInteger minimumCashScaled)
    {
        if(moneyMicro==0UL || minimumCashScaled.Sign<0 || builder==step.Worker)
            throw new ArgumentException("Require positive investment, nonnegative reserve and separate builder.");
        return EstimateAdjacentColonizationCore(step,turns,maxSearchComparisons,builder,moneyMicro,minimumCashScaled);
    }

    internal SuefAdjacentColonizationTrajectory EstimateAdjacentColonizationWithProductive(
        SuefFounderStep step,FoundationProductiveTarget target,ulong moneyMicro,int turns,long maxSearchComparisons,
        System.Numerics.BigInteger minimumCashScaled)
    {
        if(moneyMicro==0UL || minimumCashScaled.Sign<0 || !target.IsValid ||
            target.Node!=step.Target || target.Mineral.HasValue)
            throw new ArgumentException("Require positive investment, nonnegative reserve and basic destination target.");
        return EstimateAdjacentColonizationCore(step,turns,maxSearchComparisons,null,0UL,minimumCashScaled,target,moneyMicro);
    }

    internal SuefAdjacentColonizationTrajectory EstimateAdjacentColonizationWithCombined(
        SuefFounderStep step,PhysicalWorkerId builder,FoundationProductiveTarget target,ulong logisticsMoneyMicro,
        ulong productiveMoneyMicro,int turns,long maxSearchComparisons,System.Numerics.BigInteger minimumCashScaled,
        long maxAllocationEvaluations=0L,long maxSequentialLots=0L)
    {
        if(maxSequentialLots<0L) throw new ArgumentOutOfRangeException(nameof(maxSequentialLots));
        if(maxAllocationEvaluations<0L) throw new ArgumentOutOfRangeException(nameof(maxAllocationEvaluations));
        if(logisticsMoneyMicro==0UL || productiveMoneyMicro==0UL || minimumCashScaled.Sign<0 ||
            builder==step.Worker || !target.IsValid || target.Node!=step.Target || target.Mineral.HasValue)
            throw new ArgumentException("Require separate builder, known basic destination target and two positive investments.");
        return EstimateAdjacentColonizationCore(step,turns,maxSearchComparisons,builder,logisticsMoneyMicro,
            minimumCashScaled,target,productiveMoneyMicro,maxAllocationEvaluations,maxSequentialLots);
    }

    private SuefAdjacentColonizationTrajectory EstimateAdjacentColonizationCore(
        SuefFounderStep step,int turns,long maxSearchComparisons,PhysicalWorkerId? builder,
        ulong moneyMicro,System.Numerics.BigInteger minimumCashScaled,FoundationProductiveTarget? target=null,ulong productiveMoneyMicro=0UL,long maxAllocationEvaluations=0L,long maxSequentialLots=0L)
    {
        if(turns is <1 or >8) throw new ArgumentOutOfRangeException(nameof(turns));
        if(maxSearchComparisons<=0L) throw new ArgumentOutOfRangeException(nameof(maxSearchComparisons));
        var opening=Current;
        var previous=_previous;
        var provider=_provider;
        if(provider.TerritorialProduction is not null)
            return SuefAdjacentColonizationTrajectory.Missing(SuefAdjacentEstimateEvidence.UnsupportedScope);
        if(previous is null || !ReferenceEquals(previous.State,opening))
            return SuefAdjacentColonizationTrajectory.Missing(SuefAdjacentEstimateEvidence.NoAcceptedClose);
        var worker=opening.Workers.Workers.SingleOrDefault(w=>w.Id==step.Worker);
        if(worker is null || worker.Owner!=step.Owner || worker.TacticalTileId!=step.Origin ||
            worker.Activity!=PhysicalWorkerActivity.Producing)
            throw new ArgumentException("Require own stationary source producer.");
        var crossing=_physical.QuoteTimedStep(step,includeLegacyEffort:!_time.PhysicalGroundEffort);
        if(provider.PrimaryProduction is not { } primary || provider.InventoryDemand is null ||
            !provider.SettleExperimentalMaintenance || provider.AutomaticMigration is not null ||
            opening.HumanEfficiency is not {AppliesToProduction:true} ||
            opening.EdgeTravels.Pending.Count!=0 || worker.Commodity.Value>8U)
            return SuefAdjacentColonizationTrajectory.Missing(SuefAdjacentEstimateEvidence.UnsupportedScope);
        var residents=opening.Workers.Workers.Where(w=>w.Owner==step.Owner).OrderBy(w=>w.Id.Value).ToArray();
        var ids=residents.Select(w=>w.Id).ToHashSet();
        var topology=provider.Geography.Surface.Source.World.PhysicalTopology;
        bool TouchesEndpoint(PhysicalTacticalEdgeId edge)=>topology.Edges[checked((int)edge.FineStrategicEdgeId.Value-1)]
            .IncidentCellIds.Any(n=>n==step.Origin.FineStrategicCellId || n==step.Target.FineStrategicCellId);
        if(residents.Length<2 || residents.Any(w=>w.TacticalTileId!=step.Origin ||
                w.Activity!=PhysicalWorkerActivity.Producing || w.Occupation!=SuefLocalGrowthSurplus.Role(w.Commodity)) ||
            opening.Workers.Workers.Any(w=>w.TacticalTileId==step.Target ||
                (w.Owner!=step.Owner && w.TacticalTileId==step.Origin)) ||
            opening.Constructions.Projects.Any(p=>p.Investor==step.Owner || TouchesEndpoint(p.Edge)) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>p.Investor==step.Owner ||
                p.Target.Node==step.Origin || p.Target.Node==step.Target) ||
            previous.Witness.Lines.Any(l=>(l.Seller==step.Owner || l.Buyer==step.Owner ||
                l.SourceTile==step.Origin || l.BuyerTile==step.Origin ||
                l.SourceTile==step.Target || l.BuyerTile==step.Target) &&
                (l.Seller!=step.Owner || l.Buyer!=step.Owner || l.SourceTile!=step.Origin ||
                    l.BuyerTile!=step.Origin || !l.PhysicalFreightScaled.IsZero || !l.ExternalTollsScaled.IsZero)) ||
            previous.Witness.Demand.Any(d=>(d.Tile==step.Origin || d.Tile==step.Target) && d.Owner!=step.Owner) ||
            previous.Witness.Timeline.Any(s=>(s.Node==step.Origin || s.Node==step.Target) && !ids.Contains(s.Worker)) ||
            previous.Maintenance is null ||
            previous.Maintenance.Buckets.Any(b=>(b.Owner==step.Owner || b.Node==step.Origin || b.Node==step.Target) &&
                b.Shares.Any(s=>!s.Asset.Worker.HasValue)))
            return SuefAdjacentColonizationTrajectory.Missing(SuefAdjacentEstimateEvidence.UnsupportedScope);
        var slices=previous.Witness.Timeline.ToLookup(s=>s.Worker);
        if(residents.Any(w=>!slices[w.Id].Any() || slices[w.Id].Any(s=>s.Node!=step.Origin ||
            s.Activity!=PhysicalWorkerActivity.Producing) ||
            slices[w.Id].Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro))!=1_000_000UL))
            return SuefAdjacentColonizationTrajectory.Missing(SuefAdjacentEstimateEvidence.UnsupportedScope);
        var items=_settlement.Demand.Commodities.OrderBy(i=>i.Value).ToArray();
        if(items.Length is not (8 or 20) || items.Any(i=>_policy.Cargo.CargoMicro(i,1_000_000UL)==0UL || _policy.Cargo.CargoMicro(i,1_000_000UL)%1_000_000UL!=0UL))
            return SuefAdjacentColonizationTrajectory.Missing(SuefAdjacentEstimateEvidence.UnsupportedScope);
        long bound=checked((builder.HasValue && target.HasValue?5L:builder.HasValue || target.HasValue?3L:2L)*turns*items.Length*SuefTwoNodeCommodityEstimator.MaxComparisonsPerCommodity);
        if(bound>maxSearchComparisons)
            return SuefAdjacentColonizationTrajectory.Missing(SuefAdjacentEstimateEvidence.WorkBudgetExceeded);
        long sequentialLotBound=0L;
        if(maxSequentialLots>0L)
        {
            if(!builder.HasValue || !target.HasValue)
                return SuefAdjacentColonizationTrajectory.Missing(SuefAdjacentEstimateEvidence.UnsupportedScope);
            sequentialLotBound=checked(5L*turns*items.Length*SuefTwoNodeSequentialMarket.MaxLotsPerCommodity);
            if(sequentialLotBound>maxSequentialLots)
                return SuefAdjacentColonizationTrajectory.Missing(SuefAdjacentEstimateEvidence.WorkBudgetExceeded);
        }
        bool allocationShadow=maxAllocationEvaluations>0L;
        long allocationBound=0L;
        if(allocationShadow)
        {
            if(!builder.HasValue || !target.HasValue || residents.Any(w=>w.Commodity.Value>8U) ||
                !Enumerable.Range(1,8).All(i=>items.Contains(new CommodityId((uint)i))))
                return SuefAdjacentColonizationTrajectory.Missing(SuefAdjacentEstimateEvidence.UnsupportedScope);
            allocationBound=SuefAdjacentAllocationShadow.RequiredEvaluations(residents.Length,turns);
            if(allocationBound>maxAllocationEvaluations)
                return SuefAdjacentColonizationTrajectory.Missing(SuefAdjacentEstimateEvidence.WorkBudgetExceeded);
        }
        var intensity=new Dictionary<CommodityId,ulong>();
        foreach(var item in items)
        {
            var values=Enum.GetValues<FoundationPhysicalDemandProfile>()
                .Select(p=>_settlement.Demand.IntensityMicroPerWorker(p,item)).Distinct().ToArray();
            if(values.Length!=1 || values[0]==0UL)
                return SuefAdjacentColonizationTrajectory.Missing(SuefAdjacentEstimateEvidence.UnsupportedScope);
            intensity.Add(item,values[0]);
        }
        // Same frozen direct natural ground quote and historical additive
        // congestion/consolidation terms as the native ground provider.
        // Does not discover alternative aquatic or indirect land routes.
        var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,
            crossing.Edge.FineStrategicEdgeId.Value);
        var key=FoundationUniversalUseConsolidationPreview.Finite(resource);
        var history=previous.Economic.History;
        ulong free=checked(2UL*FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(
            provider.NaturalStock(crossing.Edge)));
        uint residual=history.ReadResiduals().GetValueOrDefault(key,FoundationGroundUseConsolidationPreview.ShareScale);
        ulong surcharge=history.ReadSurcharges().GetValueOrDefault(resource).Forward;
        ulong rate=checked(FoundationUniversalUseConsolidationPreview.Quote(key.Kind,free,_policy.PenaltyMicro,residual)+surcharge);
        if((builder.HasValue || target.HasValue) && opening.Treasury.Get(step.Owner).CashScaled-minimumCashScaled<
            GlobalArenaMoneyScale.FromMoneyMicro(moneyMicro)+GlobalArenaMoneyScale.FromMoneyMicro(productiveMoneyMicro))
            return SuefAdjacentColonizationTrajectory.Missing(SuefAdjacentEstimateEvidence.InsufficientCash);
        SuefAdjacentLogisticsPlan? plan=null;
        if(builder is { } b)
        {
            if(!residents.Any(w=>w.Id==b) || !_physical.IsKnownConstructionSite(step.Owner,crossing.Edge,step.Origin))
                throw new ArgumentException("Require own retained source builder and known construction site.");
            if(items.Length!=20 || provider.Policy.ConstructionMoneyMicroPerWholeWork is not { } workRate)
                return SuefAdjacentColonizationTrajectory.Missing(SuefAdjacentEstimateEvidence.UnsupportedScope);
            plan=new(b,step.Owner,crossing.Edge,step.Origin,step.Target,moneyMicro,
                FoundationConstructionWorkPolicy.RequiredWorkMicro(moneyMicro,workRate),provider.NaturalStock(crossing.Edge),
                _policy.PenaltyMicro,residual,surcharge,provider.InventoryDemand!,provider.CapitalLossPreviewPolicy);
        }
        SuefAdjacentProductivePlan? productivePlan=null;
        if(target is { } t)
        {
            if(!_physical.Knowledge(step.Owner).KnownTiles.Contains(t.Node) || !primary.SupportsTarget(t))
                throw new ArgumentException("Require known viable destination target.");
            if(items.Length!=20 || provider.Policy.ConstructionMoneyMicroPerWholeWork is not { } productiveWorkRate)
                return SuefAdjacentColonizationTrajectory.Missing(SuefAdjacentEstimateEvidence.UnsupportedScope);
            ulong reference=primary.CapitalReferences().Single(r=>r.Activity==t.Activity && !r.Mineral.HasValue).ConstructionMoneyMicro;
            productivePlan=new(step.Owner,t,productiveMoneyMicro,FoundationConstructionWorkPolicy.RequiredWorkMicro(productiveMoneyMicro,productiveWorkRate),
                reference,provider.InventoryDemand!,provider.CapitalLossPreviewPolicy);
        }
        uint tax=_settlement.TaxRates.Single(t=>t.Civilization==step.Owner).GrossRevenueBasisPoints;
        ulong duration=_time.DurationMicro(crossing,_provider);
        var estimate=SuefAdjacentColonizationTrajectory.Project(opening,primary,residents,step,items,intensity,
            duration,rate,tax,bound,turns,plan,productivePlan,allocationShadow,allocationBound,sequentialLotBound,
            items.ToDictionary(i=>i,i=>_policy.Cargo.CargoMicro(i,1_000_000UL)/1_000_000UL));
        if(!ReferenceEquals(Current,opening) || !ReferenceEquals(_previous,previous))
            throw new InvalidOperationException("Estimate changed accepted opening.");
        return estimate;
    }

    internal void WriteOpening(Stream destination) =>
        SuefExplorationReplayArchive.Write(destination,_opening);

    internal byte[] PolicyDigest() =>
        SuefEconomicReplayArchive.PolicyDigest(_time,_openingProvider,_settlement,_policy,_tileSpecialization is not null,TileProductivity);

    // Trusted two-market laboratory quote. Only the actual known crossing,
    // no route discovery, movement, or alternate maritime path forecast.
    internal ulong TerritorialDirectRate(SuefFounderStep step)
    {
        if(_previous is null || _provider.TerritorialProduction is null ||
            !ReferenceEquals(_previous.State,Current) || Current.Constructions.Projects.Count!=0)
            throw new InvalidOperationException("Require accepted territorial opening without construction.");
        var crossing=_physical.QuoteTimedStep(step,includeLegacyEffort:!_time.PhysicalGroundEffort);
        var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,
            crossing.Edge.FineStrategicEdgeId.Value);
        var key=FoundationUniversalUseConsolidationPreview.Finite(resource);
        var history=_previous.Economic.History;
        ulong free=checked(2UL*FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(
            _provider.NaturalStock(crossing.Edge)));
        uint residual=history.ReadResiduals().GetValueOrDefault(key,FoundationGroundUseConsolidationPreview.ShareScale);
        var surcharge=history.ReadSurcharges().GetValueOrDefault(resource);
        if(surcharge.Forward!=surcharge.Reverse)
            throw new InvalidOperationException("Two-node estimate requires symmetric ground surcharge.");
        return checked(FoundationUniversalUseConsolidationPreview.Quote(key.Kind,free,_policy.PenaltyMicro,residual)+surcharge.Forward);
    }

    // Capture the exact native next-opening logistics, without executing
    // economic allocation or evolving history. Bound to this publication.
    internal SuefTerritorialPathMatrix CaptureTerritorialPaths(CivilizationId owner,
        int maxOrigins,long maxPairs,int maxGraphLocations)
    {
        var state=Current;
        var prior=_previous;
        if(prior is null || !ReferenceEquals(prior.State,state) ||
            (_provider.TerritorialProduction is null && !TileProductivity) ||
            state.Civilizations.Civilizations.Count!=1 || !state.Civilizations.Civilizations.Contains(owner) ||
            state.EdgeTravels.Pending.Count!=0)
            throw new InvalidOperationException("Require exact accepted one-owner territorial opening without carried travel.");
        var residents=state.Workers.Workers.ToArray();
        if(residents.Any(w=>w.Owner!=owner || !w.TacticalTileId.HasValue ||
            w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            throw new InvalidOperationException("Require stationary markets.");
        var installed=_provider.InventoryDemand is { } inventory
            ? SuefInstalledDemand.Project(state,_provider,inventory).Demand
            : Array.Empty<FoundationPhysicalPresenceDemand>();
        installed=SuefIndustrialMaintenancePolicy.MergeCargo(installed,_provider.IndustrialMaintenance?.Project(state.Treasury));
        installed=SuefMilitaryUnitPolicy.MergeCargo(installed,_provider.MilitaryUnits?.Project(state)??Array.Empty<SuefMilitaryUnitDemand>());
        if(installed.Any(r=>r.Owner!=owner))
            throw new InvalidOperationException("Require own installed demand.");
        // Include maintenance-only markets, even if no worker lives there.
        var nodes=residents.Select(w=>w.TacticalTileId!.Value).Concat(installed.Select(r=>r.Node)).Distinct()
            .OrderBy(t=>t.FineStrategicCellId.Value).ToArray();
        long pairs=checked((long)nodes.Length*(nodes.Length-1));
        if(nodes.Length==0 || maxOrigins<=0 || maxPairs<0L || maxGraphLocations<=0 ||
            nodes.Length>maxOrigins || pairs>maxPairs)
            throw new InvalidOperationException("Territorial path endpoint budget exceeded.");
        var captured=_provider.Capture(_physical,state,prior);
        captured.Shared.RequireCyclePolicy(_policy);
        var history=captured.Shared.Restore(prior.Economic.History);
        var frozen=captured.Shared.Freeze(captured.Land,_policy.ReferenceAutonomyHalfEdges,
            _policy.AutonomyLaw,history,_policy.PenaltyMicro);
        var seller=frozen.Sellers[owner];
        int locations=seller.Autonomy.Graph.LocationCount;
        if(locations>maxGraphLocations)
            throw new InvalidOperationException("Territorial path graph location budget exceeded.");
        var ground=seller.Autonomy.Graph.Locations.Where(l=>l.Kind==FoundationMixedLocationKind.GroundTile)
            .Select(l=>l.Ordinal).ToHashSet();
        if(nodes.Any(n=>!ground.Contains(n.FineStrategicCellId.Value)) ||
            seller.Autonomy.Graph.Links.Any(l=>l.SellerTariffHalfMicro!=0UL))
            throw new InvalidOperationException("Require admitted ground markets and no external tolls.");
        var rates=new Dictionary<(PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),ulong>();
        foreach(var source in nodes)
        {
            var targets=nodes.Where(t=>t!=source).ToArray();
            if(targets.Length==0)continue;
            var routes=seller.FindRoutes(source.FineStrategicCellId,targets.Select(t=>t.FineStrategicCellId));
            foreach(var target in targets)
            {
                var found=routes[target.FineStrategicCellId];
                if(found is not null)rates.Add((source,target),found.Route.CostHalfMicro);
            }
        }
        if(!ReferenceEquals(state,Current) || !ReferenceEquals(prior,_previous))
            throw new InvalidOperationException("Opening changed during path preparation.");
        return new(this,prior,owner,nodes,rates,locations,pairs,nodes.Length>1?nodes.Length:0);
    }

    internal SuefMultiOwnerTerritorialPaths CaptureMultiOwnerTerritorialPaths(
        int maxOrigins,long maxPairs,long maxGraphLocations,bool distinguishBudget=false)
        =>CaptureTerritorialPathsCore(maxOrigins,maxPairs,maxGraphLocations,distinguishBudget,null);

    // Only the investment forecast consumes this conditional graph. It
    // is never installed as the actual session's accepted path evidence.
    internal SuefMultiOwnerTerritorialPaths CaptureConditionalGroundPaths(
        SuefProvincialInvestmentDraft draft,int maxOrigins,long maxPairs,long maxGraphLocations)
    {
        draft.RequireMatches(this);
        if(draft.Ground.Count!=1 || draft.Productive.Count!=0)
            throw new ArgumentException("Require one authorized ground addition.");
        var addition=draft.Ground[0];
        var surface=_provider.Geography.Surface;
        var topology=surface.Source.World.PhysicalTopology;
        if(addition.RiverBank.HasValue || addition.Edge.FineGoldbergParameters!=topology.Parameters)
            throw new ArgumentException("Require bound terrestrial edge.");
        var edge=topology.Edges.Single(e=>e.Id==addition.Edge.FineStrategicEdgeId);
        if(edge.IncidentCellIds.Any(id=>surface.SurfaceAt(id)!=FoundationFineSurfaceKind.Land) ||
            Current.Constructions.Projects.Any(p=>p.Edge==addition.Edge && !p.SuefRiverBank.HasValue))
            throw new ArgumentException("Require a new land-land asset.");
        return CaptureTerritorialPathsCore(maxOrigins,maxPairs,maxGraphLocations,false,addition);
    }

    // Conditional market endpoints only: never alter knowledge, title, or
    // the frozen seller graph. A missing destination origin is unsupported,
    // not an invitation to synthesize access.
    internal SuefMultiOwnerTerritorialPaths CaptureProvincialExpansionPaths(
        SuefProvincialEconomicExpansionPolicy policy,SuefFounderStep candidate,
        int maxOrigins,long maxPairs,long maxGraphLocations)
    {
        RequireProvincialExpansionCandidate(policy,candidate);
        var duration=_time.DurationMicro(_physical.QuoteTimedStep(candidate,includeLegacyEffort:!_time.PhysicalGroundEffort),_provider);
        if(!SuefProvincialEconomicExpansion.CanArriveWithin(duration,policy.HorizonTurns))
            throw new ArgumentException("Expansion cannot arrive within the policy horizon.");
        return CaptureTerritorialPathsCore(maxOrigins,maxPairs,maxGraphLocations,true,null,candidate);
    }

    private SuefMultiOwnerTerritorialPaths CaptureTerritorialPathsCore(
        int maxOrigins,long maxPairs,long maxGraphLocations,bool distinguishBudget,SuefEdgeFundingOrder? groundAddition,SuefFounderStep? expansion=null)
    {
        var state=Current;
        var prior=_previous;
        if(prior is null || !ReferenceEquals(prior.State,state) ||
            (_provider.TerritorialProduction is null &&
                (!TileProductivity||groundAddition is not null||expansion is not null)) ||
            state.EdgeTravels.Pending.Count!=0)
            throw new InvalidOperationException("Require exact accepted stationary territorial opening.");
        var residents=state.Workers.Workers.ToArray();
        if(residents.Any(w=>!w.TacticalTileId.HasValue ||
            w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            throw new InvalidOperationException("Require stationary markets.");
        bool hasPaidServices=_provider.PaidGroundGrants.Count!=0 || _provider.PaidTerminalGrants.Count!=0;
        var installed=_provider.InventoryDemand is { } inventory
            ? SuefInstalledDemand.Project(state,_provider,inventory,groundAddition:groundAddition).Demand
            : Array.Empty<FoundationPhysicalPresenceDemand>();
        installed=SuefIndustrialMaintenancePolicy.MergeCargo(installed,_provider.IndustrialMaintenance?.Project(state.Treasury));
        installed=SuefMilitaryUnitPolicy.MergeCargo(installed,_provider.MilitaryUnits?.Project(state)??Array.Empty<SuefMilitaryUnitDemand>());
        var residentNodes=residents.Select(w=>w.TacticalTileId!.Value);
        if(expansion is { } move)residentNodes=residentNodes.Append(move.Target);
        var nodes=residentNodes.Concat(installed.Select(r=>r.Node))
            .Distinct().OrderBy(n=>n.FineStrategicCellId.Value).ToArray();
        // Potential supply originates at real residents, including idle
        // workers. Maintenance-only nodes remain destinations.
        var residentOrigins=residents.Select(w=>(Seller:w.Owner,Node:w.TacticalTileId!.Value));
        if(expansion is { } candidate)residentOrigins=residentOrigins.Append((candidate.Owner,candidate.Target));
        var origins=residentOrigins.Distinct()
            .OrderBy(o=>o.Seller.Value).ThenBy(o=>o.Node.FineStrategicCellId.Value).ToArray();
        long pairs=checked((long)origins.Length*Math.Max(0,nodes.Length-1));
        if(nodes.Length==0 || origins.Length==0 || maxOrigins<=0 || maxPairs<0L || maxGraphLocations<=0L ||
            origins.Length>maxOrigins || pairs>maxPairs)
            throw SuefTerritorialBudgetExceededException.For(distinguishBudget,SuefTerritorialBudgetLimit.PathEndpoints,
                "Multi-owner path endpoint budget exceeded.");
        var captured=groundAddition is null?_provider.Capture(_physical,state,prior):
            _provider.CaptureConditionalGround(_physical,state,prior,groundAddition);
        captured.Shared.RequireCyclePolicy(_policy);
        var history=captured.Shared.Restore(prior.Economic.History);
        var frozen=captured.Shared.Freeze(captured.Land,_policy.ReferenceAutonomyHalfEdges,
            _policy.AutonomyLaw,history,_policy.PenaltyMicro);
        var sellers=origins.Select(o=>o.Seller).Distinct().ToArray();
        long locations=sellers.Aggregate(0L,(sum,owner)=>checked(sum+
            frozen.Sellers[owner].Autonomy.Graph.LocationCount));
        if(locations>maxGraphLocations)
            throw SuefTerritorialBudgetExceededException.For(distinguishBudget,SuefTerritorialBudgetLimit.GraphLocations,
                "Multi-owner graph location budget exceeded.");
        var rates=new Dictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),ulong>();
        var tolls=new Dictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),IReadOnlyList<SuefOwnerMarketTollRate>>();
        int searches=0;
        foreach(var owner in sellers)
        {
            var seller=frozen.Sellers[owner];
            var evidence=new List<FoundationAutonomyDeliveryEvidence>();
            var keys=new List<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target)>();
            if(!hasPaidServices && seller.Autonomy.Graph.Links.Any(l=>l.SellerTariffHalfMicro!=0UL))
                throw new InvalidOperationException("Unexpected tariff without paid agreement.");
            var ground=seller.Autonomy.Graph.Locations.Where(l=>l.Kind==FoundationMixedLocationKind.GroundTile)
                .Select(l=>l.Ordinal).ToHashSet();
            foreach(var source in origins.Where(o=>o.Seller==owner).Select(o=>o.Node))
            {
                if(!ground.Contains(source.FineStrategicCellId.Value))
                    throw new InvalidOperationException("Missing seller's real origin in native graph.");
                // Unknown or inaccessible foreign destinations are never
                // inserted into a seller's own graph or granted access.
                var targets=nodes.Where(t=>t!=source && ground.Contains(t.FineStrategicCellId.Value)).ToArray();
                if(targets.Length==0)continue;
                var routes=seller.FindRoutes(source.FineStrategicCellId,targets.Select(t=>t.FineStrategicCellId));
                searches++;
                foreach(var target in targets)
                {
                    var found=routes[target.FineStrategicCellId];
                    if(found is null)continue;
                    var key=(owner,source,target);
                    if(!hasPaidServices)rates.Add(key,found.Route.CostHalfMicro);
                    else
                    {
                        keys.Add(key);
                        evidence.Add(new((ulong)keys.Count,new CommodityId(3U),1UL,_policy.Cargo.CargoUnitCode,
                            FoundationMixedLocation.Ground(source.FineStrategicCellId),
                            FoundationMixedLocation.Ground(target.FineStrategicCellId),found.Route));
                    }
                }
            }
            // Native auditor verifies direction, title, segmented maritime
            // cost and stationary coastal stops. One micro-cargo probe per
            // found route, batched once per seller; no market or actual load.
            if(evidence.Count!=0)
            {
                var audit=FoundationMixedRouteAuditor.AuditSuefCoastalScales(seller,_policy.Cargo.CargoUnitCode,evidence);
                foreach(var receipt in audit.Deliveries)
                {
                    int index=checked((int)receipt.DeliveryOrdinal-1);
                    var key=keys[index];
                    ulong physical=receipt.Steps.Aggregate(0UL,(sum,step)=>checked(sum+step.PhysicalHalfMicro));
                    physical=receipt.CoastalScales.Aggregate(physical,(sum,scale)=>checked(sum+scale.PhysicalHalfMicro));
                    var beneficiaries=receipt.Steps.Select(step=>(step.InfrastructureOwner,step.TariffHalfMicro))
                        .Concat(receipt.CoastalScales.Select(scale=>(scale.InfrastructureOwner,scale.TariffHalfMicro)))
                        .Where(t=>t.TariffHalfMicro!=0UL).GroupBy(t=>t.InfrastructureOwner!.Value)
                        .OrderBy(g=>g.Key.Value).Select(g=>new SuefOwnerMarketTollRate(g.Key,
                            g.Aggregate(0UL,(sum,t)=>checked(sum+t.TariffHalfMicro)))).ToArray();
                    ulong total=beneficiaries.Aggregate(physical,(sum,t)=>checked(sum+t.RateHalfMicro));
                    if(total!=evidence[index].Route.CostHalfMicro)
                        throw new InvalidOperationException("Audited route cost decomposition mismatch.");
                    rates.Add(key,physical);
                    if(beneficiaries.Length!=0)tolls.Add(key,Array.AsReadOnly(beneficiaries));
                }
            }
        }
        if(!ReferenceEquals(state,Current) || !ReferenceEquals(prior,_previous))
            throw new InvalidOperationException("Opening changed during multi-owner path preparation.");
        return new(this,prior,nodes,origins,rates,pairs,locations,searches,tolls,groundAddition,expansion);
    }

    // Explicit opt-in collective host boundary. The forecast assumes no
    // competing new commitments anywhere in the shared economy. Any actual
    // manual order wins; defer the entire draft rather than submitting a
    // stale subset or silently dropping the manual plan.
    // One opt-in collective turn. All enabled owners share a single
    // provisional market, route capture and aggregate planning budget.
    // The scheduler remains detached until the native close succeeds.
    // Conservative coordination: manual commitments first, then one
    // freshly authorized investment, otherwise occupation automation.
    // Do not combine forecasts obtained against different economies.
    // Reuse collective publication to retain sweep refresh and scope rules.
    internal SuefProvincialEconomicAutomationReceipt AdvanceWithProvincialEconomicAutomation(
        SuefTerritorialCollectiveAutomationRequest occupationRequest,
        IEnumerable<SuefFounderStep> commands,
        SuefProvincialInvestmentRanking? ranking=null,SuefProvincialInvestmentPolicy? currentPolicy=null,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        ArgumentNullException.ThrowIfNull(occupationRequest);
        ArgumentNullException.ThrowIfNull(commands);
        if((ranking is null)!=(currentPolicy is null))
            throw new ArgumentException("Supply both investment ranking and current permission, or neither.");
        var opening=Current;
        var accepted=_previous;
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        var local=activityOrders?.ToArray()??Array.Empty<SuefLocalActivityOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var growth=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Opening changed during coordinated order collection.");
        SuefProvincialEconomicAutomationReceipt Publish(SuefProvincialInvestmentExecutionStatus? status,
            SuefProvincialInvestmentCandidate? submitted=null)
        {
            if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
                throw new InvalidOperationException("Opening changed during coordinated planning.");
            var receipt=AdvanceWithCollectiveTerritorialAutomation(occupationRequest,steps,ground,work,
                services,local,productive,productiveWork,occupations,reassessActive,growth);
            return new(receipt,status,submitted);
        }
        if(HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive))
            return Publish(SuefProvincialInvestmentExecutionStatus.ExplicitOrders);
        if(ranking is null)return Publish(null);
        ranking.RequireMatches(this);
        var policy=currentPolicy??throw new InvalidOperationException("Missing current investment policy.");
        if(policy.Owner!=ranking.Owner)
            throw new ArgumentException("Current policy must belong to ranking owner.");
        if(ranking.Selected is not { } selected)
            return Publish(SuefProvincialInvestmentExecutionStatus.NoRecommendation);
        var submission=SuefProvincialInvestmentExecution.Reauthorize(this,selected,policy);
        ranking.RequireMatches(this);
        if(submission is null)return Publish(SuefProvincialInvestmentExecutionStatus.PermissionDenied);
        ground=submission.Draft.Ground.ToArray();
        work=submission.GroundWork.ToArray();
        productive=submission.Draft.Productive.ToArray();
        productiveWork=submission.ProductiveWork.ToArray();
        return Publish(SuefProvincialInvestmentExecutionStatus.Submitted,selected);
    }

    // Opt-in planning from a host-provided shortlist. Keep the existing
    // coordinator as the sole publication path and do not rank on quiet openings.
    // Reuse the occupation event detector, but persistent idleness alone
    // is not a reason to repeatedly price capital projects.
    internal SuefTerritorialAutomationTrigger DetectProvincialInvestmentReview(
        CivilizationId owner,bool planningInputsChanged=false)
    {
        if(_previous is not { } accepted)return SuefTerritorialAutomationTrigger.None;
        var prior=_accepted.Count>1?_accepted[^2].State:null;
        return SuefTerritorialAutomationEvents.Detect(Current,prior,accepted,owner,
            planningInputsChanged,_provider.MarketEventThresholdBasisPoints)
            & ~SuefTerritorialAutomationTrigger.IdleResident;
    }

    // Lazy shortlist: on quiet or explicit-order closes do not discover
    // candidates, capture paths or project markets.
    internal SuefProvincialEconomicAutomationReceipt AdvanceWithProvincialInvestmentReview(
        SuefTerritorialCollectiveAutomationRequest occupationRequest,
        IEnumerable<SuefFounderStep> commands,CivilizationId owner,
        Func<SuefProvincialInvestmentPlanningRequest> prepare,bool planningInputsChanged=false)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(prepare);
        var opening=Current;
        var accepted=_previous;
        var steps=commands.ToArray();
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Opening changed during review order collection.");
        if(steps.Length!=0 ||
            DetectProvincialInvestmentReview(owner,planningInputsChanged)==SuefTerritorialAutomationTrigger.None)
            return AdvanceWithProvincialEconomicAutomation(occupationRequest,steps);
        var request=prepare()??throw new InvalidOperationException("Missing investment planning request.");
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Opening changed during investment review.");
        if(request.Policy.Owner!=owner)
            throw new ArgumentException("Require matching investment review owner.");
        return AdvanceWithProvincialInvestmentPlanning(occupationRequest,steps,request with {ReviewRequested=true});
    }

    // Discover local opportunities only after a review event. Each domain
    // has an explicit cap; the sum is the aggregate ranking candidate cap.
    // One investment review slot per close, rotated deterministically.
    // Shared economic events are detected once; retain pending owner IDs
    // until served, without retaining any opening-bound forecast or draft.
    internal SuefProvincialEconomicAutomationReceipt AdvanceWithCollectiveInvestmentDiscovery(
        SuefTerritorialCollectiveAutomationRequest occupationRequest,
        IEnumerable<SuefFounderStep> commands,IReadOnlyList<SuefProvincialInvestmentDiscoveryOwner> owners)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(owners);
        var opening=Current;
        var accepted=_previous;
        var steps=commands.ToArray();
        var requests=owners.ToArray();
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Opening changed during collective investment collection.");
        if(requests.Any(o=>o is null || o.Limits is null || o.Limits.Policy is null ||
            !opening.Civilizations.Civilizations.Contains(o.Limits.Policy.Owner)) ||
            requests.Select(o=>o.Limits.Policy.Owner).Distinct().Count()!=requests.Length)
            throw new ArgumentException("Require distinct known investment owners.");
        var enabled=requests.ToDictionary(o=>o.Limits.Policy.Owner);
        var pending=_pendingInvestmentReviews.Where(enabled.ContainsKey).ToHashSet();
        // IdleResident is removed by DetectProvincialInvestmentReview, so
        // the resulting economic event flags do not depend on the owner.
        if(requests.Length!=0 && DetectProvincialInvestmentReview(requests[0].Limits.Policy.Owner)
            !=SuefTerritorialAutomationTrigger.None)
            pending.UnionWith(enabled.Keys);
        pending.UnionWith(requests.Where(o=>o.PlanningInputsChanged || !_knownInvestmentOwners.Contains(o.Limits.Policy.Owner))
            .Select(o=>o.Limits.Policy.Owner));
        SuefProvincialEconomicAutomationReceipt receipt;
        CivilizationId? served=null;
        if(steps.Length!=0 || accepted is null || pending.Count==0)
            receipt=AdvanceWithProvincialEconomicAutomation(occupationRequest,steps);
        else
        {
            var first=SuefTerritorialOwnerRotation.Order(pending,_previousInvestmentFirst)[0];
            var request=enabled[first];
            receipt=AdvanceWithProvincialInvestmentDiscovery(occupationRequest,steps,request.Limits,
                request.ProductiveSizes,request.MaxProductiveSites,request.MaxProductiveCandidates,
                request.RoadSizes,request.MaxRoadSites,request.MaxRoadCandidates,planningInputsChanged:true);
            pending.Remove(first);
            served=first;
        }
        // Commit scheduling metadata only after successful publication.
        _pendingInvestmentReviews.Clear();
        _pendingInvestmentReviews.UnionWith(pending);
        _knownInvestmentOwners.Clear();
        _knownInvestmentOwners.UnionWith(enabled.Keys);
        if(served.HasValue)_previousInvestmentFirst=served;
        return receipt;
    }

    internal SuefProvincialEconomicAutomationReceipt AdvanceWithProvincialInvestmentDiscovery(
        SuefTerritorialCollectiveAutomationRequest occupationRequest,
        IEnumerable<SuefFounderStep> commands,SuefProvincialInvestmentPlanningRequest limits,
        IReadOnlyList<ulong> productiveSizes,int maxProductiveSites,int maxProductiveCandidates,
        IReadOnlyList<ulong> roadSizes,int maxRoadSites,int maxRoadCandidates,
        bool planningInputsChanged=false)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(limits.Policy);
        return AdvanceWithProvincialInvestmentReview(occupationRequest,commands,limits.Policy.Owner,()=>
        {
            if(maxProductiveCandidates<0 || maxRoadCandidates<0 ||
                (long)maxProductiveCandidates+maxRoadCandidates>limits.MaxCandidates ||
                limits.Candidates.Count!=0)
                throw new ArgumentException("Require empty shortlist and aggregate discovery caps.");
            var candidates=new List<SuefProvincialInvestmentCandidate>();
            if(maxProductiveCandidates>0)
                candidates.AddRange(SuefProvincialProductiveDiscovery.Discover(this,limits.Policy,
                    productiveSizes,maxProductiveSites,maxProductiveCandidates).Candidates
                    .Select(c=>new SuefProvincialInvestmentCandidate(c.Draft,c.Builder)));
            if(maxRoadCandidates>0)
            {
                var paths=CaptureMultiOwnerTerritorialPaths(limits.MaxOrigins,limits.MaxPairs,limits.MaxGraphLocations);
                candidates.AddRange(SuefProvincialLogisticsDiscovery.Discover(this,paths,limits.Policy,
                    roadSizes,maxRoadSites,maxRoadCandidates).Candidates
                    .Select(c=>new SuefProvincialInvestmentCandidate(c.Draft,c.Builder)));
            }
            return limits with {Candidates=Array.AsReadOnly(candidates.ToArray())};
        },planningInputsChanged);
    }

    internal SuefProvincialEconomicAutomationReceipt AdvanceWithProvincialInvestmentPlanning(
        SuefTerritorialCollectiveAutomationRequest occupationRequest,
        IEnumerable<SuefFounderStep> commands,SuefProvincialInvestmentPlanningRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(commands);
        var steps=commands.ToArray();
        if(steps.Length!=0 || !request.ReviewRequested)
            return AdvanceWithProvincialEconomicAutomation(occupationRequest,steps);
        ArgumentNullException.ThrowIfNull(request.Policy);
        ArgumentNullException.ThrowIfNull(request.Candidates);
        if(request.MaxCandidates<=0 || request.Candidates.Count>request.MaxCandidates ||
            request.MaxQuotes<=0 || request.MaxBuyerChecks<=0L || request.MaxOrigins<=0 ||
            request.MaxPairs<0L || request.MaxGraphLocations<=0L ||
            request.MaxConditionalCaptures<0 || request.MaxConditionalPairs<0L ||
            request.MaxConditionalGraphLocations<0L || request.MarginScaled.Sign<0 ||
            request.HorizonTurns is <2 or >8)
            throw new ArgumentException("Require explicit bounded investment planning.");
        var candidates=request.Candidates.ToArray();
        if(candidates.Length==0)
            return AdvanceWithProvincialEconomicAutomation(occupationRequest,steps);
        if(candidates.Length>request.MaxCandidates ||
            candidates.Any(c=>c is null || c.Draft.Owner!=request.Policy.Owner))
            throw new ArgumentException("Require a bounded shortlist for the policy owner.");
        foreach(var candidate in candidates)candidate.Draft.RequireMatches(this);
        var paths=CaptureMultiOwnerTerritorialPaths(request.MaxOrigins,request.MaxPairs,request.MaxGraphLocations);
        var ranking=SuefMultiOwnerTerritorialBaseline.RankInvestments(this,paths,candidates,
            request.MaxCandidates,request.MaxQuotes,request.MaxBuyerChecks,request.MaxOrigins,
            request.MaxConditionalCaptures,request.MaxConditionalPairs,request.MaxConditionalGraphLocations,
            request.MarginScaled,request.HorizonTurns);
        return AdvanceWithProvincialEconomicAutomation(occupationRequest,steps,ranking,request.Policy);
    }

    internal SuefTerritorialCollectiveAutomationReceipt AdvanceWithCollectiveTerritorialAutomation(
        SuefTerritorialCollectiveAutomationRequest request,IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Owners);
        ArgumentNullException.ThrowIfNull(commands);
        var opening=Current;
        var accepted=_previous;
        var owners=request.Owners.ToArray();
        if(owners.Length==0 || owners.Any(o=>o is null || !opening.Civilizations.Civilizations.Contains(o.Owner) ||
            o.MaxCandidates<=0 || o.MarginScaled.Sign<0) || owners.Select(o=>o.Owner).Distinct().Count()!=owners.Length ||
            request.MaxOrigins<=0 || request.MaxPairs<0L || request.MaxGraphLocations<=0L ||
            request.MaxQuotes<=0 || request.MaxBuyerChecks<=0L)
            throw new ArgumentException("Require distinct enabled owners and explicit aggregate work limits.");
        owners=owners.OrderBy(o=>o.Owner.Value).ToArray();
        var scopes=owners.ToDictionary(o=>o.Owner,o=>SuefTerritorialProvinceScope.Capture(o.EnabledProvinces,
            id=>_provider.Geography.Boards.ContainsKey(id)));
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        var local=activityOrders?.ToArray()??Array.Empty<SuefLocalActivityOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var growth=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Opening changed during collective order collection.");
        var pending=owners.ToDictionary(o=>o.Owner,o=>_occupationSweeps.GetValueOrDefault(o.Owner,SuefTerritorialAutomationSweep.Empty));
        var readings=new List<SuefTerritorialCollectiveAutomationOwnerReading>();
        var changedScopes=owners.Where(o=>!scopes[o.Owner].Matches(_collectiveProvinceScopes.GetValueOrDefault(o.Owner,
            SuefTerritorialProvinceScope.All))).Select(o=>o.Owner).ToHashSet();
        SuefTerritorialCollectiveAutomationReceipt Publish(SuefTerritorialAutomationStatus status,
            SuefTerritorialCollectivePlan? plan=null,SuefTerritorialBudgetLimit? limit=null)
        {
            if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
                throw new InvalidOperationException("Opening changed during collective automation.");
            var automatic=plan?.ProposedOrders??Array.Empty<SuefLocalOccupationOrder>();
            var publication=Advance(steps,ground,work,services,local,productive,productiveWork,
                occupations.Concat(automatic),reassessActive,growth);
            foreach(var entry in pending)_occupationSweeps[entry.Key]=entry.Value;
            foreach(var entry in scopes)_collectiveProvinceScopes[entry.Key]=entry.Value;
            if(plan is not null)_previousCollectiveFirst=plan.Steps[0].Ranking.Owner;
            return new(publication,status,Array.AsReadOnly(readings.ToArray()),plan,
                Array.AsReadOnly(automatic.ToArray()),limit);
        }
        SuefTerritorialCollectiveAutomationReceipt Skip(SuefTerritorialAutomationStatus status,bool refresh)
        {
            foreach(var owner in owners)
            {
                if(scopes[owner.Owner].Disabled)pending[owner.Owner]=SuefTerritorialAutomationSweep.Empty;
                else if(refresh || changedScopes.Contains(owner.Owner))pending[owner.Owner]=pending[owner.Owner].RequestRefresh();
                readings.Add(new(owner.Owner,status,SuefTerritorialAutomationTrigger.None,pending[owner.Owner].RemainingCount));
            }
            return Publish(status);
        }
        if(HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive))
            return Skip(SuefTerritorialAutomationStatus.ExplicitOrders,true);
        if(accepted is null)return Skip(SuefTerritorialAutomationStatus.NoAcceptedOpening,false);
        if(accepted.Maintenance is null || _provider.PrimaryProduction?.Minerals is null ||
            _provider.TerritorialProduction is null || !_provider.SettleExperimentalMaintenance ||
            _provider.AutomaticIdleAllocation || _provider.AutomaticMigration is not null ||
            opening.HumanEfficiency is not {AppliesToProduction:true} nutrition ||
            nutrition.SourceCycle!=opening.Revision || opening.EdgeTravels.Pending.Count!=0 ||
            opening.Constructions.Projects.Any(p=>!p.IsActivated) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated) ||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue || !w.Occupation.HasValue ||
                w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            return Skip(SuefTerritorialAutomationStatus.UnsupportedProfile,true);
        var prior=_accepted.Count>1?_accepted[^2].State:null;
        var groups=new List<SuefTerritorialCollectiveCandidates>();
        foreach(var owner in owners)
        {
            var scope=scopes[owner.Owner];
            if(scope.Disabled)
            {
                pending[owner.Owner]=SuefTerritorialAutomationSweep.Empty;
                readings.Add(new(owner.Owner,SuefTerritorialAutomationStatus.DisabledScope,SuefTerritorialAutomationTrigger.None,0));
                continue;
            }
            var eligible=opening.Workers.Workers.Where(w=>w.Owner==owner.Owner && scope.Includes(w.CellId))
                .Select(w=>(Worker:w.Id,Idle:w.Activity==PhysicalWorkerActivity.Other)).ToArray();
            if(eligible.Length==0)
            {
                pending[owner.Owner]=SuefTerritorialAutomationSweep.Empty;
                readings.Add(new(owner.Owner,SuefTerritorialAutomationStatus.NoCandidates,SuefTerritorialAutomationTrigger.None,0));
                continue;
            }
            var triggers=SuefTerritorialAutomationEvents.Detect(opening,prior,accepted,owner.Owner,
                owner.PlanningInputsChanged || changedScopes.Contains(owner.Owner),_provider.MarketEventThresholdBasisPoints);
            // An idle worker in a manual province must not trigger
            // repeated sweeps of an otherwise quiet enabled province.
            if(!eligible.Any(w=>w.Idle))triggers&=~SuefTerritorialAutomationTrigger.IdleResident;
            var selection=pending[owner.Owner].Select(eligible,owner.MaxCandidates,triggers);
            pending[owner.Owner]=selection.Sweep;
            bool selected=selection.Candidates.Length!=0;
            readings.Add(new(owner.Owner,selected?SuefTerritorialAutomationStatus.Planned:SuefTerritorialAutomationStatus.QuietOpening,
                selection.Triggers,selection.Sweep.RemainingCount));
            if(selected)groups.Add(new(owner.Owner,selection.Candidates,owner.MarginScaled));
        }
        if(groups.Count==0)return Publish(readings.All(r=>r.Status==SuefTerritorialAutomationStatus.DisabledScope)
            ?SuefTerritorialAutomationStatus.DisabledScope:
            readings.All(r=>r.Status is SuefTerritorialAutomationStatus.NoCandidates or SuefTerritorialAutomationStatus.DisabledScope)
            ?SuefTerritorialAutomationStatus.NoCandidates:SuefTerritorialAutomationStatus.QuietOpening);
        SuefTerritorialCollectivePlan plan;
        try
        {
            var paths=CaptureMultiOwnerTerritorialPaths(request.MaxOrigins,request.MaxPairs,request.MaxGraphLocations,
                distinguishBudget:true);
            plan=SuefMultiOwnerTerritorialBaseline.PlanCollectiveOccupations(this,paths,groups,
                request.MaxQuotes,request.MaxBuyerChecks,distinguishBudget:true,previousFirst:_previousCollectiveFirst);
        }
        catch(SuefTerritorialBudgetExceededException exhausted)
        {
            for(int i=0;i<readings.Count;i++)
                if(readings[i].Status==SuefTerritorialAutomationStatus.Planned)
                    readings[i]=readings[i] with {Status=SuefTerritorialAutomationStatus.BudgetDeferred};
            return Publish(SuefTerritorialAutomationStatus.BudgetDeferred,limit:exhausted.Limit);
        }
        // Complete only assessed prefixes, including unchanged workers.
        // No publication or queue mutation occurred in the forecast.
        foreach(var group in groups)
        {
            var assessed=plan.Steps.Where(p=>p.Ranking.Owner==group.Owner).Select(p=>p.Ranking.Worker).ToArray();
            pending[group.Owner]=pending[group.Owner].Complete(assessed);
        }
        for(int i=0;i<readings.Count;i++)
            readings[i]=readings[i] with {RemainingCandidates=pending[readings[i].Owner].RemainingCount};
        return Publish(SuefTerritorialAutomationStatus.Planned,plan);
    }

    internal SuefTerritorialAutomationReceipt AdvanceWithTerritorialAutomation(
        SuefTerritorialAutomationRequest request,IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(commands);
        var opening=Current;
        if(!opening.Civilizations.Civilizations.Contains(request.Owner) || request.MaxCandidates<=0 ||
            request.MaxOrigins<=0 || request.MaxPairs<0L || request.MaxGraphLocations<=0L ||
            request.MaxQuotes<=0 || request.MaxBuyerChecks<=0L || request.MarginScaled.Sign<0)
            throw new ArgumentException("Require explicit own automation scope and positive work limits.");
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        var local=activityOrders?.ToArray()??Array.Empty<SuefLocalActivityOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var growth=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        if(!ReferenceEquals(opening,Current))throw new InvalidOperationException("Opening changed during order collection.");
        var sweep=_occupationSweeps.GetValueOrDefault(request.Owner,SuefTerritorialAutomationSweep.Empty);
        SuefTerritorialAutomationReceipt Ordinary(SuefTerritorialAutomationStatus status,
            SuefTerritorialAutomationTrigger triggers=SuefTerritorialAutomationTrigger.None,
            SuefTerritorialAutomationSweep? nextSweep=null)
        {
            var publication=Advance(steps,ground,work,services,local,productive,productiveWork,occupations,reassessActive,growth);
            // Update scheduling only after a successful canonical close.
            var next=nextSweep??sweep;
            _occupationSweeps[request.Owner]=next;
            return new(publication,status,triggers,null,Array.Empty<SuefLocalOccupationOrder>(),
                RemainingCandidates:next.RemainingCount);
        }
        // Avoid any route capture or market planning when manual work wins.
        if(HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive))
            return Ordinary(SuefTerritorialAutomationStatus.ExplicitOrders,nextSweep:sweep.RequestRefresh());
        if(_previous is null)return Ordinary(SuefTerritorialAutomationStatus.NoAcceptedOpening);
        if(_previous.Maintenance is null || _provider.PrimaryProduction?.Minerals is null ||
            _provider.TerritorialProduction is null || !_provider.SettleExperimentalMaintenance ||
            _provider.AutomaticIdleAllocation || _provider.AutomaticMigration is not null ||
            opening.HumanEfficiency is not {AppliesToProduction:true} nutrition ||
            nutrition.SourceCycle!=opening.Revision || opening.EdgeTravels.Pending.Count!=0 ||
            opening.Constructions.Projects.Any(p=>!p.IsActivated) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated) ||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue || !w.Occupation.HasValue ||
                w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            return Ordinary(SuefTerritorialAutomationStatus.UnsupportedProfile,nextSweep:sweep.RequestRefresh());
        var eligible=opening.Workers.Workers.Where(w=>w.Owner==request.Owner)
            .Select(w=>(Worker:w.Id,Idle:w.Activity==PhysicalWorkerActivity.Other)).ToArray();
        if(eligible.Length==0)return Ordinary(SuefTerritorialAutomationStatus.NoCandidates,
            nextSweep:SuefTerritorialAutomationSweep.Empty);
        var prior=_accepted.Count>1?_accepted[^2].State:null;
        var triggers=SuefTerritorialAutomationEvents.Detect(opening,prior,_previous,request.Owner,
            request.PlanningInputsChanged,_provider.MarketEventThresholdBasisPoints);
        var selection=sweep.Select(eligible,request.MaxCandidates,triggers);
        triggers=selection.Triggers;
        var candidates=selection.Candidates;
        if(candidates.Length==0)
            return Ordinary(SuefTerritorialAutomationStatus.QuietOpening,triggers,selection.Sweep);
        SuefTerritorialOccupationDraft draft;
        try
        {
            var paths=CaptureMultiOwnerTerritorialPaths(request.MaxOrigins,request.MaxPairs,request.MaxGraphLocations,
                distinguishBudget:true);
            draft=SuefTerritorialOccupationDraft.Prepare(this,paths,request.Owner,candidates,
                request.MaxQuotes,request.MaxBuyerChecks,request.MarginScaled,distinguishBudget:true);
        }
        catch(SuefTerritorialBudgetExceededException exhausted)
        {
            if(!ReferenceEquals(opening,Current))
                throw new InvalidOperationException("Opening changed during deferred planning.");
            return Ordinary(SuefTerritorialAutomationStatus.BudgetDeferred,triggers,selection.Sweep) with {BudgetLimit=exhausted.Limit};
        }
        // Native close deliberately outside the budget catch.
        var completed=selection.Sweep.Complete(candidates);
        var turn=AdvanceWithTerritorialOccupationDraft(draft,steps);
        _occupationSweeps[request.Owner]=completed;
        return new(turn.Publication,SuefTerritorialAutomationStatus.Planned,triggers,draft.Plan,turn.SubmittedAutomaticOrders,
            RemainingCandidates:completed.RemainingCount);
    }

    internal SuefTerritorialOccupationTurnReceipt AdvanceWithTerritorialOccupationDraft(
        SuefTerritorialOccupationDraft draft,IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(commands);
        draft.RequireMatches(this);
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        var local=activityOrders?.ToArray()??Array.Empty<SuefLocalActivityOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var growth=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        bool defer=HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive);
        var automatic=defer?Array.Empty<SuefLocalOccupationOrder>():draft.Plan.ProposedOrders.ToArray();
        // Recheck after enumeration, before handing orders to the existing
        // authoritative proposal/replay/publication path.
        draft.RequireMatches(this);
        var publication=Advance(steps,ground,work,services,local,productive,productiveWork,
            occupations.Concat(automatic),reassessActive,growth);
        return new(publication,defer,Array.AsReadOnly(automatic));
    }

    // Exact laboratory reference for one local productive investment.
    // Never invoke an unbounded series of native closes in live automation.
    internal SuefProvincialProductiveComparison CompareProvincialProductiveInvestment(
        SuefProvincialInvestmentDraft draft,PhysicalWorkerId builder,int turns,int maxNativeCloses)
    {
        ArgumentNullException.ThrowIfNull(draft);
        draft.RequireMatches(this);
        if(turns is <1 or >8 || maxNativeCloses<2*turns)
            throw new ArgumentException("Require explicit budget for two matched bounded horizons.");
        if(draft.Ground.Count!=0 || draft.Productive.Count!=1)
            throw new ArgumentException("Require exactly one authorized productive funding proposal.");
        var opening=Current;
        var accepted=_previous;
        if(accepted is null || !ReferenceEquals(accepted.State,opening) ||
            accepted.Maintenance is null || !_provider.SettleExperimentalMaintenance ||
            _provider.TerritorialProduction is null || _provider.AutomaticIdleAllocation ||
            _provider.AutomaticMigration is not null || _provider.LocalNutritionAllocationBudget.HasValue ||
            opening.HumanEfficiency is not {AppliesToProduction:true} ||
            opening.EdgeTravels.Pending.Count!=0 || opening.Constructions.Projects.Any(p=>!p.IsActivated) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated) ||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue ||
                w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)) ||
            _provider.Policy.ConstructionMoneyMicroPerWholeWork is not { } rate)
            throw new InvalidOperationException("Require stationary territorial economy without competing work or autonomous changes.");
        var funding=draft.Productive[0];
        var worker=opening.Workers.Workers.SingleOrDefault(w=>w.Id==builder);
        if(worker is null || worker.Owner!=draft.Owner || worker.TacticalTileId!=funding.Target.Node ||
            worker.CellId!=draft.Spend.Single().Province)
            throw new ArgumentException("Require own resident builder at the authorized productive target.");
        ulong projectId=opening.ProductiveInfrastructure.Projects.Count==0?1UL:
            checked(opening.ProductiveInfrastructure.Projects[^1].Id+1UL);
        ulong required=FoundationConstructionWorkPolicy.RequiredWorkMicro(funding.MoneyMicro,rate);
        var stay=SuefProvincialProductiveComparison.Run(new SuefConsecutiveEconomicSession(this),
            funding,builder,projectId,required,turns,false);
        var invested=SuefProvincialProductiveComparison.Run(new SuefConsecutiveEconomicSession(this),
            funding,builder,projectId,required,turns,true);
        var result=new SuefProvincialProductiveComparison(opening.Revision,accepted.Hash,funding,builder,required,stay,invested);
        if(result.NativeCloses>maxNativeCloses ||
            result.IncrementalCashScaled!=result.IncrementalOperatingResultScaled-result.InvestmentScaled ||
            !ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Productive comparison violated cash conservation, budget or source opening.");
        return result;
    }

    // Exact local road reference. Unlike the productive forecast, native
    // seller paths and congestion are recalculated on the invested branch.
    // No new service agreement is bundled with the road investment.
    internal SuefProvincialLogisticsComparison CompareProvincialLogisticsInvestment(
        SuefProvincialInvestmentDraft draft,PhysicalWorkerId builder,int turns,int maxNativeCloses)
    {
        ArgumentNullException.ThrowIfNull(draft);
        draft.RequireMatches(this);
        if(turns is <1 or >8 || maxNativeCloses<2*turns)
            throw new ArgumentException("Require explicit budget for two matched bounded horizons.");
        if(draft.Ground.Count!=1 || draft.Productive.Count!=0 || draft.Ground[0].RiverBank.HasValue)
            throw new ArgumentException("Require exactly one authorized terrestrial edge investment.");
        var opening=Current;
        var accepted=_previous;
        if(accepted is null || !ReferenceEquals(accepted.State,opening) ||
            accepted.Maintenance is null || !_provider.SettleExperimentalMaintenance ||
            _provider.TerritorialProduction is null || _provider.AutomaticIdleAllocation ||
            _provider.AutomaticMigration is not null || _provider.LocalNutritionAllocationBudget.HasValue ||
            opening.HumanEfficiency is not {AppliesToProduction:true} ||
            opening.EdgeTravels.Pending.Count!=0 || opening.Constructions.Projects.Any(p=>!p.IsActivated) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated) ||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue ||
                w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)) ||
            _provider.Policy.ConstructionMoneyMicroPerWholeWork is not { } rate)
            throw new InvalidOperationException("Require stationary territorial economy without competing work or autonomous changes.");
        var funding=draft.Ground[0];
        var worker=opening.Workers.Workers.SingleOrDefault(w=>w.Id==builder);
        if(worker is null || worker.Owner!=draft.Owner || worker.TacticalTileId is not { } node ||
            worker.CellId!=draft.Spend.Single().Province ||
            !_physical.IsKnownConstructionSite(draft.Owner,funding.Edge,node))
            throw new ArgumentException("Require own resident builder at the authorized edge.");
        var surface=_provider.Geography.Surface;
        var topology=surface.Source.World.PhysicalTopology;
        if(funding.Edge.FineGoldbergParameters!=topology.Parameters)
            throw new ArgumentException("Require bound ground edge.");
        var edges=topology.Edges.Where(e=>e.Id==funding.Edge.FineStrategicEdgeId).ToArray();
        if(edges.Length!=1 || edges[0].IncidentCellIds.Any(id=>surface.SurfaceAt(id)!=FoundationFineSurfaceKind.Land) ||
            opening.Constructions.Projects.Any(p=>p.Edge==funding.Edge && !p.SuefRiverBank.HasValue))
            throw new ArgumentException("Initial reference requires a new land-land project.");
        ulong projectId=opening.Constructions.Projects.Count==0?1UL:
            checked(opening.Constructions.Projects.Max(p=>p.Id)+1UL);
        ulong required=FoundationConstructionWorkPolicy.RequiredWorkMicro(funding.MoneyMicro,rate);
        var stay=SuefProvincialLogisticsComparison.Run(new SuefConsecutiveEconomicSession(this),
            funding,builder,projectId,required,turns,false);
        var invested=SuefProvincialLogisticsComparison.Run(new SuefConsecutiveEconomicSession(this),
            funding,builder,projectId,required,turns,true);
        var result=new SuefProvincialLogisticsComparison(opening.Revision,accepted.Hash,funding,builder,required,stay,invested);
        if(result.NativeCloses>maxNativeCloses ||
            result.IncrementalCashScaled!=result.IncrementalOperatingResultScaled-result.InvestmentScaled ||
            !ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Logistics comparison violated cash conservation, budget or source opening.");
        return result;
    }

    // Use the native reservation gate on a discarded fork. No economic
    // close or change to the actual treasury occurs in preparation.
    internal void ValidateProvincialInvestmentFunding(IReadOnlyList<SuefEdgeFundingOrder> ground,
        IReadOnlyList<SuefProductiveFundingOrder> productive)
    {
        var opening=Current;
        var fork=_physical.Fork();
        foreach(var order in ground)_provider.Reserve(fork,order);
        foreach(var order in productive)_provider.ReserveProductive(fork,order);
        if(!ReferenceEquals(opening,Current))
            throw new InvalidOperationException("Opening changed during investment reservation preview.");
    }

    // Deliberately narrow first admission: the draft is the entire funding
    // batch, with explicit native work assignments and optional service
    // agreements. No competing spending, growth, or movement in this entry.
    internal SuefFirstEconomicPublication AdvanceWithProvincialInvestmentDraft(
        SuefProvincialInvestmentDraft draft,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null)
    {
        ArgumentNullException.ThrowIfNull(draft);
        draft.RequireMatches(this);
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        draft.RequireMatches(this);
        return Advance(Array.Empty<SuefFounderStep>(),funding:draft.Ground,construction:work,
            serviceOrders:services,productiveFunding:draft.Productive,productiveConstruction:productiveWork);
    }

    // Explicit opt-in investment-only automation. Every manual commitment
    // anywhere in the shared economy wins over the conditional forecast.
    // A denied or absent recommendation still permits an ordinary close.
    internal SuefProvincialInvestmentExecutionReceipt AdvanceWithProvincialInvestmentRanking(
        SuefProvincialInvestmentRanking ranking,SuefProvincialInvestmentPolicy currentPolicy,
        IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        ArgumentNullException.ThrowIfNull(ranking);
        ArgumentNullException.ThrowIfNull(currentPolicy);
        ArgumentNullException.ThrowIfNull(commands);
        var opening=Current;
        var accepted=_previous;
        var steps=commands.ToArray();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var work=construction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var services=serviceOrders?.ToArray()??Array.Empty<SuefPaidServiceOrder>();
        var local=activityOrders?.ToArray()??Array.Empty<SuefLocalActivityOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var productiveWork=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var growth=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        if(!ReferenceEquals(opening,Current) || !ReferenceEquals(accepted,_previous))
            throw new InvalidOperationException("Opening changed during investment order collection.");
        if(HasExplicitEconomicOrders(steps,ground,work,services,local,productive,productiveWork,occupations,growth,reassessActive))
            return new(Advance(steps,ground,work,services,local,productive,productiveWork,occupations,reassessActive,growth),
                SuefProvincialInvestmentExecutionStatus.ExplicitOrders,null);
        ranking.RequireMatches(this);
        if(currentPolicy.Owner!=ranking.Owner)
            throw new ArgumentException("Current policy must belong to ranking owner.");
        if(ranking.Selected is not { } selected)
            return new(Advance(Array.Empty<SuefFounderStep>()),SuefProvincialInvestmentExecutionStatus.NoRecommendation,null);
        var submission=SuefProvincialInvestmentExecution.Reauthorize(this,selected,currentPolicy);
        ranking.RequireMatches(this);
        if(submission is null)
            return new(Advance(Array.Empty<SuefFounderStep>()),SuefProvincialInvestmentExecutionStatus.PermissionDenied,null);
        var publication=AdvanceWithProvincialInvestmentDraft(submission.Draft,submission.GroundWork,submission.ProductiveWork);
        return new(publication,SuefProvincialInvestmentExecutionStatus.Submitted,selected);
    }

    internal SuefFirstEconomicPublication Advance(IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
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
        IEnumerable<SuefIndustrialWorkOrder>? industrialWork=null,IEnumerable<SuefMilitaryPurchaseOrder>? militaryPurchases=null,IEnumerable<SuefMilitaryMoveOrder>? militaryMoves=null,IEnumerable<SuefMilitaryEngagementOrder>? militaryEngagements=null,IEnumerable<SuefMilitaryHostilityOrder>? militaryHostility=null,IEnumerable<SuefMilitaryInfrastructureOrder>? militaryInfrastructure=null)
    {
        long at=MeasureTurnPhases?Stopwatch.GetTimestamp():0L;
        long allocated=MeasureTurnPhases?GC.GetAllocatedBytesForCurrentThread():0L;
        var proposal=SuefTimedEconomicClose.Evaluate(_physical,commands,_time,_provider,_settlement,_policy,_previous,funding,construction,serviceOrders,activityOrders,productiveFunding,productiveConstruction,occupationOrders,reassessActive,growthOrders,electricalFunding,electricalWork,industrialFunding,industrialWork,militaryPurchases,militaryMoves,militaryEngagements,militaryHostility,militaryInfrastructure,TileProductivity,_tileSpecialization);
        return AdvanceVerifiedCore(proposal.Witness,MeasureTurnPhases?Sample(at,allocated):null);
    }

    internal SuefFirstEconomicPublication AdvanceVerified(SuefTimedCloseWitness expected)=>AdvanceVerifiedCore(expected,null);

    private SuefFirstEconomicPublication AdvanceVerifiedCore(SuefTimedCloseWitness expected,SuefPhaseSample? proposal)
    {
        long at=MeasureTurnPhases?Stopwatch.GetTimestamp():0L;
        long allocated=MeasureTurnPhases?GC.GetAllocatedBytesForCurrentThread():0L;
        ArgumentNullException.ThrowIfNull(expected);
        if (expected.TileProductivity!=TileProductivity || expected.TimePolicy!=_time || !ReferenceEquals(expected.Settlement,_settlement) || expected.CyclePolicy!=_policy ||
            !SuefEconomicReplayArchive.PolicyDigest(_time,expected.Provider,_settlement,_policy).SequenceEqual(
                SuefEconomicReplayArchive.PolicyDigest(_time,_provider,_settlement,_policy)))
            throw new ArgumentException("Economic session opening policy mismatch.");
        // Replay always uses the session's own prepared provider, never a
        // caller-substituted geography or mutable agreement snapshot.
        var verified=SuefTimedEconomicClose.ReplayAndVerify(_physical,expected with { Provider=_provider },_previous,_tileSpecialization);
        var verification=MeasureTurnPhases?Sample(at,allocated):default;
        if(MeasureTurnPhases) { at=Stopwatch.GetTimestamp(); allocated=GC.GetAllocatedBytesForCurrentThread(); }
        // Candidate specialization is reconstructed only from the verified
        // native calendar. Reject before publication, cash or journal adoption.
        var specialization=_tileSpecialization is null?null:
            SuefTileSpecializationAdmission.Advance(_tileSpecialization,verified);
        var publication=SuefFirstEconomicPublication.PublishVerified(verified);
        var next=verified.Physical.ForkPublished(publication.State,
            allowAssignedNewborns:verified.EffectiveProvider.TerritorialProduction is {AllocateNewborns:true},
            reassignedArrivals:CompletedAutomaticArrivals(verified),verifiedGrowth:verified.Witness.GrowthReservations);
        var specializationDigest=specialization is null?null:SuefTileSpecializationEvidence.Compute(
            specialization,verified.EffectiveProvider.Geography,publication.Hash);
        // No state, journal or prior checkpoint mutation before all checks.
        _accepted.Add(publication);
        if(specializationDigest is not null)_specializationDigests.Add(specializationDigest);
        _physical=next; _previous=publication; _provider=verified.EffectiveProvider;
        _tileSpecialization=specialization;
        _visibility=null;
        LastTurnPhaseMetrics=MeasureTurnPhases?new(proposal,verification,Sample(at,allocated)):null;
        return publication;
    }
}
