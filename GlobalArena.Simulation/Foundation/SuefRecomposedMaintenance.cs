using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Explicit civilian capital maintenance adapter. All quantity attribution,
// monetary burden and loss equations are the existing native operations.
internal static class SuefRecomposedMaintenance
{
    internal static SuefSurvivingCapitalLedger? Advance(SuefRecomposedEconomicClose close,
        SuefRecomposedCalendarProvider provider,SuefRealizedMaintenance.Reading? maintenance)
        =>Advance(close.Physical,close.Economic.Ordinal,provider,maintenance);

    internal static SuefSurvivingCapitalLedger? Advance(SuefPhysicalCalendar physical,ulong cycle,
        SuefRecomposedCalendarProvider provider,SuefRealizedMaintenance.Reading? maintenance)
        =>AdvanceCore(physical,cycle,provider,maintenance,null);

    // Both consequences consume the same realized material fractions.
    // The finance reader validates and projects every share exactly once.
    // Its additional electrical share category is currently empty (all
    // industrial power is excluded). Preserve the historical independent
    // projection if another category is introduced in the future.
    internal static (SuefSurvivingCapitalLedger? Tracking,SuefSustainabilityPressure.Reading? Sustainability)
        ReadFinanceAndAdvance(SuefPhysicalCalendar physical,ulong cycle,SuefRecomposedCalendarProvider provider,
            IReadOnlyDictionary<CivilizationId,BigInteger> credits,SuefElectricalTurn? grid,
            SuefRealizedMaintenance.Reading? maintenance,IReadOnlyDictionary<CivilizationId,BigInteger>? growth=null)
    {
        if(maintenance is null)return (Advance(physical,cycle,provider,null),null);
        var finance=ReadFinance(physical,cycle,credits,grid,maintenance,growth);
        var shared=maintenance.IndustrialElectricityShares.Any(s=>!s.Asset.Industry.HasValue)?null:finance.Materials;
        return (AdvanceCore(physical,cycle,provider,maintenance,shared),finance);
    }

    private static SuefSurvivingCapitalLedger? AdvanceCore(SuefPhysicalCalendar physical,ulong cycle,
        SuefRecomposedCalendarProvider provider,SuefRealizedMaintenance.Reading? maintenance,
        IReadOnlyList<SuefSustainabilityPressure.Material>? projected)
    {
        var opening=physical.Beginning;
        var ending=physical.Ending;
        var prior=opening.SuefCapitalTracking;
        if(!ReferenceEquals(prior,ending.SuefCapitalTracking)||cycle!=checked(opening.Revision+1UL))
            throw new InvalidOperationException("Capital tracking needs actual consecutive opening.");
        if(provider.LossPolicy is not { } loss)
        {
            if(prior is not null||maintenance is not null)throw new InvalidOperationException("Cannot change maintenance policy.");
            return null;
        }
        var installed=physical.InstalledDemand??throw new InvalidOperationException("Missing installed demand.");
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
                projected??SuefSustainabilityPressure.ReadMaterials(maintenance.Buckets.SelectMany(b=>b.Shares).Where(s=>!s.Asset.FuelGeneratorId.HasValue&&!s.Asset.ElectricalCapital.HasValue)),loss.Weights,loss.Inertia);
            return SuefVerifiedCapitalLossTransition.AdvanceEvidence(opening,ending,ledger,evidence,loss.Inertia,cycle);
        }
        if(ledger.Entries.Count!=0)throw new InvalidOperationException("Cannot disable tracked losses.");
        var before=SuefSurvivingCapitalLedger.Commissioned(opening.Constructions,opening.ProductiveInfrastructure);
        var after=SuefSurvivingCapitalLedger.Commissioned(ending.Constructions,ending.ProductiveInfrastructure);
        return ledger.Advance(cycle,before,after,before.Keys.Select(key=>new SuefSurvivingCapitalLedger.Loss(key,0UL,BigInteger.Zero)));
    }

    internal static SuefSustainabilityPressure.Reading ReadFinance(SuefRecomposedEconomicClose close,
        SuefRealizedMaintenance.Reading maintenance,IReadOnlyDictionary<CivilizationId,BigInteger>? growth=null)
        =>ReadFinance(close.Physical,close.Economic.Ordinal,close.Credits,close.Electrical,maintenance,growth);

    internal static SuefSustainabilityPressure.Reading ReadFinance(SuefPhysicalCalendar physical,ulong cycle,
        IReadOnlyDictionary<CivilizationId,BigInteger> credits,SuefElectricalTurn? grid,
        SuefRealizedMaintenance.Reading maintenance,IReadOnlyDictionary<CivilizationId,BigInteger>? growth=null)
    {
        if(maintenance.SourceCycle!=cycle||cycle!=checked(physical.Beginning.Revision+1UL))
            throw new ArgumentException("Foreign maintenance cycle.");
        if(!physical.Beginning.Civilizations.Civilizations.ToHashSet().SetEquals(credits.Keys)||
            credits.Values.Any(v=>v.Sign<0)||growth is not null&&growth.Keys.Any(o=>!credits.ContainsKey(o)))
            throw new ArgumentException("Require complete civilization credit roster.");
        var burdens=maintenance.Buckets.GroupBy(b=>b.Owner).ToDictionary(g=>g.Key,
            g=>g.Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.BurdenScaled));
        // Operating electricity is still paid once in the existing
        // monetary burden channel. It is not industrial capital upkeep.
        if(grid is { } electrical)
            foreach(var finance in electrical.Close.Finances)
                burdens[finance.Owner]=burdens.GetValueOrDefault(finance.Owner)+finance.BurdenScaled;
        var ending=physical.Ending;
        var finances=credits.OrderBy(p=>p.Key.Value).Select(p=>
            SuefSustainabilityPressure.EvaluateFinance(p.Key,ending.Treasury.IsInitialized?
                ending.Treasury.Get(p.Key).CashScaled:BigInteger.Zero,p.Value,growth?.GetValueOrDefault(p.Key)??BigInteger.Zero,burdens.GetValueOrDefault(p.Key))).ToArray();
        return new(maintenance.SourceCycle,Array.AsReadOnly(SuefSustainabilityPressure.ReadMaterials(
            maintenance.Buckets.SelectMany(b=>b.Shares).Where(s=>!s.Asset.FuelGeneratorId.HasValue&&!s.Asset.ElectricalCapital.HasValue)
                .Concat(maintenance.IndustrialElectricityShares.Where(s=>!s.Asset.Industry.HasValue)))),Array.AsReadOnly(finances));
    }
}
