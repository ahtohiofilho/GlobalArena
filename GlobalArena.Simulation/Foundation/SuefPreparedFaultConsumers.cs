using GlobalArena.World;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Single composition of the tested natural consumer projections
/// from one physical candidate and its versioned session geography.
/// No settlement, save, mineral/energy provider or runtime authority is implied.</summary>
internal sealed class SuefPreparedFaultConsumers
{
    internal SuefPreparedFaultWorld World {get;}
    internal SuefRecomposedGeographyBinding Binding {get;}
    internal IReadOnlyList<SuefTierPrimaryProductionLab.Tile> Production {get;}
    internal SuefRecomposedLogisticsLab.Result Logistics {get;}
    internal SuefTierAquaticQuoteLab Aquatic {get;}
    internal long ResistanceReferenceRaw {get;}
    internal SuefPrimaryProductionReferences ProductionReferences {get;}
    private readonly ulong? _mineralYield;

    // Explicit preparation once; not part of the detached visual/lab
    // constructor, so existing geography audits need not project minerals.
    internal SuefRecomposedGroundCoastProvider CreateGroundCoast()=>new(this);
    internal SuefRecomposedCalendarProvider CreateCalendarProvider(bool enableMaintenance=false,bool enableGrowth=false)=>new(this,enableMaintenance,enableGrowth);
    internal SuefPurchasedGrowthPricePolicy Growth {get;}
    internal uint MarketEventThresholdBasisPoints {get;}
    internal FoundationInventoryDemandPolicy? InventoryDemand {get;}
    internal SuefCapitalLossPreviewPolicy? LossPolicy {get;}
    internal bool SettleMaintenance {get;}
    internal SuefKnownAquaticAdmission CreateAquaticAdmission()=>SuefKnownAquaticAdmission.FromPreparedFault(this);
    internal SuefRecomposedLogisticsOpeningProvider CreateLogisticsOpening(SuefRecomposedGroundCoastProvider? ground=null)
        =>new(this,LogisticsPolicy,ground);
    internal SuefNaturalOpeningPolicy LogisticsPolicy {get;}

    internal SuefPrimaryProduction CreatePrimaryProduction()
        =>SuefPrimaryProduction.FromPreparedFault(this,_mineralYield is { } yield?
            SuefMineralProduction.FromPreparedFault(World,yield):null);

    internal SuefPreparedFaultConsumers(SuefPreparedFaultWorld world,SuefNewGameRules rules,long reference)
    {
        ArgumentNullException.ThrowIfNull(world);
        World=world;Binding=SuefRecomposedGeographyBinding.FromPrepared(world);
        ResistanceReferenceRaw=reference;LogisticsPolicy=rules.Logistics;
        Growth=rules.Growth;MarketEventThresholdBasisPoints=rules.MarketEventThresholdBasisPoints;
        InventoryDemand=rules.InventoryDemand;LossPolicy=rules.CapitalLossPolicy;
        SettleMaintenance=rules.SettleExperimentalMaintenance;
        ProductionReferences=rules.Production;_mineralYield=rules.MineralYieldMicro;
        using(SuefPreparationProfiler.Measure("consumer.production"))
        Production=SuefTierPrimaryProductionLab.Read(world,ProductionReferences);
        using(SuefPreparationProfiler.Measure("consumer.logistics"))
        Logistics=SuefRecomposedLogisticsLab.Read(world.Topology,world.Relief,world.Geography,
            world.Retention,world.Rivers,world.Soil,rules.Logistics,reference,world.Geometry);
        using(SuefPreparationProfiler.Measure("consumer.aquatic"))
        Aquatic=new(world.Topology,world.Relief,world.Geography,world.Retention,world.Rivers,world.Soil,rules.Logistics,world.WaterGeometry,world.RiverGeometry);
        // Reject an unresolvable pilot before publishing any consumer.
        // Zero effective width here is a fixed-point resolution issue,
        // not a calibrated navigability cutoff.
        if(world.CalibratedAquatic is { } calibration)
        {
            if(world.WaterGeometry.Borders.Values.Any(b=>b.DirectPassage&&b.Wet.EffectiveWidthPico is not >0L)||
                Aquatic.Reaches.Values.Any(r=>r.Geometry is not { } geometry||
                    !world.RiverSections!.Reaches.TryGetValue(geometry.Link,out var section)||
                    !section.WithinApproachSpan||section.Limiting.Section.EffectiveWidthPico is not >0L))
                throw new InvalidOperationException("Calibrated aquatic preparation has unresolved effective border or river sections.");
            _=SuefAquaticWidthCapacity.ForWidth(SuefGeometricCrossing.Scale,calibration.CargoPerGaWidth);
        }
        if(Logistics.UnresolvedCoasts.Count!=0||Logistics.ParallelRivers.Count!=0||Aquatic.Unsupported.Count!=0||
            world.Rivers.VerticalWitnesses.Count!=0)
            throw new InvalidOperationException("Experimental consumer composition has unresolved physical identities. "+
                $"unresolved_coasts={Logistics.UnresolvedCoasts.Count} parallel_rivers={Logistics.ParallelRivers.Count} "+
                $"unsupported_aquatic={Aquatic.Unsupported.Count} vertical_witnesses={world.Rivers.VerticalWitnesses.Count}; "+
                $"coast_edges={string.Join(",",Logistics.UnresolvedCoasts.Select(e=>e.Value))}; "+
                $"parallel_edges={string.Join(",",Logistics.ParallelRivers.Select(e=>e.Value))}; "+
                $"unsupported_edges={string.Join(",",Aquatic.Unsupported.Select(e=>e.Value))}; "+
                $"vertical_links={string.Join(",",world.Rivers.VerticalWitnesses.Select(r=>r.Flow.Link))}");
    }
}

// Keep candidate founders bound to their originating geography. Expose
// immutable records for inspection, not a census accepted by native genesis.
internal sealed class SuefRecomposedFounderPlacement
{
    internal SuefRecomposedGeographyBinding Binding {get;}
    internal IReadOnlyList<PhysicalWorkerRuntimeRecord> Workers {get;}

    internal SuefRecomposedFounderPlacement(SuefPreparedFaultConsumers consumers,PhysicalWorkerRuntimeState state)
    {
        Binding=consumers.Binding;
        Workers=state.Workers;
    }

    internal void Require(SuefPreparedFaultConsumers consumers)=>Binding.RequireExact(consumers.Binding);
}
