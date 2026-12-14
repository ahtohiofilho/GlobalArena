using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefColonizationProductiveTurn(SuefColonizationTurn Close,
    ulong CompletedWorkMicro,bool Activated,ulong SurvivingMoneyMicro);

internal sealed record SuefColonizationProductiveComparison(SuefColonizationComparison Bare,
    SuefProductiveFundingOrder Funding,ulong RequiredWorkMicro,
    IReadOnlyList<SuefColonizationProductiveTurn> Invested)
{
    internal BigInteger InvestmentScaled=>GlobalArenaMoneyScale.FromMoneyMicro(Funding.MoneyMicro);
    internal BigInteger InvestedOperatingResultScaled=>Invested.Aggregate(BigInteger.Zero,
        (sum,t)=>sum+t.Close.Economy.ObservedOperatingResultScaled!.Value);
    internal BigInteger InvestedClosingCashScaled=>Invested[^1].Close.CashScaled;
    internal BigInteger IncrementalCashAgainstStayScaled=>InvestedClosingCashScaled-Bare.Stay.ClosingCashScaled;
    internal BigInteger IncrementalCashAgainstBareScaled=>InvestedClosingCashScaled-Bare.Expand.ClosingCashScaled;
    internal bool Arrived=>Invested[^1].Close.WorkerNode==Bare.Step.Target && !Invested[^1].Close.JourneyPending;
    internal bool Activated=>Invested[^1].Activated;

    // No work while traveling. Use the actual residual arrival interval,
    // including a carried crossing, and stop assigning work at activation.
    internal static IReadOnlyList<SuefColonizationProductiveTurn> Run(SuefConsecutiveEconomicSession branch,
        SuefFounderStep step,SuefProductiveFundingOrder funding,ulong projectId,ulong requiredWork,
        ulong durationMicro,int turns)
    {
        const ulong whole=1_000_000UL;
        var rows=new List<SuefColonizationProductiveTurn>(turns);
        for(int i=0;i<turns;i++)
        {
            var opening=branch.Current;
            var worker=opening.Workers.Workers.Single(w=>w.Id==step.Worker);
            var pending=opening.EdgeTravels.Pending.SingleOrDefault(p=>p.Worker==step.Worker);
            bool needsWork=i==0 || !opening.ProductiveInfrastructure.Projects.Single(p=>p.Id==projectId).IsActivated;
            bool hasLocalTime=i==0?durationMicro<whole:
                pending is not null?pending.RemainingMicro<whole:worker.TacticalTileId==step.Target;
            var close=branch.Advance(i==0?new[]{step}:Array.Empty<SuefFounderStep>(),
                productiveFunding:i==0?new[]{funding}:Array.Empty<SuefProductiveFundingOrder>(),
                productiveConstruction:needsWork && hasLocalTime?
                    new[]{new FoundationProductiveWorkerAssignment(step.Worker,projectId)}:
                    Array.Empty<FoundationProductiveWorkerAssignment>());
            var economic=SuefConnectedEconomy.Read(branch,step.Owner);
            if(economic is not {MaintenanceSettled:true,ObservedOperatingResultScaled:not null})
                throw new InvalidOperationException("Invested branch lacks realized maintenance evidence.");
            var arrived=close.State.Workers.Workers.Single(w=>w.Id==step.Worker);
            var project=close.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==projectId);
            if(project.Target!=funding.Target || project.Investor!=funding.Investor ||
                project.FundedMoneyMicro!=funding.MoneyMicro || project.RequiredWorkMicro!=requiredWork)
                throw new InvalidOperationException("Native project differs from productive scenario.");
            var surviving=project.IsActivated?SuefCapitalRead.Surviving(close.State,
                new(funding.Investor,funding.Target,null,null),project.FundedMoneyMicro):0UL;
            rows.Add(new(new(close.Hash,economic,close.State.Treasury.Get(step.Owner).CashScaled,
                arrived.TacticalTileId,close.State.EdgeTravels.Pending.Any(p=>p.Worker==step.Worker)),
                project.CompletedWorkMicro,project.IsActivated,surviving));
        }
        return rows.AsReadOnly();
    }
}
