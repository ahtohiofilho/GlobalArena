using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Runtime;

// Canonical sparse local clocks and owner geography. No title, sight,
// visited anchor, worker path or separate transport authorization.
internal sealed class SuefPassiveExplorationLedger
{
    internal const ulong WholeTurn=1_000_000UL;
    internal readonly record struct Site(CivilizationId Owner,PhysicalTacticalTileId Tile);
    internal sealed record Clock(Site Origin,ulong AgeMicro);
    internal sealed record Discovery(CivilizationId Owner,IReadOnlyList<PhysicalTacticalTileId> Tiles);
    internal sealed record Milestone(Site Origin,int Radius,IReadOnlyList<PhysicalTacticalTileId> Ring);
    internal static SuefPassiveExplorationLedger Empty {get;}=new(Array.Empty<Clock>(),Array.Empty<Discovery>());
    internal IReadOnlyList<Clock> Clocks {get;}
    internal IReadOnlyList<Discovery> Discoveries {get;}
    private SuefPassiveExplorationLedger(IEnumerable<Clock> clocks,IEnumerable<Discovery> discoveries)
    {
        Clocks=Array.AsReadOnly(clocks.OrderBy(c=>c.Origin.Owner.Value).ThenBy(c=>c.Origin.Tile.FineStrategicCellId.Value).ToArray());
        Discoveries=Array.AsReadOnly(discoveries.OrderBy(d=>d.Owner.Value).ToArray());
    }
    internal static int Radius(ulong age)
    {
        ulong turns=age/WholeTurn;
        return turns==0UL?1:Math.Max(1,BitOperations.Log2(turns));
    }
    internal (SuefPassiveExplorationLedger Ledger,IReadOnlyList<Milestone> Milestones) Advance(
        StrategicTopology topology,IReadOnlyDictionary<Site,ulong> occupied)
    {
        if(occupied.Count==0)return (this,Array.Empty<Milestone>());
        var ages=Clocks.ToDictionary(c=>c.Origin,c=>c.AgeMicro);
        var events=new List<Milestone>();
        foreach(var (site,duration) in occupied.OrderBy(p=>p.Key.Owner.Value).ThenBy(p=>p.Key.Tile.FineStrategicCellId.Value))
        {
            if(!site.Owner.IsValid||!site.Tile.IsValid||site.Tile.FineGoldbergParameters!=topology.Parameters||
                site.Tile.FineStrategicCellId.Value>(ulong)topology.Cells.Count||duration is 0UL or >WholeTurn)
                throw new ArgumentException("Invalid verified local presence.");
            ulong before=ages.GetValueOrDefault(site);
            ulong after=checked(before+duration);ages[site]=after;
            int oldRadius=Radius(before),newRadius=Radius(after);
            if(newRadius<=oldRadius)continue;
            var seen=new HashSet<StrategicCellId>{site.Tile.FineStrategicCellId};
            var frontier=new List<StrategicCellId>{site.Tile.FineStrategicCellId};
            for(int radius=1;radius<=newRadius&&frontier.Count!=0;radius++)
            {
                var next=new List<StrategicCellId>();
                foreach(var at in frontier)
                    foreach(var neighbor in topology.Cells[checked((int)at.Value-1)].AdjacentCellIds)
                        if(seen.Add(neighbor))next.Add(neighbor);
                frontier=next;
                if(radius>oldRadius&&frontier.Count!=0)
                    events.Add(new(site,radius,Array.AsReadOnly(frontier.OrderBy(t=>t.Value)
                        .Select(t=>new PhysicalTacticalTileId(topology.Parameters,t)).ToArray())));
            }
        }
        // Copy only owner discovery sets that actually receive new rings.
        var discovered=Discoveries.ToDictionary(d=>d.Owner);
        foreach(var group in events.GroupBy(m=>m.Origin.Owner))
        {
            var tiles=(discovered.GetValueOrDefault(group.Key)?.Tiles??Array.Empty<PhysicalTacticalTileId>())
                .Concat(group.SelectMany(m=>m.Ring)).Distinct().OrderBy(t=>t.FineStrategicCellId.Value).ToArray();
            discovered[group.Key]=new(group.Key,Array.AsReadOnly(tiles));
        }
        return (new(ages.Select(p=>new Clock(p.Key,p.Value)),discovered.Values),events.AsReadOnly());
    }
    internal IReadOnlyList<PhysicalTacticalTileId> Known(CivilizationId owner)
        =>Discoveries.FirstOrDefault(d=>d.Owner==owner)?.Tiles??Array.Empty<PhysicalTacticalTileId>();
}
