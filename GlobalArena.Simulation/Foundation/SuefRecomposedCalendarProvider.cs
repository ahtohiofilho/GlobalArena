using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// The two immutable natural providers are prepared once for this
// calendar proposal family. No per-worker or per-turn world generation.
internal sealed class SuefRecomposedCalendarProvider
{
    private readonly SuefRecomposedGroundCoastProvider _ground;
    internal SuefPrimaryProduction Primary {get;}
    internal bool NaturalCollectionCandidate {get;}
    internal bool WildConstructionCollection {get;}
    internal bool WildTravelCollection {get;}
    internal bool ExplicitProductionAdmission {get;}
    internal bool ContinuousTerritorialExperiment {get;}
    internal bool RootMaintenanceExperiment {get;}
    internal FoundationHumanConditionResponse.Inertia? HumanConditionInertia {get;}
    internal BigInteger TerritorialReferenceArea {get;}
    internal FoundationTerritorialProductionPolicy? TerritorialIntensity {get;}
    internal bool PassiveExploration {get;}
    internal SuefLaborCultivationPolicy? LaborCultivation {get;}
    internal FoundationCapitalInvestmentLadder? AgriculturalLadder {get;}
    internal FoundationCapitalInvestmentLadder? GroundLadder {get;}
    internal ulong? GroundCapitalReferenceMoneyMicro {get;}
    internal IReadOnlyDictionary<CommodityId,FoundationCapitalInvestmentLadder> PaidPrimaryLadders {get;}
    internal SuefRecomposedLogisticsOpeningProvider Logistics {get;}
    internal RuntimeWorldBinding Binding=>_ground.Binding;
    private readonly ulong? _constructionRate;
    private readonly SuefPreparedFaultWorld _world;
    internal FoundationInventoryDemandPolicy? InventoryDemand {get;}
    internal SuefCapitalLossPreviewPolicy? LossPolicy {get;}
    internal bool SettleMaintenance {get;}
    internal SuefPurchasedGrowthPricePolicy? PurchasedGrowth {get;}
    internal uint MarketEventThresholdBasisPoints {get;}
    internal SuefPreparedFaultWorld World=>_world;
    internal SuefElectricalPolicy? ElectricalConstruction {get;}
    internal bool ElectricalOperation {get;}
    internal uint? ElectricalProductivityBonusMicro {get;}
    internal SuefElectricalFuelPolicy? ElectricalFuel {get;}
    internal SuefElectricalCooling? ElectricalCooling {get;}
    internal SuefElectricalMaintenancePolicy? ElectricalMaintenance {get;}
    internal ulong? IndustrialConstructionRate {get;}
    internal SuefIndustrialMaintenancePolicy? IndustrialMaintenance {get;}
    internal SuefIndustrialEffectsPolicy? IndustrialEffects {get;}
    internal SuefRecomposedCalendarProvider(SuefPreparedFaultConsumers consumers,bool enableMaintenance=false,bool enableGrowth=false,
        SuefElectricalPolicy? electricalConstruction=null,bool electricalOperation=false,ulong? industrialConstructionRate=null,
        SuefIndustrialMaintenancePolicy? industrialMaintenance=null,SuefIndustrialEffectsPolicy? industrialEffects=null,
        uint? electricalProductivityBonusMicro=null,SuefElectricalFuelPolicy? electricalFuel=null,uint? dryCoolingFactorMicro=null,SuefElectricalMaintenancePolicy? electricalMaintenance=null,
        bool naturalCollectionCandidate=false,SuefLaborCultivationPolicy? laborCultivation=null,
        FoundationCapitalInvestmentLadder? agriculturalLadder=null,
        IReadOnlyDictionary<CommodityId,FoundationCapitalInvestmentLadder>? paidPrimaryLadders=null,
        FoundationCapitalInvestmentLadder? groundLadder=null,bool passiveExploration=false,bool wildConstructionCollection=false,bool wildTravelCollection=false,bool explicitProductionAdmission=false,bool continuousTerritorialExperiment=false,
        FoundationHumanConditionResponse.Inertia? humanConditionInertia=null,bool rootMaintenanceExperiment=false)
    {
        if(passiveExploration&&(!naturalCollectionCandidate||laborCultivation is null))
            throw new ArgumentException("Passive exploration requires the civilian labor genesis candidate.");
        PassiveExploration=passiveExploration;
        if(wildConstructionCollection&&!naturalCollectionCandidate)
            throw new ArgumentException("Wild construction collection requires the natural collection candidate.");
        WildConstructionCollection=wildConstructionCollection;
        if(wildTravelCollection&&!naturalCollectionCandidate)
            throw new ArgumentException("Wild travel collection requires the natural collection candidate.");
        WildTravelCollection=wildTravelCollection;
        if(explicitProductionAdmission&&!naturalCollectionCandidate)
            throw new ArgumentException("Explicit production admission qualification requires natural collection.");
        // Purchased growth already requires passive exploration and labor
        // genesis below. The canonical newborn is Other/Unassigned; the
        // explicit calendar preserves that intent until an actual order.
        ExplicitProductionAdmission=explicitProductionAdmission;
        if(groundLadder is not null&&(!naturalCollectionCandidate||laborCultivation is null))
            throw new ArgumentException("Ground ladder requires explicit labor genesis candidate.");
        GroundLadder=groundLadder;
        GroundCapitalReferenceMoneyMicro=consumers.LogisticsPolicy.GroundCapitalReferenceMoneyMicro;
        if(paidPrimaryLadders is {Count:>0}&&(!naturalCollectionCandidate||laborCultivation is null))
            throw new ArgumentException("Paid primary ladders require explicit labor genesis candidate.");
        var paid=(paidPrimaryLadders??new Dictionary<CommodityId,FoundationCapitalInvestmentLadder>())
            .ToDictionary(p=>p.Key,p=>p.Value);
        if(paid.Any(p=>p.Value is null||p.Key.Value!=1U&&p.Key.Value!=2U&&
            !FoundationMineralCommodityCatalog.TryGetMineral(p.Key,out _)))
            throw new ArgumentException("Paid primary ladder must identify wood, stone or one typed mineral.");
        PaidPrimaryLadders=new System.Collections.ObjectModel.ReadOnlyDictionary<CommodityId,FoundationCapitalInvestmentLadder>(paid);
        if(agriculturalLadder is not null&&(laborCultivation is null||
            agriculturalLadder.Levels[0]!=laborCultivation.NominalCapitalMicro))
            throw new ArgumentException("Agricultural ladder must start at the explicit labor cultivation level.");
        AgriculturalLadder=agriculturalLadder;
        if(laborCultivation is not null&&(!naturalCollectionCandidate||laborCultivation.NominalCapitalMicro==0UL||laborCultivation.RequiredWorkMicro==0UL))
            throw new ArgumentException("Labor cultivation requires explicit collection candidate and positive structural/work quote.");
        LaborCultivation=laborCultivation;
        if(naturalCollectionCandidate&&(electricalConstruction is not null||electricalOperation||industrialConstructionRate.HasValue||
            enableGrowth&&(!passiveExploration||laborCultivation is null)))
            throw new ArgumentException("Collection candidate requires explicit civilian labor/passive qualification for purchased growth, without energy or industry.");
        NaturalCollectionCandidate=naturalCollectionCandidate;
        _world=consumers.World;
        ContinuousTerritorialExperiment=continuousTerritorialExperiment;
        if(humanConditionInertia is not null&&!continuousTerritorialExperiment)
            throw new ArgumentException("Human condition candidate requires explicit territorial civilian experiment.");
        HumanConditionInertia=humanConditionInertia;
        if(continuousTerritorialExperiment)
        {
            if(!explicitProductionAdmission||agriculturalLadder is null||paid.Keys.Any(c=>c.Value>2U)||
                paid.Values.Any(l=>!l.Levels.SequenceEqual(agriculturalLadder.Levels)))
                throw new ArgumentException("Continuous territorial experiment requires explicit surface production and a common structural ladder.");
            TerritorialIntensity=FoundationTerritorialProductionPolicy.SurfaceCandidate();
            TerritorialReferenceArea=_world.Topology.Cells.Aggregate(BigInteger.Zero,(sum,c)=>
                sum+SuefGeometricProductiveArea.HorizontalFanWeightForAudit(_world,c.Id)*SuefGeometricProductiveArea.Scale)/_world.Topology.Cells.Count;
        }
        if(electricalConstruction is { } electrical&&(!electrical.ManualOrders||!electrical.NaturalGeneration||electrical.Physical!=_world.Topology.Parameters))
            throw new ArgumentException("Recomposed electrical construction requires explicit natural manual references.");
        ElectricalConstruction=electricalConstruction;
        PurchasedGrowth=enableGrowth?consumers.Growth:null;
        MarketEventThresholdBasisPoints=consumers.MarketEventThresholdBasisPoints;
        if(enableMaintenance)
        {
            InventoryDemand=consumers.InventoryDemand??throw new ArgumentException("Maintenance needs configured inventory demand.");
            LossPolicy=consumers.LossPolicy??throw new ArgumentException("Maintenance needs configured capital loss policy.");
            LossPolicy.RequireBasket(InventoryDemand);
            SettleMaintenance=consumers.SettleMaintenance;
        }
        if(rootMaintenanceExperiment&&(!continuousTerritorialExperiment||!enableMaintenance||!SettleMaintenance||
            LossPolicy?.ApplyExperimentalLoss!=true||groundLadder is null||!paid.ContainsKey(new CommodityId(1U))||
            !paid.ContainsKey(new CommodityId(2U))))
            throw new ArgumentException("Root maintenance requires the qualified civilian surface ladders and realized maintenance/loss.");
        RootMaintenanceExperiment=rootMaintenanceExperiment;
        if(electricalOperation&&(ElectricalConstruction is null||!SettleMaintenance))
            throw new ArgumentException("Electrical operation requires manual natural construction and actual monetary settlement.");
        ElectricalOperation=electricalOperation;
        if(electricalProductivityBonusMicro.HasValue&&(!electricalOperation||electricalProductivityBonusMicro.Value==0U))
            throw new ArgumentException("Electrical productivity needs actual operation and explicit positive maximum bonus.");
        ElectricalProductivityBonusMicro=electricalProductivityBonusMicro;
        if(electricalFuel is not null&&!electricalOperation)
            throw new ArgumentException("Fuel requires actual electrical operation and cargo settlement.");
        ElectricalFuel=electricalFuel;
        if(dryCoolingFactorMicro.HasValue&&(!electricalOperation||dryCoolingFactorMicro.Value is 0U or >=1_000_000U))
            throw new ArgumentException("Cooling requires actual operation and explicit positive dry cooling factor below one.");
        ElectricalCooling=dryCoolingFactorMicro is { } dry?new SuefElectricalCooling(_world,dry):null;
        if(electricalMaintenance is not null&&!electricalOperation)
            throw new ArgumentException("Electrical maintenance requires actual operation and cargo settlement.");
        ElectricalMaintenance=electricalMaintenance;
        if(industrialConstructionRate is { } rate&&(rate==0UL||!electricalOperation))
            throw new ArgumentException("Industrial construction requires positive work rate and enabled electrical operation.");
        IndustrialConstructionRate=industrialConstructionRate;
        if((industrialMaintenance is null)!=(industrialEffects is null)||
            (industrialMaintenance is not null&&(industrialConstructionRate is null||!SettleMaintenance||
                industrialMaintenance.Coefficients.Any(c=>!SuefIndustrialFamilies.IsMilitary(c.Family))||
                !SuefIndustrialFamilies.Military.All(industrialMaintenance.Supports)||industrialEffects!.Benefits.Count!=0)))
            throw new ArgumentException("Require explicit military-only maintenance baskets and maintenance-only loss policy together.");
        IndustrialMaintenance=industrialMaintenance;IndustrialEffects=industrialEffects;
        using(SuefPreparationProfiler.Measure("calendar.ground"))
        _ground=consumers.CreateGroundCoast();
        _constructionRate=consumers.LogisticsPolicy.ConstructionMoneyMicroPerWholeWork;
        using(SuefPreparationProfiler.Measure("calendar.primary"))
        Primary=consumers.CreatePrimaryProduction();
        using(SuefPreparationProfiler.Measure("calendar.logistics"))
        Logistics=consumers.CreateLogisticsOpening(_ground);
        if(PaidPrimaryLadders.Keys.Any(c=>FoundationMineralCommodityCatalog.TryGetMineral(c,out _)&&Primary.Minerals is null))
            throw new ArgumentException("Mineral ladder requires bound mineral production.");
        if(Primary.Binding!=Binding||Logistics.Binding!=Binding)
            throw new InvalidOperationException("Recomposed production and travel bindings disagree.");
    }
    // A collecting founder does not establish a permanent specialization.
    internal FoundationTileSpecializationState OpeningSpecialization(WorldState opening)
        =>NaturalCollectionCandidate?new(Binding.SuefPhysicalParameters!.Value,Array.Empty<FoundationTileSpecialization>(),ContinuousTerritorialExperiment):
            FoundationTileSpecializationState.FromFounders(Binding.SuefPhysicalParameters!.Value,opening.Workers.Workers);

    internal ulong? ConstructionRate=>_constructionRate;
    internal ulong GroundEffort(PhysicalTacticalEdgeId edge)=>_ground.GroundEffort(edge);
    internal PhysicalTransportEdgeRuntimeRecord NaturalGroundStock(PhysicalTacticalEdgeId edge)=>_ground.NaturalStock(edge);
    internal SuefInstalledDemand.Reading? ReadInstalled(WorldState opening)
        =>RootMaintenanceExperiment?SuefInstalledDemand.AuditRootRecomposed(opening,this):
            InventoryDemand is { } inventory?SuefInstalledDemand.ProjectRecomposed(opening,_world,Primary,inventory,
                Logistics.HasNavigableRiverBank):null;

    // Ground crossing only. A coastal terminal or river bank is a
    // different asset; neither inherits a terrestrial price schedule.
    private bool IsGroundCrossing(PhysicalTacticalEdgeId edge)
        =>edge.IsValid&&edge.FineGoldbergParameters==_world.Topology.Parameters&&
            edge.FineStrategicEdgeId.Value<=(ulong)_world.Topology.Edges.Count&&
            _world.Topology.Edges[checked((int)edge.FineStrategicEdgeId.Value-1)].IncidentCellIds
                .All(c=>_world.SurfaceAt(c)==FoundationFineSurfaceKind.Land);

    internal FoundationCapitalUpgradeQuote? QuoteGroundUpgrade(WorldState opening,
        CivilizationId owner,PhysicalTacticalEdgeId edge)
    {
        var ladder=GroundLadder??throw new InvalidOperationException("No bound ground ladder.");
        if(opening.WorldBinding!=Binding||!owner.IsValid||!opening.Civilizations.Civilizations.Contains(owner)||
            !IsGroundCrossing(edge)||!Logistics.HasFinanceableEdge(edge))
            throw new ArgumentException("Require bound financeable ground crossing.");
        ulong activated=0UL,pending=0UL;
        // This read is only for explicit quotes/funding, not each edge
        // in the freight graph. Reuse canonical construction history.
        foreach(var project in opening.Constructions.Projects)
        {
            if(project.Edge!=edge||project.SuefRiverBank.HasValue)continue;
            if(project.Investor!=owner)return null;
            if(project.IsActivated)activated=checked(activated+project.FundedMoneyMicro);
            else pending=checked(pending+project.FundedMoneyMicro);
        }
        return ladder.QuoteNext(activated,pending);
    }

    internal void ReserveEdge(WorldState.SuefGenesisExploration fork,SuefEdgeFundingOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        if(fork.Current.WorldBinding!=Binding||_constructionRate is not { } rate||
            !fork.Current.Treasury.HasClosedEconomicCycle||
            !fork.Current.Civilizations.Civilizations.Contains(order.Investor)||order.MoneyMicro==0UL||
            fork.Current.Treasury.Get(order.Investor).CashScaled<GlobalArenaMoneyScale.FromMoneyMicro(order.MoneyMicro))
            throw new InvalidOperationException("Edge funding requires bound geography, work policy and earned cash.");
        if(RootMaintenanceExperiment&&(order.RiverBank.HasValue||!IsGroundCrossing(order.Edge)))
            throw new ArgumentException("Root maintenance experiment only qualifies terrestrial road assets.");
        if(order.RiverBank is { } bank)
        {
            if(!Logistics.HasNavigableRiverBank(order.Edge,bank))
                throw new InvalidOperationException("Funding requires actual navigable river bank.");
        }
        else if(!Logistics.HasFinanceableEdge(order.Edge))
            throw new InvalidOperationException("Funding requires a real financeable crossing.");
        if(GroundLadder is not null&&!order.RiverBank.HasValue&&IsGroundCrossing(order.Edge))
        {
            var next=QuoteGroundUpgrade(fork.Current,order.Investor,order.Edge);
            if(next is null||next.AdditionalMoneyMicro!=order.MoneyMicro)
                throw new InvalidOperationException("Ground funding must match the next exact structural increment.");
        }
        fork.ReserveVerifiedEdgeConstruction(order.Investor,order.Edge,order.MoneyMicro,
            FoundationConstructionWorkPolicy.RequiredWorkMicro(order.MoneyMicro,rate),order.RiverBank);
    }

    // Explicit candidate only. Structural tier is read from commissioned
    // nominal stock, including labor-created capital. Degradation remains
    // continuous and cannot lower the tier or discount the next increment.
    internal FoundationCapitalUpgradeQuote? QuoteAgriculturalUpgrade(WorldState opening,
        CivilizationId owner,FoundationProductiveTarget target)
    {
        var ladder=AgriculturalLadder??throw new InvalidOperationException("No bound agricultural ladder.");
        if(opening.WorldBinding!=Binding||!owner.IsValid||!opening.Civilizations.Civilizations.Contains(owner)||
            !target.IsValid||target.Activity!=FoundationProductiveActivity.Agriculture||!Primary.SupportsTarget(target))
            throw new ArgumentException("Require bound agricultural upgrade target.");
        if(!opening.ProductiveInfrastructure.IsInitialized)return null;
        var stock=opening.ProductiveInfrastructure.Read(target);
        if(stock.ReservedOwner!=owner||stock.ActivatedCapitalMoneyMicro==0UL)return null;
        return ladder.QuoteNext(stock.ActivatedCapitalMoneyMicro,stock.PendingCapitalMoneyMicro);
    }

    internal static CommodityId PaidPrimaryItem(FoundationProductiveTarget target)
        =>target.Activity switch
        {
            FoundationProductiveActivity.Forestry=>new CommodityId(1U),
            FoundationProductiveActivity.Mining when target.Mineral is { } mineral=>FoundationMineralCommodityCatalog.CommodityFor(mineral),
            FoundationProductiveActivity.Mining=>new CommodityId(2U),
            _=>default
        };

    // The same discrete quote as agriculture, but the first level of
    // these families is paid. No labor-only installation for nonfood.
    internal FoundationCapitalUpgradeQuote? QuotePaidPrimaryUpgrade(WorldState opening,
        CivilizationId owner,FoundationProductiveTarget target)
    {
        if(opening.WorldBinding!=Binding||!owner.IsValid||!opening.Civilizations.Civilizations.Contains(owner)||
            !target.IsValid||!PaidPrimaryLadders.TryGetValue(PaidPrimaryItem(target),out var ladder)||!Primary.SupportsTarget(target))
            throw new ArgumentException("Require bound configured paid primary target.");
        if(!opening.ProductiveInfrastructure.IsInitialized)return ladder.QuoteNext(0UL);
        var stock=opening.ProductiveInfrastructure.Read(target);
        if(stock.ReservedOwner.HasValue&&stock.ReservedOwner!=owner)return null;
        return ladder.QuoteNext(stock.ActivatedCapitalMoneyMicro,stock.PendingCapitalMoneyMicro);
    }

    internal void ReserveProductive(WorldState.SuefGenesisExploration fork,SuefProductiveFundingOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        if(ContinuousTerritorialExperiment&&(order.Target.Mineral.HasValue||
            order.Target.Activity!=FoundationProductiveActivity.Agriculture&&!PaidPrimaryLadders.ContainsKey(PaidPrimaryItem(order.Target))))
            throw new ArgumentException("Continuous experiment requires a configured surface asset.");
        if(AgriculturalLadder is not null&&order.Target.Activity==FoundationProductiveActivity.Agriculture)
        {
            var next=QuoteAgriculturalUpgrade(fork.Current,order.Investor,order.Target);
            if(next is null||next.AdditionalMoneyMicro!=order.MoneyMicro)
                throw new InvalidOperationException("Agricultural funding must match the next exact commissioned structural increment.");
        }
        if(PaidPrimaryLadders.ContainsKey(PaidPrimaryItem(order.Target)))
        {
            var next=QuotePaidPrimaryUpgrade(fork.Current,order.Investor,order.Target);
            if(next is null||next.AdditionalMoneyMicro!=order.MoneyMicro)
                throw new InvalidOperationException("Paid primary funding must match the next exact structural increment.");
        }
        SuefBoundNaturalLogistics.ReserveBoundProductive(fork,order,Binding,Primary,_constructionRate);
    }
}
