using GlobalArena.World;

namespace GlobalArena.Runtime;

/// <summary>Ordered physical command, not a signed journal event or turn.</summary>
public readonly record struct SuefFounderStep(CivilizationId Owner, PhysicalWorkerId Worker,
    PhysicalTacticalTileId Origin, PhysicalTacticalTileId Target);

// Explicit experimental nutrition calibration; never an implicit game default.
public sealed record SuefNutritionPolicy(ulong Conversion,ulong BetaNumerator,ulong BetaDenominator);

public sealed partial class WorldState
{
    /// <summary>Runtime laboratory session derived only from explicit bound genesis and
    /// accepted physical steps. No arbitrary scout, revealed snapshot or worker
    /// replacement is admitted. Shared knowledge is scoped to founder ownership;
    /// the existing one-ring scout rule remains provisional. Natural terrestrial
    /// transport is a read model only, not a funded or initialized runtime ledger.
    /// Only this nested session can construct its updated immutable WorldState;
    /// no public arbitrary replacement or signed journal publication is added.</summary>
    public sealed class SuefGenesisExploration
    {
        private readonly Dictionary<PhysicalWorkerId,(CivilizationId Owner,SuefMovementExplorationCandidate Scout)> _scouts=new();
        private readonly Dictionary<CivilizationId,SuefRevealedTerritoryCandidate> _territories=new();
        private readonly Lazy<SuefPreparedLandTopology> _land;
        private readonly SuefPreparedWorldGeography? _nativeGeography;
        private readonly SuefPreparedFaultWorld? _faultWorld;
        // All still-native operational methods fail closed. Only the
        // explicitly shared exploration transition may use recomposition.
        private SuefPreparedWorldGeography _geography=>_nativeGeography??
            throw new InvalidOperationException("This operation still requires the native geography.");
        private StrategicTopology Topology=>_faultWorld?.Topology??_geography.Surface.Source.World.PhysicalTopology;
        private IReadOnlyDictionary<StrategicCellId,IReadOnlyList<StrategicCellId>> Boards=>
            _faultWorld?.Donor.Boards??_geography.Boards;
        private readonly Lazy<Dictionary<StrategicCellId,StrategicCellId>> _primaryRegions;
        private readonly List<SuefFounderStep> _acceptedSteps=new();
        // Private current-turn evidence, never a second persistent title ledger.
        private readonly List<SuefConquestTitle> _landArrivals=new();
        internal IReadOnlyList<SuefConquestTitle> VerifiedLandArrivals=>_landArrivals.AsReadOnly();
        public IReadOnlyList<SuefFounderStep> AcceptedSteps => Array.AsReadOnly(_acceptedSteps.ToArray());
        public WorldState Genesis { get; }
        public WorldState Current { get; private set; }

        private SuefGenesisExploration(SuefPreparedWorldGeography geography,
            CivilizationRuntimeState civilizations,PhysicalWorkerRuntimeState founders,SuefNutritionPolicy? nutrition=null,
            BaselineDiplomacyRuntimeState? openingDiplomacy=null)
            :this(WorldState.CreateSuefBound(geography,civilizations,founders,nutrition,openingDiplomacy),geography,null) { }

        internal static SuefGenesisExploration CreateRecomposed(SuefPreparedFaultWorld world,
            CivilizationRuntimeState civilizations,PhysicalWorkerRuntimeState founders,SuefNutritionPolicy? nutrition=null,
            BaselineDiplomacyRuntimeState? openingDiplomacy=null)
            =>new(WorldState.CreateRecomposedSuefGenesis(world,civilizations,founders,nutrition,openingDiplomacy),null,world);

        private SuefGenesisExploration(WorldState genesis,SuefPreparedWorldGeography? native,SuefPreparedFaultWorld? fault)
        {
            if((native is null)==(fault is null))throw new ArgumentException("Exactly one prepared geography required.");
            Genesis=genesis;Current=genesis;_nativeGeography=native;_faultWorld=fault;
            _primaryRegions=new(()=>{
                var result=new Dictionary<StrategicCellId,StrategicCellId>();
                foreach(var board in Boards.OrderBy(p=>p.Key.Value))
                    foreach(var tile in board.Value) result.TryAdd(tile,board.Key);
                return result;
            });
            _land=new(()=>_faultWorld is { } recomposed?
                SuefPreparedLandTopology.FromPreparedFault(recomposed):new SuefPreparedLandTopology(_geography.Surface));
            foreach(var worker in Genesis.Workers.Workers.OrderBy(w=>w.Id.Value))
            {
                var scout=CreateScout(worker.TacticalTileId!.Value);
                _scouts.Add(worker.Id,(worker.Owner,scout));
                if (_territories.TryGetValue(worker.Owner,out var territory)) territory.Observe(scout);
                else _territories.Add(worker.Owner,new SuefRevealedTerritoryCandidate(scout));
            }
        }

        public static SuefGenesisExploration Create(SuefPreparedWorldGeography geography,
            CivilizationRuntimeState civilizations,PhysicalWorkerRuntimeState founders,SuefNutritionPolicy? nutrition=null,
            BaselineDiplomacyRuntimeState? openingDiplomacy=null) =>
            new(geography,civilizations,founders,nutrition,openingDiplomacy);

        public static SuefGenesisExploration Replay(SuefPreparedWorldGeography geography,
            CivilizationRuntimeState civilizations,PhysicalWorkerRuntimeState founders,
            IEnumerable<SuefFounderStep> steps)
        {
            ArgumentNullException.ThrowIfNull(steps);
            var replay=Create(geography,civilizations,founders);
            foreach(var step in steps)
                if (replay.TryStep(step)!=SuefExplorationStepResult.Moved)
                    throw new ArgumentException("Replay contains a rejected physical step.",nameof(steps));
            return replay;
        }

        /// <summary>Independent replay-derived branch for a laboratory
        /// proposal. No accepted command or observation in the source is
        /// mutated by the branch. Not a production checkpoint optimization.</summary>
        public SuefGenesisExploration Fork()
        {
            // Preserve the original genesis. Each scout's path is independent;
            // reconstruct additional scouts at their authoritative natal node.
            var nutrition=Genesis.HumanEfficiency is { } h
                ? new SuefNutritionPolicy(h.SubsistenceMicroPerWholeGood,h.BetaNumerator,h.BetaDenominator):null;
            var diplomacy=Genesis.Diplomacy.MandatoryWarRing.Count==0?null:Genesis.Diplomacy;
            var fork=_faultWorld is { } fault?CreateRecomposed(fault,Genesis.Civilizations,Genesis.Workers,nutrition,diplomacy):
                new SuefGenesisExploration(_geography,Genesis.Civilizations,Genesis.Workers,nutrition,diplomacy);
            foreach(var child in Current.Workers.Workers.Where(w=>!fork._scouts.ContainsKey(w.Id)))
                fork.RegisterNewScout(child,child.NatalNode??throw new InvalidOperationException("Missing newborn origin."));
            foreach(var step in _acceptedSteps)
            {
                // Accepted steps retain their historical command owner; a
                // captured scout's path is independent of that affiliation.
                var scout=fork._scouts[step.Worker].Scout;
                if(scout.Position!=step.Origin || scout.TryStep(step.Target)!=SuefExplorationStepResult.Moved)
                    throw new InvalidOperationException("Accepted scout history no longer reconstructs.");
                fork._acceptedSteps.Add(step);
            }
            fork.RebindScouts(Current.Workers.Workers);
            foreach(var row in Current.SuefExploration!.Observations)
            {
                var scout=fork.Scout(row.Owner,row.Worker);
                if(scout.Position!=row.Position || scout.StepCount!=row.StepCount ||
                    scout.EffortSpent!=row.EffortSpent || !scout.KnownTiles.SequenceEqual(row.KnownTiles))
                    throw new InvalidOperationException("Reconstructed scout differs from canonical observation.");
            }
            fork.Current=Current;
            fork._landArrivals.AddRange(_landArrivals);
            return fork;
        }

        private SuefMovementExplorationCandidate CreateScout(PhysicalTacticalTileId origin)
            =>_faultWorld is { } fault?SuefMovementExplorationCandidate.FromPreparedFault(fault,origin):
                new SuefMovementExplorationCandidate(_geography.Surface,origin);

        private void RegisterNewScout(PhysicalWorkerRuntimeRecord worker,PhysicalTacticalTileId origin)
        {
            var scout=CreateScout(origin);
            _scouts.Add(worker.Id,(worker.Owner,scout));
            if(_territories.TryGetValue(worker.Owner,out var territory)) territory.Observe(scout);
            else _territories.Add(worker.Owner,new SuefRevealedTerritoryCandidate(scout));
        }

        private void RebindScouts(IReadOnlyList<PhysicalWorkerRuntimeRecord> workers)
        {
            _territories.Clear();
            foreach(var worker in workers)
            {
                var scout=_scouts[worker.Id].Scout;
                _scouts[worker.Id]=(worker.Owner,scout);
                if(_territories.TryGetValue(worker.Owner,out var territory))territory.Observe(scout);
                else _territories.Add(worker.Owner,new SuefRevealedTerritoryCandidate(scout));
            }
        }

        // Only trusted Simulation can attach a freshly verified publication
        // to the exact ending fork; no public arbitrary state replacement.
        internal void AdoptVerifiedPublication(WorldState ending,WorldState published,bool allowAssignedNewborns=false,
            IReadOnlySet<PhysicalWorkerId>? reassignedArrivals=null,
            IReadOnlyList<MilitaryUnitRuntimeState>? deferredMilitaryAdvances=null,bool militaryExploration=false,bool persistentConquest=false,bool captureWorkers=false,bool captureIndustry=false,bool captureProductive=false,bool captureGenerators=false,bool captureEdges=false,bool territorialTitles=false,
             IReadOnlyList<PhysicalWorkerId>? verifiedBirthOrigins=null)
        {
            if(_faultWorld is not null&&(published.Revision!=checked(ending.Revision+1UL)||
                allowAssignedNewborns||
                reassignedArrivals?.Count>0||deferredMilitaryAdvances?.Count>0||
                militaryExploration||persistentConquest||captureWorkers||captureIndustry||
                captureProductive||captureGenerators||captureEdges||territorialTitles))
                throw new InvalidOperationException("Recomposed publication currently admits only civilian changes and unassigned newborns.");
            var landArrivals=territorialTitles?_landArrivals.AsReadOnly():null;
            var deferred=deferredMilitaryAdvances?.ToDictionary(u=>u.Id);
            bool MatchesMilitary(MilitaryUnitRuntimeState before,MilitaryUnitRuntimeState after)
            {
                if(MilitaryUnitRuntimeState.MatchesVerifiedLoss(before,after))return true;
                if(deferred is null || !deferred.TryGetValue(before.Id,out var preview) ||
                    !before.IsActiveSuefUnit || !after.IsActiveSuefUnit ||
                    preview.TacticalTile!=after.TacticalTile || preview.StrategicCellId!=after.StrategicCellId ||
                    !after.TacticalTile.HasValue || !before.TacticalTile.HasValue || before.TacticalTile==after.TacticalTile)
                    return false;
                var expected=PreviewVerifiedMilitaryMove(before.Owner,before.Id,before.TacticalTile.Value,after.TacticalTile.Value).Moved;
                return expected.StrategicCellId==after.StrategicCellId && MilitaryUnitRuntimeState.MatchesVerifiedLoss(expected,after);
            }
            // Conquest itself must use the pre-succession diplomatic pairs.
            // Only after validating the transferred census do we admit the
            // independently derived survivor diplomacy at this same close.
            var expectedDiplomacy=persistentConquest&&captureWorkers?
                DeriveVerifiedSurvivorDiplomacy(ending.Diplomacy,published.Workers,published.Warfare):ending.Diplomacy;
            var conquestState=published.Diplomacy.HasSameRingLifecycle(ending.Diplomacy)?
                published:published.CopyVerifiedLifecycleDiplomacy(ending.Diplomacy);
            var expectedTitles=persistentConquest?conquestState.DeriveSuefConquestTitles(ending.Warfare.ConquestTitles,_geography,ending.Workers.Workers,ending.Treasury.SuefIndustrialProjects,ending.ProductiveInfrastructure.Projects,ending.Treasury.SuefElectricalProjects,captureEdges,ending.Constructions.Projects,landArrivals):ending.Warfare.ConquestTitles;
            var (edgeTransfers,lineTransfers)=captureEdges?conquestState.DeriveSuefEdgeTransfers(_geography,ending.Constructions.Projects,ending.Treasury.SuefElectricalProjects,expectedTitles,landArrivals):
                ((IReadOnlyDictionary<(PhysicalTacticalEdgeId Edge,StrategicCellId? Bank),CivilizationId>)new Dictionary<(PhysicalTacticalEdgeId,StrategicCellId?),CivilizationId>(),
                 (IReadOnlyDictionary<PhysicalTacticalEdgeId,CivilizationId>)new Dictionary<PhysicalTacticalEdgeId,CivilizationId>());
            var expectedConstructions=ending.Constructions.AfterConquest(edgeTransfers);
            var generatorTransfers=captureGenerators?conquestState.DeriveSuefGeneratorTransfers(ending.Treasury.SuefElectricalProjects,expectedTitles,landArrivals):
                new Dictionary<ulong,CivilizationId>();
            var productiveTransfers=captureProductive?conquestState.DeriveSuefProductiveTransfers(ending.ProductiveInfrastructure.Projects,expectedTitles,landArrivals):
                new Dictionary<FoundationProductiveTarget,CivilizationId>();
            var expectedProductive=ending.ProductiveInfrastructure.AfterConquest(productiveTransfers);
            var industrialTransfers=captureIndustry?conquestState.DeriveSuefIndustrialTransfers(ending.Treasury.SuefIndustrialProjects,expectedTitles,landArrivals):
                new Dictionary<ulong,CivilizationId>();
            var observations=published.SuefExploration!.Observations.ToDictionary(r=>r.Worker);
            var originalChildren=published.Workers.Workers.Skip(ending.Workers.Workers.Count)
                .Select(w=>w.WithConquestOwner(observations[w.Id].AcquisitionOwner)).ToArray();
            var transfers=captureWorkers?conquestState.DeriveSuefWorkerTransfers(ending.Workers.Workers.Concat(originalChildren).ToArray(),expectedTitles,landArrivals):
                new Dictionary<PhysicalWorkerId,CivilizationId>();
            bool MatchesWorker(PhysicalWorkerRuntimeRecord before,PhysicalWorkerRuntimeRecord after)
            {
                before=before.WithConquestOwner(transfers.GetValueOrDefault(before.Id,before.Owner));
                if(before==after)return true;
                if(reassignedArrivals?.Contains(before.Id)!=true ||
                    before.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) ||
                    ending.EdgeTravels.Pending.Any(p=>p.Worker==before.Id) ||
                    after.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other))
                    return false;
                if(after.Activity==PhysicalWorkerActivity.Other &&
                    (after.Commodity!=before.Commodity || after.Occupation!=before.Occupation))return false;
                if(after.Activity==PhysicalWorkerActivity.Producing &&
                    after.Occupation is not (PhysicalWorkerOccupation.Agriculture or PhysicalWorkerOccupation.Forestry or PhysicalWorkerOccupation.Mining))
                    return false;
                return after==new PhysicalWorkerRuntimeRecord(before.Id,before.Owner,before.CellId,
                    after.Commodity,before.OutputMicroPerTurn,after.Activity,before.DemandMultiplierMicro,
                    before.TacticalTileId,after.Occupation,before.NatalNode,before.NatalCity,
                    before.BirthWaitTurns,before.UniformCityDemography);
            }
            var expectedKnowledge=militaryExploration
                ?ending.SuefExploration!.AfterMilitaryObservation(_geography,published.Warfare.Units):ending.SuefExploration!;
            // Reconstruct ancestry from the independently verified purchase
            // reservations, never from the proposed newborn's origin field.
            expectedKnowledge=expectedKnowledge.AppendNewborns(Topology,originalChildren,
                verifiedBirthOrigins??Array.Empty<PhysicalWorkerId>());
            expectedKnowledge=expectedKnowledge.AfterWorkerTransfers(transfers);
            if (!ReferenceEquals(Current,ending) || published.WorldBinding!=ending.WorldBinding ||
                !expectedTitles.SequenceEqual(published.Warfare.ConquestTitles) ||
                !expectedKnowledge.SameMilitaryKnowledge(published.SuefExploration!) ||
                published.Workers.Workers.Count<ending.Workers.Workers.Count ||
                !ending.Workers.Workers.Zip(published.Workers.Workers,MatchesWorker).All(ok=>ok) ||
                !expectedKnowledge.SameWorkerKnowledge(published.SuefExploration!) ||
                !(ReferenceEquals(published.Diplomacy,expectedDiplomacy)||
                    (!ReferenceEquals(expectedDiplomacy,ending.Diplomacy)&&
                     published.Diplomacy.HasSameRingLifecycle(expectedDiplomacy)&&
                     published.Diplomacy.Relations.SequenceEqual(expectedDiplomacy.Relations))) ||
                !ReferenceEquals(published.EdgeTravels,ending.EdgeTravels) ||
                published.Warfare.Units.Count!=ending.Warfare.Units.Count ||
                !ending.Warfare.Units.Zip(published.Warfare.Units,MatchesMilitary).All(ok=>ok) ||
                published.Constructions.IsInitialized!=expectedConstructions.IsInitialized ||
                !published.Constructions.Projects.SequenceEqual(expectedConstructions.Projects) ||
                !published.ProductiveInfrastructure.Projects.SequenceEqual(expectedProductive.Projects) ||
                !published.ProductiveInfrastructure.References.SequenceEqual(expectedProductive.References) ||
                published.ProductiveInfrastructure.IsInitialized!=expectedProductive.IsInitialized ||
                (_faultWorld is not null && (published.Treasury.SuefElectricalProjects.Count!=ending.Treasury.SuefElectricalProjects.Count||
                    !ending.Treasury.SuefElectricalProjects.Zip(published.Treasury.SuefElectricalProjects,CivilizationTreasuryRuntimeState.MatchesElectricalLoss).All(ok=>ok))) ||
                (captureGenerators && !published.Treasury.SuefElectricalProjects.SequenceEqual(ending.Treasury.SuefElectricalProjects.Select(p=>
                    p.WithConquestOwner(p.GeneratorId==0UL && p.Edge is { } edge?lineTransfers.GetValueOrDefault(edge,p.Owner):
                        generatorTransfers.GetValueOrDefault(p.GeneratorId,p.Owner))))) ||
                published.Treasury.SuefIndustrialProjects.Count!=ending.Treasury.SuefIndustrialProjects.Count ||
                !ending.Treasury.SuefIndustrialProjects.Zip(published.Treasury.SuefIndustrialProjects,
                    (prior,next)=>CivilizationTreasuryRuntimeState.MatchesIndustrialLoss(
                        prior,next.WithConquestOwner(prior.Owner)) &&
                        next.Owner==industrialTransfers.GetValueOrDefault(prior.Id,prior.Owner) && next.Investor==prior.Investor).All(ok=>ok) ||
                published.Revision!=checked(ending.Revision+1UL) ||
                published.Treasury.LastSettledEconomicCycleOrdinal!=published.Revision ||
                published.SuefEconomicCloseDigest is null)
                throw new InvalidOperationException("Publication must match exact ending fork.");
            if ((ending.HumanEfficiency is null)!=(published.HumanEfficiency is null) ||
                (published.HumanEfficiency is { } efficiency &&
                    (efficiency.SourceCycle!=published.Revision ||
                     efficiency.Records.Count!=ending.Workers.Workers.Count ||
                     efficiency.Inherited.Count!=published.Workers.Workers.Count-ending.Workers.Workers.Count)))
                throw new InvalidOperationException("Publication must include exact closing nutrition and newborn cohort.");
            if(ending.SuefCapitalTracking is { } prior &&
                (published.SuefCapitalTracking is not { } next || next.ResidualDenominator!=prior.ResidualDenominator ||
                next.SourceCycle!=checked(prior.SourceCycle+1UL)))
                throw new InvalidOperationException("Publication must preserve consecutive capital tracking.");
            var priorMaintenance=ending.Treasury.LastSuefMaintenanceSettlementCycleOrdinal;
            var nextMaintenance=published.Treasury.LastSuefMaintenanceSettlementCycleOrdinal;
            if((priorMaintenance.HasValue && nextMaintenance!=published.Revision) ||
                (nextMaintenance.HasValue && (nextMaintenance!=published.Revision ||
                    (!priorMaintenance.HasValue && ending.Revision!=0UL))))
                throw new InvalidOperationException("Publication must preserve consecutive maintenance settlement.");
            var children=published.Workers.Workers.Skip(ending.Workers.Workers.Count).ToArray();
            if(children.Length>0 && (!published.PurchasedDemography.IsInitialized ||
                children.Any(w=>w.NatalNode!=w.TacticalTileId ||
                    !(w.Activity==PhysicalWorkerActivity.Other && w.Occupation==PhysicalWorkerOccupation.Unassigned ||
                      allowAssignedNewborns && w.Activity==PhysicalWorkerActivity.Producing && w.Commodity.IsValid &&
                      w.Occupation is PhysicalWorkerOccupation.Agriculture or PhysicalWorkerOccupation.Forestry or PhysicalWorkerOccupation.Mining) ||
                    w.BirthWaitTurns.HasValue || _scouts.ContainsKey(w.Id))))
                throw new InvalidOperationException("Publication appended invalid newborns.");
            foreach(var child in children) RegisterNewScout(child,child.NatalNode!.Value);
            if(transfers.Count!=0)RebindScouts(published.Workers.Workers);
            Current=published;
            _landArrivals.Clear();
        }

        // Internal, geography-bound reservation only. No activated stock
        // or arbitrary cash input. Simulation derives the work quote from
        // the explicitly configured native construction policy.
        // Ground crossings use the established strict vertex knowledge
        // predicate. Coastal terminals require known land and open water,
        // and only the land endpoint can supply construction labor.
        internal bool IsKnownConstructionSite(CivilizationId owner,PhysicalTacticalEdgeId edge,
            PhysicalTacticalTileId? workerTile=null,StrategicCellId? riverBank=null)
        {
            var topology=Topology;
            FoundationFineSurfaceKind Surface(StrategicCellId id)=>_faultWorld is { } fault?
                fault.SurfaceAt(id):_geography.Surface.SurfaceAt(id);
            if (edge.FineGoldbergParameters!=topology.Parameters ||
                edge.FineStrategicEdgeId.Value==0UL ||
                edge.FineStrategicEdgeId.Value>(ulong)topology.Edges.Count) return false;
            var ends=topology.Edges[checked((int)edge.FineStrategicEdgeId.Value-1)].IncidentCellIds;
            var a=ends[0]; var b=ends[1];
            var sa=Surface(a); var sb=Surface(b);
            if (sa==FoundationFineSurfaceKind.Land && sb==FoundationFineSurfaceKind.Land)
            {
                if (riverBank is { } bank &&
                    (!ends.Contains(bank) ||
                     (workerTile.HasValue&&workerTile.Value.FineStrategicCellId!=bank) ||
                     !(_faultWorld is { } fault?
                         fault.Rivers.Rivers.Any(r=>r.Edge==edge.FineStrategicEdgeId):
                         _geography.Surface.HasGameplayRiver(edge.FineStrategicEdgeId))))
                    return false;
                // Same required cells as SuefPreparedLandTopology: both
                // ends and every cell incident to either edge vertex.
                // Use civilization knowledge (not individual scout scope).
                // No planetary land index is needed for this single edge.
                var knownLand=Knowledge(owner).KnownTiles;
                var localEdge=topology.Edges[checked((int)edge.FineStrategicEdgeId.Value-1)];
                if(workerTile is { } worker&&worker!=new PhysicalTacticalTileId(topology.Parameters,a)&&
                    worker!=new PhysicalTacticalTileId(topology.Parameters,b))return false;
                return ends.All(c=>knownLand.Contains(new PhysicalTacticalTileId(topology.Parameters,c)))&&
                    localEdge.IncidentVertexIds.All(v=>topology.Vertices[checked((int)v.Value-1)]
                        .IncidentCellIds.All(c=>knownLand.Contains(new PhysicalTacticalTileId(topology.Parameters,c))));
            }
            if (riverBank.HasValue) return false;
            if (!((sa==FoundationFineSurfaceKind.Land&&sb==FoundationFineSurfaceKind.OpenWater)||
                  (sb==FoundationFineSurfaceKind.Land&&sa==FoundationFineSurfaceKind.OpenWater))) return false;
            var land=new PhysicalTacticalTileId(topology.Parameters,sa==FoundationFineSurfaceKind.Land?a:b);
            var water=new PhysicalTacticalTileId(topology.Parameters,sa==FoundationFineSurfaceKind.Land?b:a);
            if (workerTile.HasValue && workerTile.Value!=land) return false;
            var known=Knowledge(owner).KnownTiles;
            return known.Contains(land)&&known.Contains(water);
        }

        internal void ReserveVerifiedEdgeConstruction(CivilizationId investor,
            PhysicalTacticalEdgeId edge,ulong moneyMicro,ulong requiredWorkMicro,StrategicCellId? riverBank=null)
        {
            if (!Current.Treasury.HasClosedEconomicCycle || Current.Transport.IsInitialized ||
                moneyMicro==0UL || requiredWorkMicro==0UL ||
                !Current.Civilizations.Civilizations.Contains(investor) ||
                !IsKnownConstructionSite(investor,edge,riverBank:riverBank) ||
                Current.Constructions.Projects.Any(p=>p.Edge==edge&&p.SuefRiverBank==riverBank&&(!p.IsActivated||p.Investor!=investor)))
                throw new InvalidOperationException("SUEF funding needs earned cash, known ground or coastal edge and free project slot.");
            _=Current.Constructions.Projects.Where(p=>p.Edge==edge&&p.SuefRiverBank==riverBank)
                .Aggregate(moneyMicro,(sum,p)=>checked(sum+p.FundedMoneyMicro));
            var id=Current.Constructions.Projects.Count==0?1UL:
                checked(Current.Constructions.Projects.Max(p=>p.Id)+1UL);
            var ledger=new FoundationConstructionRuntimeState(Current.Constructions.Projects.Append(
                new FoundationConstructionProject(id,edge,investor,moneyMicro,requiredWorkMicro,0UL) { SuefRiverBank=riverBank }));
            var treasury=Current.Treasury.DebitConstruction(investor,moneyMicro);
            Current=new WorldState(Current.Revision,Current.WorldBinding,Current.Civilizations,
                Current.Territory,Current.Diplomacy,Current.Economy,Current.Population,Current.Warfare,
                Current.Workers,Current.Transport,treasury,Current.CityResidences,Current.EdgeTravels,
                ledger,Current.WorkerOrders,Current.ProductiveInfrastructure,Current.PurchasedDemography,
                Current.HumanEfficiency,Current.SuefExploration,Current.SuefEconomicCloseDigest,Current.SuefCapitalTracking);
        }

        // Only the verified production provider supplies references and work
        // quote. No activation or caller-injected capital in this increment.
        internal void ReserveVerifiedProductiveConstruction(CivilizationId investor,
            FoundationProductiveTarget target,ulong moneyMicro,ulong requiredWorkMicro,
            IReadOnlyList<FoundationProductiveReference> references)
        {
            if(!Current.Treasury.HasClosedEconomicCycle || !target.IsValid || moneyMicro==0UL || requiredWorkMicro==0UL ||
                !Current.Civilizations.Civilizations.Contains(investor) ||
                !Knowledge(investor).KnownTiles.Contains(target.Node) ||
                (_faultWorld is { } fault?fault.SurfaceAt(target.Node.FineStrategicCellId):
                    _geography.Surface.SurfaceAt(target.Node.FineStrategicCellId))!=FoundationFineSurfaceKind.Land)
                throw new InvalidOperationException("Productive funding requires earned cash and a known land target.");
            var ledger=Current.ProductiveInfrastructure.IsInitialized?Current.ProductiveInfrastructure:
                FoundationProductiveInfrastructureRuntimeState.CreateEmpty(references);
            if(!ledger.References.SequenceEqual(references.OrderBy(r=>r.Activity).ThenBy(r=>r.Mineral)))
                throw new InvalidOperationException("Productive reference policy changed.");
            ledger=ledger.Reserve(target,investor,moneyMicro,requiredWorkMicro);
            var treasury=Current.Treasury.DebitConstruction(investor,moneyMicro);
            Current=new WorldState(Current.Revision,Current.WorldBinding,Current.Civilizations,
                Current.Territory,Current.Diplomacy,Current.Economy,Current.Population,Current.Warfare,
                Current.Workers,Current.Transport,treasury,Current.CityResidences,Current.EdgeTravels,
                Current.Constructions,Current.WorkerOrders,ledger,Current.PurchasedDemography,
                Current.HumanEfficiency,Current.SuefExploration,Current.SuefEconomicCloseDigest,Current.SuefCapitalTracking);
        }

        // Trusted labor-only reservation. No cash is initialized or
        // credited. Site authorization is limited to actual stationary
        // worker presence; the bound Simulation provider supplies the
        // positive structural quote and required work, not the player.
        internal ulong ReserveVerifiedLaborCultivation(PhysicalWorkerId id,
            ulong nominalCapitalMicro,ulong requiredWorkMicro,IReadOnlyList<FoundationProductiveReference> references)
        {
            var worker=Current.Workers.Workers.SingleOrDefault(w=>w.Id==id);
            if(_faultWorld is null||worker is null||worker.TacticalTileId is not { } node||
                worker.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)||
                Current.EdgeTravels.Pending.Any(p=>p.Worker==id)||Scout(worker.Owner,id).Position!=node||
                _faultWorld.SurfaceAt(node.FineStrategicCellId)!=FoundationFineSurfaceKind.Land)
                throw new InvalidOperationException("Labor cultivation requires actual stationary civilian presence on land.");
            var ledger=Current.ProductiveInfrastructure.IsInitialized?Current.ProductiveInfrastructure:
                FoundationProductiveInfrastructureRuntimeState.CreateEmpty(references);
            if(!ledger.References.SequenceEqual(references.OrderBy(r=>r.Activity).ThenBy(r=>r.Mineral)))
                throw new InvalidOperationException("Productive reference policy changed.");
            ledger=ledger.ReserveLaborOnlyAgriculture(new(node,FoundationProductiveActivity.Agriculture),
                worker.Owner,nominalCapitalMicro,requiredWorkMicro);
            Current=new WorldState(Current.Revision,Current.WorldBinding,Current.Civilizations,
                Current.Territory,Current.Diplomacy,Current.Economy,Current.Population,Current.Warfare,
                Current.Workers,Current.Transport,Current.Treasury,Current.CityResidences,Current.EdgeTravels,
                Current.Constructions,Current.WorkerOrders,ledger,Current.PurchasedDemography,
                Current.HumanEfficiency,Current.SuefExploration,Current.SuefEconomicCloseDigest,Current.SuefCapitalTracking);
            return ledger.Projects[^1].Id;
        }

        // Private calendar transition. The same canonical ledger and
        // treasury invariant applies before and after each electrical order.
        internal void ApplyVerifiedElectricalProjects(IReadOnlyList<SuefElectricalCapitalProject> projects)
        {
            var treasury=Current.Treasury.ApplyVerifiedSuefElectricalProjects(projects);
            Current=new WorldState(Current.Revision,Current.WorldBinding,Current.Civilizations,
                Current.Territory,Current.Diplomacy,Current.Economy,Current.Population,Current.Warfare,
                Current.Workers,Current.Transport,treasury,Current.CityResidences,Current.EdgeTravels,
                Current.Constructions,Current.WorkerOrders,Current.ProductiveInfrastructure,Current.PurchasedDemography,
                Current.HumanEfficiency,Current.SuefExploration,Current.SuefEconomicCloseDigest,Current.SuefCapitalTracking);
        }

        internal void ApplyVerifiedIndustrialProjects(IReadOnlyList<SuefIndustrialCapitalProject> projects)
        {
            var treasury=Current.Treasury.ApplyVerifiedSuefIndustrialProjects(projects);
            Current=new WorldState(Current.Revision,Current.WorldBinding,Current.Civilizations,
                Current.Territory,Current.Diplomacy,Current.Economy,Current.Population,Current.Warfare,
                Current.Workers,Current.Transport,treasury,Current.CityResidences,Current.EdgeTravels,
                Current.Constructions,Current.WorkerOrders,Current.ProductiveInfrastructure,Current.PurchasedDemography,
                Current.HumanEfficiency,Current.SuefExploration,Current.SuefEconomicCloseDigest,Current.SuefCapitalTracking);
        }

        internal void RecordVerifiedProductiveWork(ulong projectId,ulong workMicro)
        {
            if(!Current.Treasury.HasClosedEconomicCycle&&
                !(Current.Revision==0UL&&_faultWorld is not null&&Current.ProductiveInfrastructure.Projects.Any(p=>
                    p.Id==projectId&&p.LaborCapitalMoneyMicro!=0UL)))
                throw new InvalidOperationException("Productive work requires a funded close or authorized labor-only genesis.");
            var ledger=Current.ProductiveInfrastructure.RecordWork(projectId,workMicro);
            if(ledger.Projects.Single(p=>p.Id==projectId).IsComplete) ledger=ledger.Activate(projectId);
            Current=new WorldState(Current.Revision,Current.WorldBinding,Current.Civilizations,
                Current.Territory,Current.Diplomacy,Current.Economy,Current.Population,Current.Warfare,
                Current.Workers,Current.Transport,Current.Treasury,Current.CityResidences,
                Current.EdgeTravels,Current.Constructions,Current.WorkerOrders,ledger,Current.PurchasedDemography,
                Current.HumanEfficiency,Current.SuefExploration,Current.SuefEconomicCloseDigest,Current.SuefCapitalTracking);
        }

        // Trusted calendar progress; completion commissions the same project,
        // never debit again, fabricate another stock ledger,
        // change the worker census, or expose a public work injection API.
        internal void RecordVerifiedTerrestrialWork(ulong projectId,ulong workMicro)
        {
            var project=Current.Constructions.Projects.SingleOrDefault(p=>p.Id==projectId);
            if (project is null || project.IsActivated || workMicro==0UL ||
                workMicro>project.RemainingWorkMicro || !Current.Treasury.HasClosedEconomicCycle)
                throw new InvalidOperationException("Invalid SUEF construction progress.");
            var ledger=new FoundationConstructionRuntimeState(Current.Constructions.Projects.Select(p=>
                p.Id==projectId?p with { CompletedWorkMicro=checked(p.CompletedWorkMicro+workMicro),
                    IsActivated=workMicro==p.RemainingWorkMicro }:p));
            Current=new WorldState(Current.Revision,Current.WorldBinding,Current.Civilizations,
                Current.Territory,Current.Diplomacy,Current.Economy,Current.Population,Current.Warfare,
                Current.Workers,Current.Transport,Current.Treasury,Current.CityResidences,Current.EdgeTravels,
                ledger,Current.WorkerOrders,Current.ProductiveInfrastructure,Current.PurchasedDemography,
                Current.HumanEfficiency,Current.SuefExploration,Current.SuefEconomicCloseDigest,Current.SuefCapitalTracking);
        }

        // Trusted local activity transition only: no change to occupation,
        // commodity, output quote, discovery or physical position.
        internal void ApplyVerifiedMilitaryPurchase(CivilizationId owner,PhysicalTacticalTileId node,StrategicCellId province,
            uint type,SuefIndustrialFamily family,ulong price,int groundCapacity=1,bool surfaceNaval=false,bool submerged=false,bool air=false)
        {
            if(!Current.Civilizations.Civilizations.Contains(owner) || !KnownLand(owner).Land.Contains(node) ||
                !_geography.Boards.TryGetValue(province,out var board) || !board.Contains(node.FineStrategicCellId) ||
                type==0U || !SuefIndustrialFamilies.IsMilitary(family) ||
                ((surfaceNaval || submerged) && family!=SuefIndustrialFamily.Naval) || (submerged && !surfaceNaval) || (air && (surfaceNaval || family!=SuefIndustrialFamily.Aeronautics)))
                throw new InvalidOperationException("Military purchase requires own known site, one administrative province and free slot.");
            ulong next=checked(Current.Warfare.Units.Select(u=>u.Id.Value).DefaultIfEmpty(0UL).Max()+1UL);
            var position=node;
            SuefMilitaryEmbarkation? anchor=null;
            if(surfaceNaval)
            {
                var topology=_geography.Surface.Source.World.PhysicalTopology;
                foreach(var waterId in topology.Cells[checked((int)node.FineStrategicCellId.Value-1)].AdjacentCellIds.OrderBy(n=>n.Value))
                {
                    var water=new PhysicalTacticalTileId(topology.Parameters,waterId);
                    if(!IsKnownMilitaryOcean(owner,water))continue;
                    ulong capital=MilitaryLaunchCapital(owner,node,water);
                    if(capital==0UL)continue;
                    var candidate=new MilitaryUnitRuntimeState(new MilitaryUnitId(next),owner,province)
                        {UnitType=type,Family=family,TacticalTile=water,AcquisitionMoneyMicro=price,Embarkation=new(node,capital,submerged)};
                    if(!WarfareRuntimeState.ValidTacticalSlot(Current.Warfare.Units.Where(u=>u.TacticalTile==water).Append(candidate),groundCapacity))continue;
                    position=water;anchor=candidate.Embarkation;break;
                }
                if(anchor is null)throw new InvalidOperationException("Naval deployment requires a surviving own port and compatible known ocean slot.");
            }
            else if(air ? Current.Warfare.Units.Any(u=>u.IsActiveSuefUnit && u.IsAir && u.TacticalTile==node &&
                    (groundCapacity!=WarfareRuntimeState.UnboundedFriendlyCapacity || u.Owner!=owner)) :
                !WarfareRuntimeState.CanAdmitTacticalSlot(Current.Warfare.Units.Where(u=>u.TacticalTile==node),owner,family,groundCapacity))
                throw new InvalidOperationException("Military purchase requires free slot.");
            var unit=new MilitaryUnitRuntimeState(new MilitaryUnitId(next),owner,province)
                {UnitType=type,Family=family,TacticalTile=position,AcquisitionMoneyMicro=price,Embarkation=anchor,AirBase=air?node:null};
            var treasury=Current.Treasury.DebitVerifiedSuefMilitaryPurchase(owner,price);
            Current=new WorldState(Current.Revision,Current.WorldBinding,Current.Civilizations,
                Current.Territory,Current.Diplomacy,Current.Economy,Current.Population,
                Current.Warfare.WithUnits(Current.Warfare.Units.Append(unit)),Current.Workers,Current.Transport,treasury,
                Current.CityResidences,Current.EdgeTravels,Current.Constructions,Current.WorkerOrders,Current.ProductiveInfrastructure,
                Current.PurchasedDemography,Current.HumanEfficiency,Current.SuefExploration,Current.SuefEconomicCloseDigest,Current.SuefCapitalTracking);
        }

        // Only known adjacent land, with the same revealed crossing and
        // ordinal effort contract as civilian movement; no territorial claim.
        internal (int Effort,MilitaryUnitRuntimeState Moved) ApplyVerifiedMilitaryMove(
            CivilizationId owner,MilitaryUnitId id,PhysicalTacticalTileId origin,PhysicalTacticalTileId target,int groundCapacity=1)
        {
            var step=PreviewVerifiedMilitaryMove(owner,id,origin,target);
            if(!WarfareRuntimeState.CanAdmitTacticalSlot(Current.Warfare.Units.Where(u=>u.TacticalTile==target),owner,step.Moved.Family,groundCapacity))
                throw new InvalidOperationException("Require compatible distinct target with free capacity.");
            PublishVerifiedMilitaryMoves(new[]{step.Moved},groundCapacity);
            return step;
        }

        // Preview reads one common physical opening, without any occupancy
        // decision or mutation. The simulation admits the batch separately.
        internal (int Effort,MilitaryUnitRuntimeState Moved) PreviewVerifiedMilitaryMove(
            CivilizationId owner,MilitaryUnitId id,PhysicalTacticalTileId origin,PhysicalTacticalTileId target,bool includeLegacyEffort=true)
        {
            var unit=Current.Warfare.Units.SingleOrDefault(u=>u.Id==id);
            if(unit is null || !unit.IsActiveSuefUnit || unit.Owner!=owner || unit.TacticalTile!=origin ||
                !WarfareRuntimeState.IsGroundFamily(unit.Family) || unit.IsEmbarked || target==origin)
                throw new InvalidOperationException("Require own active land unit and distinct target.");
            var crossing=RequireKnownMilitaryGroundCrossing(owner,origin,target);
            int effort=includeLegacyEffort?LegacyMilitaryGroundEffort(owner,origin,target,crossing):0;
            var moved=unit.WithVerifiedPosition(target,RegionAfterKnownStep(unit.StrategicCellId,target.FineStrategicCellId));
            return (effort,moved);
        }

        private SuefPreparedLandCrossing RequireKnownMilitaryGroundCrossing(CivilizationId owner,PhysicalTacticalTileId origin,PhysicalTacticalTileId target)
        {
            var crossing=KnownLand(owner).Crossings.SingleOrDefault(c=>(c.A==origin && c.B==target)||(c.B==origin && c.A==target));
            if(!crossing.Edge.IsValid)
                throw new InvalidOperationException("Military movement requires a revealed adjacent land crossing.");
            return crossing;
        }

        internal int KnownMilitaryGroundEffort(CivilizationId owner,PhysicalTacticalTileId origin,PhysicalTacticalTileId target)
            =>LegacyMilitaryGroundEffort(owner,origin,target,RequireKnownMilitaryGroundCrossing(owner,origin,target));

        private int LegacyMilitaryGroundEffort(CivilizationId owner,PhysicalTacticalTileId origin,PhysicalTacticalTileId target,
            SuefPreparedLandCrossing crossing)
        {
            // Most crossings are already fully known to an individual scout.
            // Shared knowledge can also complete an edge; read the same mask
            // only after the owner-known crossing check succeeds.
            int? effort=null;
            foreach(var scout in _scouts.Values.Where(s=>s.Owner==owner))
            {
                effort=scout.Scout.KnownStepEffort(origin,target);
                if(effort.HasValue)break;
            }
            if(!effort.HasValue)
            {
                var surface=_geography.Surface;
                bool river=surface.RiversForGameplay(Knowledge(owner).RiverCutoffRaw)
                    .Any(r=>r.Residual.Edge==crossing.Edge.FineStrategicEdgeId);
                effort=SuefTacticalMovementRules.StepEffort(surface.TerrainAt(origin.FineStrategicCellId),
                    surface.TerrainAt(target.FineStrategicCellId),river?SuefTacticalCrossingKind.River:SuefTacticalCrossingKind.Ordinary);
            }
            if(effort is not >0)throw new InvalidOperationException("Missing positive land crossing effort.");
            return effort.Value;
        }

        internal bool IsKnownMilitaryAirTile(CivilizationId owner,PhysicalTacticalTileId tile)
        {
            var topology=_geography.Surface.Source.World.PhysicalTopology;
            return tile.IsValid && tile.FineGoldbergParameters==topology.Parameters &&
                tile.FineStrategicCellId.Value<=(ulong)topology.Cells.Count && Knowledge(owner).KnownTiles.Contains(tile);
        }

        internal bool IsKnownMilitaryAirCrossing(CivilizationId owner,PhysicalTacticalTileId a,PhysicalTacticalTileId b)
            =>IsKnownMilitaryAirTile(owner,a) && IsKnownMilitaryAirTile(owner,b) &&
                _geography.Surface.Source.World.PhysicalTopology.Cells[checked((int)a.FineStrategicCellId.Value-1)]
                    .AdjacentCellIds.Contains(b.FineStrategicCellId);

        internal MilitaryUnitRuntimeState PreviewVerifiedMilitaryAirStep(CivilizationId owner,MilitaryUnitId id,
            PhysicalTacticalTileId origin,PhysicalTacticalTileId target)
        {
            var unit=Current.Warfare.Units.SingleOrDefault(u=>u.Id==id);
            if(unit is null || !unit.IsActiveSuefUnit || !unit.IsAir || unit.Owner!=owner || unit.TacticalTile!=origin ||
                !IsKnownMilitaryAirCrossing(owner,origin,target))
                throw new InvalidOperationException("Require own active aircraft and a known adjacent overflight.");
            return unit.WithVerifiedPosition(target,unit.StrategicCellId);
        }

        internal bool IsKnownMilitaryOcean(CivilizationId owner,PhysicalTacticalTileId tile)
        {
            var surface=_geography.Surface;
            var topology=surface.Source.World.PhysicalTopology;
            return tile.IsValid && tile.FineGoldbergParameters==topology.Parameters &&
                tile.FineStrategicCellId.Value<=(ulong)topology.Cells.Count &&
                Knowledge(owner).KnownTiles.Contains(tile) &&
                surface.SurfaceAt(tile.FineStrategicCellId)==FoundationFineSurfaceKind.OpenWater &&
                !surface.IsProposedLake(tile.FineStrategicCellId);
        }

        internal bool IsKnownMilitarySeaCrossing(CivilizationId owner,PhysicalTacticalTileId a,PhysicalTacticalTileId b)
            =>IsKnownMilitaryOcean(owner,a) && IsKnownMilitaryOcean(owner,b) &&
                _geography.Surface.Source.World.PhysicalTopology.Cells[checked((int)a.FineStrategicCellId.Value-1)]
                    .AdjacentCellIds.Contains(b.FineStrategicCellId);

        private ulong MilitaryLaunchCapital(CivilizationId owner,PhysicalTacticalTileId land,PhysicalTacticalTileId water)
        {
            var topology=_geography.Surface.Source.World.PhysicalTopology;
            var edgeId=topology.Cells[checked((int)land.FineStrategicCellId.Value-1)].IncidentEdgeIds
                .Single(e=>topology.Edges[checked((int)e.Value-1)].IncidentCellIds.Contains(water.FineStrategicCellId));
            var edge=new PhysicalTacticalEdgeId(topology.Parameters,edgeId);
            ulong gross=Current.Constructions.Projects.Where(p=>p.Investor==owner && p.IsActivated &&
                !p.SuefRiverBank.HasValue && p.Edge==edge).Aggregate(0UL,(sum,p)=>checked(sum+p.FundedMoneyMicro));
            return Current.SuefCapitalTracking?.Read(new(owner,null,edge,null),gross).SurvivingMoneyMicro??gross;
        }

        // A temporary transport is represented by its passenger's actual
        // water position, launch anchor and frozen launch quality.
        internal (ulong PortCapital,MilitaryUnitRuntimeState Moved) PreviewVerifiedMilitaryMaritimeStep(
            CivilizationId owner,MilitaryUnitId id,PhysicalTacticalTileId origin,PhysicalTacticalTileId target,bool retainTransport=false)
        {
            var unit=Current.Warfare.Units.SingleOrDefault(u=>u.Id==id);
            var surface=_geography.Surface;
            var topology=surface.Source.World.PhysicalTopology;
            if(unit is null || !unit.IsActiveSuefUnit || unit.Owner!=owner || unit.TacticalTile!=origin ||
                !(WarfareRuntimeState.IsGroundFamily(unit.Family) || unit.IsPermanentNaval) || !target.IsValid ||
                target.FineGoldbergParameters!=topology.Parameters ||
                target.FineStrategicCellId.Value>(ulong)topology.Cells.Count ||
                !topology.Cells[checked((int)origin.FineStrategicCellId.Value-1)].AdjacentCellIds.Contains(target.FineStrategicCellId))
                throw new InvalidOperationException("Require an active own unit and adjacent maritime step.");
            bool water=IsKnownMilitaryOcean(owner,target);
            if(unit.Embarkation is { } embarkation)
            {
                if(!IsKnownMilitaryOcean(owner,origin))
                    throw new InvalidOperationException("Embarked origin must be known ocean.");
                if(water)return (embarkation.LaunchCapitalMicro,unit.WithVerifiedPosition(target,unit.StrategicCellId,embarkation));
                if(unit.IsPermanentNaval || !KnownLand(owner).Land.Contains(target))
                    throw new InvalidOperationException("Landing requires known land or sailing requires known ocean.");
                return (embarkation.LaunchCapitalMicro,unit.WithVerifiedPosition(target,
                    RegionAfterKnownStep(unit.StrategicCellId,target.FineStrategicCellId),waiting:
                        retainTransport?new SuefWaitingTransport(origin,embarkation):null,replaceWaiting:true));
            }
            if(!water || !KnownLand(owner).Land.Contains(origin))
                throw new InvalidOperationException("Embarkation requires known land and open ocean.");
            if(retainTransport && unit.WaitingTransport is { } waiting && waiting.Position==SuefMilitaryPosition.AtTile(target))
                return (waiting.Launch.LaunchCapitalMicro,unit.WithVerifiedPosition(target,
                    RegionAfterKnownStep(unit.StrategicCellId,waiting.Launch.Port.FineStrategicCellId),
                    waiting.Launch,replaceWaiting:true));
            ulong capital=MilitaryLaunchCapital(owner,origin,target);
            if(capital==0UL)throw new InvalidOperationException("Embarkation requires surviving own port on the launch crossing.");
            return (capital,unit.WithVerifiedPosition(target,unit.StrategicCellId,new(origin,capital),replaceWaiting:true));
        }

        // First bounded maritime transport: one known ocean tile between
        // two land sites. The launching port is commissioned, owned and
        // surviving; the landing shore may be natural. No ship is spawned.
        internal (ulong PortCapital,MilitaryUnitRuntimeState Moved) PreviewVerifiedMilitaryCoastalMove(
            CivilizationId owner,MilitaryUnitId id,PhysicalTacticalTileId origin,PhysicalTacticalTileId target)
        {
            var unit=Current.Warfare.Units.SingleOrDefault(u=>u.Id==id);
            var surface=_geography.Surface;
            var topology=surface.Source.World.PhysicalTopology;
            if(unit is null || !unit.IsActiveSuefUnit || unit.Owner!=owner || unit.TacticalTile!=origin ||
                !WarfareRuntimeState.IsGroundFamily(unit.Family) || unit.IsEmbarked || target==origin ||
                !target.IsValid || target.FineGoldbergParameters!=topology.Parameters ||
                surface.SurfaceAt(origin.FineStrategicCellId)!=FoundationFineSurfaceKind.Land ||
                surface.SurfaceAt(target.FineStrategicCellId)!=FoundationFineSurfaceKind.Land)
                throw new InvalidOperationException("Require own active land unit and two distinct land endpoints.");
            var known=Knowledge(owner).KnownTiles.ToHashSet();
            if(!known.Contains(origin) || !known.Contains(target))
                throw new InvalidOperationException("Coastal transport requires known land endpoints.");
            var landing=topology.Cells[checked((int)target.FineStrategicCellId.Value-1)].AdjacentCellIds.ToHashSet();
            ulong best=0UL;
            foreach(var group in Current.Constructions.Projects.Where(p=>p.Investor==owner && p.IsActivated &&
                !p.SuefRiverBank.HasValue).GroupBy(p=>p.Edge))
            {
                var edge=group.Key;
                if(!topology.Cells[checked((int)origin.FineStrategicCellId.Value-1)].IncidentEdgeIds.Contains(edge.FineStrategicEdgeId))continue;
                var water=topology.Edges[checked((int)edge.FineStrategicEdgeId.Value-1)].IncidentCellIds
                    .Single(n=>n!=origin.FineStrategicCellId);
                if(!landing.Contains(water) || surface.SurfaceAt(water)!=FoundationFineSurfaceKind.OpenWater ||
                    surface.IsProposedLake(water) || !known.Contains(new PhysicalTacticalTileId(topology.Parameters,water)))continue;
                ulong gross=group.Aggregate(0UL,(sum,p)=>checked(sum+p.FundedMoneyMicro));
                ulong capital=Current.SuefCapitalTracking?.Read(new(owner,null,edge,null),gross).SurvivingMoneyMicro??gross;
                best=Math.Max(best,capital);
            }
            if(best==0UL)throw new InvalidOperationException("Require a surviving own port and a known shared ocean tile.");
            return (best,unit.WithVerifiedPosition(target,RegionAfterKnownStep(unit.StrategicCellId,target.FineStrategicCellId)));
        }

        // Trusted preview results, published atomically so a valid swap or
        // rotation never creates an invalid intermediate occupancy.
        internal void PublishVerifiedMilitaryMoves(IReadOnlyList<MilitaryUnitRuntimeState> moves,int groundCapacity,
            IReadOnlySet<MilitaryUnitId>? coastalMoves=null,IReadOnlySet<MilitaryUnitId>? maritimeMoves=null,IReadOnlySet<MilitaryUnitId>? airMoves=null,bool retainTransport=false,
            Func<MilitaryUnitRuntimeState,MilitaryUnitRuntimeState,MilitaryUnitRuntimeState>? qualifiedPreview=null)
        {
            if(moves.Count==0)return;
            var byId=moves.ToDictionary(u=>u.Id);
            var opening=Current.Warfare.Units.ToDictionary(u=>u.Id);
            foreach(var moved in moves)
            {
                if(!opening.TryGetValue(moved.Id,out var before) ||
                    !MilitaryUnitRuntimeState.MatchesVerifiedRelocation(before,moved) ||
                    !before.Position.HasValue || !moved.Position.HasValue)
                    throw new InvalidOperationException("Require verified relocation of an opening unit.");
                MilitaryUnitRuntimeState expected;
                if(before.Position.Value.River.HasValue||moved.Position.Value.River.HasValue)
                    expected=(qualifiedPreview??throw new InvalidOperationException("Require verified river relocation."))(before,moved);
                else
                {
                    var origin=before.Position.Value.Tile??throw new InvalidOperationException("Require verified tile origin.");
                    var target=moved.Position.Value.Tile??throw new InvalidOperationException("Require verified tile target.");
                    expected=airMoves?.Contains(moved.Id)==true
                        ? PreviewVerifiedMilitaryAirStep(before.Owner,before.Id,origin,target)
                        : maritimeMoves?.Contains(moved.Id)==true
                        ? PreviewVerifiedMilitaryMaritimeStep(before.Owner,before.Id,origin,target,retainTransport).Moved
                        : coastalMoves?.Contains(moved.Id)==true
                        ? PreviewVerifiedMilitaryCoastalMove(before.Owner,before.Id,origin,target).Moved
                        : PreviewVerifiedMilitaryMove(before.Owner,before.Id,origin,target).Moved;
                }
                if(expected.Position!=moved.Position || expected.StrategicCellId!=moved.StrategicCellId || expected.Embarkation!=moved.Embarkation || expected.AirBase!=moved.AirBase || expected.WaitingTransport!=moved.WaitingTransport || expected.PendingPositionTravel!=moved.PendingPositionTravel)
                    throw new InvalidOperationException("Military relocation province differs from verified crossing.");
            }
            var next=Current.Warfare.Units.Select(u=>byId.GetValueOrDefault(u.Id,u)).ToArray();
            if(next.Where(u=>u.IsActiveSuefUnit).GroupBy(u=>u.Position)
                .Any(g=>!WarfareRuntimeState.ValidTacticalSlot(g,groundCapacity)))
                throw new InvalidOperationException("Resolved military movement exceeds compatible occupancy.");
            Current=new WorldState(Current.Revision,Current.WorldBinding,Current.Civilizations,
                Current.Territory,Current.Diplomacy,Current.Economy,Current.Population,
                Current.Warfare.WithUnits(next),Current.Workers,Current.Transport,Current.Treasury,
                Current.CityResidences,Current.EdgeTravels,Current.Constructions,Current.WorkerOrders,Current.ProductiveInfrastructure,
                Current.PurchasedDemography,Current.HumanEfficiency,Current.SuefExploration,Current.SuefEconomicCloseDigest,Current.SuefCapitalTracking);
            foreach(var moved in moves.Where(u=>u.IsActiveSuefUnit && !u.IsAtSea && !u.IsAir &&
                WarfareRuntimeState.IsGroundFamily(u.Family)).OrderBy(u=>u.Id.Value))
                _landArrivals.Add(new(moved.TacticalTile!.Value,moved.Owner));
        }

        // The trusted temporal resolver supplies only the journeys actually
        // still in flight at the boundary, not unstarted planned legs.
        internal void PublishVerifiedMilitaryGroundTravel(IReadOnlyDictionary<MilitaryUnitId,SuefMilitaryPendingGroundTravel> pending,
            bool allowCoastal=false,bool retainTransport=false)
            =>PublishVerifiedMilitaryPositionTravel(pending.ToDictionary(p=>p.Key,p=>new SuefPendingPositionTravel(
                SuefMilitaryPosition.AtTile(p.Value.Target),p.Value.OriginalDurationMicro,p.Value.RemainingMicro)),allowCoastal,retainTransport);

        internal void PublishVerifiedMilitaryPositionTravel(IReadOnlyDictionary<MilitaryUnitId,SuefPendingPositionTravel> pending,
            bool allowCoastal=false,bool retainTransport=false,
            Action<MilitaryUnitRuntimeState,SuefPendingPositionTravel>? verifyQualified=null)
        {
            var units=Current.Warfare.Units;
            if(pending.Keys.Any(id=>!units.Any(u=>u.Id==id&&u.IsActiveSuefUnit)))
                throw new InvalidOperationException("Pending journey outside active military units.");
            var next=units.Select(u=>
            {
                var travel=pending.GetValueOrDefault(u.Id);
                if(travel is not null)
                {
                    if(u.Position?.River.HasValue==true||travel.Target.River.HasValue)
                        (verifyQualified??throw new InvalidOperationException("Require verified river journey."))(u,travel);
                    else if(allowCoastal&&u.IsAtSea!=IsKnownMilitaryOcean(u.Owner,travel.Target.Tile!.Value))
                        _=PreviewVerifiedMilitaryMaritimeStep(u.Owner,u.Id,u.TacticalTile!.Value,travel.Target.Tile!.Value,retainTransport);
                    else
                        RequireKnownMilitaryGroundCrossing(u.Owner,u.TacticalTile!.Value,travel.Target.Tile!.Value);
                }
                return u.WithVerifiedPendingPositionTravel(travel);
            }).ToArray();
            if(units.Zip(next,ReferenceEquals).All(ok=>ok))return;
            Current=new WorldState(Current.Revision,Current.WorldBinding,Current.Civilizations,
                Current.Territory,Current.Diplomacy,Current.Economy,Current.Population,
                Current.Warfare.WithUnits(next),Current.Workers,Current.Transport,Current.Treasury,
                Current.CityResidences,Current.EdgeTravels,Current.Constructions,Current.WorkerOrders,Current.ProductiveInfrastructure,
                Current.PurchasedDemography,Current.HumanEfficiency,Current.SuefExploration,Current.SuefEconomicCloseDigest,Current.SuefCapitalTracking);
        }

        // Empty transports are abstract, nonblocking and unarmed. An eligible
        // hostile surface warship occupying their water tile removes them.
        // Resolve against the accepted movement positions, before combat.
        internal void ResolveVerifiedWaitingTransportInterception(IReadOnlySet<MilitaryUnitId> interceptors)
        {
            var next=SuefWaitingTransport.Intercept(Current.Warfare.Units,interceptors,Current.Diplomacy);
            if(Current.Warfare.Units.Zip(next,ReferenceEquals).All(ok=>ok))return;
            Current=new WorldState(Current.Revision,Current.WorldBinding,Current.Civilizations,
                Current.Territory,Current.Diplomacy,Current.Economy,Current.Population,
                Current.Warfare.WithUnits(next),Current.Workers,Current.Transport,Current.Treasury,
                Current.CityResidences,Current.EdgeTravels,Current.Constructions,Current.WorkerOrders,Current.ProductiveInfrastructure,
                Current.PurchasedDemography,Current.HumanEfficiency,Current.SuefExploration,Current.SuefEconomicCloseDigest,Current.SuefCapitalTracking);
        }

        // Trusted simulation supplies a validated declaration result, not
        // arbitrary changes to the closing publication. Retain all SUEF facts.
        internal void ApplyVerifiedMilitaryHostility(BaselineDiplomacyRuntimeState diplomacy)
        {
            ArgumentNullException.ThrowIfNull(diplomacy);
            if(ReferenceEquals(Current.Diplomacy,diplomacy))return;
            var before=Current.Diplomacy;
            if(!before.HasSameRingLifecycle(diplomacy))
                throw new InvalidOperationException("Military declarations cannot replace the mandatory war ring.");
            if(before.Relations.Any(r=>diplomacy.GetRelation(r.First,r.Second)!=r.Relation &&
                    diplomacy.GetRelation(r.First,r.Second)!=BaselineDiplomacyRelationKind.Enemy) ||
                diplomacy.Relations.Any(r=>before.GetRelation(r.First,r.Second)!=r.Relation &&
                    r.Relation!=BaselineDiplomacyRelationKind.Enemy))
                throw new InvalidOperationException("Only new enemy relations may be declared.");
            Current=new WorldState(Current.Revision,Current.WorldBinding,Current.Civilizations,
                Current.Territory,diplomacy,Current.Economy,Current.Population,Current.Warfare,Current.Workers,
                Current.Transport,Current.Treasury,Current.CityResidences,Current.EdgeTravels,Current.Constructions,
                Current.WorkerOrders,Current.ProductiveInfrastructure,Current.PurchasedDemography,Current.HumanEfficiency,
                Current.SuefExploration,Current.SuefEconomicCloseDigest,Current.SuefCapitalTracking);
        }

        internal void ApplyVerifiedLocalActivity(CivilizationId owner,PhysicalWorkerId id,
            PhysicalTacticalTileId node,PhysicalWorkerActivity activity)
        {
            var worker=Current.Workers.Workers.SingleOrDefault(w=>w.Id==id);
            if(worker is null || worker.Owner!=owner || worker.TacticalTileId!=node ||
                Scout(owner,id).Position!=node || Current.EdgeTravels.Pending.Any(p=>p.Worker==id) ||
                worker.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) ||
                activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) ||
                activity==worker.Activity || worker.Occupation is not (PhysicalWorkerOccupation.Agriculture or
                    PhysicalWorkerOccupation.Forestry or PhysicalWorkerOccupation.Mining) ||
                (activity==PhysicalWorkerActivity.Producing && worker.OutputMicroPerTurn==0UL))
                throw new ArgumentException("Local activity requires a stationary productive worker and a changed activity.");
            var updated=worker.WithTacticalLocationAndActivity(node,worker.CellId,activity);
            var census=new PhysicalWorkerRuntimeState(Current.Workers.Workers.Select(w=>w.Id==id?updated:w),true,true);
            Current=new WorldState(Current.Revision,Current.WorldBinding,Current.Civilizations,
                Current.Territory,Current.Diplomacy,Current.Economy,Current.Population,Current.Warfare,
                census,Current.Transport,Current.Treasury,Current.CityResidences,Current.EdgeTravels,
                Current.Constructions,Current.WorkerOrders,Current.ProductiveInfrastructure,Current.PurchasedDemography,
                Current.HumanEfficiency,Current.SuefExploration,Current.SuefEconomicCloseDigest,Current.SuefCapitalTracking);
        }

        // Trusted local reassignment. Simulation validates the actual primary
        // resource quote first; no caller can supply an output multiplier.
        internal void ApplyVerifiedLocalOccupation(CivilizationId owner,PhysicalWorkerId id,
            PhysicalTacticalTileId node,PhysicalWorkerOccupation occupation,CommodityId commodity)
        {
            var worker=Current.Workers.Workers.SingleOrDefault(w=>w.Id==id);
            if(worker is null || worker.Owner!=owner || worker.TacticalTileId!=node ||
                Scout(owner,id).Position!=node || Current.EdgeTravels.Pending.Any(p=>p.Worker==id) ||
                worker.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) ||
                occupation is not (PhysicalWorkerOccupation.Agriculture or PhysicalWorkerOccupation.Forestry or PhysicalWorkerOccupation.Mining) ||
                !commodity.IsValid || (worker.Activity==PhysicalWorkerActivity.Producing && worker.Occupation==occupation && worker.Commodity==commodity))
                throw new ArgumentException("Local reassignment requires stationary own worker and changed productive intent.");
            var updated=new PhysicalWorkerRuntimeRecord(worker.Id,worker.Owner,worker.CellId,commodity,
                worker.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,worker.DemandMultiplierMicro,
                node,occupation,worker.NatalNode,worker.NatalCity,worker.BirthWaitTurns,worker.UniformCityDemography);
            var census=new PhysicalWorkerRuntimeState(Current.Workers.Workers.Select(w=>w.Id==id?updated:w),true,true);
            Current=new WorldState(Current.Revision,Current.WorldBinding,Current.Civilizations,
                Current.Territory,Current.Diplomacy,Current.Economy,Current.Population,Current.Warfare,
                census,Current.Transport,Current.Treasury,Current.CityResidences,Current.EdgeTravels,
                Current.Constructions,Current.WorkerOrders,Current.ProductiveInfrastructure,Current.PurchasedDemography,
                Current.HumanEfficiency,Current.SuefExploration,Current.SuefEconomicCloseDigest,Current.SuefCapitalTracking);
        }

        private SuefMovementExplorationCandidate Scout(CivilizationId owner,PhysicalWorkerId worker)
        {
            if (!_scouts.TryGetValue(worker,out var entry) || entry.Owner!=owner)
                throw new ArgumentException("Worker is not in the requested civilization scope.");
            return entry.Scout;
        }

        public PhysicalTacticalTileId Position(CivilizationId owner,PhysicalWorkerId worker) =>
            Scout(owner,worker).Position;

        public SuefExplorationStepResult TryStep(SuefFounderStep step)
        {
            if (Current.Treasury.IsInitialized || Current.EdgeTravels.IsInitialized)
                throw new InvalidOperationException("Closed or traveling SUEF session requires timed movement.");
            return TryStepForCalendar(step);
        }

        internal SuefExplorationStepResult TryStepForCalendar(SuefFounderStep step)
            => CompleteStep(step,null);

        private SuefExplorationStepResult CompleteStep(SuefFounderStep step,FoundationPendingEdgeTravel? finishing)
        {
            var pending=Current.EdgeTravels.Pending.SingleOrDefault(p=>p.Worker==step.Worker);
            if (pending!=finishing)
                throw new InvalidOperationException("Pending crossing cannot be bypassed.");
            var scout=Scout(step.Owner,step.Worker);
            if (scout.Position!=step.Origin)
                throw new ArgumentException("Physical step origin differs from replay position.",nameof(step));
            // Prebuild the immutable next state only for a legal known crossing.
            // A rejected command never publishes a new worker census.
            if (!scout.KnownLandEdgeAt(step.Origin,step.Target).HasValue)
                return scout.TryStep(step.Target);
            var worker=Current.Workers.Workers.Single(w=>w.Id==step.Worker);
            if (worker.Owner!=step.Owner || worker.TacticalTileId!=step.Origin)
                throw new InvalidOperationException("Scout and canonical worker position diverged.");
            var tile=step.Target.FineStrategicCellId;
            var region=RegionAfterKnownStep(worker.CellId,tile);
            // Preserve all nonlocation facts, including optional demographic
            // fields. Region is a presentation reference, never a movement gate.
            var moved=new PhysicalWorkerRuntimeRecord(worker.Id,worker.Owner,region,
                worker.Commodity,worker.OutputMicroPerTurn,finishing?.SuefResumeActivity ?? worker.Activity,worker.DemandMultiplierMicro,
                step.Target,worker.Occupation,worker.NatalNode,worker.NatalCity,worker.BirthWaitTurns,
                worker.UniformCityDemography);
            var census=new PhysicalWorkerRuntimeState(Current.Workers.Workers.Select(w=>
                w.Id==worker.Id?moved:w),true,true);
            var knowledge=Current.SuefExploration!.AfterStep(Topology,step,scout.KnownStepEffort(step.Origin,step.Target)!.Value);
            var ledger=finishing is null?Current.EdgeTravels:PendingLedger(step.Worker,null);
            var next=new WorldState(Current.Revision,Current.WorldBinding,Current.Civilizations,
                Current.Territory,Current.Diplomacy,Current.Economy,Current.Population,
                Current.Warfare,census,Current.Transport,Current.Treasury,Current.CityResidences,
                ledger,Current.Constructions,Current.WorkerOrders,
                Current.ProductiveInfrastructure,Current.PurchasedDemography,Current.HumanEfficiency,knowledge,Current.SuefEconomicCloseDigest,Current.SuefCapitalTracking);
            var result=scout.TryStep(step.Target);
            if (result!=SuefExplorationStepResult.Moved)
                throw new InvalidOperationException("Known crossing was not executable.");
            _territories[step.Owner].Observe(scout);
            _acceptedSteps.Add(step);
            Current=next;
            return result;
        }

        private FoundationEdgeTravelRuntimeState PendingLedger(PhysicalWorkerId worker,FoundationPendingEdgeTravel? next)
        {
            var rows=Current.EdgeTravels.Pending.Where(p=>p.Worker!=worker).ToList();
            if(next is not null) rows.Add(next);
            return rows.Count==0?FoundationEdgeTravelRuntimeState.Uninitialized:new FoundationEdgeTravelRuntimeState(rows);
        }

        // Reuse the actual sticky regional presentation rule in advisory
        // route discovery. This is not a territorial claim or an access grant.
        internal StrategicCellId RegionAfterKnownStep(StrategicCellId from,StrategicCellId tile)
            =>Boards[from].Contains(tile)?from:_primaryRegions.Value[tile];

        // Pure admission, no categorical cost or new observation.
        internal PhysicalTacticalEdgeId RequireKnownTimedEdge(SuefFounderStep step)
        {
            var scout=Scout(step.Owner,step.Worker);
            var edge=scout.Position==step.Origin?scout.KnownLandEdgeAt(step.Origin,step.Target):null;
            return edge??throw new ArgumentException("Timed command is not a legal known land crossing.",nameof(step));
        }

        // Local advisory read only. Every edge admitted by this scout is
        // also in its owner's union of observations: same land predicate,
        // same endpoint and incident-vertex knowledge. Do not materialize
        // the planetary prepared land index for a six-neighbor query.
        internal IReadOnlyList<PhysicalTacticalTileId> ReadKnownTimedNeighbors(
            CivilizationId owner,PhysicalWorkerId worker,PhysicalTacticalTileId origin)
        {
            var scout=Scout(owner,worker);
            if(scout.Position!=origin)return Array.Empty<PhysicalTacticalTileId>();
            var valid=new List<PhysicalTacticalTileId>(6);
            foreach(var id in Topology.Cells[checked((int)origin.FineStrategicCellId.Value-1)].AdjacentCellIds)
            {
                var target=new PhysicalTacticalTileId(Topology.Parameters,id);
                if(scout.KnownLandEdgeAt(origin,target).HasValue)valid.Add(target);
            }
            valid.Sort((a,b)=>a.FineStrategicCellId.Value.CompareTo(b.FineStrategicCellId.Value));
            return valid.AsReadOnly();
        }

        // Retain the legacy ordinal quote for historical calendars and
        // diagnostics. Zero explicitly denotes an unrequested legacy score.
        internal (int Effort,PhysicalTacticalEdgeId Edge) QuoteTimedStep(SuefFounderStep step,bool includeLegacyEffort=true)
        {
            var edge=RequireKnownTimedEdge(step);
            int effort=includeLegacyEffort?Scout(step.Owner,step.Worker).KnownStepEffort(step.Origin,step.Target)!.Value:0;
            return (effort,edge);
        }

        // Duration is the explicit calendar policy's frozen quote. Existing
        // pending progress can only be consumed, never replaced or requoted.
        internal uint SpendTimedCrossing(SuefFounderStep step,ulong duration,uint available,
            bool recomposedProposal=false)
        {
            if((_faultWorld is not null)!=recomposedProposal)
                throw new InvalidOperationException("Timed crossing requires its matching physical calendar.");
            if (duration==0UL || available==0U)
                throw new ArgumentException("Crossing needs positive duration and remaining time.");
            var edge=RequireKnownTimedEdge(step);
            var worker=Current.Workers.Workers.Single(w=>w.Id==step.Worker);
            var prior=Current.EdgeTravels.Pending.SingleOrDefault(p=>p.Worker==step.Worker);
            if (prior is not null && (prior.Owner!=step.Owner || prior.Source!=step.Origin ||
                prior.Destination!=step.Target || prior.Edge!=edge || prior.OriginalDurationMicro!=duration))
                throw new ArgumentException("Cannot replace or reprice pending crossing.");
            if (prior is null && worker.Activity==PhysicalWorkerActivity.Traveling)
                throw new ArgumentException("Traveling worker lacks canonical crossing.");
            ulong remaining=prior?.RemainingMicro ?? duration;
            uint spent=checked((uint)Math.Min(remaining,(ulong)available));
            if (remaining==spent)
            {
                if(CompleteStep(step,prior)!=SuefExplorationStepResult.Moved)
                    throw new InvalidOperationException("Known crossing did not complete.");
                return spent;
            }
            var pending=new FoundationPendingEdgeTravel(step.Worker,step.Owner,step.Origin,step.Target,
                edge,remaining-spent,duration)
                { SuefResumeActivity=prior?.SuefResumeActivity ?? worker.Activity };
            var traveling=worker.WithTacticalLocationAndActivity(step.Origin,worker.CellId,PhysicalWorkerActivity.Traveling);
            var census=new PhysicalWorkerRuntimeState(Current.Workers.Workers.Select(w=>w.Id==worker.Id?traveling:w),true,true);
            Current=new WorldState(Current.Revision,Current.WorldBinding,Current.Civilizations,
                Current.Territory,Current.Diplomacy,Current.Economy,Current.Population,Current.Warfare,
                census,Current.Transport,Current.Treasury,Current.CityResidences,PendingLedger(step.Worker,pending),
                Current.Constructions,Current.WorkerOrders,Current.ProductiveInfrastructure,Current.PurchasedDemography,
                Current.HumanEfficiency,Current.SuefExploration,Current.SuefEconomicCloseDigest,Current.SuefCapitalTracking);
            return spent;
        }

        // Called after ordinary verified publication adoption, using
        // only the private calendar's stationary interval union. No
        // user-supplied tile reveal and no retroactive market change.
        internal void AdvanceVerifiedPassiveExploration(WorldState accepted,
            IReadOnlyDictionary<SuefPassiveExplorationLedger.Site,ulong> occupied)
        {
            if(_faultWorld is null||!ReferenceEquals(Current,accepted)||accepted.Revision==0UL||
                accepted.Revision!=accepted.Treasury.LastSettledEconomicCycleOrdinal||
                accepted.SuefEconomicCloseDigest is null||accepted.SuefExploration is not { } exploration||
                occupied.Keys.Any(s=>!accepted.Civilizations.Civilizations.Contains(s.Owner)||
                    s.Tile.FineGoldbergParameters!=Topology.Parameters||!s.Tile.IsValid||
                    s.Tile.FineStrategicCellId.Value>(ulong)Topology.Cells.Count||
                    _faultWorld.SurfaceAt(s.Tile.FineStrategicCellId)!=FoundationFineSurfaceKind.Land))
                throw new InvalidOperationException("Require verified recomposed civilian close and local presence.");
            var ledger=(exploration.Passive??SuefPassiveExplorationLedger.Empty).Advance(Topology,occupied).Ledger;
            Current=new WorldState(accepted.Revision,accepted.WorldBinding,accepted.Civilizations,accepted.Territory,
                accepted.Diplomacy,accepted.Economy,accepted.Population,accepted.Warfare,accepted.Workers,
                accepted.Transport,accepted.Treasury,accepted.CityResidences,accepted.EdgeTravels,accepted.Constructions,
                accepted.WorkerOrders,accepted.ProductiveInfrastructure,accepted.PurchasedDemography,accepted.HumanEfficiency,
                exploration.WithPassive(ledger),accepted.SuefEconomicCloseDigest,accepted.SuefCapitalTracking);
        }

        public SuefRevealedTerritorySnapshot Knowledge(CivilizationId owner)
        {
            if(!Current.Civilizations.Civilizations.Contains(owner))
                throw new ArgumentException("Unknown civilization scope.",nameof(owner));
            var exploration=Current.SuefExploration!;
            var observed=_territories.TryGetValue(owner,out var territory)?territory.Freeze():
                SuefRevealedTerritorySnapshot.EmptyFromScout(_scouts.Values.First().Scout);
            if (!observed.KnownTiles.SequenceEqual(exploration.KnownByWorkers(owner)))
                throw new InvalidOperationException("Exploration projection diverged from canonical state.");
            var military=exploration.MilitaryObservations.SingleOrDefault(r=>r.Owner==owner);
            if(military is not null)observed=observed.WithAdditionalKnownTiles(military.KnownTiles);
            var passive=exploration.Passive?.Known(owner);
            return passive is {Count:>0}?observed.WithAdditionalKnownTiles(passive):observed;
        }

        public (IReadOnlyList<PhysicalTacticalTileId> Land,IReadOnlyList<SuefPreparedLandCrossing> Crossings)
            KnownLand(CivilizationId owner)
        {
            var known=Knowledge(owner);
            return _land.Value.CaptureTerritory(known);
        }
    }
}
