using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// UI-neutral owner-only presentation data. Monetary values retain their
// exact native units; a very large next price retains its symbolic form.
internal sealed record SuefHumanGrowthView(CivilizationId Owner,ulong OpeningRevision,
    ulong LifetimePurchases,int EligibleWorkerCount,ulong PendingQuantity,
    BigInteger PendingMoneyMicro,BigInteger RemainingCashScaled,
    SuefGrowthPriceDisplay NextPrice,bool CanAddOne,bool CanRemoveOne);

/// <summary>Single-writer presentation controller, NOT a second game host.
/// The trusted host binds the human owner once. Clicks replace immutable
/// drafts without running another calendar or market; only a changed plan
/// or new accepted opening prepares a fresh budget. No random parent,
/// treasury mutation, automatic turn, or viewer-specific dependency.</summary>
internal sealed class SuefHumanGrowthControl
{
    private readonly SuefConsecutiveEconomicSession _session;
    private SuefGrowthPurchaseDraft _draft;
    internal CivilizationId Owner { get; }
    internal bool IsCurrent=>_draft.IsCurrent;

    internal SuefHumanGrowthControl(SuefConsecutiveEconomicSession session,CivilizationId owner,
        IEnumerable<SuefFounderStep>? movement=null,IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session=session; Owner=owner;
        _draft=session.PrepareGrowthDraft(owner,movement,funding,productiveFunding);
    }

    private void RequireCurrent()
    {
        if(!IsCurrent) throw new InvalidOperationException("Refresh demographic control for the new accepted opening.");
    }

    internal SuefHumanGrowthView View
    {
        get
        {
            RequireCurrent();
            var budget=_draft.Budget; var quote=_draft.Quote;
            return new(Owner,budget.OpeningRevision,budget.LifetimePurchases,budget.EligibleWorkerCount,
                quote.PendingQuantity,quote.PendingMoneyMicro,quote.RemainingCashScaled,quote.NextPrice,
                quote.CanAddOne,quote.PendingQuantity>0UL);
        }
    }

    internal bool TryAddOne()
    {
        RequireCurrent();
        var next=_draft.TryAddOne();
        if(next is null) return false;
        _draft=next;
        return true;
    }

    internal bool RemoveOne()
    {
        RequireCurrent();
        if(_draft.PendingQuantity==0UL) return false;
        _draft=_draft.RemoveOne();
        return true;
    }

    internal void CancelAll()
    {
        RequireCurrent();
        _draft=_draft.CancelAll();
    }

    // Replace the whole owner plan. Assignment only after successful
    // validation preserves the old view and pending intent on failure.
    internal void ReplacePlan(IEnumerable<SuefFounderStep>? movement=null,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null)
    {
        RequireCurrent();
        _draft=_draft.WithPlan(movement,funding,productiveFunding);
    }

    internal SuefGrowthPurchaseDraft DraftForSubmission()
    {
        RequireCurrent();
        return _draft;
    }

    // A failed close leaves the current draft intact. Only an actual accepted
    // new opening can reset the pending quantity; no implicit requeue.
    internal void BeginNewOpening(IEnumerable<SuefFounderStep>? movement=null,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null)
    {
        if(IsCurrent) throw new InvalidOperationException("No new accepted opening.");
        _draft=_session.PrepareGrowthDraft(Owner,movement,funding,productiveFunding);
    }
}
