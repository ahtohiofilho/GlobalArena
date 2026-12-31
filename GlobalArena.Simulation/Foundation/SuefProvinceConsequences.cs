using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Detached downstream proposal. Native equations only; the provincial
// interface is not allowed to publish, reallocate or invent physical stock.
internal sealed record SuefProvinceConsequenceReading(ulong SourceCycle,
    SuefProvinceConsumptionReading Consumption,
    IReadOnlyDictionary<CivilizationId,BigInteger> Credits,
    SuefSurvivingCapitalLedger? CapitalTracking,
    SuefSustainabilityPressure.Reading? Sustainability,
    IReadOnlyList<SuefIndustrialCapitalProject>? IndustrialLoss,
    IReadOnlyList<SuefElectricalCapitalProject>? ElectricalLoss);

internal static class SuefProvinceConsequences
{
    internal static SuefProvinceConsequenceReading Read(SuefPhysicalCalendar physical,
        SuefProvinceMarketPlan market,SuefProvinceEndpointPlan endpoints,SuefProvinceFinancialClose close,
        SuefRecomposedCalendarProvider provider,FoundationActivityCommodityDemandPolicy demand,
        SuefElectricalTurn? grid=null,IReadOnlyDictionary<CivilizationId,BigInteger>? growth=null)
    {
        if(physical.Beginning.WorldBinding!=provider.Binding||
            provider.ElectricalOperation!=(grid is not null)||
            grid is not null&&!ReferenceEquals(grid.Installation,physical.ElectricalInstallation))
            throw new ArgumentException("Require matching physical calendar and electrical close.");
        SuefProvinceConsumptionReading consumption;
        using(FoundationTurnProfiler.Measure("province.consequences.consumption"))
            consumption=SuefProvinceConsumptionSettlement.Read(physical,market,endpoints,close,provider.Primary,demand,grid,provider.HumanConditionInertia);
        // Province receipts need not credit every civilization. Restore
        // zero rows for inactive owners, as in the native financial bridge.
        var credits=physical.Beginning.Civilizations.Civilizations.ToDictionary(o=>o,_=>BigInteger.Zero);
        var credited=new HashSet<CivilizationId>();
        foreach(var c in close.Treasuries)
        {
            if(!credits.ContainsKey(c.Owner)||!credited.Add(c.Owner)||c.TotalScaled.Sign<0)
                throw new ArgumentException("Invalid provincial treasury credit.");
            credits[c.Owner]=c.TotalScaled;
        }
        if(credits.Values.Aggregate(BigInteger.Zero,(sum,v)=>sum+v)!=close.GrossScaled-close.FreightScaled)
            throw new InvalidOperationException("Provincial credits do not conserve settled cargo value.");
        if(grid is not null)
            foreach(var f in grid.Close.Finances)
                credits[f.Owner]+=f.CreditScaled;
        var maintenance=consumption.Maintenance;
        ulong cycle=consumption.SourceCycle;
        SuefSurvivingCapitalLedger? tracking;
        SuefSustainabilityPressure.Reading? sustainability;
        using(FoundationTurnProfiler.Measure("province.consequences.material_finance_loss"))
            (tracking,sustainability)=SuefRecomposedMaintenance.ReadFinanceAndAdvance(physical,cycle,provider,credits,grid,maintenance,growth);
        var industrial=provider.IndustrialEffects?.Close(physical.Beginning,physical.Ending,
            sustainability?.Materials??throw new InvalidOperationException("Missing industrial material receipts."));
        var electrical=provider.ElectricalMaintenance?.Close(physical.Beginning.Treasury,physical.Ending.Treasury,
            maintenance??throw new InvalidOperationException("Missing electrical maintenance receipts."));
        return new(cycle,consumption,new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,BigInteger>(credits),
            tracking,sustainability,industrial is null?null:Array.AsReadOnly(industrial),
            electrical is null?null:Array.AsReadOnly(electrical));
    }
}
