using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>
/// A worker spends this fraction of ONE turn associated with this physical
/// node. During edge travel, time is attributed to the departure node until
/// arrival. Productive effort is only the usable remainder after travel.
/// The slices are INPUT evidence from a future authoritative time/movement
/// integrator; this projector never fabricates a path or travel duration.
/// </summary>
public sealed record FoundationWorkerTemporalNodeSlice(
    PhysicalWorkerId Worker,
    PhysicalTacticalTileId Node,
    uint PresenceMicro,
    uint ProductiveEffortMicro,
    PhysicalWorkerActivity DemandActivity,
    PhysicalWorkerOccupation? SliceOccupation = null);

public sealed record FoundationPhysicalPresenceBucket(
    CivilizationId Owner,
    PhysicalTacticalTileId Node,
    ulong PresenceMicro,
    ulong ProductiveEffortMicro);

public sealed record FoundationPhysicalPresenceDemand(
    CivilizationId Owner,
    PhysicalTacticalTileId Node,
    CommodityId Commodity,
    ulong DemandMicro);

// Internal evidence at exactly the existing per-worker/node/item rounding
// boundary. Never published as a foreign worker read model.
internal sealed record FoundationWorkerDemandContribution(
    PhysicalWorkerId Worker, CivilizationId Owner, PhysicalTacticalTileId Node,
    CommodityId Commodity, ulong DemandMicro);

public sealed class FoundationPhysicalTemporalPresenceReport
{
    public string BaselineIdentity { get; }
    public string ScheduleDigest { get; }
    public IReadOnlyList<FoundationPhysicalPresenceBucket> Buckets { get; }
    public IReadOnlyList<FoundationPhysicalPresenceDemand> Demand { get; }
    public ulong WorkerTurnMicro { get; }
    internal IReadOnlyList<FoundationWorkerDemandContribution>? WorkerDemandContributions { get; }
    public bool IsCommitted => false;

    internal FoundationPhysicalTemporalPresenceReport(
        string baseline, string scheduleDigest,
        FoundationPhysicalPresenceBucket[] buckets,
        FoundationPhysicalPresenceDemand[] demand, ulong workerTurnMicro,
        FoundationWorkerDemandContribution[]? workerDemandContributions = null)
    {
        BaselineIdentity = baseline;
        ScheduleDigest = scheduleDigest;
        Buckets = Array.AsReadOnly(buckets);
        Demand = Array.AsReadOnly(demand);
        WorkerTurnMicro = workerTurnMicro;
        WorkerDemandContributions = workerDemandContributions is null ? null :
            Array.AsReadOnly(workerDemandContributions);
    }
}

/// <summary>
/// The world has a fixed number of birth SLOTS equal to surviving
/// civilizations. A slot is drawn from PHYSICAL worker-time by
/// (civilization, node), including temporary construction sites, pass-through
/// locations and places without a formal city. This is not a home census.
/// </summary>
public sealed record FoundationPhysicalPresenceBirth(
    ulong Sequence,
    CivilizationId Owner,
    PhysicalTacticalTileId NatalNode,
    FoundationCityId? NatalCity);

public sealed class FoundationPhysicalPresenceGrowthPlan
{
    public string BaselineIdentity { get; }
    public string ScheduleDigest { get; }
    public ulong Turn { get; }
    public IReadOnlyList<FoundationPhysicalPresenceBirth> Births { get; }
    public bool IsCommitted => false;

    internal FoundationPhysicalPresenceGrowthPlan(
        string baseline, string digest, ulong turn,
        FoundationPhysicalPresenceBirth[] births)
    {
        BaselineIdentity = baseline;
        ScheduleDigest = digest;
        Turn = turn;
        Births = Array.AsReadOnly(births);
    }
}

public static class FoundationPhysicalPresenceDemographicProjector
{
    public const uint WholeTurnMicro = 1_000_000U;

    /// <summary>
    /// Crossing an edge may consume the first 40% of a turn. The remainder
    /// is usable productive effort at the destination on that SAME turn.
    /// Each slice's demand is located where the time is attributed.
    /// </summary>
    public static IReadOnlyList<FoundationWorkerTemporalNodeSlice>
        ArrivalWithinTurn(PhysicalWorkerId worker,
            PhysicalTacticalTileId departure, PhysicalTacticalTileId arrival,
            uint remainingTravelMicro)
    {
        if (!worker.IsValid || !departure.IsValid || !arrival.IsValid ||
            departure == arrival ||
            departure.FineGoldbergParameters != arrival.FineGoldbergParameters ||
            remainingTravelMicro == 0U ||
            remainingTravelMicro > WholeTurnMicro)
            throw new ArgumentException("Arrival requires a real adjacent-edge time fragment and compatible distinct physical nodes.");
        var segments = new List<FoundationWorkerTemporalNodeSlice>
        {
            new(worker, departure, remainingTravelMicro, 0U,
                PhysicalWorkerActivity.Traveling)
        };
        uint usable = WholeTurnMicro - remainingTravelMicro;
        if (usable > 0U)
            segments.Add(new FoundationWorkerTemporalNodeSlice(
                worker, arrival, usable, usable,
                PhysicalWorkerActivity.Producing));
        return Array.AsReadOnly(segments.ToArray());
    }

    public static FoundationPhysicalTemporalPresenceReport Project(
        WorldState baseline,
        IReadOnlyList<FoundationWorkerTemporalNodeSlice> slices,
        FoundationActivityCommodityDemandPolicy demandPolicy,
        IReadOnlyDictionary<PhysicalWorkerId, PhysicalWorkerOccupation>? occupationOverrides = null,
        bool retainWorkerDemand = false)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(slices);
        ArgumentNullException.ThrowIfNull(demandPolicy);
        if (baseline.WorldBinding is null ||
            !baseline.Workers.HasAuthoritativeTacticalLocations ||
            !baseline.Workers.HasAuthoritativeOccupations ||
            slices.Count == 0)
            throw new ArgumentException(
                "Physical temporal presence needs a real bound v11 workforce and nonempty worker-time evidence.");

        // R170: only verified beginning-of-turn local reassignment events
        // may supply a different occupation for demand classification.
        var effectiveOccupations = occupationOverrides ??
            new Dictionary<PhysicalWorkerId, PhysicalWorkerOccupation>();
        var workers = baseline.Workers.Workers.ToDictionary(w => w.Id);
        if (effectiveOccupations.Any(p =>
                !workers.ContainsKey(p.Key) ||
                !Enum.IsDefined(p.Value) ||
                p.Value == PhysicalWorkerOccupation.Unassigned))
            throw new InvalidOperationException("Invalid temporal occupation override.");
        var fines = workers.Values.FirstOrDefault()?.TacticalTileId
            ?.FineGoldbergParameters;
        if (workers.Count == 0 || fines is null)
            throw new ArgumentException("No physical workforce available.");

        if (slices.Any(s => s is null))
            throw new ArgumentException("Worker-time evidence may not contain null segments.", nameof(slices));
        var ordered = slices.OrderBy(s => s.Worker.Value)
            .ThenBy(s => s.Node.FineStrategicCellId.Value)
            .ThenBy(s => (uint)s.DemandActivity)
            .ThenBy(s => s.PresenceMicro)
            .ThenBy(s => s.ProductiveEffortMicro)
            .ThenBy(s => s.SliceOccupation).ToArray();

        var times = new Dictionary<PhysicalWorkerId, ulong>();
        var grouped = new Dictionary<
            (CivilizationId Owner, PhysicalTacticalTileId Node),
            (ulong Presence, ulong Effort)>();
        var demandNumerators = new Dictionary<
            (PhysicalWorkerId Worker, CivilizationId Owner,
             PhysicalTacticalTileId Node, CommodityId Item), UInt128>();

        // A canonical digest makes two different time histories with the same
        // worker positions distinguishable in a deterministic lottery.
        var evidence = new StringBuilder("GA-NEXT-R164-PRESENCE-V1|");
        foreach (var slice in ordered)
        {
            if (slice is null || !workers.TryGetValue(slice.Worker, out var person) ||
                !slice.Node.IsValid || slice.Node.FineGoldbergParameters != fines.Value ||
                slice.Node.FineStrategicCellId.Value > fines.Value.StrategicCellCount ||
                slice.PresenceMicro == 0 ||
                slice.PresenceMicro > WholeTurnMicro ||
                slice.ProductiveEffortMicro > slice.PresenceMicro ||
                !Enum.IsDefined(slice.DemandActivity) ||
                (slice.SliceOccupation.HasValue && !Enum.IsDefined(slice.SliceOccupation.Value)) ||
                (slice.ProductiveEffortMicro > 0 &&
                    slice.DemandActivity != PhysicalWorkerActivity.Producing) ||
                (slice.DemandActivity == PhysicalWorkerActivity.Producing &&
                    (slice.SliceOccupation ?? (effectiveOccupations.TryGetValue(slice.Worker, out var assigned)
                        ? assigned : person.Occupation)) is not
                        (PhysicalWorkerOccupation.Agriculture or
                         PhysicalWorkerOccupation.Forestry or
                         PhysicalWorkerOccupation.Mining)))
                throw new ArgumentException(
                    "Temporal slices must identify valid people, physical nodes, time and effort.",
                    nameof(slices));

            times[slice.Worker] = checked(
                times.GetValueOrDefault(slice.Worker) + slice.PresenceMicro);
            var key = (person.Owner, slice.Node);
            var old = grouped.GetValueOrDefault(key);
            grouped[key] = (
                checked(old.Presence + slice.PresenceMicro),
                checked(old.Effort + slice.ProductiveEffortMicro));

            var effectiveOccupation = slice.SliceOccupation ??
                (effectiveOccupations.TryGetValue(slice.Worker, out var assignedOccupation)
                    ? assignedOccupation : person.Occupation);
            var profile = slice.DemandActivity switch
            {
                PhysicalWorkerActivity.Producing => effectiveOccupation switch
                {
                    PhysicalWorkerOccupation.Agriculture =>
                        FoundationPhysicalDemandProfile.AgricultureProduction,
                    PhysicalWorkerOccupation.Forestry =>
                        FoundationPhysicalDemandProfile.ForestryProduction,
                    PhysicalWorkerOccupation.Mining =>
                        FoundationPhysicalDemandProfile.MiningProduction,
                    _ => throw new ArgumentException("Invalid producer occupation.")
                },
                PhysicalWorkerActivity.Traveling =>
                    FoundationPhysicalDemandProfile.Traveling,
                PhysicalWorkerActivity.Military =>
                    FoundationPhysicalDemandProfile.Military,
                _ => FoundationPhysicalDemandProfile.Other
            };
            foreach (var item in demandPolicy.Commodities)
            {
                // Keep the full integer numerator across segments from
                // the same worker in one market, rounding only ONCE per
                // worker/node/commodity. No fractional fictitious buyer.
                var intensity = demandPolicy.IntensityMicroPerWorker(profile, item);
                if (intensity == 0UL) continue;
                UInt128 quantity = (UInt128)person.DemandMultiplierMicro *
                    intensity * slice.PresenceMicro;
                var demandKey = (slice.Worker, person.Owner, slice.Node, item);
                demandNumerators[demandKey] = checked(
                    demandNumerators.GetValueOrDefault(demandKey) + quantity);
            }
            evidence.Append(slice.Worker.Value).Append(':')
                .Append(slice.Node.FineStrategicCellId.Value).Append(':')
                .Append(slice.PresenceMicro).Append(':')
                .Append(slice.ProductiveEffortMicro).Append(':')
                .Append((uint)slice.DemandActivity).Append('|');
            if (slice.SliceOccupation.HasValue)
                evidence.Append("S:").Append((uint)slice.SliceOccupation.Value).Append('|');
            if (effectiveOccupations.ContainsKey(slice.Worker))
                evidence.Append("O:").Append(
                    (uint)effectiveOccupations[slice.Worker]).Append('|');
        }
        if (times.Count != workers.Count ||
            times.Any(x => x.Value != WholeTurnMicro) ||
            workers.Keys.Any(x => !times.ContainsKey(x)))
            throw new ArgumentException(
                "Exactly one full turn of presence must be accounted for every existing worker.",
                nameof(slices));

        var buckets = grouped.OrderBy(x => x.Key.Owner.Value)
            .ThenBy(x => x.Key.Node.FineStrategicCellId.Value)
            .Select(x => new FoundationPhysicalPresenceBucket(
                x.Key.Owner, x.Key.Node, x.Value.Presence, x.Value.Effort))
            .ToArray();
        var individual = demandNumerators.Select(x => new FoundationWorkerDemandContribution(
            x.Key.Worker, x.Key.Owner, x.Key.Node, x.Key.Item,
            checked((ulong)(x.Value / ((UInt128)WholeTurnMicro * WholeTurnMicro)))));
        var retained = retainWorkerDemand ? individual.OrderBy(x => x.Owner.Value)
            .ThenBy(x => x.Worker.Value).ThenBy(x => x.Node.FineStrategicCellId.Value)
            .ThenBy(x => x.Commodity.Value).ToArray() : null;
        IEnumerable<FoundationWorkerDemandContribution> rows = retained is null ? individual : retained;
        var demandRows = rows
            .GroupBy(x => (x.Owner, x.Node, Item: x.Commodity))
            .OrderBy(x => x.Key.Owner.Value)
            .ThenBy(x => x.Key.Node.FineStrategicCellId.Value)
            .ThenBy(x => x.Key.Item.Value)
            .Select(g => new FoundationPhysicalPresenceDemand(
                g.Key.Owner, g.Key.Node, g.Key.Item,
                g.Aggregate(0UL, (sum, x) => checked(sum + x.DemandMicro))))
            .ToArray();
        string baselineHash = new CanonicalWorldStateHasher().Compute(baseline)
            .ToString() ?? throw new InvalidOperationException("Missing world hash.");
        var digest = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(evidence.ToString())));
        return new FoundationPhysicalTemporalPresenceReport(
            baselineHash, digest, buckets, demandRows,
            checked((ulong)workers.Count * WholeTurnMicro), retained);
    }

    public static FoundationPhysicalPresenceGrowthPlan PlanBirths(
        WorldState baseline,
        FoundationPhysicalTemporalPresenceReport presence,
        IReadOnlyList<CivilizationId> surviving,
        ulong turn)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(presence);
        ArgumentNullException.ThrowIfNull(surviving);
        if (turn == 0 || presence.IsCommitted ||
            presence.BaselineIdentity !=
                new CanonicalWorldStateHasher().Compute(baseline).ToString())
            throw new ArgumentException(
                "Births require time evidence from this exact unchanged canonical world.");
        var roster = baseline.Civilizations.Civilizations.ToHashSet();
        var owners = surviving.OrderBy(c => c.Value).ToArray();
        if (owners.Length == 0 ||
            owners.Any(x => !x.IsValid || !roster.Contains(x)) ||
            owners.Distinct().Count() != owners.Length)
            throw new ArgumentException(
                "Survivors must be distinct, valid, existing civilizations.");
        var alive = owners.ToHashSet();
        var eligible = presence.Buckets
            .Where(x => alive.Contains(x.Owner) && x.PresenceMicro > 0UL)
            .OrderBy(x => x.Owner.Value)
            .ThenBy(x => x.Node.FineStrategicCellId.Value).ToArray();
        if (eligible.Length == 0)
            throw new ArgumentException("No living worker physical presence for births.");

        ulong[] weights = eligible.Select(x => x.PresenceMicro).ToArray();
        ulong total = 0UL;
        foreach (var w in weights) total = checked(total + w);
        string key = presence.BaselineIdentity + "|" + presence.ScheduleDigest;
        var cities = baseline.CityResidences.IsInitialized
            ? baseline.CityResidences.Cities.ToDictionary(
                c => (c.Owner, c.Tile), c => c.Id)
            : new Dictionary<(CivilizationId, PhysicalTacticalTileId), FoundationCityId>();
        var results = new FoundationPhysicalPresenceBirth[owners.Length];
        for (int i = 0; i < results.Length; i++)
        {
            ulong n = Draw(key, turn, (ulong)i, total);
            int index = 0;
            while (n >= weights[index])
            {
                n -= weights[index];
                index++;
            }
            var target = eligible[index];
            results[i] = new FoundationPhysicalPresenceBirth(
                (ulong)i + 1UL, target.Owner, target.Node,
                cities.TryGetValue((target.Owner, target.Node), out var city)
                    ? city : null);
            weights[index] = checked(weights[index] + WholeTurnMicro);
            total = checked(total + WholeTurnMicro);
        }
        return new FoundationPhysicalPresenceGrowthPlan(
            presence.BaselineIdentity, presence.ScheduleDigest,
            turn, results);
    }

    /// <summary>R231.9: one birth per living owner; individual waiting time
    /// selects a parent and that parent's physical presence selects the node.
    /// Both draws use the immutable opening and validated temporal evidence.</summary>
    public static (FoundationPhysicalTemporalPresenceReport Presence,
        IReadOnlyList<(PhysicalWorkerId Parent, FoundationPhysicalPresenceBirth Birth)> Births)
        PlanIndividualBirths(WorldState baseline, IReadOnlyList<FoundationWorkerTemporalNodeSlice> slices,
            FoundationActivityCommodityDemandPolicy demand, ulong turn)
    {
        if (turn == 0 || baseline.Workers.Workers.Any(w => !w.BirthWaitTurns.HasValue))
            throw new InvalidOperationException("Individual demographic mode requires complete waiting counters.");
        var presence = Project(baseline, slices, demand);
        var byWorker = slices.ToLookup(s => s.Worker);
        var cities = baseline.CityResidences.IsInitialized
            ? baseline.CityResidences.Cities.ToDictionary(c => (c.Owner, c.Tile), c => c.Id)
            : new Dictionary<(CivilizationId, PhysicalTacticalTileId), FoundationCityId>();
        string key = "R2319-INDIVIDUAL|" + presence.BaselineIdentity + "|" + presence.ScheduleDigest;
        var result = new List<(PhysicalWorkerId Parent, FoundationPhysicalPresenceBirth Birth)>();
        foreach (var group in baseline.Workers.Workers.GroupBy(w => w.Owner).OrderBy(g => g.Key.Value))
        {
            var candidates = group.OrderBy(w => w.Id.Value).ToArray();
            ulong total = candidates.Aggregate(0UL, (sum, w) => checked(sum + w.BirthWaitTurns!.Value + 1UL));
            ulong pick = Draw(key + "|PARENT", turn, group.Key.Value, total);
            var parent = candidates[0];
            foreach (var candidate in candidates)
            {
                ulong weight = checked(candidate.BirthWaitTurns!.Value + 1UL);
                if (pick < weight) { parent = candidate; break; }
                pick -= weight;
            }
            var nodes = byWorker[parent.Id].GroupBy(s => s.Node)
                .OrderBy(g => g.Key.FineStrategicCellId.Value)
                .Select(g => (Node: g.Key, Weight: g.Aggregate(0UL, (sum, s) => checked(sum + s.PresenceMicro)))).ToArray();
            ulong nodePick = Draw(key + "|NODE", turn, group.Key.Value, WholeTurnMicro);
            var node = nodes[0].Node;
            foreach (var candidate in nodes)
            {
                if (nodePick < candidate.Weight) { node = candidate.Node; break; }
                nodePick -= candidate.Weight;
            }
            result.Add((parent.Id, new FoundationPhysicalPresenceBirth(
                checked((ulong)result.Count + 1UL), group.Key, node,
                cities.TryGetValue((group.Key, node), out var city) ? city : null)));
        }
        return (presence, Array.AsReadOnly(result.ToArray()));
    }

    public const ulong AutomaticDemographicParityLastTurn = 12UL;

    /// <summary>R239D: global weighted sampling without replacement, using
    /// only positive eligible opening weights. No owner quotas or bootstrap.
    /// Candidate ordering and the draw domain are deterministic.</summary>
    public static IReadOnlyList<PhysicalWorkerId> SelectGlobalAutomaticParents(
        IEnumerable<(PhysicalWorkerId Worker, ulong Weight)> candidates, int birthCap,
        string source, ulong turn)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (birthCap < 0 || turn <= AutomaticDemographicParityLastTurn || string.IsNullOrWhiteSpace(source))
            throw new ArgumentException("Invalid global birth draw context.");
        var rows = candidates.OrderBy(c => c.Worker.Value).ToArray();
        if (rows.Any(c => !c.Worker.IsValid) || rows.Select(c => c.Worker).Distinct().Count() != rows.Length)
            throw new ArgumentException("Invalid or duplicated global parent.");
        var weights = rows.Select(c => c.Weight).ToArray();
        ulong total = weights.Aggregate(0UL, (sum, weight) => checked(sum + weight));
        var selected = new List<PhysicalWorkerId>();
        for (int ordinal = 0; ordinal < birthCap && total > 0UL; ordinal++)
        {
            ulong pick = Draw(source + "|GLOBAL-PARENT", turn, checked((ulong)ordinal + 1UL), total);
            for (int i = 0; i < rows.Length; i++)
            {
                ulong weight = weights[i];
                if (pick < weight)
                {
                    selected.Add(rows[i].Worker);
                    weights[i] = 0UL;
                    total -= weight;
                    break;
                }
                pick -= weight;
            }
        }
        return Array.AsReadOnly(selected.ToArray());
    }

    /// <summary>R239C/D: zero-based opening waiting weights; independent
    /// owner pools for closes 1–12, then a single global pool with a budget
    /// equal to the registered civilization census. A zero total never
    /// creates a birth or deferred credit.
    /// Only actual non-travel presence on traversable land is eligible.</summary>
    public static (FoundationPhysicalTemporalPresenceReport Presence,
        IReadOnlyList<(PhysicalWorkerId Parent, FoundationPhysicalPresenceBirth Birth)> Births)
        PlanAutomaticBirths(WorldState baseline, IReadOnlyList<FoundationWorkerTemporalNodeSlice> slices,
            FoundationActivityCommodityDemandPolicy demand, FoundationFineFirstPhysicalGeography fine, ulong turn)
    {
        ArgumentNullException.ThrowIfNull(fine);
        if (turn == 0UL || baseline.PurchasedDemography.IsInitialized ||
            baseline.CityResidences.IsInitialized ||
            baseline.Workers.Workers.Any(w => !w.BirthWaitTurns.HasValue || w.UniformCityDemography))
            throw new InvalidOperationException("Automatic births require the zero-based individual physical census.");
        var presence = Project(baseline, slices, demand);
        var eligible = slices.Where(s =>
        {
            int index = checked((int)s.Node.FineStrategicCellId.Value - 1);
            return s.PresenceMicro > 0U && s.DemandActivity != PhysicalWorkerActivity.Traveling &&
                fine.SurfaceAtIndex(index) == FoundationFineSurfaceKind.Land && fine.CanTraverseOnFoot(index);
        }).ToLookup(s => s.Worker);
        string key = "R239C-AUTOMATIC|" + presence.BaselineIdentity + "|" + presence.ScheduleDigest;
        return (presence, SelectAutomaticBirths(baseline, eligible, key, turn));
    }

    // Shared exact R239C/D lottery; the caller supplies independently
    // verified eligible land presence and a bound deterministic draw key.
    internal static IReadOnlyList<(PhysicalWorkerId Parent, FoundationPhysicalPresenceBirth Birth)>
        SelectAutomaticBirths(WorldState baseline, ILookup<PhysicalWorkerId,FoundationWorkerTemporalNodeSlice> eligible,
            string key, ulong turn)
    {
        var result = new List<(PhysicalWorkerId Parent, FoundationPhysicalPresenceBirth Birth)>();
        if (turn > AutomaticDemographicParityLastTurn)
        {
            var opening = baseline.Workers.Workers.ToDictionary(w => w.Id);
            var parents = SelectGlobalAutomaticParents(opening.Values
                .Where(w => eligible.Contains(w.Id)).Select(w => (w.Id, w.BirthWaitTurns!.Value)),
                baseline.Civilizations.Civilizations.Count, key, turn);
            foreach (var id in parents)
                AddBirth(opening[id], key + "|GLOBAL-NODE", checked((ulong)result.Count + 1UL));
            return Array.AsReadOnly(result.ToArray());
        }
        foreach (var group in baseline.Workers.Workers.GroupBy(w => w.Owner).OrderBy(g => g.Key.Value))
        {
            var candidates = group.Where(w => w.BirthWaitTurns > 0UL && eligible.Contains(w.Id))
                .OrderBy(w => w.Id.Value).ToArray();
            ulong total = candidates.Aggregate(0UL, (sum, w) => checked(sum + w.BirthWaitTurns!.Value));
            if (total == 0UL) continue;
            ulong pick = Draw(key + "|PARENT", turn, group.Key.Value, total);
            var parent = candidates[0];
            foreach (var candidate in candidates)
            {
                ulong weight = candidate.BirthWaitTurns!.Value;
                if (pick < weight) { parent = candidate; break; }
                pick -= weight;
            }
            AddBirth(parent, key + "|NODE", group.Key.Value);
        }
        return Array.AsReadOnly(result.ToArray());

        void AddBirth(PhysicalWorkerRuntimeRecord parent, string nodeDomain, ulong ordinal)
        {
            var nodes = eligible[parent.Id].GroupBy(s => s.Node)
                .OrderBy(g => g.Key.FineStrategicCellId.Value)
                .Select(g => (Node: g.Key, Weight: g.Aggregate(0UL, (sum, s) => checked(sum + s.PresenceMicro))))
                .ToArray();
            ulong nodePick = Draw(nodeDomain, turn, ordinal,
                nodes.Aggregate(0UL, (sum, n) => checked(sum + n.Weight)));
            var node = nodes[0].Node;
            foreach (var candidate in nodes)
            {
                if (nodePick < candidate.Weight) { node = candidate.Node; break; }
                nodePick -= candidate.Weight;
            }
            result.Add((parent.Id, new FoundationPhysicalPresenceBirth(
                checked((ulong)result.Count + 1UL), parent.Owner, node, null)));
        }
    }

    /// <summary>R231.12: one uniform draw among distinct eligible physical
    /// nodes per owner, from the settled census. No parent or waiting weight.
    /// The caller supplies the already verified persistent calendar.</summary>
    public static IReadOnlyList<FoundationPhysicalPresenceBirth> PlanUniformCityBirths(
        WorldState settled, IReadOnlyList<FoundationPersistentWorkerSlice> slices,
        string scheduleDigest, ulong turn)
    {
        if (turn == 0 || string.IsNullOrWhiteSpace(scheduleDigest) ||
            !settled.Workers.HasAuthoritativeOccupations || !settled.WorkerOrders.IsInitialized ||
            settled.Workers.Workers.Any(w => !w.UniformCityDemography || w.BirthWaitTurns.HasValue))
            throw new InvalidOperationException("Uniform city births require the canonical settled policy and census.");
        var crossing = settled.EdgeTravels.Pending.Select(p => p.Worker).ToHashSet();
        var last = slices.GroupBy(s => s.Worker).ToDictionary(g => g.Key,
            g => g.OrderBy(s => s.StartMicro).Last());
        var queues = settled.WorkerOrders.Queues.ToDictionary(q => q.Worker);
        bool Stationary(PhysicalWorkerRuntimeRecord worker)
        {
            if (worker.Activity == PhysicalWorkerActivity.Traveling || crossing.Contains(worker.Id))
                return false;
            var q = queues[worker.Id];
            var head = q.Orders.FirstOrDefault();
            // A crossing can finish exactly at a turn boundary while a
            // multi-edge order remains active. Do not count this stopover.
            if (head is not null && q.ActiveOrderId == head.Id)
            {
                if (head.Kind == GlobalArena.Runtime.PersistentOrders.FoundationWorkerOrderKind.Move &&
                    head.Destination != worker.TacticalTileId) return false;
                if (head.Kind == GlobalArena.Runtime.PersistentOrders.FoundationWorkerOrderKind.Build &&
                    last.TryGetValue(worker.Id, out var interval) &&
                    interval.Activity == PhysicalWorkerActivity.Traveling) return false;
            }
            return true;
        }
        string key = "R23112-UNIFORM-CITY|" + new CanonicalWorldStateHasher().Compute(settled) + "|" + scheduleDigest;
        var results = new List<FoundationPhysicalPresenceBirth>();
        foreach (var group in settled.Workers.Workers.Where(Stationary)
            .GroupBy(w => w.Owner).OrderBy(g => g.Key.Value))
        {
            var nodes = group.Select(w => w.TacticalTileId!.Value).Distinct()
                .OrderBy(n => n.FineStrategicCellId.Value).ToArray();
            var node = nodes[checked((int)Draw(key, turn, group.Key.Value, (ulong)nodes.Length))];
            results.Add(new FoundationPhysicalPresenceBirth(
                checked((ulong)results.Count + 1UL), group.Key, node, null));
        }
        return Array.AsReadOnly(results.ToArray());
    }

    private static ulong Draw(string source, ulong turn, ulong ordinal,
        ulong bound)
    {
        if (bound == 0UL) throw new ArgumentOutOfRangeException(nameof(bound));
        ulong threshold = unchecked(0UL - bound) % bound;
        for (ulong retry = 0; ; retry = checked(retry + 1UL))
        {
            byte[] text = Encoding.UTF8.GetBytes(
                "GA-NEXT-R164-BIRTH-V1|" + source);
            byte[] bytes = new byte[checked(text.Length + 24)];
            text.CopyTo(bytes, 0);
            BinaryPrimitives.WriteUInt64LittleEndian(
                bytes.AsSpan(text.Length, 8), turn);
            BinaryPrimitives.WriteUInt64LittleEndian(
                bytes.AsSpan(text.Length + 8, 8), ordinal);
            BinaryPrimitives.WriteUInt64LittleEndian(
                bytes.AsSpan(text.Length + 16, 8), retry);
            var number = BinaryPrimitives.ReadUInt64LittleEndian(
                SHA256.HashData(bytes).AsSpan(0, 8));
            if (number >= threshold) return number % bound;
        }
    }
}
