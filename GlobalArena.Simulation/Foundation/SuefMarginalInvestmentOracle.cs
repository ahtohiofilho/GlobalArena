using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Bounded, exact laboratory reference, not a live player forecast.
// Compare a funded local upgrade followed by actual construction and
// operation with the same number of native closes from one opening.
internal static class SuefMarginalInvestmentOracle
{
    internal const int MaximumTurns=16;
    internal enum Phase { Baseline,Funding,Construction,OperationIntent,Unavailable }
    internal sealed record Step(int Turn,Phase Action,SuefMarginalActionOracle.Outcome Outcome,
        bool Commissioned,BigInteger CashDelta,BigInteger CumulativeOperatingDelta,
        BigInteger CumulativeInvestmentDelta,BigInteger CumulativeGrowthDelta);
    internal sealed record Reading(WorldStateHash Opening,SuefWorkerContextChoice Investment,
        SuefWorkerContextChoice? BaselineOccupation,int Horizon,int? CommissionedTurn,
        int? FirstRecoveryTurn,IReadOnlyList<SuefMarginalActionOracle.Outcome> Baseline,
        IReadOnlyList<Step> Steps);

    // One owned worker; one paid productive target; no purchases, moves
    // or extra funding. Baseline may explicitly choose an existing job
    // once, then retain native intentions. Do not compare unlike horizons
    // or count the residual asset value as liquid cash.
    internal static Reading Compare(SuefProvinceStationaryPublication opening,CivilizationId owner,
        SuefWorkerContextChoice investment,int horizon,SuefWorkerContextChoice? baselineOccupation=null)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentNullException.ThrowIfNull(investment);
        if(horizon<1||horizon>MaximumTurns)throw new ArgumentOutOfRangeException(nameof(horizon));
        if(!opening.Specialization.MultipleTargets||investment.Action!=SuefWorkerContextAction.Upgrade||
            !investment.Affordable||investment.MoneyMicro==0||
            !opening.State.Workers.Workers.Any(w=>w.Owner==owner&&w.Id==investment.Worker))
            throw new ArgumentException("Require an owned affordable paid productive upgrade in the experiment.");
        var allowed=opening.WorkerContextChoices(owner,investment.Worker);
        if(!allowed.Contains(investment)||baselineOccupation is not null&&
            (baselineOccupation.Worker!=investment.Worker||baselineOccupation.Action!=SuefWorkerContextAction.Produce||
             !baselineOccupation.Affordable||!allowed.Contains(baselineOccupation)))
            throw new ArgumentException("Require current contextual choices.");
        var openingHash=opening.Hash;
        var baseline=new List<SuefMarginalActionOracle.Outcome>();
        var steps=new List<Step>();
        var control=opening;
        var trial=opening;
        ulong? projectId=null;
        int? commissionedTurn=null,recoveryTurn=null;
        BigInteger controlCash=0,trialCash=0,operating=0,capital=0,growth=0;
        for(int turn=1;turn<=horizon;turn++)
        {
            var nextControl=turn==1&&baselineOccupation is not null?
                control.AdvanceWorkerContext(owner,baselineOccupation):control.Advance();
            var controlOutcome=SuefMarginalActionOracle.Read(control,nextControl,owner);
            baseline.Add(controlOutcome);
            control=nextControl;
            controlCash+=controlOutcome.CashChange;

            SuefProvinceStationaryPublication nextTrial;
            Phase phase;
            if(turn==1)
            {
                phase=Phase.Funding;
                nextTrial=trial.AdvanceWorkerContext(owner,investment);
                var priorIds=trial.State.ProductiveInfrastructure.Projects.Select(p=>p.Id).ToHashSet();
                projectId=nextTrial.State.ProductiveInfrastructure.Projects
                    .Single(p=>p.Target==investment.Target&&p.Investor==owner&&!priorIds.Contains(p.Id)).Id;
            }
            else if(commissionedTurn is null)
            {
                phase=Phase.Construction;
                nextTrial=trial.Advance(productiveConstruction:new[]{
                    new FoundationProductiveWorkerAssignment(investment.Worker,projectId!.Value)});
            }
            else
            {
                // Revalidate native choice on each opening; if wear or
                // other constraints bar production, do not fabricate it
                // or silently fund another project.
                var produce=trial.WorkerContextChoices(owner,investment.Worker).SingleOrDefault(c=>
                    c.Action==SuefWorkerContextAction.Produce&&c.Target==investment.Target&&
                    c.Commodity==investment.Commodity&&c.Affordable);
                phase=produce is null?Phase.Unavailable:Phase.OperationIntent;
                nextTrial=produce is null?trial.Advance():trial.AdvanceWorkerContext(owner,produce);
            }
            var outcome=SuefMarginalActionOracle.Read(trial,nextTrial,owner);
            trial=nextTrial;
            bool commissioned=trial.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==projectId!.Value).IsActivated;
            if(commissioned&&commissionedTurn is null)commissionedTurn=turn;
            trialCash+=outcome.CashChange;
            operating+=outcome.Report.OperatingResultScaled-controlOutcome.Report.OperatingResultScaled;
            capital+=outcome.Investment-controlOutcome.Investment;
            growth+=outcome.GrowthDebit-controlOutcome.GrowthDebit;
            var cashDelta=trialCash-controlCash;
            if(cashDelta!=operating-capital-growth||
                cashDelta!=outcome.Report.Close.CashScaled-controlOutcome.Report.Close.CashScaled)
                throw new InvalidOperationException("Cumulative investment comparison does not reconcile.");
            if(commissioned&&capital>0&&cashDelta>=0&&recoveryTurn is null)recoveryTurn=turn;
            steps.Add(new(turn,phase,outcome,commissioned,cashDelta,operating,capital,growth));
        }
        if(opening.Hash!=openingHash||new CanonicalWorldStateHasher().Compute(opening.State)!=openingHash)
            throw new InvalidOperationException("Investment comparison mutated the accepted opening.");
        return new(openingHash,investment,baselineOccupation,horizon,commissionedTurn,recoveryTurn,
            baseline.AsReadOnly(),steps.AsReadOnly());
    }
}
