using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Verified close adapter for the dormant capital ledger. All
/// commissioned stock survives until the economic readers are migrated
/// together. No loss, default inertia, debit or new market authority.</summary>
internal static class SuefCapitalTrackingPublication
{
    internal static SuefSurvivingCapitalLedger? Advance(SuefTimedEconomicClose verified)
    {
        var beginning=verified.Physical.Beginning;
        var ending=verified.Physical.Ending;
        var prior=beginning.SuefCapitalTracking;
        var cycle=verified.Economic.Ordinal;
        if(!ReferenceEquals(prior,ending.SuefCapitalTracking) ||
            cycle!=checked(beginning.Revision+1UL) || ending.Revision!=beginning.Revision)
            throw new InvalidOperationException("Capital tracking requires exact opening ledger and consecutive close.");
        if(verified.EffectiveProvider.CapitalTrackingInertiaDenominator is not { } inertiaDenominator)
        {
            if(prior is not null) throw new InvalidOperationException("Capital tracking cannot be disabled.");
            return null;
        }
        if(verified.Physical.InstalledDemand is null)
            throw new InvalidOperationException("Capital tracking needs installed demand provenance.");
        var denominator=SuefCapitalDegradationResponse.Scale*inertiaDenominator;
        if(prior is null && beginning.Revision!=0UL)
            throw new InvalidOperationException("Capital tracking must begin at the first close.");
        var ledger=prior??SuefSurvivingCapitalLedger.Create(denominator);
        if(ledger.ResidualDenominator!=denominator || ledger.SourceCycle!=beginning.Revision ||
            ledger.Entries.Count!=0)
            throw new InvalidOperationException("Premature loss or changed capital tracking policy.");
        var opening=SuefSurvivingCapitalLedger.Commissioned(beginning.Constructions,beginning.ProductiveInfrastructure);
        var closing=SuefSurvivingCapitalLedger.Commissioned(ending.Constructions,ending.ProductiveInfrastructure);
        return ledger.Advance(cycle,opening,closing,opening.Keys.Select(key=>
            new SuefSurvivingCapitalLedger.Loss(key,0UL,BigInteger.Zero)));
    }
}
