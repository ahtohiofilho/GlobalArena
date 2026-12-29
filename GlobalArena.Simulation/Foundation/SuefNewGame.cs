using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

// Explicit experimental configuration: no implicit production balance.
internal sealed record SuefNewWorldOptions(ulong Seed,GoldbergParameters Physical,
    GoldbergParameters Regional,int LandTargetPercent,SuefRetentionProjectionProfile Retention,
    long RetentionLossRaw)
{
    internal bool VolcanicGeography { get; init; }
    internal bool ContinuousGeography { get; init; }
    internal SuefHistoricalTerrainAudit.Mode? GeographyComparison { get; init; }
    // Explicit manual civilian calibration. Retain the 8/16/32 M
    // historical recipe for existing save/replay and comparison fixtures.
    internal bool ModerateRiverDensity {get;init;}
}
internal sealed record SuefNewGameRules(SuefPhysicalCalendarPolicy Time,
    SuefNaturalOpeningPolicy Logistics,SuefPrimaryProductionReferences Production,
    FoundationAuthoritativeEconomicSettlementPolicy Settlement,SuefEconomicCyclePolicy Cycle,
    SuefPurchasedGrowthPricePolicy Growth,uint MarketEventThresholdBasisPoints)
{
    // Explicit opt-in, no implied production calibration or discovery law.
    internal ulong? MineralYieldMicro { get; init; }
    // Experimental explicit opt-in only; no calibration inferred.
    internal SuefNutritionPolicy? Nutrition { get; init; }
    // Zero retains historical positive-output placement. Nonzero applies only to agricultural founders.
    internal ulong FounderMinimumCropOutputMicro { get; init; }
    internal FoundationInventoryDemandPolicy? InventoryDemand { get; init; }
    internal SuefCapitalLossPreviewPolicy? CapitalLossPolicy { get; init; }
    internal bool SettleExperimentalMaintenance { get; init; }
    // Laboratory opt-in only until the matching growth policy is ready.
    internal long? LocalNutritionAllocationBudget { get; init; }
    // Explicit laboratory composition; historical candidate recipes stay unchanged.
    internal FoundationTerritorialProjection? TerritorialProduction { get; init; }
    internal SuefElectricalPolicy? Electrical { get; init; }
    internal ulong? IndustrialWorkMoneyMicro { get; init; }
    internal SuefIndustrialMaintenancePolicy? IndustrialMaintenance { get; init; }
    internal SuefIndustrialEffectsPolicy? IndustrialEffects { get; init; }
    internal SuefMilitaryUnitPolicy? MilitaryUnits {get;init;}
    // Native military lab only. Null preserves historical recipe hashes.
    internal SuefFounderOpeningStyle? FounderStyle {get;init;}
}

// Trusted composition result only. A presentation consumer receives Player,
// not the full geography/session, until a scoped geometry projection exists.
internal sealed record SuefNewGameSession(SuefPreparedWorldGeography Geography,
    SuefConsecutiveEconomicSession Session,SuefPlayerSession Player);

// Accepted replay only: deliberately not a resumable player controller.
// Interaction continuation and pending intents are restored in a later gate.
internal sealed record SuefAcceptedGame(SuefPreparedWorldGeography Geography,
    SuefConsecutiveEconomicSession Session);

internal static class SuefNewGame
{
    internal static SuefPreparedWorldGeography Prepare(SuefNewWorldOptions options)
        =>PrepareCore(options,null);

    // Detached lab only: do not add an unversioned choice to a save recipe.
    internal static SuefPreparedWorldGeography PrepareMorphologyAudit(SuefNewWorldOptions options,SuefPlanetMorphologyLab.Model morphology,
        bool broadRegionalMaturity=false,bool regionalRoughness=false,bool compactMicroRelief=false)
    {
        ArgumentNullException.ThrowIfNull(options);
        if(!options.ContinuousGeography||options.GeographyComparison!=SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers)
            throw new ArgumentException("Morphology audit requires the full sparse-river geography.");
        return PrepareCore(options,morphology,broadRegionalMaturity,regionalRoughness,compactMicroRelief);
    }

    private static SuefPreparedWorldGeography PrepareCore(SuefNewWorldOptions options,SuefPlanetMorphologyLab.Model? morphology,
        bool broadRegionalMaturity=false,bool regionalRoughness=false,bool compactMicroRelief=false)
    {
        ArgumentNullException.ThrowIfNull(options);
        if(!options.Physical.IsValid || !options.Regional.IsValid ||
            options.Regional.StrategicCellCount>=options.Physical.StrategicCellCount ||
            options.LandTargetPercent is <=0 or >=100)
            throw new ArgumentException("Require valid independent physical and regional resolutions and land target.");
        if(options.ModerateRiverDensity&&(!options.ContinuousGeography||
            options.GeographyComparison!=SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers))
            throw new ArgumentException("Moderate river density requires the existing sparse-river physical pipeline.");
        StrategicTopology topology;
        using(SuefPreparationProfiler.Measure("donor.physical_topology"))
            topology=GoldbergStrategicTopologyGenerator.Generate(options.Physical);
        if((options.ContinuousGeography||options.GeographyComparison.HasValue)&&options.VolcanicGeography)
            throw new ArgumentException("Continuous preview does not yet support volcanic composition.");
        if(options.GeographyComparison is { } mode)
        {
            if(!options.ContinuousGeography)throw new ArgumentException("Geography comparison requires continuous preview.");
            bool sparse=mode==SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers;
            if(sparse)mode=SuefHistoricalTerrainAudit.Mode.DenseMicroReliefConnectedOcean;
            bool moderate=options.ModerateRiverDensity;
            var comparison=ReadComparison();
            SuefEdgeDrainageCandidate ReadComparison()
            {
                using var timing=SuefPreparationProfiler.Measure("donor.terrain_comparison");
                return SuefHistoricalTerrainAudit.Generate(topology,options.Seed,mode,options.LandTargetPercent,options.Retention,options.RetentionLossRaw,morphology:morphology,broadRegionalMaturity:broadRegionalMaturity,regionalRoughness:regionalRoughness,compactMicroRelief:compactMicroRelief);
            }
            bool high=mode is SuefHistoricalTerrainAudit.Mode.DenseMicroReliefHighMountains or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefMountainRidges or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefVolcanic or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefCalibrated or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEquilibrium or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefMatured or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEffectiveMoisture or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefConnectedOcean;
            bool tighter=mode is SuefHistoricalTerrainAudit.Mode.DenseMicroReliefTighterRivers or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefMountains;
            SuefRetentionIntegratedCandidate retained;
            using(SuefPreparationProfiler.Measure("donor.retention_integrated"))
            retained=SuefRetentionIntegratedCandidate.Generate(comparison,
                options.Retention,options.RetentionLossRaw,overflowAtSpill:true,
                gameplayRiverCutoffRaw:SuefRetentionIntegratedCandidate.ScaleCutoff(moderate?6_000_000:sparse?8_000_000:high?4_000_000:tighter?3_000_000:2_000_000,23_042,topology.Cells.Count),
                gameplayMouthCutoffRaw:SuefRetentionIntegratedCandidate.ScaleCutoff(moderate?24_000_000:sparse?32_000_000:high?16_000_000:tighter?12_000_000:8_000_000,23_042,topology.Cells.Count),
                gameplayTributaryCutoffRaw:SuefRetentionIntegratedCandidate.ScaleCutoff(moderate?12_000_000:sparse?16_000_000:high?8_000_000:tighter?6_000_000:2_000_000,23_042,topology.Cells.Count),
                lakeReceivingMouths:mode is SuefHistoricalTerrainAudit.Mode.DenseMicroReliefCalibrated or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEquilibrium or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefMatured or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEffectiveMoisture or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefConnectedOcean,
                lakeOceanConnectedCutoff:mode is SuefHistoricalTerrainAudit.Mode.DenseMicroReliefCalibrated or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEquilibrium or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefMatured or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEffectiveMoisture or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefConnectedOcean,
                lakeEquilibrium:mode is SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEquilibrium or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefMatured or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEffectiveMoisture or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefConnectedOcean,
                effectiveSoilMoisture:mode is SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEffectiveMoisture or SuefHistoricalTerrainAudit.Mode.DenseMicroReliefConnectedOcean);
            return SuefPreparedWorldGeography.Prepare(retained,options.Regional);
        }
        var terrain=options.ContinuousGeography?
            SuefFineTerrainCandidate.GenerateForAudit(topology,options.Seed,1.5,2,3,options.LandTargetPercent,smoothRange:true,broadMacro:true):
            SuefFineTerrainCandidate.Generate(topology,options.Seed,options.LandTargetPercent,options.VolcanicGeography);
        var drainage=options.ContinuousGeography?
            SuefEdgeDrainageCandidate.GenerateFromSharedFieldForAudit(terrain,FoundationThermalRunoffProfile.SnowTransitionAudit):
            SuefEdgeDrainageCandidate.Generate(terrain);
        var surface=SuefRetentionIntegratedCandidate.Generate(drainage,options.Retention,options.RetentionLossRaw,overflowAtSpill:options.ContinuousGeography,
            gameplayRiverCutoffRaw:options.ContinuousGeography?SuefRetentionIntegratedCandidate.ScaleCutoff(2_000_000,23_042,topology.Cells.Count):null,
            gameplayMouthCutoffRaw:options.ContinuousGeography?SuefRetentionIntegratedCandidate.ScaleCutoff(8_000_000,23_042,topology.Cells.Count):null,
            gameplayTributaryCutoffRaw:options.ContinuousGeography?SuefRetentionIntegratedCandidate.ScaleCutoff(2_000_000,23_042,topology.Cells.Count):null);
        return SuefPreparedWorldGeography.Prepare(surface,options.Regional);
    }

    internal static SuefNewGameSession Create(SuefNewWorldOptions options,SuefNewGameRules rules,
        CivilizationRuntimeState roster,CivilizationId human,IEnumerable<SuefAiGrowthRequest> ai)
        => StartPrepared(Prepare(options),rules,roster,human,ai);

    internal static SuefNewGameSession StartPrepared(SuefPreparedWorldGeography geography,
        SuefNewGameRules rules,CivilizationRuntimeState roster,CivilizationId human,
        IEnumerable<SuefAiGrowthRequest> ai)
    {
        ArgumentNullException.ThrowIfNull(ai);
        var (genesis,provider)=ComposeOpening(geography,rules,roster,human);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var player=new SuefPlayerSession(session,human,ai);
        return new(geography,session,player);
    }

    internal static SuefAcceptedGame RestoreAccepted(Stream source,SuefNewWorldOptions options,
        SuefNewGameRules rules,CivilizationRuntimeState roster,CivilizationId human)
        =>RestoreAcceptedPrepared(source,Prepare(options),rules,roster,human);

    internal static SuefAcceptedGame RestoreAcceptedPrepared(Stream source,SuefPreparedWorldGeography geography,
        SuefNewGameRules rules,CivilizationRuntimeState roster,CivilizationId human)
    {
        ArgumentNullException.ThrowIfNull(source);
        var (genesis,provider)=ComposeOpening(geography,rules,roster,human);
        var expectedOpening=new CanonicalWorldStateHasher().Compute(genesis.Current);
        var session=SuefEconomicReplayArchive.Read(source,geography,rules.Time,provider,
            rules.Settlement,rules.Cycle,expectedOpening);
        return new(geography,session);
    }

    private static (Session Genesis,SuefBoundNaturalLogistics Provider) ComposeOpening(
        SuefPreparedWorldGeography geography,SuefNewGameRules rules,
        CivilizationRuntimeState roster,CivilizationId human)
    {
        ArgumentNullException.ThrowIfNull(geography);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(roster);
        IEnumerable<CommodityId> catalog=Enumerable.Range(1,8).Select(i=>new CommodityId((uint)i));
        if(rules.MineralYieldMicro.HasValue) catalog=catalog.Concat(FoundationMineralCommodityCatalog.Commodities);
        if(!roster.Civilizations.Contains(human) || rules.MineralYieldMicro==0UL ||
            !rules.Settlement.Demand.Commodities.SequenceEqual(catalog.OrderBy(i=>i.Value)) ||
            !rules.Settlement.Demand.Commodities.SequenceEqual(rules.Cycle.Cargo.Commodities) ||
            !ReferenceEquals(rules.Settlement.Cargo,rules.Cycle.Cargo) ||
            rules.MarketEventThresholdBasisPoints==0U)
            throw new ArgumentException("New session requires human, exact configured primary/mineral catalog and explicit event threshold.");
        if(rules.LocalNutritionAllocationBudget.HasValue && rules.Nutrition is null)
            throw new ArgumentException("Local nutrition allocation requires the prior-close nutrition law.");
        rules.Cycle.RequireValid();
        var primary=new SuefPrimaryProduction(geography,rules.Production,
            CropCatalog.All.ToDictionary(c=>c.Id,c=>new CommodityId((uint)c.Id+2U)),
            new CommodityId(1U),new CommodityId(2U),
            rules.MineralYieldMicro is { } yield?new SuefMineralProduction(geography,yield):null);
        if(rules.FounderStyle.HasValue&&rules.MilitaryUnits?.Combat?.UseRuntimeDiplomacy!=true)
            throw new ArgumentException("Native founder ring requires runtime military diplomacy.");
        var profile=rules.FounderStyle is { } style?SuefFounderOpeningCatalogue.Profile(style,geography.Surface.Source.World.Seed):null;
        var founders=PlaceFounders(geography,primary,roster,requireAgriculturalStart:rules.Nutrition is not null||profile is not null,
            minimumCropOutputMicro:rules.FounderMinimumCropOutputMicro,distribution:profile);
        var diplomacy=profile is null?null:SuefFounderRing.OpeningDiplomacy(geography.PhysicalGeometry,founders,roster);
        var genesis=Session.Create(geography,roster,founders,rules.Nutrition,diplomacy);
        primary.Require(genesis.Current,rules.Settlement.Demand);
        bool territorial=rules.TerritorialProduction is not null;
        if(territorial && (!rules.SettleExperimentalMaintenance || primary.Minerals is null ||
            rules.LocalNutritionAllocationBudget.HasValue))
            throw new ArgumentException("Territorial startup requires native finance, minerals and no legacy local planner.");
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,
            primaryProduction:primary,automaticIdleAllocation:!territorial,automaticLocalEvents:!territorial,
            marketEventThresholdBasisPoints:territorial?null:rules.MarketEventThresholdBasisPoints,purchasedGrowth:rules.Growth,
            inventoryDemand:rules.InventoryDemand,
            capitalTrackingInertiaDenominator:rules.CapitalLossPolicy?.Inertia.Denominator,
            capitalLossPreviewPolicy:rules.CapitalLossPolicy,
            settleExperimentalMaintenance:rules.SettleExperimentalMaintenance,
            localNutritionAllocationBudget:rules.LocalNutritionAllocationBudget,
            territorialProduction:rules.TerritorialProduction,electrical:rules.Electrical,
            industrialWorkMoneyMicro:rules.IndustrialWorkMoneyMicro,industrialMaintenance:rules.IndustrialMaintenance,
            industrialEffects:rules.IndustrialEffects,militaryUnits:rules.MilitaryUnits);
        return (genesis,provider);
    }

    // Provisional placement policy, not a new terrain or travel cost law.
    // A supplied distribution profile opts into the agricultural weighted lab;
    // the default remains exactly the historical opening until calibration.
    // Historical placement:
    // choose seed-indexed viable land, then maximize minimum graph distance
    // across the physical globe (water included as geographic separation).
    // Regions only supply the canonical presentation incidence.
    // With nutrition explicitly enabled, choose only real positive crop
    // sites and the strongest local crop. No food is granted or imported
    // artificially; the ordinary market still determines actual intake.
    internal static PhysicalWorkerRuntimeState PlaceFounders(SuefPreparedWorldGeography geography,
        SuefPrimaryProduction primary,CivilizationRuntimeState roster,bool requireAgriculturalStart=false,
        ulong minimumCropOutputMicro=0UL,SuefFounderDistributionProfile? distribution=null)
    {
        if(primary.Binding!=RuntimeWorldBinding.FromSuef(geography) ||
            roster.Civilizations.Count==0 || (minimumCropOutputMicro>0UL && !requireAgriculturalStart))
            throw new ArgumentException("Founder placement requires bound primary geography, a nonempty roster and an agricultural minimum only for agricultural starts.");
        var surface=geography.Surface;
        return PlaceFoundersCore(surface.Source.World.PhysicalTopology,surface.Source.World.Seed,geography.Boards,
            surface.SurfaceAt,primary.Crops.Values,primary.Wood,primary.Stone,
            (node,role,item)=>primary.Quote(node,role,item).WholeTurnOutput,
            roster,requireAgriculturalStart,minimumCropOutputMicro,distribution);
    }

    // Explicit opt-in opening placement using the final candidate surface
    // and its natural yields. This creates worker records, not a bound
    // session. Do not call native Genesis with this candidate's workers.
    internal static SuefRecomposedFounderPlacement PlaceFaultFounders(SuefPreparedFaultConsumers consumers,
        CivilizationRuntimeState roster,bool requireAgriculturalStart=false,ulong minimumCropOutputMicro=0UL,SuefFounderDistributionProfile? distribution=null)
    {
        ArgumentNullException.ThrowIfNull(consumers);
        var world=consumers.World;
        if(roster.Civilizations.Count==0||(minimumCropOutputMicro>0UL&&!requireAgriculturalStart))
            throw new ArgumentException("Require roster and agricultural minimum only for agricultural starts.");
        // Same bound quote path as the economic provider. Founder
        // placement does not need to generate the optional mineral field.
        var primary=SuefPrimaryProduction.FromPreparedFault(consumers);
        var records=PlaceFoundersCore(world.Topology,world.Donor.Surface.Source.World.Seed,world.Donor.Boards,
            world.SurfaceAt,primary.Crops.Values,primary.Wood,primary.Stone,
            (node,role,item)=>primary.Quote(node,role,item).WholeTurnOutput,
            roster,requireAgriculturalStart,minimumCropOutputMicro,distribution);
        return new SuefRecomposedFounderPlacement(consumers,records);
    }

    // Trusted opening-only composition. Require the exact recomposed
    // identity before turning the previously reviewed records into a
    // canonical census. No native provider or session is attached here.
    internal static WorldState ComposeFaultGenesis(SuefPreparedFaultConsumers consumers,
        SuefRecomposedFounderPlacement placement,CivilizationRuntimeState roster,SuefNutritionPolicy? nutrition=null,
        bool mandatoryWarRing=false)
    {
        ArgumentNullException.ThrowIfNull(consumers);
        ArgumentNullException.ThrowIfNull(placement);
        placement.Require(consumers);
        var workers=new PhysicalWorkerRuntimeState(placement.Workers,true,true);
        var diplomacy=mandatoryWarRing?SuefFounderRing.OpeningDiplomacy(consumers.World.Geometry,workers,roster):null;
        return WorldState.CreateRecomposedSuefGenesis(consumers.World,roster,workers,nutrition,diplomacy);
    }

    internal static WorldState.SuefGenesisExploration ComposeFaultExploration(SuefPreparedFaultConsumers consumers,
        SuefRecomposedFounderPlacement placement,CivilizationRuntimeState roster,SuefNutritionPolicy? nutrition=null,
        bool mandatoryWarRing=false,bool unassignedFounders=false)
    {
        ArgumentNullException.ThrowIfNull(consumers);
        ArgumentNullException.ThrowIfNull(placement);
        placement.Require(consumers);
        // Placement ranks natural productive opportunities, not actual
        // orders. Keep positions and valid legacy commodity/output fields;
        // explicit genesis starts with no ordinary productive occupation.
        var records=unassignedFounders?placement.Workers.Select(w=>
            w.WithTacticalAssignment(w.TacticalTileId!.Value,w.CellId,
                PhysicalWorkerActivity.Other,PhysicalWorkerOccupation.Unassigned)):placement.Workers;
        var workers=new PhysicalWorkerRuntimeState(records,true,true);
        var diplomacy=mandatoryWarRing?SuefFounderRing.OpeningDiplomacy(consumers.World.Geometry,workers,roster):null;
        return WorldState.SuefGenesisExploration.CreateRecomposed(consumers.World,roster,workers,nutrition,diplomacy);
    }

    private static PhysicalWorkerRuntimeState PlaceFoundersCore(StrategicTopology topology,ulong seed,
        IReadOnlyDictionary<StrategicCellId,IReadOnlyList<StrategicCellId>> boards,
        Func<StrategicCellId,FoundationFineSurfaceKind> surfaceAt,IEnumerable<CommodityId> crops,
        CommodityId wood,CommodityId stone,Func<PhysicalTacticalTileId,PhysicalWorkerOccupation,CommodityId,ulong> quote,
        CivilizationRuntimeState roster,bool requireAgriculturalStart,ulong minimumCropOutputMicro,
        SuefFounderDistributionProfile? distribution)
    {
        distribution?.RequireValid();
        requireAgriculturalStart|=distribution is not null;
        var roles=crops.Select(i=>(Role:PhysicalWorkerOccupation.Agriculture,Item:i))
            .Append((Role:PhysicalWorkerOccupation.Forestry,Item:wood))
            .Append((Role:PhysicalWorkerOccupation.Mining,Item:stone))
            .Where(p=>!requireAgriculturalStart || p.Role==PhysicalWorkerOccupation.Agriculture)
            .OrderBy(p=>p.Item.Value).ToArray();
        var candidates=new List<(StrategicCellId Node,PhysicalWorkerOccupation Role,CommodityId Item,ulong Output)>();
        bool[]? land=distribution is null?null:new bool[topology.Cells.Count];
        ulong[]? crop=distribution is null?null:new ulong[topology.Cells.Count];
        int Index(StrategicCellId id)=>checked((int)id.Value-1);
        foreach(var cell in topology.Cells)
        {
            if(surfaceAt(cell.Id)!=FoundationFineSurfaceKind.Land)continue;
            if(land is not null)land[Index(cell.Id)]=true;
            bool eligible=cell.AdjacentCellIds.Any(n=>surfaceAt(n)==FoundationFineSurfaceKind.Land);
            if(!eligible && distribution is null)continue;
            var node=new PhysicalTacticalTileId(topology.Parameters,cell.Id);
            var best=roles.Select(p=>(p.Role,p.Item,Output:quote(node,p.Role,p.Item)))
                .OrderByDescending(p=>p.Output).ThenBy(p=>p.Item.Value).First();
            if(crop is not null)crop[Index(cell.Id)]=best.Output;
            if(eligible && best.Output>0UL && best.Output>=minimumCropOutputMicro) candidates.Add((cell.Id,best.Role,best.Item,best.Output));
        }
        if(candidates.Count<roster.Civilizations.Count)
            throw new InvalidOperationException(requireAgriculturalStart?
                $"Insufficient distinct agricultural founder tiles for the nutrition profile (minimum output {minimumCropOutputMicro} micro).":
                "Insufficient distinct viable founder tiles.");
        var regions=new Dictionary<StrategicCellId,StrategicCellId>();
        foreach(var board in boards.OrderBy(p=>p.Key.Value))
            foreach(var node in board.Value) regions.TryAdd(node,board.Key);
        (StrategicCellId Node,PhysicalWorkerOccupation Role,CommodityId Item,ulong Output)[]? weighted=null;
        if(distribution is not null)
        {
            var adjacency=new int[topology.Cells.Count][];
            foreach(var cell in topology.Cells)adjacency[Index(cell.Id)]=cell.AdjacentCellIds.Select(Index).ToArray();
            var output=new ulong[topology.Cells.Count];
            var byIndex=candidates.ToDictionary(p=>Index(p.Node));
            foreach(var p in candidates)output[Index(p.Node)]=p.Output;
            var order=SuefWeightedFounderPlacement.Select(adjacency,land!,crop!,output,roster.Civilizations.Count,
                SuefWeightedFounderPlacement.Reference(land!,seed),distribution);
            weighted=order.Select(i=>byIndex[i]).ToArray();
        }
        var distance=Enumerable.Repeat(int.MaxValue,topology.Cells.Count).ToArray();
        void Include(StrategicCellId start)
        {
            var queue=new Queue<StrategicCellId>();
            distance[Index(start)]=0; queue.Enqueue(start);
            while(queue.TryDequeue(out var node))
            {
                int next=checked(distance[Index(node)]+1);
                foreach(var neighbor in topology.Cells[Index(node)].AdjacentCellIds)
                {
                    int at=Index(neighbor);
                    if(distance[at]<=next) continue;
                    distance[at]=next; queue.Enqueue(neighbor);
                }
            }
        }
        var founders=new List<PhysicalWorkerRuntimeRecord>();
        foreach(var owner in roster.Civilizations.OrderBy(c=>c.Value))
        {
            var chosen=weighted is not null?weighted[founders.Count]:
                founders.Count==0?candidates[checked((int)(seed%(ulong)candidates.Count))]:
                candidates.Where(p=>distance[Index(p.Node)]>0)
                    .OrderByDescending(p=>distance[Index(p.Node)])
                    .ThenByDescending(p=>p.Output).ThenBy(p=>p.Node.Value).First();
            var tile=new PhysicalTacticalTileId(topology.Parameters,chosen.Node);
            founders.Add(new(new PhysicalWorkerId((ulong)founders.Count+1UL),owner,regions[chosen.Node],
                chosen.Item,chosen.Output,PhysicalWorkerActivity.Producing,1_000_000U,tile,chosen.Role));
            if(weighted is null)Include(chosen.Node);
        }
        return new PhysicalWorkerRuntimeState(founders,true,true);
    }
}
