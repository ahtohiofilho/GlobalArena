using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal enum SuefTileFinalistKind { Specialization,Migration,ProductiveCapital,DemographicGrowth,LogisticsCapital }
internal enum SuefTileFinalistDeferralReason { NoConversion,ReserveNotSatisfied,TravelBeyondHorizon,GrowthEvidenceIncomplete }
internal sealed record SuefTileFinalistDeferral(SuefTileFinalistKind Kind,SuefTileFinalistDeferralReason Reason);

internal sealed record SuefTileFinalistTurn(ulong Cycle,WorldStateHash Hash,BigInteger CashScaled,
    BigInteger OperatingResultScaled,BigInteger MaintenanceScaled,int OwnZeroEfficiencyWorkers,
    BigInteger SurvivingCapitalScaled)
{
    internal BigInteger CashAndCapitalScaled=>CashScaled+SurvivingCapitalScaled;
}

internal sealed record SuefTileFinalistArm(SuefTileFinalistKind Kind,
    IReadOnlyList<SuefTileFinalistTurn> Turns,BigInteger IncrementalClosingCashScaled,
    BigInteger IncrementalClosingCapitalScaled)
{
    internal BigInteger IncrementalCashAndCapitalScaled=>IncrementalClosingCashScaled+IncrementalClosingCapitalScaled;
}

internal sealed record SuefTileGrowthFinalistOutcome(PhysicalTacticalTileId Node,int ParentCount,
    IReadOnlyList<BigInteger> CashByTurnScaled,IReadOnlyList<BigInteger> CapitalByTurnScaled);
internal sealed record SuefTileBirthGroup(SuefGrowthParent Representative,int ParentCount);

internal static class SuefTileBirthEquivalence
{
    // The native newborn copies node, administrative cell, commodity
    // and legacy output, but has its own next ID, unit demand and ordinary
    // entry activity. Only inherited efficiency can differ economically
    // for otherwise identical children. Use the actual purchase-close
    // diet, never the earlier estimate's H or a rounded H bucket.
    // The origin ID is provenance, not a productive input; the first
    // own diet replaces inheritance. No further purchases or orders
    // are simulated, so differing provenance/hash cannot affect a draw.
    internal static SuefTileBirthGroup[] Capture(WorldState closing,IReadOnlyList<SuefGrowthParent> parents,
        bool groupEquivalent=true)
    {
        if(!groupEquivalent)return parents.Select(p=>new SuefTileBirthGroup(p,1)).ToArray();
        var people=closing.Workers.Workers.ToDictionary(w=>w.Id);
        return parents.GroupBy(p=>
        {
            var w=people[p.Worker];
            var h=closing.HumanEfficiency is {InheritsNewbornEfficiency:true} ledger?
                ledger.ReadProductionEfficiency(w,closing.Treasury.LastSettledEconomicCycleOrdinal):FoundationTileProductivityLaw.Whole;
            if(w.TacticalTileId!=p.Node)throw new InvalidOperationException("Parent moved during stationary close.");
            return (p.Node,w.Owner,w.CellId,w.Commodity,w.OutputMicroPerTurn,H:h);
        }).Select(g=>new SuefTileBirthGroup(g.OrderBy(p=>p.Worker.Value).First(),g.Count()))
            .OrderBy(g=>g.Representative.Worker.Value).ToArray();
    }
}
// Exact expectation = numerator / parent count; no rounding before comparison.
internal sealed record SuefTileGrowthFinalist(IReadOnlyList<SuefTileGrowthFinalistOutcome> Outcomes,
    BigInteger IncrementalCashNumerator,int ParentCount,BigInteger PurchaseCostScaled,
    BigInteger IncrementalCapitalNumerator)
{
    internal BigInteger IncrementalCashAndCapitalNumerator=>IncrementalCashNumerator+IncrementalCapitalNumerator;
}

/// <summary>Detached native counterfactuals for a small set of prepared
/// finalists, including complete uniform parent lottery. Same opening, owner and whole
/// number of closes for every arm. No future discretionary orders, no
/// hidden lottery, no automatic command or canonical mutation.</summary>
internal sealed class SuefTileFinalistReview
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly WorldState _opening;
    private readonly SuefFirstEconomicPublication _accepted;
    // Only verified deterministic first-close witnesses are retained.
    // Hypothetical growth branches never return a witness.
    private readonly SuefTimedCloseWitness? _baselineFirst;
    private readonly IReadOnlyDictionary<SuefTileFinalistKind,SuefTimedCloseWitness> _firstActions;
    internal CivilizationId Owner {get;}
    internal int HorizonTurns {get;}
    internal int NativeCloseCount {get;}
    internal IReadOnlyList<SuefTileFinalistTurn> Baseline {get;}
    internal IReadOnlyList<SuefTileFinalistArm> Alternatives {get;}
    internal IReadOnlyList<SuefTileFinalistDeferral> Deferred {get;}
    internal SuefTileGrowthFinalist? Growth {get;}
    internal bool IsCurrent=>ReferenceEquals(_session.Current,_opening)&&ReferenceEquals(_session.LatestAccepted,_accepted);

    private SuefTileFinalistReview(SuefConsecutiveEconomicSession session,WorldState opening,
        SuefFirstEconomicPublication accepted,CivilizationId owner,int turns,int count,
        SuefTileFinalistTurn[] baseline,SuefTileFinalistArm[] arms,SuefTileFinalistDeferral[] deferred,SuefTileGrowthFinalist? growth,
        SuefTimedCloseWitness? baselineFirst,IReadOnlyDictionary<SuefTileFinalistKind,SuefTimedCloseWitness> firstActions)
    {
        _session=session;_opening=opening;_accepted=accepted;Owner=owner;HorizonTurns=turns;NativeCloseCount=count;
        Baseline=Array.AsReadOnly(baseline);Alternatives=Array.AsReadOnly(arms);Deferred=Array.AsReadOnly(deferred);Growth=growth;
        _baselineFirst=baselineFirst;_firstActions=firstActions;
    }

    internal void RequireMatches(SuefConsecutiveEconomicSession session)
    {
        if(!ReferenceEquals(session,_session)||!IsCurrent)
            throw new InvalidOperationException("Foreign or stale native finalist review.");
    }

    internal SuefTileFinalistCashChoice? SelectCashChoice(BigInteger marginScaled)
        =>SelectChoice(marginScaled,SuefTileFinalistObjective.CashOnly);

    // Both objectives use actual closing cash. The optional book basis
    // recognizes surviving commissioned assets in the same money scale,
    // not a market valuation or a monetary price for the workforce.
    internal SuefTileFinalistCashChoice? SelectChoice(BigInteger marginScaled,SuefTileFinalistObjective objective)
    {
        if(!IsCurrent)throw new InvalidOperationException("Stale native finalist review.");
        if(!Enum.IsDefined(objective))throw new ArgumentOutOfRangeException(nameof(objective));
        bool capital=objective==SuefTileFinalistObjective.CashAndSurvivingCapital;
        var choices=Alternatives.Select(a=>new SuefTileFinalistCashChoice(a.Kind,
            capital?a.IncrementalCashAndCapitalScaled:a.IncrementalClosingCashScaled,1)).ToList();
        if(Growth is { } growth)
            choices.Add(new(SuefTileFinalistKind.DemographicGrowth,
                capital?growth.IncrementalCashAndCapitalNumerator:growth.IncrementalCashNumerator,growth.ParentCount));
        return SuefTileFinalistCashDecision.Select(choices,marginScaled);
    }

    internal SuefTileFinalistExecutionReceipt ExecuteCashChoice(SuefConsecutiveEconomicSession session,BigInteger marginScaled)
        =>ExecuteChoice(session,marginScaled,SuefTileFinalistObjective.CashOnly);

    internal SuefTileFinalistExecutionReceipt ExecuteChoice(SuefConsecutiveEconomicSession session,
        BigInteger marginScaled,SuefTileFinalistObjective objective)
    {
        RequireMatches(session);
        var choice=SelectChoice(marginScaled,objective);
        SuefFirstEconomicPublication publication;
        if(choice is null)
            publication=_baselineFirst is null?session.Advance(Array.Empty<SuefFounderStep>()):
                session.AdvanceVerified(_baselineFirst);
        else if(choice.Kind==SuefTileFinalistKind.DemographicGrowth)
        {
            // No sampled result or hypothetical witness participates in
            // the choice. The real native lottery is invoked only here.
            var draft=session.PrepareGrowthDraft(Owner).WithQuantity(1UL);
            if(draft.Quote.PendingMoneyMicro*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro!=Growth!.PurchaseCostScaled)
                throw new InvalidOperationException("Finalist purchase price changed.");
            publication=session.AdvanceWithGrowthDrafts(new[]{draft},Array.Empty<SuefFounderStep>());
        }
        else
            publication=session.AdvanceVerified(_firstActions[choice.Kind]);
        return new(publication,false,choice,objective);
    }

    internal static SuefTileFinalistReview Prepare(SuefConsecutiveEconomicSession session,CivilizationId owner,
        int turns,int maxNativeCloses,SuefTileNutritionHorizon? specialization,SuefTileMigrationEstimate? migration,
        SuefTileProductiveInvestmentEstimate? investment,SuefTileGrowthEstimate? growth)
    {
        if(turns<2||maxNativeCloses<=0)throw new ArgumentException("Require at least two closes and an explicit work budget.");
        var opening=session.Current;var accepted=session.LatestAccepted;var provider=session.CurrentProvider;
        if(!opening.Civilizations.Civilizations.Contains(owner))
            throw new ArgumentException("Unknown opportunity owner.");
        if(!session.TileProductivity||session.TileSpecialization is null||accepted is null||
            !ReferenceEquals(accepted.State,opening)||accepted.Maintenance is null||
            !provider.SettleExperimentalMaintenance||provider.PrimaryProduction is null||
            provider.AutomaticMigration is not null||provider.AutomaticIdleAllocation||
            provider.Electrical is not null||provider.IndustrialWorkMoneyMicro.HasValue||provider.MilitaryUnits is not null||
            opening.EdgeTravels.Pending.Count!=0||opening.Constructions.Projects.Any(p=>!p.IsActivated)||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue||w.Activity is not
                (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            throw new InvalidOperationException("Require accepted stationary specialized primary economy with settled maintenance.");
        var candidates=new List<(SuefTileFinalistKind Kind,Func<SuefConsecutiveEconomicSession,SuefFirstEconomicPublication> First)>();
        var deferred=new List<SuefTileFinalistDeferral>();
        var none=Array.Empty<SuefFounderStep>();
        if(specialization is not null)
        {
            specialization.RequireMatches(session);
            if(specialization.Owner!=owner)throw new ArgumentException("Foreign specialization owner.");
            // One highest-ranked priced conversion, even if its cheap
            // conditional result is nonpositive. This is a diagnostic,
            // not authorization to change activity.
            var choice=specialization.Options.Where(o=>o.First.Choice!.Orders.Count>0)
                .OrderByDescending(o=>o.Result(owner)).ThenBy(o=>o.First.Choice!.Item.Value).FirstOrDefault();
            if(choice is null)deferred.Add(new(SuefTileFinalistKind.Specialization,SuefTileFinalistDeferralReason.NoConversion));
            else
            {
                var orders=choice.First.Choice!.Orders.ToArray();
                candidates.Add((SuefTileFinalistKind.Specialization,fork=>fork.Advance(none,occupationOrders:orders)));
            }
        }
        if(migration is not null)
        {
            migration.RequireMatches(session);
            if(migration.Step.Owner!=owner)throw new ArgumentException("Foreign migration owner.");
            if(!migration.CashReserveSatisfied)
                deferred.Add(new(SuefTileFinalistKind.Migration,SuefTileFinalistDeferralReason.ReserveNotSatisfied));
            else if(migration.DelayMicro>=checked((ulong)turns*FoundationEconomicOpportunityComparison.MicroTurnsPerTurn))
                deferred.Add(new(SuefTileFinalistKind.Migration,SuefTileFinalistDeferralReason.TravelBeyondHorizon));
            else candidates.Add((SuefTileFinalistKind.Migration,fork=>fork.Advance(new[]{migration.Step})));
        }
        if(investment is not null)
        {
            investment.Draft.RequireMatches(session);
            if(investment.Draft.Owner!=owner)throw new ArgumentException("Foreign investment owner.");
            var funding=investment.Draft.Productive.Single();
            ulong projectId=opening.ProductiveInfrastructure.Projects.Count==0?1UL:
                checked(opening.ProductiveInfrastructure.Projects.Max(p=>p.Id)+1UL);
            candidates.Add((SuefTileFinalistKind.ProductiveCapital,fork=>fork.Advance(none,
                productiveFunding:new[]{funding},
                productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(investment.Builder,projectId)})));
        }
        var parents=Array.Empty<SuefGrowthParent>();
        if(growth is not null)
        {
            growth.RequireMatches(session);
            if(growth.Owner!=owner)throw new ArgumentException("Foreign growth owner.");
            if(growth.Evidence!=SuefAiGrowthEvidence.CompleteConditional||!growth.PurchaseCostScaled.HasValue)
                deferred.Add(new(SuefTileFinalistKind.DemographicGrowth,SuefTileFinalistDeferralReason.GrowthEvidenceIncomplete));
            else
            {
                parents=SuefPurchasedGrowthAdmission.EligibleParents(opening,provider.Geography,owner);
                if(parents.Length!=growth.ParentCount||parents.Length==0)
                    throw new InvalidOperationException("Finalist lottery must retain every eligible parent.");
            }
        }
        // Determine the exact birth groups only after the shared native
        // purchase-close diet. Reserve the minimum complete review before
        // that close and the complete grouped budget before any alternative
        // or baseline continuation. No partial comparison escapes.
        int minimumArms=checked(candidates.Count+(parents.Length==0?0:1));
        int minimum=minimumArms==0?0:checked(turns*(1+minimumArms));
        if(minimum>maxNativeCloses)throw new SuefTileShortlistBudgetExceededException("Native finalist close budget exceeded.");
        var baselineFork=minimum==0?null:session.ForkForDiagnostics();
        var baselineFirst=baselineFork?.Advance(none);
        var groups=parents.Length==0?Array.Empty<SuefTileBirthGroup>():
            SuefTileBirthEquivalence.Capture(baselineFirst!.State,parents);
        int required=minimum==0?0:checked(turns*(1+candidates.Count+groups.Length));
        if(required>maxNativeCloses)throw new SuefTileShortlistBudgetExceededException("Native finalist close budget exceeded after closing-diet grouping.");
        var firstActions=new Dictionary<SuefTileFinalistKind,SuefTimedCloseWitness>();
        SuefTileFinalistTurn[] Run(Func<SuefConsecutiveEconomicSession,SuefFirstEconomicPublication>? first,
            SuefConsecutiveEconomicSession? prepared=null,SuefFirstEconomicPublication? preparedFirst=null,
            SuefTileFinalistKind? kind=null)
        {
            var fork=prepared??session.ForkForDiagnostics();
            var rows=new SuefTileFinalistTurn[turns];
            for(int i=0;i<turns;i++)
            {
                var close=i==0?(preparedFirst??(first is not null?first(fork):fork.Advance(none))):fork.Advance(none);
                if(close.Witness.GrowthReservations.Count!=0||close.Witness.HypotheticalGrowth)
                    throw new InvalidOperationException("Native deterministic review cannot sample growth.");
                if(i==0&&kind.HasValue)firstActions.Add(kind.Value,close.Witness);
                var finance=close.Sustainability!.Finances.Single(f=>f.Owner==owner);
                var state=close.State;
                int zero=state.HumanEfficiency is {AppliesToProduction:true} h?
                    state.Workers.Workers.Count(w=>w.Owner==owner&&
                        h.ReadProductionEfficiency(w,state.Treasury.LastSettledEconomicCycleOrdinal).IsZero):0;
                rows[i]=new(state.Revision,close.Hash,state.Treasury.Get(owner).CashScaled,
                    finance.OperatingResultScaled,finance.BurdenScaled,zero,
                    SuefTileFinalistCapital.Read(state,owner));
            }
            return rows;
        }
        var baseline=required==0?Array.Empty<SuefTileFinalistTurn>():Run(null,baselineFork,baselineFirst);
        var arms=new List<SuefTileFinalistArm>();
        foreach(var candidate in candidates)
        {
            var rows=Run(candidate.First,kind:candidate.Kind);
            // Actual closing balances already include funding, forgone
            // work, taxes, tolls, maintenance and nutrition feedback.
            // Do not deduct the upfront cost or prior proxy a second time.
            arms.Add(new(candidate.Kind,Array.AsReadOnly(rows),rows[^1].CashScaled-baseline[^1].CashScaled,
                rows[^1].SurvivingCapitalScaled-baseline[^1].SurvivingCapitalScaled));
        }
        SuefTileGrowthFinalist? lottery=null;
        if(parents.Length!=0)
        {
            var cost=growth!.PurchaseCostScaled!.Value;
            var outcomes=session.ReviewHypotheticalGrowth(owner,parents,cost,turns,baselineFirst!,
                checked(groups.Length*turns));
            if(outcomes.Length!=groups.Length||outcomes.Sum(o=>o.ParentCount)!=parents.Length||
                outcomes.Any(o=>o.ParentCount<=0||o.CashByTurnScaled.Count!=turns||
                o.CapitalByTurnScaled.Count!=turns||o.CapitalByTurnScaled[0]!=baseline[0].SurvivingCapitalScaled||
                o.CashByTurnScaled[0]!=baseline[0].CashScaled-cost))
                throw new InvalidOperationException("Growth first-close cash or complete probability mass does not reconcile.");
            var numerator=outcomes.Aggregate(BigInteger.Zero,(sum,o)=>sum+
                o.ParentCount*(o.CashByTurnScaled[^1]-baseline[^1].CashScaled));
            var capitalNumerator=outcomes.Aggregate(BigInteger.Zero,(sum,o)=>sum+
                o.ParentCount*(o.CapitalByTurnScaled[^1]-baseline[^1].SurvivingCapitalScaled));
            lottery=new(Array.AsReadOnly(outcomes),numerator,parents.Length,cost,capitalNumerator);
        }
        if(!ReferenceEquals(opening,session.Current)||!ReferenceEquals(accepted,session.LatestAccepted))
            throw new InvalidOperationException("Detached finalist review changed accepted opening.");
        return new(session,opening,accepted,owner,turns,required,baseline,arms.ToArray(),deferred.ToArray(),lottery,
            baselineFirst?.Witness,firstActions);
    }
}
