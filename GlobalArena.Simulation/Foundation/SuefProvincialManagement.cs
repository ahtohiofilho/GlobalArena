using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefProvincialManagementRow(StrategicCellId Province,
    SuefProvincialWorkforceRow? Workforce,IReadOnlyList<SuefProvincialMarketFlow> Markets,
    IReadOnlyList<SuefProvincialCapitalRow> Capital,
    IReadOnlyList<SuefProvincialTradeFlow> Outgoing,IReadOnlyList<SuefProvincialTradeFlow> Incoming)
{
    internal int Residents=>Workforce?.Residents.Count??0;
    internal BigInteger OperatingResultBeforeTollIncomeScaled=>Markets.Aggregate(BigInteger.Zero,
        (sum,m)=>sum+m.ResultBeforeTollIncomeScaled);
    internal SuefProvincialCapitalAmounts CapitalTotal=>SuefProvincialCapitalAmounts.Sum(Capital.Select(c=>c.Amounts));
}

// Trusted host-side management view. The last accepted flow and current
// census/stock share a revision, but are different accounting periods:
// newly commissioned capital and newborns are opening stock, not past flow.
// Unresolved attribution is kept outside the actual province catalogue.
internal sealed class SuefProvincialManagement
{
    private readonly SuefProvincialWorkforce _workforce;
    internal CivilizationId Owner=>_workforce.Owner;
    internal ulong SourceCycle=>_workforce.SourceCycle;
    internal bool IsCurrent=>_workforce.IsCurrent;
    internal IReadOnlyList<SuefProvincialManagementRow> Provinces { get; }
    internal IReadOnlyList<SuefProvincialMarketFlow> UnresolvedMarkets { get; }
    internal IReadOnlyList<SuefProvincialCapitalRow> UnresolvedCapital { get; }
    internal IReadOnlyList<SuefProvincialTradeFlow> UnresolvedOutgoing { get; }
    internal IReadOnlyList<SuefProvincialTradeFlow> UnresolvedIncoming { get; }
    internal SuefProvincialOwnerReconciliation Finance { get; }

    private SuefProvincialManagement(SuefProvincialWorkforce workforce,
        SuefProvincialManagementRow[] provinces,SuefProvincialMarketFlow[] unresolvedMarkets,
        SuefProvincialCapitalRow[] unresolvedCapital,SuefProvincialTradeFlow[] unresolvedOutgoing,
        SuefProvincialTradeFlow[] unresolvedIncoming,SuefProvincialOwnerReconciliation finance)
    {
        _workforce=workforce;Provinces=Array.AsReadOnly(provinces);
        UnresolvedMarkets=Array.AsReadOnly(unresolvedMarkets);UnresolvedCapital=Array.AsReadOnly(unresolvedCapital);
        UnresolvedOutgoing=Array.AsReadOnly(unresolvedOutgoing);UnresolvedIncoming=Array.AsReadOnly(unresolvedIncoming);
        Finance=finance;
    }

    internal static SuefProvincialManagement Capture(SuefConsecutiveEconomicSession session,CivilizationId owner)
    {
        var workforce=SuefProvincialWorkforce.Capture(session,owner);
        // Deliberately inherit the stationary accepted-close contract.
        // Do not disguise unavailable historical flows as zero.
        var flows=SuefProvincialEconomicFlows.Capture(session);
        var stock=SuefProvincialCapital.Capture(session);
        if(!workforce.IsCurrent || workforce.SourceCycle!=flows.SourceCycle || workforce.SourceCycle!=stock.SourceCycle)
            throw new InvalidOperationException("Provincial management evidence spans different openings.");
        var markets=flows.Markets.Where(m=>m.Key.Owner==owner).ToArray();
        var capital=stock.Provinces.Where(c=>c.Owner==owner).ToArray();
        var outgoing=flows.Trade.Where(t=>t.Seller.Owner==owner).ToArray();
        var incoming=flows.Trade.Where(t=>t.Buyer.Owner==owner).ToArray();
        var ids=workforce.Provinces.Select(p=>p.Province)
            .Concat(markets.Where(m=>m.Key.Province.HasValue).Select(m=>m.Key.Province!.Value))
            .Concat(capital.Where(c=>c.Province.HasValue).Select(c=>c.Province!.Value))
            .Distinct().OrderBy(p=>p.Value).ToArray();
        var workersByProvince=workforce.Provinces.ToDictionary(p=>p.Province);
        var rows=ids.Select(id=>new SuefProvincialManagementRow(id,workersByProvince.GetValueOrDefault(id),
            Array.AsReadOnly(markets.Where(m=>m.Key.Province==id).ToArray()),
            Array.AsReadOnly(capital.Where(c=>c.Province==id).ToArray()),
            Array.AsReadOnly(outgoing.Where(t=>t.Seller.Province==id).ToArray()),
            Array.AsReadOnly(incoming.Where(t=>t.Buyer.Province==id).ToArray()))).ToArray();
        var unresolvedMarkets=markets.Where(m=>!m.Key.Province.HasValue).ToArray();
        var unresolvedCapital=capital.Where(c=>!c.Province.HasValue).ToArray();
        var unresolvedOutgoing=outgoing.Where(t=>!t.Seller.Province.HasValue).ToArray();
        var unresolvedIncoming=incoming.Where(t=>!t.Buyer.Province.HasValue).ToArray();
        var finance=flows.Owners.Single(f=>f.Owner==owner);
        if(rows.Sum(p=>p.Residents)!=workforce.Provinces.Sum(p=>p.Residents.Count) ||
            rows.Sum(p=>p.Markets.Count)+unresolvedMarkets.Length!=markets.Length ||
            rows.Sum(p=>p.Capital.Count)+unresolvedCapital.Length!=capital.Length ||
            rows.Sum(p=>p.Outgoing.Count)+unresolvedOutgoing.Length!=outgoing.Length ||
            rows.Sum(p=>p.Incoming.Count)+unresolvedIncoming.Length!=incoming.Length ||
            rows.Aggregate(BigInteger.Zero,(sum,p)=>sum+p.OperatingResultBeforeTollIncomeScaled)+
                unresolvedMarkets.Aggregate(BigInteger.Zero,(sum,m)=>sum+m.ResultBeforeTollIncomeScaled)
                !=finance.ResultBeforeTollIncomeScaled ||
            SuefProvincialCapitalAmounts.Sum(rows.Select(p=>p.CapitalTotal).Concat(unresolvedCapital.Select(c=>c.Amounts)))!=
                SuefProvincialCapitalAmounts.Sum(capital.Select(c=>c.Amounts)))
            throw new InvalidOperationException("Integrated provincial management did not conserve owner evidence.");
        if(!workforce.IsCurrent)throw new InvalidOperationException("Opening changed during provincial management capture.");
        return new(workforce,rows,unresolvedMarkets,unresolvedCapital,unresolvedOutgoing,unresolvedIncoming,finance);
    }

    internal SuefTerritorialOccupationDraft PrepareProvince(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,StrategicCellId province,int maxCandidates,
        int maxQuotes,long maxBuyerChecks,BigInteger marginScaled)
        =>_workforce.PrepareProvince(session,paths,province,maxCandidates,maxQuotes,maxBuyerChecks,marginScaled);
}
