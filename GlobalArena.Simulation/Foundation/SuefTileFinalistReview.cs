using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal enum SuefTileFinalistKind { Specialization,Migration,ProductiveCapital,DemographicGrowth }
internal enum SuefTileFinalistDeferralReason { NoConversion,ReserveNotSatisfied,TravelBeyondHorizon,LotteryNeutralForecastRequired }
internal sealed record SuefTileFinalistDeferral(SuefTileFinalistKind Kind,SuefTileFinalistDeferralReason Reason);

internal sealed record SuefTileFinalistTurn(ulong Cycle,WorldStateHash Hash,BigInteger CashScaled,
    BigInteger OperatingResultScaled,BigInteger MaintenanceScaled,int OwnZeroEfficiencyWorkers);

internal sealed record SuefTileFinalistArm(SuefTileFinalistKind Kind,
    IReadOnlyList<SuefTileFinalistTurn> Turns,BigInteger IncrementalClosingCashScaled);

/// <summary>Detached native counterfactuals for a small set of prepared
/// deterministic finalists. Exactly the same opening, owner and whole
/// number of closes for every arm. No future discretionary orders, no
/// hidden lottery, no automatic command or canonical mutation.</summary>
internal sealed class SuefTileFinalistReview
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly WorldState _opening;
    private readonly SuefFirstEconomicPublication _accepted;
    internal CivilizationId Owner {get;}
    internal int HorizonTurns {get;}
    internal int NativeCloseCount {get;}
    internal IReadOnlyList<SuefTileFinalistTurn> Baseline {get;}
    internal IReadOnlyList<SuefTileFinalistArm> Alternatives {get;}
    internal IReadOnlyList<SuefTileFinalistDeferral> Deferred {get;}
    internal bool IsCurrent=>ReferenceEquals(_session.Current,_opening)&&ReferenceEquals(_session.LatestAccepted,_accepted);

    private SuefTileFinalistReview(SuefConsecutiveEconomicSession session,WorldState opening,
        SuefFirstEconomicPublication accepted,CivilizationId owner,int turns,int count,
        SuefTileFinalistTurn[] baseline,SuefTileFinalistArm[] arms,SuefTileFinalistDeferral[] deferred)
    {
        _session=session;_opening=opening;_accepted=accepted;Owner=owner;HorizonTurns=turns;NativeCloseCount=count;
        Baseline=Array.AsReadOnly(baseline);Alternatives=Array.AsReadOnly(arms);Deferred=Array.AsReadOnly(deferred);
    }

    internal void RequireMatches(SuefConsecutiveEconomicSession session)
    {
        if(!ReferenceEquals(session,_session)||!IsCurrent)
            throw new InvalidOperationException("Foreign or stale native finalist review.");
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
        if(growth is not null)
        {
            growth.RequireMatches(session);
            if(growth.Owner!=owner)throw new ArgumentException("Foreign growth owner.");
            // Never run even a detached purchased-growth command as an
            // oracle for the actual native lottery. The next increment
            // must compare all outcomes without reading the sampled parent.
            deferred.Add(new(SuefTileFinalistKind.DemographicGrowth,SuefTileFinalistDeferralReason.LotteryNeutralForecastRequired));
        }
        // Reserve the entire review before forking or closing any arm.
        // No partial comparison under unequal horizons.
        int required=candidates.Count==0?0:checked(turns*(1+candidates.Count));
        if(required>maxNativeCloses)throw new InvalidOperationException("Native finalist close budget exceeded.");
        SuefTileFinalistTurn[] Run(Func<SuefConsecutiveEconomicSession,SuefFirstEconomicPublication>? first)
        {
            var fork=session.ForkForDiagnostics();
            var rows=new SuefTileFinalistTurn[turns];
            for(int i=0;i<turns;i++)
            {
                var close=i==0&&first is not null?first(fork):fork.Advance(none);
                if(close.Witness.GrowthReservations.Count!=0)
                    throw new InvalidOperationException("Native deterministic review cannot sample growth.");
                var finance=close.Sustainability!.Finances.Single(f=>f.Owner==owner);
                var state=close.State;
                int zero=state.HumanEfficiency is {AppliesToProduction:true} h?
                    state.Workers.Workers.Count(w=>w.Owner==owner&&
                        h.ReadProductionEfficiency(w,state.Treasury.LastSettledEconomicCycleOrdinal).IsZero):0;
                rows[i]=new(state.Revision,close.Hash,state.Treasury.Get(owner).CashScaled,
                    finance.OperatingResultScaled,finance.BurdenScaled,zero);
            }
            return rows;
        }
        var baseline=required==0?Array.Empty<SuefTileFinalistTurn>():Run(null);
        var arms=new List<SuefTileFinalistArm>();
        foreach(var candidate in candidates)
        {
            var rows=Run(candidate.First);
            // Actual closing balances already include funding, forgone
            // work, taxes, tolls, maintenance and nutrition feedback.
            // Do not deduct the upfront cost or prior proxy a second time.
            arms.Add(new(candidate.Kind,Array.AsReadOnly(rows),rows[^1].CashScaled-baseline[^1].CashScaled));
        }
        if(!ReferenceEquals(opening,session.Current)||!ReferenceEquals(accepted,session.LatestAccepted))
            throw new InvalidOperationException("Detached finalist review changed accepted opening.");
        return new(session,opening,accepted,owner,turns,required,baseline,arms.ToArray(),deferred.ToArray());
    }
}
