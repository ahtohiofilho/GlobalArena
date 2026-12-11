using System.Numerics;

namespace GlobalArena.Runtime;

public sealed partial class WorldState
{
    /// <summary>Trusted simulation boundary, only after independent
    /// SUEF calendar/market replay. Publish once from a verified revision
    /// zero ending state. No public arbitrary cash setter; legacy ledgers
    /// remain blocked. This first-close snapshot cannot advance further
    /// through the legacy revision API.</summary>
    internal WorldState PublishVerifiedSuefFirstClose(string cargoUnitCode,
        IReadOnlyDictionary<CivilizationId,BigInteger> creditsScaled,string evidenceDigest)
    {
        if (WorldBinding?.IsSuefWorld!=true || SuefExploration is null ||
            Revision!=0UL || Treasury.IsInitialized || Transport.IsInitialized ||
            SuefEconomicCloseDigest is not null || string.IsNullOrWhiteSpace(evidenceDigest))
            throw new InvalidOperationException("First SUEF close requires an unused bound ending state.");
        var opening=CivilizationTreasuryRuntimeState.CreateOpening(
            Civilizations.Civilizations.Select(c=>(c,0UL)));
        var closed=opening.CloseVerifiedSuefFirstCycle(cargoUnitCode,creditsScaled);
        return new WorldState(1UL,WorldBinding,Civilizations,Territory,Diplomacy,
            Economy,Population,Warfare,Workers,Transport,closed,CityResidences,
            EdgeTravels,Constructions,WorkerOrders,ProductiveInfrastructure,
            PurchasedDemography,HumanEfficiency,SuefExploration,evidenceDigest);
    }

    internal WorldState PublishVerifiedSuefNextClose(ulong ordinal,string cargoUnitCode,
        IReadOnlyDictionary<CivilizationId,BigInteger> creditsScaled,string evidenceDigest)
    {
        if (WorldBinding?.IsSuefWorld!=true || SuefExploration is null ||
            SuefEconomicCloseDigest is null || !Treasury.HasClosedEconomicCycle ||
            Revision!=Treasury.LastSettledEconomicCycleOrdinal || ordinal!=checked(Revision+1UL) ||
            Transport.IsInitialized || string.IsNullOrWhiteSpace(evidenceDigest))
            throw new InvalidOperationException("Next SUEF close requires the exact preceding closed state.");
        var closed=Treasury.CloseVerifiedSuefNextCycle(ordinal,cargoUnitCode,creditsScaled);
        return new WorldState(ordinal,WorldBinding,Civilizations,Territory,Diplomacy,
            Economy,Population,Warfare,Workers,Transport,closed,CityResidences,
            EdgeTravels,Constructions,WorkerOrders,ProductiveInfrastructure,
            PurchasedDemography,HumanEfficiency,SuefExploration,evidenceDigest);
    }
}
