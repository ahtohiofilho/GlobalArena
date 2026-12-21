using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Single composition of the tested natural consumer projections
/// from one physical candidate. No settlement, founder placement, save,
/// mineral/energy provider or canonical runtime authority is implied.</summary>
internal sealed class SuefPreparedFaultConsumers
{
    internal SuefPreparedFaultWorld World {get;}
    internal IReadOnlyList<SuefTierPrimaryProductionLab.Tile> Production {get;}
    internal SuefRecomposedLogisticsLab.Result Logistics {get;}
    internal SuefTierAquaticQuoteLab Aquatic {get;}
    internal long ResistanceReferenceRaw {get;}

    internal SuefPreparedFaultConsumers(SuefPreparedFaultWorld world,SuefNewGameRules rules,long reference)
    {
        World=world;ResistanceReferenceRaw=reference;
        Production=SuefTierPrimaryProductionLab.Read(world.Geography,world.Soil,rules.Production);
        Logistics=SuefRecomposedLogisticsLab.Read(world.Topology,world.Relief,world.Geography,
            world.Retention,world.Rivers,world.Soil,rules.Logistics,reference);
        Aquatic=new(world.Topology,world.Relief,world.Geography,world.Retention,world.Rivers,world.Soil,rules.Logistics);
        if(Logistics.UnresolvedCoasts.Count!=0||Logistics.ParallelRivers.Count!=0||Aquatic.Unsupported.Count!=0||
            world.Rivers.VerticalWitnesses.Count!=0)
            throw new InvalidOperationException("Experimental consumer composition has unresolved physical identities.");
    }
}
