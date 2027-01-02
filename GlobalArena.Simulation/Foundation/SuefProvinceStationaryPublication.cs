using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

// Coupled private economic pilot (civilian activity and installed industry). No imported
// receipts, native market execution or live session mutation. Unsupported
// capabilities are rejected rather than silently lost.
internal sealed class SuefProvinceStationaryPublication : ISuefRecomposedPhysicalPrior
{
    private readonly Session _accepted;
    private readonly SuefRecomposedCalendarProvider _provider;
    private readonly SuefPhysicalCalendarPolicy _time;
    private readonly FoundationAuthoritativeEconomicSettlementPolicy _settlement;
    private readonly SuefEconomicCyclePolicy _policy;
    private readonly long _budget;
    private readonly bool _refineEconomicSites;
    private readonly IReadOnlyDictionary<StrategicCellId,HashSet<StrategicCellId>>? _regionalRings;
    internal int RegionalSearches {get;}
    internal int RegionalReceipts {get;}
    internal int MarketDomains {get;}
    internal int MarketPools {get;}
    internal int CoarseSearches {get;}
    private readonly IReadOnlyDictionary<StrategicCellId,StrategicCellId> _regions;
    private readonly SuefProvincePlayerEvidence _player;
    internal SuefProvincePresenceHistory? ProvincePresence=>_player.Presence;
    internal SuefRecomposedPlayerView ReadPlayer(CivilizationId owner)
        =>SuefRecomposedFirstPublication.ReadPlayerCore(State,Hash,_provider,owner,_player.Visibility.For(owner),
            _player.Presence,_player.Learned,Electrical,_=>_player.Sales(owner));
    // Only called for disclosed, surviving sites. Pending increments and
    // wear never change the commissioned structural tier.
    internal int? ReadProductiveLevel(FoundationProductiveTarget target)
    {
        var ladder=target.Activity==FoundationProductiveActivity.Agriculture?_provider.AgriculturalLadder:
            _provider.PaidPrimaryLadders.GetValueOrDefault(SuefRecomposedCalendarProvider.PaidPrimaryItem(target));
        if(ladder is null)return null;
        ulong nominal=State.ProductiveInfrastructure.Read(target).ActivatedCapitalMoneyMicro;
        for(int i=0;i<ladder.Levels.Count;i++)
            if(ladder.Levels[i]==nominal)return i+1;
        return null;
    }
    internal SuefPlayerCartography CreatePlayerCartography()=>new(_provider.World);
    internal IReadOnlyList<SuefTradeLoad> ReadPlayerTradeLoads(CivilizationId owner)
        =>_player.TradeLoads(owner);
    internal IReadOnlyList<PhysicalTacticalTileId> ReadPlayerMoveChoices(CivilizationId owner,PhysicalWorkerId worker)
        =>SuefRecomposedFirstPublication.ReadPlayerMoveChoicesCore(_accepted,owner,worker);
    internal IReadOnlyList<SuefRecomposedConstructionChoice> PlayerConstructionChoices(CivilizationId owner,PhysicalWorkerId worker)
        =>SuefRecomposedFirstPublication.PlayerConstructionChoicesCore(_accepted,_provider,Specialization,owner,worker);
    internal (SuefProductiveFundingOrder[] Productive,FoundationProductiveWorkerAssignment[] Work,
        SuefEdgeFundingOrder[] Edges,FoundationConstructionWorkerAssignment[] EdgeWork)
        PreparePlayerConstruction(CivilizationId owner,SuefRecomposedConstructionIntent intent)
        =>SuefRecomposedFirstPublication.PreparePlayerConstructionCore(_accepted,_provider,Specialization,owner,intent);
    internal SuefPlayerElectricalSite? ReadPlayerElectricalSite(CivilizationId owner,PhysicalWorkerId worker)
        =>SuefRecomposedFirstPublication.ReadPlayerElectricalSiteCore(_accepted,_provider,owner,worker);
    internal IReadOnlyList<SuefPlayerElectricalChoice> ReadPlayerElectricalChoices(CivilizationId owner,PhysicalWorkerId worker)
        =>SuefRecomposedFirstPublication.ReadPlayerElectricalChoicesCore(_accepted,_provider,owner,worker);
    internal (IReadOnlyList<SuefElectricalFundingOrder> Funding,IReadOnlyList<SuefElectricalWorkOrder> Work)
        PreparePlayerElectricalConstruction(CivilizationId owner,PhysicalWorkerId worker,SuefPlayerElectricalChoice choice,ulong money)
        =>SuefRecomposedFirstPublication.PreparePlayerElectricalConstructionCore(_accepted,_provider,ElectricalInstallation,owner,worker,choice,money);

    // Only the owner-scoped session calls this after checking disclosure.
    internal SuefPrimaryProspect ReadNaturalPrimarySite(PhysicalTacticalTileId tile)
        =>SuefPrimaryProspecting.ReadSite(_provider.Primary,tile);

    internal IReadOnlyList<SuefPrimaryProspect> ReadPrimaryProspects(CivilizationId owner,PhysicalWorkerId worker)
        =>State.Workers.Workers.Any(w=>w.Owner==owner&&w.Id==worker)?
            SuefPrimaryProspecting.Read(State,_provider.Primary,owner,worker,ReadPlayerMoveChoices(owner,worker)):
            Array.Empty<SuefPrimaryProspect>();

    internal bool ContinuousTerritorialEnabled=>_provider.ContinuousTerritorialExperiment;
    internal bool HumanConditionInertiaEnabled=>_provider.HumanConditionInertia is not null;
    internal SuefLocalMarginalProduction.Reading ReadLocalProduction(CivilizationId owner,SuefWorkerContextChoice choice)
        =>SuefLocalMarginalProduction.Compare(this,_provider,owner,choice.Worker,new[]{choice});
    internal SuefLocalMarginalProduction.InvestmentReading ReadLocalInvestment(CivilizationId owner,SuefWorkerContextChoice choice)
        =>SuefLocalMarginalProduction.CompareInvestments(this,_provider,owner,choice.Worker,new[]{choice});

    internal SuefSpatialDevelopmentSignals.Reading? ReadSpatialDevelopment(CivilizationId owner,PhysicalWorkerId worker)
        =>SuefSpatialDevelopmentSignals.Read(this,_provider,_time,owner,worker);
    internal PhysicalTacticalEdgeId QuoteSpatialStep(SuefFounderStep step)
        =>_accepted.QuoteTimedStep(step,includeLegacyEffort:false).Edge;

    internal IReadOnlyList<SuefWorkerContextChoice> WorkerContextChoices(CivilizationId owner,PhysicalWorkerId worker)
    {
        var result=SuefWorkerContextChoices.Read(State,_provider,Specialization,owner,worker).ToList();
        if(!_provider.ExplicitProductionAdmission||_provider.GroundLadder is null||_provider.ConstructionRate is not { } rate)
            return result.AsReadOnly();
        var cash=State.Treasury.Get(owner).CashScaled;
        foreach(var site in PlayerConstructionChoices(owner,worker).Where(s=>s.Edge.HasValue&&!s.Bank.HasValue&&!s.Coastal))
        {
            var edge=site.Edge!.Value;
            if(!_provider.World.Topology.Edges[checked((int)edge.FineStrategicEdgeId.Value-1)].IncidentCellIds
                .All(n=>_provider.World.SurfaceAt(n)==FoundationFineSurfaceKind.Land))continue;
            if(site.ProjectId.HasValue)
            {
                result.Add(new(worker,SuefWorkerContextAction.ContinueRoad,default,PhysicalWorkerOccupation.Unassigned,
                    default,null,0UL,site.RemainingWorkMicro,site.ProjectId,true){RoadEdge=edge,RoadNeighbor=site.Neighbor});
                continue;
            }
            var quote=_provider.QuoteGroundUpgrade(State,owner,edge);
            if(quote is not null)
                result.Add(new(worker,SuefWorkerContextAction.BuildRoad,default,PhysicalWorkerOccupation.Unassigned,
                    default,quote.NextLevel,quote.AdditionalMoneyMicro,
                    FoundationConstructionWorkPolicy.RequiredWorkMicro(quote.AdditionalMoneyMicro,rate),null,
                    cash>=GlobalArenaMoneyScale.FromMoneyMicro(quote.AdditionalMoneyMicro))
                    {RoadEdge=edge,RoadNeighbor=site.Neighbor});
        }
        return result.AsReadOnly();
    }

    internal SuefProvinceStationaryPublication AdvanceWorkerContext(CivilizationId owner,SuefWorkerContextChoice choice,
        IReadOnlyList<FoundationProductiveWorkerAssignment>? continuing=null,
        IReadOnlyList<FoundationConstructionWorkerAssignment>? continuingRoads=null)
        =>AdvanceWorkerContexts(owner,new[]{choice},continuing,continuingRoads);

    // Compose all new intents against ONE accepted opening. The private
    // reservation fork predicts the native project IDs and verifies joint
    // funding, never publishes a partial turn or executes a second market.
    internal SuefProvinceStationaryPublication AdvanceWorkerContexts(CivilizationId owner,
        IReadOnlyList<SuefWorkerContextChoice> choices,
        IReadOnlyList<FoundationProductiveWorkerAssignment>? continuing=null,
        IReadOnlyList<FoundationConstructionWorkerAssignment>? continuingRoads=null,
        IReadOnlyList<SuefFounderStep>? moves=null,ulong purchases=0UL)
    {
        ArgumentNullException.ThrowIfNull(choices);
        var intents=choices.ToArray();
        var steps=moves?.ToArray()??Array.Empty<SuefFounderStep>();
        var work=continuing?.ToList()??new List<FoundationProductiveWorkerAssignment>();
        var roadWork=continuingRoads?.ToList()??new List<FoundationConstructionWorkerAssignment>();
        var own=State.Workers.Workers.Where(w=>w.Owner==owner).Select(w=>w.Id).ToHashSet();
        if(intents.Any(c=>c is null||!own.Contains(c.Worker)||!c.Affordable||
            !WorkerContextChoices(owner,c.Worker).Contains(c))||
            steps.Any(s=>s.Owner!=owner||!own.Contains(s.Worker))||
            work.Any(a=>a is null||!own.Contains(a.Worker))||roadWork.Any(a=>a is null||!own.Contains(a.Worker)))
            throw new ArgumentException("Require current affordable owned worker orders.");
        var actors=intents.Select(c=>c.Worker).Concat(steps.Select(s=>s.Worker))
            .Concat(work.Select(a=>a.Worker)).Concat(roadWork.Select(a=>a.Worker)).ToArray();
        if(actors.Distinct().Count()!=actors.Length)
            throw new ArgumentException("Require one explicit or carried intent per worker.");
        // A new project has one funding order. Cooperation on already
        // reserved projects uses the existing Continue choices.
        var newTiles=intents.Where(c=>c.Action is SuefWorkerContextAction.Cultivate or SuefWorkerContextAction.Upgrade)
            .Select(c=>c.Target.Node).ToArray();
        var newRoads=intents.Where(c=>c.Action==SuefWorkerContextAction.BuildRoad).Select(c=>c.RoadEdge).ToArray();
        if(newTiles.Distinct().Count()!=newTiles.Length||newRoads.Distinct().Count()!=newRoads.Length)
            throw new ArgumentException("Require a single new project per site in a batch.");
        var edgeFunding=new List<SuefEdgeFundingOrder>();
        var productiveFunding=new List<SuefProductiveFundingOrder>();
        var cultivation=new List<PhysicalWorkerId>();
        var occupations=new List<SuefLocalOccupationOrder>();
        Session? reservation=null;
        // Same reservation order as the native calendar (edges first).
        foreach(var choice in intents.Where(c=>c.Action==SuefWorkerContextAction.BuildRoad))
        {
            reservation??=Fork();
            var order=new SuefEdgeFundingOrder(owner,choice.RoadEdge!.Value,choice.MoneyMicro);
            _provider.ReserveEdge(reservation,order);
            edgeFunding.Add(order);
            roadWork.Add(new(choice.Worker,reservation.Current.Constructions.Projects.Max(p=>p.Id)));
        }
        foreach(var choice in intents)
        {
            switch(choice.Action)
            {
                case SuefWorkerContextAction.BuildRoad:break;
                case SuefWorkerContextAction.ContinueRoad:
                    roadWork.Add(new(choice.Worker,choice.ProjectId!.Value));break;
                case SuefWorkerContextAction.Cultivate:
                    cultivation.Add(choice.Worker);break;
                case SuefWorkerContextAction.Produce:
                    occupations.Add(new(owner,choice.Worker,choice.Target.Node,choice.Occupation,choice.Commodity));break;
                case SuefWorkerContextAction.ContinueConstruction:
                    work.Add(new(choice.Worker,choice.ProjectId!.Value));break;
                case SuefWorkerContextAction.Upgrade:
                    reservation??=Fork();
                    var order=new SuefProductiveFundingOrder(owner,choice.Target,choice.MoneyMicro);
                    _provider.ReserveProductive(reservation,order);
                    productiveFunding.Add(order);
                    work.Add(new(choice.Worker,reservation.Current.ProductiveInfrastructure.Projects.Max(p=>p.Id)));
                    break;
                default:throw new ArgumentOutOfRangeException(nameof(choices));
            }
        }
        return Advance(steps,productiveFunding,work,edgeFunding,roadWork,
            purchases==0UL?null:new[]{new SuefGrowthPurchaseOrder(owner,purchases)},
            laborCultivation:cultivation,occupationOrders:occupations);
    }

    internal WorldState State=>_accepted.Current;
    internal WorldStateHash Hash {get;}
    internal FoundationTileSpecializationState Specialization {get;}
    internal IReadOnlyList<FoundationPriorNodeWork> ClosedWork {get;}
    internal SuefProvinceFinancialClose Finance {get;}
    internal bool SettlesMaintenance=>_provider.SettleMaintenance;
    internal bool RootMaintenanceEnabled=>_provider.RootMaintenanceExperiment;
    internal ulong WorkerBasketMicro=>_settlement.Demand.Commodities.Aggregate(0UL,(sum,i)=>checked(sum+_settlement.Demand.IntensityMicroPerWorker(FoundationPhysicalDemandProfile.AgricultureProduction,i)));
    internal bool HasExactCalendarProvider(SuefRecomposedCalendarProvider provider)=>ReferenceEquals(_provider,provider);
    internal SuefProvinceConsequenceReading Consequences {get;}
    internal SuefAquaticResourceScope.Shared.Checkpoint History {get;}
    internal ulong WaterGoods {get;}
    internal FoundationElectricalInstallation? ElectricalInstallation {get;}
    internal SuefElectricalTurn? Electrical {get;}
    internal IReadOnlyList<SuefGrowthPurchaseReservation> GrowthReservations {get;}
    internal Session Fork()=>_accepted.Fork();
    internal IReadOnlyList<SuefIndustrialOperatingCapacity.Reading> ReadIndustrialOperatingCapacity(CivilizationId owner)
        =>SuefIndustrialOperatingCapacity.Read(State,owner,_provider.IndustrialMaintenance,Consequences.Consumption.Maintenance);
    WorldState ISuefRecomposedPhysicalPrior.State=>State;
    FoundationTileSpecializationState ISuefRecomposedPhysicalPrior.Specialization=>Specialization;
    FoundationElectricalInstallation? ISuefRecomposedPhysicalPrior.ElectricalInstallation=>ElectricalInstallation;
    IReadOnlyList<FoundationPriorNodeWork> ISuefRecomposedPhysicalPrior.ClosedWork=>ClosedWork;
    private SuefProvinceStationaryPublication(Session accepted,SuefRecomposedCalendarProvider provider,
        SuefPhysicalCalendarPolicy time,FoundationAuthoritativeEconomicSettlementPolicy settlement,
        SuefEconomicCyclePolicy policy,long budget,IReadOnlyDictionary<StrategicCellId,StrategicCellId> regions,
        FoundationTileSpecializationState specialization,IReadOnlyList<FoundationPriorNodeWork> work,
        SuefProvinceFinancialClose finance,SuefProvinceConsequenceReading consequences,
        SuefAquaticResourceScope.Shared.Checkpoint history,ulong waterGoods,IReadOnlyList<SuefGrowthPurchaseReservation> growthReservations,
        FoundationElectricalInstallation? electricalInstallation,SuefElectricalTurn? electrical,bool refineEconomicSites,
        int marketDomains,int marketPools,int coarseSearches,
        IReadOnlyDictionary<StrategicCellId,HashSet<StrategicCellId>>? regionalRings,int regionalSearches,int regionalReceipts,SuefProvincePlayerEvidence player)
    {
        _accepted=accepted;_provider=provider;_time=time;_settlement=settlement;_policy=policy;_budget=budget;_regions=regions;
        Specialization=specialization;ClosedWork=work;Finance=finance;Consequences=consequences;History=history;WaterGoods=waterGoods;GrowthReservations=growthReservations;
        ElectricalInstallation=electricalInstallation;Electrical=electrical;_refineEconomicSites=refineEconomicSites;
        MarketDomains=marketDomains;MarketPools=marketPools;CoarseSearches=coarseSearches;
        _regionalRings=regionalRings;RegionalSearches=regionalSearches;RegionalReceipts=regionalReceipts;
        _player=player;
        using(FoundationTurnProfiler.Measure("province.canonical_hash"))
            Hash=new CanonicalWorldStateHasher().Compute(State);
    }

    internal static SuefProvinceStationaryPublication Publish(Session genesis,SuefPhysicalCalendarPolicy time,
        SuefRecomposedCalendarProvider provider,FoundationAuthoritativeEconomicSettlementPolicy settlement,
        SuefEconomicCyclePolicy policy,long maximumWaterTargets,IEnumerable<SuefFounderStep>? commands=null,bool refineEconomicSites=false,bool hybridRegional=false,
        IReadOnlyList<PhysicalWorkerId>? laborCultivation=null)
    {
        using var total=FoundationTurnProfiler.Measure("province.genesis_publication");
        if(genesis.Current.Revision!=0UL||!policy.ExactCivilianMarket||
            !ReferenceEquals(policy.Cargo,settlement.Cargo)||maximumWaterTargets<0)
            throw new ArgumentException("Require exact civilian genesis and bound cargo policy.");
        if(refineEconomicSites&&hybridRegional)throw new ArgumentException("Choose one routing experiment.");
        policy.RequireValid();
        if(policy.ExperimentalShorelineMarket&&provider.World.CalibratedAquatic is null)
            throw new ArgumentException("Experimental shoreline publication requires calibrated geometry.");
        var regions=new Dictionary<StrategicCellId,StrategicCellId>();
        foreach(var board in provider.World.Donor.Boards.OrderBy(p=>p.Key.Value))
            foreach(var tile in board.Value)regions.TryAdd(tile,board.Key);
        if(regions.Count!=provider.World.Topology.Cells.Count)
            throw new InvalidOperationException("Incomplete physical province partition.");
        var rings=hybridRegional?SuefProvinceGroundCorridors.RegionalRings(provider.World.Topology,regions):null;
        return Run(genesis,time,provider,settlement,policy,maximumWaterTargets,regions,null,commands??Array.Empty<SuefFounderStep>(),null,null,null,null,null,null,null,null,null,refineEconomicSites,rings,laborCultivation);
    }

    internal SuefProvinceStationaryPublication Advance(IEnumerable<SuefFounderStep>? commands=null,
        IReadOnlyList<SuefProductiveFundingOrder>? productiveFunding=null,
        IReadOnlyList<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IReadOnlyList<SuefEdgeFundingOrder>? edgeFunding=null,
        IReadOnlyList<FoundationConstructionWorkerAssignment>? edgeConstruction=null,
        IReadOnlyList<SuefGrowthPurchaseOrder>? growthOrders=null,
        IReadOnlyList<SuefElectricalFundingOrder>? electricalFunding=null,
        IReadOnlyList<SuefElectricalWorkOrder>? electricalWork=null,
        IReadOnlyList<SuefIndustrialFundingOrder>? industrialFunding=null,
        IReadOnlyList<SuefIndustrialWorkOrder>? industrialWork=null,
        IReadOnlyList<PhysicalWorkerId>? laborCultivation=null,
        IReadOnlyList<SuefLocalOccupationOrder>? occupationOrders=null)
        =>Run(_accepted.Fork(),_time,_provider,_settlement,_policy,_budget,_regions,this,
            commands??Array.Empty<SuefFounderStep>(),productiveFunding,productiveConstruction,edgeFunding,edgeConstruction,growthOrders,electricalFunding,electricalWork,industrialFunding,industrialWork,_refineEconomicSites,_regionalRings,laborCultivation,occupationOrders);

    private static SuefProvinceStationaryPublication Run(Session source,SuefPhysicalCalendarPolicy time,
        SuefRecomposedCalendarProvider provider,FoundationAuthoritativeEconomicSettlementPolicy settlement,
        SuefEconomicCyclePolicy policy,long budget,IReadOnlyDictionary<StrategicCellId,StrategicCellId> regions,
        SuefProvinceStationaryPublication? previous,IEnumerable<SuefFounderStep> commands,
        IReadOnlyList<SuefProductiveFundingOrder>? productiveFunding,IReadOnlyList<FoundationProductiveWorkerAssignment>? productiveConstruction,
        IReadOnlyList<SuefEdgeFundingOrder>? edgeFunding,IReadOnlyList<FoundationConstructionWorkerAssignment>? edgeConstruction,
        IReadOnlyList<SuefGrowthPurchaseOrder>? growthOrders,
        IReadOnlyList<SuefElectricalFundingOrder>? electricalFunding,IReadOnlyList<SuefElectricalWorkOrder>? electricalWork,
        IReadOnlyList<SuefIndustrialFundingOrder>? industrialFunding,IReadOnlyList<SuefIndustrialWorkOrder>? industrialWork,bool refineEconomicSites,
        IReadOnlyDictionary<StrategicCellId,HashSet<StrategicCellId>>? regionalRings,
        IReadOnlyList<PhysicalWorkerId>? laborCultivation,
        IReadOnlyList<SuefLocalOccupationOrder>? occupationOrders=null)
    {
        using var total=FoundationTurnProfiler.Measure("province.coupled_turn");
        var beginning=source.Current;
        ulong cycle=checked(beginning.Revision+1UL);
        var funding=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var workOrders=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var roads=edgeFunding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var roadWork=edgeConstruction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var purchases=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        var energyFunding=electricalFunding?.ToArray()??Array.Empty<SuefElectricalFundingOrder>();
        var energyWork=electricalWork?.ToArray()??Array.Empty<SuefElectricalWorkOrder>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        if(occupations.Length!=0&&!provider.ExplicitProductionAdmission)
            throw new ArgumentException("Provincial explicit production orders require qualified policy.");
        var factories=industrialFunding?.ToArray()??Array.Empty<SuefIndustrialFundingOrder>();
        var factoryWork=industrialWork?.ToArray()??Array.Empty<SuefIndustrialWorkOrder>();
        if(provider.PurchasedGrowth is null&&(purchases.Length!=0||beginning.PurchasedDemography.IsInitialized))
            throw new InvalidOperationException("Purchased growth is not enabled.");
        SuefPhysicalCalendar physical;
        using(FoundationTurnProfiler.Measure("province.calendar"))
            physical=SuefPhysicalCalendar.EvaluateRecomposed(source,commands.ToArray(),time,settlement.Demand,provider,previous,
                funding,workOrders,roads,roadWork,occupationOrders:occupations,electricalFunding:energyFunding,electricalWork:energyWork,industrialFunding:factories,industrialWork:factoryWork,laborCultivation:laborCultivation);
        // Plan against earned opening cash AFTER other funding has been
        // authorized by the native calendar. Current sales cannot finance
        // births and newborns cannot participate in this closing market.
        var reservations=Array.Empty<SuefGrowthPurchaseReservation>();
        if(provider.PurchasedGrowth is { } price)
        {
            var ledger=beginning.PurchasedDemography;
            if(!ledger.IsInitialized)
            {
                if(beginning.Revision!=0UL)throw new InvalidOperationException("Missing purchased growth history.");
                ledger=FoundationPurchasedDemographyRuntimeState.CreateOpening(beginning.Civilizations.Civilizations
                    .Select(owner=>(owner,(ulong)beginning.Workers.Workers.Count(w=>w.Owner==owner))),
                    price.InitialMoneyMicro,1UL);
            }
            if(ledger.InitialMoneyMicro!=price.InitialMoneyMicro)
                throw new InvalidOperationException("Purchased growth price changed.");
            reservations=SuefPurchasedGrowthAdmission.PlanRecomposed(physical,provider.World,ledger,purchases)
                .Reservations.ToArray();
        }
        var growthDebits=reservations.ToDictionary(row=>row.Owner,
            row=>row.MoneyMicro*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
        var taxes=settlement.TaxRates.ToDictionary(r=>r.Civilization,r=>r.GrossRevenueBasisPoints);
        if(!beginning.Civilizations.Civilizations.ToHashSet().SetEquals(taxes.Keys))
            throw new ArgumentException("Incomplete tax roster.");
        // Dispatch from the previous commissioned installation, never
        // from the newly finished projects. Reuse actual prior fuel and
        // material receipts and the existing productive-power projection.
        SuefElectricalTurn? grid=null;
        if(provider.ElectricalOperation)
        {
            using var energyPhase=FoundationTurnProfiler.Measure("province.electricity");
            grid=SuefElectricalTurn.EvaluateRecomposed(physical,provider,previous?.Electrical,taxes,
                previous?.Consequences.Consumption.Maintenance);
            if(provider.ElectricalProductivityBonusMicro is { } bonus)
                physical.ApplyElectricalProductivity(grid,bonus);
        }
        SuefAquaticResourceScope.Shared scope;
        SuefAquaticResourceScope.Shared.ExactOpening opening;
        using(FoundationTurnProfiler.Measure("province.logistics_opening"))
        {
            var capture=physical.CaptureRecomposedSettlementLogistics(provider.Logistics,previous);
            scope=policy.ExperimentalShorelineMarket?capture.Shared.ForShorelineShadow():capture.Shared;
            scope.RequireCyclePolicy(policy);
            var prior=previous is null?null:scope.Restore(previous.History);
            opening=scope.FreezeExact(capture.Land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw,prior,policy.PenaltyMicro);
        }
        SuefProvinceMixedPreparation prepared;
        using(FoundationTurnProfiler.Measure("province.mixed_preparation"))
            prepared=SuefProvinceMixedPreparation.Prepare(cycle,physical.Market,t=>regions[t.FineStrategicCellId],
                opening,budget,previous?.Finance.Consumption,refineEconomicSites);

        var local=prepared.Local;var shared=prepared.Shared;
        SuefProvinceSharedMarketPlan plan;
        if(regionalRings is not null)
        {
            using(FoundationTurnProfiler.Measure("province.hybrid_site_inventory"))
            {
                local=SuefProvinceLocalEconomy.Prepare(cycle,physical.Market,t=>regions[t.FineStrategicCellId],
                    prepared.Costs.Select(c=>new SuefProvinceGroundAdmission(c.Owner,c.Land,
                        c.Links.Select(l=>new SuefProvinceGroundConnection(l.A,l.B)).ToArray())),true);
                shared=SuefProvinceSharedDemand.Prepare(local);
            }
            using(FoundationTurnProfiler.Measure("province.hybrid_market"))
                plan=prepared.Ground.ClearHybrid(prepared.Local,local,shared,prepared.Costs,prepared.Network,regionalRings,policy.Cargo,taxes);
        }
        else
        {
            IReadOnlyList<SuefProvinceMarketQuote> netted;
            using(FoundationTurnProfiler.Measure("province.internal_quotes"))
                netted=prepared.Ground.CompileNettedLocalQuotes(prepared.Local,prepared.Shared);
            using(FoundationTurnProfiler.Measure("province.market"))
                plan=SuefProvinceSharedMarket.Clear(cycle,prepared.Ground.AccessQuotes,prepared.Shared.Pools,
                    prepared.Ground.PoolAccess,prepared.Network,policy.Cargo,taxes,boundedCapacity:true,nettedLocalQuotes:netted,protectZeroCostCapacity:true);
        }
        if(plan.Market.Supply.Any(b=>b.UnsoldMicro>0UL))
        {
            var detail=string.Join("; ",plan.Market.Supply.Where(b=>b.UnsoldMicro>0UL)
                .Select(b=>$"owner={b.Source.Domain.Owner.Value} province={b.Source.Domain.Province.Value} domain={b.Source.Domain.Ordinal} item={b.Source.Commodity.Value} produced={b.ProducedMicro} unsold={b.UnsoldMicro}"));
            throw new InvalidOperationException($"Provincial close blocked: unsold output. cycle={cycle}; {detail}");
        }
        SuefProvinceEndpointPlan endpoints;
        using(FoundationTurnProfiler.Measure("province.endpoints"))
            endpoints=SuefProvinceLocalEndpoints.Prepare(local,shared,physical.Market,plan.Market,policy.Cargo,true);
        SuefProvinceGroundFlowAudit flow;
        using(FoundationTurnProfiler.Measure("province.physical_audit"))
            flow=prepared.Ground.AuditMixedFlows(plan,endpoints,prepared.Aquatic,prepared.Batches,policy.Cargo.CargoUnitCode);
        SuefProvinceFinancialClose finance;
        using(FoundationTurnProfiler.Measure("province.finance"))
            finance=SuefProvinceFinancialSettlement.Close(plan.Market,endpoints,flow,taxes);
        SuefProvinceConsequenceReading consequences;
        using(FoundationTurnProfiler.Measure("province.consequences"))
            consequences=SuefProvinceConsequences.Read(physical,plan.Market,endpoints,finance,provider,settlement.Demand,grid,growthDebits);
        SuefAquaticResourceScope.Shared.Checkpoint next;
        using(FoundationTurnProfiler.Measure("province.history"))
            next=scope.NextProvincial(opening,flow,finance,policy.CongestionRelaxation,policy.LearningRelaxation).CaptureCheckpoint();
        using var publicationPhase=FoundationTurnProfiler.Measure("province.verified_publication");
        var specialization=SuefTileSpecializationAdmission.AdvanceRecomposed(previous?.Specialization??
            provider.OpeningSpecialization(beginning),physical);
        if(!provider.ContinuousTerritorialExperiment&&funding.Any(order=>specialization.Read(order.Target.Node) is not null&&!specialization.UsesCapital(order.Target)))
            throw new InvalidOperationException("New funding conflicts with verified closing specialization.");
        var work=Array.AsReadOnly(FoundationClosedNodeWorkProjector.Capture(physical.Timeline,beginning.Workers.Workers.ToDictionary(w=>w.Id,w=>w.Owner)));
        string digest;
        using(FoundationTurnProfiler.Measure("province.digest"))
            digest=Digest(physical,plan.Market,endpoints,flow,consequences,next,policy,time,specialization,work,funding,workOrders,roads,roadWork,provider.PurchasedGrowth,reservations,provider,grid,energyFunding,energyWork,factories,factoryWork,refineEconomicSites,regionalRings is not null,occupations,settlement.Demand);
        var state=previous is null?physical.Ending.PublishVerifiedSuefFirstClose(policy.Cargo.CargoUnitCode,consequences.Credits,digest,consequences.CapitalTracking):
            physical.Ending.PublishVerifiedSuefNextClose(cycle,policy.Cargo.CargoUnitCode,consequences.Credits,digest,consequences.CapitalTracking,
                physical.ElectricalInstallation is null?null:physical.Ending.Treasury.SuefElectricalProjects);
        if(consequences.Consumption.Nutrition is {} nutrition)state=state.RecordAuditedHumanEfficiency(cycle,nutrition.Records);
        if(provider.PurchasedGrowth is { } growth)
            state=state.PublishVerifiedSuefGrowthRecomposed(physical.Ending,provider.World,growth.InitialMoneyMicro,
                reservations.ToDictionary(row=>row.Owner,row=>row.MoneyMicro),
                reservations.ToDictionary(row=>row.Owner,row=>(IReadOnlyList<PhysicalWorkerId>)
                    Array.AsReadOnly(row.Parents.Select(p=>p.Worker).ToArray())));
        if(provider.SettleMaintenance)
        {
            var sustainability=consequences.Sustainability??throw new InvalidOperationException("Missing maintenance.");
            state=state.PublishVerifiedSuefMaintenance(sustainability.Finances.ToDictionary(r=>r.Owner,r=>r.BurdenScaled));
        }
        if(consequences.IndustrialLoss is not null)state=state.PublishVerifiedSuefIndustrialLoss(consequences.IndustrialLoss);
        if(consequences.ElectricalLoss is not null)state=state.PublishVerifiedSuefElectricalLoss(consequences.ElectricalLoss);
        foreach(var credit in consequences.Credits)
        {
            var priorAccount=previous?.State.Treasury.Get(credit.Key);
            var debit=funding.Where(f=>f.Investor==credit.Key).Aggregate(BigInteger.Zero,(sum,f)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(f.MoneyMicro))+
                roads.Where(f=>f.Investor==credit.Key).Aggregate(BigInteger.Zero,(sum,f)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(f.MoneyMicro))+
                energyFunding.Where(f=>f.Owner==credit.Key).Aggregate(BigInteger.Zero,(sum,f)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(f.MoneyMicro))+
                factories.Where(f=>f.Owner==credit.Key).Aggregate(BigInteger.Zero,(sum,f)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(f.MoneyMicro));
            var burden=provider.SettleMaintenance?consequences.Sustainability!.Finances.Single(r=>r.Owner==credit.Key).BurdenScaled:BigInteger.Zero;
            var account=state.Treasury.Get(credit.Key);
            var growthDebit=growthDebits.GetValueOrDefault(credit.Key);
            if(account.CashScaled!=(priorAccount?.CashScaled??BigInteger.Zero)+credit.Value-debit-burden-growthDebit||
                account.TotalDemographicPurchaseDebitsScaled!=(priorAccount?.TotalDemographicPurchaseDebitsScaled??BigInteger.Zero)+growthDebit||
                account.TotalInfrastructureInvestmentScaled!=(priorAccount?.TotalInfrastructureInvestmentScaled??BigInteger.Zero)+debit||
                account.TotalSuefMaintenanceDebitsScaled!=(priorAccount?.TotalSuefMaintenanceDebitsScaled??BigInteger.Zero)+burden)
                throw new InvalidOperationException("Provincial published cash and investments do not reconcile.");
        }
        var accepted=physical.ForkPublished(state,verifiedGrowth:reservations);
        if(provider.PassiveExploration)
        {
            using(FoundationTurnProfiler.Measure("province.passive_exploration"))
                accepted.AdvanceVerifiedPassiveExploration(state,SuefPassiveExplorationPreview.Occupied(physical));
            state=accepted.Current;
        }
        if(!ReferenceEquals(source.Current,beginning))throw new InvalidOperationException("Source changed during private publication.");
        ulong waterGoods=0;
        for(int i=0;i<plan.Market.Receipts.Count;i++)
            if(plan.ReceiptRoutes[i].Route.Legs.Any(l=>l.Kind==SuefProvinceMixedLegKind.Water))
                waterGoods=checked(waterGoods+plan.Market.Receipts[i].GoodsMicro);
        SuefProvincePlayerEvidence player;
        using(FoundationTurnProfiler.Measure("province.player_evidence"))
            player=SuefProvincePlayerEvidence.Read(provider.World,physical,state,plan.Market,flow,previous?._player);
        return new(accepted,provider,time,settlement,policy,budget,regions,specialization,work,finance,consequences,next,waterGoods,Array.AsReadOnly(reservations),physical.ElectricalInstallation,grid,refineEconomicSites,prepared.Ground.AnchorDomains.Count,shared.Pools.Count,plan.CoarseSearches,regionalRings,plan.RegionalSearches,plan.RegionalReceipts,player);
    }

    // In-memory pilot evidence only, deliberately distinct from the fine
    // replay archive. Bind actual receipts, retained load and memory, not
    // a fabricated producer-to-consumer matrix.
    private static string Digest(SuefPhysicalCalendar physical,SuefProvinceMarketPlan market,
        SuefProvinceEndpointPlan endpoints,SuefProvinceGroundFlowAudit flow,SuefProvinceConsequenceReading consequences,
        SuefAquaticResourceScope.Shared.Checkpoint history,SuefEconomicCyclePolicy policy,SuefPhysicalCalendarPolicy time,
        FoundationTileSpecializationState specialization,IReadOnlyList<FoundationPriorNodeWork> work,
        IReadOnlyList<SuefProductiveFundingOrder> funding,IReadOnlyList<FoundationProductiveWorkerAssignment> workOrders,
        IReadOnlyList<SuefEdgeFundingOrder> roads,IReadOnlyList<FoundationConstructionWorkerAssignment> roadWork,
        SuefPurchasedGrowthPricePolicy? growth,IReadOnlyList<SuefGrowthPurchaseReservation> reservations,
        SuefRecomposedCalendarProvider provider,SuefElectricalTurn? grid,
        IReadOnlyList<SuefElectricalFundingOrder> energyFunding,IReadOnlyList<SuefElectricalWorkOrder> energyWork,
        IReadOnlyList<SuefIndustrialFundingOrder> factories,IReadOnlyList<SuefIndustrialWorkOrder> factoryWork,bool refineEconomicSites,bool hybridRegional,
        IReadOnlyList<SuefLocalOccupationOrder> occupations,FoundationActivityCommodityDemandPolicy demand)
    {
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream,Encoding.UTF8,true);
        void Money(BigInteger n){var b=n.ToByteArray();w.Write(b.Length);w.Write(b);}
        w.Write(hybridRegional?"GA-PROVINCE-PRIVATE-V10-HYBRID-REGIONAL":refineEconomicSites?"GA-PROVINCE-PRIVATE-V9-SITE-REFINEMENT":"GA-PROVINCE-PRIVATE-V8-INDUSTRY");w.Write(physical.Before.ToString());w.Write(physical.After.ToString());
        w.Write(time.EffortUnitsPerTurn);w.Write(time.PhysicalGroundEffort);
        w.Write(physical.Calendar.Presence.ScheduleDigest);
        // Append a versioned witness only to the explicit candidate; the
        // historical digest byte stream remains exactly unchanged.
        if(provider.PassiveExploration)w.Write("GA-SUEF-PASSIVE-EXPLORATION-V1");
        if(provider.WildConstructionCollection)w.Write("GA-SUEF-WILD-CONSTRUCTION-HALF-RESIDUAL-V1");
        if(provider.WildTravelCollection)w.Write("GA-SUEF-WILD-TRAVEL-HALF-RESIDUAL-V1");
        if(provider.ContinuousTerritorialExperiment)
            w.Write("GA-SUEF-CONTINUOUS-TERRITORIAL-DENSITY-ONE-V1");
        if(provider.HumanConditionInertia is { } human)
        {
            w.Write("GA-SUEF-HUMAN-CONDITION-INERTIA-V1");w.Write(human.Numerator);w.Write(human.Denominator);
        }
        if(provider.RootMaintenanceExperiment)
        {
            // Existing ladder identities below remain authoritative. Bind
            // the new exposure law, full baskets and loss policy even at
            // genesis, when no installed asset has a material claim yet.
            w.Write("GA-SUEF-ROOT-MAINTENANCE-EXPOSURE-V1");
            w.Write(SuefLevelMaintenanceDemand.RootScale);
            var inventory=provider.InventoryDemand!;
            w.Write(inventory.Coefficients.Count);
            foreach(var row in inventory.Coefficients)
            {w.Write((byte)row.Source);w.Write(row.Commodity.Value);w.Write(row.MicroGoodsPerWholeCapital);}
            w.Write(inventory.Transitions.Count);
            foreach(var row in inventory.Transitions)
            {w.Write((byte)row.Source);w.Write(row.Commodity.Value);w.Write(row.StartCapitalMoneyMicro);
                w.Write(row.EndCapitalMoneyMicro);w.Write(row.AdvancedMicroGoodsPerWholeCapital);}
            var loss=provider.LossPolicy!;
            w.Write(loss.Inertia.Numerator);w.Write(loss.Inertia.Denominator);w.Write(loss.ApplyExperimentalLoss);
            w.Write(loss.Weights.Count);
            foreach(var row in loss.Weights)
            {w.Write((byte)row.Source);w.Write(row.Item.Value);w.Write(row.Value);}
            var profiles=Enum.GetValues<FoundationPhysicalDemandProfile>();
            w.Write(profiles.Length);w.Write(demand.Commodities.Count);
            foreach(var profile in profiles)
            {
                w.Write((uint)profile);
                foreach(var item in demand.Commodities)
                {w.Write(item.Value);w.Write(demand.IntensityMicroPerWorker(profile,item));}
            }
            var installed=physical.InstalledDemand??throw new InvalidOperationException("Missing root material evidence.");
            Money(installed.Denominator);w.Write(installed.Contributions.Count);
            foreach(var row in installed.Contributions)
            {
                w.Write(row.Owner.Value);w.Write(row.Node.FineStrategicCellId.Value);w.Write(row.Commodity.Value);
                w.Write((byte)row.Source);w.Write(row.Target.HasValue);w.Write((uint)(row.Target?.Activity??default));
                w.Write(row.Edge?.FineStrategicEdgeId.Value??0UL);w.Write(row.RiverBank?.Value??0UL);
                w.Write(row.InstalledMoneyMicro);Money(row.Numerator);w.Write(row.DemandMicro);
            }
        }
        if(provider.ExplicitProductionAdmission)
        {
            w.Write("GA-SUEF-EXPLICIT-PRODUCTION-ADMISSION-V1");
            w.Write(occupations.Count);
            foreach(var order in occupations.OrderBy(o=>o.Worker.Value))
            {
                w.Write(order.Owner.Value);w.Write(order.Worker.Value);
                w.Write(order.Node.FineStrategicCellId.Value);w.Write((uint)order.Occupation);w.Write(order.Commodity.Value);
            }
        }
        if(provider.GroundCapitalReferenceMoneyMicro is { } groundReference)
        {
            w.Write("GA-SUEF-GROUND-TECHNICAL-REFERENCE-V1");w.Write(groundReference);
        }
        if(provider.GroundLadder is { } groundLadder)
        {
            w.Write("GA-SUEF-GROUND-LADDER-V1");w.Write(groundLadder.Levels.Count);
            foreach(var level in groundLadder.Levels)w.Write(level);
        }
        if(provider.PaidPrimaryLadders.Count!=0)
        {
            w.Write("GA-SUEF-PAID-PRIMARY-LADDERS-V1");w.Write(provider.PaidPrimaryLadders.Count);
            foreach(var pair in provider.PaidPrimaryLadders.OrderBy(p=>p.Key.Value))
            {
                w.Write(pair.Key.Value);w.Write(pair.Value.Levels.Count);
                foreach(var level in pair.Value.Levels)w.Write(level);
            }
        }
        if(provider.AgriculturalLadder is { } ladder)
        {
            w.Write("GA-SUEF-AGRICULTURAL-LADDER-V1");w.Write(ladder.Levels.Count);
            foreach(var level in ladder.Levels)w.Write(level);
        }
        if(provider.LaborCultivation is { } labor)
        {
            w.Write("GA-SUEF-LABOR-CULTIVATION-V1");w.Write(labor.NominalCapitalMicro);w.Write(labor.RequiredWorkMicro);
            var slices=physical.Timeline.Where(s=>s.ProductiveProjectId.HasValue&&
                physical.Ending.ProductiveInfrastructure.Projects.Any(p=>p.Id==s.ProductiveProjectId.Value&&p.LaborCapitalMoneyMicro!=0UL)).ToArray();
            w.Write(slices.Length);
            foreach(var slice in slices)
            {w.Write(slice.Worker.Value);w.Write(slice.ProductiveProjectId!.Value);w.Write(slice.StartMicro);w.Write(slice.DurationMicro);}
        }
        if(provider.NaturalCollectionCandidate)
        {
            w.Write("GA-SUEF-NATURAL-COLLECTION-V1");w.Write(physical.NaturalCollection.Count);
            foreach(var row in physical.NaturalCollection)
            {
                w.Write(row.Worker.Value);w.Write(row.Owner.Value);w.Write(row.Node.FineStrategicCellId.Value);
                w.Write(row.Commodity.Value);w.Write(row.StartMicro);w.Write(row.DurationMicro);
                w.Write(row.NaturalWholeTurnOutputMicro);Money(row.EfficiencyMicro);w.Write(row.CollectedMicro);
            }
        }
        w.Write(physical.Commands.Count);
        foreach(var step in physical.Commands)
        {w.Write(step.Owner.Value);w.Write(step.Worker.Value);w.Write(step.Origin.FineStrategicCellId.Value);w.Write(step.Target.FineStrategicCellId.Value);}
        w.Write(funding.Count);
        foreach(var order in funding)
        {
            w.Write(order.Investor.Value);w.Write(order.Target.Node.FineStrategicCellId.Value);
            w.Write((uint)order.Target.Activity);w.Write(order.Target.Mineral.HasValue);
            if(order.Target.Mineral is { } mineral)w.Write((uint)mineral);
            w.Write(order.MoneyMicro);
        }
        w.Write(workOrders.Count);
        foreach(var assignment in workOrders){w.Write(assignment.Worker.Value);w.Write(assignment.ProjectId);}
        w.Write(roads.Count);
        foreach(var order in roads)
        {
            w.Write(order.Investor.Value);w.Write(order.Edge.FineStrategicEdgeId.Value);
            w.Write(order.RiverBank?.Value??0UL);w.Write(order.MoneyMicro);
        }
        w.Write(roadWork.Count);
        foreach(var assignment in roadWork){w.Write(assignment.Worker.Value);w.Write(assignment.ProjectId);}
        // Bind canonical grouped purchases, not the arbitrary splitting
        // of an equivalent batch into UI commands.
        w.Write(growth is not null);
        if(growth is not null)w.Write(growth.InitialMoneyMicro);
        w.Write(reservations.Count);
        foreach(var row in reservations)
        {
            w.Write(row.Owner.Value);w.Write(row.PreviousPurchases);Money(row.MoneyMicro);
            w.Write(row.Parents.Count);
            foreach(var parent in row.Parents)
            {w.Write(parent.Worker.Value);w.Write(parent.Node.FineStrategicCellId.Value);}
        }
        w.Write(specialization.Rows.Count);
        foreach(var row in specialization.Rows)
        {w.Write(row.Node.FineStrategicCellId.Value);w.Write((uint)row.Occupation);w.Write(row.Item.Value);}
        w.Write(work.Count);
        foreach(var row in work)
        {w.Write(row.Owner.Value);w.Write(row.Node.FineStrategicCellId.Value);w.Write(row.StartMicro);w.Write(row.DurationMicro);}
        w.Write(market.SourceCycle);w.Write(policy.Cargo.CargoUnitCode);w.Write(policy.ExperimentalShorelineMarket);
        w.Write(policy.ReferenceAutonomyHalfEdges);w.Write((uint)policy.AutonomyLaw);w.Write(policy.PenaltyMicro);
        w.Write(policy.CongestionRelaxation);w.Write(policy.LearningRelaxation);
        w.Write(market.Receipts.Count);
        for(int i=0;i<market.Receipts.Count;i++)
        {
            var r=market.Receipts[i];var a=flow.Receipts[i];
            w.Write(r.Source.Domain.Owner.Value);w.Write(r.Source.Domain.Province.Value);w.Write(r.Source.Domain.Ordinal);
            w.Write(r.Source.Commodity.Value);w.Write(r.Target.Province.Value);w.Write(r.Target.Ordinal);
            w.Write(r.GoodsMicro);w.Write(r.CargoMicro);w.Write(r.PriceMicro);Money(r.GrossScaled);Money(r.TaxScaled);
            Money(a.FreightScaled);Money(a.TollScaled);Money(a.NetScaled);
        }
        w.Write(endpoints.Dispatches.Count);
        foreach(var d in endpoints.Dispatches)
        {w.Write(d.ReceiptOrdinal);w.Write(d.Lot.Tile.FineStrategicCellId.Value);w.Write(d.GoodsMicro);w.Write(d.CargoMicro);}
        w.Write(endpoints.Receptions.Count);
        foreach(var d in endpoints.Receptions)
        {w.Write(d.ReceiptOrdinal);w.Write(d.Member.Buyer.Value);w.Write(d.Member.Tile.FineStrategicCellId.Value);w.Write(d.GoodsMicro);w.Write(d.CargoMicro);}
        w.Write(flow.Resources.Count);
        foreach(var r in flow.Resources)
        {w.Write((byte)r.Resource.Kind);w.Write(r.Resource.Primary);w.Write(r.Resource.Secondary);w.Write(r.CargoMicro);}
        var surcharges=history.ReadExactSurcharges();w.Write(surcharges.Count);
        foreach(var r in surcharges.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary))
        {w.Write((byte)r.Key.Kind);w.Write(r.Key.Primary);w.Write(r.Key.Secondary);Money(r.Value.Forward.Exact);Money(r.Value.Reverse.Exact);}
        var residuals=history.ReadResiduals();w.Write(residuals.Count);
        foreach(var r in residuals.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary))
        {w.Write((byte)r.Key.Kind);w.Write(r.Key.Primary);w.Write(r.Key.Secondary);w.Write(r.Value);w.Write(history.References[r.Key]);}
        // Bind the native electrical reference policy and actual grid
        // settlement digest. Canonical physical hashes include the funded
        // projects and completed work even in construction-only mode.
        w.Write(energyFunding.Count);
        foreach(var order in energyFunding)
        {
            w.Write(order.Owner.Value);w.Write(order.Node?.FineStrategicCellId.Value??0UL);
            w.Write(order.Edge?.FineStrategicEdgeId.Value??0UL);w.Write(order.Family.HasValue);
            if(order.Family is { } family)w.Write((uint)family);
            w.Write(order.MoneyMicro);
        }
        w.Write(energyWork.Count);
        foreach(var order in energyWork)
        {w.Write(order.Worker.Value);w.Write(order.GeneratorId??0UL);w.Write(order.Edge?.FineStrategicEdgeId.Value??0UL);}
        w.Write(provider.ElectricalConstruction is not null);
        provider.ElectricalConstruction?.WriteIdentity(w);
        w.Write(provider.ElectricalProductivityBonusMicro??0U);
        w.Write(provider.ElectricalFuel is not null);provider.ElectricalFuel?.WriteIdentity(w);
        w.Write(provider.ElectricalCooling is not null);provider.ElectricalCooling?.WriteIdentity(w);
        w.Write(provider.ElectricalMaintenance is not null);provider.ElectricalMaintenance?.WriteIdentity(w);
        w.Write(grid is not null);
        if(grid is not null){var evidence=grid.Digest();w.Write(evidence.Length);w.Write(evidence);}
        SuefIndustrialOrderEncoding.Write(w,factories,factoryWork);
        w.Write(provider.IndustrialConstructionRate??0UL);
        w.Write(provider.IndustrialMaintenance is not null);
        if(provider.IndustrialMaintenance is { } industrial)
        {
            w.Write(industrial.Coefficients.Count);
            foreach(var row in industrial.Coefficients)
            {w.Write((uint)row.Family);w.Write(row.Item.Value);w.Write(row.MicroGoodsPerWholeCapital);}
        }
        w.Write(provider.IndustrialEffects is not null);
        provider.IndustrialEffects?.WriteIdentity(w);
        w.Write(consequences.Credits.Count);
        foreach(var r in consequences.Credits.OrderBy(p=>p.Key.Value)){w.Write(r.Key.Value);Money(r.Value);}
        w.Flush();return Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
    }
}
