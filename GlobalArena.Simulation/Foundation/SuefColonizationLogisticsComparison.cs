using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefColonizationLogisticsTurn(SuefColonizationTurn Close,
    ulong CompletedWorkMicro,bool Activated,ulong SurvivingMoneyMicro);

internal sealed record SuefColonizationLogisticsComparison(SuefColonizationComparison Bare,
    SuefEdgeFundingOrder Funding,PhysicalWorkerId Builder,ulong RequiredWorkMicro,
    IReadOnlyList<SuefColonizationLogisticsTurn> Invested)
{
    internal BigInteger InvestmentScaled=>GlobalArenaMoneyScale.FromMoneyMicro(Funding.MoneyMicro);
    internal BigInteger InvestedOperatingResultScaled=>Invested.Aggregate(BigInteger.Zero,
        (sum,t)=>sum+t.Close.Economy.ObservedOperatingResultScaled!.Value);
    internal BigInteger InvestedClosingCashScaled=>Invested[^1].Close.CashScaled;
    internal BigInteger IncrementalCashAgainstStayScaled=>InvestedClosingCashScaled-Bare.Stay.ClosingCashScaled;
    internal BigInteger IncrementalCashAgainstBareScaled=>InvestedClosingCashScaled-Bare.Expand.ClosingCashScaled;
    internal bool Arrived=>Invested[^1].Close.WorkerNode==Bare.Step.Target && !Invested[^1].Close.JourneyPending;
    internal bool Activated=>Invested[^1].Activated;

    // The private branch begins with the same cash and accepted evidence.
    // Fund once, continue actual work only while pending, let the native
    // calendar and market determine costs and benefits. No terminal value.
    internal static IReadOnlyList<SuefColonizationLogisticsTurn> Run(SuefConsecutiveEconomicSession branch,
        SuefFounderStep step,PhysicalWorkerId builder,SuefEdgeFundingOrder funding,
        ulong projectId,ulong requiredWork,int turns)
    {
        var rows=new List<SuefColonizationLogisticsTurn>(turns);
        for(int i=0;i<turns;i++)
        {
            bool needsWork=i==0 || !branch.Current.Constructions.Projects.Single(p=>p.Id==projectId).IsActivated;
            var close=branch.Advance(i==0?new[]{step}:Array.Empty<SuefFounderStep>(),
                funding:i==0?new[]{funding}:Array.Empty<SuefEdgeFundingOrder>(),
                construction:needsWork?new[]{new FoundationConstructionWorkerAssignment(builder,projectId)}
                    :Array.Empty<FoundationConstructionWorkerAssignment>());
            var economic=SuefConnectedEconomy.Read(branch,step.Owner);
            if(economic is not {MaintenanceSettled:true,ObservedOperatingResultScaled:not null})
                throw new InvalidOperationException("Invested branch lacks realized maintenance evidence.");
            var worker=close.State.Workers.Workers.Single(w=>w.Id==step.Worker);
            var project=close.State.Constructions.Projects.Single(p=>p.Id==projectId);
            if(project.Edge!=funding.Edge || project.Investor!=funding.Investor ||
                project.FundedMoneyMicro!=funding.MoneyMicro || project.RequiredWorkMicro!=requiredWork)
                throw new InvalidOperationException("Native project differs from investment scenario.");
            var surviving=project.IsActivated?SuefCapitalRead.Surviving(close.State,
                new(funding.Investor,null,funding.Edge,null),project.FundedMoneyMicro):0UL;
            rows.Add(new(new(close.Hash,economic,close.State.Treasury.Get(step.Owner).CashScaled,
                worker.TacticalTileId,close.State.EdgeTravels.Pending.Any(p=>p.Worker==step.Worker)),
                project.CompletedWorkMicro,project.IsActivated,surviving));
        }
        return rows.AsReadOnly();
    }
}
