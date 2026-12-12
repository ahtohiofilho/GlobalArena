using GlobalArena.Runtime;
using GlobalArena.World;
using Session = GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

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
    private readonly FoundationAuthoritativeEconomicSettlementPolicy _settlement;
    private readonly SuefEconomicCyclePolicy _policy;
    private readonly List<SuefFirstEconomicPublication> _accepted=new();

    private SuefVisibilitySnapshot? _visibility;
    internal WorldState Current=>_physical.Current;

    // Derived only from the current accepted world and its latest audited
    // sales. No caller-supplied observations, routes or geography.
    internal SuefOwnerVisibility VisibilityFor(CivilizationId owner)=>
        (_visibility ??= SuefVisibilitySnapshot.Build(Current,_provider.Geography,_previous)).For(owner);
    internal IReadOnlyList<SuefFirstEconomicPublication> Accepted=>Array.AsReadOnly(_accepted.ToArray());

    // Inspect only the last actual accepted close. No hypothetical parent
    // input, counter mutation, newborn insertion or new journal event.
    internal SuefDemographicPlan PlanLastBirths(SuefDemographicCadence cadence)
    {
        if(_previous is null) throw new InvalidOperationException("Birth planning requires an accepted economic close.");
        var opening=_accepted.Count==1?_opening.Current:_accepted[^2].State;
        return SuefDemographicPlan.Evaluate(opening,_previous,_provider.Geography,cadence);
    }

    internal SuefMarginalMigrationAssessment AssessMarginalMigration(SuefFounderStep step,ulong horizonMicro,
        System.Numerics.BigInteger minimumCashScaled)=>
        SuefMarginalMigrationAssessment.Evaluate(_physical,_previous,_provider,_settlement.Demand,_time,
            step,horizonMicro,minimumCashScaled);

    // Consultative only; command admission remains with the physical calendar.
    internal SuefMigrationAssessment AssessMigration(SuefFounderStep step,ulong horizonMicro,
        System.Numerics.BigInteger minimumCashScaled)=>
        SuefMigrationAssessment.Evaluate(_physical,_previous,_provider,_settlement.Demand,_time,
            step,horizonMicro,minimumCashScaled);

    internal SuefConsecutiveEconomicSession(Session genesis,SuefPhysicalCalendarPolicy time,
        SuefBoundNaturalLogistics provider,FoundationAuthoritativeEconomicSettlementPolicy settlement,
        SuefEconomicCyclePolicy policy)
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
    }

    internal void WriteOpening(Stream destination) =>
        SuefExplorationReplayArchive.Write(destination,_opening);

    internal byte[] PolicyDigest() =>
        SuefEconomicReplayArchive.PolicyDigest(_time,_openingProvider,_settlement,_policy);

    internal SuefFirstEconomicPublication Advance(IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        IEnumerable<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        var proposal=SuefTimedEconomicClose.Evaluate(_physical,commands,_time,_provider,_settlement,_policy,_previous,funding,construction,serviceOrders,activityOrders,productiveFunding,productiveConstruction,occupationOrders,reassessActive,growthOrders);
        return AdvanceVerified(proposal.Witness);
    }

    internal SuefFirstEconomicPublication AdvanceVerified(SuefTimedCloseWitness expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (expected.TimePolicy!=_time || !ReferenceEquals(expected.Settlement,_settlement) || expected.CyclePolicy!=_policy ||
            !SuefEconomicReplayArchive.PolicyDigest(_time,expected.Provider,_settlement,_policy).SequenceEqual(
                SuefEconomicReplayArchive.PolicyDigest(_time,_provider,_settlement,_policy)))
            throw new ArgumentException("Economic session opening policy mismatch.");
        // Replay always uses the session's own prepared provider, never a
        // caller-substituted geography or mutable agreement snapshot.
        var verified=SuefTimedEconomicClose.ReplayAndVerify(_physical,expected with { Provider=_provider },_previous);
        var publication=SuefFirstEconomicPublication.PublishVerified(verified);
        var next=verified.Physical.ForkPublished(publication.State);
        // No state, journal or prior checkpoint mutation before all checks.
        _accepted.Add(publication);
        _physical=next; _previous=publication; _provider=verified.EffectiveProvider;
        _visibility=null;
        return publication;
    }
}
