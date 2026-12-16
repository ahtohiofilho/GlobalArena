using GlobalArena.Kernel;
using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.Runtime.PersistentOrders;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

public sealed record FoundationPersistentWorkerSlice(
    PhysicalWorkerId Worker, PhysicalTacticalTileId Node, uint StartMicro,
    uint DurationMicro, PhysicalWorkerActivity Activity,
    PhysicalWorkerOccupation Occupation, ulong? ProjectId, byte? Crop = null)
{
    // ProjectId is the legacy transport namespace. Productive work is distinct.
    public ulong? ProductiveProjectId { get; init; }
    internal ulong? ElectricalGeneratorId { get; init; }
    internal ulong? IndustrialProjectId { get; init; }
    internal PhysicalTacticalEdgeId? ElectricalLineEdge { get; init; }
    public FoundationMineralId? Mineral { get; init; }
}

public sealed record FoundationNavalLanding(FoundationNavalVoyage Voyage,
    PhysicalTacticalTileId Destination, uint ArrivalMicro);

public sealed record FoundationPersistentWorkerTurnEvent(
    EventId Id, WorldStateHash Before, WorldStateHash After,
    IReadOnlyList<FoundationPersistentWorkerSlice> Slices) : ISimulationEvent
{
    public IReadOnlyList<FoundationNavalLanding> NavalLandings { get; init; } = Array.Empty<FoundationNavalLanding>();
}

/// <summary>Reference synchronized event-time scheduler. All builders present
/// during the same interval contribute simultaneously. Opening transport
/// quotes remain fixed for new crossings until the next turn.</summary>
public sealed class FoundationPersistentWorkerTurnScheduler : ISimulationEventExecutor
{
    public const string StablePhaseId = FoundationTemporalEconomicJournalGate.StablePhaseId;
    private const uint Whole = 1_000_000;
    private readonly FoundationConstructionApproachRouter _router;
    private static readonly CanonicalWorldStateHasher Hasher = new();
    private readonly FoundationAgriculturalProductionPolicy? _agriculture;
    private readonly FoundationMineralProductionPolicy? _minerals;
    private readonly FoundationAuthoritativeEconomicSettlementPolicy? _automaticEconomy;
    private readonly FoundationOperationalFreightShadowPolicy? _automaticOperations;
    private readonly FoundationInventoryDemandProjector? _allocationInventory;
    internal bool UsesLocalPriceAllocation { get; }
    internal FoundationMineralProductionPolicy? MineralPolicy => _minerals;
    private readonly FoundationWorkerBaseActivity? _defaultBase;
    private readonly bool _exclusiveNodeLabor;
    private readonly bool _navalContinuation;
    private readonly ulong? _navalDepartureTime;
    private readonly IReadOnlyDictionary<CivilizationId, FoundationCivilizationKnowledgeScope>? _navalScopes;
    private readonly IReadOnlyDictionary<CivilizationId, FoundationCivilizationKnowledgeScope>? _productiveScopes;

    // An absent preference stays absent in the canonical private queue.
    // Only the explicitly configured execution policy supplies the fallback.
    private FoundationWorkerBaseActivity? EffectiveBase(FoundationWorkerBaseActivity? preference) =>
        preference ?? _defaultBase;

    public FoundationPersistentWorkerTurnScheduler(FoundationConstructionApproachRouter router,
        FoundationAgriculturalProductionPolicy? agriculture = null,
        FoundationAuthoritativeEconomicSettlementPolicy? experimentalAutomaticEconomy = null,
        FoundationOperationalFreightShadowPolicy? automaticOperations = null,
        bool enableLocalPriceAllocation = false, bool enableDefaultAutomaticBase = false,
        bool enableExclusiveNodeLabor = false, bool enableNavalContinuation = false,
        ulong? navalDepartureTimeMicro = null,
        IReadOnlyDictionary<CivilizationId, FoundationCivilizationKnowledgeScope>? navalScopes = null,
        IReadOnlyDictionary<CivilizationId, FoundationCivilizationKnowledgeScope>? productiveScopes = null,
        FoundationMineralProductionPolicy? minerals = null,
        FoundationInventoryDemandProjector? allocationInventory = null)
    {
        _router = router ?? throw new ArgumentNullException(nameof(router));
        _agriculture = agriculture;
        _minerals = minerals;
        if (minerals is not null && (!ReferenceEquals(minerals.Geography, router.Geography) ||
            (experimentalAutomaticEconomy is not null && !enableLocalPriceAllocation)))
            throw new InvalidOperationException("Mineral calendar requires the same signed geography and the local allocator when automatic.");
        _automaticEconomy = experimentalAutomaticEconomy;
        _automaticOperations = automaticOperations;
        _allocationInventory = allocationInventory;
        if (_automaticEconomy?.UseExperimentalLocalMarginalAllocation == true &&
            (!enableLocalPriceAllocation || minerals is null || allocationInventory is null))
            throw new InvalidOperationException("Marginal allocation experiment requires full signed installed-demand economy.");
        UsesLocalPriceAllocation = enableLocalPriceAllocation;
        if (enableDefaultAutomaticBase && (!enableLocalPriceAllocation || agriculture?.BasicResources is null))
            throw new InvalidOperationException("Default automatic base requires explicit local allocation and basic resources.");
        if (enableExclusiveNodeLabor && !enableDefaultAutomaticBase)
            throw new InvalidOperationException("Exclusive node labor requires the default automatic base preview.");
        _exclusiveNodeLabor = enableExclusiveNodeLabor;
        if (navalDepartureTimeMicro.HasValue && (!enableNavalContinuation || navalDepartureTimeMicro.Value == 0))
            throw new InvalidOperationException("Naval departure requires explicit continuation and positive natural duration.");
        _navalContinuation = enableNavalContinuation;
        _navalDepartureTime = navalDepartureTimeMicro;
        _navalScopes = navalScopes?.ToDictionary(p => p.Key, p => p.Value);
        _productiveScopes = productiveScopes?.ToDictionary(p => p.Key, p => p.Value);
        _defaultBase = enableDefaultAutomaticBase ? new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Automatic) : null;
        if (enableLocalPriceAllocation && experimentalAutomaticEconomy is null)
            throw new InvalidOperationException("Local allocation requires the experimental automatic mode.");
        if (_automaticEconomy is not null && agriculture is null)
            throw new InvalidOperationException("Experimental automatic base requires crop policy.");
        if (automaticOperations is not null && _automaticEconomy is null)
            throw new InvalidOperationException("Automatic operations require the experimental allocator.");
        automaticOperations?.RequireValid();
        if (agriculture is not null && !ReferenceEquals(agriculture.Geography, router.Geography))
            throw new InvalidOperationException("Base crop scheduling requires the same signed geography.");
    }

    private sealed record Mode(PhysicalWorkerId Worker, PhysicalTacticalTileId Node,
        PhysicalWorkerActivity Activity, PhysicalWorkerOccupation Occupation,
        ulong? Project, FoundationPendingEdgeTravel? Travel, byte? Crop = null, bool Productive = false, FoundationMineralId? Mineral = null);

    private static bool Produces(PhysicalWorkerOccupation occupation) =>
        occupation is PhysicalWorkerOccupation.Agriculture or PhysicalWorkerOccupation.Forestry
            or PhysicalWorkerOccupation.Mining;

    private static WorldState Assign(WorldState world, PhysicalWorkerRuntimeRecord worker,
        PhysicalTacticalTileId tile, StrategicCellId region, PhysicalWorkerActivity activity,
        PhysicalWorkerOccupation occupation, FoundationEdgeTravelRuntimeState? journeys = null)
    {
        if (journeys is null && worker.TacticalTileId == tile && worker.CellId == region &&
            worker.Activity == activity && worker.Occupation == occupation) return world;
        var roster = new PhysicalWorkerRuntimeState(world.Workers.Workers.Select(w =>
            w.Id == worker.Id ? w.WithTacticalAssignment(tile, region, activity, occupation) : w),
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true);
        return journeys is null ? world.WithWorkers(roster) : world.WithPhysicalEdgeTravel(roster, journeys);
    }

    // Batch only independent in-place activity/occupation updates.
    // Keep the immutable roster and all WorldState validators, but invoke
    // them once for the batch instead of once per changed worker.
    private static WorldState AssignStationaryBatch(WorldState world,
        IReadOnlyDictionary<PhysicalWorkerId, Mode> changes)
    {
        if (changes.Count == 0) return world;
        using var profile = FoundationTurnProfiler.Measure("stationary_assignment_batch");
        var pending = world.EdgeTravels.Pending.Select(p => p.Worker).ToHashSet();
        int matched = 0;
        bool changed = false;
        var roster = world.Workers.Workers.Select(worker =>
        {
            if (!changes.TryGetValue(worker.Id, out var mode)) return worker;
            matched++;
            if (worker.TacticalTileId != mode.Node || pending.Contains(worker.Id) ||
                mode.Travel is not null || mode.Project.HasValue)
                throw new InvalidOperationException("Stationary batch cannot change physical tasks or locations.");
            if (worker.Activity == mode.Activity && worker.Occupation == mode.Occupation)
                return worker;
            changed = true;
            return worker.WithTacticalAssignment(mode.Node, worker.CellId, mode.Activity, mode.Occupation);
        }).ToArray();
        if (matched != changes.Count)
            throw new InvalidOperationException("Stationary batch references an unknown worker.");
        return changed ? world.WithWorkers(new PhysicalWorkerRuntimeState(roster,
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true)) : world;
    }

    // Automatic availability is marked as an idle placeholder only under
    // explicit experimental policy, then resolved on the complete timeline.
    private Mode BaseMode(PhysicalWorkerRuntimeRecord worker, FoundationWorkerBaseActivity preference)
    {
        var node = worker.TacticalTileId!.Value;
        if (preference.Mode == FoundationWorkerBaseMode.Automatic)
        {
            if (_automaticEconomy is null)
                throw new InvalidOperationException("Automatic base allocation is not activated.");
            return new(worker.Id, node, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned, null, null);
        }
        var occupation = preference.Occupation!.Value;
        if (preference.Crop.HasValue && _agriculture is null)
            throw new InvalidOperationException("Manual crop base requires agricultural policy.");
        int index = checked((int)node.FineStrategicCellId.Value - 1);
        // Provisional conservative eligibility: retain preference but do not
        // invent work/output on incompatible physical surfaces.
        bool eligible = _router.Geography.SurfaceAtIndex(index) == FoundationFineSurfaceKind.Land;
        if (eligible && preference.Mineral is { } mineral)
            eligible = _minerals!.ResolvePrimitive(node, mineral).WholeTurnOutput > 0UL;
        else if (eligible && preference.Crop is { } selected)
            eligible = _agriculture!.Resolve(node, (CropId)selected).WholeTurnOutput > 0;
        else if (eligible && occupation == PhysicalWorkerOccupation.Agriculture && _agriculture is not null)
            eligible = _agriculture.LimitByClimate(node, worker.OutputMicroPerTurn) > 0UL;
        else if (eligible && occupation == PhysicalWorkerOccupation.Forestry && _agriculture is { BasicResources: { } forest })
            eligible = _agriculture.LimitForestryByClimate(node, forest.WoodWholeTurnOutput) > 0UL;
        else if (eligible && occupation == PhysicalWorkerOccupation.Mining && _agriculture is { BasicResources: { } quarry })
            eligible = _agriculture.LimitStoneByRelief(node, quarry.StoneWholeTurnOutput) > 0UL;
        if (!eligible)
            return new(worker.Id, node, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned, null, null);
        return new(worker.Id, node, Produces(occupation) ? PhysicalWorkerActivity.Producing :
            PhysicalWorkerActivity.Other, occupation, null, null, preference.Crop, Mineral: preference.Mineral);
    }

    private (WorldState Next, FoundationPersistentWorkerSlice[] Slices, FoundationNavalLanding[] Landings) Calculate(WorldState opening, SimulationContext context)
    {
        using var profile = FoundationTurnProfiler.Measure("worker_calendar");
        if (opening.EdgeTravels.NavalVoyages is not null && !_navalContinuation)
            throw new InvalidOperationException("Naval ledger requires explicit naval calendar continuation.");
        if (!opening.WorkerOrders.IsInitialized || !opening.EdgeTravels.IsInitialized ||
            !opening.Constructions.IsInitialized)
            throw new InvalidOperationException("Persistent scheduling requires deployed ledgers.");
        // Reject unresolved policies before any timeline work, even if a task
        // would consume the entire turn. Only the opt-in fallback is implicit.
        if (_minerals is not null && opening.WorldBinding != _minerals.WorldBinding)
            throw new InvalidOperationException("Mineral calendar requires its own signed world binding.");
        foreach (var q in opening.WorkerOrders.Queues)
            if (q.BaseActivity?.Mineral is not null && _minerals is null)
                throw new InvalidOperationException("Explicit mineral calendar execution is not activated.");
            else if (q.BaseActivity is { } b && ((b.Mode == FoundationWorkerBaseMode.Automatic && _automaticEconomy is null) ||
                (b.Crop.HasValue && _agriculture is null)))
                throw new InvalidOperationException("Base activity execution policy is unavailable.");
        if (_navalDepartureTime.HasValue && opening.EdgeTravels.NavalVoyages is null)
            throw new InvalidOperationException("Naval departure requires explicit ledger deployment.");
        if (_navalScopes is not null && opening.Civilizations.Civilizations.Any(c => !_navalScopes.ContainsKey(c)))
            throw new InvalidOperationException("Naval knowledge scope must cover each participant.");
        if (_productiveScopes is not null && opening.Civilizations.Civilizations.Any(c => !_productiveScopes.ContainsKey(c)))
            throw new InvalidOperationException("Productive knowledge scope must cover each participant.");
        if (opening.EdgeTravels.PriorWork is not null && !_navalDepartureTime.HasValue)
            throw new InvalidOperationException("Prior naval work requires continued departure policy.");
        if (opening.EdgeTravels.PriorWorkTurn is { } priorTurn && priorTurn != context.Turn.Value - 1UL)
            throw new InvalidOperationException("Stale naval work evidence.");
        var state = opening;
        var slices = new List<FoundationPersistentWorkerSlice>();
        var landings = new List<FoundationNavalLanding>();
        var automaticStarts = new Dictionary<PhysicalWorkerId, uint>();
        // Turn-local labor reservations, not territorial title or transit rights.
        // First actual candidate boundary claims the node for this turn.
        var workOwners = new Dictionary<PhysicalTacticalTileId, CivilizationId>();
        var participants = opening.Civilizations.Civilizations.OrderBy(c => c.Value).ToArray();
        var ranks = new Dictionary<CivilizationId, int>();
        if (_exclusiveNodeLabor)
        {
            int first = (int)((context.Turn.Value - 1UL) % (ulong)participants.Length);
            for (int i = 0; i < participants.Length; i++)
                ranks.Add(participants[(first + i) % participants.Length], i);
        }
        uint now = 0;
        while (now < Whole)
        {
            // Independent base assignments can be prepared together at each
            // event boundary, including mixed turns. Only workers without a
            // queued task or pending crossing qualify. BaseMode reads only
            // this worker's node and fixed policy/geography; the router and
            // crossing quote do not depend on other workers' occupations.
            // Preserve every task transition, revision, slice and event order.
            var availableWorkers = state.Workers.Workers.ToDictionary(w => w.Id);
            var crossingWorkers = state.EdgeTravels.Pending.Select(p => p.Worker).ToHashSet();
            if (state.EdgeTravels.NavalVoyages is { } activeVessels)
                crossingWorkers.UnionWith(activeVessels.Select(v => v.Worker));
            var baseChanges = new Dictionary<PhysicalWorkerId, Mode>();
            foreach (var q in state.WorkerOrders.Queues)
                if (q.Orders.Count == 0 && !crossingWorkers.Contains(q.Worker) &&
                    EffectiveBase(q.BaseActivity) is { } preference)
                    baseChanges.Add(q.Worker, BaseMode(availableWorkers[q.Worker], preference));
            state = AssignStationaryBatch(state, baseChanges);
            var modes = new List<Mode>();
            var automaticCandidates = new HashSet<PhysicalWorkerId>();
            foreach (var id in state.Workers.Workers.Select(w => w.Id).ToArray())
            {
                while (true)
                {
                    var worker = state.Workers.Workers.Single(w => w.Id == id);
                    var node = worker.TacticalTileId!.Value;
                    var occupation = worker.Occupation!.Value;
                    var queue = state.WorkerOrders.Queues.Single(q => q.Worker == id);
                    var pending = state.EdgeTravels.Pending.SingleOrDefault(p => p.Worker == id);
                    // An existing physical crossing always finishes before a new order.
                    if (pending is not null)
                    {
                        modes.Add(new(id, node, PhysicalWorkerActivity.Traveling, occupation, null, pending));
                        break;
                    }
                    var head = queue.Orders.FirstOrDefault();
                    if (state.EdgeTravels.NavalVoyages?.Any(v => v.Worker == id) == true)
                    {
                        // Already embarked: preserve the vessel even without
                        // a reachable landing order. Never work while afloat.
                        if (head is { Kind: FoundationWorkerOrderKind.Move, Destination: { } goal } &&
                            _router.NavalTransitions.FindNextLandingStep(node, goal, _navalScopes?[worker.Owner]) is { } stepTo)
                        {
                            if (!queue.ActiveOrderId.HasValue)
                                state = state.StartWorkerOrder(worker.Owner, id);
                            state = _router.NavalTransitions.StartNext(state, id, stepTo);
                            pending = state.EdgeTravels.Pending.Single(p => p.Worker == id);
                        }
                        modes.Add(new(id, node, PhysicalWorkerActivity.Traveling, occupation, null, pending));
                        break;
                    }
                    if (head is null)
                    {
                        if (EffectiveBase(queue.BaseActivity) is { } preference)
                        {
                            var mode = BaseMode(worker, preference);
                            if (preference.Mode == FoundationWorkerBaseMode.Automatic)
                            {
                                if (!_exclusiveNodeLabor) automaticStarts.TryAdd(id, now);
                                else if (_router.Geography.SurfaceAtIndex(checked((int)node.FineStrategicCellId.Value - 1)) ==
                                    FoundationFineSurfaceKind.Land) automaticCandidates.Add(id);
                            }
                            state = Assign(state, worker, node, worker.CellId, mode.Activity, mode.Occupation);
                            modes.Add(mode);
                        }
                        else modes.Add(new(id, node, worker.Activity, occupation, null, null));
                        break;
                    }
                    if (!queue.ActiveOrderId.HasValue)
                        state = state.StartWorkerOrder(worker.Owner, id);
                    if (head.Kind == FoundationWorkerOrderKind.Occupation)
                    {
                        var nextOccupation = head.Occupation!.Value;
                        var activity = Produces(nextOccupation) ? PhysicalWorkerActivity.Producing : PhysicalWorkerActivity.Other;
                        state = Assign(state, worker, node, worker.CellId, activity, nextOccupation);
                        // Continuous occupation remains the active head until explicit interruption.
                        modes.Add(new(id, node, activity, nextOccupation, null, null, head.Crop));
                        break;
                    }
                    if (head.Kind == FoundationWorkerOrderKind.Build &&
                        state.Constructions.Projects.Single(p => p.Id == head.ProjectId).IsComplete)
                    {
                        state = state.CompleteWorkerOrder(worker.Owner, id, head.Id);
                        continue;
                    }
                    if (head.Kind == FoundationWorkerOrderKind.BuildProductive &&
                        state.ProductiveInfrastructure.Projects.Single(p => p.Id == head.ProjectId).IsComplete)
                    {
                        state = state.CompleteWorkerOrder(worker.Owner, id, head.Id);
                        continue;
                    }
                    var plan = head.Kind is FoundationWorkerOrderKind.Build or FoundationWorkerOrderKind.BuildProductive
                        ? _router.Plan(state, id, head.Kind == FoundationWorkerOrderKind.BuildProductive
                            ? (_productiveScopes ?? _navalScopes)?[worker.Owner] : _navalScopes?[worker.Owner])
                        : _router.PlanMove(state, id, head.Destination!.Value, _navalScopes?[worker.Owner]);
                    if (plan.Status == FoundationConstructionApproachStatus.AtSite)
                    {
                        if (head.Kind == FoundationWorkerOrderKind.Move)
                        {
                            state = state.CompleteWorkerOrder(worker.Owner, id, head.Id);
                            continue;
                        }
                        state = Assign(state, worker, node, worker.CellId,
                            PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned);
                        modes.Add(new(id, node, PhysicalWorkerActivity.Other,
                            PhysicalWorkerOccupation.Unassigned,
                            head.ProjectId, null, Productive: head.Kind == FoundationWorkerOrderKind.BuildProductive));
                        break;
                    }
                    if (plan.Status == FoundationConstructionApproachStatus.RouteAvailable)
                    {
                        // R166 quote from opening infrastructure; activation is deferred
                        // until after the entire timeline, so state transport is unchanged.
                        var (next, _) = FoundationPersistedEdgeTravelTransitions.Start(
                            state, id, plan.Path[1], _router.Movement, _router.Policy);
                        state = next;
                        var travel = state.EdgeTravels.Pending.Single(p => p.Worker == id);
                        modes.Add(new(id, node, PhysicalWorkerActivity.Traveling, occupation, null, travel));
                        break;
                    }
                    if (_navalDepartureTime is { } navalTime && head.Kind == FoundationWorkerOrderKind.Move &&
                        _router.NavalTransitions.TryDepart(state, opening, id, head.Destination!.Value,
                            context.Turn.Value, navalTime, _navalScopes?[worker.Owner]) is { } departed)
                    {
                        state = departed;
                        var crossing = state.EdgeTravels.Pending.Single(p => p.Worker == id);
                        modes.Add(new(id, node, PhysicalWorkerActivity.Traveling, PhysicalWorkerOccupation.Unassigned, null, crossing));
                        break;
                    }
                    state = Assign(state, worker, node, worker.CellId, PhysicalWorkerActivity.Other,
                        PhysicalWorkerOccupation.Unassigned);
                    modes.Add(new(id, node, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned, null, null));
                    break;
                }
            }

            if (_exclusiveNodeLabor)
            {
                bool ClaimsWork(Mode m) => m.Travel is null &&
                    m.Activity is not (PhysicalWorkerActivity.Traveling or PhysicalWorkerActivity.Military) &&
                    (automaticCandidates.Contains(m.Worker) || m.Project.HasValue ||
                    (m.Activity == PhysicalWorkerActivity.Producing && Produces(m.Occupation)) ||
                    (m.Activity == PhysicalWorkerActivity.Other &&
                        m.Occupation is PhysicalWorkerOccupation.LandTransport or PhysicalWorkerOccupation.PortOperations));
                foreach (var group in modes.Where(ClaimsWork).GroupBy(m => m.Node))
                {
                    if (!workOwners.ContainsKey(group.Key))
                        workOwners.Add(group.Key, group.Select(m => availableWorkers[m.Worker].Owner)
                            .OrderBy(c => ranks[c]).First());
                }
                for (int i = 0; i < modes.Count; i++)
                {
                    var mode = modes[i];
                    if (!ClaimsWork(mode)) continue;
                    var owner = availableWorkers[mode.Worker].Owner;
                    if (workOwners[mode.Node] == owner)
                    {
                        if (automaticCandidates.Contains(mode.Worker))
                            automaticStarts.TryAdd(mode.Worker, now);
                        continue;
                    }
                    // Retain queues/preferences. No construction progress,
                    // production or operational service from the losing claim.
                    var worker = state.Workers.Workers.Single(w => w.Id == mode.Worker);
                    state = Assign(state, worker, mode.Node, worker.CellId,
                        PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned);
                    modes[i] = new(mode.Worker, mode.Node, PhysicalWorkerActivity.Other,
                        PhysicalWorkerOccupation.Unassigned, null, null);
                }
            }
            ulong step = Whole - now;
            foreach (var m in modes.Where(m => m.Travel is not null))
                step = Math.Min(step, m.Travel!.RemainingMicro);
            var groups = modes.Where(m => m.Project.HasValue)
                .GroupBy(m => (Id: m.Project!.Value, m.Productive)).ToArray();
            ulong Remaining(ulong id, bool productive) => productive
                ? state.ProductiveInfrastructure.Projects.Single(p => p.Id == id).RemainingWorkMicro
                : state.Constructions.Projects.Single(p => p.Id == id).RemainingWorkMicro;
            foreach (var team in groups)
            {
                ulong count = (ulong)team.Count();
                ulong remaining = Remaining(team.Key.Id, team.Key.Productive);
                step = Math.Min(step, remaining / count + (remaining % count == 0 ? 0UL : 1UL));
            }
            if (step == 0) throw new InvalidOperationException("Temporal scheduler made no progress.");
            uint duration = checked((uint)step);
            var shares = new Dictionary<PhysicalWorkerId, uint>();
            foreach (var team in groups)
            {
                var ordered = team.OrderBy(m => m.Worker.Value).ToArray();
                ulong count = (ulong)ordered.Length;
                ulong used = Math.Min(Remaining(team.Key.Id, team.Key.Productive), checked(step * count));
                for (int i = 0; i < ordered.Length; i++)
                    shares[ordered[i].Worker] = checked((uint)(used / count + ((ulong)i < used % count ? 1UL : 0UL)));
                state = team.Key.Productive
                    ? state.RecordProductiveConstructionWork(team.Key.Id, used)
                    : state.WithConstructions(new FoundationConstructionRuntimeState(
                        state.Constructions.Projects.Select(p => p.Id == team.Key.Id
                            ? p with { CompletedWorkMicro = p.CompletedWorkMicro + used } : p)));
            }
            foreach (var m in modes)
            {
                uint work = m.Project.HasValue ? shares[m.Worker] : duration;
                if (work > 0) slices.Add(new FoundationPersistentWorkerSlice(m.Worker, m.Node, now,
                    work, m.Activity, m.Occupation, m.Productive ? null : m.Project, m.Crop)
                    { ProductiveProjectId = m.Productive ? m.Project : null, Mineral = m.Mineral });
                if (work < duration)
                {
                    // Team completion can leave a sub-micro remainder for a
                    // subset of builders. Preserve existing idle rounding
                    // for this interval; no overlapping or invented effort.
                    slices.Add(new(m.Worker, m.Node, now + work, duration - work,
                        PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned, null));
                }
                if (m.Travel is not { } t) continue;
                if (state.EdgeTravels.NavalVoyages?.Any(v => v.Worker == m.Worker) == true)
                {
                    var advance = _router.NavalTransitions.Advance(state, m.Worker, step);
                    if (advance.UsedMicro != step || advance.ResidualMicro != 0)
                        throw new InvalidOperationException("Naval crossing must respect the shared event boundary.");
                    state = advance.State;
                    if (advance.Landed is { } landed)
                        landings.Add(new(landed, t.Destination, now + duration));
                    continue;
                }
                var worker = state.Workers.Workers.Single(w => w.Id == m.Worker);
                var remaining = t.RemainingMicro - step;
                if (_router.Movement.CheckEdge(t.Source, t.Destination) != t.Edge)
                    throw new InvalidOperationException("Invalid canonical crossing.");
                var ledger = state.EdgeTravels.Replace(m.Worker, remaining == 0 ? null : t with { RemainingMicro = remaining });
                var destination = remaining == 0 ? t.Destination : t.Source;
                state = Assign(state, worker, destination,
                    _router.Movement.PresentationRegion(destination, worker.CellId),
                    remaining == 0
                        ? (Produces(m.Occupation) ? PhysicalWorkerActivity.Producing : PhysicalWorkerActivity.Other)
                        : PhysicalWorkerActivity.Traveling,
                    m.Occupation, ledger);
            }
            now += duration;
        }
        // Release completed finite orders even on the exact turn boundary.
        foreach (var q in state.WorkerOrders.Queues.ToArray())
        {
            var head = q.Orders.FirstOrDefault();
            if (head is null || q.ActiveOrderId != head.Id) continue;
            var worker = state.Workers.Workers.Single(w => w.Id == q.Worker);
            if ((head.Kind == FoundationWorkerOrderKind.Build &&
                state.Constructions.Projects.Single(p => p.Id == head.ProjectId).IsComplete &&
                !state.EdgeTravels.Pending.Any(p => p.Worker == q.Worker)) ||
                (head.Kind == FoundationWorkerOrderKind.BuildProductive &&
                state.ProductiveInfrastructure.Projects.Single(p => p.Id == head.ProjectId).IsComplete &&
                !state.EdgeTravels.Pending.Any(p => p.Worker == q.Worker)) ||
                (head.Kind == FoundationWorkerOrderKind.Move && worker.TacticalTileId == head.Destination &&
                !state.EdgeTravels.Pending.Any(p => p.Worker == q.Worker)))
                state = state.CompleteWorkerOrder(q.Owner, q.Worker, head.Id);
        }
        // At an exact turn boundary, report readiness for base work only
        // when no finite task or frozen crossing remains. No extra slice.
        var boundaryWorkers = state.Workers.Workers.ToDictionary(w => w.Id);
        var boundaryPending = state.EdgeTravels.Pending.Select(p => p.Worker).ToHashSet();
        if (state.EdgeTravels.NavalVoyages is { } boundaryVessels)
            boundaryPending.UnionWith(boundaryVessels.Select(v => v.Worker));
        var boundaryChanges = new Dictionary<PhysicalWorkerId, Mode>();
        foreach (var q in state.WorkerOrders.Queues.Where(q => EffectiveBase(q.BaseActivity) is not null &&
            q.Orders.Count == 0 && !boundaryPending.Contains(q.Worker)))
        {
            var worker = boundaryWorkers[q.Worker];
            var mode = BaseMode(worker, EffectiveBase(q.BaseActivity)!);
            if (_exclusiveNodeLabor && workOwners.TryGetValue(mode.Node, out var owner) && owner != worker.Owner)
                mode = new(mode.Worker, mode.Node, PhysicalWorkerActivity.Other,
                    PhysicalWorkerOccupation.Unassigned, null, null);
            boundaryChanges.Add(q.Worker, mode);
        }
        state = AssignStationaryBatch(state, boundaryChanges);
        if (automaticStarts.Count > 0)
        {
            // Other workers' event boundaries can split a continuous idle
            // suffix. Allocate that suffix once, not once per unrelated event.
            foreach (var item in automaticStarts.OrderBy(x => x.Key.Value))
            {
                var suffix = slices.Where(s => s.Worker == item.Key && s.StartMicro >= item.Value)
                    .OrderBy(s => s.StartMicro).ToArray();
                if (suffix.Length == 0 || suffix[0].StartMicro != item.Value ||
                    suffix.Any(s => s.Node != suffix[0].Node || s.Activity != PhysicalWorkerActivity.Other ||
                        s.Occupation != PhysicalWorkerOccupation.Unassigned || s.ProjectId.HasValue || s.ProductiveProjectId.HasValue || s.Crop.HasValue || s.Mineral.HasValue) ||
                    suffix.Aggregate(0UL, (sum, s) => sum + s.DurationMicro) != Whole - item.Value)
                    throw new InvalidOperationException("Automatic base must occupy only the stationary available suffix.");
                slices.RemoveAll(s => s.Worker == item.Key && s.StartMicro >= item.Value);
                slices.Add(suffix[0] with { DurationMicro = Whole - item.Value });
            }
            var intervals = automaticStarts.OrderBy(x => x.Key.Value)
                .Select(x => new FoundationBaseMarginalInterval(x.Key, x.Value)).ToArray();
            FoundationPersistentWorkerSlice[] calendar;
            using (FoundationTurnProfiler.Measure("automatic_allocation"))
                calendar = UsesLocalPriceAllocation
                ? FoundationLocalBaseCalendarPlanner.Plan(opening, _router.Incidence,
                    _router.Geography, _automaticEconomy!, slices, intervals, _agriculture!, _minerals, _allocationInventory)
                : FoundationFrozenMarginalRevenueEstimator.Plan(opening, _router.Incidence,
                    _router.Geography, _automaticEconomy!, slices, intervals, _agriculture!, _automaticOperations,
                    context.Turn.Value - 1UL).Calendar.ToArray();
            slices = calendar.OrderBy(s => s.StartMicro).ThenBy(s => s.Worker.Value).ToList();
            var selections = slices.ToDictionary(s => (s.Worker, s.StartMicro));
            var workers = state.Workers.Workers.ToDictionary(w => w.Id);
            var queues = state.WorkerOrders.Queues.ToDictionary(q => q.Worker);
            var pending = state.EdgeTravels.Pending.Select(t => t.Worker).ToHashSet();
            var changes = new Dictionary<PhysicalWorkerId, Mode>();
            foreach (var item in intervals)
            {
                var selected = selections[(item.Worker, item.StartMicro)];
                var worker = workers[item.Worker];
                if (worker.TacticalTileId != selected.Node || pending.Contains(item.Worker) ||
                    queues[item.Worker].Orders.Count != 0)
                    throw new InvalidOperationException("Automatic base cannot supersede a physical task.");
                changes.Add(item.Worker, new Mode(item.Worker, selected.Node, selected.Activity,
                    selected.Occupation, null, null, selected.Crop, Mineral: selected.Mineral));
            }
            state = AssignStationaryBatch(state, changes);
        }
        foreach (var p in state.Constructions.Projects.Where(p => p.IsComplete && !p.IsActivated).ToArray())
            state = state.ActivateCompletedConstruction(p.Id);
        foreach (var p in state.ProductiveInfrastructure.Projects.Where(p => p.IsComplete && !p.IsActivated).ToArray())
            state = state.ActivateCompletedProductiveConstruction(p.Id);
        if (_navalDepartureTime.HasValue)
        {
            var owners = opening.Workers.Workers.ToDictionary(w => w.Id, w => w.Owner);
            var evidence = FoundationClosedNodeWorkProjector.Capture(slices, owners);
            state = state.WithPhysicalEdgeTravel(state.Workers,
                state.EdgeTravels.WithPriorWork(context.Turn.Value, evidence));
        }
        return (state.AdvanceRevision(), slices.ToArray(), landings.ToArray());
    }

    public (WorldState Next, FoundationPersistentWorkerTurnEvent Event) Record(WorldState opening, SimulationContext context)
    {
        var (next, slices, landings) = Calculate(opening, context);
        return (next, new FoundationPersistentWorkerTurnEvent(EventId.ForSystemPhase(context.Turn, StablePhaseId, 2UL),
            Hasher.Compute(opening), Hasher.Compute(next), Array.AsReadOnly(slices))
            { NavalLandings = Array.AsReadOnly(landings) });
    }

    public WorldState Execute(WorldState state, ISimulationEvent simulationEvent, SimulationContext context)
    {
        if (simulationEvent is not FoundationPersistentWorkerTurnEvent ev ||
            ev.Id != EventId.ForSystemPhase(context.Turn, StablePhaseId, 2UL) || Hasher.Compute(state) != ev.Before)
            throw new InvalidOperationException("Stale persistent worker timeline.");
        var (next, actual) = Record(state, context);
        if (actual.After != ev.After || !actual.Slices.SequenceEqual(ev.Slices) ||
            !actual.NavalLandings.SequenceEqual(ev.NavalLandings))
            throw new InvalidOperationException("Persistent worker timeline replay diverged.");
        return next;
    }
}
