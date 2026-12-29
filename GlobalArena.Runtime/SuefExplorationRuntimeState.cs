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
        internal CivilizationId AcquisitionOwner {get;}
        // Presentation ancestry is independent of the purchasing account.
        internal CivilizationId LinguisticOriginOwner {get;}
        public PhysicalTacticalTileId Position { get; }
        public int StepCount { get; }
        public long EffortSpent { get; }
        public IReadOnlyList<PhysicalTacticalTileId> KnownTiles { get; }
        public IReadOnlyList<PhysicalTacticalTileId> VisitedTiles { get; }

        internal Observation(PhysicalWorkerId worker,CivilizationId owner,PhysicalTacticalTileId position,
            int steps,long effort,IEnumerable<PhysicalTacticalTileId> known,IEnumerable<PhysicalTacticalTileId> visited,
            CivilizationId? acquisitionOwner=null,CivilizationId? linguisticOriginOwner=null)
        {
            Worker=worker; Owner=owner; AcquisitionOwner=acquisitionOwner??owner;
            LinguisticOriginOwner=linguisticOriginOwner??AcquisitionOwner;
            if(!LinguisticOriginOwner.IsValid)throw new ArgumentException("Invalid linguistic origin.");
            Position=position; StepCount=steps; EffortSpent=effort;
            KnownTiles=Ordered(known);
            VisitedTiles=Ordered(visited);
        }
    }

    public IReadOnlyList<Observation> Observations { get; }

    // Sparse owner-level discoveries from verified military closes. These
    // are geography only: no worker position, visited anchor or title.
    internal sealed record MilitaryObservation(CivilizationId Owner,IReadOnlyList<PhysicalTacticalTileId> KnownTiles);
    internal IReadOnlyList<MilitaryObservation> MilitaryObservations {get;}

    internal SuefPassiveExplorationLedger? Passive {get;}
    internal SuefExplorationRuntimeState WithPassive(SuefPassiveExplorationLedger ledger)
        =>new(Observations,MilitaryObservations,ledger);

    private SuefExplorationRuntimeState(IEnumerable<Observation> rows,
        IEnumerable<MilitaryObservation>? military=null,SuefPassiveExplorationLedger? passive=null)
    {
        Passive=passive;
        Observations=Array.AsReadOnly(rows.OrderBy(r=>r.Worker.Value).ToArray());
        MilitaryObservations=Array.AsReadOnly((military??Array.Empty<MilitaryObservation>())
            .OrderBy(r=>r.Owner.Value).ToArray());
    }

    internal SuefExplorationRuntimeState AfterMilitaryObservation(SuefPreparedWorldGeography geography,
        IReadOnlyList<MilitaryUnitRuntimeState> units)
    {
        var known=MilitaryObservations.ToDictionary(r=>r.Owner,r=>r.KnownTiles.ToHashSet());
        bool changed=false;
        var topology=geography.Surface.Source.World.PhysicalTopology;
        foreach(var u in units.Where(u=>u.IsActiveSuefUnit && u.Position.HasValue))
        {
            if(!known.TryGetValue(u.Owner,out var tiles))known.Add(u.Owner,tiles=new());
            var at=u.Position!.Value;
            var origins=at.Tile is { } t?new[]{t}:topology.Edges[checked((int)at.River!.Value.FineStrategicEdgeId.Value-1)]
                .IncidentCellIds.Select(c=>new PhysicalTacticalTileId(topology.Parameters,c)).ToArray();
            foreach(var tile in origins.SelectMany(t=>Ring(geography,t)))
                changed|=tiles.Add(tile);
        }
        return changed?new(Observations,known.Select(p=>new MilitaryObservation(p.Key,Ordered(p.Value))),Passive):this;
    }

    internal bool SameMilitaryKnowledge(SuefExplorationRuntimeState other)
        =>MilitaryObservations.Count==other.MilitaryObservations.Count &&
            MilitaryObservations.Zip(other.MilitaryObservations,(a,b)=>a.Owner==b.Owner &&
                a.KnownTiles.SequenceEqual(b.KnownTiles)).All(ok=>ok);

    private static IReadOnlyList<PhysicalTacticalTileId> Ordered(IEnumerable<PhysicalTacticalTileId> tiles)
        => Array.AsReadOnly(tiles.Distinct().OrderBy(t=>t.FineStrategicCellId.Value).ToArray());

    private static IEnumerable<PhysicalTacticalTileId> Ring(SuefPreparedWorldGeography geography,
        PhysicalTacticalTileId tile)
    {
        return Ring(geography.Surface.Source.World.PhysicalTopology,tile);
    }

    private static IEnumerable<PhysicalTacticalTileId> Ring(StrategicTopology topology,PhysicalTacticalTileId tile)
        =>topology.Cells[checked((int)tile.FineStrategicCellId.Value-1)].AdjacentCellIds
            .Select(c=>new PhysicalTacticalTileId(topology.Parameters,c)).Append(tile);

    internal static SuefExplorationRuntimeState Create(SuefPreparedWorldGeography geography,
        PhysicalWorkerRuntimeState founders)
        =>Create(geography.Surface.Source.World.PhysicalTopology,founders);

    internal static SuefExplorationRuntimeState Create(StrategicTopology topology,
        PhysicalWorkerRuntimeState founders)
        => new(founders.Workers.Select(w=>new Observation(w.Id,w.Owner,w.TacticalTileId!.Value,
            0,0L,Ring(topology,w.TacticalTileId.Value),new[]{w.TacticalTileId.Value})));

    // Called only by the runtime capability after validating a known physical
    // crossing. No public restore/import or arbitrary observation setter.
    internal SuefExplorationRuntimeState AfterStep(SuefPreparedWorldGeography geography,
        SuefFounderStep step,int effort)
        =>AfterStep(geography.Surface.Source.World.PhysicalTopology,step,effort);

    internal SuefExplorationRuntimeState AfterStep(StrategicTopology topology,SuefFounderStep step,int effort)
    {
        var prior=Observations.Single(r=>r.Worker==step.Worker);
        if (prior.Owner!=step.Owner || prior.Position!=step.Origin || effort<=0)
            throw new InvalidOperationException("Exploration command does not match canonical observation.");
        var next=new Observation(prior.Worker,prior.Owner,step.Target,checked(prior.StepCount+1),
            checked(prior.EffortSpent+effort),prior.KnownTiles.Concat(Ring(topology,step.Target)),
            prior.VisitedTiles.Append(step.Target),prior.AcquisitionOwner,prior.LinguisticOriginOwner);
        return new(Observations.Select(r=>r.Worker==step.Worker?next:r),MilitaryObservations,Passive);
    }

    internal SuefExplorationRuntimeState AppendNewborns(SuefPreparedWorldGeography geography,
        IReadOnlyList<PhysicalWorkerRuntimeRecord> children,IReadOnlyList<PhysicalWorkerId> origins)
        =>AppendNewborns(geography.Surface.Source.World.PhysicalTopology,children,origins);

    internal SuefExplorationRuntimeState AppendNewborns(StrategicTopology topology,
        IReadOnlyList<PhysicalWorkerRuntimeRecord> children,IReadOnlyList<PhysicalWorkerId> origins)
    {
        if(children.Count!=origins.Count)
            throw new ArgumentException("Every newborn requires its verified existing parent.");
        if(children.Count==0)return this;
        var parents=Observations.ToDictionary(r=>r.Worker);
        var newborns=new Observation[children.Count];
        for(int i=0;i<children.Count;i++)
        {
            var child=children[i];
            if(!parents.TryGetValue(origins[i],out var parent)||parent.Owner!=child.Owner||
                parent.Position!=child.TacticalTileId||parents.ContainsKey(child.Id))
                throw new InvalidOperationException("Newborn does not match its accepted parent.");
            var position=child.TacticalTileId!.Value;
            newborns[i]=new Observation(child.Id,child.Owner,position,0,0L,
                Ring(topology,position),new[]{position},child.Owner,parent.LinguisticOriginOwner);
        }
        return new(Observations.Concat(newborns),MilitaryObservations,Passive);
    }

    // Preserve the previous civilization's geography even after its last
    // worker changes sides. The existing owner-level discovery union stores
    // this geography; it does not grant sight or a visited anchor.
    internal SuefExplorationRuntimeState AfterWorkerTransfers(IReadOnlyDictionary<PhysicalWorkerId,CivilizationId> transfers)
    {
        if(transfers.Count==0)return this;
        var retained=MilitaryObservations.ToDictionary(r=>r.Owner,r=>r.KnownTiles.ToHashSet());
        var rows=Observations.Select(r=>
        {
            if(!transfers.TryGetValue(r.Worker,out var owner) || owner==r.Owner)return r;
            if(!retained.TryGetValue(r.Owner,out var known))retained.Add(r.Owner,known=new());
            known.UnionWith(r.KnownTiles);
            return new Observation(r.Worker,owner,r.Position,r.StepCount,r.EffortSpent,r.KnownTiles,r.VisitedTiles,r.AcquisitionOwner,r.LinguisticOriginOwner);
        }).ToArray();
        return new(rows,retained.Select(p=>new MilitaryObservation(p.Key,Ordered(p.Value))),Passive);
    }

    internal bool SameWorkerKnowledge(SuefExplorationRuntimeState other)
        =>Observations.Count==other.Observations.Count && Observations.Zip(other.Observations,(a,b)=>
            a.Worker==b.Worker && a.Owner==b.Owner && a.AcquisitionOwner==b.AcquisitionOwner && a.LinguisticOriginOwner==b.LinguisticOriginOwner && a.Position==b.Position &&
            a.StepCount==b.StepCount && a.EffortSpent==b.EffortSpent && a.KnownTiles.SequenceEqual(b.KnownTiles) &&
            a.VisitedTiles.SequenceEqual(b.VisitedTiles)).All(ok=>ok);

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

    internal IReadOnlyList<PhysicalTacticalTileId> KnownByWorkers(CivilizationId owner)
    {
        var rows=Observations.Where(r=>r.Owner==owner).ToArray();
        if (rows.Length==0 && !MilitaryObservations.Any(r=>r.Owner==owner)&&Passive?.Clocks.Any(r=>r.Origin.Owner==owner)!=true)
            throw new ArgumentException("Unknown civilization scope.",nameof(owner));
        return Ordered(rows.SelectMany(r=>r.KnownTiles));
    }

    public IReadOnlyList<PhysicalTacticalTileId> KnownByOwner(CivilizationId owner)
        =>Ordered(KnownByWorkers(owner).Concat(MilitaryObservations.Where(r=>r.Owner==owner).SelectMany(r=>r.KnownTiles))
            .Concat(Passive?.Known(owner)??Array.Empty<PhysicalTacticalTileId>()));
}
