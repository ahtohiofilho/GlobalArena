using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Temporary integration bridge for the existing providers. The physical
// shoreline already defines the exposed interval; no second regime graph.
internal sealed class SuefConservedLakeConsumers
{
    internal SuefPreparedFaultWorld World {get;}
    internal SuefRecomposedGeographyBinding Binding {get;}
    internal IReadOnlyList<SuefTierPrimaryProductionLab.Tile> Production {get;}
    internal SuefRecomposedLogisticsLab.Result Ground {get;}
    internal SuefTierAquaticQuoteLab Aquatic {get;}
    internal IReadOnlySet<int> EligibleRiverLinks {get;}

    internal SuefConservedLakeConsumers(SuefPreparedFaultWorld world,SuefNewGameRules rules,long reference)
    {
        var lakes=world.ConservedLakes??throw new ArgumentException("Require conserved lake preparation.");
        if(world.CalibratedAquatic is null)throw new ArgumentException("Require existing aquatic calibration.");
        World=world;Binding=SuefRecomposedGeographyBinding.FromPrepared(world);
        Production=SuefTierPrimaryProductionLab.Read(world,rules.Production);
        Ground=SuefRecomposedLogisticsLab.Read(world.Topology,world.Relief,world.Geography,
            world.Retention,world.Rivers,world.Soil,rules.Logistics,reference,world.Geometry);
        // A native whole-edge river resource may represent only a
        // completely exposed, calibrated, liquid longitudinal reach.
        // Leave every routed flow in hydrology, even when it cannot
        // be represented by this transport abstraction.
        EligibleRiverLinks=lakes.RiverReview.Reaches.Where(r=>
            r.Exposed.Count==1&&r.Exposed[0].Start==0m&&r.Exposed[0].End==1m&&
            world.RiverSections!.Reaches.TryGetValue(r.Link,out var section)&&
            section.WithinApproachSpan&&section.Limiting.Section.EffectiveWidthPico is >0L&&
            world.Topology.Edges[checked((int)r.Edge.Value-1)].IncidentCellIds.All(c=>
                world.SurfaceAt(c)==FoundationFineSurfaceKind.Land))
            .Select(r=>r.Link).ToHashSet();
        var inventory=world.Rivers with {Rivers=Array.AsReadOnly(world.Rivers.Rivers
            .Where(r=>EligibleRiverLinks.Contains(r.Flow.Link)).ToArray())};
        // Existing quote lab applies the existing thermal availability,
        // directional work, own-bank and junction rules.
        Aquatic=new(world.Topology,world.Relief,world.Geography,world.Retention,inventory,
            world.Soil,rules.Logistics,world.WaterGeometry,world.RiverGeometry,allowVerifiedTierHydrology:true);
    }
}
