using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Opt-in single-human civilian session. No alternate state ledger, AI
// speculation, market preview, occupation conversion or military orders.
// The caller sees only its scoped view; Current belongs to this boundary.
internal sealed class SuefProvincePlayerSession : ISuefCivilianPlayerSession
{
    private SuefProvinceStationaryPublication _current=null!;
    // A real revision-zero opening has no previous market, finance or
    // congestion receipt. Keep the native genesis until the first close.
    private sealed record GenesisOpening(WorldState.SuefGenesisExploration Source,
        SuefPhysicalCalendarPolicy Time,SuefRecomposedCalendarProvider Provider,
        FoundationAuthoritativeEconomicSettlementPolicy Settlement,SuefEconomicCyclePolicy Policy,
        long Budget,WorldStateHash Hash);
    private GenesisOpening? _genesis;
    // Session-local persistent command intent. Every close still submits
    // concrete native work; the canonical project remains the authority.
    private Dictionary<PhysicalWorkerId,ulong> _productiveOrders=new();
    // Accepted player intent, not an extra economic ledger. Completing
    // a first cultivation schedules an ordinary validated Produce order
    // at the next opening. Never add output to the construction close.
    private readonly bool _autoCultivationProduction;
    private Dictionary<PhysicalWorkerId,SuefWorkerContextChoice> _productionFollowups=new();
    // Temporary contextual construction remembers the previous admitted
    // production, bound to the exact project ID and original tile.
    private sealed record ProductionResume(SuefWorkerContextChoice Produce,ulong Project,bool Road);
    private Dictionary<PhysicalWorkerId,ProductionResume> _constructionResume=new();
    internal SuefWorkerContextChoice? PendingProductionFollowup(PhysicalWorkerId worker)
        =>_productionFollowups.GetValueOrDefault(worker);
    internal SuefWorkerContextChoice? PendingCultivationProduction(PhysicalWorkerId worker)
        =>PendingProductionFollowup(worker);

    private Dictionary<PhysicalWorkerId,ProductionResume> ConstructionResumes(
        SuefProvinceStationaryPublication opening,SuefProvinceStationaryPublication next,
        IReadOnlySet<PhysicalWorkerId> replaced,Dictionary<PhysicalWorkerId,ulong> productive,
        Dictionary<PhysicalWorkerId,ulong> roads,Dictionary<PhysicalWorkerId,SuefWorkerContextChoice> followups,
        IReadOnlyList<SuefWorkerContextChoice>? choices=null)
    {
        var remaining=new Dictionary<PhysicalWorkerId,ProductionResume>();
        if(!_autoCultivationProduction)return remaining;
        var candidates=_constructionResume.Where(p=>!replaced.Contains(p.Key)).ToDictionary(p=>p.Key,p=>p.Value);
        foreach(var choice in choices??Array.Empty<SuefWorkerContextChoice>())
        {
            bool road=choice.Action is SuefWorkerContextAction.BuildRoad or SuefWorkerContextAction.ContinueRoad;
            if(!road&&choice.Action is not (SuefWorkerContextAction.Upgrade or SuefWorkerContextAction.ContinueConstruction))continue;
            // A new project has one reservation at the selected site.
            // Continuation already carries the authoritative project ID.
            ulong? id=choice.ProjectId;
            if(!id.HasValue)
                id=road?next.State.Constructions.Projects.SingleOrDefault(p=>p.Edge==choice.RoadEdge&&
                        !p.SuefRiverBank.HasValue&&p.Investor==Owner&&
                        !opening.State.Constructions.Projects.Any(old=>old.Id==p.Id))?.Id:
                    next.State.ProductiveInfrastructure.Projects.SingleOrDefault(p=>p.Target==choice.Target&&
                        p.Investor==Owner&&!opening.State.ProductiveInfrastructure.Projects.Any(old=>old.Id==p.Id))?.Id;
            if(!id.HasValue)continue;
            if(_constructionResume.TryGetValue(choice.Worker,out var prior)&&prior.Project==id.Value&&prior.Road==road)
            {candidates[choice.Worker]=prior;continue;}
            var worker=opening.State.Workers.Workers.Single(w=>w.Id==choice.Worker);
            if(worker.Activity!=PhysicalWorkerActivity.Producing)continue;
            var produce=opening.WorkerContextChoices(Owner,choice.Worker).SingleOrDefault(c=>
                c.Action==SuefWorkerContextAction.Produce&&c.Occupation==worker.Occupation&&c.Commodity==worker.Commodity);
            if(produce is not null)candidates[choice.Worker]=new(produce,id.Value,road);
        }
        foreach(var pair in candidates.OrderBy(p=>p.Key.Value))
        {
            var resume=pair.Value;
            var active=resume.Road?roads:productive;
            if(active.TryGetValue(pair.Key,out var project)&&project==resume.Project)
            {remaining.Add(pair.Key,resume);continue;}
            bool commissioned=resume.Road?
                next.State.Constructions.Projects.Any(p=>p.Id==resume.Project&&p.Investor==Owner&&p.IsComplete&&p.IsActivated):
                next.State.ProductiveInfrastructure.Projects.Any(p=>p.Id==resume.Project&&p.Investor==Owner&&p.IsComplete&&p.IsActivated);
            if(commissioned&&next.WorkerContextChoices(Owner,pair.Key).Contains(resume.Produce))
                followups[pair.Key]=resume.Produce;
        }
        return remaining;
    }

    private SuefWorkerContextChoice[] AutomaticProductionChoices(SuefProvinceStationaryPublication opening,
        IReadOnlySet<PhysicalWorkerId> replaced,IReadOnlyList<SuefWorkerContextChoice>? explicitChoices=null)
        =>_productionFollowups.Values.Where(c=>!replaced.Contains(c.Worker)&&
            opening.WorkerContextChoices(Owner,c.Worker).Contains(c)&&
            !(explicitChoices??Array.Empty<SuefWorkerContextChoice>()).Any(e=>
                e.Action==SuefWorkerContextAction.Produce&&e.Target.Node==c.Target.Node&&
                (e.Occupation!=c.Occupation||e.Commodity!=c.Commodity)))
            .OrderBy(c=>c.Worker.Value).ToArray();

    private Dictionary<PhysicalWorkerId,SuefWorkerContextChoice> CompletedCultivations(WorldState beginning,
        SuefProvinceStationaryPublication next,IReadOnlySet<PhysicalWorkerId> replaced,
        IReadOnlyList<SuefWorkerContextChoice>? newChoices=null)
    {
        var result=new Dictionary<PhysicalWorkerId,SuefWorkerContextChoice>();
        if(!_autoCultivationProduction)return result;
        var targets=new Dictionary<PhysicalWorkerId,FoundationProductiveTarget>();
        foreach(var pair in _productiveOrders.Where(p=>!replaced.Contains(p.Key)))
        {
            var project=beginning.ProductiveInfrastructure.Projects.SingleOrDefault(p=>p.Id==pair.Value);
            if(project is not null)targets.Add(pair.Key,project.Target);
        }
        foreach(var choice in newChoices??Array.Empty<SuefWorkerContextChoice>())
            if(choice.Action is SuefWorkerContextAction.Cultivate or SuefWorkerContextAction.ContinueConstruction)
                targets[choice.Worker]=choice.Target;
        foreach(var pair in targets.OrderBy(p=>p.Key.Value))
        {
            var target=pair.Value;
            if(target.Activity!=FoundationProductiveActivity.Agriculture||
                beginning.ProductiveInfrastructure.Projects.Any(p=>p.Target==target&&p.IsActivated)||
                !next.State.ProductiveInfrastructure.Projects.Any(p=>p.Target==target&&p.Investor==Owner&&p.IsActivated))continue;
            // Reuse the existing viable, owned, compatible local choice.
            // A completed asset with no legal production order stays idle.
            var produce=next.WorkerContextChoices(Owner,pair.Key).SingleOrDefault(c=>
                c.Action==SuefWorkerContextAction.Produce&&c.Target==target);
            if(produce is not null)result.Add(pair.Key,produce);
        }
        return result;
    }
    private Dictionary<PhysicalWorkerId,ulong> _roadOrders=new();
    internal ulong? ActiveRoadOrder(PhysicalWorkerId worker)
        =>_roadOrders.TryGetValue(worker,out var project)?project:null;
    private FoundationConstructionWorkerAssignment[] ContinuingRoads(IReadOnlySet<PhysicalWorkerId> replaced)
        =>_roadOrders.Where(p=>!replaced.Contains(p.Key)).OrderBy(p=>p.Key.Value)
            .Select(p=>new FoundationConstructionWorkerAssignment(p.Key,p.Value)).ToArray();

    private Dictionary<PhysicalWorkerId,ulong> RemainingRoadOrders(SuefProvinceStationaryPublication next,
        IReadOnlySet<PhysicalWorkerId> replaced,IReadOnlyList<SuefWorkerContextChoice>? newChoices=null)
    {
        var orders=_roadOrders.Where(p=>!replaced.Contains(p.Key)).ToDictionary(p=>p.Key,p=>p.Value);
        foreach(var choice in newChoices??Array.Empty<SuefWorkerContextChoice>())
        {
            if(choice.RoadEdge is not { } edge)continue;
            var pending=next.State.Constructions.Projects.SingleOrDefault(p=>
                p.Edge==edge&&!p.SuefRiverBank.HasValue&&p.Investor==Owner&&!p.IsActivated&&!p.IsComplete);
            if(pending is not null)orders[choice.Worker]=pending.Id;
        }
        if(orders.Count==0)return orders;
        var projects=next.State.Constructions.Projects.Where(p=>!p.IsActivated&&!p.IsComplete&&p.Investor==Owner)
            .ToDictionary(p=>p.Id);
        var workers=next.State.Workers.Workers.Where(w=>w.Owner==Owner&&w.Activity is PhysicalWorkerActivity.Other or PhysicalWorkerActivity.Producing)
            .ToDictionary(w=>w.Id);
        var fork=next.Fork();
        return orders.Where(p=>projects.TryGetValue(p.Value,out var project)&&workers.TryGetValue(p.Key,out var worker)&&
            worker.TacticalTileId is { } node&&!next.State.EdgeTravels.Pending.Any(t=>t.Worker==p.Key)&&
            fork.IsKnownConstructionSite(Owner,project.Edge,node,project.SuefRiverBank))
            .ToDictionary(p=>p.Key,p=>p.Value);
    }
    internal ulong? ActiveProductiveOrder(PhysicalWorkerId worker)
        =>_productiveOrders.TryGetValue(worker,out var project)?project:null;

    private FoundationProductiveWorkerAssignment[] Continuing(IReadOnlySet<PhysicalWorkerId> replaced)
        =>_productiveOrders.Where(p=>!replaced.Contains(p.Key)).OrderBy(p=>p.Key.Value)
            .Select(p=>new FoundationProductiveWorkerAssignment(p.Key,p.Value)).ToArray();

    private Dictionary<PhysicalWorkerId,ulong> RemainingOrders(SuefProvinceStationaryPublication next,
        IReadOnlySet<PhysicalWorkerId> replaced,IReadOnlyList<SuefWorkerContextChoice>? newChoices=null)
    {
        var orders=_productiveOrders.Where(p=>!replaced.Contains(p.Key)).ToDictionary(p=>p.Key,p=>p.Value);
        foreach(var choice in newChoices??Array.Empty<SuefWorkerContextChoice>())
        {
            if(choice.RoadEdge.HasValue||choice.Action==SuefWorkerContextAction.Produce)continue;
            var pending=next.State.ProductiveInfrastructure.Projects.SingleOrDefault(p=>
                p.Target==choice.Target&&p.Investor==Owner&&!p.IsActivated&&!p.IsComplete);
            if(pending is not null)orders[choice.Worker]=pending.Id;
        }
        if(orders.Count==0)return orders;
        var projects=next.State.ProductiveInfrastructure.Projects.Where(p=>!p.IsActivated&&!p.IsComplete&&p.Investor==Owner)
            .ToDictionary(p=>p.Id);
        var workers=next.State.Workers.Workers.Where(w=>w.Owner==Owner&&w.Activity is PhysicalWorkerActivity.Other or PhysicalWorkerActivity.Producing)
            .ToDictionary(w=>w.Id);
        return orders.Where(p=>projects.TryGetValue(p.Value,out var project)&&workers.TryGetValue(p.Key,out var worker)&&
            worker.TacticalTileId==project.Target.Node&&!next.State.EdgeTravels.Pending.Any(t=>t.Worker==p.Key))
            .ToDictionary(p=>p.Key,p=>p.Value);
    }
    private WorldStateHash OpeningHash=>_genesis?.Hash??_current.Hash;
    private SuefRecomposedPlayerView? _cached;
    private SuefPlayerCartography? _cartography;
    private SuefPlayerMap? _map;
    private WorldStateHash? _mapOpening;
    private long _mapCutoff;
    public CivilizationId Owner {get;}
    public SuefCivilianSessionCapabilities Capabilities {get;}=new(false,false,false);
    internal SuefProvincePlayerSession(SuefProvinceStationaryPublication opening,CivilizationId owner,bool autoCultivationProduction=false)
    {
        _autoCultivationProduction=autoCultivationProduction;
        ArgumentNullException.ThrowIfNull(opening);
        if(!opening.State.Civilizations.Civilizations.Contains(owner)||opening.State.Revision==0UL)
            throw new ArgumentException("Require an accepted provincial opening and a roster owner.");
        _current=opening;Owner=owner;
    }

    internal SuefProvincePlayerSession(WorldState.SuefGenesisExploration source,
        SuefPhysicalCalendarPolicy time,SuefRecomposedCalendarProvider provider,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy policy,
        long budget,CivilizationId owner,bool autoCultivationProduction=false)
    {
        _autoCultivationProduction=autoCultivationProduction;
        if(source.Current.Revision!=0UL||source.Current.WorldBinding!=provider.Binding||
            !source.Current.Civilizations.Civilizations.Contains(owner)||!provider.ExplicitProductionAdmission||
            !policy.ExactCivilianMarket||budget<0)
            throw new ArgumentException("Require bound explicit civilian genesis.");
        Owner=owner;
        _genesis=new(source,time,provider,settlement,policy,budget,new CanonicalWorldStateHasher().Compute(source.Current));
    }

    private SuefRecomposedPlayerView ReadGenesis(GenesisOpening genesis)
    {
        var state=genesis.Source.Current;
        var world=genesis.Provider.World;
        var visibility=SuefVisibilitySnapshot.BuildRecomposedGenesis(state,world).For(Owner);
        var presence=SuefProvincePresenceHistory.Begin(world,state);
        var learned=presence is null?SuefLearnedProvinceNames.Empty:
            SuefLearnedProvinceNames.Empty.Observe(presence.Assignment,
                visibility.KnownByScouts.Concat(visibility.Visible).Distinct().Select(t=>(Owner,presence.ProvinceOf(t))));
        return SuefRecomposedFirstPublication.ReadPlayerCore(state,genesis.Hash,genesis.Provider,Owner,visibility,
            presence,learned,null,_=>Array.Empty<SuefProvincialSale>());
    }

    private SuefRecomposedPlayerView PublishGenesis(GenesisOpening genesis,IReadOnlyList<SuefFounderStep> moves,
        IReadOnlyList<PhysicalWorkerId>? cultivate=null,SuefWorkerContextChoice? choice=null)
    {
        var beginning=genesis.Source.Current;
        var next=SuefProvinceStationaryPublication.Publish(genesis.Source,genesis.Time,genesis.Provider,
            genesis.Settlement,genesis.Policy,genesis.Budget,moves,hybridRegional:true,laborCultivation:cultivate);
        if(!ReferenceEquals(_genesis,genesis)||next.State.Revision!=1UL)
            throw new InvalidOperationException("Require exactly the first accepted close.");
        var view=next.ReadPlayer(Owner);
        var orders=RemainingOrders(next,new HashSet<PhysicalWorkerId>(),choice is null?null:new[]{choice});
        var automatic=CompletedCultivations(beginning,next,new HashSet<PhysicalWorkerId>(),choice is null?null:new[]{choice});
        _current=next;_genesis=null;_cached=view;_map=null;_productiveOrders=orders;_productionFollowups=automatic;
        return view;
    }

    public SuefRecomposedPlayerView Read()
    {
        using var phase=FoundationTurnProfiler.Measure("province.player.read");
        return _cached??= _genesis is { } genesis?ReadGenesis(genesis):_current.ReadPlayer(Owner);
    }
    public SuefPlayerMap Map(long riverCutoffRaw)
    {
        using var phase=FoundationTurnProfiler.Measure("province.player.map");
        if(_map is null||_mapOpening!=OpeningHash||_mapCutoff!=riverCutoffRaw)
        {
            _cartography??=_genesis is { } g?new SuefPlayerCartography(g.Provider.World):_current.CreatePlayerCartography();
            _map=_genesis is not null?_cartography.Project(Read().Snapshot,riverCutoffRaw):
                _cartography.ProjectProvincial(_current,Owner,riverCutoffRaw);
            _mapOpening=OpeningHash;
            _mapCutoff=riverCutoffRaw;
        }
        return _map;
    }

    // Unsupported read commands are explicit; never substitute unrestricted geography
    // or an empty list that could be mistaken for a completed economic review.
    public SuefPlayerMap ReviewGeography(long riverCutoffRaw)
        =>throw new NotSupportedException("Geography review is not enabled in the provincial civilian host.");
    public IReadOnlyList<SuefTileConversionNomination> ConversionChoices(PhysicalWorkerId worker)
        =>throw new NotSupportedException("Collective conversion is not enabled in the provincial civilian host.");

    private void RequireOpening(WorldStateHash expected)
    {
        if(expected!=OpeningHash)throw new InvalidOperationException("Stale provincial player opening.");
    }

    public IReadOnlyList<PhysicalTacticalTileId> MoveChoices(PhysicalWorkerId worker)
    {
        using var phase=FoundationTurnProfiler.Measure("province.player.move_choices");
        return _genesis is { } g?SuefRecomposedFirstPublication.ReadPlayerMoveChoicesCore(g.Source,Owner,worker):_current.ReadPlayerMoveChoices(Owner,worker);
    }
    // The viewer can inspect only its own accepted close, not a foreign
    // treasury, private state, or a hypothetical future turn.
    internal SuefOwnCloseReport? ReadOwnCloseReport()
        =>_genesis is not null?null:SuefOwnEconomicReading.Report(_current,Owner);

    internal SuefOwnCloseEvidence? ReadOwnCloseEvidence()
        =>_genesis is not null?null:SuefOwnEconomicReading.Close(_current,Owner);

    // Actual settled dispatch quantities, not production estimates or
    // foreign market volumes. Genesis has no accepted receipts.
    internal System.Numerics.BigInteger ReadOwnSoldGoods(CommodityId commodity)
        =>_genesis is not null?System.Numerics.BigInteger.Zero:
            _current.Finance.Producers.Where(r=>r.Dispatch.Lot.Owner==Owner&&r.Dispatch.Lot.Commodity==commodity)
                .Aggregate(System.Numerics.BigInteger.Zero,(sum,r)=>sum+r.Dispatch.GoodsMicro);

    internal SuefOwnNutritionEvidence? ReadOwnNutritionEvidence(PhysicalWorkerId worker)
        =>_genesis is not null?null:SuefOwnEconomicReading.Nutrition(_current,Owner,worker);

    private WorldState? _primaryTerrainOpening;
    private HashSet<PhysicalTacticalTileId> _primaryTerrainKnown=new();
    // Natural geography is independent of worker selection and occupation.
    // Rebuild the disclosure index once per accepted opening, lazily, not
    // once for every mouse motion or visible tile.
    internal SuefPrimaryProspect? ReadPrimaryTerrain(PhysicalTacticalTileId tile)
    {
        var opening=_genesis?.Source.Current??_current.State;
        if(!ReferenceEquals(_primaryTerrainOpening,opening))
        {
            _primaryTerrainKnown=opening.SuefExploration!.KnownByOwner(Owner).ToHashSet();
            _primaryTerrainOpening=opening;
        }
        if(!_primaryTerrainKnown.Contains(tile))return null;
        return _genesis is { } g?SuefPrimaryProspecting.ReadSite(g.Provider.Primary,tile):
            _current.ReadNaturalPrimarySite(tile);
    }

    internal IReadOnlyList<SuefPrimaryProspect> ReadPrimaryProspects(PhysicalWorkerId worker)
    {
        if(_genesis is not { } g)return _current.ReadPrimaryProspects(Owner,worker);
        if(!g.Source.Current.Workers.Workers.Any(w=>w.Owner==Owner&&w.Id==worker))
            return Array.Empty<SuefPrimaryProspect>();
        return SuefPrimaryProspecting.Read(g.Source.Current,g.Provider.Primary,Owner,worker,MoveChoices(worker));
    }

    internal bool RootMaintenanceEnabled=>_genesis is { } root?root.Provider.RootMaintenanceExperiment:_current.RootMaintenanceEnabled;
    internal ulong WorkerBasketMicro=>_genesis is { } g?g.Settlement.Demand.Commodities.Aggregate(0UL,(sum,i)=>checked(sum+g.Settlement.Demand.IntensityMicroPerWorker(FoundationPhysicalDemandProfile.AgricultureProduction,i))):_current.WorkerBasketMicro;

    internal bool ContinuousTerritorialEnabled=>_genesis is { } g?
        g.Provider.ContinuousTerritorialExperiment:_current.ContinuousTerritorialEnabled;
    internal bool HumanConditionInertiaEnabled=>_genesis is { } g?
        g.Provider.HumanConditionInertia is not null:_current.HumanConditionInertiaEnabled;

    // Read the accepted opening only. Pending host work/followups can
    // change the counterfactual, so do not present a quote for those sites.
    private bool CanReadDecisionSignals(PhysicalWorkerId worker)
    {
        if(_genesis is not null||!ContinuousTerritorialEnabled)return false;
        var person=_current.State.Workers.Workers.SingleOrDefault(w=>w.Owner==Owner&&w.Id==worker);
        if(person?.TacticalTileId is not { } node)return false;
        return !_current.State.Workers.Workers.Where(w=>w.Owner==Owner&&w.TacticalTileId==node)
            .Any(w=>_productiveOrders.ContainsKey(w.Id)||_roadOrders.ContainsKey(w.Id)||
                _productionFollowups.ContainsKey(w.Id)||_constructionResume.ContainsKey(w.Id));
    }
    internal SuefLocalMarginalProduction.Reading? ReadLocalProduction(SuefWorkerContextChoice choice)
    {
        if(choice.Action!=SuefWorkerContextAction.Produce||!CanReadDecisionSignals(choice.Worker))return null;
        try{return _current.ReadLocalProduction(Owner,choice);}
        catch(ArgumentException){return null;} // outside frozen local qualification
    }
    internal SuefLocalMarginalProduction.InvestmentReading? ReadLocalInvestment(SuefWorkerContextChoice choice)
    {
        if(choice.Action!=SuefWorkerContextAction.Upgrade||!CanReadDecisionSignals(choice.Worker))return null;
        try{return _current.ReadLocalInvestment(Owner,choice);}
        catch(ArgumentException){return null;} // outside frozen local qualification
    }
    internal SuefSpatialDevelopmentSignals.Reading? ReadSpatialDevelopment(PhysicalWorkerId worker)
        =>_genesis is not null||!ContinuousTerritorialEnabled?null:_current.ReadSpatialDevelopment(Owner,worker);

    internal IReadOnlyList<SuefWorkerContextChoice> WorkerContextChoices(PhysicalWorkerId worker)
        =>_genesis is { } g?SuefWorkerContextChoices.Read(g.Source.Current,g.Provider,
            g.Provider.OpeningSpecialization(g.Source.Current),Owner,worker):_current.WorkerContextChoices(Owner,worker);

    internal void ValidateWorkerContext(WorldStateHash expected,SuefWorkerContextChoice choice)
    {
        RequireOpening(expected);
        ArgumentNullException.ThrowIfNull(choice);
        if(!choice.Affordable||!WorkerContextChoices(choice.Worker).Contains(choice))
            throw new ArgumentException("Require current affordable owned worker context choice.");
    }

    internal SuefRecomposedPlayerView SubmitWorkerContext(WorldStateHash expected,SuefWorkerContextChoice choice)
        =>SubmitWorkerContexts(expected,new[]{choice});

    internal SuefRecomposedPlayerView SubmitWorkerContexts(WorldStateHash expected,
        IReadOnlyList<SuefWorkerContextChoice> choices,IReadOnlyList<SuefFounderStep>? moves=null,ulong purchases=0UL)
    {
        RequireOpening(expected);
        ArgumentNullException.ThrowIfNull(choices);
        var intents=choices.ToArray();
        var steps=moves?.ToArray()??Array.Empty<SuefFounderStep>();
        var replaced=intents.Select(c=>c?.Worker??throw new ArgumentException("Missing worker intent."))
            .Concat(steps.Select(s=>s.Worker)).ToArray();
        if(replaced.Distinct().Count()!=replaced.Length)
            throw new ArgumentException("Require one new intent per worker.");
        if(_genesis is { } genesis)
        {
            if(purchases!=0UL||intents.Length>1||intents.Any(c=>c.Action!=SuefWorkerContextAction.Cultivate)||
                steps.Any(s=>s.Owner!=Owner||!genesis.Source.Current.Workers.Workers.Any(w=>w.Owner==Owner&&w.Id==s.Worker)))
                throw new InvalidOperationException("Genesis permits only owned movement and labor cultivation.");
            foreach(var choice in intents)ValidateWorkerContext(expected,choice);
            return PublishGenesis(genesis,steps,intents.Select(c=>c.Worker).ToArray(),intents.SingleOrDefault());
        }
        var opening=_current;
        var replacedSet=replaced.ToHashSet();
        var automatic=AutomaticProductionChoices(opening,replacedSet,intents);
        // Canonical worker order makes automatic and equivalent explicit
        // batches identical, including the publication receipt.
        var effective=automatic.Length==0?intents:intents.Concat(automatic).OrderBy(c=>c.Worker.Value).ToArray();
        var next=opening.AdvanceWorkerContexts(Owner,effective,Continuing(replacedSet),ContinuingRoads(replacedSet),steps,purchases);
        if(!ReferenceEquals(_current,opening)||next.State.Revision!=checked(opening.State.Revision+1UL))
            throw new InvalidOperationException("Require exactly one accepted contextual worker close.");
        var view=next.ReadPlayer(Owner);
        var orders=RemainingOrders(next,replacedSet,intents);
        var roadOrders=RemainingRoadOrders(next,replacedSet,intents);
        var followups=CompletedCultivations(opening.State,next,replacedSet,intents);
        var resumes=ConstructionResumes(opening,next,replacedSet,orders,roadOrders,followups,intents);
        _current=next;_cached=view;_map=null;_productiveOrders=orders;_roadOrders=roadOrders;_productionFollowups=followups;_constructionResume=resumes;
        return view;
    }

    public IReadOnlyList<SuefRecomposedConstructionChoice> ConstructionChoices(PhysicalWorkerId worker)
    {
        using var phase=FoundationTurnProfiler.Measure("province.player.construction_choices");
        return _genesis is not null?Array.Empty<SuefRecomposedConstructionChoice>():_current.PlayerConstructionChoices(Owner,worker);
    }
    public SuefPlayerElectricalSite? ElectricalSite(PhysicalWorkerId worker)
        =>_genesis is not null?null:_current.ReadPlayerElectricalSite(Owner,worker);
    public IReadOnlyList<SuefPlayerElectricalChoice> ElectricalChoices(PhysicalWorkerId worker)
        =>_genesis is not null?Array.Empty<SuefPlayerElectricalChoice>():_current.ReadPlayerElectricalChoices(Owner,worker);
    public IReadOnlyList<SuefMilitaryIndustryCapacity> MilitaryIndustryCapacity()
        =>SuefMilitaryIndustry.Read((_genesis?.Source.Current??_current.State).Treasury,Owner);

    public void ValidateConstruction(WorldStateHash expected,SuefRecomposedConstructionIntent intent)
    {
        RequireOpening(expected);
        if(_genesis is not null)throw new InvalidOperationException("Paid construction requires an accepted economic close.");
        _=_current.PreparePlayerConstruction(Owner,intent);
    }
    public SuefRecomposedPlayerView SubmitConstruction(WorldStateHash expected,SuefRecomposedConstructionIntent intent)
    {
        RequireOpening(expected);
        if(_genesis is not null)throw new InvalidOperationException("Paid construction requires an accepted economic close.");
        var batch=_current.PreparePlayerConstruction(Owner,intent);
        return Submit(expected,Array.Empty<SuefFounderStep>(),batch.Productive,batch.Work,batch.Edges,batch.EdgeWork);
    }
    public void ValidateElectricalConstruction(WorldStateHash expected,PhysicalWorkerId worker,
        SuefPlayerElectricalChoice choice,ulong money)
    {
        RequireOpening(expected);
        if(_genesis is not null)throw new InvalidOperationException("Paid construction requires an accepted economic close.");
        _=_current.PreparePlayerElectricalConstruction(Owner,worker,choice,money);
    }
    public SuefRecomposedPlayerView SubmitElectricalConstruction(WorldStateHash expected,PhysicalWorkerId worker,
        SuefPlayerElectricalChoice choice,ulong money)
    {
        RequireOpening(expected);
        if(_genesis is not null)throw new InvalidOperationException("Paid construction requires an accepted economic close.");
        var batch=_current.PreparePlayerElectricalConstruction(Owner,worker,choice,money);
        return Submit(expected,Array.Empty<SuefFounderStep>(),electricalFunding:batch.Funding,electricalWork:batch.Work);
    }

    // Ownership gate before the native calendar. The calendar still
    // independently validates all funding, projects, work, movement and
    // joint affordability. A thrown close or projection never replaces
    // the accepted opening or invalidates its cached presentation.
    public SuefRecomposedPlayerView Submit(WorldStateHash expected,IEnumerable<SuefFounderStep> moves,
        IReadOnlyList<SuefProductiveFundingOrder>? productiveFunding=null,
        IReadOnlyList<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IReadOnlyList<SuefEdgeFundingOrder>? edgeFunding=null,
        IReadOnlyList<FoundationConstructionWorkerAssignment>? edgeConstruction=null,
        ulong purchases=0,SuefTileConversionNomination? conversion=null,
        IReadOnlyList<SuefElectricalFundingOrder>? electricalFunding=null,
        IReadOnlyList<SuefElectricalWorkOrder>? electricalWork=null,
        IReadOnlyList<SuefIndustrialFundingOrder>? industrialFunding=null,
        IReadOnlyList<SuefIndustrialWorkOrder>? industrialWork=null)
    {
        RequireOpening(expected);
        if(conversion is not null)
            throw new NotSupportedException("Collective conversion is not enabled in the provincial civilian host.");
        ArgumentNullException.ThrowIfNull(moves);
        var opening=_current;
        var steps=moves.ToArray();
        var funding=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var work=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var roads=edgeFunding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var roadWork=edgeConstruction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var energy=electricalFunding?.ToArray()??Array.Empty<SuefElectricalFundingOrder>();
        var energyWork=electricalWork?.ToArray()??Array.Empty<SuefElectricalWorkOrder>();
        var factories=industrialFunding?.ToArray()??Array.Empty<SuefIndustrialFundingOrder>();
        var factoryWork=industrialWork?.ToArray()??Array.Empty<SuefIndustrialWorkOrder>();
        var own=(_genesis?.Source.Current??opening.State).Workers.Workers.Where(w=>w.Owner==Owner).Select(w=>w.Id).ToHashSet();
        if(steps.Any(s=>s.Owner!=Owner||!own.Contains(s.Worker))||
            funding.Any(o=>o is null||o.Investor!=Owner)||roads.Any(o=>o is null||o.Investor!=Owner)||
            work.Any(o=>o is null||!own.Contains(o.Worker))||roadWork.Any(o=>o is null||!own.Contains(o.Worker))||
            energy.Any(o=>o is null||o.Owner!=Owner)||energyWork.Any(o=>o is null||!own.Contains(o.Worker))||
            factories.Any(o=>o is null||o.Owner!=Owner)||factoryWork.Any(o=>o is null||!own.Contains(o.Worker)))
            throw new ArgumentException("Only own orders and workers may enter the provincial player boundary.");
        if(_genesis is { } genesis)
        {
            if(purchases!=0UL||funding.Length!=0||work.Length!=0||roads.Length!=0||roadWork.Length!=0||
                energy.Length!=0||energyWork.Length!=0||factories.Length!=0||factoryWork.Length!=0)
                throw new InvalidOperationException("Genesis permits movement, collection or labor cultivation only.");
            return PublishGenesis(genesis,steps);
        }
        // New explicit orders replace the affected worker's construction,
        // not other workers' accepted assignments. Purchase alone does not
        // interrupt work. Failed closes never change the order dictionary.
        var replaced=steps.Select(s=>s.Worker).Concat(work.Select(a=>a.Worker))
            .Concat(roadWork.Select(a=>a.Worker)).Concat(energyWork.Select(a=>a.Worker))
            .Concat(factoryWork.Select(a=>a.Worker)).ToHashSet();
        var combined=work.Concat(Continuing(replaced)).ToArray();
        var combinedRoads=roadWork.Concat(ContinuingRoads(replaced)).ToArray();
        var automatic=AutomaticProductionChoices(opening,replaced)
            .Select(c=>new SuefLocalOccupationOrder(Owner,c.Worker,c.Target.Node,c.Occupation,c.Commodity)).ToArray();
        var next=opening.Advance(steps,funding,combined,roads,combinedRoads,
            purchases==0UL?null:new[]{new SuefGrowthPurchaseOrder(Owner,purchases)},energy,energyWork,factories,factoryWork,
            occupationOrders:automatic);
        if(!ReferenceEquals(_current,opening)||next.State.Revision!=checked(opening.State.Revision+1UL))
            throw new InvalidOperationException("Require exactly one accepted next provincial close.");
        SuefRecomposedPlayerView view;
        using(FoundationTurnProfiler.Measure("province.player.next_view"))view=next.ReadPlayer(Owner);
        var orders=RemainingOrders(next,replaced);
        var roadOrders=RemainingRoadOrders(next,replaced);
        var followups=CompletedCultivations(opening.State,next,replaced);
        var resumes=ConstructionResumes(opening,next,replaced,orders,roadOrders,followups);
        _current=next;_cached=view;_map=null;_productiveOrders=orders;_roadOrders=roadOrders;_productionFollowups=followups;_constructionResume=resumes;
        return view;
    }
}
