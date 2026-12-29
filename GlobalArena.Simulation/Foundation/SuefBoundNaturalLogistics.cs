using GlobalArena.Runtime;
using GlobalArena.World;
using Session = GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Explicit laboratory natural freight references. No default
/// balance, legacy transport deployment or gameplay policy serialization.</summary>
internal sealed record SuefNaturalOpeningPolicy(
    FoundationNaturalLogisticsCostPreview Operating,
    FoundationMonetaryConstructionPolicy Construction,
    ulong GroundCargo,ulong CoastCargo,ulong SeaRate,
    FoundationLogisticsSensitivityReferences Sensitivity,
    long RiverReferenceFlow,ulong RiverReferenceCargo,ulong SeaLearningCargo)
{
    // Explicit opt-in; null keeps construction disabled. No game default.
    internal ulong? ConstructionMoneyMicroPerWholeWork { get; init; }
    // Explicit recomposed ground technical K; null retains historical
    // relief-dependent reference. Not a fee, work rate or port reference.
    internal ulong? GroundCapitalReferenceMoneyMicro { get; init; }
    internal bool FlowDependentCrossingEffort { get; init; }
    internal bool RiverLoadCongestion { get; init; }
}

internal sealed record SuefEdgeFundingOrder(CivilizationId Investor,PhysicalTacticalEdgeId Edge,ulong MoneyMicro)
{
    internal StrategicCellId? RiverBank { get; init; }
}

internal sealed record SuefProductiveFundingOrder(CivilizationId Investor,FoundationProductiveTarget Target,ulong MoneyMicro);

// Explicit directional, immutable laboratory service agreement. A grant
// is not an alliance, territorial title, or permission to use natural work.
// Rates are supplied per pair, never inferred from capital or imposed by default.
internal sealed record SuefPaidTerminalGrant(CivilizationId Owner,CivilizationId Seller,
    ulong TariffMicroPerWholeCargoUnit);

// Ground service tariffs are independently opt-in; no terminal grant implies a road tariff.
internal sealed record SuefPaidGroundGrant(CivilizationId Owner,CivilizationId Seller,
    ulong TariffMicroPerWholeCargoUnit);

internal enum SuefPaidServiceKind : byte { Terminal=1, Ground=2 }

// Owner-issued laboratory command: positive rate grants/changes; zero revokes.
// No authenticated diplomacy, consent, alliance, or territorial policy is implied.
internal sealed record SuefPaidServiceOrder(CivilizationId Owner,CivilizationId Seller,
    SuefPaidServiceKind Kind,ulong TariffMicroPerWholeCargoUnit);

/// <summary>Prepare natural land and coast stock from exact SUEF geography,
/// never caller-provided edge rows. Capture all sellers from one canonical
/// exploration session. Knowledge alone cannot authorize embarkation.
/// This opening is a read adapter at genesis, not a monetary runtime ledger.</summary>
internal sealed class SuefBoundNaturalLogistics
{
    private readonly SuefPreparedWorldGeography _geography;
    private readonly SuefNaturalOpeningPolicy _policy;
    internal SuefNaturalOpeningPolicy Policy=>_policy;
    internal ulong MilitaryDepartureRate(PhysicalTacticalEdgeId edge,ulong capital)
    {
        var row=_naturalRows[edge];
        return FoundationInfrastructureCapitalResponse.ProjectUnitCost(row.FreePhysicalCostMicroPerWholeCargoUnit,
            capital,row.NaturalConstructionCostMoneyMicro!.Value);
    }
    internal SuefPreparedWorldGeography Geography=>_geography;
    internal SuefPrimaryProduction? PrimaryProduction { get; }
    internal bool AutomaticIdleAllocation { get; }
    internal bool AutomaticLocalEvents { get; }
    internal uint? MarketEventThresholdBasisPoints { get; }
    internal SuefAutomaticMigrationPolicy? AutomaticMigration { get; }
    internal SuefPurchasedGrowthPricePolicy? PurchasedGrowth { get; }
    internal FoundationInventoryDemandPolicy? InventoryDemand { get; }
    internal ulong? CapitalTrackingInertiaDenominator { get; }
    internal SuefCapitalLossPreviewPolicy? CapitalLossPreviewPolicy { get; }
    internal bool SettleExperimentalMaintenance { get; }
    internal SuefElectricalPolicy? Electrical { get; }
    internal ulong? IndustrialWorkMoneyMicro { get; }
    internal SuefIndustrialMaintenancePolicy? IndustrialMaintenance { get; }
    internal SuefIndustrialEffectsPolicy? IndustrialEffects { get; }
    internal SuefMilitaryUnitPolicy? MilitaryUnits {get;}
    internal long? LocalNutritionAllocationBudget { get; }
    internal FoundationTerritorialProjection? TerritorialProduction { get; }
    internal IReadOnlyList<SuefPaidTerminalGrant> PaidTerminalGrants { get; }
    private readonly Dictionary<(CivilizationId Owner,CivilizationId Seller),ulong> _paidRates;
    internal IReadOnlyList<SuefPaidGroundGrant> PaidGroundGrants { get; }
    private readonly Dictionary<(CivilizationId Owner,CivilizationId Seller),ulong> _groundRates;
    private readonly SuefKnownAquaticAdmission _admission;
    private readonly PhysicalTransportInfrastructureRuntimeState _natural;
    private readonly SuefPreparedLandFreight _ground;
    private readonly Dictionary<PhysicalTacticalEdgeId,PhysicalTransportEdgeRuntimeRecord> _naturalRows;
    internal PhysicalTransportEdgeRuntimeRecord NaturalStock(PhysicalTacticalEdgeId edge)=>_naturalRows[edge];
    private readonly Dictionary<PhysicalTacticalEdgeId,ulong> _physicalGroundEffort=new();
    private readonly Dictionary<PhysicalTacticalEdgeId,ulong> _riverChannelEffort=new();
    // Only the extra transport work on a channel is load-sensitive.
    // Ordinary self-propelled ground effort is not multiplied by payload.
    internal ulong MilitaryLoadedGroundEffortMicro(PhysicalTacticalEdgeId edge,ulong load,ulong survivingCapital,
        ulong laggedSurchargeHalfMicro=0UL)
    {
        ulong natural=PhysicalGroundEffortMicro(edge);
        if(!_policy.RiverLoadCongestion)return natural;
        ulong channel=_riverChannelEffort.GetValueOrDefault(edge);
        var stock=NaturalStock(edge);
        ulong individual=channel==0UL?natural:SuefRiverCrossingLoad.Effort(natural,channel,load,stock.CargoMicroAtReferenceLoad,
            _policy.Sensitivity.GroundMicro,survivingCapital,stock.NaturalConstructionCostMoneyMicro!.Value);
        if(laggedSurchargeHalfMicro==0UL)return individual;
        return SuefRiverCrossingLoad.WithHistory(natural,channel,individual,laggedSurchargeHalfMicro,
            checked(2UL*MilitaryDepartureRate(edge,survivingCapital)));
    }
    internal ulong PhysicalGroundEffortMicro(PhysicalTacticalEdgeId edge)=>_physicalGroundEffort[edge];
    internal ulong MilitaryPhysicalEffortMicro(PhysicalTacticalEdgeId edge)=>PhysicalGroundEffortMicro(edge);
    private readonly Dictionary<StrategicCellId,List<SuefRiverBankStock>> _riverBanksByLand=new();

    internal SuefBoundNaturalLogistics(SuefPreparedWorldGeography geography,SuefNaturalOpeningPolicy policy,
        IEnumerable<SuefPaidTerminalGrant>? paidTerminalGrants=null,
        IEnumerable<SuefPaidGroundGrant>? paidGroundGrants=null,
        SuefPrimaryProduction? primaryProduction=null,bool automaticIdleAllocation=false,bool automaticLocalEvents=false,
        uint? marketEventThresholdBasisPoints=null,SuefAutomaticMigrationPolicy? automaticMigration=null,
        SuefPurchasedGrowthPricePolicy? purchasedGrowth=null,FoundationInventoryDemandPolicy? inventoryDemand=null,ulong? capitalTrackingInertiaDenominator=null,
        SuefCapitalLossPreviewPolicy? capitalLossPreviewPolicy=null,bool settleExperimentalMaintenance=false,
        long? localNutritionAllocationBudget=null,FoundationTerritorialProjection? territorialProduction=null,
        SuefElectricalPolicy? electrical=null,ulong? industrialWorkMoneyMicro=null,
        SuefIndustrialMaintenancePolicy? industrialMaintenance=null,SuefIndustrialEffectsPolicy? industrialEffects=null,SuefMilitaryUnitPolicy? militaryUnits=null)
    {
        ArgumentNullException.ThrowIfNull(geography);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(policy.Operating);
        ArgumentNullException.ThrowIfNull(policy.Construction);
        ArgumentNullException.ThrowIfNull(policy.Sensitivity);
        if (policy.GroundCargo is 0UL or ulong.MaxValue ||
            policy.CoastCargo is 0UL or ulong.MaxValue || policy.SeaRate==0UL ||
            policy.SeaLearningCargo is 0UL or ulong.MaxValue ||
            policy.RiverReferenceFlow<=0 || policy.RiverReferenceCargo is 0UL or ulong.MaxValue ||
            policy.ConstructionMoneyMicroPerWholeWork==0UL)
            throw new ArgumentException("Positive finite natural references required.",nameof(policy));
        var grants=paidTerminalGrants?.ToArray() ?? Array.Empty<SuefPaidTerminalGrant>();
        if(grants.Any(g=>g is null||!g.Owner.IsValid||!g.Seller.IsValid||g.Owner==g.Seller||
            g.TariffMicroPerWholeCargoUnit==0UL||g.TariffMicroPerWholeCargoUnit>ulong.MaxValue/2UL)||
            grants.Select(g=>(g.Owner,g.Seller)).Distinct().Count()!=grants.Length)
            throw new ArgumentException("Paid terminal grants require unique directional pairs and positive representable tariffs.");
        PaidTerminalGrants=Array.AsReadOnly(grants.OrderBy(g=>g.Owner.Value).ThenBy(g=>g.Seller.Value).ToArray());
        _paidRates=PaidTerminalGrants.ToDictionary(g=>(g.Owner,g.Seller),g=>g.TariffMicroPerWholeCargoUnit);
        var groundGrants=paidGroundGrants?.ToArray() ?? Array.Empty<SuefPaidGroundGrant>();
        if(groundGrants.Any(g=>g is null||!g.Owner.IsValid||!g.Seller.IsValid||g.Owner==g.Seller||
            g.TariffMicroPerWholeCargoUnit==0UL||g.TariffMicroPerWholeCargoUnit>ulong.MaxValue/2UL)||
            groundGrants.Select(g=>(g.Owner,g.Seller)).Distinct().Count()!=groundGrants.Length)
            throw new ArgumentException("Paid ground grants require unique directional pairs and positive representable tariffs.");
        PaidGroundGrants=Array.AsReadOnly(groundGrants.OrderBy(g=>g.Owner.Value).ThenBy(g=>g.Seller.Value).ToArray());
        _groundRates=PaidGroundGrants.ToDictionary(g=>(g.Owner,g.Seller),g=>g.TariffMicroPerWholeCargoUnit);
        if(primaryProduction is not null && primaryProduction.Binding!=RuntimeWorldBinding.FromSuef(geography))
            throw new ArgumentException("Foreign primary production geography.",nameof(primaryProduction));
        if(automaticIdleAllocation && primaryProduction is null)
            throw new ArgumentException("Automatic allocation requires bound primary production.");
        if(automaticLocalEvents && !automaticIdleAllocation)
            throw new ArgumentException("Automatic local events require automatic allocation.");
        PrimaryProduction=primaryProduction; AutomaticIdleAllocation=automaticIdleAllocation;
        AutomaticLocalEvents=automaticLocalEvents;
        if(marketEventThresholdBasisPoints.HasValue && (!automaticLocalEvents || marketEventThresholdBasisPoints.Value==0U))
            throw new ArgumentException("Market events require local events and a positive explicit threshold.");
        MarketEventThresholdBasisPoints=marketEventThresholdBasisPoints;
        if(automaticMigration is not null && (!automaticLocalEvents || !marketEventThresholdBasisPoints.HasValue ||
            primaryProduction?.Minerals is not null || !automaticMigration.Owner.IsValid ||
            automaticMigration.HorizonMicro==0UL || automaticMigration.MaxCandidateChecks<=0))
            throw new ArgumentException("Automatic migration needs explicit owner, bounded horizon/checks and non-mineral market event policy.");
        AutomaticMigration=automaticMigration;
        if(purchasedGrowth is not null && primaryProduction is null)
            throw new ArgumentException("Purchased growth requires bound primary production for newborn assignment.");
        PurchasedGrowth=purchasedGrowth;
        // Current installed baskets are nonfood. A food-consuming asset
        // would require separate attribution before worker H is evaluated.
        if(inventoryDemand is not null && (primaryProduction?.Minerals is null || automaticMigration is not null ||
            inventoryDemand.Coefficients.Any(r=>r.Commodity.Value is >=3U and <=8U)))
            throw new ArgumentException("Installed demand requires full mineral catalog, nonfood basket and no independent migration.");
        InventoryDemand=inventoryDemand;
        if(capitalTrackingInertiaDenominator==0UL || (capitalTrackingInertiaDenominator.HasValue && inventoryDemand is null))
            throw new ArgumentException("Capital tracking requires explicit positive residue denominator and installed demand.");
        CapitalTrackingInertiaDenominator=capitalTrackingInertiaDenominator;
        if(capitalLossPreviewPolicy is not null)
        {
            if(inventoryDemand is null || capitalTrackingInertiaDenominator!=capitalLossPreviewPolicy.Inertia.Denominator)
                throw new ArgumentException("Loss preview policy requires matching tracked installed demand and inertia denominator.");
            capitalLossPreviewPolicy.RequireBasket(inventoryDemand);
        }
        CapitalLossPreviewPolicy=capitalLossPreviewPolicy;
        if(settleExperimentalMaintenance && inventoryDemand is null)
            throw new ArgumentException("Experimental finance requires installed demand provenance.");
        SettleExperimentalMaintenance=settleExperimentalMaintenance;
        if(localNutritionAllocationBudget.HasValue &&
            (localNutritionAllocationBudget.Value<=0L || !automaticLocalEvents || !settleExperimentalMaintenance ||
                automaticMigration is not null))
            throw new ArgumentException("Local nutrition allocation requires explicit positive work budget, local events and realized maintenance.");
        LocalNutritionAllocationBudget=localNutritionAllocationBudget;
        if(territorialProduction is not null && (primaryProduction is null ||
            territorialProduction.PhysicalParameters!=geography.PhysicalIdentity.PhysicalParameters ||
            automaticIdleAllocation || automaticLocalEvents || automaticMigration is not null ||
            localNutritionAllocationBudget.HasValue))
            throw new ArgumentException("Territorial close currently requires matching primary geography and explicit manual laboratory policy without legacy planners.");
        if(territorialProduction?.IndustrialEffects is not null)
            throw new ArgumentException("Bind industrial effects through the native provider only.");
        TerritorialProduction=industrialEffects is null?territorialProduction:
            new FoundationTerritorialProjection(territorialProduction!.Policy,territorialProduction.CapacityMicro,territorialProduction.PhysicalParameters)
            {AllocateNewborns=territorialProduction.AllocateNewborns,AutomaticArrivalOwner=territorialProduction.AutomaticArrivalOwner,
                IndustrialEffects=industrialEffects};
        if(electrical is not null && (!settleExperimentalMaintenance || territorialProduction is null ||
            electrical.Physical!=geography.PhysicalIdentity.PhysicalParameters))
            throw new ArgumentException("Electrical scenario requires bound territorial economy and settled finance.");
        Electrical=electrical;
        if(industrialWorkMoneyMicro.HasValue && (industrialWorkMoneyMicro.Value==0UL || !settleExperimentalMaintenance || territorialProduction is null))
            throw new ArgumentException("Industrial construction requires positive work reference and settled territorial economy.");
        IndustrialWorkMoneyMicro=industrialWorkMoneyMicro;
        if(industrialMaintenance is not null && (!industrialWorkMoneyMicro.HasValue || inventoryDemand is null ||
            electrical?.ManualOrders!=true || primaryProduction?.Minerals is null))
            throw new ArgumentException("Industrial maintenance requires native construction, twenty-item installed demand and manual electrical dispatch.");
        IndustrialMaintenance=industrialMaintenance;
        if(industrialEffects is not null && (industrialMaintenance is null || territorialProduction is null))
            throw new ArgumentException("Industrial effects require verified maintenance.");
        IndustrialEffects=industrialEffects;
        if(militaryUnits is not null && (industrialEffects is null || industrialMaintenance is null ||
            !SuefIndustrialFamilies.Military.All(industrialMaintenance.Supports)))
            throw new ArgumentException("Military units require the native military industry policy.");
        if(militaryUnits?.Combat?.InfrastructureDamageMicro.HasValue==true &&
            (capitalLossPreviewPolicy?.ApplyExperimentalLoss!=true || !capitalTrackingInertiaDenominator.HasValue))
            throw new ArgumentException("Military infrastructure damage requires active canonical capital loss tracking.");
        MilitaryUnits=militaryUnits;
        _geography=geography; _policy=policy;
        var surface=geography.Surface;
        var world=surface.Source.World;
        var topology=world.PhysicalTopology;
        if(militaryUnits?.Environment?.PhysicalCover==true&&surface.Source.SharedRelief is null)
            throw new ArgumentException("Physical combat cover requires shared relief.");
        bool physicalMilitary=militaryUnits?.Environment?.PhysicalGroundEffort==true;
        if(physicalMilitary&&(!policy.Operating.SampledCrossingRelief||!surface.GameplayRiverCutoffRaw.HasValue))
            throw new ArgumentException("Physical military effort requires the shared continuous logistics and river policy.");
        bool preparePhysicalEffort=policy.Operating.SampledCrossingRelief&&surface.GameplayRiverCutoffRaw.HasValue;
        if(policy.RiverLoadCongestion&&(!policy.FlowDependentCrossingEffort||
            (militaryUnits is not null&&(!physicalMilitary||!militaryUnits.SimultaneousGroundMovement))))
            throw new ArgumentException("River load congestion requires shared physical effort and verified simultaneous military movement.");
        if(policy.FlowDependentCrossingEffort&&!preparePhysicalEffort)
            throw new ArgumentException("Flow-dependent crossing effort requires shared continuous ground geography.");
        var shared=policy.Operating.SampledCrossingRelief?
            surface.Source.SharedRelief??throw new ArgumentException("Sampled crossing requires shared physical relief."):null;
        var constructionRelief=policy.Construction.SampledLandRelief?
            surface.Source.SharedRelief??throw new ArgumentException("Sampled construction requires shared physical relief."):null;
        _admission=new(surface,policy.SeaRate);
        if (_admission.LandTopology.Identity!=geography.PhysicalIdentity)
            throw new InvalidOperationException("Prepared logistics geography mismatch.");
        var flows=(surface.GameplayRiverCutoffRaw.HasValue?surface.GameplayRivers:surface.Edges)
            .ToDictionary(e=>e.Residual.Edge,e=>e.Residual.FlowRaw);
        var rivers=surface.GameplayRivers
            .Select(e=>e.Residual.Edge).ToHashSet();
        var rows=new List<PhysicalTransportEdgeRuntimeRecord>();
        foreach(var edge in topology.Edges)
        {
            var a=edge.IncidentCellIds[0]; var b=edge.IncidentCellIds[1];
            var sa=surface.SurfaceAt(a); var sb=surface.SurfaceAt(b);
            var ta=world.Tiles[checked((int)a.Value-1)];
            var tb=world.Tiles[checked((int)b.Value-1)];
            long delta=Math.Abs(ta.ElevationRaw-tb.ElevationRaw);
            var boundary=shared?.Boundaries[checked((int)edge.Id.Value-1)];
            ulong rate,cargo,construction;
            if (sa==FoundationFineSurfaceKind.Land && sb==FoundationFineSurfaceKind.Land)
            {
                // Drainage is a sparse directed network, not all physical edges.
                // Ordinary crossings outside it have zero transverse runoff.
                long flow=flows.GetValueOrDefault(edge.Id);
                ulong nonChannelRate=policy.Operating.Ground(ta.TemperatureRaw,surface.EffectiveMoistureAt(a),
                    tb.TemperatureRaw,surface.EffectiveMoistureAt(b),boundary?.MinimumSampledVariationRaw??delta,0L);
                ulong transverse=policy.Operating.Transverse(flow);
                rate=checked(nonChannelRate+transverse);
                if(policy.RiverLoadCongestion&&rivers.Contains(edge.Id))
                    _riverChannelEffort.Add(new PhysicalTacticalEdgeId(topology.Parameters,edge.Id),
                        SuefMilitaryEnvironmentPolicy.ChannelEffortMicro(transverse,policy.Operating.LandBaseMicro));
                if(preparePhysicalEffort)_physicalGroundEffort.Add(new PhysicalTacticalEdgeId(topology.Parameters,edge.Id),
                    SuefMilitaryEnvironmentPolicy.NaturalPhysicalEffortMicro(nonChannelRate,policy.Operating.LandBaseMicro,
                        FoundationLandClimateResponse.SnowCoverageMicro(ta.TemperatureRaw),
                        FoundationLandClimateResponse.SnowCoverageMicro(tb.TemperatureRaw),
                        policy.FlowDependentCrossingEffort?SuefMilitaryEnvironmentPolicy.ChannelEffortMicro(transverse,policy.Operating.LandBaseMicro):
                            rivers.Contains(edge.Id)?1_000_000UL:0UL));
                cargo=policy.GroundCargo;
                long constructionVariation=constructionRelief?.Boundaries[checked((int)edge.Id.Value-1)]
                    .MinimumSampledVariationRaw??delta;
                construction=policy.Construction.LandCapitalReferenceMoneyMicro(constructionVariation,flow);
                // Independent natural access on EACH bank, never a copy of
                // the transverse crossing rate, capacity, or capital.
                // LAB06D: same supplied coastal port reference and half-edge
                // approach hypothesis. No visual cutoff, flow-based bank
                // surcharge or new balance coefficient.
                if(rivers.Contains(edge.Id))
                {
                    void Bank(StrategicCellId bank,long temperature,long moisture)
                    {
                        var access=new FoundationAquaticBankAccess(bank,FoundationAquaticLocation.River(edge.Id));
                        if (_admission.RiverBankResource(access) is null)
                            throw new InvalidOperationException("Invalid prepared natural river bank.");
                        var quote=new FoundationAquaticPortQuote(access,
                            policy.Operating.Access(temperature,moisture,boundary?.MinimumSampledApproachRaw(bank)??delta/2),
                            policy.Construction.CoastBaseCostMoneyMicro,policy.CoastCargo);
                        if (!_riverBanksByLand.TryGetValue(bank,out var local))
                            _riverBanksByLand.Add(bank,local=new());
                        local.Add(new(new(quote,PhysicalTransportOwnershipKind.NoInfrastructure)));
                    }
                    Bank(a,ta.TemperatureRaw,surface.EffectiveMoistureAt(a));
                    Bank(b,tb.TemperatureRaw,surface.EffectiveMoistureAt(b));
                }
            }
            else if ((sa==FoundationFineSurfaceKind.Land && sb==FoundationFineSurfaceKind.OpenWater) ||
                     (sb==FoundationFineSurfaceKind.Land && sa==FoundationFineSurfaceKind.OpenWater))
            {
                var land=sa==FoundationFineSurfaceKind.Land?ta:tb;
                // Existing half-edge approach hypothesis, not a new shore
                // geometry model. No transverse river penalty on transfer.
                // Coastal access uses the same land-to-boundary sampling as river banks.
                rate=policy.Operating.Access(land.TemperatureRaw,surface.EffectiveMoistureAt(sa==FoundationFineSurfaceKind.Land?a:b),
                    boundary?.MinimumSampledApproachRaw(sa==FoundationFineSurfaceKind.Land?a:b)??delta/2);
                cargo=policy.CoastCargo;
                construction=policy.Construction.CoastBaseCostMoneyMicro;
            }
            else continue; // sea graph belongs to the aquatic provider; frozen water blocked
            rows.Add(new(new PhysicalTacticalEdgeId(topology.Parameters,edge.Id),
                PhysicalTransportOwnershipKind.NoInfrastructure,null,rate,cargo,0UL,construction));
        }
        // This is a terrestrial/coastal quote inventory, NOT the complete
        // legacy all-crossings ledger. An empty natural domain is unsupported.
        _natural=PhysicalTransportInfrastructureRuntimeState.CreateInitial(rows);
        _naturalRows=_natural.Edges.ToDictionary(r=>r.Edge);
        _ground=new(_admission.LandTopology,_natural);
    }

    // Copy only the immutable agreement maps. The expensive prepared
    // geography, natural stock and bank indexes are shared read-only.
    private SuefBoundNaturalLogistics(SuefBoundNaturalLogistics source,
        Dictionary<(CivilizationId Owner,CivilizationId Seller),ulong> terminals,
        Dictionary<(CivilizationId Owner,CivilizationId Seller),ulong> ground)
    {
        _geography=source._geography; _policy=source._policy; _admission=source._admission;
        PrimaryProduction=source.PrimaryProduction; AutomaticIdleAllocation=source.AutomaticIdleAllocation;
        AutomaticLocalEvents=source.AutomaticLocalEvents;
        MarketEventThresholdBasisPoints=source.MarketEventThresholdBasisPoints;
        AutomaticMigration=source.AutomaticMigration;
        PurchasedGrowth=source.PurchasedGrowth;
        InventoryDemand=source.InventoryDemand;
        CapitalTrackingInertiaDenominator=source.CapitalTrackingInertiaDenominator;
        CapitalLossPreviewPolicy=source.CapitalLossPreviewPolicy;
        SettleExperimentalMaintenance=source.SettleExperimentalMaintenance;
        LocalNutritionAllocationBudget=source.LocalNutritionAllocationBudget;
        TerritorialProduction=source.TerritorialProduction;
        Electrical=source.Electrical;
        IndustrialWorkMoneyMicro=source.IndustrialWorkMoneyMicro;
        IndustrialMaintenance=source.IndustrialMaintenance;
        IndustrialEffects=source.IndustrialEffects;
        MilitaryUnits=source.MilitaryUnits;
        _natural=source._natural; _ground=source._ground; _naturalRows=source._naturalRows;
        _riverBanksByLand=source._riverBanksByLand;
        _physicalGroundEffort=source._physicalGroundEffort;
        _riverChannelEffort=source._riverChannelEffort;
        _paidRates=terminals; _groundRates=ground;
        PaidTerminalGrants=Array.AsReadOnly(terminals.OrderBy(p=>p.Key.Owner.Value).ThenBy(p=>p.Key.Seller.Value)
            .Select(p=>new SuefPaidTerminalGrant(p.Key.Owner,p.Key.Seller,p.Value)).ToArray());
        PaidGroundGrants=Array.AsReadOnly(ground.OrderBy(p=>p.Key.Owner.Value).ThenBy(p=>p.Key.Seller.Value)
            .Select(p=>new SuefPaidGroundGrant(p.Key.Owner,p.Key.Seller,p.Value)).ToArray());
    }

    internal SuefBoundNaturalLogistics ApplyServiceOrders(IEnumerable<CivilizationId> civilizations,
        IReadOnlyList<SuefPaidServiceOrder> orders)
    {
        if(orders.Count==0) return this;
        var roster=civilizations.ToHashSet();
        if(orders.Any(o=>o is null||!o.Owner.IsValid||!o.Seller.IsValid||o.Owner==o.Seller||
            !roster.Contains(o.Owner)||!roster.Contains(o.Seller)||
            o.Kind is not (SuefPaidServiceKind.Terminal or SuefPaidServiceKind.Ground)||
            o.TariffMicroPerWholeCargoUnit>ulong.MaxValue/2UL)||
            orders.Select(o=>(o.Kind,o.Owner,o.Seller)).Distinct().Count()!=orders.Count)
            throw new ArgumentException("Unique valid directional service orders required.",nameof(orders));
        var terminals=new Dictionary<(CivilizationId Owner,CivilizationId Seller),ulong>(_paidRates);
        var ground=new Dictionary<(CivilizationId Owner,CivilizationId Seller),ulong>(_groundRates);
        foreach(var order in orders)
        {
            var map=order.Kind==SuefPaidServiceKind.Terminal?terminals:ground;
            var key=(order.Owner,order.Seller);
            if(map.GetValueOrDefault(key)==order.TariffMicroPerWholeCargoUnit)
                throw new InvalidOperationException("Service order does not change the current agreement.");
            if(order.TariffMicroPerWholeCargoUnit==0UL) map.Remove(key);
            else map[key]=order.TariffMicroPerWholeCargoUnit;
        }
        return new(this,terminals,ground);
    }

    internal void ReserveProductive(Session fork,SuefProductiveFundingOrder order)
        =>ReserveBoundProductive(fork,order,RuntimeWorldBinding.FromSuef(_geography),
            PrimaryProduction,_policy.ConstructionMoneyMicroPerWholeWork);

    internal static void ReserveBoundProductive(Session fork,SuefProductiveFundingOrder order,
        RuntimeWorldBinding binding,SuefPrimaryProduction? primary,ulong? workRate)
    {
        ArgumentNullException.ThrowIfNull(order);
        if(fork.Current.WorldBinding!=binding || primary is null || primary.Binding!=binding ||
            workRate is not { } rate || !order.Target.IsValid ||
            !fork.Current.Civilizations.Civilizations.Contains(order.Investor) ||
            !fork.Knowledge(order.Investor).KnownTiles.Contains(order.Target.Node) || !primary.SupportsTarget(order.Target))
            throw new InvalidOperationException("Productive funding requires known viable target and explicit construction policy.");
        var required=FoundationConstructionWorkPolicy.RequiredWorkMicro(order.MoneyMicro,rate);
        fork.ReserveVerifiedProductiveConstruction(order.Investor,order.Target,order.MoneyMicro,required,primary.CapitalReferences());
    }

    internal bool HasNavigableRiverBank(PhysicalTacticalEdgeId edge,StrategicCellId bank)
    {
        var access=new FoundationAquaticBankAccess(bank,FoundationAquaticLocation.River(edge.FineStrategicEdgeId));
        return _naturalRows.ContainsKey(edge) && _admission.RiverBankResource(access) is not null &&
            _riverBanksByLand.TryGetValue(bank,out var stocks) &&
            stocks.Any(s=>s.Stock.NaturalQuote.Access==access) &&
            _admission.WaterFreight.QuoteReach(edge.FineStrategicEdgeId).HasValue;
    }

    internal void Reserve(Session fork,SuefEdgeFundingOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (fork.Current.WorldBinding!=RuntimeWorldBinding.FromSuef(_geography) ||
            _policy.ConstructionMoneyMicroPerWholeWork is not { } rate ||
            !_naturalRows.ContainsKey(order.Edge))
            throw new InvalidOperationException("Edge funding requires bound geography and explicit work policy.");
        // Reject unfunded amounts before computing potentially overflowing
        // work quotes or allocating hypothetical inventory.
        if (!fork.Current.Treasury.HasClosedEconomicCycle ||
            !fork.Current.Civilizations.Civilizations.Contains(order.Investor) ||
            order.MoneyMicro==0UL ||
            fork.Current.Treasury.Get(order.Investor).CashScaled<GlobalArenaMoneyScale.FromMoneyMicro(order.MoneyMicro))
            throw new InvalidOperationException("SUEF construction funding requires available opening cash.");
        // Reuse native financeability and title admission; discard the
        // hypothetical capital result. Actual funded money is only a reservation.
        if (order.RiverBank is { } bank)
        {
            if (!HasNavigableRiverBank(order.Edge,bank))
                throw new InvalidOperationException("Funding requires a real thermally available river bank.");
        }
        else _ = _natural.RecordMoneyInvestment(order.Investor,order.Edge,order.MoneyMicro);
        var required=FoundationConstructionWorkPolicy.RequiredWorkMicro(order.MoneyMicro,rate);
        fork.ReserveVerifiedEdgeConstruction(order.Investor,order.Edge,order.MoneyMicro,required,order.RiverBank);
    }

    internal sealed class Opening
    {
        internal WorldStateHash StateHash { get; }
        internal IReadOnlyDictionary<CivilizationId,SuefFrozenLandFreight> Land { get; }
        internal IReadOnlyDictionary<CivilizationId,SuefAquaticResourceScope> Aquatic { get; }
        internal SuefAquaticResourceScope.Shared Shared { get; }
        internal Opening(WorldStateHash hash,Dictionary<CivilizationId,SuefFrozenLandFreight> land,
            Dictionary<CivilizationId,SuefAquaticResourceScope> aquatic,uint sensitivity,
            IReadOnlyList<FoundationLogisticsResourceProfile>? militaryGroundProfiles=null,
            IReadOnlyList<FoundationLogisticsResourceProfile>? militaryCoastalProfiles=null)
        {
            StateHash=hash;
            Land=new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,SuefFrozenLandFreight>(land);
            Aquatic=new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,SuefAquaticResourceScope>(aquatic);
            Shared=new(aquatic,land,sensitivity,militaryGroundProfiles,militaryCoastalProfiles);
        }
    }

    internal bool KnownMilitaryAirRiverRange(SuefRevealedTerritorySnapshot territory,
        PhysicalTacticalTileId air,PhysicalTacticalEdgeId river)
        =>_admission.KnownMilitaryAirRiverRange(territory,air,river);

    internal bool KnownMilitaryWaterJoin(SuefRevealedTerritorySnapshot territory,
        SuefMilitaryPosition from,SuefMilitaryPosition to,bool allowSame=false)
    {
        if(!from.IsValid||!to.IsValid||from.Parameters!=_geography.Surface.Source.World.PhysicalTopology.Parameters||
            to.Parameters!=from.Parameters)return false;
        FoundationAquaticLocation Water(SuefMilitaryPosition p)=>p.River is { } river
            ?FoundationAquaticLocation.River(river.FineStrategicEdgeId)
            :FoundationAquaticLocation.Sea(p.Tile!.Value.FineStrategicCellId);
        return _admission.KnownMilitaryWaterJoin(territory,Water(from),Water(to),allowSame);
    }

    // Bound river/sea leg quotation for the next canonical naval position
    // integration. Uses the catalogue payload and existing sea clock; no
    // second graph or user-selected resistance parameter.
    internal SuefNauticalLeg? QuoteMilitaryNauticalLeg(SuefRevealedTerritorySnapshot territory,
        MilitaryUnitRuntimeState unit,FoundationAquaticLocation from,FoundationAquaticLocation to,
        IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>? priorSurcharges=null)
    {
        var military=MilitaryUnits??throw new InvalidOperationException("Military policy disabled.");
        if(!_policy.RiverLoadCongestion||!unit.IsActiveSuefUnit||!unit.IsAtSea||
            !military.SurfaceNavalEnabled||(!unit.IsPermanentNaval&&!unit.IsEmbarked))
            throw new InvalidOperationException("Require an active maritime unit under the physical movement policy.");
        ulong stillWater=unit.IsEmbarked?military.CoastalTransport!.DurationMicro(unit.Embarkation!.LaunchCapitalMicro):
            new SuefPhysicalCalendarPolicy(military.ProfileFor(unit)!.Mobility).DurationMicro(1);
        return _admission.QuoteKnownNauticalLeg(territory,from,to,military.TransportLoadFor(unit),
            _policy.RiverReferenceFlow,_policy.RiverReferenceCargo,_policy.Sensitivity.RiverMicro,stillWater,priorSurcharges);
    }

    // One verified water-to-water step. A tile endpoint must actually
    // be navigable ocean; a land endpoint belongs to the bank preview.
    internal (SuefNauticalLeg Leg,MilitaryUnitRuntimeState Arrival) PreviewMilitaryNauticalStep(
        Session session,SuefMilitaryMoveOrder order,
        IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>? priorSurcharges=null)
    {
        var unit=session.Current.Warfare.Units.SingleOrDefault(u=>u.Id==order.Unit);
        if(session.Current.WorldBinding!=RuntimeWorldBinding.FromSuef(_geography)||
            unit is null||unit.Owner!=order.Owner||unit.Position!=order.OriginPosition||
            !order.IsQualified||!order.TargetPosition.IsValid||
            order.OriginPosition.Parameters!=order.TargetPosition.Parameters||unit.IsAir||!unit.IsAtSea)
            throw new InvalidOperationException("Require verified maritime continuity.");
        FoundationAquaticLocation Water(SuefMilitaryPosition p)=>p.River is { } r?
            FoundationAquaticLocation.River(r.FineStrategicEdgeId):FoundationAquaticLocation.Sea(p.Tile!.Value.FineStrategicCellId);
        var leg=QuoteMilitaryNauticalLeg(session.Knowledge(unit.Owner),unit,Water(order.OriginPosition),
            Water(order.TargetPosition),priorSurcharges)??throw new InvalidOperationException("Require known navigable water join.");
        return (leg,unit.WithVerifiedPhysicalPosition(order.TargetPosition,unit.StrategicCellId,unit.Embarkation));
    }

    // Same natural bank quotation and activated stock as commercial
    // services, but transfer is not contingent on prior commercial work.
    internal FoundationLogisticsResourceProfile MilitaryRiverBankProfile(FoundationAquaticBankAccess access,ulong capital)
    {
        var resource=_admission.RiverBankResource(access)??throw new InvalidOperationException("Require a canonical river bank.");
        if(!_riverBanksByLand.TryGetValue(access.Land,out var stocks))
            throw new InvalidOperationException("Missing natural river bank stock.");
        var natural=stocks.Single(s=>s.Stock.NaturalQuote.Access==access).Stock.NaturalQuote;
        var link=_admission.WaterFreight.QuotePortAccess(natural with {HypotheticalActivatedCapitalMicro=capital})
            ??throw new InvalidOperationException("Unavailable river bank service.");
        return new(resource,link.AtoBHalfMicro,link.BtoAHalfMicro,natural.ReferenceCargoMicro,
            _policy.Sensitivity.PortMicro,capital,natural.ReferenceConstructionMoneyMicro);
    }

    // Opening-bound preview, not publication. Recheck rights at the
    // actual bank rather than the opposite shore or transverse crossing.
    internal SuefMilitaryRiverBankTransfer PreviewMilitaryRiverBank(Session session,SuefMilitaryMoveOrder order,
        IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>? priorSurcharges=null)
    {
        var opening=session.Current;
        var military=MilitaryUnits??throw new InvalidOperationException("Military policy disabled.");
        if(opening.WorldBinding!=RuntimeWorldBinding.FromSuef(_geography)||!_policy.RiverLoadCongestion||
            !military.PersistentEmbarkation||!military.TemporalFixedDomains||!military.UnifiedTemporalMovement||
            !military.SurfaceNavalEnabled||military.CoastalTransport is not { } transport)
            throw new InvalidOperationException("Require verified continuous maritime transport policy.");
        var unit=opening.Warfare.Units.SingleOrDefault(u=>u.Id==order.Unit);
        if(unit is null||unit.Owner!=order.Owner||unit.Position!=order.OriginPosition)
            throw new InvalidOperationException("Require actual opening passenger.");
        var land=order.OriginPosition.Tile??order.TargetPosition.Tile;
        var river=order.OriginPosition.River??order.TargetPosition.River;
        if(land is null||river is null||land.Value.FineGoldbergParameters!=river.Value.FineGoldbergParameters||
            river.Value.FineGoldbergParameters!=_geography.Surface.Source.World.PhysicalTopology.Parameters)
            throw new InvalidOperationException("Require one land and one river endpoint.");
        var access=new FoundationAquaticBankAccess(land.Value.FineStrategicCellId,
            FoundationAquaticLocation.River(river.Value.FineStrategicEdgeId));
        if(!_admission.KnownMilitaryRiverBank(session.Knowledge(unit.Owner),access))
            throw new InvalidOperationException("Require known navigable river bank.");
        var projects=opening.Constructions.Projects.Where(p=>p.IsActivated&&p.Edge==river.Value&&
            p.SuefRiverBank==access.Land).ToArray();
        CivilizationId? owner=projects.Length==0?null:projects[0].Investor;
        ulong capital=owner is { } assetOwner?SuefCapitalRead.Surviving(opening,
            new(assetOwner,null,river.Value,access.Land),
            projects.Aggregate(0UL,(sum,p)=>checked(sum+p.FundedMoneyMicro))):0UL;
        if(capital==0UL)owner=null;
        if(military.HostileBorderAccess&&!new SuefOperationalAccess(_geography,opening).Terminal(unit.Owner,owner,access.Land))
            throw new InvalidOperationException("Hostile bank access.");
        var profile=MilitaryRiverBankProfile(access,capital);
        var retained=military.RetainTemporaryTransport&&!unit.IsAtSea&&unit.WaitingTransport is { } waiting&&
            waiting.Position==order.TargetPosition?waiting.Launch:null;
        var province=unit.IsAtSea?session.RegionAfterKnownStep(unit.StrategicCellId,access.Land):
            retained is not null?session.RegionAfterKnownStep(unit.StrategicCellId,retained.Port.FineStrategicCellId):unit.StrategicCellId;
        return transport.PreviewRiverBank(unit,order,access,profile,owner,province,military.TransportLoadFor(unit),
            priorSurcharges?.GetValueOrDefault(profile.Resource).Forward??0UL,military.RetainTemporaryTransport);
    }

    // The same physical access profile is used at departure and at the
    // closing shared observation, with each phase's actual surviving stock.
    internal FoundationLogisticsResourceProfile MilitaryCoastalProfile(FoundationAquaticBankAccess access,
        IReadOnlyDictionary<PhysicalTacticalEdgeId,ulong> capitalByEdge)
    {
        var edge=_admission.CoastalInventoryEdge(access)??throw new InvalidOperationException("Military access requires a real coast.");
        var row=_naturalRows[edge];
        ulong capital=capitalByEdge.GetValueOrDefault(edge);
        ulong construction=row.NaturalConstructionCostMoneyMicro!.Value;
        ulong free=checked(2UL*FoundationInfrastructureCapitalResponse.ProjectUnitCost(
            row.FreePhysicalCostMicroPerWholeCargoUnit,capital,construction));
        return new(new(FoundationLogisticsResourceKind.MaritimeAccess,access.Land.Value,access.Water.Ordinal),
            free,free,row.CargoMicroAtReferenceLoad,_policy.Sensitivity.PortMicro,capital,construction);
    }

    internal Opening Capture(Session session,WorldState? beginning=null,SuefFirstEconomicPublication? previous=null,
        IReadOnlyList<SuefMilitaryGroundTraversal>? groundTraversals=null,
        IReadOnlyList<SuefMilitaryCoastalTraversal>? coastalTraversals=null,
        IReadOnlyList<SuefMilitaryNauticalTraversal>? nauticalTraversals=null)
    => CaptureCore(session,beginning,previous,null,groundTraversals:groundTraversals,coastalTraversals:coastalTraversals,nauticalTraversals:nauticalTraversals);

    internal Opening AuditCapture(Session session,WorldState beginning,SuefFirstEconomicPublication? previous,
        SuefSurvivingCapitalLedger detached)
    {
        ArgumentNullException.ThrowIfNull(detached);
        return CaptureCore(session,beginning,previous,detached);
    }

    internal Opening CaptureConditionalGround(Session session,WorldState beginning,SuefFirstEconomicPublication previous,
        SuefEdgeFundingOrder addition)=>CaptureCore(session,beginning,previous,null,addition);

    private Opening CaptureCore(Session session,WorldState? beginning,SuefFirstEconomicPublication? previous,
        SuefSurvivingCapitalLedger? detached,SuefEdgeFundingOrder? groundAddition=null,
        IReadOnlyList<SuefMilitaryGroundTraversal>? groundTraversals=null,
        IReadOnlyList<SuefMilitaryCoastalTraversal>? coastalTraversals=null,
        IReadOnlyList<SuefMilitaryNauticalTraversal>? nauticalTraversals=null)
    {
        ArgumentNullException.ThrowIfNull(session);
        var state=session.Current;
        beginning ??=state;
        if (beginning.WorldBinding!=state.WorldBinding || beginning.Revision!=state.Revision ||
            (previous is null ? beginning.Revision!=0UL :
                previous.State.Revision!=beginning.Revision ||
                previous.Hash!=new CanonicalWorldStateHasher().Compute(beginning)))
            throw new InvalidOperationException("Natural terminal work requires exact preceding publication.");
        if (state.WorldBinding!=RuntimeWorldBinding.FromSuef(_geography) ||
            state.SuefExploration is null || state.Revision!=state.Treasury.LastSettledEconomicCycleOrdinal ||
            state.Transport.IsInitialized)
            throw new ArgumentException("Exact natural-only SUEF session required.",nameof(session));
        var roster=state.Civilizations.Civilizations.ToHashSet();
        if(PaidTerminalGrants.Any(g=>!roster.Contains(g.Owner)||!roster.Contains(g.Seller))||
            PaidGroundGrants.Any(g=>!roster.Contains(g.Owner)||!roster.Contains(g.Seller)))
            throw new InvalidOperationException("Paid service grant outside the bound civilization roster.");
        var land=new Dictionary<CivilizationId,SuefFrozenLandFreight>();
        var aquatic=new Dictionary<CivilizationId,SuefAquaticResourceScope>();
        // Commissioned history supplies title and gross capital; only
        // surviving stock supplies physical services. At zero, retain
        // natural availability, not a paid infrastructure service.
        var active=state.Constructions.Projects.Where(p=>p.IsActivated&&!p.SuefRiverBank.HasValue)
            .GroupBy(p=>p.Edge).ToDictionary(g=>g.Key,g=>(
                Owner:g.First().Investor,Money:SuefCapitalRead.Surviving(state,
                    new(g.First().Investor,null,g.Key,null),
                    g.Aggregate(0UL,(sum,p)=>checked(sum+p.FundedMoneyMicro)),detached)));
        if(groundAddition is { } addition)
        {
            if(addition.RiverBank.HasValue || addition.MoneyMicro==0UL || !roster.Contains(addition.Investor) ||
                state.Constructions.Projects.Any(p=>p.Edge==addition.Edge && !p.SuefRiverBank.HasValue) ||
                !_naturalRows.ContainsKey(addition.Edge))
                throw new InvalidOperationException("Conditional ground capture requires a new bound asset.");
            active.Add(addition.Edge,(addition.Investor,addition.MoneyMicro));
        }
        if (active.Keys.Any(edge=>!_naturalRows.ContainsKey(edge)))
            throw new InvalidOperationException("Project outside the SUEF ground/coastal asset inventory.");
        var activeBanks=state.Constructions.Projects.Where(p=>p.IsActivated&&p.SuefRiverBank.HasValue)
            .GroupBy(p=>new FoundationAquaticBankAccess(p.SuefRiverBank!.Value,
                FoundationAquaticLocation.River(p.Edge.FineStrategicEdgeId)))
            .ToDictionary(g=>g.Key,g=>(Owner:g.First().Investor,
                Money:SuefCapitalRead.Surviving(state,
                    new(g.First().Investor,null,g.First().Edge,g.First().SuefRiverBank),
                    g.Aggregate(0UL,(sum,p)=>checked(sum+p.FundedMoneyMicro)),detached)));
        if(activeBanks.Keys.Any(a=>_admission.RiverBankResource(a) is null))
            throw new InvalidOperationException("Invalid activated bank identity.");
        // Retain the historical title in the projects but do not advertise
        // a destroyed installation as an operating built asset.
        active=active.Where(p=>p.Value.Money>0UL).ToDictionary(p=>p.Key,p=>p.Value);
        activeBanks=activeBanks.Where(p=>p.Value.Money>0UL).ToDictionary(p=>p.Key,p=>p.Value);
        // Titles are frozen from the accepted opening; a declaration
        // already verified by the private calendar can close access now.
        var operationalAccess=MilitaryUnits?.HostileBorderAccess==true
            ?new SuefOperationalAccess(_geography,beginning.Warfare.ConquestTitles,state.Diplomacy):null;
        foreach(var owner in state.Civilizations.Civilizations)
        {
            var revealed=session.Knowledge(owner);
            // Exact surface reference and canonical observation comparison
            // are checked by the existing session and prepared providers.
            var territory=new SuefCivilizationTerritorySnapshot(owner,revealed);
            land.Add(owner,_ground.FreezeActivatedTerritory(revealed,owner,active,_groundRates,
                operationalAccess is null?null:(edge,assetOwner)=>operationalAccess.Allows(owner,assetOwner,new[]{edge.A,edge.B})));
            // Keep natural coverage own-only. Paid built eligibility is
            // separate, directional and frozen for the entire session.
            var builtOwners=PaidTerminalGrants.Where(g=>g.Seller==owner).Select(g=>g.Owner).Append(owner);
            var prior=new SuefPriorAquaticWork(_admission,owner,checked(state.Revision+1UL),
                previous?.State.Revision,previous?.Witness.ClosedWork,new[]{owner},builtOwners);
            // Index by known land, not a planet-wide per-seller scan.
            // Existing admission checks reach visibility, incidence and
            // thermal availability before granting an operational right.
            var banks=new SuefRiverBankInventory(_admission,land[owner].KnownLand
                .SelectMany(t=>_riverBanksByLand.TryGetValue(t.FineStrategicCellId,out var local)
                    ? (IEnumerable<SuefRiverBankStock>)local : Array.Empty<SuefRiverBankStock>())
                .Select(row=>activeBanks.TryGetValue(row.Stock.NaturalQuote.Access,out var capital)
                    ? row with { Stock=row.Stock with { Ownership=PhysicalTransportOwnershipKind.Owned,
                        Owner=capital.Owner,ActivatedCapitalMicro=capital.Money },
                        ExternalTariffMicroPerWholeCargoUnit=_paidRates.GetValueOrDefault((capital.Owner,owner)) } : row));
            // Freeze only known coastal assets from the same canonical
            // activated project map. No all-world copy or second stock.
            var coastAssets=new Dictionary<PhysicalTacticalEdgeId,PhysicalTransportEdgeRuntimeRecord>();
            var coastStock=new List<SuefAquaticTerminalStock>();
            var coastOwners=new Dictionary<FoundationAquaticBankAccess,CivilizationId?>();
            foreach(var access in _admission.KnownCoastalAccesses(revealed))
            {
                var edge=_admission.CoastalInventoryEdge(access) ??
                    throw new InvalidOperationException("Missing coastal identity.");
                var row=_naturalRows[edge];
                if(active.TryGetValue(edge,out var capital))
                    row=row with { OwnershipKind=PhysicalTransportOwnershipKind.Owned,
                        InfrastructureOwner=capital.Owner,CommittedInvestmentMoneyMicro=capital.Money,
                        ExternalTariffMicroPerWholeCargoUnit=_paidRates.GetValueOrDefault((capital.Owner,owner)) };
                coastAssets.Add(edge,row);
                if(operationalAccess is not null)coastOwners.Add(access,row.InfrastructureOwner);
                var quote=new FoundationAquaticPortQuote(access,row.FreePhysicalCostMicroPerWholeCargoUnit,
                    row.NaturalConstructionCostMoneyMicro!.Value,row.CargoMicroAtReferenceLoad);
                coastStock.Add(new(quote,row.OwnershipKind,row.InfrastructureOwner,
                    row.CommittedInvestmentMoneyMicro.GetValueOrDefault()));
            }
            var scope=prior.CapturePaidAquaticScope(territory,coastStock,null,banks,
                _policy.Sensitivity,_policy.RiverReferenceFlow,_policy.RiverReferenceCargo,_policy.SeaLearningCargo,
                includeCoastalScales:true,boundCoastalAssets:coastAssets);
            if(operationalAccess is not null)
            {
                scope.RestrictTerminals(a=>operationalAccess.Terminal(owner,
                    a.Water.Kind==FoundationAquaticLocationKind.RiverEdge
                        ?activeBanks.TryGetValue(a,out var bank)?bank.Owner:null
                        :coastOwners.GetValueOrDefault(a),a.Land));
            }
            aquatic.Add(owner,scope);
        }
        if (!ReferenceEquals(state,session.Current))
            throw new InvalidOperationException("Session changed during logistics capture.");
        // Military-only traversed edges enter physical history, not seller
        // graphs. Use exactly the same stock/capital profile as commerce.
        var extra=new List<FoundationLogisticsResourceProfile>();
        if(groundTraversals is {Count:>0})
        {
            if(!_policy.RiverLoadCongestion||groundTraversals.Any(t=>!roster.Contains(t.Owner)||t.CargoMicro==0UL))
                throw new InvalidOperationException("Invalid verified military traversal scope.");
            foreach(var edge in groundTraversals.Select(t=>t.Edge).Distinct().OrderBy(e=>e.FineStrategicEdgeId.Value))
            {
                if(!_physicalGroundEffort.ContainsKey(edge))throw new InvalidOperationException("Military traversal requires a prepared ground edge.");
                var row=_naturalRows[edge];
                if(active.TryGetValue(edge,out var capital))
                    row=row with {OwnershipKind=PhysicalTransportOwnershipKind.Owned,InfrastructureOwner=capital.Owner,
                        CommittedInvestmentMoneyMicro=capital.Money};
                extra.Add(SuefPreparedLandFreight.GroundProfile(row,_policy.Sensitivity.GroundMicro));
            }
        }
        // A completed military landing may use a natural beach that has
        // no commercial admission. Register only its physical stock, not
        // a seller link or operational port right.
        var extraCoast=new List<FoundationLogisticsResourceProfile>();
        if(coastalTraversals is {Count:>0})
        {
            if(!_policy.RiverLoadCongestion||coastalTraversals.Any(t=>!roster.Contains(t.Owner)||!t.Unit.IsValid||t.CargoMicro==0UL))
                throw new InvalidOperationException("Invalid verified military coastal traversal.");
            var capitalByEdge=active.ToDictionary(p=>p.Key,p=>p.Value.Money);
            foreach(var access in coastalTraversals.Select(t=>t.Access).Distinct().OrderBy(a=>a.Land.Value).ThenBy(a=>a.Water.Ordinal))
                extraCoast.Add(access.Water.Kind==FoundationAquaticLocationKind.RiverEdge
                    ?MilitaryRiverBankProfile(access,activeBanks.GetValueOrDefault(access).Money)
                    :MilitaryCoastalProfile(access,capitalByEdge));
        }
        // Register only actual completed half-reaches. Verify their
        // physical orientation against the canonical join, independently
        // of the movement clock or any commercial admission.
        if(nauticalTraversals is {Count:>0})
        {
            if(!_policy.RiverLoadCongestion)throw new InvalidOperationException("Nautical history requires physical movement.");
            foreach(var group in nauticalTraversals.GroupBy(t=>t.Unit))
            {
                var row=group.First();
                var unit=state.Warfare.Units.Single(u=>u.Id==row.Unit);
                if(!roster.Contains(row.Owner)||unit.Owner!=row.Owner||!unit.IsAtSea||
                    unit.Position!=SuefMilitaryPosition.AtWater(_geography.PhysicalIdentity.PhysicalParameters,row.To)||
                    row.CargoMicro!=MilitaryUnits!.TransportLoadFor(unit)||
                    group.Any(t=>t.Owner!=row.Owner||t.From!=row.From||t.To!=row.To||t.CargoMicro!=row.CargoMicro))
                    throw new InvalidOperationException("Nautical receipt differs from completed movement.");
                var quote=QuoteMilitaryNauticalLeg(session.Knowledge(row.Owner),unit,row.From,row.To)
                    ??throw new InvalidOperationException("Missing canonical nautical join.");
                if(quote.RiverHalves.Count!=group.Count()||
                    !quote.RiverHalves.Select(h=>(h.Profile.Resource,h.Downstream)).ToHashSet()
                        .SetEquals(group.Select(t=>(t.Resource,t.Downstream))))
                    throw new InvalidOperationException("Incomplete or misoriented nautical receipt.");
                extraCoast.AddRange(quote.RiverHalves.Select(h=>h.Profile));
            }
        }
        return new(new CanonicalWorldStateHasher().Compute(state),land,aquatic,_policy.Sensitivity.GroundMicro,extra,extraCoast);
    }
}
