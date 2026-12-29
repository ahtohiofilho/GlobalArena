using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Detached civilian qualification. Clock is elapsed occupied time at
// (owner, fine tile), not civilization age or aggregate worker effort.
// No reveal, title, live sight, travel permission or canonical mutation.
internal sealed class SuefPassiveExplorationPreview
{
    internal const ulong WholeTurn=1_000_000UL;
    internal readonly record struct Site(CivilizationId Owner,PhysicalTacticalTileId Tile);
    internal sealed record Milestone(Site Origin,int Radius,IReadOnlyList<PhysicalTacticalTileId> Ring);
    private readonly StrategicTopology _topology;
    private readonly WorldState _accepted;
    private readonly Dictionary<Site,ulong> _ages;
    internal IReadOnlyList<Milestone> Milestones {get;}
    internal int Sites=>_ages.Count;
    internal ulong AgeMicro(Site site)=>_ages.GetValueOrDefault(site);
    private SuefPassiveExplorationPreview(StrategicTopology topology,WorldState accepted,
        Dictionary<Site,ulong> ages,IReadOnlyList<Milestone> milestones)
    {
        _topology=topology;_accepted=accepted;_ages=ages;Milestones=milestones;
    }
    internal static SuefPassiveExplorationPreview Begin(SuefPreparedFaultWorld world,WorldState genesis)
    {
        if(genesis.Revision!=0UL||genesis.WorldBinding!=RuntimeWorldBinding.FromRecomposedSuef(world)||
            genesis.SuefExploration is null)
            throw new ArgumentException("Require bound civilian genesis.");
        return new(world.Topology,genesis,new(),Array.Empty<Milestone>());
    }

    // Immediate active one-ring remains unchanged. At four full local
    // turns add radius two, at eight add radius three, etc. Exact integer
    // arithmetic avoids a floating log threshold or an exponential timer.
    internal static int Radius(ulong ageMicro)
    {
        ulong turns=ageMicro/WholeTurn;
        return turns==0UL?1:Math.Max(1,BitOperations.Log2(turns));
    }

    // The economic presence bucket includes travel at its departure
    // tile and sums worker-turns. Neither is the proposed local clock.
    // Union actual stationary intervals so concurrent workers do not
    // accelerate elapsed time. Split/overlapping work slices count once.
    internal static ulong OccupiedDuration(IEnumerable<(uint Start,uint Duration)> intervals)
    {
        ulong total=0,from=0,to=0;
        foreach(var interval in intervals.OrderBy(x=>x.Start).ThenBy(x=>x.Duration))
        {
            ulong end=(ulong)interval.Start+interval.Duration;
            if(interval.Duration==0U||end>WholeTurn)
                throw new ArgumentException("Require positive intervals inside one turn.");
            if(interval.Start>to)
            {
                total=checked(total+to-from);
                from=interval.Start;to=end;
            }
            else to=Math.Max(to,end);
        }
        return checked(total+to-from);
    }

    internal SuefPassiveExplorationPreview Advance(SuefPhysicalCalendar calendar,WorldState published)
    {
        if(!ReferenceEquals(calendar.Beginning,_accepted)||
            published.Revision!=checked(_accepted.Revision+1UL)||
            published.WorldBinding!=_accepted.WorldBinding||
            published.SuefExploration is null)
            throw new ArgumentException("Require next bound civilian close.");
        // Detached pilot is intentionally limited to the same census and
        // ownership. Never infer time from a newborn or military capture.
        if(!calendar.Ending.Workers.Workers.Select(w=>(w.Id,w.Owner,w.TacticalTileId))
            .SequenceEqual(published.Workers.Workers.Select(w=>(w.Id,w.Owner,w.TacticalTileId))))
            throw new ArgumentException("Require matching civilian ending census.");
        var owners=calendar.Beginning.Workers.Workers.ToDictionary(w=>w.Id,w=>w.Owner);
        var ages=new Dictionary<Site,ulong>(_ages);
        var events=new List<Milestone>();
        foreach(var group in calendar.Timeline
            .Where(s=>s.Activity is PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)
            .GroupBy(s=>new Site(owners[s.Worker],s.Node))
            .OrderBy(g=>g.Key.Owner.Value).ThenBy(g=>g.Key.Tile.FineStrategicCellId.Value))
        {
            var site=group.Key;
            ulong before=ages.GetValueOrDefault(site);
            ulong after=checked(before+OccupiedDuration(group.Select(s=>(s.StartMicro,s.DurationMicro))));
            ages[site]=after;
            int oldRadius=Radius(before),newRadius=Radius(after);
            if(newRadius>oldRadius)
                foreach(var milestone in Rings(site,oldRadius,newRadius))
                    events.Add(milestone);
        }
        // Historical sites with no presence retain their elapsed time.
        // Only occupied sites can trigger a local breadth-first search.
        return new(_topology,published,ages,events.AsReadOnly());
    }

    private IEnumerable<Milestone> Rings(Site site,int oldRadius,int newRadius)
    {
        var origin=site.Tile.FineStrategicCellId;
        var seen=new HashSet<StrategicCellId>{origin};
        var frontier=new List<StrategicCellId>{origin};
        for(int radius=1;radius<=newRadius&&frontier.Count!=0;radius++)
        {
            var next=new List<StrategicCellId>();
            foreach(var at in frontier)
                foreach(var neighbor in _topology.Cells[checked((int)at.Value-1)].AdjacentCellIds)
                    if(seen.Add(neighbor))next.Add(neighbor);
            frontier=next;
            if(radius>oldRadius&&frontier.Count!=0)
                yield return new(site,radius,Array.AsReadOnly(frontier.OrderBy(t=>t.Value)
                    .Select(t=>new PhysicalTacticalTileId(_topology.Parameters,t)).ToArray()));
        }
    }
}
