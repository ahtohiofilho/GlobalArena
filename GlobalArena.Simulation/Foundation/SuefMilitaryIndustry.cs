using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

// No weapons commodity, stockpile, invented troop count or automatic spawn.
// Actual surviving installed capability. One physical site and family per reading.
internal sealed record SuefMilitaryIndustryCapacity(PhysicalTacticalTileId Node,SuefIndustrialFamily Family,
    BigInteger FundedMoneyMicro,BigInteger SurvivingMoneyMicro);

internal static class SuefMilitaryIndustry
{
    // Capacity is a renewable per-turn service, not a debit against capital.
    // Reuse the existing catalogue industrial requirement as the work
    // equivalent per completed unit. A family/site pool is shared by all
    // types; province labels never duplicate physical capacity.
    internal sealed record Throughput(CivilizationId Owner,PhysicalTacticalTileId Node,
        SuefIndustrialFamily Family,BigInteger Available,BigInteger Committed)
    {
        internal BigInteger Remaining=>Available-Committed;
    }

    // The accepted opening is the single source of available capacity.
    // This is a read-only planning operation, not a purchase or a debit.
    internal static IReadOnlyList<Throughput> PlanOpeningThroughput(WorldState opening,
        IReadOnlyDictionary<uint,SuefMilitaryUnitDefinition> definitions,
        IReadOnlyList<SuefMilitaryPurchaseOrder> orders)
    {
        if(opening.WorldBinding?.IsSuefWorld!=true||
            opening.Revision!=opening.Treasury.LastSettledEconomicCycleOrdinal||
            !opening.Treasury.HasClosedEconomicCycle||
            orders.Any(o=>o is null||!opening.Civilizations.Civilizations.Contains(o.Owner)))
            throw new InvalidOperationException("Require accepted opening industrial capital and authorized owner identities.");
        return PlanThroughput(orders.Select(o=>o.Owner).Distinct().ToDictionary(o=>o,o=>Read(opening.Treasury,o)),
            definitions,orders);
    }

    internal static IReadOnlyList<Throughput> PlanThroughput(
        IReadOnlyDictionary<CivilizationId,IReadOnlyList<SuefMilitaryIndustryCapacity>> capacities,
        IReadOnlyDictionary<uint,SuefMilitaryUnitDefinition> definitions,
        IReadOnlyList<SuefMilitaryPurchaseOrder> orders,
        IReadOnlyDictionary<(CivilizationId Owner,PhysicalTacticalTileId Node,SuefIndustrialFamily Family),BigInteger>? operating=null)
    {
        var available=capacities.SelectMany(p=>p.Value.Select(c=>
            (Key:(Owner:p.Key,c.Node,c.Family),c.SurvivingMoneyMicro)))
            .ToDictionary(p=>p.Key,p=>p.SurvivingMoneyMicro);
        if(operating is not null)
        {
            if(operating.Count!=available.Count||available.Any(p=>!operating.TryGetValue(p.Key,out var amount)||
                amount.Sign<0||amount>p.Value))
                throw new ArgumentException("Operating budget must cover actual installed pools without exceeding stock.");
            available=operating.ToDictionary(p=>p.Key,p=>p.Value);
        }
        var committed=new Dictionary<(CivilizationId Owner,PhysicalTacticalTileId Node,SuefIndustrialFamily Family),BigInteger>();
        foreach(var order in orders)
        {
            if(!definitions.TryGetValue(order.Type,out var type))
                throw new InvalidOperationException("Unknown military production type.");
            var key=(order.Owner,order.Node,type.Family);
            var requested=committed.GetValueOrDefault(key)+type.RequiredIndustryMoneyMicro;
            if(!available.TryGetValue(key,out var capacity) || requested>capacity)
                throw new InvalidOperationException("Military production batch exceeds surviving opening industrial throughput.");
            committed[key]=requested;
        }
        return Array.AsReadOnly(committed.OrderBy(p=>p.Key.Owner.Value)
            .ThenBy(p=>p.Key.Node.FineStrategicCellId.Value).ThenBy(p=>p.Key.Family)
            .Select(p=>new Throughput(p.Key.Owner,p.Key.Node,p.Key.Family,available[p.Key],p.Value)).ToArray());
    }

    internal static bool IsSite(Session fork,SuefPreparedWorldGeography geography,CivilizationId owner,
        PhysicalTacticalTileId node,SuefIndustrialFamily family)
    {
        if(!SuefIndustrialFamilies.IsMilitary(family) || !fork.KnownLand(owner).Land.Contains(node))return false;
        if(family!=SuefIndustrialFamily.Naval)return true;
        var surface=geography.Surface;
        var topology=surface.Source.World.PhysicalTopology;
        var cell=topology.Cells[checked((int)node.FineStrategicCellId.Value-1)];
        // Require a known, usable ocean-facing crossing, not an inland
        // lake or frozen water. The shipyard is anchored on the land tile.
        return cell.IncidentEdgeIds.Any(id=>
            topology.Edges[checked((int)id.Value-1)].IncidentCellIds.Any(n=>
                surface.SurfaceAt(n)==FoundationFineSurfaceKind.OpenWater && !surface.IsProposedLake(n)) &&
            fork.IsKnownConstructionSite(owner,new PhysicalTacticalEdgeId(topology.Parameters,id),node));
    }

    internal static bool IsRecomposedSite(Session fork,SuefRecomposedCalendarProvider provider,CivilizationId owner,
        PhysicalTacticalTileId node,SuefIndustrialFamily family)
    {
        var world=provider.World;
        if(fork.Current.WorldBinding!=provider.Binding||!SuefIndustrialFamilies.IsMilitary(family)||
            !node.IsValid||node.FineGoldbergParameters!=world.Topology.Parameters||
            node.FineStrategicCellId.Value>world.Topology.Parameters.StrategicCellCount||
            !fork.KnownLand(owner).Land.Contains(node))return false;
        if(family!=SuefIndustrialFamily.Naval)return true;
        var cell=world.Topology.Cells[checked((int)node.FineStrategicCellId.Value-1)];
        return cell.IncidentEdgeIds.Any(id=>
        {
            var edge=new PhysicalTacticalEdgeId(world.Topology.Parameters,id);
            return provider.Logistics.HasFinanceableEdge(edge)&&
                fork.IsKnownConstructionSite(owner,edge,node)&&
                world.Topology.Edges[checked((int)id.Value-1)].IncidentCellIds.Any(n=>
                    world.Geography.Ocean.Contains(n)&&world.SurfaceAt(n)==FoundationFineSurfaceKind.OpenWater);
        });
    }

    internal static IReadOnlyList<SuefMilitaryIndustryCapacity> Read(CivilizationTreasuryRuntimeState treasury,CivilizationId owner)
        =>Array.AsReadOnly(treasury.SuefIndustrialProjects.Where(p=>p.Owner==owner && p.Activated &&
            SuefIndustrialFamilies.IsMilitary(p.Family)).GroupBy(p=>(p.Node,p.Family))
            .OrderBy(g=>g.Key.Node.FineStrategicCellId.Value).ThenBy(g=>g.Key.Family)
            .Select(g=>new SuefMilitaryIndustryCapacity(g.Key.Node,g.Key.Family,
                g.Aggregate(BigInteger.Zero,(sum,p)=>sum+p.FundedMoneyMicro),
                g.Aggregate(BigInteger.Zero,(sum,p)=>sum+p.SurvivingMoneyMicro))).ToArray());
}
