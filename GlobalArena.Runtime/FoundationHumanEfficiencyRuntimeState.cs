using System.Numerics;

namespace GlobalArena.Runtime;

public sealed record FoundationWorkerEfficiencyRecord(
    PhysicalWorkerId Worker, CivilizationId Owner, BigInteger EfficiencyMicro);

public sealed record FoundationInheritedWorkerEfficiency(
    PhysicalWorkerId Worker, CivilizationId Owner, PhysicalWorkerId Origin, BigInteger EfficiencyMicro);

/// <summary>Opt-in canonical prior-close human efficiency evidence. An empty
/// opening or a new worker is not an observed zero. Configuration is explicit,
/// immutable and hashed; no live productivity effect is implied by deployment.</summary>
public sealed class FoundationHumanEfficiencyRuntimeState
{
    public ulong SourceCycle { get; }
    public bool AppliesToProduction { get; }
    public bool InheritsNewbornEfficiency { get; }
    public IReadOnlyList<FoundationInheritedWorkerEfficiency> Inherited { get; }
    private readonly IReadOnlyDictionary<PhysicalWorkerId, FoundationInheritedWorkerEfficiency> _inherited;
    private readonly IReadOnlyDictionary<PhysicalWorkerId, FoundationWorkerEfficiencyRecord> _byWorker;
    public ulong SubsistenceMicroPerWholeGood { get; }
    public ulong BetaNumerator { get; }
    public ulong BetaDenominator { get; }
    public IReadOnlyList<FoundationWorkerEfficiencyRecord> Records { get; }

    internal FoundationHumanEfficiencyRuntimeState(ulong sourceCycle,
        ulong conversion, ulong betaNumerator, ulong betaDenominator,
        IEnumerable<FoundationWorkerEfficiencyRecord> records, bool appliesToProduction = false,
        bool inheritsNewbornEfficiency = false, IEnumerable<FoundationInheritedWorkerEfficiency>? inherited = null)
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
        InheritsNewbornEfficiency = inheritsNewbornEfficiency;
        var inheritedRows = (inherited ?? Array.Empty<FoundationInheritedWorkerEfficiency>()).ToArray();
        if ((inheritsNewbornEfficiency && !appliesToProduction) ||
            ((!inheritsNewbornEfficiency || sourceCycle == 0UL) && inheritedRows.Length != 0) ||
            inheritedRows.Any(r => r is null || !r.Worker.IsValid || !r.Owner.IsValid ||
                !r.Origin.IsValid || r.Worker == r.Origin || r.EfficiencyMicro.Sign < 0) ||
            inheritedRows.Select(r => r.Worker).Distinct().Count() != inheritedRows.Length)
            throw new ArgumentException("Invalid inherited efficiency ledger.");
        var observed = rows.ToDictionary(r => r.Worker);
        foreach (var row in inheritedRows)
            if (observed.ContainsKey(row.Worker) || !observed.TryGetValue(row.Origin, out var origin) ||
                origin.Owner != row.Owner || origin.EfficiencyMicro != row.EfficiencyMicro)
                throw new ArgumentException("Inherited efficiency must equal its observed origin at birth.");
        Inherited = Array.AsReadOnly(inheritedRows.OrderBy(r => r.Worker.Value).ToArray());
        _inherited = inheritedRows.ToDictionary(r => r.Worker);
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
        {
            if (_inherited.TryGetValue(worker.Id, out var inherited))
            {
                if (inherited.Owner != worker.Owner)
                    throw new InvalidOperationException("Foreign inherited efficiency.");
                return inherited.EfficiencyMicro;
            }
            if (InheritsNewbornEfficiency && SourceCycle != 0UL)
                throw new InvalidOperationException("Missing observed or inherited production efficiency.");
            return 1_000_000; // Founders, or explicitly retained historical bootstrap policy.
        }
        if (row.Owner != worker.Owner)
            throw new InvalidOperationException("Foreign worker efficiency.");
        return row.EfficiencyMicro;
    }

    internal FoundationHumanEfficiencyRuntimeState AfterWorkerTransfers(IReadOnlyDictionary<PhysicalWorkerId,CivilizationId> transfers)
    {
        if(transfers.Count==0)return this;
        return new(SourceCycle,SubsistenceMicroPerWholeGood,BetaNumerator,BetaDenominator,
            Records.Select(r=>r with {Owner=transfers.GetValueOrDefault(r.Worker,r.Owner)}),
            AppliesToProduction,InheritsNewbornEfficiency,
            Inherited.Select(r=>r with {Owner=transfers.GetValueOrDefault(r.Worker,r.Owner)}));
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
        return new(cycle, SubsistenceMicroPerWholeGood, BetaNumerator, BetaDenominator, rows,
            AppliesToProduction, InheritsNewbornEfficiency); // First own diet replaces inheritance.
    }

    internal FoundationHumanEfficiencyRuntimeState RecordBirths(
        IReadOnlyList<PhysicalWorkerRuntimeRecord> children, IReadOnlyList<PhysicalWorkerId>? origins)
    {
        if (!InheritsNewbornEfficiency || SourceCycle == 0UL || Inherited.Count != 0 ||
            origins is null || origins.Count != children.Count)
            throw new InvalidOperationException("Birth inheritance requires aligned observed origins after settlement.");
        var inherited = children.Select((child, i) =>
        {
            if (!_byWorker.TryGetValue(origins[i], out var origin) || origin.Owner != child.Owner)
                throw new InvalidOperationException("Newborn origin must be an observed worker of its civilization.");
            return new FoundationInheritedWorkerEfficiency(child.Id, child.Owner, origin.Worker, origin.EfficiencyMicro);
        }).ToArray();
        return new(SourceCycle, SubsistenceMicroPerWholeGood, BetaNumerator, BetaDenominator,
            Records, AppliesToProduction, InheritsNewbornEfficiency, inherited);
    }
}
