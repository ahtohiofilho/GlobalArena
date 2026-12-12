using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Pure owner-scoped reporting from accepted closes. No market recalculation,
// counterfactual values, foreign accounts, or draft funding in this view.
internal sealed record SuefEconomicTurnReading(ulong Turn,int Population,BigInteger CashScaled,
    BigInteger SellerNetScaled,BigInteger RevenueTaxScaled,BigInteger TollIncomeScaled,
    BigInteger InfrastructureDebitScaled,BigInteger GrowthDebitScaled);
internal sealed record SuefEconomicCommodityReading(CommodityId Item,BigInteger ProducedMicro,
    BigInteger DemandMicro,BigInteger DomesticSoldMicro,BigInteger ExportedMicro,BigInteger ImportedMicro,
    BigInteger SellerNetScaled);
internal sealed record SuefPlayerEconomicReport(IReadOnlyList<SuefEconomicTurnReading> History,
    IReadOnlyList<SuefEconomicCommodityReading> Commodities)
{
    internal static SuefPlayerEconomicReport Read(CivilizationId owner,IReadOnlyList<SuefFirstEconomicPublication> accepted)
    {
        var history=new List<SuefEconomicTurnReading>();
        BigInteger infrastructure=BigInteger.Zero,growth=BigInteger.Zero;
        foreach(var close in accepted)
        {
            var account=close.Witness.Accounts.Single(a=>a.Civilization==owner);
            var treasury=close.State.Treasury.Get(owner);
            history.Add(new(close.State.Revision,close.State.Workers.Workers.Count(w=>w.Owner==owner),
                treasury.CashScaled,account.SellerNetScaled,account.RevenueTaxScaled,account.TollIncomeScaled,
                treasury.TotalInfrastructureInvestmentScaled-infrastructure,treasury.TotalDemographicPurchaseDebitsScaled-growth));
            infrastructure=treasury.TotalInfrastructureInvestmentScaled;
            growth=treasury.TotalDemographicPurchaseDebitsScaled;
        }
        if(accepted.Count==0) return new(history.AsReadOnly(),Array.Empty<SuefEconomicCommodityReading>());
        var witness=accepted[^1].Witness;
        var supply=witness.Supply.Where(l=>l.Owner==owner).ToLookup(l=>l.Commodity);
        var demand=witness.Demand.Where(l=>l.Owner==owner).ToLookup(l=>l.Commodity);
        var sales=witness.Lines.Where(l=>l.Seller==owner).ToLookup(l=>l.Commodity);
        var purchases=witness.Lines.Where(l=>l.Buyer==owner && l.Seller!=owner).ToLookup(l=>l.Commodity);
        var items=witness.Settlement.Demand.Commodities.OrderBy(c=>c.Value);
        var rows=items.Select(item=>new SuefEconomicCommodityReading(item,
            supply[item].Aggregate(BigInteger.Zero,(sum,l)=>sum+l.CapacityMicroPerTurn),
            demand[item].Aggregate(BigInteger.Zero,(sum,l)=>sum+l.DemandMicro),
            sales[item].Where(l=>l.Buyer==owner).Aggregate(BigInteger.Zero,(sum,l)=>sum+l.GoodsMicro),
            sales[item].Where(l=>l.Buyer!=owner).Aggregate(BigInteger.Zero,(sum,l)=>sum+l.GoodsMicro),
            purchases[item].Aggregate(BigInteger.Zero,(sum,l)=>sum+l.GoodsMicro),
            sales[item].Aggregate(BigInteger.Zero,(sum,l)=>sum+l.SellerNetScaled))).ToArray();
        return new(history.AsReadOnly(),Array.AsReadOnly(rows));
    }
}
