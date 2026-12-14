using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record FoundationTerritorialProductiveUse(PhysicalWorkerId Worker,CivilizationId Owner,
    PhysicalTacticalTileId Node,PhysicalWorkerOccupation Occupation,CommodityId Item,ulong EffortMicro);

internal sealed record FoundationTerritorialLoadReading(FoundationProductiveTarget Target,
    ulong AssetEffortMicro,BigInteger PressureNumerator,uint ExposureMicro);

// Detached close-wide load index. All owners at a physical tile contribute
// to the same surface pressure; only actual users of the same owner's
// productive asset share its capital. No monetary amounts enter pressure.
internal sealed class FoundationTerritorialProductionLoads
{
    private readonly FoundationTerritorialProductionPolicy _policy;
    private readonly Dictionary<PhysicalTacticalTileId,BigInteger> _pressure=new();
    private readonly Dictionary<(CivilizationId,FoundationProductiveTarget),ulong> _effort=new();

    private FoundationTerritorialProductionLoads(FoundationTerritorialProductionPolicy policy)=>_policy=policy;

    internal static FoundationTerritorialProductionLoads FromUses(FoundationTerritorialProductionPolicy policy,
        IEnumerable<FoundationTerritorialProductiveUse> uses)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(uses);
        var result=new FoundationTerritorialProductionLoads(policy);
        var workerEffort=new Dictionary<PhysicalWorkerId,(CivilizationId Owner,ulong Effort)>();
        foreach(var use in uses)
        {
            if(!use.Worker.IsValid || !use.Owner.IsValid || use.EffortMicro==0UL ||
                use.EffortMicro>FoundationTerritorialProductionResponse.Whole)
                throw new ArgumentException("Require valid productive effort.");
            var target=FoundationTerritorialProductionPolicy.Target(use.Node,use.Occupation,use.Item);
            if(workerEffort.TryGetValue(use.Worker,out var previous) && previous.Owner!=use.Owner)
                throw new ArgumentException("A worker cannot use assets of two owners in one close.");
            ulong total=checked(previous.Effort+use.EffortMicro);
            if(total>FoundationTerritorialProductionResponse.Whole)
                throw new ArgumentException("Productive effort exceeds one worker-turn.");
            workerEffort[use.Worker]=(use.Owner,total);
            var key=(use.Owner,target);
            result._effort[key]=checked(result._effort.GetValueOrDefault(key)+use.EffortMicro);
            result._pressure[use.Node]=result._pressure.GetValueOrDefault(use.Node)+
                (BigInteger)use.EffortMicro*policy.For(use.Item).ContributionMicro;
        }
        return result;
    }

    // Adapter for the verified SUEF calendar: commodity is the selected
    // worker commodity, exactly as in the current native temporal projector.
    // No closing location inference; each productive slice uses its own node.
    internal static FoundationTerritorialProductionLoads FromCalendar(FoundationTerritorialProductionPolicy policy,
        IEnumerable<PhysicalWorkerRuntimeRecord> workers,IEnumerable<FoundationPersistentWorkerSlice> timeline)
    {
        ArgumentNullException.ThrowIfNull(workers);
        ArgumentNullException.ThrowIfNull(timeline);
        var people=workers.ToDictionary(w=>w.Id);
        var uses=new List<FoundationTerritorialProductiveUse>();
        foreach(var group in timeline.GroupBy(s=>s.Worker))
        {
            if(!people.TryGetValue(group.Key,out var worker))
                throw new ArgumentException("Unknown calendar worker.");
            ulong cursor=0UL;
            foreach(var slice in group.OrderBy(s=>s.StartMicro))
            {
                if(slice.StartMicro!=cursor || slice.DurationMicro==0U ||
                    (ulong)slice.StartMicro+slice.DurationMicro>FoundationTerritorialProductionResponse.Whole ||
                    !slice.Node.IsValid)
                    throw new ArgumentException("Require contiguous valid worker calendar.");
                cursor+=slice.DurationMicro;
                if(slice.Activity!=PhysicalWorkerActivity.Producing)continue;
                if(slice.ProjectId.HasValue || slice.ProductiveProjectId.HasValue ||
                    slice.Crop.HasValue || slice.Mineral.HasValue)
                    throw new ArgumentException("Require SUEF primary production slices, not legacy or construction work.");
                uses.Add(new(worker.Id,worker.Owner,slice.Node,slice.Occupation,worker.Commodity,slice.DurationMicro));
            }
            if(cursor!=FoundationTerritorialProductionResponse.Whole)
                throw new ArgumentException("Incomplete worker calendar.");
            people.Remove(group.Key);
        }
        if(people.Count!=0)throw new ArgumentException("Missing worker calendar.");
        return FromUses(policy,uses);
    }

    internal FoundationTerritorialLoadReading Read(CivilizationId owner,PhysicalTacticalTileId node,
        PhysicalWorkerOccupation occupation,CommodityId item)
    {
        if(!owner.IsValid)throw new ArgumentException("Invalid owner.");
        var target=FoundationTerritorialProductionPolicy.Target(node,occupation,item);
        return new(target,_effort.GetValueOrDefault((owner,target)),_pressure.GetValueOrDefault(node),
            _policy.For(item).ExposureMicro);
    }
}
