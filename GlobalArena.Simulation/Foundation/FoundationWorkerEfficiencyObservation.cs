using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Foundation.Agriculture;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Explicit QA-only snapshot of the nutrition of workers present
/// in one verified economic close. This is not canonical world state.
/// No missing reading is converted into a numeric efficiency.</summary>
public sealed class FoundationWorkerEfficiencyObservation
{
    private readonly IReadOnlyDictionary<PhysicalWorkerId,
        (CivilizationId Owner, FoundationRootNutritionFixedReading Reading)> _rows;
    public ulong SourceCycle { get; }

    private FoundationWorkerEfficiencyObservation(ulong sourceCycle,
        Dictionary<PhysicalWorkerId, (CivilizationId Owner, FoundationRootNutritionFixedReading Reading)> rows)
    {
        SourceCycle = sourceCycle;
        _rows = rows;
    }

    public static FoundationWorkerEfficiencyObservation Capture(ulong sourceCycle,
        WorldState opening, IReadOnlyList<FoundationWorkerFoodIntake> food)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentNullException.ThrowIfNull(food);
        if (sourceCycle == 0UL ||
            opening.Treasury.LastSettledEconomicCycleOrdinal != sourceCycle - 1UL)
            throw new InvalidOperationException("Observation must refer to the opening of its own close.");
        var roster = opening.Workers.Workers.ToDictionary(w => w.Id);
        var groups = food.GroupBy(r => r.Worker).ToDictionary(g => g.Key, g => g.ToArray());
        if (!groups.Keys.ToHashSet().SetEquals(roster.Keys))
            throw new InvalidOperationException("Food observations must cover exactly the closing workforce.");
        var rows = roster.ToDictionary(p => p.Key, p => (p.Value.Owner,
            FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,
                groups[p.Key].Select(r => new FoundationRootNutritionInput(
                    r.Commodity, r.ConsumedMicro, 1_000_000UL)), 11UL, 25UL)));
        return new(sourceCycle, rows);
    }

    public sealed record WorkReading(PhysicalWorkerId Worker, ulong ProductiveTimeMicro,
        BigInteger? EfficiencyMicro, BigInteger? EffectiveWorkNumerator);

    /// <summary>Project actual next-close productive intervals without changing
    /// them. Only explicitly identified post-close newborns may lack prior
    /// intake. No policy for their efficiency is assigned here.</summary>
    public IReadOnlyList<WorkReading> Project(ulong workCycle, WorldState opening,
        IEnumerable<(PhysicalWorkerId Worker, ulong ProductiveTimeMicro)> intervals,
        IReadOnlyCollection<PhysicalWorkerId> newborns)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentNullException.ThrowIfNull(intervals);
        ArgumentNullException.ThrowIfNull(newborns);
        if (workCycle <= SourceCycle || workCycle - SourceCycle != 1UL ||
            opening.Treasury.LastSettledEconomicCycleOrdinal != SourceCycle)
            throw new InvalidOperationException("Stale or same-cycle nutrition observation.");
        var roster = opening.Workers.Workers.ToDictionary(w => w.Id);
        var missing = roster.Keys.Where(id => !_rows.ContainsKey(id)).ToHashSet();
        if (newborns.Count != newborns.Distinct().Count() || !missing.SetEquals(newborns) ||
            roster.Values.Any(w => _rows.TryGetValue(w.Id, out var old) && old.Owner != w.Owner))
            throw new InvalidOperationException("Unexpected worker or owner in next opening.");
        var time = intervals.GroupBy(s => s.Worker).ToDictionary(g => g.Key,
            g => g.Aggregate(0UL, (sum, s) => checked(sum + s.ProductiveTimeMicro)));
        if (time.Any(p => !roster.ContainsKey(p.Key) || p.Value > 1_000_000UL))
            throw new InvalidOperationException("Invalid productive intervals.");
        var result = roster.Keys.OrderBy(id => id.Value).Select(id =>
        {
            ulong duration = time.GetValueOrDefault(id);
            return _rows.TryGetValue(id, out var old)
                ? new WorkReading(id, duration, old.Reading.EfficiencyMicro,
                    FoundationRootNutritionFixedPoint.WorkFromPriorClose(SourceCycle,
                        workCycle, duration, old.Reading))
                : new WorkReading(id, duration, null, null);
        }).ToArray();
        return Array.AsReadOnly(result);
    }

    public sealed record ProductionProjection(BigInteger BaselineGoodsMicro,
        BigInteger CandidateGoodsMicro, int ProductionGroups, int ObservedGroups,
        int BootstrapGroups, int ZeroEfficiencyGroups);

    /// <summary>Explicit experiment on the actual verified calendar. No
    /// second market solve, no posting of these hypothetical goods.
    /// Bootstrap is supplied explicitly, only for verified new workers.</summary>
    public ProductionProjection ProjectProduction(ulong workCycle, WorldState opening,
        IReadOnlyList<FoundationPersistentWorkerSlice> timeline,
        IReadOnlyCollection<PhysicalWorkerId> newborns,
        FoundationAgriculturalProductionPolicy agriculture,
        FoundationMineralProductionPolicy minerals, BigInteger bootstrapEfficiencyMicro)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        ArgumentNullException.ThrowIfNull(agriculture);
        ArgumentNullException.ThrowIfNull(minerals);
        if (bootstrapEfficiencyMicro.Sign < 0)
            throw new ArgumentOutOfRangeException(nameof(bootstrapEfficiencyMicro));
        var producing = timeline.Where(s => s.Activity == PhysicalWorkerActivity.Producing).ToArray();
        var reads = Project(workCycle, opening,
            producing.Select(s => (s.Worker, (ulong)s.DurationMicro)), newborns)
            .ToDictionary(r => r.Worker);
        var people = opening.Workers.Workers.ToDictionary(w => w.Id);
        var inherited = opening.HumanEfficiency is { InheritsNewbornEfficiency: true } ledger
            ? ledger.Inherited.ToDictionary(r => r.Worker)
            : null;
        if (inherited is not null)
        {
            if (!inherited.Keys.ToHashSet().SetEquals(newborns))
                throw new InvalidOperationException("Inherited efficiency must cover exactly the newborn cohort.");
            foreach (var row in inherited.Values)
                if (!_rows.TryGetValue(row.Origin, out var origin) || origin.Owner != row.Owner ||
                    origin.Reading.EfficiencyMicro != row.EfficiencyMicro || people[row.Worker].Owner != row.Owner)
                    throw new InvalidOperationException("Birth inheritance differs from independently observed origin diet.");
        }
        BigInteger baseline = BigInteger.Zero, candidate = BigInteger.Zero;
        int groups = 0, observed = 0, bootstrap = 0, zeros = 0;
        foreach (var g in producing.GroupBy(s => (s.Worker, s.Node, s.Occupation, s.Crop, s.Mineral)))
        {
            var worker = people[g.Key.Worker];
            var quote = FoundationTemporalEconomicTurnProjector.ResolveOpeningOutput(
                opening, worker, g.Key.Node, g.Key.Occupation, g.Key.Crop, agriculture,
                g.Key.Mineral, minerals);
            ulong time = g.Aggregate(0UL, (sum, s) => checked(sum + s.DurationMicro));
            var reading = reads[worker.Id].EfficiencyMicro;
            BigInteger h = reading ?? (inherited is null ? bootstrapEfficiencyMicro : inherited[worker.Id].EfficiencyMicro);
            baseline += FoundationRootNutritionFixedPoint.ProjectGoods(quote.WholeTurnOutput,
                time, FoundationRootNutritionFixedPoint.Micro);
            candidate += FoundationRootNutritionFixedPoint.ProjectGoods(quote.WholeTurnOutput, time, h);
            groups++;
            if (reading.HasValue) observed++; else bootstrap++;
            if (h.IsZero) zeros++;
        }
        return new(baseline, candidate, groups, observed, bootstrap, zeros);
    }
}
