using GlobalArena.Runtime;
using GlobalArena.World;
using Session = GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Explicit laboratory conversion of categorical physical effort to
/// time. No monetary freight-to-speed conversion or production default.
/// Round each indivisible completed crossing upward to micro-turn units.</summary>
internal sealed record SuefPhysicalCalendarPolicy(uint EffortUnitsPerTurn)
{
    internal ulong DurationMicro(long effort)
    {
        if (EffortUnitsPerTurn==0U || effort<=0L)
            throw new ArgumentException("Positive effort and explicit movement speed required.");
        UInt128 numerator=(UInt128)(ulong)effort*FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro;
        return checked((ulong)((numerator+EffortUnitsPerTurn-1U)/EffortUnitsPerTurn));
    }
}

/// <summary>One uncommitted physical turn proposal derived by replaying
/// actual movement on an independent fork. No caller duration, presence,
/// production, final position or discovery rows. Whole completed edges only;
/// a plan exceeding a worker's remaining turn is rejected atomically.
/// Multi-turn travel, signed events and monetary publication are separate.</summary>
internal sealed class SuefPhysicalCalendar
{
    private readonly Session _endingSession;
    internal WorldState Beginning { get; }
    internal WorldState Ending { get; }
    internal WorldStateHash Before { get; }
    internal WorldStateHash After { get; }
    internal IReadOnlyList<SuefFounderStep> Commands { get; }
    internal IReadOnlyList<FoundationPersistentWorkerSlice> Timeline { get; }
    internal FoundationTemporalEconomicTurnInputs Calendar { get; }
    internal FoundationPhysicalCommodityMarketInputs Market { get; }

    private SuefPhysicalCalendar(WorldState beginning,Session ending,SuefFounderStep[] commands,
        FoundationPersistentWorkerSlice[] timeline,FoundationTemporalEconomicTurnInputs calendar,
        FoundationPhysicalCommodityMarketInputs market)
    {
        _endingSession=ending;
        Beginning=beginning; Ending=ending.Current;
        var hasher=new CanonicalWorldStateHasher();
        Before=hasher.Compute(beginning); After=hasher.Compute(Ending);
        Commands=Array.AsReadOnly(commands);
        Timeline=Array.AsReadOnly(timeline);
        Calendar=calendar; Market=market;
    }

    // Freeze settlement visibility only after verified completed movements.
    // No access to the mutable fork escapes this calendar.
    internal SuefBoundNaturalLogistics.Opening CaptureSettlementLogistics(SuefBoundNaturalLogistics provider)
    {
        var opening=provider.Capture(_endingSession);
        if (opening.StateHash!=After)
            throw new InvalidOperationException("Settlement logistics does not match verified ending state.");
        return opening;
    }

    internal Session ForkPublished(WorldState published)
    {
        var fork=_endingSession.Fork();
        fork.AdoptVerifiedPublication(Ending,published);
        return fork;
    }

    internal static SuefPhysicalCalendar Evaluate(Session session,IEnumerable<SuefFounderStep> commands,
        SuefPhysicalCalendarPolicy policy,FoundationActivityCommodityDemandPolicy demand)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(demand);
        var beginning=session.Current;
        if (policy.EffortUnitsPerTurn==0U ||
            beginning.Revision!=beginning.Treasury.LastSettledEconomicCycleOrdinal ||
            beginning.SuefExploration is null || beginning.Transport.IsInitialized ||
            beginning.Workers.Workers.Any(w=>w.Activity==PhysicalWorkerActivity.Traveling))
            throw new ArgumentException("Calendar requires bound SUEF with no carried journeys and explicit speed.");
        var steps=commands.ToArray();
        var fork=session.Fork();
        var hasher=new CanonicalWorldStateHasher();
        if (hasher.Compute(fork.Current)!=hasher.Compute(beginning))
            throw new InvalidOperationException("Fork does not reconstruct opening.");
        const uint whole=FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro;
        var workers=beginning.Workers.Workers.ToDictionary(w=>w.Id);
        var cursor=workers.Keys.ToDictionary(id=>id,_=>0U);
        var timeline=new List<FoundationPersistentWorkerSlice>();
        foreach(var step in steps)
        {
            if (!workers.TryGetValue(step.Worker,out var worker) || worker.Owner!=step.Owner ||
                fork.Position(step.Owner,step.Worker)!=step.Origin)
                throw new ArgumentException("Calendar command has foreign worker or stale origin.",nameof(commands));
            var prior=fork.Current.SuefExploration!.Observations.Single(o=>o.Worker==step.Worker);
            if (fork.TryStepForCalendar(step)!=SuefExplorationStepResult.Moved)
                throw new ArgumentException("Calendar command is not a legal physical crossing.",nameof(commands));
            var after=fork.Current.SuefExploration!.Observations.Single(o=>o.Worker==step.Worker);
            ulong duration=policy.DurationMicro(checked(after.EffortSpent-prior.EffortSpent));
            uint start=cursor[step.Worker];
            if (duration>whole-start)
                throw new ArgumentException("Completed crossing exceeds remaining worker-turn.",nameof(commands));
            timeline.Add(new(step.Worker,step.Origin,start,checked((uint)duration),
                PhysicalWorkerActivity.Traveling,worker.Occupation!.Value,null));
            cursor[step.Worker]=checked(start+(uint)duration);
        }
        // Independent worker clocks run from zero, not one shared serial
        // clock. Attribute transit presence to departure, exactly as native
        // persistent calendar; resume original activity only after arrival.
        foreach(var worker in beginning.Workers.Workers)
        {
            uint spent=cursor[worker.Id];
            if (spent<whole)
                timeline.Add(new(worker.Id,fork.Position(worker.Owner,worker.Id),spent,whole-spent,
                    worker.Activity,worker.Occupation!.Value,null));
        }
        var ordered=timeline.OrderBy(s=>s.Worker.Value).ThenBy(s=>s.StartMicro).ToArray();
        var calendar=FoundationTemporalEconomicTurnProjector.ProjectPersistent(beginning,ordered,demand);
        var market=FoundationTemporalNativeMarketInputs.FromTemporal(beginning,calendar,demand);
        if (!ReferenceEquals(beginning,session.Current))
            throw new InvalidOperationException("Source changed during calendar proposal.");
        return new(beginning,fork,steps,ordered,calendar,market);
    }
}
