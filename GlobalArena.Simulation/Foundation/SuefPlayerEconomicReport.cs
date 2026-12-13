using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Pure owner-scoped reporting from accepted closes. No market recalculation,
// counterfactual values, foreign accounts, or draft funding in this view.
internal sealed record SuefEconomicTurnReading(ulong Turn,int Population,BigInteger CashScaled,
    BigInteger SellerNetScaled,BigInteger RevenueTaxScaled,BigInteger TollIncomeScaled,
    BigInteger InfrastructureDebitScaled,BigInteger GrowthDebitScaled)
{
    internal BigInteger MaintenanceDebitScaled { get; init; }
    internal BigInteger? ObservedMaintenanceBurdenScaled { get; init; }
    internal bool MaintenanceSettled { get; init; }
    internal BigInteger OperatingResultScaled=>SellerNetScaled+RevenueTaxScaled+TollIncomeScaled-MaintenanceDebitScaled;
    internal BigInteger CommissionedCapitalMicro { get; init; }
    internal BigInteger SurvivingCapitalMicro { get; init; }
    internal BigInteger CapitalLossMicro { get; init; }
    internal BigInteger CumulativeCapitalLossMicro { get; init; }
}
internal sealed record SuefEconomicCommodityReading(CommodityId Item,BigInteger ProducedMicro,
    BigInteger DemandMicro,BigInteger DomesticSoldMicro,BigInteger ExportedMicro,BigInteger ImportedMicro,
    BigInteger SellerNetScaled)
{
    // Domestic sales across distinct nodes, not own same-node receipts.
    internal BigInteger DomesticIntertileSoldMicro { get; init; }
    internal BigInteger DomesticIntertileFreightScaled { get; init; }
    internal BigInteger? ReceivedMicro { get; init; }
    internal BigInteger? MaintainedMicro { get; init; }
    internal BigInteger? UnmetMicro { get; init; }
    internal BigInteger? ExcessMicro { get; init; }
}
internal sealed record SuefPlayerEconomicReport(IReadOnlyList<SuefEconomicTurnReading> History,
    IReadOnlyList<SuefEconomicCommodityReading> Commodities)
{
    internal static SuefPlayerEconomicReport Read(CivilizationId owner,IReadOnlyList<SuefFirstEconomicPublication> accepted)
    {
        var history=new List<SuefEconomicTurnReading>();
        BigInteger infrastructure=BigInteger.Zero,growth=BigInteger.Zero,
            maintenance=BigInteger.Zero,loss=BigInteger.Zero;
        foreach(var close in accepted)
        {
            var account=close.Witness.Accounts.Single(a=>a.Civilization==owner);
            var treasury=close.State.Treasury.Get(owner);
            var commissioned=close.State.Constructions.Projects.Where(p=>p.Investor==owner&&p.IsActivated)
                .Aggregate(BigInteger.Zero,(sum,p)=>sum+p.FundedMoneyMicro)+
                close.State.ProductiveInfrastructure.Projects.Where(p=>p.Investor==owner&&p.IsActivated)
                .Aggregate(BigInteger.Zero,(sum,p)=>sum+p.FundedMoneyMicro);
            var cumulativeLoss=close.State.SuefCapitalTracking?.Entries.Where(e=>e.Asset.Owner==owner)
                .Aggregate(BigInteger.Zero,(sum,e)=>sum+e.CumulativeLossMoneyMicro)??BigInteger.Zero;
            var burden=close.Sustainability?.Finances.Single(f=>f.Owner==owner).BurdenScaled;
            history.Add(new(close.State.Revision,close.State.Workers.Workers.Count(w=>w.Owner==owner),
                treasury.CashScaled,account.SellerNetScaled,account.RevenueTaxScaled,account.TollIncomeScaled,
                treasury.TotalInfrastructureInvestmentScaled-infrastructure,treasury.TotalDemographicPurchaseDebitsScaled-growth)
            {
                MaintenanceDebitScaled=treasury.TotalSuefMaintenanceDebitsScaled-maintenance,
                ObservedMaintenanceBurdenScaled=burden,
                MaintenanceSettled=close.State.Treasury.LastSuefMaintenanceSettlementCycleOrdinal==close.State.Revision,
                CommissionedCapitalMicro=commissioned,
                SurvivingCapitalMicro=commissioned-cumulativeLoss,
                CapitalLossMicro=cumulativeLoss-loss,
                CumulativeCapitalLossMicro=cumulativeLoss
            });
            infrastructure=treasury.TotalInfrastructureInvestmentScaled;
            growth=treasury.TotalDemographicPurchaseDebitsScaled;
            maintenance=treasury.TotalSuefMaintenanceDebitsScaled;
            loss=cumulativeLoss;
        }
        if(accepted.Count==0) return new(history.AsReadOnly(),Array.Empty<SuefEconomicCommodityReading>());
        var witness=accepted[^1].Witness;
        var supply=witness.Supply.Where(l=>l.Owner==owner).ToLookup(l=>l.Commodity);
        var demand=witness.Demand.Where(l=>l.Owner==owner).ToLookup(l=>l.Commodity);
        var sales=witness.Lines.Where(l=>l.Seller==owner).ToLookup(l=>l.Commodity);
        var purchases=witness.Lines.Where(l=>l.Buyer==owner && l.Seller!=owner).ToLookup(l=>l.Commodity);
        var items=witness.Settlement.Demand.Commodities.OrderBy(c=>c.Value);
        var actual=accepted[^1].Maintenance?.Buckets.Where(b=>b.Owner==owner).ToLookup(b=>b.Item);
        var rows=items.Select(item=>new SuefEconomicCommodityReading(item,
            supply[item].Aggregate(BigInteger.Zero,(sum,l)=>sum+l.CapacityMicroPerTurn),
            demand[item].Aggregate(BigInteger.Zero,(sum,l)=>sum+l.DemandMicro),
            sales[item].Where(l=>l.Buyer==owner).Aggregate(BigInteger.Zero,(sum,l)=>sum+l.GoodsMicro),
            sales[item].Where(l=>l.Buyer!=owner).Aggregate(BigInteger.Zero,(sum,l)=>sum+l.GoodsMicro),
            purchases[item].Aggregate(BigInteger.Zero,(sum,l)=>sum+l.GoodsMicro),
            sales[item].Aggregate(BigInteger.Zero,(sum,l)=>sum+l.SellerNetScaled))
            {
                DomesticIntertileSoldMicro=sales[item].Where(l=>l.Buyer==owner&&l.SourceTile!=l.BuyerTile)
                    .Aggregate(BigInteger.Zero,(sum,l)=>sum+l.GoodsMicro),
                DomesticIntertileFreightScaled=sales[item].Where(l=>l.Buyer==owner&&l.SourceTile!=l.BuyerTile)
                    .Aggregate(BigInteger.Zero,(sum,l)=>sum+l.PhysicalFreightScaled),
                ReceivedMicro=actual?[item].Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.ReceivedMicro),
                MaintainedMicro=actual?[item].Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.MaintainedMicro),
                UnmetMicro=actual?[item].Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.UnmetMicro),
                ExcessMicro=actual?[item].Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.ExcessMicro)
            }).ToArray();
        return new(history.AsReadOnly(),Array.AsReadOnly(rows));
    }
}
