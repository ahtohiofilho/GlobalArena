using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefProvincialLogisticsTurn(ulong Cycle,WorldStateHash Hash,
    BigInteger OperatingResultScaled,BigInteger CashScaled,ulong BuilderProductiveTimeMicro,
    ulong CompletedWorkMicro,bool Activated,ulong EdgeSurvivingMoneyMicro,int OwnZeroNutritionWorkers,
    BigInteger OwnPhysicalFreightScaled,BigInteger OwnExternalTollsPaidScaled,
    IReadOnlyList<FoundationPhysicalSupplyLot> Supply,IReadOnlyList<FoundationPhysicalCommodityDemandLine> Demand);

internal sealed record SuefProvincialLogisticsComparison(ulong SourceCycle,WorldStateHash OpeningHash,
    SuefEdgeFundingOrder Funding,PhysicalWorkerId Builder,ulong RequiredWorkMicro,
    IReadOnlyList<SuefProvincialLogisticsTurn> Stay,IReadOnlyList<SuefProvincialLogisticsTurn> Invested)
{
    internal BigInteger InvestmentScaled=>GlobalArenaMoneyScale.FromMoneyMicro(Funding.MoneyMicro);
    internal int NativeCloses=>Stay.Count+Invested.Count;
    internal BigInteger IncrementalOperatingResultScaled=>Invested.Aggregate(BigInteger.Zero,(s,t)=>s+t.OperatingResultScaled)
        -Stay.Aggregate(BigInteger.Zero,(s,t)=>s+t.OperatingResultScaled);
    internal BigInteger IncrementalCashScaled=>Invested[^1].CashScaled-Stay[^1].CashScaled;
    internal bool Activated=>Invested[^1].Activated;
    internal int? PaybackClose=>Enumerable.Range(0,Invested.Count)
        .Where(i=>Invested[i].Activated && Invested[i].CashScaled>=Stay[i].CashScaled)
        .Select(i=>(int?)(i+1)).FirstOrDefault();

    internal static IReadOnlyList<SuefProvincialLogisticsTurn> Run(SuefConsecutiveEconomicSession branch,
        SuefEdgeFundingOrder funding,PhysicalWorkerId builder,ulong projectId,ulong requiredWork,int turns,bool invest)
    {
        var result=new List<SuefProvincialLogisticsTurn>(turns);
        for(int i=0;i<turns;i++)
        {
            bool work=invest && (i==0 || !branch.Current.Constructions.Projects.Single(p=>p.Id==projectId).IsActivated);
            var close=branch.Advance(Array.Empty<SuefFounderStep>(),
                funding:invest && i==0?new[]{funding}:Array.Empty<SuefEdgeFundingOrder>(),
                construction:work?new[]{new FoundationConstructionWorkerAssignment(builder,projectId)}:
                    Array.Empty<FoundationConstructionWorkerAssignment>());
            var state=close.State;
            var finance=close.Sustainability?.Finances.Single(f=>f.Owner==funding.Investor)
                ??throw new InvalidOperationException("Logistical reference requires realized operating finance.");
            var project=invest?state.Constructions.Projects.Single(p=>p.Id==projectId):null;
            if(project is not null && (project.Edge!=funding.Edge || project.SuefRiverBank!=funding.RiverBank ||
                project.Investor!=funding.Investor || project.FundedMoneyMicro!=funding.MoneyMicro ||
                project.RequiredWorkMicro!=requiredWork))
                throw new InvalidOperationException("Unexpected native logistical project.");
            var asset=new SuefCapitalAssetKey(funding.Investor,null,funding.Edge,funding.RiverBank);
            var commissioned=SuefSurvivingCapitalLedger.Commissioned(state.Constructions,state.ProductiveInfrastructure);
            ulong stock=SuefCapitalRead.Surviving(state,asset,commissioned.GetValueOrDefault(asset));
            var h=state.HumanEfficiency??throw new InvalidOperationException("Require native closing nutrition.");
            int zero=state.Workers.Workers.Count(w=>w.Owner==funding.Investor &&
                h.ReadProductionEfficiency(w,state.Treasury.LastSettledEconomicCycleOrdinal).IsZero);
            var ownSales=close.Witness.Lines.Where(l=>l.Seller==funding.Investor).ToArray();
            result.Add(new(state.Revision,close.Hash,finance.OperatingResultScaled,state.Treasury.Get(funding.Investor).CashScaled,
                close.Witness.Timeline.Where(t=>t.Worker==builder && t.Activity==PhysicalWorkerActivity.Producing)
                    .Aggregate(0UL,(sum,t)=>checked(sum+t.DurationMicro)),
                project?.CompletedWorkMicro??0UL,project?.IsActivated??false,stock,zero,
                ownSales.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.PhysicalFreightScaled),
                ownSales.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.ExternalTollsScaled),
                close.Witness.Supply,close.Witness.Demand));
        }
        return result.AsReadOnly();
    }
}
