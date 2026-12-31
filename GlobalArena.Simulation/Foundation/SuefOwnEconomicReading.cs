using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// On-demand owner-scoped evidence of the last accepted close. Monetary
// quantities remain exact scaled integers. No speculative replay, new
// treasury ledger, market calculation or canonical state mutation.
internal sealed record SuefOwnCloseEvidence(ulong Turn,BigInteger CashScaled,
    BigInteger GrossScaled,BigInteger ProducerNetScaled,BigInteger TaxScaled,
    BigInteger FreightAndTollScaled,BigInteger TollIncomeScaled,BigInteger CreditScaled,
    BigInteger InvestmentTotalScaled,BigInteger MaintenanceTotalScaled,
    BigInteger GrowthDebitsTotalScaled,int DispatchCount);

internal sealed record SuefOwnCommoditySale(CommodityId Commodity,BigInteger SoldMicro,
    BigInteger GrossScaled,BigInteger NetScaled);

internal sealed record SuefOwnCloseReport(SuefOwnCloseEvidence Close,
    BigInteger RealizedMaintenanceScaled,BigInteger BookedMaintenanceScaled,
    IReadOnlyList<SuefOwnCommoditySale> Sales)
{
    // Current close only; capital investments and population purchases are
    // excluded. Not a forecast or a change in cash across turns.
    internal BigInteger OperatingResultScaled=>Close.CreditScaled-BookedMaintenanceScaled;
}

internal sealed record SuefOwnFoodReceipt(CommodityId Commodity,BigInteger ConsumedMicro);
internal sealed record SuefOwnNutritionEvidence(ulong Cycle,BigInteger EfficiencyMicro,
    bool Inherited,IReadOnlyList<SuefOwnFoodReceipt> Food)
{
    internal BigInteger? PriorConditionMicro {get;init;}
    internal BigInteger? DietTargetMicro {get;init;}
}

internal static class SuefOwnEconomicReading
{
    internal static SuefOwnCloseEvidence Close(SuefProvinceStationaryPublication publication,CivilizationId owner)
    {
        var state=publication.State;
        var finance=publication.Finance;
        var account=state.Treasury.Get(owner);
        var treasury=finance.Treasuries.SingleOrDefault(row=>row.Owner==owner);
        BigInteger gross=0,net=0,tax=0;
        int count=0;
        foreach(var row in finance.Producers)
        {
            if(row.Dispatch.Lot.Owner!=owner)continue;
            gross+=row.Dispatch.GrossScaled;net+=row.NetScaled;tax+=row.TaxScaled;count++;
        }
        var costs=gross-net-tax;
        var toll=treasury?.TollIncomeScaled??BigInteger.Zero;
        var credit=publication.Consequences.Credits[owner];
        if(finance.Cycle!=state.Revision||costs.Sign<0||
            net!=(treasury?.ProducerNetScaled??BigInteger.Zero)||
            tax!=(treasury?.TaxScaled??BigInteger.Zero)||credit<net+tax+toll)
            throw new InvalidOperationException("Owner close evidence does not reconcile.");
        return new(state.Revision,account.CashScaled,gross,net,tax,costs,toll,credit,
            account.TotalInfrastructureInvestmentScaled,account.TotalSuefMaintenanceDebitsScaled,
            account.TotalDemographicPurchaseDebitsScaled,count);
    }

    internal static SuefOwnCloseReport Report(SuefProvinceStationaryPublication publication,CivilizationId owner)
    {
        var close=Close(publication,owner);
        var finance=publication.Consequences.Sustainability;
        if(finance is not null&&finance.SourceCycle!=close.Turn)
            throw new InvalidOperationException("Stale maintenance report.");
        var realized=finance?.Finances.Single(r=>r.Owner==owner).BurdenScaled??BigInteger.Zero;
        var booked=publication.SettlesMaintenance?realized:BigInteger.Zero;
        if(publication.SettlesMaintenance&&finance is null)
            throw new InvalidOperationException("Missing booked maintenance evidence.");
        var sales=publication.Finance.Producers.Where(r=>r.Dispatch.Lot.Owner==owner)
            .GroupBy(r=>r.Dispatch.Lot.Commodity).OrderBy(g=>g.Key.Value)
            .Select(g=>new SuefOwnCommoditySale(g.Key,
                g.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Dispatch.GoodsMicro),
                g.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Dispatch.GrossScaled),
                g.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.NetScaled))).ToArray();
        if(sales.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.GrossScaled)!=close.GrossScaled||
            sales.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.NetScaled)!=close.ProducerNetScaled)
            throw new InvalidOperationException("Commodity report does not reconcile to accepted sales.");
        return new(close,realized,booked,Array.AsReadOnly(sales));
    }

    internal static SuefOwnNutritionEvidence? Nutrition(SuefProvinceStationaryPublication publication,
        CivilizationId owner,PhysicalWorkerId worker)
    {
        var state=publication.State;
        if(!state.Workers.Workers.Any(w=>w.Owner==owner&&w.Id==worker)||
            state.HumanEfficiency is not { } ledger)return null;
        var record=ledger.Records.SingleOrDefault(r=>r.Owner==owner&&r.Worker==worker);
        if(record is null)
        {
            var inherited=ledger.Inherited.SingleOrDefault(r=>r.Owner==owner&&r.Worker==worker);
            return inherited is null?null:new(ledger.SourceCycle,inherited.EfficiencyMicro,true,
                Array.Empty<SuefOwnFoodReceipt>());
        }
        var nutrition=publication.Consequences.Consumption.Nutrition;
        if(nutrition is null||nutrition.SourceCycle!=ledger.SourceCycle||
            ledger.SourceCycle!=state.Revision)
            throw new InvalidOperationException("Owner nutrition evidence requires the accepted cycle.");
        var food=nutrition.Intake.Where(r=>r.Worker==worker).GroupBy(r=>r.Commodity)
            .OrderBy(g=>g.Key.Value)
            .Select(g=>new SuefOwnFoodReceipt(g.Key,g.Aggregate(BigInteger.Zero,
                (sum,row)=>sum+(BigInteger)row.ConsumedMicro))).ToArray();
        var evidence=new SuefOwnNutritionEvidence(ledger.SourceCycle,record.EfficiencyMicro,false,Array.AsReadOnly(food));
        if(publication.Consequences.Consumption.HumanCondition is { } conditions)
        {
            var condition=conditions.Single(r=>r.Worker==worker&&r.Owner==owner);
            evidence=evidence with {PriorConditionMicro=condition.PriorMicro,DietTargetMicro=condition.TargetMicro};
        }
        return evidence;
    }
}
