using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Physical-side consumption contract. The market never sees worker or
// asset identities. Actual received goods and common final prices enter
// the very same native nutrition and maintenance readers.
internal readonly record struct SuefHumanConditionEvidence(PhysicalWorkerId Worker,CivilizationId Owner,
    BigInteger PriorMicro,BigInteger TargetMicro);

internal sealed record SuefProvinceConsumptionReading(ulong SourceCycle,
    SuefNutritionReading? Nutrition,SuefRealizedMaintenance.Reading? Maintenance)
{
    // Accepted-close observation only; no second nutrition calculation or canonical ledger.
    internal IReadOnlyList<SuefHumanConditionEvidence>? HumanCondition {get;init;}
}

internal static class SuefProvinceConsumptionSettlement
{
    internal static SuefProvinceConsumptionReading Read(SuefPhysicalCalendar physical,
        SuefProvinceMarketPlan market,SuefProvinceEndpointPlan endpoints,
        SuefProvinceFinancialClose close,SuefPrimaryProduction primary,
        FoundationActivityCommodityDemandPolicy demandPolicy,SuefElectricalTurn? grid=null,
        FoundationHumanConditionResponse.Inertia? humanConditionInertia=null)
    {
        ulong cycle=checked(physical.Beginning.Revision+1UL);
        if(market.SourceCycle!=cycle||endpoints.SourceCycle!=cycle||close.Cycle!=cycle||
            market.Supply.Any(s=>s.UnsoldMicro!=0UL)||
            market.Supply.Aggregate(0UL,(sum,s)=>checked(sum+s.ProducedMicro))!=physical.Market.TotalActiveCapacityMicroPerTurn)
            throw new ArgumentException("Require matching fully settled provincial opening.");
        var demand=physical.Market.DemandByCivilization.ToDictionary(d=>(d.Owner,d.Tile,d.Commodity));
        var prices=market.Prices.ToDictionary(p=>p.Pool);
        var totals=market.Receipts.ToArray();
        var grouped=endpoints.Receptions.ToLookup(x=>x.ReceiptOrdinal);
        if(grouped.Any(g=>g.Key<=0||g.Key>totals.Length))
            throw new ArgumentException("Unknown consumption receipt.");
        BigInteger gross=0;
        for(int i=0;i<totals.Length;i++)
        {
            var row=totals[i];
            if(!prices.TryGetValue(row.Target,out var price)||price.PriceMicro!=row.PriceMicro)
                throw new ArgumentException("Receipt price differs from common final price.");
            ulong goods=0;BigInteger value=0;
            foreach(var reception in grouped[i+1])
            {
                var member=reception.Member;
                if(member.Pool!=row.Target||!demand.TryGetValue((member.Buyer,member.Tile,member.Pool.Commodity),out var d)||
                    d.DemandMicro!=member.DemandMicro||reception.GoodsMicro==0UL||
                    reception.GrossScaled!=new BigInteger(reception.GoodsMicro)*row.PriceMicro*10000)
                    throw new ArgumentException("Consumption requires actual admitted buyer demand and settled price.");
                goods=checked(goods+reception.GoodsMicro);value+=reception.GrossScaled;
            }
            if(goods!=row.GoodsMicro||value!=row.GrossScaled)
                throw new InvalidOperationException("Consumption receipt not conserved.");
            gross+=value;
        }
        if(gross!=close.GrossScaled)
            throw new InvalidOperationException("Consumption value does not reconcile to financial close.");
        var delivered=endpoints.Receptions.GroupBy(x=>(Buyer:x.Member.Buyer,BuyerTile:x.Member.Tile,
            Commodity:x.Member.Pool.Commodity)).Select(g=>(g.Key.Buyer,g.Key.BuyerTile,g.Key.Commodity,
                GoodsMicro:g.Aggregate(0UL,(sum,x)=>checked(sum+x.GoodsMicro)),
                PriceMicro:g.Select(x=>prices[x.Member.Pool].PriceMicro!.Value).Distinct().Single())).ToArray();
        var produced=physical.Market.SupplyLots.GroupBy(x=>x.Commodity)
            .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,x)=>checked(sum+x.CapacityMicroPerTurn)));
        var consumed=delivered.GroupBy(x=>x.Commodity)
            .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,x)=>checked(sum+x.GoodsMicro)));
        if(produced.Count!=consumed.Count||produced.Any(x=>consumed.GetValueOrDefault(x.Key)!=x.Value))
            throw new InvalidOperationException("Consumption does not conserve each real commodity.");
        SuefNutritionReading? nutrition=null;
        List<SuefHumanConditionEvidence>? condition=null;
        if(humanConditionInertia is not null&&physical.Beginning.HumanEfficiency is not {AppliesToProduction:true})
            throw new InvalidOperationException("Human condition requires actual prior-close production efficiency.");
        if(physical.Ending.HumanEfficiency is {} efficiency)
        {
            if(!ReferenceEquals(physical.Beginning.HumanEfficiency,efficiency)||efficiency.SourceCycle!=cycle-1UL)
                throw new InvalidOperationException("Require actual prior nutrition.");
            using var nutritionPhase=FoundationTurnProfiler.Measure("province.consumption.nutrition");
            nutrition=SuefFirstEconomicPublication.ReadClosingNutritionFromReceipts(physical.Ending,physical.Timeline,
                delivered.Select(x=>(x.Buyer,x.BuyerTile,x.Commodity,x.GoodsMicro)),physical.Market.SupplyLots,
                physical.Market.DemandByCivilization,physical.MilitaryProcurement,primary,demandPolicy,cycle,
                efficiency.SubsistenceMicroPerWholeGood,efficiency.BetaNumerator,efficiency.BetaDenominator,0);
            if(humanConditionInertia is not null)
            {
                // Receipts and diet target are unchanged. Only the actual
                // next-close human condition converges from prior H.
                var census=physical.Beginning.Workers.Workers.ToDictionary(w=>w.Id);
                var evidence=new List<SuefHumanConditionEvidence>(nutrition.Records.Count);
                nutrition=nutrition with {Records=Array.AsReadOnly(nutrition.Records.Select(r=>{
                    var prior=census[r.Worker];
                    if(prior.Owner!=r.Owner)throw new InvalidOperationException("Require unchanged civilian ownership.");
                    var h=efficiency.ReadProductionEfficiency(prior,physical.Beginning.Treasury.LastSettledEconomicCycleOrdinal);
                    evidence.Add(new(r.Worker,r.Owner,h,r.EfficiencyMicro));
                    return r with {EfficiencyMicro=FoundationHumanConditionResponse.Advance(h,r.EfficiencyMicro,humanConditionInertia)};
                }).ToArray())};
                condition=evidence;
            }
        }
        // This is the civilian recomposed path. The distinct timed
        // military-maintenance/last-leg publication still needs qualification.
        if(physical.MilitaryProcurement.Count!=0)
            throw new InvalidOperationException("Provincial military maintenance integration not yet qualified.");
        SuefRealizedMaintenance.Reading? maintenance;
        using(FoundationTurnProfiler.Measure("province.consumption.maintenance"))
            maintenance=physical.InstalledDemand is null?null:
                SuefRealizedMaintenance.ReadRecomposedFromReceipts(physical,cycle,delivered,grid);
        return new(cycle,nutrition,maintenance){HumanCondition=condition?.AsReadOnly()};
    }
}
