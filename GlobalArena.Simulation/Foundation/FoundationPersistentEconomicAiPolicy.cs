using System.Numerics;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Runtime.PersistentOrders;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Committed own-worker information only. No host, treasury of other
/// participants, pending plans, global snapshot or market solver.</summary>
public sealed record FoundationPersistentAiWorker(
    PhysicalWorkerId Id, PhysicalTacticalTileId Node,
    PhysicalWorkerActivity Activity, bool Crossing,
    FoundationWorkerOrderQueue Queue);

// Own opening evidence only. No selected parents or foreign plans.
public sealed record FoundationAiDemographicOpportunity(ulong MoneyMicro, int EligibleParents);

public sealed record FoundationPersistentAiView(
    CivilizationId Owner, TurnNumber Turn,
    IReadOnlyList<FoundationPersistentAiWorker> Workers)
{
    // One entry per currently occupied own node with verified prior evidence.
    // Missing evidence is absent, never a fabricated zero-price observation.
    public IReadOnlyList<FoundationViewerLocalEconomicClose> LocalEconomics { get; internal init; } =
        Array.Empty<FoundationViewerLocalEconomicClose>();
    internal IReadOnlyList<FoundationAiRealizedIncomeEvidence> RealizedIncome { get; init; } =
        Array.Empty<FoundationAiRealizedIncomeEvidence>();
    internal IReadOnlyList<FoundationAiStrategicCandidate> StrategicCandidates { get; init; } =
        Array.Empty<FoundationAiStrategicCandidate>();
    public bool AutomaticBaseAvailable { get; internal init; }
    public bool DefaultAutomaticBase { get; internal init; }
    public BigInteger? OwnCashScaled { get; internal init; }
    public bool FundingAvailable { get; internal init; }
    public FoundationAiDemographicOpportunity? DemographicOpportunity { get; internal init; }
    public IReadOnlyList<FoundationAiInvestmentOpportunity> InvestmentOpportunities { get; internal init; } =
        Array.Empty<FoundationAiInvestmentOpportunity>();
    public IReadOnlyList<FoundationAiProductiveOpportunity> ProductiveOpportunities { get; internal init; } =
        Array.Empty<FoundationAiProductiveOpportunity>();
    public IReadOnlyList<FoundationAiAdjacentOpportunity> AdjacentOpportunities { get; internal init; } =
        Array.Empty<FoundationAiAdjacentOpportunity>();
}

/// <summary>One private ordinary construction transaction; the host supplies
/// the issuer. Assignments are copied and validated by the existing journal.</summary>
public sealed record FoundationAiFundingIntent(
    PhysicalTacticalEdgeId Edge, ulong MoneyMicro,
    IReadOnlyList<FoundationFundedWorkerInsertion> Assignments);

/// <summary>Explicit opt-in persistent planning contract. Legacy policies
/// remain unchanged. Planning proposes ordinary order edits only.</summary>
public abstract class FoundationPersistentEconomicAiPolicy : IFoundationTacticalAiTurnPolicy
{
    internal virtual bool RequiresStrategicEstimates => false;
    internal virtual bool RequiresRealizedIncomeEvidence => false;
    internal virtual bool RequiresExpansionCandidates => false;
    internal virtual bool RequiresInvestmentCandidates => false;
    internal virtual bool RequiresProductiveCandidates => false;
    internal virtual bool RequiresDemographicCandidate => false;
    internal virtual ulong PlanDemographicPurchase(FoundationPersistentAiView view, bool hasOtherAction) => 0UL;
    // First QA funding boundary: exclusive with order edits in this turn,
    // so a rejected competing fund cannot leave dependent provisional IDs.
    public virtual FoundationAiFundingIntent? PlanFunding(FoundationPersistentAiView view) => null;
    public abstract IReadOnlyList<FoundationPersistentOrderEdit> PlanPersistent(
        FoundationPersistentAiView view);

    // The host asks once for the complete plan. Existing policies keep their
    // original two-method contract; coordinators can avoid duplicate scoring.
    internal virtual (IReadOnlyList<FoundationPersistentOrderEdit> Edits, FoundationAiFundingIntent? Funding)
        PlanTurn(FoundationPersistentAiView view) => (PlanPersistent(view), PlanFunding(view));

    // Backward-compatible adapter: existing policies and tests retain their
    // two-part plan. The host executes exactly one strategic plan.
    internal virtual (IReadOnlyList<FoundationPersistentOrderEdit> Edits, FoundationAiFundingIntent? Funding,
        FoundationAiProductiveFundingIntent? Productive) PlanStrategicTurn(FoundationPersistentAiView view)
    {
        var (edits, funding) = PlanTurn(view);
        return (edits, funding, null);
    }

    IReadOnlyList<FoundationTacticalAiDecision> IFoundationTacticalAiTurnPolicy.Plan(
        CivilizationId civilization, WorldState snapshot,
        PhysicalTacticalIncidenceMap incidence, TurnNumber turn) =>
        throw new InvalidOperationException("Persistent AI requires its restricted planning view.");
}

/// <summary>Conservative first economic policy. Let the existing calendar
/// allocator select the commodity. No second allocation, market or search.
/// Never replace active tasks, explicit manual preferences or crossing.</summary>
public sealed class FoundationPersistentLocalProductionAiPolicy : FoundationPersistentEconomicAiPolicy
{
    public override IReadOnlyList<FoundationPersistentOrderEdit> PlanPersistent(
        FoundationPersistentAiView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (!view.AutomaticBaseAvailable || view.DefaultAutomaticBase)
            return Array.Empty<FoundationPersistentOrderEdit>();
        return Array.AsReadOnly(view.Workers
            .Where(w => !w.Crossing && w.Queue.Orders.Count == 0 && w.Queue.BaseActivity is null)
            .OrderBy(w => w.Id.Value)
            .Select(w => new FoundationPersistentOrderEdit(view.Owner, w.Id,
                FoundationPersistentOrderEditKind.SetBaseActivity,
                BaseActivity: new FoundationWorkerBaseActivity(FoundationWorkerBaseMode.Automatic)))
            .ToArray());
    }
}

/// <summary>Adjacent public terrain potential valued at the SAME source
/// price vector. Destination market prices and foreign census are not read.</summary>
public sealed record FoundationAiAdjacentOpportunity(
    PhysicalTacticalTileId Source, PhysicalTacticalTileId Destination,
    BigInteger SourcePotential, BigInteger DestinationPotential,
    ulong CrossingTimeMicro = 1_000_000UL)
{
    public bool IsNaval { get; init; }
    public BigInteger FareScaled { get; init; }
}

/// <summary>First bounded expansion heuristic, not a market forecast.
/// At most one move per civilization per turn, with a twofold hurdle
/// against source potential per own resident and no last-resident move.</summary>
public sealed class FoundationPersistentExpansionAiPolicy : FoundationPersistentEconomicAiPolicy
{
    // Provisional bounded planning horizon, in the same clock units as
    // actual movement. Not a historical era or a physical distance.
    internal const ulong ExpansionHorizonMicro = 10_000_000UL;
    internal override bool RequiresExpansionCandidates => true;

    public override IReadOnlyList<FoundationPersistentOrderEdit> PlanPersistent(FoundationPersistentAiView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var fallback = new FoundationPersistentLocalProductionAiPolicy();
        if (!view.DefaultAutomaticBase || !view.AutomaticBaseAvailable)
            return fallback.PlanPersistent(view);
        var occupied = view.Workers.Select(w => w.Node).ToHashSet();
        var reserved = view.Workers.SelectMany(w => w.Queue.Orders)
            .Where(o => o.Kind == FoundationWorkerOrderKind.Move && o.Destination.HasValue)
            .Select(o => o.Destination!.Value).ToHashSet();
        var sources = view.Workers.GroupBy(w => w.Node).ToDictionary(g => g.Key, g => g.ToArray());
        var choices = new List<(FoundationPersistentAiWorker Worker, FoundationAiAdjacentOpportunity Edge, BigInteger Gain)>();
        foreach (var edge in view.AdjacentOpportunities)
        {
            if (occupied.Contains(edge.Destination) || reserved.Contains(edge.Destination) ||
                !sources.TryGetValue(edge.Source, out var residents) ||
                edge.SourcePotential <= 0 || edge.DestinationPotential <= 0 ||
                edge.CrossingTimeMicro == 0 || edge.CrossingTimeMicro >= ExpansionHorizonMicro ||
                edge.FareScaled.Sign < 0 || (!edge.IsNaval && edge.FareScaled != 0) ||
                (edge.IsNaval && edge.FareScaled > 0 &&
                    (view.OwnCashScaled is not { } cash || cash < edge.FareScaled)))
                continue;
            // Count only stationary uncommanded automatic residents. The
            // others may already be leaving; never rely on them as anchors.
            var available = residents.Where(w => !w.Crossing &&
                w.Activity != PhysicalWorkerActivity.Traveling &&
                w.Queue.Orders.Count == 0 &&
                w.Queue.BaseActivity?.Mode != FoundationWorkerBaseMode.Manual)
                .OrderBy(w => w.Id.Value).ToArray();
            if (available.Length < 3) continue;
            // Preserve the existing conservative source hurdle, but credit
            // the destination only for time remaining after actual travel.
            // Both terms are potential revenue × micro-turns; no freight
            // money is converted to time and no additional market is solved.
            BigInteger gain = edge.DestinationPotential * available.Length *
                (ExpansionHorizonMicro - edge.CrossingTimeMicro) -
                2 * edge.SourcePotential * ExpansionHorizonMicro;
            // Potential = output micro * price micro. Multiply by
            // micro-turns and compare to exact scaled treasury money.
            // The legacy hurdle weights destination potential by the
            // resident count; weight the one-worker fare consistently.
            gain = gain * GlobalArenaMoneyScale.ExactScaledPerUnit -
                edge.FareScaled * available.Length * BigInteger.Pow(1_000_000, 3);
            if (gain <= 0) continue;
            choices.Add((available[^1], edge, gain));
        }
        if (choices.Count == 0) return Array.Empty<FoundationPersistentOrderEdit>();
        var best = choices.OrderByDescending(c => c.Gain)
            .ThenBy(c => c.Edge.Source.FineStrategicCellId.Value)
            .ThenBy(c => c.Edge.Destination.FineStrategicCellId.Value)
            .ThenBy(c => c.Worker.Id.Value).First();
        return Array.AsReadOnly(new[] { new FoundationPersistentOrderEdit(view.Owner, best.Worker.Id,
            FoundationPersistentOrderEditKind.Insert, Index: 0,
            OrderKind: FoundationWorkerOrderKind.Move, Destination: best.Edge.Destination) });
    }
}

/// <summary>Fixed-flow estimate at a currently observed own incident ground
/// edge. No forecast of prices, tariffs, new cargo or construction completion.</summary>
public sealed record FoundationAiInvestmentOpportunity(
    PhysicalTacticalEdgeId Edge, PhysicalTacticalTileId Source,
    ulong CargoMicro, ulong MoneyMicro, ulong UnitCostBeforeMicro, ulong UnitCostAfterMicro)
{
    public BigInteger SavingNumerator => UnitCostBeforeMicro > UnitCostAfterMicro
        ? new BigInteger(CargoMicro) * (UnitCostBeforeMicro - UnitCostAfterMicro)
        : BigInteger.Zero;
}

/// <summary>Experimental investment-only policy. Invest at most one tenth
/// of current cash and one reference quote; require ten cycles of constant
/// participant cargo savings to exceed capital. This is not net income.</summary>
public sealed class FoundationPersistentInvestmentAiPolicy : FoundationPersistentEconomicAiPolicy
{
    internal override bool RequiresInvestmentCandidates => true;

    public override IReadOnlyList<FoundationPersistentOrderEdit> PlanPersistent(FoundationPersistentAiView view)
        => Array.Empty<FoundationPersistentOrderEdit>();

    public override FoundationAiFundingIntent? PlanFunding(FoundationPersistentAiView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (!view.FundingAvailable || !view.DefaultAutomaticBase || !view.AutomaticBaseAvailable ||
            view.OwnCashScaled is not { } cash || cash <= 0)
            return null;
        var workers = view.Workers.Where(w => !w.Crossing &&
            w.Activity != PhysicalWorkerActivity.Traveling && w.Queue.Orders.Count == 0 &&
            w.Queue.BaseActivity?.Mode != FoundationWorkerBaseMode.Manual)
            .GroupBy(w => w.Node).ToDictionary(g => g.Key, g => g.OrderBy(w => w.Id.Value).ToArray());
        var choices = view.InvestmentOpportunities
            .Where(c => c.MoneyMicro > 0 && c.CargoMicro > 0 &&
                GlobalArenaMoneyScale.FromMoneyMicro(c.MoneyMicro) * 10 <= cash &&
                workers.TryGetValue(c.Source, out var available) && available.Length >= 3)
            .Select(c => (Opportunity: c, Surplus: 10 * c.SavingNumerator -
                (BigInteger)c.MoneyMicro * 1_000_000UL))
            .Where(c => c.Surplus > 0)
            .OrderByDescending(c => c.Surplus)
            .ThenBy(c => c.Opportunity.Edge.FineStrategicEdgeId.Value)
            .ThenBy(c => c.Opportunity.Source.FineStrategicCellId.Value)
            .ToArray();
        if (choices.Length == 0) return null;
        var best = choices[0].Opportunity;
        return new FoundationAiFundingIntent(best.Edge, best.MoneyMicro,
            Array.AsReadOnly(new[] { new FoundationFundedWorkerInsertion(workers[best.Source][^1].Id, 0) }));
    }
}


/// <summary>One local fixed-price productive quote. Revenue values use
/// output-micro times price-micro, not treasury money or guaranteed receipts.</summary>
public sealed record FoundationAiProductiveOpportunity(
    FoundationProductiveTarget Target, ulong MoneyMicro, ulong RequiredWorkMicro,
    BigInteger IncrementalRevenueNumerator, BigInteger BuilderRevenueNumerator)
{
    public BigInteger Surplus
    {
        get
        {
            BigInteger turns = ((BigInteger)RequiredWorkMicro + 999_999UL) / 1_000_000UL;
            return (10 - turns) * IncrementalRevenueNumerator - turns * BuilderRevenueNumerator -
                (BigInteger)MoneyMicro * 1_000_000UL;
        }
    }
}

public sealed record FoundationAiProductiveFundingIntent(
    FoundationProductiveTarget Target, ulong MoneyMicro,
    IReadOnlyList<FoundationFundedWorkerInsertion> Assignments);

public sealed class FoundationPersistentProductiveInvestmentAiPolicy : FoundationPersistentEconomicAiPolicy
{
    internal override bool RequiresProductiveCandidates => true;
    public override IReadOnlyList<FoundationPersistentOrderEdit> PlanPersistent(FoundationPersistentAiView view)
        => Array.Empty<FoundationPersistentOrderEdit>();

    public FoundationAiProductiveFundingIntent? PlanProductiveFunding(FoundationPersistentAiView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (!view.FundingAvailable || !view.DefaultAutomaticBase || !view.AutomaticBaseAvailable ||
            view.OwnCashScaled is not { } cash || cash <= 0) return null;
        var workers = view.Workers.Where(w => !w.Crossing && w.Activity != PhysicalWorkerActivity.Traveling &&
            w.Queue.Orders.Count == 0 && w.Queue.BaseActivity?.Mode != FoundationWorkerBaseMode.Manual)
            .GroupBy(w => w.Node).ToDictionary(g => g.Key, g => g.OrderBy(w => w.Id.Value).ToArray());
        var best = view.ProductiveOpportunities.Where(c => c.Target.IsValid && c.MoneyMicro > 0UL &&
            c.RequiredWorkMicro > 0UL && c.RequiredWorkMicro < 10_000_000UL &&
            c.IncrementalRevenueNumerator > 0 && c.BuilderRevenueNumerator >= 0 &&
            GlobalArenaMoneyScale.FromMoneyMicro(c.MoneyMicro) * 10 <= cash &&
            workers.TryGetValue(c.Target.Node, out var available) && available.Length >= 3 && c.Surplus > 0)
            .OrderByDescending(c => c.Surplus).ThenBy(c => c.Target.Node.FineStrategicCellId.Value)
            .ThenBy(c => c.Target.Activity).FirstOrDefault();
        return best is null ? null : new FoundationAiProductiveFundingIntent(best.Target, best.MoneyMicro,
            Array.AsReadOnly(new[] { new FoundationFundedWorkerInsertion(workers[best.Target.Node][^1].Id, 0) }));
    }

    internal override (IReadOnlyList<FoundationPersistentOrderEdit> Edits, FoundationAiFundingIntent? Funding,
        FoundationAiProductiveFundingIntent? Productive) PlanStrategicTurn(FoundationPersistentAiView view)
        => (Array.Empty<FoundationPersistentOrderEdit>(), null, PlanProductiveFunding(view));
}

/// <summary>Opt-in economic coordinator. Alternate preferred strategic
/// action by turn, falling back to the other when no candidate qualifies.
/// Production remains the canonical calendar allocator; never mix a funded
/// project with order edits in the same private AI plan.</summary>
public sealed class FoundationPersistentAutonomousEconomicAiPolicy : FoundationPersistentEconomicAiPolicy
{
    private readonly FoundationPersistentExpansionAiPolicy _expansion = new();
    private readonly FoundationPersistentInvestmentAiPolicy _investment = new();
    private readonly FoundationPersistentProductiveInvestmentAiPolicy _productive = new();

    internal override bool RequiresExpansionCandidates => true;
    internal override bool RequiresInvestmentCandidates => true;
    internal override bool RequiresProductiveCandidates => true;
    internal override bool RequiresDemographicCandidate => true;

    // Bootstrap has no three-worker guard. Thereafter reserve half of opening
    // cash and rotate priority with existing strategic actions. QA heuristic,
    // not an optimized demographic policy or a new economic rule.
    internal override ulong PlanDemographicPurchase(FoundationPersistentAiView view, bool hasOtherAction)
    {
        if (view.DemographicOpportunity is not { MoneyMicro: > 0UL, EligibleParents: > 0 } quote ||
            view.OwnCashScaled is not { } cash || view.Workers.Count == 0) return 0UL;
        var price = GlobalArenaMoneyScale.FromMoneyMicro(quote.MoneyMicro);
        if (cash < price) return 0UL;
        if (view.Workers.Count == 1) return 1UL;
        return price * 2 <= cash && (view.Turn.Value % 4UL == 3UL || !hasOtherAction) ? 1UL : 0UL;
    }

    public override IReadOnlyList<FoundationPersistentOrderEdit> PlanPersistent(FoundationPersistentAiView view)
        => PlanTurn(view).Edits;

    public override FoundationAiFundingIntent? PlanFunding(FoundationPersistentAiView view)
        => PlanTurn(view).Funding;

    internal override (IReadOnlyList<FoundationPersistentOrderEdit> Edits, FoundationAiFundingIntent? Funding,
        FoundationAiProductiveFundingIntent? Productive) PlanStrategicTurn(FoundationPersistentAiView view)
    {
        // Keep the old odd-turn expansion priority. Alternate productive and
        // transport preference on even turns, with fallback if unavailable.
        var empty = Array.Empty<FoundationPersistentOrderEdit>();
        if (view.Turn.Value % 4UL == 2UL && _productive.PlanProductiveFunding(view) is { } first)
            return (empty, null, first);
        var (edits, funding) = PlanTurn(view);
        if (view.Turn.Value % 2UL == 0UL && funding is null &&
            _productive.PlanProductiveFunding(view) is { } second) return (empty, null, second);
        if (edits.Count == 0 && funding is null)
            return (empty, null, _productive.PlanProductiveFunding(view));
        return (edits, funding, null);
    }

    internal override (IReadOnlyList<FoundationPersistentOrderEdit> Edits, FoundationAiFundingIntent? Funding)
        PlanTurn(FoundationPersistentAiView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var empty = Array.Empty<FoundationPersistentOrderEdit>();
        if (view.Turn.Value % 2UL == 0UL)
        {
            var preferred = _investment.PlanFunding(view);
            if (preferred is not null) return (empty, preferred);
            return (_expansion.PlanPersistent(view), null);
        }
        var edits = _expansion.PlanPersistent(view);
        if (edits.Count != 0) return (edits, null);
        return (empty, _investment.PlanFunding(view));
    }
}
