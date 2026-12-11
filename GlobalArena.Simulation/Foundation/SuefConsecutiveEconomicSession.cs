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
    private readonly SuefBoundNaturalLogistics _provider;
    private readonly FoundationAuthoritativeEconomicSettlementPolicy _settlement;
    private readonly SuefEconomicCyclePolicy _policy;
    private readonly List<SuefFirstEconomicPublication> _accepted=new();

    internal WorldState Current=>_physical.Current;
    internal IReadOnlyList<SuefFirstEconomicPublication> Accepted=>Array.AsReadOnly(_accepted.ToArray());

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
        _time=time; _provider=provider; _settlement=settlement; _policy=policy;
    }

    internal void WriteOpening(Stream destination) =>
        SuefExplorationReplayArchive.Write(destination,_opening);

    internal byte[] PolicyDigest() =>
        SuefEconomicReplayArchive.PolicyDigest(_time,_provider,_settlement,_policy);

    internal SuefFirstEconomicPublication Advance(IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefTerrestrialFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null)
    {
        var proposal=SuefTimedEconomicClose.Evaluate(_physical,commands,_time,_provider,_settlement,_policy,_previous,funding,construction);
        return AdvanceVerified(proposal.Witness);
    }

    internal SuefFirstEconomicPublication AdvanceVerified(SuefTimedCloseWitness expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (expected.TimePolicy!=_time || !ReferenceEquals(expected.Provider,_provider) ||
            !ReferenceEquals(expected.Settlement,_settlement) || expected.CyclePolicy!=_policy)
            throw new ArgumentException("Economic session policy cannot change.");
        var verified=SuefTimedEconomicClose.ReplayAndVerify(_physical,expected,_previous);
        var publication=SuefFirstEconomicPublication.PublishVerified(verified);
        var next=verified.Physical.ForkPublished(publication.State);
        // No state, journal or prior checkpoint mutation before all checks.
        _accepted.Add(publication);
        _physical=next; _previous=publication;
        return publication;
    }
}
