using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Derived presentation history for the fixed G12 province partition.
// Only accepted civilian presence is considered, never fog-of-war discovery,
// route previews, incomplete crossings or an inferred regional title.
internal sealed class SuefProvincePresenceHistory
{
    private readonly IReadOnlyDictionary<StrategicCellId,StrategicCellId> _regions;
    private readonly WorldState _accepted;
    internal SuefProvinceNameAssignment Assignment {get;}
    private SuefProvincePresenceHistory(IReadOnlyDictionary<StrategicCellId,StrategicCellId> regions,
        WorldState accepted,SuefProvinceNameAssignment assignment)
    {
        _regions=regions;_accepted=accepted;Assignment=assignment;
    }

    internal static SuefProvincePresenceHistory? Begin(SuefPreparedFaultWorld world,WorldState genesis)
    {
        ArgumentNullException.ThrowIfNull(world);
        return BeginCore(world.Donor,world.Topology,genesis,RuntimeWorldBinding.FromRecomposedSuef(world));
    }

    internal static SuefProvincePresenceHistory? BeginNative(SuefPreparedWorldGeography geography,WorldState genesis)
    {
        ArgumentNullException.ThrowIfNull(geography);
        return BeginCore(geography,geography.Surface.Source.World.PhysicalTopology,genesis,
            RuntimeWorldBinding.FromSuef(geography));
    }

    private static SuefProvincePresenceHistory? BeginCore(SuefPreparedWorldGeography geography,
        StrategicTopology physical,WorldState genesis,RuntimeWorldBinding binding)
    {
        ArgumentNullException.ThrowIfNull(genesis);
        // Other regional resolutions are laboratory/legacy sessions, not
        // the approved G12 province partition. Do not silently remap them.
        if(geography.RegionalTopology.Parameters!=new GoldbergParameters(12,0))return null;
        if(genesis.Revision!=0UL||genesis.WorldBinding!=binding||
            genesis.SuefExploration is not { } exploration)
            throw new ArgumentException("Require bound civilian genesis.");
        exploration.RequireMatches(genesis.Workers);
        var regions=new Dictionary<StrategicCellId,StrategicCellId>();
        foreach(var board in geography.Boards.OrderBy(p=>p.Key.Value))
            foreach(var tile in board.Value)regions.TryAdd(tile,board.Key);
        if(regions.Count!=physical.Cells.Count||physical.Cells.Any(c=>!regions.ContainsKey(c.Id)))
            throw new InvalidOperationException("Incomplete canonical province partition.");
        var ledger=SuefProvinceNameAssignment.Empty(geography.PhysicalIdentity.Seed,
            (ulong)geography.RegionalTopology.Cells.Count);
        var result=new SuefProvincePresenceHistory(regions,genesis,ledger);
        return new(regions,genesis,result.AppendPresence(ledger,genesis.Workers.Workers.Select(w=>
            (w.Id,w.Owner,w.TacticalTileId!.Value))));
    }

    internal StrategicCellId ProvinceOf(PhysicalTacticalTileId tile)
    {
        if(!tile.IsValid||tile.FineGoldbergParameters!=_accepted.WorldBinding!.SuefPhysicalParameters)
            throw new ArgumentException("Require a tile of the bound physical topology.",nameof(tile));
        return _regions[tile.FineStrategicCellId];
    }

    // Called only after the civilian proposal has been adopted on its
    // private fork. Keep chronological arrivals even if a worker leaves
    // the province again before closing; no arrival for a carried crossing.
    internal SuefProvincePresenceHistory Advance(SuefPhysicalCalendar calendar,WorldState published)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        return AdvanceCore(calendar.Beginning,calendar.MotionEvents,published);
    }

    // The native caller supplies only an already accepted publication.
    // Its witness has a dedicated civilian motion stream; military movement,
    // battles, titles, and discovery never enter the naming ledger.
    internal SuefProvincePresenceHistory AdvanceNative(WorldState beginning,SuefFirstEconomicPublication publication)
    {
        ArgumentNullException.ThrowIfNull(publication);
        return AdvanceCore(beginning,publication.Witness.MotionEvents,publication.State);
    }

    private SuefProvincePresenceHistory AdvanceCore(WorldState beginning,
        IReadOnlyList<SuefCalendarMotionEvent> motion,WorldState published)
    {
        ArgumentNullException.ThrowIfNull(published);
        if(!ReferenceEquals(beginning,_accepted)||published.WorldBinding!=_accepted.WorldBinding||
            published.Revision!=checked(_accepted.Revision+1UL)||published.SuefExploration is not { } exploration)
            throw new ArgumentException("Require the next accepted civilian publication.");
        exploration.RequireMatches(published.Workers);
        var ledger=Assignment;
        foreach(var arrivals in motion.Where(e=>e.Kind==SuefCalendarMotionKind.Arrive)
            .GroupBy(e=>e.AtMicro).OrderBy(g=>g.Key))
            ledger=AppendPresence(ledger,arrivals.Select(e=>(e.Step.Worker,e.Step.Owner,e.Step.Target)));
        // Closing census includes actual purchased newborns. Existing
        // residents are idempotent; never use known or merely visited rings.
        ledger=AppendPresence(ledger,published.Workers.Workers.Select(w=>
            (w.Id,w.Owner,w.TacticalTileId!.Value)));
        return new(_regions,published,ledger);
    }

    private SuefProvinceNameAssignment AppendPresence(SuefProvinceNameAssignment ledger,
        IEnumerable<(PhysicalWorkerId Worker,CivilizationId Owner,PhysicalTacticalTileId Tile)> presence)
    {
        // Provisional simultaneous first-presence tie: lowest stable worker
        // identity, then owner for defensive deterministic ordering. This
        // is naming only, never a military or economic priority.
        var requests=presence.Select(p=>(p.Worker,p.Owner,Province:ProvinceOf(p.Tile)))
            .Where(p=>!ledger.Names.ContainsKey(p.Province))
            .GroupBy(p=>p.Province)
            .Select(g=>new SuefProvinceNamingRequest(g.Key,
                g.OrderBy(p=>p.Worker.Value).ThenBy(p=>p.Owner.Value).First().Owner));
        return ledger.Append(requests);
    }
}
