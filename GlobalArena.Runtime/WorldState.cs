using GlobalArena.World;
using GlobalArena.Runtime.PersistentOrders;

namespace GlobalArena.Runtime;

public sealed partial class WorldState
{
    public ulong Revision { get; }

    public RuntimeWorldBinding? WorldBinding { get; }

    public bool IsWorldBound =>
        WorldBinding is not null;

    public CivilizationRuntimeState Civilizations { get; }

    public StrategicTerritoryRuntimeState Territory { get; }

    public BaselineDiplomacyRuntimeState Diplomacy { get; }

    public EconomyRuntimeState Economy { get; }

    public PopulationRuntimeState Population { get; }

    public WarfareRuntimeState Warfare { get; }

    public PhysicalWorkerRuntimeState Workers { get; }

    public SuefExplorationRuntimeState? SuefExploration { get; }

    // Non-null only for the explicitly published first SUEF economic close.
    public string? SuefEconomicCloseDigest { get; }
    internal SuefSurvivingCapitalLedger? SuefCapitalTracking { get; }

    /// <summary>
    /// Opt-in canonical city identities and workers' HOME cities (v16).
    /// Physical worker positions remain separate from residence.
    /// </summary>
    public FoundationCityResidenceRuntimeState CityResidences { get; }

    /// <summary>Opt-in v17 physical journeys still crossing an edge.</summary>
    public FoundationEdgeTravelRuntimeState EdgeTravels { get; }

    public FoundationConstructionRuntimeState Constructions { get; }

    public FoundationProductiveInfrastructureRuntimeState ProductiveInfrastructure { get; }

    public FoundationPurchasedDemographyRuntimeState PurchasedDemography { get; }
    public FoundationHumanEfficiencyRuntimeState? HumanEfficiency { get; }

    public FoundationWorkerOrderQueueSet WorkerOrders { get; }

    /// <summary>
    /// The complete hashed fine transport inventory, distinct from economic
    /// previews or caller-supplied routing inputs. Legacy worlds remain
    /// explicitly uninitialized until an opt-in topology-checked deployment.
    /// </summary>
    public PhysicalTransportInfrastructureRuntimeState Transport { get; }

    /// <summary>
    /// Opt-in authoritative money balances, distinct from market proposals.
    /// Every investment must debit a real pre-existing civilization account.
    /// </summary>
    public CivilizationTreasuryRuntimeState Treasury { get; }

    public static WorldState CreateInitial()
    {
        return new WorldState(
            revision: 0UL,
            worldBinding: null,
            CivilizationRuntimeState.Empty,
            StrategicTerritoryRuntimeState.Empty,
            BaselineDiplomacyRuntimeState.Empty,
            EconomyRuntimeState.Empty,
            PopulationRuntimeState.Uninitialized,
            WarfareRuntimeState.Empty,
            PhysicalWorkerRuntimeState.Uninitialized);
    }

    public static WorldState CreateBound(
        WorldGenerationResult generatedWorld)
    {
        return new WorldState(
            revision: 0UL,
            RuntimeWorldBinding.FromGeneratedWorld(
                generatedWorld),
            CivilizationRuntimeState.Empty,
            StrategicTerritoryRuntimeState.Empty,
            BaselineDiplomacyRuntimeState.Empty,
            EconomyRuntimeState.Empty,
            PopulationRuntimeState.Uninitialized,
            WarfareRuntimeState.Empty,
            PhysicalWorkerRuntimeState.Uninitialized);
    }

    /// <summary>Explicit new SUEF genesis, never a legacy migration.
    /// Founder facts must refer to actual land and a positive-area
    /// presentation board. Multiple founders may be supplied for tests;
    /// no starting population policy or automatic placement is embedded.
    /// No transport, money, exploration or movement replay is deployed.</summary>
    public static WorldState CreateSuefBound(SuefPreparedWorldGeography geography,
        CivilizationRuntimeState civilizations, PhysicalWorkerRuntimeState founders,
        SuefNutritionPolicy? nutrition = null, BaselineDiplomacyRuntimeState? openingDiplomacy = null)
    {
        ArgumentNullException.ThrowIfNull(geography);
        ArgumentNullException.ThrowIfNull(civilizations);
        ArgumentNullException.ThrowIfNull(founders);
        return CreateSuefGenesisCore(RuntimeWorldBinding.FromSuef(geography),geography.Boards,
            geography.Surface.Source.World.PhysicalTopology,geography.Surface.SurfaceAt,civilizations,founders,nutrition,openingDiplomacy);
    }

    // Only the trusted composition path can supply candidate founder
    // records. This is an opening snapshot, not a playable session yet.
    internal static WorldState CreateRecomposedSuefGenesis(SuefPreparedFaultWorld world,
        CivilizationRuntimeState civilizations,PhysicalWorkerRuntimeState founders,SuefNutritionPolicy? nutrition=null,
        BaselineDiplomacyRuntimeState? openingDiplomacy=null)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(civilizations);
        ArgumentNullException.ThrowIfNull(founders);
        return CreateSuefGenesisCore(RuntimeWorldBinding.FromRecomposedSuef(world),world.Donor.Boards,
            world.Topology,world.SurfaceAt,civilizations,founders,nutrition,openingDiplomacy);
    }

    private static WorldState CreateSuefGenesisCore(RuntimeWorldBinding binding,
        IReadOnlyDictionary<StrategicCellId,IReadOnlyList<StrategicCellId>> boards,
        StrategicTopology topology,Func<StrategicCellId,FoundationFineSurfaceKind> surfaceAt,
        CivilizationRuntimeState civilizations,PhysicalWorkerRuntimeState founders,SuefNutritionPolicy? nutrition,
        BaselineDiplomacyRuntimeState? openingDiplomacy)
    {
        if (civilizations.Civilizations.Count==0 || !founders.IsInitialized ||
            !founders.HasAuthoritativeTacticalLocations || !founders.HasAuthoritativeOccupations ||
            !founders.Workers.Select(w=>w.Owner).ToHashSet().SetEquals(civilizations.Civilizations))
            throw new ArgumentException("SUEF genesis requires a complete physical founder roster.",nameof(founders));
        foreach(var worker in founders.Workers)
        {
            var tile=worker.TacticalTileId!.Value;
            if (tile.FineGoldbergParameters!=topology.Parameters ||
                tile.FineStrategicCellId.Value>(ulong)topology.Cells.Count ||
                surfaceAt(tile.FineStrategicCellId)!=FoundationFineSurfaceKind.Land ||
                !boards.TryGetValue(worker.CellId,out var board) ||
                !board.Contains(tile.FineStrategicCellId) ||
                (worker.NatalNode.HasValue && worker.NatalNode!=tile) ||
                worker.NatalCity.HasValue || worker.UniformCityDemography)
                throw new ArgumentException("Founder must occupy actual SUEF land in an incident presentation region.",nameof(founders));
        }
        if(openingDiplomacy is not null &&
            (!civilizations.Civilizations.ToHashSet().SetEquals(openingDiplomacy.MandatoryWarRing)||
             openingDiplomacy.EliminatedCivilizations.Count!=0||
             openingDiplomacy.Relations.Any(r=>!openingDiplomacy.IsMandatoryWar(r.First,r.Second))))
            throw new ArgumentException("Opening diplomacy must be the complete founder ring with no voluntary relations.",nameof(openingDiplomacy));
        return new WorldState(0UL,binding,civilizations,StrategicTerritoryRuntimeState.Empty,
            openingDiplomacy??BaselineDiplomacyRuntimeState.Empty,EconomyRuntimeState.Empty,PopulationRuntimeState.Uninitialized,
            WarfareRuntimeState.Empty,founders,
            humanEfficiency:nutrition is null?null:new FoundationHumanEfficiencyRuntimeState(
                0UL,nutrition.Conversion,nutrition.BetaNumerator,nutrition.BetaDenominator,
                Array.Empty<FoundationWorkerEfficiencyRecord>(),appliesToProduction:true,inheritsNewbornEfficiency:true),
            suefExploration:SuefExplorationRuntimeState.Create(topology,founders));
    }

    public WorldState BindToWorld(
        WorldGenerationResult generatedWorld)
    {
        var binding =
            RuntimeWorldBinding.FromGeneratedWorld(
                generatedWorld);

        if (WorldBinding is not null)
        {
            if (WorldBinding == binding)
            {
                return this;
            }

            throw new InvalidOperationException(
                "WorldState is already bound to a different generated world.");
        }

        return new WorldState(
            Revision,
            binding,
            Civilizations,
            Territory,
            Diplomacy,
            Economy,
            Population,
            Warfare,
            Workers, Transport, Treasury, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    /// <summary>
    /// R84 explicit V1-to-fine-first pre-economic promotion. A fully placed
    /// worker census may be retained since tactical IDs and coarse regions
    /// are unchanged. Deployed V1 transport or monetary history may NOT be
    /// carried across a different physical geography. Existing saves and
    /// the legacy creation API remain byte-for-byte unchanged.
    /// </summary>
    public WorldState PromoteFineFirstBeforeTransport(
        WorldGenerationResult strategicWorld,
        PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography fine,
        FoundationFineFirstWorldgenIdentity signedGeography)
    {
        var evidence =
            FoundationFineFirstMigrationAdmission.InspectBeforeMigration(
                this, strategicWorld, incidence, fine, signedGeography);
        if (!Workers.HasAuthoritativeOccupations ||
            !Workers.HasAuthoritativeTacticalLocations)
            throw new InvalidOperationException(
                "Fine-first promotion needs a complete already-deployed " +
                "physical workforce to preserve tactical identities.");
        var binding = RuntimeWorldBinding.FromFineFirst(
            strategicWorld, incidence, fine, evidence.FineIdentity);
        return new WorldState(
            Revision, binding, Civilizations, Territory, Diplomacy, Economy,
            Population, Warfare, Workers, Transport, Treasury, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    /// <summary>
    /// R84 fine-first transport deployment is an explicit parallel to the
    /// V1 method. It needs matching signed G(fine) physical geography.
    /// Only seed-time deployment is permitted here: established economic
    /// journals and saves cannot be migrated through this API.
    /// </summary>
    public WorldState DeployInitialFineFirstPhysicalTransport(
        PhysicalTransportInfrastructureRuntimeState transport,
        WorldGenerationResult strategicWorld,
        PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography fine,
        FoundationFineFirstWorldgenIdentity signedGeography)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(strategicWorld);
        ArgumentNullException.ThrowIfNull(incidence);
        if (!Workers.HasAuthoritativeOccupations ||
            !transport.IsInitialized)
            throw new InvalidOperationException(
                "Fine-first transport deployment requires complete workers " +
                "and a complete new physical crossing inventory.");
        if (Transport.IsInitialized || Treasury.IsInitialized ||
            WorldBinding != RuntimeWorldBinding.FromFineFirst(
                strategicWorld, incidence, fine, signedGeography) ||
            transport.Edges.Count != incidence.FineTopology.Edges.Count ||
            !transport.IsInitialized)
            throw new InvalidOperationException(
                "Only a clean, identically signed fine-first world may " +
                "accept a complete new natural transport inventory.");
        var known = incidence.FineTopology.Edges.Select(edge =>
            new PhysicalTacticalEdgeId(
                incidence.Refinement.FineParameters, edge.Id)).ToHashSet();
        var roster = Civilizations.Civilizations.ToHashSet();
        if (transport.Edges.Any(edge =>
                !known.Remove(edge.Edge) ||
                edge.Edge.FineGoldbergParameters !=
                    incidence.Refinement.FineParameters ||
                edge.InfrastructureOwner.HasValue &&
                    !roster.Contains(edge.InfrastructureOwner.Value)) ||
            known.Count != 0)
            throw new InvalidOperationException(
                "Fine-first transport contains foreign, missing or " +
                "duplicated tactical crossings or owners.");
        return new WorldState(
            Revision, WorldBinding, Civilizations, Territory, Diplomacy,
            Economy, Population, Warfare, Workers, transport, Treasury, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    public WorldState WithCivilizations(
        CivilizationRuntimeState civilizations)
    {
        ArgumentNullException.ThrowIfNull(
            civilizations);

        return new WorldState(
            Revision,
            WorldBinding,
            civilizations,
            Territory,
            Diplomacy,
            Economy,
            Population,
            Warfare,
            Workers, Transport, Treasury, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    public WorldState WithTerritory(
        StrategicTerritoryRuntimeState territory)
    {
        ArgumentNullException.ThrowIfNull(
            territory);

        return new WorldState(
            Revision,
            WorldBinding,
            Civilizations,
            territory,
            Diplomacy,
            Economy,
            Population,
            Warfare,
            Workers, Transport, Treasury, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    public WorldState WithDiplomacy(
        BaselineDiplomacyRuntimeState diplomacy)
    {
        ArgumentNullException.ThrowIfNull(
            diplomacy);
        if(!Diplomacy.HasSameRingLifecycle(diplomacy)&&
            (Revision!=0UL||Diplomacy.MandatoryWarRing.Count!=0||diplomacy.EliminatedCivilizations.Count!=0))
            throw new InvalidOperationException("An established mandatory war ring cannot be replaced by ordinary diplomacy.");

        return new WorldState(
            Revision,
            WorldBinding,
            Civilizations,
            Territory,
            diplomacy,
            Economy,
            Population,
            Warfare,
            Workers, Transport, Treasury, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    // Trusted elimination is a separate transition from ordinary diplomacy.
    // No roster, treasury, historical title or acquisition record is deleted.
    // The caller must have established final elimination; an empty workforce
    // alone is not an automatic extinction policy.
    internal WorldState ApplyVerifiedCivilizationEliminations(IEnumerable<CivilizationId> eliminated)
    {
        var next=Diplomacy.AfterVerifiedEliminations(eliminated);
        if(ReferenceEquals(next,Diplomacy))return this;
        return CopyVerifiedLifecycleDiplomacy(next);
    }

    // Minimal lifecycle law for the existing verified conquest path.
    // No new combat, surrender, territory or victory mechanics.
    internal static BaselineDiplomacyRuntimeState DeriveVerifiedSurvivorDiplomacy(
        BaselineDiplomacyRuntimeState prior,PhysicalWorkerRuntimeState workers,WarfareRuntimeState warfare)
    {
        if(prior.ActiveWarRing.Count==0)return prior;
        var living=workers.Workers.Select(w=>w.Owner).Concat(
            warfare.Units.Where(u=>u.UnitType==0U||u.IsActiveSuefUnit).Select(u=>u.Owner)).ToHashSet();
        var eliminated=prior.ActiveWarRing.Where(c=>!living.Contains(c)).ToArray();
        return eliminated.Length==0?prior:prior.AfterVerifiedEliminations(eliminated);
    }

    internal WorldState CompleteVerifiedConquestLifecycle()
    {
        var next=DeriveVerifiedSurvivorDiplomacy(Diplomacy,Workers,Warfare);
        return ReferenceEquals(next,Diplomacy)?this:CopyVerifiedLifecycleDiplomacy(next);
    }

    // Private canonical copy, also used to verify conquest under its original
    // diplomacy before checking the subsequent survivor transition.
    private WorldState CopyVerifiedLifecycleDiplomacy(BaselineDiplomacyRuntimeState next)
        =>new WorldState(Revision,WorldBinding,Civilizations,Territory,next,Economy,Population,Warfare,
            Workers,Transport,Treasury,CityResidences,EdgeTravels,Constructions,WorkerOrders,ProductiveInfrastructure,
            PurchasedDemography,HumanEfficiency,SuefExploration,SuefEconomicCloseDigest,SuefCapitalTracking);

    public WorldState WithEconomy(
        EconomyRuntimeState economy)
    {
        ArgumentNullException.ThrowIfNull(
            economy);

        return new WorldState(
            Revision,
            WorldBinding,
            Civilizations,
            Territory,
            Diplomacy,
            economy,
            Population,
            Warfare,
            Workers, Transport, Treasury, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    /// <summary>
    /// Replaces the complete census. Once initialized, every economic point
    /// must have exactly one resident headcount, including zero-resident points.
    /// </summary>
    public WorldState WithPopulation(PopulationRuntimeState population)
    {
        ArgumentNullException.ThrowIfNull(population);
        RejectPopulationDowngrade(population);

        return new WorldState(
            Revision,
            WorldBinding,
            Civilizations,
            Territory,
            Diplomacy,
            Economy,
            population,
            Warfare,
            Workers, Transport, Treasury, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    /// <summary>
    /// Atomic replacement required when economic point identities or workforce
    /// change and an initialized census must be updated in the same snapshot.
    /// </summary>
    public WorldState WithEconomyAndPopulation(
        EconomyRuntimeState economy,
        PopulationRuntimeState population)
    {
        ArgumentNullException.ThrowIfNull(economy);
        ArgumentNullException.ThrowIfNull(population);
        RejectPopulationDowngrade(population);

        return new WorldState(
            Revision,
            WorldBinding,
            Civilizations,
            Territory,
            Diplomacy,
            economy,
            population,
            Warfare,
            Workers, Transport, Treasury, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    private void RejectPopulationDowngrade(PopulationRuntimeState next)
    {
        if (Population.IsInitialized && !next.IsInitialized)
            throw new InvalidOperationException(
                "An initialized population census cannot silently become uninitialized.");
    }

    public WorldState WithWarfare(
        WarfareRuntimeState warfare)
    {
        ArgumentNullException.ThrowIfNull(
            warfare);
        if(warfare.Units.Any(u=>u.Position?.River.HasValue==true||
            u.PendingPositionTravel?.Target.River.HasValue==true||u.WaitingTransport?.Position.River.HasValue==true))
            throw new InvalidOperationException("River military positions require the integrated publication contract.");

        return new WorldState(
            Revision,
            WorldBinding,
            Civilizations,
            Territory,
            Diplomacy,
            Economy,
            Population,
            warfare,
            Workers, Transport, Treasury, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    /// <summary>
    /// Explicitly replaces the canonical individual physical-worker census.
    /// The legacy aggregate population/economic point fields stay untouched.
    /// Initialization is a world-materialization operation; movement after
    /// setup must use the journaled authoritative movement turn phase.
    /// </summary>
    /// <summary>
    /// One-time explicit promotion to canonical cities and a complete HOME
    /// assignment for all physical workers. This is an immutable state
    /// transition; journal authorization will be added separately.
    /// </summary>
    public WorldState DeployInitialCityResidences(
        FoundationCityResidenceRuntimeState residenceLedger)
    {
        ArgumentNullException.ThrowIfNull(residenceLedger);
        if (CityResidences.IsInitialized || !residenceLedger.IsInitialized ||
            !Workers.HasAuthoritativeOccupations ||
            !Workers.HasAuthoritativeTacticalLocations)
            throw new InvalidOperationException(
                "City/residence promotion requires an existing authoritative physical workforce.");
        return new WorldState(
            Revision, WorldBinding, Civilizations, Territory, Diplomacy,
            Economy, Population, Warfare, Workers, Transport, Treasury,
            residenceLedger, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    public WorldState DeployInitialHumanEfficiency(ulong conversion, ulong betaNumerator, ulong betaDenominator, bool appliesToProduction = false, bool inheritsNewbornEfficiency = false)
    {
        if (HumanEfficiency is not null || !Treasury.IsInitialized || Treasury.HasClosedEconomicCycle ||
            !Workers.HasAuthoritativeOccupations || !WorkerOrders.IsInitialized)
            throw new InvalidOperationException("Human efficiency requires a fresh persistent economic world.");
        return CopyWithHumanEfficiency(new FoundationHumanEfficiencyRuntimeState(0, conversion,
            betaNumerator, betaDenominator, Array.Empty<FoundationWorkerEfficiencyRecord>(), appliesToProduction, inheritsNewbornEfficiency));
    }

    internal WorldState RecordAuditedHumanEfficiency(ulong cycle,
        IEnumerable<FoundationWorkerEfficiencyRecord> rows)
    {
        if (HumanEfficiency is null || Treasury.LastSettledEconomicCycleOrdinal != cycle)
            throw new InvalidOperationException("Human efficiency requires a verified economic close.");
        return CopyWithHumanEfficiency(HumanEfficiency.RecordClose(cycle, Workers.Workers, rows));
    }

    private WorldState CopyWithHumanEfficiency(FoundationHumanEfficiencyRuntimeState efficiency)
        => new WorldState(Revision, WorldBinding, Civilizations, Territory, Diplomacy,
            Economy, Population, Warfare, Workers, Transport, Treasury, CityResidences,
            EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, efficiency,
            SuefExploration,SuefEconomicCloseDigest,SuefCapitalTracking);

    public WorldState WithWorkers(PhysicalWorkerRuntimeState workers)
    {
        ArgumentNullException.ThrowIfNull(workers);
        if (WorldBinding?.IsSuefWorld==true)
        {
            if (ReferenceEquals(workers,Workers)) return this;
            throw new InvalidOperationException("SUEF worker mutation requires its own verified movement and workforce contract.");
        }
        if (WorldBinding is null && workers.IsInitialized)
            throw new InvalidOperationException(
                "Authoritative worker placement requires a bound generated world.");
        if (Workers.IsInitialized && !workers.IsInitialized)
            throw new InvalidOperationException(
                "An initialized worker census cannot silently become absent.");
        if (Workers.HasAuthoritativeTacticalLocations !=
            workers.HasAuthoritativeTacticalLocations)
            throw new InvalidOperationException(
                "Changing worker location schema requires explicit tactical deployment.");
        if (Workers.HasAuthoritativeOccupations !=
            workers.HasAuthoritativeOccupations)
            throw new InvalidOperationException(
                "Changing worker occupation schema requires explicit full-census classification.");
        return new WorldState(
            Revision, WorldBinding, Civilizations, Territory, Diplomacy,
            Economy, Population, Warfare, workers, Transport, Treasury, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    /// <summary>
    /// Explicit, world-bound v9 -> v10 deployment. Every submitted
    /// worker already has an individually chosen *real* fine cell whose
    /// incidence includes its previous coarse region. This API does not
    /// guess worker locations or silently migrate save files.
    /// </summary>
    public WorldState DeployTacticalWorkers(
        PhysicalWorkerRuntimeState tacticalWorkers,
        WorldGenerationResult generatedWorld,
        PhysicalTacticalIncidenceMap incidence)
    {
        ArgumentNullException.ThrowIfNull(tacticalWorkers);
        ArgumentNullException.ThrowIfNull(generatedWorld);
        ArgumentNullException.ThrowIfNull(incidence);
        if (WorldBinding is null || !Workers.IsInitialized ||
            Workers.HasAuthoritativeTacticalLocations ||
            !tacticalWorkers.IsInitialized ||
            !tacticalWorkers.HasAuthoritativeTacticalLocations)
            throw new InvalidOperationException(
                "Tactical deployment requires a bound v9 census and explicit complete v10 data.");
        if (WorldBinding != RuntimeWorldBinding.FromGeneratedWorld(generatedWorld) ||
            incidence.Refinement.CoarseParameters !=
                generatedWorld.Request.StrategicParameters ||
            incidence.CoarseTopology.Cells.Count !=
                checked((int)WorldBinding.StrategicCellCount))
            throw new InvalidOperationException(
                "Tactical topology does not match this exact bound generated world.");
        if (Workers.Workers.Count != tacticalWorkers.Workers.Count)
            throw new InvalidOperationException("Tactical deployment cannot add or remove workers.");

        for (var i = 0; i < Workers.Workers.Count; i++)
        {
            var original = Workers.Workers[i];
            var updated = tacticalWorkers.Workers[i];
            if (original.Id != updated.Id || original.Owner != updated.Owner ||
                original.CellId != updated.CellId ||
                original.Activity != updated.Activity ||
                original.Commodity != updated.Commodity ||
                original.OutputMicroPerTurn != updated.OutputMicroPerTurn ||
                original.DemandMultiplierMicro != updated.DemandMultiplierMicro)
                throw new InvalidOperationException(
                    "Tactical deployment may only add fine locations, not rewrite worker facts.");
            var tile = updated.TacticalTileId!.Value;
            if (tile.FineGoldbergParameters != incidence.Refinement.FineParameters)
                throw new InvalidOperationException(
                    "Tactical worker position belongs to a different refinement.");
            var entry = incidence.TileIncidences[
                checked((int)tile.FineStrategicCellId.Value - 1)];
            if (!entry.IncidentCoarseCellIds.Contains(original.CellId))
                throw new InvalidOperationException(
                    "Worker's fine position is not incident to its prior coarse region.");
        }
        return new WorldState(
            Revision, WorldBinding, Civilizations, Territory, Diplomacy,
            Economy, Population, Warfare, tacticalWorkers, Transport, Treasury, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    /// <summary>
    /// Explicit v10->v11 all-worker productive classification. Does not
    /// invent workforce, output, production, demand, commodity or positions.
    /// Classification may only occur at a schema migration boundary,
    /// never implicitly from a commodity or a rendering component.
    /// </summary>
    public WorldState ClassifyTacticalWorkerOccupations(
        IReadOnlyDictionary<PhysicalWorkerId, PhysicalWorkerOccupation> assignments)
    {
        ArgumentNullException.ThrowIfNull(assignments);
        if (WorldBinding is null || !Workers.IsInitialized ||
            !Workers.HasAuthoritativeTacticalLocations ||
            Workers.HasAuthoritativeOccupations)
            throw new InvalidOperationException(
                "Occupation deployment requires an already-bound v10 fine worker census.");
        if (Workers.Workers.Count != assignments.Count ||
            Workers.Workers.Any(worker => !assignments.ContainsKey(worker.Id)) ||
            assignments.Keys.Any(id => !id.IsValid))
            throw new InvalidOperationException(
                "Every canonical physical worker needs exactly one occupation assignment.");

        var recategorized = new PhysicalWorkerRuntimeState(
            Workers.Workers.Select(worker =>
            {
                var occupation = assignments[worker.Id];
                if (!Enum.IsDefined(occupation) ||
                    (worker.Activity == PhysicalWorkerActivity.Producing &&
                        occupation == PhysicalWorkerOccupation.Unassigned))
                    throw new InvalidOperationException(
                        "Invalid or missing productive occupation for active worker.");
                return new PhysicalWorkerRuntimeRecord(
                    worker.Id, worker.Owner, worker.CellId,
                    worker.Commodity, worker.OutputMicroPerTurn,
                    worker.Activity, worker.DemandMultiplierMicro,
                    worker.TacticalTileId, occupation);
            }), tacticalLocationsAuthoritative: true,
            occupationsAuthoritative: true);
        return new WorldState(
            Revision, WorldBinding, Civilizations, Territory, Diplomacy,
            Economy, Population, Warfare, recategorized, Transport, Treasury, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    /// <summary>
    /// One-time explicit v11 -> v12 physical-transport deployment. Requires
    /// complete, canonical fine-topology evidence and a bound world; never
    /// derives natural rates, constructed ownership or tariff defaults.
    /// Future upgrades/captures MUST use a separate journaled turn phase.
    /// </summary>
    public WorldState DeployInitialPhysicalTransport(
        PhysicalTransportInfrastructureRuntimeState transport,
        WorldGenerationResult generatedWorld,
        PhysicalTacticalIncidenceMap incidence)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(generatedWorld);
        ArgumentNullException.ThrowIfNull(incidence);
        if (WorldBinding is null || !Workers.HasAuthoritativeOccupations ||
            Transport.IsInitialized || !transport.IsInitialized)
            throw new InvalidOperationException(
                "Physical transport deployment requires an unmodified " +
                "bound v11 worker world and an explicit initialized inventory.");
        if (WorldBinding != RuntimeWorldBinding.FromGeneratedWorld(
                generatedWorld) ||
            incidence.Refinement.CoarseParameters !=
                generatedWorld.Request.StrategicParameters ||
            transport.Edges.Count != incidence.FineTopology.Edges.Count)
            throw new InvalidOperationException(
                "Complete transport must match all and only the bound " +
                "fine Goldberg dual-graph crossings.");
        var fine = incidence.Refinement.FineParameters;
        var canonical = incidence.FineTopology.Edges
            .Select(edge => new PhysicalTacticalEdgeId(fine, edge.Id))
            .ToHashSet();
        var known = Civilizations.Civilizations.ToHashSet();
        if (transport.Edges.Any(row =>
                row.Edge.FineGoldbergParameters != fine ||
                !canonical.Remove(row.Edge) ||
                (row.InfrastructureOwner.HasValue &&
                    !known.Contains(row.InfrastructureOwner.Value))) ||
            canonical.Count != 0)
            throw new InvalidOperationException(
                "Transport contains missing/foreign crossings or owners " +
                "outside the authoritative civilization roster.");
        return new WorldState(
            Revision, WorldBinding, Civilizations, Territory, Diplomacy,
            Economy, Population, Warfare, Workers, transport, Treasury, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    /// <summary>
    /// One-time complete treasury deployment: every real civilization must
    /// have an explicitly financed opening account (zero is legitimate).
    /// This is NOT settlement of a hypothetical sale; an economic journal
    /// must later supply income before finance can increase organically.
    /// </summary>
    public WorldState DeployInitialTreasury(
        CivilizationTreasuryRuntimeState opening)
    {
        ArgumentNullException.ThrowIfNull(opening);
        if (WorldBinding is null || Treasury.IsInitialized ||
            !opening.IsInitialized || !Transport.HasMonetaryConstructionCosts ||
            opening.Accounts.Count != Civilizations.Civilizations.Count ||
            !opening.Accounts.Select(a => a.Civilization)
                .SequenceEqual(Civilizations.Civilizations))
            throw new InvalidOperationException(
                "Opening treasury requires one explicit account for each " +
                "civilization in an authoritative monetary world.");
        return new WorldState(
            Revision, WorldBinding, Civilizations, Territory, Diplomacy,
            Economy, Population, Warfare, Workers, Transport, opening, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    /// <summary>
    /// Called by the validated monetary investment event executor. Both
    /// the cash debit and edge capital investment are one immutable change;
    /// no commodity, labor or buyer inventory is touched.
    /// </summary>
    public WorldState RecordMonetaryInfrastructureInvestment(
        CivilizationId investor, PhysicalTacticalEdgeId edge,
        ulong moneyMicro)
    {
        if (!Treasury.IsInitialized || !Transport.HasMonetaryConstructionCosts)
            throw new InvalidOperationException(
                "Investments need authoritative treasury and quoted costs.");
        if (Constructions.IsInitialized)
            throw new InvalidOperationException("Immediate capital investment is disabled in construction-ledger worlds.");
        var newTransport = Transport.RecordMoneyInvestment(investor, edge, moneyMicro);
        var newTreasury = Treasury.DebitConstruction(investor, moneyMicro);
        return new WorldState(
            Revision, WorldBinding, Civilizations, Territory, Diplomacy,
            Economy, Population, Warfare, Workers, newTransport, newTreasury, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    /// <summary>
    /// This is an INTERNAL mutation capability, invoked only after a
    /// system-event executor independently recalculates and audits all
    /// real production, deliveries, market prices, taxes, tolls, and
    /// freight. Buyers have no wallets; goods never become stock.
    /// </summary>
    internal WorldState RecordAuditedNavalSettlement(
        ulong ordinal, IReadOnlyDictionary<CivilizationId, System.Numerics.BigInteger> debits)
    {
        if (!EdgeTravels.NavalCargoMicroPerWorker.HasValue)
            throw new InvalidOperationException("Naval settlement requires priced naval ledger.");
        var settled = Treasury.DebitVerifiedNavalSettlement(ordinal, debits);
        return new WorldState(
            Revision, WorldBinding, Civilizations, Territory, Diplomacy,
            Economy, Population, Warfare, Workers, Transport, settled, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    internal WorldState DebitAuditedDemographicPurchases(IReadOnlyDictionary<CivilizationId, ulong> debits)
    {
        if (!PurchasedDemography.IsInitialized)
            throw new InvalidOperationException("Purchased demography is not deployed.");
        var treasury = Treasury.DebitVerifiedDemographicPurchases(debits);
        return new WorldState(Revision, WorldBinding, Civilizations, Territory,
            Diplomacy, Economy, Population, Warfare, Workers, Transport, treasury,
            CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    // Only the verified journal executor calls this post-sale transition.
    internal WorldState PublishAuditedPurchasedBirths(
        IReadOnlyList<PhysicalWorkerRuntimeRecord> agedWorkers,
        IReadOnlyList<PhysicalWorkerRuntimeRecord> children)
    {
        if (!PurchasedDemography.IsInitialized ||
            !agedWorkers.Select(w => w.Id).SequenceEqual(Workers.Workers.Select(w => w.Id)))
            throw new InvalidOperationException("Purchased birth census must match the verified settled census.");
        ulong next = Workers.Workers.Select(w => w.Id.Value).DefaultIfEmpty(0UL).Max();
        foreach (var child in children)
        {
            if (child.Id.Value != checked(++next) || child.NatalNode is null ||
                child.NatalNode != child.TacticalTileId || child.NatalCity.HasValue ||
                child.Activity != PhysicalWorkerActivity.Other ||
                child.Occupation != PhysicalWorkerOccupation.Unassigned || child.BirthWaitTurns != 0UL)
                throw new InvalidOperationException("Invalid purchased newborn.");
        }
        var ledger = PurchasedDemography;
        foreach (var group in children.GroupBy(w => w.Owner).OrderBy(g => g.Key.Value))
            ledger = ledger.RecordAcquisitions(group.Key, (ulong)group.Count());
        var workers = new PhysicalWorkerRuntimeState(agedWorkers.Concat(children), true, true);
        var queues = new FoundationWorkerOrderQueueSet(WorkerOrders.Queues.Concat(
            children.Select(w => FoundationWorkerOrderQueue.Empty(w.Id, w.Owner))));
        return new WorldState(Revision, WorldBinding, Civilizations, Territory,
            Diplomacy, Economy, Population, Warfare, workers, Transport, Treasury,
            CityResidences, EdgeTravels, Constructions, queues, ProductiveInfrastructure, ledger, HumanEfficiency);
    }

    internal WorldState RecordAuditedEconomicCycle(
        ulong ordinal, string cargoUnitCode,
        IReadOnlyDictionary<CivilizationId, System.Numerics.BigInteger>
            verifiedCivilizationCreditsScaled,
        IEnumerable<CivilizationSettledFreightQuote> nextFreightQuotes,
        IEnumerable<CivilizationObservedMarketPrice>? observedPrices = null,
        IEnumerable<CivilizationSettledLogisticsResourceCargo>? logisticsCargo = null,
        CivilizationLogisticsCongestionMemory? congestionMemory = null)
    {
        if (WorldBinding is null || !Treasury.IsInitialized ||
            !Transport.HasMonetaryConstructionCosts ||
            !Workers.HasAuthoritativeOccupations)
            throw new InvalidOperationException(
                "Economic settlement needs a real bound market and treasury.");
        var settled = Treasury.CloseVerifiedEconomicCycle(
            ordinal, cargoUnitCode, verifiedCivilizationCreditsScaled,
            nextFreightQuotes, observedPrices, logisticsCargo, congestionMemory);
        return new WorldState(
            Revision, WorldBinding, Civilizations, Territory, Diplomacy,
            Economy, Population, Warfare, Workers, Transport, settled, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    /// <summary>
    /// State replacement used by the verified R167 transition executor.
    /// Exact worker positions and unfinished journeys change together.
    /// </summary>
    public WorldState WithPhysicalEdgeTravel(
        PhysicalWorkerRuntimeState workers,
        FoundationEdgeTravelRuntimeState journeys)
    {
        ArgumentNullException.ThrowIfNull(workers);
        ArgumentNullException.ThrowIfNull(journeys);
        if (!journeys.IsInitialized || !workers.HasAuthoritativeOccupations ||
            workers.Workers.Count != Workers.Workers.Count)
            throw new InvalidOperationException("Incomplete authoritative travel transition.");
        return new WorldState(
            Revision, WorldBinding, Civilizations, Territory, Diplomacy,
            Economy, Population, Warfare, workers, Transport, Treasury,
            CityResidences, journeys, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    // Snapshot-only deployment; no funding, progress or activation event yet.
    // Atomic funding transition; the event executor determines required Work.
    public WorldState FundConstruction(CivilizationId investor, PhysicalTacticalEdgeId edge,
        ulong moneyMicro, ulong requiredWorkMicro)
    {
        if (!Constructions.IsInitialized || !Treasury.IsInitialized ||
            requiredWorkMicro == 0UL || moneyMicro == 0UL ||
            Constructions.Projects.Any(p => p.Edge == edge && !p.IsActivated))
            throw new InvalidOperationException("Construction funding requires an enabled ledger and free project slot.");
        // Reuse the existing title, range and financeability validator.
        // Its immutable hypothetical transport result is deliberately discarded.
        _ = Transport.RecordMoneyInvestment(investor, edge, moneyMicro);
        var id = Constructions.Projects.Count == 0 ? 1UL :
            checked(Constructions.Projects.Max(p => p.Id) + 1UL);
        var project = new FoundationConstructionProject(id, edge, investor,
            moneyMicro, requiredWorkMicro, 0UL);
        var ledger = new FoundationConstructionRuntimeState(Constructions.Projects.Append(project));
        var treasury = Treasury.DebitConstruction(investor, moneyMicro);
        return new WorldState(Revision, WorldBinding, Civilizations, Territory,
            Diplomacy, Economy, Population, Warfare, Workers, Transport, treasury,
            CityResidences, EdgeTravels, ledger, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    // Completion-only conversion of already financed Work into physical capital.
    public WorldState ActivateCompletedConstruction(ulong projectId)
    {
        if (!Constructions.IsInitialized)
            throw new InvalidOperationException("Construction ledger is not initialized.");
        var project = Constructions.Projects.SingleOrDefault(p => p.Id == projectId);
        if (project is null || !project.IsComplete || project.IsActivated)
            throw new InvalidOperationException("Only a completed, unactivated project may be commissioned.");
        var transport = Transport.RecordMoneyInvestment(project.Investor, project.Edge,
            project.FundedMoneyMicro);
        var ledger = new FoundationConstructionRuntimeState(Constructions.Projects.Select(p =>
            p.Id == projectId ? p with { IsActivated = true } : p));
        return new WorldState(Revision, WorldBinding, Civilizations, Territory,
            Diplomacy, Economy, Population, Warfare, Workers, transport, Treasury,
            CityResidences, EdgeTravels, ledger, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    // Atomic productive funding, parallel to FundConstruction. Geography
    // and the effort quote are verified by the signed command executor.
    public WorldState FundProductiveConstruction(CivilizationId investor,
        FoundationProductiveTarget target, ulong moneyMicro, ulong requiredWorkMicro)
    {
        if (!ProductiveInfrastructure.IsInitialized || !Treasury.IsInitialized ||
            !Civilizations.Civilizations.Contains(investor))
            throw new InvalidOperationException("Productive funding requires a deployed ledger and real investor.");
        var ledger = ProductiveInfrastructure.Reserve(target, investor, moneyMicro, requiredWorkMicro);
        var treasury = Treasury.DebitConstruction(investor, moneyMicro);
        return new WorldState(Revision, WorldBinding, Civilizations, Territory,
            Diplomacy, Economy, Population, Warfare, Workers, Transport, treasury,
            CityResidences, EdgeTravels, Constructions, WorkerOrders, ledger, PurchasedDemography, HumanEfficiency);
    }

    // Narrow immutable transitions used by the shared, independently replayed calendar.
    public WorldState RecordProductiveConstructionWork(ulong projectId, ulong workMicro)
    {
        var ledger = ProductiveInfrastructure.RecordWork(projectId, workMicro);
        return new WorldState(Revision, WorldBinding, Civilizations, Territory,
            Diplomacy, Economy, Population, Warfare, Workers, Transport, Treasury,
            CityResidences, EdgeTravels, Constructions, WorkerOrders, ledger, PurchasedDemography, HumanEfficiency);
    }

    public WorldState ActivateCompletedProductiveConstruction(ulong projectId)
    {
        var ledger = ProductiveInfrastructure.Activate(projectId);
        return new WorldState(Revision, WorldBinding, Civilizations, Territory,
            Diplomacy, Economy, Population, Warfare, Workers, Transport, Treasury,
            CityResidences, EdgeTravels, Constructions, WorkerOrders, ledger, PurchasedDemography, HumanEfficiency);
    }

    // Empty initial deployment only. No caller can inject funded capital
    // into WorldState through this schema boundary.
    public WorldState DeployInitialProductiveInfrastructure(IEnumerable<FoundationProductiveReference> references)
    {
        if (ProductiveInfrastructure.IsInitialized || Treasury.HasClosedEconomicCycle)
            throw new InvalidOperationException("Productive infrastructure must be deployed before economic settlement.");
        var productive = FoundationProductiveInfrastructureRuntimeState.CreateEmpty(references);
        return new WorldState(Revision, WorldBinding, Civilizations, Territory, Diplomacy,
            Economy, Population, Warfare, Workers, Transport, Treasury, CityResidences,
            EdgeTravels, Constructions, WorkerOrders, productive, PurchasedDemography, HumanEfficiency);
    }

    // Opening only: no arbitrary historical counts or paid births can be
    // attached by a caller. Initial workers consume the first price indices.
    public WorldState DeployInitialPurchasedDemography(ulong initialMoneyMicro, ulong referenceAcquisitions)
    {
        if (PurchasedDemography.IsInitialized || !Treasury.IsInitialized || Treasury.HasClosedEconomicCycle ||
            !Workers.HasAuthoritativeOccupations || !Workers.HasAuthoritativeTacticalLocations ||
            Workers.Workers.Any(w => w.BirthWaitTurns.HasValue || w.UniformCityDemography))
            throw new InvalidOperationException("Purchased demography requires an unused opening census and treasury.");
        var ledger = FoundationPurchasedDemographyRuntimeState.CreateOpening(
            Civilizations.Civilizations.Select(c => (c, (ulong)Workers.Workers.Count(w => w.Owner == c))),
            initialMoneyMicro, referenceAcquisitions);
        var people = new PhysicalWorkerRuntimeState(Workers.Workers.Select(w => w.WithBirthWaitTurns(0UL)), true, true);
        return new WorldState(Revision, WorldBinding, Civilizations, Territory, Diplomacy,
            Economy, Population, Warfare, people, Transport, Treasury, CityResidences,
            EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, ledger, HumanEfficiency);
    }

    public WorldState WithConstructions(FoundationConstructionRuntimeState constructions)
    {
        ArgumentNullException.ThrowIfNull(constructions);
        if (!constructions.IsInitialized)
            throw new InvalidOperationException("Construction ledger cannot be removed.");
        // Existing projects cannot be erased, rewritten, regressed, or marked
        // activated through the generic progress replacement API.
        foreach (var prior in Constructions.Projects)
        {
            var next = constructions.Projects.SingleOrDefault(p => p.Id == prior.Id);
            if (next is null || next.Edge != prior.Edge || next.Investor != prior.Investor ||
                next.FundedMoneyMicro != prior.FundedMoneyMicro ||
                next.RequiredWorkMicro != prior.RequiredWorkMicro ||
                next.CompletedWorkMicro < prior.CompletedWorkMicro ||
                next.IsActivated != prior.IsActivated)
                throw new InvalidOperationException("Construction history cannot be rewritten.");
        }
        if (constructions.Projects.Any(p => p.IsActivated &&
            !Constructions.Projects.Any(old => old.Id == p.Id && old.IsActivated)))
            throw new InvalidOperationException("Activation requires the dedicated transition.");
        return new WorldState(Revision, WorldBinding, Civilizations, Territory,
            Diplomacy, Economy, Population, Warfare, Workers, Transport, Treasury,
            CityResidences, EdgeTravels, constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    /// <summary>Atomic append of journal-authorized births and empty individual queues.
    /// Existing worker facts, orders, trips and construction are preserved.
    /// The legacy complete-home schema is deliberately not a demographic authority.</summary>
    public WorldState AppendPhysicalBirths(IEnumerable<PhysicalWorkerRuntimeRecord> newborns) =>
        AppendPhysicalBirths(newborns, null);

    internal WorldState AppendPhysicalBirths(IEnumerable<PhysicalWorkerRuntimeRecord> newborns,
        IReadOnlyList<PhysicalWorkerId>? origins)
    {
        ArgumentNullException.ThrowIfNull(newborns);
        if (PurchasedDemography.IsInitialized)
            throw new InvalidOperationException("Purchased demography cannot append free births.");
        if (!WorkerOrders.IsInitialized || CityResidences.IsInitialized)
            throw new InvalidOperationException("Births require persistent physical queues without legacy home census.");
        var rows = newborns.ToArray();
        ulong next = Workers.Workers.Max(w => w.Id.Value);
        foreach (var child in rows)
        {
            if (child.Id.Value != checked(++next) || child.NatalNode is null ||
                child.NatalNode != child.TacticalTileId || child.NatalCity.HasValue ||
                child.Activity != PhysicalWorkerActivity.Other ||
                child.Occupation != PhysicalWorkerOccupation.Unassigned)
                throw new InvalidOperationException("Invalid newborn identity, origin or activity.");
        }
        var workers = new PhysicalWorkerRuntimeState(Workers.Workers.Concat(rows), true, true);
        var queues = new FoundationWorkerOrderQueueSet(WorkerOrders.Queues.Concat(
            rows.Select(w => FoundationWorkerOrderQueue.Empty(w.Id, w.Owner))));
        var efficiency = HumanEfficiency;
        if (efficiency?.InheritsNewbornEfficiency == true && rows.Length != 0)
        {
            if (efficiency.SourceCycle != Treasury.LastSettledEconomicCycleOrdinal ||
                efficiency.Records.Count != Workers.Workers.Count)
                throw new InvalidOperationException("Birth inheritance requires the complete current settled census.");
            efficiency = efficiency.RecordBirths(rows, origins);
        }
        return new WorldState(Revision, WorldBinding, Civilizations, Territory, Diplomacy,
            Economy, Population, Warfare, workers, Transport, Treasury, CityResidences,
            EdgeTravels, Constructions, queues, ProductiveInfrastructure, PurchasedDemography, efficiency);
    }

    public WorldState DeployInitialWorkerOrders()
    {
        if (WorkerOrders.IsInitialized || !Workers.HasAuthoritativeOccupations ||
            !Workers.HasAuthoritativeTacticalLocations || WorldBinding is null)
            throw new InvalidOperationException("Order deployment requires a bound canonical worker census.");
        var queues = new FoundationWorkerOrderQueueSet(Workers.Workers.Select(w =>
            FoundationWorkerOrderQueue.Empty(w.Id, w.Owner)));
        return CopyWithWorkerOrders(queues);
    }

    // Only validated value-model operations are exposed; no arbitrary ledger replacement.
    public WorldState InsertWorkerOrder(CivilizationId issuer, PhysicalWorkerId worker,
        int index, FoundationWorkerOrderKind kind, PhysicalTacticalTileId? destination = null,
        ulong? projectId = null, PhysicalWorkerOccupation? occupation = null, byte? crop = null)
        => CopyWithWorkerOrders(WorkerOrders.Insert(issuer, worker, index, kind, destination, projectId, occupation, crop));

    // R223.1 explicit per-worker opt-in. No implicit migration of legacy
    // continuous orders and no mutation of physical activity.
    public WorldState SetWorkerBaseActivity(CivilizationId issuer, PhysicalWorkerId worker,
        FoundationWorkerBaseActivity activity)
        => CopyWithWorkerOrders(WorkerOrders.SetBaseActivity(issuer, worker, activity));

    public WorldState RemoveWorkerOrder(CivilizationId issuer, PhysicalWorkerId worker, ulong id)
        => CopyWithWorkerOrders(WorkerOrders.Remove(issuer, worker, id));

    public WorldState ReorderWorkerOrder(CivilizationId issuer, PhysicalWorkerId worker, ulong id, int index)
        => CopyWithWorkerOrders(WorkerOrders.Reorder(issuer, worker, id, index));

    public WorldState StartWorkerOrder(CivilizationId owner, PhysicalWorkerId worker)
        => CopyWithWorkerOrders(WorkerOrders.StartHead(owner, worker));

    // An explicit interruption removes only the active head. An unfinished
    // crossing remains physically committed and finishes before new activity.
    public WorldState InterruptWorkerOrder(CivilizationId owner, PhysicalWorkerId worker, ulong id)
    {
        var next = CopyWithWorkerOrders(WorkerOrders.InterruptHead(owner, worker, id));
        var person = next.Workers.Workers.Single(w => w.Id == worker);
        if (next.EdgeTravels.Pending.Any(p => p.Worker == worker) ||
            next.EdgeTravels.NavalVoyages?.Any(v => v.Worker == worker) == true)
            return next.WithWorkers(new PhysicalWorkerRuntimeState(next.Workers.Workers.Select(w =>
                w.Id == worker ? w.WithTacticalAssignment(w.TacticalTileId!.Value, w.CellId,
                    PhysicalWorkerActivity.Traveling, PhysicalWorkerOccupation.Unassigned) : w),
                tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
        return next.WithWorkers(new PhysicalWorkerRuntimeState(next.Workers.Workers.Select(w =>
            w.Id == worker ? person.WithTacticalAssignment(person.TacticalTileId!.Value, person.CellId,
                PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned) : w),
            tacticalLocationsAuthoritative: true, occupationsAuthoritative: true));
    }

    public WorldState CompleteWorkerOrder(CivilizationId owner, PhysicalWorkerId worker, ulong id)
        => CopyWithWorkerOrders(WorkerOrders.CompleteHead(owner, worker, id));

    private WorldState CopyWithWorkerOrders(FoundationWorkerOrderQueueSet queues)
        => new WorldState(Revision, WorldBinding, Civilizations, Territory, Diplomacy,
            Economy, Population, Warfare, Workers, Transport, Treasury, CityResidences,
            EdgeTravels, Constructions, queues, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);

    public WorldState AdvanceRevision()
    {
        return new WorldState(
            checked(Revision + 1UL),
            WorldBinding,
            Civilizations,
            Territory,
            Diplomacy,
            Economy,
            Population,
            Warfare,
            Workers, Transport, Treasury, CityResidences, EdgeTravels, Constructions, WorkerOrders, ProductiveInfrastructure, PurchasedDemography, HumanEfficiency);
    }

    private WorldState(
        ulong revision,
        RuntimeWorldBinding? worldBinding,
        CivilizationRuntimeState civilizations,
        StrategicTerritoryRuntimeState territory,
        BaselineDiplomacyRuntimeState diplomacy,
        EconomyRuntimeState economy,
        PopulationRuntimeState population,
        WarfareRuntimeState warfare,
        PhysicalWorkerRuntimeState? workers = null,
        PhysicalTransportInfrastructureRuntimeState? transport = null,
        CivilizationTreasuryRuntimeState? treasury = null,
        FoundationCityResidenceRuntimeState? cityResidences = null,
        FoundationEdgeTravelRuntimeState? edgeTravels = null,
        FoundationConstructionRuntimeState? constructions = null,
        FoundationWorkerOrderQueueSet? workerOrders = null,
        FoundationProductiveInfrastructureRuntimeState? productiveInfrastructure = null,
        FoundationPurchasedDemographyRuntimeState? purchasedDemography = null,
        FoundationHumanEfficiencyRuntimeState? humanEfficiency = null,
        SuefExplorationRuntimeState? suefExploration = null,
        string? suefEconomicCloseDigest = null,
        SuefSurvivingCapitalLedger? suefCapitalTracking = null)
    {
        ArgumentNullException.ThrowIfNull(
            civilizations);

        ArgumentNullException.ThrowIfNull(
            territory);

        ArgumentNullException.ThrowIfNull(
            diplomacy);

        ArgumentNullException.ThrowIfNull(
            economy);

        ArgumentNullException.ThrowIfNull(
            population);

        ArgumentNullException.ThrowIfNull(
            warfare);

        var workerState = workers ?? PhysicalWorkerRuntimeState.Uninitialized;
        var transportState = transport ??
            PhysicalTransportInfrastructureRuntimeState.Uninitialized;
        var treasuryState = treasury ??
            CivilizationTreasuryRuntimeState.Uninitialized;
        var cityState = cityResidences ??
            FoundationCityResidenceRuntimeState.Uninitialized;
        var travelState = edgeTravels ??
            FoundationEdgeTravelRuntimeState.Uninitialized;

        ValidateCrossDomainInvariants(
            worldBinding,
            civilizations,
            territory,
            diplomacy,
            economy,
            population,
            warfare,
            workerState,
            transportState,
            treasuryState,
            cityState, travelState);

        Revision = revision;
        WorldBinding = worldBinding;
        Civilizations = civilizations;
        Territory = territory;
        Diplomacy = diplomacy;
        Economy = economy;
        Population = population;
        Warfare = warfare;
        Workers = workerState;
        if ((worldBinding?.IsSuefWorld==true) != (suefExploration is not null))
            throw new InvalidOperationException("SUEF exploration must be preserved by an explicit verified transition.");
        suefExploration?.RequireMatches(workerState);
        // Recomposition admits consecutive verified civilian closes,
        // never arbitrary revision changes or unrelated asset authority.
        if(worldBinding?.IsRecomposedSuefWorld==true &&
            (treasuryState.IsInitialized!=(revision!=0UL)||
             treasuryState.LastSettledEconomicCycleOrdinal!=revision||
             (revision!=0UL&&suefEconomicCloseDigest is null)||
             transportState.IsInitialized||warfare.Units.Count!=0||warfare.ConquestTitles.Count!=0||
             treasuryState.SuefIndustrialProjects.Any(p=>revision==0UL||p.OriginalInvestor.HasValue||!SuefIndustrialFamilies.IsMilitary(p.Family))||
             treasuryState.SuefElectricalProjects.Any(p=>revision==0UL||p.OriginalInvestor.HasValue)))
            throw new InvalidOperationException("Recomposed runtime currently admits only verified civilian closes, construction (including electrical) and purchased growth.");
        SuefExploration=suefExploration;
        SuefEconomicCloseDigest=suefEconomicCloseDigest;
        // Verified economic publication owns loss authority. Every state
        // copy still checks the cycle and (below) actual commissioned keys.
        if(suefCapitalTracking is not null && (worldBinding?.IsSuefWorld!=true ||
            !treasuryState.HasClosedEconomicCycle || suefCapitalTracking.SourceCycle!=revision))
            throw new InvalidOperationException("Invalid SUEF capital tracking state.");
        SuefCapitalTracking=suefCapitalTracking;
        if (suefEconomicCloseDigest is not null && (worldBinding?.IsSuefWorld!=true ||
            !treasuryState.HasClosedEconomicCycle || revision!=treasuryState.LastSettledEconomicCycleOrdinal ||
            suefEconomicCloseDigest.Length!=64 || !suefEconomicCloseDigest.All(Uri.IsHexDigit)))
            throw new InvalidOperationException("Invalid SUEF economic close identity.");
        if (worldBinding?.IsSuefWorld==true && treasuryState.IsInitialized!=(suefEconomicCloseDigest is not null))
            throw new InvalidOperationException("SUEF treasury requires verified close identity.");
        Transport = transportState;
        Treasury = treasuryState;
        CityResidences = cityState;
        EdgeTravels = travelState;
        Constructions = constructions ?? FoundationConstructionRuntimeState.Uninitialized;
        WorkerOrders = workerOrders ?? FoundationWorkerOrderQueueSet.Uninitialized;
        ProductiveInfrastructure = productiveInfrastructure ?? FoundationProductiveInfrastructureRuntimeState.Uninitialized;
        if(worldBinding?.IsRecomposedSuefWorld!=true&&
            ProductiveInfrastructure.Projects.Any(p=>p.LaborCapitalMoneyMicro!=0UL))
            throw new InvalidOperationException("Labor-only cultivation requires recomposed SUEF.");
        if(suefCapitalTracking is { Entries.Count: >0 } capital)
        {
            var gross=SuefSurvivingCapitalLedger.Commissioned(Constructions,ProductiveInfrastructure);
            foreach(var entry in capital.Entries)
            {
                if(!gross.TryGetValue(entry.Asset,out ulong commissioned))
                    throw new InvalidOperationException("Capital loss refers to an uncommissioned asset.");
                _=capital.Read(entry.Asset,commissioned);
            }
        }
        PurchasedDemography = purchasedDemography ?? FoundationPurchasedDemographyRuntimeState.Uninitialized;
        HumanEfficiency = humanEfficiency;
        if (HumanEfficiency is { } efficiency)
        {
            var ownersByWorker = workerState.Workers.ToDictionary(w => w.Id, w => w.Owner);
            bool suefNutrition=worldBinding?.IsSuefWorld==true;
            if ((!treasuryState.IsInitialized && !(suefNutrition && revision==0UL && efficiency.SourceCycle==0UL)) ||
                (suefNutrition && (!efficiency.AppliesToProduction || !efficiency.InheritsNewbornEfficiency)) ||
                !workerState.HasAuthoritativeOccupations ||
                efficiency.SourceCycle > treasuryState.LastSettledEconomicCycleOrdinal ||
                efficiency.Records.Any(r => !ownersByWorker.TryGetValue(r.Worker, out var owner) || owner != r.Owner) ||
                 efficiency.Inherited.Any(r => !ownersByWorker.TryGetValue(r.Worker, out var owner) || owner != r.Owner))
                throw new InvalidOperationException("Human efficiency ledger must refer to the canonical workforce.");
        }
        if (PurchasedDemography.IsInitialized)
        {
            bool suefPurchased=worldBinding?.IsSuefWorld==true;
            if ((!suefPurchased && (worldBinding?.IsFineFirstWorld != true || !WorkerOrders.IsInitialized)) ||
                (suefPurchased && (!treasuryState.HasClosedEconomicCycle || WorkerOrders.IsInitialized ||
                    PurchasedDemography.ReferenceAcquisitions!=1UL)) ||
                !treasuryState.IsInitialized || cityState.IsInitialized ||
                !workerState.HasAuthoritativeOccupations || !workerState.HasAuthoritativeTacticalLocations ||
                workerState.Workers.Any(w => w.UniformCityDemography ||
                    (suefPurchased ? w.BirthWaitTurns.HasValue : !w.BirthWaitTurns.HasValue)) ||
                !PurchasedDemography.Accounts.Select(a => a.Civilization).ToHashSet().SetEquals(civilizations.Civilizations))
                throw new InvalidOperationException("Purchased demography requires the complete signed persistent individual workforce.");
            if (treasuryState.Accounts.Any(a => a.TotalDemographicPurchaseDebitsScaled.Sign < 0))
                throw new InvalidOperationException("Invalid demographic outflow.");
            // Current population can change through conquest; lifetime
            // purchase indices still belong to the original acquirer.
            var acquisitionOwners=suefPurchased?suefExploration!.Observations.Select(r=>r.AcquisitionOwner):
                workerState.Workers.Select(w=>w.Owner);
            foreach (var group in acquisitionOwners.GroupBy(owner=>owner))
                if ((ulong)group.Count() > PurchasedDemography.Get(group.Key).HistoricalAcquisitions)
                    throw new InvalidOperationException("Living population exceeds historical acquisitions.");
        }
        if (ProductiveInfrastructure.IsInitialized && worldBinding?.IsSuefWorld!=true)
        {
            if (worldBinding?.IsFineFirstWorld != true || !workerState.HasAuthoritativeTacticalLocations ||
                !workerState.HasAuthoritativeOccupations || !transportState.HasMonetaryConstructionCosts ||
                !treasuryState.IsInitialized || !Constructions.IsInitialized || !WorkerOrders.IsInitialized)
                throw new InvalidOperationException("Productive capital requires signed persistent monetary world.");
            if (ProductiveInfrastructure.HasMineralReferences && worldBinding.HasMineralWorldIdentity != true)
                throw new InvalidOperationException("Mineral capital requires mineral-signed geography.");
            var fine = transportState.Edges[0].Edge.FineGoldbergParameters;
            var owners = civilizations.Civilizations.ToHashSet();
            foreach (var project in ProductiveInfrastructure.Projects)
                if (!owners.Contains(project.Investor) || project.OriginalInvestor.HasValue || project.Target.Node.FineGoldbergParameters != fine ||
                    project.Target.Node.FineStrategicCellId.Value > fine.StrategicCellCount)
                    throw new InvalidOperationException("Productive project must reference real physical node and civilization.");
        }
        if (WorkerOrders.IsInitialized)
        {
            if (worldBinding is null || !workerState.HasAuthoritativeTacticalLocations ||
                !workerState.HasAuthoritativeOccupations || WorkerOrders.Queues.Count != workerState.Workers.Count)
                throw new InvalidOperationException("Persistent orders require complete canonical worker census.");
            var people = workerState.Workers.ToDictionary(w => w.Id);
            var projects = Constructions.Projects.ToDictionary(p => p.Id);
            var productiveProjects = ProductiveInfrastructure.Projects.ToDictionary(p => p.Id);
            foreach (var queue in WorkerOrders.Queues)
            {
                if (!people.TryGetValue(queue.Worker, out var person) || person.Owner != queue.Owner)
                    throw new InvalidOperationException("Order queue owner or worker mismatch.");
                if (queue.BaseActivity?.Mineral is not null && worldBinding.HasMineralWorldIdentity != true)
                    throw new InvalidOperationException("Explicit mineral work requires mineral-signed geography.");
                var fine = person.TacticalTileId!.Value.FineGoldbergParameters;
                foreach (var order in queue.Orders)
                {
                    if (order.Destination is { } tile && (tile.FineGoldbergParameters != fine ||
                        tile.FineStrategicCellId.Value > fine.StrategicCellCount))
                        throw new InvalidOperationException("Order targets a foreign physical node.");
                    if (order.ProjectId is { } id)
                    {
                        bool valid = order.Kind == FoundationWorkerOrderKind.BuildProductive
                            ? productiveProjects.TryGetValue(id, out var productive) && productive.Investor == queue.Owner
                            : projects.TryGetValue(id, out var project) && project.Investor == queue.Owner;
                        if (!valid)
                            throw new InvalidOperationException("Order references an unknown or foreign typed construction project.");
                    }
                }
            }
        }
        // Until the SUEF deployment and replay contracts exist, no legacy
        // transition may install economic or movement ledgers in genesis.
        if (worldBinding?.IsSuefWorld==true && (transportState.IsInitialized ||
            cityState.IsInitialized ||
            WorkerOrders.IsInitialized))
            throw new InvalidOperationException("SUEF genesis does not admit legacy runtime ledgers.");
        if (worldBinding?.IsSuefWorld==true)
        {
            // Funded terrestrial projects are the single SUEF capital provenance. The
            // exact geography and ownership are admitted by the private
            // SUEF funding capability; legacy deployment stays disabled.
            if (Constructions.IsInitialized && (!treasuryState.HasClosedEconomicCycle ||
                Constructions.Projects.Count==0 ||
                Constructions.Projects.Any(p=>p.IsActivated!=p.IsComplete ||
                    p.Edge.FineGoldbergParameters!=worldBinding.SuefPhysicalParameters ||
                    (p.SuefRiverBank is { } bank && bank.Value>p.Edge.FineGoldbergParameters.StrategicCellCount) ||
                    !civilizations.Civilizations.Contains(p.Investor) || !civilizations.Civilizations.Contains(p.HistoricalInvestor))))
                throw new InvalidOperationException("Invalid SUEF construction ledger.");
            foreach(var group in Constructions.Projects.GroupBy(p=>(p.Edge,p.SuefRiverBank)))
            {
                if (group.Select(p=>p.Investor).Distinct().Count()!=1)
                    throw new InvalidOperationException("SUEF terrestrial capital requires consistent title.");
                // Includes reserved money, so activation can never overflow.
                _=group.Aggregate(0UL,(sum,p)=>checked(sum+p.FundedMoneyMicro));
            }
            bool laborOpening=revision==0UL&&!treasuryState.IsInitialized&&
                worldBinding.IsRecomposedSuefWorld&&ProductiveInfrastructure.Projects.All(p=>p.LaborCapitalMoneyMicro!=0UL&&p.FundedMoneyMicro==0UL);
            if(ProductiveInfrastructure.IsInitialized && ((!treasuryState.HasClosedEconomicCycle&&!laborOpening) ||
                ProductiveInfrastructure.Projects.Count==0 || ProductiveInfrastructure.Projects.Any(p=>
                    p.IsActivated!=p.IsComplete ||
                    p.Target.Node.FineGoldbergParameters!=worldBinding.SuefPhysicalParameters ||
                    p.Target.Node.FineStrategicCellId.Value>p.Target.Node.FineGoldbergParameters.StrategicCellCount ||
                    !civilizations.Civilizations.Contains(p.Investor) || !civilizations.Civilizations.Contains(p.HistoricalInvestor))))
                throw new InvalidOperationException("Invalid SUEF productive construction ledger.");
            if(treasuryState.SuefElectricalProjects.Any(p=>!p.IsValid ||
                !civilizations.Civilizations.Contains(p.Owner) || !civilizations.Civilizations.Contains(p.Investor) ||
                (p.Node is { } node && node.FineGoldbergParameters!=worldBinding.SuefPhysicalParameters) ||
                (p.Edge is { } edge && edge.FineGoldbergParameters!=worldBinding.SuefPhysicalParameters)))
                throw new InvalidOperationException("Invalid SUEF electrical construction ledger.");
            if(treasuryState.SuefIndustrialProjects.Any(p=>!p.IsValid ||
                !civilizations.Civilizations.Contains(p.Owner) || !civilizations.Civilizations.Contains(p.Investor) ||
                 p.Node.FineGoldbergParameters!=worldBinding.SuefPhysicalParameters))
                throw new InvalidOperationException("Invalid SUEF industrial construction ledger.");
            foreach(var account in treasuryState.Accounts)
            {
                if(!PurchasedDemography.IsInitialized && !account.TotalDemographicPurchaseDebitsScaled.IsZero)
                    throw new InvalidOperationException("SUEF demographic outflow needs its historical ledger.");
                var reserved=Constructions.Projects.Where(p=>p.HistoricalInvestor==account.Civilization)
                    .Aggregate(System.Numerics.BigInteger.Zero,(sum,p)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(p.FundedMoneyMicro));
                reserved=ProductiveInfrastructure.Projects.Where(p=>p.HistoricalInvestor==account.Civilization)
                    .Aggregate(reserved,(sum,p)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(p.FundedMoneyMicro));
                reserved=treasuryState.SuefElectricalProjects.Where(p=>p.Investor==account.Civilization)
                    .Aggregate(reserved,(sum,p)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(p.FundedMoneyMicro));
                reserved=treasuryState.SuefIndustrialProjects.Where(p=>p.Investor==account.Civilization)
                    .Aggregate(reserved,(sum,p)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(p.FundedMoneyMicro));
                if (reserved!=account.TotalInfrastructureInvestmentScaled)
                    throw new InvalidOperationException("SUEF reserved projects must reconcile to exact treasury debits.");
            }
        }
        else if(treasuryState.SuefElectricalProjects.Count!=0 || treasuryState.SuefIndustrialProjects.Count!=0)
            throw new InvalidOperationException("Electrical and industrial capital require SUEF world.");
        else if (Constructions.IsInitialized)
        {
            if (worldBinding is null || !treasuryState.IsInitialized || !transportState.HasMonetaryConstructionCosts)
                throw new InvalidOperationException("Construction ledger requires a bound monetary world.");
            var edges = transportState.Edges.ToDictionary(e => e.Edge);
            var owners = civilizations.Civilizations.ToHashSet();
            foreach (var project in Constructions.Projects)
                if (project.OriginalInvestor.HasValue || project.SuefRiverBank.HasValue || !owners.Contains(project.Investor) || !edges.TryGetValue(project.Edge, out var edge) ||
                    edge.NaturalConstructionCostMoneyMicro is not > 0UL || edge.CargoMicroAtReferenceLoad == ulong.MaxValue)
                    throw new InvalidOperationException("Construction project must reference a real financeable edge and civilization.");
        }
    }

    private static void ValidateCrossDomainInvariants(
        RuntimeWorldBinding? worldBinding,
        CivilizationRuntimeState civilizations,
        StrategicTerritoryRuntimeState territory,
        BaselineDiplomacyRuntimeState diplomacy,
        EconomyRuntimeState economy,
        PopulationRuntimeState population,
        WarfareRuntimeState warfare,
        PhysicalWorkerRuntimeState workers,
        PhysicalTransportInfrastructureRuntimeState transport,
        CivilizationTreasuryRuntimeState treasury,
        FoundationCityResidenceRuntimeState cityResidences,
        FoundationEdgeTravelRuntimeState edgeTravels)
    {
        var civilizationIds =
            civilizations
                .Civilizations
                .ToHashSet();
        if (cityResidences.IsInitialized)
        {
            if (worldBinding is null ||
                !workers.HasAuthoritativeTacticalLocations ||
                !workers.HasAuthoritativeOccupations ||
                cityResidences.Residences.Count != workers.Workers.Count)
                throw new InvalidOperationException(
                    "Canonical city residence requires complete v11 workers.");
            var owners = cityResidences.Cities.ToDictionary(c => c.Id);
            var actual = workers.Workers.ToDictionary(w => w.Id);
            var fine = workers.Workers.FirstOrDefault()?.TacticalTileId
                ?.FineGoldbergParameters;
            if (fine is null || cityResidences.Cities.Any(c =>
                    !civilizationIds.Contains(c.Owner) ||
                    c.Tile.FineGoldbergParameters != fine.Value ||
                    c.Tile.FineStrategicCellId.Value >
                        fine.Value.StrategicCellCount) ||
                cityResidences.Residences.Any(r =>
                    !actual.TryGetValue(r.Worker, out var person) ||
                    !owners.TryGetValue(r.HomeCity, out var home) ||
                    person.Owner != home.Owner))
                throw new InvalidOperationException(
                    "Each real worker must have exactly one valid owned city of residence.");
        }



        if (edgeTravels.IsInitialized)
        {
            if (worldBinding is null ||
                !workers.HasAuthoritativeTacticalLocations ||
                !workers.HasAuthoritativeOccupations ||
                (!worldBinding.IsSuefWorld && !transport.IsInitialized))
                throw new InvalidOperationException(
                    "Persistent edge travel requires a bound physical workforce and transport.");
            var people = workers.Workers.ToDictionary(w => w.Id);
            var edges = transport.Edges.Select(e => e.Edge).ToHashSet();
            if (worldBinding.IsSuefWorld && (edgeTravels.Pending.Count==0 || edgeTravels.NavalVoyages is not null ||
                !people.Values.Where(w=>w.Activity==PhysicalWorkerActivity.Traveling).Select(w=>w.Id)
                    .ToHashSet().SetEquals(edgeTravels.Pending.Select(p=>p.Worker))))
                throw new InvalidOperationException("SUEF pending land travel must cover exactly its travelers, without naval ledgers.");
            if (edgeTravels.PriorWork is { } prior)
            {
                var fine = workers.Workers.FirstOrDefault()?.TacticalTileId?.FineGoldbergParameters;
                if (fine is null || prior.Any(w => !civilizationIds.Contains(w.Owner) ||
                    w.Node.FineGoldbergParameters != fine.Value ||
                    w.Node.FineStrategicCellId.Value > fine.Value.StrategicCellCount))
                    throw new InvalidOperationException("Previous naval work must reference real civilizations and physical nodes.");
            }
            if (edgeTravels.NavalVoyages is { } voyages)
                foreach (var voyage in voyages)
                {
                    if (!people.TryGetValue(voyage.Worker, out var sailor) ||
                        sailor.Owner != voyage.Owner ||
                        sailor.Activity != PhysicalWorkerActivity.Traveling ||
                        sailor.TacticalTileId is not { } at ||
                        at.FineGoldbergParameters != voyage.Origin.FineGoldbergParameters ||
                        !edges.Contains(voyage.EmbarkationEdge))
                        throw new InvalidOperationException("Naval voyage must agree with its living traveling worker and real embarkation edge.");
                    var crossing = edgeTravels.Pending.SingleOrDefault(p => p.Worker == voyage.Worker);
                    if (crossing is not null && crossing.OriginalDurationMicro != voyage.CrossingTimeMicro)
                        throw new InvalidOperationException("Naval crossing must retain its frozen vessel duration.");
                }
            foreach (var travel in edgeTravels.Pending)
            {
                if (!people.TryGetValue(travel.Worker, out var worker) ||
                    worker.Owner != travel.Owner ||
                    worker.TacticalTileId != travel.Source ||
                    worker.Activity != PhysicalWorkerActivity.Traveling ||
                    (worldBinding.IsSuefWorld
                        ? travel.SuefResumeActivity is null || travel.Edge.FineGoldbergParameters!=worldBinding.SuefPhysicalParameters ||
                            travel.Destination.FineStrategicCellId.Value>travel.Destination.FineGoldbergParameters.StrategicCellCount ||
                            travel.Edge.FineStrategicEdgeId.Value>travel.Edge.FineGoldbergParameters.StrategicCellCount*3UL-6UL
                        : travel.SuefResumeActivity is not null || !edges.Contains(travel.Edge)))
                    throw new InvalidOperationException(
                        "Pending journey must agree with its living worker, source and real edge.");
            }
        }
        else if (edgeTravels.Pending.Count != 0)
            throw new InvalidOperationException(
                "Uninitialized travel ledger must be empty.");

        if (treasury.IsInitialized)
        {
            if (worldBinding is null ||
                (worldBinding.IsSuefWorld ? transport.IsInitialized : !transport.HasMonetaryConstructionCosts) ||
                treasury.Accounts.Count != civilizationIds.Count ||
                treasury.Accounts.Any(account =>
                    !civilizationIds.Contains(account.Civilization) ||
                    (account.CashScaled.Sign < 0 && !treasury.LastNavalSettlementCycleOrdinal.HasValue &&
                        !(worldBinding.IsSuefWorld && treasury.LastSuefMaintenanceSettlementCycleOrdinal.HasValue)) ||
                    account.TotalNavalFareDebitsScaled.Sign < 0 ||
                    (account.TotalNavalFareDebitsScaled.Sign != 0 && !treasury.LastNavalSettlementCycleOrdinal.HasValue) ||
                    account.TotalInfrastructureInvestmentScaled.Sign < 0 ||
                    account.TotalSettledEconomicIncomeScaled.Sign < 0 ||
                    account.TotalSuefMaintenanceDebitsScaled.Sign < 0 ||
                     account.TotalSuefMilitaryPurchaseDebitsScaled.Sign < 0 ||
                    (!account.TotalSuefMaintenanceDebitsScaled.IsZero && !treasury.LastSuefMaintenanceSettlementCycleOrdinal.HasValue)))
                throw new InvalidOperationException(
                    "Authoritative treasury must match all real civilization " +
                    "identities, monetary transport and nonnegative money.");
        }
        else if (treasury.Accounts.Count != 0)
            throw new InvalidOperationException(
                "An uninitialized treasury cannot contain accounts.");

        if (treasury.LastNavalSettlementCycleOrdinal is { } navalOrdinal &&
            (navalOrdinal == 0UL || navalOrdinal > treasury.LastSettledEconomicCycleOrdinal ||
                !edgeTravels.NavalCargoMicroPerWorker.HasValue))
            throw new InvalidOperationException("Naval debit provenance requires priced naval world and closed cycle.");

        if(treasury.LastSuefMaintenanceSettlementCycleOrdinal is { } maintenanceOrdinal &&
            (worldBinding?.IsSuefWorld!=true || maintenanceOrdinal==0UL ||
             maintenanceOrdinal>treasury.LastSettledEconomicCycleOrdinal ||
             treasury.LastSettledEconomicCycleOrdinal-maintenanceOrdinal>1UL))
            throw new InvalidOperationException("Invalid SUEF maintenance settlement provenance.");

        if (treasury.HasClosedEconomicCycle)
        {
            var quotes = treasury.LastSettledFreightQuotes;
            var known = transport.Edges.Select(e => e.Edge).ToHashSet();
            if ((worldBinding?.IsSuefWorld==true
                    ? transport.IsInitialized ||
                        treasury.LastSettledLogisticsCargo is not null || treasury.LogisticsCongestionMemory is not null ||
                        treasury.LastNavalSettlementCycleOrdinal.HasValue || treasury.LocalPriceHistory is not null ||
                        treasury.Accounts.Any(a=>a.TotalDemographicPurchaseDebitsScaled.Sign<0 ||
                            a.CashScaled+a.TotalInfrastructureInvestmentScaled+a.TotalDemographicPurchaseDebitsScaled+
                                a.TotalSuefMaintenanceDebitsScaled+a.TotalSuefMilitaryPurchaseDebitsScaled!=a.TotalSettledEconomicIncomeScaled)
                    : !transport.IsInitialized) ||
                string.IsNullOrWhiteSpace(treasury.LastSettledCargoUnitCode) ||
                quotes.Count != known.Count ||
                quotes.Any(q => q is null || !q.Edge.IsValid ||
                    q.FreePhysicalCostMicroPerWholeCargoUnit == 0UL ||
                    q.ReferenceCargoMicro == 0UL || !known.Remove(q.Edge)) ||
                known.Count != 0)
                throw new InvalidOperationException(
                    "A closed economic cycle requires complete canonical " +
                    "freight memory tied to real physical crossings.");
        }
        else if (treasury.LastSettledFreightQuotes.Count != 0 ||
                 treasury.LastSettledCargoUnitCode is not null ||
                 treasury.LastSettledLogisticsCargo is not null ||
                 treasury.LogisticsCongestionMemory is not null)
            throw new InvalidOperationException(
                "Unsettled worlds cannot carry invented freight history.");

        if (transport.HasCommittedInvestments &&
            (!treasury.IsInitialized || !transport.HasMonetaryConstructionCosts ||
             transport.Edges.Any(row =>
                 row.NaturalConstructionCostMoneyMicro is not > 0UL ||
                 (row.CargoMicroAtReferenceLoad == ulong.MaxValue &&
                  row.CommittedInvestmentMoneyMicro.GetValueOrDefault() != 0UL))))
            throw new InvalidOperationException(
                "Committed improvements require a positive original monetary " +
                "reference, authoritative treasury and zero investment in open sea.");

        if (worldBinding is not null)
        {
            foreach (var civilization in
                civilizations.Records)
            {
                if (civilization.StartCellId
                    is StrategicCellId startCellId
                    && !worldBinding.Contains(
                        startCellId))
                {
                    throw new InvalidOperationException(
                        $"Civilization {civilization.Id.Value} references start cell {startCellId.Value}, which does not belong to the bound generated world.");
                }
            }
        }

        foreach (var control in
            territory.Controls)
        {
            if (!civilizationIds.Contains(
                control.Controller))
            {
                throw new InvalidOperationException(
                    $"Territorial controller {control.Controller.Value} is not present in the runtime civilization roster.");
            }

            if (worldBinding is not null
                && !worldBinding.Contains(
                    control.StrategicCellId))
            {
                throw new InvalidOperationException(
                    $"Territorial control references strategic cell {control.StrategicCellId.Value}, which does not belong to the bound generated world.");
            }
        }

        if(diplomacy.MandatoryWarRing.Count!=0&&!civilizationIds.SetEquals(diplomacy.MandatoryWarRing))
            throw new InvalidOperationException("Mandatory war ring must cover the complete founder roster.");

        // Final elimination cannot coexist with a living worker or military
        // unit. Destroyed independent units may remain as historical records.
        if(diplomacy.EliminatedCivilizations.Count!=0&&
            (workers.Workers.Any(w=>diplomacy.IsEliminated(w.Owner))||
             warfare.Units.Any(u=>diplomacy.IsEliminated(u.Owner)&&(u.UnitType==0U||u.IsActiveSuefUnit))))
            throw new InvalidOperationException("Eliminated civilization still owns living workers or military units.");

        foreach (var relation in
            diplomacy.Relations)
        {
            if (!civilizationIds.Contains(
                relation.First))
            {
                throw new InvalidOperationException(
                    $"Diplomacy participant {relation.First.Value} is not present in the runtime civilization roster.");
            }

            if (!civilizationIds.Contains(
                relation.Second))
            {
                throw new InvalidOperationException(
                    $"Diplomacy participant {relation.Second.Value} is not present in the runtime civilization roster.");
            }
        }

        foreach (var point in
            economy.EconomicPoints)
        {
            if (!civilizationIds.Contains(
                point.Owner))
            {
                throw new InvalidOperationException(
                    $"Economic point owner {point.Owner.Value} is not present in the runtime civilization roster.");
            }

            if (worldBinding is not null
                && !worldBinding.Contains(
                    point.StrategicCellId))
            {
                throw new InvalidOperationException(
                    $"Economic point {point.Id.Value} references strategic cell {point.StrategicCellId.Value}, which does not belong to the bound generated world.");
            }
        }

        if (population.IsInitialized)
        {
            if (population.PointPopulations.Count != economy.EconomicPoints.Count)
                throw new InvalidOperationException(
                    "Initialized population census must contain exactly one entry per economic point.");

            for (var index = 0; index < economy.EconomicPoints.Count; index++)
            {
                var economicPoint = economy.EconomicPoints[index];
                var census = population.PointPopulations[index];

                if (census.EconomicPointId != economicPoint.Id)
                    throw new InvalidOperationException(
                        "Initialized population census must reference precisely the existing economic points.");

                if (census.Residents < economicPoint.Workforce)
                    throw new InvalidOperationException(
                        $"Economic point {economicPoint.Id.Value} cannot have more workers than residents.");
            }
        }
        else if (population.PointPopulations.Count != 0)
        {
            throw new InvalidOperationException(
                "An uninitialized population census cannot contain resident records.");
        }

        if (workers.IsInitialized)
        {
            if (worldBinding is null)
                throw new InvalidOperationException(
                    "Authoritative physical workers need a world binding.");
            foreach (var worker in workers.Workers)
            {
                if (!civilizationIds.Contains(worker.Owner))
                    throw new InvalidOperationException(
                        $"Physical worker {worker.Id.Value} references an unknown civilization.");
                if (!worldBinding.Contains(worker.CellId))
                    throw new InvalidOperationException(
                        $"Physical worker {worker.Id.Value} is located outside the Goldberg world.");
                if (workers.HasAuthoritativeTacticalLocations)
                {
                    var fine = worker.TacticalTileId!.Value;
                    if (worldBinding.IsSuefWorld)
                    {
                        if (!fine.IsValid || fine.FineGoldbergParameters!=worldBinding.SuefPhysicalParameters ||
                            fine.FineStrategicCellId.Value>fine.FineGoldbergParameters.StrategicCellCount)
                            throw new InvalidOperationException("SUEF worker must use its exact bound physical topology.");
                    }
                    else if (!fine.IsValid ||
                        fine.FineGoldbergParameters.StrategicCellCount !=
                        checked((worldBinding.StrategicCellCount - 2UL) * 36UL + 2UL))
                        throw new InvalidOperationException(
                            "v10 worker position must use a scale-six physical Goldberg topology.");
                }
            }
        }
        else if (workers.Workers.Count != 0)
        {
            throw new InvalidOperationException(
                "An uninitialized physical worker census cannot contain records.");
        }

        if (transport.IsInitialized)
        {
            if (worldBinding is null || !workers.HasAuthoritativeOccupations)
                throw new InvalidOperationException(
                    "Hashed transport requires a bound v11 worker world.");
            if (transport.Edges.Any(row =>
                row.InfrastructureOwner.HasValue &&
                !civilizationIds.Contains(row.InfrastructureOwner.Value)))
                throw new InvalidOperationException(
                    "Hashed physical transport references a foreign civilization.");
        }

        if(warfare.ConquestTitles.Count!=0 && (worldBinding?.IsSuefWorld!=true ||
            warfare.ConquestTitles.Any(t=>!civilizationIds.Contains(t.Owner) ||
                t.Tile.FineGoldbergParameters!=worldBinding.SuefPhysicalParameters ||
                t.Tile.FineStrategicCellId.Value>t.Tile.FineGoldbergParameters.StrategicCellCount)))
            throw new InvalidOperationException("Conquest title outside bound physical world or civilization roster.");
        var tacticalUnits=warfare.Units.Where(u=>u.UnitType!=0U || u.Family.HasValue || u.Position.HasValue || u.Embarkation is not null || u.AirBase.HasValue || u.WaitingTransport is not null || u.PendingPositionTravel is not null || u.AcquisitionMoneyMicro!=0UL || u.IntegrityMicro!=MilitaryUnitRuntimeState.FullIntegrityMicro || !u.IntegrityResidual.IsZero).ToArray();
        bool BoundPosition(SuefMilitaryPosition p)=>p.IsValid&&p.Parameters==worldBinding?.SuefPhysicalParameters;
        bool BoundTile(PhysicalTacticalTileId t)=>t.IsValid&&t.FineGoldbergParameters==worldBinding?.SuefPhysicalParameters;
        if(tacticalUnits.Length!=0 && (worldBinding?.IsSuefWorld!=true ||
            tacticalUnits.Any(u=>u.UnitType==0U || u.Family is not { } f || !SuefIndustrialFamilies.IsMilitary(f) ||
                u.Position is not { } at || !BoundPosition(at) || u.AcquisitionMoneyMicro==0UL ||
                (at.River.HasValue&&(!u.IsAtSea||u.IsAir)) ||
                (u.Embarkation is { } e && (!WarfareRuntimeState.IsGroundFamily(f) && f!=SuefIndustrialFamily.Naval ||
                    !BoundTile(e.Port) || e.Port==at.Tile || e.LaunchCapitalMicro==0UL ||
                    (e.Submerged && f!=SuefIndustrialFamily.Naval))) ||
                (u.AirBase is { } air && (f!=SuefIndustrialFamily.Aeronautics || u.Embarkation is not null ||
                    !BoundTile(air))) ||
                (u.WaitingTransport is { } wait && (!WarfareRuntimeState.IsGroundFamily(f) || u.IsAtSea || u.IsAir ||
                    !BoundPosition(wait.Position) || wait.Position==at ||
                    !BoundTile(wait.Launch.Port) || wait.Launch.Port==wait.Position.Tile ||
                    wait.Launch.LaunchCapitalMicro==0UL || wait.Launch.Submerged)) ||
                (u.PendingPositionTravel is { } travel && (!u.IsActiveSuefUnit||u.IsAir||
                    (!WarfareRuntimeState.IsGroundFamily(f)&&!(u.IsAtSea&&(at.River.HasValue||travel.Target.River.HasValue)))||
                    !BoundPosition(travel.Target)||travel.Target==at||
                    travel.RemainingMicro==0UL||travel.RemainingMicro>=travel.OriginalDurationMicro)) ||
                u.IntegrityMicro>MilitaryUnitRuntimeState.FullIntegrityMicro || u.IntegrityResidual.Sign<0 ||
                (u.IntegrityMicro==0UL && !u.IntegrityResidual.IsZero)) ||
            tacticalUnits.Where(u=>u.IsActiveSuefUnit).GroupBy(u=>u.Position)
                .Any(g=>!WarfareRuntimeState.ValidTacticalSlot(g,WarfareRuntimeState.UnboundedFriendlyCapacity))))
            throw new InvalidOperationException("Invalid independent SUEF military unit.");
        foreach(var a in treasury.Accounts)
            if(a.TotalSuefMilitaryPurchaseDebitsScaled!=tacticalUnits.Where(u=>u.Owner==a.Civilization)
                .Aggregate(System.Numerics.BigInteger.Zero,(sum,u)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(u.AcquisitionMoneyMicro)))
                throw new InvalidOperationException("Military purchases must reconcile with acquired units.");
        foreach (var unit in
            warfare.Units)
        {
            if (!civilizationIds.Contains(
                unit.Owner))
            {
                throw new InvalidOperationException(
                    $"Military unit owner {unit.Owner.Value} is not present in the runtime civilization roster.");
            }

            if (worldBinding is not null
                && !worldBinding.Contains(
                    unit.StrategicCellId))
            {
                throw new InvalidOperationException(
                    $"Military unit {unit.Id.Value} references strategic cell {unit.StrategicCellId.Value}, which does not belong to the bound generated world.");
            }
        }
    }
}
