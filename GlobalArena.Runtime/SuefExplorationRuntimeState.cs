using GlobalArena.World;

namespace GlobalArena.Runtime;

/// <summary>Immutable, topology-bound per-worker observations. Owner union
/// is derived, never a separately writable territorial control ledger.
/// Version 1 fixes the existing one-ring and categorical scout policy.</summary>
public sealed class SuefExplorationRuntimeState
{
    public const uint PolicyVersion=1U;

    public sealed class Observation
    {
        public PhysicalWorkerId Worker { get; }
        public CivilizationId Owner { get; }
        public PhysicalTacticalTileId Position { get; }
        public int StepCount { get; }
        public long EffortSpent { get; }
        public IReadOnlyList<PhysicalTacticalTileId> KnownTiles { get; }
        public IReadOnlyList<PhysicalTacticalTileId> VisitedTiles { get; }

        internal Observation(PhysicalWorkerId worker,CivilizationId owner,PhysicalTacticalTileId position,
            int steps,long effort,IEnumerable<PhysicalTacticalTileId> known,IEnumerable<PhysicalTacticalTileId> visited)
        {
            Worker=worker; Owner=owner; Position=position; StepCount=steps; EffortSpent=effort;
            KnownTiles=Ordered(known);
            VisitedTiles=Ordered(visited);
        }
    }

    public IReadOnlyList<Observation> Observations { get; }

    private SuefExplorationRuntimeState(IEnumerable<Observation> rows)
        => Observations=Array.AsReadOnly(rows.OrderBy(r=>r.Worker.Value).ToArray());

    private static IReadOnlyList<PhysicalTacticalTileId> Ordered(IEnumerable<PhysicalTacticalTileId> tiles)
        => Array.AsReadOnly(tiles.Distinct().OrderBy(t=>t.FineStrategicCellId.Value).ToArray());

    private static IEnumerable<PhysicalTacticalTileId> Ring(SuefPreparedWorldGeography geography,
        PhysicalTacticalTileId tile)
    {
        var topology=geography.Surface.Source.World.PhysicalTopology;
        return topology.Cells[checked((int)tile.FineStrategicCellId.Value-1)].AdjacentCellIds
            .Select(c=>new PhysicalTacticalTileId(topology.Parameters,c)).Append(tile);
    }

    internal static SuefExplorationRuntimeState Create(SuefPreparedWorldGeography geography,
        PhysicalWorkerRuntimeState founders)
        => new(founders.Workers.Select(w=>new Observation(w.Id,w.Owner,w.TacticalTileId!.Value,
            0,0L,Ring(geography,w.TacticalTileId.Value),new[]{w.TacticalTileId.Value})));

    // Called only by the runtime capability after validating a known physical
    // crossing. No public restore/import or arbitrary observation setter.
    internal SuefExplorationRuntimeState AfterStep(SuefPreparedWorldGeography geography,
        SuefFounderStep step,int effort)
    {
        var prior=Observations.Single(r=>r.Worker==step.Worker);
        if (prior.Owner!=step.Owner || prior.Position!=step.Origin || effort<=0)
            throw new InvalidOperationException("Exploration command does not match canonical observation.");
        var next=new Observation(prior.Worker,prior.Owner,step.Target,checked(prior.StepCount+1),
            checked(prior.EffortSpent+effort),prior.KnownTiles.Concat(Ring(geography,step.Target)),
            prior.VisitedTiles.Append(step.Target));
        return new(Observations.Select(r=>r.Worker==step.Worker?next:r));
    }

    internal SuefExplorationRuntimeState AppendNewborns(SuefPreparedWorldGeography geography,
        IReadOnlyList<PhysicalWorkerRuntimeRecord> children)
        => children.Count==0?this:new(Observations.Concat(children.Select(w=>
            new Observation(w.Id,w.Owner,w.TacticalTileId!.Value,0,0L,
                Ring(geography,w.TacticalTileId.Value),new[]{w.TacticalTileId.Value}))));

    internal void RequireMatches(PhysicalWorkerRuntimeState workers)
    {
        if (!workers.HasAuthoritativeTacticalLocations || Observations.Count!=workers.Workers.Count)
            throw new InvalidOperationException("Exploration must cover the canonical physical workforce.");
        for(int i=0;i<Observations.Count;i++)
        {
            var row=Observations[i]; var worker=workers.Workers[i];
            if (row.Worker!=worker.Id || row.Owner!=worker.Owner || row.Position!=worker.TacticalTileId)
                throw new InvalidOperationException("Exploration does not match canonical worker facts.");
        }
    }

    public IReadOnlyList<PhysicalTacticalTileId> KnownByOwner(CivilizationId owner)
    {
        var rows=Observations.Where(r=>r.Owner==owner).ToArray();
        if (rows.Length==0) throw new ArgumentException("Unknown civilization scope.",nameof(owner));
        return Ordered(rows.SelectMany(r=>r.KnownTiles));
    }
}
