using GlobalArena.Runtime;
using GlobalArena.Foundation.Agriculture;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

/// <summary>
/// LAB ONLY. These coefficient and tax numbers are copied from the
/// existing v15 C# regression fixture: they are NOT approved balance
/// decisions and are NEVER selected for ordinary production gameplay.
/// This explicitly selected Godot CI scenario creates a differentiated
/// real producer census solely to render genuine freight routes.
/// </summary>
internal static class GaExplicitEconomicQaConfiguration
{
    // Explicit manual QA mode only. Unset preserves all historical launchers.
    internal static string LogisticsQaMode =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R246_LOGISTICS_QA") ?? "";
    internal static bool IntegratedLogisticsSmokeEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R247V_LOGISTICS_SMOKE") == "1";

    private static readonly CivilizationId Red = new(1UL);
    private static readonly CivilizationId Blue = new(2UL);
    private static readonly CommodityId CommodityOne = new(1U);
    private static readonly CommodityId CommodityTwo = new(2U);

    // R89 experimental logistics invariant: at zero investment, long
    // sea passages are cheaper than overland haulage. Port transitions
    // remain deliberately expensive, discouraging unnecessary land/sea
    // switching. Keep this isolated from production balancing.
    internal const ulong QaLandEdgeCostMicro = 250_000UL;
    internal const ulong QaCoastEdgeCostMicro = 500_000UL;
    internal const ulong R234ACoastEdgeCostMicro = 1_000_000UL;
    internal const ulong QaSeaEdgeCostMicro = 25_000UL;
    // All commodities in this explicit QA profile have the same cargo
    // conversion. Share the value with the read-only acceptance diagnostic.
    internal const ulong QaCargoMicroPerWholeCommodity = 1_000_000UL;

    internal static void AssertNaturalFreightHierarchy()
    {
        if (!(QaSeaEdgeCostMicro < QaLandEdgeCostMicro &&
            QaLandEdgeCostMicro < QaCoastEdgeCostMicro))
            throw new InvalidOperationException(
                "QA natural freight must strongly favor open sea and " +
                "discourage unnecessary port transitions.");
    }

    // Explicit opt-in acceptance fixture, never selected by the normal launcher.
    internal static string? TradeFixtureMode()
    {
        var mode = System.Environment.GetEnvironmentVariable("GA_NEXT_R2313_TRADE_FIXTURE");
        if (string.IsNullOrEmpty(mode)) return null;
        if (mode != "remote" && mode != "local")
            throw new InvalidOperationException("Trade fixture must be remote or local.");
        return mode;
    }

    // Explicit combined candidate; never implicit in an ordinary launcher.
    internal static bool MaturingEconomyPreviewEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R238_MATURITY_PREVIEW") switch
        {
            null or "" or "0" => false,
            "1" => true,
            _ => throw new InvalidOperationException("Maturity preview must be 0 or 1.")
        };

    // Explicit calibrated profile, layered on the maturity preview only.
    internal static bool BalancedEconomyPreviewEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R238_BALANCED_PREVIEW") switch
        {
            null or "" or "0" => false,
            "1" => true,
            _ => throw new InvalidOperationException("Balanced preview must be 0 or 1.")
        };

    // R239B isolation fixture: the full balanced economy with neither
    // purchases nor births. The production birth policy arrives separately.
    internal static bool IndependentEconomyPreviewEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R239_INDEPENDENT_ECONOMY") switch
        {
            null or "" or "0" => false,
            "1" => true,
            _ => throw new InvalidOperationException("Independent economy must be 0 or 1.")
        };
    internal static bool AutomaticBirthPreviewEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R239_AUTOMATIC_BIRTHS") switch
        {
            null or "" or "0" => false,
            "1" => true,
            _ => throw new InvalidOperationException("Automatic birth preview must be 0 or 1.")
        };
    internal static bool AutomaticBirthSmokeEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R239C_SMOKE") == "1";

    // Explicit synthetic candidate. Never selected by normal gameplay.
    internal static ulong? SustainabilityCandidateDemandMicro =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R240B2_CANDIDATE") switch
        {
            null or "" => null,
            "149760" => 149_760UL,
            "299520" => 299_520UL,
            _ => throw new InvalidOperationException("Unknown R240B.2 demand candidate.")
        };

    private static FoundationActivityCommodityDemandPolicy SustainabilityCandidateDemand(
        IReadOnlyList<CommodityId> items, ulong total)
    {
        if (total is not (149_760UL or 299_520UL) ||
            !items.Select(i => i.Value).OrderBy(v => v).SequenceEqual(Enumerable.Range(1, 20).Select(v => (uint)v)))
            throw new InvalidOperationException("R240B.2 needs an explicit twenty-item candidate.");
        ulong unit = total / 240UL;
        ulong Intensity(CommodityId item) => unit * (item.Value switch
        {
            1U or 2U => 24UL,
            >= 3U and <= 8U => 30UL,
            >= 9U and <= 20U => 1UL,
            _ => throw new InvalidOperationException("Unexpected candidate commodity.")
        });
        if (items.Aggregate(0UL, (sum, item) => sum + Intensity(item)) != total)
            throw new InvalidOperationException("Candidate demand total mismatch.");
        return new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile =>
                items.Select(item => new FoundationActivityCommodityDemandCoefficient(profile, item, Intensity(item)))));
    }

    internal static bool IndependentEconomySmokeEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R239B_SMOKE") == "1";

    internal static bool PurchasedDemographyPreviewEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R236_PURCHASED_PREVIEW") == "1";
    internal static bool PurchasedDemographySmokeEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R236E2_UI_SMOKE") == "1";
    internal static bool IntegratedPurchasedDemographySmokeEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R236G_INTEGRATED_SMOKE") == "1";
    // Explicit QA values only; not approved production balance.
    internal const ulong QaBirthInitialMoneyMicro = 1_000_000UL;
    internal const ulong QaBirthReferenceAcquisitions = 10UL;

    internal static bool IntegratedProductiveSmokeEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R235H_INTEGRATED_SMOKE") == "1";

    internal static bool ProductivePreviewEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R235_PRODUCTIVE_PREVIEW") == "1";

    internal static bool NavalPreviewEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R234H_NAVAL_PREVIEW") == "1";
    internal static bool NavalSmokeEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R234H_NAVAL_SMOKE") == "1";
    internal const ulong QaNavalTimeMicro = 1_400_000UL;
    internal const ulong QaNavalCargoMicro = 2_000_000UL;
    internal static PhysicalTacticalTileId? NavalSmokeDestination { get; private set; }

    internal static bool BoundedTradePreviewEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_BOUNDED_TRADE_PREVIEW") == "1";

    internal static bool UniformCityDemographyPreviewEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R23112_UNIFORM_CITY_DEMOGRAPHY") == "1";

    internal static bool IndividualDemographyPreviewEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R2319_INDIVIDUAL_DEMOGRAPHY") == "1";

    internal static bool UnitOpeningPreviewEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_R2318_UNIT_OPENING_PREVIEW") == "1";

    internal static bool DemographicPreviewEnabled =>
        System.Environment.GetEnvironmentVariable("GA_NEXT_DEMOGRAPHIC_PREVIEW") == "1";

    internal static IReadOnlyDictionary<CropId, CommodityId> CropItems() =>
        CropCatalog.All.ToDictionary(c => c.Id, c => new CommodityId((uint)c.Id + 2U));

    internal static FoundationGameplayEconomicConfiguration Profile(bool crops = false, bool localEconomy = false, bool boundedTrade = false, bool unitDemand = false, bool recalibratedCoast = false, bool primitiveDemand = false, bool mineralMarket = false, bool marginalAllocation = false, bool balancedEconomy = false, ulong? sustainabilityDemandMicro = null, bool riverConstructionWidth = false, bool continuousRiverResistance = false) =>
        new(
            new FoundationNaturalTransportSeedingPolicy(
                new FoundationNaturalTransportCostBand(QaLandEdgeCostMicro, 1_000_000UL),
                new FoundationNaturalTransportCostBand(recalibratedCoast ? R234ACoastEdgeCostMicro : QaCoastEdgeCostMicro, 500_000UL),
                new FoundationNaturalTransportCostBand(QaSeaEdgeCostMicro, 100_000UL),
                10_000UL, continuousRiverResistance),
            new FoundationMonetaryConstructionPolicy(
                2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL, riverConstructionWidth),
            new FoundationAuthoritativeEconomicSettlementPolicy(
                sustainabilityDemandMicro is { } total
                    ? SustainabilityCandidateDemand(MarketItems(crops, mineralMarket), total)
                    : balancedEconomy
                    ? FoundationIndependentCommodityDemand.CreateBalancedCandidate(MarketItems(crops, mineralMarket))
                    : primitiveDemand
                    ? FoundationIndependentCommodityDemand.CreatePrimitive(MarketItems(crops, mineralMarket))
                    : unitDemand
                    ? FoundationIndependentCommodityDemand.Create(MarketItems(crops, mineralMarket))
                    : new FoundationActivityCommodityDemandPolicy(
                        MarketItems(crops, mineralMarket),
                        Enum.GetValues<FoundationPhysicalDemandProfile>()
                            .SelectMany(activity =>
                                MarketItems(crops, mineralMarket).Select(item =>
                                    new FoundationActivityCommodityDemandCoefficient(
                                        activity, item, crops && item.Value > 2U ? 166_667UL : 1_000_000UL)))),
                new FoundationCommodityCargoConversionPolicy(
                    "explicit-godot-economic-qa-only",
                    MarketItems(crops, mineralMarket).Select(item =>
                        new FoundationCommodityCargoConversion(item, QaCargoMicroPerWholeCommodity))),
                new[]
                {
                    new FoundationPhysicalEconomicTaxRate(Red, 1_000U),
                    new FoundationPhysicalEconomicTaxRate(Blue, 500U)
                },
                maxProducerPasses: 64, useTemporalProgressiveDistribution: localEconomy,
                requireSafeProgressiveRoutes: localEconomy, useBoundedSafeProgressiveRoutes: boundedTrade,
                useExperimentalLocalMarginalAllocation: marginalAllocation),
            new[]
            {
                (Red, 0UL),
                (Blue, 0UL)
            });

    private static CommodityId[] MarketItems(bool crops, bool mineralMarket = false) => mineralMarket
        ? Enumerable.Range(1, 20).Select(i => new CommodityId((uint)i)).ToArray()
        : crops
        ? new[] { CommodityOne, CommodityTwo }.Concat(CropItems().Values).ToArray()
        : new[] { CommodityOne, CommodityTwo };

    /// <summary>
    /// Deterministic, explicit QA specialization. No invented worker IDs,
    /// locations, production capacities, work, stores or extra demand.
    /// It only changes the two existing demo commodities before turn 1,
    /// forcing a real interregional market test. NEVER call in normal mode.
    /// </summary>
    /// <summary>
    /// R87 isolated, QA-only G18 opening: the SAME canonical fine physical
    /// field is signed, used for economic freight, and handed to Godot.
    /// This does not change the normal gameplay economy configuration.
    /// </summary>
    internal static (
        FoundationTacticalHumanAiTurnHost Host,
        FoundationFineFirstPhysicalGeography Geography,
        FoundationFineFirstWorldgenIdentity Identity) PrepareFineFirst(
            FoundationTacticalHumanAiTurnHost demo,
            bool enableTemporalFinancialVisualSmoke = false,
            bool enableConstructionPreview = false,
            bool enablePersistentOrders = false, bool enableCropPreview = false, bool enableLocalEconomy = false)
    {
        ArgumentNullException.ThrowIfNull(demo);
        AssertNaturalFreightHierarchy();
        var tradeFixture = TradeFixtureMode();
        bool recalibratedCoast = System.Environment.GetEnvironmentVariable("GA_NEXT_R234A_COASTAL_FREIGHT") == "1";
        if (recalibratedCoast && (!enableLocalEconomy || tradeFixture is not null ||
            System.Environment.GetEnvironmentVariable("GA_NEXT_R213_UI_SMOKE") == "1" ||
            System.Environment.GetEnvironmentVariable("GA_NEXT_QA_SHALLOW_PORTS") == "1"))
            throw new InvalidOperationException("R234A coastal freight requires the signed local economy QA without historical smoke or shallow overlay.");
        bool autonomousAi = System.Environment.GetEnvironmentVariable("GA_NEXT_R233E_AUTONOMOUS_AI") == "1";
        bool exclusiveNodeLabor = System.Environment.GetEnvironmentVariable("GA_NEXT_R234B2_EXCLUSIVE_NODE_LABOR") == "1";
        if (exclusiveNodeLabor && (!enableLocalEconomy || !enablePersistentOrders || tradeFixture is not null ||
            System.Environment.GetEnvironmentVariable("GA_NEXT_R213_UI_SMOKE") == "1"))
            throw new InvalidOperationException("Exclusive node labor requires interactive signed persistent local economy QA.");
        if (autonomousAi && (!enableLocalEconomy || !enablePersistentOrders || tradeFixture is not null ||
            System.Environment.GetEnvironmentVariable("GA_NEXT_R213_UI_SMOKE") == "1"))
            throw new InvalidOperationException("Autonomous AI requires the interactive signed persistent local economy QA preview.");
        if (IntegratedProductiveSmokeEnabled && (!ProductivePreviewEnabled || !autonomousAi ||
            !enableLocalEconomy || DemographicPreviewEnabled || NavalPreviewEnabled ||
            tradeFixture is not null || System.Environment.GetEnvironmentVariable("GA_NEXT_R213_UI_SMOKE") == "1"))
            throw new InvalidOperationException("Integrated productive smoke requires autonomous productive local QA without free births, naval or historical smoke.");
        bool automatic = AutomaticBirthPreviewEnabled;
        var sustainabilityCandidate = SustainabilityCandidateDemandMicro;
        if (sustainabilityCandidate.HasValue && (!automatic || !AutomaticBirthSmokeEnabled))
            throw new InvalidOperationException("R240B.2 candidate is restricted to the explicit automatic birth smoke.");
        bool growth = DemographicPreviewEnabled || automatic;
        if (NavalSmokeEnabled && !NavalPreviewEnabled)
            throw new InvalidOperationException("Naval smoke requires explicit naval QA.");
        if (NavalPreviewEnabled && (!enableLocalEconomy || !enablePersistentOrders ||
            !exclusiveNodeLabor || !autonomousAi || !recalibratedCoast ||
            (growth && !UniformCityDemographyPreviewEnabled) || tradeFixture is not null ||
            System.Environment.GetEnvironmentVariable("GA_NEXT_OPERATIONAL_PREVIEW") == "1" ||
            System.Environment.GetEnvironmentVariable("GA_NEXT_R213_UI_SMOKE") == "1"))
            throw new InvalidOperationException("Naval QA requires autonomous signed exclusive labor, recalibrated coast, capital-only freight and uniform city births if enabled.");
        bool purchased = PurchasedDemographyPreviewEnabled;
        bool independent = IndependentEconomyPreviewEnabled;
        bool modernSingleton = purchased || independent || automatic;
        if (AutomaticBirthSmokeEnabled && !automatic)
            throw new InvalidOperationException("Automatic birth smoke requires its explicit preview.");
        if (automatic && (purchased || independent || DemographicPreviewEnabled || NavalPreviewEnabled ||
            UnitOpeningPreviewEnabled || IndividualDemographyPreviewEnabled || UniformCityDemographyPreviewEnabled ||
            (BoundedTradePreviewEnabled && System.Environment.GetEnvironmentVariable("GA_NEXT_R244_MIXED_TRADE") != "1") || tradeFixture is not null || IntegratedProductiveSmokeEnabled ||
            PurchasedDemographySmokeEnabled || IntegratedPurchasedDemographySmokeEnabled || IndependentEconomySmokeEnabled ||
            System.Environment.GetEnvironmentVariable("GA_NEXT_R213_UI_SMOKE") == "1" ||
            !enableLocalEconomy || !enablePersistentOrders || !ProductivePreviewEnabled || !autonomousAi ||
            !MaturingEconomyPreviewEnabled || !BalancedEconomyPreviewEnabled))
            throw new InvalidOperationException("Automatic births require the isolated balanced singleton land economy.");
        if (IndependentEconomySmokeEnabled && !independent)
            throw new InvalidOperationException("Independent economy smoke requires its explicit profile.");
        if (independent && (purchased || growth || NavalPreviewEnabled ||
            UnitOpeningPreviewEnabled || IndividualDemographyPreviewEnabled ||
            UniformCityDemographyPreviewEnabled || BoundedTradePreviewEnabled ||
            tradeFixture is not null || IntegratedProductiveSmokeEnabled ||
            PurchasedDemographySmokeEnabled || IntegratedPurchasedDemographySmokeEnabled ||
            System.Environment.GetEnvironmentVariable("GA_NEXT_R213_UI_SMOKE") == "1" ||
            !enableLocalEconomy || !enablePersistentOrders || !ProductivePreviewEnabled ||
            !autonomousAi || !MaturingEconomyPreviewEnabled || !BalancedEconomyPreviewEnabled))
            throw new InvalidOperationException("Independent economy requires the isolated full balanced singleton profile without a birth policy.");
        if (IntegratedPurchasedDemographySmokeEnabled &&
            (!purchased || !autonomousAi || PurchasedDemographySmokeEnabled))
            throw new InvalidOperationException("Integrated purchased smoke requires the autonomous singleton profile and no other purchase smoke.");
        if (PurchasedDemographySmokeEnabled && !purchased)
            throw new InvalidOperationException("Purchased smoke requires its explicit preview.");
        if (purchased && (!enableLocalEconomy || !enablePersistentOrders || !ProductivePreviewEnabled ||
            growth || NavalPreviewEnabled || UnitOpeningPreviewEnabled || IndividualDemographyPreviewEnabled ||
            UniformCityDemographyPreviewEnabled || BoundedTradePreviewEnabled || tradeFixture is not null ||
            IntegratedProductiveSmokeEnabled ||
            System.Environment.GetEnvironmentVariable("GA_NEXT_R213_UI_SMOKE") == "1"))
            throw new InvalidOperationException("Purchased demography requires isolated signed productive local QA without free growth or naval collective.");
        bool unitOpening = UnitOpeningPreviewEnabled || modernSingleton;
        if (UniformCityDemographyPreviewEnabled && (!unitOpening || IndividualDemographyPreviewEnabled))
            throw new InvalidOperationException("Uniform city demography requires unit opening and no legacy individual mode.");
        if (IndividualDemographyPreviewEnabled && !unitOpening)
            throw new InvalidOperationException("Individual demographic preview requires the one-worker opening.");
        if (unitOpening && !modernSingleton && (!BoundedTradePreviewEnabled || !growth || !enableLocalEconomy || tradeFixture is not null))
            throw new InvalidOperationException("Unit opening requires bounded demographic local economy, without trade fixture.");
        if (BoundedTradePreviewEnabled && (!growth || !enableLocalEconomy || tradeFixture is not null))
            throw new InvalidOperationException("Bounded trade preview requires the normal demographic local economy.");
        if (growth && (!enableLocalEconomy || !enablePersistentOrders || tradeFixture is not null))
            throw new InvalidOperationException("Demographic preview requires the signed persistent local economy, without trade acceptance fixture.");
        if (tradeFixture is not null && (!enableLocalEconomy ||
            System.Environment.GetEnvironmentVariable("GA_NEXT_R213_UI_SMOKE") != "1"))
            throw new InvalidOperationException("R231.3 trade fixture is acceptance-only and requires the eight-item local economy smoke.");
        if (enableLocalEconomy && (!enableCropPreview || !enablePersistentOrders || !enableConstructionPreview))
            throw new InvalidOperationException("Local economy preview requires signed persistent crop and construction QA.");
        if (ProductivePreviewEnabled && (!enableLocalEconomy || !enablePersistentOrders || !enableConstructionPreview))
            throw new InvalidOperationException("Productive infrastructure requires the signed persistent local economy preview.");
        if (enableCropPreview && !enablePersistentOrders) throw new InvalidOperationException("Crop preview requires persistent orders.");
        if (enablePersistentOrders && !enableConstructionPreview)
            throw new InvalidOperationException("Persistent preview requires construction preview.");
        if (demo.StateHash.FormatVersion != 11U ||
            demo.Snapshot.Workers.Workers.Count != 6 ||
            demo.Snapshot.Transport.IsInitialized ||
            demo.Snapshot.Treasury.IsInitialized)
            throw new InvalidOperationException(
                "R87 G18 visual QA requires the pristine six-worker fixture.");

        // Select existing canonical identities before economic initialization and queue deployment.
        // Legacy six-worker acceptance scenarios remain unchanged.
        var openingWorkers = demo.Snapshot.Workers.Workers.AsEnumerable();
        if (unitOpening)
            openingWorkers = openingWorkers.GroupBy(w => w.Owner)
                .Select(g => g.OrderBy(w => w.Id.Value).First()).OrderBy(w => w.Id.Value);
        var specialized = new PhysicalWorkerRuntimeState(
            openingWorkers.Select(w =>
                new PhysicalWorkerRuntimeRecord(
                    w.Id, w.Owner, w.CellId,
                    w.Owner == Red ? CommodityOne : CommodityTwo,
                    w.OutputMicroPerTurn, w.Activity,
                    w.DemandMultiplierMicro, w.TacticalTileId,
                    w.Occupation)),
            tacticalLocationsAuthoritative: true,
            occupationsAuthoritative: true);
        demo.Session.AcceptSnapshot(demo.Snapshot.WithWorkers(specialized));

        var world = demo.Session.GeneratedWorld;
        var fine = FoundationFineFirstPhysicalGeography.Generate(
            world, demo.Incidence);
        // The current singleton purchased-demography opening uses the
        // mineral-aware world identity. Older QA profiles retain V1;
        // an explicit physical override is reserved for regression comparison.
        string? identityMode = System.Environment.GetEnvironmentVariable("GA_NEXT_R238_WORLD_IDENTITY");
        bool mineralIdentity = identityMode switch
        {
            null => modernSingleton,
            "physical" => false,
            "mineral" => true,
            _ => throw new InvalidOperationException("World identity must be physical or mineral.")
        };
        var identity = mineralIdentity
            ? FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, demo.Incidence, fine)
            : FoundationFineFirstWorldgenCanonicalSignature.Compute(world, demo.Incidence, fine);
        string? marketMode = System.Environment.GetEnvironmentVariable("GA_NEXT_R238_MARKET");
        bool mineralMarket = marketMode switch
        {
            null => modernSingleton && mineralIdentity,
            "legacy" => false,
            "mineral" => true,
            _ => throw new InvalidOperationException("Market mode must be legacy or mineral.")
        };
        if (mineralMarket && (!modernSingleton || !mineralIdentity || !enableLocalEconomy))
            throw new InvalidOperationException("Mineral market requires signed singleton productive economy.");
        bool maturingEconomy = MaturingEconomyPreviewEnabled;
        if (maturingEconomy && (!mineralMarket || !modernSingleton || !enableLocalEconomy ||
            !enablePersistentOrders || !autonomousAi || !ProductivePreviewEnabled ||
            tradeFixture is not null || PurchasedDemographySmokeEnabled ||
            System.Environment.GetEnvironmentVariable("GA_NEXT_OPERATIONAL_PREVIEW") == "1"))
            throw new InvalidOperationException("Maturity preview requires the complete autonomous signed mineral singleton profile.");
        bool balancedEconomy = BalancedEconomyPreviewEnabled;
        if (balancedEconomy && !maturingEconomy)
            throw new InvalidOperationException("Balanced preview requires the explicit combined maturity and marginal-allocation profile.");
        // The full profile uses the already approved exclusive-node labor contract.
        if (mineralMarket) exclusiveNodeLabor = true;
        bool riverConstructionWidth = System.Environment.GetEnvironmentVariable("GA_NEXT_R245A_RIVER_CONSTRUCTION_WIDTH") == "1";
        bool continuousRiverResistance = System.Environment.GetEnvironmentVariable("GA_NEXT_R245C_CONTINUOUS_RIVER_RESISTANCE") == "1";
        if ((riverConstructionWidth || continuousRiverResistance) && (!enableLocalEconomy || !enableConstructionPreview ||
            System.Environment.GetEnvironmentVariable("GA_NEXT_R244_MIXED_TRADE") != "1"))
            throw new InvalidOperationException("River width/resistance requires explicit signed mixed construction QA.");
        string logisticsQa = LogisticsQaMode;
        if (logisticsQa.Length != 0 &&
            (logisticsQa is not ("linear" or "autonomy" or "integrated" or "integratedreduced") ||
             !automatic || !balancedEconomy || !enablePersistentOrders ||
             !enableLocalEconomy || !enableConstructionPreview || !riverConstructionWidth ||
             !continuousRiverResistance || NavalPreviewEnabled ||
             System.Environment.GetEnvironmentVariable("GA_NEXT_R244_MIXED_TRADE") != "1" ||
             System.Environment.GetEnvironmentVariable("GA_NEXT_OPERATIONAL_PREVIEW") == "1"))
            throw new InvalidOperationException("R246 logistics QA requires the signed balanced mixed continuous-river automatic-birth profile.");
        bool reducedTransfer = logisticsQa == "integratedreduced";
        bool integratedLogistics = logisticsQa == "integrated" || reducedTransfer;
        if (IntegratedLogisticsSmokeEnabled && (!integratedLogistics || AutomaticBirthSmokeEnabled))
            throw new InvalidOperationException("R247V smoke requires the isolated integrated logistics profile.");
        var configuration = Profile(enableCropPreview, enableLocalEconomy, BoundedTradePreviewEnabled, unitOpening, recalibratedCoast,
            primitiveDemand: modernSingleton, mineralMarket: mineralMarket, marginalAllocation: maturingEconomy,
            balancedEconomy: balancedEconomy, sustainabilityDemandMicro: sustainabilityCandidate,
            riverConstructionWidth: riverConstructionWidth, continuousRiverResistance: continuousRiverResistance);
        // QA-only provisional equal basic-resource yields; existing commodity 1/2 are wood/stone only in this experiment.
        ulong basicOutput = balancedEconomy ? FoundationIndependentCommodityDemand.BalancedBasicReferenceOutputMicro : 1_000_000UL;
        var basic = enableLocalEconomy ? new FoundationBasicResourceProductionPolicy(CommodityOne, CommodityTwo, basicOutput, basicOutput) : null;
        var agriculture = enableCropPreview ? new FoundationAgriculturalProductionPolicy(fine, demo.Incidence, CropItems(), 2_000_000UL, basic) : null;
        var shallowMode = System.Environment.GetEnvironmentVariable(
            "GA_NEXT_QA_SHALLOW_PORTS") == "1";
        FoundationExperimentalShallowFreightPolicy? shallow = null;
        if (shallowMode)
        {
            // R119 mild-p25 A/B: same G18 fine-first sea-depth quantile
            // determines the research cutoff, with NO invented meter scale.
            // Explicit QA-only switch, absent in normal gameplay.
            var sortedSeaDepths = fine.FineElevationRaw
                .Where(elevation => elevation <= fine.SeaLevelRaw)
                .Select(elevation => fine.SeaLevelRaw - elevation)
                .OrderBy(depth => depth).ToArray();
            if (sortedSeaDepths.Length == 0)
                throw new InvalidOperationException(
                    "Shallow port QA requires an actual navigable sea.");
            long threshold = sortedSeaDepths[
                (sortedSeaDepths.Length - 1) / 4];
            if (threshold <= 0)
                throw new InvalidOperationException(
                    "Shallow port QA requires a positive relative depth.");
            shallow = new FoundationExperimentalShallowFreightPolicy(
                threshold, 10U, 3U, 20U);
            global::Godot.GD.Print($"GA_NEXT_R120_SHALLOW_PORT_AB_ENABLED " +
                $"threshold_raw={threshold} coast_operating_pct=10 " +
                "sea_operating_pct=3 port_construction_pct=20 " +
                "depth_is_not_meters=true experimental=true");
        }
        else
            global::Godot.GD.Print("GA_NEXT_R120_SHALLOW_PORT_AB_BASELINE enabled=false");
        var opening = FoundationFineFirstEconomicCycleGate.OpenNewEconomy(
            demo.Snapshot, world, demo.Incidence, fine, identity,
            configuration, shallow);
        if (recalibratedCoast)
        {
            // Inspect actual seeded costs on the signed topology, not merely
            // the input coefficients. Slope remains the existing land surcharge.
            var byEdge = opening.Transport.Edges.ToDictionary(e => e.Edge);
            int ports = 0, sea = 0, ground = 0;
            foreach (var e in demo.Incidence.FineTopology.Edges)
            {
                var kind = fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                    (int)e.IncidentCellIds[1].Value - 1);
                var row = byEdge[new PhysicalTacticalEdgeId(demo.Incidence.Refinement.FineParameters, e.Id)];
                var cost = row.FreePhysicalCostMicroPerWholeCargoUnit;
                if (kind == FoundationFineTransportCrossingKind.Port)
                {
                    if (cost != R234ACoastEdgeCostMicro) throw new InvalidOperationException("R234A port cost mismatch.");
                    ports++;
                }
                else if (kind == FoundationFineTransportCrossingKind.OpenSea)
                {
                    if (cost != QaSeaEdgeCostMicro) throw new InvalidOperationException("R234A sea cost mismatch.");
                    sea++;
                }
                else if (kind == FoundationFineTransportCrossingKind.Ground)
                {
                    if (cost < QaLandEdgeCostMicro) throw new InvalidOperationException("R234A land cost mismatch.");
                    ground++;
                }
            }
            if (ports == 0 || sea == 0 || ground == 0)
                throw new InvalidOperationException("R234A QA requires all three crossing classes.");
            global::Godot.GD.Print($"GA_NEXT_R234A_COASTAL_FREIGHT_PASS land_base=250000 coast=1000000 sea=25000 ports={ports} signed=true");
        }
        demo.Session.AcceptFineFirstOpening(
            opening, demo.Incidence, fine, identity);
        var bound = demo.Snapshot.WorldBinding ??
            throw new InvalidOperationException("Missing fine-first startup identity.");
        if (bound.HasMineralWorldIdentity != mineralIdentity ||
            bound.WorldSignatureSha256Hex != identity.Sha256Hex)
            throw new InvalidOperationException("Startup world identity differs from signed geography.");
        if (mineralIdentity)
            global::Godot.GD.Print($"GA_NEXT_R238D4C_STARTUP_PASS version=1002 foci={fine.MineralField.Foci.Count} mineral_digest={fine.MineralSignatureSha256Hex} world_digest={identity.Sha256Hex}");
        if (enableTemporalFinancialVisualSmoke || enableConstructionPreview)
        {
            // R179 opt-in on the SAME signed G18 opening and existing worker
            // census. Required by the R167/R170 travel and financial journal;
            // never installed in ordinary or legacy visual QA sessions.
            demo.Session.AcceptSnapshot(
                FoundationPersistedEdgeTravelTransitions.DeployEmpty(
                    demo.Session.Snapshot));
        }
        if (enableConstructionPreview && !unitOpening)
        {
            // QA-only one existing idle builder; retain all identities and locations.
            var snapshot = demo.Session.Snapshot;
            var builder = snapshot.Workers.Workers.First(w => w.Owner == Red && w.Occupation == PhysicalWorkerOccupation.Forestry);
            var workers = new PhysicalWorkerRuntimeState(snapshot.Workers.Workers.Select(w => w.Id == builder.Id
                ? w.WithTacticalAssignment(w.TacticalTileId!.Value, w.CellId, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned) : w),
                tacticalLocationsAuthoritative: true, occupationsAuthoritative: true);
            demo.Session.AcceptSnapshot(snapshot.WithWorkers(workers).WithConstructions(
                new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>())));
        }
        if (tradeFixture is not null)
        {
            // Keep the signed fine-first world, canonical edge costs, six real
            // identities and eight-item policy. Only the opening placements
            // differ. Both cells share a chart so the positive edge is resident.
            var incidence = demo.Incidence;
            var crossing = incidence.FineTopology.Edges
                .Where(e => fine.CrossingAtIndices((int)e.IncidentCellIds[0].Value - 1,
                    (int)e.IncidentCellIds[1].Value - 1) == FoundationFineTransportCrossingKind.Ground)
                .OrderBy(e => e.Id.Value)
                .First(e => incidence.TileIncidences[(int)e.IncidentCellIds[0].Value - 1].IncidentCoarseCellIds
                    .Intersect(incidence.TileIncidences[(int)e.IncidentCellIds[1].Value - 1].IncidentCoarseCellIds).Any());
            var source = crossing.IncidentCellIds[0];
            var destination = tradeFixture == "remote" ? crossing.IncidentCellIds[1] : source;
            var snapshot = demo.Snapshot;
            var census = snapshot.Workers.Workers.Select(w =>
            {
                var cell = w.Owner == Red ? source : destination;
                var region = incidence.TileIncidences[(int)cell.Value - 1].IncidentCoarseCellIds
                    .OrderBy(id => id.Value).First();
                return w.WithTacticalLocationAndActivity(
                    new PhysicalTacticalTileId(incidence.Refinement.FineParameters, cell), region, w.Activity);
            });
            demo.Session.AcceptSnapshot(snapshot.WithWorkers(new PhysicalWorkerRuntimeState(census,
                tacticalLocationsAuthoritative: true, occupationsAuthoritative: true)));
            global::Godot.GD.Print($"GA_NEXT_R2313_FIXTURE mode={tradeFixture} source={source.Value} destination={destination.Value} workers={snapshot.Workers.Workers.Count} policy=unchanged");
        }
        if (enableConstructionPreview && unitOpening)
            demo.Session.AcceptSnapshot(demo.Snapshot.WithConstructions(
                new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>())));
        if (enablePersistentOrders)
            demo.Session.AcceptSnapshot(demo.Snapshot.DeployInitialWorkerOrders());
        if (ProductivePreviewEnabled)
            demo.Session.AcceptSnapshot(demo.Snapshot.DeployInitialProductiveInfrastructure(
                mineralMarket ? FoundationTechnicalProductionCatalog.ProductiveReferences() :
                Enum.GetValues<FoundationProductiveActivity>().Select(activity =>
                    new FoundationProductiveReference(activity, 2_000_000UL))));
        var minerals = mineralMarket ? new FoundationMineralProductionPolicy(world, demo.Incidence, fine,
            demo.Snapshot.WorldBinding!, 1_000_000UL) : null;
        if (purchased)
            demo.Session.AcceptSnapshot(demo.Snapshot.DeployInitialPurchasedDemography(
                QaBirthInitialMoneyMicro, QaBirthReferenceAcquisitions));
        if (UniformCityDemographyPreviewEnabled)
            demo.Session.AcceptSnapshot(demo.Snapshot.WithWorkers(new PhysicalWorkerRuntimeState(
                demo.Snapshot.Workers.Workers.Select(w => w.WithUniformCityDemography()), true, true)));
        if (IndividualDemographyPreviewEnabled || automatic)
            demo.Session.AcceptSnapshot(demo.Snapshot.WithWorkers(new PhysicalWorkerRuntimeState(
                demo.Snapshot.Workers.Workers.Select(w => w.WithBirthWaitTurns(0UL)), true, true)));
        if (System.Environment.GetEnvironmentVariable("GA_NEXT_R240N33_CANONICAL_AUDIT") == "1")
        {
            if (!sustainabilityCandidate.HasValue || !automatic || !AutomaticBirthSmokeEnabled)
                throw new InvalidOperationException("Canonical efficiency audit requires explicit primitive candidate QA.");
            demo.Session.AcceptSnapshot(demo.Snapshot.DeployInitialHumanEfficiency(1_000_000UL, 11UL, 25UL,
                appliesToProduction: System.Environment.GetEnvironmentVariable("GA_NEXT_R240N34_LIVE_AUDIT") == "1",
                 inheritsNewbornEfficiency: System.Environment.GetEnvironmentVariable("GA_NEXT_R240N34_LIVE_AUDIT") == "1"));
        }
        IReadOnlyDictionary<CivilizationId, FoundationCivilizationKnowledgeScope>? navalScopes = null;
        NavalSmokeDestination = null;
        if (NavalPreviewEnabled)
        {
            var snapshot = demo.Snapshot;
            if (NavalSmokeEnabled)
            {
                // Select a real signed water node with two navigable shores.
                // The smoke scopes authorize only this route, no ground shortcut.
                var map = demo.Incidence;
                var candidates = map.FineTopology.Cells.Select(cell => (cell.Id,
                    Shores: cell.AdjacentCellIds.Where(n =>
                        fine.CrossingAtIndices((int)cell.Id.Value - 1, (int)n.Value - 1) == FoundationFineTransportCrossingKind.Port &&
                        fine.SurfaceAtIndex((int)n.Value - 1) == FoundationFineSurfaceKind.Land &&
                        fine.CanTraverseOnFoot((int)n.Value - 1)).OrderBy(n => n.Value).ToArray()))
                    .First(c => fine.SurfaceAtIndex((int)c.Id.Value - 1) != FoundationFineSurfaceKind.Land && c.Shores.Length >= 2);
                var origin = new PhysicalTacticalTileId(map.Refinement.FineParameters, candidates.Shores[0]);
                var water = new PhysicalTacticalTileId(map.Refinement.FineParameters, candidates.Id);
                var destination = new PhysicalTacticalTileId(map.Refinement.FineParameters, candidates.Shores[1]);
                var foreign = new PhysicalTacticalTileId(map.Refinement.FineParameters,
                    map.FineTopology.Cells.First(c => c.Id != candidates.Shores[0] && c.Id != candidates.Shores[1] &&
                        fine.SurfaceAtIndex((int)c.Id.Value - 1) == FoundationFineSurfaceKind.Land &&
                        fine.CanTraverseOnFoot((int)c.Id.Value - 1)).Id);
                var human = demo.HumanCivilizations.Single();
                snapshot = snapshot.WithWorkers(new PhysicalWorkerRuntimeState(snapshot.Workers.Workers.Select(w =>
                {
                    var node = w.Owner == human ? origin : foreign;
                    var region = map.TileIncidences[(int)node.FineStrategicCellId.Value - 1].IncidentCoarseCellIds[0];
                    return w.WithTacticalLocationAndActivity(node, region, PhysicalWorkerActivity.Other);
                }), true, true));
                navalScopes = snapshot.Civilizations.Civilizations.ToDictionary(c => c, c => c == human
                    ? new FoundationCivilizationKnowledgeScope(new[] { origin, water, destination },
                        new[] { (origin, water), (water, destination) })
                    : new FoundationCivilizationKnowledgeScope(new[] { foreign },
                        Array.Empty<(PhysicalTacticalTileId, PhysicalTacticalTileId)>()));
                NavalSmokeDestination = destination;
            }
            demo.Session.AcceptSnapshot(snapshot.WithPhysicalEdgeTravel(snapshot.Workers,
                snapshot.EdgeTravels.EnableNavalVoyages(QaNavalCargoMicro)));
        }
        FoundationLogisticsCongestionResearchPolicy? logisticsResearch = logisticsQa.Length == 0 ? null :
            new FoundationLogisticsCongestionResearchPolicy(
                new(50_000U, 1_000_000U, 500_000U), 1_000_000L, 500_000UL, 4U,
                ApplyToMarket: true, GroundConsolidation: integratedLogistics ? null : new(250_000U, 2U),
                MaritimeAutonomy: logisticsQa is "autonomy" or "integrated" or "integratedreduced"
                    ? new FoundationMaritimeAutonomyResearchPolicy(20UL,
                        FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy) : null,
                ExcludeLongitudinalRiverCongestion: !integratedLogistics,
                UniversalConsolidation: integratedLogistics ? new(250_000U, 2U, 500_000UL) : null,
                ProceduralRiverNavigation: integratedLogistics,
                ProgressiveNaturalCosts: integratedLogistics,
                ReducedTransferCosts: reducedTransfer);
        var host = new FoundationTacticalHumanAiTurnHost(
            demo.Session, demo.Incidence, demo.HumanCivilizations,
            // Full-map QA only; normal and existing smoke launchers unchanged.
            demo.AiCivilizations.ToDictionary(
                civ => civ,
                civ => autonomousAi ? (IFoundationTacticalAiTurnPolicy)new FoundationPersistentAutonomousEconomicAiPolicy() :
                    enablePersistentOrders ? (IFoundationTacticalAiTurnPolicy)new FoundationTacticalAiHoldPolicy() :
                    new FoundationTacticalAiResumeProductionPolicy()),
            enableMonetaryInfrastructure: true,
            settlementPolicy: configuration.Settlement,
            fineGeography: fine, fineSignature: identity,
            physicalTravelPolicy: enableTemporalFinancialVisualSmoke || enableConstructionPreview
                ? new FoundationGroundEdgeTravelTimePolicy(1_400_000UL)
                : null,
            constructionMoneyMicroPerWholeWork: enableConstructionPreview ? 1_000_000UL : null,
            enableDemographicGrowth: growth, agriculture: agriculture,
            operationalPolicy: enablePersistentOrders && System.Environment.GetEnvironmentVariable("GA_NEXT_OPERATIONAL_PREVIEW") == "1"
                ? new FoundationOperationalFreightShadowPolicy(1_000_000UL, 1_000_000UL) : null,
            enableExperimentalLocalEconomy: enableLocalEconomy, enableDefaultAutomaticBase: enableLocalEconomy,
            knowledgeScopes: navalScopes, enableExclusiveNodeLabor: exclusiveNodeLabor,
            navalDepartureTimeMicro: NavalPreviewEnabled ? QaNavalTimeMicro : null, minerals: minerals,
            inventoryDemandPolicy: maturingEconomy ? FoundationInventoryDemandPolicy.CreateMaturingCandidate() : null,
            automaticBirths: automatic,
            mixedSettlement: System.Environment.GetEnvironmentVariable("GA_NEXT_R244_MIXED_TRADE") == "1"
                ? new FoundationMixedTemporalSettlementConfiguration(world,configuration)
                    { RetainLogisticsCargoHistory = logisticsResearch is not null,
                      CongestionResearch = logisticsResearch } : null);
        if (logisticsResearch is not null)
            global::Godot.GD.Print($"GA_NEXT_R246_LOGISTICS_READY mode={logisticsQa} congestion=true river_longitudinal_congestion={(integratedLogistics ? "true" : "false")} consolidation=true recovery_inertia=2 experimental=true");
        if (reducedTransfer)
            global::Godot.GD.Print("GA_NEXT_R247Z_LOGISTICS_READY mode=integratedreduced universal=true procedural=true progressive=true transfer_micro=200000 hash_v=48 experimental=true");
        else if (integratedLogistics)
            global::Godot.GD.Print("GA_NEXT_R247V_LOGISTICS_READY mode=integrated universal=true procedural=true progressive=true hash_v=47 experimental=true");
        if (System.Environment.GetEnvironmentVariable("GA_NEXT_R245E_INTEGRATED_AUDIT") == "1")
        {
            if (!configuration.OperatingTransport.UseContinuousRiverResistance ||
                !configuration.MonetaryConstruction.IncludeRiverConstructionWidth)
                throw new InvalidOperationException("R245E opening policy not selected.");
            var thermal = FoundationFineRiverThermalNavigation.Generate(world, demo.Incidence, fine);
            var flows = thermal.Readings.ToDictionary(r => r.Hydraulic.Edge.Flow.Edge);
            var baseline = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world, demo.Incidence, fine,
                configuration.OperatingTransport, new FoundationMonetaryConstructionPolicy(2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL));
            var actual = host.Snapshot.Transport.Edges.ToDictionary(r => r.Edge);
            int positive = 0, nonvisible = 0, zero = 0;
            foreach (var row in baseline.Transport.Edges)
            {
                long flow = flows.TryGetValue(row.Edge.FineStrategicEdgeId, out var reading)
                    ? reading.Hydraulic.Edge.Flow.FlowRaw : 0L;
                ulong extra = configuration.MonetaryConstruction.RiverConstructionSurchargeMoneyMicro(flow);
                var seeded = actual[row.Edge];
                if (seeded.NaturalConstructionCostMoneyMicro != checked(row.NaturalConstructionCostMoneyMicro!.Value + extra) ||
                    seeded.FreePhysicalCostMicroPerWholeCargoUnit != row.FreePhysicalCostMicroPerWholeCargoUnit ||
                    seeded.CargoMicroAtReferenceLoad != row.CargoMicroAtReferenceLoad)
                    throw new InvalidOperationException("R245E actual opening transport differs from signed width policy.");
                if (extra == 0UL) zero++;
                else
                {
                    positive++;
                    if (reading.Kind == FoundationFineRiverKind.NotCanonized) nonvisible++;
                }
            }
            if (positive == 0 || nonvisible == 0 || zero == 0)
                throw new InvalidOperationException("R245E expected positive, invisible and zero flow examples in actual world.");
            global::Godot.GD.Print($"GA_NEXT_R245E_OPENING_PASS positive={positive} nonvisible={nonvisible} zero={zero} exact=true");
        }
        if (maturingEconomy)
            global::Godot.GD.Print("GA_NEXT_R238E6D5_MATURITY_READY inventory=evolving allocation=marginal experimental=true");
        if (balancedEconomy)
            global::Godot.GD.Print("GA_NEXT_R238E6E5_BALANCED_READY profile=D inventory=evolving allocation=marginal experimental=true");
        if (sustainabilityCandidate is { } candidateTotal)
            global::Godot.GD.Print($"GA_NEXT_R240B2_READY total_micro={candidateTotal} basket=primitive");
        if (automatic)
            global::Godot.GD.Print("GA_NEXT_R239C_AUTOMATIC_READY singleton=true purchases=false zero_weight_skip=true");
        if (independent)
            global::Godot.GD.Print("GA_NEXT_R239B_INDEPENDENT_READY purchases=false growth=false singleton=true");
        if (purchased)
            global::Godot.GD.Print($"GA_NEXT_R236E2_READY founders=1 cash=zero hash_v={host.StateHash.FormatVersion} experimental=true");
        if (NavalPreviewEnabled)
            global::Godot.GD.Print($"GA_NEXT_R234H_NAVAL_READY cargo_micro={QaNavalCargoMicro} natural_time_micro={QaNavalTimeMicro} hash_v={host.StateHash.FormatVersion} smoke={NavalSmokeEnabled} experimental=true");
        if (autonomousAi) global::Godot.GD.Print($"GA_NEXT_R233E_AUTONOMOUS_AI_READY experimental=true full_map_qa={(navalScopes is null).ToString().ToLowerInvariant()}");
        if (exclusiveNodeLabor) global::Godot.GD.Print("GA_NEXT_R234B2_EXCLUSIVE_NODE_LABOR_READY experimental=true");
        if (enableLocalEconomy) global::Godot.GD.Print($"GA_NEXT_R22813C_LOCAL_ECONOMY_READY experimental=true automatic_default=true commodities={(mineralMarket ? 20 : 8)}");
        if (mineralMarket) global::Godot.GD.Print("GA_NEXT_R238E5B_MARKET_READY commodities=20 productive_types=15 primitive=true");
        return (host, fine, identity);
    }

    internal static FoundationTacticalHumanAiTurnHost Prepare(
        FoundationTacticalHumanAiTurnHost demo)
    {
        ArgumentNullException.ThrowIfNull(demo);
        if (demo.StateHash.FormatVersion != 11U ||
            demo.Snapshot.Workers.Workers.Count != 6 ||
            demo.Snapshot.Workers.Workers.Count(w => w.Owner == Red) != 3 ||
            demo.Snapshot.Workers.Workers.Count(w => w.Owner == Blue) != 3)
            throw new InvalidOperationException(
                "QA economic trade needs the exact six real worker fixture.");
        var specialized = new PhysicalWorkerRuntimeState(
            demo.Snapshot.Workers.Workers.Select(w =>
                new PhysicalWorkerRuntimeRecord(
                    w.Id, w.Owner, w.CellId,
                    w.Owner == Red ? CommodityOne : CommodityTwo,
                    w.OutputMicroPerTurn, w.Activity,
                    w.DemandMultiplierMicro, w.TacticalTileId,
                    w.Occupation)),
            tacticalLocationsAuthoritative: true,
            occupationsAuthoritative: true);
        demo.Session.AcceptSnapshot(demo.Snapshot.WithWorkers(specialized));
        return FoundationGameplayEconomicBootstrap.Enable(
            demo, Profile());
    }
}
