using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Immutable host-side intent for one owner and exact accepted
/// session opening. A click replaces a draft, never the canonical world.
/// Neither a quote nor a draft reserves money or exposes a lottery draw.
/// Single-writer host supplies the actual collective turn at submission.</summary>
internal sealed class SuefGrowthPurchaseDraft
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly WorldState _opening;
    private readonly SuefFounderStep[] _movement;
    private readonly SuefEdgeFundingOrder[] _funding;
    private readonly SuefProductiveFundingOrder[] _productive;
    internal SuefGrowthPurchaseBudget Budget { get; }
    internal CivilizationId Owner=>Budget.Owner;
    internal ulong PendingQuantity { get; }
    internal SuefGrowthPurchaseQuote Quote=>Budget.Quote(PendingQuantity);
    internal bool IsCurrent=>ReferenceEquals(_session.Current,_opening);

    private SuefGrowthPurchaseDraft(SuefConsecutiveEconomicSession session,WorldState opening,
        SuefFounderStep[] movement,SuefEdgeFundingOrder[] funding,
        SuefProductiveFundingOrder[] productive,SuefGrowthPurchaseBudget budget,ulong quantity)
    {
        _session=session; _opening=opening; _movement=movement; _funding=funding; _productive=productive;
        Budget=budget; PendingQuantity=quantity;
    }

    internal static SuefGrowthPurchaseDraft Prepare(SuefConsecutiveEconomicSession session,
        CivilizationId owner,IEnumerable<SuefFounderStep>? movement,
        IEnumerable<SuefEdgeFundingOrder>? funding,IEnumerable<SuefProductiveFundingOrder>? productiveFunding)
    {
        var opening=session.Current;
        var steps=movement?.ToArray()??Array.Empty<SuefFounderStep>();
        var ground=funding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var productive=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var budget=session.PreviewGrowthBudget(owner,steps,ground,productive);
        if(!ReferenceEquals(session.Current,opening))
            throw new InvalidOperationException("Opening changed during growth preview.");
        return new(session,opening,steps,ground,productive,budget,0UL);
    }

    private void RequireCurrent()
    {
        if(!IsCurrent) throw new InvalidOperationException("Stale growth draft; prepare for the current opening.");
    }

    internal SuefGrowthPurchaseDraft WithQuantity(ulong quantity)
    {
        RequireCurrent();
        _=Budget.Quote(quantity);
        return quantity==PendingQuantity?this:
            new(_session,_opening,_movement,_funding,_productive,Budget,quantity);
    }

    internal SuefGrowthPurchaseDraft? TryAddOne()
    {
        RequireCurrent();
        return Quote.CanAddOne?WithQuantity(checked(PendingQuantity+1UL)):null;
    }

    internal SuefGrowthPurchaseDraft RemoveOne()=>WithQuantity(PendingQuantity==0UL?0UL:PendingQuantity-1UL);
    internal SuefGrowthPurchaseDraft CancelAll()=>WithQuantity(0UL);

    // Replace the owner's complete movement/funding plan, not a delta.
    // Failed edits do not silently drop existing purchases or change the
    // old immutable draft. The host may cancel some purchases and retry.
    internal SuefGrowthPurchaseDraft WithPlan(IEnumerable<SuefFounderStep>? movement=null,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null)
    {
        RequireCurrent();
        var candidate=Prepare(_session,Owner,movement,funding,productiveFunding);
        if(PendingQuantity>candidate.Budget.MaximumPurchasableQuantity)
            throw new InvalidOperationException("New plan cannot fund the pending growth batch or has no eligible parent.");
        return candidate.WithQuantity(PendingQuantity);
    }

    internal void RequireMatches(SuefConsecutiveEconomicSession session,IReadOnlyList<SuefFounderStep> steps,
        IReadOnlyList<SuefEdgeFundingOrder> funding,IReadOnlyList<SuefProductiveFundingOrder> productive)
    {
        if(!ReferenceEquals(session,_session)) throw new ArgumentException("Growth draft belongs to a different session.");
        RequireCurrent();
        if(!_movement.SequenceEqual(steps.Where(s=>s.Owner==Owner)) ||
            !_funding.SequenceEqual(funding.Where(o=>o.Investor==Owner)) ||
            !_productive.SequenceEqual(productive.Where(o=>o.Investor==Owner)))
            throw new InvalidOperationException("Growth draft does not match the submitted owner plan.");
    }
}
