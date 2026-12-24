using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Single detached consumer composition from the versioned physical
// preparation. This is not a session provider and cannot publish state.
internal sealed class SuefConservedLakeConsumers
{
    internal SuefPreparedFaultWorld World {get;}
    internal SuefRecomposedGeographyBinding Binding {get;}
    internal IReadOnlyList<SuefTierPrimaryProductionLab.Tile> Production {get;}
    internal SuefRecomposedLogisticsLab.Result Ground {get;}
    internal SuefTierAquaticQuoteLab Aquatic {get;}
    internal SuefLakeNavigationDomain.Reading Navigation {get;}

    internal SuefConservedLakeConsumers(SuefPreparedFaultWorld world,SuefNewGameRules rules,long reference)
    {
        var lakes=world.ConservedLakes??throw new ArgumentException("Require conserved lake preparation.");
        if(world.CalibratedAquatic is null)throw new ArgumentException("Require existing aquatic calibration.");
        World=world;Binding=SuefRecomposedGeographyBinding.FromPrepared(world);
        Production=SuefTierPrimaryProductionLab.Read(world,rules.Production);
        // Preserve nominal terrestrial crossing policy, including the
        // existing flow-dependent crossing effort. No new land route.
        Ground=SuefRecomposedLogisticsLab.Read(world.Topology,world.Relief,world.Geography,
            world.Retention,world.Rivers,world.Soil,rules.Logistics,reference,world.Geometry);
        Navigation=SuefLakeNavigationDomain.Read(world,lakes.Balance,lakes.Regimes,lakes.WetGeometry);
        var eligible=Navigation.Reaches.Where(r=>r.WholeEdgeCompatible).Select(r=>r.Link).ToHashSet();
        // The legacy edge/half-reach resource can only represent a wholly
        // exposed calibrated reach. Keep all flows in the physical world;
        // the filtered inventory belongs only to this navigation consumer.
        var riverInventory=world.Rivers with {Rivers=Array.AsReadOnly(world.Rivers.Rivers
            .Where(r=>eligible.Contains(r.Flow.Link)).ToArray())};
        Aquatic=new(world.Topology,world.Relief,world.Geography,world.Retention,riverInventory,
            world.Soil,rules.Logistics,world.WaterGeometry,world.RiverGeometry,allowVerifiedTierHydrology:true);
        if(Aquatic.Reaches.Values.Any(r=>r.Geometry is not { } g||!eligible.Contains(g.Link)))
            throw new InvalidOperationException("Aquatic quote escaped its physical domain.");
    }
}
