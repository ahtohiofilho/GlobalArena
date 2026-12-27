using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Explicit civilian capital maintenance adapter. All quantity attribution,
// monetary burden and loss equations are the existing native operations.
internal static class SuefRecomposedMaintenance
{
    internal static SuefSurvivingCapitalLedger? Advance(SuefRecomposedEconomicClose close,
        SuefRecomposedCalendarProvider provider,SuefRealizedMaintenance.Reading? maintenance)
    {
        var opening=close.Physical.Beginning;
        var ending=close.Physical.Ending;
        var prior=opening.SuefCapitalTracking;
        ulong cycle=close.Economic.Ordinal;
        if(!ReferenceEquals(prior,ending.SuefCapitalTracking)||cycle!=checked(opening.Revision+1UL))
            throw new InvalidOperationException("Capital tracking needs actual consecutive opening.");
        if(provider.LossPolicy is not { } loss)
        {
            if(prior is not null||maintenance is not null)throw new InvalidOperationException("Cannot change maintenance policy.");
            return null;
        }
        var installed=close.Physical.InstalledDemand??throw new InvalidOperationException("Missing installed demand.");
        if(maintenance is null||maintenance.SourceCycle!=cycle)
            throw new InvalidOperationException("Missing actual maintenance receipts.");
        if(prior is null&&opening.Revision!=0UL)throw new InvalidOperationException("Tracking must start at genesis.");
        var denominator=SuefCapitalDegradationResponse.Scale*loss.Inertia.Denominator;
        var ledger=prior??SuefSurvivingCapitalLedger.Create(denominator);
        if(ledger.SourceCycle!=opening.Revision||ledger.ResidualDenominator!=denominator)
            throw new InvalidOperationException("Foreign capital tracking policy.");
        if(loss.ApplyExperimentalLoss)
        {
            var evidence=SuefCapitalLossAudit.ReadEvidence(installed,cycle,
                SuefSustainabilityPressure.ReadMaterials(maintenance.Buckets.SelectMany(b=>b.Shares).Where(s=>!s.Asset.FuelGeneratorId.HasValue&&!s.Asset.ElectricalCapital.HasValue)),loss.Weights,loss.Inertia);
            return SuefVerifiedCapitalLossTransition.AdvanceEvidence(opening,ending,ledger,evidence,loss.Inertia,cycle);
        }
        if(ledger.Entries.Count!=0)throw new InvalidOperationException("Cannot disable tracked losses.");
        var before=SuefSurvivingCapitalLedger.Commissioned(opening.Constructions,opening.ProductiveInfrastructure);
        var after=SuefSurvivingCapitalLedger.Commissioned(ending.Constructions,ending.ProductiveInfrastructure);
        return ledger.Advance(cycle,before,after,before.Keys.Select(key=>new SuefSurvivingCapitalLedger.Loss(key,0UL,BigInteger.Zero)));
    }

    internal static SuefSustainabilityPressure.Reading ReadFinance(SuefRecomposedEconomicClose close,
        SuefRealizedMaintenance.Reading maintenance,IReadOnlyDictionary<CivilizationId,BigInteger>? growth=null)
    {
        if(maintenance.SourceCycle!=close.Economic.Ordinal)throw new ArgumentException("Foreign maintenance cycle.");
        var burdens=maintenance.Buckets.GroupBy(b=>b.Owner).ToDictionary(g=>g.Key,
            g=>g.Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.BurdenScaled));
        // Add only actual delivered electrical purchases to the same
        // monetary burden channel. They are not a second material basket
        // or a claim against productive/logistic capital degradation.
        if(close.Electrical is { } electrical)
            foreach(var finance in electrical.Close.Finances)
                burdens[finance.Owner]=burdens.GetValueOrDefault(finance.Owner)+finance.BurdenScaled;
        var ending=close.Physical.Ending;
        var finances=close.Credits.OrderBy(p=>p.Key.Value).Select(p=>
            SuefSustainabilityPressure.EvaluateFinance(p.Key,ending.Treasury.IsInitialized?
                ending.Treasury.Get(p.Key).CashScaled:BigInteger.Zero,p.Value,growth?.GetValueOrDefault(p.Key)??BigInteger.Zero,burdens.GetValueOrDefault(p.Key))).ToArray();
        return new(maintenance.SourceCycle,Array.AsReadOnly(SuefSustainabilityPressure.ReadMaterials(
            maintenance.Buckets.SelectMany(b=>b.Shares).Where(s=>!s.Asset.FuelGeneratorId.HasValue&&!s.Asset.ElectricalCapital.HasValue).Concat(maintenance.IndustrialElectricityShares))),Array.AsReadOnly(finances));
    }
}
