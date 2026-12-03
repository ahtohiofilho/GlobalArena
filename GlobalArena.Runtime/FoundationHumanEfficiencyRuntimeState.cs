using System.Numerics;

namespace GlobalArena.Runtime;

public sealed record FoundationWorkerEfficiencyRecord(
    PhysicalWorkerId Worker, CivilizationId Owner, BigInteger EfficiencyMicro);

/// <summary>Opt-in canonical prior-close human efficiency evidence. An empty
/// opening or a new worker is not an observed zero. Configuration is explicit,
/// immutable and hashed; no live productivity effect is implied by deployment.</summary>
public sealed class FoundationHumanEfficiencyRuntimeState
{
    public ulong SourceCycle { get; }
    public bool AppliesToProduction { get; }
    private readonly IReadOnlyDictionary<PhysicalWorkerId, FoundationWorkerEfficiencyRecord> _byWorker;
    public ulong SubsistenceMicroPerWholeGood { get; }
    public ulong BetaNumerator { get; }
    public ulong BetaDenominator { get; }
    public IReadOnlyList<FoundationWorkerEfficiencyRecord> Records { get; }

    internal FoundationHumanEfficiencyRuntimeState(ulong sourceCycle,
        ulong conversion, ulong betaNumerator, ulong betaDenominator,
        IEnumerable<FoundationWorkerEfficiencyRecord> records, bool appliesToProduction = false)
    {
        if (conversion == 0UL || betaDenominator == 0UL)
            throw new ArgumentOutOfRangeException(nameof(conversion));
        var rows = records.ToArray();
        if (rows.Any(r => r is null || !r.Worker.IsValid || !r.Owner.IsValid ||
                r.EfficiencyMicro.Sign < 0) ||
            rows.Select(r => r.Worker).Distinct().Count() != rows.Length ||
            (sourceCycle == 0UL && rows.Length != 0))
            throw new ArgumentException("Invalid efficiency ledger.");
        SourceCycle = sourceCycle;
        AppliesToProduction = appliesToProduction;
        _byWorker = rows.ToDictionary(r => r.Worker);
        SubsistenceMicroPerWholeGood = conversion;
        BetaNumerator = betaNumerator;
        BetaDenominator = betaDenominator;
        Records = Array.AsReadOnly(rows.OrderBy(r => r.Worker.Value).ToArray());
    }

    public BigInteger ReadProductionEfficiency(PhysicalWorkerRuntimeRecord worker, ulong lastSettledCycle)
    {
        if (!AppliesToProduction || SourceCycle != lastSettledCycle)
            throw new InvalidOperationException("Production requires the current prior-close efficiency ledger.");
        if (!_byWorker.TryGetValue(worker.Id, out var row))
            return 1_000_000; // Explicit experimental founder/newborn bootstrap, not observed nutrition.
        if (row.Owner != worker.Owner)
            throw new InvalidOperationException("Foreign worker efficiency.");
        return row.EfficiencyMicro;
    }

    internal FoundationHumanEfficiencyRuntimeState RecordClose(ulong cycle,
        IReadOnlyList<PhysicalWorkerRuntimeRecord> workers,
        IEnumerable<FoundationWorkerEfficiencyRecord> records)
    {
        var rows = records.ToArray();
        var census = workers.ToDictionary(w => w.Id, w => w.Owner);
        if (cycle == 0UL || cycle - 1UL != SourceCycle ||
            rows.Length != census.Count ||
            rows.Any(r => r is null || !census.TryGetValue(r.Worker, out var owner) || owner != r.Owner))
            throw new InvalidOperationException("Efficiency close must match the settled workforce and cycle.");
        return new(cycle, SubsistenceMicroPerWholeGood, BetaNumerator, BetaDenominator, rows, AppliesToProduction);
    }
}
