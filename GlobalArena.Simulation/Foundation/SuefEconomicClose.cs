using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>One detached economic close over frozen SUEF seller openings.
/// No client-provided deliveries, second allocation, or WorldState mutation.
/// Money is reconciled by the native temporal bridge; aquatic history is
/// derived from the same actual sales and independently audited witnesses.
/// Not a canonical journal event or authoritative treasury commit.</summary>
internal sealed record SuefEconomicCloseResult(
    FoundationRiverShadowArm Market,
    FoundationPhysicalEconomicAccountingProposal Accounting,
    SuefAquaticResourceScope.Shared.History NextAquaticHistory)
{
    internal IReadOnlyList<SuefMilitarySeaFreight.Charge> MilitarySeaFreight {get;init;}=Array.Empty<SuefMilitarySeaFreight.Charge>();
}

internal static class SuefEconomicClose
{
    // Exact civilian pilot: same allocation, taxes, financial bridge and
    // shared physical history. No treasury publication or military route.
    internal static SuefEconomicCloseResult EvaluateExact(
        SuefAquaticResourceScope.Shared.ExactOpening opening,
        FoundationPhysicalCommodityMarketInputs market,FoundationCommodityCargoConversionPolicy cargo,
        IReadOnlyDictionary<CivilizationId,uint> taxes,IEnumerable<CivilizationId> civilizations,
        ulong expectedProductionMicro,uint congestionRelaxation,uint learningRelaxation,
        FoundationProvinceAllocationDiagnostic? provinceDiagnostic=null,bool referenceGlobalTargets=false,bool referenceExactWitness=false,bool referenceFreshWorkspace=false,bool referenceAuditStorage=false)
    {
        ArgumentNullException.ThrowIfNull(opening);ArgumentNullException.ThrowIfNull(market);
        ArgumentNullException.ThrowIfNull(cargo);ArgumentNullException.ThrowIfNull(taxes);
        ArgumentNullException.ThrowIfNull(civilizations);
        var roster=civilizations.OrderBy(c=>c.Value).ToArray();
        if(roster.Length==0||roster.Any(c=>!c.IsValid)||roster.Distinct().Count()!=roster.Length||
            !roster.ToHashSet().SetEquals(taxes.Keys)||opening.Sellers.Keys.Any(c=>!taxes.ContainsKey(c))||
            market.SupplyLots.Any(l=>!taxes.ContainsKey(l.Owner))||market.DemandByCivilization.Any(d=>!taxes.ContainsKey(d.Owner))||
            expectedProductionMicro!=market.TotalActiveCapacityMicroPerTurn||congestionRelaxation==0U||
            learningRelaxation==0U||learningRelaxation>uint.MaxValue/2)
            throw new ArgumentException("Incomplete exact economic opening or invalid close parameters.");
        var arm=FoundationRiverShadowMarket.EvaluateSuefExact(market,cargo,taxes,opening.Sellers,provinceDiagnostic,referenceGlobalTargets,referenceExactWitness,referenceFreshWorkspace,referenceAuditStorage);
        var accounting=FoundationMixedTemporalFinancialBridge.Reconcile(market,arm,roster,expectedProductionMicro);
        var sales=arm.Sales.ToLookup(s=>s.Seller);
        var deliveries=opening.Sellers.Keys.ToDictionary(c=>c,c=>
            (IReadOnlyList<FoundationExactAutonomyDeliveryEvidence>)sales[c].Select(s=>
                new FoundationExactAutonomyDeliveryEvidence(s.Ordinal,s.Commodity,cargo.CargoMicro(s.Commodity,s.GoodsMicro),
                    cargo.CargoUnitCode,FoundationMixedLocation.Ground(s.Source.FineStrategicCellId),
                    FoundationMixedLocation.Ground(s.Destination.FineStrategicCellId),
                    s.ExactAutonomyRoute??throw new InvalidOperationException("Missing allocated exact witness."))).ToArray());
        var history=opening.Owner.NextExact(opening,cargo.CargoUnitCode,deliveries,congestionRelaxation,learningRelaxation,referenceAuditStorage);
        return new(arm,accounting,history);
    }

    internal static SuefEconomicCloseResult Evaluate(
        SuefAquaticResourceScope.Shared.Opening opening,
        FoundationPhysicalCommodityMarketInputs market,FoundationCommodityCargoConversionPolicy cargo,
        IReadOnlyDictionary<CivilizationId,uint> taxes,IEnumerable<CivilizationId> civilizations,
        ulong expectedProductionMicro,uint congestionRelaxation,uint learningRelaxation,
        Func<SuefAquaticResourceScope.Shared.Opening,FoundationPhysicalEconomicAccountingProposal,IReadOnlyList<SuefMilitarySeaFreight.Charge>>? militaryFreight=null,IReadOnlyList<SuefMilitaryGroundTraversal>? groundTraversals=null,
        IReadOnlyList<SuefMilitaryCoastalTraversal>? coastalTraversals=null,
        SuefAquaticResourceScope.Shared.Opening? militarySupplyOpening=null,
        IReadOnlyList<SuefMilitaryNauticalTraversal>? nauticalTraversals=null)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentNullException.ThrowIfNull(market);
        ArgumentNullException.ThrowIfNull(cargo);
        ArgumentNullException.ThrowIfNull(taxes);
        ArgumentNullException.ThrowIfNull(civilizations);
        var roster=civilizations.OrderBy(c=>c.Value).ToArray();
        if (roster.Length==0 || roster.Any(c=>!c.IsValid) || roster.Distinct().Count()!=roster.Length ||
            !roster.ToHashSet().SetEquals(taxes.Keys) ||
            opening.Sellers.Keys.Any(c=>!taxes.ContainsKey(c)) ||
            market.SupplyLots.Any(l=>!taxes.ContainsKey(l.Owner)) ||
            market.DemandByCivilization.Any(d=>!taxes.ContainsKey(d.Owner)) ||
            expectedProductionMicro!=market.TotalActiveCapacityMicroPerTurn ||
            congestionRelaxation==0U || learningRelaxation==0U || learningRelaxation>uint.MaxValue/2)
            throw new ArgumentException("Incomplete economic opening or invalid close parameters.");
        var arm=FoundationRiverShadowMarket.EvaluateSuefCoastalScales(market,cargo,taxes,opening.Sellers);
        var accounting=FoundationMixedTemporalFinancialBridge.Reconcile(market,arm,roster,expectedProductionMicro);
        var sales=arm.Sales.ToLookup(s=>s.Seller);
        var deliveries=opening.Sellers.Keys.ToDictionary(c=>c,c=>
            (IReadOnlyList<FoundationAutonomyDeliveryEvidence>)sales[c].Select(s=>
                new FoundationAutonomyDeliveryEvidence(s.Ordinal,s.Commodity,cargo.CargoMicro(s.Commodity,s.GoodsMicro),
                    cargo.CargoUnitCode,FoundationMixedLocation.Ground(s.Source.FineStrategicCellId),
                    FoundationMixedLocation.Ground(s.Destination.FineStrategicCellId),
                    s.AutonomyRoute ?? throw new InvalidOperationException("Missing allocated nonlinear witness."))).ToArray());
        var freight=militaryFreight?.Invoke(opening,accounting)??Array.Empty<SuefMilitarySeaFreight.Charge>();
        var history=opening.Owner.Next(opening,cargo.CargoUnitCode,deliveries,congestionRelaxation,learningRelaxation,freight,groundTraversals,coastalTraversals,militarySupplyOpening,nauticalTraversals);
        return new(arm,accounting,history){MilitarySeaFreight=freight};
    }
}
