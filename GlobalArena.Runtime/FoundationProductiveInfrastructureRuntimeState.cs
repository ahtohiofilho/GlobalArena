using GlobalArena.World;

namespace GlobalArena.Runtime;

// Stable canonical activity codes, deliberately not commodity or crop IDs.
public enum FoundationProductiveActivity : uint
{
    Agriculture = 1U,
    Forestry = 2U,
    Mining = 3U
}

public readonly record struct FoundationProductiveTarget(
    PhysicalTacticalTileId Node, FoundationProductiveActivity Activity, FoundationMineralId? Mineral = null)
{
    public bool IsValid => Node.IsValid && Enum.IsDefined(Activity) &&
        (!Mineral.HasValue || (Activity == FoundationProductiveActivity.Mining && Enum.IsDefined(Mineral.Value)));
}

public sealed record FoundationProductiveReference(
    FoundationProductiveActivity Activity, ulong ConstructionMoneyMicro, FoundationMineralId? Mineral = null);

public sealed record FoundationProductiveConstructionProject(
    ulong Id, FoundationProductiveTarget Target, CivilizationId Investor,
    ulong FundedMoneyMicro, ulong RequiredWorkMicro, ulong CompletedWorkMicro,
    bool IsActivated = false)
{
    // Investor is the current operational title for existing readers.
    // HistoricalInvestor retains the original construction payer.
    internal CivilizationId? OriginalInvestor {get;init;}
    internal CivilizationId HistoricalInvestor=>OriginalInvestor??Investor;
    internal FoundationProductiveConstructionProject WithConquestOwner(CivilizationId owner)
        =>owner==Investor?this:this with {Investor=owner,OriginalInvestor=owner==HistoricalInvestor?null:HistoricalInvestor};
    // Noncash structural value of an initial cultivation built by work.
    // Monetary funding remains literal cash expenditure. No cash credit.
    internal ulong LaborCapitalMoneyMicro {get;init;}
    internal ulong StructuralCapitalMoneyMicro=>checked(FundedMoneyMicro+LaborCapitalMoneyMicro);
    public bool IsComplete => CompletedWorkMicro == RequiredWorkMicro;
    public ulong RemainingWorkMicro => RequiredWorkMicro - CompletedWorkMicro;
}

public sealed record FoundationProductiveCapitalReading(
    FoundationProductiveTarget Target, CivilizationId? ReservedOwner,
    ulong ReferenceMoneyMicro, ulong ActivatedCapitalMoneyMicro,
    ulong PendingCapitalMoneyMicro);

/// <summary>
/// Immutable productive ledger foundation. Project IDs are local to this
/// ledger until a typed Build target is integrated. No world funding or
/// labor authority is implied by constructing a detached ledger.
/// </summary>
public sealed class FoundationProductiveInfrastructureRuntimeState
{
    public static FoundationProductiveInfrastructureRuntimeState Uninitialized { get; } =
        new(false, Array.Empty<FoundationProductiveReference>(),
            Array.Empty<FoundationProductiveConstructionProject>());

    public bool IsInitialized { get; }
    public IReadOnlyList<FoundationProductiveReference> References { get; }
    public IReadOnlyList<FoundationProductiveConstructionProject> Projects { get; }

    private readonly IReadOnlyDictionary<(FoundationProductiveActivity, FoundationMineralId?), ulong> _references;
    public bool HasMineralReferences => References.Any(r => r.Mineral.HasValue);
    private readonly IReadOnlyDictionary<FoundationProductiveTarget, FoundationProductiveCapitalReading> _capital;

    public static FoundationProductiveInfrastructureRuntimeState CreateEmpty(
        IEnumerable<FoundationProductiveReference> references) =>
        new(true, (references ?? throw new ArgumentNullException(nameof(references))).ToArray(),
            Array.Empty<FoundationProductiveConstructionProject>());

    private FoundationProductiveInfrastructureRuntimeState(bool initialized,
        FoundationProductiveReference[] references, FoundationProductiveConstructionProject[] projects)
    {
        if (initialized && (references.Any(r => r is null || !Enum.IsDefined(r.Activity) ||
                r.ConstructionMoneyMicro == 0UL ||
                (r.Mineral.HasValue && (r.Activity != FoundationProductiveActivity.Mining || !Enum.IsDefined(r.Mineral.Value)))) ||
            references.Count(r => !r.Mineral.HasValue) != Enum.GetValues<FoundationProductiveActivity>().Length ||
            (references.Any(r => r.Mineral.HasValue) &&
                references.Count(r => r.Mineral.HasValue) != Enum.GetValues<FoundationMineralId>().Length) ||
            references.Select(r => (r.Activity, r.Mineral)).Distinct().Count() != references.Length))
            throw new ArgumentException("Every basic productive activity and, if enabled, every mineral needs one positive construction reference.");
        _references = references.ToDictionary(r => (r.Activity, r.Mineral), r => r.ConstructionMoneyMicro);
        if (projects.Any(p => p is null || p.Id == 0UL || !p.Target.IsValid || !p.Investor.IsValid || !p.HistoricalInvestor.IsValid ||
            (p.OriginalInvestor.HasValue && p.OriginalInvestor.Value==p.Investor) ||
            !_references.ContainsKey((p.Target.Activity, p.Target.Mineral)) ||
            (p.FundedMoneyMicro==0UL)==(p.LaborCapitalMoneyMicro==0UL) ||
            (p.LaborCapitalMoneyMicro!=0UL&&p.Target.Activity!=FoundationProductiveActivity.Agriculture) ||
            p.RequiredWorkMicro == 0UL || p.CompletedWorkMicro > p.RequiredWorkMicro ||
            (p.IsActivated && !p.IsComplete)) ||
            projects.Select(p => p.Id).Distinct().Count() != projects.Length)
            throw new ArgumentException("Invalid productive construction history.");
        if (projects.Select(p => p.Target.Node.FineGoldbergParameters).Distinct().Count() > 1)
            throw new ArgumentException("Productive projects cannot mix fine worlds.");
        var capital = new Dictionary<FoundationProductiveTarget, FoundationProductiveCapitalReading>();
        foreach (var group in projects.GroupBy(p => p.Target))
        {
            if (group.Select(p => p.Investor).Distinct().Count() != 1 ||
                group.Count(p => !p.IsActivated) > 1 ||
                group.Count(p=>p.LaborCapitalMoneyMicro!=0UL)>1 ||
                group.Any(p=>p.LaborCapitalMoneyMicro!=0UL&&p.Id!=group.Min(q=>q.Id)))
                throw new InvalidOperationException("Productive target requires exclusive title and a single pending project.");
            ulong active = 0UL, pending = 0UL;
            foreach (var p in group)
                if (p.IsActivated) active = checked(active + p.StructuralCapitalMoneyMicro);
                else pending = checked(pending + p.StructuralCapitalMoneyMicro);
            _ = checked(active + pending); // never reserve unrepresentable capital
            capital.Add(group.Key, new(group.Key, group.First().Investor,
                _references[(group.Key.Activity, group.Key.Mineral)], active, pending));
        }
        _capital = capital;
        IsInitialized = initialized;
        References = Array.AsReadOnly(references.OrderBy(r => r.Activity).ThenBy(r => r.Mineral).ToArray());
        Projects = Array.AsReadOnly(projects.OrderBy(p => p.Id).ToArray());
    }

    public FoundationProductiveCapitalReading Read(FoundationProductiveTarget target)
    {
        if (!IsInitialized || !target.IsValid || !_references.TryGetValue((target.Activity, target.Mineral), out var reference))
            throw new InvalidOperationException("Productive reading requires a deployed activity reference and valid target.");
        return _capital.TryGetValue(target, out var reading) ? reading :
            new(target, null, reference, 0UL, 0UL);
    }

    // These are pure detached ledger operations. WorldState does not expose
    // them as gameplay commands; the later financial/temporal event gate
    // must independently authorize funding, work and commissioning.
    public FoundationProductiveInfrastructureRuntimeState Reserve(
        FoundationProductiveTarget target, CivilizationId investor, ulong moneyMicro, ulong requiredWorkMicro)
    {
        var reading = Read(target);
        if (!investor.IsValid || moneyMicro == 0UL || requiredWorkMicro == 0UL ||
            reading.PendingCapitalMoneyMicro != 0UL ||
            (reading.ReservedOwner.HasValue && reading.ReservedOwner.Value != investor))
            throw new InvalidOperationException("Productive reservation requires available own or natural target.");
        ulong id = Projects.Count == 0 ? 1UL : checked(Projects[^1].Id + 1UL);
        return Copy(Projects.Append(new(id, target, investor, moneyMicro, requiredWorkMicro, 0UL)));
    }

    // Detached first cultivation only. Use the existing project/work/
    // commissioning ledger, not a parallel stock pool. The trusted
    // calendar must later authorize the site, time, value and owner.
    internal FoundationProductiveInfrastructureRuntimeState ReserveLaborOnlyAgriculture(
        FoundationProductiveTarget target,CivilizationId investor,ulong nominalCapitalMicro,ulong requiredWorkMicro)
    {
        var reading=Read(target);
        if(target.Activity!=FoundationProductiveActivity.Agriculture||!investor.IsValid||
            nominalCapitalMicro==0UL||requiredWorkMicro==0UL||reading.ReservedOwner.HasValue)
            throw new InvalidOperationException("Labor-only cultivation requires an unbuilt agricultural target and explicit positive work and value.");
        ulong id=Projects.Count==0?1UL:checked(Projects[^1].Id+1UL);
        return Copy(Projects.Append(new FoundationProductiveConstructionProject(id,target,investor,0UL,requiredWorkMicro,0UL)
            {LaborCapitalMoneyMicro=nominalCapitalMicro}));
    }

    public FoundationProductiveInfrastructureRuntimeState RecordWork(ulong projectId, ulong workMicro)
    {
        var project = Projects.SingleOrDefault(p => p.Id == projectId);
        if (project is null || project.IsActivated || workMicro == 0UL || workMicro > project.RemainingWorkMicro)
            throw new InvalidOperationException("Productive work must advance a pending project within its remaining effort.");
        return Copy(Projects.Select(p => p.Id == projectId
            ? p with { CompletedWorkMicro = checked(p.CompletedWorkMicro + workMicro) } : p));
    }

    public FoundationProductiveInfrastructureRuntimeState Activate(ulong projectId)
    {
        var project = Projects.SingleOrDefault(p => p.Id == projectId);
        if (project is null || project.IsActivated || !project.IsComplete)
            throw new InvalidOperationException("Only completed pending productive capital may activate.");
        return Copy(Projects.Select(p => p.Id == projectId ? p with { IsActivated = true } : p));
    }

    internal FoundationProductiveInfrastructureRuntimeState AfterConquest(
        IReadOnlyDictionary<FoundationProductiveTarget,CivilizationId> transfers)
    {
        if(transfers.Count==0)return this;
        if(transfers.Any(p=>!p.Value.IsValid || !_capital.ContainsKey(p.Key)))
            throw new InvalidOperationException("Require existing productive target and valid conquest owner.");
        return Copy(Projects.Select(p=>p.WithConquestOwner(transfers.GetValueOrDefault(p.Target,p.Investor))));
    }

    private FoundationProductiveInfrastructureRuntimeState Copy(
        IEnumerable<FoundationProductiveConstructionProject> projects) =>
        new(true, References.ToArray(), projects.ToArray());
}
