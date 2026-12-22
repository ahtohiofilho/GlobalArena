using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Opening-only composition. Reuse one prepared ground inventory and
// aquatic provider for the whole roster. Terminal eligibility remains
// explicit; knowledge and natural access alone never grant service.
internal sealed class SuefRecomposedLogisticsOpeningProvider
{
    private readonly SuefPreparedFaultWorld _world;
    private readonly SuefNaturalOpeningPolicy _policy;
    private readonly SuefRecomposedGroundCoastProvider _ground;
    private readonly SuefKnownAquaticAdmission _aquatic;
    private readonly ILookup<StrategicCellId,SuefTierAquaticQuoteLab.Bank> _banks;
    private readonly HashSet<FoundationAquaticBankAccess> _bankKeys;
    internal RuntimeWorldBinding Binding=>_ground.Binding;

    internal sealed record Capture(SuefAquaticResourceScope.Shared Shared,
        IReadOnlyDictionary<CivilizationId,SuefFrozenLandFreight> Land);

    internal SuefRecomposedLogisticsOpeningProvider(SuefPreparedFaultConsumers consumers,SuefNaturalOpeningPolicy policy,
        SuefRecomposedGroundCoastProvider? ground=null)
    {
        _world=consumers.World;_policy=policy;_ground=ground??consumers.CreateGroundCoast();
        if(_ground.Binding!=RuntimeWorldBinding.FromRecomposedSuef(_world))
            throw new ArgumentException("Foreign natural ground provider.");
        _financeable=_ground.Stock.Where(r=>r.NaturalConstructionCostMoneyMicro is >0UL).Select(r=>r.Edge).ToHashSet();
        _aquatic=consumers.CreateAquaticAdmission();_banks=consumers.Aquatic.Banks.ToLookup(b=>b.Cell);
        _bankKeys=consumers.Aquatic.Banks.Select(b=>new FoundationAquaticBankAccess(b.Cell,
            FoundationAquaticLocation.River(b.Edge))).ToHashSet();
    }

    internal bool HasFinanceableEdge(PhysicalTacticalEdgeId edge)=>_financeable.Contains(edge);
    private readonly HashSet<PhysicalTacticalEdgeId> _financeable;

    internal bool HasNavigableRiverBank(PhysicalTacticalEdgeId edge,StrategicCellId bank)
        =>edge.FineGoldbergParameters==_world.Topology.Parameters&&_financeable.Contains(edge)&&
            _bankKeys.Contains(new(bank,FoundationAquaticLocation.River(edge.FineStrategicEdgeId)));

    // Detached scenario only. The surviving capital and closed work
    // supplied here are hypothetical evidence, not a canonical debit or
    // title transfer. Derive every natural quote from this prepared world.
    internal (SuefFrozenLandFreight Land,SuefAquaticResourceScope Scope) CaptureKnownRights(
        SuefRevealedTerritorySnapshot revealed,CivilizationId seller,ulong openingTurn,ulong? priorTurn,
        IEnumerable<FoundationPriorNodeWork>? work,
        IReadOnlyDictionary<PhysicalTacticalEdgeId,(CivilizationId Owner,ulong Money)> active,
        IReadOnlyDictionary<FoundationAquaticBankAccess,(CivilizationId Owner,ulong Money)> activeBanks,
        IReadOnlyDictionary<(CivilizationId Owner,CivilizationId Seller),ulong> terminalRates,
        IReadOnlyDictionary<(CivilizationId Owner,CivilizationId Seller),ulong> groundRates)
    {
        ArgumentNullException.ThrowIfNull(revealed);
        if(!revealed.BelongsToFault(_world))throw new ArgumentException("Foreign prepared territory.");
        if(active.Any(p=>!p.Value.Owner.IsValid||p.Value.Money==0UL)||
            activeBanks.Any(p=>!p.Value.Owner.IsValid||p.Value.Money==0UL||!_bankKeys.Contains(p.Key))||
            terminalRates.Concat(groundRates).Any(p=>!p.Key.Owner.IsValid||!p.Key.Seller.IsValid||
                p.Key.Owner==p.Key.Seller||p.Value==0UL))
            throw new ArgumentException("Invalid detached capital or directional service grant.");
        foreach(var edge in active.Keys)
            _=_ground.NaturalStock(edge); // reject foreign/nonasset edge
        var local=_ground.CaptureKnown(revealed,seller,active,groundRates);
        var territory=new SuefCivilizationTerritorySnapshot(seller,revealed);
        var builtOwners=terminalRates.Keys.Where(k=>k.Seller==seller).Select(k=>k.Owner).Append(seller);
        var prior=new SuefPriorAquaticWork(_aquatic,seller,openingTurn,priorTurn,work,new[]{seller},builtOwners);
        var banks=new SuefRiverBankInventory(_aquatic,local.Land.KnownLand
            .SelectMany(t=>_banks[t.FineStrategicCellId]).Select(b=>
            {
                var access=new FoundationAquaticBankAccess(b.Cell,FoundationAquaticLocation.River(b.Edge));
                var quote=new FoundationAquaticPortQuote(access,b.Rate,_policy.Construction.CoastBaseCostMoneyMicro,_policy.CoastCargo);
                return activeBanks.TryGetValue(access,out var capital)?
                    new SuefRiverBankStock(new(quote,PhysicalTransportOwnershipKind.Owned,capital.Owner,capital.Money),
                        terminalRates.GetValueOrDefault((capital.Owner,seller))):
                    new SuefRiverBankStock(new(quote,PhysicalTransportOwnershipKind.NoInfrastructure));
            }));
        var assets=new Dictionary<PhysicalTacticalEdgeId,PhysicalTransportEdgeRuntimeRecord>();
        var stock=new List<SuefAquaticTerminalStock>();
        foreach(var coast in local.Coasts)
        {
            var row=_ground.NaturalStock(coast.Edge);
            if(active.TryGetValue(coast.Edge,out var capital))
                row=row with { OwnershipKind=PhysicalTransportOwnershipKind.Owned,
                    InfrastructureOwner=capital.Owner,CommittedInvestmentMoneyMicro=capital.Money,
                    ExternalTariffMicroPerWholeCargoUnit=terminalRates.GetValueOrDefault((capital.Owner,seller)) };
            assets.Add(coast.Edge,row);
            stock.Add(new(coast.Quote,row.OwnershipKind,row.InfrastructureOwner,row.CommittedInvestmentMoneyMicro.GetValueOrDefault()));
        }
        var scope=prior.CapturePaidAquaticScope(territory,stock,null,banks,_policy.Sensitivity,
            _policy.RiverReferenceFlow,_policy.RiverReferenceCargo,_policy.SeaLearningCargo,
            includeCoastalScales:true,boundCoastalAssets:assets);
        return (local.Land,scope);
    }

    // Actual revision-zero session capture: no caller-supplied knowledge,
    // capital, work evidence or terminal licenses. A beach can serve as
    // a stop, but no natural boarding without an actual preceding close.
    internal Capture CaptureSessionOpening(WorldState.SuefGenesisExploration session)
        =>CaptureSession(session,false,null);

    // Only the physical calendar calls this for its verified private
    // ending. Pending journeys are not new territory or port authority.
    internal Capture CaptureCalendarEnding(WorldState.SuefGenesisExploration session,
        SuefRecomposedFirstPublication? previous=null)
        =>CaptureSession(session,true,previous);

    private Capture CaptureSession(WorldState.SuefGenesisExploration session,bool allowPending,
        SuefRecomposedFirstPublication? previous)
    {
        ArgumentNullException.ThrowIfNull(session);
        var state=session.Current;
        if(state.WorldBinding!=Binding||(state.Revision==0UL)!=(previous is null)||
            (previous is not null&&(previous.State.WorldBinding!=Binding||
                previous.State.Revision!=state.Revision||
                previous.State.SuefEconomicCloseDigest!=state.SuefEconomicCloseDigest||
                previous.State.Treasury.LastSettledEconomicCycleOrdinal!=state.Treasury.LastSettledEconomicCycleOrdinal))||
            (!allowPending&&state.EdgeTravels.IsInitialized)||state.Transport.IsInitialized)
            throw new ArgumentException("Require matching recomposed session and preceding close.");
        var land=new Dictionary<CivilizationId,SuefFrozenLandFreight>();
        var scopes=new Dictionary<CivilizationId,SuefAquaticResourceScope>();
        // Same native settlement boundary: newly commissioned services
        // are available to the closing market. Material loss applies to
        // opening stock only and affects the following market.
        var active=new Dictionary<PhysicalTacticalEdgeId,(CivilizationId Owner,ulong Money)>();
        var banks=new Dictionary<FoundationAquaticBankAccess,(CivilizationId Owner,ulong Money)>();
        foreach(var group in state.Constructions.Projects.Where(p=>p.IsActivated)
            .GroupBy(p=>(p.Edge,p.SuefRiverBank,p.Investor)))
        {
            var key=group.Key;
            if(key.SuefRiverBank is { } bank&&!HasNavigableRiverBank(key.Edge,bank)||
                !HasFinanceableEdge(key.Edge))
                throw new InvalidOperationException("Foreign commissioned logistics asset.");
            var money=SuefCapitalRead.Surviving(state,new(key.Investor,null,key.Edge,key.SuefRiverBank),
                group.Aggregate(0UL,(sum,p)=>checked(sum+p.FundedMoneyMicro)));
            if(money==0UL)continue;
            if(key.SuefRiverBank is { } at)
                banks.Add(new(at,FoundationAquaticLocation.River(key.Edge.FineStrategicEdgeId)),(key.Investor,money));
            else active.Add(key.Edge,(key.Investor,money));
        }
        var rates=new Dictionary<(CivilizationId Owner,CivilizationId Seller),ulong>();
        foreach(var owner in state.Civilizations.Civilizations)
        {
            var local=CaptureKnownRights(session.Knowledge(owner),owner,checked(state.Revision+1UL),
                previous?.Close.Economic.Ordinal,previous?.Close.ClosedWork,active,banks,rates,rates);
            land.Add(owner,local.Land);scopes.Add(owner,local.Scope);
        }
        if(!ReferenceEquals(state,session.Current))throw new InvalidOperationException("Session changed during capture.");
        return new(new SuefAquaticResourceScope.Shared(scopes,land,_policy.Sensitivity.GroundMicro),
            new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,SuefFrozenLandFreight>(land));
    }

    internal Capture CaptureOpening(WorldState state,
        IReadOnlyDictionary<CivilizationId,IReadOnlySet<FoundationAquaticBankAccess>> eligible)
    {
        ArgumentNullException.ThrowIfNull(state);ArgumentNullException.ThrowIfNull(eligible);
        if(state.WorldBinding!=Binding||state.Revision!=0UL||state.SuefExploration is null||
            state.Treasury.IsInitialized||state.Transport.IsInitialized||
            !eligible.Keys.ToHashSet().SetEquals(state.Civilizations.Civilizations))
            throw new ArgumentException("Require exact recomposed opening and explicit complete seller roster.");
        var land=new Dictionary<CivilizationId,SuefFrozenLandFreight>();
        var scopes=new Dictionary<CivilizationId,SuefAquaticResourceScope>();
        foreach(var owner in state.Civilizations.Civilizations)
        {
            var territory=SuefRevealedTerritorySnapshot.FromPreparedFault(_world,state.SuefExploration.KnownByOwner(owner));
            var local=_ground.CaptureKnown(territory,owner);
            land.Add(owner,local.Land);
            var candidates=local.Coasts.Select(c=>c.Quote).Concat(local.Land.KnownLand
                .SelectMany(t=>_banks[t.FineStrategicCellId])
                .Select(b=>new FoundationAquaticPortQuote(new(b.Cell,FoundationAquaticLocation.River(b.Edge)),
                    b.Rate,_policy.Construction.CoastBaseCostMoneyMicro,_policy.CoastCargo)));
            var allowed=eligible[owner]??throw new ArgumentException("Explicit terminal set required.");
            var services=_aquatic.CaptureTerritory(territory,candidates.Where(p=>allowed.Contains(p.Access)));
            if(!allowed.SetEquals(services.Ports.Select(p=>p.Access)))
                throw new ArgumentException("Requested terminal outside known natural geography.");
            scopes.Add(owner,new(_aquatic.WaterFreight,services.Ports,services.Links,_policy.Sensitivity,
                _policy.RiverReferenceFlow,_policy.RiverReferenceCargo,_policy.SeaLearningCargo,seller:owner));
        }
        return new(new SuefAquaticResourceScope.Shared(scopes,land,_policy.Sensitivity.GroundMicro),
            new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,SuefFrozenLandFreight>(land));
    }
}
