using GlobalArena.Runtime;
using GlobalArena.Foundation.Agriculture;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>
/// Physical production actually available during one whole worker-turn.
/// Demand is computed separately by the existing R164 activity policy.
/// Values are micro-goods with deterministic floor rounding per worker/node.
/// </summary>
public sealed record FoundationTemporalPhysicalProduction(
    PhysicalWorkerId Worker, CivilizationId Owner,
    PhysicalTacticalTileId Node, CommodityId Commodity,
    uint EffortMicro, ulong ProducedMicro,
    PhysicalWorkerOccupation? SliceOccupation = null);

public sealed class FoundationTemporalEconomicTurnInputs
{
    public FoundationPhysicalTemporalPresenceReport Presence { get; }
    public IReadOnlyList<FoundationWorkerTemporalNodeSlice> Slices { get; }
    public IReadOnlyList<FoundationTemporalPhysicalProduction> Production { get; }
    public ulong TotalProductionMicro { get; }
    public ulong TotalPresenceMicro { get; }
    public ulong TotalProductiveEffortMicro { get; }
    public IReadOnlyDictionary<PhysicalWorkerId, PhysicalWorkerOccupation> EffectiveOccupations { get; }
    public bool IsCommitted => false;

    internal FoundationTemporalEconomicTurnInputs(
        FoundationPhysicalTemporalPresenceReport presence,
        FoundationWorkerTemporalNodeSlice[] slices,
        FoundationTemporalPhysicalProduction[] production,
        IReadOnlyDictionary<PhysicalWorkerId, PhysicalWorkerOccupation>? effectiveOccupations = null)
    {
        Presence = presence;
        Slices = Array.AsReadOnly(slices);
        Production = Array.AsReadOnly(production);
        EffectiveOccupations = new System.Collections.ObjectModel.ReadOnlyDictionary<
            PhysicalWorkerId, PhysicalWorkerOccupation>(
            new Dictionary<PhysicalWorkerId, PhysicalWorkerOccupation>(
                effectiveOccupations ?? new Dictionary<PhysicalWorkerId, PhysicalWorkerOccupation>()));
        TotalProductionMicro = production.Aggregate(0UL,
            (sum, row) => checked(sum + row.ProducedMicro));
        TotalPresenceMicro = presence.WorkerTurnMicro;
        TotalProductiveEffortMicro = production.Aggregate(0UL,
            (sum, row) => checked(sum + row.EffortMicro));
    }
}

/// <summary>
/// R168 input bridge: derives an entire turn's demand and producible supply
/// from actual R167 journal receipts, rather than the final worker snapshot.
/// Deliberately does not mint money, alter prices, or close a market cycle:
/// the existing allocator still needs an authoritative fractional input API.
/// </summary>
public static class FoundationTemporalEconomicTurnProjector
{
    // One opening-state output quote, shared by actual production and local
    // candidate ranking. Capital never changes natural suitability or effort.
    internal static (CommodityId Commodity, ulong WholeTurnOutput) ResolveOpeningOutput(
        WorldState opening, PhysicalWorkerRuntimeRecord worker, PhysicalTacticalTileId node,
        PhysicalWorkerOccupation occupation, byte? crop, FoundationAgriculturalProductionPolicy? agriculture,
        FoundationMineralId? mineral = null, FoundationMineralProductionPolicy? minerals = null)
    {
        if (mineral is { } item)
        {
            if (occupation != PhysicalWorkerOccupation.Mining || crop.HasValue ||
                minerals is null || opening.WorldBinding != minerals.WorldBinding)
                throw new InvalidOperationException("Invalid mineral output policy or work identity.");
            // Do not read the stone capital pool for a distinct mineral.
            var quote = minerals.ResolveWithCapital(opening, worker.Owner, node, item);
            if (quote.WholeTurnOutput == 0UL)
                throw new InvalidOperationException("Producing mineral slice requires an accessible deposit.");
            return quote;
        }
        var natural = agriculture is not null
            ? agriculture.ResolveActivity(worker, node, occupation, crop)
            : (Commodity: worker.Commodity, WholeTurnOutput: worker.OutputMicroPerTurn);
        if (natural.WholeTurnOutput == 0UL) return natural;
        // Opt-in technical calibration for the eight primary resources.
        // The old profiles keep their exact quote. Existing owner capital
        // is read from the corresponding pool, not the pending projects.
        if (minerals is not null && agriculture?.BasicResources is not null &&
            natural.Commodity.Value is >= 1U and <= 8U)
        {
            var technical = FoundationTechnicalProductionCatalog.For(natural.Commodity);
            ulong invested = 0UL;
            if (opening.ProductiveInfrastructure.IsInitialized)
            {
                var target = occupation switch
                {
                    PhysicalWorkerOccupation.Agriculture => FoundationProductiveActivity.Agriculture,
                    PhysicalWorkerOccupation.Forestry => FoundationProductiveActivity.Forestry,
                    PhysicalWorkerOccupation.Mining => FoundationProductiveActivity.Mining,
                    _ => throw new InvalidOperationException("Invalid technical production occupation.")
                };
                var owned = opening.ProductiveInfrastructure.Read(new FoundationProductiveTarget(node, target));
                if (opening.ProductiveInfrastructure.HasMineralReferences)
                {
                    // The shared crop K is an explicit, immutable genesis reference.
                    // All other technical references retain the catalog contract.
                    if (target == FoundationProductiveActivity.Agriculture)
                        technical = technical with { ReferenceCapitalMoneyMicro = owned.ReferenceMoneyMicro };
                    else if (owned.ReferenceMoneyMicro != technical.ReferenceCapitalMoneyMicro)
                        throw new InvalidOperationException("Productive reference differs from technical profile.");
                }
                if (owned.ReservedOwner == worker.Owner) invested = owned.ActivatedCapitalMoneyMicro;
            }
            return (natural.Commodity, technical.Output(natural.WholeTurnOutput, invested));
        }
        if (!opening.ProductiveInfrastructure.IsInitialized)
            return natural;
        FoundationProductiveActivity? activity = occupation switch
        {
            PhysicalWorkerOccupation.Agriculture => FoundationProductiveActivity.Agriculture,
            PhysicalWorkerOccupation.Forestry => FoundationProductiveActivity.Forestry,
            PhysicalWorkerOccupation.Mining => FoundationProductiveActivity.Mining,
            _ => null
        };
        if (activity is not { } productive) return natural;
        var capital = opening.ProductiveInfrastructure.Read(new FoundationProductiveTarget(node, productive));
        // Exclusive capital benefit; physical node labor admission remains a
        // separate scheduler/host contract, not a productive tariff.
        if (capital.ReservedOwner != worker.Owner || capital.ActivatedCapitalMoneyMicro == 0UL)
            return natural;
        return (natural.Commodity, FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(
            natural.WholeTurnOutput, capital.ActivatedCapitalMoneyMicro, capital.ReferenceMoneyMicro));
    }

    // One shared physical-output calculation for actual settlement and local
    // automatic allocation. Keep historic neutral arithmetic byte-compatible.
    internal static ulong ResolveProducedGoods(WorldState opening,
        PhysicalWorkerRuntimeRecord worker, ulong technicalOutputMicro, ulong durationMicro)
    {
        if (opening.HumanEfficiency is { AppliesToProduction: true } ledger)
            return checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(
                technicalOutputMicro, durationMicro,
                ledger.ReadProductionEfficiency(worker, opening.Treasury.LastSettledEconomicCycleOrdinal)));
        return checked((ulong)((UInt128)technicalOutputMicro * durationMicro /
            FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro));
    }

    internal static FoundationTemporalEconomicTurnInputs ProjectPersistent(
        WorldState start, IReadOnlyList<FoundationPersistentWorkerSlice> timeline,
        FoundationActivityCommodityDemandPolicy demandPolicy, FoundationAgriculturalProductionPolicy? agriculture = null,
        FoundationMineralProductionPolicy? minerals = null, bool allowAutomaticMinerals = false,
        WorldState? verifiedCalendarOpening = null, bool retainWorkerDemand = false,
        SuefPrimaryProduction? suefProduction = null,FoundationTerritorialProjection? territorial = null,bool tileProductivity=false,
        IReadOnlyDictionary<PhysicalWorkerId,PhysicalWorkerRuntimeRecord>? tileProductionPeople=null,
        IReadOnlyList<SuefNaturalFoodCollectionReading>? naturalCollection=null,bool allowTravelCollection=false,
        SuefRecomposedCalendarProvider? continuousProvider=null)
    {
        if(continuousProvider is not null&&(!tileProductivity||naturalCollection is null||!continuousProvider.ContinuousTerritorialExperiment||
            !ReferenceEquals(suefProduction,continuousProvider.Primary)))
            throw new ArgumentException("Continuous pressure requires the bound explicit installed-primary calendar.");
        if(naturalCollection is not null&&!tileProductivity)
            throw new ArgumentException("Collection requires installed tile productivity candidate.");
        if(tileProductivity&&(suefProduction is null||territorial is not null))
            throw new ArgumentException("Tile productivity replaces the weighted territorial law.");
        if(territorial is not null && suefProduction is null)
            throw new ArgumentException("Territorial projection requires SUEF primary production.");
        if(suefProduction is not null)
        {
            if(agriculture is not null || minerals is not null || verifiedCalendarOpening is not null)
                throw new ArgumentException("SUEF and legacy production policies cannot be combined.");
            suefProduction.Require(start,demandPolicy);
        }
        if (agriculture is null && timeline.Any(s => s.Crop.HasValue))
            throw new InvalidOperationException("Explicit crop production requires configured agricultural policy.");
        if (agriculture is not null && agriculture.Commodities.Any(c => !demandPolicy.Commodities.Contains(c)))
            throw new InvalidOperationException("Every crop requires an explicit market demand entry.");
        if (agriculture is not null && agriculture.BasicResourceCommodities.Any(c => !demandPolicy.Commodities.Contains(c)))
            throw new InvalidOperationException("Every basic resource requires explicit market demand.");
        if (minerals is not null && start.WorldBinding != minerals.WorldBinding)
            throw new InvalidOperationException("Foreign mineral output policy.");
        if (verifiedCalendarOpening is not null && (minerals is null ||
            verifiedCalendarOpening.WorldBinding != start.WorldBinding ||
            verifiedCalendarOpening.Workers.Workers.Count != start.Workers.Workers.Count))
            throw new InvalidOperationException("Mineral work requires matching verified calendar opening.");
        var intent = verifiedCalendarOpening ?? start;
        var preferences = intent.WorkerOrders.Queues.Where(q => q.BaseActivity?.Mineral is not null)
            .ToDictionary(q => q.Worker, q => q.BaseActivity!.Mineral);
        if (preferences.Count != 0 && (minerals is null || preferences.Values.Any(m =>
                !demandPolicy.Commodities.Contains(FoundationMineralCommodityCatalog.CommodityFor(m!.Value)))))
            throw new InvalidOperationException("Mineral preferences require explicit output policy and commodity demand.");
        var queues = intent.WorkerOrders.Queues.ToDictionary(q => q.Worker);
        bool MatchesMineralIntent(PhysicalWorkerId worker, FoundationMineralId mineral)
        {
            if (!queues.TryGetValue(worker, out var queue)) return false;
            if (queue.BaseActivity is { Mode: GlobalArena.Runtime.PersistentOrders.FoundationWorkerBaseMode.Manual } manual)
                return manual.Mineral == mineral;
            return allowAutomaticMinerals && queue.Orders.All(o => o.Kind != GlobalArena.Runtime.PersistentOrders.FoundationWorkerOrderKind.Occupation);
        }
        if (timeline.Any(s => s.Mineral is { } m &&
                (minerals is null || !Enum.IsDefined(m) ||
                s.Activity != PhysicalWorkerActivity.Producing || s.Occupation != PhysicalWorkerOccupation.Mining ||
                s.Crop.HasValue || s.ProjectId.HasValue || s.ProductiveProjectId.HasValue ||
                !MatchesMineralIntent(s.Worker, m) ||
                !demandPolicy.Commodities.Contains(FoundationMineralCommodityCatalog.CommodityFor(m)))) ||
            timeline.Any(s => s.Activity == PhysicalWorkerActivity.Producing &&
                preferences.TryGetValue(s.Worker, out var selected) && selected.HasValue && s.Mineral != selected))
            throw new InvalidOperationException("Invalid mineral calendar payload or missing commodity demand.");
        var people = start.Workers.Workers.ToDictionary(w => w.Id);
        foreach (var group in timeline.GroupBy(s => s.Worker))
        {
            uint cursor = 0;
            foreach (var slice in group.OrderBy(s => s.StartMicro))
            {
                if (slice.StartMicro != cursor || slice.DurationMicro == 0 ||
                    (slice.ProjectId.HasValue && slice.Activity != PhysicalWorkerActivity.Other) ||
                    ((slice.ElectricalGeneratorId.HasValue || slice.ElectricalLineEdge.HasValue) &&
                        (slice.ElectricalGeneratorId.HasValue==slice.ElectricalLineEdge.HasValue ||
                         slice.ProjectId.HasValue || slice.ProductiveProjectId.HasValue || slice.Crop.HasValue ||
                         slice.Mineral.HasValue || slice.Activity!=PhysicalWorkerActivity.Other ||
                         slice.Occupation!=PhysicalWorkerOccupation.Unassigned)) ||
                    (slice.IndustrialProjectId.HasValue && (slice.IndustrialProjectId.Value==0UL ||
                        slice.ProjectId.HasValue || slice.ProductiveProjectId.HasValue || slice.ElectricalGeneratorId.HasValue ||
                        slice.ElectricalLineEdge.HasValue || slice.Crop.HasValue || slice.Mineral.HasValue ||
                        slice.Activity!=PhysicalWorkerActivity.Other || slice.Occupation!=PhysicalWorkerOccupation.Unassigned)) ||
                    (slice.ProductiveProjectId.HasValue && (slice.ProjectId.HasValue || slice.Crop.HasValue ||
                        slice.Activity != PhysicalWorkerActivity.Other || slice.Occupation != PhysicalWorkerOccupation.Unassigned)))
                    throw new InvalidOperationException("Invalid persistent worker timeline.");
                cursor = checked(cursor + slice.DurationMicro);
            }
            if (cursor != FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro)
                throw new InvalidOperationException("Incomplete persistent worker timeline.");
        }
        var loads=territorial is null?null:FoundationTerritorialProductionLoads.FromCalendar(territorial.Policy,people.Values,timeline);
        var schedule = timeline.Select(s => new FoundationWorkerTemporalNodeSlice(
            s.Worker, s.Node, s.DurationMicro,
            s.Activity == PhysicalWorkerActivity.Producing ? s.DurationMicro : 0U,
            s.Activity, s.Occupation)).ToArray();
        var presence = FoundationPhysicalPresenceDemographicProjector.Project(start, schedule, demandPolicy, retainWorkerDemand: retainWorkerDemand);
        if(tileProductivity)
        {
            var census=tileProductionPeople??people;
            if(naturalCollection is null)return new FoundationTemporalEconomicTurnInputs(presence,schedule,
                SuefTileProductivityProjection.Project(start,suefProduction!,census,timeline));
            var ordinary=continuousProvider is null?SuefTileProductivityProjection.ProjectInstalled(start,suefProduction!,census,timeline):
                SuefContinuousTerritorialClaimAudit.Project(start,continuousProvider,census,timeline);
            var verified=allowTravelCollection?
                SuefNaturalFoodCollection.ReadIntervals(start,suefProduction!,census,timeline,
                    naturalCollection.Select(r=>(r.Worker,r.StartMicro)).ToHashSet(),true):
                SuefNaturalFoodCollection.ReadClassified(start,suefProduction!,census,timeline,
                    naturalCollection.Select(r=>r.Worker).ToHashSet());
            if(!verified.SequenceEqual(naturalCollection))
                throw new InvalidOperationException("Collection supply differs from actual classified time.");
            var productionWithCollection=ordinary.Concat(verified.Select(r=>new FoundationTemporalPhysicalProduction(
                r.Worker,r.Owner,r.Node,r.Commodity,r.DurationMicro,r.CollectedMicro,PhysicalWorkerOccupation.Agriculture)))
                .OrderBy(r=>r.Worker.Value).ThenBy(r=>r.Node.FineStrategicCellId.Value).ToArray();
            return new FoundationTemporalEconomicTurnInputs(presence,schedule,productionWithCollection);
        }
        var production = timeline.Where(s => s.Activity == PhysicalWorkerActivity.Producing)
            .GroupBy(s => (s.Worker, s.Node, SliceOccupation: s.Occupation, s.Crop, s.Mineral))
            .OrderBy(g => g.Key.Worker.Value).ThenBy(g => g.Key.Node.FineStrategicCellId.Value)
            .ThenBy(g => g.Key.SliceOccupation).ThenBy(g => g.Key.Crop).ThenBy(g => g.Key.Mineral)
            .Select(g =>
            {
                var worker = people[g.Key.Worker];
                ulong effort = g.Aggregate(0UL, (sum, s) => checked(sum + s.DurationMicro));
                var output = suefProduction is null
                    ? ResolveOpeningOutput(start, worker, g.Key.Node, g.Key.SliceOccupation, g.Key.Crop, agriculture, g.Key.Mineral, minerals)
                    : territorial is null
                        ? suefProduction.QuoteWithCapital(start,worker.Owner,g.Key.Node,g.Key.SliceOccupation,worker.Commodity)
                        : suefProduction.QuoteTerritorial(start,worker.Owner,g.Key.Node,g.Key.SliceOccupation,worker.Commodity,territorial,loads!);
                return new FoundationTemporalPhysicalProduction(worker.Id, worker.Owner, g.Key.Node,
                    output.Commodity, checked((uint)effort),
                    ResolveProducedGoods(start, worker, output.WholeTurnOutput, effort),
                    g.Key.SliceOccupation);
            }).ToArray();
        return new FoundationTemporalEconomicTurnInputs(presence, schedule, production);
    }

    public static FoundationTemporalEconomicTurnInputs Project(
        WorldState start, WorldState end,
        IReadOnlyList<FoundationEdgeTravelTurnEvent> travelEvents,
        FoundationActivityCommodityDemandPolicy demandPolicy) =>
        Project(start, end, travelEvents, Array.Empty<PhysicalTacticalWorkerMovedEvent>(),
            demandPolicy);

    /// <summary>
    /// Local activity/occupation commands are executed at the start of the
    /// collective turn: the worker's resulting state applies to its ONE
    /// complete worker-turn. They cannot share a turn with travel for
    /// the same worker or change physical location.
    /// </summary>
    public static FoundationTemporalEconomicTurnInputs Project(
        WorldState start, WorldState end,
        IReadOnlyList<FoundationEdgeTravelTurnEvent> travelEvents,
        IReadOnlyList<PhysicalTacticalWorkerMovedEvent> localEvents,
        FoundationActivityCommodityDemandPolicy demandPolicy)
    {
        ArgumentNullException.ThrowIfNull(localEvents);
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(end);
        ArgumentNullException.ThrowIfNull(travelEvents);
        ArgumentNullException.ThrowIfNull(demandPolicy);
        if (!start.EdgeTravels.IsInitialized ||
            !end.EdgeTravels.IsInitialized ||
            !start.Workers.HasAuthoritativeOccupations ||
            !end.Workers.HasAuthoritativeOccupations ||
            start.WorldBinding != end.WorldBinding ||
            start.Workers.Workers.Count != end.Workers.Workers.Count)
            throw new InvalidOperationException(
                "Temporal economy requires the same authoritative opt-in physical census.");

        var beginning = start.Workers.Workers.ToDictionary(w => w.Id);
        var ending = end.Workers.Workers.ToDictionary(w => w.Id);
        var local = new Dictionary<PhysicalWorkerId, PhysicalTacticalWorkerMovedEvent>();
        foreach (var ev in localEvents)
        {
            if (ev is null || ev.Source != ev.Destination ||
                ev.TraversedEdge.HasValue || !local.TryAdd(ev.WorkerId, ev) ||
                !beginning.TryGetValue(ev.WorkerId, out var person) ||
                !ending.TryGetValue(ev.WorkerId, out var after) ||
                person.Owner != ev.Issuer || after.Owner != ev.Issuer ||
                person.TacticalTileId != ev.Source ||
                after.TacticalTileId != ev.Destination ||
                after.Activity != ev.NextActivity ||
                after.Occupation != (ev.NextOccupation ?? person.Occupation))
                throw new InvalidOperationException(
                    "Temporal activity or occupation must match one canonical local journal event.");
        }
        if (beginning.Any(entry =>
                !ending.TryGetValue(entry.Key, out var after) ||
                entry.Value.Owner != after.Owner ||
                (entry.Value.Occupation != after.Occupation &&
                    !local.ContainsKey(entry.Key)) ||
                (entry.Value.Activity != after.Activity &&
                    !local.ContainsKey(entry.Key) &&
                    !travelEvents.Any(ev => ev.WorkerId == entry.Key)) ||
                entry.Value.Commodity != after.Commodity ||
                entry.Value.OutputMicroPerTurn != after.OutputMicroPerTurn ||
                entry.Value.DemandMultiplierMicro != after.DemandMultiplierMicro))
            throw new InvalidOperationException(
                "Unjournaled occupation, activity, or worker-economic change in temporal cycle.");
        if (!beginning.Keys.ToHashSet().SetEquals(ending.Keys))
            throw new InvalidOperationException(
                "Movement cannot create or remove an economic worker.");

        var traveled = new HashSet<PhysicalWorkerId>();
        var schedule = new List<FoundationWorkerTemporalNodeSlice>();
        foreach (var ev in travelEvents)
        {
            if (ev is null || !beginning.TryGetValue(ev.WorkerId, out var person) ||
                person.Owner != ev.Issuer || local.ContainsKey(ev.WorkerId) ||
                !traveled.Add(ev.WorkerId) ||
                ev.Receipt.TurnResult is not { } result ||
                result.Worker != ev.WorkerId ||
                result.TimeSlices.Count == 0 ||
                ev.Receipt.Worker != ev.WorkerId ||
                !ending.TryGetValue(ev.WorkerId, out var after) ||
                after.TacticalTileId != result.PhysicalTileAfterTurn)
                throw new InvalidOperationException(
                    "Temporal economic input requires one complete actual travel receipt per traveler.");
            if (result.TimeSlices[0].Node != person.TacticalTileId ||
                result.TimeSlices[0].DemandActivity != PhysicalWorkerActivity.Traveling ||
                result.TimeSlices[0].ProductiveEffortMicro != 0U ||
                result.TimeSlices.Any(s => s.Worker != person.Id) ||
                result.Arrived == end.EdgeTravels.Pending.Any(p => p.Worker == person.Id))
                throw new InvalidOperationException(
                    "Physical travel receipt contradicts starting position or persisted journey.");
            schedule.AddRange(result.TimeSlices);
        }

        foreach (var person in beginning.Values.OrderBy(w => w.Id.Value))
        {
            if (traveled.Contains(person.Id)) continue;
            var after = ending[person.Id];
            if (after.Owner != person.Owner ||
                after.TacticalTileId != person.TacticalTileId ||
                (local.TryGetValue(person.Id, out var instruction) &&
                    (instruction.Source != person.TacticalTileId ||
                     instruction.NextActivity != after.Activity)) ||
                start.EdgeTravels.Pending.Any(p => p.Worker == person.Id) ||
                end.EdgeTravels.Pending.Any(p => p.Worker == person.Id))
                throw new InvalidOperationException(
                    "Unjournaled crossing, stale traveler, or owner change in temporal cycle.");
            var productive = after.Activity == PhysicalWorkerActivity.Producing;
            schedule.Add(new FoundationWorkerTemporalNodeSlice(
                person.Id, person.TacticalTileId ??
                    throw new InvalidOperationException("Missing physical worker tile."),
                FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro,
                productive ? FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro : 0U,
                after.Activity));
        }

        var effectiveOccupations = local.Values
            .Where(ev => ev.NextOccupation.HasValue)
            .ToDictionary(ev => ev.WorkerId, ev => ev.NextOccupation!.Value);
        var report = FoundationPhysicalPresenceDemographicProjector.Project(
            start, schedule, demandPolicy, effectiveOccupations);
        // Accumulate effort at the worker/node level before one integer rounding.
        // This avoids a supply-side rounding tax from splitting identical slices.
        const ulong whole = FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro;
        var production = schedule
            .Where(s => s.ProductiveEffortMicro > 0U)
            .GroupBy(s => (s.Worker, s.Node))
            .OrderBy(g => g.Key.Worker.Value)
            .ThenBy(g => g.Key.Node.FineStrategicCellId.Value)
            .Select(g =>
            {
                var worker = beginning[g.Key.Worker];
                ulong effort = g.Aggregate(0UL,
                    (sum, s) => checked(sum + s.ProductiveEffortMicro));
                ulong amount = checked((ulong)(
                    (UInt128)worker.OutputMicroPerTurn * effort / whole));
                return new FoundationTemporalPhysicalProduction(
                    worker.Id, worker.Owner, g.Key.Node, worker.Commodity,
                    checked((uint)effort), amount);
            }).ToArray();
        return new FoundationTemporalEconomicTurnInputs(
            report, schedule.ToArray(), production, effectiveOccupations);
    }
}
