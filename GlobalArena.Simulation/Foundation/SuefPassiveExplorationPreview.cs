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
    private readonly SuefPassiveExplorationLedger _ledger;
    internal IReadOnlyList<Milestone> Milestones {get;}
    internal int Sites=>_ledger.Clocks.Count;
    internal ulong AgeMicro(Site site)=>_ledger.Clocks.FirstOrDefault(c=>c.Origin.Owner==site.Owner&&c.Origin.Tile==site.Tile)?.AgeMicro??0UL;
    private SuefPassiveExplorationPreview(StrategicTopology topology,WorldState accepted,
        SuefPassiveExplorationLedger ledger,IReadOnlyList<Milestone> milestones)
    {
        _topology=topology;_accepted=accepted;_ledger=ledger;Milestones=milestones;
    }
    internal static SuefPassiveExplorationPreview Begin(SuefPreparedFaultWorld world,WorldState genesis)
    {
        if(genesis.Revision!=0UL||genesis.WorldBinding!=RuntimeWorldBinding.FromRecomposedSuef(world)||
            genesis.SuefExploration is null)
            throw new ArgumentException("Require bound civilian genesis.");
        return new(world.Topology,genesis,SuefPassiveExplorationLedger.Empty,Array.Empty<Milestone>());
    }

    // Immediate active one-ring remains unchanged. At four full local
    // turns add radius two, at eight add radius three, etc. Exact integer
    // arithmetic avoids a floating log threshold or an exponential timer.
    internal static int Radius(ulong ageMicro)
    {
        return SuefPassiveExplorationLedger.Radius(ageMicro);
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
        var result=_ledger.Advance(_topology,Occupied(calendar));
        return new(_topology,published,result.Ledger,Array.AsReadOnly(result.Milestones.Select(m=>
            new Milestone(new Site(m.Origin.Owner,m.Origin.Tile),m.Radius,m.Ring)).ToArray()));
    }

    internal static IReadOnlyDictionary<SuefPassiveExplorationLedger.Site,ulong> Occupied(SuefPhysicalCalendar calendar)
    {
        var owners=calendar.Beginning.Workers.Workers.ToDictionary(w=>w.Id,w=>w.Owner);
        return calendar.Timeline.Where(s=>s.Activity is PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)
            .GroupBy(s=>new SuefPassiveExplorationLedger.Site(owners[s.Worker],s.Node))
            .ToDictionary(g=>g.Key,g=>OccupiedDuration(g.Select(s=>(s.StartMicro,s.DurationMicro))));
    }
}
