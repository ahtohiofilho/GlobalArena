using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Trusted experimental bootstrap, independent of Godot and process flags.
// These are existing laboratory profiles, not approved production balance.
internal sealed record SuefExperimentalStartProfile(bool TinyPriceFixture,bool Minerals,
    bool Sustainability,bool IncreasedCropReference);

// Explicit caller-owned candidate, never a normal-game balance default.
internal sealed record SuefRecomposedEnergyExtensions(uint ProductivityBonusMicro,
    SuefElectricalFuelPolicy Fuel,uint DryCoolingFactorMicro,SuefElectricalMaintenancePolicy Maintenance);

internal sealed record SuefExperimentalStartConfiguration(SuefNewWorldOptions World,
    SuefNewGameRules Rules,CivilizationRuntimeState Roster,CivilizationId Human,
    IReadOnlyList<SuefAiGrowthRequest> Ai)
{
    // Current fresh in-memory game policy, common to civilian and military
    // startup. Keep historical recipe composition intact for saved replay.
    // The shared cycle law, not the type of buyer, controls every sea quote.
    internal SuefExperimentalStartConfiguration WithCurrentMaritimeLaw()
        =>this with {Rules=Rules with {Cycle=Rules.Cycle with
            {AutonomyLaw=FoundationMaritimeAutonomyLaw.OriginCapabilityInRateOnly}}};

    // Explicit fresh civilian laboratory recipe; never change the
    // historical startup or save recipes. Preserve exact worker ratios.
    internal SuefExperimentalStartConfiguration WithReferenceEconomy()
    {
        var original=Rules.Settlement.Demand;
        var items=original.Commodities;
        var profiles=Enum.GetValues<FoundationPhysicalDemandProfile>();
        var reference=items.Select(i=>original.IntensityMicroPerWorker(
            FoundationPhysicalDemandProfile.AgricultureProduction,i)).ToArray();
        if(reference.Any(v=>v==0UL)||profiles.Any(p=>items.Where((item,i)=>
            original.IntensityMicroPerWorker(p,item)!=reference[i]).Any()))
            throw new ArgumentException("Reference economy requires the qualified invariant positive worker basket.");
        var gcd=reference.Aggregate(BigInteger.Zero,(v,r)=>BigInteger.GreatestCommonDivisor(v,r));
        var weights=reference.Select(r=>checked((ulong)(r/gcd))).ToArray();
        ulong total=weights.Aggregate(0UL,(sum,r)=>checked(sum+r));
        ulong unit=1_000_000UL/total;
        if(unit==0UL)throw new ArgumentException("Reference basket cannot be represented.");
        var demand=new FoundationActivityCommodityDemandPolicy(items,profiles.SelectMany(p=>
            items.Select((item,i)=>new FoundationActivityCommodityDemandCoefficient(p,item,checked(weights[i]*unit)))));
        var inventory=SuefProgressiveInventoryDemand.Basic(SuefBasicStructuralCalibration.MonetaryReferenceMicro,
            SuefBasicStructuralCalibration.MonetaryReferenceMicro);
        var loss=new SuefCapitalLossPreviewPolicy(inventory.Transitions.Select(r=>
            new SuefCapitalLossAudit.Weight(r.Source,r.Commodity,1UL)),new(1,10),applyExperimentalLoss:true);
        return this with {Rules=Rules with {InventoryDemand=inventory,CapitalLossPolicy=loss,
            Settlement=new FoundationAuthoritativeEconomicSettlementPolicy(demand,Rules.Settlement.Cargo,Rules.Settlement.TaxRates)}};
    }

    internal SuefNewGameSession Start()
    {
        var game=SuefNewGame.Create(World,Rules,Roster,Human,Ai);
        if(Rules.TerritorialProduction is not null)
        {
            // One existing bounded provincial review slot. Initial scopes
            // come from actual founders; the human retains manual control.
            // Budget for up to 13 producers (seven founders plus six first
            // purchases), not only the initial singleton census. Three
            // complete comparisons stay bounded; no unbounded retry.
            // Enable existing matched funded review for AI founders only.
            // Trial amounts/reserve are explicit laboratory settings, not
            // changes to construction prices or unconditional spending.
            var requests=game.Session.Current.Workers.Workers
                .Where(w=>w.Owner!=Human).Select(w=>(w.Owner,w.CellId)).Distinct()
                .OrderBy(p=>p.Owner.Value).ThenBy(p=>p.CellId.Value)
                .Select(p=>new SuefProvincialExpansionTurnRequest(
                    new(p.Owner,p.CellId,4,System.Numerics.BigInteger.Zero),
                    new(p.CellId,SuefProvincialExpansionMode.WithInvestments),
                    100,3,96,1536L,16,1024L,10_000_000L,
                    InvestmentPolicy:new SuefProvincialInvestmentPolicy(p.Owner,
                        new[]{new SuefProvincialInvestmentPermission(p.CellId,true,true,200_000UL)},
                        200_000UL,100_000UL),
                    InvestmentSizes:new SuefProvincialExpansionInvestmentSizes(100_000UL,100_000UL,20))).ToArray();
            if(requests.Length!=0)game.Player.ConfigureCollectiveProvincialExpansion(requests);
        }
        return game;
    }
    // Explicit opt-in civilian startup. The historical Start/restore
    // path and its recipe remain unchanged. No implicit AI balance,
    // visual activation or military authority follows from this profile.
    internal SuefRecomposedCivilianHost StartRecomposedCivilian(
        SuefPlanetMorphologyLab.Model morphology,bool faults,long resistanceReferenceRaw,
        SuefRecomposedCollectiveDiscoveryRequest automation,bool calibratedShoreline=false,bool regionalRoughness=false,bool conservedLakes=false,
        SuefFounderOpeningStyle? founderStyle=null,bool electricalOperation=false,bool industrialOperation=false,SuefRecomposedEnergyExtensions? energyExtensions=null,int reliefAmplitudePercent=100,bool compactMicroRelief=false,int faultAmplitudePercent=100,bool compressHighRelief=false)
    {
        ArgumentNullException.ThrowIfNull(automation);
        var (source,provider,cycle)=PrepareRecomposedCivilian(morphology,faults,resistanceReferenceRaw,
            calibratedShoreline,regionalRoughness,conservedLakes,founderStyle,electricalOperation,industrialOperation,energyExtensions,reliefAmplitudePercent,compactMicroRelief,faultAmplitudePercent,compressHighRelief);
        var opening=SuefRecomposedFirstPublication.Publish(source,Array.Empty<SuefFounderStep>(),
            Rules.Time,provider,Rules.Settlement,cycle);
        return new(opening,Human,automation);
    }

    // Explicit opt-in host startup. The hybrid provincial market is the
    // only calendar on this path; failure propagates without native fallback.
    // No AI policy is accepted until a provincial automation contract exists.
    internal ISuefCivilianPlayerSession StartProvinceCivilian(
        SuefPlanetMorphologyLab.Model morphology,bool faults,long resistanceReferenceRaw,long maximumWaterTargets,
        bool calibratedShoreline=false,bool regionalRoughness=false,bool conservedLakes=false,
        SuefFounderOpeningStyle? founderStyle=null,bool electricalOperation=false,bool industrialOperation=false,
        SuefRecomposedEnergyExtensions? energyExtensions=null,int reliefAmplitudePercent=100,
        bool compactMicroRelief=false,int faultAmplitudePercent=100,bool compressHighRelief=false,bool workerContext=false,bool continuousTerritorialExperiment=false,
        FoundationHumanConditionResponse.Inertia? humanConditionInertia=null,bool referenceEconomy=false)
    {
        if(referenceEconomy&&(!workerContext||!continuousTerritorialExperiment||!conservedLakes||
            humanConditionInertia?.Numerator!=1UL||humanConditionInertia.Denominator!=10UL))
            throw new ArgumentException("Reference economy requires civilian D1/H10 and conserved lakes.");
        if(humanConditionInertia is not null&&!continuousTerritorialExperiment)
            throw new ArgumentException("Human condition experiment requires territorial D1.");
        if(continuousTerritorialExperiment&&!workerContext)
            throw new ArgumentException("Territorial experiment requires worker context.");
        if(workerContext)
        {
            if(!calibratedShoreline||electricalOperation||industrialOperation||energyExtensions is not null)
                throw new ArgumentException("Worker context requires calibrated civilian shoreline without energy/industry.");
            var configuration=this with {Rules=Rules with {Logistics=SuefBasicStructuralCalibration.GroundReference(Rules.Logistics)}};
            if(referenceEconomy)configuration=configuration.WithReferenceEconomy();
            var (genesis,contextProvider,contextCycle)=configuration.PrepareRecomposedCivilian(morphology,faults,resistanceReferenceRaw,
                calibratedShoreline,regionalRoughness,conservedLakes,founderStyle,false,false,null,reliefAmplitudePercent,
                compactMicroRelief,faultAmplitudePercent,compressHighRelief,workerContext:true,
                continuousTerritorialExperiment:continuousTerritorialExperiment,humanConditionInertia:humanConditionInertia,rootMaintenanceExperiment:referenceEconomy);
            return new SuefProvincePlayerSession(genesis,configuration.Rules.Time,contextProvider,
                configuration.Rules.Settlement,contextCycle with {ExactCivilianMarket=true},maximumWaterTargets,Human,autoCultivationProduction:true);
        }
        if(maximumWaterTargets<0)throw new ArgumentOutOfRangeException(nameof(maximumWaterTargets));
        var (source,provider,cycle)=PrepareRecomposedCivilian(morphology,faults,resistanceReferenceRaw,
            calibratedShoreline,regionalRoughness,conservedLakes,founderStyle,electricalOperation,industrialOperation,
            energyExtensions,reliefAmplitudePercent,compactMicroRelief,faultAmplitudePercent,compressHighRelief);
        var opening=SuefProvinceStationaryPublication.Publish(source,Rules.Time,provider,Rules.Settlement,
            cycle with {ExactCivilianMarket=true},maximumWaterTargets,hybridRegional:true);
        return new SuefProvincePlayerSession(opening,Human);
    }

    // Shared trusted genesis preparation for the opening and command replay.
    // A null style preserves the historic unweighted neutral opening exactly.
    internal (WorldState.SuefGenesisExploration Source,SuefRecomposedCalendarProvider Provider,SuefEconomicCyclePolicy Cycle)
        PrepareRecomposedCivilian(SuefPlanetMorphologyLab.Model morphology,bool faults,long resistanceReferenceRaw,
        bool calibratedShoreline=false,bool regionalRoughness=false,bool conservedLakes=false,SuefFounderOpeningStyle? founderStyle=null,
        bool electricalOperation=false,bool industrialOperation=false,SuefRecomposedEnergyExtensions? energyExtensions=null,int reliefAmplitudePercent=100,bool compactMicroRelief=false,int faultAmplitudePercent=100,bool compressHighRelief=false,bool workerContext=false,bool continuousTerritorialExperiment=false,
        FoundationHumanConditionResponse.Inertia? humanConditionInertia=null,bool rootMaintenanceExperiment=false)
    {
        if(rootMaintenanceExperiment&&(!workerContext||!continuousTerritorialExperiment))
            throw new ArgumentException("Root maintenance requires the qualified contextual civilian profile.");
        if(humanConditionInertia is not null&&!continuousTerritorialExperiment)
            throw new ArgumentException("Human condition experiment requires territorial D1.");
        if(continuousTerritorialExperiment&&(!workerContext||!conservedLakes))
            throw new ArgumentException("Territorial experiment requires worker context and conserved lakes.");
        if(workerContext&&(!calibratedShoreline||electricalOperation||industrialOperation||energyExtensions is not null))
            throw new ArgumentException("Worker context requires calibrated civilian shoreline without energy/industry.");
        if(energyExtensions is not null&&(!electricalOperation||energyExtensions.Fuel is null||energyExtensions.Maintenance is null||
            energyExtensions.ProductivityBonusMicro==0U||energyExtensions.DryCoolingFactorMicro is 0U or >=1_000_000U))
            throw new ArgumentException("Require enabled electrical operation and explicit complete energy extensions.");
        if(industrialOperation&&(!electricalOperation||Rules.IndustrialWorkMoneyMicro is null||
            Rules.IndustrialMaintenance is null||Rules.IndustrialEffects is null))
            throw new ArgumentException("Industrial operation requires explicit electrical and industrial maintenance references.");
        var profile=founderStyle is { } style?SuefFounderOpeningCatalogue.Profile(style,World.Seed):null;
        if(conservedLakes&&!calibratedShoreline)throw new ArgumentException("Conserved lakes require the existing calibrated shoreline profile.");
        if(!Rules.Time.PhysicalGroundEffort||!Rules.SettleExperimentalMaintenance||
            Rules.InventoryDemand is null||Rules.CapitalLossPolicy is null||resistanceReferenceRaw<=0L)
            throw new ArgumentException("Require configured recomposed civilian time and maintenance policies.");
        T Stage<T>(string name,Func<T> work)
        {
            using var phase=FoundationTurnProfiler.Measure(name);
            return work();
        }
        using var preparation=FoundationTurnProfiler.Measure("startup.prepare");
        var donor=Stage("startup.morphology",()=>SuefNewGame.PrepareMorphologyAudit(World,morphology,regionalRoughness:regionalRoughness,compactMicroRelief:compactMicroRelief));
        var calibration=calibratedShoreline?
            new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL):null;
        var world=Stage("startup.fault_world",()=>SuefPreparedFaultWorld.Prepare(donor,faults,calibration,reliefAmplitudePercent,faultAmplitudePercent,compressHighRelief));
        if(conservedLakes)world=Stage("startup.lakes",()=>world.PrepareConservedLakes());
        var consumers=Stage("startup.consumers",()=>new SuefPreparedFaultConsumers(world,Rules,resistanceReferenceRaw,
            allowVerifiedTierHydrology:calibratedShoreline,allowConservedLakes:conservedLakes));
        var founders=Stage("startup.founders",()=>SuefNewGame.PlaceFaultFounders(consumers,Roster,true,Rules.FounderMinimumCropOutputMicro,profile));
        var source=Stage("startup.genesis",()=>SuefNewGame.ComposeFaultExploration(consumers,founders,Roster,Rules.Nutrition,mandatoryWarRing:profile is not null,unassignedFounders:workerContext));
        SuefElectricalPolicy? electrical=null;
        if(electricalOperation)
        {
            var reference=Rules.Electrical??throw new InvalidOperationException("Missing electrical reference policy.");
            electrical=new SuefElectricalPolicy(World.Physical,reference.References,
                reference.ManualLineReference??throw new InvalidOperationException("Missing line reference."),
                reference.DemandPerProducingWorkerMicro,reference.MaxRounds,reference.MaxPairChecks,true);
        }
        // Same experimental four-tier, half-turn first cultivation as
        // the qualified kernel fixtures. First close awaits player input.
        var ladder=workerContext?SuefBasicStructuralCalibration.Ladder(4):null;
        var provider=workerContext?
            new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,enableGrowth:true,
                naturalCollectionCandidate:true,laborCultivation:new(SuefBasicStructuralCalibration.MonetaryReferenceMicro,500_000UL),
                agriculturalLadder:ladder,groundLadder:ladder,
                paidPrimaryLadders:new Dictionary<CommodityId,FoundationCapitalInvestmentLadder>
                    {{new CommodityId(1U),ladder!},{new CommodityId(2U),ladder!}},
                passiveExploration:true,wildConstructionCollection:true,wildTravelCollection:true,explicitProductionAdmission:true,
                continuousTerritorialExperiment:continuousTerritorialExperiment,humanConditionInertia:humanConditionInertia,rootMaintenanceExperiment:rootMaintenanceExperiment):
            consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
            electricalConstruction:electrical,electricalOperation:electricalOperation,
            industrialConstructionRate:industrialOperation?Rules.IndustrialWorkMoneyMicro:null,
            industrialMaintenance:industrialOperation?Rules.IndustrialMaintenance:null,
            industrialEffects:industrialOperation?Rules.IndustrialEffects:null,
            electricalProductivityBonusMicro:energyExtensions?.ProductivityBonusMicro,
            electricalFuel:energyExtensions?.Fuel,dryCoolingFactorMicro:energyExtensions?.DryCoolingFactorMicro,
            electricalMaintenance:energyExtensions?.Maintenance);
        var cycle=calibratedShoreline?Rules.Cycle with
            {ExactCivilianMarket=true,ExperimentalShorelineMarket=true}:Rules.Cycle;
        return (source,provider,cycle);
    }

    // Existing exact archive verifies the regenerated opening and each close.
    // This is not a standalone save of the recipe or AI scheduling state.
    internal SuefRecomposedFirstPublication RestoreRecomposedCivilian(Stream archive,
        SuefPlanetMorphologyLab.Model morphology,bool faults,long resistanceReferenceRaw,
        bool calibratedShoreline=false,bool regionalRoughness=false,bool conservedLakes=false,SuefFounderOpeningStyle? founderStyle=null,
        bool electricalOperation=false,bool industrialOperation=false,SuefRecomposedEnergyExtensions? energyExtensions=null,int reliefAmplitudePercent=100,bool compactMicroRelief=false,int faultAmplitudePercent=100,bool compressHighRelief=false)
    {
        var (source,provider,cycle)=PrepareRecomposedCivilian(morphology,faults,resistanceReferenceRaw,
            calibratedShoreline,regionalRoughness,conservedLakes,founderStyle,electricalOperation,industrialOperation,energyExtensions,reliefAmplitudePercent,compactMicroRelief,faultAmplitudePercent,compressHighRelief);
        return SuefExactCivilianReplayArchive.Read(archive,source,Rules.Time,provider,Rules.Settlement,cycle);
    }

    internal SuefAcceptedGame RestoreAccepted(Stream source)=>SuefNewGame.RestoreAccepted(source,World,Rules,Roster,Human);
    internal SuefAcceptedGame RestoreAcceptedPrepared(Stream source,SuefPreparedWorldGeography geography)
        =>SuefNewGame.RestoreAcceptedPrepared(source,geography,Rules,Roster,Human);
}

internal static class SuefExperimentalStartup
{
    internal static SuefExperimentalStartConfiguration Laboratory(SuefExperimentalStartProfile profile)
        =>Compose(profile,new SuefNewWorldOptions(20261013UL,new GoldbergParameters(48,0),
            new GoldbergParameters(8,0),35,new SuefRetentionProjectionProfile(500_000,50_000),500_000L),7);

    // Bounded interactive candidate choices; not production scale approval.
    internal static SuefExperimentalStartConfiguration Candidate(ulong seed,int physical,int civilizationCount,uint recipeVersion=SuefCandidateSaveFile.RecipeVersion,bool manualRoster=false)
    {
        int maximum=manualRoster?24:7;
        if(physical is not (48 or 96) || civilizationCount<2 || civilizationCount>maximum)
            throw new ArgumentException($"Select G48 or G96 and 2–{maximum} civilizations.");
        if(recipeVersion is not (1U or 2U or 3U or 4U)) throw new ArgumentException("Unsupported candidate recipe version.");
        var config=Compose(new(false,true,true,true),
            new SuefNewWorldOptions(seed,new GoldbergParameters(physical,0),
                new GoldbergParameters(physical/6,0),35,new SuefRetentionProjectionProfile(500_000,50_000),500_000L),
            civilizationCount);
        // v1 historical opening remains reconstructible. v2 changes only
        // founder eligibility: H=1, one crop, full local receipt, conversion=1.
        if(recipeVersion==1U) return config;
        config=config with {Rules=config.Rules with {FounderMinimumCropOutputMicro=1_000_000UL}};
        // v3 changes only fixed AI planning requests. Accepted close laws
        // remain identical; v1/v2 continuation restores historical requests.
        if(recipeVersion==2U) return config;
        config=config with {
            Ai=Array.AsReadOnly(config.Ai.Select(r=>r with {LocalSurplusGrowth=true}).ToArray())};
        if(recipeVersion==3U) return config;
        // Explicit v4 candidate only. Do not compare the old gross-based
        // expansion/investment alternatives against the aligned estimate.
        return config with {
            Rules=config.Rules with {LocalNutritionAllocationBudget=100_000L},
            Ai=Array.AsReadOnly(config.Ai.Select(r=>r with {MaxMigrationChecks=0}).ToArray())};
    }

    // Opt-in playable laboratory, not a new candidate save recipe. Reuse
    // the existing territorial reference and bounded provincial controller.
    internal static SuefExperimentalStartConfiguration TerritorialCandidate(ulong seed,int physical,int civilizationCount,bool allocateNewborns=true,bool allocateArrivals=false,bool manualRoster=false)
    {
        var config=Candidate(seed,physical,civilizationCount,3U,manualRoster);
        return config with {Rules=config.Rules with {TerritorialProduction=new(
            FoundationTerritorialProductionPolicy.SurfaceCandidate(),6_000_000UL,config.World.Physical){AllocateNewborns=allocateNewborns,AutomaticArrivalOwner=allocateArrivals?config.Human:null}},
            Ai=Array.AsReadOnly(config.Ai.Select(r=>r with {EnableTerritorialBootstrap=true,EnableTerritorialStrategic=true}).ToArray())};
    }

    // Explicit opt-in playable energy profile. The technical values are
    // QA sizing references, not differentiated generator balance.
    internal static SuefExperimentalStartConfiguration ElectricalCandidate(ulong seed,int physical,int civilizationCount,bool volcanicGeography=false,bool naturalGeneration=false,bool manualRoster=false)
    {
        var config=TerritorialCandidate(seed,physical,civilizationCount,allocateArrivals:true,manualRoster:manualRoster);
        var electrical=new SuefElectricalPolicy(config.World.Physical,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,100_000UL,1_000_000UL,1_000_000UL)),
            new FoundationElectricalLineReference(100_000UL,1_000_000UL,1_000_000UL,950_000U),
            100_000UL,4,1_000_000L,naturalGeneration);
        return config with {World=config.World with {VolcanicGeography=volcanicGeography},Rules=config.Rules with {Electrical=electrical}};
    }

    // Explicit military laboratory only. Historical save recipes and the
    // existing electrical/territorial startup are left unchanged.
    internal static SuefExperimentalStartConfiguration MilitaryCandidate(ulong seed,int physical,int civilizationCount,bool continuousGeography=false,SuefHistoricalTerrainAudit.Mode? geographyComparison=null,bool differentiatedCargo=false,bool manualRoster=false)
    {
        var config=ElectricalCandidate(seed,physical,civilizationCount,manualRoster:manualRoster);
        if(geographyComparison.HasValue&&!continuousGeography)throw new ArgumentException("Geography comparison requires continuous preview.");
        if(continuousGeography)config=config with
        {
            World=config.World with {ContinuousGeography=true,GeographyComparison=geographyComparison},
            Rules=config.Rules with {Time=config.Rules.Time with {PhysicalGroundEffort=true},
                Logistics=config.Rules.Logistics with
                {FlowDependentCrossingEffort=differentiatedCargo,RiverLoadCongestion=differentiatedCargo,
                    Operating=config.Rules.Logistics.Operating with {WetSoilMicro=125_000UL,ReliefMicro=250_000UL,SampledCrossingRelief=true},
                    Construction=new FoundationMonetaryConstructionPolicy(
                        config.Rules.Logistics.Construction.LandBaseCostMoneyMicro,
                        config.Rules.Logistics.Construction.CoastBaseCostMoneyMicro,
                        config.Rules.Logistics.Construction.SeaBaseCostMoneyMicro,1_000UL,
                        config.Rules.Logistics.Construction.IncludeRiverConstructionWidth) {SampledLandRelief=true}},
                Production=config.Rules.Production with {SampledLocalRelief=true}}
        };
        if(differentiatedCargo)
        {
            var cargo=SuefPhysicalCargoCandidate.Create(config.Rules.Settlement.Demand.Commodities);
            // Same explicit startup tax schedule, demand catalogue and
            // cycle law; both settlement and logistics share this instance.
            var settlement=new FoundationAuthoritativeEconomicSettlementPolicy(
                config.Rules.Settlement.Demand,cargo,
                config.Rules.Settlement.TaxRates);
            config=config with {Rules=config.Rules with {
                Settlement=settlement,Cycle=config.Rules.Cycle with {Cargo=cargo}}};
        }
        var iron=FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.Iron);
        var copper=FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.Copper);
        var maintenance=new SuefIndustrialMaintenancePolicy(SuefIndustrialFamilies.Military.SelectMany(f=>
            new[]{new SuefIndustrialMaintenanceCoefficient(f,new CommodityId(1U),50_000UL),
                new SuefIndustrialMaintenanceCoefficient(f,f==SuefIndustrialFamily.Aeronautics?copper:iron,50_000UL)}));
        return config with {Rules=config.Rules with {
            IndustrialWorkMoneyMicro=1_000_000UL,IndustrialMaintenance=maintenance,
            IndustrialEffects=new SuefIndustrialEffectsPolicy(Array.Empty<SuefIndustrialBenefit>(),
                new SuefCapitalDegradationResponse.Inertia(1UL,10UL),maintenanceOnly:true),
            MilitaryUnits=SuefMilitaryCandidateCatalogue.Create(physicalGroundEffort:continuousGeography,differentiatedTransportLoad:differentiatedCargo)}};
    }

    // Composition alone creates no geography, session or accepted turn.
    // World options and roster size are explicit; no environment is read here.
    internal static SuefExperimentalStartConfiguration Compose(SuefExperimentalStartProfile profile,
        SuefNewWorldOptions options,int civilizationCount)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(options);
        if(civilizationCount<1 || (profile.Sustainability && !profile.Minerals) ||
            (profile.IncreasedCropReference && !profile.Sustainability) ||
            (profile.TinyPriceFixture && (profile.Minerals || profile.Sustainability || profile.IncreasedCropReference)))
            throw new ArgumentException("Incompatible experimental profile or empty roster.");
        var owners=Enumerable.Range(1,civilizationCount).Select(i=>new CivilizationId((ulong)i)).ToArray();
        bool minerals=profile.Minerals,sustainability=profile.Sustainability;
        ulong cropReference=profile.IncreasedCropReference?1_562_500UL:1_250_000UL;
        var inventory=sustainability?FoundationInventoryDemandPolicy.CreateMaturingCandidate():null;
        var loss=inventory is null?null:new SuefCapitalLossPreviewPolicy(
            inventory.Coefficients.Select(r=>(r.Source,r.Commodity))
                .Concat(inventory.Transitions.Select(r=>(r.Source,r.Commodity))).Distinct()
                .Select(r=>new SuefCapitalLossAudit.Weight(r.Source,r.Commodity,1UL)),
            new SuefCapitalDegradationResponse.Inertia(1UL,10UL),applyExperimentalLoss:true);
        var basicItems=Enumerable.Range(1,8).Select(i=>new CommodityId((uint)i));
        var items=(minerals?basicItems.Concat(FoundationMineralCommodityCatalog.Commodities):basicItems)
            .OrderBy(i=>i.Value).ToArray();
        // Explicit QA profile only; no production calibration. Smoke price
        // deliberately tiny to exercise the actual purchase callback.
        var demand=new FoundationActivityCommodityDemandPolicy(items,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(p=>items.Select(i=>
                new FoundationActivityCommodityDemandCoefficient(p,i,FoundationMineralCommodityCatalog.TryGetMineral(i,out _)?50_000UL:i.Value<=2?1_000_000UL:1_250_000UL))));
        var cargo=new FoundationCommodityCargoConversionPolicy("suef-lab12d-qa",
            items.Select(i=>new FoundationCommodityCargoConversion(i,1_000_000UL)));
        var logistics=new SuefNaturalOpeningPolicy(
            new FoundationNaturalLogisticsCostPreview(250_000UL,0UL,0UL,100_000UL,125_000UL),
            new FoundationMonetaryConstructionPolicy(100UL,200UL,100UL,0UL),
            1_000_000UL,1_000_000UL,25_000UL,
            new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
            1_000_000L,1_000_000UL,500_000UL) {ConstructionMoneyMicroPerWholeWork=1_000_000UL};
        var settlement=new FoundationAuthoritativeEconomicSettlementPolicy(demand,cargo,
            owners.Select(o=>new FoundationPhysicalEconomicTaxRate(o,100U)).ToArray());
        var cycle=new SuefEconomicCyclePolicy(cargo,logistics.Sensitivity,logistics.RiverReferenceFlow,
            logistics.RiverReferenceCargo,logistics.SeaLearningCargo,1UL,
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,250_000U,4U,2U);
        var rules=new SuefNewGameRules(new SuefPhysicalCalendarPolicy(5U),logistics,
            new SuefPrimaryProductionReferences(cropReference,1_250_000UL,1_250_000UL),
            settlement,cycle,new SuefPurchasedGrowthPricePolicy(profile.TinyPriceFixture?1UL:1_000_000UL),500U)
            {
                MineralYieldMicro=minerals?1_250_000UL:null,
                // The normal QA session uses the already accepted REC-A2
                // coefficients for both ordinary playable catalogs.
                // Preserve the historical tiny-price UI smoke fixture.
                Nutrition=profile.TinyPriceFixture?null:new SuefNutritionPolicy(1_000_000UL,11UL,25UL),
                InventoryDemand=inventory,
                CapitalLossPolicy=loss,
                SettleExperimentalMaintenance=sustainability
            };
        var ai=owners.Skip(1).Select(o=>new SuefAiGrowthRequest(o,profile.TinyPriceFixture?1UL:8_000_000UL,
            0,16,MaxMigrationChecks:profile.TinyPriceFixture?0:32)).ToArray();
        return new(options,rules,new CivilizationRuntimeState(owners),owners[0],Array.AsReadOnly(ai));
    }
}
