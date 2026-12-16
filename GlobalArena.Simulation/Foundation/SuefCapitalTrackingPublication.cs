using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Verified close adapter. Material loss is available only in an
/// explicitly activated experimental policy. No default inertia, cash debit
/// or second market authority.</summary>
internal static class SuefCapitalTrackingPublication
{
    internal static SuefSurvivingCapitalLedger? Advance(SuefTimedEconomicClose verified,SuefRealizedMaintenance.Reading? maintenance)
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
        if(ledger.ResidualDenominator!=denominator || ledger.SourceCycle!=beginning.Revision)
            throw new InvalidOperationException("Changed capital tracking policy.");
        if(verified.EffectiveProvider.CapitalLossPreviewPolicy is { ApplyExperimentalLoss:true } policy)
        {
            if(maintenance is null || maintenance.SourceCycle!=cycle)
                throw new InvalidOperationException("Experimental loss requires verified settled maintenance.");
            var evidence=SuefCapitalLossAudit.ReadEvidence(verified.Physical.InstalledDemand,cycle,
                SuefSustainabilityPressure.ReadMaterials(maintenance.Buckets.SelectMany(b=>b.Shares)),
                policy.Weights,policy.Inertia);
            var maintained=SuefVerifiedCapitalLossTransition.AdvanceEvidence(beginning,ending,ledger,evidence,policy.Inertia,cycle);
            return SuefMilitaryInfrastructureDamage.Apply(beginning,maintained,verified.EffectiveProvider.MilitaryUnits?.Combat,
                verified.Witness.MilitaryInfrastructure);
        }
        if(ledger.Entries.Count!=0)
            throw new InvalidOperationException("Cannot disable material loss on a damaged ledger.");
        var opening=SuefSurvivingCapitalLedger.Commissioned(beginning.Constructions,beginning.ProductiveInfrastructure);
        var closing=SuefSurvivingCapitalLedger.Commissioned(ending.Constructions,ending.ProductiveInfrastructure);
        return ledger.Advance(cycle,opening,closing,opening.Keys.Select(key=>
            new SuefSurvivingCapitalLedger.Loss(key,0UL,BigInteger.Zero)));
    }
}
