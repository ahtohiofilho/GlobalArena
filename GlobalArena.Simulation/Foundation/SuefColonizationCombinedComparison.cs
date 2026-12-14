using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefColonizationCombinedTurn(SuefColonizationTurn Close,
    ulong GroundCompletedWorkMicro,bool GroundActivated,ulong GroundSurvivingMoneyMicro,
    ulong ProductiveCompletedWorkMicro,bool ProductiveActivated,ulong ProductiveSurvivingMoneyMicro);

internal sealed record SuefColonizationCombinedComparison(SuefColonizationLogisticsComparison Logistics,
    SuefColonizationProductiveComparison Productive,IReadOnlyList<SuefColonizationCombinedTurn> Combined)
{
    internal SuefColonizationComparison Bare=>Logistics.Bare;
    internal BigInteger InvestmentScaled=>Logistics.InvestmentScaled+Productive.InvestmentScaled;
    internal BigInteger OperatingResultScaled=>Combined.Aggregate(BigInteger.Zero,
        (sum,t)=>sum+t.Close.Economy.ObservedOperatingResultScaled!.Value);
    internal BigInteger ClosingCashScaled=>Combined[^1].Close.CashScaled;
    internal BigInteger IncrementalCashAgainstStayScaled=>ClosingCashScaled-Bare.Stay.ClosingCashScaled;
    internal BigInteger IncrementalCashAgainstBareScaled=>ClosingCashScaled-Bare.Expand.ClosingCashScaled;
    internal BigInteger IncrementalCashAgainstLogisticsScaled=>ClosingCashScaled-Logistics.InvestedClosingCashScaled;
    internal BigInteger IncrementalCashAgainstProductiveScaled=>ClosingCashScaled-Productive.InvestedClosingCashScaled;
    // Difference from adding the two standalone gains over bare expansion.
    // Cash already includes both funding debits; each cancels in this contrast.
    internal BigInteger InteractionScaled=>ClosingCashScaled-Logistics.InvestedClosingCashScaled-
        Productive.InvestedClosingCashScaled+Bare.Expand.ClosingCashScaled;
    internal bool Arrived=>Combined[^1].Close.WorkerNode==Bare.Step.Target && !Combined[^1].Close.JourneyPending;

    internal static IReadOnlyList<SuefColonizationCombinedTurn> Run(SuefConsecutiveEconomicSession branch,
        SuefFounderStep step,PhysicalWorkerId builder,SuefEdgeFundingOrder ground,
        SuefProductiveFundingOrder productive,ulong groundId,ulong productiveId,
        ulong groundWork,ulong productiveWork,ulong durationMicro,int turns)
    {
        const ulong whole=1_000_000UL;
        var rows=new List<SuefColonizationCombinedTurn>(turns);
        for(int i=0;i<turns;i++)
        {
            var opening=branch.Current;
            var worker=opening.Workers.Workers.Single(w=>w.Id==step.Worker);
            var pending=opening.EdgeTravels.Pending.SingleOrDefault(p=>p.Worker==step.Worker);
            bool groundPending=i==0 || !opening.Constructions.Projects.Single(p=>p.Id==groundId).IsActivated;
            bool productivePending=i==0 || !opening.ProductiveInfrastructure.Projects.Single(p=>p.Id==productiveId).IsActivated;
            bool localTime=i==0?durationMicro<whole:
                pending is not null?pending.RemainingMicro<whole:worker.TacticalTileId==step.Target;
            var close=branch.Advance(i==0?new[]{step}:Array.Empty<SuefFounderStep>(),
                funding:i==0?new[]{ground}:Array.Empty<SuefEdgeFundingOrder>(),
                construction:groundPending?new[]{new FoundationConstructionWorkerAssignment(builder,groundId)}:
                    Array.Empty<FoundationConstructionWorkerAssignment>(),
                productiveFunding:i==0?new[]{productive}:Array.Empty<SuefProductiveFundingOrder>(),
                productiveConstruction:productivePending && localTime?
                    new[]{new FoundationProductiveWorkerAssignment(step.Worker,productiveId)}:
                    Array.Empty<FoundationProductiveWorkerAssignment>());
            var economy=SuefConnectedEconomy.Read(branch,step.Owner);
            if(economy is not {MaintenanceSettled:true,ObservedOperatingResultScaled:not null})
                throw new InvalidOperationException("Combined branch lacks realized maintenance evidence.");
            var arrived=close.State.Workers.Workers.Single(w=>w.Id==step.Worker);
            var g=close.State.Constructions.Projects.Single(p=>p.Id==groundId);
            var p=close.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==productiveId);
            if(g.Edge!=ground.Edge || g.Investor!=step.Owner || g.FundedMoneyMicro!=ground.MoneyMicro ||
                g.RequiredWorkMicro!=groundWork || p.Target!=productive.Target || p.Investor!=step.Owner ||
                p.FundedMoneyMicro!=productive.MoneyMicro || p.RequiredWorkMicro!=productiveWork)
                throw new InvalidOperationException("Native projects differ from combined scenario.");
            ulong gStock=g.IsActivated?SuefCapitalRead.Surviving(close.State,
                new(step.Owner,null,ground.Edge,null),g.FundedMoneyMicro):0UL;
            ulong pStock=p.IsActivated?SuefCapitalRead.Surviving(close.State,
                new(step.Owner,productive.Target,null,null),p.FundedMoneyMicro):0UL;
            rows.Add(new(new(close.Hash,economy,close.State.Treasury.Get(step.Owner).CashScaled,
                arrived.TacticalTileId,close.State.EdgeTravels.Pending.Any(t=>t.Worker==step.Worker)),
                g.CompletedWorkMicro,g.IsActivated,gStock,p.CompletedWorkMicro,p.IsActivated,pStock));
        }
        return rows.AsReadOnly();
    }
}
