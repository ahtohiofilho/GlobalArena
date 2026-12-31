using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record FoundationTileSpecialization(
    PhysicalTacticalTileId Node,PhysicalWorkerOccupation Occupation,CommodityId Item);

// Expected null means previously unspecialized. Explicit changes are
// time-zero decisions, not an automatic response to worker order or prices.
internal sealed record FoundationTileSpecializationChange(
    PhysicalTacticalTileId Node,CommodityId? ExpectedItem,
    PhysicalWorkerOccupation Occupation,CommodityId Item);

/// <summary>Detached immutable persistent productive selection per physical
/// tile. Neither province nor owner is part of the key. This is not land
/// title, authorization, a deployed save field or a construction monopoly.
/// Only authorized, geographically viable primary orders may enter Advance.
/// </summary>
internal sealed class FoundationTileSpecializationState
{
    internal GoldbergParameters Parameters {get;}
    internal IReadOnlyList<FoundationTileSpecialization> Rows {get;}
    private readonly Dictionary<PhysicalTacticalTileId,FoundationTileSpecialization> _byNode;
    private readonly Dictionary<FoundationProductiveTarget,FoundationTileSpecialization> _byTarget;
    internal bool MultipleTargets {get;}

    internal FoundationTileSpecializationState(GoldbergParameters parameters,
        IEnumerable<FoundationTileSpecialization> rows,bool multipleTargets=false)
    {
        if(!parameters.IsValid)throw new ArgumentException("Require valid physical topology.");
        ArgumentNullException.ThrowIfNull(rows);
        Parameters=parameters;
        _byNode=new();_byTarget=new();MultipleTargets=multipleTargets;
        foreach(var row in rows)
        {
            ArgumentNullException.ThrowIfNull(row);
            RequireNode(row.Node);
            var target=FoundationTerritorialProductionPolicy.Target(row.Node,row.Occupation,row.Item);
            if(!_byTarget.TryAdd(target,row))
                throw new ArgumentException("Duplicate productive target specialization.");
            if(!_byNode.TryAdd(row.Node,row)&&!multipleTargets)
                throw new ArgumentException("Duplicate tile specialization.");
        }
        Rows=Array.AsReadOnly(_byTarget.Values.OrderBy(r=>r.Node.FineStrategicCellId.Value).ThenBy(r=>r.Item.Value).ToArray());
        if(multipleTargets)
        {
            _byNode.Clear();
            foreach(var row in Rows)_byNode.TryAdd(row.Node,row); // legacy display fallback, not admission
        }
    }

    private void RequireNode(PhysicalTacticalTileId node)
    {
        if(!node.IsValid||node.FineGoldbergParameters!=Parameters)
            throw new ArgumentException("Foreign physical topology.");
    }

    internal FoundationTileSpecialization? Read(PhysicalTacticalTileId node)
    {
        RequireNode(node);
        return _byNode.GetValueOrDefault(node);
    }

    internal FoundationTileSpecialization? ReadTarget(FoundationProductiveTarget target)
    {
        if(!target.IsValid)throw new ArgumentException("Invalid productive target.");
        RequireNode(target.Node);
        return _byTarget.GetValueOrDefault(target);
    }

    // For a selected commodity, identify the existing capital pool. Crop
    // switches retain the shared agricultural pool; distinct minerals,
    // forestry and stone do not acquire each other's capital by switching.
    // Incompatible capital remains in its original ledger, dormant here.
    // This does not authorize new funding, transfer title or erase projects.
    internal bool UsesCapital(FoundationProductiveTarget target)
    {
        if(!target.IsValid)throw new ArgumentException("Invalid productive target.");
        return ReadTarget(target) is not null;
    }

    // Candidate selection for a complete, already-authorized close. First
    // real production on a virgin tile establishes its persistent selection.
    // Simultaneous incompatible uses reject the entire candidate, never
    // choose a winner by owner, worker ID or enumeration order.
    // No use (even zero workers for many turns) never clears a selection.
    internal FoundationTileSpecializationState Advance(
        IEnumerable<FoundationTileSpecializationChange> changes,
        IEnumerable<FoundationTerritorialProductiveUse> uses)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(uses);
        if(MultipleTargets)throw new InvalidOperationException("Use the verified multi-target calendar.");
        var next=new Dictionary<PhysicalTacticalTileId,FoundationTileSpecialization>(_byNode);
        var changed=new HashSet<PhysicalTacticalTileId>();
        foreach(var change in changes)
        {
            ArgumentNullException.ThrowIfNull(change);
            RequireNode(change.Node);
            _=FoundationTerritorialProductionPolicy.Target(change.Node,change.Occupation,change.Item);
            if(!changed.Add(change.Node)||next.GetValueOrDefault(change.Node)?.Item!=change.ExpectedItem)
                throw new InvalidOperationException("Duplicate or stale tile specialization change.");
            next[change.Node]=new(change.Node,change.Occupation,change.Item);
        }
        var effort=new Dictionary<PhysicalWorkerId,(CivilizationId Owner,ulong Time)>();
        foreach(var use in uses)
        {
            ArgumentNullException.ThrowIfNull(use);
            RequireNode(use.Node);
            _=FoundationTerritorialProductionPolicy.Target(use.Node,use.Occupation,use.Item);
            if(!use.Worker.IsValid||!use.Owner.IsValid||use.EffortMicro==0||
                use.EffortMicro>FoundationTileProductivityLaw.Whole)
                throw new ArgumentException("Invalid productive use.");
            var prior=effort.GetValueOrDefault(use.Worker);
            ulong total=checked(prior.Time+use.EffortMicro);
            if((prior.Time!=0&&prior.Owner!=use.Owner)||total>FoundationTileProductivityLaw.Whole)
                throw new ArgumentException("Invalid worker productive effort budget.");
            effort[use.Worker]=(use.Owner,total);
            var selection=new FoundationTileSpecialization(use.Node,use.Occupation,use.Item);
            if(next.TryGetValue(use.Node,out var existing)&&existing!=selection)
                throw new InvalidOperationException("Tile already specializes in another commodity.");
            next[use.Node]=selection;
        }
        return new(Parameters,next.Values);
    }

    // Founders are a genesis-only census, not elapsed turn work. The
    // selection uses actual producing records, not possible local yields.
    internal static FoundationTileSpecializationState FromFounders(GoldbergParameters parameters,
        IEnumerable<PhysicalWorkerRuntimeRecord> founders)
    {
        ArgumentNullException.ThrowIfNull(founders);
        var rows=founders.ToArray();
        var state=new FoundationTileSpecializationState(parameters,Array.Empty<FoundationTileSpecialization>());
        if(rows.Any(w=>w is null||!w.TacticalTileId.HasValue||!w.Occupation.HasValue)||
            rows.Select(w=>w.Id).Distinct().Count()!=rows.Length)
            throw new ArgumentException("Require unique typed founder records.");
        foreach(var w in rows)state.RequireNode(w.TacticalTileId!.Value);
        return state.Advance(Array.Empty<FoundationTileSpecializationChange>(),
            rows.Where(w=>w.Activity==PhysicalWorkerActivity.Producing).Select(w=>
                new FoundationTerritorialProductiveUse(w.Id,w.Owner,w.TacticalTileId!.Value,
                    w.Occupation!.Value,w.Commodity,FoundationTileProductivityLaw.Whole)));
    }

    // Same native primary slice convention as the current SUEF projector.
    // Travel, military, idle and temporary construction do not specialize
    // a tile. Validate the entire contiguous calendar before admitting it.
    internal FoundationTileSpecializationState AdvanceCalendar(
        IEnumerable<FoundationTileSpecializationChange> changes,
        IEnumerable<PhysicalWorkerRuntimeRecord> workers,
        IEnumerable<FoundationPersistentWorkerSlice> timeline)
    {
        ArgumentNullException.ThrowIfNull(workers);
        ArgumentNullException.ThrowIfNull(timeline);
        var people=workers.ToDictionary(w=>w.Id);
        var uses=new List<FoundationTerritorialProductiveUse>();
        foreach(var group in timeline.GroupBy(s=>s.Worker))
        {
            if(!people.Remove(group.Key,out var worker))
                throw new ArgumentException("Unknown calendar worker.");
            ulong cursor=0;
            foreach(var slice in group.OrderBy(s=>s.StartMicro))
            {
                RequireNode(slice.Node);
                if(slice.StartMicro!=cursor||slice.DurationMicro==0||
                    cursor+slice.DurationMicro>FoundationTileProductivityLaw.Whole)
                    throw new ArgumentException("Invalid calendar interval.");
                cursor+=slice.DurationMicro;
                if(slice.Activity!=PhysicalWorkerActivity.Producing)continue;
                if(slice.ProjectId.HasValue||slice.ProductiveProjectId.HasValue||
                    slice.Crop.HasValue||slice.Mineral.HasValue)
                    throw new ArgumentException("Require native primary production slice.");
                uses.Add(new(worker.Id,worker.Owner,slice.Node,slice.Occupation,
                    worker.Commodity,slice.DurationMicro));
            }
            if(cursor!=FoundationTileProductivityLaw.Whole)
                throw new ArgumentException("Incomplete worker calendar.");
        }
        if(people.Count!=0)throw new ArgumentException("Missing worker calendar.");
        if(!MultipleTargets)return Advance(changes,uses);
        if(changes.Any())throw new ArgumentException("Multi-target selection derives from actual work.");
        var next=new Dictionary<FoundationProductiveTarget,FoundationTileSpecialization>(_byTarget);
        foreach(var group in uses.GroupBy(u=>FoundationTerritorialProductionPolicy.Target(u.Node,u.Occupation,u.Item)))
        {
            var selection=group.Select(u=>new FoundationTileSpecialization(u.Node,u.Occupation,u.Item)).Distinct().Single();
            next[group.Key]=selection;
        }
        return new(Parameters,next.Values,true);
    }
}
