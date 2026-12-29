using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Numerics;
using System.Text;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Simulation;

public sealed class CanonicalWorldStateHasher
    : IWorldStateHasher
{
    // Legacy v8 hashes are byte-for-byte unchanged until worker census is initialized.
    public const uint FormatVersion = 8U;
    public const uint PhysicalWorkerFormatVersion = 9U;
    public const uint TacticalWorkerFormatVersion = 10U;
    public const uint OccupiedTacticalWorkerFormatVersion = 11U;
    // Only explicitly deployed physical infrastructure uses the v12 wire
    // extension; all old v8-v11 hashes remain byte-for-byte unchanged.
    public const uint PhysicalTransportFormatVersion = 12U;
    // Monetary capital quotes only: physical workers and materials are
    // not construction inputs. All v8-v12 bytes are unchanged.
    public const uint MonetaryConstructionFormatVersion = 13U;
    // First ACTUAL treasury debit activates canonical v14 edge progress.
    public const uint MonetaryInvestmentFormatVersion = 14U;
    // First verified sale+consumption settlement and trusted carry-forward
    // congestion activates v15 without modifying historical v8–v14 bytes.
    public const uint ClosedEconomicCycleFormatVersion = 15U;
    // Opt-in stable cities and worker HOME assignments. No old v8-v15
    // hash changes unless the canonical ledger has been deployed.
    public const uint CanonicalCityResidenceFormatVersion = 16U;
    // Only opt-in persisted journeys activate v17. Historical hashes stay stable.
    public const uint PersistedPhysicalTravelFormatVersion = 17U;
    public const uint PersistedConstructionFormatVersion = 18U;
    public const uint ActivatedConstructionFormatVersion = 19U;
    public const uint PersistentWorkerOrdersFormatVersion = 20U;

    public const uint NatalOriginsFormatVersion = 21U;
    public const uint CropIntentFormatVersion = 22U;
    public const uint BaseActivityFormatVersion = 23U;
    public const uint LocalPriceHistoryFormatVersion = 24U;
    public const uint IndividualDemographyFormatVersion = 25U;
    public const uint UniformCityDemographyFormatVersion = 26U;
    public const uint NavalVoyageFormatVersion = 27U;
    public const uint NavalPriorWorkFormatVersion = 28U;
    public const uint NavalCargoQuoteFormatVersion = 29U;
    public const uint NavalSettlementFormatVersion = 30U;
    public const uint ProductiveInfrastructureFormatVersion = 31U;
    public const uint PurchasedDemographyFormatVersion = 32U;
    public const uint PurchasedDemographyDebitFormatVersion = 33U;
    public const uint MineralBaseActivityFormatVersion = 34U;
    public const uint MineralProductiveCapitalFormatVersion = 35U;
    public const uint HumanEfficiencyFormatVersion = 36U;
    public const uint ProductiveHumanEfficiencyFormatVersion = 37U;
    public const uint InheritedHumanEfficiencyFormatVersion = 38U;
    public const uint SettledLogisticsCargoFormatVersion = 39U;
    public const uint LogisticsCongestionMemoryFormatVersion = 40U;
    public const uint ActiveLogisticsCongestionFormatVersion = 41U;
    public const uint GroundConsolidationFormatVersion = 42U;
    public const uint MaritimeAutonomyFormatVersion = 43U;
    public const uint LongitudinalCongestionExclusionFormatVersion = 44U;
    public const uint UniversalConsolidationFormatVersion = 45U;
    public const uint ProceduralRiverNavigationFormatVersion = 46U;
    public const uint ProgressiveNaturalCostsFormatVersion = 47U;
    public const uint ReducedTransferCostsFormatVersion = 48U;
    public const uint SuefExplorationFormatVersion = 49U;
    public const uint SuefFirstEconomicCloseFormatVersion = 50U;
    public const uint SuefPendingTravelFormatVersion = 51U;
    public const uint SuefReservedConstructionFormatVersion = 52U;
    public const uint SuefRiverBankConstructionFormatVersion = 53U;
    public const uint SuefProductiveConstructionFormatVersion = 54U;
    public const uint SuefPurchasedGrowthFormatVersion = 55U;
    public const uint SuefNutritionFormatVersion = 56U;
    public const uint SuefCapitalTrackingFormatVersion = 57U;
    public const uint SuefMaintenanceSettlementFormatVersion = 58U;
    public const uint SuefSignedMaintenanceSettlementFormatVersion = 59U;
    public const uint SuefElectricalCapitalFormatVersion = 60U;
    public const uint SuefIndustrialCapitalFormatVersion = 61U;
    public const uint SuefIndustrialLossFormatVersion = 62U;
    public const uint SuefIndependentMilitaryFormatVersion = 64U;
    public const uint SuefMilitaryIntegrityFormatVersion = 65U;
    public const uint SuefMilitaryEmbarkationFormatVersion = 66U;
    public const uint SuefMilitarySubmergedFormatVersion = 67U;
    public const uint SuefMilitaryAirFormatVersion = 68U;
    public const uint SuefMilitaryExplorationFormatVersion = 69U;
    public const uint SuefWaitingTransportFormatVersion = 70U;
    public const uint SuefConquestTitleFormatVersion = 71U;
    public const uint SuefWorkerConquestFormatVersion = 72U;
    public const uint SuefIndustrialConquestFormatVersion = 73U;
    public const uint SuefProductiveConquestFormatVersion = 74U;
    public const uint SuefGeneratorConquestFormatVersion = 75U;
    public const uint SuefEdgeConquestFormatVersion = 76U;
    public const uint SuefMilitaryPendingGroundTravelFormatVersion = 77U;
    public const uint SuefMilitaryQualifiedPositionFormatVersion = 78U;
    // Opt-in envelope preserves every underlying historical schema decision.
    public const uint MandatoryWarRingFormatVersion = 79U;
    public const uint MandatoryWarSuccessionFormatVersion = 80U;
    public const uint SuefInheritedLinguisticOriginFormatVersion = 81U;
    public const uint SuefLaborCapitalFormatVersion = 82U;
    public const uint SuefPassiveExplorationFormatVersion = 83U;

    private static readonly byte[] Magic =
    {
        (byte)'G',
        (byte)'A',
        (byte)'W',
        (byte)'S'
    };

    public WorldStateHash Compute(
        WorldState worldState)
    {
        using var profile = Foundation.FoundationTurnProfiler.Measure("canonical_hash");
        ArgumentNullException.ThrowIfNull(
            worldState);

        var version = worldState.Workers.Workers.Any(w => w.UniformCityDemography)
            ? UniformCityDemographyFormatVersion
            : worldState.Workers.Workers.Any(w => w.BirthWaitTurns.HasValue)
            ? IndividualDemographyFormatVersion
            : worldState.Treasury.LocalPriceHistory is not null
            ? LocalPriceHistoryFormatVersion
            : worldState.WorkerOrders.Queues.Any(q => q.BaseActivity is not null)
            ? BaseActivityFormatVersion
            : worldState.WorkerOrders.Queues.Any(q => q.Orders.Any(o => o.Crop.HasValue))
            ? CropIntentFormatVersion
            : worldState.Workers.Workers.Any(w => w.NatalNode.HasValue)
            ? NatalOriginsFormatVersion
            : worldState.WorkerOrders.IsInitialized
            ? PersistentWorkerOrdersFormatVersion
            : worldState.Constructions.IsInitialized
            ? (worldState.Constructions.Projects.Any(p => p.IsActivated)
                ? ActivatedConstructionFormatVersion : PersistedConstructionFormatVersion)
            : worldState.EdgeTravels.IsInitialized
            ? PersistedPhysicalTravelFormatVersion
            : worldState.CityResidences.IsInitialized
            ? CanonicalCityResidenceFormatVersion
            : worldState.Treasury.HasClosedEconomicCycle
            ? ClosedEconomicCycleFormatVersion
            : worldState.Transport.HasCommittedInvestments
                ? MonetaryInvestmentFormatVersion
            : worldState.Transport.HasMonetaryConstructionCosts
                ? MonetaryConstructionFormatVersion
                : worldState.Transport.IsInitialized
                    ? PhysicalTransportFormatVersion
            : worldState.Workers.IsInitialized
                ? worldState.Workers.HasAuthoritativeOccupations
                    ? OccupiedTacticalWorkerFormatVersion
                    : worldState.Workers.HasAuthoritativeTacticalLocations
                        ? TacticalWorkerFormatVersion : PhysicalWorkerFormatVersion
                : FormatVersion;

        // Keep the underlying legacy schema selection for all existing sections.
        // The opt-in envelope records that base version explicitly.
        bool hasDemographicDebits = worldState.PurchasedDemography.IsInitialized &&
            worldState.Treasury.Accounts.Any(a => a.TotalDemographicPurchaseDebitsScaled.Sign != 0);
        var mineralBases = worldState.WorkerOrders.Queues.Where(q => q.BaseActivity?.Mineral is not null).ToArray();
        var wireVersion = worldState.HumanEfficiency?.InheritsNewbornEfficiency == true ? InheritedHumanEfficiencyFormatVersion :
             worldState.HumanEfficiency?.AppliesToProduction == true ? ProductiveHumanEfficiencyFormatVersion :
            worldState.HumanEfficiency is not null ? HumanEfficiencyFormatVersion :
            worldState.ProductiveInfrastructure.HasMineralReferences ? MineralProductiveCapitalFormatVersion :
            mineralBases.Length != 0 ? MineralBaseActivityFormatVersion :
            hasDemographicDebits ? PurchasedDemographyDebitFormatVersion :
            worldState.PurchasedDemography.IsInitialized ? PurchasedDemographyFormatVersion :
            worldState.ProductiveInfrastructure.IsInitialized ? ProductiveInfrastructureFormatVersion :
            worldState.Treasury.LastNavalSettlementCycleOrdinal.HasValue ? NavalSettlementFormatVersion :
            worldState.EdgeTravels.NavalCargoMicroPerWorker.HasValue ? NavalCargoQuoteFormatVersion :
            worldState.EdgeTravels.PriorWork is not null ? NavalPriorWorkFormatVersion :
            worldState.EdgeTravels.NavalVoyages is null ? version : NavalVoyageFormatVersion;
        var baseWireVersion = wireVersion;
        if (worldState.Treasury.LastSettledLogisticsCargo is not null)
            wireVersion = SettledLogisticsCargoFormatVersion;
        if (worldState.Treasury.LogisticsCongestionMemory is not null)
            wireVersion = worldState.Treasury.LogisticsCongestionMemory.Policy.ApplyToMarket
                ? ActiveLogisticsCongestionFormatVersion : LogisticsCongestionMemoryFormatVersion;
        if (worldState.Treasury.LogisticsCongestionMemory?.Policy.GroundConsolidation is not null)
            wireVersion = GroundConsolidationFormatVersion;
        if (worldState.Treasury.LogisticsCongestionMemory?.Policy.MaritimeAutonomy is not null)
            wireVersion = MaritimeAutonomyFormatVersion;
        if (worldState.Treasury.LogisticsCongestionMemory?.Policy.ExcludeLongitudinalRiverCongestion == true)
            wireVersion = LongitudinalCongestionExclusionFormatVersion;
        if (worldState.Treasury.LogisticsCongestionMemory?.Policy.UniversalConsolidation is not null)
            wireVersion = UniversalConsolidationFormatVersion;
        if (worldState.Treasury.LogisticsCongestionMemory?.Policy.ProceduralRiverNavigation == true)
            wireVersion = ProceduralRiverNavigationFormatVersion;
        if (worldState.Treasury.LogisticsCongestionMemory?.Policy.ProgressiveNaturalCosts == true)
            wireVersion = ProgressiveNaturalCostsFormatVersion;
        if (worldState.Treasury.LogisticsCongestionMemory?.Policy.ReducedTransferCosts == true)
            wireVersion = ReducedTransferCostsFormatVersion;
        if (worldState.SuefExploration is not null)
            wireVersion = SuefExplorationFormatVersion;
        if (worldState.SuefEconomicCloseDigest is not null)
            wireVersion = SuefFirstEconomicCloseFormatVersion;
        if (worldState.SuefExploration is not null && worldState.EdgeTravels.IsInitialized)
            wireVersion = SuefPendingTravelFormatVersion;
        if (worldState.SuefExploration is not null && worldState.Constructions.IsInitialized)
            wireVersion = SuefReservedConstructionFormatVersion;
        if (worldState.SuefExploration is not null && worldState.Constructions.Projects.Any(p=>p.SuefRiverBank.HasValue))
            wireVersion = SuefRiverBankConstructionFormatVersion;
        if (worldState.SuefExploration is not null && worldState.ProductiveInfrastructure.IsInitialized)
            wireVersion = SuefProductiveConstructionFormatVersion;
        if (worldState.SuefExploration is not null && worldState.PurchasedDemography.IsInitialized)
            wireVersion = SuefPurchasedGrowthFormatVersion;
        if(worldState.SuefExploration is not null && worldState.HumanEfficiency is not null)
            wireVersion = SuefNutritionFormatVersion;
        if(worldState.SuefCapitalTracking is not null)
            wireVersion = SuefCapitalTrackingFormatVersion;
        if(worldState.Treasury.LastSuefMaintenanceSettlementCycleOrdinal.HasValue)
            wireVersion = SuefSignedMaintenanceSettlementFormatVersion;
        if(worldState.Treasury.SuefElectricalProjects.Count!=0)
            wireVersion = SuefElectricalCapitalFormatVersion;
        if(worldState.Treasury.SuefIndustrialProjects.Count!=0)
            wireVersion = SuefIndustrialCapitalFormatVersion;
        if(worldState.Treasury.SuefIndustrialProjects.Any(p=>p.LostMoneyMicro!=0UL || !p.LossResidual.IsZero))
            wireVersion = SuefIndustrialLossFormatVersion;
        var independent=worldState.Warfare.Units.Where(u=>u.UnitType!=0U).ToArray();
        if(independent.Length!=0)wireVersion=SuefIndependentMilitaryFormatVersion;
        if(independent.Any(u=>u.IntegrityMicro!=MilitaryUnitRuntimeState.FullIntegrityMicro || !u.IntegrityResidual.IsZero))
            wireVersion=SuefMilitaryIntegrityFormatVersion;
        if(independent.Any(u=>u.IsAtSea))wireVersion=SuefMilitaryEmbarkationFormatVersion;
        if(independent.Any(u=>u.IsSubmerged))wireVersion=SuefMilitarySubmergedFormatVersion;
        if(independent.Any(u=>u.IsAir))wireVersion=SuefMilitaryAirFormatVersion;
        if(worldState.SuefExploration is {MilitaryObservations.Count:>0})wireVersion=SuefMilitaryExplorationFormatVersion;
        if(independent.Any(u=>u.WaitingTransport is not null))wireVersion=SuefWaitingTransportFormatVersion;
        if(worldState.Warfare.ConquestTitles.Count!=0)wireVersion=SuefConquestTitleFormatVersion;
        if(worldState.SuefExploration?.Observations.Any(r=>r.AcquisitionOwner!=r.Owner)==true)wireVersion=SuefWorkerConquestFormatVersion;
        if(worldState.Treasury.SuefIndustrialProjects.Any(p=>p.OriginalInvestor.HasValue))wireVersion=SuefIndustrialConquestFormatVersion;
        if(worldState.ProductiveInfrastructure.Projects.Any(p=>p.OriginalInvestor.HasValue))wireVersion=SuefProductiveConquestFormatVersion;
        if(worldState.Treasury.SuefElectricalProjects.Any(p=>p.OriginalInvestor.HasValue))wireVersion=SuefGeneratorConquestFormatVersion;
        if(worldState.Constructions.Projects.Any(p=>p.OriginalInvestor.HasValue))wireVersion=SuefEdgeConquestFormatVersion;
        if(independent.Any(u=>u.PendingPositionTravel is not null))wireVersion=SuefMilitaryPendingGroundTravelFormatVersion;
        if(independent.Any(SuefMilitaryPositionEncoding.RequiresQualifiedFormat))wireVersion=SuefMilitaryQualifiedPositionFormatVersion;
        using var hash = new BufferedCanonicalHash();

        hash.AppendData(
            Magic);

        bool hasRing=worldState.Diplomacy.MandatoryWarRing.Count!=0;
        bool hasEliminations=worldState.Diplomacy.EliminatedCivilizations.Count!=0;
        uint publishedVersion=hasEliminations?MandatoryWarSuccessionFormatVersion:
            hasRing?MandatoryWarRingFormatVersion:wireVersion;
        var inheritedOrigins=worldState.SuefExploration?.Observations
            .Where(r=>r.LinguisticOriginOwner!=r.AcquisitionOwner).ToArray();
        var laborCapital=worldState.ProductiveInfrastructure.Projects.Where(p=>p.LaborCapitalMoneyMicro!=0UL).ToArray();
        var passive=worldState.SuefExploration?.Passive;
        if(passive is not null)AppendUInt32(hash,SuefPassiveExplorationFormatVersion);
        if(laborCapital.Length!=0)AppendUInt32(hash,SuefLaborCapitalFormatVersion);
        // Version 81 wraps the existing wire format, preserving every
        // previous conditional section, including ring and succession.
        if(inheritedOrigins is {Length:>0})
        {
            AppendUInt32(hash,SuefInheritedLinguisticOriginFormatVersion);
            AppendUInt32(hash,publishedVersion);
            publishedVersion=SuefInheritedLinguisticOriginFormatVersion;
        }
        else AppendUInt32(hash,publishedVersion);
        if(hasRing)AppendUInt32(hash,wireVersion);
        if(laborCapital.Length!=0)publishedVersion=SuefLaborCapitalFormatVersion;
        if(passive is not null)publishedVersion=SuefPassiveExplorationFormatVersion;
        AppendUInt32(hash, version);

        if (worldState.WorldBinding is null)
        {
            AppendUInt32(
                hash,
                0U);
        }
        else
        {
            AppendUInt32(
                hash,
                1U);

            AppendUInt32(
                hash,
                checked(
                    (uint)worldState
                        .WorldBinding
                        .WorldSignatureFormatVersion));

            hash.AppendData(
                Convert.FromHexString(
                    worldState
                        .WorldBinding
                        .WorldSignatureSha256Hex));

            AppendUInt64(
                hash,
                worldState
                    .WorldBinding
                    .StrategicCellCount);
        }

        AppendUInt64(
            hash,
            worldState.Revision);

        AppendUInt32(
            hash,
            10U);

        AppendUInt32(
            hash,
            checked(
                (uint)worldState
                    .Civilizations
                    .Records
                    .Count));

        foreach (var civilization in
            worldState
                .Civilizations
                .Records)
        {
            AppendUInt64(
                hash,
                civilization.Id.Value);

            if (civilization.StartCellId.HasValue)
            {
                AppendUInt32(
                    hash,
                    1U);

                AppendUInt64(
                    hash,
                    civilization
                        .StartCellId
                        .Value
                        .Value);
            }
            else
            {
                AppendUInt32(
                    hash,
                    0U);
            }
        }

        AppendUInt32(
            hash,
            15U);

        AppendUInt32(
            hash,
            checked(
                (uint)worldState
                    .Territory
                    .Controls
                    .Count));

        foreach (var control in
            worldState
                .Territory
                .Controls)
        {
            AppendUInt64(
                hash,
                control.StrategicCellId.Value);

            AppendUInt64(
                hash,
                control.Controller.Value);
        }

        AppendUInt32(
            hash,
            18U);

        AppendUInt32(
            hash,
            checked(
                (uint)worldState
                    .Diplomacy
                    .Relations
                    .Count));

        foreach (var relation in
            worldState
                .Diplomacy
                .Relations)
        {
            AppendUInt64(
                hash,
                relation.First.Value);

            AppendUInt64(
                hash,
                relation.Second.Value);

            AppendUInt32(
                hash,
                checked(
                    (uint)relation.Relation));
        }

        AppendUInt32(
            hash,
            20U);

        AppendUInt32(
            hash,
            checked(
                (uint)worldState
                    .Economy
                    .EconomicPoints
                    .Count));

        foreach (var point in
            worldState
                .Economy
                .EconomicPoints)
        {
            AppendUInt64(
                hash,
                point.Id.Value);

            AppendUInt64(
                hash,
                point.Owner.Value);

            AppendUInt64(
                hash,
                point.StrategicCellId.Value);

            AppendUInt64(
                hash,
                point.Workforce);

            AppendUInt32(
                hash,
                checked(
                    (uint)point
                        .ActivityAllocations
                        .Count));

            foreach (var allocation in
                point.ActivityAllocations)
            {
                AppendUInt32(
                    hash,
                    checked(
                        (uint)allocation.Kind));

                AppendUInt64(
                    hash,
                    allocation.Workforce);
            }
        }

        // Population is resident authoritative state in hash format v8.
        // The initialization bit differentiates an absent census from an
        // explicitly validated census containing zero residents/points.
        AppendUInt32(
            hash,
            25U);

        AppendUInt32(
            hash,
            worldState.Population.IsInitialized ? 1U : 0U);

        AppendUInt32(
            hash,
            checked((uint)worldState.Population.PointPopulations.Count));

        foreach (var population in worldState.Population.PointPopulations)
        {
            AppendUInt64(hash, population.EconomicPointId.Value);
            AppendUInt64(hash, population.Residents);
        }

        AppendUInt32(
            hash,
            30U);

        AppendUInt32(
            hash,
            checked(
                (uint)worldState
                    .Warfare
                    .Units
                    .Count));

        foreach (var unit in
            worldState
                .Warfare
                .Units)
        {
            AppendUInt64(
                hash,
                unit.Id.Value);

            AppendUInt64(
                hash,
                unit.Owner.Value);

            AppendUInt64(
                hash,
                unit.StrategicCellId.Value);
        }

        // New section is present ONLY in initialized individual-worker states.
        // Legacy absent-worker states retain exactly the original v8 bytes.
        if (worldState.Workers.IsInitialized)
        {
            AppendUInt32(hash, 35U);
            AppendUInt32(hash, 1U);
            AppendUInt32(hash, checked((uint)worldState.Workers.Workers.Count));
            foreach (var worker in worldState.Workers.Workers)
            {
                AppendUInt64(hash, worker.Id.Value);
                AppendUInt64(hash, worker.Owner.Value);
                AppendUInt64(hash, worker.CellId.Value);
                AppendUInt32(hash, worker.Commodity.Value);
                AppendUInt64(hash, worker.OutputMicroPerTurn);
                AppendUInt32(hash, (uint)worker.Activity);
                AppendUInt32(hash, worker.DemandMultiplierMicro);
                // v10 extends each canonical worker with QUALIFIED fine
                // geometry identity. v8/v9 byte streams are unchanged.
                if (version >= TacticalWorkerFormatVersion)
                {
                    var tile = worker.TacticalTileId ??
                        throw new InvalidOperationException(
                            "v10 worker census lacks an authoritative fine tile.");
                    AppendUInt32(hash, checked((uint)tile.FineGoldbergParameters.M));
                    AppendUInt32(hash, checked((uint)tile.FineGoldbergParameters.N));
                    AppendUInt64(hash, tile.FineStrategicCellId.Value);
                }
                // v11 explicitly adds a productive occupation code per
                // individual AFTER the v10 qualified fine geometry.
                // All old v8/v9/v10 byte streams remain unchanged.
                if (version >= OccupiedTacticalWorkerFormatVersion)
                    AppendUInt32(hash, (uint)(worker.Occupation ??
                        throw new InvalidOperationException(
                            "v11 worker has no authoritative productive occupation.")));
            }
        }

        // v12 transport data are canonical world facts, NOT preview quotes.
        // Include every crossing, natural base cost, cargo capacity, owner
        // and tariff. No freight surcharge or proposed market Q is hashed.
        if (worldState.Transport.IsInitialized)
        {
            AppendUInt32(hash, 40U);
            AppendUInt32(hash, 1U);
            AppendUInt32(hash, checked((uint)worldState.Transport.Edges.Count));
            foreach (var road in worldState.Transport.Edges)
            {
                AppendUInt32(hash, checked(
                    (uint)road.Edge.FineGoldbergParameters.M));
                AppendUInt32(hash, checked(
                    (uint)road.Edge.FineGoldbergParameters.N));
                AppendUInt64(hash, road.Edge.FineStrategicEdgeId.Value);
                AppendUInt32(hash, (uint)road.OwnershipKind);
                AppendUInt32(hash, road.InfrastructureOwner.HasValue ? 1U : 0U);
                if (road.InfrastructureOwner.HasValue)
                    AppendUInt64(hash, road.InfrastructureOwner.Value.Value);
                AppendUInt64(hash, road.FreePhysicalCostMicroPerWholeCargoUnit);
                AppendUInt64(hash, road.CargoMicroAtReferenceLoad);
                AppendUInt64(hash, road.ExternalTariffMicroPerWholeCargoUnit);
            }
        }

        if (worldState.Transport.HasMonetaryConstructionCosts)
        {
            AppendUInt32(hash, 41U);
            AppendUInt32(hash, 1U);
            AppendUInt32(hash, checked((uint)worldState.Transport.Edges.Count));
            foreach (var edge in worldState.Transport.Edges)
                AppendUInt64(hash, edge.NaturalConstructionCostMoneyMicro ??
                    throw new InvalidOperationException(
                        "A v13 monetary edge has no construction cost."));

            // Treasury may remain UNINITIALIZED while opening balances
            // are being explicitly deployed; those are not market sales.
            AppendUInt32(hash, 43U);
            AppendUInt32(hash, worldState.Treasury.IsInitialized ? 1U : 0U);
            if (worldState.Treasury.IsInitialized)
            {
                AppendUInt32(hash, checked((uint)worldState.Treasury.Accounts.Count));
                foreach (var account in worldState.Treasury.Accounts)
                {
                    AppendUInt64(hash, account.Civilization.Value);
                    if (worldState.Treasury.LastNavalSettlementCycleOrdinal.HasValue)
                    {
                        AppendUInt32(hash, account.CashScaled.Sign < 0 ? 1U : 0U);
                        AppendNonnegativeBigInteger(hash, System.Numerics.BigInteger.Abs(account.CashScaled));
                    }
                    else AppendNonnegativeBigInteger(hash, account.CashScaled);
                    AppendNonnegativeBigInteger(hash,
                        account.TotalInfrastructureInvestmentScaled);
                }
            }
        }

        if (worldState.Transport.HasCommittedInvestments)
        {
            AppendUInt32(hash, 42U);
            AppendUInt32(hash, 1U);
            AppendUInt32(hash, checked((uint)worldState.Transport.Edges.Count));
            foreach (var edge in worldState.Transport.Edges)
                AppendUInt64(hash, edge.CommittedInvestmentMoneyMicro ??
                    throw new InvalidOperationException(
                        "A v14 monetary investment ledger is incomplete."));
        }

        if (worldState.Treasury.HasClosedEconomicCycle)
        {
            var settled = worldState.Treasury;
            AppendUInt32(hash, 44U);
            AppendUInt32(hash, 1U);
            AppendUInt64(hash, settled.LastSettledEconomicCycleOrdinal);
            byte[] cargoCode = Encoding.UTF8.GetBytes(
                settled.LastSettledCargoUnitCode ??
                throw new InvalidOperationException(
                    "Closed market lacks a settled cargo unit."));
            AppendUInt32(hash, checked((uint)cargoCode.Length));
            hash.AppendData(cargoCode);
            AppendUInt32(hash, checked(
                (uint)settled.LastSettledFreightQuotes.Count));
            foreach (var quote in settled.LastSettledFreightQuotes)
            {
                AppendUInt32(hash, checked(
                    (uint)quote.Edge.FineGoldbergParameters.M));
                AppendUInt32(hash, checked(
                    (uint)quote.Edge.FineGoldbergParameters.N));
                AppendUInt64(hash, quote.Edge.FineStrategicEdgeId.Value);
                AppendUInt64(hash,
                    quote.FreePhysicalCostMicroPerWholeCargoUnit);
                AppendUInt64(hash, quote.ReferenceCargoMicro);
                AppendUInt64(hash,
                    quote.QuotedCongestionSurchargeMicroPerWholeCargoUnit);
            }
            AppendUInt32(hash, checked((uint)settled.Accounts.Count));
            foreach (var account in settled.Accounts)
            {
                AppendUInt64(hash, account.Civilization.Value);
                AppendNonnegativeBigInteger(hash,
                    account.TotalSettledEconomicIncomeScaled);
            }
        }

        if (worldState.CityResidences.IsInitialized)
        {
            var ledger = worldState.CityResidences;
            if (!ledger.IsInitialized)
                throw new InvalidOperationException(
                    "v16 must contain an authoritative residence ledger.");
            AppendUInt32(hash, 45U);
            AppendUInt32(hash, 1U);
            AppendUInt32(hash, checked((uint)ledger.Cities.Count));
            foreach (var city in ledger.Cities)
            {
                AppendUInt64(hash, city.Id.Value);
                AppendUInt64(hash, city.Owner.Value);
                AppendUInt32(hash, checked((uint)city.Tile.FineGoldbergParameters.M));
                AppendUInt32(hash, checked((uint)city.Tile.FineGoldbergParameters.N));
                AppendUInt64(hash, city.Tile.FineStrategicCellId.Value);
            }
            AppendUInt32(hash, checked((uint)ledger.Residences.Count));
            foreach (var entry in ledger.Residences)
            {
                AppendUInt64(hash, entry.Worker.Value);
                AppendUInt64(hash, entry.HomeCity.Value);
            }
        }

        if (worldState.EdgeTravels.IsInitialized)
        {
            AppendUInt32(hash, 46U);
            AppendUInt32(hash, 1U);
            AppendUInt32(hash, checked((uint)worldState.EdgeTravels.Pending.Count));
            foreach (var journey in worldState.EdgeTravels.Pending)
            {
                AppendUInt64(hash, journey.Worker.Value);
                AppendUInt64(hash, journey.Owner.Value);
                AppendUInt32(hash, checked((uint)journey.Source.FineGoldbergParameters.M));
                AppendUInt32(hash, checked((uint)journey.Source.FineGoldbergParameters.N));
                AppendUInt64(hash, journey.Source.FineStrategicCellId.Value);
                AppendUInt64(hash, journey.Destination.FineStrategicCellId.Value);
                AppendUInt64(hash, journey.Edge.FineStrategicEdgeId.Value);
                AppendUInt64(hash, journey.RemainingMicro);
                AppendUInt64(hash, journey.OriginalDurationMicro);
                if (worldState.SuefExploration is not null)
                    AppendUInt32(hash,(uint)(journey.SuefResumeActivity ?? throw new InvalidOperationException("Missing SUEF resume activity.")));
            }
        }

        if (worldState.Constructions.IsInitialized)
        {
            AppendUInt32(hash, 47U);
            AppendUInt32(hash, 1U);
            AppendUInt32(hash, checked((uint)worldState.Constructions.Projects.Count));
            foreach (var project in worldState.Constructions.Projects)
            {
                AppendUInt64(hash, project.Id);
                AppendUInt32(hash, checked((uint)project.Edge.FineGoldbergParameters.M));
                AppendUInt32(hash, checked((uint)project.Edge.FineGoldbergParameters.N));
                AppendUInt64(hash, project.Edge.FineStrategicEdgeId.Value);
                if (wireVersion is SuefRiverBankConstructionFormatVersion or SuefProductiveConstructionFormatVersion or SuefNutritionFormatVersion or SuefCapitalTrackingFormatVersion or SuefMaintenanceSettlementFormatVersion or SuefSignedMaintenanceSettlementFormatVersion or SuefElectricalCapitalFormatVersion or SuefIndustrialCapitalFormatVersion or SuefIndustrialLossFormatVersion or SuefIndependentMilitaryFormatVersion or SuefMilitaryIntegrityFormatVersion or SuefMilitaryEmbarkationFormatVersion or SuefMilitarySubmergedFormatVersion or SuefMilitaryAirFormatVersion or SuefMilitaryExplorationFormatVersion or SuefWaitingTransportFormatVersion or SuefConquestTitleFormatVersion or SuefWorkerConquestFormatVersion or SuefIndustrialConquestFormatVersion or SuefProductiveConquestFormatVersion or SuefGeneratorConquestFormatVersion or SuefEdgeConquestFormatVersion or SuefMilitaryPendingGroundTravelFormatVersion or SuefMilitaryQualifiedPositionFormatVersion)
                    AppendUInt64(hash,project.SuefRiverBank?.Value ?? 0UL);
                AppendUInt64(hash, project.Investor.Value);
                AppendUInt64(hash, project.FundedMoneyMicro);
                AppendUInt64(hash, project.RequiredWorkMicro);
                AppendUInt64(hash, project.CompletedWorkMicro);
                if (version >= ActivatedConstructionFormatVersion)
                    AppendUInt32(hash, project.IsActivated ? 1U : 0U);
            }
        }

        if (worldState.WorkerOrders.IsInitialized)
        {
            AppendUInt32(hash, 48U);
            AppendUInt32(hash, 1U);
            AppendUInt32(hash, checked((uint)worldState.WorkerOrders.Queues.Count));
            foreach (var queue in worldState.WorkerOrders.Queues)
            {
                AppendUInt64(hash, queue.Worker.Value);
                AppendUInt64(hash, queue.Owner.Value);
                AppendUInt64(hash, queue.NextId);
                AppendUInt32(hash, queue.ActiveOrderId.HasValue ? 1U : 0U);
                if (queue.ActiveOrderId.HasValue) AppendUInt64(hash, queue.ActiveOrderId.Value);
                AppendUInt32(hash, checked((uint)queue.Orders.Count));
                foreach (var order in queue.Orders)
                {
                    AppendUInt64(hash, order.Id);
                    AppendUInt32(hash, (uint)order.Kind);
                    AppendUInt32(hash, order.Destination.HasValue ? 1U : 0U);
                    if (order.Destination is { } tile)
                    {
                        AppendUInt32(hash, checked((uint)tile.FineGoldbergParameters.M));
                        AppendUInt32(hash, checked((uint)tile.FineGoldbergParameters.N));
                        AppendUInt64(hash, tile.FineStrategicCellId.Value);
                    }
                    AppendUInt32(hash, order.ProjectId.HasValue ? 1U : 0U);
                    if (order.ProjectId.HasValue) AppendUInt64(hash, order.ProjectId.Value);
                    AppendUInt32(hash, order.Occupation.HasValue ? 1U : 0U);
                    if (order.Occupation.HasValue) AppendUInt32(hash, (uint)order.Occupation.Value);
                    if (version >= CropIntentFormatVersion) AppendUInt32(hash, order.Crop.GetValueOrDefault());
                }
            }
        }

        if (version >= NatalOriginsFormatVersion)
        {
            AppendUInt32(hash, 49U);
            var origins = worldState.Workers.Workers.Where(w => w.NatalNode.HasValue).ToArray();
            AppendUInt32(hash, checked((uint)origins.Length));
            foreach (var w in origins)
            {
                var node = w.NatalNode!.Value;
                AppendUInt64(hash, w.Id.Value);
                AppendUInt32(hash, checked((uint)node.FineGoldbergParameters.M));
                AppendUInt32(hash, checked((uint)node.FineGoldbergParameters.N));
                AppendUInt64(hash, node.FineStrategicCellId.Value);
                AppendUInt32(hash, w.NatalCity.HasValue ? 1U : 0U);
                if (w.NatalCity.HasValue) AppendUInt64(hash, w.NatalCity.Value.Value);
            }
        }

        if (version >= BaseActivityFormatVersion)
        {
            AppendUInt32(hash, 50U);
            var bases = worldState.WorkerOrders.Queues.Where(q => q.BaseActivity is not null).ToArray();
            AppendUInt32(hash, checked((uint)bases.Length));
            foreach (var queue in bases)
            {
                var activity = queue.BaseActivity!;
                AppendUInt64(hash, queue.Worker.Value);
                AppendUInt32(hash, (uint)activity.Mode);
                AppendUInt32(hash, activity.Occupation.HasValue ? 1U : 0U);
                if (activity.Occupation.HasValue) AppendUInt32(hash, (uint)activity.Occupation.Value);
                AppendUInt32(hash, activity.Crop.GetValueOrDefault());
            }
        }

        if (worldState.Treasury.LocalPriceHistory is { } history)
        {
            AppendUInt32(hash, 51U);
            AppendUInt32(hash, checked((uint)history.Count));
            foreach (var p in history)
            {
                AppendUInt32(hash, checked((uint)p.Node.FineGoldbergParameters.M));
                AppendUInt32(hash, checked((uint)p.Node.FineGoldbergParameters.N));
                AppendUInt64(hash, p.Node.FineStrategicCellId.Value);
                AppendUInt64(hash, p.Commodity.Value);
                AppendUInt64(hash, p.PriceMicro);
                AppendUInt64(hash, p.ObservedCycleOrdinal);
            }
        }

        if (version == IndividualDemographyFormatVersion)
        {
            AppendUInt32(hash, 52U);
            AppendUInt32(hash, checked((uint)worldState.Workers.Workers.Count));
            foreach (var worker in worldState.Workers.Workers.OrderBy(w => w.Id.Value))
            {
                AppendUInt64(hash, worker.Id.Value);
                AppendUInt64(hash, worker.BirthWaitTurns ?? throw new InvalidOperationException("Missing demographic counter."));
            }
        }

        if (version == UniformCityDemographyFormatVersion)
        {
            AppendUInt32(hash, 53U);
            AppendUInt32(hash, 1U); // Uniform-city policy, no per-worker lottery history.
        }

        if (worldState.EdgeTravels.NavalVoyages is { } voyages)
        {
            AppendUInt32(hash, 54U);
            AppendUInt32(hash, checked((uint)voyages.Count));
            foreach (var voyage in voyages)
            {
                AppendUInt64(hash, voyage.Worker.Value);
                AppendUInt64(hash, voyage.Owner.Value);
                AppendUInt32(hash, checked((uint)voyage.Origin.FineGoldbergParameters.M));
                AppendUInt32(hash, checked((uint)voyage.Origin.FineGoldbergParameters.N));
                AppendUInt64(hash, voyage.Origin.FineStrategicCellId.Value);
                AppendUInt64(hash, voyage.EmbarkationEdge.FineStrategicEdgeId.Value);
                AppendUInt64(hash, voyage.EmbarkationTurn);
                AppendUInt64(hash, voyage.CrossingTimeMicro);
                AppendUInt64(hash, voyage.PaidNumerator);
                AppendUInt64(hash, voyage.PaidDenominator);
            }
        }

        if (worldState.EdgeTravels.PriorWork is { } prior)
        {
            AppendUInt32(hash, 55U);
            AppendUInt64(hash, worldState.EdgeTravels.PriorWorkTurn!.Value);
            AppendUInt32(hash, checked((uint)prior.Count));
            foreach (var w in prior)
            {
                AppendUInt32(hash, checked((uint)w.Node.FineGoldbergParameters.M));
                AppendUInt32(hash, checked((uint)w.Node.FineGoldbergParameters.N));
                AppendUInt64(hash, w.Node.FineStrategicCellId.Value);
                AppendUInt64(hash, w.Owner.Value);
                AppendUInt32(hash, w.StartMicro);
                AppendUInt32(hash, w.DurationMicro);
            }
        }

        if (worldState.EdgeTravels.NavalCargoMicroPerWorker is { } cargo)
        {
            AppendUInt32(hash, 56U);
            AppendUInt64(hash, cargo);
            AppendUInt32(hash, checked((uint)worldState.EdgeTravels.NavalVoyages!.Count));
            foreach (var voyage in worldState.EdgeTravels.NavalVoyages!)
            {
                AppendUInt64(hash, voyage.Worker.Value);
                AppendUInt64(hash, voyage.EmbarkationFreightMicroPerWholeCargo!.Value);
            }
        }

        if (worldState.Treasury.LastNavalSettlementCycleOrdinal is { } navalOrdinal)
        {
            AppendUInt32(hash, 57U);
            AppendUInt64(hash, navalOrdinal);
            AppendUInt32(hash, checked((uint)worldState.Treasury.Accounts.Count));
            foreach (var account in worldState.Treasury.Accounts)
            {
                AppendUInt64(hash, account.Civilization.Value);
                AppendNonnegativeBigInteger(hash, account.TotalNavalFareDebitsScaled);
            }
        }

        if (worldState.ProductiveInfrastructure.IsInitialized)
        {
            var productive = worldState.ProductiveInfrastructure;
            AppendUInt32(hash, 58U);
            AppendUInt32(hash, checked((uint)productive.References.Count));
            foreach (var reference in productive.References)
            {
                AppendUInt32(hash, (uint)reference.Activity);
                AppendUInt64(hash, reference.ConstructionMoneyMicro);
            }
            AppendUInt32(hash, checked((uint)productive.Projects.Count));
            foreach (var project in productive.Projects)
            {
                AppendUInt64(hash, project.Id);
                AppendUInt32(hash, checked((uint)project.Target.Node.FineGoldbergParameters.M));
                AppendUInt32(hash, checked((uint)project.Target.Node.FineGoldbergParameters.N));
                AppendUInt64(hash, project.Target.Node.FineStrategicCellId.Value);
                AppendUInt32(hash, (uint)project.Target.Activity);
                AppendUInt64(hash, project.Investor.Value);
                AppendUInt64(hash, project.FundedMoneyMicro);
                AppendUInt64(hash, project.RequiredWorkMicro);
                AppendUInt64(hash, project.CompletedWorkMicro);
                AppendUInt32(hash, project.IsActivated ? 1U : 0U);
            }
        }

        if (worldState.PurchasedDemography.IsInitialized)
        {
            var demographic = worldState.PurchasedDemography;
            AppendUInt32(hash, 59U);
            AppendUInt64(hash, demographic.InitialMoneyMicro);
            AppendUInt64(hash, demographic.ReferenceAcquisitions);
            AppendUInt32(hash, checked((uint)demographic.Accounts.Count));
            foreach (var account in demographic.Accounts)
            {
                AppendUInt64(hash, account.Civilization.Value);
                AppendUInt64(hash, account.InitialWorkers);
                AppendUInt64(hash, account.PurchasedWorkers);
                if (hasDemographicDebits)
                    AppendNonnegativeBigInteger(hash, worldState.Treasury.Get(account.Civilization).TotalDemographicPurchaseDebitsScaled);
            }
        }

        if (mineralBases.Length != 0)
        {
            AppendUInt32(hash, 60U);
            AppendUInt32(hash, checked((uint)mineralBases.Length));
            foreach (var queue in mineralBases)
            {
                AppendUInt64(hash, queue.Worker.Value);
                AppendUInt32(hash, (uint)queue.BaseActivity!.Mineral!.Value);
            }
        }

        if (worldState.ProductiveInfrastructure.HasMineralReferences)
        {
            // The existing section 58 carries amounts, activity, owner and
            // progress. This section binds the distinct mineral identities
            // to the same ordered references and project IDs.
            AppendUInt32(hash, 61U);
            var references = worldState.ProductiveInfrastructure.References.Where(r => r.Mineral.HasValue).ToArray();
            AppendUInt32(hash, checked((uint)references.Length));
            foreach (var reference in references)
            {
                AppendUInt32(hash, (uint)reference.Mineral!.Value);
                AppendUInt64(hash, reference.ConstructionMoneyMicro);
            }
            var projects = worldState.ProductiveInfrastructure.Projects.Where(p => p.Target.Mineral.HasValue).ToArray();
            AppendUInt32(hash, checked((uint)projects.Length));
            foreach (var project in projects)
            {
                AppendUInt64(hash, project.Id);
                AppendUInt32(hash, (uint)project.Target.Mineral!.Value);
            }
        }

        if (worldState.HumanEfficiency is { } efficiency)
        {
            AppendUInt32(hash, 62U);
            if (efficiency.AppliesToProduction) AppendUInt32(hash, 1U);
            AppendUInt64(hash, efficiency.SourceCycle);
            AppendUInt64(hash, efficiency.SubsistenceMicroPerWholeGood);
            AppendUInt64(hash, efficiency.BetaNumerator);
            AppendUInt64(hash, efficiency.BetaDenominator);
            AppendUInt32(hash, checked((uint)efficiency.Records.Count));
            foreach (var row in efficiency.Records)
            {
                AppendUInt64(hash, row.Worker.Value);
                AppendUInt64(hash, row.Owner.Value);
                AppendNonnegativeBigInteger(hash, row.EfficiencyMicro);
            }
            if (efficiency.InheritsNewbornEfficiency)
            {
                AppendUInt32(hash, 1U);
                AppendUInt32(hash, checked((uint)efficiency.Inherited.Count));
                foreach (var row in efficiency.Inherited)
                {
                    AppendUInt64(hash, row.Worker.Value);
                    AppendUInt64(hash, row.Owner.Value);
                    AppendUInt64(hash, row.Origin.Value);
                    AppendNonnegativeBigInteger(hash, row.EfficiencyMicro);
                }
            }
        }

        if (worldState.Treasury.LastSettledLogisticsCargo is { } logistics)
        {
            AppendUInt32(hash, 63U);
            AppendUInt32(hash, baseWireVersion);
            AppendUInt32(hash, checked((uint)logistics.Count));
            foreach (var row in logistics)
            {
                AppendUInt32(hash, row.Kind);
                AppendUInt64(hash, row.Primary);
                AppendUInt64(hash, row.Secondary);
                AppendUInt64(hash, row.CargoMicro);
            }
        }

        if (worldState.Treasury.LogisticsCongestionMemory is { } congestion)
        {
            AppendUInt32(hash, 64U);
            AppendUInt32(hash, congestion.Policy.GroundMicro);
            AppendUInt32(hash, congestion.Policy.PortMicro);
            AppendUInt32(hash, congestion.Policy.RiverMicro);
            AppendUInt64(hash, checked((ulong)congestion.Policy.RiverReferenceFlowRaw));
            AppendUInt64(hash, congestion.Policy.RiverReferenceCargoMicro);
            AppendUInt32(hash, congestion.Policy.SmoothingDenominator);
            AppendUInt32(hash, checked((uint)congestion.Rows.Count));
            foreach (var row in congestion.Rows)
            {
                AppendUInt32(hash, row.Kind);
                AppendUInt64(hash, row.Primary);
                AppendUInt64(hash, row.Secondary);
                AppendUInt64(hash, row.Forward);
                AppendUInt64(hash, row.Reverse);
            }
        }

        if (worldState.Treasury.LogisticsCongestionMemory?.Policy.ApplyToMarket == true)
        {
            AppendUInt32(hash, 65U);
            AppendUInt32(hash, 1U);
        }

        if (worldState.Treasury.LogisticsCongestionMemory is { } groundMemory &&
            groundMemory.Policy.GroundConsolidation is { } groundPolicy)
        {
            AppendUInt32(hash, 66U);
            AppendUInt32(hash, groundPolicy.VirginPenaltyMicro);
            AppendUInt32(hash, groundPolicy.RelaxationDenominator);
            var residuals = groundMemory.GroundResiduals!;
            AppendUInt32(hash, checked((uint)residuals.Count));
            foreach (var row in residuals)
            {
                AppendUInt64(hash, row.Edge);
                AppendUInt32(hash, row.ResidualMicro);
            }
        }

        if (worldState.Treasury.LogisticsCongestionMemory?.Policy.MaritimeAutonomy is { } autonomy)
        {
            AppendUInt32(hash, 67U);
            AppendUInt64(hash, autonomy.ReferenceAutonomyHalfEdges);
            AppendUInt32(hash, autonomy.Law);
        }

        if (worldState.Treasury.LogisticsCongestionMemory?.Policy.ExcludeLongitudinalRiverCongestion == true)
        {
            AppendUInt32(hash, 68U);
            AppendUInt32(hash, 1U);
        }

        if (worldState.Treasury.LogisticsCongestionMemory is { } universalMemory &&
            universalMemory.Policy.UniversalConsolidation is { } universalPolicy)
        {
            AppendUInt32(hash, 69U);
            AppendUInt32(hash, universalPolicy.VirginPenaltyMicro);
            AppendUInt32(hash, universalPolicy.RelaxationDenominator);
            AppendUInt64(hash, universalPolicy.SeaLearningCargoMicro);
            var residuals = universalMemory.UniversalResiduals!;
            AppendUInt32(hash, checked((uint)residuals.Count));
            foreach (var row in residuals)
            {
                AppendUInt32(hash, row.Kind);
                AppendUInt64(hash, row.Primary);
                AppendUInt64(hash, row.Secondary);
                AppendUInt32(hash, row.ResidualMicro);
            }
        }

        if (worldState.Treasury.LogisticsCongestionMemory?.Policy.ProceduralRiverNavigation == true)
        {
            AppendUInt32(hash, 70U);
            AppendUInt32(hash, 1U);
        }

        if (worldState.Treasury.LogisticsCongestionMemory?.Policy.ProgressiveNaturalCosts == true)
        {
            AppendUInt32(hash, 71U);
            AppendUInt32(hash, 1U); // R247C progressive vector, immutable for v47.
        }

        if (worldState.Treasury.LogisticsCongestionMemory?.Policy.ReducedTransferCosts == true)
        {
            AppendUInt32(hash, 72U);
            AppendUInt64(hash, 200_000UL); // R247Y transfer reference, immutable for v48.
        }

        if (worldState.SuefExploration is { } exploration)
        {
            AppendUInt32(hash, 73U);
            AppendUInt32(hash, SuefExplorationRuntimeState.PolicyVersion);
            AppendUInt32(hash, checked((uint)exploration.Observations.Count));
            foreach (var row in exploration.Observations)
            {
                AppendUInt64(hash,row.Worker.Value);
                AppendUInt64(hash,row.Owner.Value);
                // Exact physical topology is already bound by the session digest.
                AppendUInt64(hash,row.Position.FineStrategicCellId.Value);
                AppendUInt32(hash,checked((uint)row.StepCount));
                AppendUInt64(hash,checked((ulong)row.EffortSpent));
                AppendUInt32(hash,checked((uint)row.KnownTiles.Count));
                foreach(var tile in row.KnownTiles) AppendUInt64(hash,tile.FineStrategicCellId.Value);
                AppendUInt32(hash,checked((uint)row.VisitedTiles.Count));
                foreach(var tile in row.VisitedTiles) AppendUInt64(hash,tile.FineStrategicCellId.Value);
            }
        }

        if (worldState.SuefEconomicCloseDigest is { } close)
        {
            AppendUInt32(hash,74U);
            hash.AppendData(Convert.FromHexString(close));
            // Legacy treasury cash encoding requires monetary transport.
            // SUEF deliberately has no fabricated all-edge inventory.
            AppendUInt32(hash,checked((uint)worldState.Treasury.Accounts.Count));
            foreach(var account in worldState.Treasury.Accounts)
            {
                AppendUInt64(hash,account.Civilization.Value);
                if(wireVersion is SuefSignedMaintenanceSettlementFormatVersion or SuefElectricalCapitalFormatVersion or SuefIndustrialCapitalFormatVersion or SuefIndustrialLossFormatVersion or SuefIndependentMilitaryFormatVersion or SuefMilitaryIntegrityFormatVersion or SuefMilitaryEmbarkationFormatVersion or SuefMilitarySubmergedFormatVersion or SuefMilitaryAirFormatVersion or SuefMilitaryExplorationFormatVersion or SuefWaitingTransportFormatVersion or SuefConquestTitleFormatVersion or SuefWorkerConquestFormatVersion or SuefIndustrialConquestFormatVersion or SuefProductiveConquestFormatVersion or SuefGeneratorConquestFormatVersion or SuefEdgeConquestFormatVersion or SuefMilitaryPendingGroundTravelFormatVersion or SuefMilitaryQualifiedPositionFormatVersion)
                {
                    AppendUInt32(hash,account.CashScaled.Sign<0?1U:0U);
                    AppendNonnegativeBigInteger(hash,BigInteger.Abs(account.CashScaled));
                }
                else AppendNonnegativeBigInteger(hash,account.CashScaled);
                if (worldState.Constructions.IsInitialized || worldState.PurchasedDemography.IsInitialized || worldState.Treasury.SuefElectricalProjects.Count!=0 || worldState.Treasury.SuefIndustrialProjects.Count!=0)
                {
                    AppendNonnegativeBigInteger(hash,account.TotalInfrastructureInvestmentScaled);
                    AppendNonnegativeBigInteger(hash,account.TotalSettledEconomicIncomeScaled);
                }
            }
        }

        if(worldState.SuefCapitalTracking is { } capital)
        {
            AppendUInt32(hash,75U);
            AppendUInt64(hash,capital.SourceCycle);
            AppendNonnegativeBigInteger(hash,capital.ResidualDenominator);
            AppendUInt32(hash,checked((uint)capital.Entries.Count));
            foreach(var entry in capital.Entries)
            {
                var asset=entry.Asset;
                AppendUInt64(hash,asset.Owner.Value);
                AppendUInt32(hash,asset.Target.HasValue?1U:2U);
                if(asset.Target is { } target)
                {
                    AppendUInt64(hash,target.Node.FineStrategicCellId.Value);
                    AppendUInt32(hash,(uint)target.Activity);
                    AppendUInt32(hash,(uint?)target.Mineral??0U);
                }
                else
                {
                    AppendUInt64(hash,asset.Edge!.Value.FineStrategicEdgeId.Value);
                    AppendUInt64(hash,asset.RiverBank?.Value??0UL);
                }
                AppendUInt64(hash,entry.CumulativeLossMoneyMicro);
                AppendNonnegativeBigInteger(hash,entry.ResidualNumerator);
            }
        }

        if(worldState.Treasury.LastSuefMaintenanceSettlementCycleOrdinal is { } maintenanceOrdinal)
        {
            AppendUInt32(hash,76U);
            AppendUInt64(hash,maintenanceOrdinal);
            AppendUInt32(hash,checked((uint)worldState.Treasury.Accounts.Count));
            foreach(var account in worldState.Treasury.Accounts)
            {
                AppendUInt64(hash,account.Civilization.Value);
                AppendNonnegativeBigInteger(hash,account.TotalSuefMaintenanceDebitsScaled);
            }
        }

        if(worldState.Treasury.SuefElectricalProjects.Count!=0)
        {
            AppendUInt32(hash,77U);
            AppendUInt32(hash,checked((uint)worldState.Treasury.SuefElectricalProjects.Count));
            foreach(var p in worldState.Treasury.SuefElectricalProjects)
            {
                AppendUInt64(hash,p.Owner.Value);AppendUInt64(hash,p.GeneratorId);
                AppendUInt64(hash,p.Node?.FineStrategicCellId.Value??0UL);
                AppendUInt64(hash,p.Edge?.FineStrategicEdgeId.Value??0UL);
                AppendUInt32(hash,p.Family);AppendUInt64(hash,p.FundedMoneyMicro);
                AppendUInt64(hash,p.RequiredWorkMicro);AppendUInt64(hash,p.CompletedWorkMicro);
                AppendUInt32(hash,p.Activated?1U:0U);
            }
        }

        if(worldState.Treasury.SuefIndustrialProjects.Count!=0)
        {
            AppendUInt32(hash,78U);
            AppendUInt32(hash,checked((uint)worldState.Treasury.SuefIndustrialProjects.Count));
            foreach(var p in worldState.Treasury.SuefIndustrialProjects)
            {
                AppendUInt64(hash,p.Owner.Value);AppendUInt64(hash,p.Id);
                AppendUInt64(hash,p.Node.FineStrategicCellId.Value);
                AppendUInt32(hash,(uint)p.Family);AppendUInt64(hash,p.FundedMoneyMicro);
                AppendUInt64(hash,p.RequiredWorkMicro);AppendUInt64(hash,p.CompletedWorkMicro);
                AppendUInt32(hash,p.Activated?1U:0U);
            }
        }

        if(wireVersion is SuefIndustrialLossFormatVersion or SuefIndependentMilitaryFormatVersion or SuefMilitaryIntegrityFormatVersion or SuefMilitaryEmbarkationFormatVersion or SuefMilitarySubmergedFormatVersion or SuefMilitaryAirFormatVersion or SuefMilitaryExplorationFormatVersion or SuefWaitingTransportFormatVersion or SuefConquestTitleFormatVersion or SuefWorkerConquestFormatVersion or SuefIndustrialConquestFormatVersion or SuefProductiveConquestFormatVersion or SuefGeneratorConquestFormatVersion or SuefEdgeConquestFormatVersion or SuefMilitaryPendingGroundTravelFormatVersion or SuefMilitaryQualifiedPositionFormatVersion)
        {
            AppendUInt32(hash,79U);
            AppendUInt32(hash,checked((uint)worldState.Treasury.SuefIndustrialProjects.Count));
            foreach(var p in worldState.Treasury.SuefIndustrialProjects)
            {AppendUInt64(hash,p.Id);AppendUInt64(hash,p.LostMoneyMicro);AppendNonnegativeBigInteger(hash,p.LossResidual);}
        }

        if(independent.Length!=0)
        {
            AppendUInt32(hash,81U);AppendUInt32(hash,checked((uint)independent.Length));
            foreach(var u in independent)
            {AppendUInt64(hash,u.Id.Value);AppendUInt32(hash,u.UnitType);AppendUInt32(hash,(uint)u.Family!.Value);
                if(wireVersion==SuefMilitaryQualifiedPositionFormatVersion)AppendPosition(u.Position!.Value);
                else AppendUInt64(hash,u.TacticalTile!.Value.FineStrategicCellId.Value);
                AppendUInt64(hash,u.AcquisitionMoneyMicro);}
            foreach(var a in worldState.Treasury.Accounts)AppendNonnegativeBigInteger(hash,a.TotalSuefMilitaryPurchaseDebitsScaled);
        }
        if(wireVersion is SuefMilitaryIntegrityFormatVersion or SuefMilitaryEmbarkationFormatVersion or SuefMilitarySubmergedFormatVersion or SuefMilitaryAirFormatVersion or SuefMilitaryExplorationFormatVersion or SuefWaitingTransportFormatVersion or SuefConquestTitleFormatVersion or SuefWorkerConquestFormatVersion or SuefIndustrialConquestFormatVersion or SuefProductiveConquestFormatVersion or SuefGeneratorConquestFormatVersion or SuefEdgeConquestFormatVersion or SuefMilitaryPendingGroundTravelFormatVersion or SuefMilitaryQualifiedPositionFormatVersion)
        {
            AppendUInt32(hash,82U);AppendUInt32(hash,checked((uint)independent.Length));
            foreach(var u in independent)
            {AppendUInt64(hash,u.Id.Value);AppendUInt64(hash,u.IntegrityMicro);AppendNonnegativeBigInteger(hash,u.IntegrityResidual);}
        }
        if(wireVersion is SuefMilitaryEmbarkationFormatVersion or SuefMilitarySubmergedFormatVersion or SuefMilitaryAirFormatVersion or SuefMilitaryExplorationFormatVersion or SuefWaitingTransportFormatVersion or SuefConquestTitleFormatVersion or SuefWorkerConquestFormatVersion or SuefIndustrialConquestFormatVersion or SuefProductiveConquestFormatVersion or SuefGeneratorConquestFormatVersion or SuefEdgeConquestFormatVersion or SuefMilitaryPendingGroundTravelFormatVersion or SuefMilitaryQualifiedPositionFormatVersion)
        {
            var embarked=independent.Where(u=>u.IsAtSea).ToArray();
            AppendUInt32(hash,83U);AppendUInt32(hash,checked((uint)embarked.Length));
            foreach(var u in embarked)
            {
                var embarkation=u.Embarkation!;
                AppendUInt64(hash,u.Id.Value);AppendUInt64(hash,embarkation.Port.FineStrategicCellId.Value);
                AppendUInt64(hash,embarkation.LaunchCapitalMicro);
                if(wireVersion is SuefMilitarySubmergedFormatVersion or SuefMilitaryAirFormatVersion or SuefMilitaryExplorationFormatVersion or SuefWaitingTransportFormatVersion or SuefConquestTitleFormatVersion or SuefWorkerConquestFormatVersion or SuefIndustrialConquestFormatVersion or SuefProductiveConquestFormatVersion or SuefGeneratorConquestFormatVersion or SuefEdgeConquestFormatVersion or SuefMilitaryPendingGroundTravelFormatVersion or SuefMilitaryQualifiedPositionFormatVersion)AppendUInt32(hash,embarkation.Submerged?1U:0U);
            }
        }
        if(wireVersion is SuefMilitaryAirFormatVersion or SuefMilitaryExplorationFormatVersion or SuefWaitingTransportFormatVersion or SuefConquestTitleFormatVersion or SuefWorkerConquestFormatVersion or SuefIndustrialConquestFormatVersion or SuefProductiveConquestFormatVersion or SuefGeneratorConquestFormatVersion or SuefEdgeConquestFormatVersion or SuefMilitaryPendingGroundTravelFormatVersion or SuefMilitaryQualifiedPositionFormatVersion)
        {
            var aircraft=independent.Where(u=>u.IsAir).ToArray();
            AppendUInt32(hash,84U);AppendUInt32(hash,checked((uint)aircraft.Length));
            foreach(var u in aircraft)
            {AppendUInt64(hash,u.Id.Value);AppendUInt64(hash,u.AirBase!.Value.FineStrategicCellId.Value);}
        }
        if(wireVersion is SuefMilitaryExplorationFormatVersion or SuefWaitingTransportFormatVersion or SuefConquestTitleFormatVersion or SuefWorkerConquestFormatVersion or SuefIndustrialConquestFormatVersion or SuefProductiveConquestFormatVersion or SuefGeneratorConquestFormatVersion or SuefEdgeConquestFormatVersion or SuefMilitaryPendingGroundTravelFormatVersion or SuefMilitaryQualifiedPositionFormatVersion)
        {
            var observations=worldState.SuefExploration!.MilitaryObservations;
            AppendUInt32(hash,85U);AppendUInt32(hash,checked((uint)observations.Count));
            foreach(var row in observations)
            {
                AppendUInt64(hash,row.Owner.Value);AppendUInt32(hash,checked((uint)row.KnownTiles.Count));
                foreach(var tile in row.KnownTiles)AppendUInt64(hash,tile.FineStrategicCellId.Value);
            }
        }
        if(wireVersion is SuefWaitingTransportFormatVersion or SuefConquestTitleFormatVersion or SuefWorkerConquestFormatVersion or SuefIndustrialConquestFormatVersion or SuefProductiveConquestFormatVersion or SuefGeneratorConquestFormatVersion or SuefEdgeConquestFormatVersion or SuefMilitaryPendingGroundTravelFormatVersion or SuefMilitaryQualifiedPositionFormatVersion)
        {
            var waiting=independent.Where(u=>u.WaitingTransport is not null).ToArray();
            AppendUInt32(hash,86U);AppendUInt32(hash,checked((uint)waiting.Length));
            foreach(var u in waiting)
            {
                var transport=u.WaitingTransport!;
                AppendUInt64(hash,u.Id.Value);
                if(wireVersion==SuefMilitaryQualifiedPositionFormatVersion)AppendPosition(transport.Position);
                else AppendUInt64(hash,transport.Water.FineStrategicCellId.Value);
                AppendUInt64(hash,transport.Launch.Port.FineStrategicCellId.Value);
                AppendUInt64(hash,transport.Launch.LaunchCapitalMicro);
            }
        }
        if(wireVersion is SuefConquestTitleFormatVersion or SuefWorkerConquestFormatVersion or SuefIndustrialConquestFormatVersion or SuefProductiveConquestFormatVersion or SuefGeneratorConquestFormatVersion or SuefEdgeConquestFormatVersion or SuefMilitaryPendingGroundTravelFormatVersion or SuefMilitaryQualifiedPositionFormatVersion)
        {
            AppendUInt32(hash,87U);AppendUInt32(hash,checked((uint)worldState.Warfare.ConquestTitles.Count));
            foreach(var title in worldState.Warfare.ConquestTitles)
            {AppendUInt64(hash,title.Tile.FineStrategicCellId.Value);AppendUInt64(hash,title.Owner.Value);}
        }
        if(wireVersion is SuefWorkerConquestFormatVersion or SuefIndustrialConquestFormatVersion or SuefProductiveConquestFormatVersion or SuefGeneratorConquestFormatVersion or SuefEdgeConquestFormatVersion or SuefMilitaryPendingGroundTravelFormatVersion or SuefMilitaryQualifiedPositionFormatVersion)
        {
            var transferred=worldState.SuefExploration!.Observations.Where(r=>r.AcquisitionOwner!=r.Owner).ToArray();
            AppendUInt32(hash,88U);AppendUInt32(hash,checked((uint)transferred.Length));
            foreach(var row in transferred)
            {AppendUInt64(hash,row.Worker.Value);AppendUInt64(hash,row.AcquisitionOwner.Value);}
        }
        if(wireVersion is SuefIndustrialConquestFormatVersion or SuefProductiveConquestFormatVersion or SuefGeneratorConquestFormatVersion or SuefEdgeConquestFormatVersion or SuefMilitaryPendingGroundTravelFormatVersion or SuefMilitaryQualifiedPositionFormatVersion)
        {
            var captured=worldState.Treasury.SuefIndustrialProjects.Where(p=>p.OriginalInvestor.HasValue).ToArray();
            AppendUInt32(hash,89U);AppendUInt32(hash,checked((uint)captured.Length));
            foreach(var p in captured){AppendUInt64(hash,p.Id);AppendUInt64(hash,p.Investor.Value);}
        }
        if(wireVersion is SuefProductiveConquestFormatVersion or SuefGeneratorConquestFormatVersion or SuefEdgeConquestFormatVersion or SuefMilitaryPendingGroundTravelFormatVersion or SuefMilitaryQualifiedPositionFormatVersion)
        {
            var captured=worldState.ProductiveInfrastructure.Projects.Where(p=>p.OriginalInvestor.HasValue).ToArray();
            AppendUInt32(hash,90U);AppendUInt32(hash,checked((uint)captured.Length));
            foreach(var p in captured){AppendUInt64(hash,p.Id);AppendUInt64(hash,p.HistoricalInvestor.Value);}
        }
        if(wireVersion is SuefGeneratorConquestFormatVersion or SuefEdgeConquestFormatVersion or SuefMilitaryPendingGroundTravelFormatVersion or SuefMilitaryQualifiedPositionFormatVersion)
        {
            var captured=worldState.Treasury.SuefElectricalProjects.Where(p=>p.OriginalInvestor.HasValue).ToArray();
            AppendUInt32(hash,91U);AppendUInt32(hash,checked((uint)captured.Length));
            foreach(var p in captured){AppendUInt64(hash,p.GeneratorId);AppendUInt64(hash,p.Edge?.FineStrategicEdgeId.Value??0UL);AppendUInt64(hash,p.Investor.Value);}
        }
        if(wireVersion is SuefEdgeConquestFormatVersion or SuefMilitaryPendingGroundTravelFormatVersion or SuefMilitaryQualifiedPositionFormatVersion)
        {
            var captured=worldState.Constructions.Projects.Where(p=>p.OriginalInvestor.HasValue).ToArray();
            AppendUInt32(hash,92U);AppendUInt32(hash,checked((uint)captured.Length));
            foreach(var p in captured){AppendUInt64(hash,p.Id);AppendUInt64(hash,p.HistoricalInvestor.Value);}
        }
        if(wireVersion is SuefMilitaryPendingGroundTravelFormatVersion or SuefMilitaryQualifiedPositionFormatVersion)
        {
            var pending=independent.Where(u=>u.PendingPositionTravel is not null).ToArray();
            AppendUInt32(hash,93U);AppendUInt32(hash,checked((uint)pending.Length));
            foreach(var u in pending)
            {
                var travel=u.PendingPositionTravel!;
                AppendUInt64(hash,u.Id.Value);
                if(wireVersion==SuefMilitaryQualifiedPositionFormatVersion)AppendPosition(travel.Target);
                else AppendUInt64(hash,travel.Target.Tile!.Value.FineStrategicCellId.Value);
                AppendUInt64(hash,travel.OriginalDurationMicro);AppendUInt64(hash,travel.RemainingMicro);
            }
        }
        void AppendPosition(SuefMilitaryPosition position)
        {
            var (kind,ordinal)=SuefMilitaryPositionEncoding.Parts(position);
            AppendUInt32(hash,kind);AppendUInt64(hash,ordinal);
        }
        if(hasRing)
        {
            AppendUInt32(hash,94U);
            AppendUInt32(hash,checked((uint)worldState.Diplomacy.MandatoryWarRing.Count));
            foreach(var member in worldState.Diplomacy.MandatoryWarRing)AppendUInt64(hash,member.Value);
        }
        if(hasEliminations)
        {
            AppendUInt32(hash,95U);
            AppendUInt32(hash,checked((uint)worldState.Diplomacy.EliminatedCivilizations.Count));
            foreach(var member in worldState.Diplomacy.EliminatedCivilizations)AppendUInt64(hash,member.Value);
        }
        if(inheritedOrigins is {Length:>0})
        {
            AppendUInt32(hash,96U);
            AppendUInt32(hash,checked((uint)inheritedOrigins.Length));
            foreach(var row in inheritedOrigins)
            {
                AppendUInt64(hash,row.Worker.Value);
                AppendUInt64(hash,row.LinguisticOriginOwner.Value);
            }
        }
        var electricalLoss=worldState.Treasury.SuefElectricalProjects.Where(p=>p.LostMoneyMicro!=0UL||!p.LossResidual.IsZero).ToArray();
        if(electricalLoss.Length!=0)
        {
            AppendUInt32(hash,97U);AppendUInt32(hash,checked((uint)electricalLoss.Length));
            foreach(var p in electricalLoss)
            {
                AppendUInt64(hash,p.GeneratorId);AppendUInt64(hash,p.Edge?.FineStrategicEdgeId.Value??0UL);
                AppendUInt64(hash,p.LostMoneyMicro);AppendNonnegativeBigInteger(hash,p.LossResidual);
            }
        }
        if(laborCapital.Length!=0)
        {
            AppendUInt32(hash,98U);AppendUInt32(hash,checked((uint)laborCapital.Length));
            foreach(var project in laborCapital)
            {AppendUInt64(hash,project.Id);AppendUInt64(hash,project.LaborCapitalMoneyMicro);}
        }
        if(passive is not null)
        {
            AppendUInt32(hash,99U);AppendUInt32(hash,checked((uint)passive.Clocks.Count));
            foreach(var row in passive.Clocks)
            {
                AppendUInt64(hash,row.Origin.Owner.Value);AppendUInt64(hash,row.Origin.Tile.FineStrategicCellId.Value);
                AppendUInt64(hash,row.AgeMicro);
            }
            AppendUInt32(hash,checked((uint)passive.Discoveries.Count));
            foreach(var row in passive.Discoveries)
            {
                AppendUInt64(hash,row.Owner.Value);AppendUInt32(hash,checked((uint)row.Tiles.Count));
                foreach(var tile in row.Tiles)AppendUInt64(hash,tile.FineStrategicCellId.Value);
            }
        }
        var digest =
            hash.GetHashAndReset();

        return new WorldStateHash(
            publishedVersion,
            Convert.ToHexString(
                digest));
    }

    // Buffer only the existing ordered canonical bytes. The SHA-256 stream
    // is identical regardless of chunk boundaries; no digest/state caching.
    private sealed class BufferedCanonicalHash : IDisposable
    {
        private const int Capacity = 16 * 1024;
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private readonly byte[] _buffer;
        private int _used;

        public BufferedCanonicalHash()
        {
            try { _buffer = ArrayPool<byte>.Shared.Rent(Capacity); }
            catch { _hash.Dispose(); throw; }
        }

        public void AppendData(ReadOnlySpan<byte> data)
        {
            if (data.Length >= Capacity)
            {
                Flush();
                _hash.AppendData(data);
                return;
            }
            if (data.Length > Capacity - _used) Flush();
            data.CopyTo(_buffer.AsSpan(_used));
            _used += data.Length;
        }

        private void Flush()
        {
            if (_used == 0) return;
            _hash.AppendData(_buffer.AsSpan(0, _used));
            _used = 0;
        }

        public byte[] GetHashAndReset()
        {
            Flush();
            return _hash.GetHashAndReset();
        }

        public void Dispose()
        {
            try { _hash.Dispose(); }
            finally { ArrayPool<byte>.Shared.Return(_buffer, clearArray: true); }
        }
    }

    /// <summary>
    /// Canonical exact-money encoding: unsigned, big-endian, minimal.
    /// No per-route rounding or arbitrary 64-bit cash ceiling.
    /// </summary>
    private static void AppendNonnegativeBigInteger(
        BufferedCanonicalHash hash, BigInteger value)
    {
        if (value.Sign < 0)
            throw new InvalidOperationException(
                "Negative treasury money cannot be hashed.");
        byte[] bytes = value.IsZero ? Array.Empty<byte>() :
            value.ToByteArray(isUnsigned: true, isBigEndian: true);
        AppendUInt32(hash, checked((uint)bytes.Length));
        hash.AppendData(bytes);
    }

    private static void AppendUInt32(
        BufferedCanonicalHash hash,
        uint value)
    {
        Span<byte> buffer =
            stackalloc byte[4];

        BinaryPrimitives.WriteUInt32BigEndian(
            buffer,
            value);

        hash.AppendData(
            buffer);
    }

    private static void AppendUInt64(
        BufferedCanonicalHash hash,
        ulong value)
    {
        Span<byte> buffer =
            stackalloc byte[8];

        BinaryPrimitives.WriteUInt64BigEndian(
            buffer,
            value);

        hash.AppendData(
            buffer);
    }
}